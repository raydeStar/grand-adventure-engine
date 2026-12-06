using System.Net.Http.Json;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit.Abstractions;
using static GAE.Integration.Tests.SidePassagePanel;

namespace GAE.Integration.Tests;

public sealed class UnchartedArrivalAnchorLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    [UnchartedArrivalAnchorFact]
    public async Task ComparesDistinctSourceFactsOnNewArrivals()
    {
        var paired = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ANCHOR_PANEL") == "paired";
        using var control = WithAnchors(false);
        using var candidate = paired ? WithAnchors(true) : null;
        await PlaySettingAsync(control, "control", maritime: false);
        if (candidate is not null)
        {
            await PlaySettingAsync(candidate, "candidate", maritime: false);
            await PlaySettingAsync(candidate, "candidate", maritime: true);
        }
        await PlaySettingAsync(control, "control", maritime: true);
    }

    private WebApplicationFactory<Program> WithAnchors(bool enabled) => host.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:ArrivalAnchors"] = enabled.ToString(),
            ["FirstContact:Uncharted:EncounterDirector"] = "true",
            ["FirstContact:Uncharted:EncounterConsequences"] = "true",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:OmitProposalExamples"] = "true",
            ["FirstContact:Uncharted:ProposalTransport"] = "schema"
        })));

    private async Task PlaySettingAsync(WebApplicationFactory<Program> app, string arm, bool maritime)
    {
        var label = maritime ? "soundings" : "dispatch";
        var campaign = $"anchors-{arm}-{label}";
        using var gm = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await UnchartedCluePanel.LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        await UnchartedLiveTests.PrepareAsync(gm, campaign, maritime, enrichSetting: true);

        string[] routes = maritime ? ["Follow the cliffside walkway.", "Follow the track beside the basalt channel."]
            : ["Follow the paper-strewn maintenance ramp.", "Follow the chalk-streaked dispatch track."];
        var origin = await LookAsync(player, campaign);
        for (var index = 0; index < routes.Length; index++)
        {
            var route = routes[index];
            var changesBefore = host.Usage.Samples.Count;
            using var response = await LocalExplorationPanel.SendAsync(player, campaign, LocalExplorationPanel.Turn(origin, route));
            var usage = Assert.Single(host.Usage.Samples.Skip(changesBefore));
            Assert.Contains("model explore (codex)", usage);
            output.WriteLine($"ANCHOR-USAGE {arm} {label} {index + 1} | {usage}");
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"ANCHOR-CASE {arm} {label} {index + 1} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
                continue;
            }

            var arrival = await response.Content.ReadFromJsonAsync<UnchartedResult>();
            if (arrival is not { Outcome: "arrived" } || arrival.SceneId == origin.Place.Id)
            {
                output.WriteLine($"ANCHOR-CASE {arm} {label} {index + 1} | {arrival?.Outcome} | {arrival?.Message}");
                continue;
            }
            var scene = await LookAsync(player, campaign);
            output.WriteLine($"ANCHOR-CASE {arm} {label} {index + 1} | arrived | {scene.Place.Name} | {scene.Place.Description} | " +
                string.Join(" / ", scene.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
            output.WriteLine($"ANCHOR-RECEIPT {arm} {label} {index + 1} | {scene.Place.ArrivalAnchorId ?? "none"}");
            Assert.Equal(origin.Place.Id, (await PlayAsync(player, campaign, "back")).SceneId);
            origin = await LookAsync(player, campaign);
            Assert.Equal(changesBefore + 1, host.Usage.Samples.Count);
        }
    }
}

public sealed class UnchartedArrivalAnchorFactAttribute : FactAttribute
{
    public UnchartedArrivalAnchorFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ANCHOR_PANEL") is not ("control" or "paired"))
            Skip = "This panel requires Codex OAuth and the arrival anchor comparison flag.";
    }
}
