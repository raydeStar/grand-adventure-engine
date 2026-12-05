# Uncharted Territory

Uncharted opens an expedition with an empty graph and reviewed setting evidence. The model can propose a place, passage, encounter, or dead end. The engine commits only operations the current action and campaign permit.

## Run the multiplayer demonstration

Use Node, PowerShell 7.4 or later on Windows, the .NET 10 SDK, and Docker with Linux containers. Install the pinned browser dependencies and Chromium.

~~~powershell
npm.cmd ci
npm.cmd run test:e2e:install
pwsh -File scripts/test-first-contact.ps1 -Uncharted -Scripted
~~~

The command starts a disposable PostgreSQL database and a loopback dashboard. The scripted model supplies fixture proposals over the same chat-completions interface as a live model. The dashboard starts with one document and zero authored rooms. Two accounts accept different private origins, follow the expedition trail to the same region, discover a shut ventilation shaft, open it, and change a shared control inside the new location. The browser checks that the second player sees the change after the dashboard process restarts.

Use `-Uncharted -ModelName <served-model-id> -ReasoningEffort none` instead of `-Uncharted -Scripted` to try the diagnostic browser run with a local model on port 1235. Model-generated obstacles and exact scene details can vary.

## Play on an existing development dashboard

1. Set `FirstContact__Enabled=true` and `FirstContact__Uncharted__Enabled=true`. Configure the chat-completions model as described in [First Contact](FIRST-CONTACT.md).
2. In First Contact, create a campaign and enrol existing dashboard accounts. Import and review [Department of Downward Mobility](../../tests/GAE.Integration.Tests/Fixtures/Uncharted/department-of-downward-mobility.md) and publish the revision. The document supplies customs and constraints without a room catalogue.
3. Open **Uncharted Territory** from First Contact. An enrolled player can create a private origin or start at the expedition region. A GM can configure humor, absurdity, danger, pacing, surprise, player agency, and examples on the same page.
4. Try “Follow the ventilation shaft”, “Investigate the noise behind the wall”, or “Search the abandoned lockers”. Use **Look** to refresh shared changes. Revisit a passage by name or go back along the previous route.

Automated assertions and live-model results are in the [evaluation](UNCHARTED-EVAL.md). The [architecture decisions](UNCHARTED-ADR.md) describe the validation boundary. [The Dungeon Speaks](DUNGEON-SPEAKS.md) adds the Discord playtest and GM handoff.
