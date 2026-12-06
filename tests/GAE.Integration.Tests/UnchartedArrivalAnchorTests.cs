using System.Net;
using GAE.Engine.WorldForge;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedArrivalAnchorTests(UnchartedArrivalAnchorFixture host) : IClassFixture<UnchartedArrivalAnchorFixture>
{
    [Fact]
    public async Task UsesDistinctPublicClaimsAndRetainsTheirCitationsOnReturn()
    {
        const string campaign = "anchored-returns";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        var clauses = ArrivalAnchorCorpus.Source(maritime: false).Split("\n\n");
        await FirstContactPanel.ImportAsync(gm, campaign, "public-notes", string.Join("\n\n", clauses.Skip(1)), "public");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/public-notes/publish/1");
        await FirstContactPanel.ImportAsync(gm, campaign, "private-notes", clauses[0], "restricted");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/private-notes/publish/1");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/private-notes/grant",
            new { kind = "player", subject = GaeWebApplicationFactory.DefaultUserUsername, granted = true });
        host.Explorer.ProposalSelector = input =>
        {
            var anchors = input.ArrivalAnchors!;
            Assert.Equal(2, anchors.Count);
            Assert.NotEqual(anchors[0].Id, anchors[1].Id);
            Assert.All(anchors, anchor => Assert.StartsWith("public-notes:", anchor.Id));
            Assert.DoesNotContain(input.Canon, entry => entry.Id.StartsWith("private-notes:", StringComparison.Ordinal));
            return NewRoom(input, anchors[1].Id);
        };

        const string firstRoute = "Follow the linen walkway.";
        var start = await LookAsync(player, campaign);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, firstRoute)).Outcome);
        var first = (await LookAsync(player, campaign)).Place;
        Assert.NotNull(first.ArrivalAnchorId);
        Assert.Equal(host.Explorer.LastInput!.ArrivalAnchors![1].Id, first.ArrivalAnchorId);
        Assert.Contains(first.CanonContext, citation => citation.SourceId == "public-notes" && clauses.Contains(citation.Quote));
        Assert.Equal(start.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);

        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the angled maintenance ramp.")).Outcome);
        var second = (await LookAsync(player, campaign)).Place;
        Assert.NotNull(second.ArrivalAnchorId);
        Assert.NotEqual(first.ArrivalAnchorId, second.ArrivalAnchorId);
        Assert.DoesNotContain(second.CanonContext, citation => citation.SourceId == "private-notes");
        await PlayAsync(player, campaign, "back");

        var requests = host.Explorer.Requests;
        Assert.Equal(first.Id, (await PlayAsync(player, campaign, firstRoute)).SceneId);
        Assert.Equal(first.ArrivalAnchorId, (await LookAsync(player, campaign)).Place.ArrivalAnchorId);
        Assert.Equal(requests, host.Explorer.Requests);
    }

    [Fact]
    public async Task RejectsAnUnprovidedAnchorWithoutCreatingARoute()
    {
        const string campaign = "forged-arrival-anchor";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, enrichSetting: true);
        host.Explorer.ProposalSelector = input => NewRoom(input, "claim-from-another-campaign");
        var start = await LookAsync(player, campaign);
        using var rejected = await LocalExplorationPanel.SendAsync(player, campaign,
            LocalExplorationPanel.Turn(start, "Follow the maintenance footpath."));
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.Empty((await LookAsync(player, campaign)).Passages);
    }

    private static UnchartedProposal NewRoom(UnchartedInput input, string claim)
        => new("location", $"Landing by {input.Target}", "The passage opens into a lighted landing.", "open", "",
            [new(input.EncounterFocus!.EntityKind!, "Landing Fixture", "It belongs in this room.")], ArrivalAnchorId: claim);
}

public sealed class UnchartedArrivalAnchorFixture() : UnchartedFixture(agendas: false,
    encounterConsequences: true, encounterPalette: ["mechanism"], arrivalAnchors: true);
