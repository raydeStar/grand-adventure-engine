# System Malfunction

The Last Intermission is an original game show played inside a theatre whose curtains predict the weather. A player can improvise a cue on a real stage prop, draw the attention of Foldaway Weather, earn a sealed prize, and meet another player at a shared checkpoint. The dashboard and Discord use the same character, inventory, contracts and clock. [Original playbill](../../src/GAE.Dashboard.Api/wwwroot/campaigns/last-intermission.md) · [Example policies](../../src/GAE.Dashboard.Api/wwwroot/campaigns/last-intermission.json)

## Reproduce the demonstration

From the repository root, use .NET 10, Docker with Linux containers, PowerShell 7 and Node with the repository's Playwright Chromium installed. The .NET test starts isolated PostgreSQL. The browser launcher creates its own database, credentials and loopback dashboard, restarts the dashboard, and prints the artifact directory. Existing games can stay running.

```powershell
npm ci
npm run test:e2e:install
dotnet test tests/GAE.Integration.Tests -c Release --filter 'FullyQualifiedName~SystemMalfunctionTests' --logger 'console;verbosity=detailed'
pwsh -File scripts/test-first-contact.ps1 -SystemMalfunction -Scripted
```

The .NET scenario exercises all three origin modes and two converging players. The Chromium scenario exercises the GM editor and the original User Flow. Add `-CheckLegacyBrowser` to the browser command to run the historical Co-DM and visual cases separately. For the two-player live run, sign in to Codex with ChatGPT, then run the following in a fresh PowerShell shell. The fixture sends its original material to the selected provider. No bot token is needed.

```powershell
codex login status
$env:GAE_SYSTEM_MALFUNCTION_LIVE = '1'
$env:GAE_UNCHARTED_LIVE_PROVIDER = 'CodexCli'
$env:GAE_UNCHARTED_LIVE_ALLOW_REMOTE = 'true'
$env:GAE_UNCHARTED_LIVE_MODEL = 'gpt-5.6-luna'
$env:GAE_UNCHARTED_LIVE_REASONING = 'xhigh'
dotnet test tests/GAE.Integration.Tests -c Release --filter 'FullyQualifiedName~SystemMalfunctionLiveTests' --logger 'console;verbosity=detailed'
```

## Set up a campaign

