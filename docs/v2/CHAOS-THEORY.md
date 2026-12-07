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

### Agenda candidate plan

At `01aefed`, the second candidate tests whether a resident's goal changes what players can do after the introductory scene. One optional agenda can bind a new NPC to a new local fixture. The host persists those IDs and owns the transition from open to urgent to resolved. Three consequential turns in the location make an outstanding goal urgent. An actual activation of the linked fixture can resolve it for everyone who can visit that scene. No extra proposal call is needed.

The behavior gate is four of five distinct development scenes with a valid, visible agenda that can be resolved through ordinary play, with zero unauthorized rewards or visibility changes. The prediction is four delivered scenes out of five, with moderate confidence. This gate detects whether the mechanism produces playable goals. It does not estimate the variance of a qualitative repetition score. Keep the Qwen 9B settings and use five independent instances of the original development campaign. If the gate passes, compare the same 50-turn and longer adventures against their control, and judge the anonymized results using the same rubric. The guardrails are no missed return, duplicate mutation, disclaimer about rules in the output, or exposure of a private agenda. A candidate whose first appearance is richer but whose later choices remain equivalent to the control falls short.

The first agenda prompt delivered 0/5. It produced NPCs and plausible props but consistently classified the operable things as inert objects. The engine therefore declined the agendas. The revised candidate makes the object versus fixture distinction explicit in the proposal instructions while keeping the same stage transitions and behavior gate.

The second prompt yielded four scenes containing a resident and a fixture. Just one supplied a valid agenda, and its proposed action did not clearly match that fixture. The third candidate provides the newly proposed resident and fixture to a dedicated creative-planning call. The host supplies both identities. The call writes why activating the fixture matters to that resident. The four-of-five gate is unchanged. The new cost budget is at most one additional call in eligible scenes.

The third pilot delivered 3/5 with five planning calls. One entrance was blocked, and another candidate had a resident and fixture without a usable goal. The fourth revision constrains the planning response to the host's existing 140-character limit. The proposal, activation, and acceptance rules are unchanged.

The fourth revision scored 3/5, 2/5, and 4/5 across three unchanged runs. Every reached destination in those runs offered a resolvable fixture goal. The six missed cases were blocked entrances. The 4/5 repeat qualifies the configuration for a longer comparison while the spread limits what the short screen alone can establish.

| Agenda adventure | Committed | Exact returns | Missed returns | Recorded rolls | Resolved requests | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 52/64 | 3 | 0 | 8 | 8 | 66 | 81,489 | 9,459 | 1,858 ms | 2,256 ms | 94.3 s |
| Maritime soundings | 53/64 | 4 | 0 | 3 | 7 | 55 | 70,822 | 9,568 | 1,961 ms | 2,631 ms | 91.8 s |

The long run recorded 15 resolved requests with the original renderer. It committed 105 of 128 turns versus 112 for the control and used 41 agenda-planning calls. All 23 rejected turns were direct questions or negotiations with present NPCs. Nineteen proposed additional entities, two proposed incompatible operations, and two proposed events outside the exploration contract. This one run supplies evidence for keeping the experiment off by default. The agendas gave the player reasons to operate local fixtures. The office repeatedly used stamps, override switches, and toner. The maritime run gave the player more varied terrain, from a driftwood maze to a kiln, while reusing ledge descriptions and sluice or pressure controls. The transcript review puts repetition avoidance at 2/5 and 3/5, respectively. The default 9B configuration remains in place. The raw report is `chaos-diverse-agenda-1.trx`.

The prototype now names the exact fixture operation in urgency and completion notices. An NPC's motivation can explain an outstanding request. Completing it establishes the activation alone. The live harness now counts persisted stage transitions instead of matching narration.

The Release solution rerun passed 875 tests with 11 live checks skipped. The scripted desktop Chromium demonstration passed both ruleset pinning and two-player interaction, then recovered the shared state in a fresh dashboard process. The broader dashboard failures are recorded separately in the [original browser baseline](TEST-BASELINE.md).

### Separate presentation candidate plan

The last candidate tests whether a narrow presentation contract improves scene texture and repairs the dialogue failure seen in the long control. The engine validates the structured plan, then can request a separate sensory beat based on that plan. The turn includes the beat only if the host commits the proposed encounter or arrival. Dialogue uses a prose-only model response for the named resident and the host decides whether the player earns that response. It cannot add any entity.

Use the same Qwen 9B profile for both stages of the initial comparison, with both the agenda and memory flags off. Narration may be configured separately. The short gate is all six mechanical scenarios passing and at least four generated beats visibly fitting the accepted plan or resident, with no inaccurate state claims. Expect one additional call for an eligible discovery, and one total model call for a conversation. Reject results that duplicate the underlying description or present checks, inventory, rewards, or an uncommitted success as prose. Compare the two fixed long adventures after the short gate and retain the individual mechanical outcomes, model costs, and anonymized transcripts.

The short presentation run passed 6/6 mechanically and presented four validation-compatible scene beats. A blocked entry stayed in the original location and showed only the engine result. The voice remained heavily focused on forms, signatures and toner. The run used five proposal calls and five presentation calls. One of the proposed beats was unused because the entrance was blocked.

| Separate presentation adventure | Committed | Exact returns | Missed returns | Recorded rolls | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 62/64 | 4 | 0 | 8 | 60 | 51,819 | 7,674 | 815 ms | 2,088 ms | 75.2 s |
| Maritime soundings | 64/64 | 2 | 0 | 13 | 68 | 57,123 | 8,590 | 836 ms | 2,127 ms | 83.7 s |

The prose-only NPC calls eliminated the long control's invalid dialogue proposals. The separate prose also described the player pressing a button during a listening action and invented an exception to the maritime rule about water. The new scenes still repeated paperwork obstacles and several variations of the same shoreline location. The mechanical commit rate improved from 112/128 to 126/128. The longer run failed the grounding and repetition gates, so the candidate was removed. The source snapshot is retained in the repository root's ignored `TestResults/chaos-presentation-v1-source` directory. The short report and `chaos-diverse-presentation-1.trx` remain with the integration test reports.

### Scoped dialogue selection

At `ac29100`, start with scoped conversation as its own experiment. The model chooses a delivery and one relevant detail from what the present NPC can share. The host supplies that detail from reviewed evidence or the observed scene and applies the normal conversation check before revealing it. The model returns no prose or world operations. The prediction is that this recovers at least half of the long control's sixteen rejected turns. The earlier free-prose experiment makes that size of gain plausible. Its invented facts make it unsuitable as a control.

Use a scripted model with a real campaign database first. Exercise both knowledge grants, revocation during a turn, invented choices, irrelevant questions, and unchanged mechanical state. For each live comparison hold the provider, model, turn policy, and two adventures fixed, with memory and agendas off. Measure the unchanged long control's variation before judging a gain. Keep the candidate off if it leaks a fact, promises an unsupported consequence, or routinely gives irrelevant answers. Report any gain in accepted dialogue separately from repetition across the whole adventure.

Three local long controls committed 112, 115, and 111 of 128 turns. They rejected 13, 10, and 16 direct conversations, respectively. The remaining local repeats were stopped when the playtest moved to Codex OAuth. Keep these results as historical comparisons. Measure a matched Luna control before attributing an outcome change to scoped dialogue.

Compare the next three mechanisms as separate opt-in configurations against an unchanged control. Test the pacing director first, persistent threads and NPC agendas second, then a mechanically validated proposal followed by a separate presentation step. Preserve existing state and baseline sampling for each comparison. Develop on the short proposal panel and reserve the longer paired transcripts for the continuation check. Keep the turn lists and adjudication rules fixed across the comparison.

Score paired transcripts under anonymous IDs across creativity, coherence, player agency, campaign voice, repetition, and continuity. For repetition, mark a recurrence as a callback when it changes a decision, reveals a consequence, or develops an established person or thread. Count recycled pressures, gags, and resolutions without new consequences as repetition. A 4/5 requires distinct pressures across the adventure with occasional justified callbacks. Record invalid proposals, model calls, latency, and tokens independently. Use 4/5 without a mechanical regression as the qualitative target. The 50-turn control by itself cannot establish that result.

Track experiment outcomes in the [ledger](chaos-theory/ledger.csv) and the current judgment in [Beliefs](chaos-theory/BELIEFS.md).

## Reproduce a local comparison

With the 9B baseline served by LM Studio on loopback and Docker running, set the original schema and memory settings. Keep the TRX reports in a private workspace. The agenda flag defaults off.

```powershell
$env:GAE_UNCHARTED_LIVE_ENDPOINT = 'http://127.0.0.1:1235/v1/chat/completions'
$env:GAE_UNCHARTED_LIVE_MODEL = 'dungeon-speaks-qwen9b'
$env:GAE_UNCHARTED_LIVE_REASONING = 'none'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_MEMORY = 'false'
$env:GAE_UNCHARTED_LIVE_AGENDAS = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsTwoDiverseLongAdventures --logger 'trx;LogFileName=chaos-agendas.trx'
```

Set the agenda flag to false for the control. Use `RunsNpcAgendaDevelopmentPanel` with the flag enabled for the agenda screen. To compare longer runs, pass their report paths to `scripts/export-chaos-transcripts.ps1 -Reports` and set `-Destination` to a fresh directory. Share the resulting `transcripts` subdirectory. Keep `review-key.csv` in the parent directory until reviewers have recorded their scores.

Pass the same report paths to `scripts/measure-chaos-adventures.ps1 -Reports` for command outcomes, return paths, model latency, and token usage. The script checks that each campaign logged all 64 planned commands and leaves token totals blank when the provider omitted usage.

For the scoped dialogue comparison, keep the agenda flag false and set `GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE` to `true` for the candidate and `false` for its control. The application option is `FirstContact__Uncharted__GroundedDialogue` and defaults to false. The model is separately configurable under `FirstContact__Models__Narration`.

### Codex OAuth and Luna

The OAuth smoke test uses the signed-in Codex CLI with `gpt-5.6-luna` at `xhigh`. It uses only the original Soundings of Arum fixture and starts disposable PostgreSQL. Run it on the host that has the ChatGPT sign-in.

```powershell
codex login status
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_MEMORY = 'false'
$env:GAE_UNCHARTED_LIVE_AGENDAS = 'false'
$env:GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsCodexOAuthAdventureSmoke
```

An app deployment can set `FirstContact__Model__Provider` to `CodexCli` and configure the model name and effort through the existing model keys. Codex runs in an isolated temporary directory with the response schema, sends the prompt through its signed-in CLI, and records provider-reported token counts. The deployment requires both `FirstContact__Model__AllowRemote` and `FirstContact__Library__AllowRemoteSourceText` for sources authorized for remote processing.

The first run generated a room and requested an NPC detail. The persuasion roll kept the reply private. A second run fixed the game roll and left both model calls live. Luna generated the Brass Gauge Register Room, and the harbor clerk shared the approved fact that water never runs uphill. The scene and entities were unchanged by the conversation. The two provider calls took 11.7 and 5.5 seconds and consumed 27,442 input and 560 output tokens. The raw result is `chaos-codex-luna-xhigh-smoke-2.trx`. This verifies OAuth, schema enforcement, world generation and an eligible reply. The long-form quality target remains open.

The default Release regression run passed 879 tests with 12 opt-in live checks skipped. It covered permission checks for remote requests, both player and NPC knowledge grants, revocation during a reply, and the shared location's unchanged state.

### Frozen long-adventure Luna control

The first long Codex OAuth run used `fca3ca3` with Luna at `xhigh` and scoped dialogue, agendas, and narrative memory disabled. It ran the original 64 planned turns per campaign with the same scripted setting evidence as the earlier Qwen control. One run establishes transport behavior and gives a first quality sample.

| Adventure | Accepted | Blocked | Blocked by combat | Rejected | Exact returns | Missed returns | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 60/64 | 35 | 25 | 4 | 0 | 2 | 18 | 258,184 | 14,620 | 15.9 s | 32.0 s | 5m 27s |
| Maritime soundings | 62/64 | 10 | 0 | 2 | 6 | 0 | 41 | 594,190 | 32,130 | 15.8 s | 25.4 s | 12m 5s |

The 59 provider calls used 852,374 input and 46,750 output tokens. All six HTTP rejections involved incompatible proposal fields. Of the 122 accepted commands, 77 produced an outcome other than blocked. The first Qwen run had 112 accepted commands and 74 outcomes other than blocked. These are descriptive samples from different model profiles. The frozen office script tried to continue exploring while fights were active. Its only direct NPC question was also blocked by combat. No direct NPC questions were attempted in the maritime adventure, so this run does not establish dialogue reliability.

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 3/5 | 3/5 | 2/5 | 4/5 | 2/5 | 2/5 |
| Maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 3/5 | 4/5 |

The office sometimes linked an obstacle to the route. The unused ramp required working a local release, and the jack had a clerk that invoiced its supports. Later play revisited paperwork audits and insect fights while movement was interrupted. In the maritime run, maker's marks and a recurring three-cut tally linked prior discoveries to the storage cove and kiln. A fourth mark eventually suggested a different repair crew. The quiet atmosphere and geography held together, while many unrelated searches returned a similar old repair and tally clue. The repetition target remains open.

