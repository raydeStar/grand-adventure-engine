# First Contact demonstration

First Contact is an experimental workspace in the existing dashboard. Starting with the original Lantern Weir document, you publish its reviewed setting, then two dashboard accounts discover Pump Gallery by its name and alias. They can talk to Keeper Sedge and change the Bronze Valve. The database retains the scene, the players' positions, and the valve state through a dashboard restart.

## Run the browser scenario

Use PowerShell 7.4 or later on Windows, the .NET 10 SDK, Docker with Linux containers, Node, and a chat-completions endpoint that supports structured JSON schema responses. Install the repository's browser dependencies first.

~~~powershell
npm.cmd ci
npm.cmd run test:e2e:install
lms load qwen3.5-9b@q4_k_s --identifier first-contact-eval --gpu max --context-length 8192 --ttl 1800 --yes
lms server start --bind 127.0.0.1 --port 1235
pwsh -File scripts/test-first-contact.ps1 -ModelName first-contact-eval -ReasoningEffort none
~~~

The [script](../../scripts/test-first-contact.ps1) builds the dashboard with normal NuGet policy, creates a disposable PostgreSQL database, and enables First Contact on a loopback dashboard. It runs two Playwright scenarios against one database. Between scenarios it restarts the actual application process. The script stops its dashboard and database and prints the test log directory. It can use a running compatible endpoint via `-ModelEndpoint` and `-ModelName`. [LM Studio structured output](https://lmstudio.ai/docs/developer/openai-compat/structured-output).

## Play manually

Configure the dashboard environment before launch. Keep model credentials in local configuration.

| Setting | Example or purpose |
| --- | --- |
| `FirstContact__Enabled` | `true` for the experimental workspace. The default is off. |
| `FirstContact__Model__Endpoint` | `http://127.0.0.1:1235/v1/chat/completions` for a native loopback dashboard. |
| `FirstContact__Model__Name` | Model ID served by the endpoint. |
| `FirstContact__Model__ReasoningEffort` | Optional. Use `none` for the recorded Qwen profile. |
| `FirstContact__Model__AllowRemote` | Set `true` to allow a configured HTTPS model endpoint outside loopback after authorizing that provider for the imported text. |
| `FirstContact__Model__ApiKey` | Optional bearer credential for that endpoint. |

1. As a dashboard administrator, open **First Contact**, create a campaign, and enrol two existing dashboard accounts by their usernames.
2. Import [Lantern Weir](../../tests/GAE.Integration.Tests/Fixtures/FirstContact/lantern-weir.md) as campaign-visible Markdown under a new source ID. Review the encyclopedia's draft entries and their source quotes before publishing that revision.
3. As player one, travel to **Lantern Landing**. As player two, travel to **Pump Gallery**. The alias and canonical name resolve to the same scene. Talk to Keeper Sedge, then have player one activate the Bronze Valve. Player two can confirm it with **Look**.
4. To exercise knowledge grants, import the [keeper's notes](../../tests/GAE.Integration.Tests/Fixtures/FirstContact/lantern-notes.txt) as a restricted source. After review and publication, grant it to Keeper Sedge and player one. The NPC can share the private fact only with that player.

The original fixtures are deliberately small. This route provides named travel, cited knowledge, one interactive NPC, and one shared object per generated location. Combat, Discord and campaign-wide GM controls await integration with this route. See the [architecture decisions](FIRST-CONTACT-ADR.md) and [evaluation](FIRST-CONTACT-EVAL.md).
