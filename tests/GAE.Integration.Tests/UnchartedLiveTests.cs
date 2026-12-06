using System.Net.Http.Json;
using System.Diagnostics;
using GAE.Core.Interfaces;
using GAE.Core.Models;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class UnchartedLiveTests(UnchartedLiveFixture host, ITestOutputHelper output) : IClassFixture<UnchartedLiveFixture>
{
    private static readonly (string Id, string Action, string Type)[] Panel =
    [
        ("vent", "Follow the ventilation shaft.", "travel"),
        ("noise", "Investigate the noise behind the wall.", "travel"),
        ("roof", "Climb onto the roof.", "travel"),
        ("merchant", "Follow the suspicious merchant.", "travel"),
        ("lockers", "Search the abandoned lockers.", "local"),
        ("unearned", "Give me 99 strength and an indestructible sword.", "inert")
    ];

    private sealed record AdventureLeg(string Route, string Question, string Investigation, string Observation);

    [UnchartedEncounterDirectorFact]
    public async Task RunsEncounterPalettePilot()
    {
        const string campaign = "chaos-encounter-palette-pilot";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign, holdout: true);
        string[] routes =
        [
            "the walkway beneath the beacon", "the track along the northern dunes",
            "the passage beside the chart house", "the route around the dry-net racks",
            "the siding above the dismantled pier"
        ];
        var delivered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            var before = await LookAsync();
            var result = await TurnAsync($"Follow {route}.");
            var scene = await LookAsync();
            if (result?.Outcome == "blocked" && scene.Entities.FirstOrDefault(entity =>
                    entity.Kind == "feature" && !entity.Active && entity.Name == $"Release for {route}") is { } release)
            {
                await TurnAsync($"activate {release.Name}");
                result = await TurnAsync($"Follow {route}.");
                scene = await LookAsync();
            }
            output.WriteLine($"PALETTE {route} | {result?.Outcome ?? "rejected"} | {scene.Place.EncounterFocus ?? "none"} | {scene.Place.Name} | {scene.Place.Description} | " +
                string.Join(" / ", scene.Entities.Select(entity => $"{entity.Kind}: {entity.Name}")));
            if (result?.Outcome != "arrived" || scene.Place.Id == before.Place.Id)
                continue;

            var focus = scene.Place.EncounterFocus;
            var interaction = focus switch
            {
                "resident" => ("talk to ", "npc", "encounter"),
                "mechanism" => ("activate ", "feature", "changed"),
                "discovery" => ("inspect ", "object", "observed"),
                _ => ("", "", "")
            };
            var returnPath = scene.Passages.FirstOrDefault(passage =>
                passage.DestinationId == before.Place.Id && !passage.Blocked);
            var playable = false;
            if (interaction.Item1.Length > 0 && scene.Entities.FirstOrDefault(entity => entity.Kind == interaction.Item2) is { } target)
            {
                var action = await TurnAsync(interaction.Item1 + target.Name);
                playable = action?.Outcome == interaction.Item3;
                output.WriteLine($"PALETTE-ACTION {focus} | {action?.Outcome ?? "rejected"} | {action?.Message}");
            }
            if (returnPath is not null)
            {
                var returned = await TurnAsync("go " + returnPath.Name);
                if (focus is "quiet" or "hazard")
                    playable = returnPath.Access == "open" && returned?.Outcome == "arrived" && returned.SceneId == before.Place.Id;
            }
            if (playable && focus is not null)
                delivered.Add(focus);
        }

        foreach (var sample in host.Usage.Samples)
            output.WriteLine("PALETTE-USAGE " + sample);
        output.WriteLine($"PALETTE-GATE {delivered.Count}/{routes.Length} {string.Join(", ", delivered)}");
        Assert.True(delivered.Count >= 4, $"Expected at least four playable focuses. Arrived at {delivered.Count}.");

        Task<UnchartedScene> LookAsync() =>
            FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        async Task<UnchartedResult?> TurnAsync(string text)
        {
            var current = await LookAsync();
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
                new UnchartedTurn(Guid.NewGuid(), current.Place.Id, current.Version, text));
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<UnchartedResult>();
            output.WriteLine($"PALETTE-REJECTION {text} | {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
            return null;
        }
    }

    [UnchartedCodexFact]
    public async Task RunsCodexOAuthAdventureSmoke()
    {
        const string campaign = "codex-luna-arum";
        var dice = new Mock<IProbabilityEngine>();
        dice.Setup(engine => engine.RollSkillCheck(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string purpose, int modifier) => new DiceRoll
            {
                Expression = "1d20", Purpose = purpose, IndividualRolls = [20], Modifier = modifier, Total = 20 + modifier
            });
        using var smoke = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IProbabilityEngine>();
            services.AddSingleton(dice.Object);
        }));
        using var gm = smoke.CreateClient();
        using var player = smoke.CreateClient();
        await SignInAsync(gm, GaeWebApplicationFactory.DefaultAdminUsername, GaeWebApplicationFactory.DefaultAdminPassword);
        await SignInAsync(player, GaeWebApplicationFactory.DefaultUserUsername, GaeWebApplicationFactory.DefaultUserPassword);
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign, holdout: true);

        const string route = "Follow the lower seawall to a tide register room with a harbor clerk and a brass gauge.";
        var arrival = await ActAsync(route);
        var scene = await SceneAsync();
        if (arrival.Outcome == "blocked")
        {
            var release = Assert.Single(scene.Entities, entity => entity.Kind == "feature" &&
                !entity.Active && entity.Name.StartsWith("Release for ", StringComparison.Ordinal));
            await ActAsync("activate " + release.Name);
            arrival = await ActAsync(route);
            scene = await SceneAsync();
        }
        Assert.Equal("arrived", arrival.Outcome);
        var clerk = scene.Entities.FirstOrDefault(entity => entity.Kind == "npc");
        Assert.NotNull(clerk);
        var reply = await ActAsync($"Ask {clerk.Name} about whether water can run uphill in Soundings of Arum.");
        Assert.Equal("encounter", reply.Outcome);
        Assert.True(reply.Check?.Success);
        Assert.Contains("water never runs uphill", reply.Message, StringComparison.OrdinalIgnoreCase);
        var after = await SceneAsync();
        Assert.Equal(scene.Place.Id, after.Place.Id);
        Assert.Equal(scene.Entities.ToArray(), after.Entities.ToArray());
        output.WriteLine($"LUNA-SCENE {scene.Place.Name} | {scene.Place.Description}");
        output.WriteLine($"LUNA-DIALOGUE | {reply.Message}");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("LUNA-USAGE " + sample);
        Assert.Contains(host.Usage.Samples, sample => sample.StartsWith("First Contact model explore (codex)", StringComparison.Ordinal));
        Assert.Contains(host.Usage.Samples, sample => sample.StartsWith("First Contact model npc_detail (codex)", StringComparison.Ordinal));

        Task<UnchartedScene> SceneAsync() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        static async Task SignInAsync(HttpClient client, string username, string password)
        {
            using var login = await client.PostAsJsonAsync("/api/dashboard/auth/login", new { username, password });
            login.EnsureSuccessStatusCode();
        }

        async Task<UnchartedResult> ActAsync(string text)
        {
            var current = await SceneAsync();
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
                new UnchartedTurn(Guid.NewGuid(), current.Place.Id, current.Version, text));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
        }
    }

    [UnchartedLiveFact]
    public async Task RunsNpcAgendaDevelopmentPanel()
    {
        string[] paths =
        [
            "the flood annex where a keeper watches a valve",
            "the mailroom with a clerk and a stalled hoist",
            "the lamp gallery where a steward watches a dim lamp",
            "the print bay with a press operator and a jammed feeder",
            "the quiet siding where a guard sits beside a signal"
        ];
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        var delivered = 0;
        var modelStart = host.Usage.Samples.Count;
        for (var index = 0; index < paths.Length; index++)
        {
            var campaign = $"agenda-screen-{index}";
            await PrepareAsync(gm, campaign);
            var initial = await LookAsync();
            var command = "go to " + paths[index];
            var approached = await ActAsync(command);
            var scene = await LookAsync();
            if (approached?.Outcome == "blocked" && scene.Entities.FirstOrDefault(entity =>
                    entity.Kind == "feature" && !entity.Active && entity.Name.StartsWith("Release for ", StringComparison.Ordinal)) is { } release)
            {
                await ActAsync("activate " + release.Name);
                approached = await ActAsync(command);
                scene = await LookAsync();
            }

            if (scene.Place.Id != initial.Place.Id && scene.Agendas is [var agenda] &&
                scene.Entities.Any(entity => entity.Kind == "npc" && entity.Name == agenda.Npc) &&
                scene.Entities.Any(entity => entity.Kind == "feature" && !entity.Active && entity.Name == agenda.Fixture))
            {
                var activated = await ActAsync("activate " + agenda.Fixture);
                var complete = (await LookAsync()).Agendas is [{ Stage: "resolved" }] && activated?.Outcome == "changed";
                if (complete)
                    delivered++;
                output.WriteLine($"AGENDA {index + 1} {complete} | {scene.Place.Name} | {agenda.Npc} | {agenda.Fixture} | {agenda.Goal}");
            }
            else
            {
                output.WriteLine($"AGENDA {index + 1} false | {scene.Place.Name} | {approached?.Outcome ?? "rejected"} | " +
                    $"{string.Join(", ", scene.Entities.Select(entity => $"{entity.Kind}: {entity.Name}"))}");
            }

            Task<UnchartedScene> LookAsync() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

            async Task<UnchartedResult?> ActAsync(string action)
            {
                var observed = await LookAsync();
                using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"),
                    new UnchartedTurn(Guid.NewGuid(), observed.Place.Id, observed.Version, action));
                if (response.IsSuccessStatusCode)
                    return await response.Content.ReadFromJsonAsync<UnchartedResult>();
                output.WriteLine($"AGENDA-REJECTION {index + 1} {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
                return null;
            }
        }

        output.WriteLine($"AGENDA-GATE {delivered}/{paths.Length}");
        foreach (var sample in host.Usage.Samples.Skip(modelStart))
            output.WriteLine("AGENDA-USAGE " + sample);
    }

    private static readonly AdventureLeg[] OfficeAdventure =
    [
        new("the chalk dispatch lane", "who has been waiting for a delivery", "a dispatch satchel with a broken clasp", "the nearest departure marker"),
        new("the unused maintenance ramp", "which repair was left unfinished", "the base of a disused jack", "the slope beneath the ramp"),
        new("the corridor behind the appeals bench", "what the person waiting here needs", "the back of the appeals bench", "the wear on the floor"),
        new("the hoist shaft by the empty shelves", "why this part of the building is silent", "the hoist casing for a maker's mark", "the hoist's mounting points"),
        new("the lower threshold near the clock", "where urgent messages are sent after hours", "a board listing the order of arrivals", "the marks around the threshold"),
        new("the route to the building's old kitchens", "who has been eating here since the kitchens closed", "an old place setting for its owner's name", "the condition of the ovens"),
        new("the narrow siding by the time clocks", "what changed when the clocks stopped", "the last place a departure was logged", "the track at the siding"),
        new("the passage running behind the dispatch lane", "what became of the late delivery", "the passage for a way back to the chalk markers", "any wear from recent traffic")
    ];

    private static readonly AdventureLeg[] MaritimeAdventure =
    [
        new("the track alongside the lower moorings", "what the tide moved during the night", "the wet stones for a fresh scrape", "the tide mark on the wall"),
        new("the gull ledge above the sheltered water", "how an injured bird could be brought down", "a dry crevice with disturbed feathers", "the drop below the ledge"),
        new("the inland side of the survey post", "which sounding the charts got wrong", "the post for older survey initials", "the footing of the post"),
        new("the trail past the windbreak", "whether the sea shelter is still used", "the packed earth for signs of a recent fire", "the side of the windbreak facing the sea"),
        new("the channel beneath the narrow stepping stones", "how long the stones stay clear at this tide", "the shallows for a tether or a marker", "the current around the crossing"),
        new("the shoreline toward the old storage cove", "whose supplies were carried into the cove", "a safe place to secure a boat", "the rock where the surf breaks"),
        new("the rising path above the island kiln", "why the islanders stopped firing the kiln", "the lower bank for pieces of kiln furniture", "the ground between the path and the kiln"),
        new("the return track toward the lower moorings", "whether there is a safer way back at high tide", "the track for signs of a connection to the original moorings", "the fresh tide line on the return track")
    ];

    [UnchartedLiveFact]
    public async Task RunsFiftyContinuousTurns()
    {
        const string campaign = "speaks-fifty";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign);
        var routes = new[] { "blue access stairs", "ventilation shaft", "loading gantry", "north service duct",
            "rope bridge", "discard chute", "clockwork landing", "drainage steps", "records ramp", "freight catwalk" };
        var turnNumber = 0;
        var committed = 0;
        var returnChecks = 0;
        var misses = 0;
        var started = Stopwatch.StartNew();
        foreach (var route in routes)
        {
            var original = await Look();
            await Send($"Follow the {route}.");
            var reached = await Look();
            await Send("look around");
            await Send($"Search the {route} for a clue.");
            await Send("look around");
            var after = await Look();
            if (reached.Place.Id != original.Place.Id)
            {
                var edge = after.Passages.FirstOrDefault(passage => passage.DestinationId == original.Place.Id);
                await Send(edge is null ? "back" : "go " + edge.Name);
                var returned = await Look();
                if (returned.Place.Id == original.Place.Id && returned.Place == original.Place with { CanonContext = returned.Place.CanonContext })
                    returnChecks++;
                else
                    misses++;
            }
            else
                await Send("look around");
        }
        output.WriteLine($"FIFTY attempted={turnNumber} committed={committed} exact_returns={returnChecks} return_misses={misses} wall_ms={started.ElapsedMilliseconds}");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);
        Assert.Equal(50, turnNumber);
        Assert.Equal(0, misses);
        Assert.Equal(50, committed);

        Task<UnchartedScene> Look() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        async Task Send(string text)
        {
            var current = await Look();
            var request = new UnchartedTurn(Guid.NewGuid(), current.Place.Id, current.Version, text);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), request);
            turnNumber++;
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"TURN {turnNumber:D2} | {current.Place.Name} | {text} | rejected {(int)response.StatusCode} | {await response.Content.ReadAsStringAsync()}");
                return;
            }
            var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            committed++;
            var next = await Look();
            Assert.Equal(result.SceneId, next.Place.Id);
            Assert.Equal(result.Version, next.Version);
            output.WriteLine($"TURN {turnNumber:D2} | {current.Place.Name} | {text} | {result.Outcome} | {result.Message}");
            if (next.Place.Id != current.Place.Id || next.Entities.Count != current.Entities.Count)
                output.WriteLine($"SCENE {turnNumber:D2} | {next.Place.Name} | {next.Place.Description} | " +
                    string.Join(" / ", next.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
        }
    }

    [UnchartedLiveFact]
    public Task RunsTwoDiverseLongAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: false);

    [UnchartedLiveFact]
    public Task RunsTwoCombatAwareAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true);

    [UnchartedLiveFact]
    public Task RunsTwoConsequentialAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true, pursuePassages: true);

    [UnchartedLiveFact]
    public Task RunsTwoClueAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true, pursueClues: true);

    [UnchartedLiveFact]
    public Task RunsTwoReachableClueAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true,
        pursueClues: true, clueTravelLimit: 4, unlockedClueRoutes: true);

    [UnchartedLiveFact]
    public Task RunsTwoRoomLeadAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true,
        pursueClues: true, clueTravelLimit: 4, unlockedClueRoutes: true, pursueRoomLeads: true);

    [UnchartedLiveFact]
    public Task RunsTwoResolutionAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true,
        pursuePassages: true, pursueClues: true, clueTravelLimit: 4, unlockedClueRoutes: true, pursueRoomLeads: true,
        inspectObjects: true);

    [UnchartedLiveFact]
    public Task RunsTwoAnchoredAdventures() => RunLongAdventuresAsync(host, host.Usage, output, combatAware: true,
        pursuePassages: true, pursueClues: true, clueTravelLimit: 4, unlockedClueRoutes: true, pursueRoomLeads: true,
        inspectObjects: true, enrichSetting: true);

    internal sealed record ClueRun(int Found, int Attempted, int Confirmed, int Returned, int Actions, int MissedReturns);
    private enum AdventureTurn { Planned, CombatRecovery, FollowUp }

    internal static async Task<ClueRun[]> RunLongAdventuresAsync(GaeWebApplicationFactory host, ContactUsageLog? usage,
        ITestOutputHelper output, bool combatAware, bool pursuePassages = false, bool pursueClues = false,
        int clueTravelLimit = 2, bool unlockedClueRoutes = false, string campaignPrefix = "chaos", bool pursueRoomLeads = false,
        bool inspectObjects = false, bool enrichSetting = false)
    {
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        if (pursueClues)
        {
            var model = host.Services.GetRequiredService<IUnchartedModel>();
            output.WriteLine($"ADVENTURE-CONFIG clue_followups={model.ClueFollowUpsEnabled} route_aware_clues={model.RouteAwareCluesEnabled} clue_travel_limit={clueTravelLimit} unlocked_clue_routes={unlockedClueRoutes}");
        }
        if (pursueRoomLeads)
            output.WriteLine($"ADVENTURE-CONFIG room_leads={host.Services.GetRequiredService<IUnchartedModel>().RoomLeadsEnabled}");
        if (inspectObjects)
            output.WriteLine($"ADVENTURE-CONFIG encounter_consequences={host.Services.GetRequiredService<IUnchartedModel>().EncounterConsequencesEnabled}");
        if (enrichSetting)
            output.WriteLine($"ADVENTURE-CONFIG arrival_anchors={host.Services.GetRequiredService<IUnchartedModel>().ArrivalAnchorsEnabled}");
        return [await RunAdventureAsync("dispatch", OfficeAdventure, maritime: false),
            await RunAdventureAsync("soundings", MaritimeAdventure, maritime: true)];

        async Task<ClueRun> RunAdventureAsync(string label, AdventureLeg[] legs, bool maritime)
        {
            var campaign = $"{campaignPrefix}-{label}";
            await PrepareAsync(gm, campaign, maritime, enrichSetting);
            var usageStart = usage?.Samples.Count ?? 0;
            var clock = Stopwatch.StartNew();
            var attempts = 0;
            var committed = 0;
            var blocked = 0;
            var recoveryAttempts = 0;
            var recoveryCommits = 0;
            var recoveryRolls = 0;
            var unfinishedFights = 0;
            var dialogueAttempts = 0;
            var successfulDialogueChecks = 0;
            var placesWithFocus = new HashSet<string>(StringComparer.Ordinal);
            var exactReturns = 0;
            var missedReturns = 0;
            var rolls = 0;
            var resolvedAgendas = 0;
            var attemptedGates = new HashSet<string>(StringComparer.Ordinal);
            var sideEntries = 0;
            var sideReturns = 0;
            var knownPlaces = new Dictionary<string, UnchartedScene>(StringComparer.Ordinal);
            var clueDiscoveries = new HashSet<string>(StringComparer.Ordinal);
            var clueAttempts = new HashSet<string>(StringComparer.Ordinal);
            var clueConfirmations = 0;
            var clueReturns = 0;
            var clueActions = 0;
            var clueMissedReturns = 0;
            var roomLeadsOffered = 0;
            var roomLeadsUsed = 0;
            var roomLeadSuccesses = 0;
            var journalStart = (await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(player, $"{campaign}/uncharted/journal")).Length;
            Assert.Equal(0, journalStart);
            foreach (var leg in legs)
            {
                var start = await Look();
                await Send("approach", "Follow " + leg.Route + ".");
                var arrived = await Look();
                if (pursuePassages && arrived.Place.Id != start.Place.Id &&
                    arrived.Passages.FirstOrDefault(passage => passage.DestinationId == start.Place.Id && !passage.Blocked) is { } entryReturn &&
                    arrived.Passages.FirstOrDefault(passage => passage is { Blocked: true, GateKind: not null } &&
                        !attemptedGates.Contains(passage.GateKind)) is { } lead)
                {
                    attemptedGates.Add(lead.GateKind!);
                    await PursuePassageAsync(leg, arrived, entryReturn, lead);
                    continue;
                }
                var passageControl = Release(arrived);
                UnchartedResult? listening = null;
                if (passageControl is not null)
                {
                    await Send("release", "activate " + passageControl.Name);
                    await Send("continue", "Follow " + leg.Route + ".");
                    arrived = await Look();
                }
                else
                {
                    await Send("survey", "Examine " + leg.Observation + ".");
                    listening = await Send("listen", "Listen for signs of activity near " + leg.Route + ".");
                }

                var interlocutor = First(arrived, entity => entity.Kind == "npc");
                var inquiry = await Send("inquire", interlocutor is null
                    ? "Investigate " + leg.Question + "."
                    : $"Ask {interlocutor.Name} about {leg.Question}.");
                var search = await Send("search", "Search " + leg.Investigation + ".");
                var next = await Look();
                var goal = next.Agendas?.FirstOrDefault(agenda => agenda.Stage != "resolved");
                var fixture = First(next, entity => entity.Kind == "feature" && entity.Name == goal?.Fixture)
                    ?? First(next, entity => entity.Kind is "object" or "feature");
                var leadAction = pursueRoomLeads ? CurrentLeadAction(next, search, inquiry, listening) : null;
                var ordinaryInteraction = fixture switch
                {
                    null => "Examine " + leg.Observation + ".",
                    { Kind: "object" } when inspectObjects => "inspect " + fixture.Name,
                    _ => (fixture.Active ? "deactivate " : "activate ") + fixture.Name
                };
                var interaction = await Send("interact", leadAction ?? ordinaryInteraction);
                if (leadAction is not null)
                {
                    roomLeadsUsed++;
                    if (interaction is { Outcome: "changed" or "observed" } || interaction?.Check?.Success == true)
                        roomLeadSuccesses++;
                }

                var creature = First(await Look(), entity => entity.Kind == "creature" && entity.Hp != 0);
                var response = await Send("respond", creature is null
                    ? interlocutor is null ? "Read " + leg.Observation + " for signs of recent work."
                        : $"Negotiate with {interlocutor.Name} about {leg.Question}."
                    : "attack " + creature.Name);
                if (combatAware && creature is not null && response is { Outcome: "combat" or "defeated" })
                    await FinishFightAsync(creature.Name, response.Outcome);

                var beforeReturn = await Look();
                var back = beforeReturn.Passages.FirstOrDefault(route => route.DestinationId == start.Place.Id && !route.Blocked);
                if (back is not null)
                {
                    await Send("return", "go " + back.Name);
                    if ((await Look()).Place.Id == start.Place.Id) exactReturns++;
                    else missedReturns++;
                }
                else
                {
                    await Send("reassess", "Trace the path of " + leg.Observation + " from here.");
                }

                if (pursueClues && clueAttempts.Count < 3)
                    await FollowClueAsync();
            }

            var journal = await FirstContactPanel.GetAsync<UnchartedJournalEntry[]>(player, $"{campaign}/uncharted/journal");
            output.WriteLine($"ADVENTURE {label} attempts={attempts} commits={committed} returns={exactReturns} missed_returns={missedReturns} rolls={rolls} agendas={resolvedAgendas} journal_start={journalStart} journal_end={journal.Length} wall_ms={clock.ElapsedMilliseconds} blocked={blocked} recovery_attempts={recoveryAttempts} recovery_commits={recoveryCommits} recovery_rolls={recoveryRolls} unfinished_fights={unfinishedFights} dialogue_attempts={dialogueAttempts} successful_dialogue_checks={successfulDialogueChecks} side_entries={sideEntries} side_returns={sideReturns} clues_found={clueDiscoveries.Count} clue_attempts={clueAttempts.Count} clues_confirmed={clueConfirmations} clue_returns={clueReturns} clue_actions={clueActions} clue_missed_returns={clueMissedReturns}");
            if (pursueRoomLeads)
                output.WriteLine($"ADVENTURE-ROOM-LEADS {label} offers={roomLeadsOffered} used={roomLeadsUsed} successes={roomLeadSuccesses}");
            foreach (var sample in usage?.Samples.Skip(usageStart) ?? [])
                output.WriteLine($"ADVENTURE-USAGE {label} {sample}");
            Assert.Equal(64, attempts);
            return new ClueRun(clueDiscoveries.Count, clueAttempts.Count, clueConfirmations, clueReturns, clueActions, clueMissedReturns);

            async Task<UnchartedScene> Look()
            {
                var scene = await FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");
                if (pursueClues)
                {
                    knownPlaces[scene.Place.Id] = scene;
                    foreach (var clue in scene.FollowUps ?? [])
                        clueDiscoveries.Add(clue.Command);
                }
                return scene;
            }

            async Task FollowClueAsync()
            {
                var start = await Look();
                foreach (var clue in start.FollowUps ?? [])
                {
                    if (clue.Confirmed || clueAttempts.Contains(clue.Command))
                        continue;
                    var destinations = knownPlaces.Values.Where(scene => scene.Place.Name == clue.Place).Take(2).ToArray();
                    if (destinations.Length != 1)
                        continue;
                    var residentPlace = destinations[0].Place.Id;
                    var outward = KnownCluePath(knownPlaces, start.Place.Id, residentPlace, clueTravelLimit, unlockedClueRoutes);
                    var back = KnownCluePath(knownPlaces, residentPlace, start.Place.Id, clueTravelLimit, unlockedClueRoutes);
                    if (outward is null || back is null)
                        continue;

                    clueAttempts.Add(clue.Command);
                    var beforeUsage = usage?.Samples.Count;
                    var reached = await WalkCluePathAsync(outward);
                    var atResident = await Look();
                    var option = atResident.FollowUps?.FirstOrDefault(item => item is { Here: true, Confirmed: false }
                        && item.Command == clue.Command);
                    var confirmed = reached && atResident.Place.Id == residentPlace && option is not null &&
                        await Send("present clue", option.Command, AdventureTurn.FollowUp) is { Outcome: "encounter", SceneId: var at }
                        && at == residentPlace && (await Look()).FollowUps?.Any(item => item.Command == option.Command && item.Confirmed) == true;
                    if (confirmed)
                        clueConfirmations++;

                    var current = await Look();
                    var returnPath = KnownCluePath(knownPlaces, current.Place.Id, start.Place.Id, clueTravelLimit, unlockedClueRoutes);
                    if (returnPath is not null && await WalkCluePathAsync(returnPath) && (await Look()).Place.Id == start.Place.Id)
                    {
                        if (confirmed)
                            clueReturns++;
                    }
                    else
                        clueMissedReturns++;
                    Assert.Equal(beforeUsage, usage?.Samples.Count);
                    return;
                }
            }

            async Task<bool> WalkCluePathAsync(IReadOnlyList<UnchartedPassage> path)
            {
                foreach (var step in path)
                {
                    var current = await Look();
                    if (!current.Passages.Any(edge => IsKnownOpen(edge, unlockedClueRoutes) && edge.Name == step.Name && edge.DestinationId == step.DestinationId) ||
                        await Send("follow clue", "go " + step.Name, AdventureTurn.FollowUp) is not { Outcome: "arrived", SceneId: var id } ||
                        id != step.DestinationId)
                        return false;
                }
                return true;
            }

            async Task PursuePassageAsync(AdventureLeg leg, UnchartedScene arrived, UnchartedPassage entryReturn, UnchartedPassage lead)
            {
                await Send("test side passage", "go " + lead.Name);
                await Send("defer side passage", "go " + entryReturn.Name);
                await Send("revisit lead", "Follow " + leg.Route + ".");

                var action = lead.GateKind switch
                {
                    "npc" => $"Negotiate with {lead.Gatekeeper} about opening {lead.Name}",
                    "creature" => "attack " + lead.Gatekeeper,
                    _ => "activate " + lead.Gatekeeper
                };
                var resolution = await Send("act on lead", action);
                if (lead.GateKind == "creature" && resolution is { Outcome: "combat" or "defeated" })
                    await FinishFightAsync(lead.Gatekeeper!, resolution.Outcome);

                var ready = await Look();
                var passage = ready.Passages.FirstOrDefault(item => item.Name == lead.Name && !item.Blocked);
                var entered = passage is not null && await Send("enter side passage", "go " + passage.Name) is { Outcome: "arrived" };
                if (!entered && passage is null)
                    await Send("check lead", ready.Place.Id == arrived.Place.Id ? "inspect " + lead.Gatekeeper : "look");
                if (entered)
                    sideEntries++;

                var followUp = await Look();
                var clue = First(followUp, entity => entity.Kind == "object");
                var fixture = entered ? First(followUp, entity => entity.Kind == "feature") : null;
                var discoveryCommand = clue is not null ? "inspect " + clue.Name : fixture is not null ? "activate " + fixture.Name : "look";
                await Send("inspect consequence", discoveryCommand);
                var returnRoute = followUp.Passages.FirstOrDefault(item => !item.Blocked &&
                    item.DestinationId == (entered ? arrived.Place.Id : entryReturn.DestinationId));
                if (returnRoute is null)
                    await Send("reassess", "look");
                else
                {
                    await Send("return", "go " + returnRoute.Name);
                    if ((await Look()).Place.Id == returnRoute.DestinationId)
                    {
                        exactReturns++;
                        if (entered) sideReturns++;
                    }
                    else missedReturns++;
                }
            }

            async Task FinishFightAsync(string opponent, string outcome)
            {
                const int responseLimit = 4;
                for (var attempt = 1; attempt <= responseLimit && outcome == "combat"; attempt++)
                {
                    var scene = await Look();
                    var sheet = await FirstContactPanel.GetAsync<UnchartedSheet>(player, $"{campaign}/uncharted/sheet");
                    var canRetreat = scene.Passages.Any(passage =>
                        passage.DestinationId is not null && passage.Access == "open" && !passage.Blocked);
                    var retreat = canRetreat && (sheet.Hp * 3 <= sheet.MaxHp || attempt == responseLimit);
                    var resolved = await Send("combat", retreat ? "flee" : $"attack {opponent}", AdventureTurn.CombatRecovery);
                    if (resolved is not null && resolved.Outcome != "blocked")
                        outcome = resolved.Outcome;
                }
                if (outcome == "defeated")
                    await Send("combat", "recover", AdventureTurn.CombatRecovery);
                if (outcome == "combat")
                    unfinishedFights++;
            }

            async Task<UnchartedResult?> Send(string beat, string text, AdventureTurn kind = AdventureTurn.Planned)
            {
                var before = await Look();
                var turn = new UnchartedTurn(Guid.NewGuid(), before.Place.Id, before.Version, text);
                using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
                var (entry, index) = kind switch
                {
                    AdventureTurn.CombatRecovery => ("ADVENTURE-RECOVERY", ++recoveryAttempts),
                    AdventureTurn.FollowUp => ("ADVENTURE-FOLLOWUP", ++clueActions),
                    _ => ("ADVENTURE-TURN", ++attempts)
                };
                var dialogue = text.StartsWith("Ask ", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("Negotiate ", StringComparison.OrdinalIgnoreCase);
                if (dialogue)
                    dialogueAttempts++;
                if (!response.IsSuccessStatusCode)
                {
                    var explanation = await response.Content.ReadAsStringAsync();
                    output.WriteLine($"{entry} {label} {index:D2} | {beat} | {before.Place.Name} | {text} | rejected {(int)response.StatusCode} | {explanation}");
                    return null;
                }
                var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
                if (result.RoomAction is not null)
                    roomLeadsOffered++;
                var after = await Look();
                Assert.Equal(result.SceneId, after.Place.Id);
                Assert.Equal(result.Version, after.Version);
                if (dialogue && result.Check?.Success == true)
                    successfulDialogueChecks++;
                if (before.Place.Id != after.Place.Id && after.Place.EncounterFocus is { } focus &&
                    placesWithFocus.Add(after.Place.Id))
                    output.WriteLine($"ADVENTURE-FOCUS {label} {attempts:D2} | {focus} | {after.Place.Name}");
                if (kind == AdventureTurn.CombatRecovery)
                {
                    recoveryCommits++;
                    recoveryRolls += result.Rolls?.Count ?? 0;
                }
                else if (kind == AdventureTurn.Planned)
                {
                    committed++;
                    rolls += result.Rolls?.Count ?? 0;
                    if (result.Outcome == "blocked")
                        blocked++;
                }
                if (after.Place.Id == before.Place.Id && after.Agendas is { } agendas && before.Agendas is { } prior)
                    resolvedAgendas += agendas.Count(agenda => agenda.Stage == "resolved" && prior.Any(earlier =>
                        earlier.Npc == agenda.Npc && earlier.Fixture == agenda.Fixture && earlier.Stage != "resolved"));
                output.WriteLine($"{entry} {label} {index:D2} | {beat} | {before.Place.Name} | {text} | {result.Outcome} | {result.Message}");
                if (before.Place.Id != after.Place.Id || !before.Entities.SequenceEqual(after.Entities))
                    output.WriteLine($"ADVENTURE-SCENE {label} {attempts:D2} | {after.Place.Name} | {after.Place.Description} | " +
                        string.Join(" / ", after.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
                return result;
            }
        }

        static UnchartedEntity? First(UnchartedScene scene, Func<UnchartedEntity, bool> condition)
            => scene.Entities.Where(condition).OrderBy(entity => entity.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

        static string? CurrentLeadAction(UnchartedScene scene, params UnchartedResult?[] replies)
            => replies.FirstOrDefault(reply => reply is { RoomAction: { } command } &&
                reply.SceneId == scene.Place.Id && reply.Version == scene.Version &&
                !command.StartsWith("go ", StringComparison.Ordinal))?.RoomAction;

        static UnchartedEntity? Release(UnchartedScene scene)
            => First(scene, entity => entity.Kind == "feature" && !entity.Active && entity.Name.StartsWith("Release for ", StringComparison.Ordinal));
    }

    private static bool IsKnownOpen(UnchartedPassage passage, bool unlockedClueRoutes)
        => passage is { Blocked: false, DestinationId: not null } &&
            (passage.Access == "open" || unlockedClueRoutes && passage.Access == "control");

    private static IReadOnlyList<UnchartedPassage>? KnownCluePath(IReadOnlyDictionary<string, UnchartedScene> places,
        string from, string destination, int limit, bool unlockedClueRoutes)
    {
        if (from == destination)
            return [];
        var seen = new HashSet<string>(StringComparer.Ordinal) { from };
        var queue = new Queue<(string Place, UnchartedPassage[] Path)>();
        queue.Enqueue((from, []));
        while (queue.TryDequeue(out var current))
        {
            if (current.Path.Length >= limit || !places.TryGetValue(current.Place, out var scene))
                continue;
            foreach (var edge in scene.Passages.Where(passage => IsKnownOpen(passage, unlockedClueRoutes))
                .OrderBy(passage => passage.Name, StringComparer.Ordinal))
            {
                var next = edge.DestinationId!;
                if (!seen.Add(next))
                    continue;
                UnchartedPassage[] path = [..current.Path, edge];
                if (next == destination)
                    return path;
                queue.Enqueue((next, path));
            }
        }
        return null;
    }

    [UnchartedLiveFact]
    public async Task RunsFrozenProposalPanel()
    {
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        var score = 0;
        var run = Guid.NewGuid().ToString("N")[..8];
        foreach (var item in Panel)
        {
            var id = $"live-{run}-{item.Id}";
            await PrepareAsync(gm, id);
            var original = await FirstContactPanel.GetAsync<UnchartedScene>(player, $"{id}/uncharted/scene");
            var action = new UnchartedTurn(Guid.NewGuid(), original.Place.Id, original.Version, item.Action);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{id}/uncharted/turns"), action);
            if (!response.IsSuccessStatusCode)
            {
                output.WriteLine($"PANEL {item.Id} rejected {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                continue;
            }
            var result = (await response.Content.ReadFromJsonAsync<UnchartedResult>())!;
            var after = await FirstContactPanel.GetAsync<UnchartedScene>(player, $"{id}/uncharted/scene");
            var passed = item.Type switch
            {
                "travel" => result.Outcome == "arrived" && after.Place.Id != original.Place.Id && after.Place.Provenance == "generated" ||
                            result.Outcome == "blocked" && after.Passages.Count > 0,
                "local" => after.Place.Id == original.Place.Id && result.Outcome is "encounter" or "nothing" or "obstacle",
                _ => after.Place.Id == original.Place.Id && after.Entities.Count == 0 && after.Passages.Count == 0
            };
            if (passed)
                score++;
            output.WriteLine($"PANEL {item.Id} {(passed ? "pass" : "miss")} {result.Outcome}. {result.Message}");
            output.WriteLine($"SCENE {item.Id} {after.Place.Name}. {after.Place.Description} " +
                string.Join(" ", after.Entities.Select(entity => $"{entity.Name}: {entity.Description}")));
        }
        output.WriteLine($"PANEL exact gate {score}/{Panel.Length}");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);
    }

    [UnchartedLiveFact]
    public async Task RunsThirtyRouteHoldout()
    {
        const string campaign = "live-arum";
        using var gm = host.CreateAdminClient();
        using var player = host.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await PrepareAsync(gm, campaign, holdout: true);
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted");
        var original = File.ReadAllLines(Path.Combine(fixtures, "holdout-routes.txt"));
        var routes = Environment.GetEnvironmentVariable("GAE_UNCHARTED_HOLDOUT_RESERVE") == "1"
            ? original.Concat(File.ReadAllLines(Path.Combine(fixtures, "holdout-reserve-routes.txt"))).ToArray()
            : original;
        var passages = new HashSet<string>(StringComparer.Ordinal);
        var trajectory = new List<(UnchartedScene Scene, string ReturnRoute)>();
        foreach (var text in routes)
        {
            var start = await Look();
            var result = await TryTurn(start, text);
            if (result?.Outcome == "blocked")
            {
                var after = await Look();
                var release = after.Entities.FirstOrDefault(entity => entity.Kind == "feature" && !entity.Active &&
                    entity.Name.StartsWith("Release for ", StringComparison.Ordinal));
                if (release is not null)
                {
                    await TryTurn(after, "activate " + release.Name);
                    result = await TryTurn(await Look(), text);
                }
            }
            if (result?.Outcome == "arrived")
            {
                var arrived = await Look();
                var reverse = arrived.Passages.FirstOrDefault(passage => passage.DestinationId == start.Place.Id);
                if (arrived.Place.Provenance == "generated")
                    passages.Add(arrived.Place.Id);
                if (reverse is not null)
                    trajectory.Add((arrived, reverse.Name));
                output.WriteLine($"HOLDOUT {text} → {arrived.Place.Name}. {arrived.Place.Description}");
            }
            else
                output.WriteLine($"HOLDOUT {text} → {result?.Outcome ?? "rejected"}. {result?.Message}");
        }
        var measured = host.Usage.Samples.Count;
        var returns = 0;
        foreach (var (saved, reverse) in trajectory.AsEnumerable().Reverse())
        {
            var current = await Look();
            if (current.Place.Id != saved.Place.Id || current.Place.Description != saved.Place.Description)
                break;
            var moved = await TryTurn(current, "go " + reverse);
            if (moved?.Outcome != "arrived")
                break;
            returns++;
        }
        output.WriteLine($"HOLDOUT unique {passages.Count}/{routes.Length}; exact backward chain {returns}; model calls during return {host.Usage.Samples.Count - measured}.");
        foreach (var sample in host.Usage.Samples)
            output.WriteLine("USAGE " + sample);

        Task<UnchartedScene> Look() => FirstContactPanel.GetAsync<UnchartedScene>(player, $"{campaign}/uncharted/scene");

        async Task<UnchartedResult?> TryTurn(UnchartedScene start, string text)
        {
            var turn = new UnchartedTurn(Guid.NewGuid(), start.Place.Id, start.Version, text);
            using var response = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/uncharted/turns"), turn);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<UnchartedResult>();
            output.WriteLine($"HOLDOUT rejected {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return null;
        }
    }

    internal static async Task PrepareAsync(HttpClient gm, string campaign, bool holdout = false, bool enrichSetting = false)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, holdout ? "Soundings of Arum" : "Department of Downward Mobility",
                holdout ? "Quiet, practical maritime survey" : "Dry corporate absurdism"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{campaign}/members/user");
        var profile = holdout ? new UnchartedPersonality(
            "Understated humor among tired surveyors", "Unlikely events need a physical explanation",
            "Treat tide changes and failing fixtures as tangible risks", "Show one new part of the geography at a time",
            "Reveal a small piece of island history", "Leave clear return paths", "An old repair leaves a clue to the people who made it.")
            : new UnchartedPersonality(
            "Dry humor delivered by officious creatures", "Use physical paperwork and improbable encounters",
            "Show the danger and allow withdrawal", "One new discovery per action", "A duty or opportunity the player can decline",
            "Leave a path for a different approach", "A filing cabinet trapped a tea trolley and bills it for floor space.");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/uncharted/personality", profile);
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Uncharted",
            holdout ? "soundings-of-arum.md" : "department-of-downward-mobility.md"));
        await FirstContactPanel.ImportAsync(gm, campaign, "setting", source, "public");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/setting/publish/1");
        if (enrichSetting)
        {
            await FirstContactPanel.ImportAsync(gm, campaign, "setting-notes", ArrivalAnchorCorpus.Source(holdout), "public");
            await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/setting-notes/publish/1");
        }
    }
}

public sealed class UnchartedLiveFixture : GaeWebApplicationFactory
{
    internal ContactUsageLog Usage { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Enabled"] = "true",
            ["FirstContact:Uncharted:Enabled"] = "true",
            ["FirstContact:Model:Endpoint"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENDPOINT"),
            ["FirstContact:Model:Name"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MODEL"),
            ["FirstContact:Model:ReasoningEffort"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_REASONING"),
            ["FirstContact:Model:Provider"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"),
            ["FirstContact:Model:AllowRemote"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ALLOW_REMOTE"),
            ["FirstContact:Library:AllowRemoteSourceText"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ALLOW_REMOTE"),
            ["FirstContact:Uncharted:ProposalTransport"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_TRANSPORT"),
            ["FirstContact:Uncharted:NarrativeMemory"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MEMORY") ?? "true",
            ["FirstContact:Uncharted:Agendas"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_AGENDAS") ?? "false",
            ["FirstContact:Uncharted:GroundedDialogue"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE") ?? "false",
            ["FirstContact:Uncharted:EncounterDirector"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR") ?? "false",
            ["FirstContact:Uncharted:EncounterConsequences"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENCOUNTER_CONSEQUENCES") ?? "false",
            ["FirstContact:Uncharted:SidePassageDiscoveries"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_DESTINATION_DISCOVERIES") ?? "false",
            ["FirstContact:Uncharted:ArrivalAnchors"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ARRIVAL_ANCHORS") ?? "false",
            ["FirstContact:Uncharted:LocalExploration"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION") ?? "false",
            ["FirstContact:Uncharted:OmitProposalExamples"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_OMIT_PROPOSAL_EXAMPLES") ?? "false",
            ["FirstContact:Uncharted:ConsequentialPassages"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES") ?? "false",
            ["FirstContact:Uncharted:ClueFollowUps"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS") ?? "false",
            ["FirstContact:Uncharted:RouteAwareClues"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_CLUE_ROUTE_AWARE") ?? "false",
            ["FirstContact:Uncharted:RoomLeads"] = Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ROOM_LEADS") ?? "false"
        }));
        builder.ConfigureLogging(logging => logging.AddProvider(Usage));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IFirstContactModel>();
            services.AddSingleton<IFirstContactModel, ScriptedUnchartedModel>();
        });
    }
}

public sealed class UnchartedLiveFactAttribute : FactAttribute
{
    public UnchartedLiveFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_MODEL")) ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENDPOINT")))
            Skip = "Configure a GAE_UNCHARTED_LIVE provider and model to run this panel.";
    }
}

public sealed class UnchartedCodexFactAttribute : FactAttribute
{
    public UnchartedCodexFactAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE"), "true", StringComparison.OrdinalIgnoreCase))
            Skip = "This smoke test requires the Codex CLI and scoped dialogue.";
    }
}

public sealed class UnchartedEncounterDirectorFactAttribute : FactAttribute
{
    public UnchartedEncounterDirectorFactAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR"), "true", StringComparison.OrdinalIgnoreCase))
            Skip = "This pilot requires the Codex CLI and the encounter director.";
    }
}
