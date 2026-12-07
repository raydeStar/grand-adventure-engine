# The Dungeon Speaks

Two expeditioners can open private adventures in Discord DMs, meet in a generated shared location, fight and acquire equipment, and hand the game to a human GM. Uncharted gameplay requires `FirstContact__Enabled` and `FirstContact__Uncharted__Enabled`. The Discord adapter also requires `FirstContact__Uncharted__DiscordEnabled`.

## Reproduce with the fake Discord gateway

Run from the repository root with the .NET 10 SDK and Docker in Linux container mode. The test starts disposable PostgreSQL and uses an original campaign and deterministic model and dice responses.

~~~powershell
dotnet test tests/GAE.Integration.Tests -c Release --filter 'FullyQualifiedName~DiscordAndDashboardShareOneExpedition|FullyQualifiedName~DiscordOutboxReconcilesAnExpiredLease' --logger 'console;verbosity=detailed'
pwsh -File scripts/test-first-contact.ps1 -Uncharted -Scripted
~~~

The scenario exercises Discord and dashboard identity, all three origin modes, private convergence, natural dialogue, combat and enemy turns, healing, loot, equipment, XP, a paused tabletop handoff, creature defeat approval, and replay against a restarted host. See the [evaluation](DUNGEON-SPEAKS-EVAL.md), [transcript](DUNGEON-SPEAKS-TRANSCRIPT.md), and [architecture decisions](DUNGEON-SPEAKS-ADR.md).

## Verify on a private Discord server

1. Provision PostgreSQL and use private environment variables for the database connection and dashboard passwords. Set `DashboardAuth__AllowRegistration=true` temporarily if the two test accounts need to register. For the original fictional test campaign below, verify the host's Codex OAuth sign-in and start the app on loopback. [Host setup](../setup-guide.md)

   ~~~powershell
   codex login status
   $env:FirstContact__Enabled = 'true'
   $env:FirstContact__Uncharted__Enabled = 'true'
   $env:FirstContact__Uncharted__DiscordEnabled = 'true'
   $env:FirstContact__Library__Enabled = 'true'
   $env:FirstContact__Model__Provider = 'CodexCli'
   $env:FirstContact__Model__Name = 'gpt-5.6-luna'
   $env:FirstContact__Model__ReasoningEffort = 'xhigh'
   $env:FirstContact__Model__AllowRemote = 'true'
   $env:FirstContact__Library__AllowRemoteSourceText = 'true'
   $env:LmStudio__Provider = 'CodexCli'
   $env:LmStudio__Model = 'gpt-5.6-luna'
   $env:LmStudio__CodexReasoningEffort = 'xhigh'
   $env:Discord__Token = Read-Host 'Private test bot token' -MaskInput
   dotnet run --project src/GAE.Dashboard.Api --no-launch-profile --urls http://127.0.0.1:5080
   ~~~

   Apply the remote flags only in a deployment whose sources and gameplay context are authorized for remote processing. For a campaign that requires local processing, configure a loopback chat-completions backend and use the original schema profile. [First Contact deployment settings](FIRST-CONTACT.md)

2. In the Discord developer portal, enable **Message Content Intent** on your test bot. Add it to an invite-only server. For its private announcement channel, enable **View Channel**, **Send Messages**, **Read Message History** and **Embed Links** so it can send and reconcile delivery references. Allow DMs with the bot and turn on Developer Mode so you can copy Discord user and channel IDs. [Discord message operations](https://docs.discord.com/developers/resources/message#create-message).
3. In the dashboard, create a First Contact campaign, enrol two dashboard accounts, and upload the original Department of Downward Mobility document. Follow the library review steps to release its setting claims. In **Uncharted Territory → GM controls**, save the campaign personality, review the starting allowances under **Starting rules**, and pin the approved rules before players begin. Under **Discord access**, link each verified Discord user ID to its dashboard account and optionally enter the announcement channel ID. [Original campaign fixture](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/department-of-downward-mobility.md) · [Library review steps](GREAT-LIBRARY.md)
4. DM `join <campaign-id>` from both accounts. Try `origin described <idea>`, `origin random`, and `origin high-chaos`. Use `reroll` and `accept <revision>`. Check that each `map` shows only that player's introduction and that the announcement channel is quiet. A third, unlinked Discord account should receive a generic denial for the same campaign ID.
5. From both accounts, send `go expedition trail`. Send `Follow the ventilation shaft` and use `map` to see the other explorer when both arrive. Some live routes require working a release or choosing a second path. Search an unfamiliar part of the location. Try `ask <NPC> about <topic>` and, when a creature appears, `attack <creature>`. Inspect `sheet`, `inventory`, and `journal` from Discord and compare them with the dashboard.
6. In **GM controls**, set a shared rendezvous, pause one player and then the campaign, and verify that both transports enforce the same pause. Stage an intervention and review it before applying it. Resume play. Restart the dashboard against the same PostgreSQL database and confirm both Discord sessions, scenes, and character sheets recover.

Transcript content and Discord IDs in the automated test are fictional. Live Discord connectivity requires the private-server check above. The first licensed campaign pilot remains a separate delivery.

## Try the opt-in source-anchor profile

Select **Chaos Theory · measured source anchors** under **Manage campaign → Optional campaign systems → Exploration profile** to apply the measured settings to one campaign. Save the selection. Dashboard and Discord turns use the same choice. The deployment-wide settings below remain available for reproducing the original comparison. [Campaign setup](SYSTEM-MALFUNCTION.md)

~~~powershell
$env:FirstContact__Uncharted__ProposalTransport = 'schema'
$env:FirstContact__Uncharted__NarrativeMemory = 'false'
$env:FirstContact__Uncharted__Agendas = 'false'
$env:FirstContact__Uncharted__GroundedDialogue = 'true'
$env:FirstContact__Uncharted__EncounterDirector = 'true'
$env:FirstContact__Uncharted__EncounterConsequences = 'true'
$env:FirstContact__Uncharted__ArrivalAnchors = 'true'
$env:FirstContact__Uncharted__ConsequentialPassages = 'true'
$env:FirstContact__Uncharted__SidePassageDiscoveries = 'false'
$env:FirstContact__Uncharted__ClueFollowUps = 'true'
$env:FirstContact__Uncharted__RouteAwareClues = 'false'
$env:FirstContact__Uncharted__RoomLeads = 'true'
$env:FirstContact__Uncharted__LocalExploration = 'false'
$env:FirstContact__Uncharted__OmitProposalExamples = 'true'
~~~

Name the campaign **Department of Downward Mobility** or **Soundings of Arum** to match the subject in the original sources. Import the setting and its companion notes under separate source IDs. Review and release their public facts and cultural details alongside the setting constraints. The notes describe practices and events for the model to draw on during discoveries. [Department setting](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/department-of-downward-mobility.md) · [Department notes](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/department-setting-notes.md) · [Arum setting](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/soundings-of-arum.md) · [Arum notes](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/arum-setting-notes.md) · [Measured comparisons](CHAOS-THEORY.md#matched-source-rich-adventures)
