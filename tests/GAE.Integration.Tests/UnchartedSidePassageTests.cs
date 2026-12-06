using System.Net;
using System.Net.Http.Json;
using GAE.Discord;
using GAE.Engine.WorldForge;
using Microsoft.Extensions.DependencyInjection;

namespace GAE.Integration.Tests;

public sealed class UnchartedSidePassageTests(UnchartedSidePassageFixture host) : IClassFixture<UnchartedSidePassageFixture>
{
    [Fact]
    public async Task AFixtureOpensTheSameUndisclosedRouteForAnotherPlayerAfterRestart()
    {
        const string campaign = "side-passage-fixture";
        const string second = "side-passage-reader";
        using var admin = host.CreateAdminClient();
        using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(second, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(admin, a, b);
        await UnchartedLiveTests.PrepareAsync(admin, campaign, holdout: true);
        await FirstContactPanel.PutAsync(admin, $"{campaign}/members/{second}");
        host.Explorer.ProposalSelector = input => input.Target == "switch room" ? Draft("feature") :
            new UnchartedProposal("location", "Survey Step", "A dry step overlooks the inlet.", "open", "", []);

        var arrival = await SidePassagePanel.PlayAsync(a, campaign, "go switch room");
        Assert.Equal("arrived", arrival.Outcome);
        Assert.Equal(arrival.SceneId, (await SidePassagePanel.PlayAsync(b, campaign, "go switch room")).SceneId);
        var old = await SidePassagePanel.LookAsync(b, campaign);
        var passage = Assert.Single(old.Passages, entry => entry.Gatekeeper is not null);
        Assert.True(passage.Blocked);
        Assert.Null(passage.Destination);
        Assert.Equal("blocked", (await SidePassagePanel.PlayAsync(b, campaign, "go underpass")).Outcome);

        await SidePassagePanel.PlayAsync(a, campaign, "back");
        await SidePassagePanel.PlayAsync(a, campaign, "go observation step");
        var nearbyPrompt = host.Explorer.LastInput!;
        Assert.DoesNotContain("Below the Gate", nearbyPrompt.EstablishedPlaceNames);
        Assert.DoesNotContain(nearbyPrompt.Landmarks, landmark => landmark.Name == "Below the Gate");
        await SidePassagePanel.PlayAsync(a, campaign, "back");
        Assert.Equal(arrival.SceneId, (await SidePassagePanel.PlayAsync(a, campaign, "go switch room")).SceneId);
        var activation = new UnchartedTurn(Guid.NewGuid(), arrival.SceneId,
            (await SidePassagePanel.LookAsync(a, campaign)).Version, "activate Gateminder");
        var first = await SidePassagePanel.SubmitAsync(a, campaign, activation);
        Assert.Equal("changed", first.Outcome);
        Assert.Equal(first.Message, (await SidePassagePanel.SubmitAsync(a, campaign, activation)).Message);
        using var stale = await b.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), old.Place.Id, old.Version, "deactivate Gateminder"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var restarted = host.WithWebHostBuilder(_ => { });
        using var restored = restarted.CreateClient();
        using var login = await restored.PostAsJsonAsync("/api/dashboard/auth/login",
            new { username = second, password = FirstContactPanel.LocalTestPassword });
        login.EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(restored);
        var reopened = Assert.Single((await SidePassagePanel.LookAsync(restored, campaign)).Passages, entry => entry.Gatekeeper is not null);
        Assert.False(reopened.Blocked);
        Assert.Null(reopened.Destination);
        var requests = host.Explorer.Requests;
        var firstVisit = await SidePassagePanel.PlayAsync(restored, campaign, "go underpass");
        Assert.Equal("arrived", firstVisit.Outcome);
        Assert.Contains("Below the Gate", firstVisit.Message);
        Assert.Equal(firstVisit.SceneId, (await SidePassagePanel.PlayAsync(a, campaign, "go underpass")).SceneId);
        Assert.Equal(arrival.SceneId, (await SidePassagePanel.PlayAsync(restored, campaign, "back")).SceneId);
        Assert.Equal(requests, host.Explorer.Requests);
    }

    [Theory]
    [InlineData("npc")]
    [InlineData("creature")]
    public async Task AGuardMustGrantAccessOrActuallyBeDefeated(string kind)
    {
        var campaign = "side-passage-" + kind;
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = input => input.Dialogue is null ? Draft(kind) :
            new UnchartedProposal("encounter", "", "The minder describes the tunnel.", "open", "", []);
        await SidePassagePanel.PlayAsync(player, campaign, "go switch room");
        Assert.Equal("blocked", (await SidePassagePanel.PlayAsync(player, campaign, "go underpass")).Outcome);
        if (kind == "npc")
        {
            await SidePassagePanel.PlayAsync(player, campaign, "ask Gateminder about the underpass");
            Assert.Equal("blocked", (await SidePassagePanel.PlayAsync(player, campaign, "go underpass")).Outcome);
            var requests = host.Explorer.Requests;
            var permission = await SidePassagePanel.PlayAsync(player, campaign, "negotiate with Gateminder about opening the underpass");
            Assert.True(permission.Check?.Success);
            Assert.Contains("opens Underpass", permission.Message);
            Assert.Equal(requests, host.Explorer.Requests);
        }
        else
        {
            string? outcome = null;
            for (var attempt = 0; attempt < 4 && outcome != "victory"; attempt++)
                outcome = (await SidePassagePanel.PlayAsync(player, campaign, "attack Gateminder")).Outcome;
            Assert.Equal("victory", outcome);
        }
        Assert.Equal("arrived", (await SidePassagePanel.PlayAsync(player, campaign, "go underpass")).Outcome);
        Assert.Equal("arrived", (await SidePassagePanel.PlayAsync(player, campaign, "back")).Outcome);
    }

