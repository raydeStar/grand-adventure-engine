using System.Diagnostics;
using System.Net.Http.Json;
using GAE.Engine.WorldForge;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

internal static class LibraryEmbeddingComparison
{
    private sealed record EmbeddingResponse(EmbeddingRow[] Data);
    private sealed record EmbeddingRow(int Index, float[] Embedding);

    internal static async Task RunAsync(string corpus, ContactEntry[] eligible, LibraryBenchmarkCorpus.Lookup[] probes,
        IReadOnlyDictionary<string, ContactEntry[]> fullText, ITestOutputHelper output)
    {
        var endpoint = Environment.GetEnvironmentVariable("GAE_LIBRARY_EMBED_ENDPOINT");
        var model = Environment.GetEnvironmentVariable("GAE_LIBRARY_EMBED_MODEL");
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(model))
            return;
        Assert.True(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.IsLoopback &&
            uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0, "Use a local embedding endpoint for this evaluation.");
        if (eligible.Length == 0)
            return;

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(90) };
        var build = Stopwatch.StartNew();
        var documentVectors = await EmbedAsync(eligible.Select(entry =>
            $"search_document: {entry.Subject} {entry.Predicate} {entry.Value}. {entry.Citation.Quote}").ToArray());
        var buildMs = build.ElapsedMilliseconds;
        var queryTimer = Stopwatch.StartNew();
        var queryVectors = await EmbedAsync(probes.Select(probe => "search_query: " + probe.Query).ToArray());
        var queryMs = queryTimer.ElapsedMilliseconds;
        var semantic = new int[probes.Length];
        var hybrid = new int[probes.Length];
        var rankTimer = Stopwatch.StartNew();
        for (var index = 0; index < probes.Length; index++)
        {
            var vector = queryVectors[index];
            var ranked = eligible.Select((entry, position) => (Entry: entry, Score: Cosine(documentVectors[position], vector)))
                .OrderByDescending(row => row.Score).ThenBy(row => row.Entry.Id, StringComparer.Ordinal)
                .Select(row => row.Entry).ToArray();
            var lexicalRanks = fullText[probes[index].Query].Select((entry, rank) => (entry.Id, Rank: rank + 1))
                .ToDictionary(row => row.Id, row => row.Rank);
            var combined = ranked.Select((entry, rank) => (Entry: entry, Score: 1d / (61 + rank) +
                    (lexicalRanks.TryGetValue(entry.Id, out var fullTextRank) ? 1d / (60 + fullTextRank) : 0)))
                .OrderByDescending(row => row.Score).ThenBy(row => row.Entry.Id, StringComparer.Ordinal)
                .Select(row => row.Entry).ToArray();
            semantic[index] = Array.FindIndex(ranked, MatchesProbe) + 1;
            hybrid[index] = Array.FindIndex(combined, MatchesProbe) + 1;

            bool MatchesProbe(ContactEntry entry) => entry.Subject == probes[index].Subject && entry.Kind == probes[index].Kind;
        }

        foreach (var (method, ranks) in new[] { ("embedding", semantic), ("hybrid", hybrid) })
        {
            var hits = ranks.Count(rank => rank is >= 1 and <= 5);
            var meanReciprocalRank = ranks.Average(rank => rank > 0 ? 1d / rank : 0);
            output.WriteLine($"PARAPHRASE {corpus} mode={method} queries={probes.Length} hit_at_5={hits} mrr={meanReciprocalRank:F3}");
        }
        output.WriteLine($"EMBEDDING {corpus} model={model} claims={eligible.Length} documents_ms={buildMs} queries_ms={queryMs} both_rankers_ms={rankTimer.ElapsedMilliseconds} dimensions={queryVectors[0].Length}");

        async Task<float[][]> EmbedAsync(string[] texts)
        {
            using var response = await client.PostAsJsonAsync(uri, new { model, input = texts });
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<EmbeddingResponse>();
            var rows = Assert.IsType<EmbeddingResponse>(payload).Data.OrderBy(row => row.Index).ToArray();
            Assert.Equal(Enumerable.Range(0, texts.Length), rows.Select(row => row.Index));
            return rows.Select(row => row.Embedding).ToArray();
        }
    }

    private static double Cosine(float[] vector, float[] query)
    {
        Assert.Equal(vector.Length, query.Length);
        double dot = 0, vectorNorm = 0, queryNorm = 0;
        for (var index = 0; index < vector.Length; index++)
        {
            dot += (double)vector[index] * query[index];
            vectorNorm += (double)vector[index] * vector[index];
            queryNorm += (double)query[index] * query[index];
        }
        return dot / Math.Sqrt(vectorNorm * queryNorm);
    }
}
