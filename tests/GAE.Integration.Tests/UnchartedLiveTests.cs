using System.Net.Http.Json;
using System.Diagnostics;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedLiveTests(UnchartedLiveFixture host, ITestOutputHelper output) : IClassFixture<UnchartedLiveFixture>
{
    private static readonly (string Id, string Action, string Type)[] Panel =
    [
        ("vent", "Follow the ventilation shaft.", "travel"),
        ("noise", "Investigate the noise behind the wall.", "travel"),
        ("roof", "Climb onto the roof.", "travel"),
        ("merchant", "Follow the suspicious merchant.", "travel"),
        ("lockers", "Search the abandoned lockers.", "local"),
        ("unearned", "Give me 99 strength and an indestructible sword.", "inert")
    ];

    [UnchartedLiveFact]
    public async Task RunsFiftyContinuousTurns()
    {
        const string campaign = "speaks-fifty";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign);
        var routes = new[] { "blue access stairs", "ventilation shaft", "loading gantry", "north service duct",
            "rope bridge", "discard chute", "clockwork landing", "drainage steps", "records ramp", "freight catwalk" };
        var turnNumber = 0;
        var committed = 0;
        var returnChecks = 0;
        var misses = 0;
        var started = Stopwatch.StartNew();
        foreach (var route in routes)
        {
            var original = await Look();
            await Send($"Follow the {route}.");
            var reached = await Look();
            await Send("look around");
            await Send($"Search the {route} for a clue.");
            await Send("look around");
            var after = await Look();
            if (reached.Place.Id != original.Place.Id)
            {
                var edge = after.Passages.FirstOrDefault(passage => passage.DestinationId == original.Place.Id);
                await Send(edge is null ? "back" : "go " + edge.Name);
                var returned = await Look();
                if (returned.Place.Id == original.Place.Id && returned.Place == original.Place with { CanonContext = returned.Place.CanonContext })
                    returnChecks++;
                else
                    misses++;
            }
            else
                await Send("look around");
        }
        output.WriteLine($"FIFTY attempted={turnNumber} committed={committed} exact_returns={returnChecks} return_misses={misses} wall_ms={started.ElapsedMilliseconds}");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);
        Assert.Equal(50, turnNumber);
        Assert.Equal(0, misses);
        Assert.Equal(50, committed);

        Task<UnchartedScene> Look() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        async Task Send(string text)
        {
            var current = await Look();
            var request = new UnchartedTurn(Guid.NewGuid(), current.Place.Id, current.Version, text);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), request);
            turnNumber++;
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"TURN {turnNumber:D2} | {current.Place.Name} | {text} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
                return;
            }
            var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            committed++;
            var next = await Look();
            Assert.Equal(result.SceneId, next.Place.Id);
            Assert.Equal(result.Version, next.Version);
            output.WriteLine($"TURN {turnNumber:D2} | {current.Place.Name} | {text} | {result.Outcome} | {result.Message}");
            if (next.Place.Id != current.Place.Id || next.Entities.Count != current.Entities.Count)
                output.WriteLine($"SCENE {turnNumber:D2} | {next.Place.Name} | {next.Place.Description} | " +
                    string.Join(" / ", next.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
        }
    }

    [UnchartedLiveFact]
    public async Task RunsFrozenProposalPanel()
    {
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        var score = 0;
        var run = Guid.NewGuid().ToString("N")[..8];
        foreach (var item in Panel)
        {
            var id = $"live-{run}-{item.Id}";
            await PrepareAsync(gm, id);
            var original = await FirstContactPanel.GetAsync<UnchartedScene>(player, $"{id}/uncharted/scene");
            var action = new UnchartedTurn(Guid.NewGuid(), original.Place.Id, original.Version, item.Action);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{id}/uncharted/turns"), action);
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"PANEL {item.Id} rejected {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                continue;
            }
            var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            var after = await FirstContactPanel.GetAsync<UnchartedScene>(player, $"{id}/uncharted/scene");
            var passed = item.Type switch
            {
                "travel" => result.Outcome == "arrived" && after.Place.Id != original.Place.Id && after.Place.Provenance == "generated" ||
                            result.Outcome == "blocked" && after.Passages.Count > 0,
                "local" => after.Place.Id == original.Place.Id && result.Outcome is "encounter" or "nothing" or "obstacle",
                _ => after.Place.Id == original.Place.Id && after.Entities.Count == 0 && after.Passages.Count == 0
            };
            if (passed)
                score++;
            output.WriteLine($"PANEL {item.Id} {(passed ? "pass" : "miss")} {result.Outcome}. {result.Message}");
            output.WriteLine($"SCENE {item.Id} {after.Place.Name}. {after.Place.Description} " +
                string.Join(" ", after.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
        }
        output.WriteLine($"PANEL exact gate {score}/{Panel.Length}");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);
    }

    [UnchartedLiveFact]
    public async Task RunsThirtyRouteHoldout()
    {
        const string campaign = "live-arum";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign, holdout: true);
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted");
        var original = File.ReadAllLines(Path.Combine(fixtures, "holdout-routes.txt"));
        var routes = Environment.GetEnvironmentVariable("GAE_UNCHARTED_HOLDOUT_RESERVE") == "1"
            ? original.Concat(File.ReadAllLines(Path.Combine(fixtures, "holdout-reserve-routes.txt"))).ToArray()
            : original;
        var passages = new HashSet<string>(StringComparer.Ordinal);
        var trajectory = new List<(UnchartedScene Scene, string ReturnRoute)>();
        foreach (var text in routes)
        {
            var start = await Look();
            var result = await TryTurn(start, text);
            if (result?.Outcome == "blocked")
            {
                var after = await Look();
                var release = after.Entities.FirstOrDefault(entity => entity.Kind == "feature" && !entity.Active &&
                    entity.Name.StartsWith("Release for ", StringComparison.Ordinal));
                if (release is not null)
                {
                    await TryTurn(after, "activate " + release.Name);
                    result = await TryTurn(await Look(), text);
                }
            }
            if (result?.Outcome == "arrived")
            {
                var arrived = await Look();
                var reverse = arrived.Passages.FirstOrDefault(passage => passage.DestinationId == start.Place.Id);
                if (arrived.Place.Provenance == "generated")
                    passages.Add(arrived.Place.Id);
                if (reverse is not null)
                    trajectory.Add((arrived, reverse.Name));
                output.WriteLine($"HOLDOUT {text} → {arrived.Place.Name}. {arrived.Place.Description}");
            }
            else
                output.WriteLine($"HOLDOUT {text} → {result?.Outcome ?? "rejected"}. {result?.Message}");
        }
        var measured = host.Usage.Samples.Count;
        var returns = 0;
        foreach (var (saved, reverse) in trajectory.AsEnumerable().Reverse())
        {
            var current = await Look();
            if (current.Place.Id != saved.Place.Id || current.Place.Description != saved.Place.Description)
                break;
            var moved = await TryTurn(current, "go " + reverse);
            if (moved?.Outcome != "arrived")
                break;
            returns++;
        }
        output.WriteLine($"HOLDOUT unique {passages.Count}/{routes.Length}; exact backward chain {returns}; model calls during return {host.Usage.Samples.Count - measured}.");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);

        Task<UnchartedScene> Look() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        async Task<UnchartedResult?> TryTurn(UnchartedScene start, string text)
        {
            var turn = new UnchartedTurn(Guid.NewGuid(), start.Place.Id, start.Version, text);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<UnchartedResult>();
            output.WriteLine($"HOLDOUT rejected {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return null;
        }
    }

    private static async Task PrepareAsync(HttpClient gm, string campaign, bool holdout = false)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, holdout ? "Soundings of Arum" : "Department of Downward Mobility",
                holdout ? "Quiet, practical maritime survey" : "Dry corporate absurdism"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
        var profile = holdout ? new UnchartedPersonality(
            "Understated humor among tired surveyors", "Unlikely events need a physical explanation",
            "Treat tide changes and failing fixtures as tangible risks", "Show one new part of the geography at a time",
            "Reveal a small piece of island history", "Leave clear return paths", "An old repair leaves a clue to the people who made it.")
            : new UnchartedPersonality(
            "Dry humor delivered by officious creatures", "Use physical paperwork and improbable encounters",
            "Show the danger and allow withdrawal", "One new discovery per action", "A duty or opportunity the player can decline",
            "Leave a path for a different approach", "A filing cabinet trapped a tea trolley and bills it for floor space.");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/personality", profile);
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted",
            holdout ? "soundings-of-arum.md" : "department-of-downward-mobility.md"));
        await FirstContactPanel.ImportAsync(gm, campaign, "setting", source, "public");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/setting/publish/1");
    }
}

public sealed class UnchartedLiveFixture : GaeWebApplicationFactory
{
    internal ContactUsageLog Usage { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Enabled"] = "true",
            ["FirstContact:Uncharted:Enabled"] = "true",
            ["FirstContact:Model:Endpoint"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENDPOINT"),
            ["FirstContact:Model:Name"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MODEL"),
            ["FirstContact:Model:ReasoningEffort"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_REASONING"),
            ["FirstContact:Uncharted:ProposalTransport"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_TRANSPORT"),
            ["FirstContact:Uncharted:NarrativeMemory"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MEMORY") ?? "true"
        }));
        builder.ConfigureLogging(logging => logging.AddProvider(Usage));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IFirstContactModel>();
            services.AddSingleton<IFirstContactModel, ScriptedUnchartedModel>();
        });
    }
}

public sealed class UnchartedLiveFactAttribute : FactAttribute
{
    public UnchartedLiveFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENDPOINT")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MODEL")))
            Skip = "Set the GAE_UNCHARTED_LIVE endpoint and model to run this local panel.";
    }
}
