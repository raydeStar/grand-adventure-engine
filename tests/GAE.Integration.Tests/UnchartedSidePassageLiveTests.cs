using System.Net.Http.Json;
using GAE.Core.Interfaces;
using GAE.Core.Models;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedSidePassageLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private static readonly (string Id, bool Maritime, string Route)[] Approaches =
    [
        ("tide-winch", true, "Follow the tide winch path to find a way to its shut recess."),
        ("watch-landing", true, "Follow the watch track and seek the keeper's permission."),
        ("dispatch-bench", false, "Follow the dispatch bench route to find its records release."),
        ("appeals-post", false, "Follow the appeals passage to ask the steward for access.")
    ];

    [UnchartedSidePassageLiveFact]
    public async Task ComparesSidePassagesThatOpenAfterAnActionAndReturnVisit()
    {
        using var unchanged = host.WithWebHostBuilder(builder => Configure(builder, enabled: false));
        using var candidate = host.WithWebHostBuilder(builder => Configure(builder, enabled: true));
        var deliveredBefore = 0;
        var deliveredAfter = 0;
        var methods = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < Approaches.Length; i++)
        {
            var approach = Approaches[i];
            if (i % 2 == 0)
            {
                if (await MeasureAsync(unchanged, "control", approach) is not null) deliveredBefore++;
                if (await MeasureAsync(candidate, "candidate", approach) is { } method)
                {
                    deliveredAfter++;
                    methods.Add(method);
                }
            }
            else
            {
                if (await MeasureAsync(candidate, "candidate", approach) is { } method)
                {
                    deliveredAfter++;
                    methods.Add(method);
                }
                if (await MeasureAsync(unchanged, "control", approach) is not null) deliveredBefore++;
            }
        }

        output.WriteLine($"SIDE-GATE control={deliveredBefore} candidate={deliveredAfter} methods={methods.Count}");
        Assert.True(deliveredAfter >= 3 && deliveredAfter >= deliveredBefore + 2 && methods.Count >= 2,
            $"Expected at least three usable passages, two above control, with two access methods. Control {deliveredBefore}, candidate {deliveredAfter}, methods {methods.Count}.");
    }

    private async Task<string?> MeasureAsync(WebApplicationFactory<Program> app, string arm, (string Id, bool Maritime, string Route) approach)
    {
        var campaign = $"live-side-{arm}-{approach.Id}";
        using var gm = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername, GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername, GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: approach.Maritime);
        var start = await SidePassagePanel.LookAsync(player, campaign);
        var callsBefore = host.Usage.Samples.Count;
        try
        {
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
                new UnchartedTurn(Guid.NewGuid(), start.Place.Id, start.Version, approach.Route));
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"SIDE {arm} {approach.Id} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
                return null;
            }
            var arrival = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            if (arrival.Outcome == "blocked")
            {
                var startAfter = await SidePassagePanel.LookAsync(player, campaign);
                var release = startAfter.Entities.SingleOrDefault(entity =>
                    entity.Kind == "feature" && entity.Name.StartsWith("Release for ", StringComparison.Ordinal));
                if (release is not null)
                {
                    await SidePassagePanel.PlayAsync(player, campaign, "activate " + release.Name);
                    arrival = await SidePassagePanel.PlayAsync(player, campaign, approach.Route);
                }
            }

            var scene = await SidePassagePanel.LookAsync(player, campaign);
            var passage = scene.Passages.SingleOrDefault(item => item.Gatekeeper is not null);
            if (arrival.Outcome != "arrived" || passage is not { Blocked: true, GateKind: not null })
            {
                output.WriteLine($"SIDE {arm} {approach.Id} | no blocked side passage | {arrival.Outcome} | {scene.Place.Name} | {scene.Place.Description}");
                return null;
            }

            var tryPassage = await SidePassagePanel.PlayAsync(player, campaign, "go " + passage.Name);
            Assert.Equal("blocked", tryPassage.Outcome);
            Assert.Equal(start.Place.Id, (await SidePassagePanel.PlayAsync(player, campaign, "back")).SceneId);
            Assert.Equal(scene.Place.Id, (await SidePassagePanel.PlayAsync(player, campaign, approach.Route)).SceneId);
            var action = passage.GateKind switch
            {
                "feature" => "activate " + passage.Gatekeeper,
                "npc" => $"negotiate with {passage.Gatekeeper} about opening {passage.Name}",
                _ => "attack " + passage.Gatekeeper
            };
            var open = await SidePassagePanel.PlayAsync(player, campaign, action);
            var after = await SidePassagePanel.LookAsync(player, campaign);
            if (after.Passages.Single(item => item.Name == passage.Name).Blocked)
            {
                output.WriteLine($"SIDE {arm} {approach.Id} | still closed | {action} | {open.Message}");
                return null;
            }
            var onward = await SidePassagePanel.PlayAsync(player, campaign, "go " + passage.Name);
            Assert.Equal("arrived", onward.Outcome);
            var destination = await SidePassagePanel.LookAsync(player, campaign);
            Assert.Equal(scene.Place.Id, (await SidePassagePanel.PlayAsync(player, campaign, "back")).SceneId);
            Assert.Equal(callsBefore + 1, host.Usage.Samples.Count);
            output.WriteLine($"SIDE {arm} {approach.Id} | {passage.GateKind} | {scene.Place.Name} | {tryPassage.Message} | {open.Message} | {destination.Place.Name} | {destination.Place.Description}");
            return passage.GateKind;
        }
        finally
        {
            foreach (var call in host.Usage.Samples.Skip(callsBefore))
                output.WriteLine($"SIDE-USAGE {arm} {approach.Id} | {call}");
        }
    }

    private static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static void Configure(IWebHostBuilder builder, bool enabled)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:ConsequentialPassages"] = enabled.ToString(),
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:EncounterDirector"] = "false",
            ["FirstContact:Uncharted:LocalExploration"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            var dice = new Mock<IProbabilityEngine>();
            dice.Setup(engine => engine.RollSkillCheck(It.IsAny<string>(), It.IsAny<int>()))
                .Returns((string skill, int modifier) => new DiceRoll
                {
                    Purpose = skill, Expression = "1d20", IndividualRolls = [20], Modifier = modifier, Total = 20 + modifier
                });
            dice.Setup(engine => engine.RollAttack(It.IsAny<int>())).Returns((int modifier) =>
                new DiceRoll { Expression = "1d20", IndividualRolls = [20], Modifier = modifier, Total = 20 + modifier });
            dice.Setup(engine => engine.RollDamage(It.IsAny<string>(), It.IsAny<int>())).Returns((string expression, int modifier) =>
                new DiceRoll { Expression = expression, IndividualRolls = [4], Modifier = modifier, Total = 4 + modifier });
            dice.Setup(engine => engine.Roll(It.IsAny<string>(), It.IsAny<string>())).Returns((string expression, string purpose) =>
                new DiceRoll { Expression = expression, Purpose = purpose, IndividualRolls = [1], Total = 1 });
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        });
    }
}

public sealed class UnchartedSidePassageLiveFactAttribute : FactAttribute
{
    public UnchartedSidePassageLiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_SIDE_PASSAGE_COMPARISON") != "true")
            Skip = "This panel requires Codex OAuth and the side-passage comparison flag.";
    }
}
