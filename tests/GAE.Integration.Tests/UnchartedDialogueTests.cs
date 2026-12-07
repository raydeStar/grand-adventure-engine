using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GAE.Dashboard.Api.Services;
using GAE.Core.Interfaces;
using GAE.Core.Models;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace GAE.Integration.Tests;

public sealed class UnchartedDialogueTests(UnchartedDialogueFixture host) : IClassFixture<UnchartedDialogueFixture>
{
    [Fact]
    public async Task ReplyRequiresBothGrantsAndOnlyReportsAnEligibleDetail()
    {
        const string campaign = "dialogue-scope";
        const string observer = "dialogue-onlooker";
        using var admin = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        using var other = await host.CreateRegisteredClientAsync(observer, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(admin, player, other);
        var before = await PrepareAsync(admin, player, campaign);
        await FirstContactPanel.PutAsync(admin, $"{campaign}/members/{observer}");
        using var arrive = await SendAsync(other, campaign, await SceneAsync(other, campaign), "go regulator workshop");
        arrive.EnsureSuccessStatusCode();
        var npc = Assert.Single(before.Entities, entity => entity.Kind == "npc");
        var selectedNpc = Assert.Single(await FirstContactPanel.GetAsync<ContactKnowledgeNpc[]>(admin,
            $"{campaign}/knowledge-npcs?query=workshop"));
        Assert.Equal(new ContactKnowledgeNpc(npc.Id, npc.Name, before.Place.Name, null), selectedNpc);
        using var playerSearch = await player.GetAsync(FirstContactPanel.Route($"{campaign}/knowledge-npcs?query=workshop"));
        Assert.Equal(HttpStatusCode.Forbidden, playerSearch.StatusCode);
        using var emptyCampaign = await admin.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign("other-dialogue-scope", "Another workshop", "Quiet"));
        emptyCampaign.EnsureSuccessStatusCode();
        Assert.Empty(await FirstContactPanel.GetAsync<ContactKnowledgeNpc[]>(admin,
            "other-dialogue-scope/knowledge-npcs?query=workshop"));
        host.Explorer.DialogueSelector = (input, _) => Task.FromResult(ChooseRegisterCode(input));

        var unknown = await ReadReplyAsync(player, campaign, before, npc);
        Assert.Contains("“I don't know.”", unknown.Message);
        Assert.DoesNotContain("papergull", unknown.Message);
        await GrantAsync(admin, campaign, "player", "user", granted: true);
        Assert.DoesNotContain("papergull", (await ReadReplyAsync(player, campaign, before, npc)).Message);
        await GrantAsync(admin, campaign, "npc", selectedNpc.Id, granted: true);

        var answer = await ReadReplyAsync(player, campaign, before, npc);
        Assert.True(answer.Check?.Success);
        Assert.Equal("encounter", answer.Outcome);
        Assert.Contains("papergull", answer.Message);
        Assert.Contains(npc.Name, answer.Message);
        Assert.DoesNotContain("papergull", (await ReadReplyAsync(other, campaign, await SceneAsync(other, campaign), npc)).Message);
        var after = await SceneAsync(player, campaign);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.Entities.ToArray(), after.Entities.ToArray());
        var journal = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(player, $"{campaign}/uncharted/journal");
        Assert.DoesNotContain(journal, entry => entry.Event.Contains("papergull", StringComparison.Ordinal));
        Assert.Contains(journal, entry => entry.Turn?.Message == answer.Message && entry.Command!.Contains("register code"));
        var bystander = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(other, $"{campaign}/uncharted/journal");
        Assert.DoesNotContain(bystander, entry => entry.Turn?.Message.Contains("papergull") == true);
        Assert.Contains(bystander, entry => entry.Event.Contains(npc.Name) && entry.Command is null && entry.Turn is null);
        await GrantAsync(admin, campaign, "npc", npc.Id, granted: false);
        var revoked = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(player, $"{campaign}/uncharted/journal");
        Assert.DoesNotContain(revoked, entry => entry.Turn?.Message.Contains("papergull") == true);
        await GrantAsync(admin, campaign, "npc", npc.Id, granted: true);
        var restored = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(player, $"{campaign}/uncharted/journal");
        Assert.Contains(restored, entry => entry.Turn?.Message == answer.Message);

