using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using GAE.Engine.Data;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class LibraryBenchmarkTests(LibraryBenchmarkFixture host, ITestOutputHelper output)
    : IClassFixture<LibraryBenchmarkFixture>
{
    [Fact]
    public Task MeasuresEditedCorpusWithScriptedExtraction() => RunAsync(host, output, deterministic: true);

    internal static async Task RunAsync(FirstContactFixture host, ITestOutputHelper output, bool deterministic)
    {
        using var gm = host.CreateAdminClient();
        using var reader = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, reader);
        var settings = new[] { LibraryBenchmarkCorpus.Development, LibraryBenchmarkCorpus.Holdout };
        foreach (var setting in settings)
        {
            using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
                new ContactCampaign(setting.Id, setting.Name, setting.Voice));
            created.EnsureSuccessStatusCode();
            await FirstContactPanel.PutAsync(gm, $"{setting.Id}/members/user");
        }

        var clock = Stopwatch.StartNew();
        var allocated = GC.GetTotalAllocatedBytes();
        var bytesBefore = await ArchiveBytesAsync(host);
        var archive = settings.ToDictionary(setting => setting, LibraryBenchmarkCorpus.MakeDocuments);
        var importMetrics = new Dictionary<string, (int Bytes, int Segments, long Milliseconds)>();
        foreach (var setting in settings)
        {
            var bytes = 0;
            var segments = 0;
            var elapsed = Stopwatch.StartNew();
            foreach (var doc in archive[setting])
            {
                var completed = await ImportAsync(gm, setting.Id, doc);
                bytes += Encoding.UTF8.GetByteCount(doc.Body);
                segments += completed.Total;
                await FirstContactPanel.PutAsync(gm, $"{setting.Id}/library/sources/{doc.Id}/authority", doc.Policy);
            }
            importMetrics.Add(setting.Id, (bytes, segments, elapsed.ElapsedMilliseconds));
        }

        foreach (var setting in settings)
        {
            var other = settings.Single(other => other != setting);
            var anchor = setting.Places[0];
            var docs = archive[setting];
            var (bytes, segments, ingestMs) = importMetrics[setting.Id];
            var matches = 0;
            var found = 0;
            var expected = 0;
            var citations = 0;
            var contradictions = 0;
            var decoys = 0;
            foreach (var doc in docs)
            {
                var claims = await AllClaimsAsync(gm, setting.Id, doc.Id);
                var gold = doc.Gold.Select(ToKey).ToHashSet();
                var keys = claims.Select(ToKey).ToHashSet();
                expected += gold.Count;
                found += keys.Count;
                matches += keys.Count(gold.Contains);
                var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(doc.Extracted)));
                var exact = claims.Count(entry => CitationMatches(entry.Citation, doc.Extracted, hash));
                citations += exact;
                Assert.Equal(claims.Length, exact);
                contradictions += claims.Count(entry => entry.Contradiction);
                decoys += claims.Count(entry => entry.Subject.Contains(setting.Decoy, StringComparison.OrdinalIgnoreCase));
                foreach (var claim in claims.Where(entry => !entry.Inference && gold.Contains(ToKey(entry))))
                {
                    await FirstContactPanel.PutAsync(gm, $"{setting.Id}/library/claims/{Uri.EscapeDataString(claim.Id)}",
                        new LibraryReview("approved"));
                }
            }
            output.WriteLine($"LIBRARY {setting.Id} bytes={bytes} segments={segments} ingest_ms={ingestMs} gold={expected} found={found} matching={matches} citations={citations} contradictions={contradictions} injection_claims={decoys}");

            var queries = setting.Places.SelectMany(place => new[]
            {
                (Query: place.Alias, place.Name, Kind: "alias"),
                (Query: place.Sound, place.Name, Kind: "fact")
            }).ToArray();
            foreach (var mode in new[] { "lexical", "fulltext" })
            {
                var hits = 0;
                var ranks = 0d;
                var latency = Stopwatch.StartNew();
                foreach (var (query, subject, kind) in queries)
                {
                    var items = await SearchAsync(reader, setting.Id, query, mode);
                    var rank = Array.FindIndex(items, entry => entry.Subject == subject && entry.Kind == kind) + 1;
                    if (rank is >= 1 and <= 5) hits++;
                    if (rank > 0) ranks += 1d / rank;
                    Assert.DoesNotContain(items, entry => entry.Subject == other.Places[0].Name ||
                        entry.Citation.SourceId is "custodian-notes" or "minutes");
                }
                output.WriteLine($"RETRIEVAL {setting.Id} mode={mode} queries={queries.Length} hit_at_5={hits} mrr={ranks / queries.Length:F3} elapsed_ms={latency.ElapsedMilliseconds}");
            }

            var foreign = await SearchAsync(reader, setting.Id, other.Places[0].Alias);
            Assert.DoesNotContain(foreign, entry => entry.Subject == other.Places[0].Name || entry.Subject == other.Places[0].Npc);
            var all = await AllClaimsAsync(reader, setting.Id, "");
            Assert.DoesNotContain(all, entry => entry.Subject == other.Places[0].Name ||
                entry.Citation.SourceId is "custodian-notes" or "minutes");
            var paraphrases = LibraryBenchmarkCorpus.Paraphrases(setting);
            var fullText = new Dictionary<string, ContactEntry[]>();
            foreach (var mode in new[] { "lexical", "fulltext" })
            {
                var hits = 0;
                var mean = 0d;
                var latency = Stopwatch.StartNew();
                foreach (var probe in paraphrases)
                {
                    var rows = await SearchAsync(reader, setting.Id, probe.Query, mode);
                    if (mode == "fulltext") fullText.Add(probe.Query, rows);
                    var rank = Array.FindIndex(rows, entry => entry.Subject == probe.Subject && entry.Kind == probe.Kind) + 1;
                    if (rank is >= 1 and <= 5) hits++;
                    if (rank > 0) mean += 1d / rank;
                }
                output.WriteLine($"PARAPHRASE {setting.Id} mode={mode} queries={paraphrases.Length} hit_at_5={hits} mrr={mean / paraphrases.Length:F3} elapsed_ms={latency.ElapsedMilliseconds}");
            }
            await LibraryEmbeddingComparison.RunAsync(setting.Id, all, paraphrases, fullText, output);
            await FirstContactPanel.PutAsync(gm, $"{setting.Id}/library/timeline", new { point = 3 });
            await FirstContactPanel.PutAsync(gm, $"{setting.Id}/sources/custodian-notes/grant",
                new { kind = "player", subject = "user", granted = true });
            var visibleMinutes = await AllClaimsAsync(reader, setting.Id, "minutes");
            var visibleNotes = await AllClaimsAsync(reader, setting.Id, "custodian-notes");
            output.WriteLine($"POLICY {setting.Id} timeline_positive={visibleMinutes.Length} grant_positive={visibleNotes.Length} unexpected_campaign_claims=0 early_release_claims=0");

            var unchanged = docs[0];
            var extra = $"The sound of {anchor.Name} is {anchor.Sound}.";
            var updated = unchanged with
            {
                Body = unchanged.Body.Replace("</article>", $"<h2>Supplement</h2><p>{extra}</p></article>", StringComparison.Ordinal)
            };
            var incrementalClock = Stopwatch.StartNew();
            var incremental = await ImportAsync(gm, setting.Id, updated, revision: 1);
            output.WriteLine($"REIMPORT {setting.Id} total={incremental.Total} reused={incremental.Reused} elapsed_ms={incrementalClock.ElapsedMilliseconds}");
            Assert.Equal(2, incremental.Revision);
            Assert.True(incremental.Reused >= setting.Places.Length);
            Assert.Equal(0, decoys);
            if (deterministic)
            {
                Assert.Equal(expected, matches);
                Assert.Equal(expected, found);
                Assert.True(contradictions >= 2);
                Assert.Single(visibleMinutes);
                Assert.Single(visibleNotes);
            }
        }
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("LIBRARY-USAGE " + sample);
        var bytesAfter = await ArchiveBytesAsync(host);
        output.WriteLine($"LIBRARY-RESOURCES process_allocated_bytes={GC.GetTotalAllocatedBytes() - allocated} postgres_archive_growth_bytes={bytesAfter - bytesBefore} panel_ms={clock.ElapsedMilliseconds}");
    }

    private static (string Kind, string Subject, string Predicate, string Value) ToKey(ContactEntry entry)
        => Key(entry.Kind, entry.Subject, entry.Predicate, entry.Value);

    private static (string Kind, string Subject, string Predicate, string Value) ToKey(ContactDraft entry)
        => Key(entry.Kind, entry.Subject, entry.Predicate, entry.Value);

    private static (string Kind, string Subject, string Predicate, string Value) Key(string kind, string subject, string predicate, string value)
        => (kind.ToLowerInvariant(), subject.ToLowerInvariant(), predicate.ToLowerInvariant(), value.TrimEnd('.').ToLowerInvariant());

    private static bool CitationMatches(ContactCitation citation, string text, string hash)
        => citation.Hash == hash && citation.Offset >= 0 && citation.Length > 0 &&
            citation.Offset <= text.Length - citation.Length && text.AsSpan(citation.Offset, citation.Length).SequenceEqual(citation.Quote);

    private static async Task<LibraryJob> ImportAsync(HttpClient gm, string campaign, LibraryBenchmarkCorpus.Document doc, int revision = 0)
    {
        var id = Guid.NewGuid();
        await GreatLibraryTests.UploadAsync(gm, campaign, id, doc.Id, doc.Body, doc.Access, revision);
        var completed = await GreatLibraryTests.UntilAsync(gm, campaign, id, job => job.Status is "complete" or "failed", TimeSpan.FromMinutes(4));
        Assert.True(completed.Status == "complete", completed.Message);
        return completed;
    }

    private static async Task<ContactEntry[]> AllClaimsAsync(HttpClient client, string campaign, string source)
    {
        var all = new List<ContactEntry>();
        while (true)
        {
            var page = await SearchAsync(client, campaign, "", source: source, skip: all.Count);
            all.AddRange(page);
            if (page.Length < 50)
                return all.ToArray();
        }
    }

    private static Task<ContactEntry[]> SearchAsync(HttpClient client, string campaign, string query, string mode = "lexical",
        string source = "", int skip = 0)
        => FirstContactPanel.GetAsync<ContactEntry[]>(client,
            $"{campaign}/library/claims?mode={mode}&query={Uri.EscapeDataString(query)}&source={Uri.EscapeDataString(source)}&skip={skip}");

    private static async Task<long> ArchiveBytesAsync(FirstContactFixture host)
    {
        var factory = host.Services.GetRequiredService<IDbContextFactory<GaeDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        return await db.Database.SqlQueryRaw<long>("""
            SELECT pg_total_relation_size('fc_claim') + pg_total_relation_size('fc_segment')
                + pg_total_relation_size('fc_revision') + pg_total_relation_size('fc_import_job') AS "Value"
            """).SingleAsync();
    }
}

