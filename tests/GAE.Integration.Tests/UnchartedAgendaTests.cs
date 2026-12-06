using System.Net;
using System.Net.Http.Json;
using GAE.Engine.Data;
using GAE.Engine.WorldForge;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GAE.Integration.Tests;

public sealed class UnchartedAgendaTests(UnchartedAgendaFixture host) : IClassFixture<UnchartedAgendaFixture>
{
    [Fact]
    public async Task ASharedAgendaGetsUrgentAndResolvesOnceAcrossPlayersAndRestart()
    {
        const string campaign = "agenda-workshop";
        const string second = "agenda-reader";
        using var gm = host.CreateAdminClient();
        using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(second, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await SetUpAsync(gm, campaign, second);

        var destination = (await PlayAsync(a, campaign, "Follow the regulator workshop")).SceneId;
        Assert.Equal(destination, (await PlayAsync(b, campaign, "go regulator workshop")).SceneId);
        var initial = await LookAsync(b, campaign);
        var agenda = Assert.Single(initial.Agendas!);
        Assert.Equal("open", agenda.Stage);
        Assert.Equal("Brass Regulator", agenda.Fixture);
        Assert.Equal("Sealwright Iona", agenda.Npc);
        var originalSheet = await FirstContactPanel.GetAsync<UnchartedSheet>(a, $"{campaign}/uncharted/sheet");

        await PlayAsync(a, campaign, "look");
        await PlayAsync(a, campaign, "inspect Brass Regulator");
        await PlayAsync(a, campaign, "talk to Sealwright Iona");
        await PlayAsync(b, campaign, "talk to Sealwright Iona");
        Assert.Equal("open", Assert.Single((await LookAsync(b, campaign)).Agendas!).Stage);
        var warning = await PlayAsync(a, campaign, "talk to Sealwright Iona");
        Assert.Contains("Sealwright Iona is urgently waiting for Brass Regulator to be activated.", warning.Message);
        Assert.Equal("urgent", Assert.Single((await LookAsync(b, campaign)).Agendas!).Stage);
        using var stale = await b.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), initial.Place.Id, initial.Version, "activate Brass Regulator"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var current = await LookAsync(a, campaign);
        var request = new UnchartedTurn(Guid.NewGuid(), current.Place.Id, current.Version, "activate Brass Regulator");
        var resolved = await SubmitAsync(a, campaign, request);
        const string confirmation = "Sealwright Iona's request to activate Brass Regulator is fulfilled.";
        const string thanks = "Thank you for activating Brass Regulator for me.";
        Assert.Contains(confirmation, resolved.Message);
        Assert.DoesNotContain(agenda.Goal, resolved.Message);
        Assert.Equal(resolved, await SubmitAsync(a, campaign, request));
        Assert.Equal("resolved", Assert.Single((await LookAsync(b, campaign)).Agendas!).Stage);
        Assert.DoesNotContain(confirmation, (await PlayAsync(b, campaign, "activate Brass Regulator")).Message);
        var sheet = await FirstContactPanel.GetAsync<UnchartedSheet>(a, $"{campaign}/uncharted/sheet");
        Assert.Equal(originalSheet.Gold + 2, sheet.Gold); // The existing one-time fixture achievement.
        Assert.Single(sheet.Achievements!, name => name == "In Charge of a Small Click");
        Assert.Equal(originalSheet.Inventory.Select(item => (item.Id, item.Name, item.Quantity, item.Type)),
            sheet.Inventory.Select(item => (item.Id, item.Name, item.Quantity, item.Type)));
        Assert.Equal(originalSheet.Hp, sheet.Hp);
        Assert.Equal(originalSheet.Xp, sheet.Xp);

        using var restarted = host.WithWebHostBuilder(_ => { });
        using var restored = restarted.CreateClient();
        using var login = await restored.PostAsJsonAsync("/api/dashboard/auth/login",
            new { username = second, password = FirstContactPanel.LocalTestPassword });
        login.EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(restored);
        Assert.Equal("resolved", Assert.Single((await LookAsync(restored, campaign)).Agendas!).Stage);
        await PlayAsync(restored, campaign, "back");
        Assert.Null((await LookAsync(restored, campaign)).Agendas);
        Assert.Equal(destination, (await PlayAsync(restored, campaign, "go regulator workshop")).SceneId);
        Assert.Equal("resolved", Assert.Single((await LookAsync(restored, campaign)).Agendas!).Stage);
        Assert.Equal("changed", (await PlayAsync(restored, campaign, "deactivate Brass Regulator")).Outcome);
        Assert.DoesNotContain(confirmation, (await PlayAsync(restored, campaign, "activate Brass Regulator")).Message);
        var otherReply = await PlayAsync(restored, campaign, "Ask Sealwright Iona about my help with Brass Regulator.");
        Assert.DoesNotContain(thanks, otherReply.Message);

        using var helper = restarted.CreateClient();
        using var helperLogin = await helper.PostAsJsonAsync("/api/dashboard/auth/login", new
        {
            username = GaeWebApplicationFactory.DefaultUserUsername,
            password = GaeWebApplicationFactory.DefaultUserPassword
        });
        helperLogin.EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(helper);
        var reply = await PlayAsync(helper, campaign, "Ask Sealwright Iona about my help with Brass Regulator.");
        Assert.True(reply.Check?.Success);
        Assert.Contains(thanks, reply.Message);
    }

