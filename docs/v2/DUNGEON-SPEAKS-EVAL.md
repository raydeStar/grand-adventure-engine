# The Dungeon Speaks evaluation

## Deterministic state

The baseline at `67ce547` passed 858 Release tests with seven gated skips. The new suite passed 859 with eight gated skips. The extra test uses two linked fake Discord senders, a denied sender, authenticated dashboard sessions, and real PostgreSQL. It checks all three origins, same-scene arrival, recorded enemy turns, healing consumption, equipment persistence, XP and achievement awarded once after an approved defeat, campaign and individual pause, private notes and origins, verified announcements, duplicate message replay, and a fresh host on the same database. The new skip is the opt-in continuous live run.

Both existing Uncharted desktop scenarios passed, including the recovery scenario after the dashboard restarted. The Co-DM disconnect timeouts and dashboard screenshot differences are recorded separately in the [legacy browser baseline](TEST-BASELINE.md). The current task ran the two Uncharted cases. NuGet reported zero vulnerable packages for all nine projects with the direct and transitive advisory check.

No private Discord server was contacted during verification. The [playtest guide](DUNGEON-SPEAKS.md) gives the manual gateway check.

## Durable delivery regression

The Uncharted integration panel passed 6/6 after the delivery queue change. The new case leased a private reply chunk, let the fake provider accept it, and restarted the host without recording the acknowledgment. Recovery found the existing receipt and delivered the next chunk only after its simulated transport failure and retry. Concurrent workers delivered the original two chunks in order. The existing Discord playthrough continued to award gameplay changes once under duplicate gateway events. The full Release suite passed 871 tests with eight gated skips.

A scripted Discord gateway with real PostgreSQL verified side-passage permissions across both clients. Replaying the same private negotiation event opened the passage once and delivered one reply. A dashboard player then entered through that passage. After a host restart, the Discord player could follow, and the public announcements omitted the undiscovered destination.

## Continuous and retained live benchmarks

The matched 50-turn route panel uses the original Department of Downward Mobility, a single stateful campaign per run, the same ten route names and 20 model proposal calls. Each loop follows a route, looks, searches, looks again and returns along its committed edge when it moved. None of the runs reset context between turns. The first candidate added memory and structured notes. The revision shortened the memory to six eligible notes and treats same-kind recurring entities as existing participants. Rejected proposals stay in the transcript with their status.

All runs used local Qwen 3.5 9B Q4_K_S with the LM Studio JSON schema transport on an RTX 4090, 8,192 context, zero temperature, seed 17 and reasoning effort none. The reported baseline uses the memory-off compatibility prompt on the new host. It shares the mechanical rules bridge with the candidate. Use the archived discovery metrics when comparing with the earlier branch's original evaluation. [Uncharted evaluation](UNCHARTED-EVAL.md).

| 50-turn panel | Committed | Exact returns | Input tokens | Output tokens | Median latency | p95 latency | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Memory off | 47/50 | 10/10 | 23,687 | 3,916 | 1,862 ms | 2,232 ms | 38.5 s |
| First memory candidate | 45/50 | 6/6 | 32,489 | 4,759 | 2,230 ms | 2,554 ms | 45.7 s |
| Revised memory and entity continuity | 49/50 | 9/9 | 33,064 | 4,919 | 2,172 ms | 2,622 ms | 46.1 s |
| Final, with explicit local search instructions | 50/50 | 10/10 | 34,090 | 5,187 | 2,264 ms | 2,765 ms | 48.5 s |

The retained six-case live proposal panel scored 6/6 on the revised prompt. The original 30-route Arum holdout recorded 26 unique discoveries, 26 exact backward returns and no model calls on return. First Contact's Lantern Weir and Glass Choir each matched 8/9 canonical tuples with 9/9 citation offsets. The [transcripts](DUNGEON-SPEAKS-TRANSCRIPT.md) include the retained Uncharted cases.

## Narrative assessment

Assistant review of the same 50-turn panel using the [original rubric](UNCHARTED-EVAL.md). Ratings are qualitative. Exact returns, count of committed turns and state assertions are measured independently.

| Dimension | Memory off | Final memory |
| --- | ---: | ---: |
| Creativity | 4/5 | 4/5 |
| Coherence | 3/5 | 3/5 |
| Meaningful agency | 3/5 | 3/5 |
| Campaign personality | 5/5 | 5/5 |
| Avoidance of repetition | 2/5 | 2/5 |

The final run let local searches expand an established setting while preserving return paths. The ventilation scene's filing folders behave like trapped birds, and its receiptless pile ties a local hazard to the office's missing assets. Distinct locations still rely on the same sensory references to toner and regret, hovering auditors, and requests for permits. Several paper barriers are described more vividly than the player can operate them. The result supports better turn completion. Repetition still needs a different approach and a human playtest.

## Run the live panel

~~~powershell
lms load qwen3.5-9b@q4_k_s --identifier dungeon-speaks-qwen9b --gpu max --context-length 8192 --ttl 1800 --yes
lms server start --bind 127.0.0.1 --port 1235
$env:GAE_UNCHARTED_LIVE_ENDPOINT = 'http://127.0.0.1:1235/v1/chat/completions'
$env:GAE_UNCHARTED_LIVE_MODEL = 'dungeon-speaks-qwen9b'
$env:GAE_UNCHARTED_LIVE_REASONING = 'none'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_MEMORY = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsFiftyContinuousTurns --logger 'console;verbosity=detailed'
~~~

Set `GAE_UNCHARTED_LIVE_MEMORY=false` for the compatibility control. The runner reports every rejected turn and fails its strict 50-commit gate when any turn is rejected. Run the proposal and holdout checks from the [earlier evaluation](UNCHARTED-EVAL.md) for the wider regression panel.