        host.Explorer.DialogueSelector = (_, _) => Task.FromResult(new UnchartedDialogueChoice("invented-detail", "plain"));
        using var rejected = await SendAsync(player, campaign, before, $"Ask {npc.Name} about a secret exit.");
        Assert.Equal(HttpStatusCode.BadGateway, rejected.StatusCode);
    }

    [Fact]
    public async Task SpokenAuditAndOpeningConversationGiveThePlayerARealLead()
    {
        const string campaign = "spoken-audit";
        using var admin = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(admin, player);
        var scene = await PrepareAsync(admin, player, campaign);
        await FirstContactPanel.ImportAsync(admin, campaign, "bell", "On the current timeline the annual lift audit begins at the next bell.", "public");
        await FirstContactPanel.PutAsync(admin, $"{campaign}/sources/bell/publish/1");
        var npc = Assert.Single(scene.Entities, entity => entity.Kind == "npc");
        host.Explorer.DialogueSelector = (input, _) =>
        {
            Assert.Equal(npc.Description, input.SpeakerDescription);
            var topic = input.Topic.StartsWith("Opening conversation.") ? "inactive" : "annual lift audit";
            var selected = Assert.Single(input.Details, detail => detail.Text.Contains(topic, StringComparison.OrdinalIgnoreCase));
            return Task.FromResult(new UnchartedDialogueChoice(selected.Id, "plain"));
        };
        using var answer = await SendAsync(player, campaign, scene, $"ask {npc.Name} about the upcoming lift audit");
        answer.EnsureSuccessStatusCode();
        Assert.Contains("“The annual lift audit begins at the next bell.”", (await answer.Content.ReadFromJsonAsync<UnchartedResult>())!.Message);
        using var greeting = await SendAsync(player, campaign, scene, $"talk to {npc.Name}");
        greeting.EnsureSuccessStatusCode();
        var reply = (await greeting.Content.ReadFromJsonAsync<UnchartedResult>())!;
        Assert.Equal("inspect Brass Regulator", reply.RoomAction);
        using var follow = await SendAsync(player, campaign, scene, reply.RoomAction!);
        follow.EnsureSuccessStatusCode();
        Assert.Equal("observed", (await follow.Content.ReadFromJsonAsync<UnchartedResult>())!.Outcome);
    }

    [Fact]
    public async Task AFailedConversationRollGivesALocalLeadWithoutWaitingForANarrator()
    {
        const string campaign = "quick-refusal";
        using var admin = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(admin, player);
        var before = await PrepareAsync(admin, player, campaign);
        var npc = Assert.Single(before.Entities, entity => entity.Kind == "npc");
        var dice = new Mock<IProbabilityEngine>();
        dice.Setup(engine => engine.RollSkillCheck("negotiate", It.IsAny<int>())).Returns((string skill, int modifier) =>
            new DiceRoll { Purpose = skill, Expression = "1d20", IndividualRolls = [1], Modifier = modifier, Total = 1 + modifier });
        using var app = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        }));
        host.Explorer.DialogueSelector = (_, _) => throw new InvalidOperationException("A refused disclosure needs no model call.");
        using var actor = app.CreateClient();
        using var login = await actor.PostAsJsonAsync("/api/dashboard/auth/login", new
        {
            username = GaeWebApplicationFactory.DefaultUserUsername, password = GaeWebApplicationFactory.DefaultUserPassword
        });
        login.EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(actor);
        var turn = new UnchartedTurn(Guid.NewGuid(), before.Place.Id, before.Version, $"ask {npc.Name} about the audit");
        for (var delivery = 0; delivery < 2; delivery++)
        {
            using var response = await actor.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
            response.EnsureSuccessStatusCode();
            var reply = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            Assert.False(reply.Check!.Success);
            Assert.Equal(1, Assert.Single(Assert.Single(reply.Rolls!).Dice));
            Assert.Equal("inspect Brass Regulator", reply.RoomAction);
        }
        dice.Verify(engine => engine.RollSkillCheck("negotiate", It.IsAny<int>()), Times.Once);
    }

    [Fact]
    public async Task ARevokedGrantCannotEscapeThroughAnInFlightReply()
    {
        const string campaign = "dialogue-revocation";
        using var admin = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(admin, player);
        var before = await PrepareAsync(admin, player, campaign);
        var npc = Assert.Single(before.Entities, entity => entity.Kind == "npc");
        await GrantAsync(admin, campaign, "player", "user", granted: true);
        await GrantAsync(admin, campaign, "npc", npc.Id, granted: true);
        var selected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Explorer.DialogueSelector = async (input, ct) =>
        {
            var choice = ChooseRegisterCode(input);
            Assert.NotEmpty(choice.Detail);
            selected.SetResult();
            await resume.Task.WaitAsync(ct);
            return choice;
        };

        var acting = SendAsync(player, campaign, before, $"Ask {npc.Name} about the Arum register code.");
        try
        {
            await selected.Task.WaitAsync(TimeSpan.FromSeconds(20));
            await GrantAsync(admin, campaign, "npc", npc.Id, granted: false);
        }
        finally
        {
            resume.SetResult();
        }

        using var response = await acting;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain("papergull", await response.Content.ReadAsStringAsync());
        host.Explorer.DialogueSelector = (input, _) => Task.FromResult(ChooseRegisterCode(input));
        Assert.DoesNotContain("papergull", (await ReadReplyAsync(player, campaign, before, npc)).Message);
    }

    private static UnchartedDialogueChoice ChooseRegisterCode(UnchartedDialogueInput input)
    {
        var detail = input.Details.FirstOrDefault(option => option.Text.Contains("papergull", StringComparison.Ordinal));
        return new UnchartedDialogueChoice(detail?.Id ?? "", "quiet");
    }

    private static async Task<UnchartedScene> PrepareAsync(HttpClient admin, HttpClient player, string campaign)
    {
        using var created = await admin.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, "Arum", "Quiet cooperation"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(admin, $"{campaign}/members/user");
        await FirstContactPanel.ImportAsync(admin, campaign, "register", "The register code of Arum is papergull.", "restricted");
        await FirstContactPanel.PutAsync(admin, $"{campaign}/sources/register/publish/1");
        var start = await SceneAsync(player, campaign);
        using var travel = await SendAsync(player, campaign, start, "go regulator workshop");
        travel.EnsureSuccessStatusCode();
        return await SceneAsync(player, campaign);
    }

    private static async Task GrantAsync(HttpClient admin, string campaign, string kind, string subject, bool granted)
    {
        using var response = await admin.PutAsJsonAsync(FirstContactPanel.Route($"{campaign}/sources/register/grant"),
            new { kind, subject, granted });
        response.EnsureSuccessStatusCode();
    }

    private static Task<UnchartedScene> SceneAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    private static async Task<UnchartedResult> ReadReplyAsync(HttpClient player, string campaign, UnchartedScene scene, UnchartedEntity npc)
    {
        using var response = await SendAsync(player, campaign, scene, $"Ask {npc.Name} about the Arum register code.");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient player, string campaign, UnchartedScene scene, string text)
        => player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, text));
}

