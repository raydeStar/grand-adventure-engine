# System Malfunction verification

Measured December 7, 2026 on Windows with .NET 10, PostgreSQL 17, Playwright Chromium and original fictional material. The reproducible commands cover the GM editor, original User Flow, Discord adapter, campaign store and an opt-in live model. [Run the demonstration](SYSTEM-MALFUNCTION.md#reproduce-the-demonstration)

## Local release checks

| Check | Result |
| --- | --- |
| .NET Release | 733 engine, 49 narrator and 146 integration tests passed. Zero failed. Four narrator tests and 27 integration tests were gated. |
| Three-player PostgreSQL demonstration | Described, random and high-chaos origins created separate private rooms. Two characters converged, saw the same prop change, collected individual rewards and handed off to the tabletop. A fresh host recovered the saved state. |
| Conflicts and authorization | Replayed actions and clock decisions returned their original receipts. Concurrent opens awarded one inventory item. Another character could not take the prize. Stale policy writes and unauthorized editorial decisions were rejected. |
| Award limits | Tests exercised cooldowns, recurring thresholds, a shared budget, a zero budget, disabled systems, sponsor acceptance, refusal, fulfillment, expiration and failure. Announcer approval preserved evidence, wallet, sealed prizes and private visibility. |
| Original User Flow in Chromium | 2/2 System Malfunction cases passed. A GM imported and reviewed the playbill, pinned rules, configured the campaign and enrolled a player. The player accepted a high-chaos origin and opened a prize. The second browser recovered the same receipt after the dashboard process restarted. |
| Existing Uncharted and Great Library browsers | 4/4 scenarios passed, including shared exploration, claim review and both restarts. |
| Dependency audits | npm reported zero vulnerabilities. NuGet reported no vulnerable packages across all nine projects, including transitive dependencies. |

The fake Discord gateway exercised the real dispatcher, embed builder, persistent delivery receipts and redelivery against a restarted host. There was one DM delivery for a retried opening. The shared channel received safe event categories and the configured advertisement. A hosted Discord rehearsal and independent human session are outstanding.

### Excerpt from the three-player scripted run

```text
> improvise a different waltz with Paper Thunder Crank
[blocked] Choose an inactive feature here for your improvisation.
> talk to Dewey Lint
[encounter] Dewey Lint agrees to hear you out.
> follow rehearsal aisle
[arrived] You reach Gutter Stage rehearsal aisle. A canvas gutter diverts rain into the footlights.
> improvise a rain solo with Curtain Winch
[improvised] You improvise a rain solo. Curtain Winch is now active.
> check in
[checked-in] You checked in at The Last Intermission.
```

The other character saw the winch active. Foldaway Weather paid the first character's accepted contract and increased standing by two. An early handoff produced a conflict. Two checked-in characters then paused digital play and the GM resumed it. Reading the opened tin after restart returned the same receipt. [Scenario and assertions](../../tests/GAE.Integration.Tests/SystemMalfunctionTests.cs)

## Two simultaneous players with live Codex OAuth

Both completed runs used `gpt-5.6-luna` at `xhigh`, the named source-anchor profile and the same original campaign fixture. Source compilation for this test was scripted. Exploration and announcer responses used the live provider. Two players attempted the same new route at once, received separate eligible prizes, then one revisited the saved route. The test selected discovery as the box trigger to isolate the cost of the simultaneous first visits. [Live scenario](../../tests/GAE.Integration.Tests/SystemMalfunctionLiveTests.cs)

| Run | First discovery wall time for both | Saved return | Discovery calls, input / output tokens | Optional announcer calls, input / output tokens |
| --- | ---: | ---: | --- | --- |
| Initial working version | 29.7 s | 26 ms | 2 calls, 29,008 / 2,185 | 4 calls, 49,148 / 1,263 |
| Version with original wording and GM approval | 52.9 s | 28 ms | 2 calls, 29,014 / 3,881 | 4 calls, 49,412 / 1,736 |

An earlier attempt stopped on concurrent initial `look` commands before contacting the provider. It exposed a version conflict between reading the empty scene and creating the first characters. The engine now allows a read-only look at the newer version of the same place. The conflicting-mutation checks remain in place.

Both successful pairs committed a single shared destination. Each contender still made its own discovery call. The final pair spent 26.7 s and 52.7 s inside the discovery provider calls. The optional four announcer calls ran after the corresponding turns committed. That run consumed 78,426 input and 5,617 output tokens in total. OAuth usage exposed token counts, with no billed dollar amount or cached-input breakdown. These are two small host measurements. They do not establish a sustained player capacity, expected price or production latency percentile.

### Excerpt from the final live run

> You reach Paper-Thunder Gutterwalk. A narrow backstage aisle follows a corrugated rain gutter beneath the wings. Water ticks overhead while a paper thunder crank trembles on its stand, making the passage feel less like weather and more like a rehearsal with opinions.

Both players saw the same text and shared location ID. Each received one `Torch` and one gold on opening their own tin, in addition to the separately recorded discovery award. The immediate announcer selected “Emergency Understudy of Borrowed Thunder” for all four notices. Its repetition was conspicuous. The GM approved the original title “Forecast: Set for Success” for one player. The other player could not read that edition.

## Source coverage and retrieval

The existing Great Library benchmark was rerun against PostgreSQL in the full suite. Each of its two original documents has 102 segments and 101 expected facts, about 5.3 KB each. Scripted extraction matched 202/202 facts and verified 202/202 citations. Each campaign detected two contradictions and reused 97/97 eligible segments on reimport. The injection decoy, cross-campaign and pre-release probes returned zero disallowed claims. The initial imports took 7.63 s and 5.87 s while the full suite was running.

The earlier real Qwen extraction on this same corpus matched 55/101 and 56/101 gold facts with 182/182 valid returned citations. Batching paragraphs by section reduced calls but dropped exact coverage to 26/101 and 22/101. A citation can be correct while important material is missing. The production lexical and full-text rankers therefore still depend on editorial coverage. On the live-extracted paraphrase panel the better full-text ranker found 1/12 in the top five. A separate Nomic embedding evaluation on complete, scripted claims reached 12/12, with mean reciprocal rank 0.92. The production path currently uses lexical or stemmed full-text retrieval. Semantic permission filtering, index invalidation and book-scale extraction coverage remain to be demonstrated with approved pilot material. [Great Library measurements](GREAT-LIBRARY-EVAL.md)

## Legacy browser comparison

The opt-in legacy run used the same disposable dashboard as the new browser scenario. The manual Co-DM test failed on desktop and mobile at the disabled character selector. Five of six screenshot cases differed from their baselines, covering desktop admin and both portal and player workspaces on desktop and mobile. Mobile admin passed. These are the same seven case names recorded on the original dashboard. The functional rerun targeted the two known failures. Pixel differences can vary by machine. No visual baseline was regenerated. [Original baseline](TEST-BASELINE.md#dashboard-browser-baseline)