    [Fact]
    public async Task APassageWithAnInventedControllerCannotBeCommitted()
    {
        const string campaign = "side-passage-invalid";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        var draft = Draft("feature");
        host.Explorer.ProposalSelector = _ => draft with { SidePassage = draft.SidePassage! with { Gatekeeper = "Hidden Control" } };
        var start = await SidePassagePanel.LookAsync(player, campaign);
        using var rejected = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), start.Place.Id, start.Version, "go switch room"));
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
        Assert.Empty((await SidePassagePanel.LookAsync(player, campaign)).Passages);
    }

    [Fact]
    public async Task DiscordPermissionOpensTheDashboardRouteOnceWithoutPublishingTheDestination()
    {
        const string campaign = "side-passage-discord";
        const string second = "discord-passage-reader";
        const ulong sender = 645, channel = 646, announcements = 647;
        using var gm = host.CreateAdminClient();
        using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(second, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await UnchartedLiveTests.PrepareAsync(gm, campaign);
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{second}");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/discord/members/user/{sender}");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/discord/channel/{announcements}");
        host.Explorer.ProposalSelector = _ => Draft("npc");
        await SidePassagePanel.PlayAsync(a, campaign, "go switch room");
        await SidePassagePanel.PlayAsync(b, campaign, "go switch room");

        var gateway = new UnchartedTests.FakeExpeditionGateway();
        await Dm(5001, $"join {campaign}", host.Services);
        await Dm(5002, "map", host.Services);
        Assert.Contains(gateway.Messages, entry => entry.Channel == channel &&
            entry.Text.Contains("negotiate with Gateminder about opening Underpass"));
        const string permission = "negotiate with Gateminder about opening Underpass";
        await Task.WhenAll(Dm(5003, permission, host.Services), Dm(5003, permission, host.Services));
        Assert.Single(gateway.Messages, entry => entry.Channel == channel && entry.Text.Contains("opens Underpass"));

        var passage = Assert.Single((await SidePassagePanel.LookAsync(b, campaign)).Passages, item => item.Name == "Underpass");
        Assert.False(passage.Blocked);
        Assert.Null(passage.Destination);
        var entry = await SidePassagePanel.PlayAsync(b, campaign, "go underpass");
        Assert.Equal("arrived", entry.Outcome);

        using var restarted = host.WithWebHostBuilder(_ => { });
        await Dm(5004, "go underpass", restarted.Services);
        Assert.Equal(entry.SceneId, (await SidePassagePanel.LookAsync(a, campaign)).Place.Id);
        await Dm(5003, permission, restarted.Services);
        Assert.Single(gateway.Messages, item => item.Channel == channel && item.Text.Contains("opens Underpass"));
        Assert.Contains(gateway.Messages, item => item.Channel == announcements);
        Assert.DoesNotContain(gateway.Messages, item => item.Channel == announcements && item.Text.Contains("Below the Gate"));

        async Task Dm(ulong messageId, string text, IServiceProvider services)
        {
            await using var scope = services.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<UnchartedDiscordDispatcher>();
            Assert.True(await dispatcher.ReceiveAsync(new UnchartedDiscordMessage(messageId, sender, channel, true, text), gateway, default));
        }
    }

    private static UnchartedProposal Draft(string kind) => new("location", "Switch Room", "Rain rattles over the Underpass.",
        "open", "", [new(kind, "Gateminder", "It controls entry to the Underpass.")],
        SidePassage: new("Underpass", "Gateminder", "Below the Gate", "A dry gallery beneath the flood bank."));
}

public sealed class UnchartedSidePassageFixture() : UnchartedFixture(agendas: false, consequentialPassages: true);

internal static class SidePassagePanel
{
    internal static Task<UnchartedScene> LookAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    internal static async Task<UnchartedResult> PlayAsync(HttpClient player, string campaign, string action)
    {
        var scene = await LookAsync(player, campaign);
        return await SubmitAsync(player, campaign, new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, action));
    }

    internal static Task<UnchartedResult> SubmitAsync(HttpClient player, string campaign, UnchartedTurn turn)
        => FirstContactPanel.PostAsync<UnchartedResult>(player, $"{campaign}/uncharted/turns", turn);
}
