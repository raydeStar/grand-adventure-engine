param(
    [string] $ModelName,
    [string] $ModelEndpoint = 'http://127.0.0.1:1235/v1/chat/completions',
    [string] $ReasoningEffort = '',
    [switch] $Uncharted,
    [switch] $Library,
    [switch] $SystemMalfunction,
    [switch] $CheckLegacyBrowser,
    [switch] $Scripted,
    [switch] $CodexOAuth
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('gae-first-contact-' + [guid]::NewGuid().ToString('N'))
$container = Split-Path -Leaf $scratch
$appFolder = Join-Path $root 'src/GAE.Dashboard.Api'
$appDll = Join-Path $appFolder 'bin/Debug/net10.0/GAE.Dashboard.Api.dll'
$dbPassword = [guid]::NewGuid().ToString('N')
$app = $null
$demoProvider = $null
$dbStarted = $false
$browserVariables = @{}

# Keep the disposable dashboard and database on loopback.
function Get-LoopbackPort {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try { $listener.Start(); return $listener.LocalEndpoint.Port }
    finally { $listener.Stop() }
}

function Start-DemoDashboard([string] $Phase) {
    $launch = @{
        FilePath = (Get-Command dotnet).Source
        ArgumentList = ('"{0}"' -f $appDll)
        WorkingDirectory = $appFolder
        PassThru = $true
        WindowStyle = 'Hidden'
        Environment = $appVariables
        RedirectStandardOutput = Join-Path $scratch "$Phase.log"
        RedirectStandardError = Join-Path $scratch "$Phase-error.log"
    }
    $process = Start-Process @launch
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        if ($process.HasExited) { throw "Dashboard exited. See the logs at $scratch." }
        try {
            if ((Invoke-WebRequest "$baseUrl/health" -TimeoutSec 2).StatusCode -eq 200) { return $process }
        } catch {}
        Start-Sleep -Seconds 1
    }
    Stop-Process -Id $process.Id
    throw "Dashboard did not become healthy. See the logs at $scratch."
}

function Invoke-DemoBrowser([string] $Scenario, [string] $Phase) {
    $spec = if ($SystemMalfunction) { 'browser-tests/system-malfunction.spec.js' }
        elseif ($Library) { 'browser-tests/great-library.spec.js' }
        elseif ($Uncharted) { 'browser-tests/uncharted.spec.js' }
        else { 'browser-tests/first-contact.spec.js' }
    & npm.cmd run test:e2e:safe -- $spec --project desktop-chromium --grep $Scenario --output (Join-Path $scratch $Phase)
    if ($LASTEXITCODE) { throw "Browser scenario failed. See the logs at $scratch." }
}

