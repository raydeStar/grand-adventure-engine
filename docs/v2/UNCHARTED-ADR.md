# Uncharted Territory architecture decisions

## Geography and evidence

The graph extends the First Contact campaign and membership tables. Additive PostgreSQL tables store parent-child geography, paired named routes, occupants, shared feature state, player positions, individual discoveries and event receipts. Campaign IDs scope every lookup. Parentage describes geography and routes describe access. Passage destinations stay hidden in player views until visited. A bounded loop may link an eligible two-hop public landmark. First Contact scenes can enter the graph through an anchor with their existing IDs and fixture state. A newly proposed place with an ordinary repeated name gets a route-qualified name and its own identity. An explicit loop uses the existing landmark ID.

Imported, reviewed source claims keep their citations. The GM can record separate setting facts. The host rejects GM claims that conflict with reviewed source facts and omits contrary GM facts from proposals after canon changes. Generated scenes record their own provenance and authorized source context. That context documents what the model could see. It gives no authority to promote a scene into canon. Shared proposals see published public canon and a bounded window of committed public activity. Knowledge searches enforce the player's World Forge grants.

## Operations and concurrency

Dashboard actions resolve existing passages and entities before asking the model for a proposal. The host supplies and validates each action's allowed outcomes, scopes landmark IDs, assigns entity identities, checks collisions, and resolves access and dice rolls. Unknown input can lead to a location, a local encounter, an obstacle, or an empty search. Direct requests to assign benefits receive an engine outcome without changing character state. The model can provide tool arguments or schema output. Both cross the same host validation boundary.

Close database connections before inference. The commit locks the campaign row, checks current position, version and canon epoch, and inserts the accepted graph and event receipt in one transaction. A competing discovery of the same route reuses the winning passage. Shared feature changes require the observed scene version. An action retry with the same ID and payload returns its recorded result even after the player moves. A successful climb or negotiation uses the engine probability service and the configured medium check difficulty.

## Origins and profiles

Campaign settings are stored separately from source evidence. They govern the situations a model proposes. An origin uses public campaign evidence, the profile and timeline, available engine rules, and an optional draft revision. The starting allowance permits up to two different configured starting possessions and one configured skill. The dashboard shows declined benefits. The slice persists starting belongings and background proficiencies as origin records. Shared inventory, equipment effects and proficiency modifiers await rules integration.

Drafting is actor-private and leaves the graph untouched. Accepting one reviewed revision creates the private starting scene and its initial entities exactly once. Each private introduction has a one-way route to the common expedition region. The public model context and route views cannot see another player's private history.

## Discord and mechanical integration

1. Bind the linked Discord identity to its authenticated dashboard account and explicitly resolve the chosen campaign membership. Use a private DM or access-checked player thread for origin previews and private play. Project allowed public encounter events into a campaign channel.
2. Route commands through `IUnchartedGameMaster`. Derive an action ID from the Discord message or interaction ID and campaign scope. Pass the observed scene ID and version. On conflict, refresh the scene and ask the player to confirm a material change rather than silently retrying it.
3. Bind each campaign to a specific existing world ruleset revision. Adapt an accepted origin into a standard character with the existing character-creation and item-template validators. Keep character inventory, proficiencies, resources and entity references in typed state. Give the new route explicit receipts for their changes.
4. Extract a mechanical resolver that produces a validated change set from a snapshot. Commit that set and the graph event in one PostgreSQL transaction. Existing `GameEngine` turns can keep their current persistence entry point while the new resolver is adopted. Cover items, equipment, checks, combat, stale retries and cross-campaign denial with the real database.
5. Verify the same two-player journey in Discord and the dashboard, including private introduction, handoff to the shared map, competing mutations, and recovery after restart. Keep the Uncharted flag separate until parity is measured.

## Starting rules and creative experiments

GMs can review available world rules in the Uncharted dashboard and pin a revision before the first character starts. The same campaign transaction used for that pin prevents changes after startup. Character sheets and accepted origins use the pinned configuration. Imported candidate rules remain in the archive for editorial review.

The agenda experiment accepts a goal only when it names a newly added local NPC and operable fixture. The engine stores their stable identities in the same transaction as the scene. It counts consequential local turns and resolves the goal after a real activation. The committing turn carries the newly created agenda's resident ID, so its opening turn survives a database clock adjustment. Both the dashboard and Discord show the scene's own agenda data. Private introductions keep these records inside the existing place access boundary.

Agenda planning can use its own model name and endpoint through `FirstContact__Models__CreativePlanning`. The proposal and library extraction profiles remain independently configured. A separately configured narration profile was tested and removed after it produced prose that contradicted an approved setting rule and described actions outside the committed result. See the [experimental results and controls](CHAOS-THEORY.md).

NPC dialogue carries the player's question independently of narrative memory. The legacy proposal has an empty entity budget and uses the same campaign and source permissions as scoped dialogue. The opt-in scoped reply instead selects a detail from the present NPC's eligible evidence or the current scene. The engine applies the negotiation check, checks that the canon revision and speaker still match, and reveals the selected detail without changing the shared scene.

The opt-in local exploration contract routes listening and reading to observations with no proposed entities or routes. It permits one new local entity on an explicit search or question. The host validates the current scene and canon revision before committing a normal turn receipt. A new observation uses the current fixture state instead of replaying an older probe, while a retry of the same turn ID keeps the original result. Existing travel and named interactions keep their own engine routes. [Local exploration comparison](CHAOS-THEORY.md#local-exploration-comparison)

When a player completes an agenda through a committed fixture activation, the same transaction records that player's identity on the resolution. Earlier resolutions and GM interventions have no player attribution. Scoped dialogue can acknowledge the favor to the player who earned it, using the campaign, resident, and actor IDs to select that detail. Other players retain the shared view of the resolved request. Operating the fixture again cannot transfer the credit or grant an extra benefit.

The opt-in side passage contract gives a newly generated room one optional route controlled by a local fixture, resident, or creature. The engine commits both rooms and their routes together, with an open return from the side room. Fixture state, a successful explicit negotiation, or a committed creature defeat governs the same route for all eligible explorers. The feature uses the existing graph and recorded checks. An unvisited side destination stays outside a player's model landmarks and known place names. The passage label and its controller remain visible from the approach, and the destination is disclosed on arrival. [Paired development results](CHAOS-THEORY.md#consequences-that-open-a-later-route)

## Clue follow-ups

With the experiment enabled, a search can propose a tangible clue and point to one of up to four residents in earlier, visited locations of the same audience. The host validates the resident ID and requires the artifact to be part of that search's new objects. Searches can offer an interpretation through an ordinary return visit. Hidden side destinations stay outside the resident list.

The search commits the object, relationship, and finder’s discovery together. A second explorer can learn the same clue by inspecting the object if they already know its resident. Cached search replies omit the finder’s hint. The engine confirms the interpretation once through the normal turn receipt and version checks. Eligible explorers can read the confirmed interpretation from that resident, while the shared event records who discussed a clue. The interpretation is generated campaign play and grants no items, rules changes, or new routes. [Development comparison](CHAOS-THEORY.md#evidence-a-resident-can-corroborate)

The route-aware option ranks residents by the explorer’s existing clues and round-trip distance over discovered passages. Active controls count as open routes. Closed routes and climbs are excluded from this search. Before saving a lead, the host checks the resident again inside the turn transaction. If the route closes during generation, the ordinary search result still commits. The dashboard and Discord can show the next known passage toward an open lead, and each move still goes through the existing turn endpoint. [Reachability comparison](CHAOS-THEORY.md#reachable-clue-follow-ups)
