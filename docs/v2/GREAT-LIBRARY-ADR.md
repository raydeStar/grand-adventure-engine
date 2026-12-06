# Great Library architecture decisions

## PostgreSQL owns import progress and published evidence

The dashboard submits an upload or wiki request with a client-generated ID and a source revision precondition. PostgreSQL holds the original upload while work is pending and keeps the extracted revision text and its hashes after completion. A hosted worker leases an import, parses it offline, and checkpoints each segment. Reuse requires the same campaign, source, segment body, compiler identity, format, and visibility. A lease change fences off stale writes. The campaign transaction installs the completed revision and its claims together. Identical extracted text and locator layout for the current format and visibility reuse the current revision.

The existing migration adds the claim index and backfills First Contact segments. The legacy text-draft route keeps revision publication. The dashboard exposes the async import and editorial workflow when the library flag is enabled.

## Citations refer to immutable extracted revisions

Each claim keeps the exact source quote, its UTF-16 offset and length, and the SHA-256 hash of the extracted revision. File imports also retain the original artifact hash. A citation can include the PDF page, section path, EPUB spine entry, or wiki URL. Editorial review stores a separate decision and corrected value. The extracted value and quote remain available for review. A candidate mechanical rule is searchable evidence and requires a separate ruleset decision to become executable.

## Retrieval observes eligibility before ranking

Campaign membership, source visibility, character and NPC grants, source revision, and the campaign release point limit which rows enter the ranking query. The SQL query can compare PostgreSQL's simple term ranker with a stemmed full-text ranker over the same eligibility rules. An independently configured source priority applies to setting claims and to mechanical candidates. Shared scene generation uses reviewed setting evidence that all eligible participants may see. The model receives bounded evidence, and the First Contact scene proposal can only select server-provided evidence IDs.

The GM's grant picker searches generated residents within the selected campaign and shows the location and owner of each private introduction. The grant request uses the resident's existing ID, so two residents with the same display name keep separate knowledge. Player and NPC permissions are still applied together when a conversation requests restricted evidence.

## Remote sources are bounded by deployment policy

PDF, EPUB, and HTML parsing runs inside the existing process. Wiki requests use an explicit HTTPS host allowlist and public IPv4 connections pinned to validated DNS responses, with TLS host validation, no redirects, and no cookies. The reader enforces same-host article traversal, crawl rules, and configured page, byte, and time budgets. Operators can import authorized exports when the remote source does not fit the crawl policy.
