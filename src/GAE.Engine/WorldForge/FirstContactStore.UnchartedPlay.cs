using System.Text.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private enum WorldIntentKind
    {
        Look, Inspect, Travel, Climb, Follow, Investigate, Search, Negotiate, Activate, Deactivate,
        Attack, Equip, Unequip, Use, Flee, Recover, Advantage, Free, Observe, Inquire, PresentClue,
        OpenBox, AcceptOffer, DeclineOffer, CheckIn, Improvise
    }
    private sealed record WorldIntent(WorldIntentKind Kind, string Target, string? Dialogue = null)
    {
        public string Key => TargetKey(Target);
        public string Probe => $"{Kind}:{Key}";
        public bool Expands => Kind is WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Follow
            or WorldIntentKind.Investigate or WorldIntentKind.Search or WorldIntentKind.Free
            or WorldIntentKind.Observe or WorldIntentKind.Inquire;
        public string[] AllowedOutcomes => Kind switch
        {
            WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Follow
                => ["region", "location", "sublocation", "connection", "obstacle", "nothing"],
            WorldIntentKind.Investigate when Target.Contains("behind ", StringComparison.OrdinalIgnoreCase)
                => ["location", "sublocation", "connection", "obstacle", "nothing"],
            WorldIntentKind.Investigate or WorldIntentKind.Free
                => ["region", "location", "sublocation", "connection", "encounter", "obstacle", "nothing"],
            WorldIntentKind.Negotiate when Dialogue is not null => ["encounter"],
            WorldIntentKind.Observe => ["observed"],
            _ => ["encounter", "obstacle", "nothing"]
        };
    }
    private sealed record WorldReceipt(UnchartedTurn Request, UnchartedResult Result);
    private sealed record TurnEffect(string Outcome, string Message, string Summary, UnchartedCheck? Check = null,
        IReadOnlyList<UnchartedRoll>? Rolls = null, string? NewAgendaNpc = null, string? RoomAction = null, bool FirstVisit = false,
        ShowReveal? Reveal = null);
    private sealed record WorldProposal(long Epoch, UnchartedProposal Draft, IReadOnlyList<ContactEntry> Context,
        UnchartedEncounterFocus? EncounterFocus = null, UnchartedKnownResident? ClueResident = null);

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
        ("negotiate with", WorldIntentKind.Negotiate), ("talk to", WorldIntentKind.Negotiate), ("ask", WorldIntentKind.Negotiate),
        ("attack", WorldIntentKind.Attack), ("strike", WorldIntentKind.Attack), ("equip", WorldIntentKind.Equip),
        ("unequip", WorldIntentKind.Unequip), ("drink", WorldIntentKind.Use), ("use", WorldIntentKind.Use),
        ("flee", WorldIntentKind.Flee), ("recover", WorldIntentKind.Recover),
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
        await RequireUnchartedRunningAsync(c, null, campaign, actor, ct);
        var setup = await ReadShowSetupAsync(c, null, campaign, ct);
        using var playProfile = uncharted.UsePlayProfile(setup?.Systems.PlayProfile);
        var localExploration = uncharted.LocalExplorationEnabled;
        var roomLeadsEnabled = uncharted.RoomLeadsEnabled;
        var scene = await UnchartedSnapshotAsync(c, null, campaign, actor, ct);
        var roomAnchor = roomLeadsEnabled ? ArrivalLead(scene) : null;
        var showCommand = ParseShowCommand(turn.Text, setup);
        var intent = showCommand ?? ParseWorldIntent(turn.Text, localExploration || roomAnchor is not null, uncharted.ClueFollowUpsEnabled, roomLeadsEnabled);
        var roomLead = RoomLeadFor(scene, intent, roomAnchor);
        if (showCommand is null && roomAnchor is not null && roomLead is null && !localExploration)
            intent = ParseWorldIntent(turn.Text, false, uncharted.ClueFollowUpsEnabled, roomLeadsEnabled);
        var edge = MatchEdge(scene, intent);
        RequireObserved(turn, scene, edge is not null || intent.Kind == WorldIntentKind.Look);

        WorldProposal? proposed = null;
        GroundedReply? groundedReply = null;
        (UnchartedCheck Check, UnchartedRoll[] Rolls)? conversationRoll = null;
        var observation = intent.Kind == WorldIntentKind.Observe;
        var wasProbed = intent.Expands && edge is null && !observation
            ? await ReadProbeAsync(c, null, campaign, scene.Current.Place.Id, intent.Probe, ct)
            : null;
        var opening = uncharted.GroundedDialogueEnabled && intent.Kind == WorldIntentKind.Negotiate && intent.Dialogue is null;
        var speaker = intent.Kind == WorldIntentKind.Negotiate && (intent.Dialogue is not null || opening) && MatchEntity(scene, intent) is { Kind: "npc" } npc ? npc : null;
        var dialogue = speaker is not null && RequestedSidePassage(scene, intent, speaker) is null;
        var mayExpand = intent.Expands && intent.Key.Length != 0 && intent.Key != "back" && edge is null && wasProbed is null &&
            MatchEntity(scene, intent) is null;
        var canPlan = (mayExpand || dialogue) && await ActiveEncounterAsync(c, null, campaign, actor, ct) is null;
        if (canPlan && dialogue && uncharted.GroundedDialogueEnabled &&
            await ReadRpgCharacterAsync(db, c, null, campaign, actor, ct, track: false) is { } explorer)
            conversationRoll = RollWorldCheck("negotiate", explorer);
        if (canPlan && conversationRoll?.Check.Success != false)
        {
            var state = await UnchartedCampaignAsync(c, campaign, ct);
            var canon = opening ? [] : (await EvidenceAsync(c, campaign, dialogue ? actor : "", false, speaker?.Id, ct,
                new EvidenceQuery($"{scene.Scene.Place.Name} {intent.Target} {intent.Dialogue}", 40, IncludeConstraints: true))).ToArray();
            var context = SelectWorldContext(canon, scene, intent);
            var profile = await PersonalityAsync(c, campaign, ct);
            var modelScene = uncharted.AgendasEnabled ? await AttachAgendasAsync(c, campaign, scene.Scene, ct) : scene.Scene;
            if (dialogue && speaker is not null && uncharted.GroundedDialogueEnabled)
            {
                var fulfilledFixture = uncharted.AgendasEnabled
                    ? await ReadFulfilledFixtureAsync(c, campaign, speaker.Id, actor, ct) : null;
                var topic = intent.Dialogue ?? "Opening conversation. What needs attention here?";
                groundedReply = await PlanGroundedReplyAsync(db, state.Epoch, state.Voice, profile, modelScene,
                    speaker, topic, context, fulfilledFixture, opening, ct);
            }
            else
            {
                var landmarks = scene.Current.Owner.Length == 0
                    ? await LoopLandmarksAsync(c, null, campaign, scene.Current.Place.Id, actor, ct)
                    : [];
                var facts = (await GmFactsAsync(c, null, campaign, ct)).Where(fact => !canon.Any(entry =>
                    WorldKey(entry.Subject) == WorldKey(fact.Subject) && WorldKey(entry.Predicate) == WorldKey(fact.Predicate) &&
                    WorldKey(entry.Value) != WorldKey(fact.Value))).ToArray();
                var focus = await ChooseEncounterFocusAsync(c, campaign, actor, scene.Current.Owner, intent, ct);
                ContactEntry[] anchors = uncharted.ArrivalAnchorsEnabled && focus?.PreferResolution == true
                    ? await SelectArrivalAnchorsAsync(c, campaign, actor, state, scene, context, ct) : [];
                var arrivalClue = uncharted.ClueFollowUpsEnabled && focus?.OffersArrivalClue == true;
                var knownResidents = arrivalClue
                    ? await ReachableClueResidentsAsync(c, campaign, actor, scene.Current, ct, forArrival: true)
                    : uncharted.ClueFollowUpsEnabled && intent.Kind == WorldIntentKind.Search
                        ? await KnownClueResidentsAsync(c, campaign, actor, scene.Current, ct) : null;
                var input = new UnchartedInput(intent.Kind.ToString().ToLowerInvariant(), intent.Target, state.Voice, profile,
                    modelScene, landmarks, context.Select(entry => new ContactChoice(entry.Id,
                        $"{entry.Subject} {entry.Predicate} {entry.Value}")).ToArray(), facts,
                    await UnchartedTimelineAsync(c, campaign, ct), intent.AllowedOutcomes,
                    await EstablishedPlaceNamesAsync(c, campaign, scene.Current.Owner, actor, ct),
                    await ReadNarrativeMemoryAsync(c, campaign, actor, scene, dialogue, ct), dialogue ? intent.Dialogue : null, focus,
                    knownResidents is { Count: > 0 } ? knownResidents : null, roomLead,
                    anchors.Length == 0 ? null : anchors.Select(anchor =>
                        new ContactChoice(anchor.Id, $"{anchor.Subject} {anchor.Predicate} {anchor.Value}")).ToArray());
                // The actor's private name stays on the host. A proposed resident must be someone else.
                var actorOrigin = (await ReadOriginAsync(c, null, campaign, actor, null, ct))?.Origin;
                var actorName = actorOrigin is { Accepted: true } ? actorOrigin.Draft.Name : actor;
                await db.Database.CloseConnectionAsync();
                var draft = await uncharted.ProposeAsync(input, ct);
                if (draft is { Outcome: "region" or "location" or "sublocation" or "encounter" } &&
                    OccupantIssue(draft.Entities, actorName) is { } correction)
                    draft = await uncharted.ProposeAsync(input with { Correction = correction, PreviousProposal = draft }, ct);
                ValidateWorldProposal(draft, intent, canon, scene.Current.Place.Name, actorName);
                if (!string.IsNullOrEmpty(draft.ArrivalAnchorId))
                {
                    var anchor = anchors.FirstOrDefault(entry => entry.Id == draft.ArrivalAnchorId);
                    if (anchor is null || draft.Outcome is not ("region" or "location" or "sublocation"))
                        throw new FirstContactException(502, "The proposal refers to an unavailable arrival anchor.");
                    if (!context.Any(entry => entry.Id == anchor.Id))
                        context = [.. context, anchor];
                }
                var clueResident = draft.Clue is { } clue ? ValidateClue(draft, clue, knownResidents, arrivalClue) : null;
                var offersGate = focus is { PreferResolution: true } ? focus.OffersControlledPassage : uncharted.ConsequentialPassagesEnabled;
                if (draft.SidePassage is { } sidePassage)
                {
                    if (!offersGate)
                        throw new FirstContactException(502, "The proposal adds an unavailable side passage.");
                    if (sidePassage.Discovery is not null &&
                        (focus?.OffersControlledPassage != true || !uncharted.SidePassageDiscoveriesEnabled))
                        throw new FirstContactException(502, "The proposal adds an unavailable side passage discovery.");
                    if (focus is { OffersControlledPassage: true } && !draft.Entities.Any(entity =>
                        entity.Kind == focus.EntityKind && WorldKey(entity.Name) == WorldKey(sidePassage.Gatekeeper)))
                        throw new FirstContactException(502, "The side passage controller does not fit the encounter focus.");
                }
                if (focus is { PreferResolution: true } && draft.Access != "open")
                    throw new FirstContactException(502, "The approach must remain separate from the optional encounter.");
                var localAction = observation || (localExploration || roomLead is not null) &&
                    intent.Kind is WorldIntentKind.Inquire or WorldIntentKind.Search;
                if (localAction &&
                    (draft.Access != "open" || draft.Entities.Count > (observation ? 0 : 1)))
                    throw new FirstContactException(502, "The result exceeds the scope of this local action.");
                if (dialogue && draft.Entities.Count != 0)
                    throw new FirstContactException(502, "A conversation cannot introduce additional entities.");
                await db.Database.OpenConnectionAsync(ct);
                var proposedNames = draft.Entities.Select(entity => entity.Name).Append(draft.Name)
                    .Append(draft.SidePassage?.Destination).Append(draft.SidePassage?.Discovery?.Name)
                    .OfType<string>()
                    .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (proposedNames.Length > 0)
                {
                    var namedEvidence = await EvidenceAsync(c, campaign, dialogue ? actor : "", false, speaker?.Id, ct,
                        new EvidenceQuery(Names: proposedNames));
                    ValidateWorldProposal(draft, intent, namedEvidence.ToArray(), scene.Current.Place.Name);
                }
                proposed = new WorldProposal(state.Epoch, draft, context, focus, clueResident);
            }
        }

        await using var tx = await c.BeginTransactionAsync(ct);
        var currentCanon = await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        prior = await UnchartedReceiptAsync(c, tx, campaign, actor, turn.ActionId, ct);
        if (prior is not null)
            return Replay(prior, turn);
        await RequireUnchartedRunningAsync(c, tx, campaign, actor, ct);
        if ((await ReadShowSetupAsync(c, tx, campaign, ct))?.Revision != setup?.Revision)
            throw Conflict("Campaign settings changed during this turn. Try again in the current phase.");
        var current = await UnchartedSnapshotAsync(c, tx, campaign, actor, ct);
        edge = MatchEdge(current, intent);
        var probe = observation ? null : await ReadProbeAsync(c, tx, campaign, current.Current.Place.Id, intent.Probe, ct);
        RequireObserved(turn, current, edge is not null || probe is not null || intent.Kind == WorldIntentKind.Look);
        var campaignState = await SingleAsync(c, tx, "SELECT name FROM fc_campaign WHERE id=$1",
            reader => reader.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
        await BootstrapUnchartedAsync(c, tx, campaign, campaignState, actor, current, ct);
        await db.Database.UseTransactionAsync(tx, ct);
        var origin = (await ReadOriginAsync(c, tx, campaign, actor, null, ct))?.Origin;
        var member = await EnsureRpgCharacterAsync(db, c, tx, campaign, actor, current.Scene.Place.Id,
            origin?.Accepted == true ? origin.Draft : null, ct);

        TurnEffect effect;
        JournalDisclosure? disclosure = null;
        var rpgEffect = setup is not null && SafeShowPlace(setup,current.Current.Place.Id) && intent.Kind == WorldIntentKind.Attack
            ? RpgBlocked("This is a designated safe area. Combat is closed here.")
            : await ResolveRpgActionAsync(c, tx, campaign, actor, current, intent, member, turn.ActionId, ct);
        if (rpgEffect is null && setup is not null && showCommand is not null)
            rpgEffect = await ShowActionAsync(c,tx,campaign,actor,setup,current,intent,member,turn.ActionId,ct);
        var appliedProposal = false;
        if (rpgEffect is not null)
            effect = rpgEffect;
        else if (intent.Kind == WorldIntentKind.PresentClue)
            effect = await PresentClueAsync(c, tx, campaign, actor, current, intent.Key, ct);
        else if (edge is not null)
            effect = await TraverseWorldEdgeAsync(c, tx, campaign, actor, current, edge, member, ct);
        else if (probe is not null)
            effect = probe;
        else if (MatchEntity(current, intent) is { } entity)
        {
            if (conversationRoll is { } planned && (speaker?.Id != entity.Id ||
                CheckTerms("negotiate", member) != (planned.Rolls[0].Modifier, planned.Check.Difficulty)))
                throw Conflict("Your conversation changed. Try speaking to the resident again.");
            effect = await InteractWorldEntityAsync(c, tx, campaign, current, intent, entity, member, conversationRoll, ct);
            if (uncharted.ClueFollowUpsEnabled && intent.Kind == WorldIntentKind.Inspect && entity.Kind == "object" &&
                await DiscoverClueAsync(c, tx, campaign, actor, current.Current, entity.Id, ct) is { } hint)
                effect = effect with { Message = $"{effect.Message} {hint}" };
            if (groundedReply is not null && effect.Check?.Success == true)
            {
                if (groundedReply.Epoch != currentCanon.Epoch || groundedReply.Speaker != entity.Id)
                    throw Conflict("The setting changed during your conversation. Try again.");
                disclosure = groundedReply.Detail?.Claim is { } claim
                    ? new JournalDisclosure(currentCanon.Epoch, entity.Id, claim.Citation.SourceId, claim.Id, claim.Value)
                    : new JournalDisclosure(null);
                effect = effect with { Message = groundedReply.Message, Summary = $"An explorer spoke with {entity.Name}.",
                    RoomAction = groundedReply.Detail?.Action };
            }
            else if (dialogue && proposed is not null && effect.Check?.Success == true)
            {
                if (proposed.Epoch != currentCanon.Epoch)
                    throw Conflict("The reviewed setting changed during your conversation. Try again.");
                effect = effect with { Message = proposed.Draft.Description, Summary = $"An explorer spoke with {entity.Name}." };
                disclosure = new JournalDisclosure(currentCanon.Epoch);
                appliedProposal = true;
            }
            else if (dialogue && uncharted.GroundedDialogueEnabled && effect.Check?.Success == false)
            {
                var lead = current.Scene.Entities.FirstOrDefault(item => item.Kind is "feature" or "object") ?? entity;
                var next = lead.Id == entity.Id ? $"You can still take a closer look at {entity.Name}."
                    : $"You can still examine {lead.Name}.";
                effect = effect with { Message = $"{entity.Name} keeps their counsel. {next}", RoomAction = $"inspect {lead.Name}" };
            }
        }
        else if (proposed is not null)
        {
            if (proposed.Epoch != currentCanon.Epoch)
                throw Conflict("The reviewed setting changed while you explored. Try the action again.");
            effect = await ApplyWorldProposalAsync(c, tx, campaign, actor, current, intent, proposed, member, ct);
            if (roomLead is not null && proposed.Draft.LeadEntityId == roomLead.EntityId &&
                RoomLeadFor(current, intent, ArrivalLead(current)) is { } currentLead && currentLead.EntityId == roomLead.EntityId)
                effect = effect with { Message = $"{effect.Message} Try “{currentLead.Command}”.", RoomAction = currentLead.Command };
            appliedProposal = true;
        }
        else
            effect = ObserveWorld(current, intent);

        effect = await AdvanceAgendasAsync(c, tx, campaign, actor, current, intent, effect, ct);
        var after = await UnchartedSnapshotAsync(c, tx, campaign, actor, ct);
        if (effect.FirstVisit && after.Current.Place.Provenance != "campaign")
            effect = effect with { Message = $"{effect.Message} {after.Current.Place.Description}" };
        var achievement = setup is null ? await AwardForTurnAsync(c, tx, campaign, actor, member, current, after, effect,
            appliedProposal ? proposed?.Draft.Note?.Concept : null, ct) : null;
        if (achievement is not null)
            effect = effect with { Message = $"{effect.Message} Achievement: {achievement}." };
        var result = new UnchartedResult(effect.Outcome, effect.Message, after.Current.Place.Id, after.Scene.Version,
            effect.Check, effect.Rolls, effect.RoomAction, effect.Reveal);
        await WriteAsync(c, tx, """
            INSERT INTO uc_event(campaign,actor,id,place,request,result,summary)
            VALUES ($1,$2,$3,$4,$5::jsonb,$6::jsonb || jsonb_strip_nulls(jsonb_build_object('journalDisclosure',$8::jsonb)),$7)
            """, ct, campaign, actor, turn.ActionId, current.Current.Place.Id, JsonSerializer.Serialize(turn, Json),
            JsonSerializer.Serialize(result, Json), effect.Summary, JsonSerializer.Serialize(disclosure, Json));
        if (setup is null)
            await QueueDiscordAnnouncementAsync(c, tx, campaign, actor, turn, current, after, effect, ct);
        else
        {
            var notices = await ProjectShowEventAsync(c, tx, campaign, actor, setup, member, turn, current, after, intent, effect, appliedProposal, ct);
            if (notices.Length > 0)
            {
                result = result with { Message = result.Message + "\n" + string.Join("\n", notices) };
                await WriteAsync(c,tx,"UPDATE uc_event SET result=result || $4::jsonb WHERE campaign=$1 AND actor=$2 AND id=$3",
                    ct,campaign,actor,turn.ActionId,ShowJson(result));
            }
        }
        await SaveRpgCharacterAsync(db, member, after.Current.Place.Id, ct);
        await RememberOutcomeAsync(c, tx, campaign, actor, turn, intent, appliedProposal ? proposed : null, current, after, effect, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private static WorldIntent ParseWorldIntent(string raw, bool localExploration, bool clueFollowUps, bool observeLocally = false)
    {
        var text = raw.Trim().TrimEnd('.', '!', '?').TrimEnd();
        if (text.Equals("back", StringComparison.OrdinalIgnoreCase) || text.Equals("go back", StringComparison.OrdinalIgnoreCase))
            return new WorldIntent(WorldIntentKind.Travel, "back");
        if (clueFollowUps && text.StartsWith("show ", StringComparison.OrdinalIgnoreCase))
            return new WorldIntent(WorldIntentKind.PresentClue, text[5..]);
        foreach (var (prefix, kind) in WorldVerbs)
        {
            if (text.Equals(prefix, StringComparison.OrdinalIgnoreCase))
                return new WorldIntent(kind, "");
            if (text.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase))
            {
                var target = text[(prefix.Length + 1)..].Trim();
                if (kind == WorldIntentKind.Negotiate && target.IndexOf(" about ", StringComparison.OrdinalIgnoreCase) is int topic && topic > 0)
                    return new WorldIntent(kind, target[..topic], target[(topic + 7)..]);
                if (kind == WorldIntentKind.Negotiate && target.IndexOf(" instead of ", StringComparison.OrdinalIgnoreCase) is int stop && stop >= 0)
                    target = target[..stop];
                if (localExploration && kind == WorldIntentKind.Investigate &&
                    target.Split(' ', 2)[0].ToLowerInvariant() is "how" or "what" or "why" or "when" or "who" or "whether" or "which")
                    return new WorldIntent(WorldIntentKind.Inquire, target);
                return new WorldIntent(kind, target);
            }
        }
        if ((localExploration || observeLocally) && text.Split(' ', 2)[0].ToLowerInvariant() is "listen" or "read")
            return new WorldIntent(WorldIntentKind.Observe, text);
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
        if (intent.Kind is WorldIntentKind.Look or WorldIntentKind.Travel or WorldIntentKind.Climb or WorldIntentKind.Free or WorldIntentKind.Observe)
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
        var terms = WorldForgeIndex.Tokenize($"{location.Current.Place.Name} {intent.Target} {intent.Dialogue}");
        return canon.Select(entry => (Entry: entry, Score: terms.Count(WorldForgeIndex.Tokenize(
                $"{entry.Subject} {entry.Predicate} {entry.Value}").Contains)))
            .OrderByDescending(item => item.Entry.Kind == "constraint").ThenByDescending(item => item.Score)
            .ThenBy(item => item.Entry.Id, StringComparer.Ordinal).Take(14).Select(item => item.Entry).ToArray();
    }

    private static void ValidateWorldProposal(UnchartedProposal proposal, WorldIntent intent, ContactEntry[] canon,
        string? currentName = null, string? actorName = null)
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
        if (OccupantIssue(proposal.Entities, actorName) is { } issue)
            throw new FirstContactException(502, issue);
        var names = proposal.Entities.Select(entity => (entity.Name, entity.Kind)).ToList();
        if (proposal.Outcome is "region" or "location" or "sublocation")
            names.Add((proposal.Name, proposal.Outcome == "region" ? "region" : "location"));
        if (proposal.SidePassage is { } passage)
        {
            ValidateSidePassage(proposal, passage);
            names.Add((passage.Destination, "location"));
            if (passage.Discovery is { } discovery)
            {
                names.Add((discovery.Name, discovery.Kind));
                if (RelocatesCanonicalEntity(canon, discovery.Name, passage.Destination))
                    throw new FirstContactException(502, "The side passage relocates an entity whose position is established by canon.");
            }
        }
        if (names.Any(item => canon.Any(entry => entry.Kind == "entity" && WorldKey(entry.Predicate) == "type" &&
                WorldKey(entry.Subject) == WorldKey(item.Name) && WorldKey(entry.Value) != item.Kind)))
            throw new FirstContactException(502, "The proposal contradicts the established kind of a named entity.");
        var proposedPlace = proposal.Outcome is "region" or "location" or "sublocation" ? proposal.Name : currentName;
        if (proposedPlace is not null && proposal.Entities.Any(entity => RelocatesCanonicalEntity(canon, entity.Name, proposedPlace)))
            throw new FirstContactException(502, "The proposal relocates an entity whose position is established by canon.");
    }

    private static string? OccupantIssue(IReadOnlyList<UnchartedEntityDraft>? entities, string? actorName = null)
    {
        if (entities is null || entities.Count > 3) return "Include an entities array containing at most three occupants.";
        foreach (var entity in entities)
        {
            if (EntityIssue(entity) is { } issue) return issue;
            if (actorName is not null && entity.Kind == "npc" && WorldKey(entity.Name) == WorldKey(actorName))
                return $"Rename the resident currently proposed as {entity.Name} and update references to them.";
        }
        return entities.Select(entity => WorldKey(entity.Name)).Distinct().Count() == entities.Count
            ? null : "Give each occupant a distinct name. Update any gatekeeper or clue reference to match.";
    }

    private static string? EntityIssue(UnchartedEntityDraft? entity)
    {
        if (entity is null || entity.Kind is not ("npc" or "creature" or "object" or "feature"))
            return "Give each occupant an allowed kind: npc, creature, object, or feature.";
        if (!Fits(entity.Name, 80) || WorldKey(entity.Name).Length == 0)
            return "Give each occupant a recognizable name within 80 characters.";
        return Fits(entity.Description, 260) ? null
            : "Give each occupant a nonblank description of at most 260 characters, including any quoted speech.";
    }

    private static bool RelocatesCanonicalEntity(IEnumerable<ContactEntry> canon, string name, string place)
        => canon.Any(entry => entry.Kind == "relationship" && WorldKey(entry.Predicate) == "at" &&
            WorldKey(entry.Subject) == WorldKey(name) && WorldKey(entry.Value) != WorldKey(place));

    private async Task<TurnEffect> ApplyWorldProposalAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        WorldSnapshot current, WorldIntent intent, WorldProposal proposal, RpgCharacter member, CancellationToken ct)
    {
        var draft = proposal.Draft;
        var origin = current.Current.Place;
        if (draft.Outcome == "observed")
            return new TurnEffect("observed", draft.Description, $"An expedition observed {origin.Name}.");
        if (draft.Outcome is "region" or "location" or "sublocation" or "connection")
        {
            var access = intent.Kind == WorldIntentKind.Climb ? "climb" : draft.Access;
            var passage = intent.Target;
            var returnLabel = $"Return to {origin.Name} via {passage}";
            UnchartedPlace place;
            if (draft.Outcome == "connection")
            {
                var allowed = current.Current.Owner.Length == 0
                    ? await LoopLandmarksAsync(c, tx, campaign, origin.Id, actor, ct)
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
                var focus = DeliveredEncounterFocus(proposal.EncounterFocus, draft, access);
                var initialEntity = uncharted.RoomLeadsEnabled && focus is not null && proposal.EncounterFocus?.EntityKind is not null
                    ? draft.Entities[0] : null;
                place = new UnchartedPlace(id, parent, name, kind,
                    draft.Description, "generated", proposal.Context.Select(entry => entry.Citation).Distinct().ToArray(),
                    focus, ArrivalLeadEntityId: initialEntity is null ? null : WorldId(id, WorldKey(initialEntity.Name)),
                    ArrivalAnchorId: string.IsNullOrEmpty(draft.ArrivalAnchorId) ? null : draft.ArrivalAnchorId);
                await InsertPlaceAsync(c, tx, campaign, place, current.Current.Owner, ct);
                await AddWorldEntitiesAsync(c, tx, campaign, place.Id, draft.Entities, ct);
                await InsertAgendaAsync(c, tx, campaign, place.Id, draft.Entities, draft.Agenda, ct);
                if (draft.SidePassage is { } sidePassage)
                    await AddSidePassageAsync(c, tx, campaign, actor, current, place, returnLabel, sidePassage, ct);
            }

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
            await AddWorldEdgeAsync(c, tx, campaign, place.Id, origin.Id, returnLabel, "open", null, ct);
            await BumpPlaceAsync(c, tx, campaign, origin.Id, ct);
            if (draft.Outcome == "connection")
                await BumpPlaceAsync(c, tx, campaign, place.Id, ct);
            var edge = new WorldEdge(WorldKey(passage), passage, place.Id, place.Name, access, control, control is not null, false);
            var moved = await TraverseWorldEdgeAsync(c, tx, campaign, actor, current, edge, member, ct);
            if (moved.Outcome == "arrived" && draft.Clue is { } placed && proposal.ClueResident is { } knownResident)
                await RecordClueAsync(c, tx, campaign, actor, new PlaceRecord(place, current.Current.Owner, 1), placed,
                    knownResident, ct, forArrival: true);
            return moved;
        }

        string? newAgendaNpc = null;
        var description = draft.Description;
        if (draft.Outcome == "encounter" && draft.Entities.Count > 0)
        {
            var known = current.Scene.Entities.ToDictionary(entity => WorldKey(entity.Name), entity => entity.Kind);
            if (draft.Entities.Any(item => known.TryGetValue(WorldKey(item.Name), out var kind) && kind != item.Kind))
                throw new FirstContactException(502, "The encounter changes what an established entity is.");
            var arrivals = draft.Entities.Where(item => !known.ContainsKey(WorldKey(item.Name))).ToArray();
            if (draft.Clue is { } clue && !arrivals.Any(item => WorldKey(item.Name) == WorldKey(clue.Artifact)))
                throw new FirstContactException(502, "A new clue cannot replace an existing object.");
            if (arrivals.Length > 0)
            {
                await AddWorldEntitiesAsync(c, tx, campaign, origin.Id, arrivals, ct);
                newAgendaNpc = await InsertAgendaAsync(c, tx, campaign, origin.Id, arrivals, draft.Agenda, ct);
                if (draft.Clue is { } found && proposal.ClueResident is { } resident &&
                    await RecordClueAsync(c, tx, campaign, actor, current.Current, found, resident, ct) is { } hint)
                    description = $"{description} {hint}";
                await BumpPlaceAsync(c, tx, campaign, origin.Id, ct);
            }
        }
        await WriteAsync(c, tx, "INSERT INTO uc_probe(campaign,place,intent,outcome,message) VALUES ($1,$2,$3,$4,$5)",
            ct, campaign, origin.Id, intent.Probe, draft.Outcome, draft.Description);
        return new TurnEffect(draft.Outcome, description, $"An expedition investigated {origin.Name}.",
            NewAgendaNpc: newAgendaNpc);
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
        WorldSnapshot current, WorldEdge edge, RpgCharacter member, CancellationToken ct)
    {
        if (edge.Blocked)
        {
            var reason = edge.GateKind switch
            {
                "npc" => $"{edge.Gatekeeper} keeps {edge.Label} closed. Negotiate with {edge.Gatekeeper} about opening {edge.Label}.",
                "creature" => $"{edge.Gatekeeper} blocks {edge.Label}. You can withdraw by the way you came.",
                "feature" => $"{edge.Label} is shut. Activate {edge.Gatekeeper} to open it.",
                _ => $"The passage is shut. Look for its release near {edge.Label}."
            };
            return new TurnEffect("blocked", reason, "A shut passage held.");
        }
        var (check, rolls) = edge.Access == "climb" ? RollWorldCheck("climb", member) : (null, null);
        if (check is { Success: false })
            return new TurnEffect("blocked", "You lose your purchase and stay where you are.", "A climb attempt fell short.", check, rolls);
        var firstVisit = await ArriveUnchartedAsync(c, tx, campaign, actor, edge.TargetId, current.Current.Place.Id, ct);
        var summary = current.Current.Owner.Length == 0 ? "An expedition took a passage." : "An explorer continued their introduction.";
        return new TurnEffect("arrived", $"You reach {edge.TargetName}.", summary, check, rolls, FirstVisit: firstVisit);
    }

    private async Task<TurnEffect> InteractWorldEntityAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        WorldSnapshot current, WorldIntent intent, UnchartedEntity entity, RpgCharacter member,
        (UnchartedCheck Check, UnchartedRoll[] Rolls)? conversationRoll, CancellationToken ct)
    {
        if (RequestedSidePassage(current, intent, entity) is { } passage)
            return await NegotiateSidePassageAsync(c, tx, campaign, current, passage, entity, member, ct);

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
            var (check, rolls) = conversationRoll ?? RollWorldCheck(intent.Kind == WorldIntentKind.Negotiate ? "negotiate" : "follow", member);
            var message = intent.Kind == WorldIntentKind.Negotiate
                ? (check.Success ? $"{entity.Name} agrees to hear you out." : $"{entity.Name} keeps a wary distance.")
                : (check.Success ? $"You watch {entity.Name} closely, but they stay here." : $"{entity.Name} notices you and stops.");
            return new TurnEffect("encounter", message, message, check, rolls);
        }
        return new TurnEffect("observed", $"{entity.Name}. {entity.Description}", $"Someone examined {entity.Name}.");
    }

    private (UnchartedCheck Check, UnchartedRoll[] Rolls) RollWorldCheck(string skill, RpgCharacter member)
    {
        var (modifier, difficulty) = CheckTerms(skill, member);
        var roll = dice.RollSkillCheck(skill, modifier);
        var success = roll.Total >= difficulty;
        return (new UnchartedCheck(skill, roll.Total, difficulty, success), [RecordRoll(roll, difficulty, success)]);
    }

    private static (int Modifier, int Difficulty) CheckTerms(string skill, RpgCharacter member)
    {
        var ruleset = member.Rules.Rules;
        var config = ruleset.SkillChecks;
        var rulesSkill = skill switch { "climb" => "athletics", "follow" => "perception", _ => "persuasion" };
        var defaultStat = skill switch { "climb" => "str", "follow" => "wis", _ => "cha" };
        var stat = config.StatMapping.GetValueOrDefault(skill) ?? config.SocialSkills.GetValueOrDefault(skill)?.Stat
            ?? config.StatMapping.GetValueOrDefault(rulesSkill) ?? config.SocialSkills.GetValueOrDefault(rulesSkill)?.Stat ?? defaultStat;
        var proficiency = member.Proficiencies.Any(value => value.Equals(skill, StringComparison.OrdinalIgnoreCase) ||
            value.Equals(rulesSkill, StringComparison.OrdinalIgnoreCase))
            ? ruleset.Combat.ProficiencyBaseBonus : 0;
        var modifier = member.Player.GetModifier(stat, ruleset.EffectiveBaseline) + proficiency;
        var difficulty = config.DifficultyClasses.GetValueOrDefault("medium", 12);
        return (modifier, difficulty);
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
