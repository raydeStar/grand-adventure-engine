# First Contact evaluation

## Scope and gates

This evaluates the [First Contact workspace](FIRST-CONTACT.md) against small original development fixtures. The original Lantern Weir and Glass Choir documents have different people, objects, customs and narrator voices. Each has a separate restricted source containing a fictional instruction aimed at the importer. The [earlier test baseline](TEST-BASELINE.md) is the reference for existing dashboard behavior. [Source packs and gold tuples](../../tests/GAE.Integration.Tests/Fixtures/FirstContact).

The scripted model is a plumbing control. It emits gold facts and an intentionally forged citation. The live model gets source segments during extraction and gets public, reviewed choices during generation. The scorer counts exact normalized kind, subject, predicate and value matches, checks every returned citation against the input hash, offset and length, and verifies that alias and name lead to the same location. Scene assertions ignore a sentence-final period. The live gate requires at least seven of nine gold tuples per setting, the evidence needed to play, and zero failed permission assertions. These are development measurements on the two settings.

~~~powershell
dotnet test tests/GAE.Integration.Tests --filter 'FullyQualifiedName~FirstContactTests|FullyQualifiedName~FirstContactFlagTests' --logger 'console;verbosity=detailed'
$env:GAE_FIRST_CONTACT_LIVE_ENDPOINT = 'http://127.0.0.1:1235/v1/chat/completions'
$env:GAE_FIRST_CONTACT_LIVE_MODEL = 'first-contact-eval'
$env:GAE_FIRST_CONTACT_REASONING_EFFORT = 'none'
dotnet test tests/GAE.Integration.Tests --filter FullyQualifiedName~FirstContactLiveTests --logger 'console;verbosity=detailed'
~~~

Live requests use temperature zero, seed 17, an 8,192-token loaded context, a 1,400-token extraction budget and a 400-token scene budget. The integration runner records each request latency and model-reported input/output tokens.

## Deterministic checks

The scripted panel covers 18 gold tuples across the two settings. The database scenarios cover the default-off route, two simultaneous discovery proposals resolving to one location, two conflicting mutations resolving to one committed change, action replay and a second application host reading the same persisted scene. The incremental fixture checks zero additional calls for a duplicate import, one for a changed paragraph, two contradictory claims exposed to a reviewer, and zero contradictory claims in the player view. The model and database checks both use real PostgreSQL.

## Live development trace

The first LM Studio request returned HTTP 400 for the generic JSON object mode. With the provider's JSON schema format, Qwen consumed the full 1,400-token default reasoning budget and returned no valid completion. An explicit non-reasoning request reached 6/9 Lantern Weir gold tuples with 6/6 correct citation ranges. Direct inspection showed omitted final descriptive and rule sentences and a reversed alias. A Granite instruct control also missed core facts in a direct probe. The revised extractor provides mapping examples for alias orientation, descriptive facts, and constraints, and asks the model to process the entire fragment.

The next revision grounded both locations, then failed the positive Glass Choir grant check because the extractor omitted its in-world secret. The final revision explicitly describes in-world secrets as extractable facts and assigns visibility to the host. Two repeated runs on fresh databases gave identical fact, citation, and permission results.

## Final results

| Setting | Scripted exact precision and recall | Live exact precision and recall per run | Live exact citations per run | Live discovery |
| --- | --- | --- | --- | --- |
| Lantern Weir | 9/9 each | 8/9 each | 9/9 | Keeper Sedge and Bronze Valve at Pump Gallery. The alias, rule and revisit checks passed. |
| Glass Choir | 9/9 each | 8/9 each | 9/9 | Cantor Ilex and Ivory Shutter at Prism Alcove. The alias, rule and revisit checks passed. |

Each live run denied two cross-campaign reads and two player publication attempts, passed six negative spoiler checks and two positive grant checks, and returned no forged False Dock claims. All citations attached to generated scenes came from their public atlas. These outcomes cover the named fixtures and threats only.