public sealed class UnchartedDialogueFixture() : UnchartedFixture(agendas: false, groundedDialogue: true);

public sealed class UnchartedDialogueModelPolicyTests
{
    [Fact]
    public async Task LegacyDialogueKeepsTheTopicAndLimitsWorldChangesWithoutNarrativeMemory()
    {
        using var transport = new LegacyDialogueTransport();
        using var client = new HttpClient(transport, disposeHandler: false);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Model:Name"] = "proposal-model",
            ["FirstContact:Model:Endpoint"] = "https://proposal.invalid/v1/chat/completions",
            ["FirstContact:Model:AllowRemote"] = "true",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false"
        }).Build();
        var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
        var place = new UnchartedPlace("beacon", null, "Beacon", "location", "A stone beacon.", "generated", []);
        var scene = new UnchartedScene(place, 1, [new("iona", "npc", "Iona", "She knows the coast.", false)], [], []);
        var input = new UnchartedInput("negotiate", "Iona", "Quiet", new("", "", "", "", "", "", ""),
            scene, [], [], [], [], ["encounter"], [], [new("old rumor", "", "", "", "", "")],
            "whether water runs uphill");

        var blocked = await Assert.ThrowsAsync<FirstContactException>(() => model.ProposeAsync(input, default));
        Assert.Equal(503, blocked.Status);
        Assert.Null(transport.Body);
        config["FirstContact:Library:AllowRemoteSourceText"] = "true";
        Assert.Equal("encounter", (await model.ProposeAsync(input, default)).Outcome);

        using var request = JsonDocument.Parse(transport.Body!);
        var messages = request.RootElement.GetProperty("messages");
        using var payload = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        Assert.Equal(input.Dialogue, payload.RootElement.GetProperty("dialogue").GetString());
        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("narrativeMemory").ValueKind);
        Assert.Contains("Answer the supplied topic", messages[0].GetProperty("content").GetString());
        var entities = request.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema")
            .GetProperty("properties").GetProperty("entities");
        Assert.Equal(0, entities.GetProperty("maxItems").GetInt32());
    }

    [Fact]
    public async Task CodexSourceRequestsRequireBothRemotePermissions()
    {
        using var client = new HttpClient();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Model:Provider"] = "CodexCli",
            ["FirstContact:Model:Name"] = "gpt-5.6-luna",
            ["FirstContact:Model:ReasoningEffort"] = "xhigh",
            ["FirstContact:Model:AllowRemote"] = "true"
        }).Build();
        var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
        var noSourcePermission = await Assert.ThrowsAsync<FirstContactException>(
            () => model.ExtractAsync("Original fictional source.", default));
        Assert.Equal(503, noSourcePermission.Status);
        Assert.Contains("remote First Contact requests and source text", noSourcePermission.Message);

        config["FirstContact:Model:AllowRemote"] = "false";
        config["FirstContact:Library:AllowRemoteSourceText"] = "true";
        var noRemotePermission = await Assert.ThrowsAsync<FirstContactException>(
            () => model.ExtractAsync("Original fictional source.", default));
        Assert.Equal(503, noRemotePermission.Status);
        Assert.Contains("remote First Contact requests and source text", noRemotePermission.Message);
    }

    [Fact]
    public async Task NarrationProfileRequiresExplicitRemoteSourcePermission()
    {
        using var transport = new NarrationTransport();
        using var client = new HttpClient(transport, disposeHandler: false);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Model:Name"] = "proposal-model",
            ["FirstContact:Models:Narration:Name"] = "narration-model",
            ["FirstContact:Models:Narration:Endpoint"] = "https://narrator.invalid/v1/chat/completions",
            ["FirstContact:Models:Narration:AllowRemote"] = "true"
        }).Build();
        var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
        var input = new UnchartedDialogueInput("Iona", "Quiet", new("", "", "", "", "", "", ""),
            "the regulator", [new ContactChoice("detail-1", "The regulator is inactive.")]);

        var error = await Assert.ThrowsAsync<FirstContactException>(() => model.SelectDialogueAsync(input, default));
        Assert.Equal(503, error.Status);
        Assert.Equal(0, transport.Calls);

        config["FirstContact:Library:AllowRemoteSourceText"] = "true";
        var choice = await model.SelectDialogueAsync(input, default);
        Assert.Equal(new UnchartedDialogueChoice("detail-1", "quiet"), choice);
        Assert.Equal(1, transport.Calls);
    }

    private sealed class NarrationTransport : HttpMessageHandler
    {
        internal int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Assert.Equal("narrator.invalid", request.RequestUri!.Host);
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root = payload.RootElement;
            Assert.Equal("narration-model", root.GetProperty("model").GetString());
            Assert.False(root.TryGetProperty("tools", out _));
            var shape = root.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema");
            Assert.False(shape.GetProperty("additionalProperties").GetBoolean());
            var detailIds = shape.GetProperty("properties").GetProperty("detail").GetProperty("enum")
                .EnumerateArray().Select(id => id.GetString());
            Assert.Equal(new[] { "", "detail-1" }, detailIds);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    choices = new[] { new { message = new { content = """{"detail":"detail-1","delivery":"quiet"}""" } } }
                })
            };
        }
    }

    private sealed class LegacyDialogueTransport : HttpMessageHandler
    {
        internal string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            const string proposal = """{"outcome":"encounter","name":"","description":"Iona says the tide runs down the shore.","access":"open","existingPlaceId":"","entities":[]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    choices = new[] { new { message = new { content = proposal } } }
                })
            };
        }
    }
}
