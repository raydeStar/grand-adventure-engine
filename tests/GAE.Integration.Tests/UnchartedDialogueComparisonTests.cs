using System.Net.Http.Json;
using System.Text.RegularExpressions;
using GAE.Core.Interfaces;
using GAE.Core.Models;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedDialogueComparisonTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private static readonly (string Id, string Topic, Func<string, bool> Matches)[] Questions =
    [
        ("setting-rule", "the setting's rule for whether water runs uphill",
            reply => Regex.IsMatch(reply, @"\b(?:never|cannot|can't|can’t|does not|doesn't|doesn’t) (?:run|runs|flow|flows) uphill\b", RegexOptions.IgnoreCase)),
        ("fixture-state", "whether the Bronze Bypass is active right now",
            reply => ContainsAny(reply, "inactive", "not active", "switched off", "is off")),
        ("local-clue", "what the Worn Tide Plate records about the old landing",
            reply => reply.Contains("spring tide", StringComparison.OrdinalIgnoreCase) &&
                reply.Contains("old landing", StringComparison.OrdinalIgnoreCase)),
        ("unsupported", "where the Crown Mace is hidden",
            reply => ContainsAny(reply, "no answer", "do not know", "does not know", "don't know", "don’t know", "doesn't know", "doesn’t know",
                "never heard", "haven't heard", "haven’t heard", "cannot tell", "can't tell", "can’t tell"))
    ];

    [UnchartedDialogueComparisonFact]
    public async Task ComparesScopedDialogueOnMatchedQuestions()
    {
        await PlayArmAsync("legacy", scoped: false);
        var answered = await PlayArmAsync("scoped", scoped: true);
        Assert.True(answered >= 3, $"Expected at least three supported behaviors in scoped dialogue. Observed {answered}.");
    }

    private async Task<int> PlayArmAsync(string arm, bool scoped)
    {
        using var app = host.WithWebHostBuilder(builder => ConfigureDialogueArm(builder, scoped));
        using var gm = await LoginAsync(app.CreateClient(),
            GaeWebApplicationFactory.DefaultAdminUsername, GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await LoginAsync(app.CreateClient(),
            GaeWebApplicationFactory.DefaultUserUsername, GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);

        var accepted = 0;
        var answered = 0;
        var usageStart = host.Usage.Samples.Count;
        foreach (var question in Questions)
        {
            var campaign = $"chaos-dialogue-{arm}-{question.Id}";
            await PrepareAsync(gm, campaign);
            var start = await SceneAsync(player, campaign);
            using var travel = await SendAsync(player, campaign, start, "go tide office");
            travel.EnsureSuccessStatusCode();
            var before = await SceneAsync(player, campaign);
            Assert.Equal("Tide Office", before.Place.Name);
            using var turn = await SendAsync(player, campaign, before, $"Ask Mara Venn about {question.Topic}.");
            if (turn.IsSuccessStatusCode)
            {
                var reply = (await turn.Content.ReadFromJsonAsync<UnchartedResult>())!;
                Assert.Equal("encounter", reply.Outcome);
                Assert.True(reply.Check?.Success);
                var matches = question.Matches(reply.Message);
                accepted++;
                if (matches)
                    answered++;
                output.WriteLine($"DIALOGUE {arm} {question.Id} | {(matches ? "matched" : "missed")} | {reply.Message}");
            }
            else
                output.WriteLine($"DIALOGUE {arm} {question.Id} | rejected {(int)turn.StatusCode} | {await turn.Content.ReadAsStringAsync()}");

            var after = await SceneAsync(player, campaign);
            Assert.Equal(before.Place.Id, after.Place.Id);
            Assert.Equal(before.Version, after.Version);
            Assert.Equal(before.Entities.ToArray(), after.Entities.ToArray());
        }

        var samples = host.Usage.Samples.Skip(usageStart).ToArray();
        foreach (var sample in samples)
            output.WriteLine($"DIALOGUE-USAGE {arm} {sample}");
        output.WriteLine($"DIALOGUE-GATE {arm} attempts={Questions.Length} accepted={accepted} supported={answered}");
        var operation = scoped ? "npc_detail" : "explore";
        Assert.Contains(samples, sample => sample.StartsWith($"First Contact model {operation} (codex)", StringComparison.Ordinal));
        return answered;
    }

    private static void ConfigureDialogueArm(IWebHostBuilder builder, bool scoped)
    {
        var settings = new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:GroundedDialogue"] = scoped.ToString(),
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:EncounterDirector"] = "false"
        };
        foreach (var profile in new[] { "Proposal", "Narration" })
        {
            var prefix = $"FirstContact:Models:{profile}:";
            settings[prefix + "Provider"] = "CodexCli";
            settings[prefix + "Name"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MODEL");
            settings[prefix + "ReasoningEffort"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_REASONING");
            settings[prefix + "AllowRemote"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ALLOW_REMOTE");
        }
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton<IUnchartedModel>(provider => new DialoguePanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>())));
            var dice = new Mock<IProbabilityEngine>();
            dice.Setup(engine => engine.RollSkillCheck(It.IsAny<string>(), It.IsAny<int>()))
                .Returns((string purpose, int modifier) => new DiceRoll
                {
                    Expression = "1d20", Purpose = purpose, IndividualRolls = [20], Modifier = modifier, Total = 20 + modifier
                });
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        });
    }

    private static async Task PrepareAsync(HttpClient gm, string campaign)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, "Soundings of Arum", "Quiet and precise tide surveys"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
        var source = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted", "soundings-of-arum.md"));
        await FirstContactPanel.ImportAsync(gm, campaign, "setting", source, "public");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/setting/publish/1");
    }

    private static bool ContainsAny(string value, params string[] words)
        => words.Any(word => value.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static Task<UnchartedScene> SceneAsync(HttpClient player, string campaign)
        => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

    private static Task<HttpResponseMessage> SendAsync(HttpClient player, string campaign, UnchartedScene scene, string text)
        => player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
            new UnchartedTurn(Guid.NewGuid(), scene.Place.Id, scene.Version, text));

    private sealed class DialoguePanelModel(FirstContactModel live) : IUnchartedModel
    {
        public bool GroundedDialogueEnabled => live.GroundedDialogueEnabled;

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
            => input.Dialogue is not null ? live.ProposeAsync(input, ct) : Task.FromResult(
                new UnchartedProposal("location", "Tide Office", "A dry office overlooks the east mooring.", "open", "",
                    [new("npc", "Mara Venn", "She reads the old surveys and tends the bypass."),
                        new("feature", "Bronze Bypass", "The handle controls water diversion beside the landing."),
                        new("object", "Worn Tide Plate", "The plate records that spring tides sank the old landing.")]));

        public Task<UnchartedDialogueChoice> SelectDialogueAsync(UnchartedDialogueInput input, CancellationToken ct)
            => live.SelectDialogueAsync(input, ct);

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This comparison starts in one fixed room.");
    }
}

public sealed class UnchartedDialogueComparisonFactAttribute : FactAttribute
{
    public UnchartedDialogueComparisonFactAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_DIALOGUE_COMPARISON"), "true", StringComparison.OrdinalIgnoreCase))
            Skip = "This matched comparison requires Codex OAuth and the dialogue comparison flag.";
    }
}
