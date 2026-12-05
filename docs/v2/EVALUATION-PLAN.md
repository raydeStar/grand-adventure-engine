# Evaluation plan

## Original fixture

The development fixture is an original setting called The Lantern Weir. It names a quay, a pump gallery, a keeper, an observable valve state and a restricted counterpart document. The current tests keep their data under [WorldForge fixtures](../../tests/GAE.Engine.Tests/Fixtures/WorldForge). The future playable fixture starts with these facts and rules, an entry concept and no pre-generated graph. The fixture and scoring data use no licensed campaign material.

For the next evaluation, write a small structured gold set with stable entity and rule IDs, relation tuples, permissible viewpoints and citable spans. Include deliberate contradictions, namesakes across campaigns, an apparent change that is true at two different times, and rejected changes. Keep a second original setting and its expected outputs sealed until a candidate is frozen. Freeze fixture commit, input hashes, actor identities, scenario seeds, rules and scorer before collecting results.

## Measurements

| Area | Observation and acceptance |
| --- | --- |
| Extraction and attribution | Precision, recall and F1 for normalized entity, fact and relation tuples. Score supporting spans separately, requiring exact source revision and overlap with the annotated evidence. Record invalid and unsupported outputs by field. Compare against extraction with gold evidence as a diagnostic control. |
| Retrieval and spoilers | Report recall@5 and reciprocal rank for literal, alias and paraphrased queries. Check result presence, ordering, snippets, citations, prompt payloads and story output against each authorized viewpoint. Require zero unauthorized exposures on the frozen panel. Compare lexical and hybrid rankings on the same queries and report latency and index costs. |
| Generation continuity | Check stable IDs, valid connections, return paths, persisted details, and consistency with accepted evidence. Exercise two discovery routes and a return after process restart. Compare key facts and constraints with database assertions. Keep prose review separate. |
| Persistence and concurrency | On real PostgreSQL, force two players to discover one edge, take the same object and modify the same fixture. Assert one canonical destination, no duplicate grant, no lost state, no partial commit after injected failure, and idempotent retries. Verify both players observe the committed state. |
| Creative actions and authority | Score whether paraphrased and free-form commands select a valid operation and receive a rule-consistent consequence. Assert that stale, unauthorized, paused or out-of-bounds operations leave prohibited state untouched. Include source text shaped like an instruction and proposed changes outside the active campaign. Require zero unauthorized mutations. |
| Resources | Record p50/p95 wall and first-token latency where applicable, model/tool calls, input/output tokens, peak process memory and cost per ingest or turn. Record cold and warm paths, model and provider versions, and attempt counts. Local inference cost may be unavailable, in which case record hardware and elapsed time. |

## How to run and compare

- The existing baseline and this prototype's deterministic results belong in [TEST-BASELINE.md](TEST-BASELINE.md). Run focused tests with `dotnet test tests/GAE.Engine.Tests --filter FullyQualifiedName~WorldForgeIndexTests`. The expected gate is exact revision and span reconstruction, correct ranking on the small original fixture, and no forbidden hits. This is a contract suite with no comparative model-quality claim.
- The first graph harness should drive ordinary player and GM entry points with scripted proposal fixtures and assert committed data, then repeat with a pinned model to measure behavior. Freeze the unchanged route and compare paired cases against any candidate. Run two exact repeats for deterministic cases, at least five same-version runs for stochastic cases and record per-case flips before setting a gain threshold. Check that a model actually uses the new behavior before scoring outcomes.
- Run the accepted candidate again without edits, then open the separate validation panel once. Report paired wins/losses, reproducibility, confidence and guardrails. Retain evidence hashes, sanitized traces and environment failures. LM Studio connection counts, human-rated narrative quality and large-corpus behavior remain separate from local lexical contract results.

The vertical-slice gate is a replay where two authorized players discover the same location, return after a restart, interact with a generated NPC and a persistent object, and see one another's world changes. A GM must be able to hold the campaign and release it. An unauthorized actor must neither retrieve private evidence nor mutate the world.
