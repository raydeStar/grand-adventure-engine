using System.Text.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private enum WorldIntentKind { Look, Inspect, Travel, Climb, Follow, Investigate, Search, Negotiate, Activate, Deactivate, Advantage, Free }
    private sealed record WorldIntent(WorldIntentKind Kind, string Target)
    {
        public string Key => TargetKey(Target);
        public string Probe => $"{Kind}:{Key}";
        public bool Expands => Kind is WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Follow
            or WorldIntentKind.Investigate or WorldIntentKind.Search or WorldIntentKind.Free;
        public string[] AllowedOutcomes => Kind switch
        {
            WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Follow
                => ["region", "location", "sublocation", "connection", "obstacle", "nothing"],
            WorldIntentKind.Investigate when Target.Contains("behind ", StringComparison.OrdinalIgnoreCase)
                => ["location", "sublocation", "connection", "obstacle", "nothing"],
            WorldIntentKind.Investigate or WorldIntentKind.Free
                => ["region", "location", "sublocation", "connection", "encounter", "obstacle", "nothing"],
            _ => ["encounter", "obstacle", "nothing"]
        };
    }
    private sealed record WorldReceipt(UnchartedTurn Request, UnchartedResult Result);
    private sealed record TurnEffect(string Outcome, string Message, string Summary, UnchartedCheck? Check = null);
    private sealed record WorldProposal(long Epoch, UnchartedProposal Draft, IReadOnlyList<ContactEntry> Context);

    private static readonly (string Prefix, WorldIntentKind Kind)[] WorldVerbs =
    [
        ("look around", WorldIntentKind.Look), ("look at", WorldIntentKind.Inspect), ("look", WorldIntentKind.Look),
        ("examine", WorldIntentKind.Inspect), ("inspect", WorldIntentKind.Inspect),
        ("go back", WorldIntentKind.Travel), ("return via", WorldIntentKind.Travel),
        ("go through", WorldIntentKind.Travel), ("walk through", WorldIntentKind.Travel),
        ("travel to", WorldIntentKind.Travel), ("walk to", WorldIntentKind.Travel), ("go to", WorldIntentKind.Travel),
        ("go", WorldIntentKind.Travel), ("enter", WorldIntentKind.Travel),
        ("climb onto", WorldIntentKind.Climb), ("climb up", WorldIntentKind.Climb), ("climb", WorldIntentKind.Climb),
        ("follow", WorldIntentKind.Follow), ("investigate", WorldIntentKind.Investigate),
        ("search", WorldIntentKind.Search), ("try to negotiate with", WorldIntentKind.Negotiate),
        ("negotiate with", WorldIntentKind.Negotiate), ("talk to", WorldIntentKind.Negotiate),
        ("switch on", WorldIntentKind.Activate), ("activate", WorldIntentKind.Activate), ("open", WorldIntentKind.Activate),
        ("switch off", WorldIntentKind.Deactivate), ("deactivate", WorldIntentKind.Deactivate), ("close", WorldIntentKind.Deactivate),
        ("give me", WorldIntentKind.Advantage), ("grant me", WorldIntentKind.Advantage), ("set my", WorldIntentKind.Advantage),
        ("increase my", WorldIntentKind.Advantage), ("award me", WorldIntentKind.Advantage)
    ];

    /// <inheritdoc />
    public async Task<UnchartedResult> PlayAsync(string campaign, string actor, UnchartedTurn turn, CancellationToken ct)
    {
        if (turn.ActionId == Guid.Empty || !Fits(turn.Text, 420) || !Fits(turn.SceneId, 40) || turn.ExpectedVersion < 0)
            throw Bad("Send a turn ID, the observed scene and version, and a short action.");
        actor = Normalize(actor);
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        var prior = await UnchartedReceiptAsync(c, null, campaign, actor, turn.ActionId, ct);
        if (prior is not null)
            return Replay(prior, turn);
        var intent = ParseWorldIntent(turn.Text);
        var scene = await UnchartedSnapshotAsync(c, null, campaign, actor, ct);
        var edge = MatchEdge(scene, intent);
        RequireObserved(turn, scene, edge is not null);

        WorldProposal? proposed = null;
        var wasProbed = intent.Expands && edge is null
            ? await ReadProbeAsync(c, null, campaign, scene.Current.Place.Id, intent.Probe, ct)
            : null;
        if (intent.Expands && intent.Key.Length != 0 && intent.Key != "back" && edge is null && wasProbed is null &&
            MatchEntity(scene, intent) is null)
        {
            var state = await UnchartedCampaignAsync(c, campaign, ct);
            var canon = (await EvidenceAsync(c, campaign, "", false, null, ct))
                .Where(entry => !entry.Inference && !entry.Contradiction).ToArray();
            var context = SelectWorldContext(canon, scene, intent);
            var profile = await PersonalityAsync(c, campaign, ct);
            var landmarks = scene.Current.Owner.Length == 0
                ? await LoopLandmarksAsync(c, null, campaign, scene.Current.Place.Id, ct)
                : [];
            var facts = (await GmFactsAsync(c, null, campaign, ct)).Where(fact => !canon.Any(entry =>
                WorldKey(entry.Subject) == WorldKey(fact.Subject) && WorldKey(entry.Predicate) == WorldKey(fact.Predicate) &&
                WorldKey(entry.Value) != WorldKey(fact.Value))).ToArray();
            var input = new UnchartedInput(intent.Kind.ToString().ToLowerInvariant(), intent.Target, state.Voice, profile,
                scene.Scene, landmarks, context.Select(entry => new ContactChoice(entry.Id,
                    $"{entry.Subject} {entry.Predicate} {entry.Value}")).ToArray(), facts,
                await UnchartedTimelineAsync(c, campaign, ct), intent.AllowedOutcomes,
                await EstablishedPlaceNamesAsync(c, campaign, scene.Current.Owner, ct));
            await db.Database.CloseConnectionAsync();
            var draft = await uncharted.ProposeAsync(input, ct);
            ValidateWorldProposal(draft, intent, canon, scene.Current.Place.Name);
            proposed = new WorldProposal(state.Epoch, draft, context);
            await db.Database.OpenConnectionAsync(ct);
        }

        await using var tx = await c.BeginTransactionAsync(ct);
        var currentCanon = await LockCampaignAsync(c, tx, campaign, ct);
        prior = await UnchartedReceiptAsync(c, tx, campaign, actor, turn.ActionId, ct);
        if (prior is not null)
            return Replay(prior, turn);
        var current = await UnchartedSnapshotAsync(c, tx, campaign, actor, ct);
        edge = MatchEdge(current, intent);
        var probe = await ReadProbeAsync(c, tx, campaign, current.Current.Place.Id, intent.Probe, ct);
        RequireObserved(turn, current, edge is not null || probe is not null);
        var campaignState = await SingleAsync(c, tx, "SELECT name FROM fc_campaign WHERE id=$1",
            reader => reader.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
        await BootstrapUnchartedAsync(c, tx, campaign, campaignState, actor, current, ct);

        TurnEffect effect;
        if (edge is not null)
            effect = await TraverseWorldEdgeAsync(c, tx, campaign, actor, current, edge, ct);
        else if (probe is not null)
            effect = probe;
        else if (MatchEntity(current, intent) is { } entity)
            effect = await InteractWorldEntityAsync(c, tx, campaign, current, intent, entity, ct);
        else if (proposed is not null)
        {
            if (proposed.Epoch != currentCanon.Epoch)
                throw Conflict("The reviewed setting changed while you explored. Try the action again.");
            effect = await ApplyWorldProposalAsync(c, tx, campaign, actor, current, intent, proposed, ct);
        }
        else
            effect = ObserveWorld(current, intent);

        var after = await UnchartedSnapshotAsync(c, tx, campaign, actor, ct);
        var result = new UnchartedResult(effect.Outcome, effect.Message, after.Current.Place.Id, after.Scene.Version, effect.Check);
        await WriteAsync(c, tx, """
            INSERT INTO uc_event(campaign,actor,id,place,request,result,summary) VALUES ($1,$2,$3,$4,$5::jsonb,$6::jsonb,$7)
            """, ct, campaign, actor, turn.ActionId, current.Current.Place.Id, JsonSerializer.Serialize(turn, Json),
            JsonSerializer.Serialize(result, Json), effect.Summary);
        await tx.CommitAsync(ct);
        return result;
    }

    private static WorldIntent ParseWorldIntent(string raw)
    {
        var text = raw.Trim().TrimEnd('.', '!', '?').TrimEnd();
        if (text.Equals("back", StringComparison.OrdinalIgnoreCase) || text.Equals("go back", StringComparison.OrdinalIgnoreCase))
            return new WorldIntent(WorldIntentKind.Travel, "back");
        foreach (var (prefix, kind) in WorldVerbs)
        {
            if (text.Equals(prefix, StringComparison.OrdinalIgnoreCase))
                return new WorldIntent(kind, "");
            if (text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
            {
                var target = text[(prefix.Length + 1)..].Trim();
                if (kind == WorldIntentKind.Negotiate && target.IndexOf(" instead of ", StringComparison.OrdinalIgnoreCase) is int stop && stop >= 0)
                    target = target[..stop];
                return new WorldIntent(kind, target);
            }
        }
        return new WorldIntent(WorldIntentKind.Free, text);
    }

    private static string TargetKey(string value)
    {
        var key = WorldKey(value);
        foreach (var article in new[] { "the ", "an ", "a " })
        {
            if (key.StartsWith(article, StringComparison.Ordinal))
                return key[article.Length..];
        }
        return key;
    }

    private static WorldEdge? MatchEdge(WorldSnapshot snapshot, WorldIntent intent)
    {
        if (intent.Kind is not (WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Follow
            or WorldIntentKind.Investigate or WorldIntentKind.Free))
            return null;
        if (intent.Key == "back")
            return snapshot.Edges.FirstOrDefault(edge => edge.TargetId == snapshot.Position?.PreviousId);
        var choices = snapshot.Edges.Where(edge => TargetKey(edge.Key) == intent.Key ||
            (edge.Discovered && TargetKey(edge.TargetName) == intent.Key)).ToArray();
        return choices.Length == 1 ? choices[0] : null;
    }

    private static UnchartedEntity? MatchEntity(WorldSnapshot snapshot, WorldIntent intent)
    {
        if (intent.Kind is WorldIntentKind.Look or WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Free)
            return null;
        var locals = snapshot.Scene.Entities.Where(entity => TargetKey(entity.Name) == intent.Key).ToArray();
        if (locals.Length == 0 && intent.Key is "creature" or "merchant" or "keeper" or "npc")
            locals = snapshot.Scene.Entities.Where(entity => intent.Key == "creature" ? entity.Kind == "creature" :
                entity.Kind == "npc" && (intent.Key == "npc" || TargetKey(entity.Name).Contains(intent.Key, StringComparison.Ordinal))).ToArray();
        return locals.Length == 1 ? locals[0] : null;
    }

    private static void RequireObserved(UnchartedTurn turn, WorldSnapshot current, bool reusable)
    {
        if (turn.SceneId != current.Scene.Place.Id ||
            turn.ExpectedVersion > current.Scene.Version ||
            (!reusable && turn.ExpectedVersion != current.Scene.Version))
            throw Conflict("The location changed. Look again before acting.");
    }

    private static Task<WorldReceipt?> UnchartedReceiptAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, Guid id, CancellationToken ct)
        => SingleAsync(c, tx, "SELECT request,result FROM uc_event WHERE campaign=$1 AND actor=$2 AND id=$3",
            r => new WorldReceipt(ReadJson<UnchartedTurn>(r.GetString(0)), ReadJson<UnchartedResult>(r.GetString(1))),
            ct, campaign, actor, id);

    private static UnchartedResult Replay(WorldReceipt receipt, UnchartedTurn turn)
        => receipt.Request == turn ? receipt.Result : throw Conflict("That turn ID already belongs to another action.");

    private static Task<TurnEffect?> ReadProbeAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, string place,
        string intent, CancellationToken ct)
        => SingleAsync(c, tx, "SELECT outcome,message FROM uc_probe WHERE campaign=$1 AND place=$2 AND intent=$3",
            r => new TurnEffect(r.GetString(0), r.GetString(1), "A known local lead was checked again."), ct, campaign, place, intent);

    private static ContactEntry[] SelectWorldContext(ContactEntry[] canon, WorldSnapshot location, WorldIntent intent)
    {
        var terms = WorldForgeIndex.Tokenize($"{location.Current.Place.Name} {intent.Target}");
        return canon.Select(entry => (Entry: entry, Score: terms.Count(WorldForgeIndex.Tokenize(
                $"{entry.Subject} {entry.Predicate} {entry.Value}").Contains)))
            .OrderByDescending(item => item.Entry.Kind == "constraint").ThenByDescending(item => item.Score)
            .ThenBy(item => item.Entry.Id, StringComparer.Ordinal).Take(14).Select(item => item.Entry).ToArray();
    }

    private static void ValidateWorldProposal(UnchartedProposal proposal, WorldIntent intent, ContactEntry[] canon,
        string? currentName = null)
    {
        if (proposal is null || !intent.AllowedOutcomes.Contains(proposal.Outcome) ||
            !Fits(proposal.Description, 600) || proposal.Access is not ("open" or "climb" or "control") ||
            proposal.Entities is null || proposal.Entities.Count > 3 || proposal.ExistingPlaceId is null)
            throw new FirstContactException(502, "The proposed event does not fit the exploration contract.");
        if ((proposal.Outcome is "region" or "location" or "sublocation") && (!Fits(proposal.Name, 90) || WorldKey(proposal.Name).Length == 0))
            throw new FirstContactException(502, "The proposal did not give the location a valid name.");
        if ((proposal.Outcome == "connection") != (proposal.ExistingPlaceId.Length != 0) ||
            (proposal.Outcome is "nothing" or "obstacle" or "connection") && proposal.Entities.Count != 0)
            throw new FirstContactException(502, "The proposed operation has incompatible fields.");
        if (proposal.Entities.Any(entity => entity is null || entity.Kind is not ("npc" or "creature" or "object" or "feature") ||
                !Fits(entity.Name, 80) || WorldKey(entity.Name).Length == 0 || !Fits(entity.Description, 260)) ||
            proposal.Entities.Select(entity => WorldKey(entity.Name)).Distinct().Count() != proposal.Entities.Count)
            throw new FirstContactException(502, "The proposed occupants need distinct names and safe entity kinds.");
        var names = proposal.Entities.Select(entity => (entity.Name, entity.Kind)).ToList();
        if (proposal.Outcome is "region" or "location" or "sublocation")
            names.Add((proposal.Name, proposal.Outcome == "region" ? "region" : "location"));
        if (names.Any(item => canon.Any(entry => entry.Kind == "entity" && WorldKey(entry.Predicate) == "type" &&
                WorldKey(entry.Subject) == WorldKey(item.Name) && WorldKey(entry.Value) != item.Kind)))
            throw new FirstContactException(502, "The proposal contradicts the established kind of a named entity.");
        var proposedPlace = proposal.Outcome is "region" or "location" or "sublocation" ? proposal.Name : currentName;
        if (proposedPlace is not null && proposal.Entities.Any(entity => canon.Any(entry =>
                entry.Kind == "relationship" && WorldKey(entry.Predicate) == "at" &&
                WorldKey(entry.Subject) == WorldKey(entity.Name) && WorldKey(entry.Value) != WorldKey(proposedPlace))))
            throw new FirstContactException(502, "The proposal relocates an entity whose position is established by canon.");
    }

    private async Task<TurnEffect> ApplyWorldProposalAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        WorldSnapshot current, WorldIntent intent, WorldProposal proposal, CancellationToken ct)
    {
        var draft = proposal.Draft;
        var origin = current.Current.Place;
        if (draft.Outcome is "region" or "location" or "sublocation" or "connection")
        {
            var access = intent.Kind == WorldIntentKind.Climb ? "climb" : draft.Access;
            UnchartedPlace place;
            if (draft.Outcome == "connection")
            {
                var allowed = current.Current.Owner.Length == 0
                    ? await LoopLandmarksAsync(c, tx, campaign, origin.Id, ct)
                    : [];
                if (!allowed.Any(item => item.Id == draft.ExistingPlaceId))
                    throw new FirstContactException(502, "That connection would break the known geography.");
                place = (await UnchartedPlaceAsync(c, tx, campaign, draft.ExistingPlaceId, actor, ct))!.Place;
            }
            else
            {
                var nested = origin.Kind != "region" && (draft.Outcome == "sublocation" || intent.Kind == WorldIntentKind.Climb);
                var parent = nested ? origin.Id : await ContainingRegionAsync(c, tx, campaign, origin.Id, ct);
                var (id, name) = await AllocatePlaceNameAsync(c, tx, campaign, actor, current, parent, draft.Name, intent.Target, ct);
                var kind = nested ? "sublocation" : draft.Outcome == "region" ? "region" : "location";
                place = new UnchartedPlace(id, parent, name, kind,
                    draft.Description, "generated", proposal.Context.Select(entry => entry.Citation).Distinct().ToArray());
                await InsertPlaceAsync(c, tx, campaign, place, current.Current.Owner, ct);
                await AddWorldEntitiesAsync(c, tx, campaign, place.Id, draft.Entities, ct);
            }

            var passage = intent.Target;
            string? control = null;
            if (access == "control")
            {
                var controlName = $"Release for {passage}";
                if (controlName.Length > 80)
                    throw Bad("Use a shorter name for this passage.");
                var release = new UnchartedEntityDraft("feature", controlName,
                    "Operating this release opens or closes the passage.");
                await AddWorldEntitiesAsync(c, tx, campaign, origin.Id, [release], ct);
                control = WorldId(origin.Id, WorldKey(controlName));
            }
            await AddWorldEdgeAsync(c, tx, campaign, origin.Id, place.Id, passage, access, control, ct);
            await AddWorldEdgeAsync(c, tx, campaign, place.Id, origin.Id, $"Return to {origin.Name} via {passage}", "open", null, ct);
            await BumpPlaceAsync(c, tx, campaign, origin.Id, ct);
            if (draft.Outcome == "connection")
                await BumpPlaceAsync(c, tx, campaign, place.Id, ct);
            var edge = new WorldEdge(WorldKey(passage), passage, place.Id, place.Name, access, control, control is not null, false);
            return await TraverseWorldEdgeAsync(c, tx, campaign, actor, current, edge, ct);
        }

        if (draft.Outcome == "encounter" && draft.Entities.Count > 0)
        {
            if (draft.Entities.Any(item => current.Scene.Entities.Any(entity => WorldKey(entity.Name) == WorldKey(item.Name))))
                throw new FirstContactException(502, "The encounter would duplicate an existing entity.");
            await AddWorldEntitiesAsync(c, tx, campaign, origin.Id, draft.Entities, ct);
            await BumpPlaceAsync(c, tx, campaign, origin.Id, ct);
        }
        await WriteAsync(c, tx, "INSERT INTO uc_probe(campaign,place,intent,outcome,message) VALUES ($1,$2,$3,$4,$5)",
            ct, campaign, origin.Id, intent.Probe, draft.Outcome, draft.Description);
        return new TurnEffect(draft.Outcome, draft.Description, $"An expedition investigated {origin.Name}.");
    }

    private static async Task<(string Id, string Name)> AllocatePlaceNameAsync(NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, string actor, WorldSnapshot origin, string parent, string proposedName, string route, CancellationToken ct)
    {
        var scope = parent + origin.Current.Owner;
        var historical = await SingleAsync(c, tx,
            "SELECT id FROM fc_location WHERE campaign=$1 AND lower(scene->>'name')=lower($2) LIMIT 1",
            r => r.GetString(0), ct, campaign, proposedName);
        if (historical is not null)
            throw new FirstContactException(502, "That name identifies an established First Contact location.");
        var id = WorldId(scope, WorldKey(proposedName));
        if (await UnchartedPlaceAsync(c, tx, campaign, id, actor, ct) is null)
            return (id, proposedName);

        // Two unrelated passages may both lead to a place called the old store. The route earns its own address.
        var shortRoute = string.Concat(route.EnumerateRunes().Take(48).Select(rune => rune.ToString())).Trim();
        var qualified = $"{proposedName} via {shortRoute}";
        id = WorldId(scope, WorldKey(qualified));
        if (await UnchartedPlaceAsync(c, tx, campaign, id, actor, ct) is null)
            return (id, qualified);
        var fallback = $"{qualified} ({WorldId(origin.Current.Place.Id, WorldKey(route))[..8]})";
        return (WorldId(scope, WorldKey(fallback)), fallback);
    }

    private static async Task AddWorldEntitiesAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string place,
        IReadOnlyList<UnchartedEntityDraft> drafts, CancellationToken ct)
    {
        if (drafts.Count == 0)
            return;
        var existing = await UnchartedEntitiesAsync(c, tx, campaign, place, ct);
        if (existing.Count + drafts.Count > 30 || drafts.Any(draft =>
                existing.Any(entity => WorldKey(entity.Name) == WorldKey(draft.Name))))
            throw new FirstContactException(502, "The proposal would duplicate an inhabitant or overfill the scene.");
        foreach (var draft in drafts)
        {
            var key = WorldKey(draft.Name);
            var entity = new UnchartedEntity(WorldId(place, key), draft.Kind, draft.Name, draft.Description, false);
            await WriteAsync(c, tx, """
                INSERT INTO uc_entity(campaign,id,place,name_key,shape) VALUES ($1,$2,$3,$4,$5::jsonb)
                """, ct, campaign, entity.Id, place, key, JsonSerializer.Serialize(entity, Json));
        }
    }

    private async Task<TurnEffect> TraverseWorldEdgeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        WorldSnapshot current, WorldEdge edge, CancellationToken ct)
    {
        if (edge.Blocked)
            return new TurnEffect("blocked", $"The passage is shut. Look for its release near {edge.Label}.", "A shut passage held.");
        var check = edge.Access == "climb" ? RollWorldCheck("climb") : null;
        if (check is { Success: false })
            return new TurnEffect("blocked", "You lose your purchase and stay where you are.", "A climb attempt fell short.", check);
        await ArriveUnchartedAsync(c, tx, campaign, actor, edge.TargetId, current.Current.Place.Id, ct);
        return new TurnEffect("arrived", $"You reach {edge.TargetName}.", $"An expedition made it to {edge.TargetName}.", check);
    }

    private async Task<TurnEffect> InteractWorldEntityAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        WorldSnapshot current, WorldIntent intent, UnchartedEntity entity, CancellationToken ct)
    {
        if (intent.Kind is WorldIntentKind.Activate or WorldIntentKind.Deactivate && entity.Kind == "feature")
        {
            var active = intent.Kind == WorldIntentKind.Activate;
            if (current.Legacy is not null && entity.Id == LegacyEntity(current.Legacy, true).Id)
                await WriteAsync(c, tx, "UPDATE fc_location SET active=$3,version=version+1 WHERE campaign=$1 AND id=$2",
                    ct, campaign, current.Current.Place.Id, active);
            else
            {
                await WriteAsync(c, tx, "UPDATE uc_entity SET active=$3 WHERE campaign=$1 AND id=$2",
                    ct, campaign, entity.Id, active);
                await BumpPlaceAsync(c, tx, campaign, current.Current.Place.Id, ct);
            }
            var state = active ? "active" : "inactive";
            return new TurnEffect("changed", $"{entity.Name} is now {state}.", $"{entity.Name} became {state}.");
        }
        if (intent.Kind is WorldIntentKind.Negotiate or WorldIntentKind.Follow && entity.Kind is "npc" or "creature")
        {
            var check = RollWorldCheck(intent.Kind == WorldIntentKind.Negotiate ? "negotiate" : "follow");
            var message = intent.Kind == WorldIntentKind.Negotiate
                ? (check.Success ? $"{entity.Name} agrees to hear you out." : $"{entity.Name} keeps a wary distance.")
                : (check.Success ? $"You watch {entity.Name} closely, but they stay here." : $"{entity.Name} notices you and stops.");
            return new TurnEffect("encounter", message, message, check);
        }
        return new TurnEffect("observed", $"{entity.Name}. {entity.Description}", $"Someone examined {entity.Name}.");
    }

    private UnchartedCheck RollWorldCheck(string skill)
    {
        var difficulty = rules.SkillChecks.DifficultyClasses.GetValueOrDefault("medium", 12);
        var roll = dice.RollSkillCheck(skill, 0);
        return new UnchartedCheck(skill, roll.Total, difficulty, roll.Total >= difficulty);
    }

    private static TurnEffect ObserveWorld(WorldSnapshot current, WorldIntent intent)
        => intent.Kind switch
        {
            WorldIntentKind.Look => new TurnEffect("observed", current.Scene.Place.Description, "An expedition surveyed the scene."),
            WorldIntentKind.Advantage => new TurnEffect("nothing", "You find no source for that benefit here.",
                "An expedition requested a benefit without a source."),
            _ => new TurnEffect("blocked", "You find no matching target or passage in the scene.", "An expedition found no matching target.")
        };
}
