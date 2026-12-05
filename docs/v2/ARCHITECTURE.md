# Grand Adventure Engine 2.0

This design starts from `3132197aaa3ec2dcd1c0d4eef3a3f58a10570f52`. The first playable target is a new campaign that starts from an original source document and no room catalogue. Two players can explore by name or description, discover and revisit the same location, and observe each other's committed changes. Use the existing ruleset for that slice. Dungeon Crawler Carl mechanics await supplied and reviewed material.

## Repository audit

| Area | Current implementation and reusable parts | Constraint for 2.0 |
| --- | --- | --- |
| [CommandParser](../../src/GAE.Engine/CommandParser.cs) and [GameEngine](../../src/GAE.Engine/GameEngine.cs) | Regex fast path, interaction state, pronoun resolution, deterministic probability and common mechanical handlers. The engine can ask the narrator to translate free-form input. | Movement requires a recognized direction or a pre-existing exit key. The free-form response can propose stat, inventory, entity and room changes. The engine applies some checks, but room edits and entity creation need narrower typed contracts for shared campaigns. The per-player semaphore serializes one player's turns within one process. |
| [INarratorService](../../src/GAE.Core/Interfaces/INarratorService.cs) and [NarratorService](../../src/GAE.Narrator/NarratorService.cs) | Structured responses, model providers, provider fallbacks, contextual fallback prose and existing narration backfill. | One interface and implementation cover intent, scene creation, mechanical proposals, prose and other jobs. Extract a capability boundary when the second caller needs it. Existing fallback paths have different authority and need explicit coverage. |
| [BlindAdventureService](../../src/GAE.Engine/BlindAdventure/BlindAdventureService.cs) and [BlindAdventureRoomGenerator](../../src/GAE.Engine/BlindAdventure/BlindAdventureRoomGenerator.cs) | Seed a starting room, generate lazily, wire return exits, validate directions, record plot beats and reuse previously visited rooms. [Existing tests](../../tests/GAE.Engine.Tests/BlindAdventureRoomGeneratorTests.cs) cover this behavior. | The session is stored on a player and the generator looks up that player's room. Destination identity follows the source and direction. Source and destination can be saved separately. Reuse proposal and revisit patterns with shared IDs and transactional commits. |
| [Room and entity models](../../src/GAE.Core/Models/Room.cs), [EF state manager](../../src/GAE.Engine/Data/EfCoreStateManager.cs) and [mappings](../../src/GAE.Engine/Data/Configurations/EntityConfigurations.cs) | PostgreSQL and EF Core already persist rooms, player room snapshots, JSONB NPC/item lists, combat, events and stories. Authored content remains a valuable regression case. | A default move reads and often clones a template into `player_rooms`. The room instance PK includes the player and room in its string ID. World tagging and the extra world predicate coexist with a legacy unfiltered template fallback. The current separate player and room saves provide no aggregate commit or cross-player update protection. |
| [WorldKnowledgeBuilder](../../src/GAE.Narrator/WorldKnowledgeBuilder.cs), [LoreEntry](../../src/GAE.Core/Registry/LoreEntry.cs) and [registry](../../src/GAE.Engine/Registry/ContentRegistryService.cs) | The lore book has hierarchy, discovery triggers, hints and world tags. The builder uses links, tags, NPC faction and NPC scopes, and caps prompt hints. | Lore book discovery and prompt selection use separate paths. The builder scans the global registry without a world or player-discovery predicate. NPC prompt selection uses direct links, tags and faction, with the room name as fallback context. Free-form narration uses room context. The documented `SearchContextAsync` helper has no production caller. Treat the current lookup as thematic selection and enforce access before building a prompt. |
| [Discord bot](../../src/GAE.Discord/DiscordBotService.cs) and [dashboard](../../src/GAE.Dashboard.Api/Controllers/DashboardController.cs) | Discord maps a user to a character and routes turns to `ProcessActionAsync`. Dashboard commands reach the same engine, with SignalR and polling for delivery. | Resolve authenticated actor, character and campaign explicitly at both entry points. The dashboard's HTTP world context may be set from query/header values, and Discord uses separate paths for world resolution. Neither transport hint grants access. Audit history, lists and broadcasts alongside direct reads. |
| [World management](../../src/GAE.Engine/Data/EfCoreWorldRepository.cs) and [Co-DM](../../src/GAE.Dashboard.Api/Controllers/DashboardController.cs) | EF-backed world configuration, bootstrap, per-world rules, portal restrictions, DM reviews with a persisted audit record and one-time approval nonce, plus persisted per-player pause/resume. | A player hold and a campaign-wide hold have different scope. Extend the reviewed proposal pattern to explicit campaign membership, expected revisions and campaign pause policy. Bind approvals to the exact operation and revalidate when applying them. |

`Program.cs` registers EF implementations for live state and world persistence. Its earlier feature-flag comment is stale. The file-backed services are retained for import. The imported React and JavaScript engine paths in `AGENTS.md` describe a previous arrangement. The active dashboard is vanilla JavaScript and the engine is C#. The README describes rules-first narration well for deterministic actions. Free-form processing also consumes structured AI proposals and applies accepted changes, and existing contextual fallbacks allow play without a model.

