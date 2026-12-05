# Test baseline

Measured December 4, 2026 (America/Denver) on Windows with .NET SDK 10.0.203 and Docker Engine 29.9.2. Baseline code was checked out at `3132197aaa3ec2dcd1c0d4eef3a3f58a10570f52` before the prototype was added.

## .NET baseline

The plain solution command, `dotnet test GrandAdventureEngine.slnx --verbosity minimal`, failed during NuGet restore. Warnings are errors by project policy. Restore reported these existing package advisory IDs:

| Package | Restore diagnostic | Advisory IDs |
| --- | --- | --- |
| `System.Security.Cryptography.Pkcs` 9.0.0 | `NU1902`, `NU1903` | `GHSA-2fmv-rv2c-59x7`, `GHSA-846f-f764-76mx` |
| `Microsoft.AspNetCore.SignalR.Common` 10.0.0 | `NU1903` | `GHSA-334f-vvp4-7g6p` |

The first step below built the baseline and ran engine and narrator tests with those two diagnostics still visible as warnings. The second used the same assemblies and ran all suites, including PostgreSQL 17 through Testcontainers. Use a working local Docker engine for the second step. The command-line switch is for reproducing these measurements and leaves repository build policy intact.

```powershell
dotnet test GrandAdventureEngine.slnx --verbosity minimal '-p:WarningsNotAsErrors=NU1902%3BNU1903' --filter 'FullyQualifiedName!~GAE.Integration.Tests'
dotnet test GrandAdventureEngine.slnx --no-restore --no-build --verbosity minimal
```

| Suite | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Engine | 712 | 0 | 0 |
| Narrator | 49 | 0 | 4 |
| PostgreSQL integration | 81 | 0 | 0 |
| **Total** | **842** | **0** | **4** |

The four skipped tests require a reachable LM Studio backend on port 1234. The integration suites substituted external services and used dedicated databases.

## Dashboard browser baseline

The browser baseline used Node 22.15.0 and Playwright 1.59.1. It ran the baseline dashboard in Production mode on loopback with disposable PostgreSQL 17 Alpine and a temporary data directory. Use unique test credentials that match the Playwright environment, set `DashboardAuth__LoginRateLimitPerMinute=1000` for the test app and set `PLAYWRIGHT_BASE_URL` to its URL. Discord was disabled and the narrator endpoint was deliberately unreachable for this offline dashboard run.

```powershell
npm.cmd run test:e2e:safe -- browser-tests/dashboard.spec.js --max-failures=0
npm.cmd run test:e2e:visual:safe -- --max-failures=0
```

| Suite | Passed | Failed | Observed failures |
| --- | ---: | ---: | --- |
| Functional dashboard | 34 | 2 | The [manual Co-DM message case](../../browser-tests/dashboard.spec.js#L606) timed out after disconnecting SignalR on both desktop and mobile Chromium. |
| Visual dashboard | 1 | 5 | Portal and player workspace screenshots differed on both profiles. The desktop admin screenshot also differed. |

An earlier safe run hit the app's default login rate limit. The full results above use the repository's elevated test limit and an isolated stack. All seven failures were observed against the original dashboard build. The snapshots were kept as comparison inputs. The [live LM Studio browser spec](../../browser-tests/lm-studio-e2e.spec.js) was outside the offline run because it requires a separately configured backend.

## World Forge verification

```powershell
dotnet test tests/GAE.Engine.Tests --filter FullyQualifiedName~WorldForgeIndexTests
dotnet test GrandAdventureEngine.slnx --verbosity minimal '-p:WarningsNotAsErrors=NU1902%3BNU1903'
```

The same eight focused cases passed twice, with test runner durations of 40 ms and 28 ms. The cases cover original text hashing, exact Markdown citations, long lines and mixed line endings, lexical ranking, campaign and spoiler scope, revision replacement, and concurrent edits. These tests make zero model calls. Their wall time measures the local contract suite and gives no estimate of production ingest or retrieval latency.

The full solution run after the prototype passed 850 tests with zero failures. The engine suite increased to 720 passing tests. PostgreSQL integration stayed at 81 passing tests and narrator stayed at 49 passing tests with four live LM Studio skips.
