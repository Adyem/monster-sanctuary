# A time budget is not a match result. Summarize only the observed prefix.
param([Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Run)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/matchup-metrics.ps1"
$dir="$PSScriptRoot/../BepInEx/config/menu-review/$Run"
if ((Test-Path "$dir/complete.txt") -or (Test-Path "$dir/result.csv") -or
    !(Test-Path "$dir/failed.txt") -or
    !(Select-String -LiteralPath "$dir/failed.txt" -SimpleMatch 'Battle time budget exhausted:' -Quiet)) {
    throw 'Expected an unresolved practice battle timeout.'
}
$inputs=Get-Content "$dir/benchmark.txt"
if ($inputs.Count -ne 7 -or $inputs[3] -cne 'Control' -or
    !(Select-String -LiteralPath "$dir/steps.log" -SimpleMatch "challenger $($inputs[5]) $($inputs[6])" -Quiet)) {
    throw 'Expected a rival benchmark.'
}
$sequences=@{ally=@{};enemy=@{}}
$last=-1
foreach ($line in (Get-Content "$dir/steps.log")) {
    if ($line -cmatch '^state (\d+) (\d+) (ally|enemy) ([012]) (\d+) (\d+) ') {
        $round=[int]$Matches[1]
        if ($round -gt $last) { $last=$round }
    } elseif ($line -cmatch '^action ([012]) \S+ -> (\S+)$') {
        $sequences.ally[$round]+="$($Matches[1]):$($Matches[2]);"
    } elseif ($line -cmatch '^rivalMove (\d+) ([012]) (\S+)$') {
        $sequences.enemy[[int]$Matches[1]]+="$($Matches[2]):$($Matches[3]);"
    }
}
if ($last -lt 1) { throw 'No completed decision rounds.' }
foreach ($side in 'ally','enemy') {
    $cycle=Measure-Alternation ([pscustomobject]@{turns=$last;sequences=$sequences}) $side
    [pscustomobject]@{
        status='Unresolved'; battleSeed=$inputs[4]; team=if ($side -eq 'ally') { $inputs[0] } else { $inputs[5] }
        side=$side; lastDecisionRound=$last+1; alternatingStart=$cycle.start
        alternatingRounds=$cycle.rounds; pattern=$cycle.pattern
    }
}
