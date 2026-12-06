using System.Net.Http.Json;
using GAE.Core.Interfaces;
using GAE.Core.Models;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit.Abstractions;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedEncounterConsequenceLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private const string WitnessRoute = "Go to the witness station.";
    private const string WitnessName = "Reader Vale";

    private static readonly Approach[] Approaches =
    [
        new("dispatch-ramp", false, "mechanism", "Follow the paper-strewn maintenance ramp."),
        new("cliff-walk", true, "resident", "Follow the cliffside walkway."),
        new("forms-corridor", false, "hazard", "Follow the corridor beside the unfurled forms."),
        new("chalk-track", false, "discovery", "Follow the chalk-streaked dispatch track.",
            "Vale carried late dockets. Wax bearing an offset chevron records a transfer from the night desk."),
        new("basalt-channel", true, "mechanism", "Follow the track beside the basalt channel."),
        new("kiln-path", true, "discovery", "Follow the rubble path below the old kiln.",
            "Vale carried late kiln samples. A double crescent stamped in blue clay marks the batch tested after the flood.")
    ];

    [UnchartedEncounterConsequenceFact]
    public async Task ComparesResolutionsOnOrdinaryApproaches()
    {
        var paired = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CONSEQUENCE_PANEL") == "paired";
        using var control = host.WithWebHostBuilder(builder => Configure(builder, enabled: false));
        using var candidate = paired ? host.WithWebHostBuilder(builder => Configure(builder, enabled: true)) : null;
        for (var index = 0; index < Approaches.Length; index++)
        {
            if (candidate is not null && index % 2 == 1)
                await RunAsync(candidate, "candidate", Approaches[index]);
            await RunAsync(control, "control", Approaches[index]);
            if (candidate is not null && index % 2 == 0)
                await RunAsync(candidate, "candidate", Approaches[index]);
        }
    }

    [UnchartedSideDestinationFact]
    public async Task ComparesDiscoveriesBehindControlledPassages()
    {
        var paired = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_DESTINATION_PANEL") == "paired";
        using var control = host.WithWebHostBuilder(builder => Configure(builder, enabled: true));
        using var candidate = paired
            ? host.WithWebHostBuilder(builder => Configure(builder, enabled: true, sideDiscoveries: true)) : null;
        var approaches = Approaches.Where(approach => approach.Witness is null).ToArray();
        for (var index = 0; index < approaches.Length; index++)
        {
            if (candidate is not null && index % 2 == 1)
                await RunAsync(candidate, "candidate", approaches[index], measureDestination: true);
            await RunAsync(control, "control", approaches[index], measureDestination: true);
            if (candidate is not null && index % 2 == 0)
                await RunAsync(candidate, "candidate", approaches[index], measureDestination: true);
        }
    }

    private async Task RunAsync(WebApplicationFactory<Program> app, string arm, Approach approach, bool measureDestination = false)
    {
        using var gm = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        var campaign = $"resolution-{arm}-{approach.Key}";
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: approach.Maritime);
        var model = app.Services.GetRequiredService<ResolutionPanelModel>();
        model.Approach = approach;
        if (approach.Witness is not null)
            Assert.Equal("arrived", (await PlayAsync(player, campaign, WitnessRoute)).Outcome);
        var start = await LookAsync(player, campaign);
        var before = host.Usage.Samples.Count;
        using var response = await LocalExplorationPanel.SendAsync(player, campaign, LocalExplorationPanel.Turn(start, approach.Route));
        var usage = Assert.Single(host.Usage.Samples.Skip(before));
        Assert.Contains("model explore (codex)", usage);
        output.WriteLine($"RESOLUTION-USAGE {arm} {approach.Key} | {usage}");
        if (!response.IsSuccessStatusCode)
        {
            output.WriteLine($"RESOLUTION {arm} {approach.Key} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
            return;
        }

        var arrival = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
        var room = await LookAsync(player, campaign);
        var completed = arrival.Outcome == "arrived" && room.Place.Id != start.Place.Id
            ? approach.Witness is null ? await UsePassageAsync(player, campaign, approach, start, room, measureDestination ? arm : null)
                : await ConsultAsync(player, campaign, room, start)
            : null;
        Assert.Equal(before + 1, host.Usage.Samples.Count);
        output.WriteLine($"RESOLUTION {arm} {approach.Key} | {completed ?? "miss"} | {arrival.Outcome} | {room.Place.Name} | {room.Place.Description}");
    }

    private async Task<string?> UsePassageAsync(HttpClient player, string campaign, Approach approach,
        UnchartedScene start, UnchartedScene room, string? measureDestinationFor)
    {
        var gate = room.Passages.SingleOrDefault(passage => passage.Gatekeeper is not null);
        if (gate is not { Blocked: true, Gatekeeper: { } controller } || gate.Destination is not null)
            return null;

        Assert.Equal("blocked", (await PlayAsync(player, campaign, "go " + gate.Name)).Outcome);
        Assert.Equal(start.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
        Assert.Equal(room.Place.Id, (await PlayAsync(player, campaign, approach.Route)).SceneId);
        Assert.True(Assert.Single((await LookAsync(player, campaign)).Passages, passage => passage.Name == gate.Name).Blocked);
        var command = gate.GateKind switch
        {
            "feature" => "activate " + controller,
            "npc" => $"negotiate with {controller} about opening {gate.Name}",
            "creature" => "attack " + controller,
            _ => throw new InvalidOperationException("Unknown gate controller.")
        };
        await PlayAsync(player, campaign, command);
        if (Assert.Single((await LookAsync(player, campaign)).Passages, passage => passage.Name == gate.Name).Blocked)
            return null;
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go " + gate.Name)).Outcome);
        if (measureDestinationFor is not null)
            await ObserveDestinationAsync(player, campaign, room, gate, measureDestinationFor, approach.Key);
        Assert.Equal(room.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
        return gate.GateKind;
    }

    private async Task ObserveDestinationAsync(HttpClient player, string campaign, UnchartedScene room, UnchartedPassage gate,
        string arm, string approach)
    {
        var destination = await LookAsync(player, campaign);
        var discovery = destination.Entities.SingleOrDefault();
        if (discovery is null)
        {
            output.WriteLine($"DESTINATION {arm} {approach} | empty | {destination.Place.Name} | {destination.Place.Description}");
            return;
        }

        Assert.DoesNotContain(room.Entities, entity => entity.Name == discovery.Name);
        Assert.Contains(discovery.Kind, new[] { "object", "feature" });
        var operate = discovery.Kind == "feature";
        var action = await PlayAsync(player, campaign, (operate ? "activate " : "inspect ") + discovery.Name);
        Assert.Equal(operate ? "changed" : "observed", action.Outcome);
        Assert.Equal(room.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
        Assert.Equal(destination.Place.Id, (await PlayAsync(player, campaign, "go " + gate.Name)).SceneId);
        var revisited = Assert.Single((await LookAsync(player, campaign)).Entities);
        Assert.Equal(discovery.Id, revisited.Id);
        Assert.Equal(operate, revisited.Active);
        output.WriteLine($"DESTINATION {arm} {approach} | {discovery.Kind} | {destination.Place.Name} | {destination.Place.Description} | {discovery.Name} | {discovery.Description} | {action.Message}");
    }

    private async Task<string?> ConsultAsync(HttpClient player, string campaign, UnchartedScene room, UnchartedScene start)
    {
        Assert.Empty(room.FollowUps ?? []);
        foreach (var item in room.Entities.Where(item => item.Kind == "object"))
        {
            await PlayAsync(player, campaign, "inspect " + item.Name);
            var clue = (await LookAsync(player, campaign)).FollowUps?.SingleOrDefault();
            if (clue is null)
                continue;
            Assert.Equal(WitnessName, clue.Resident);
            Assert.Equal(start.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
            var read = await PlayAsync(player, campaign, clue.Command);
            Assert.Equal("encounter", read.Outcome);
            Assert.True(Assert.Single((await LookAsync(player, campaign)).FollowUps!).Confirmed);
            output.WriteLine($"RESOLUTION-CLUE {item.Name} | {read.Message}");
            return "consultation";
        }
        return null;
    }

    private static void Configure(IWebHostBuilder builder, bool enabled, bool sideDiscoveries = false)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:EncounterConsequences"] = enabled.ToString(),
            ["FirstContact:Uncharted:SidePassageDiscoveries"] = sideDiscoveries.ToString(),
            ["FirstContact:Uncharted:ConsequentialPassages"] = "true",
            ["FirstContact:Uncharted:ClueFollowUps"] = "true",
            ["FirstContact:Uncharted:ProposalTransport"] = "schema",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:OmitProposalExamples"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton(provider => new ResolutionPanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>())));
            services.AddSingleton<IUnchartedModel>(provider => provider.GetRequiredService<ResolutionPanelModel>());
            var dice = new Mock<IProbabilityEngine>();
            dice.Setup(engine => engine.RollSkillCheck(It.IsAny<string>(), It.IsAny<int>())).Returns(new DiceRoll
                { Expression = "1d20", IndividualRolls = [20], Total = 20 });
            dice.Setup(engine => engine.RollAttack(It.IsAny<int>())).Returns(new DiceRoll
                { Expression = "1d20", IndividualRolls = [20], Total = 20 });
            dice.Setup(engine => engine.RollDamage(It.IsAny<string>(), It.IsAny<int>())).Returns(new DiceRoll
                { Expression = "1d20", IndividualRolls = [20], Total = 20 });
            dice.Setup(engine => engine.Roll(It.IsAny<string>(), It.IsAny<string>())).Returns(new DiceRoll
                { Expression = "1d6", IndividualRolls = [3], Total = 3 });
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        });
    }

    private sealed record Approach(string Key, bool Maritime, string Focus, string Route, string? Witness = null);

    private sealed class ResolutionPanelModel(FirstContactModel live) : IUnchartedModel
    {
        internal Approach Approach { get; set; } = null!;
        public bool ClueFollowUpsEnabled => live.ClueFollowUpsEnabled;
        public bool ConsequentialPassagesEnabled => live.ConsequentialPassagesEnabled;
        public bool EncounterConsequencesEnabled => live.EncounterConsequencesEnabled;
        public bool SidePassageDiscoveriesEnabled => live.SidePassageDiscoveriesEnabled;
        public IReadOnlyList<string> EncounterPalette => [Approach.Focus];

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
            => input.Action == "travel" && input.Target == "the witness station"
                ? Task.FromResult(new UnchartedProposal("location", "Witness Station", "A resident keeps earlier records here.", "open", "",
                    [new("npc", WitnessName, Approach.Witness!)]))
                : live.ProposeAsync(input, ct);

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This panel starts on the approach.");
    }
}

public sealed class UnchartedEncounterConsequenceFactAttribute : FactAttribute
{
    public UnchartedEncounterConsequenceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CONSEQUENCE_PANEL") is not ("control" or "paired"))
            Skip = "This panel requires Codex OAuth and the encounter consequence comparison flag.";
    }
}

public sealed class UnchartedSideDestinationFactAttribute : FactAttribute
{
    public UnchartedSideDestinationFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_DESTINATION_PANEL") is not ("control" or "paired"))
            Skip = "This panel requires Codex OAuth and the side destination comparison flag.";
    }
}
