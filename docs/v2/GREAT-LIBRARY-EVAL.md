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

## Browser baseline

The legacy Co-DM disconnect timeouts and the unrelated dashboard screenshot differences are documented in the [browser baseline](TEST-BASELINE.md). This verification ran the two new Great Library cases. Their result applies to the First Contact import, review, exploration, and restart flow exercised here.
