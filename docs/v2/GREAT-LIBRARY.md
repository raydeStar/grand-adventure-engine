# The Great Library

The First Contact dashboard can queue source documents, review individual claims, and release their evidence into campaign play. The library requires both `FirstContact__Enabled=true` and `FirstContact__Library__Enabled=true`. Enable Uncharted separately to use its campaign and character flow.

## Run the original harbor demonstration

Start Docker and run the following from the repository root in PowerShell. The demonstration uses the original Lantern Weir fixture, an isolated dashboard, temporary PostgreSQL, and the host's ChatGPT sign-in for Codex OAuth with `gpt-5.6-luna` at `xhigh`. Install the Playwright Chromium browser with `npm run test:e2e:install` if it is missing.

```powershell
codex login status
pwsh -NoProfile -File scripts/test-first-contact.ps1 -Library -CodexOAuth
```

The first browser signs in as GM, enrolls two players, imports an HTML ledger, corrects a claim while preserving its quote, reviews the remaining direct claims, and releases the evidence at campaign point 2. Both players travel to the same location using the name and its alias. One activates the valve and the other sees the change. A new dashboard process then opens the same database and verifies the corrected claim, the absence of pending inferences in the player view, and the valve. The script prints its log directory and tears down the temporary server and database. For a deterministic test without live model calls, use `-Library -Scripted`.

## Import and release a source

1. In **First Contact → Manage campaign**, create or select a campaign and enroll its dashboard accounts. The narrator voice helps set the atmosphere for generated scenes.
2. Choose a stable source ID, its format, and a visibility level. Upload text, Markdown, HTML, PDF, or EPUB. The same source ID updates the existing source. A wiki import takes an approved HTTPS article URL and a page limit.
3. Watch **Import activity**. A cancellation or recoverable failure keeps completed segment checkpoints for **Retry import**. A new source revision appears once the whole job has completed.
4. Use **Review claims** on the source, then open a claim's citation to check the quote and source locator. Approve, reject, or correct the claim. Corrections retain the extracted claim and citation, and review notes remain visible to the GM.
5. To schedule access, set **Release at point** before approving claims and advance the campaign timeline when that lore belongs in play. Sources marked **Grants required** also require a reader grant. In **Restricted knowledge**, enter the source ID and choose a player by username or an NPC by name and location. The NPC picker shows the owner of a private introduction when two residents share a name. Set setting and rules priorities separately. A higher priority wins when eligible comparable claims disagree. Equally ranked conflicts require a GM decision before they can ground play.
6. Players can search the encyclopedia and travel to a released place by its name or a reviewed alias. First Contact supports talking to the NPC and changing the shared fixture. The Uncharted workspace also draws on eligible library evidence for origin and exploration proposals.

After changing the library's extraction profile, queue a fresh import against the latest revision to compile that source with the new settings. Matching claims with the same source evidence retain their review decisions. A new claim stays pending until a GM reviews it. With the same extraction profile, an unchanged document reuses its revision.

## Private deployment settings

| Setting | Purpose |
| --- | --- |
| `FirstContact__Model__Provider`, `FirstContact__Model__Name`, `FirstContact__Model__ReasoningEffort` | For Codex OAuth, use `CodexCli`, `gpt-5.6-luna`, and `xhigh`. See the [First Contact setup](FIRST-CONTACT.md#play-manually). |
| `FirstContact__Model__AllowRemote` and `FirstContact__Library__AllowRemoteSourceText` | Set both to `true` for the Codex OAuth profile when the campaign sources and gameplay context are authorized for remote processing. |
| `FirstContact__Model__Endpoint` | Configure the endpoint when using a chat-completions provider. Use a loopback endpoint for locally processed material. |
| `FirstContact__Models__LibraryExtraction` | Optional overrides for the library extractor. It inherits the main model settings by default. |
| `FirstContact__Models__Proposal` | Optional overrides for exploratory mechanics and scene proposals. |
| `FirstContact__Models__CreativePlanning` | Optional overrides for creative planning calls, including the opt-in NPC agenda. |
| `FirstContact__Models__Narration` | Optional overrides for scoped NPC replies. |
| `FirstContact__Library__Wiki__AllowedHosts__0` | Exact permitted wiki hostname. Add numbered entries for other hosts. An empty allowlist disables external wiki fetching. |
| `FirstContact__Library__Wiki__MaxPages` | Per-import article budget. Defaults to eight. |
| `FirstContact__Library__Wiki__MaxBytes` | Total response budget. Defaults to 4 MiB. |
| `FirstContact__Library__Wiki__DelayMs` | Minimum delay between article requests. Defaults to 750 ms. |

Keep original and derived private campaign material in private storage and use local extraction for it. Account for the extracted text and failed or cancelled uploads in PostgreSQL backups. Only allow wiki sites you are authorized to use. Fetches observe the site's crawl rules and use direct public article URLs.

Each role inherits `FirstContact__Model` values for settings it does not override. For example, `FirstContact__Models__Narration__ReasoningEffort` sets the effort for scoped NPC replies. The Codex OAuth reference profile uses the same provider, model and effort across roles.

## Prepare a scanned PDF offline

An image-only PDF fails with a missing-text error. A mixed PDF reports which pages lacked text. To preserve the original page order and numbering, run OCR on the whole PDF in an isolated local process that skips pages with existing text. For example, with Docker in Linux container mode, run the following from a private directory containing `scanned.pdf`. [OCRmyPDF Docker instructions](https://ocrmypdf.readthedocs.io/en/stable/docker.html) · [Skip existing text](https://ocrmypdf.readthedocs.io/en/stable/advanced.html#when-ocr-is-skipped)

```powershell
$inputPdf = (Get-Item -LiteralPath './scanned.pdf').FullName
$outputFolder = (New-Item -ItemType Directory -Path './ocr-output').FullName
docker run --rm --network none `
  --mount "type=bind,source=$inputPdf,target=/input.pdf,readonly" `
  --mount "type=bind,source=$outputFolder,target=/output" `
  jbarlow83/ocrmypdf-alpine --mode skip --output-type pdf --optimize 0 /input.pdf /output/searchable.pdf
```

Upload `ocr-output/searchable.pdf` under the same source ID, then compare important claims and page references with the original scan before approval. Retain the original file alongside the derived PDF. The archive records the hash of the uploaded searchable copy.

See the [architecture decisions](GREAT-LIBRARY-ADR.md), [verification results](GREAT-LIBRARY-EVAL.md), and [private Discord setup](DUNGEON-SPEAKS.md).
