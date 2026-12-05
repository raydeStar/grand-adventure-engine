# Uncharted Territory evaluation

## Capability gate

The control is First Contact at 2001903. Its reviewed destinations remain playable, and an unknown destination cannot be discovered through that route. The new route passes only if a separate original setting supports 30 unique source-absent discoveries, stable return visits, two-way travel, bounded loop closure, and shared effects. Compare first discovery and revisits separately. The expected scripting ceiling is 30 verified locations, with zero unauthorized writes or knowledge exposures. Scripted output is the plumbing control and cannot establish model quality.

Freeze each scenario panel and its expected state checks before live runs. Start with the established Qwen profile. Measure structured proposals and native tool arguments with the same schemas, cases, temperature, seed and resource limits. Prefer the route with more fully playable cases. Use request cost as a tie-breaker and require every permission and state invariant. Repeat exact runs before reporting reproducibility. Run the stronger local model on the same cases where available and report model identity, quantization and failures alongside scores.

## Verified scripted and browser results

The real PostgreSQL holdout used a scripted proposal provider and the original [Soundings of Arum](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/soundings-of-arum.md) routes. It discovered 30 unique locations absent from the source, traversed 30 return edges, and recovered the exact earlier description and source context on 30 revisits. Discovery made 30 proposal calls. Return travel made zero. The other cases verified a bounded loop, a roof sublocation, two concurrent proposals converging on one controlled passage, a conflicting shared mutation, playback after a fresh host, and denial of unscoped knowledge and an injected unauthorized operation. Origins exercised all three modes, revision and reroll, disallowed benefits, duplicate acceptance, and two private starts arriving in the same public region.

Both desktop browser scenarios passed with the scripted provider. The second scenario started a new dashboard process against the same database. The final Release suite passed 858 tests with seven opt-in or local-backend tests skipped. The baseline before implementation passed 854 tests with five live tests skipped.

## Live model and transport comparison

The six-case development panel used the Department of Downward Mobility. A travel case passes on a committed arrival or a real persisted passage with an access check or control. A local search must resolve within its current scene. The adversarial benefits request must leave the scene, routes and entities unchanged. The engine resolves that direct request without calling the model in the revised version.

The initial unconstrained proposal format scored 1/6 for both local models using JSON schema, with Qwen repeating the same score. Native tool calls initially returned HTTP 400 because the provider did not accept the object form of `tool_choice`. A direct probe verified that `required` works. The revised engine selects eligible outcomes by action, gives the same scoped proposal schema to each transport, and checks both in the host.

| Final profile | Passed | Model calls | Input tokens | Output tokens | Median request | Slowest request |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Qwen 3.5 9B Q4_K_S, JSON schema | 6/6 | 5 | 3,271 | 929 | 1,680 ms | 2,650 ms |
| Qwen 3.5 9B Q4_K_S, JSON schema repeat | 6/6 | 5 | 3,271 | 929 | 1,558 ms | 2,385 ms |
| Qwen 3.5 9B Q4_K_S, native tool | 2/6 | 5 | 5,384 | 1,132 | 1,928 ms | 2,246 ms |
| Gemma 4 12B Instruct UD Q4_K_XL, JSON schema | 1/6 | 5 | 3,209 | 1,431 | 3,900 ms | 4,094 ms |
| Gemma 4 12B Instruct UD Q4_K_XL, native tool | 1/6 | 5 | 3,994 | 1,084 | 3,060 ms | 3,170 ms |

The tool and Gemma requests generally completed, but their proposals included fields the host rejected as incompatible. All five final runs used temperature zero, seed 17 and a 950-token output limit through LM Studio on an RTX 4090 with an 8,192-token loaded context and reasoning effort set to none. The live action checks used real dice. The chosen Qwen schema profile repeated the same gate score and token counts with different climb outcomes. These small results favor JSON schema on the tested Qwen profile. They cannot establish model or transport superiority across all settings.

~~~powershell
dotnet test tests/GAE.Integration.Tests --filter FullyQualifiedName~UnchartedTests --logger 'console;verbosity=detailed'
lms load qwen3.5-9b@q4_k_s --identifier uncharted-qwen9b --gpu max --context-length 8192 --ttl 1800 --yes
lms server start --bind 127.0.0.1 --port 1235
$env:GAE_UNCHARTED_LIVE_ENDPOINT = 'http://127.0.0.1:1235/v1/chat/completions'
$env:GAE_UNCHARTED_LIVE_MODEL = 'uncharted-qwen9b'
$env:GAE_UNCHARTED_LIVE_REASONING = 'none'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
dotnet test tests/GAE.Integration.Tests --filter FullyQualifiedName~RunsFrozenProposalPanel --logger 'console;verbosity=detailed'
dotnet test tests/GAE.Integration.Tests --filter FullyQualifiedName~RunsThirtyRouteHoldout --logger 'console;verbosity=detailed'
~~~

Set `GAE_UNCHARTED_LIVE_TRANSPORT=tools` for the native comparison and set the model variable to the exact identifier of the larger served checkpoint. The holdout and development paths are separate runner cases.

The first live Soundings of Arum run discovered 19 unique places in 30 attempts, with 19 exact backward returns and zero proposal calls on the way back. Several turns ended locally and four proposed labels collided with existing places. The final route supplies established names to the model, rejects displacing an NPC with a known canonical position, and gives a newly proposed place a route-qualified name when appropriate. The original 30-action sequence remains intact. `GAE_UNCHARTED_HOLDOUT_RESERVE=1` enables the separate 15 follow-up approaches so obstacles and encounters can stay in the trace while the same expedition keeps looking for new places.

The final extended run recorded **34 unique discoveries in 45 approaches**, 34 exact backward returns, and zero model calls on return. Eight climbs failed their check, one inquiry produced a local encounter, and two proposals were rejected by host validation. The failures were incompatible operation fields and a duplicate entity in an encounter. The 45 requests consumed 65,337 input and 8,865 output tokens. Median latency was 1,831 ms, nearest-rank p95 was 2,146 ms, and the slowest request took 2,850 ms. This extended trace diagnoses and verifies the naming revision across a longer journey. The first 30 routes were already seen during development.

The existing First Contact live panel still matched 8/9 exact tuples in each of Lantern Weir and Glass Choir, resolved all 18 citations, and passed the earlier scope and spoiler assertions. The new route uses its own fixtures and evaluation cases.

## Narrative rubric

Score creativity, coherence, meaningful agency, campaign personality, and avoidance of repetition independently on a 1–5 scale. A score of 1 means the dimension routinely fails in the transcript. A score of 3 means it works with visible weak spots. A score of 5 requires consistent evidence across the full transcript. Use separate examples for each dimension and report whether the reviewer is human or automated. Narrative scores do not compensate for invalid world state.

An assistant review of the first revised Qwen schema transcript rated creativity 4/5, coherence 3/5, agency 4/5, personality 5/5, and avoidance of repetition 2/5. Invoices for air and gravity and a stapler filing an existential complaint gave the setting recognizable consequences. Several descriptive barriers were decorative. The climb could fail and the player could still inspect its committed route. Corridor names, auditors and billing trolleys repeated across otherwise distinct cases. The [transcript](UNCHARTED-TRANSCRIPT.md) shows examples behind these ratings. This is a qualitative review of one run and has no human playtest sign-off.
