param(
    [Parameter(Mandatory = $true)] [string[]] $Reports
)

$ErrorActionPreference = 'Stop'

# Measure committed actions and model usage from the original full-run result.
foreach ($report in $Reports) {
    $path = (Resolve-Path -LiteralPath $report).Path
    [xml] $xml = Get-Content -LiteralPath $path -Raw
    $tests = @($xml.TestRun.Results.UnitTestResult |
        Where-Object { $_.testName -match 'RunsTwo(DiverseLong|CombatAware|Consequential|Clue|ReachableClue|RoomLead|Resolution|Anchored)Adventures$' })
    if ($tests.Count -ne 1 -or $tests[0].outcome -ne 'Passed') {
        throw "Expected one completed adventure result in $path"
    }
    $lines = $tests[0].Output.StdOut -split '\r?\n'

    foreach ($setting in 'dispatch', 'soundings') {
        $turns = @($lines -match "^ADVENTURE-TURN $setting ")
        $recovery = @($lines -match "^ADVENTURE-RECOVERY $setting ")
        $followUps = @($lines -match "^ADVENTURE-FOLLOWUP $setting ")
        $headlines = @($lines -match "^ADVENTURE $setting ")
        if ($turns.Count -ne 64 -or $headlines.Count -ne 1) {
            throw "Expected 64 planned turns and one summary for $setting in $path"
        }
        $summary = @{}
        foreach ($metric in [regex]::Matches($headlines[0], '([a-z_]+)=(\d+)')) {
            $summary[$metric.Groups[1].Value] = [int] $metric.Groups[2].Value
        }
        $roomLeads = @($lines -match "^ADVENTURE-ROOM-LEADS $setting ")
        if ($roomLeads.Count -eq 1) {
            foreach ($metric in [regex]::Matches($roomLeads[0], '([a-z_]+)=(\d+)')) {
                $summary["room_lead_$($metric.Groups[1].Value)"] = [int] $metric.Groups[2].Value
            }
        }

        $outcomes = @($turns | ForEach-Object { ($_ -split ' \| ', 6)[4] })
        $rejected = @($outcomes -match '^rejected ').Count
        if ($summary.attempts -ne $turns.Count -or $summary.commits -ne $turns.Count - $rejected) {
            throw "The turn outcomes do not match the $setting summary in $path"
        }
        if ([int] $summary.clue_actions -ne $followUps.Count) {
            throw "The clue turns do not match the $setting summary in $path"
        }
        $calls = @($lines -match "^ADVENTURE-USAGE $setting ")
        $sensoryTurns = @($turns -match '^ADVENTURE-TURN [^|]+ \| [^|]+ \| [^|]+ \| (Listen|Read) ')
        $fixtureChanges = @($turns -match '^ADVENTURE-TURN [^|]+ \| [^|]+ \| [^|]+ \| (activate|deactivate) .* \| changed \| ').Count
        $timings = @($calls | ForEach-Object {
            if ($_ -match ' took (\d+) ms') { [int] $Matches[1] }
        } | Sort-Object)
        $usage = @($calls | ForEach-Object {
            if ($_ -match 'with (\d+) input and (\d+) output tokens') {
                [pscustomobject]@{ Input = [long] $Matches[1]; Output = [long] $Matches[2] }
            }
        })

        [pscustomobject]@{
            Report = [IO.Path]::GetFileName($path)
            Setting = $setting
            Accepted = $summary.commits
            Blocked = @($outcomes -eq 'blocked').Count
            CombatBlocked = @($turns -match ' \| blocked \| .*still under attack').Count
            Rejected = $rejected
            ExactReturns = $summary.returns
            MissedReturns = $summary.missed_returns
            SensoryAttempts = $sensoryTurns.Count
            SensoryObservations = @($sensoryTurns -match ' \| observed \| ').Count
            FixtureChanges = $fixtureChanges
            DialogueAttempts = @($turns -match ' \| (Ask |Negotiate )').Count
            SuccessfulDialogueChecks = $summary.successful_dialogue_checks
            SideEntries = $summary.side_entries
            SideReturns = $summary.side_returns
            CluesFound = [int] $summary.clues_found
            CluesAttempted = [int] $summary.clue_attempts
            CluesConfirmed = [int] $summary.clues_confirmed
            ClueReturns = [int] $summary.clue_returns
            ClueMissedReturns = [int] $summary.clue_missed_returns
            ClueActions = $followUps.Count
            ClueActionsRejected = @($followUps -match ' \| rejected \d+ \| ').Count
            RoomLeadOffers = [int] $summary.room_lead_offers
            RoomLeadsUsed = [int] $summary.room_lead_used
            RoomLeadSuccesses = [int] $summary.room_lead_successes
            RecoveryAttempts = $recovery.Count
            UnfinishedFights = $summary.unfinished_fights
            ModelCallsWithLog = $calls.Count
            ModelP50Ms = if ($timings.Count) { $timings[[math]::Ceiling($timings.Count * 0.50) - 1] }
            ModelP95Ms = if ($timings.Count) { $timings[[math]::Ceiling($timings.Count * 0.95) - 1] }
            CallsWithTokenCounts = $usage.Count
            InputTokens = if ($usage.Count -eq $calls.Count) { ($usage.Input | Measure-Object -Sum).Sum }
            OutputTokens = if ($usage.Count -eq $calls.Count) { ($usage.Output | Measure-Object -Sum).Sum }
            WallMs = $summary.wall_ms
        }
    }
}
