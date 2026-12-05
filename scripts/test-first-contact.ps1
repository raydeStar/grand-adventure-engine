param(
    [Parameter(Mandatory)] [string] $ModelName,
    [string] $ModelEndpoint = 'http://127.0.0.1:1235/v1/chat/completions',
    [string] $ReasoningEffort = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('gae-first-contact-' + [guid]::NewGuid().ToString('N'))
$container = Split-Path -Leaf $scratch
$appFolder = Join-Path $root 'src/GAE.Dashboard.Api'
$appDll = Join-Path $appFolder 'bin/Debug/net10.0/GAE.Dashboard.Api.dll'
$dbPassword = [guid]::NewGuid().ToString('N')
$app = $null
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
    & npm.cmd run test:e2e:safe -- browser-tests/first-contact.spec.js --project desktop-chromium --grep $Scenario --output (Join-Path $scratch $Phase)
    if ($LASTEXITCODE) { throw "First Contact scenario failed. See the logs at $scratch." }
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
    $adminPassword = [guid]::NewGuid().ToString('N')
    $appVariables = @{
        ASPNETCORE_URLS = $baseUrl
        ASPNETCORE_ENVIRONMENT = 'Production'
        'DataDir' = Join-Path $scratch 'data'
        'ConnectionStrings__GameDatabase' = "Host=127.0.0.1;Port=$dbPort;Database=gae_test;Username=gae_test;Password=$dbPassword"
        'FirstContact__Enabled' = 'true'
        'FirstContact__Model__Endpoint' = $ModelEndpoint
        'FirstContact__Model__Name' = $ModelName
        'FirstContact__Model__ReasoningEffort' = $ReasoningEffort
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
    $browserOptions = @{
        PLAYWRIGHT_BASE_URL = $baseUrl
        GAE_FIRST_CONTACT_BROWSER = '1'
        GAE_FIRST_CONTACT_BROWSER_PLAYER_PASSWORD = [guid]::NewGuid().ToString('N')
        GAE_DASHBOARD_ADMIN_USERNAME = 'demo-admin'
        GAE_DASHBOARD_ADMIN_PASSWORD = $adminPassword
    }
    foreach ($key in $browserOptions.Keys) {
        $browserVariables[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $browserOptions[$key])
    }
    Write-Output "Demo artifacts are stored at $scratch"
    $app = Start-DemoDashboard 'first-contact'
    Invoke-DemoBrowser 'imports.reviewed.evidence' 'browser-first'
    Stop-Process -Id $app.Id
    $app.WaitForExit()
    $app = Start-DemoDashboard 'restart'
    Invoke-DemoBrowser 'recovers.the.same.scene' 'browser-restart'
} finally {
    if ($null -ne $app -and !$app.HasExited) { Stop-Process -Id $app.Id }
    if ($dbStarted) { docker stop $container | Out-Null }
    foreach ($key in $browserVariables.Keys) {
        [Environment]::SetEnvironmentVariable($key, $browserVariables[$key])
    }
    Pop-Location
}
