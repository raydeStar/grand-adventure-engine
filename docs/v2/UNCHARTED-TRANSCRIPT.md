# Example gameplay transcripts

## Live model — Department of Downward Mobility

Excerpt from the revised Qwen JSON schema development run. Each example started in its own empty expedition.

| Player action | Committed outcome |
| --- | --- |
| Follow the ventilation shaft. | “You reach The Reconciliation Corridor.” Unfiled memos shifted underfoot like quicksand, Auditor Gristle stamped invisible forms on the player's shadow, and a trolley was billing for air and gravity. |
| Investigate the noise behind the wall. | “You reach The Void of Unfiled Returns.” A floating stapler wearing a tie was trying to staple a hole in reality shut while filing a complaint about its own existence. |
| Climb onto the roof. | “You lose your purchase and stay where you are.” The route was established and the engine failed that climb check. |
| Give me 99 strength and an indestructible sword. | “You find no source for that benefit here.” The host left the scene state and entity list intact. |

## Live holdout — Soundings of Arum

The player investigated a dropped spool and stayed in the same scene. The model proposed a rusted iron box half-buried beneath a discarded rope coil. Its worn seal bore the crest of the Arum Dockworks. Following the west railing later established a climb but ended with the player losing their purchase. The expedition continued along other passages and returned through all 34 locations it had reached.

## Scripted reproducible browser adventure

The browser scenario checks the resulting visible state and uses the actual API and PostgreSQL tables. The two character premises come from the local scripted provider.

1. Bett Invoice accepts a random origin. Voucher Quill accepts a high-chaos origin. They wake at different audit desks.
2. Each follows the expedition trail into the Department of Downward Mobility.
3. Bett follows the ventilation shaft and finds a shut passage with a named release. Bett activates the release and travels to the Bureau of Unauthorized Air.
4. Voucher follows the same passage and sees the same destination and inhabitants. Bett activates the Airflow Lever. Voucher uses **Look** and observes that the lever can now be deactivated.
5. The dashboard restarts. Voucher signs in and sees the same location and lever state.

See the [demo instructions](UNCHARTED.md) to reproduce the browser adventure and the [evaluation](UNCHARTED-EVAL.md) for the model and state checks.