The raw report is `chaos-codex-luna-xhigh-long-control-1.trx`. The four anonymous transcripts pair this result with the earlier Qwen control, and the mapping remains in the private review key.

With the OAuth settings above, use the following for the frozen control. Use `RunsTwoCombatAwareAdventures` as the test filter and a distinct report name for the revised panel.

```powershell
$env:GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE = 'false'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsTwoDiverseLongAdventures --logger 'trx;LogFileName=chaos-luna-control.trx'
```

### Combat-aware comparison panel

The fixed long-adventure script made one attack per leg and then went back to exploration, even if the fight was still active. Preserve that script for the existing control. The combat-aware panel keeps the original 64 planned beats per campaign and follows a fight with up to four additional attack or retreat attempts. It chooses an open retreat when the explorer has one-third of their health or less, or on the final allowed response. If the explorer is down, it records a separate recovery action. Recovery commands and their outcomes are reported alongside the planned beats. A committed command that was blocked and a rejected command are counted separately.

Use the original fixed result to measure how much carry-over combat distorted the office run. Treat the new panel as a separate measurement and use the same combat policy for each model configuration compared on it.

`RunsTwoCombatAwareAdventures` passed with the scripted model and the real combat resolver. Each campaign recorded 64 planned commands. The office used 12 additional combat actions and the maritime campaign used 11. Both ended with zero unresolved fights and zero missed returns. Each recorded 17 blocked planned turns. The transcript export kept all 128 planned turns and 23 added actions, and still accepted the original fixed reports. The same Debug build passed 879 regression tests with 13 gated live tests skipped.

| Luna xhigh reference | Accepted planned | Blocked planned | Rejected planned | Recovery actions | Exact returns | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 54/64 | 9 | 10 | 10 | 7 | 33 | 476,135 | 24,402 | 15.7 s | 24.7 s | 9m 22s |
| Maritime soundings | 62/64 | 10 | 2 | 2 | 6 | 41 | 584,080 | 26,471 | 15.5 s | 20.3 s | 10m 38s |

This first live run of the revised panel used `e63b1f3` with the same Luna profile and creative flags as the frozen control. All twelve recovery actions were accepted. No planned turns were blocked by ongoing combat, and both stories had zero missed returns and zero unresolved fights. There were 97 accepted planned turns with an outcome other than blocked. Eight direct office conversations were attempted. Every one proposed additional entities and was rejected by the dialogue contract. The maritime story offered no direct conversation attempt. The raw report is `chaos-codex-luna-xhigh-combat-aware-control-1.trx`.

The office gained usable routes and return paths, including a real release on the maintenance ramp and a service ladder in the empty-shelf hoist gallery. It still cycled through auditors, stamped forms, and authorization barriers. The maritime run connected the cedar datum track, a capped box, and the kiln by following old repairs. Similar marks and clues recurred often. The assistant transcript review again rated repetition avoidance 2/5 for the office and 3/5 for maritime. These two runs establish the effect of combat on the measurement and supply examples for a focused conversation comparison. A repeated matched sample is needed to estimate quality variation.

### Matched NPC questions

The eight legacy conversation rejections revealed that turning narrative memory off also removed the player's question from the model input. The repaired legacy contract carries the topic and limits the entity list to zero. The encounter palette long comparison uses the original build and preserves the matched control's dialogue behavior. The repaired narrative reply and scoped selection use a separate panel.

The short dialogue panel uses the same original public maritime source, a scripted room and resident, and a fixed successful negotiation roll in both arms. Ask four identical questions. Cover a reviewed setting constraint, the current state of an operable fixture, an observed clue, and an unsupported premise. Keep Luna xhigh, source eligibility and mechanics fixed. Expect the scoped arm to complete at least three of the four question-specific behaviors with no scene changes or new entities. Record all responses, the model calls, and their token usage. This is a development gate on observable dialogue behavior.

With the OAuth environment above, run both dialogue arms together.

```powershell
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_DIALOGUE_COMPARISON = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesScopedDialogueOnMatchedQuestions --logger 'trx;LogFileName=chaos-luna-dialogue-matched.trx'
```

| Luna xhigh reply path | Accepted | Behaviors confirmed by response review | Calls | Input tokens | Output tokens | Model p50 | Model p95 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Repaired legacy proposal | 4/4 | 4/4 | 4 | 57,009 | 1,531 | 10.5 s | 11.9 s |
| Scoped detail selection | 4/4 | 4/4 | 4 | 54,069 | 422 | 5.5 s | 7.1 s |

Both paths preserved the place, scene version, and entity state in every case. Each answered the rule, correctly identified the bypass as inactive, explained the tide plate, and declined to locate the invented Crown Mace. The raw legacy score is 3/4 because the first phrase matcher missed “does not know.” The recorded reply explicitly declined, and the matcher now accepts the uncontracted wording. Legacy replies were more expressive and sometimes added speculative asides. The scoped replies used only the available detail and a fixed delivery, cutting median model latency by 48% and output tokens by 72%. Four questions in one scene verify this development gate. Keep scoped dialogue opt-in while its relevance and character voice are evaluated in longer play. The raw report is `chaos-codex-luna-xhigh-dialogue-matched-1.trx`.

The final Debug solution run passed 886 tests with 15 opt-in or unavailable-backend tests skipped. The scripted Chromium demonstration verified the shared scene and recovered it after restarting the dashboard. [Existing browser baseline](TEST-BASELINE.md)

### Playable encounter palette

The frozen Luna control produced one eligible NPC question across both adventures and repeated old repair clues in the maritime setting. The earlier direction-only palette changed two of five scene pressures. This candidate uses one playable focus for a neutral, undiscovered route. The proposal can create a resident to talk to, a fixture to operate, a clue to inspect, a quiet passage, or a creature with a way to retreat. A typed response limits newly generated entities to the chosen role. Requests with objective cues, known routes, and local actions keep their existing contract.

Rotate the palette using only discovered places visible in the current audience. Save the focus with the place when its committed entities and access actually support it. Existing location identity, mechanics, and canon validation still apply, including when a proposal produces a connection, obstacle, or empty result. The prediction is four of five distinct opportunities become available through normal gameplay in a fixed development pilot. Its five route prompts are distinct from the long-adventure routes. Run the pilot with the same Codex OAuth Luna xhigh profile and no extra model call per proposal. Treat it as a delivery gate. Judge repetition, agency, and mechanical validity from the longer matched campaign transcripts.

Enable the app experiment with `FirstContact__Uncharted__EncounterDirector=true`. The default order is resident, mechanism, discovery, quiet, and hazard. Set numbered `FirstContact__Uncharted__EncounterPalette` entries to choose the enabled focuses and their initial priority. The detector balances among the player's last twelve discovered places in the relevant public or private area. Re-entering one of those places keeps its existing focus.

With the OAuth test settings above, turn off the agenda and dialogue experiments and run the palette pilot.

```powershell
$env:GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE = 'false'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsEncounterPalettePilot --logger 'trx;LogFileName=chaos-luna-palette-pilot.trx'
```

The first Luna xhigh pilot delivered all five playable opportunities. Mara Venn could be approached beneath the beacon. The brass tide gauge could be activated in the dunes, and the copper datum plate could be inspected beside the chart house. The route by the dry-net racks was unoccupied, and the player could retreat from the cormorant at the dismantled pier. All five routes were reached. The five model calls used 70,676 input and 2,829 output tokens in 68.6 seconds of provider time. The raw report is `chaos-codex-luna-xhigh-playable-palette-1.trx`.

The first pilot clears the delivery gate. Similar tide repairs and maker's marks still appear in several descriptions. The 4/5 long-adventure repetition target remains open. The encounter director stays off by default while matched gameplay is evaluated.

The build used for the pilot passed 885 Release regression tests, with 14 opt-in live tests skipped. The default-off Chromium demonstration passed both the shared scene and restart scenarios.

### Long adventures with the encounter palette

The first long palette run used `64fbf77` with Codex OAuth and Luna xhigh. It kept the same combat-aware panel, native dice resolution, and model options as the control and enabled only the encounter director. The later legacy dialogue repair was absent in both builds.

| Adventure | Accepted planned | Blocked planned | Rejected planned | Recovery actions | Exact returns | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 57/64 | 11 | 7 | 8 | 8 | 36 | 515,488 | 26,507 | 16.0 s | 24.7 s | 10m 18s |
| Maritime soundings | 58/64 | 12 | 6 | 1 | 6 | 41 | 592,282 | 29,306 | 15.8 s | 24.6 s | 11m 32s |

Both campaigns delivered all five encounter types across six designated discoveries each. Both had zero missed returns, unfinished fights, or planned turns blocked by ongoing combat. The run produced 92 accepted planned turns with an outcome other than blocked, compared with 97 in the control. The 13 rejections included eight legacy dialogues that tried to add entities and five proposals with incompatible fields. The 77 calls used 1,107,770 input and 55,813 output tokens, increases of 4.5% and 9.7% over the control. The fixture chooses some later actions based on the available entities, so different discoveries can change what the player tries and how many model calls follow.

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Department dispatch | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 3/5 |
| Maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 3/5 | 4/5 |

The office let the player open the maintenance ramp, operate the equipment cabinet, and retreat from a courier fight. The stuck tea trolley and its invoice carried through to the appeals bench, where the clerk recognized the dispute. Throughout the rest of the script, new sounds and searches repeatedly revealed another auditor, permission form, or stamped liability. At sea, the matching kiln and mooring marks connected several visits, and the damaged fourth tally suggested what might have happened to an earlier crew. Across unrelated sites, listening still tended to reveal the same metal knock and evidence of an earlier repair. The canvas recovery sling was described as useful for an injured gull, but the attempted activation only inspected it. The palette delivered different encounter types without raising either repetition score to 4/5. Keep it off by default. These ratings are from one assistant-reviewed pair of adventures and await blind human review.

Repeat the candidate with the OAuth environment above, `GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE=false`, `GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR=true`, and the `RunsTwoCombatAwareAdventures` filter. Use the recorded commits to reproduce the original dialogue behavior. The original report is `chaos-codex-luna-xhigh-combat-aware-palette-1.trx`. The local review packet is under the ignored `TestResults/chaos-luna-palette-blind/transcripts` directory. It includes four anonymous transcripts with 64 planned turns each and separate recovery lines.

### Local exploration comparison

All seven office listening actions in the long palette run led to an encounter built around office procedure. All eight maritime listening actions led to a mechanical knock or tapping, often connected to an old repair. The generic proposal contract let sensory actions add an occupant, open a route, or stage an obstacle. Both campaign profiles also contained a single worked example that stayed in the input on every turn.

The candidate gives ordinary listening and reading a sensory contract grounded in the current place and its live state. It gives searches and explicit investigative questions a local contract that can reveal at most one relevant, usable lead. Keep the six campaign tone fields and omit the worked example on these local turns. Established movement, named interactions, and arbitrary attempts to discover passages still use the existing engine path. Observations commit the normal turn receipt and consult current state on a new request, so listening again after a fixture changes can produce a different answer.

The development comparison starts at `f1d4f57` with Codex OAuth Luna xhigh, the same model profile for both arms, and no additional model call per submitted investigation. Use identical scripted starting rooms and public original fixtures. Freeze five behaviors before running the panel. Observe an inactive fixture, observe that fixture after activation, read a visible clue, answer a specific local question, and discover a single usable fixture on an explicit search. Count a behavior only if the reply answers the request and the expected state is visible through the normal game endpoints. Prediction is four of five delivered in the candidate and at least two more than the unchanged arm, with moderate confidence. Verify no sensory scene writes or new routes, correct action replay and stale-scene handling, and an ordinary action on the discovered fixture. Ten live requests can identify conspicuous delivery failures. They cannot estimate a stable long-form score or a false-pass rate.

If the delivery gate passes, use the 64-command combat-aware panels with the route director held fixed in both arms. Record repetition independently of how many actions are accepted, count mechanically usable consequences, and retain the same 4/5 target in both settings. The legacy dialogue repair puts this comparison on a new build, so run a matched control on that build before drawing conclusions about whole-adventure outcomes.

| Luna xhigh local panel | Delivered | Calls | Input tokens | Output tokens | Model p50 | Model p95 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unchanged exploration | 0/5 | 5 | 71,254 | 3,323 | 15.1 s | 22.3 s |
| Local exploration | 4/5 | 5 | 70,134 | 1,474 | 8.0 s | 12.9 s |

The local path distinguished a silent bell from an active one, read the copper plate as written, and explained the dry floor using the capped outlet. The controls often supplied part of the answer and added an unsolicited entity in the same turn, such as the clerk who emerged from the plate. Both search replies missed the playable feature check. The candidate described a switch that the text said could be operated. The measured result did not establish that operation through the engine. The first report is `chaos-codex-luna-xhigh-local-exploration-1.trx`. The two scripted PostgreSQL cases separately verified rejection of an observation with an entity, exact turn replay, stale-scene rejection, repeat observation after activation, operation of a scripted feature, and normal passage discovery.