On a persistent dashboard enable `FirstContact__Enabled`, `FirstContact__Uncharted__Enabled` and `FirstContact__Library__Enabled`. For Discord, also enable `FirstContact__Uncharted__DiscordEnabled` and supply the bot token outside the repository. The opt-in announcer inherits the First Contact model. Configure an override under `FirstContact__Models__SystemAnnouncer` if needed. Sending private event captions to a remote provider needs the same explicit remote-source consent as other private context. [Provider and Discord setup](DUNGEON-SPEAKS.md#verify-on-a-private-discord-server)

1. Sign in as a GM, open `/first-contact.html`, and expand **Manage campaign**. Create a campaign with ID `last-intermission` and name **The Last Intermission**.
2. Under **Import a library source**, upload the original playbill as `playbill`. Choose its audience. Use public access for this example.
3. After the import completes, open **Review claims**. Check the quotation and source location of each claim before approving it. Set grants and release points for restricted material.
4. Under **Starting rules**, inspect the world and its starting allowances, then choose **Approve starting rules** before character creation.
5. Under **Scene personality**, set the humor, danger, pace and other voice settings. Give scene narration its own voice. The sample's announcer represents the theatre's Continuity Desk.
6. Under **Optional campaign systems**, load **The Last Intermission** example. Review each of the six switches, the per-character reward budget and the announcer. Choose **Chaos Theory · measured source anchors** for the tested exploration profile. Expand the policy editor to change milestone thresholds, reward weights, interests, sponsor terms and phases. The catalog lists valid item IDs. Save the settings.
7. Under **Progression and tabletop handoff**, choose a shared checkpoint and required attendance through the phase policy. The sample uses `expedition-region` for two players. Check attendance, advance in-world time, pause or resume, and open the GM dossier here. The example's Green Room appears under the campaign name in the shared region.
8. Under **Invite players**, enrol registered dashboard usernames and give them the player invitation link, `/?campaign=last-intermission`. For Discord, link verified accounts and select a shared announcement channel in the GM dossier. Player commands and prize details go through DMs.

## Play and policy reference

| Player or GM action | What the game records |
| --- | --- |
| Describe, randomize or request a high-chaos origin | Preview, revise or reroll before accepting. Acceptance creates private starting history and validated starting gear. |
| `improvise a rain solo with Paper Thunder Crank` | The server checks an existing idle feature and rolls the action. A successful change can earn a milestone, popularity, a box and a sponsor invitation. Rewording the stunt on the same prop earns no extra credit. |
| Open **Backstage** in User Flow, or DM `backstage` | See the character's awards, audience interests, offers, boxes, safe shared notices and current phase. Discord lists identifiers for commands. |
| `accept offer <id>` or `decline offer <id>` | The sponsor's offer is optional. Its saved terms specify a condition, reward and window measured in that character's distinct meaningful actions. Fulfillment pays once and adjusts standing. |
| `open box <id>` | Reveal a validated, already-drawn prize, credit the inventory and gold, and save the opening receipt. Retrying returns the original result. Discord sends structured prize details in a DM embed. |
| `go expedition trail`, then follow the same route | Private starting rooms lead to a shared set. Both players observe the same place, occupants and changed props. |
| Return to the checkpoint and `check in` | The GM can hand the game to the tabletop once enough checked-in characters are physically present. Handoff pauses digital turns. Resume explicitly. |
| **Refresh drafts** in the GM editor | Compare optional original AI wording with its recorded event. Approval changes private display text. The event receipt and grants remain authoritative. |

Milestones accept ordered thresholds, an optional repeat interval after the last threshold, a cooldown in distinct meaningful actions and a gold award. A reward pool sets its trigger, frequency, theme and weighted table of rarities. An entry may grant catalog gear, gold, or both. The budget is cumulative per character and includes gear value and promised sponsor gold. A depleted budget can leave an earned title without a payout. Audience weights accept positive, zero and negative values. Popularity can gate an optional sponsor offer. The sample sets that gate to zero. Phase deadlines produce a GM-clock event. Calendar time never advances the campaign.

## The First Descent readiness

- [x] A setting-agnostic game-show campaign can reach a shared location from different private origins, grant validated rewards, and pause for a human GM.
- [x] The GM can review source claims, choose rules and personality, enable each system independently, and invite players. The original public fixture is sufficient to reproduce the demonstration.
- [ ] Obtain an authorized private copy of the DCC campaign material and tabletop rules. Record revision, allowed uses, approved storage and whether each provider may process the material. Keep it outside the public repository.
- [ ] Have the GM review priority facts and contradictions against the source, including early, middle and late sections. Set actor grants, spoiler boundaries and release points. Verify them using actual player and NPC identities.
- [ ] Map starting benefits, level restrictions, reward rarity, sponsor obligations, popularity and phase deadlines to reviewed rule citations. Mark house rules explicitly and get the GM's sign-off.
- [ ] Author and review the licensed campaign's narrator and system personalities, progression and handoff. Verify an authorized private introductory scenario and shared scene on the intended host.
- [ ] Rehearse with the real private Discord bot and channel, inspect a DM embed and shared recap, and agree on a simultaneous-player latency and model-usage budget.
- [ ] During **The Grand Playtest**, have independent players and a human GM play the full session and record usability, pacing, mechanical fidelity and any spoilers.

[Design decisions](SYSTEM-MALFUNCTION-ADR.md) · [Evidence, transcripts and limitations](SYSTEM-MALFUNCTION-EVAL.md) · [Implementation backlog](BACKLOG.md)
