# Migration plan

## Sequence

| Phase | Change | Exit evidence |
| --- | --- | --- |
| 0. Establish the baseline | Record the audited commit and reproduce the existing suites. Preserve the authored-world path and the default world bootstrap. | [Test baseline](TEST-BASELINE.md) and tracked results with environmental skips called out. |
| 1. Isolate World Forge | Exercise registration, versions, provenance, incremental lexical retrieval and a basic spoiler gate using an original fixture. | Focused deterministic replay. No application or schema wiring. |
| 2. Add durable Forge storage | Add PostgreSQL/EF Core tables for campaign membership, source families, revisions, segments and editorial projections. Start with additive migrations. Use unique keys and revision preconditions. Add access-checked query and editor services. | Real PostgreSQL tests cover restart, idempotence, concurrent updates, privacy, review and migration from the current schema. |
| 3. Add a shared campaign graph | Create an opt-in campaign with its own graph, entities, events, current location and separate observer-knowledge records. Provide a dashboard command path for one named discovery and one shared mutation. | Two distinct actors race to discover, return after restart and see the same winner and change. Existing authored paths pass. |
| 4. Add a playable route and GM controls | Start from the original source document only. Add bounded free-form intent, NPC interaction, an object interaction, reviewed interventions, and campaign pause/resume. Add Discord once both entry points can share the same explicit authorization contract. | Transcript plus database assertions for both players. Check late joins, reconnection and denied views before enabling a wider pilot. |
| 5. Expand import and campaign content | Add reviewed extraction, encyclopedia editing, hybrid retrieval where measured, and prioritised document adapters. Author a campaign pack only after its source and reviewed mechanics are available. | Versioned evidence, explicit source permissions and repeatable evaluation results for each additional profile or adapter. |

## Compatibility risks

- Leave Moonfall, authored rooms, Blind Adventure, CYOA, portal travel and legacy character IDs on their current route. The first shared campaign starts fresh. Per-player clones may already have diverged. Any later conversion requires a GM-selected baseline and a report of conflicting object, NPC and discovery state.
- IDs currently serve several models through composite strings and template lookups with fallback. Use explicit keys for shared locations, edges and entities. Test equal local IDs across campaigns. Backfill membership and campaign IDs only from verified ownership and world assignments. Log missing ownership for review rather than linking a character to the wrong account.
- A world-tagged object can appear as a template in several worlds. Keep immutable content identity where it helps, and allocate separate mutable IDs and rows to each shared campaign. Test story, combat, quest and disposition scoping during all transitions.
- Preserve current migrations and seed behavior. Verify a fresh database and a copy with existing players, room clones, stories, portals, lore, worlds and DM records. Separate schema introduction from backfill and activation. An incomplete import must be safe to rerun.
- Enable the opt-in route only after its storage, validators and authorization checks are deployed. Disabling that route pauses new shared writes and retains campaign state for export or recovery. Existing commands, audits and review history remain usable. Test backup and restore before a pilot, including the database and any installed source storage.

The [backlog](BACKLOG.md) orders implementation and verification.
