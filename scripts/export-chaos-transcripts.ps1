param(
    [Parameter(Mandatory = $true)] [string[]] $Reports,
    [Parameter(Mandatory = $true)] [string] $Destination
)

$ErrorActionPreference = 'Stop'

# Collect gameplay lines from the original 64-turn fixture and keep the arm mapping in a separate file.
$runs = @(
    foreach ($report in $Reports) {
        $path = (Resolve-Path -LiteralPath $report).Path
        [xml] $xml = Get-Content -LiteralPath $path -Raw
        $tests = @($xml.TestRun.Results.UnitTestResult |
            Where-Object { $_.testName -match 'RunsTwo(DiverseLong|CombatAware|Consequential|Clue|ReachableClue|RoomLead|Resolution|Anchored)Adventures$' })
        if ($tests.Count -ne 1) { throw "Expected one long-adventure result in $path" }
        $lines = $tests[0].Output.StdOut -split '\r?\n'
        foreach ($campaign in @('dispatch', 'soundings')) {
            $events = @($lines | Where-Object { $_ -match "^ADVENTURE-(TURN|RECOVERY|FOLLOWUP|SCENE|PRESENTATION) $campaign " })
            $turns = @($events | Where-Object { $_.StartsWith('ADVENTURE-TURN ') })
            if ($turns.Count -ne 64) { throw "Expected 64 attempts for $campaign in $path. Found $($turns.Count)." }
            [pscustomobject]@{ Campaign = $campaign; Path = $path; Lines = $events }
        }
    }
)

$folder = (New-Item -ItemType Directory -Path $Destination).FullName
$transcripts = (New-Item -ItemType Directory -Path (Join-Path $folder 'transcripts')).FullName
$index = 0
$key = foreach ($run in ($runs | Get-Random -Shuffle)) {
    $index++
    $name = 'transcript-{0:d2}.txt' -f $index
    $clean = foreach ($line in $run.Lines) {
        $line -replace "^ADVENTURE-(TURN|RECOVERY|FOLLOWUP|SCENE|PRESENTATION) $($run.Campaign) ", '$1 '
    }
    $clean | Set-Content -LiteralPath (Join-Path $transcripts $name) -Encoding utf8
    [pscustomobject]@{ Transcript = $name; Campaign = $run.Campaign; Report = $run.Path }
}
$key | Export-Csv -LiteralPath (Join-Path $folder 'review-key.csv') -NoTypeInformation
Write-Output $transcripts
