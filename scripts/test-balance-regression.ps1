$ErrorActionPreference = 'Stop'
$coverage=@(& "$PSScriptRoot/battle-coverage.ps1")
$combined=@(& "$PSScriptRoot/run-battle-suite.ps1" -Suite all -AllCases)
$expected=@(foreach ($case in $coverage) {
    "$($case.mode):$($case.team)/$($case.gear)>$($case.target)/$($case.other)"
    if ($case.mode -ne 'Wild') { "$($case.mode):$($case.target)/$($case.other)>$($case.team)/$($case.gear)" }
})
$actual=@(foreach ($job in $combined) { "$($job.mode):$($job.opener)/$($job.style)>$($job.target)/$($job.other)" })
if (Compare-Object ($expected | Sort-Object -Unique) $actual) { throw 'Incomplete or duplicate combined queue' }
. "$PSScriptRoot/battle-rotation.ps1"
foreach ($name in 'roster-duels','wild-rosters') {
    $original=@($coverage | Where-Object suite -eq $name)
    $rotated=@(Get-BattleRotation $original)
    if ($rotated.Count -ne $original.Count -or
        (Compare-Object $original $rotated -Property team,target,gear,other)) { throw "Rotation lost cases: $name" }
    $sample=@(& "$PSScriptRoot/run-battle-suite.ps1" -Suite $name -Rotate -Cases $(if ($name -eq 'roster-duels') {3} else {6}))
    if (@($sample.opener | Sort-Object -Unique).Count -ne 6 -or
        @($sample.target | Sort-Object -Unique).Count -ne 6) { throw "Insufficient coverage: $name" }
}
foreach ($suite in ($coverage | Group-Object suite)) {
    $preview=@(& "$PSScriptRoot/run-battle-suite.ps1" -Suite $suite.Name -Start $suite.Count -Seeds 2)
    if ($preview.Count -ne $(if ($preview[0].mode -eq 'Wild') {2} else {4}) -or
        ($preview.Count -eq 4 -and $preview[0].opener -ne $preview[1].target)) { throw "Bad suite: $($suite.Name)" }
}
. "$PSScriptRoot/balance-diff.ps1"
$runner = "$PSScriptRoot/balance-regression.ps1"
$base = @(Import-Csv "$PSScriptRoot/balance-baselines/charge-poison-Smoke-5731.csv")
$smoke = @(& $runner -Panel Smoke)
$panel = @(& $runner -Panel Panel)
$wide = @(& $runner)
$roster = @(& $runner -Scenario roster-duels -Panel Smoke)
$profiles = @((& "$PSScriptRoot/trial-profiles.ps1").team | Sort-Object -Unique)
$scheduled = @($roster | ForEach-Object { $_.fight.Split('/')[0] } | Sort-Object -Unique)
if ($roster.Count -ne $profiles.Count * ($profiles.Count-1) -or (Compare-Object $profiles $scheduled)) {
    throw 'Roster round robin is incomplete'
}
$aging = @(Import-Csv "$PSScriptRoot/balance-baselines/aging-poison-Smoke-5731.csv")
$controls = @(& $runner -Scenario aging-poison -Panel Smoke)
if ($aging.Count -ne 4 -or (Compare-Object $aging.fight $controls.fight) -or
    @($aging | Where-Object { $_.scenario -cne 'aging-poison' -or $_.gearSeed -ne '5731' }).Count) {
    throw 'Aging shift reference and scenario disagree'
}
if ($smoke.Count -ne 6 -or $panel.Count -ne 48 -or $wide.Count -ne 192 -or
    (Compare-Object $base.fight $smoke.fight) -or (Compare-Object $panel.fight $wide[0..47].fight) -or
    @($wide | Group-Object { $_.fight.Split('#')[1] }).Count -ne 32) { throw 'Seed or schedule drift.' }
foreach ($name in 'mixed-duels','wild-endgame') {
    if (@(& $runner -Scenario $name -GearSeed 12007).Count -ne 384) { throw $name }
}
$copy = $base[0].PSObject.Copy()
$copy.plugin = 'next'
$copy | Add-Member NoteProperty playback 'True/combatSpeed 3'
if ((Compare-BalanceSnapshot $base[0] $copy).currentPlayback -ne 'True/combatSpeed 3') { throw 'Lost playback evidence' }
if ((Compare-BalanceSnapshot $base[0] $copy).status -ne 'Unchanged') { throw 'Version only' }
$keeper=$copy.PSObject.Copy()
$keeper | Add-Member NoteProperty infinityRule 'offline-10'
if ((Compare-BalanceSnapshot $base[0] $keeper).status -ne 'InputsChanged' -or
    (Compare-BalanceSnapshot $keeper $keeper).status -ne 'Unchanged') { throw 'Infinity rule change missed' }
$opening=$keeper.PSObject.Copy()
$opening | Add-Member NoteProperty openingRule 'offline-2'
if ((Compare-BalanceSnapshot $keeper $opening).status -ne 'InputsChanged') { throw 'Opening rule change missed' }
$copy.turns = 12
$copy.outcome = 'win'
$diff = Compare-BalanceSnapshot $base[0] $copy
if ($diff.status -ne 'Changed' -or $diff.changes -notmatch 'outcome: loss -> win.*turns: 3 -> 12') { throw 'Outcome drift' }
$copy.loadout = 'changed'
if ((Compare-BalanceSnapshot $base[0] $copy).status -ne 'InputsChanged') { throw 'Gear drift' }
if (((Compare-BalanceSnapshot $base[0] $base[1]).status | Sort-Object) -join ',' -ne 'Added,Missing') { throw 'Coverage' }
try { Compare-BalanceSnapshot ($base+$base) $base | Out-Null }
catch { if ($_.Exception.Message -like 'Duplicate balance row:*') { return }; throw }
throw 'Duplicate accepted'
