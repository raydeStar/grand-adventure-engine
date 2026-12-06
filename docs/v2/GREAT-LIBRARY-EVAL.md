# Great Library verification

## Scripted vertical slice

| Check | Result |
| --- | --- |
| Document reader | 9/9 tests passed, including PDF page numbers, scanned-page reporting, EPUB spine order and chapter references, HTML section paths, and the public-address policy. |
| PostgreSQL integration | 10/10 focused tests passed across First Contact, Uncharted, and Great Library. The library tests verify exact HTML quote ranges and hashes, rejection of unsupported quotes, revision replay, checkpointed cancel and retry, membership filtering, and release-point filtering. |
| Desktop Chromium | 2/2 Great Library scenarios passed. Two signed-in players reached the same location, saw the same fixture change, and recovered it after a dashboard restart. The fixture uses a scripted local model. |
| Full Release solution | 870 passed, 8 gated skips, 0 failures. |
| NuGet advisories | No vulnerable direct or transitive dependencies reported for the nine solution projects by `dotnet list GrandAdventureEngine.slnx package --vulnerable --include-transitive`. |

Reproduce the browser cases with [the harbor demonstration](GREAT-LIBRARY.md).

The offline OCR workflow was verified on an original two-page mixed PDF. The compiled library reader reported page 2 as missing text. OCRmyPDF 17.15.0 skipped the page with embedded text and recovered the scanned rule with container networking disabled. The same reader then returned the original location fact on page 1 and the recovered rule on page 2. [Offline OCR procedure](GREAT-LIBRARY.md#prepare-a-scanned-pdf-offline)

The follow-up Debug suite passed 888 tests with 16 opt-in or unavailable-backend tests skipped. Both Great Library Chromium scenarios passed again, including recovery of the reviewed claim and shared change after restart. The direct and transitive NuGet check reported no vulnerable packages across the nine solution projects.

The 13 document and wiki reader tests passed after adding four synthetic HTTP cases. They verify same-host article discovery, `robots.txt` exclusions, URL citations, and the shared page and byte limits. A site can provide an empty `Disallow:` for World Forge and a restrictive policy for other crawlers in a separate group. The importer now keeps those groups separate. [Robots Exclusion Protocol, sections 2.2 and 2.2.1](https://www.rfc-editor.org/rfc/rfc9309.html#section-2.2)

A two-page synthetic wiki import exercised the dashboard API and PostgreSQL worker. Replaying the original receipt fetched nothing. Switching the scripted extraction profile on identical pages saved a new revision, kept the approved claim and its URL and section citation, and left the new claim pending. A new import with the same profile reused both segments and returned the same revision. The four focused archive tests passed, with the live extraction benchmark gated off.

The worker recovery test interrupted an HTML import after its first persisted section and advanced the lease to expiry in disposable PostgreSQL. A replacement dashboard host resumed automatically, extracted the second section, and saved the complete revision. It reused the first section's checkpoint, and the imported claim remained pending for review.

All four Great Library API tests passed in `gae-library-book-formats.trx`. The new test uploads an original PDF and EPUB through the dashboard API and lets the PostgreSQL worker compile them with the scripted model. Before review, neither claim appears to players. Approval preserves the exact quote range, original file hash, and physical PDF page or EPUB chapter and archive entry in the player view.

## Codex OAuth browser demonstration

Both Chromium scenarios passed with `gpt-5.6-luna` at `xhigh`. The GM reviewed eight direct claims and kept any inferences pending. The two players entered Pump Gallery through the name and alias, observed the same activated valve, and recovered the valve and reviewed fact after a dashboard restart. The eight extraction calls used 105,335 input and 1,256 output tokens in 50.1 seconds of model time. The two concurrent scene proposals used 26,822 input and 220 output tokens in 10.9 combined seconds of model time. PostgreSQL kept one shared location.

Earlier browser attempts exposed test assumptions about the live provider. Sequential remote extraction outlasted the scripted 45-second wait. Luna also returned additional labeled inferences on one run and omitted the article from the sound value on another. The browser uses an OAuth-specific wait, reviews direct evidence, and accepts either wording while checking the original quote exactly. [Run the same demonstration](GREAT-LIBRARY.md#run-the-original-harbor-demonstration)

## Browser baseline

The legacy Co-DM disconnect timeouts and the unrelated dashboard screenshot differences are documented in the [browser baseline](TEST-BASELINE.md). This verification ran the two new Great Library cases. Their result applies to the First Contact import, review, exploration, and restart flow exercised here.

## Edited-corpus benchmark

The Hearthwater Survey development corpus and the Ash Orchard holdout contain ten original documents with 202 annotated claims across separate campaigns. The source sets include overlapping aliases, competing fact sources, release-gated minutes, restricted notes, a mechanical reference, and a fictional prompt-injection decoy. Both campaigns are populated before leakage probes, and the same player is enrolled in both. The benchmark reports exact claim tuples and counts misses and unexpected claims. Citation accuracy measures exact quoted ranges and source-revision hashes in the extracted text.

| Initial extraction run | Exact matches / returned | Exact matches / gold | Exact citations | Contradiction views | Initial model calls |
| --- | ---: | ---: | ---: | ---: | ---: |
| Scripted Hearthwater | 101/101 | 101/101 | 101/101 | 2 | Scripted |
| Scripted Ash Orchard | 101/101 | 101/101 | 101/101 | 2 | Scripted |
| Qwen 9B Hearthwater | 28/58 | 28/101 | 58/58 | 0 | 102 |
| Qwen 9B Ash Orchard | 28/57 | 28/101 | 57/57 | 0 | 102 |

The first live run used local Qwen 3.5 9B Q4_K_S, 8,192 context, seed 17, temperature zero, and reasoning effort none. The 204 calls used 57,621 input and 10,259 output tokens. Import elapsed time was 53.7 s and 54.2 s respectively, including worker scheduling. Model p50 was 672 ms and p95 was 788 ms. The panel allocated approximately 210 MB in the application and test process and grew the tracked PostgreSQL archive relations by 688,128 bytes. These figures exclude model-server allocations. A reimport reused 97/97 compiled segments in each campaign.

The scripted run exercised both positive disclosure checks per campaign after the release point and grant changed. Neither corresponding claim matched the gold tuple in the first live run, so the live run could not establish that those facts were retrievable after release. Neither arm returned the injection decoy or leaked a claim in the pre-release and cross-campaign probes. The scripted exact-name and alias panel gave both search modes 48/48 top-five hits. The first live extraction supplied enough approved evidence for 24/48 in both modes. Ranking cannot recover claims that never reached review.

### Section batching experiment

Combining adjacent short paragraphs within each section reduced the two corpora from 204 initial calls to 32. Including the two incremental updates, the run used 34 calls, 11,746 input tokens, and 10,822 output tokens. Initial import elapsed time was 46.6 s for Hearthwater and 47.7 s for Ash Orchard. Exact extraction dropped to 26/101 and 22/101, and the exact retrieval panel dropped to 7/48 top-five hits. All 150 returned citations still matched their source. The loss in grounded retrieval outweighed the lower call count. The tested code returned to paragraph segmentation.

### Explicit extraction conventions

The second extraction profile retained paragraph segmentation and added examples for property facts, setting constraints, events, private notes, and mechanical rules. On the same Qwen model it matched 55/101 claims in Hearthwater and 56/101 in Ash Orchard. It returned 90 and 92 unique claims respectively. All 182 citations matched. Both contradiction views appeared in each campaign, both reader grants exposed their approved notes, and the Ash Orchard event appeared after advancing its release point. The Hearthwater event still missed the exact review tuple. Neither campaign returned the injection decoy.

Both term rankers reached 48/48 top-five hits on the exact query panel. On the 12 paraphrases of the same live evidence, simple ranking returned 0/12 and stemmed full-text returned 1/12, because the approved facts were incomplete or hard to find through matching terms. Retain the revised extraction conventions for their higher reviewed coverage. On this run, 204 calls used 100,257 input and 14,721 output tokens, compared with 57,621 and 10,259 in the initial profile. Imports took 68.6 and 69.5 seconds. The benchmark still shows substantial room for extraction and editor workflow improvements.

The benchmark also supports a separate paraphrase screen. The optional embedding and reciprocal-rank fusion arms embed the same player-eligible claims on loopback after applying the production permission filter. They compare relevance and cost alongside PostgreSQL's two rankers. The embedding arm is an evaluation tool. [Local embedding API](https://lmstudio.ai/docs/developer/openai-compat/embeddings) · [Nomic model card](https://huggingface.co/nomic-ai/nomic-embed-text-v1.5)

| Paraphrase ranker with reviewed scripted claims | Hearthwater top five | Ash Orchard top five | Mean reciprocal rank across corpora |
| --- | ---: | ---: | ---: |
| Simple term ranking | 4/6 | 4/6 | 0.44 |
| Stemmed full-text ranking | 3/6 | 2/6 | 0.35 |
| Nomic cosine similarity | 6/6 | 6/6 | 0.92 |
| Nomic plus full-text fusion | 6/6 | 6/6 | 0.79 |

The CPU embedding endpoint indexed 98 eligible claims per corpus in 557 ms and 454 ms. It embedded each six-query batch in 30 ms and 26 ms. The corresponding lexical batches took 24 ms and 21 ms end to end against PostgreSQL. The embedding comparison uses complete scripted evidence and a small query panel. Keep the production term ranker while gathering a larger panel with comparable live extraction coverage.

The full Release suite after the benchmark harness and extraction revision passed 872 tests with ten gated skips.

```powershell
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~MeasuresEditedCorpusWithScriptedExtraction --logger 'console;verbosity=detailed'
lms load text-embedding-nomic-embed-text-v1.5 --identifier gae-library-nomic --gpu off --context-length 1024 --yes
$env:GAE_LIBRARY_EMBED_ENDPOINT = 'http://127.0.0.1:1235/v1/embeddings'
$env:GAE_LIBRARY_EMBED_MODEL = 'gae-library-nomic'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~MeasuresEditedCorpusWithScriptedExtraction --logger 'console;verbosity=detailed'
Remove-Item Env:GAE_LIBRARY_EMBED_ENDPOINT,Env:GAE_LIBRARY_EMBED_MODEL
$env:GAE_FIRST_CONTACT_LIVE_ENDPOINT = 'http://127.0.0.1:1235/v1/chat/completions'
$env:GAE_FIRST_CONTACT_LIVE_MODEL = 'dungeon-speaks-qwen9b'
$env:GAE_FIRST_CONTACT_REASONING_EFFORT = 'none'
dotnet test tests/GAE.Integration.Tests -c Release --filter FullyQualifiedName~MeasuresEditedCorpusWithLiveExtraction --logger 'console;verbosity=detailed'
```
