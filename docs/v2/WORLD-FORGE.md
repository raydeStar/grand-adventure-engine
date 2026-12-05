# World Forge

The [First Contact workspace](FIRST-CONTACT.md) uses the durable subset described in its [architecture decisions](FIRST-CONTACT-ADR.md). The isolated index below records the earlier prototype.

World Forge compiles source evidence for a campaign. A retrieved passage is evidence. A reviewed rule has its own revision and must map to an engine implementation before it can decide a turn.

## Source and meaning

| Layer | Contents and authority |
| --- | --- |
| Source | Registered document and immutable revisions, with hash, format, import origin, owner and access policy. Raw text/bytes remain available to authorized reviewers for provenance. |
| Evidence | Stable segment within a source revision, with exact boundaries and adapter metadata. Markdown/text use a text range. A future adapter can also capture PDF page, EPUB section or wiki revision. |
| Candidate canon | Typed entities, aliases, claims and relationships, each pointing to evidence. The compiler records the extraction version and keeps unsupported candidates out of the published projection. |
| Reviewed setting and rules | Revisioned encyclopedia entries, accepted claims, and separately approved machine-readable mechanics. Editorial corrections preserve original evidence and record the reviewer and edit history. |
| Campaign and character knowledge | Committed campaign facts, knowledge grants, discovery state and visibility rules. An observed change during play retains its action/event provenance independently of source canon. |

## Ingest and review

1. A trusted editor registers a source with a stable campaign-scoped ID. Hash the source at the ingestion boundary, record parser version, and make duplicate ingestion idempotent. In production, store original bytes and the decoding version. A changed document stages a revision until its derived data is ready.
2. Segment on document structure with bounded chunks, preserving source offsets and section metadata. Plain text and Markdown come first. Add parser adapters for PDF, EPUB and authorized wiki snapshots when fixtures justify them.
3. An extraction worker emits schema-validated entities, claims and relationships, with exact supporting ranges. Reject missing or invalid citations. Treat source text as data throughout. The extraction call has no mutation or network tools and receives only the authorized input fragments. The host supplies scope and permissions.
4. Generate deduplication candidates from names, aliases, type and scope. Link automatically only with deterministic identifiers or an approved mapping. Flag competing values for the same subject, relation, scope and effective time. Preserve both claims and their evidence so a reviewer can distinguish a contradiction from a change over time or an unreliable source.
5. Publish approved revisions atomically. Reuse unchanged segment work by content hash together with parser/extractor version and compatible access scope. Retire claims linked exclusively to superseded evidence. Keep review edits pinned and flag them when evidence changes.
6. Put source evidence, editorial history and publishing behind authenticated campaign-role checks. Let GMs edit an encyclopedia projection, merge aliases, resolve disputes and promote independently reviewed rules. Keep private or licensed text out of application logs, benchmark artifacts and any model provider that the GM has not authorized for that source.

## Retrieval and permissions

Require the authorized campaign and viewpoint on every read. The server resolves allowed sources, sections, claims and current knowledge grants before ranking, including for the first fetch in a prompt-building path. Only permitted material can influence rank, snippets, citation links or counts. Apply the same rule to inferred relationships, generated entities, story history, logs and exports. Material derived from mixed sources inherits the most restrictive applicable grants until reviewed. A document's words cannot publish a spoiler or elevate an actor.

Use PostgreSQL full-text search for the first durable lexical index. Keep evidence and index lifecycle in the existing EF Core database. Measure lexical retrieval first, then compare hybrid ranking on cases needing paraphrase or alias resolution. An optional semantic arm can embed only authorized data with a pinned model and combine independently eligible lexical and vector ranks. Add a vector extension or external index only after relevance, privacy, latency and operational costs justify it.

## Isolated prototype

The initial `WorldForgeIndex` accepts text and Markdown strings from an internal trusted caller. It builds paragraph-based chunks of up to 1,200 UTF-16 code units, indexes case-insensitive word tokens once per revision, and ranks by distinct query words matched. A citation identifies the source, revision, hash, zero-based offset and length. A content SHA-256 covers the original UTF-8 encoding of the supplied string. A source revision also records format and externally assigned visibility. Use exact, case-sensitive campaign and source IDs. A new source starts with expected revision zero. Later writes use the current revision as a precondition, while retrying unchanged input returns the current revision. Unchanged sources keep their revision and indexed spans.

The index holds source revisions in process memory. A search requires a campaign ID and defaults to the player view. Sources default to GM-only. The GM view is for trusted infrastructure callers, and revision reads are for the internal ingestion/review caller. This boundary exercises campaign and visibility filtering. Player and NPC grants, production authentication, and persistent publication are required before a game path may consume World Forge. The prototype does not register a service, call a model, add a dependency or migrate the database.
