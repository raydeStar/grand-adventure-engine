using System.Net;
using GAE.Engine.WorldForge;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedRoomLeadTests(UnchartedRoomLeadFixture host, ITestOutputHelper output) : IClassFixture<UnchartedRoomLeadFixture>
{
    [Fact]
    public async Task ListeningRetainsTheArrivalMechanismAndTheSuggestedActionChangesTheSharedRoute()
    {
        const string campaign = "room-lead-mechanism";
        const string guest = "room-lead-guest";
        const string approach = "Follow the turbine ramp.";
        using var gm = host.CreateAdminClient();
        using var first = host.CreateUserClient();
        using var second = await host.CreateRegisteredClientAsync(guest, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, first, second);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{guest}");
        host.Explorer.ProposalSelector = input => input.EncounterFocus is not null
            ? new("location", "Sluice Landing", "The landing carries an idle bell and a working sluice.", "open", "",
                [new("feature", "Brass Sluice", "The handle controls access to a lower walk."),
                    new("feature", "Amber Bell", "The bell rings only when active.")],
                SidePassage: new("Lower Walk", "Brass Sluice", "Dry Shelf", "A narrow shelf stands above the water."))
            : new("observed", "", input.RoomLead?.Context ?? "The Amber Bell is quiet.", "open", "", [],
                LeadEntityId: input.Target.Contains("invented", StringComparison.Ordinal) ? "another-room-entity" :
                    input.Target.Contains("weather", StringComparison.Ordinal) ? "" : input.RoomLead?.EntityId);

        await SidePassagePanel.PlayAsync(first, campaign, approach);
        await SidePassagePanel.PlayAsync(second, campaign, approach);
        var landing = await LocalExplorationPanel.LookAsync(first, campaign);
        Assert.Equal(landing.Entities.Single(entity => entity.Name == "Brass Sluice").Id, landing.Place.ArrivalLeadEntityId);
        Assert.True(Assert.Single(landing.Passages, passage => passage.Name == "Lower Walk").Blocked);

        var explicitBell = await SidePassagePanel.PlayAsync(first, campaign, "Listen to the Amber Bell.");
        Assert.Equal("The Amber Bell is quiet.", explicitBell.Message);
        Assert.Null(host.Explorer.LastInput!.RoomLead);
        var refused = await SidePassagePanel.PlayAsync(first, campaign, "Listen to the weather.");
        Assert.DoesNotContain("Try “", refused.Message);
        var forged = await SidePassagePanel.PlayAsync(first, campaign, "Listen for an invented sound.");
        Assert.DoesNotContain("Try “", forged.Message);
        Assert.Null(forged.RoomAction);

        var listen = LocalExplorationPanel.Turn(landing, "Listen at the landing.");
        var observed = await LocalExplorationPanel.PlayAsync(first, campaign, listen);
        Assert.Contains("Lower Walk is currently shut", observed.Message);
        Assert.Contains("Try “activate Brass Sluice”", observed.Message);
        Assert.Equal("activate Brass Sluice", observed.RoomAction);
        Assert.DoesNotContain("Dry Shelf", observed.Message);
        Assert.Equal(landing.Version, observed.Version);
        var stillShut = await LocalExplorationPanel.LookAsync(second, campaign);
        Assert.True(Assert.Single(stillShut.Passages, passage => passage.Name == "Lower Walk").Blocked);
        Assert.Equal(landing.Entities, stillShut.Entities);

        var changed = await SidePassagePanel.PlayAsync(first, campaign, "activate Brass Sluice");
        Assert.Equal("changed", changed.Outcome);
        using var stale = await LocalExplorationPanel.SendAsync(second, campaign,
            LocalExplorationPanel.Turn(stillShut, "Listen for the sluice."));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var current = await SidePassagePanel.PlayAsync(second, campaign, "Listen at the landing.");
        Assert.Contains("Lower Walk is currently open", current.Message);
        Assert.Contains("Try “go Lower Walk”", current.Message);
        Assert.Equal("go Lower Walk", current.RoomAction);
        Assert.Equal(observed, await LocalExplorationPanel.PlayAsync(first, campaign, listen));

        var next = await SidePassagePanel.PlayAsync(second, campaign, "go Lower Walk");
        Assert.Equal("arrived", next.Outcome);
        Assert.Equal(next.SceneId, (await SidePassagePanel.PlayAsync(first, campaign, "go Lower Walk")).SceneId);
        Assert.Equal(landing.Place.Id, (await SidePassagePanel.PlayAsync(second, campaign, "back")).SceneId);
    }

    [Fact]
    public async Task AResidentGrantsPassageAndASeparateInspectionUsesItsOwnObject()
    {
        const string campaign = "room-lead-resident";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = input => input.EncounterFocus?.Kind switch
        {
            "mechanism" => new("location", "Latch Ramp", "An exposed latch clicks in the wind.", "open", "",
                [new("feature", "Exposed Latch", "The latch can be tested here.")]),
            "resident" => new("location", "Gate Office", "The office holds the only key to the sealed recess.", "open", "",
                [new("npc", "Registrar Cel", "Cel can grant permission to see the recess.")],
                SidePassage: new("Permit Recess", "Registrar Cel", "Clerk's Archive", "Returned permits line the shelves.")),
            "discovery" => new("location", "Service Bench", "Something glints on the service bench.", "open", "",
                [new("object", "Copper Timetable", "The next inspection is at the second bell.")]),
            _ => new("encounter", "", input.RoomLead!.Context, "open", "", [], LeadEntityId: input.RoomLead.EntityId)
        };

        await SidePassagePanel.PlayAsync(player, campaign, "Follow the first ramp.");
        await SidePassagePanel.PlayAsync(player, campaign, "back");
        await SidePassagePanel.PlayAsync(player, campaign, "Follow the office path.");
        var resident = await SidePassagePanel.PlayAsync(player, campaign, "Investigate who can open the recess.");
        const string permission = "negotiate with Registrar Cel about opening Permit Recess";
        Assert.Contains($"Try “{permission}”", resident.Message);
        var requests = host.Explorer.Requests;
        Assert.True((await SidePassagePanel.PlayAsync(player, campaign, permission)).Check?.Success);
        Assert.Equal(requests, host.Explorer.Requests);
        Assert.Equal("arrived", (await SidePassagePanel.PlayAsync(player, campaign, "go Permit Recess")).Outcome);
        await SidePassagePanel.PlayAsync(player, campaign, "back");
        await SidePassagePanel.PlayAsync(player, campaign, "go Return to Department of Downward Mobility via the office path");

        await SidePassagePanel.PlayAsync(player, campaign, "Follow the service walkway.");
        var search = await SidePassagePanel.PlayAsync(player, campaign, "Search the bench surface.");
        Assert.Contains("Try “inspect Copper Timetable”", search.Message);
        var inspected = await SidePassagePanel.PlayAsync(player, campaign, "inspect Copper Timetable");
        Assert.Contains("second bell", inspected.Message);
    }

    [Fact]
    public async Task TwoScriptedAdventuresExerciseRoomActionsWithinThePlannedTurnBudget()
    {
        host.Explorer.ProposalSelector = input =>
        {
            if (input.Action is "travel" or "follow" or "climb")
            {
                var entity = input.EncounterFocus?.EntityKind switch
                {
                    "feature" => new UnchartedEntityDraft("feature", "Relay Bell", "A brass lever operates the bell."),
                    "npc" => new UnchartedEntityDraft("npc", "Attendant", "The attendant keeps a record of this crossing."),
                    "object" => new UnchartedEntityDraft("object", "Folio", "The crossing times are marked inside."),
                    _ => null
                };
                return new("location", "Beyond " + input.Target, "The expedition reaches a sheltered path.", "open", "", entity is null ? [] : [entity]);
            }
            if (input.Action == "observe")
                return new("observed", "", input.RoomLead?.Context ?? "The approach is quiet.", "open", "", [], LeadEntityId: input.RoomLead?.EntityId);
            if (input.Dialogue is not null)
                return new("encounter", "", "The attendant explains the crossing.", "open", "", []);
            return new("nothing", "", input.RoomLead?.Context ?? "The scene yields no further detail.", "open", "", [], LeadEntityId: input.RoomLead?.EntityId);
        };
        await UnchartedLiveTests.RunLongAdventuresAsync(host, null, output, combatAware: true, pursueRoomLeads: true,
            campaignPrefix: "room-lead-rehearsal");
    }

}