    [Fact]
    public async Task AgendaReferencesAreLocalAndPrivateIntroductionsStayPrivate()
    {
        const string campaign = "agenda-introduction";
        const string second = "agenda-observer";
        using var gm = host.CreateAdminClient();
        using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(second, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await SetUpAsync(gm, campaign, second);
        await PlayAsync(b, campaign, "go unwired workshop");
        Assert.Null((await LookAsync(b, campaign)).Agendas);

        using var previewResponse = await a.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/origin/preview"),
            new UnchartedOriginRequest(Guid.NewGuid(), 0, "random", ""));
        previewResponse.EnsureSuccessStatusCode();
        var preview = (await previewResponse.Content.ReadFromJsonAsync<UnchartedOrigin>())!;
        using var accept = await a.PutAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/origin/{preview.Revision}/accept"), new { });
        accept.EnsureSuccessStatusCode();
        await PlayAsync(a, campaign, "go regulator workshop");
        var privateScene = await LookAsync(a, campaign);
        Assert.Single(privateScene.Agendas!);
        Assert.Null((await LookAsync(b, campaign)).Agendas);
        using var spoofed = await b.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), privateScene.Place.Id, privateScene.Version, "activate Brass Regulator"));
        Assert.Equal(HttpStatusCode.Conflict, spoofed.StatusCode);
        var target = Assert.Single(privateScene.Entities, entity => entity.Kind == "feature");
        var intervention = new UnchartedIntervention(Guid.NewGuid(), "feature", "user", privateScene.Place.Id,
            privateScene.Version, target.Id, true);
        using var staged = await gm.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/gm/reviews"), intervention);
        staged.EnsureSuccessStatusCode();

        // A database clock adjustment between creation and approval cannot undo an existing objective.
        var factory = host.Services.GetRequiredService<IDbContextFactory<GaeDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE uc_agenda SET created=clock_timestamp()+interval '1 hour' WHERE campaign={campaign} AND place={privateScene.Place.Id}"));
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/gm/reviews/{intervention.Id}/true");
        Assert.Equal("resolved", Assert.Single((await LookAsync(a, campaign)).Agendas!).Stage);
        Assert.Null((await LookAsync(b, campaign)).Agendas);
        var reply = await PlayAsync(a, campaign, "Ask Sealwright Iona about my help with Brass Regulator.");
        Assert.DoesNotContain("Thank you for activating", reply.Message);
    }

    [Fact]
    public async Task DiscoveringALocalAgendaDoesNotSpendItsFirstTurn()
    {
        const string campaign = "agenda-local-clock";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        using var create = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, "Night Survey", "Cooperative"));
        create.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
        host.Explorer.ProposalSelector = _ => new UnchartedProposal("encounter", "", "A lantern keeper steps into view.", "open", "",
            [new("npc", "Lantern Keeper", "She is looking for the reset switch."),
                new("feature", "Reset Switch", "The switch resets the lantern.")],
            Agenda: new("Lantern Keeper", "Reset Switch", "Reset the lantern before the next observation."));
        try
        {
            Assert.Equal("encounter", (await PlayAsync(player, campaign, "Search for a signal.")).Outcome);
            await PlayAsync(player, campaign, "talk to Lantern Keeper");
            await PlayAsync(player, campaign, "talk to Lantern Keeper");
            Assert.Equal("open", Assert.Single((await LookAsync(player, campaign)).Agendas!).Stage);
            await PlayAsync(player, campaign, "talk to Lantern Keeper");
            Assert.Equal("urgent", Assert.Single((await LookAsync(player, campaign)).Agendas!).Stage);
        }
        finally
        {
            host.Explorer.ProposalSelector = null;
        }
    }

    private static async Task SetUpAsync(HttpClient gm, string campaign, string second)
    {
        using var create = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"), new ContactCampaign(campaign, "Night Workshop", "A tired harbor watch"));
        create.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{second}");
    }

    private static Task<UnchartedScene> LookAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    private static async Task<UnchartedResult> PlayAsync(HttpClient player, string campaign, string command)
    {
        var scene = await LookAsync(player, campaign);
        return await SubmitAsync(player, campaign, new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, command));
    }

    private static async Task<UnchartedResult> SubmitAsync(HttpClient player, string campaign, UnchartedTurn turn)
    {
        using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
    }
}

public sealed class UnchartedAgendaFixture : UnchartedFixture
{
    public UnchartedAgendaFixture() : base(agendas: true, groundedDialogue: true)
    {
        Explorer.DialogueSelector = (input, _) => Task.FromResult(new UnchartedDialogueChoice(
            input.Details.FirstOrDefault(detail => detail.Text.Contains("Thank you for activating", StringComparison.Ordinal))?.Id ?? "",
            "plain"));
    }
}
