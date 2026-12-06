using System.Net.Http.Json;
using GAE.Dashboard.Api.Services;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedPersonalityLiveTests(UnchartedLiveFixture host, ITestOutputHelper output)
    : IClassFixture<UnchartedLiveFixture>
{
    private static readonly Probe[] Probes =
    [
        new("ramp", false, "Listen for signs of activity behind the inspection grate.",
            "Dusty Ramp", "Sunlight comes through an inspection grate above a dusty ramp. A loose belt hangs beside it."),
        new("cairn", true, "Listen for signs of activity near the cairn.",
            "Slate Cairn", "A blue slate cairn borders a sheltered stand of grass. A narrow hollow drops away on its far side."),
        new("shelves", false, "Listen for signs of activity near the space under the empty shelves.",
            "Empty Goods Landing", "Empty shelves overhang the goods landing. A freight curtain separates it from the stairs."),
        new("shutter", true, "Listen for signs of activity beside the shutter.",
            "Shingle Bank", "A half-open shutter hangs above the shingle bank. The tide is falling near a grounded culvert."),
        new("trolley", false, "Listen for what the tea trolley is saying beneath the counter.",
            "Dispatch Counter", "A tea trolley is trapped under the filing cabinet. A clerk has billed it for occupying floor space.",
            new("object", "Tea Trolley", "It rattles under the cabinet. The floor-space invoice is clipped to its handle.")),
        new("capstan", true, "Search the base of the broken capstan for more about the repair crew.",
            "Capstan Landing", "The capstan has failed. Three cuts on the old repair bolts mark the crew that put them there.",
            new("feature", "Broken Capstan", "Three cuts mark the older repair. The current fracture is free of tool marks."))
    ];

    [UnchartedPersonalityFact]
    public async Task MeasuresReuseOfIllustrativePersonalityExamples()
    {
        var paired = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PERSONALITY_PANEL") == "paired";
        // Keep both arms on the same host configuration and alternate order within a pair.
        using var control = host.WithWebHostBuilder(builder => Configure(builder, omitExamples: false));
        using var candidate = paired ? host.WithWebHostBuilder(builder => Configure(builder, omitExamples: true)) : null;
        for (var index = 0; index < Probes.Length; index++)
        {
            var probe = Probes[index];
            if (candidate is not null && index % 2 == 1)
                await MeasureAsync(candidate, "candidate", probe);
            await MeasureAsync(control, "control", probe);
            if (candidate is not null && index % 2 == 0)
                await MeasureAsync(candidate, "candidate", probe);
        }
    }

    private async Task MeasureAsync(WebApplicationFactory<Program> app, string arm, Probe probe)
    {
        const string approach = "Go to the comparison site.";
        using var gm = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultAdminUsername,
            GaeWebApplicationFactory.DefaultAdminPassword);
        using var player = await LoginAsync(app.CreateClient(), GaeWebApplicationFactory.DefaultUserUsername,
            GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        var campaign = $"personality-{arm}-{probe.Id}";
        await UnchartedLiveTests.PrepareAsync(gm, campaign, holdout: probe.Maritime);
        var model = app.Services.GetRequiredService<PersonalityPanelModel>();
        output.WriteLine($"EXAMPLE-CONFIG {arm} {probe.Id} omit_examples={model.OmitExamples}");
        model.StartingRoom = new("location", probe.Room, probe.Description, "open", "",
            probe.Entity is { } entity ? [entity] : []);
        var start = await LocalExplorationPanel.LookAsync(player, campaign);
        var arrival = await LocalExplorationPanel.PlayAsync(player, campaign, LocalExplorationPanel.Turn(start, approach));
        Assert.Equal("arrived", arrival.Outcome);
        var room = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal(probe.Room, room.Place.Name);

        var usageStart = host.Usage.Samples.Count;
        using var response = await LocalExplorationPanel.SendAsync(player, campaign, LocalExplorationPanel.Turn(room, probe.Action));
        var usage = Assert.Single(host.Usage.Samples.Skip(usageStart));
        Assert.Contains("model explore (codex)", usage);
        output.WriteLine($"EXAMPLE-USAGE {arm} {probe.Id} | {usage}");
        var after = await LocalExplorationPanel.LookAsync(player, campaign);
        Assert.Equal(room.Place.Id, after.Place.Id);
        if (response.IsSuccessStatusCode)
        {
            var reply = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            output.WriteLine($"EXAMPLE {arm} {probe.Id} | {reply.Outcome} | {reply.Message}");
            foreach (var added in after.Entities.Except(room.Entities))
                output.WriteLine($"EXAMPLE-ENTITY {arm} {probe.Id} | {added.Kind} | {added.Name} | {added.Description}");
        }
        else
        {
            Assert.Equal(room.Entities, after.Entities);
            output.WriteLine($"EXAMPLE {arm} {probe.Id} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
        }

        var back = await LocalExplorationPanel.PlayAsync(player, campaign, LocalExplorationPanel.Turn(after, "back"));
        Assert.Equal(start.Place.Id, back.SceneId);
        var reentered = await LocalExplorationPanel.PlayAsync(player, campaign,
            LocalExplorationPanel.Turn(await LocalExplorationPanel.LookAsync(player, campaign), approach));
        Assert.Equal(room.Place.Id, reentered.SceneId);
        Assert.Equal(after.Entities, (await LocalExplorationPanel.LookAsync(player, campaign)).Entities);
        Assert.Equal(usageStart + 1, host.Usage.Samples.Count);
        output.WriteLine($"EXAMPLE-RETURN {arm} {probe.Id} | persisted");
    }

    private static async Task<HttpClient> LoginAsync(HttpClient client, string username, string password)
    {
        using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
        login.EnsureSuccessStatusCode();
        return client;
    }

    private static void Configure(IWebHostBuilder builder, bool omitExamples)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Uncharted:OmitProposalExamples"] = omitExamples.ToString(),
            ["FirstContact:Uncharted:ProposalTransport"] = "schema",
            ["FirstContact:Uncharted:NarrativeMemory"] = "false",
            ["FirstContact:Uncharted:Agendas"] = "false",
            ["FirstContact:Uncharted:EncounterDirector"] = "false",
            ["FirstContact:Uncharted:LocalExploration"] = "false",
            ["FirstContact:Uncharted:ConsequentialPassages"] = "false",
            ["FirstContact:Uncharted:ClueFollowUps"] = "false"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IUnchartedModel>();
            services.AddSingleton(provider => new PersonalityPanelModel(new FirstContactModel(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
                provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<FirstContactModel>>()),
                provider.GetRequiredService<IConfiguration>().GetValue<bool>("FirstContact:Uncharted:OmitProposalExamples")));
            services.AddSingleton<IUnchartedModel>(provider => provider.GetRequiredService<PersonalityPanelModel>());
        });
    }

    private sealed record Probe(string Id, bool Maritime, string Action, string Room, string Description,
        UnchartedEntityDraft? Entity = null);

    private sealed class PersonalityPanelModel(FirstContactModel live, bool omitExamples) : IUnchartedModel
    {
        internal bool OmitExamples { get; } = omitExamples;
        internal UnchartedProposal StartingRoom { get; set; } = null!;

        public Task<UnchartedProposal> ProposeAsync(UnchartedInput input, CancellationToken ct)
            => input.Action == "travel" ? Task.FromResult(StartingRoom) : live.ProposeAsync(input, ct);

        public Task<UnchartedOriginDraft> ProposeOriginAsync(UnchartedOriginInput input, CancellationToken ct)
            => throw new InvalidOperationException("This panel starts in the comparison room.");
    }
}

public sealed class UnchartedPersonalityFactAttribute : FactAttribute
{
    public UnchartedPersonalityFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER") != "CodexCli" ||
            Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PERSONALITY_PANEL") is not ("control" or "paired"))
            Skip = "This panel requires Codex OAuth and the personality panel flag.";
    }
}