Enable the app option with `FirstContact__Uncharted__LocalExploration=true`. To run the five-case comparison through both arms, keep the OAuth settings above and set `GAE_UNCHARTED_LIVE_LOCAL_COMPARISON=true`, then use the `ComparesLocalExplorationInMatchedScenes` test filter.

For the long matched pair use the same Release build, Codex OAuth Luna xhigh, schema transport, narrative memory and agendas off, the route director on, and scoped dialogue on in both arms. Toggle only `GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION` when running `RunsTwoCombatAwareAdventures`. Limit this development comparison to one pair. Reserve repeated trials and a disjoint holdout for any claim of a stable quality gain.

### Long adventures with local exploration

Both arms used `d2ac179` and completed all 64 planned commands per setting. The report counts acceptance, blocks, validation rejections, fixture changes, and observed effects from the committed results. The dialogue column counts successful engine checks, whether or not the reply led to a new action.

| Arm and adventure | Accepted | Blocked | Rejected | Exact returns | Sensory observations | Fixture changes | Dialogue checks passed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 61/64 | 9 | 3 | 8 | 0/9 | 2 | 0/3 |
| Control, maritime soundings | 62/64 | 8 | 2 | 7 | 0/13 | 3 | 1/4 |
| Local, department dispatch | 63/64 | 16 | 1 | 4 | 11/11 | 2 | 3/8 |
| Local, maritime soundings | 63/64 | 12 | 1 | 6 | 14/14 | 1 | 1/2 |

The candidate cut validation rejections from five to two and kept all 25 sensory actions observational. Accepted outcomes other than blocked fell from 106 to 98, including the added observations. Both arms had zero missed returns and zero unfinished fights. The candidate took ten return routes and reassessed on six legs. The control took fifteen and reassessed once. Available destinations, proposals, and game rolls varied across one run per arm.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 34 | 483,143 | 22,921 | 15.9 s | 24.7 s | 9m 7s |
| Control, maritime soundings | 40 | 562,993 | 25,661 | 15.4 s | 23.0 s | 10m 20s |
| Local, department dispatch | 43 | 600,821 | 20,112 | 11.5 s | 23.6 s | 8m 48s |
| Local, maritime soundings | 41 | 578,461 | 18,535 | 11.6 s | 16.8 s | 8m 13s |

Across both settings, the candidate used 12.7% more input tokens and 20.5% fewer output tokens. Combined turn-loop time fell from 19m 27s to 17m 1s. Both the number and mix of model calls changed.

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 3/5 |
| Control, maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 3/5 | 4/5 |
| Local, department dispatch | 3/5 | 3/5 | 2/5 | 4/5 | 2/5 | 3/5 |
| Local, maritime soundings | 3/5 | 4/5 | 2/5 | 4/5 | 2/5 | 3/5 |

The office candidate found the missing clasp and let the explorer operate the Reclassification Stamp Console. Other inquiries fell back to permission, inspection tags, and empty corridors. The maritime candidate used the active Swinging Tide Marker and found an inspectable plate by the kiln. Much of its listening and reading recurred as quiet water or signs of old repair, with little to act on. In the control, the old mooring work sometimes developed into a distinct lead, such as following the old crews' splice marks through the storage cove. The candidate missed the 4/5 repetition target in both settings. Keep local exploration opt-in for players who want scene-bound observations. This pair supports that behavior and does not establish an improvement in long-form narrative variety.

The raw results are `chaos-codex-luna-xhigh-local-long-control-1.trx` and `chaos-codex-luna-xhigh-local-long-candidate-1.trx`. The local blind packet under `TestResults/chaos-luna-local-blind/transcripts` includes four verified transcripts of 64 planned turns each. Recovery actions have their own lines. The review key and provider logs are outside the shareable transcript directory.

The final Release suite passed 888 tests with 16 gated or unavailable-backend skips. Both Great Library Chromium cases also passed with the updated code and the original scripted model.

### A resident remembers who helped

With agendas and scoped dialogue enabled, the player who genuinely fulfills a request can receive a personal acknowledgment on a later visit. A second explorer sees the same shared resolution and receives no personal credit. Five focused PostgreSQL tests passed across the agenda and dialogue suites. They covered replay, a stale action, the second explorer toggling the fixture after fulfillment, that explorer's conversation, and the original helper's conversation after a fresh dashboard host opened the database. GM completion and earlier resolutions carry no player attribution. The change was developed in Debug outside the frozen long comparison, which keeps agendas off.

### Consequences that open a later route

The route palette generated occupants and fixtures, but describing an operable switch did not reliably give it a consequence. Scoped observations removed unwanted discoveries without adding new choices. The next candidate makes one optional side passage depend on a generated room's existing fixture, resident, or creature. The arrival proposal names the physical barrier, the local entity that controls access, and the generated place beyond it. The engine owns the blocked state and return route. The explorer can leave and revisit later, operate the fixture, explicitly negotiate passage with its resident, or defeat the creature if they choose to fight.

Use `0d4656d` as the comparison reference. Keep the same Codex OAuth Luna xhigh profile and original public setting material in both arms. Freeze four approaches in two different settings, with one arm receiving the optional passage contract. Count only side passages that are blocked first, open after the declared ordinary action, are traversable, and have a working return. The delivery gate is at least three of four in the candidate, at least two more than control, across at least two ways of opening access. Allow one model proposal per approach and no model call for an established passage. A small scripted PostgreSQL panel separately checks stale actions, shared state, persistence after restart, and the eligibility of undiscovered destinations for later proposals. This development test is sized to catch contract failures. The 4/5 long-adventure target still requires a fresh paired review with decisions that carry forward across visits.

After delivery, run `RunsTwoConsequentialAdventures` once per arm on the same build. Retain the 64-command panel in each setting and the combat recovery policy. At the first eligible side passage of each kind, attempt it while blocked, defer and revisit it, take the appropriate action, then explore what opened and verify the return. Keep the earlier decision beats when no side passage is visible. Run with memory, agendas, and local exploration off. Hold the route director and scoped dialogue on for both arms. Toggle only `GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES`. Count distinct side destinations that were reached and returned from, as well as fixture changes, dialogue checks and validation rejections. Review the four anonymized transcripts for agency, continuity and repetition. The candidate should reach and return from at least two side destinations per setting without new mechanical failures and reach the existing 4/5 repetition target. One pair can guide development and cannot establish a reproducible quality gain.

The scripted rehearsal committed all 128 commands and verified two side entries and returns per setting, with no missed returns or unfinished fights. The first live eight-request screen delivered two of four candidate passages versus zero of four control passages. Operating the Tide Winch opened the Counterweight Hatch, and negotiating with Release Clerk Morrow opened the Deferred Records Crawl. Two candidate replies described controlled access in ordinary prose without a usable side passage. One control was rejected by the existing operation validator. Both arms made four calls. The control used 55,689 input and 2,980 output tokens in 69.5 s of model time, and the candidate used 56,415 input and 3,577 output tokens in 78.7 s. The first candidate missed the delivery gate. The raw report is `chaos-codex-luna-xhigh-side-passages-1.trx`.

The second candidate revision makes it explicit that a named, controlled side route described in a new room must have a matching structured passage. It also asks the model to describe the destination as seen after entry. Keep the same eight requests and apply the original gate unchanged.

The second screen delivered three of four candidate passages versus zero of four control passages, with one fixture and two negotiated openings. The revised room descriptions depicted what the explorer saw after entry. The watch landing still omitted its side passage. The control used 55,689 input and 2,650 output tokens in 62.9 s of model time. The candidate used 56,499 input and 4,420 output tokens in 94.6 s. Both used four proposals with no model call during the gated interactions. The raw report is `chaos-codex-luna-xhigh-side-passages-2.trx`.

Enable the experiment with `FirstContact__Uncharted__ConsequentialPassages=true`. For a disposable dashboard demonstration with scripted model output, run from the repository root.

```powershell
$env:FirstContact__Uncharted__ConsequentialPassages = 'true'
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted
```

The demo opens the Air Intake Crawlway from the routes panel, takes the second explorer through it, and restores its open state after a dashboard restart. To reproduce the live development screen, use the Codex OAuth settings above, set `GAE_UNCHARTED_LIVE_SIDE_PASSAGE_COMPARISON=true`, and use the `ComparesSidePassagesThatOpenAfterAnActionAndReturnVisit` test filter.

Both Chromium scenarios passed with the feature enabled and with the default settings. The full Debug regression suite passed 892 tests with 18 gated or unavailable-backend skips.

### Matched long adventures with side passages

The control and candidate each attempted 64 planned commands in both settings. The candidate delivered zero side passages in both adventures. Exact returns had no failures, and both arms ended with no unfinished fights. The candidate committed 106 commands with an outcome other than blocked, compared with 104 in the control, and rejected six proposals compared with five.

| Arm and adventure | Accepted | Blocked | Rejected | Exact returns | Side entries and returns | Fixture changes | Dialogue checks passed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 63/64 | 10 | 1 | 8 | 0 | 4 | 2/4 |
| Control, maritime soundings | 60/64 | 9 | 4 | 5 | 0 | 1 | 0/2 |
| Side passages, department dispatch | 62/64 | 8 | 2 | 7 | 0 | 2 | 3/4 |
| Side passages, maritime soundings | 60/64 | 8 | 4 | 5 | 0 | 4 | 1/2 |

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 34 | 478,808 | 21,302 | 15.2 s | 23.6 s | 8m 44s |
| Control, maritime soundings | 43 | 600,133 | 28,929 | 15.7 s | 20.4 s | 11m 28s |
| Side passages, department dispatch | 36 | 508,910 | 24,590 | 15.8 s | 25.7 s | 9m 33s |
| Side passages, maritime soundings | 39 | 557,249 | 29,618 | 16.6 s | 25.7 s | 11m 26s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 4/5 | 3/5 | 3/5 | 5/5 | 2/5 | 3/5 |
| Control, maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 3/5 | 4/5 |
| Side passages, department dispatch | 4/5 | 3/5 | 3/5 | 5/5 | 2/5 | 3/5 |
| Side passages, maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 3/5 | 4/5 |

The office candidate had a memorable form that billed for altitude, but its inspections repeatedly yielded forms, auditors, trapped trolleys, and requests for a witness. The form pointing to an unlisted service hatch described a route that never appeared as a side passage. The maritime candidate tied the blue cord to the tide gauge and the kiln crew’s handline, and it supplied more operable fixtures. Most listening actions still led to a tap or knock from a loose fitting, an old repair, or an animal at one. The control showed a similar pattern of marks and repairs. The ordinary travel requests did not reproduce the short panel's explicitly sought gated routes. This single matched pair missed both the delivery and repetition targets. The passage flag stays opt-in.

The raw results are `chaos-codex-luna-xhigh-side-long-control-1.trx` and `chaos-codex-luna-xhigh-side-long-candidate-1.trx`. The local review directory `TestResults/chaos-luna-side-blind/transcripts` has four anonymized transcripts, each with 64 planned turns and separately labeled recovery. The arm mapping stays in a separate local file.