if (@($Uncharted,$Library,$SystemMalfunction).Where({[bool]$_}).Count -gt 1) { throw 'Select one demonstration per run.' }
if ($Scripted -and !($Uncharted -or $Library -or $SystemMalfunction)) { throw 'Select a campaign demonstration for the scripted model.' }
if ($Scripted -and $CodexOAuth) { throw 'Select either the scripted model or Codex OAuth.' }
if (!$Scripted -and !$CodexOAuth -and !$ModelName) { throw 'Specify -ModelName for a chat-completions model.' }
if ($CodexOAuth) {
    $signIn = & codex login status 2>&1
    if ($LASTEXITCODE -or ($signIn -join "`n") -notmatch 'Logged in using ChatGPT') {
        throw 'Sign in to the Codex CLI with ChatGPT before running this demonstration.'
    }
    if (!$ModelName) { $ModelName = 'gpt-5.6-luna' }
    if (!$ReasoningEffort) { $ReasoningEffort = 'xhigh' }
}
New-Item -ItemType Directory -Path $scratch | Out-Null
Push-Location $root
try {
    dotnet build GrandAdventureEngine.slnx --verbosity minimal
    if ($LASTEXITCODE) { throw 'Build failed.' }
    docker run --rm --detach --name $container --env POSTGRES_DB=gae_test --env POSTGRES_USER=gae_test --env "POSTGRES_PASSWORD=$dbPassword" --publish '127.0.0.1::5432' postgres:17-alpine | Out-Null
    if ($LASTEXITCODE) { throw 'Disposable PostgreSQL could not start.' }
    $dbStarted = $true
    $dbPort = (docker port $container 5432/tcp).Split(':')[-1]
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        docker exec $container pg_isready -h 127.0.0.1 -U gae_test -d gae_test | Out-Null
        if (!$LASTEXITCODE) { break }
        Start-Sleep -Seconds 1
    }
    if ($LASTEXITCODE) { throw 'Disposable PostgreSQL did not accept TCP connections.' }
    $baseUrl = "http://127.0.0.1:$(Get-LoopbackPort)"
    if ($Scripted) {
        $providerPort = Get-LoopbackPort
        $providerFile = Join-Path $PSScriptRoot 'uncharted-demo-provider.mjs'
        $launchProvider = @{
            FilePath = (Get-Command node).Source
            ArgumentList = ('"{0}" {1}' -f $providerFile, $providerPort)
            PassThru = $true
            WindowStyle = 'Hidden'
            RedirectStandardOutput = Join-Path $scratch 'scripted-model.log'
            RedirectStandardError = Join-Path $scratch 'scripted-model-error.log'
        }
        $demoProvider = Start-Process @launchProvider
        $ModelName = 'original-scripted-corpus'
        $ModelEndpoint = "http://127.0.0.1:$providerPort/v1/chat/completions"
    }
    $adminPassword = [guid]::NewGuid().ToString('N')
    $appVariables = @{
        ASPNETCORE_URLS = $baseUrl
        ASPNETCORE_ENVIRONMENT = 'Production'
        'DataDir' = Join-Path $scratch 'data'
        'ConnectionStrings__GameDatabase' = "Host=127.0.0.1;Port=$dbPort;Database=gae_test;Username=gae_test;Password=$dbPassword"
        'FirstContact__Enabled' = 'true'
        'FirstContact__Model__Provider' = if ($CodexOAuth) { 'CodexCli' } else { 'ChatCompletions' }
        'FirstContact__Model__Endpoint' = $ModelEndpoint
        'FirstContact__Model__Name' = $ModelName
        'FirstContact__Model__ReasoningEffort' = $ReasoningEffort
        'FirstContact__Uncharted__Enabled' = ($Uncharted -or $SystemMalfunction).ToString().ToLowerInvariant()
        'FirstContact__Library__Enabled' = ($Library -or $SystemMalfunction).ToString().ToLowerInvariant()
        'DashboardAuth__Admin__Username' = 'demo-admin'
        'DashboardAuth__Admin__Password' = $adminPassword
        'DashboardAuth__User__Username' = 'demo-reader'
        'DashboardAuth__User__Password' = [guid]::NewGuid().ToString('N')
        'DashboardAuth__AllowRegistration' = 'true'
        'DashboardAuth__LoginRateLimitPerMinute' = '1000'
        'DashboardAuth__ShowLoginPasswords' = 'false'
        'Discord__Token' = ''
        'LmStudio__Endpoint' = 'http://127.0.0.1:9'
    }
    if ($CodexOAuth) {
        $appVariables['FirstContact__Model__AllowRemote'] = 'true'
        $appVariables['FirstContact__Library__AllowRemoteSourceText'] = 'true'
    }
    $browserOptions = @{
        PLAYWRIGHT_BASE_URL = $baseUrl
        GAE_FIRST_CONTACT_BROWSER = '1'
        GAE_FIRST_CONTACT_BROWSER_CODEX = $CodexOAuth.ToString().ToLowerInvariant()
        GAE_UNCHARTED_BROWSER = $Uncharted.ToString().ToLowerInvariant()
        GAE_GREAT_LIBRARY_BROWSER = $Library.ToString().ToLowerInvariant()
        GAE_SHOW_BROWSER = $SystemMalfunction.ToString().ToLowerInvariant()
        GAE_UNCHARTED_BROWSER_SCRIPTED = $Scripted.ToString().ToLowerInvariant()
        GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD = [guid]::NewGuid().ToString('N')
        GAE_DASHBOARD_ADMIN_USERNAME = 'demo-admin'
        GAE_DASHBOARD_ADMIN_PASSWORD = $adminPassword
        GAE_DASHBOARD_USER_USERNAME = $appVariables['DashboardAuth__User__Username']
        GAE_DASHBOARD_USER_PASSWORD = $appVariables['DashboardAuth__User__Password']
    }
    foreach ($key in $browserOptions.Keys) {
        $browserVariables[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $browserOptions[$key])
    }
    Write-Output "Demo artifacts are stored at $scratch"
    $app = Start-DemoDashboard 'first-contact'
    $initial = if ($SystemMalfunction) { 'sets.up.the.studio' }
        elseif ($Library) { 'reviews.a.library.upload' }
        elseif ($Uncharted) { 'plays.and.shares.an.uncharted.scene' }
        else { 'imports.reviewed.evidence' }
    Invoke-DemoBrowser $initial 'browser-first'
    Stop-Process -Id $app.Id
    $app.WaitForExit()
    $app = Start-DemoDashboard 'restart'
    $resumed = if ($SystemMalfunction) { 'recovers.the.prize' }
        elseif ($Library) { 'restores.reviewed.claims' }
        elseif ($Uncharted) { 'recovers.the.uncharted.scene' }
        else { 'recovers.the.same.scene' }
    Invoke-DemoBrowser $resumed 'browser-restart'
    if ($CheckLegacyBrowser) {
        & npm.cmd run test:e2e:safe -- browser-tests/dashboard.spec.js --grep 'manual.Co-DM.messages' --max-failures=0 --output (Join-Path $scratch 'legacy-functional')
        $functionalExit = $LASTEXITCODE
        & npm.cmd run test:e2e:visual:safe -- --max-failures=0 --output (Join-Path $scratch 'legacy-visual')
        if ($functionalExit -or $LASTEXITCODE) { throw "The separate legacy browser checks had failures. Artifacts: $scratch" }
    }
} finally {
    if ($null -ne $app -and !$app.HasExited) { Stop-Process -Id $app.Id }
    if ($null -ne $demoProvider -and !$demoProvider.HasExited) { Stop-Process -Id $demoProvider.Id }
    if ($dbStarted) { docker stop $container | Out-Null }
    foreach ($key in $browserVariables.Keys) {
        [Environment]::SetEnvironmentVariable($key, $browserVariables[$key])
    }
    Pop-Location
}
