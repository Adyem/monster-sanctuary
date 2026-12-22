param([Parameter(Mandatory)][string[]]$Runs, [ValidateRange(1,90)][int]$Rounds = 3)
$ErrorActionPreference = 'Stop'
# Validate identities, controls, action logs and the fixed observation window.
& "$PSScriptRoot/test-battle-actors.ps1" -Runs $Runs -Rounds $Rounds | Out-Null
$rows = @(& "$PSScriptRoot/compare-battles.ps1" -Runs $Runs -Rounds $Rounds)
if (@($rows | Group-Object team,region,battleSeed).Count -ne 1) {
    throw 'Keep team, region and battle seed fixed for a gear sweep.'
}
$groups = @($rows | Group-Object seed)
if ($groups.Count -lt 2) { throw 'Supply at least two distinct gear seeds.' }
$samples = foreach ($group in $groups) {
    $base = @($group.Group | Where-Object variant -eq vanilla)
    $gear = @($group.Group | Where-Object variant -eq campaign)
    if ($group.Count -ne 2 -or $base.Count -ne 1 -or $gear.Count -ne 1) {
        throw "Expected one vanilla and one campaign result for seed $($group.Name)"
    }
    $control = $base[0]
    $candidate = $gear[0]
    if (!$control.sharedEnemyLoss) { throw 'Cannot compare percentage gains against zero damage.' }
    [pscustomobject]@{
        seed=[int]$group.Name
        enemyLoss=$candidate.sharedEnemyLoss
        change=100.0 * ($candidate.sharedEnemyLoss / $control.sharedEnemyLoss - 1)
        allyDelta=$candidate.sharedAllyLoss - $control.sharedAllyLoss
        healingDelta=$candidate.sharedHealing - $control.sharedHealing
        shieldingDelta=$candidate.sharedShielding - $control.sharedShielding
        outcome=$candidate.outcome
        lowMana=[int]$candidate.lowMana
        actions=[int]$candidate.actions
        lowManaPct=[Math]::Round(100.0 * [int]$candidate.lowMana / [int]$candidate.actions,1)
        turns=[int]$candidate.turns
    }
}
$ordered = @($samples | Sort-Object change,seed)
$lower = [int][Math]::Floor(($ordered.Count - 1) / 2)
$upper = [int][Math]::Floor($ordered.Count / 2)
$median = ($ordered[$lower].change + $ordered[$upper].change) / 2
[pscustomobject]@{
    team=$rows[0].team; region=$rows[0].region; battleSeed=$rows[0].battleSeed
    completeRounds=$Rounds; gearSeeds=$ordered.Count; vanillaOutcome=$control.outcome
    vanillaEnemyLoss=$control.sharedEnemyLoss
    vanillaLowManaPct=[Math]::Round(100.0 * [int]$control.lowMana / [int]$control.actions,1)
    campaignWins=@($ordered | Where-Object outcome -eq win).Count
    minDamageChangePct=[Math]::Round($ordered[0].change,1)
    medianDamageChangePct=[Math]::Round($median,1)
    maxDamageChangePct=[Math]::Round($ordered[-1].change,1)
    samples=$ordered
}
