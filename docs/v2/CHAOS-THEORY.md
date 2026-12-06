# Chaos Theory evaluation

## Unchanged 50-turn instrument

Five runs of `RunsFiftyContinuousTurns` at `91a12f5` used the Department of Downward Mobility and the existing Qwen 3.5 9B Q4_K_S LM Studio schema profile. Narrative memory was disabled. The recorded profile used 8,192 context, temperature zero, seed 17 and reasoning effort none. Each run attempted all 50 turns in a new campaign and issued 20 model proposals. The five raw TRX files from the stop point are retained together in the local `gae-chaos-instrument` directory.

| Run | Committed | Exact returns | Missed returns | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 50/50 | 8 | 0 | 24,434 | 3,419 | 1,589 ms | 1,987 ms | 34.5 s |
| 2 | 50/50 | 9 | 0 | 24,018 | 3,368 | 1,636 ms | 2,082 ms | 34.2 s |
| 3 | 49/50 | 10 | 0 | 23,884 | 3,616 | 1,793 ms | 1,983 ms | 36.1 s |
| 4 | 49/50 | 10 | 0 | 23,878 | 3,638 | 1,708 ms | 1,947 ms | 35.5 s |
| 5 | 48/50 | 9 | 0 | 23,566 | 3,559 | 1,590 ms | 2,342 ms | 35.3 s |

The mean was 49.2 committed turns and the sample standard deviation was 0.84. Turns 13, 33, and 36 flipped across repeats. The other 47 always committed. Turns 13 failed on incompatible proposal fields. Turns 33 and 36 failed on invalid occupant proposals. The five observed runs bound the remaining mechanical headroom to 0.8 turns on this panel. Four repetitions of each arm can detect about 1.47 turns of gain at 80% power under the tool's independent-pair estimate. Even a half-turn gain would require about 35 repetitions per arm. Use this control to report validity and return paths. Test creative quality on separate evidence.

## Longer unchanged adventures

`RunsTwoDiverseLongAdventures` uses the same local model profile, with narrative memory disabled. It attempts 64 actions in each original setting. Eight legs include talking to present NPCs, examining and working fixtures, following clues, fighting when a creature is present, and returning along a known connection when available. The harness logs every attempted command and the resulting state. It uses the same deterministic choice policy for visible entities in every arm.

| Adventure | Committed | Exact returns | Missed returns | Recorded rolls | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 54/64 | 4 | 0 | 5 | 35 | 49,276 | 6,422 | 1,717 ms | 2,244 ms | 63.2 s |
| Maritime soundings | 58/64 | 3 | 0 | 4 | 35 | 50,208 | 7,844 | 1,961 ms | 2,988 ms | 73.9 s |

These are the first runs on the long panel. The 16 rejections include conversation attempts that introduced entities, proposals that changed an established entity, and incompatible operations. The runner records these as rejected turns and counts returns separately. The raw report is `chaos-diverse-baseline-1.trx`.

| Assistant review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 3/5 | 3/5 | 3/5 | 5/5 | 2/5 | 2/5 |
| Maritime soundings | 4/5 | 3/5 | 3/5 | 4/5 | 3/5 | 3/5 |

The office's erasing pen created a distinct affordance and a follow-on location. Many later encounters returned to permit barriers, aggressive auditors, and stale toner. The maritime setting produced different problems through moorings, stairs, a flume, storage, and a kiln, while also reusing several cave names and descriptions as new territory. Failed dialogue limited the player's ability to develop leads in both runs. These ratings are qualitative and come from the recorded turns. The local transcript exports retain original fiction and use anonymous arm IDs.

## Creative comparison

The first candidate uses a bounded, configurable encounter palette. It picks an underused pressure that fits the requested action, recent committed beats, visible setting, and campaign personality. It leaves the action contract and outcome authority with the engine. Examples of pressures include a practical discovery, a social obligation, a threat that can be managed, an environmental puzzle, or a quiet consequence. Rapid exploration and ordinary conversation should remain available through the same verbs and rules.

Before comparing quality, sample five distinct model-bound turns and check that at least four express the intended pressure in something the player can act on or learn. Count behavior in the resulting scene. Record any cost from the proposed context. The working hypothesis is that fewer repeated obstacles and punchlines will improve variety without increasing the number of model calls. The prior memory-only effort retained a 2/5 repetition rating. [The Dungeon Speaks evaluation](DUNGEON-SPEAKS-EVAL.md)

The first pacing pilot selected five distinct directions and both arms passed the six mechanical proposal checks. The assistant's review counted two of five visible outcomes that expressed the selected direction in a concrete decision or actionable discovery. The other turns exposed a failed climb, a familiar permit obstacle, and a familiar invoice obstacle. This missed the four-of-five behavior gate. The candidate made five model calls, as did the control, and raised total input from 3,386 to 3,666 tokens. The candidate did not advance to the long comparison. The raw paired reports are `chaos-palette-pilot-false.trx` and `chaos-palette-pilot-true.trx`.

### Larger local model

The already-installed Qwen 3.8 27B Q4_K_S used the same six scenarios, 8,192 context, seed 17, zero temperature, local schema transport, and memory-off input. Both models used five model calls. The larger model passed 5/6 compared with 6/6 for the 9B control. Its incompatible proposal in the wall investigation was rejected. It repeated paperwork restrictions and stale toner, so this screen showed no increase in variety. The larger model consumed 3,386 input and 1,284 output tokens with a 3,707 ms model median and 4,508 ms nearest-rank p95. The 9B model used 3,386 input and 1,083 output tokens, with a 2,031 ms median and 2,465 ms p95. Keep the 9B profile as the control. The raw comparison is `chaos-stronger-qwen27b.trx`.

Compare the next three mechanisms as separate opt-in configurations against an unchanged control. Test the pacing director first, persistent threads and NPC agendas second, then a mechanically validated proposal followed by a separate presentation step. Preserve existing state and baseline sampling for each comparison. Develop on the short proposal panel and reserve the longer paired transcripts for the continuation check. Keep the turn lists and adjudication rules fixed across the comparison.

Score paired transcripts under anonymous IDs across creativity, coherence, player agency, campaign voice, repetition, and continuity. For repetition, mark a recurrence as a callback when it changes a decision, reveals a consequence, or develops an established person or thread. Count recycled pressures, gags, and resolutions without new consequences as repetition. A 4/5 requires distinct pressures across the adventure with occasional justified callbacks. Record invalid proposals, model calls, latency, and tokens independently. Use 4/5 without a mechanical regression as the qualitative target. The 50-turn control by itself cannot establish that result.

Track experiment outcomes in the [ledger](chaos-theory/ledger.csv) and the current judgment in [Beliefs](chaos-theory/BELIEFS.md).
