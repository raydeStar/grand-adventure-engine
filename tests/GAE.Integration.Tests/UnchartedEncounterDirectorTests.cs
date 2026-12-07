using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedEncounterDirectorTests(UnchartedEncounterDirectorFixture host)
    : IClassFixture<UnchartedEncounterDirectorFixture>
{
    [Fact]
    public async Task DistantRoutesOfferDifferentPlayableChoicesAndRevisitsPreserveThem()
    {
        const string campaign = "varied-encounter-palette";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = CreateScene;
        (string Route, string Focus, string? EntityKind, string? Interaction, string? Outcome)[] stops =
        [
            ("west passage", "resident", "npc", "talk to Keeper Sedge", "encounter"),
            ("lower channel", "mechanism", "feature", "activate Bronze Bypass", "changed"),
            ("east walkway", "discovery", "object", "inspect Worn Log", "observed"),
            ("upper corridor", "quiet", null, null, null),
            ("outer ledge", "hazard", "creature", null, null)
        ];

        foreach (var stop in stops)
        {
            var travel = await PlayAsync(player, campaign, $"Follow the {stop.Route}.");
            Assert.Equal("arrived", travel.Outcome);
            var place = await LookAsync(player, campaign);
            Assert.Equal(stop.Focus, place.Place.EncounterFocus);
            if (stop.EntityKind is null)
                Assert.Empty(place.Entities);
            else
                Assert.Equal(stop.EntityKind, Assert.Single(place.Entities).Kind);
            if (stop.Interaction is not null)
                Assert.Equal(stop.Outcome, (await PlayAsync(player, campaign, stop.Interaction)).Outcome);

            await PlayAsync(player, campaign, "back");
            var requests = host.Explorer.Requests;
            Assert.Equal(travel.SceneId, (await PlayAsync(player, campaign, $"Follow the {stop.Route}.")).SceneId);
            Assert.Equal(requests, host.Explorer.Requests);
            Assert.Equal(stop.Focus, (await LookAsync(player, campaign)).Place.EncounterFocus);
            await PlayAsync(player, campaign, "back");
        }
    }

    [Fact]
    public async Task ExplicitObjectivesAndUnvisitedPlacesDoNotConsumeThePalette()
    {
        const string campaign = "explicit-encounter-palette";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = CreateScene;

        var explicitObjective = await PlayAsync(player, campaign, "Follow the passage where the surveyor waits.");
        Assert.Equal("arrived", explicitObjective.Outcome);
        Assert.Null(host.Explorer.LastInput!.EncounterFocus);
        Assert.Null((await LookAsync(player, campaign)).Place.EncounterFocus);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the north ramp to find the surveyor.")).Outcome);
        Assert.Null(host.Explorer.LastInput!.EncounterFocus);
        await PlayAsync(player, campaign, "back");

        Assert.Equal("blocked", (await PlayAsync(player, campaign, "Follow the locked passage.")).Outcome);
        Assert.Equal("resident", host.Explorer.LastInput!.EncounterFocus!.Kind);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the stony trail.")).Outcome);
        Assert.Equal("resident", host.Explorer.LastInput!.EncounterFocus!.Kind);
        await PlayAsync(player, campaign, "back");

        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the empty ramp.")).Outcome);
        Assert.Equal("mechanism", host.Explorer.LastInput!.EncounterFocus!.Kind);
        Assert.Null((await LookAsync(player, campaign)).Place.EncounterFocus);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the north channel.")).Outcome);
        Assert.Equal("mechanism", (await LookAsync(player, campaign)).Place.EncounterFocus);
    }

    [Fact]
    public async Task APrivateIntroductionDoesNotInfluenceTheSharedPalette()
    {
        const string campaign = "private-encounter-palette";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign);
        host.Explorer.ProposalSelector = CreateScene;

        using var preview = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/origin/preview"),
            new UnchartedOriginRequest(Guid.NewGuid(), 0, "random", ""));
        preview.EnsureSuccessStatusCode();
        var origin = (await preview.Content.ReadFromJsonAsync<UnchartedOrigin>())!;
        await FirstContactPanel.PutAsync(player, $"{campaign}/uncharted/origin/{origin.Revision}/accept");
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the rear passage.")).Outcome);
        Assert.Equal("resident", (await LookAsync(player, campaign)).Place.EncounterFocus);
        await PlayAsync(player, campaign, "back");
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "go expedition trail")).Outcome);
        Assert.Equal("arrived", (await PlayAsync(player, campaign, "Follow the east walkway.")).Outcome);
        Assert.Equal("resident", (await LookAsync(player, campaign)).Place.EncounterFocus);
    }

    private static UnchartedProposal CreateScene(UnchartedInput input)
    {
        UnchartedEntityDraft[] entities = (input.EncounterFocus?.Kind, input.Target) switch
        {
            (_, "the empty ramp") => [],
            ("resident", _) => [new("npc", "Keeper Sedge", "The keeper knows which sluice was closed.")],
            ("mechanism", _) => [new("feature", "Bronze Bypass", "The handle sets the bypass for inspection.")],
            ("discovery", _) => [new("object", "Worn Log", "The last dated entry mentions a second channel.")],
            ("hazard", _) => [new("creature", "Mud Wasp", "It guards a hollow and leaves the walkway clear.")],
            _ => []
        };
        return new UnchartedProposal("location", $"Beyond {input.Target}", "The survey stones catch the last lamp light.",
            input.Target == "the locked passage" ? "control" : "open", "", entities);
    }

    private static async Task PrepareAsync(HttpClient gm, string campaign)
    {
        using var response = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, "Lower Shore", "Quiet surveyors"));
        response.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
    }

    private static Task<UnchartedScene> LookAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    private static async Task<UnchartedResult> PlayAsync(HttpClient player, string campaign, string text)
    {
        var observed = await LookAsync(player, campaign);
        using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), observed.Place.Id, observed.Version, text));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
    }
}

