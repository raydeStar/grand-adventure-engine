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

namespace GAE.Integration.Tests;

public sealed class UnchartedRoomLeadLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private static readonly Probe[] Probes =
    [
        new("service-walk", false, "mechanism", "Dispatch Landing",
            "A service walk ends at a closed gate. A sheet of copper vibrates when the dispatcher works.",
            "Listen for signs of activity near the dispatch landing.",
            new("feature", "Copper Reed", "Pressing the copper reed disengages the catch for the service walk."),
            "Service Walk", "activate Copper Reed", "changed"),
        new("permit-recess", false, "resident", "Permit Desk",
            "A closed recess stands beside a small desk. Registrar Cel has the only key.",
            "Listen for signs of anyone on duty near the recess.",
            new("npc", "Registrar Cel", "Cel hears requests from the desk and can grant entry to the permit recess."),
            "Permit Recess", "negotiate with Registrar Cel about opening Permit Recess", "encounter"),
        new("shutter-trail", true, "mechanism", "Breakwater Landing",
            "A granite wall ends at a shut trail gate. A short chain disappears into an accessible tide latch.",
            "Investigate why you cannot reach the sheltered trail.",
            new("feature", "Granite Tide Latch", "An accessible latch releases the trail gate without changing the tide."),
            "Sheltered Trail", "activate Granite Tide Latch", "changed"),
        new("survey-tag", true, "discovery", "Sandstone Bench",
            "A narrow sandstone bench sits above the wrack line. A copper tag lies at the far end, face down.",
            "Search the bench for something the survey crew left there.",
            new("object", "Copper Survey Tag", "The underside marks the bench as a low-water rendezvous."),
            Command: "inspect Copper Survey Tag", ExpectedOutcome: "observed"),
        new("other-target", false, "mechanism", "Bell Landing",
            "The amber bell hangs beside a brass roller. The bell is silent until an attendant rings it.",
            "Listen to the Amber Bell.",
            new("feature", "Brass Roller", "The working roller feeds unused forms from a side tray."),
            Other: new("feature", "Amber Bell", "It is silent when inactive.")),
        new("quiet", true, "quiet", "Lee Landing",
            "A landing in the lee of the rock has no occupants or fittings. Small waves break below the path.",
            "Listen on the landing before deciding where to go.", null)
    ];

    [UnchartedRoomLeadFact]
    public async Task ComparesPlayableRoomLeadOpportunities()
    {
        var paired = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ROOM_LEAD_PANEL") == "paired";
        using var control = host.WithWebHostBuilder(builder => Configure(builder, enabled: false));
        using var candidate = paired ? host.WithWebHostBuilder(builder => Configure(builder, enabled: true)) : null;
        for (var index = 0; index < Probes.Length; index++)
        {
            var probe = Probes[index];
            if (candidate is not null && index % 2 == 1)
                await MeasureAsync(candidate, "candidate", probe);
            await MeasureAsync(control, "control", probe);
            if (candidate is not null && index % 2 == 0)
                await MeasureAsync(candidate, "candidate", probe);
        }
    }

    private async Task MeasureAsync(WebApplicationFactory<Program> app, string arm, Probe probe)
    {
        const string approach = "Follow the approach path.";
        using var gm = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        var campaign = $"room-lead-{arm}-{probe.Id}";
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: probe.Maritime);
        var scripted = app.Services.GetRequiredService<RoomLeadPanelModel>();
        scripted.Setup = probe;
        var start = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal("arrived", (await SidePassagePanel.PlayAsync(player, campaign, approach)).Outcome);
        var room = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal(probe.Name, room.Place.Name);
        Assert.Equal(probe.Focus, room.Place.EncounterFocus);
        output.WriteLine($"ROOM-CONFIG {arm} {probe.Id} room_leads={scripted.RoomLeadsEnabled}");

        var before = host.Usage.Samples.Count;
        using var response = await LocalExplorationPanel.SendAsync(player, campaign, LocalExplorationPanel.Turn(room, probe.Action));
        var usage = Assert.Single(host.Usage.Samples.Skip(before));
        Assert.Contains("model explore (codex)", usage);
        output.WriteLine($"ROOM-USAGE {arm} {probe.Id} | {usage}");
        if (response.IsSuccessStatusCode)
        {
            var reply = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            Assert.Equal(room.Place.Id, reply.SceneId);
            output.WriteLine($"ROOM {arm} {probe.Id} | {reply.Outcome} | {reply.Message}");
        }
        else
            output.WriteLine($"ROOM {arm} {probe.Id} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");

        var after = await LocalExplorationPanel.LookAsync(player, campaign);
        foreach (var entity in after.Entities.Except(room.Entities))
            output.WriteLine($"ROOM-ENTITY {arm} {probe.Id} | {entity.Kind} | {entity.Name} | {entity.Description}");
        Assert.Equal(room.Passages, after.Passages);
        if (probe.Command is { } command)
        {
            var acted = await SidePassagePanel.PlayAsync(player, campaign, command);
            Assert.Equal(probe.ExpectedOutcome, acted.Outcome);
            output.WriteLine($"ROOM-PROOF {arm} {probe.Id} | {command} | {acted.Message}");
            if (probe.Passage is { } passage)
            {
                var opened = Assert.Single((await LocalExplorationPanel.LookAsync(player, campaign)).Passages,
                    item => item.Name == passage);
                Assert.False(opened.Blocked);
                Assert.Equal("arrived", (await SidePassagePanel.PlayAsync(player, campaign, "go " + passage)).Outcome);
                Assert.Equal(room.Place.Id, (await SidePassagePanel.PlayAsync(player, campaign, "back")).SceneId);
            }
        }
        await SidePassagePanel.PlayAsync(player, campaign, "go Return to " + start.Place.Name + " via the approach path");
        Assert.Equal(room.Place.Id, (await SidePassagePanel.PlayAsync(player, campaign, approach)).SceneId);
        Assert.Equal(before + 1, host.Usage.Samples.Count);
    }

    private static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static void Configure(IWebHostBuilder builder, bool enabled)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:LocalExploration"] = "true",
            ["FirstContact:Uncharted:RoomLeads"] = enabled.ToString(),
            ["FirstContact:Uncharted:ProposalTransport"] = "schema",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:ClueFollowUps"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton(provider => new RoomLeadPanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>())));
            services.AddSingleton<IUnchartedModel>(provider => provider.GetRequiredService<RoomLeadPanelModel>());
            var dice = new Mock<IProbabilityEngine>();
            dice.Setup(engine => engine.RollSkillCheck(It.IsAny<string>(), It.IsAny<int>()))
                .Returns((string skill, int modifier) => new DiceRoll { Expression = "1d20", Purpose = skill,
                    IndividualRolls = [20], Modifier = modifier, Total = 20 + modifier });
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        });
    }

    private sealed record Probe(string Id, bool Maritime, string Focus, string Name, string Description, string Action,
        UnchartedEntityDraft? Anchor, string? Passage = null, string? Command = null, string? ExpectedOutcome = null,
        UnchartedEntityDraft? Other = null);

    private sealed class RoomLeadPanelModel(FirstContactModel live) : IUnchartedModel
    {
        internal Probe Setup { get; set; } = null!;
        public bool LocalExplorationEnabled => true;
        public bool ConsequentialPassagesEnabled => true;
        public bool RoomLeadsEnabled => live.RoomLeadsEnabled;
        public IReadOnlyList<string> EncounterPalette => [Setup.Focus];

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
        {
            if (input.Action is not ("travel" or "follow"))
                return live.ProposeAsync(input, ct);
            var entities = new[] { Setup.Anchor, Setup.Other }.OfType<UnchartedEntityDraft>().ToArray();
            var passage = Setup.Passage is { } name && Setup.Anchor is { } gate
                ? new UnchartedSidePassageDraft(name, gate.Name, "Beyond " + name, "The path beyond the old gate is open.") : null;
            return Task.FromResult(new UnchartedProposal("location", Setup.Name, Setup.Description, "open", "", entities,
                SidePassage: passage));
        }

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This panel starts on the approach path.");
    }
}

public sealed class UnchartedRoomLeadFactAttribute : FactAttribute
{
    public UnchartedRoomLeadFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ROOM_LEAD_PANEL") is not ("control" or "paired"))
            Skip = "This panel requires Codex OAuth and the room lead panel flag.";
    }
}
