using GAE.Engine.WorldForge;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedClueRoutesTests(UnchartedClueRoutesFixture host) : IClassFixture<UnchartedClueRoutesFixture>
{
    [Fact]
    public async Task CluesUseKnownReturnableRoutesAndGuideTheExplorerThroughExistingPassages()
    {
        const string campaign = "clue-return-route";
        const string otherActor = "clue-route-newcomer";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        using var other = await host.CreateRegisteredClientAsync(otherActor, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, player, other);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{otherActor}");
        host.Explorer.ProposalSelector = Proposal;

        var nearby = await PlayAsync(player, campaign, "go watch office");
        Assert.Equal("arrived", nearby.Outcome);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("blocked", (await PlayAsync(player, campaign, "go forward quay")).Outcome);
        Assert.Equal("changed", (await PlayAsync(player, campaign, "activate Release for forward quay")).Outcome);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go forward quay")).Outcome);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("changed", (await PlayAsync(player, campaign, "deactivate Release for forward quay")).Outcome);

        var annex = await PlayAsync(player, campaign, "go ledger annex");
        Assert.Equal("arrived", annex.Outcome);
        await PlayAsync(other, campaign, "go ledger annex");
        Assert.Equal("nothing", (await PlayAsync(other, campaign, "search an unvisited connection")).Outcome);
        Assert.Null(host.Explorer.LastInput!.KnownResidents);

        var beforeSearch = host.Explorer.Requests;
        Assert.Equal("encounter", (await PlayAsync(player, campaign, "search the shelf")).Outcome);
        var resident = Assert.Single(host.Explorer.LastInput!.KnownResidents!);
        Assert.Equal("Watch Clerk", resident.Name);
        Assert.Equal(4, resident.RoundTripSteps);
        Assert.Equal(0, resident.PriorClues);
        Assert.Null((await LookAsync(other, campaign)).FollowUps);

        var clue = Assert.Single((await LookAsync(player, campaign)).FollowUps!);
        Assert.False(clue.Here);
        Assert.NotNull(clue.NextPassage);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, $"go {clue.NextPassage}")).Outcome);
        var onTheWay = Assert.Single((await LookAsync(player, campaign)).FollowUps!);
        Assert.Equal("watch office", onTheWay.NextPassage);
        Assert.Equal(nearby.SceneId, (await PlayAsync(player, campaign, $"go {onTheWay.NextPassage}")).SceneId);
        var arrived = Assert.Single((await LookAsync(player, campaign)).FollowUps!);
        Assert.True(arrived.Here);
        Assert.Null(arrived.NextPassage);
        Assert.Contains("The docket was an overnight transfer.", (await PlayAsync(player, campaign, arrived.Command)).Message);
        Assert.Equal(beforeSearch + 1, host.Explorer.Requests);

        await PlayAsync(player, campaign, "back");
        await PlayAsync(player, campaign, "activate Release for forward quay");
        await PlayAsync(player, campaign, "go ledger annex");
        Assert.Equal("encounter", (await PlayAsync(player, campaign, "search the drawer")).Outcome);
        var candidates = host.Explorer.LastInput!.KnownResidents!;
        Assert.Collection(candidates,
            first => { Assert.Equal("Quay Historian", first.Name); Assert.Equal(0, first.PriorClues); Assert.Equal(4, first.RoundTripSteps); },
            second => { Assert.Equal("Watch Clerk", second.Name); Assert.Equal(1, second.PriorClues); Assert.Equal(4, second.RoundTripSteps); });

        await PlayAsync(other, campaign, "back");
        var planning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var continuePlanning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Explorer.BeforeProposalAsync = async (input, ct) =>
        {
            if (input.Target == "the upper drawer")
            {
                planning.TrySetResult();
                await continuePlanning.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
            }
        };
        var search = PlayAsync(player, campaign, "search the upper drawer");
        try
        {
            await planning.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal("changed", (await PlayAsync(other, campaign, "deactivate Release for forward quay")).Outcome);
        }
        finally
        {
            continuePlanning.TrySetResult();
        }
        var existingObject = await search;
        Assert.Equal("encounter", existingObject.Outcome);
        var closed = await LookAsync(player, campaign);
        Assert.Contains(closed.Entities, item => item.Name == "Wind slip");
        Assert.DoesNotContain(closed.FollowUps!, clue => clue.Artifact == "Wind slip");
        Assert.Null(Assert.Single(closed.FollowUps!, clue => clue.Artifact == "Dispatch tally").NextPassage);
    }

    private static UnchartedProposal Proposal(UnchartedInput input)
    {
        if (input.Action == "search")
        {
            if (input.KnownResidents is not { Count: > 0 } residents)
                return new("nothing", "", "The folds of the ledger offer no useful lead.", "open", "", []);

            var artifact = input.Target switch
            {
                "the shelf" => "Folded docket",
                "the upper drawer" => "Wind slip",
                _ => "Dispatch tally"
            };
            var resident = input.Target == "the upper drawer" ? residents.Single(entry => entry.Name == "Quay Historian") : residents[0];
            return new("encounter", "", $"You find a {artifact}.", "open", "", [new("object", artifact, "A folded ledger slip.")],
                Clue: new(artifact, resident.Id, "The docket was an overnight transfer."));
        }

        return input.Target switch
        {
            "watch office" => new("location", "Watch Office", "A clerk watches the ledger desk.", "open", "",
                [new("npc", "Watch Clerk", "The clerk used the ledger for overnight transfers.")]),
            "forward quay" => new("location", "Forward Quay", "An historian waits on the quay.", "control", "",
                [new("npc", "Quay Historian", "The historian compiled the transfer ledger.")]),
            "ledger annex" => new("location", "Ledger Annex", "The ledger lies beneath the shelves.", "open", "", []),
            _ => throw new InvalidOperationException($"Unexpected route {input.Target}.")
        };
    }
}

public sealed class UnchartedClueRoutesFixture() : UnchartedFixture(agendas: false, clueFollowUps: true, routeAwareClues: true);