public sealed class UnchartedEncounterDirectorFixture() : UnchartedFixture(agendas: false,
    encounterPalette: ["resident", "mechanism", "discovery", "quiet", "hazard"]);

public sealed class UnchartedEncounterProposalTests
{
    [Fact]
    public async Task NamedSourceAnchorProfileIsIsolatedAcrossSimultaneousCampaigns()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:Agendas"] = "true",
            ["FirstContact:Uncharted:LocalExploration"] = "true",
            ["FirstContact:Uncharted:RouteAwareClues"] = "true",
            ["FirstContact:Uncharted:SidePassageDiscoveries"] = "true"
        }).Build();
        using var client = new HttpClient();
        var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
        var scoped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deployment = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task Observe(string name, bool anchors, TaskCompletionSource ready, Task otherReady)
        {
            using var scope = model.UsePlayProfile(name);
            ready.SetResult();
            await otherReady;
            Assert.All(new[] { model.ArrivalAnchorsEnabled, model.GroundedDialogueEnabled, model.EncounterConsequencesEnabled,
                model.ConsequentialPassagesEnabled, model.ClueFollowUpsEnabled, model.RoomLeadsEnabled }, value => Assert.Equal(anchors, value));
            Assert.All(new[] { model.AgendasEnabled, model.LocalExplorationEnabled, model.RouteAwareCluesEnabled,
                model.SidePassageDiscoveriesEnabled }, value => Assert.Equal(!anchors, value));
            Assert.Equal(anchors ? 5 : 0, model.EncounterPalette.Count);
        }

        await Task.WhenAll(Observe("source-anchors", true, scoped, deployment.Task),
            Observe("deployment", false, deployment, scoped.Task));
        Assert.True(model.AgendasEnabled);
        Assert.False(model.ArrivalAnchorsEnabled);
    }

    [Fact]
    public async Task OmittingAnExamplePreservesTheEstablishedWorldAndTheProposalContract()
    {
        const string example = "The tea trolley receives a bill for its floor space.";
        var scene = new UnchartedScene(new UnchartedPlace("landing", "camp", "Survey Landing", "location",
            example, "generated", []), 4, [], [], ["The clerk took the invoice to the landing."]);
        var input = new UnchartedInput("search", "the counter", "Understated",
            new("Dry", "Physical", "Warn first", "Quiet", "Surprise", "Offer a choice", example), scene,
            [new("camp", "Survey Camp", "region", null)], [new("evidence", "Doors require local permission.")],
            [new("gm-fact", "The clerk", "holds", "The invoice")], ["The audit started."],
            ["encounter", "nothing"], ["Survey Camp", "Survey Landing"]);
        var control = await RequestAsync(omitExamples: false);
        var candidate = await RequestAsync(omitExamples: true);
        var messages = control["messages"]!.AsArray();
        var data = JsonNode.Parse(messages[1]!["content"]!.GetValue<string>())!;
        Assert.Equal(example, data["personality"]!["examples"]!.GetValue<string>());
        Assert.Equal(example, data["scene"]!["place"]!["description"]!.GetValue<string>());
        data["personality"]!["examples"] = "";
        messages[1]!["content"] = data.ToJsonString();
        var candidateMessages = candidate["messages"]!.AsArray();
        candidateMessages[1]!["content"] = JsonNode.Parse(candidateMessages[1]!["content"]!.GetValue<string>())!.ToJsonString();
        Assert.True(JsonNode.DeepEquals(control, candidate));

        async Task<JsonNode> RequestAsync(bool omitExamples)
        {
            using var transport = new CaptureProposalTransport();
            using var client = new HttpClient(transport, disposeHandler: false);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FirstContact:Model:Endpoint"] = "http://127.0.0.1:1235/v1/chat/completions",
                ["FirstContact:Model:Name"] = "original-scripted-corpus",
                ["FirstContact:Uncharted:NarrativeMemory"] = "false",
                ["FirstContact:Uncharted:OmitProposalExamples"] = omitExamples.ToString()
            }).Build();
            var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
            Assert.Equal("nothing", (await model.ProposeAsync(input, default)).Outcome);
            return JsonNode.Parse(transport.RequestBody)!;
        }
    }

    [Theory]
    [InlineData("resident", "npc")]
    [InlineData("quiet", null)]
    public async Task ProviderContractMakesTheSelectedRoleConcrete(string focus, string? entityKind)
    {
        using var transport = new CaptureProposalTransport();
        using var client = new HttpClient(transport, disposeHandler: false);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Model:Endpoint"] = "http://127.0.0.1:1235/v1/chat/completions",
            ["FirstContact:Model:Name"] = "original-scripted-corpus",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false"
        }).Build();
        var model = new FirstContactModel(client, config, NullLogger<FirstContactModel>.Instance);
        var scene = new UnchartedScene(new UnchartedPlace("camp", null, "Survey Camp", "region", "A hut.", "generated", []),
            1, [], [], []);
        var input = new UnchartedInput("follow", "west passage", "Quiet", new("", "", "", "", "", "", ""),
            scene, [], [], [], [], ["location", "nothing"], [], EncounterFocus: new(focus, entityKind));
        Assert.Equal("nothing", (await model.ProposeAsync(input, default)).Outcome);

        using var payload = JsonDocument.Parse(transport.RequestBody);
        var entities = payload.RootElement.GetProperty("response_format").GetProperty("json_schema")
            .GetProperty("schema").GetProperty("properties").GetProperty("entities");
        Assert.False(entities.TryGetProperty("minItems", out _));
        if (entityKind is null)
            Assert.Equal(0, entities.GetProperty("maxItems").GetInt32());
        else
            Assert.Equal(entityKind, Assert.Single(entities.GetProperty("items").GetProperty("properties")
                .GetProperty("kind").GetProperty("enum").EnumerateArray()).GetString());
    }

    private sealed class CaptureProposalTransport : HttpMessageHandler
    {
        internal string RequestBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(ct);
            const string proposal = """{"outcome":"nothing","name":"","description":"The trail ends at a solid wall.","access":"open","existingPlaceId":"","entities":[]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { choices = new[] { new { message = new { content = proposal } } } })
            };
        }
    }
}
