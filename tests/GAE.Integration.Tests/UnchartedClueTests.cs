using System.Net;
using System.Net.Http.Json;
using GAE.Discord;
using GAE.Engine.WorldForge;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedClueTests(UnchartedClueFixture host, ITestOutputHelper output) : IClassFixture<UnchartedClueFixture>
{
    private const string Resident = "Keeper Iona";
    private const string Artifact = "Folded weather tag";
    private const string Answer = "The three cuts came from a late crossing during the spring survey.";
    private const string Search = "search beneath the low shelf";

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, true)]
    public async Task RehearsesTheLongAdventuresWithThreeClueDetoursPerSetting(int travelLimit, bool unlockedRoutes)
    {
        host.Explorer.ProposalSelector = input =>
        {
            if (input.Action == "follow")
                return new("location", $"Scene at {input.Target}", "A surveyor waits at a junction.", "open", "",
                    [new("npc", $"Surveyor from {input.Target}", "The surveyor recognizes dated survey slips.")]);
            if (input.Action == "search" && input.KnownResidents is { Count: > 0 } residents)
            {
                var artifact = $"Slip from {input.Scene.Place.Name}";
                return new("encounter", "", $"You find {artifact}.", "open", "",
                    [new("object", artifact, "The slip has a faint date.")],
                    Clue: new(artifact, residents[0].Id, "That faint date marks the first time the route was surveyed."));
            }
            return input.Dialogue is not null
                ? new("encounter", "", "The surveyor examines the path.", "open", "", [])
                : new("nothing", "", "There is nothing else immediately visible.", "open", "", []);
        };

        var runs = await UnchartedLiveTests.RunLongAdventuresAsync(host, usage: null, output, combatAware: true,
            pursueClues: true, clueTravelLimit: travelLimit, unlockedClueRoutes: unlockedRoutes,
            campaignPrefix: $"clue-rehearsal-{travelLimit}");

        Assert.All(runs, run =>
        {
            Assert.True(run.Found >= 3);
            Assert.Equal(3, run.Attempted);
            Assert.Equal(3, run.Confirmed);
            Assert.Equal(3, run.Returned);
            Assert.Equal(9, run.Actions);
            Assert.Equal(0, run.MissedReturns);
        });
    }

    [Fact]
    public async Task AFoundClueSupportsOneSharedInterpretationAfterReturningAndRestarting()
    {
        const string campaign = "clue-return";
        const string witness = "clue-witness";
        const ulong sender = 751, channel = 752;
        using var gm = host.CreateAdminClient();
        using var finder = host.CreateUserClient();
        using var other = await host.CreateRegisteredClientAsync(witness, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, finder, other);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{witness}");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/discord/members/{witness}/{sender}");
        host.Explorer.ProposalSelector = input => input.Action == "search" ? Discovery(input) : Setup(input);
        var office = await EnterArchiveAsync(finder, campaign);
        await ClueRoomAsync(finder, campaign);

        var found = await PlayAsync(finder, campaign, Search);
        var clue = Assert.Single((await LookAsync(finder, campaign)).FollowUps!);
        Assert.Contains(Resident, found.Message);
        Assert.DoesNotContain(Answer, found.Message);
        Assert.False(clue.Here);
        Assert.False(clue.Confirmed);
        Assert.Equal("blocked", (await PlayAsync(finder, campaign, clue.Command)).Outcome);

        Assert.Equal(office.Place.Id, (await PlayAsync(finder, campaign, "back")).SceneId);
        await EnterArchiveAsync(other, campaign);
        var unknown = await PlayAsync(other, campaign, clue.Command);
        Assert.Equal("blocked", unknown.Outcome);
        Assert.DoesNotContain(Answer, unknown.Message);
        Assert.Null((await LookAsync(other, campaign)).FollowUps);

        await ClueRoomAsync(other, campaign);
        Assert.DoesNotContain(Resident, (await PlayAsync(other, campaign, Search)).Message);
        Assert.Null((await LookAsync(other, campaign)).FollowUps);
        Assert.Contains(Resident, (await PlayAsync(other, campaign, $"inspect {Artifact}")).Message);
        await PlayAsync(other, campaign, "back");
        var here = await LookAsync(finder, campaign);
        var request = new UnchartedTurn(Guid.NewGuid(), here.Place.Id, here.Version, clue.Command);
        var competing = request with { ActionId = Guid.NewGuid() };
        var callsBefore = host.Explorer.Requests;
        var route = FirstContactPanel.Route($"{campaign}/uncharted/turns");
        var finderTask = finder.PostAsJsonAsync(route, request);
        var otherTask = other.PostAsJsonAsync(route, competing);
        await Task.WhenAll(finderTask, otherTask);
        using var finderResponse = await finderTask;
        using var otherResponse = await otherTask;
        Assert.Contains(HttpStatusCode.Conflict, new[] { finderResponse.StatusCode, otherResponse.StatusCode });
        var winner = finderResponse.IsSuccessStatusCode ? finderResponse : otherResponse;
        winner.EnsureSuccessStatusCode();
        var confirmed = (await winner.Content.ReadFromJsonAsync<UnchartedResult>())!;
        Assert.Equal("encounter", confirmed.Outcome);
        Assert.Contains(Answer, confirmed.Message);
        Assert.Null(confirmed.Check);
        var replay = finderResponse.IsSuccessStatusCode ? await SubmitAsync(finder, campaign, request)
            : await SubmitAsync(other, campaign, competing);
        Assert.Equal(confirmed, replay);
        Assert.Equal(callsBefore, host.Explorer.Requests);
        Assert.True(Assert.Single((await LookAsync(other, campaign)).FollowUps!).Confirmed);

        using var restarted = host.WithWebHostBuilder(_ => { });
        using var resumed = await UnchartedCluePanel.LoginAsync(restarted.CreateClient(), witness, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(resumed);
        var throughRestart = Assert.Single((await LookAsync(resumed, campaign)).FollowUps!);
        Assert.True(throughRestart is { Here: true, Confirmed: true });
        var review = await PlayAsync(resumed, campaign, throughRestart.Command);
        Assert.Equal("observed", review.Outcome);
        Assert.Contains(Answer, review.Message);
        var history = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(resumed, $"{campaign}/uncharted/journal");
        Assert.Single(history, entry => entry.Event.Contains("corroborated"));
        Assert.DoesNotContain(history, entry => entry.Event.Contains(Answer));

        await using var discord = restarted.Services.CreateAsyncScope();
        var gateway = new UnchartedTests.FakeExpeditionGateway();
        var dispatcher = discord.ServiceProvider.GetRequiredService<UnchartedDiscordDispatcher>();
        Assert.True(await dispatcher.ReceiveAsync(new UnchartedDiscordMessage(7001, sender, channel, true, $"join {campaign}"),
            gateway, default));
        Assert.True(await dispatcher.ReceiveAsync(new UnchartedDiscordMessage(7002, sender, channel, true, "map"), gateway, default));
        Assert.Contains(gateway.Messages, entry => entry.Channel == channel && entry.Text.Contains(clue.Command));
        Assert.True(await dispatcher.ReceiveAsync(new UnchartedDiscordMessage(7003, sender, channel, true, clue.Command), gateway, default));
        Assert.Contains(gateway.Messages, entry => entry.Channel == channel && entry.Text.Contains(Answer));

        const string different = "clue-other-campaign";
        await UnchartedLiveTests.PrepareAsync(gm, different, holdout: true);
        await FirstContactPanel.PutAsync(gm, $"{different}/members/{witness}");
        await EnterArchiveAsync(other, different);
        Assert.Null((await LookAsync(other, different)).FollowUps);
        Assert.Equal("blocked", (await PlayAsync(other, different, clue.Command)).Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClueMustReferToAnEligibleResidentAndNewLocalObject(bool forgedResident)
    {
        var campaign = forgedResident ? "clue-forged-resident" : "clue-forged-object";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: true);
        host.Explorer.ProposalSelector = input =>
        {
            if (input.Action != "search")
                return Setup(input);
            var proposed = Discovery(input);
            return proposed with { Clue = forgedResident ? proposed.Clue! with { ResidentId = "elsewhere" }
                : proposed.Clue! with { Artifact = "A different object" } };
        };
        await EnterArchiveAsync(player, campaign);
        var before = await ClueRoomAsync(player, campaign);
        var turn = new UnchartedTurn(Guid.NewGuid(), before.Place.Id, before.Version, Search);
        using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var unchanged = await LookAsync(player, campaign);
        Assert.Equal(before.Entities.ToArray(), unchanged.Entities.ToArray());
        Assert.Equal(before.Version, unchanged.Version);
        Assert.Null(unchanged.FollowUps);
    }

    private static UnchartedProposal Discovery(UnchartedInput input)
        => new("encounter", "", "A folded weather tag is wedged against the shelf.", "open", "",
            [new("object", Artifact, "There are three cuts through the corner of the tag.")],
            Clue: new(Artifact, Assert.Single(input.KnownResidents!).Id, Answer));

    private static UnchartedProposal Setup(UnchartedInput input) => UnchartedCluePanel.Setup(
        input.Target, new("npc", Resident, "Iona kept crossing records during the spring survey."),
        "The surveyors maintain a dry archive here.", "A low shelf holds discarded patrol and crossing records.");

    private static async Task<UnchartedScene> EnterArchiveAsync(HttpClient player, string campaign)
    {
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go survey archive")).Outcome);
        return await LookAsync(player, campaign);
    }

    private static async Task<UnchartedScene> ClueRoomAsync(HttpClient player, string campaign)
    {
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go store room")).Outcome);
        return await LookAsync(player, campaign);
    }
}

public sealed class UnchartedClueFixture() : UnchartedFixture(agendas: false, clueFollowUps: true);

internal static class UnchartedCluePanel
{
    internal static UnchartedProposal Setup(string target, UnchartedEntityDraft resident, string archive, string store)
        => target switch
        {
            "survey archive" => new("location", "Survey Archive", archive, "open", "", [resident]),
            "store room" => new("location", "Store Room", store, "open", "", []),
            _ => throw new InvalidOperationException($"Unexpected setup destination {target}.")
        };

    internal static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }
}
