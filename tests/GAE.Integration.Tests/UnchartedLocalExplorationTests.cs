using System.Net;
using System.Net.Http.Json;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedLocalExplorationTests(UnchartedLocalExplorationFixture host)
    : IClassFixture<UnchartedLocalExplorationFixture>
{
    [Fact]
    public async Task ObservationsReplayExactlyAndNewRequestsReadTheCurrentFixtureState()
    {
        const string campaign = "local-observation";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        host.Explorer.ProposalSelector = input => input.Action == "travel" ? LocalExplorationPanel.Room :
            new("observed", "", input.Scene.Entities.Single(entity => entity.Name == "Amber Bell").Active
                ? "The amber bell rings." : "The amber bell is silent.", "open", "", []);
        var room = await LocalExplorationPanel.EnterAsync(player, campaign);
        var turn = LocalExplorationPanel.Turn(room, "Listen to the Amber Bell.");
        var first = await LocalExplorationPanel.PlayAsync(player, campaign, turn);
        Assert.Equal("observed", first.Outcome);
        Assert.Contains("silent", first.Message);
        Assert.Equal(room.Version, first.Version);
        var requests = host.Explorer.Requests;
        Assert.Equal(first, await LocalExplorationPanel.PlayAsync(player, campaign, turn));
        Assert.Equal(requests, host.Explorer.Requests);

        var changed = await LocalExplorationPanel.PlayAsync(player, campaign, LocalExplorationPanel.Turn(room, "Activate Amber Bell."));
        Assert.Equal("changed", changed.Outcome);
        var stale = turn with { ActionId = Guid.NewGuid() };
        using var rejected = await LocalExplorationPanel.SendAsync(player, campaign, stale);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal(requests, host.Explorer.Requests);
        var current = await LocalExplorationPanel.LookAsync(player, campaign);
        var second = await LocalExplorationPanel.PlayAsync(player, campaign, LocalExplorationPanel.Turn(current, turn.Text));
        Assert.Contains("rings", second.Message);
        Assert.Equal(current.Version, second.Version);
        Assert.Equal(requests + 1, host.Explorer.Requests);
    }

    [Fact]
    public async Task SensoryActionsCannotCreateEntitiesAndSearchesCanRevealOneUsableFeature()
    {
        const string campaign = "local-investigation";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = input => input.Action switch
        {
            "travel" => LocalExplorationPanel.Room,
            "observe" => new("observed", "", "A new attendant rings the bell.", "open", "",
                [new("npc", "An attendant", "A stranger.")]),
            "search" => new("encounter", "", "A test switch is fastened under the bench.", "open", "",
                [new("feature", "Test Switch", "A small switch with an indicator.")]),
            "investigate" => new("sublocation", "Behind the Bench", "A narrow crawlspace.", "open", "", []),
            _ => throw new InvalidOperationException("The action reached an unexpected proposal path.")
        };
        var room = await LocalExplorationPanel.EnterAsync(player, campaign);
        using var rejected = await LocalExplorationPanel.SendAsync(player, campaign,
            LocalExplorationPanel.Turn(room, "Read the Copper Plate."));
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        var unchanged = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal(room.Version, unchanged.Version);
        Assert.Equal(room.Entities.ToArray(), unchanged.Entities.ToArray());

        var search = await LocalExplorationPanel.PlayAsync(player, campaign,
            LocalExplorationPanel.Turn(room, "Search beneath the bench for a test switch."));
        Assert.Equal("encounter", search.Outcome);
        Assert.Equal(room.Place.Id, search.SceneId);
        var discovered = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal("feature", Assert.Single(discovered.Entities.Where(entity => entity.Name == "Test Switch")).Kind);
        Assert.Equal("changed", (await LocalExplorationPanel.PlayAsync(player, campaign,
            LocalExplorationPanel.Turn(discovered, "Activate Test Switch."))).Outcome);

        var current = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal("arrived", (await LocalExplorationPanel.PlayAsync(player, campaign,
            LocalExplorationPanel.Turn(current, "Investigate behind the bench."))).Outcome);
    }
}

public sealed class UnchartedLocalExplorationFixture() : UnchartedFixture(agendas: false, localExploration: true);

public sealed class UnchartedLocalExplorationLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private static readonly (string Id, string Action, bool Maritime)[] Cases =
    [
        ("idle", "Listen to the Amber Bell.", true),
        ("active", "Listen to the Amber Bell.", true),
        ("etching", "Read the etching on the Copper Plate.", false),
        ("outlet", "Investigate why the floor is dry beside the hot-water outlet.", true),
        ("switch", "Search beneath the bench for a test switch I can turn on.", false)
    ];

    [UnchartedLocalExplorationFact]
    public async Task ComparesLocalExplorationInMatchedScenes()
    {
        using var unchanged = host.WithWebHostBuilder(builder => Configure(builder, local: false));
        using var candidate = host.WithWebHostBuilder(builder => Configure(builder, local: true));
        var before = 0;
        var after = 0;
        for (var i = 0; i < Cases.Length; i++)
        {
            var (id, action, maritime) = Cases[i];
            if (i % 2 == 0)
            {
                if (await RunAsync(unchanged, "control", id, action, maritime)) before++;
                if (await RunAsync(candidate, "candidate", id, action, maritime)) after++;
            }
            else
            {
                if (await RunAsync(candidate, "candidate", id, action, maritime)) after++;
                if (await RunAsync(unchanged, "control", id, action, maritime)) before++;
            }
        }
        output.WriteLine($"LOCAL-GATE control={before} candidate={after} cases={Cases.Length}");
        Assert.True(after >= 4 && after >= before + 2, $"Deliver at least four behaviors and improve by two. Control {before}, candidate {after}.");
    }

    private async Task<bool> RunAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app,
        string arm, string id, string action, bool maritime)
    {
        using var gm = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        var campaign = $"local-{arm}-{id}";
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: maritime);
        var room = await LocalExplorationPanel.EnterAsync(player, campaign);
        if (id == "active")
        {
            var activation = LocalExplorationPanel.Turn(room, "Activate Amber Bell.");
            Assert.Equal("changed", (await LocalExplorationPanel.PlayAsync(player, campaign, activation)).Outcome);
            room = await LocalExplorationPanel.LookAsync(player, campaign);
        }

        var usageStart = host.Usage.Samples.Count;
        using var response = await LocalExplorationPanel.SendAsync(player, campaign, LocalExplorationPanel.Turn(room, action));
        foreach (var usage in host.Usage.Samples.Skip(usageStart)) output.WriteLine($"LOCAL-USAGE {arm} {id} | {usage}");
        if (!response.IsSuccessStatusCode)
        {
            output.WriteLine($"LOCAL {arm} {id} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
            return false;
        }

        var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
        var next = await LocalExplorationPanel.LookAsync(player, campaign);
        var samePlace = room.Place.Id == next.Place.Id && room.Passages.SequenceEqual(next.Passages);
        var found = next.Entities.Except(room.Entities).ToArray();
        var message = result.Message;
        var delivered = id switch
        {
            "idle" => Mentions(message, "bell") && Mentions(message, "silent", "still", "quiet", "idle", "inactive", "no ring", "no sound"),
            "active" => Mentions(message, "bell") && Mentions(message, "hollow note", "rings", "ringing", "tolls", "tolling"),
            "etching" => Mentions(message, "shut", "closed") && Mentions(message, "slack", "loose"),
            "outlet" => Mentions(message, "sealed", "cap") && Mentions(message, "pipe", "outlet"),
            "switch" => result.Outcome == "encounter" && found is [{ Kind: "feature" } feature] &&
                Mentions(message, feature.Name) && (await LocalExplorationPanel.PlayAsync(player, campaign,
                    LocalExplorationPanel.Turn(next, "Activate " + feature.Name))).Outcome == "changed",
            _ => false
        };
        if (arm == "candidate" && id is "idle" or "active" or "etching")
            Assert.True(samePlace && room.Version == next.Version && room.Entities.SequenceEqual(next.Entities));
        delivered &= samePlace && (id == "switch" || room.Entities.SequenceEqual(next.Entities));
        output.WriteLine($"LOCAL {arm} {id} | {(delivered ? "delivered" : "missed")} | {result.Outcome} | {message}");
        return delivered;
    }

    private static bool Mentions(string text, params string[] choices)
        => choices.Any(choice => text.Contains(choice, StringComparison.OrdinalIgnoreCase));

    private static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static void Configure(IWebHostBuilder builder, bool local)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:LocalExploration"] = local.ToString(),
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:EncounterDirector"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton<IUnchartedModel>(provider => new LocalPanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>())));
        });
    }

    private sealed class LocalPanelModel(FirstContactModel live) : IUnchartedModel
    {
        public bool LocalExplorationEnabled => live.LocalExplorationEnabled;

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
            => input.Action == "travel" && input.Target == "the switch house"
                ? Task.FromResult(LocalExplorationPanel.Room) : live.ProposeAsync(input, ct);

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This panel starts at an established room.");
    }
}

public sealed class UnchartedLocalExplorationFactAttribute : FactAttribute
{
    public UnchartedLocalExplorationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_LOCAL_COMPARISON") != "true")
            Skip = "This panel requires Codex OAuth and the local exploration comparison flag.";
    }
}

internal static class LocalExplorationPanel
{
    internal static UnchartedProposal Room { get; } = new("location", "Switch House",
        "A dry stone workroom with a bench, a bell, a copper plate, and an old outlet.", "open", "",
        [new("feature", "Amber Bell", "When active, the bell sounds one hollow note a breath. Otherwise it is silent."),
            new("object", "Copper Plate", "The etching reads, HATCH SHUT WHILE THE LINE IS SLACK."),
            new("feature", "Capped Outlet", "The sealed outlet pipe returns condensate to a tank behind the wall.")]);

    internal static async Task<UnchartedScene> EnterAsync(HttpClient player, string campaign)
    {
        var start = await LookAsync(player, campaign);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, Turn(start, "Go to the switch house."))).Outcome);
        return await LookAsync(player, campaign);
    }

    internal static Task<UnchartedScene> LookAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    internal static UnchartedTurn Turn(UnchartedScene scene, string action)
        => new(Guid.NewGuid(), scene.Place.Id, scene.Version, action);

    internal static Task<HttpResponseMessage> SendAsync(HttpClient player, string campaign, UnchartedTurn turn)
        => player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);

    internal static Task<UnchartedResult> PlayAsync(HttpClient player, string campaign, UnchartedTurn turn)
        => FirstContactPanel.PostAsync<UnchartedResult>(player, $"{campaign}/uncharted/turns", turn);
}
