# System Malfunction decisions

## Project committed turns inside the existing campaign transaction

Each campaign has six independent switches and one versioned policy document. An unconfigured campaign follows its existing gameplay and award paths. A configured campaign projects the committed turn into its enabled systems under the campaign row lock. The turn, its event ID, character mutation, discovery, prize entitlement, sponsor progress and public outbox entry commit together. No new service deployment is required. [Turn implementation](../../src/GAE.Engine/WorldForge/FirstContactStore.UnchartedPlay.cs) · [Migration](../../src/GAE.Engine/Data/Migrations/20261207100000_AddCampaignSystems.cs)

The event classifier uses authoritative outcomes and the affected entity or place. For example, an improvisation must change an idle prop, and a social success requires a successful recorded interaction. A unique key on campaign, actor, event kind and subject limits repeated scoring. Reading a sheet, retrying a request, or changing the wording of a command cannot manufacture a new subject. Thresholds and cooldowns run on that character's distinct meaningful actions. Policies and the campaign phase are rechecked after a slow model call. A simultaneous read-only look can rebase onto a newer version of the same location. Mutating commands retain their existing version checks. [Event projection](../../src/GAE.Engine/WorldForge/FirstContactStore.ShowEvents.cs)

## Reserve value before a player can spend it

Each character has one campaign reward budget shared by achievements, prize containers and sponsor contracts. At issue time the server filters the pool by pinned templates, level and remaining budget. The dice engine draws once from eligible weighted entries. The chosen prize and its reserved value survive later policy edits. Opening validates the saved item and writes the actual inventory, gold and opening action ID atomically. An accepted contract reserves its promised gold and releases that reserve if the character fails its conditions. Per-character, per-phase sponsor offers keep their original terms and individual standing. [Reward implementation](../../src/GAE.Engine/WorldForge/FirstContactStore.ShowRewards.cs)

## Give the announcer cosmetic authority and a separate audience

The host emits the factual caption from committed evidence. A leased worker can ask the campaign's system announcer to select safe comic wording and draft an original title and aside. The editor sees the original beside its verified caption. An explicit GM decision publishes the draft to the owner and records the reviewer. Ordinary turns, open-ended model text and advertisements have no path to a payout. A delayed or unavailable provider leaves the printed receipt playable. [Announcer worker](../../src/GAE.Engine/WorldForge/FirstContactStore.ShowAnnouncer.cs)

Shared notices are assembled from a short vocabulary of event categories. Both endpoints of a player's turn must be shared. Public summaries aggregate previously eligible categories, and advertisements and phase labels come from the GM's public policy. Private origins, source quotes, raw player input, prize details and model drafts stay out of shared notices. Discord uses its existing durable outbox, checks the current campaign channel and broadcast policy when leasing, and reconciles deliveries with its receipt marker. A private loot embed uses the same opening receipt as the dashboard. [Discord delivery](../../src/GAE.Engine/WorldForge/FirstContactStore.UnchartedDiscordDelivery.cs)

## Advance fictional time by an explicit GM action

Player check-ins record physical attendance at a shared checkpoint. Handoff and phase advance count checked-in characters still present. A retry of a GM clock decision returns its original receipt. Handoff uses the same pause already enforced by dashboard and Discord. A phase deadline produces a notification when the GM advances past it. Personal sponsor windows count eligible events on the owner’s turns. Neither uses calendar time. [Campaign progression](../../src/GAE.Engine/WorldForge/FirstContactStore.ShowProgression.cs)

## Apply the measured exploration profile per operation

The GM can select `source-anchors` without changing flags for other simultaneous campaigns. The selection scopes the measured proposal contract, encounter palette, grounded dialogue, consequences and source-led exploration options to one operation. The model restores the previous configuration afterward. The default remains the deployment's configured profile. [Measured settings](DUNGEON-SPEAKS.md#try-the-opt-in-source-anchor-profile) · [Concurrent profile test](../../tests/GAE.Integration.Tests/UnchartedEncounterDirectorTests.cs)
