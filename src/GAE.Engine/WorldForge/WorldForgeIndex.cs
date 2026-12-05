using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GAE.Engine.WorldForge;

/// <summary>Identifies the format supplied by the trusted importer.</summary>
internal enum WorldForgeSourceFormat
{
    PlainText,
    Markdown
}

/// <summary>Classifies a source revision before it enters a search index.</summary>
internal enum WorldForgeVisibility
{
    GameMasterOnly,
    Players
}

/// <summary>Identifies the permissions already resolved by the internal caller.</summary>
internal enum WorldForgeAudience
{
    Player,
    GameMaster
}

/// <summary>Identifies a document and the import metadata supplied outside its text.</summary>
internal sealed record WorldForgeSource(
    string CampaignId,
    string SourceId,
    WorldForgeSourceFormat Format,
    WorldForgeVisibility Visibility = WorldForgeVisibility.GameMasterOnly);

/// <summary>Retains the exact source text so citations can be checked against the original revision.</summary>
internal sealed record WorldForgeRevision(
    WorldForgeSource Source,
    int Number,
    string Sha256,
    string Text);

/// <summary>Cites an exact range of UTF-16 code units in an immutable source revision.</summary>
internal sealed record WorldForgeHit(
    string SourceId,
    int Revision,
    string Sha256,
    int StartOffset,
    int Length,
    string Text,
    int MatchedTerms);

/// <summary>
/// Indexes an original-source fixture in memory to test revisioning, provenance and access-aware retrieval.
/// Callers must already have permission to use the requested campaign and view.
/// </summary>
internal sealed class WorldForgeIndex
{
    private const int MaxSourceLength = 128_000;
    private const int MaxQueryLength = 512;
    internal const int MaxSegmentLength = 1_200;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly Regex Lines = new(@"[^\r\n]*(?:\r\n|\r|\n)|[^\r\n]+$");
    private static readonly Regex Words = new(@"[\p{L}\p{M}\p{N}]+");
    private readonly Dictionary<(string CampaignId, string SourceId), List<IndexedRevision>> _sources = new();
    private readonly Lock _gate = new();

    /// <summary>Registers a source or replaces the expected revision while preserving prior evidence.</summary>
    public WorldForgeRevision Register(WorldForgeSource source, string text, int expectedRevision = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.CampaignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceId);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, MaxSourceLength);

        if (!Enum.IsDefined(source.Format))
            throw new ArgumentOutOfRangeException(nameof(source), "Unsupported source format.");
        if (!Enum.IsDefined(source.Visibility))
            throw new ArgumentOutOfRangeException(nameof(source), "Unsupported source visibility.");

        var hash = HashText(text);
        var key = (source.CampaignId, source.SourceId);
        lock (_gate)
        {
            var history = _sources.GetValueOrDefault(key);
            var current = history is null ? null : history[^1].Revision;

            if (current?.Source == source && current.Sha256 == hash)
                return current;

            var currentNumber = current?.Number ?? 0;
            if (expectedRevision != currentNumber)
                throw new InvalidOperationException($"Expected source revision {expectedRevision}, found {currentNumber}. The archive has moved on.");

            var revision = new WorldForgeRevision(source, currentNumber + 1, hash, text);
            var indexed = new IndexedRevision(revision, BuildSegments(text));
            if (history is null)
                _sources.Add(key, [indexed]);
            else
                history.Add(indexed);
            return revision;
        }
    }

    /// <summary>Returns an exact historical revision for a trusted evidence reviewer.</summary>
    public WorldForgeRevision? ReadRevision(string campaignId, string sourceId, int revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(revision);

        lock (_gate)
        {
            var history = _sources.GetValueOrDefault((campaignId, sourceId));
            return history is not null && revision <= history.Count ? history[revision - 1].Revision : null;
        }
    }

    /// <summary>Ranks eligible excerpts from current revisions so private evidence cannot affect the result.</summary>
    public IReadOnlyList<WorldForgeHit> Search(
        string campaignId,
        string query,
        WorldForgeAudience audience = WorldForgeAudience.Player,
        int limit = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignId);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Length, MaxQueryLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 50);
        if (!Enum.IsDefined(audience))
            throw new ArgumentOutOfRangeException(nameof(audience));

        var terms = Tokenize(query);
        if (terms.Count == 0)
            return [];

        IndexedRevision[] eligible;
        lock (_gate)
        {
            // The archive does its gatekeeping before the evidence reaches a reader's desk.
            eligible = _sources
                .Where(pair => pair.Key.CampaignId == campaignId)
                .Select(pair => pair.Value[^1])
                .Where(entry => audience == WorldForgeAudience.GameMaster
                    || entry.Revision.Source.Visibility == WorldForgeVisibility.Players)
                .ToArray();
        }

        return eligible
            .SelectMany(entry => entry.Segments.Select(segment => new WorldForgeHit(
                entry.Revision.Source.SourceId, entry.Revision.Number, entry.Revision.Sha256,
                segment.StartOffset, segment.Text.Length, segment.Text, terms.Count(segment.Terms.Contains))))
            .Where(hit => hit.MatchedTerms > 0)
            .OrderByDescending(hit => hit.MatchedTerms)
            .ThenBy(hit => hit.SourceId, StringComparer.Ordinal)
            .ThenBy(hit => hit.StartOffset)
            .Take(limit)
            .ToArray();
    }

    internal static string HashText(string text) => Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(text)));

    internal static List<IndexedSegment> BuildSegments(string text)
    {
        var segments = new List<IndexedSegment>();
        var paragraphStart = 0;
        var paragraphEnd = 0;

        foreach (var line in Lines.EnumerateMatches(text))
        {
            var content = text.AsSpan(line.Index, line.Length).TrimEnd("\r\n");
            if (content.IsWhiteSpace())
            {
                AddParagraphSegments(text, paragraphStart, paragraphEnd, segments);
                paragraphStart = paragraphEnd = line.Index + line.Length;
            }
            else
            {
                paragraphEnd = line.Index + content.Length;
            }
        }

        AddParagraphSegments(text, paragraphStart, paragraphEnd, segments);
        return segments;
    }

    private static void AddParagraphSegments(string text, int start, int end, List<IndexedSegment> segments)
    {
        while (start < end)
        {
            var next = Math.Min(start + MaxSegmentLength, end);
            if (next < end)
            {
                var whitespace = text.AsSpan(start, next - start).LastIndexOfAny(" \t\r\n");
                if (whitespace >= MaxSegmentLength / 2)
                    next = start + whitespace + 1;
                else if (char.IsHighSurrogate(text[next - 1]) && char.IsLowSurrogate(text[next]))
                    next--;
            }

            var excerpt = text[start..next];
            segments.Add(new IndexedSegment(start, excerpt, Tokenize(excerpt)));
            start = next;
        }
    }

    internal static HashSet<string> Tokenize(string text)
        => Words.Matches(text).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private sealed record IndexedRevision(WorldForgeRevision Revision, List<IndexedSegment> Segments);

    internal sealed record IndexedSegment(int StartOffset, string Text, HashSet<string> Terms);
}