The README and [known gaps](../known-gaps.md) describe arbitrary character resumption by a regular user. Current dashboard reads, commands and [player feed subscriptions](../../src/GAE.Dashboard.Api/Hubs/GameHub.cs) check `OwnerId`. A shared username still means shared ownership. Keep these existing checks and add explicit campaign membership, including for import readers and the Discord identity path.

## Campaign and world graph

- A campaign identifies one shared play instance and its members, phase, ruleset revision, reviewed setting, and narrator profile. Initially a campaign can reference one existing `World`. Use campaign-scoped identity for generated state so two campaigns can run the same setting independently.
- A location has a stable campaign-scoped ID, kind, parent ID and revision. Locations may be regions, sites or nested places. Parentage answers containment. Typed edges answer reachability and have stable IDs, labels, aliases, optional predicates and optional resolved destinations. An edge such as “maintenance ladder” can be visible without its destination being known.
- Persistent NPCs and objects have stable, typed IDs and locations. Their mutable state includes ownership, position and revisions. NPC disposition and character knowledge stay observer-specific where appropriate. Environmental changes such as a jammed door belong to the shared location or edge.
- Resolve movement against visible edges and names first. A vague request may propose exploration of a plausible adjacent place. Check containment, reachability, world/campaign scope, discovery policy, and any requirement before creation. The canonical key for first discovery is the campaign and edge ID. The winning proposal records a durable location and applicable return edge. Later explorations reuse it.
- Start with one application instance and PostgreSQL. Generate proposals and narration outside mutation transactions. On commit, compare relevant revisions or lock the exact contested rows, enforce unique discovery and action keys, then update world state, character state, and the committed event together. A conflicting proposal reloads authoritative state and either retries a bounded operation or resolves against the winner. The client sees committed events and can reload missed ones.

## Responsibilities and authority

| Responsibility | Inputs and output |
| --- | --- |
| Archivist | Source segments in a task-specific context. Returns extracted claims and citations for validation or review. |
| World Architect | Authorized setting evidence, committed map and campaign constraints. Returns typed location, edge or entity proposals. |
| Game Master | Player intent and permitted state. Selects a mechanical operation. Engine rules and probability resolve it. |
| Director | Authenticated human direction, review, pacing and campaign pause. An automated suggestions view may stage proposals for review. |
| Narrator | A committed outcome plus viewpoint-safe context. Returns prose with the configured voice. |

One model/provider can fill several responsibilities with separate inputs and result schemas. Start with plain C# services and reuse the existing provider where context budgets and output validation fit. Keep rules, reviewed setting, voice configuration and live play in independently versioned records.

```mermaid
flowchart LR
    Entry["Dashboard or Discord"] --> Context["Resolve actor and campaign"]
    Context --> Intent["Parse or interpret intent"]
    Evidence["Authorized World Forge evidence"] --> Proposal["Propose discovery when needed"]
    Intent --> Proposal
    Intent --> Rules["Validate and resolve with engine rules"]
    Proposal --> Rules
    Review["Approved GM intervention"] --> Rules
    Rules --> Commit["Commit state and event in PostgreSQL"]
    Commit --> Narration["Narrate the committed result for this viewpoint"]
    Commit --> Feed["Publish updates to authorized players"]
```

Start with typed contracts such as `InspectLocation`, `ResolveMove`, `ProposeDiscovery`, `CommitDiscovery`, `ResolveAction` and `ApplyReviewedIntervention`. The engine supplies a trusted command envelope containing the authenticated actor, campaign, character, action ID and expected revisions. Validate permissions, operation bounds, IDs, current state and provenance before committing. Narration and import data receive only the fields they need. The first slice needs movement, a shared fixture change and a meaningful rejection path before adding more operations.

## Decisions to make before campaign integration

- Whether one administrator may run several campaigns against a single existing world and how portal travel should cross campaign boundaries.
- Whether newly discovered locations are visible by default to other party members or only by explicit discovery and sharing.
- When campaign pause takes effect relative to in-flight turns, including which reads stay available and how the UI explains the hold. The initial design should recheck pause within the commit.
- Which free-form actions can affect shared state autonomously within bounds, and which require review. Start with one reversible fixture change and an explicit allowlist.

See the [World Forge design](WORLD-FORGE.md), [migration sequence](MIGRATION-PLAN.md), and [evaluation plan](EVALUATION-PLAN.md).
The [First Contact workspace](FIRST-CONTACT.md) implements the first shared exploration slice with its [decisions](FIRST-CONTACT-ADR.md) and [measured results](FIRST-CONTACT-EVAL.md).
The [Uncharted Territory workspace](UNCHARTED.md) extends the campaign with original discoveries, a persistent graph, and private origins. Its [decisions and integration plan](UNCHARTED-ADR.md) and [evaluation](UNCHARTED-EVAL.md) describe the new route.
