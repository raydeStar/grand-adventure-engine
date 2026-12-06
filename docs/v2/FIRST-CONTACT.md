# First Contact demonstration

First Contact is an experimental workspace in the existing dashboard. Starting with the original Lantern Weir document, you publish its reviewed setting, then two dashboard accounts discover Pump Gallery by its name and alias. They can talk to Keeper Sedge and change the Bronze Valve. The database retains the scene, the players' positions, and the valve state through a dashboard restart.

## Run the browser scenario

Use PowerShell 7.4 or later on Windows, the .NET 10 SDK, Docker with Linux containers, Node, and the Codex CLI signed in with ChatGPT. This profile uses `gpt-5.6-luna` at `xhigh` and sends only the original First Contact fixture and its gameplay context to Codex.

~~~powershell
npm.cmd ci
npm.cmd run test:e2e:install
pwsh -File scripts/test-first-contact.ps1 -CodexOAuth
~~~

The [script](../../scripts/test-first-contact.ps1) builds the dashboard with normal NuGet policy, creates a disposable PostgreSQL database, and enables First Contact on a loopback dashboard. It runs two Playwright scenarios against one database and restarts the application between them. The script stops its dashboard and database and prints the test log directory. To run against a chat-completions endpoint with structured responses, use `-ModelEndpoint` and `-ModelName`. [LM Studio structured output](https://lmstudio.ai/docs/developer/openai-compat/structured-output)

## Play manually

Configure the dashboard environment before launch. Keep model credentials in local configuration.

| Setting | Example or purpose |
| --- | --- |
| `FirstContact__Enabled` | `true` for the experimental workspace. The default is off. |
| `FirstContact__Model__Provider` | `CodexCli` uses the host's ChatGPT sign-in. The default is chat completions. |
| `FirstContact__Model__Endpoint` | For chat completions, use an endpoint such as `http://127.0.0.1:1235/v1/chat/completions`. |
| `FirstContact__Model__Name` | For Codex OAuth, use `gpt-5.6-luna`. For chat completions, use the model ID served at the endpoint. |
| `FirstContact__Model__ReasoningEffort` | Use `xhigh` for the verified Luna profile or `none` for the recorded Qwen profile. |
| `FirstContact__Model__AllowRemote` | Required for Codex and non-loopback chat completions. Enable it only for an authorized provider. |
| `FirstContact__Library__AllowRemoteSourceText` | Codex also requires this source-text permission. Enable it for deployments with documents authorized for remote processing. |
| `FirstContact__Model__ApiKey` | Optional bearer credential for a chat-completions endpoint. |

1. As a dashboard administrator, open **First Contact**, create a campaign, and enrol two existing dashboard accounts by their usernames.
2. Import [Lantern Weir](../../tests/GAE.Integration.Tests/Fixtures/FirstContact/lantern-weir.md) as campaign-visible Markdown under a new source ID. Review the encyclopedia's draft entries and their source quotes before publishing that revision.
3. As player one, travel to **Lantern Landing**. As player two, travel to **Pump Gallery**. The alias and canonical name resolve to the same scene. Talk to Keeper Sedge, then have player one activate the Bronze Valve. Player two can confirm it with **Look**.
4. To exercise knowledge grants, import the [keeper's notes](../../tests/GAE.Integration.Tests/Fixtures/FirstContact/lantern-notes.txt) as a restricted source. After review and publication, grant it to Keeper Sedge and player one. The NPC can share the private fact only with that player.

The original fixtures are deliberately small. This route provides named travel, cited knowledge, one interactive NPC, and one shared object per generated location. Combat, Discord and campaign-wide GM controls await integration with this route. See the [architecture decisions](FIRST-CONTACT-ADR.md) and [evaluation](FIRST-CONTACT-EVAL.md).
