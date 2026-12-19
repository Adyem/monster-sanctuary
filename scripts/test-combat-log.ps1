param([Parameter(Mandatory)][string]$Log, [switch]$Support, [switch]$BattleSalvage)
$ErrorActionPreference = 'Stop'
$rows = @(Import-Csv -LiteralPath $Log)
if (!$rows.Count) { throw 'Empty combat log.' }
if ($BattleSalvage) {
    $required = 'dawnkeeper-four','choose-heal','heal-finished','salvage-set','salvage-cancel','salvaged-magic','complete'
    $events = @($rows | Where-Object event -in $required)
    if (($events.event -join ',') -ne ($required -join ',')) {
        throw 'Missing or repeated Dawnkeeper and battle salvage checkpoints.'
    }
}
if ($Support) {
    $heal = @($rows | Where-Object event -in 'choose-heal','heal-preview','confirm-heal','heal-shield')
    if (($heal.event -join ',') -ne 'choose-heal,heal-preview,confirm-heal,heal-shield') {
        throw 'Missing ordered Heal checkpoints.'
    }
    foreach ($stat in 'targetHP','targetShield') {
        if ($heal[1].$stat -notmatch '^\d+$' -or $heal[3].$stat -notmatch '^\d+$' -or
            $heal[1].$stat -ne $heal[2].$stat -or
            [int]$heal[3].$stat -le [int]$heal[2].$stat) { throw "Invalid Heal preview or gain: $stat" }
    }
    $finished = $rows | Where-Object event -eq 'heal-finished'
    $ticks = @($rows | Where-Object event -eq 'heal-tick')
    if (@($finished).Count -ne 1 -or $ticks.Count -lt 2 -or
        $heal[1].predictedHeal -notmatch '^[1-9]\d*$' -or $heal[1].predictedHeal -ne $heal[2].predictedHeal) {
        throw 'Missing multi-tick heal or stable native preview.'
    }
    $hp = [int]$heal[2].targetHP
    # The first HealMonster observer can run before Bloom's Harmony postfix.
    # The first post-grant sample and every subsequent tick must agree.
    for ($i = 0; $i -lt $ticks.Count; $i++) {
        $tick = $ticks[$i]
        $beforeBloom = $i -eq 0 -and $tick.targetShield -eq $heal[2].targetShield
        if ([int]$tick.frame -lt [int]$heal[2].frame -or [int]$tick.frame -gt [int]$finished.frame -or
            [int]$tick.targetHP -le $hp -or (!$beforeBloom -and $tick.targetShield -ne $heal[3].targetShield)) {
            throw "Unexpected healing or repeated shield at frame $($tick.frame)."
        }
        $hp = [int]$tick.targetHP
    }
    $actual = $hp - [int]$heal[2].targetHP
    if ($actual -ne [int]$heal[2].predictedHeal -or $hp -ne [int]$finished.targetHP) {
        throw "Preview predicted $($heal[2].predictedHeal) HP, ticks restored $actual."
    }
    Write-Host "Native preview matched $actual HP across $($ticks.Count) ticks."
    if (!$finished -or $finished.targetShield -ne $heal[3].targetShield) {
        throw 'Barrier Bloom shield changed again before the next action.'
    }
    if ($finished.targetHP -notmatch '^\d+$' -or [int]$finished.targetHP -lt [int]$heal[3].targetHP) {
        throw 'Heal lost HP before the action finished.'
    }
    Write-Host "Heal HP: $($heal[1].targetHP) -> $($heal[3].targetHP) -> $($finished.targetHP); shield: $($finished.targetShield)."
}
$step = 0
$sequence = 'choose-attack','confirm-target','player-hit','enemy-hit','VictoryScreen','ResultScreen','ExpScreen','complete'
$lastFrame = -1
$enemy = $lead = 0
foreach ($row in $rows) {
    if ([int]$row.frame -lt $lastFrame) { throw 'Combat frames out of order.' }
    $lastFrame = [int]$row.frame
    $label = if ($row.event -eq 'phase') { $row.state } else { $row.event }
    if ($step -lt $sequence.Count -and $label -eq $sequence[$step]) { $step++ }
    if ($row.event -eq 'enemy-hit') { $enemy++ }
    if ($row.event -eq 'player-hit' -and [int]$row.leadHits -gt $lead) { $lead++ }
    if ([int]$row.enemyHits -ne $enemy -or [int]$row.leadHits -ne $lead) {
        throw "Inconsistent combat counters at frame $lastFrame."
    }
}
if ($step -ne $sequence.Count) { throw "Combat review missing ordered step: $($sequence[$step])" }
$last = $rows[-1]
if ($last.event -ne 'complete' -or $last.state -ne 'Inactive' -or [int]$last.turn -lt 1 -or $lead -lt 1) {
    throw 'Expected a multi-turn battle, equipped lead hit and completed exit.'
}
Write-Host "Combat passed: $lead lead hits, $enemy enemy hits, final turn index $($last.turn)."
