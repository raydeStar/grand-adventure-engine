using System.Net;
using GAE.Engine.WorldForge;
using Xunit.Abstractions;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedEncounterConsequenceTests(UnchartedEncounterConsequenceFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedEncounterConsequenceFixture>
{
    [Fact]
    public async Task FourDiscoveriesUseDifferentOrdinaryActionsAndKeepTheirState()
    {
        const string campaign = "varied-consequence-actions";
        const string guest = "varied-consequence-guest";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        using var second = await host.CreateRegisteredClientAsync(guest, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, player, second);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{guest}");
        host.Explorer.ProposalSelector = Propose;

        var ordinary = await PlayAsync(player, campaign, "Follow the sealed passage.");
        Assert.Equal("blocked", ordinary.Outcome);
        Assert.False(host.Explorer.LastInput!.EncounterFocus!.PreferResolution);
        Assert.Equal("changed", (await PlayAsync(player, campaign, "activate Release for the sealed passage")).Outcome);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the sealed passage.")).Outcome);
        await PlayAsync(player, campaign, "back");

        var distant = await TestGateAsync("Follow the mill path.", "Sluice Recess", "feature", "activate Counterweight Handle");
        Assert.Equal(distant, (await PlayAsync(second, campaign, "Follow the mill path.")).SceneId);
        Assert.False(Assert.Single((await LookAsync(second, campaign)).Passages, p => p.Name == "Sluice Recess").Blocked);
        await PlayAsync(second, campaign, "back");

        var registry = await TestGateAsync("Follow the low ramp.", "Permit Walk", "npc", "negotiate with Reader Venn about opening Permit Walk");
        Assert.Equal(registry, (await PlayAsync(second, campaign, "Follow the low ramp.")).SceneId);
        await PlayAsync(second, campaign, "back");

        var shells = await TestGateAsync("Follow the shell track.", "Shell Niche", "creature", "attack Shell Crab");
        Assert.Equal(shells, (await PlayAsync(second, campaign, "Follow the shell track.")).SceneId);
        await PlayAsync(second, campaign, "back");

        const string clueRoute = "Follow the stone walkway.";
        var bothProposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var discoveries = 0;
        host.Explorer.BeforeProposalAsync = async (input, ct) =>
        {
            Assert.True(input.EncounterFocus?.OffersArrivalClue);
            if (Interlocked.Increment(ref discoveries) == 2)
                bothProposed.TrySetResult();
            await bothProposed.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        };
        UnchartedResult[] arrivals;
        try
        {
            arrivals = await Task.WhenAll(PlayAsync(player, campaign, clueRoute), PlayAsync(second, campaign, clueRoute));
        }
        finally
        {
            host.Explorer.BeforeProposalAsync = null;
        }
        Assert.All(arrivals, arrival => Assert.Equal("arrived", arrival.Outcome));
        Assert.Equal(arrivals[0].SceneId, arrivals[1].SceneId);
        Assert.Empty((await LookAsync(player, campaign)).FollowUps ?? []);
        Assert.Equal("Reader Venn", Assert.Single(host.Explorer.LastInput!.KnownResidents!).Name);
        var artifactScene = await LookAsync(player, campaign);
        var inspect = LocalExplorationPanel.Turn(artifactScene, "inspect Lapis Tag");
        var reading = await LocalExplorationPanel.PlayAsync(player, campaign, inspect);
        Assert.Contains("Reader Venn", reading.Message);
        Assert.DoesNotContain("temporary night crossing", reading.Message);
        Assert.Equal(reading, await LocalExplorationPanel.PlayAsync(player, campaign, inspect));
        var clue = Assert.Single((await LookAsync(player, campaign)).FollowUps!);
        Assert.Empty((await LookAsync(second, campaign)).FollowUps ?? []);
        await PlayAsync(second, campaign, "back");
        Assert.Equal(registry, (await PlayAsync(second, campaign, "Follow the low ramp.")).SceneId);
        Assert.Equal("blocked", (await PlayAsync(second, campaign, clue.Command)).Outcome);
        await PlayAsync(player, campaign, "back");
        Assert.Equal(registry, (await PlayAsync(player, campaign, "Follow the low ramp.")).SceneId);
        Assert.Contains("temporary night crossing", (await PlayAsync(player, campaign, clue.Command)).Message);
        Assert.True(Assert.Single((await LookAsync(player, campaign)).FollowUps!).Confirmed);
        Assert.Empty((await LookAsync(second, campaign)).FollowUps ?? []);

        async Task<string> TestGateAsync(string route, string gate, string kind, string command)
        {
            var start = await LookAsync(player, campaign);
            var approach = await PlayAsync(player, campaign, route);
            Assert.Equal("arrived", approach.Outcome);
            var atGate = await LookAsync(player, campaign);
            var unseen = Assert.Single(atGate.Passages, p => p.GateKind == kind);
            Assert.Null(unseen.Destination);
            Assert.Equal("blocked", (await PlayAsync(player, campaign, "go " + gate)).Outcome);
            Assert.Equal(start.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
            Assert.Equal(atGate.Place.Id, (await PlayAsync(player, campaign, route)).SceneId);
            Assert.True(Assert.Single((await LookAsync(player, campaign)).Passages, p => p.Name == gate).Blocked);

            for (var attempt = 0; attempt < 4; attempt++)
            {
                await PlayAsync(player, campaign, command);
                if (!Assert.Single((await LookAsync(player, campaign)).Passages, p => p.Name == gate).Blocked)
                    break;
            }
            Assert.Equal("arrived", (await PlayAsync(player, campaign, "go " + gate)).Outcome);
            Assert.Equal(atGate.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
            Assert.Equal(start.Place.Id, (await PlayAsync(player, campaign, "go " + atGate.Passages.Single(p => p.DestinationId == start.Place.Id).Name)).SceneId);
            return atGate.Place.Id;
        }
    }

    [Fact]
    public async Task AResolutionCannotOverrideItsOpenApproachOrInventAnEligibleWitness()
    {
        const string campaign = "varied-consequence-forged";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = input => Propose(input) with { Access = "control" };
        var start = await LookAsync(player, campaign);
        using var rejected = await LocalExplorationPanel.SendAsync(player, campaign,
            LocalExplorationPanel.Turn(start, "Follow the west ramp."));
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.Empty((await LookAsync(player, campaign)).Passages);

        host.Explorer.ProposalSelector = _ => new("location", "False Walk", "A tag lies in the path.", "open", "",
            [new("object", "Slate Tag", "Two cuts mark its edge.")],
            Clue: new("Slate Tag", "unknown-resident", "It could mean anything."));
        using var forged = await LocalExplorationPanel.SendAsync(player, campaign,
            LocalExplorationPanel.Turn(start, "Follow the west ramp."));
        Assert.Equal(HttpStatusCode.BadGateway, forged.StatusCode);
        Assert.Empty((await LookAsync(player, campaign)).Passages);
    }

    [Fact]
    public async Task OnlyVisitorsSeeTheDiscoveryAndTheyShareItsState()
    {
        const string campaign = "side-destination-discovery";
        const string guest = "side-destination-guest";
        const string approach = "Follow the mill path.";
        const string passage = "Sluice Recess";
        const string fixture = "Waterline Display";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        using var second = await host.CreateRegisteredClientAsync(guest, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, player, second);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{guest}");
        host.Explorer.ProposalSelector = input =>
        {
            var draft = Propose(input);
            return draft with { SidePassage = draft.SidePassage! with
            {
                Discovery = new("feature", fixture, "Two glass tubes compare the upper and lower waterlines.")
            } };
        };
        var calls = host.Explorer.Requests;
        var room = await PlayAsync(player, campaign, approach);
        Assert.Equal(room.SceneId, (await PlayAsync(second, campaign, approach)).SceneId);
        Assert.Equal("changed", (await PlayAsync(player, campaign, "activate Counterweight Handle")).Outcome);
        var otherBeforeEntry = await LookAsync(second, campaign);
        Assert.DoesNotContain(otherBeforeEntry.Entities, entity => entity.Name == fixture);
        Assert.Null(Assert.Single(otherBeforeEntry.Passages, edge => edge.Name == passage).DestinationId);

        var entered = await PlayAsync(player, campaign, "go " + passage);
        var display = Assert.Single((await LookAsync(player, campaign)).Entities);
        Assert.Equal(fixture, display.Name);
        Assert.False(display.Active);
        Assert.Equal("changed", (await PlayAsync(player, campaign, "activate " + fixture)).Outcome);
        Assert.Equal(room.SceneId, (await PlayAsync(player, campaign, "back")).SceneId);
        Assert.Equal(entered.SceneId, (await PlayAsync(second, campaign, "go " + passage)).SceneId);
        var shared = Assert.Single((await LookAsync(second, campaign)).Entities);
        Assert.Equal(display.Id, shared.Id);
        Assert.True(shared.Active);
        Assert.Equal(room.SceneId, (await PlayAsync(second, campaign, "back")).SceneId);
        Assert.Equal(calls + 1, host.Explorer.Requests);
    }

    [Fact]
    public async Task ADiscoveryCannotBeTheControllerOrIntroduceAnEncounter()
    {
        const string campaign = "side-destination-invalid";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        UnchartedEntityDraft[] invalid =
        [
            new("feature", "Counterweight Handle", "It is already in the approach."),
            new("creature", "Unexpected guard", "It would start a second encounter.")
        ];
        foreach (var discovery in invalid)
        {
            host.Explorer.ProposalSelector = input =>
            {
                var draft = Propose(input);
                return draft with { SidePassage = draft.SidePassage! with { Discovery = discovery } };
            };
            var start = await LookAsync(player, campaign);
            using var response = await LocalExplorationPanel.SendAsync(player, campaign,
                LocalExplorationPanel.Turn(start, "Follow the mill path."));
            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
            Assert.Empty((await LookAsync(player, campaign)).Passages);
        }
    }

    [Fact]
    public async Task ScriptedAdventuresExerciseResolutionChoicesWithinThePlannedBudget()
    {
        host.Explorer.ProposalSelector = input =>
        {
            if (input.EncounterFocus is { PreferResolution: true, Kind: "mechanism" or "resident" or "hazard" })
                return Propose(input);
            if (input.EncounterFocus?.OffersArrivalClue == true && input.KnownResidents is { Count: > 0 } witnesses)
                return new("location", "Marker Step", "A painted tag lies below the step.", "open", "",
                    [new("object", "Lapis Tag", "The tag carries two long blue strokes.")],
                    Clue: new("Lapis Tag", witnesses[0].Id, "The strokes mark the temporary night crossing."));
            if (input.Action is "follow" or "travel" or "climb")
                return new("location", "Beyond " + input.Target, "The expedition can continue or take the known return.", "open", "", []);
            if (input.Dialogue is not null)
                return new("encounter", "", "The resident describes the crossing.", "open", "", []);
            return new("nothing", "", "The place offers no further sign.", "open", "", []);
        };
        var chapters = await UnchartedLiveTests.RunLongAdventuresAsync(host, null, output, combatAware: true,
            pursuePassages: true, pursueClues: true, clueTravelLimit: 4, unlockedClueRoutes: true,
            campaignPrefix: "resolution-rehearsal", pursueRoomLeads: true, inspectObjects: true);
        Assert.All(chapters, chapter => Assert.True(chapter.Confirmed > 0));
    }

    private static UnchartedProposal Propose(UnchartedInput input)
    {
        if (!input.EncounterFocus!.PreferResolution)
            return new("location", "Sealed Store", "An old lock holds the approach shut.", "control", "", []);

        return input.EncounterFocus.Kind switch
        {
            "mechanism" => Gate("Mill Landing", "feature", "Counterweight Handle", "Sluice Recess"),
            "resident" => Gate("Permit Landing", "npc", "Reader Venn", "Permit Walk"),
            "hazard" => Gate("Shell Landing", "creature", "Shell Crab", "Shell Niche"),
            _ => new("location", "Marker Step", "A painted tag lies below the step.", "open", "",
                [new("object", "Lapis Tag", "The tag carries two long blue strokes.")],
                Clue: new("Lapis Tag", Assert.Single(input.KnownResidents!).Id, "The strokes mark the temporary night crossing."))
        };
    }

    private static UnchartedProposal Gate(string room, string kind, string name, string passage)
        => new("location", room, "An open landing offers a separate route to a lower chamber.", "open", "",
            [new(kind, name, "It controls access to the lower chamber.")],
            SidePassage: new(passage, name, "Beyond " + passage, "The chamber shelters a dry landing."));
}

public sealed class UnchartedEncounterConsequenceFixture() : UnchartedFixture(agendas: false, clueFollowUps: true,
    encounterConsequences: true, encounterPalette: ["mechanism", "resident", "hazard", "discovery", "quiet"],
    sidePassageDiscoveries: true);
