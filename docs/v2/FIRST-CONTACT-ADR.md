# First Contact architecture decisions

## ADR 1 — Additive PostgreSQL storage and an experimental route

The same EF Core connection factory and migration history create a separate set of PostgreSQL tables. The migration owns their SQL directly because this slice uses explicit row locks, compound keys and JSONB projections without adding the experimental entities to the live EF model. Turning the flag off closes First Contact reads and writes. The additive tables remain available for re-enabling the feature.

A campaign owns sources, grants, members, locations and action receipts. The authenticated dashboard username identifies one player per campaign. A GM can enrol an existing account. Two campaigns can reuse source IDs and location names independently.

## ADR 2 — Separate model extraction, citations and publication

Hash exact source text as UTF-8, retain immutable revisions and segment offsets, and compile outside database transactions. A repeated import of the current revision makes zero model calls. When edits affect a subset of segments, reuse exact segment text from the same source, access policy, format and compiler version. A revision precondition prevents stale edits. A failed model call or commit leaves the prior publication available.

Citations carry source ID, revision, SHA-256, UTF-16 offset and exact quote. Require matching quotes and literal subjects and values for directly attested candidates. Human GMs publish whole reviewed revisions. Inferences remain visible to the GM. Singleton entity, fact and constraint claims with competing values are marked and withheld from the playable projection. A GM can revise a source and publish a correction. Citation validity establishes the span. Human review must judge whether the interpretation follows from it.

Source and grant predicates run in PostgreSQL before lexical ranking by the existing word tokenizer. This bounded pilot searches eligible claims in memory. The source bytes stay in PostgreSQL. Production-size retrieval and per-claim editorial decisions warrant separate designs.

## ADR 3 — Generate a scene from reviewed evidence

Resolve destination names and aliases against reviewed public location entities. Send only reviewed public NPC, object and scene-detail choices to the world model. A typed proposal chooses evidence IDs and a fixed atmosphere vocabulary. The host rejects unknown IDs, persists the result as generated content, and carries forward the applicable source rules and supporting citations. Rules from the setting are visible during play. The experimental object interaction provides a versioned active/inactive state change.

PostgreSQL serializes the narrow commit with a campaign row lock. A unique campaign/location key makes the first committed scene canonical when two proposals race. A canon epoch rejects a proposal made against superseded published evidence. Gameplay writes check the player's current scene and expected version. Receipts bind retries to the original actor, location and command. A source that grounds a public scene cannot be changed to private through this prototype. Revising that policy requires a scene redaction workflow.

## ADR 4 — Enforce knowledge and model authority in the host

Source grants target a campaign player or a materialized NPC. Both the present NPC and the player need a grant to share restricted evidence in conversation. NPCs can also share eligible public facts tied to the scene or to themselves. The model has no game tools or permission authority. The dashboard's existing account and administrator policies guard the API, and writes require the same-origin application header.

The model adapter uses configured chat completions with [structured JSON schema output](https://lmstudio.ai/docs/developer/openai-compat/structured-output). Server logs capture timings and token counts. Operators control any decision to send real source text to a configured remote provider. Only original fictional fixtures are checked in.

## ADR 5 — Fix the vulnerable dependency graph

The integration test graph resolved SignalR Common through SignalR Client Core and Protocols JSON at 10.0.0. Pinning the test client to 10.0.13 brings that package family to the fixed version. A private direct reference to PKCS 10.0.13 in the dashboard project covers transitive references from the EF design tooling. Plain restore succeeds, and the full transitive audit returns no vulnerable packages from the configured feeds. [SignalR advisory](https://github.com/advisories/GHSA-334f-vvp4-7g6p) · [PKCS moderate advisory](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) · [PKCS high advisory](https://github.com/advisories/GHSA-846f-f764-76mx).
