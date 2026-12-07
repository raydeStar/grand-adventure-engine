using System.Diagnostics;
using System.Net.Http.Json;
using GAE.Engine.WorldForge;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

/// <summary>Bounds live evaluation to two simultaneous first discoveries, their cosmetics and a saved return.</summary>
public sealed class SystemMalfunctionLiveTests(UnchartedLiveFixture host, ITestOutputHelper output) : IClassFixture<UnchartedLiveFixture>
{
    [SystemMalfunctionLiveFact]
    public async Task TwoContestantsDiscoverOneSetThenOpenItsPrizes()
    {
        const string c = "live-intermission", bName = "live-understudy";
        using var gm = host.CreateAdminClient(); using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(bName, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await SystemMalfunctionTests.Create(gm, c, "user", bName);
        await FirstContactPanel.ImportAsync(gm, c, "playbill", SystemMalfunctionTests.Fixture("md"), "public");
        await FirstContactPanel.PutAsync(gm, $"{c}/sources/playbill/publish/1");
        var policy = SystemMalfunctionTests.Policy();
        policy = policy with { Pools = [policy.Pools[0] with { Signal = "discovery" }] };
        await FirstContactPanel.PutAsync(gm, $"{c}/uncharted/systems/setup", new ShowSettings(0, policy));
        async Task<UnchartedResult> Play(HttpClient client, string text)
        {
            var scene = await FirstContactPanel.GetAsync<UnchartedScene>(client, $"{c}/uncharted/scene");
            return await FirstContactPanel.PostAsync<UnchartedResult>(client, $"{c}/uncharted/turns",
                new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, text));
        }
        async Task<ShowPlayerView> State(HttpClient player) => await FirstContactPanel.GetAsync<ShowPlayerView>(player, $"{c}/uncharted/systems");
        await Task.WhenAll(Play(a, "look"), Play(b, "look"));
        var timer = Stopwatch.StartNew();
        try
        {
            const string route = "Follow the rain gutter aisle";
            var outcomes = await Task.WhenAll(Play(a, route), Play(b, route));
            output.WriteLine($"Two concurrent first discoveries, wall {timer.Elapsed.TotalSeconds:F1}s.");
            Assert.All(outcomes, r => Assert.Equal("arrived", r.Outcome));
            Assert.Equal(outcomes[0].SceneId, outcomes[1].SceneId);
            foreach (var r in outcomes) output.WriteLine(r.Message);
            var first = await State(a); var second = await State(b);
            var boxA = Assert.Single(first.Boxes); var boxB = Assert.Single(second.Boxes);
            var reveals = await Task.WhenAll(Play(a, "open box " + boxA.Id), Play(b, "open box " + boxB.Id));
            Assert.All(reveals, r => Assert.Equal("Torch", r.Reveal?.Item));
            output.WriteLine("Prize receipts: " + string.Join(" / ", reveals.Select(r => r.Message)));
            await Play(a, "back");
            var revisit = Stopwatch.StartNew();
            Assert.Equal(outcomes[0].SceneId, (await Play(a, route)).SceneId);
            output.WriteLine($"Saved route revisit {revisit.Elapsed.TotalMilliseconds:F0}ms.");
            // There are two awards and two reveals in this panel. Each model response is bounded.
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            while (true)
            {
                first = await State(a); second = await State(b);
                if (new[] { first, second }.All(v => v.Notices.Count(n => !n.Shared && n.Kind is "achievement" or "reveal" &&
                    ShowCopy.Offices.Any(o => n.Title.StartsWith(o + " of ", StringComparison.Ordinal))) == 2)) break;
                await Task.Delay(500, deadline.Token);
            }
            foreach (var v in new[] { first, second }) foreach (var n in v.Notices.Where(n => n.Kind is "achievement" or "reveal"))
                output.WriteLine($"{n.Kind}: {n.Title} · {n.Body}");
            var evidence = Assert.Single(first.Achievements).Evidence;
            var editions = await FirstContactPanel.GetAsync<ShowEditorial[]>(gm, $"{c}/uncharted/systems/editions");
            var draft = Assert.Single(editions, e => e.Kind == "achievement" && e.Evidence == evidence);
            await FirstContactPanel.PutAsync(gm, $"{c}/uncharted/systems/editions/{draft.Id}/true");
            var published = await State(a);
            Assert.Equal(draft.Title, Assert.Single(published.Achievements).Title);
            Assert.Equal(first.Boxes.ToArray(), published.Boxes.ToArray());
            Assert.DoesNotContain((await State(b)).Notices, n => n.Id == draft.Id);
            output.WriteLine($"Producer approved: {draft.Title} · {draft.Description}");
        }
        finally
        {
            foreach (var sample in host.Usage.Samples) output.WriteLine(sample);
        }
    }
}

public sealed class SystemMalfunctionLiveFactAttribute : FactAttribute
{
    public SystemMalfunctionLiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_SYSTEM_MALFUNCTION_LIVE") != "1" ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase))
            Skip = "Opt in to the two-player live Codex OAuth demonstration.";
    }
}