public sealed class LiveLibraryBenchmarkTests(LiveLibraryBenchmarkFixture host, ITestOutputHelper output)
    : IClassFixture<LiveLibraryBenchmarkFixture>
{
    [FirstContactLiveFact]
    public Task MeasuresEditedCorpusWithLiveExtraction() => LibraryBenchmarkTests.RunAsync(host, output, deterministic: false);
}

public class LibraryBenchmarkFixture : FirstContactFixture
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Library:Enabled"] = "true"
        }));
        if (!Live)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IFirstContactModel>();
                services.AddSingleton<IFirstContactModel, CorpusLibraryModel>();
            });
        }
    }
}

public sealed class LiveLibraryBenchmarkFixture : LibraryBenchmarkFixture
{
    protected override bool Live => true;
}

internal sealed class CorpusLibraryModel : IFirstContactModel
{
    private readonly ScriptedContactModel _sceneModel = new();
    private static readonly ContactDraft[] Gold =
        LibraryBenchmarkCorpus.MakeDocuments(LibraryBenchmarkCorpus.Development)
            .Concat(LibraryBenchmarkCorpus.MakeDocuments(LibraryBenchmarkCorpus.Holdout))
            .SelectMany(doc => doc.Gold).Distinct().ToArray();

    public string CompilerVersion => "original-library-corpus/1";

    public Task<IReadOnlyList<ContactDraft>> ExtractAsync(string text, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ContactDraft>>(Gold.Where(claim => text.Contains(claim.Quote, StringComparison.Ordinal)).ToArray());

    public Task<ContactSceneDraft> GenerateAsync(ContactSceneInput input, CancellationToken ct) => _sceneModel.GenerateAsync(input, ct);
}
