# Prioritized implementation backlog

| Order | Item | Done when |
| --- | --- | --- |
| 0 | Reproduce existing suites and track dependency restore findings | The original command, results, integration prerequisites and advisory codes are recorded. Track the dependency repair separately from World Forge. |
| 1 | Isolated text and Markdown World Forge prototype | Original-fixture tests cover hashing, versioning, stale edits, precise citations, incremental replacement, ranking and scope. |
| 2 | Campaign identity, membership and viewpoint contracts | Dashboard and Discord resolve a trusted actor and character assignment. Every campaign read or write takes explicit scope. Include denial of cross-campaign history, SignalR subscriptions and prompt evidence. |
| 3 | PostgreSQL Forge persistence and editor review | Versioned source and segment tables migrate additively. A transaction switches the active revision. Test concurrent ingest, restarts, rollback and spoiler policy on real PostgreSQL. |
| 4 | Shared graph, named movement and transactional discovery | Two characters can discover and revisit one stable location by a named edge. Commit shared events and movement atomically and exercise race/retry handling. |
| 5 | First playable shared campaign | Starting from the original note, two players discover places, talk to a generated NPC, alter a shared fixture and observe the change after reload. GM intervention and pause/resume are verified. |
| 6 | Evidence compilation and editable encyclopedia | Structured extraction yields cited claims and relationships. Review deduplication, contradictions, corrections and raw-to-approved provenance. Compile reviewed mechanical rules separately. |
| 7 | Hybrid retrieval and more source adapters | Establish a lexical baseline on original queries, then evaluate each semantic, PDF, EPUB or wiki addition against relevance, spoiler, cost and operational gates. |
| 8 | [Uncharted Territory](UNCHARTED.md) | Players can discover and revisit source-absent locations, share environmental changes, and use constrained actions with persistent consequences. The pilot explicitly tests the world-state and spoiler gates. |
| 9 | [Generative Origins](#generative-origins) | Players can describe, randomize, or request a high-chaos origin, revise it before acceptance, and play from a persistent starting scene. Private introductions can converge into the shared campaign. The milestone is complete when starting benefits carry into the standard character sheet and gameplay through the campaign's ruleset. |
| 11 | [The Dungeon Speaks](DUNGEON-SPEAKS.md) | Two authorized Discord players start privately, play together in persistent generated scenes, and hand the campaign to a GM. Verify the same character and world state from the dashboard and Discord. |
| 12 | [The Great Library](GREAT-LIBRARY.md) | A GM imports, reviews, and releases lore from several source formats. Two players can explore the resulting world after a dashboard restart. Report retrieval and extraction quality and leakage against an independent original holdout. |
| 13 | [Chaos Theory](CHAOS-THEORY.md) | Compare a pacing director, persistent story threads, NPC agendas, and separate mechanical and narrative proposals. Run the 50-turn control and two longer adventures with diverse player decisions. Use matched Codex OAuth runs with Luna at `xhigh` for current evaluations. Retain transcripts for blind review. |
| 14 | [System Malfunction](SYSTEM-MALFUNCTION.md) | Implemented and exercised in The Last Intermission. Three private origins lead to shared exploration, evidenced awards, sealed prizes, audience reactions, sponsor contracts, broadcasts and a GM handoff. [Verification and open risks](SYSTEM-MALFUNCTION-EVAL.md) |
| 15 | The First Descent | Implement the first licensed, personality-driven campaign using authorized private material and reviewed tabletop rules. Complete the [import readiness checklist](SYSTEM-MALFUNCTION.md#the-first-descent-readiness) and verify a private start through shared play with the campaign's own source. |
| 16 | The Grand Playtest | An independent human GM and players complete the onboarding, shared exploration, rewards and tabletop handoff. Record player-visible failures, rule fidelity, spoilers, pacing and cost with consent. |

## Generative Origins

The current Uncharted prototype covers the onboarding flow. Keep Generative Origins on the roadmap through rules integration and the first personality-driven pilot.

Give players three onboarding options.

- **Describe your origin** lets players describe their character and starting circumstances in their own words.
- **Random origin** generates a character and opening situation that fit the campaign.
- **High-chaos origin** emphasizes the setting's distinctive humor and absurdity within the same mechanical limits as the other options.

All three modes use the campaign's knowledge base, personality profile, current timeline, and ruleset. Generate and persist a draft with the character's background, starting circumstances and location, plausible possessions, relevant proficiencies, nearby NPCs and objects, and potential narrative hooks. Apply the campaign's knowledge permissions to origin previews and introductory play.

Players can revise or reroll a draft before committing it. The engine validates all mechanical benefits against the campaign ruleset, including starting gear, proficiencies, resources, and any other advantages implied by the background. Show the validated result before acceptance. Accepting an origin records it once as campaign history, establishes the character's starting state, and opens the scene for interactive play.

Support private introductory adventures that converge into persistent shared locations. Preserve each character's identity, possessions, and committed consequences on arrival. Apply the campaign's visibility rules to private history and discoveries, and validate any change to shared state at the point of convergence.

Verify all three onboarding modes, revision and reroll without changes to committed state, rejection of invalid starting benefits, and two private introductions that reach the same shared location. Exercise the core flow in an original setting. Plan Dungeon Crawler Carl as the first personality-driven implementation through a campaign profile. Other campaigns supply their own setting knowledge, personality, timeline, and rules through the same interfaces.
