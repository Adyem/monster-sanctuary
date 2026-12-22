# Cross-build replay audit. Not a substitute for the current-build regression checks.
param(
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Reference,
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Replay,
    [switch]$SharedLaunch,
    [switch]$FirstLeg
)
$ErrorActionPreference = 'Stop'
$root = "$PSScriptRoot/../BepInEx/config/menu-review"
$pair = foreach ($id in $Reference,$Replay) {
    $dir = "$root/$id"
    if (!(Test-Path "$dir/complete.txt") -or (Test-Path "$dir/failed.txt") -or
        (Get-Content "$dir/build.txt" -First 1) -cne 'Benchmark') { throw "Incomplete benchmark: $id" }
    $steps = Get-Content "$dir/steps.log"
    $file = Get-Item "$dir/steps.log"
    $start = (Get-Item "$dir/benchmark.txt").LastWriteTimeUtc
    $parent = "$dir/return-from.txt"
    if (Test-Path $parent) {
        $origin = (Get-Content $parent -Raw).Trim()
        if ($origin -cnotmatch '^story-[a-f0-9]{32}$') { throw 'Invalid return origin' }
        $file = Get-Item "$root/$origin/return-leg/steps.log"
        $start = (Get-Item "$root/$origin/result.csv").LastWriteTimeUtc
        if ((Get-FileHash $file.FullName).Hash -cne (Get-FileHash "$dir/steps.log").Hash) {
            throw 'Return capture differs from original'
        }
    }
    $policy = if (Test-Path "$dir/tactics.txt") { (Get-Content "$dir/tactics.txt" -Raw).Trim() } else { 'native' }
    $logged = @($steps -cmatch '^policy ')
    if (($policy -eq 'native' -and $logged.Count) -or
        ($policy -ne 'native' -and ($logged.Count -ne 1 -or $logged[0] -cne "policy $policy"))) {
        throw 'Replay policy evidence differs.'
    }
    $events = @($steps -cmatch '^(action|target|rivalMove|rivalTarget|tactic|tacticSupport|poisonPlan|cutCheck|hit|gain|absorbed|hp|state|keeperScale|keeperInfinityRule|keeperInfinity|decisionDamage) ')
    if (!$events.Count) { throw 'Empty combat evidence' }
    $states = @($events -cmatch '^state ')
    $multipliers = @($events -cmatch '^decisionDamage ')
    $covered = $states.Count -gt 0 -and $states.Count -eq $multipliers.Count
    for ($i=0; $covered -and $i -lt $states.Count; $i++) {
        if ($multipliers[$i] -cnotmatch '^decisionDamage (\d+ \d+ (?:ally|enemy) [012]) \d+(?:\.\d+)?(?:E[+-]?\d+)?$' -or
            !$states[$i].StartsWith("state $($Matches[1]) ")) { $covered = $false }
    }
    [pscustomobject]@{
        inputs = (Get-Content "$dir/benchmark.txt") -join ';'
        policy = $policy
        source = (Get-Content "$dir/original/checksums.txt") -join ';'
        actors = ($steps -cmatch '^(scriptBuild|rivalBuild|meals|lineup|roster|opponents) ') -join ';'
        speed = ($steps -cmatch '^combatSpeed ') -join ';'
        events = $events
        covered = $covered
        damage = $multipliers -join ';'
        combat = @($events -cnotmatch '^keeperScale ')
        setupScale = @($events -cmatch '^keeperScale ')
        actions = @($events -cnotmatch '^(keeperScale|decisionDamage) ')
        result = (Get-Content "$dir/result.csv") -join ';'
        seconds = [math]::Round(($file.LastWriteTimeUtc - $file.CreationTimeUtc).TotalSeconds,1)
        setup = [math]::Round(($file.CreationTimeUtc - $start).TotalSeconds,1)
    }
}
$a,$b = $pair
if ($a.policy -cne $b.policy) { throw 'Replay policies differ.' }
if (!$a.actors -or !$a.inputs -or !$a.source -or $a.inputs -cne $b.inputs -or
    $a.source -cne $b.source -or $a.actors -cne $b.actors) { throw 'Replay inputs differ.' }
if ($FirstLeg) {
    if ($SharedLaunch -or $Reference -eq $Replay -or $a.speed -cne $b.speed -or
        (Test-Path "$root/$Reference/return-from.txt") -or (Test-Path "$root/$Reference/return-leg") -or
        (Test-Path "$root/$Replay/return-from.txt") -or !(Test-Path "$root/$Replay/return-leg/result.csv")) {
        throw 'Expected independent and shared first fights at the same speed.'
    }
} elseif ($SharedLaunch) {
    if ((Test-Path "$root/$Reference/return-from.txt") -or !(Test-Path "$root/$Replay/return-from.txt") -or
        ($a.speed -and $a.speed -cne $b.speed)) { throw 'Expected independent and return captures at the same speed' }
} elseif ($b.speed -cne 'combatSpeed 3' -or !(Test-Path "$root/$Replay/fast-practice.txt") -or
    (Test-Path "$root/$Reference/fast-practice.txt")) { throw 'Expected default and fast practice, in order.' }
$first = 0
while ($first -lt $a.events.Count -and $first -lt $b.events.Count -and
    $a.events[$first] -ceq $b.events[$first]) { $first++ }
[pscustomobject]@{
    inputs=$a.inputs; referenceSeconds=$a.seconds; replaySeconds=$b.seconds
    referenceSetupSeconds=$a.setup; replaySetupSeconds=$b.setup
    sameTotals=$a.result -ceq $b.result; matchingEvents=$first
    identicalSetupScale=$a.setupScale.Count -eq 6 -and ($a.setupScale -join "`n") -ceq ($b.setupScale -join "`n")
    identicalActions=$a.actions.Count -gt 0 -and ($a.actions -join "`n") -ceq ($b.actions -join "`n")
    actionEvents=$a.actions.Count
    identicalCombat=($a.combat -join "`n") -ceq ($b.combat -join "`n")
    combatEvents=$a.combat.Count
    decisionStatsRecorded=$a.covered -and $b.covered
    identicalDecisionDamage=$a.covered -and $b.covered -and $a.damage -ceq $b.damage
    identicalTrace=$first -eq $a.events.Count -and $first -eq $b.events.Count
    firstReference=$a.events[$first]; firstReplay=$b.events[$first]
}