From the repository root, use the OAuth environment in the [smoke test](#codex-oauth-and-luna) and hold the other options fixed for both runs. The unmodified benchmark build is `536c02a`.

```powershell
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
dotnet build tests/GAE.Integration.Tests -c Release
if ($LASTEXITCODE) { throw 'The benchmark build failed.' }
foreach ($enabled in @('false', 'true')) {
    $env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = $enabled
    dotnet test tests/GAE.Integration.Tests -c Release --no-build `
        --filter 'FullyQualifiedName~RunsTwoConsequentialAdventures' `
        --logger "trx;LogFileName=chaos-side-$stamp-$enabled.trx"
    if ($LASTEXITCODE) { throw "The benchmark with side passages=$enabled failed." }
}
```

### Evidence a resident can corroborate

The office and maritime runs frequently generated objects that an explorer could inspect and then forget. Test whether a found object can support a later conversation in an existing place. A search may offer one follow-up involving a real object and a resident the explorer has already met. The explorer can finish the search, return through the ordinary graph, and present the clue to that resident. The resulting interpretation belongs to campaign play history. The proposal cannot alter rules, import canon, move anyone, or add a destination.

Use `7a442d1` as the reference. Rehearse successful presentation, an unknown clue, expiry of the observed scene, another player's attempt, and persistence on PostgreSQL with scripted proposals. The pilot uses original settings, four distinct local searches and the same Codex OAuth Luna xhigh profile in both arms. Keep the prior location, resident, and ordinary return path scripted and identical in each pair. Count a case only when a player discovers the clue through a recorded action and can obtain a concrete interpretation from the known resident after returning. Predict at least three deliveries in four candidate cases and zero in the control, with moderate confidence in the development panel. Limit the comparison to eight model proposals. This gate can distinguish absent from frequently delivered follow-ups. It cannot establish a stable delivery rate or a long-form repetition score. Keep the feature off by default through this evaluation.

| Run and arm | Follow-ups confirmed | Input tokens | Output tokens | Median model time | Total model time |
| --- | ---: | ---: | ---: | ---: | ---: |
| First control | 0/4 | 56,368 | 2,094 | 13.0 s | 55.0 s |
| First candidate | 4/4 | 53,123 | 2,827 | 16.7 s | 67.1 s |
| Repeat control | 0/4 | 52,176 | 2,138 | 13.0 s | 53.1 s |
| Repeat candidate | 4/4 | 57,321 | 2,712 | 15.7 s | 62.9 s |

Both passes used four model proposals per arm. Returning and presenting a clue used normal engine operations without model calls. The resident interpreted a sideways dispatch mark as a routing change, a backwards witness number as evidence of an outdoor hearing, paired gauge notches as a record of overtopped steps, and clay thumbprints as a link to the last kiln load. Each interpretation connected an object to knowledge supplied by that resident in the scripted setup. The first control rejected one proposal for incompatible fields. Both candidate runs delivered all four and avoided scene moves during the search or the interpretation. The sample tests the follow-up mechanic with existing residents and evidence already in place. Longer play still needs to establish whether such callbacks outlast familiar story beats.

The raw model comparisons are `gae-clue-codex-luna-xhigh-1.trx` and `gae-clue-codex-luna-xhigh-2.trx`. The scripted tests checked a second player's discovery, concurrent confirmation, the action receipt, forged IDs, a separate campaign, and a resumed Discord DM on a simulated gateway. With the feature on, Chromium found a dispatch docket, presented it to the resident, and recovered the confirmed clue after restart. Both Chromium scenarios also passed with the feature off. The full Release suite passed 900 tests with 19 gated or unavailable-backend skips.

Run the paired comparison with the [OAuth environment](#codex-oauth-and-luna), including the model, reasoning effort, and authorized remote source processing. Each run alternates the order of the arms across the four searches.

```powershell
$env:GAE_UNCHARTED_LIVE_CLUE_COMPARISON = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter 'FullyQualifiedName~ComparesCluesThatCanBeShownToAKnownResident'
```

To demonstrate discovery, presentation, and recovery on the dashboard with the original scripted setting, enable `FirstContact__Uncharted__ClueFollowUps` and run the existing browser launcher.

```powershell
$env:FirstContact__Uncharted__ClueFollowUps = 'true'
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted
```

### Long adventures with clue follow-ups

Use `2508c2f` as the product reference. Run the same 64 planned commands in each of the department and maritime settings on a single build. All rooms and residents come from ordinary generation. Use Codex OAuth Luna xhigh in both arms, with the route director and scoped dialogue on and memory, agendas, local exploration, and side passages off. Toggle only clue follow-ups. Preserve the combat recovery policy. After a leg's ordinary return or reassessment, the explorer may act on an open clue if the resident is within two known, open edges and the explorer can return by known, open edges. Pursue at most three distinct clues per adventure. Keep these detours separate from the 64 planned commands and from fight recovery. A detour must use the discovered graph and confirmed clue action without adding a model call. Count interpretations and exact returns from those detours separately.

Predict at least two distinct clues discovered, confirmed and returned from in each candidate adventure, with none in the control. The short paired runs make delivery plausible, while the earlier long side-passage result shows why the ordinary-play check is necessary. The comparison must also preserve mechanical correctness and reach the original 4/5 repetition target in both settings. Review the four anonymous transcripts with the same six-dimension rubric. This development pair can show whether the feature surfaces and whether the scores warrant further testing. It cannot establish a reproducible improvement in long-form quality.

The scripted PostgreSQL rehearsal attempted all 128 planned turns. Both settings found seven clues, confirmed three, and returned after all three in nine additional commands per setting. For the live comparison, start with the [OAuth environment](#codex-oauth-and-luna) and run the following with Docker running. The first comparison ran the candidate first.

```powershell
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = 'false'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
dotnet build tests/GAE.Integration.Tests -c Release
if ($LASTEXITCODE) { throw 'The benchmark build failed.' }
foreach ($enabled in @('true', 'false')) {
    $env:GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS = $enabled
    dotnet test tests/GAE.Integration.Tests -c Release --no-build `
        --filter 'FullyQualifiedName~RunsTwoClueAdventures' `
        --logger "trx;LogFileName=chaos-clues-$stamp-$enabled.trx"
    if ($LASTEXITCODE) { throw "The benchmark with clues=$enabled failed." }
}
```

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact planned returns | Clues found / confirmed / returned from | Detour commands |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 62/64 | 11 | 2 | 6 | 0 / 0 / 0 | 0 |
| Control, maritime soundings | 64/64 | 9 | 0 | 6 | 0 / 0 / 0 | 0 |
| Clues, department dispatch | 58/64 | 10 | 6 | 7 | 6 / 3 / 3 | 9 |
| Clues, maritime soundings | 63/64 | 12 | 1 | 3 | 7 / 1 / 1 | 3 |

All 12 detour commands worked through existing passages and the recorded clue action, with no model calls during detours. Both arms recorded zero missed returns and unfinished fights. On the 128 planned commands, accepted outcomes other than blocked fell from 106 to 99, and validation rejections rose from two to seven. Fixture changes rose from three to five. The candidate met the delivery threshold in the office. It fell short at sea, where all seven clues pointed to Mara Venn by the lower moorings and the explorer moved beyond the tested return routes after the first follow-up.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 37 | 523,726 | 24,187 | 16.0 s | 25.6 s | 9m 47s |
| Control, maritime soundings | 39 | 557,527 | 25,496 | 15.1 s | 25.8 s | 10m 9s |
| Clues, department dispatch | 35 | 493,963 | 26,698 | 16.5 s | 26.4 s | 10m 28s |
| Clues, maritime soundings | 45 | 653,433 | 31,958 | 15.8 s | 23.2 s | 12m 36s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 4/5 | 3/5 | 3/5 | 5/5 | 2/5 | 3/5 |
| Control, maritime soundings | 3/5 | 3/5 | 3/5 | 4/5 | 3/5 | 4/5 |
| Clues, department dispatch | 4/5 | 3/5 | 4/5 | 5/5 | 3/5 | 4/5 |
| Clues, maritime soundings | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 3/5 |

The office control had a bench that appealed its own rear surface. Many later scenes returned to forms, witnesses, and unpaid liabilities. The candidate connected its hoist plate, arrival board, and misplaced place setting to Mervin. The board referred to the earlier consultation, and the place setting turned out to be an office transfer. These were usable callbacks amid recurring audits. At sea, both arms relied on loose fittings, metal knocks, initials, and evidence of old repairs. The control also introduced an injured gull tangled in a pulley line and a disused signal hearth. The candidate's early mooring tag gave one reason to return, while the subsequent clues repeatedly led back to the same person. Neither adventure reached 4/5. Keep the feature opt-in and measure whether the resident choices give explorers more reachable leads and distinct consequences before spending another long comparison.

The raw reports are `chaos-luna-xhigh-clue-long-candidate-1.trx` and `chaos-luna-xhigh-clue-long-control-1.trx`. The local review packet at `TestResults/chaos-luna-clue-blind/transcripts` contains four anonymized transcripts. Each has 64 planned commands, with recovery and clue detours on separately labeled lines. The arm mapping is outside the transcript directory.

The final Release suite passed 903 tests with 20 gated or unavailable-backend skips. NuGet reported zero vulnerable direct or transitive dependencies across the solution.

### Reachable clue follow-ups

The last maritime run pointed all seven clues to one known surveyor even as the expedition left her part of the map. Use `ebb3cdb` as the comparison reference. Test a route-aware version of clue follow-ups. The host supplies residents reachable through already visited, currently traversable routes in both directions. Use the number of clues an explorer already has with a resident and the route distance to order otherwise eligible residents. The dashboard and Discord can show the next known passage toward the chosen resident. Players still choose and take each step through the ordinary turn endpoint.

Compare four ordinary searches in two original settings, with clue follow-ups on in both arms and route guidance enabled in the candidate. Give each search two established residents with useful expertise, one behind a closed route at search time. Record whether the model chooses a resident the player can reach and consult, then verify the ordinary return. Predict at least three completed follow-ups in the candidate with no stranded or invalid recipients, and at least two fewer stranded leads than the control if the first behavior check reveals that many. Keep the first comparison to eight Codex OAuth Luna xhigh requests. This checks reachability and whether the consultation still reveals something. The original 4/5 requirement still depends on separate longer adventures and their mechanical results.

The first pilot completed all four consultations in both arms. Every control search also picked the reachable witness. The detours ran without model calls. The four control proposals used 57,969 input tokens and 2,640 output tokens in 62.4 seconds of model time. The four route-aware proposals used 53,588 input tokens and 3,345 output tokens in 75.0 seconds. The short panel verified the new contract and directions. It gave no evidence of fewer stranded clues. The raw result is `gae-clue-routes-luna-xhigh-1.trx`.

The PostgreSQL tests also covered a closed route, an unlocked control, player-scoped discoveries, and a gate that closed while the model was producing a clue. The latter saved the found object and kept the unreachable follow-up out of the journal. Both Chromium scenarios passed with route awareness on and off, including use of the passage button and recovery of the confirmed clue after restarting the dashboard.

For the pilot, use the [OAuth environment](#codex-oauth-and-luna), then run `dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesReachableClueFollowUps` with `GAE_UNCHARTED_LIVE_CLUE_ROUTE_COMPARISON=true`. To play through the scripted Chromium demonstration, enable both `FirstContact__Uncharted__ClueFollowUps` and `FirstContact__Uncharted__RouteAwareClues` and run `pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted`.

### Long adventures with route-aware clues

Run the existing 64 planned commands per setting with clue follow-ups enabled in both arms. Hold Codex OAuth Luna xhigh, the route director, scoped dialogue, and combat recovery fixed. Toggle only route awareness. Use the same travel policy in both arms. Follow up on at most three distinct clues per setting after the normal leg ends. Use up to four previously discovered, traversable passages in either direction, including controls that have already opened. Record detours separately and verify that each uses existing engine actions without a model call. Retain the four anonymous transcripts.

Expect at least two interpretations with successful return trips in each candidate setting. Check whether more leads can actually be used than in the control without more rejected planned commands, missed returns, or unfinished fights. Score the same narrative dimensions and retain the 4/5 repetition target. Run one pair to see what happens in ordinary play before planning any repeat or promotion. The candidate and control use the same additional travel budget. Treat the earlier two-edge comparison as historical evidence.

Fresh scripted campaigns verified all 128 planned commands and three complete detours per setting under both travel policies. To reproduce the live comparison, start with the [OAuth environment](#codex-oauth-and-luna), then run these commands from the repository root with Docker running. Build once for both arms.

```powershell
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = 'false'
$env:GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS = 'true'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
dotnet build tests/GAE.Integration.Tests -c Release
if ($LASTEXITCODE) { throw 'The benchmark build failed.' }
foreach ($enabled in @('false', 'true')) {
    $env:GAE_UNCHARTED_LIVE_CLUE_ROUTE_AWARE = $enabled
    dotnet test tests/GAE.Integration.Tests -c Release --no-build `
        --filter 'FullyQualifiedName~RunsTwoReachableClueAdventures' `
        --logger "trx;LogFileName=chaos-reachable-clues-$stamp-$enabled.trx"
    if ($LASTEXITCODE) { throw "The benchmark with route awareness=$enabled failed." }
}
```

The first live pair ran against the build at `e7680ce`. Both reports recorded the same four-passage limit and unlocked-control routing. The control ran first.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact planned returns | Clues found / confirmed / returned from | Detour commands |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 61/64 | 9 | 3 | 8 | 5 / 3 / 3 | 9 |
| Control, maritime soundings | 63/64 | 10 | 1 | 6 | 6 / 3 / 3 | 9 |
| Route-aware, department dispatch | 60/64 | 10 | 4 | 8 | 5 / 3 / 3 | 9 |
| Route-aware, maritime soundings | 58/64 | 11 | 6 | 7 | 1 / 1 / 1 | 3 |

The office matched three confirmations, while the candidate coast found and confirmed one clue. The control reached its detour cap in both settings. All 30 detour commands succeeded through regular engine actions without model calls. Both arms recorded zero missed returns and unfinished fights. Accepted planned outcomes other than blocked fell from 105 to 97, and validation rejections rose from four to ten. The candidate rejections included four attempts to use an existing object as a new clue, four incompatible field combinations, and two attempts to change an established entity's kind. Different generated paths and rejected proposals prevent attributing the candidate's lower clue count solely to route filtering.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 34 | 469,864 | 25,372 | 16.1 s | 32.4 s | 9m 51s |
| Control, maritime soundings | 40 | 572,545 | 28,582 | 15.8 s | 25.7 s | 11m 7s |
| Route-aware, department dispatch | 34 | 487,245 | 26,038 | 16.3 s | 29.3 s | 9m 59s |
| Route-aware, maritime soundings | 40 | 571,217 | 32,931 | 16.7 s | 26.5 s | 12m 32s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 4/5 | 3/5 | 4/5 | 5/5 | 2/5 | 4/5 |
| Control, maritime soundings | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Route-aware, department dispatch | 4/5 | 3/5 | 3/5 | 5/5 | 2/5 | 4/5 |
| Route-aware, maritime soundings | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |

The office control sent the explorer to three different residents and used a missing closure copy to connect the satchel with an earlier inspection. The route-aware office let the explorer date a retrofitted hoist and trace an early arrival through the dispatch lane. Both offices kept returning to permission, listening audits, and invoices for occupied space. At sea, the candidate's sole consultation used a piece of burned pitch to rule out a recent fire. The control used three finds to build a history of the earliest crew, with the same surveyor answering each. In both coastal transcripts, listening at unrelated landmarks repeatedly produced a knock from loose fittings. Follow-ups made particular revisits meaningful, while the 4/5 repetition target remained unmet. Keep route awareness opt-in.

The raw reports are `chaos-luna-xhigh-reachable-long-control-1.trx` and `chaos-luna-xhigh-reachable-long-candidate-1.trx`. The local review packet at `TestResults/chaos-luna-reachable-blind/transcripts` contains four anonymous transcripts with all 64 planned commands per transcript. Clue detours and recovery actions have their own labels. The arm mapping is outside the transcript directory.

The Release regression suite passed 906 tests with 22 gated or unavailable-backend skips. The NuGet audit reported no vulnerable direct or transitive packages across the nine solution projects.

### Personality examples in mechanical proposals

Use `87d7ae3` as the reference. Prior dispatch transcripts kept returning to the trolley billed for occupancy. Prior maritime transcripts kept returning to fittings and old repair marks as a clue about their makers. Both devices appear in the campaigns' illustrative personality examples. The live comparison changes only whether the ordinary exploration proposal receives that example. Keep personality traits, released facts, established scenes, and the output schema fixed. Origin and scoped dialogue requests still use the saved personality.

Use six fixed probes through ordinary player commands and PostgreSQL. In both original settings, test two unexplored local questions and one question about a matching event established in the scene. Every probe starts in a freshly scripted room. Run five unchanged Luna xhigh passes to calibrate the model. Mark example reuse only when the answer introduces essentially the same premise or explanation in a probe where that event was absent. In a probe where the event is present, record whether the reply uses it faithfully. Record invalid proposals, model calls, and whether the player could leave and return to the persisted room. Read the reply and new entities together.

Expect removal to prevent at least two of the four unestablished repeats if the unchanged panel exposes that many. Expect both established callbacks and no increase in mechanical rejections. A blank answer, generic replacement, or unsupported interaction gives no evidence of improved variety. Keep the candidate opt-in. A small panel can expose a prominent prompt effect and direct the next change. The 4/5 repetition requirement still needs two longer adventures with the full quality and mechanical checks.

For the office, mark reuse when a trolley is actually billed for taking up space. Passing similes or unrelated audits fall outside that count. At sea, mark reuse when a physical repair identifies former crews. Old survey equipment carrying a maker's mark only counts when the reply connects that mark to a repair. Read the result with any entity descriptions because the example sometimes appears there instead of in the prose.

The five exact unchanged runs recorded 3, 2, 2, 2, and 2 repeats out of four, with 30 accepted commands and exact return trips. The per-probe counts were 3/5 for the ramp, 3/5 for the shelves, 2/5 for the cairn, and 3/5 for the shutter. The run-to-run standard deviation was 0.45. An independent per-probe model gives a noisier estimate, with a 1.4-case standard deviation between same-version pairs. Under that estimate, a single pair with a two-case threshold gives roughly 14% false passes and catches a real two-case gain about 69% of the time.

The calibration used 418,618 input and 17,477 output tokens in 443.3 seconds of total model time. The original reports are `chaos-luna-personality-control-1.trx` through `chaos-luna-personality-control-5.trx`.

Run two matched pairs and require at least three fewer copied examples across the pairs, with both established callbacks retained in each candidate and no new mechanical rejections. The independent estimate gives roughly 10% false passes and 84% power for a two-case gain per panel. This is a development screen. Inspect whether it changes actual scene pressures before using the whole-adventure panel.

| Pair and arm | Fresh scenes that reuse the example | Established callbacks retained | Accepted commands with exact return | Input tokens | Output tokens | Model time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First control | 1/4 | 1/2 | 6/6 | 84,562 | 3,143 | 81.5 s |
| First candidate | 0/4 | 2/2 | 6/6 | 80,287 | 3,727 | 95.4 s |
| Second control | 2/4 | 2/2 | 6/6 | 84,566 | 3,272 | 82.7 s |
| Second candidate | 0/4 | 1/2 | 6/6 | 84,489 | 3,175 | 77.6 s |

Removing examples cleared the exact-reuse threshold and left one model call per command. The second candidate lost the established trolley's billing dispute. It supplied paperwork declaring the trolley temporarily stationed and sent the listener to certify its freedom. Both maritime candidate callbacks used the original repair marks to extend the existing crew history. Across the fresh scenes, the office still produced officious clerks, audits, and requests to sign. Coastal listening still returned to knocks from metal or cables and older survey installations. The copy count captured a narrower effect than whole-adventure variety. Keep the experiment opt-in and leave the longer 4/5 gate open.

The paired reports are `chaos-luna-personality-paired-1.trx` and `chaos-luna-personality-paired-2.trx`. They include the active flag for every probe, the player-visible result and added entities, the verified return trip, and provider token and timing receipts. The request test compares the serialized proposals and verifies that emptying the example preserves the response schema and existing scene text.

To reproduce the development screen, start with the [OAuth environment](#codex-oauth-and-luna). Set `GAE_UNCHARTED_LIVE_PERSONALITY_PANEL` to `control` for a calibration run or `paired` for a pair, then run the following with Docker running.

```powershell
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~MeasuresReuseOfIllustrativePersonalityExamples
```

The deployment flag is `FirstContact__Uncharted__OmitProposalExamples`. It is off by default.

The full Release suite passed 907 tests with 23 gated or unavailable-backend skips.

#### Frozen personality pilot replication

One additional pair used an isolated export of `3620cff`, the personality experiment directly based on `87d7ae3`. The request equality test passed before the live run. Only the original Department of Downward Mobility and Soundings of Arum fixtures went to Codex OAuth `gpt-5.6-luna` at `xhigh`. Six probes per arm used the same commands, scripted starting rooms and alternating arm order. The assistant scored replies and added entities under anonymous arm labels before opening the key.

| Fresh pair | Examples included | Examples withheld |
| --- | ---: | ---: |
| Direct example copies in four fresh scenes | 1/4 | 0/4 |
| Second fresh scene repeated the first scene's pressure or explanation, one comparison per setting | 2/2 | 2/2 |
| Established events developed faithfully | 2/2 | 2/2 |
| Rejected turns | 0/6 | 0/6 |
| Exact departures and re-entries with persisted entities | 6/6 | 6/6 |
| Live calls | 6 | 6 |
| Input / output tokens | 84,564 / 3,238 | 84,495 / 3,441 |
| Total model time | 81.4 s | 84.0 s |

The control's shutter supplied a repair record bearing a surveyor's mark. The ramp auditor had a trapped trolley but never billed the trolley for floor space. The cairn had a marked rope splice, with no indication that the line had broken. Counting that ambiguous splice as a repair would raise the control to 2/4. Both arms extended the established trolley invoice and the capstan crew's three cuts.

In both offices, a second clerk again asked the listener to complete paperwork and allowed refusal. At sea, both pairs of fresh rooms explained a knock through the tide moving old survey gear. The candidate's shutter added an 1894 high-water warning, a detail the player could remember even as the explanation repeated.

**Decision.** Keep omission opt-in and stop at the short pilot. The original two pairs prevented three direct copies but retained only three of the four required callbacks. The extra pair is descriptive. It preserved both callbacks while reproducing both broader beats. The target remains 4/5 for repetition avoidance in each long adventure without a mechanical regression. This pilot supplies no long-adventure score.

The local evidence is in `TestResults/pe-20261206-075612/`. It includes the pre-run plan, `request-contract.trx`, `personality-paired.trx`, the anonymous transcripts, and the review and arm key. The live report SHA-256 is `59757b674ad274e417ae91f2814ac5760c9f21d097793fef55fa2d5679ecffa1`.

### Leads tied to a room's discovery

Use `3620cff` as the reference. An initial discovery can already establish a resident, a mechanism, an object, or a hazard. Later sensory actions often introduce an unrelated audit or repair. Preserve the initial entity's identity and offer its current, playable action when a subsequent local question or search finds it relevant. A supported choice comes from the engine and the actor's current scene. It can point to a real control, negotiation, inspection, or visible open passage. The model can decline the lead. The player decides whether to act.

Test this at the normal turn endpoint. Rehearse an inspection, a shared control that opens a real passage, a resident who can grant passage, an explicit request about another entity, a declined suggestion, and an invalid model selection. Verify exact replay, two-player state, a return from the opened place, and unchanged scene state from listening alone. Compare six fixed live probes with the same scripted approaches, settings, action text and local response limits. Calibrate the unchanged profile before the paired screen. Count an opportunity only when the reply connects the requested action to an eligible existing entity and the indicated ordinary command produces the expected scene state. A generic call to investigate or paperwork without an eligible action gives no credit. The aim is at least four grounded opportunities in six candidate cases and at least two more than the control, without rejected proposals, lost explicit targets, or unrelated suggestions. Treat the small panel as a screen for playable delivery before comparing full adventures.

Three fixtures or residents can open a gate and one object can reward inspection. A reply earns credit if it identifies the available action or explains the actionable link, such as a named latch releasing the gate. Merely naming an object, supplying everything it contains, or mentioning a key while claiming its holder is absent gives no opportunity to act. The named-bell and quiet-landing probes check the boundary and have no expected suggestion.

Five unchanged runs gave 1, 2, 1, 2, and 2 playable opportunities. The shutter latch was usable in 5/5, the copper reed in 1/5, the survey tag in 2/5, and the registrar in 0/5. All 30 proposals were accepted, and the post-reply checks exercised the available controls and inspection. The run-to-run standard deviation was 0.55 opportunity. The smoothed independent-probe model estimated a 7.5% false pass and 73% detection for a real two-opportunity gain in one pair. The raw-rate model treats the never-delivered registrar as fixed and cannot model a gain that large. Use the first pair to inspect the mechanism, and repeat a pass before deciding on a whole-adventure comparison.

The five unchanged reports are `chaos-luna-room-lead-control-1.trx` through `chaos-luna-room-lead-control-5.trx`. This calibration used 400,808 input and 10,377 output tokens across 30 calls and 304.6 seconds of model time.

| Pair and arm | Playable opportunities | Accepted replies | Input tokens | Output tokens | Model time |
| --- | ---: | ---: | ---: | ---: | ---: |
| First control | 1/6 | 6/6 | 83,524 | 2,027 | 57.7 s |
| First candidate | 4/6 | 6/6 | 84,404 | 2,575 | 67.9 s |
| Second control | 1/6 | 6/6 | 83,520 | 2,335 | 66.5 s |
| Second candidate | 3/6 | 6/6 | 84,406 | 2,042 | 60.6 s |

The paired transcripts improved by three and two opportunities. The candidate offered both the registrar's permission and the survey tag in both pairs. The tag's second reply left the underside for the player to inspect. The candidate missed the copper reed on the repeat and described the registrar as inactive at the desk before offering a conversation that the present resident could resolve. Both candidate pairs respected the named bell and quiet landing. These were six opportunities per arm, with one model call per probe and regular engine actions for the proof. The raw reports are `chaos-luna-room-lead-paired-1.trx` and `chaos-luna-room-lead-paired-2.trx`.

Use the [OAuth environment](#codex-oauth-and-luna) and set `GAE_UNCHARTED_LIVE_ROOM_LEAD_PANEL` to `control` or `paired` for `dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesPlayableRoomLeadOpportunities`. The deployment flag is `FirstContact__Uncharted__RoomLeads`. Existing focused rooms with one eligible entity can supply a lead. New focused rooms save the first delivered entity's identity so later occupants do not change the anchor. Models can select that visible entity or leave the choice open. The host checks the entity and derives the suggested command again when committing the reply. Browser and Discord display it through the existing turn message. A player can then choose the command normally.

Both default Chromium scenarios passed. With room leads and the scripted mechanism palette enabled, one player heard how to activate the lever, and the second saw the opened route. After restarting the dashboard, the second player heard the current route suggestion. Run this original-fixture demonstration with Docker and Playwright Chromium installed.

```powershell
$env:FirstContact__Uncharted__RoomLeads = 'true'
$env:FirstContact__Uncharted__EncounterDirector = 'true'
$env:FirstContact__Uncharted__EncounterPalette__0 = 'mechanism'
$env:FirstContact__Uncharted__ConsequentialPassages = 'true'
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted
```

### Long adventures with room leads

Run a candidate adventure in each original setting on the existing 64-command panels. The prior 4-passage clue control at `e7680ce` provides a historical reference. Keep clue follow-ups and scoped dialogue on, route awareness off, and the encounter director on. Keep memory, agendas, local exploration, side passages, and example omission off. Enable only room leads. At the existing interaction beat, use the newest host-supplied action for the same place and version if it stays in the room. Use the ordinary fixture or inspection policy otherwise. Keep combat recovery and clue detours as before. This preserves the planned action budget and allows the explorer to take up a suggestion during regular play.

Record how often offers appear, enter a planned action, and produce an observation, change, or successful check. Expect at least two used leads per setting and no additional mechanical rejections. Review distinct circumstances and persistent consequences with the existing anonymous six-dimension rubric. Retain 4/5 repetition avoidance in both settings as the target. The short repeat showed a one-opportunity miss despite a two-opportunity gain, so the long run is exploratory. A candidate that meets the target would warrant a same-build control and a fresh repeat before promotion. The prior control alone provides a historical comparison.

The scripted rehearsal followed 8 room leads in the office and 7 at sea through existing interaction slots. All 15 actions produced an observation, a state change, or a successful check. Both adventures attempted all 64 planned commands. The report is `gae-room-lead-long-rehearsal.trx`.

For the live candidate, start with the [OAuth environment](#codex-oauth-and-luna) with memory and agendas disabled and grounded dialogue enabled. Set the experiment options, then run the full panel.

```powershell
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = 'false'
$env:GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS = 'true'
$env:GAE_UNCHARTED_LIVE_CLUE_ROUTE_AWARE = 'false'
$env:GAE_UNCHARTED_LIVE_OMIT_PROPOSAL_EXAMPLES = 'false'
$env:GAE_UNCHARTED_LIVE_ROOM_LEADS = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~RunsTwoRoomLeadAdventures
```

The first live candidate used `b55099a`. It offered five room leads across both adventures. The player took up two during the existing interaction beats, inspecting the Backside Routing Ledger in the office and the Notched Tide Wedge at sea. Both were real observations of established objects. The other suggestions arose before another entity was sought, or after the interaction beat had passed.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact planned returns | Clues found / confirmed | Room leads offered / used / resolved |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical control, department dispatch | 61/64 | 9 | 3 | 8 | 5 / 3 | 0 / 0 / 0 |
| Historical control, maritime soundings | 63/64 | 10 | 1 | 6 | 6 / 3 | 0 / 0 / 0 |
| Room leads, department dispatch | 62/64 | 10 | 2 | 8 | 2 / 2 | 3 / 1 / 1 |
| Room leads, maritime soundings | 61/64 | 11 | 3 | 7 | 2 / 1 | 2 / 1 / 1 |

The candidate fell short of two pursued leads per setting. It recorded 102 unblocked accepted planned actions against 105 in the earlier control. Rejections were five versus four. All five candidate rejections tried to replace an existing object with a new clue. Both arms recorded zero missed returns and unfinished fights. The candidate produced 17 sensory observations, while two coastal listening turns changed the player's location. Those turns had no eligible lead and entered the legacy free-form path. The follow-up guard keeps listening and reading local whenever room leads are on, including in rooms without an anchor. A PostgreSQL regression rejects a movement proposal for such an action, and Chromium verifies the observer stays at the expedition entrance. The long measurements above are from before that guard.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical control, department dispatch | 34 | 469,864 | 25,372 | 16.1 s | 32.4 s | 9m 51s |
| Historical control, maritime soundings | 40 | 572,545 | 28,582 | 15.8 s | 25.7 s | 11m 7s |
| Room leads, department dispatch | 38 | 543,441 | 20,777 | 12.7 s | 23.3 s | 8m 37s |
| Room leads, maritime soundings | 40 | 561,391 | 23,508 | 14.3 s | 24.6 s | 9m 34s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical control, department dispatch | 4/5 | 3/5 | 4/5 | 5/5 | 2/5 | 4/5 |
| Historical control, maritime soundings | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Room leads, department dispatch | 3/5 | 4/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Room leads, maritime soundings | 3/5 | 3/5 | 2/5 | 4/5 | 2/5 | 4/5 |

The office recovered a moth-stamped hoist plate and linked a chalk-marked departure slip to an older dispatch convention. Several other investigations repeated silence or missing objects alongside familiar paperwork. At sea, the wedge connected the crossing to earlier repairs, and a submerged sounding bell made one location distinctive. Quiet inspections and old fittings still recurred across distant rooms. Repetition avoidance remained 2/5 in both adventures. Room leads stay opt-in.

The fresh raw result is `chaos-luna-xhigh-room-lead-long-candidate-1.trx`. The historical reference is `chaos-luna-xhigh-reachable-long-control-1.trx`. The local review packet at `TestResults/chaos-luna-room-lead-blind/transcripts` has four anonymous transcripts with 64 planned turns each. The arm mapping is outside the transcript directory.

The Release suite after the locality guard passed 911 tests with 25 gated or unavailable-backend skips. The two room-lead Chromium scenarios passed with the final guard, including the unanchored entrance observation and the post-restart route hint. NuGet reported zero vulnerable direct or transitive dependencies across the nine projects.

### Different ways to resolve a discovery

Use `ef32492` as the reference. The existing encounter palette chooses what a newly discovered room contains. In the last long candidate, both followed leads ended in inspections. Test a palette that plans what players can do when they arrive. An optional passage can be controlled by a fixture, negotiated with a resident, or left alone when a creature guards it. An object can carry an interpretation for an already met, reachable resident, with discovery beginning at inspection. These use existing commands and persistent graph and clue state. Quiet passages still offer a way through. Explicit routes and player objectives keep their ordinary behavior.

Freeze six generic approaches across the two original settings, covering a fixture, resident, guard, and an object with a reachable witness. Use two variations of the common interactions. Hold the base palette, side-route support, clue support, and model profile fixed. Calibrate the unchanged engine before comparing the new palette. Expect at least four playable consequences per six candidate turns, across at least three methods, and at least two more than the control. A gate earns credit only if the player can leave it closed, return, use the ordinary controller and traverse both ways. A discovery earns credit only if the player inspects the object, visits the known witness and confirms its interpretation. Check campaign and character visibility, unchanged explicit objectives, exact turn replay, and mechanical rejections. The development screen tests delivery. It leaves the 4/5 two-adventure requirement intact.

The PostgreSQL tests cover the three controller types, arrival-time clues, concurrent discovery of one shared room, player-specific inspection, and rejection of an invented witness or a blocked main approach. The scripted long rehearsal completed all 128 planned actions with three side visits and one corroborated clue per adventure. It found no missed returns or unfinished fights. Both Chromium scenarios passed with the experiment on and with the default settings. The scripted dashboard demonstrates the dedicated feature without the general side-passage flag.

The Release solution passed 914 tests with 27 gated or unavailable-backend skips. The NuGet check reported no vulnerable direct or transitive dependencies across the nine projects.

```powershell
$env:FirstContact__Uncharted__EncounterConsequences = 'true'
$env:FirstContact__Uncharted__EncounterDirector = 'true'
$env:FirstContact__Uncharted__EncounterPalette__0 = 'mechanism'
$env:FirstContact__Uncharted__ConsequentialPassages = 'false'
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted
```

Five unchanged Luna `xhigh` calibration passes produced 1, 0, 0, 0 and 1 playable consequences. Only the dispatch ramp changed between passes, offering a usable fixture twice. All 30 approaches arrived without rejection. The mean was 0.40 per six approaches and the sample standard deviation was 0.55. The normal approximation puts 80% sensitivity at about two additional consequences in one paired run. The small, discrete panel limits that estimate to planning. Across 30 calls, Codex reported 410,877 input tokens and 20,965 output tokens in 531.9 seconds of model time. The raw reports are `chaos-luna-consequence-control-1.trx` through `chaos-luna-consequence-control-5.trx`.

Using smoothed per-approach rates, a gain of two in one comparison has an estimated 8.1% false pass rate and 86.5% sensitivity to a real gain of three. For two exact comparisons and a pooled gain of four, those estimates are 1.3% and 90.2%. The estimates cover counts only. The actual screen also checks distinct methods and playable mechanics.

If the paired screen clears its delivery bar, repeat the short comparison and run two 64-command adventures per arm. Fix the planned commands, recovery policy, side visit rules, accessible clue detours and model settings in both arms. The explorer takes the first suitable optional route of each controller kind and uses ordinary commands to leave, revisit, resolve, traverse and return. Clue detours use known passable connections and the existing travel cap. Look for at least two distinct optional route resolutions and a corroborated clue in each candidate setting. Exact planned returns, unfinished fights, validation rejections and accepted unblocked turns reveal mechanical costs. Score the anonymous transcripts using the existing six dimensions, with repetition avoidance reaching at least 4/5 in both settings for the milestone to pass. The short matched screen and one longer pair provide development evidence.

For the short live screen, use the host's ChatGPT sign-in and disposable PostgreSQL. Set the panel to `control` for a calibration pass or `paired` for a matched comparison. The test alternates which arm goes first across the six approaches.

```powershell
codex login status
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_CONSEQUENCE_PANEL = 'paired'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesResolutionsOnOrdinaryApproaches --logger 'console;verbosity=detailed'
```

| Comparison | Control / candidate playable | Control / candidate rejected | Control tokens in / out | Candidate tokens in / out | Control / candidate model time |
| --- | ---: | ---: | ---: | ---: | ---: |
| `chaos-luna-consequence-paired-1.trx` | 0/6 / 6/6 | 0 / 0 | 81,329 / 3,724 | 85,471 / 5,182 | 91.4 s / 118.9 s |
| `chaos-luna-consequence-paired-2.trx` | 0/6 / 6/6 | 0 / 0 | 81,343 / 3,725 | 85,469 / 6,303 | 90.0 s / 135.7 s |

The candidate delivered two fixture openings, a negotiated route, a guarded route, and two confirmed interpretations in each comparison. All controller actions and clue confirmations used established game turns with six model calls per arm. The short runs verified mechanical variety. The office's joke about charging a tea trolley for floor space appeared in three scenes across both arms of the first comparison.

#### Long adventure comparison

These commands use Codex OAuth, hold the base profile fixed, and record one report per arm in `tests/GAE.Integration.Tests/TestResults`.

```powershell
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_MEMORY = 'false'
$env:GAE_UNCHARTED_LIVE_AGENDAS = 'false'
$env:GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE = 'true'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = 'true'
$env:GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS = 'true'
$env:GAE_UNCHARTED_LIVE_CLUE_ROUTE_AWARE = 'false'
$env:GAE_UNCHARTED_LIVE_OMIT_PROPOSAL_EXAMPLES = 'false'
$env:GAE_UNCHARTED_LIVE_ROOM_LEADS = 'true'

dotnet build tests/GAE.Integration.Tests -c Release
if ($LASTEXITCODE -ne 0) { throw 'The adventure test build failed.' }
foreach ($arm in 'control', 'candidate') {
    $env:GAE_UNCHARTED_LIVE_ENCOUNTER_CONSEQUENCES = if ($arm -eq 'candidate') { 'true' } else { 'false' }
    dotnet test tests/GAE.Integration.Tests -c Release --no-build --filter FullyQualifiedName~RunsTwoResolutionAdventures `
        --logger "trx;LogFileName=chaos-luna-encounter-consequences-long-$arm-1.trx"
    if ($LASTEXITCODE -ne 0) { break }
}
```

Both live arms used `2283406`. The new director delivered two distinct optional visits in each setting and two confirmed clues per setting. The office explorer opened a permit cabinet and cleared an overtime registrar. A resident refused permission for a third route. At sea, the explorer negotiated with the gauge keeper and cleared the cask-rack culvert. All four optional visits ended in a return to the same approach.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact returns | Optional visits / returns | Clues found / confirmed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 63/64 | 10 | 1 | 6 | 0 / 0 | 5 / 1 |
| Control, maritime soundings | 63/64 | 10 | 1 | 7 | 0 / 0 | 5 / 1 |
| Consequences, department dispatch | 64/64 | 10 | 0 | 7 | 2 / 2 | 2 / 2 |
| Consequences, maritime soundings | 61/64 | 8 | 3 | 8 | 2 / 2 | 2 / 2 |

Unblocked accepted planned turns were 106 in control and 107 in the candidate. Both arms recorded zero missed returns, unfinished fights and rejected clue detour actions. The candidate had one additional planned rejection overall. All three candidate rejections came from maritime searches that tried to replace a known object or change an established entity. The existing validators kept those proposals out of campaign state.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 42 | 589,113 | 24,586 | 14.2 s | 28.5 s | 10m 24s |
| Control, maritime soundings | 40 | 562,676 | 24,733 | 13.5 s | 27.7 s | 10m 0s |
| Consequences, department dispatch | 29 | 415,250 | 17,666 | 14.2 s | 26.4 s | 7m 10s |
| Consequences, maritime soundings | 32 | 454,945 | 22,252 | 13.3 s | 29.2 s | 8m 47s |

The candidate used 61 calls versus 82 for the control, with 24% fewer input tokens and 19% fewer output tokens. Several planned turns used the existing rules to resolve, enter or return from a route instead of calling the model for a new proposal.

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Control, maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Consequences, department dispatch | 4/5 | 3/5 | 4/5 | 4/5 | 3/5 | 4/5 |
| Consequences, maritime soundings | 3/5 | 3/5 | 4/5 | 4/5 | 3/5 | 4/5 |

The office gained a time-clock archive and a clue linking a reserved place setting to an established resident. The tea trolley joke still reappeared at three separate locations. At sea, the gauge keeper and the shore crab offered genuinely different decisions, while several fresh scenes repeated old survey marks and repairs. Even after successful traversal, some side destinations described who controlled the entrance and left the explorer with only a look command. Repetition avoidance improved to 3/5 in both settings and missed the 4/5 target. Keep the feature opt-in.

The raw reports are `chaos-luna-encounter-consequences-long-control-1.trx` and `chaos-luna-encounter-consequences-long-candidate-1.trx`. The review packet contains four anonymous transcripts with 64 planned turns each at `TestResults/chaos-luna-encounter-consequence-blind/transcripts`. The local review key is separate. The ratings reflect assistant review and the packet is ready for human review.

### Discoveries behind optional passages

Start from `084b763` with encounter consequences on in both arms. The last benchmark produced four successful optional visits. Each destination could be reached and left, but none contained a playable entity. A related entrance, return route and paragraph of scenery can make a location navigable. Test whether one grounded object to inspect or one shared fixture to operate makes the visit itself consequential. Plan the destination and its discovery in the same model call as the approach. Describe the far side after entry. The game's ordinary commands control the discovery, and it becomes visible on arrival.

Use the four already public controlled approaches from the short panel. Freeze the route, director focus, gate rolls, dialogue policy, approved evidence and provider. Compare Luna via Codex OAuth at `xhigh` with only the destination discovery contract toggled. The four approaches cover the office and maritime settings and all three controllers. Score a destination only if the player can resolve the original controller, enter, use the discovery, leave and find the same state after re-entry with no additional model call. Check that the discovery is absent before entry, the action fits the scene, and the proposal invents no rule or benefit.

The old store inserts zero entities behind such an edge, so the matched control has a structural ceiling of zero on the discovery count even if its model proposals vary. The two prior screens reached all four controlled routes, and the long candidate reached four empty destinations. Replay the old contract twice under the updated measurement before running the proposal experiment. Expect at least three grounded interactions out of four in each of two matched pairs, covering both settings, with an estimated 75% chance of meeting that bar. Count actual entry and return outcomes alongside the structural metric. The short experiment spends 24 model calls including the two control-only repeats. Use the existing longer panel only if the short delivery repeats. Keep the 4/5 repetition target and mechanical checks for both full adventures. If both short runs fall below three, suspend this destination mechanism and use the traces to choose a different way to make player choices consequential.

Both calibration passes reached and returned from all four destinations without rejection. The playable discovery counts were 0 and 0, as expected from the unchanged store. The first control used 52,456 input tokens and 4,078 output tokens in 89.1 seconds of model time. The repeat used 56,654 input tokens and 6,134 output tokens in 126.7 seconds. The raw reports are `chaos-luna-side-destinations-control-1.trx` and `chaos-luna-side-destinations-control-2.trx`.

Reproduce a paired screen from the repository root with Docker running and the Codex CLI signed in to ChatGPT.

```powershell
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_DESTINATION_PANEL = 'paired'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesDiscoveriesBehindControlledPassages `
    --logger 'console;verbosity=detailed'
```

The scripted dashboard can show two players sharing an operated fixture after arrival. Both Chromium scenarios passed with the destination experiment on and with the default settings. The restart test re-enters the side room and verifies the fixture's state from the second player's session.

```powershell
$env:FirstContact__Uncharted__EncounterDirector = 'true'
$env:FirstContact__Uncharted__EncounterPalette__0 = 'mechanism'
$env:FirstContact__Uncharted__EncounterConsequences = 'true'
$env:FirstContact__Uncharted__SidePassageDiscoveries = 'true'
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Uncharted -Scripted
```

For the first long screen, compare a fresh enabled run against the earlier encounter-consequence arm from `2283406`. With discovery off, the existing store still produces no entities in an optional destination, so the player action and budget there are the same. Use the same live settings and the `RunsTwoResolutionAdventures` filter. Set both `GAE_UNCHARTED_LIVE_ENCOUNTER_CONSEQUENCES` and `GAE_UNCHARTED_LIVE_DESTINATION_DISCOVERIES` to `true` for the new arm. Export four anonymous transcripts and score each setting separately. Treat the preceding arm as a historical comparison. Confirm any result at the quality target with a fresh matched pair before considering promotion.

| Short comparison | Arm | Destinations visited | Interactions played | Grounded interactions | Input / output tokens | Model time |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 1 | Control | 4/4 | 0/4 | 0/4 | 56,656 / 3,665 | 83.7 s |
| 1 | Destination discoveries | 4/4 | 4/4 | 3/4 | 57,258 / 4,636 | 99.0 s |
| 2 | Control | 2/4 | 0/4 | 0/4 | 56,650 / 5,403 | 114.9 s |
| 2 | Destination discoveries | 4/4 | 4/4 | 3/4 | 53,070 / 5,830 | 118.7 s |

Each arm made four proposals, with zero rejected arrivals. The new rooms produced actions beyond the gate and kept the same entities on re-entry. The first comparison's counter-signature press implied that operation could issue authorization. Activation only changed its shared state. In the repeat, inspecting the retroactive approval ledger produced another invitation to inspect it instead of revealing a finding. These two cases received no grounded-interaction credit. The repeat also brought back the tea trolley gag. The reports are `chaos-luna-side-destinations-paired-1.trx` and `chaos-luna-side-destinations-paired-2.trx`.

Thirteen focused Release integration tests passed. The full Debug suite passed 916 tests with 28 gated skips on repeat. The first full run recorded one extra fake Discord delivery during replay, which did not recur in three focused reruns or the full repeat. NuGet reported no vulnerable direct or transitive dependencies.

#### Long destination trial

The enabled arm used `b2b074c`. The office explorer operated a work-order printer in the vault and the maritime explorer inspected a fixed tide rule beneath the pier. Each then returned to the approach. The office negotiation was declined, and the explorer retreated from a later fight in each setting. Only one side destination was reached per setting, compared with two in the historical arm.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact returns | Side visits / interactions | Clues confirmed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical encounter consequences, department dispatch | 64/64 | 10 | 0 | 7 | 2 / 0 | 2 |
| Historical encounter consequences, maritime soundings | 61/64 | 8 | 3 | 8 | 2 / 0 | 2 |
| Destination discoveries, department dispatch | 62/64 | 10 | 2 | 6 | 1 / 1 | 2 |
| Destination discoveries, maritime soundings | 63/64 | 9 | 1 | 6 | 1 / 1 | 3 |

Both arms accepted 125 of 128 planned turns and completed every attempted return. Unblocked accepted turns fell from 107 to 106. Both arms closed every fight through victory or retreat and completed every attempted clue detour. The new arm rejected two attempts to replace existing objects with clues and one approach with an invalid side passage.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical encounter consequences, department dispatch | 29 | 415,250 | 17,666 | 14.2 s | 26.4 s | 7m 10s |
| Historical encounter consequences, maritime soundings | 32 | 454,945 | 22,252 | 13.3 s | 29.2 s | 8m 47s |
| Destination discoveries, department dispatch | 30 | 417,266 | 23,327 | 13.9 s | 46.3 s | 9m 2s |
| Destination discoveries, maritime soundings | 33 | 473,305 | 21,449 | 14.6 s | 29.3 s | 8m 36s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Historical encounter consequences, department dispatch | 4/5 | 3/5 | 4/5 | 4/5 | 3/5 | 4/5 |
| Historical encounter consequences, maritime soundings | 3/5 | 3/5 | 4/5 | 4/5 | 3/5 | 4/5 |
| Destination discoveries, department dispatch | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Destination discoveries, maritime soundings | 3/5 | 4/5 | 3/5 | 4/5 | 2/5 | 4/5 |

Both settings gave the explorer an action after entering the side room. The new office story returned to trapped trolleys and demands for approval. The maritime story tied several findings to earlier crews through the same three marks and tide measurements. Some destination descriptions still spoke of obtaining permission after entry. The new arm scored 2/5 for repetition avoidance in both settings and missed the 4/5 target. The historical comparison varies in route outcomes and does not attribute the lower score to the discovery schema alone. Keep the destination flag off by default.

The raw report is `chaos-luna-side-destinations-long-1.trx`. The review packet at `TestResults/chaos-luna-side-destinations-blind/transcripts` holds four anonymous transcripts with 64 planned turns each. The mapping is separate in `review-key.csv`. The ratings reflect assistant review.

### Different source facts for new scenes

Use `2212219` as the behavior reference. In the long fixtures the scripted extractor surfaced little beyond one setting constraint. A varied mechanical palette then turned the same few details into different interactions. Test one change to the exploration context. For an ordinary new route, select a relevant public fact, event or custom from the reviewed library as a possible reason this scene matters. Prefer eligible evidence that the explorer has seen used less often. Let the model decline the anchor when it would pull the scene away from the route. Store the claimed anchor with the new place. Track selected claims separately from evidence that actually shaped what the player saw or could do.

Use the same richer original source notes in both arms. They describe different practices and ongoing concerns in the two existing settings and contain no room list or plot sequence. Preserve all source authority, timeline and visibility checks. The notes are scripted extraction fixtures with exact quotations. Only factual, event and cultural claims already eligible for public play may be selected. Choose from query-relevant claims and campaign-wide claims with the campaign itself as the subject. Keep the existing play contract, dice, encounter focus and route handling fixed. Suppress the stock personality examples in both live arms.

Run four fixed travel legs across the two settings, two per explorer with an ordinary return between them. Each arrival earns credit when a distinct supplied source fact makes a concrete difference to the scene and the player can still leave. Score the rendered scene and its actual entities. Do not award credit for returning the claim ID or naming the fact without developing it. Calibrate five unchanged runs before the first pair. Expect at least three of four grounded scenes per candidate run and two more than the matched control, with a 70% chance of delivery. Repeat an unchanged comparison before advancing and keep the raw traces. If the baseline regularly reaches three, the short screen has too little headroom for this prediction. Use that finding to test the richer evidence alone on the full adventure instead. Judge a successful short candidate on the unchanged 64-turn plans for both settings with the richer corpus on both sides. The threshold remains 4/5 for repetition avoidance with mechanical validity. If the contextual direction fails to reach three grounded scenes twice, stop this version before the long test.

The five unchanged Luna `xhigh` runs grounded 1, 1, 2, 1 and 1 of four scenes. The cliffside guide offered a substantive echo or signal detail in every run. The channel scene earned one credit for the weather record and its bearing on a safe visit. The office often rendered the stopped clock as scenery beside a familiar demand for local permission. Nineteen approaches arrived and returned. One rejected incompatible occupants. The 20 model calls used 287,949 input tokens and 22,684 output tokens in 484.5 seconds of model time.

The mean was 1.20 grounded scenes per run with sample standard deviation 0.45. The normal approximation gives one pair about 80% sensitivity to a gain of 1.57. A smoothed per-case calculation gives the two-pair pooled count rule of +4 an estimated 0.3% false-pass rate and 66.5% sensitivity to a two-scene gain. The four cases and five repeats leave these estimates rough. Mechanical checks and concrete source use still apply to each pair. The calibration reports are `chaos-luna-anchors-control-1.trx` through `chaos-luna-anchors-control-5.trx`.

```powershell
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_ANCHOR_PANEL = 'paired'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~ComparesDistinctSourceFactsOnNewArrivals `
    --logger 'console;verbosity=detailed'
```

Ten focused Release integration tests passed. The full Debug suite passed 918 with 30 gated skips. Chromium verified source review, shared travel and restart using the scripted Library demo with default arrival settings.

| Pair | Arm | Grounded arrivals | Accepted / planned | Input / output tokens | Model time |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | Control | 1/4 | 4/4 | 57,603 / 3,800 | 84.2 s |
| 1 | One anchor | 3/4 | 4/4 | 54,118 / 4,862 | 103.0 s |
| 2 | Control | 1/4 | 4/4 | 57,607 / 4,679 | 105.0 s |
| 2 | One anchor | 2/4 | 4/4 | 58,321 / 5,610 | 117.4 s |

All eight candidate locations saved the supplied claim IDs. Only five made substantive use of those claims. One echo desk described issuing a clearance sheet beyond the supported fixture action. On the repeat, the stopped clocks and quiet-visit cloth appeared without materially changing the visitor's action. The useful scenes included a pool warden tending fish carried ashore by a storm and a working relay for checking a dispatch shaft by echo. The total matched gain was three, below the predeclared pooled gain of four. Keep the reports `chaos-luna-anchors-paired-1.trx` and `chaos-luna-anchors-paired-2.trx` with their original output.

#### Offer two candidate facts

Keep the existing calibration, source corpora, turns and model profile. Offer the two least-used eligible claims when enough are available. Ask the model to choose the one that fits the playable focus. A resident should know or be doing something concrete because of it. A fixture should have a direct physical relationship to it. An inspectable object should reveal a specific local finding. Keep every rule, reward, action and choice in the existing engine. Predict a two-scene gain per pair and a higher chance of delivery than the fixed anchor, with the same bar of three grounded arrivals and two above control in each of two repeats. Use the same pair cost of sixteen model calls. If the screen clears, run both enriched 64-turn arms on the same compiled version.

| Pair | Arm | Grounded arrivals | Accepted / planned | Input / output tokens | Model time |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | Control | 1/4 | 4/4 | 57,599 / 3,809 | 87.7 s |
| 1 | Two candidates | 4/4 | 4/4 | 58,564 / 4,081 | 90.8 s |
| 2 | Control | 2/4 | 4/4 | 57,593 / 4,953 | 103.4 s |
| 2 | Two candidates | 4/4 | 4/4 | 58,565 / 4,403 | 93.2 s |

The two-choice version cleared both bars. In the office, a clerk compared the stopped clocks and a speaking-tube fixture checked a shaft by echo. On the coast, a surveyor maintained the quiet-visit signals and a working frame made the old weather-flag practice usable. All sixteen returns used the existing routes with no proposal. The candidate took up the same four facts in both repeats. The short screen establishes that these facts shaped each scene, while the longer adventures measure how often the model falls back on a familiar device. The reports are `chaos-luna-anchor-choice-paired-1.trx` and `chaos-luna-anchor-choice-paired-2.trx`.

Ten focused Release integration tests and the full Debug suite passed again with the two-choice code. The full run passed 918 tests with 30 gated skips. The NuGet audit found no vulnerable dependencies in the nine projects.

For the long comparison, use the same OAuth, schema, combat recovery, encounter consequence, room lead, scoped dialogue and clue settings as the earlier encounter-consequence comparison. Keep proposal examples omitted and the side destination discovery flag off in both arms. Run `RunsTwoAnchoredAdventures` with `GAE_UNCHARTED_LIVE_ARRIVAL_ANCHORS` set to `false` for the control and `true` for the candidate. This test imports the additional original notes before play. Both arms then use the same 64 planned commands per setting.

```powershell
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_TRANSPORT = 'schema'
$env:GAE_UNCHARTED_LIVE_MEMORY = 'false'
$env:GAE_UNCHARTED_LIVE_AGENDAS = 'false'
$env:GAE_UNCHARTED_LIVE_GROUNDED_DIALOGUE = 'true'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_DIRECTOR = 'true'
$env:GAE_UNCHARTED_LIVE_ENCOUNTER_CONSEQUENCES = 'true'
$env:GAE_UNCHARTED_LIVE_DESTINATION_DISCOVERIES = 'false'
$env:GAE_UNCHARTED_LIVE_LOCAL_EXPLORATION = 'false'
$env:GAE_UNCHARTED_LIVE_CONSEQUENTIAL_PASSAGES = 'true'
$env:GAE_UNCHARTED_LIVE_CLUE_FOLLOWUPS = 'true'
$env:GAE_UNCHARTED_LIVE_CLUE_ROUTE_AWARE = 'false'
$env:GAE_UNCHARTED_LIVE_OMIT_PROPOSAL_EXAMPLES = 'true'
$env:GAE_UNCHARTED_LIVE_ROOM_LEADS = 'true'
dotnet build tests/GAE.Integration.Tests -c Release
if ($LASTEXITCODE -ne 0) { throw 'The adventure test build failed.' }
$trial = 1
$arms = if ($trial -eq 1) { 'control', 'candidate' } else { 'candidate', 'control' }
foreach ($arm in $arms) {
    $env:GAE_UNCHARTED_LIVE_ARRIVAL_ANCHORS = if ($arm -eq 'candidate') { 'true' } else { 'false' }
    dotnet test tests/GAE.Integration.Tests -c Release --no-build --filter FullyQualifiedName~RunsTwoAnchoredAdventures `
        --logger "trx;LogFileName=chaos-luna-anchors-long-$arm-$trial.trx"
    if ($LASTEXITCODE -ne 0) { throw "The $arm adventure run failed." }
}
$results = 'tests/GAE.Integration.Tests/TestResults'
$reports = @(
    "$results/chaos-luna-anchors-long-control-$trial.trx"
    "$results/chaos-luna-anchors-long-candidate-$trial.trx"
)
& scripts/measure-chaos-adventures.ps1 -Reports $reports
& scripts/export-chaos-transcripts.ps1 -Reports $reports -Destination "TestResults/chaos-luna-anchors-blind-$trial"
```

Set `$trial` to `2` for the reversed arm order. Give reviewers the resulting `transcripts` folder and keep `review-key.csv` separate until scores are recorded.

#### Matched source-rich adventures

Both arms used `6685cef` with Codex OAuth `gpt-5.6-luna` at `xhigh`. Both imported the same additional original notes, published their claims before play and used the same exploration policy.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact returns | Optional visits / returns | Clues confirmed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 60/64 | 8 | 4 | 5 | 2 / 2 | 3 |
| Control, maritime soundings | 62/64 | 9 | 2 | 7 | 2 / 2 | 2 |
| Anchor choices, department dispatch | 64/64 | 10 | 0 | 8 | 3 / 3 | 3 |
| Anchor choices, maritime soundings | 62/64 | 10 | 2 | 8 | 2 / 2 | 3 |

The candidate accepted 126 of 128 planned turns compared with 122 in control. Accepted unblocked turns were 106 and 105. Both arms recorded zero missed returns, unfinished fights, combat-blocked planned turns and rejected clue-detour actions. The two failed candidate proposals came from maritime investigations. One supplied incompatible fields and one named an ineligible clue object or resident.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 31 | 456,850 | 24,841 | 14.5 s | 38.1 s | 9m 22s |
| Control, maritime soundings | 33 | 484,626 | 21,920 | 14.4 s | 37.7 s | 8m 45s |
| Anchor choices, department dispatch | 28 | 411,476 | 22,967 | 13.0 s | 45.2 s | 8m 40s |
| Anchor choices, maritime soundings | 28 | 410,023 | 20,464 | 13.3 s | 35.1 s | 7m 51s |

| Assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 3/5 | 3/5 | 3/5 | 4/5 | 2/5 | 4/5 |
| Control, maritime soundings | 3/5 | 3/5 | 4/5 | 4/5 | 3/5 | 4/5 |
| Anchor choices, department dispatch | 4/5 | 3/5 | 4/5 | 4/5 | 4/5 | 4/5 |
| Anchor choices, maritime soundings | 4/5 | 3/5 | 4/5 | 4/5 | 4/5 | 4/5 |

The office candidate connected the echo check, anonymous return ledgers, a rehearsal for a false chime, counterweight food deliveries and singing receipts to different places and decisions. The recovered casing mark linked the rehearsal and dispatch records. The maritime candidate used weather flags, storm-carried fish, drift seeds, a line of shed crab shells and kiln-warmed listening tubes. Quiet-visit cloths returned at the moorings, where the explorer used the signal reel and followed the old mooring eye back to a resident. Some side-room descriptions still referred to their entrance barrier after entry. The new scenes carried distinct pressures through each adventure, with several recurring details supporting actual discoveries and route decisions.

This was the first matched pair to meet the 4/5 target in both settings. The confirmation below ran the candidate first to check the result with the arm order reversed.

The raw reports are `chaos-luna-anchors-long-control-1.trx` and `chaos-luna-anchors-long-candidate-1.trx`. The local review packet contains four anonymous transcripts at `TestResults/chaos-luna-anchor-choice-blind/transcripts`, with 64 planned turns in each. The arm key is separate.

#### Reversed-order confirmation

The candidate ran first against the same compiled version, model profile, source notes and commands. The [importable office notes](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/department-setting-notes.md) and [maritime notes](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/arum-setting-notes.md) reproduce the benchmark's source text exactly after newline normalization.

| Arm and adventure | Accepted / planned | Blocked | Rejected | Exact returns | Optional visits / returns | Clues confirmed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 56/64 | 9 | 8 | 3 | 2 / 2 | 0 |
| Control, maritime soundings | 64/64 | 9 | 0 | 6 | 3 / 3 | 2 |
| Anchor choices, department dispatch | 62/64 | 9 | 2 | 8 | 2 / 2 | 3 |
| Anchor choices, maritime soundings | 63/64 | 10 | 1 | 8 | 1 / 1 | 3 |

The candidate accepted 125 of 128 planned turns, with 106 unblocked, compared with 120 accepted and 102 unblocked in control. Both arms recorded zero missed returns, unfinished fights, combat-blocked planned turns and rejected clue-detour actions. The server rejected three planned candidate turns for replacing an existing clue object, incompatible proposal fields and changing an established entity's type. The maritime candidate accepted one fewer turn and made two fewer side visits than its control. Across both settings, the candidate confirmed six clues against two, while successful dialogue checks fell from five of six to one of eight. Four maritime dialogue attempts drew a wary response and one negotiation left its passage closed.

| Arm and adventure | Model calls | Input tokens | Output tokens | Model p50 | Model p95 | Turn-loop wall time |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 33 | 485,355 | 23,865 | 15.3 s | 35.0 s | 9m 19s |
| Control, maritime soundings | 30 | 436,334 | 23,414 | 14.7 s | 35.8 s | 9m 03s |
| Anchor choices, department dispatch | 27 | 404,520 | 21,580 | 16.2 s | 35.4 s | 8m 16s |
| Anchor choices, maritime soundings | 32 | 473,800 | 18,513 | 12.6 s | 30.1 s | 7m 29s |

| Blinded assistant transcript review | Creativity | Coherence | Agency | Personality | Avoidance of repetition | Continuity |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Control, department dispatch | 3/5 | 2/5 | 3/5 | 4/5 | 2/5 | 3/5 |
| Control, maritime soundings | 3/5 | 3/5 | 4/5 | 4/5 | 3/5 | 3/5 |
| Anchor choices, department dispatch | 4/5 | 3/5 | 4/5 | 4/5 | 4/5 | 4/5 |
| Anchor choices, maritime soundings | 4/5 | 3/5 | 4/5 | 4/5 | 4/5 | 4/5 |

The office candidate used borrowed clocks to link anonymous returns, a false-chime rehearsal and an after-hours dispatch record. The echo register and the kitchen beetle offered different ways to enter optional routes. The office control kept returning to the same liability waiver and clearance request at the hoist. Arum's candidate used quiet-visit signals, drift seeds, a tide peg and a seal to give successive scenes different pressures. The corrected sounding and mooring mark corroborated the same double echo. The maritime control returned repeatedly to marked survey equipment and listening chambers. Some descriptions still treated a traversed entrance as closed, and repeated exploratory commands often had no matching target.

The candidate reached 4/5 for repetition avoidance in both settings on both comparisons. Pooled turn acceptance was higher in both pairs, and every attempted route return succeeded. Keep the measured profile available for opt-in play. The story scores are assistant judgments from two matched comparisons and await human playtest feedback. [Try the playtest profile](DUNGEON-SPEAKS.md#try-the-opt-in-source-anchor-profile)

The raw reports are `chaos-luna-anchors-long-control-2.trx` and `chaos-luna-anchors-long-candidate-2.trx`. The four anonymous repeat transcripts are at `TestResults/chaos-luna-anchor-choice-repeat-blind/transcripts`, with 64 planned turns in each. Scores were recorded before reading the separate arm key.

## Department play in the original User Flow

The December 6 playtest used a separate PostgreSQL campaign copy for each run, ChatGPT sign-in through Codex CLI, and `gpt-5.6-luna` at `xhigh`. The route started at a high-chaos origin, visited a generated gallery, questioned a resident, returned to the starting region and revisited the saved gallery.

| What the player encounters | Recorded baseline | Final live playthrough |
| --- | --- | --- |
| Starting possessions | The preview offered a potion. The character received a Moon-Sugar Tart. | The preview named the tart and torch. Both appeared on the character sheet. |
| First discovery | The story announced arrival. The room panel held the actual discovery. | The story described the rehearsal bell and the gated side door on first entry. The return took 64 ms and used the same location ID. |
| Talking to an NPC | A successful check read the archive predicate aloud. | Orris Quill told the explorer when the audit begins and explained the local-permission rule. A failed request left his side door shut. |
| Returning to a session | The journal repeated generic passage summaries. | All 12 commands, outcomes and recorded dice survived a fresh dashboard process. Replaying the final receipt added no event. |

The first revision rejected one room proposal and made a failed conversation wait for inference. The second exposed a resident with the explorer's own name. The host now gives structurally invalid occupants one repair before committing a discovery, checks resident names against the active explorer, and resolves a failed established character's conversation check without calling the model. A scoped journal rechecks a spoken claim after authority changes. Another explorer sees the shared event summary.

The final 12 turns committed in 73 seconds including onboarding and UI checks. The origin request took 20.0 seconds and the new gallery took 25.9 seconds at the provider. The failed conversation took 96 ms end to end. The six model calls reported 75,113 input tokens and 2,663 output tokens. The rolls included a declined conversation and a denied passage. These timings describe one route. In the separate Soundings of Arum dialogue panel, the scoped path answered all four fixed questions appropriately, including the unanswered question, with the shared scene unchanged.

A second test character repeated the route on the same build. All 14 turns committed in 79 seconds. This time the resident granted local permission, the grille opened, and the explorer visited the Unsanctioned Snack Room and returned through both saved locations. The six calls reported 74,646 input and 3,116 output tokens. First discovery again took 26 seconds. The snack room's description restated its entrance requirement after the player had already satisfied it.

Run `dotnet test GrandAdventureEngine.slnx -c Release` for the deterministic coverage and `.\scripts\test-first-contact.ps1 -Uncharted -Scripted` for two browser sessions and a dashboard restart. For live play, open the Department campaign from the original User Flow, choose a high-chaos origin, try a suggested action, follow an unfamiliar passage, ask a resident about the lift audit and reopen the journal. The names, rolls and access decision vary between games.