public sealed class UnchartedRoomLeadFixture() : UnchartedFixture(agendas: false, localExploration: true,
    consequentialPassages: true, roomLeads: true, encounterPalette: ["mechanism", "resident", "discovery"]);

public sealed class UnchartedRoomObservationTests(UnchartedRoomObservationFixture host) : IClassFixture<UnchartedRoomObservationFixture>
{
    [Fact]
    public async Task ListeningWithoutAnAnchorCannotMoveTheExplorer()
    {
        const string campaign = "room-lead-observe-unfocused";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        var start = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Null(start.Place.ArrivalLeadEntityId);

        host.Explorer.ProposalSelector = _ => new("location", "Hidden Niche", "A niche beyond the ledge.", "open", "", []);
        using var rejected = await LocalExplorationPanel.SendAsync(player, campaign,
            LocalExplorationPanel.Turn(start, "Listen for signs of activity near the gull ledge."));
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.Equal("observe", host.Explorer.LastInput!.Action);
        Assert.Equal(new[] { "observed" }, host.Explorer.LastInput!.AllowedOutcomes);
        Assert.Empty((await LocalExplorationPanel.LookAsync(player, campaign)).Passages);

        host.Explorer.ProposalSelector = _ => new("observed", "", "Wind passes across the ledge.", "open", "", []);
        var listening = await SidePassagePanel.PlayAsync(player, campaign, "Listen near the gull ledge.");
        Assert.Equal(start.Place.Id, listening.SceneId);
        Assert.Equal("observed", listening.Outcome);
        Assert.Null(listening.RoomAction);
        Assert.Empty((await LocalExplorationPanel.LookAsync(player, campaign)).Passages);
    }
}

public sealed class UnchartedRoomObservationFixture() : UnchartedFixture(agendas: false, roomLeads: true);
