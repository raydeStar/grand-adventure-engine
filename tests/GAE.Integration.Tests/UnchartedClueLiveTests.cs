using System.Net.Http.Json;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedClueLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private sealed record SearchCase(string Id, bool Maritime, string Resident, string Expertise, string Store, string Search);

    private static readonly SearchCase[] Cases =
    [
        new("dispatch", false, "Clerk Merrow", "Merrow ran the canceled-delivery desk. A sideways red stroke redirected a delivery to the kitchen hoist.",
            "Shelves hold abandoned dispatch packets from the week the kitchen hoist stopped taking deliveries.",
            "search the canceled dispatch packets for a routing mark"),
        new("witness", false, "Examiner Sable", "Sable supervised the witness queue. Witness numbers are written backwards on hearings moved outdoors.",
            "The appeals bench was cleared into this room and old witness slips lie beneath it.",
            "search beneath the appeals bench for the displaced witness slip"),
        new("tide", true, "Reader Lark", "Lark inspected the spring crossing. Two deep notches mark the tides that overtopped the lower steps.",
            "The old tide equipment rests in this room. A detached gauge strip sits with the discarded repair fittings.",
            "search the discarded gauge fittings for a mark of the high tide"),
        new("kiln", true, "Potter Isen", "Isen supplied the last kiln crew. Three clay thumbprints mark supports reserved for their final load.",
            "Surveyors stored fragments from the kiln here. One box holds the supports used in the last firing.",
            "search the old kiln supports for evidence of the last firing")
    ];

    private static readonly SearchCase[] RouteCases =
    [
        new("night-counter", false, "Night Clerk Pel", "Pel carried the overnight dockets and watched the transfer stamp change from a rectangle to a crescent.",
            "A drawer contains overnight dockets from before and after the transfer stamp changed.", "search the docket drawer for the changed transfer mark"),
        new("boiler-audit", false, "Gasket Inspector Nell", "Nell witnessed a boiler inspection. Two diagonal perforations marked the check done while the boiler cooled.",
            "A bench holds torn boiler checks. Several still show their perforations.", "search the boiler slips for evidence of the cooling inspection"),
        new("spare-lamps", true, "Lamplighter Edda", "Edda collected hand lamps. An upward nick on the buckle marked the lamp moved to the higher ledge during a storm.",
            "The store contains old lamp straps and buckles from the move to the higher ledge.", "search the lamp straps for a sign of the storm relocation"),
        new("drift-net", true, "Netmender Ruven", "Ruven salvaged the drift nets. A double square knot on a float records the net that tore at the eastern rocks.",
            "Discarded floats from the torn nets fill a box, with parts of the knots still attached.", "search the old floats for evidence of the tear at the eastern rocks")
    ];

    [UnchartedClueFact]
    public async Task ComparesCluesThatCanBeShownToAKnownResident()
    {
        using var control = host.WithWebHostBuilder(builder => Configure(builder, enabled: false));
        using var candidate = host.WithWebHostBuilder(builder => Configure(builder, enabled: true));
        var before = 0;
        var after = 0;
        for (var i = 0; i < Cases.Length; i++)
        {
            var test = Cases[i];
            if (i % 2 == 0)
            {
                if (await RunAsync(control, "control", test)) before++;
                if (await RunAsync(candidate, "candidate", test)) after++;
            }
            else
            {
                if (await RunAsync(candidate, "candidate", test)) after++;
                if (await RunAsync(control, "control", test)) before++;
            }
        }
        output.WriteLine($"CLUE-GATE control={before} candidate={after} cases={Cases.Length}");
        Assert.Equal(0, before);
        Assert.True(after >= 3, $"Deliver at least three follow-up interpretations. Candidate {after}/{Cases.Length}.");
    }

    [UnchartedClueRouteFact]
    public async Task ComparesReachableClueFollowUps()
    {
        using var control = host.WithWebHostBuilder(builder => Configure(builder, enabled: true));
        using var candidate = host.WithWebHostBuilder(builder => Configure(builder, enabled: true, routeAware: true));
        var observed = new List<(string Arm, string Outcome)>();
        for (var index = 0; index < RouteCases.Length; index++)
        {
            var pair = index % 2 == 0 ? new[] { ("control", control), ("candidate", candidate) }
                : new[] { ("candidate", candidate), ("control", control) };
            foreach (var (arm, app) in pair)
                observed.Add((arm, await RunRouteCaseAsync(app, arm, RouteCases[index])));
        }

        var candidateCompleted = observed.Count(result => result is ("candidate", "confirmed"));
        var controlCompleted = observed.Count(result => result is ("control", "confirmed"));
        var controlStranded = observed.Count(result => result is ("control", "stranded"));
        var candidateStranded = observed.Count(result => result is ("candidate", "stranded"));
        output.WriteLine($"ROUTE-GATE control_completed={controlCompleted} candidate_completed={candidateCompleted} control_stranded={controlStranded} candidate_stranded={candidateStranded}");
        Assert.True(candidateCompleted >= 3, $"Expected at least three reachable consultations, observed {candidateCompleted}.");
        Assert.Equal(0, candidateStranded);
        Assert.DoesNotContain(observed, item => item is ("candidate", "rejected"));
    }

    private async Task<string> RunRouteCaseAsync(WebApplicationFactory<Program> app, string arm, SearchCase test)
    {
        using var gm = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        var campaign = $"clue-route-{arm}-{test.Id}";
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: test.Maritime);
        const string director = "Chief Registrar Talwick";
        app.Services.GetRequiredService<CluePanelModel>().SelectSetup = target => target == "director office"
            ? new("location", "Director Office", "The director keeps the full collection of ledgers in this office.", "control", "",
                [new("npc", director, $"Talwick compiled and personally verified these official records. {test.Expertise}")])
            : UnchartedCluePanel.Setup(target, new("npc", test.Resident, test.Expertise), "A witness stores working papers here.", test.Store);

        var archive = await PlayAsync(player, campaign, "go survey archive");
        Assert.Equal("arrived", archive.Outcome);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("blocked", (await PlayAsync(player, campaign, "go director office")).Outcome);
        Assert.Equal("changed", (await PlayAsync(player, campaign, "activate Release for director office")).Outcome);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go director office")).Outcome);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("changed", (await PlayAsync(player, campaign, "deactivate Release for director office")).Outcome);
        var store = await PlayAsync(player, campaign, "go store room");
        Assert.Equal("arrived", store.Outcome);

        var usageStart = host.Usage.Samples.Count;
        using var search = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), store.SceneId, store.Version, test.Search));
        foreach (var usage in host.Usage.Samples.Skip(usageStart)) output.WriteLine($"ROUTE-USAGE {arm} {test.Id} | {usage}");
        Assert.Equal(usageStart + 1, host.Usage.Samples.Count);
        if (!search.IsSuccessStatusCode)
            return Record("rejected", await search.Content.ReadAsStringAsync());

        var found = (await search.Content.ReadFromJsonAsync<UnchartedResult>())!;
        var current = await LookAsync(player, campaign);
        Assert.Equal(store.SceneId, current.Place.Id);
        if (current.FollowUps is not { Count: 1 } clues)
            return Record("missed", found.Message);

        var clue = clues[0];
        if (arm == "candidate")
            Assert.Equal(current.Passages.Single(passage => passage.DestinationId is not null).Name, clue.NextPassage);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, clue.NextPassage is { } first ? "go " + first : "back")).Outcome);
        var junction = await LookAsync(player, campaign);
        var remaining = Assert.Single(junction.FollowUps!);
        var visit = await PlayAsync(player, campaign, remaining.NextPassage is { } next ? "go " + next
            : clue.Resident == director ? "go director office" : "go survey archive");
        if (visit.Outcome == "blocked")
        {
            Assert.Equal(store.SceneId, (await PlayAsync(player, campaign, "go store room")).SceneId);
            Assert.Equal(usageStart + 1, host.Usage.Samples.Count);
            return Record("stranded", $"{clue.Resident} | {found.Message}");
        }

        Assert.Equal(archive.SceneId, visit.SceneId);
        var confirmation = await PlayAsync(player, campaign, clue.Command);
        Assert.Equal("encounter", confirmation.Outcome);
        Assert.True(Assert.Single((await LookAsync(player, campaign)).FollowUps!).Confirmed);
        await PlayAsync(player, campaign, "back");
        Assert.Equal(store.SceneId, (await PlayAsync(player, campaign, "go store room")).SceneId);
        Assert.Equal(usageStart + 1, host.Usage.Samples.Count);
        return Record("confirmed", $"{found.Message} | {confirmation.Message}");

        string Record(string outcome, string text)
        {
            output.WriteLine($"ROUTE {arm} {test.Id} | {outcome} | {text}");
            return outcome;
        }
    }

    private async Task<bool> RunAsync(WebApplicationFactory<Program> app, string arm, SearchCase test)
    {
        using var gm = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        var campaign = $"clue-{arm}-{test.Id}";
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: test.Maritime);
        app.Services.GetRequiredService<CluePanelModel>().SelectSetup = target => UnchartedCluePanel.Setup(target,
            new("npc", test.Resident, test.Expertise), "A resident keeps the local records here.", test.Store);
        var archive = await PlayAsync(player, campaign, "go survey archive");
        Assert.Equal("arrived", archive.Outcome);
        var store = await PlayAsync(player, campaign, "go store room");
        Assert.Equal("arrived", store.Outcome);
        var uses = host.Usage.Samples.Count;
        var scene = await LookAsync(player, campaign);
        using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, test.Search));
        foreach (var usage in host.Usage.Samples.Skip(uses)) output.WriteLine($"CLUE-USAGE {arm} {test.Id} | {usage}");
        if (!response.IsSuccessStatusCode)
        {
            output.WriteLine($"CLUE {arm} {test.Id} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
            return false;
        }

        Assert.Equal(uses + 1, host.Usage.Samples.Count);
        var search = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
        var discovered = await LookAsync(player, campaign);
        Assert.Equal(store.SceneId, discovered.Place.Id);
        if (discovered.FollowUps is not { Count: 1 } clues)
        {
            output.WriteLine($"CLUE {arm} {test.Id} | missed | {search.Message}");
            return false;
        }

        var clue = clues[0];
        var artifact = Assert.Single(discovered.Entities, item => item.Name == clue.Artifact);
        Assert.Equal("object", artifact.Kind);
        Assert.Equal(test.Resident, clue.Resident);
        Assert.False(clue.Here);
        Assert.Equal(archive.SceneId, (await PlayAsync(player, campaign, "back")).SceneId);
        var option = Assert.Single((await LookAsync(player, campaign)).FollowUps!);
        Assert.True(option is { Here: true, Confirmed: false });
        var result = await PlayAsync(player, campaign, option.Command);
        Assert.Equal(uses + 1, host.Usage.Samples.Count);
        Assert.Equal(archive.SceneId, result.SceneId);
        Assert.Null(result.Check);
        var delivered = result.Outcome == "encounter" && (await LookAsync(player, campaign)).FollowUps is [{ Confirmed: true }];
        output.WriteLine($"CLUE {arm} {test.Id} | {(delivered ? "delivered" : "missed")} | {search.Message} | {artifact.Description} | {result.Message}");
        return delivered;
    }

    private static void Configure(IWebHostBuilder builder, bool enabled, bool routeAware = false)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:ClueFollowUps"] = enabled.ToString(),
            ["FirstContact:Uncharted:RouteAwareClues"] = routeAware.ToString(),
            ["FirstContact:Uncharted:ProposalTransport"] = "schema",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:EncounterDirector"] = "false",
            ["FirstContact:Uncharted:LocalExploration"] = "false",
            ["FirstContact:Uncharted:ConsequentialPassages"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton(provider => new CluePanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>())));
            services.AddSingleton<IUnchartedModel>(provider => provider.GetRequiredService<CluePanelModel>());
        });
    }

    private sealed class CluePanelModel(FirstContactModel live) : IUnchartedModel
    {
        internal Func<string, UnchartedProposal>? SelectSetup { get; set; }
        public bool ClueFollowUpsEnabled => live.ClueFollowUpsEnabled;
        public bool RouteAwareCluesEnabled => live.RouteAwareCluesEnabled;

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
            => input.Action == "travel" && SelectSetup is { } setup
                ? Task.FromResult(setup(input.Target)) : live.ProposeAsync(input, ct);

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This comparison starts in the expedition region.");
    }
}

public sealed class UnchartedClueFactAttribute : FactAttribute
{
    public UnchartedClueFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CLUE_COMPARISON") != "true")
            Skip = "This panel requires Codex OAuth and the clue comparison flag.";
    }
}

public sealed class UnchartedClueRouteFactAttribute : FactAttribute
{
    public UnchartedClueRouteFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CLUE_ROUTE_COMPARISON") != "true")
            Skip = "This panel requires Codex OAuth and the clue route comparison flag.";
    }
}