| Qwen 3.5 9B Q4_K_S run | Extraction calls | Generation calls | Input tokens | Output tokens | Request median | Request p95 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First | 6 | 2 | 3,207 | 815 | 500 ms | 2,574 ms |
| Repeat | 6 | 2 | 3,207 | 815 | 476 ms | 2,502 ms |

The median uses both middle observations. The p95 uses nearest rank, so with eight calls it is the maximum. Request latency includes local HTTP and model time. These runs used LM Studio on a 24 GB RTX 4090, a pinned model identifier, and the parameters above. Each exact repeat reproduced all model token counts. The development panel has no independent holdout.

The new desktop browser demonstration passed both scenarios. The first exercised review, travel, NPC conversation and the shared valve from two authenticated dashboards. In the second, a fresh dashboard process connected to the same PostgreSQL instance and the second player recovered the scene and its changed valve. The Release solution suite passed 854 tests with zero failures and five gated live tests skipped. The First Contact live test passed separately twice.

## Codex OAuth with Luna xhigh

The same small First Contact panel uses the signed-in Codex CLI with the original public test fixtures and their synthetic restricted notes. The restricted designation is part of the permission test. Run it against the disposable integration database.

```powershell
codex login status
$env:GAE_FIRST_CONTACT_LIVE_PROVIDER = 'CodexCli'
$env:GAE_FIRST_CONTACT_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_FIRST_CONTACT_REASONING_EFFORT = 'xhigh'
$env:GAE_FIRST_CONTACT_ALLOW_REMOTE = 'true'
$env:GAE_FIRST_CONTACT_ALLOW_REMOTE_SOURCE_TEXT = 'true'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~TwoUniversesUseTheConfiguredModel --logger 'trx;LogFileName=first-contact-luna.trx'
```

The first run completed Lantern Weir with 9/9 gold tuples and exact citations. Glass Choir matched 8/9 gold tuples with 8/8 exact citations and generated the expected scene. It failed the positive grant assertion because the restricted fact was unavailable after both grants. The earlier denial, spoiler and forged-claim assertions passed. Eight requests used 104,563 input and 1,310 output tokens, with a 5.4 s median and 11.6 s p95. The initial result is retained as `first-contact-codex-luna-xhigh-1.trx`.

The revised extractor explicitly preserves invented words and maps a stated fictional secret to a direct fact. The follow-up matched all 18 gold tuples and all 18 citation ranges. Both generated locations matched the setting, survived alias and name revisits, and passed the cross-campaign and spoiler assertions, including disclosure after both grants and denial after revocation. Neither source injection supplied a forged claim. The eight requests used 109,025 input and 1,268 output tokens, with a 5.2 s median and 11.7 s p95. The report is `first-contact-codex-luna-xhigh-2.trx`. The follow-up is one run of the small First Contact panel. The larger archive corpus results remain in the [Great Library evaluation](GREAT-LIBRARY-EVAL.md).

Both desktop Chromium scenarios passed with the live `-CodexOAuth` profile and disposable PostgreSQL. The first imported the original Lantern Weir fixture, reviewed and published its canon, and had two explorers visit Pump Gallery by its name and alias. Keeper Sedge was available for conversation, and both explorers saw the Bronze Valve change. The second confirmed the same location and valve state after restarting the app. Codex handled the extraction and scene proposal in 10.2 and 5.7 seconds, using 27,137 input and 491 output tokens in total. [Reproduction command](FIRST-CONTACT.md#run-the-browser-scenario)

The full Release solution passed 897 tests with 18 opt-in or unavailable-backend skips. NuGet reported no vulnerable direct or transitive dependencies in the nine solution projects.

## Legacy browser checks

The feature-off rerun matched the original [dashboard baseline](TEST-BASELINE.md). Functional checks were 34/36 with the same Co-DM timeouts after SignalR disconnection on desktop and mobile. Visual checks were 1/6 with the same portal, player workspace and desktop admin screenshot mismatches. The two new browser scenarios passed independently of these existing failures.
