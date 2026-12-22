# Four isolated fights per seed in one process. Preview by default.
param(
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$Practice,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$Runs,
    [ValidateRange(1,2147470000)][ValidateCount(1,64)][int[]]$BattleSeeds=@(137),
    [ValidateSet('critical','plaincrit')][string]$Rival='critical',
    [switch]$Launch,
    [switch]$Summary,
    [ValidateRange(1,256)][int]$Limit=256
)
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../BepInEx/config/menu-review"
if ($Launch -and (!$Practice -or !(Test-Path "$root/$Practice/complete.txt") -or
    (Test-Path "$root/$Practice/failed.txt"))) { throw 'Supply a complete disposable practice source.' }
if (@($BattleSeeds | Sort-Object -Unique).Count -ne $BattleSeeds.Count) { throw 'Duplicate battle seed.' }
$arms='native','cut-only','buff-only','buff-cut'
$known=@{}
$source=$null
function Measure-Reply($id) {
    # End before the opener can act again. Include upkeep, not the next attack.
    $active=$false
    $loss=$shield=$bleed=$falls=0
    foreach ($line in (Get-Content "$root/$id/steps.log")) {
        if ($line -cmatch '^rivalMove 0 ') { $active=$true }
        if (!$active) { continue }
        if ($line -cmatch '^(action |rivalMove [1-9]|[1-9]\d* MonsterTurn .* True$)') { break }
        if ($line -cmatch '^hp ally (\S+) .+ (\d+) (\d+) \d+$') {
            $amount=[Math]::Max(0,([int]$Matches[2] - [int]$Matches[3]))
            $loss+=$amount
            if ($Matches[1] -ceq 'TriggerBleedDamage') { $bleed+=$amount }
            if ($amount -gt 0 -and $Matches[3] -eq '0') { $falls++ }
        } elseif ($line -cmatch '^absorbed [01] ally \S+ (\d+) (\d+)$') {
            $shield+=[Math]::Max(0,([int]$Matches[1] - [int]$Matches[2]))
        }
    }
    if ($active) { [pscustomobject]@{ hp=$loss; shield=$shield; bleed=$bleed; falls=$falls } }
}
function Get-CutDecision($id) {
    $choice=Get-Content "$root/$id/steps.log" | Where-Object { $_ -cmatch '^tactic 0 2 ' } | Select-Object -First 1
    if (!$choice) { return 'no-action' }
    $original,$requested,$played=$choice.Split(' ')[3,4,5]
    if ($original -ceq 'FatalCut') { return 'already-selected' }
    if ($requested -cne 'FatalCut') { return 'not-requested' }
    if ($played -cne 'FatalCut') { return 'unavailable' }
    'switched'
}
function Get-CutCheck($id) {
    $checks=@(Get-Content "$root/$id/steps.log" | Where-Object { $_ -cmatch '^cutCheck ' })
    if (!$checks.Count) { return }
    if ($checks.Count -ne 1) { throw "Duplicate Fatal Cut check: $id" }
    if ($checks[0] -ceq 'cutCheck missing') { return 'missing-skill' }
    if ($checks[0] -cnotmatch '^cutCheck (\d+) (\d+) (-?\d+) (True|False) (True|False)$') {
        throw "Invalid Fatal Cut check: $id"
    }
    if ($Matches[5] -ceq 'True') { return 'usable' }
    if ($Matches[4] -ceq 'True') { return 'revived' }
    if ([int]$Matches[3] -gt 0) { return 'cooldown' }
    if ([int]$Matches[1] -lt [int]$Matches[2]) { return "mana $($Matches[1])/$($Matches[2])" }
    'other-restriction'
}
function Confirm-Probe($id) {
    $dir="$root/$id"
    if ((Test-Path "$dir/return-from.txt") -or (Test-Path "$dir/fast-practice.txt")) { throw 'Expected independent standard-speed fight.' }
    & "$PSScriptRoot/compare-battles.ps1" -Runs $id -Rotation | Out-Null
    $row=Import-Csv "$dir/result.csv"
    $arm=if (Test-Path "$dir/tactics.txt") { (Get-Content "$dir/tactics.txt" -Raw).Trim() } else { 'native' }
    $key="$($row.battleSeed)/$arm"
    if ($row.team -cne 'slime' -or $row.variant -cne 'peak' -or $row.rival -cne $Rival -or
        $row.rivalVariant -cne 'peak' -or $row.seed -ne '5731' -or [int]$row.battleSeed -notin $BattleSeeds -or
        $arm -cnotin $arms -or $known.ContainsKey($key)) { throw "Duplicate or unrelated probe: $id" }
    $hash=(Get-FileHash "$dir/original/checksums.txt").Hash
    if ($source -and $source -cne $hash) { throw 'Practice inputs changed.' }
    $known[$key]=$id
    $hash
}
foreach ($id in $Runs) { $source=Confirm-Probe $id }
if ($Launch -and $Runs.Count) {
    $prior=Get-Content "$root/$($Runs[0])/original/checksums.txt"
    $current=foreach ($name in 'Savegame1.dat','slot-0.gear') {
        (Get-FileHash -LiteralPath "$root/$Practice/sandbox/$name").Hash
    }
    if (($prior -join ':') -cne ($current -join ':')) {
        throw 'Practice source no longer matches earlier captures. No fights started.'
    }
}
$started=0
$queue=@(foreach ($seed in $BattleSeeds) {
    foreach ($arm in $arms) {
        $key="$seed/$arm"
        if (!$known[$key] -and $Launch -and $started -lt $Limit) {
            $argsForFight=@{Team='slime';Variants='peak';Rival=$Rival;RivalVariant='peak';Seed=5731;BattleSeed=$seed}
            if ($arm -ne 'native') { $argsForFight.OpeningProbe=$arm }
            $argsForFight
            $started++
        }
    }
})
if ($queue.Count) {
    $new=@(& "$PSScriptRoot/test-paired-battles.ps1" -Queue $queue -Practice $Practice -StageOnly)
    if ($new.Count -ne $queue.Count) { throw 'Incomplete probe queue' }
    foreach ($fight in $new) { $source=Confirm-Probe $fight.capture }
}
$rows=foreach ($seed in $BattleSeeds) {
    foreach ($arm in $arms) {
        $key="$seed/$arm"
        $id=$known[$key]
        $comparison=$null
        if ($id -and $arm -ne 'native' -and $known["$seed/native"]) {
            $comparison=& "$PSScriptRoot/compare-rival-policies.ps1" -Native $known["$seed/native"] -Tactical $id
        }
        $result=if ($id) { Import-Csv "$root/$id/result.csv" }
        $pressure=if ($id) { Measure-Reply $id }
        [pscustomobject]@{
            seed=$seed; policy=$arm; capture=$id
            winner=if ($id) { if ($result.outcome -eq 'win') { 'slime' } else { $Rival } }
            rounds=$result.turns; buffChanged=$comparison.buffRedirectObserved
            cutChanged=$comparison.cutSwitchObserved; flipped=$comparison.flipped
            finisherTarget=if ($id) {
                $entry=Get-Content "$root/$id/steps.log" | Where-Object { $_ -cmatch '^rivalTarget 0 2 ' } | Select-Object -First 1
                if ($entry) { $entry.Split(' ')[4] }
            }
            cutDecision=if ($id -and $arm -in 'cut-only','buff-cut') { Get-CutDecision $id }
            cutCheck=if ($id -and $arm -in 'cut-only','buff-cut') { Get-CutCheck $id }
            firstDifference=$comparison.firstRecordedDifference
            hpLost=$pressure.hp; shieldLost=$pressure.shield; bleedHp=$pressure.bleed; zeroHpEvents=$pressure.falls
        }
    }
}
if ($Launch -and $started -and !@($rows | Where-Object { !$_.capture }).Count) {
    & "$PSScriptRoot/publish-battle-batch.ps1" -Runs $rows.capture -Expected ($arms.Count*$BattleSeeds.Count)
}
if (!$Summary) { return $rows }
# Compare all four arms on exactly the same completed seeds, including no-ops.
$complete=@($rows | Where-Object capture | Group-Object seed | Where-Object Count -eq 4)
$matched=@($complete | ForEach-Object { $_.Group })
foreach ($arm in $arms) {
    $games=@($matched | Where-Object policy -eq $arm)
    $wins=@($games | Where-Object winner -eq $Rival)
    [pscustomobject]@{
        policy=$arm; completeSeeds=$games.Count; pendingSeeds=$BattleSeeds.Count-$games.Count
        defenseWins=$wins.Count; defenseLosses=$games.Count-$wins.Count
        gained=if ($arm -ne 'native') { @($wins | Where-Object flipped).Count }
        lost=if ($arm -ne 'native') { @($games | Where-Object { $_.flipped -and $_.winner -eq 'slime' }).Count }
        buffChanges=if ($arm -ne 'native') { @($games | Where-Object buffChanged).Count }
        attackChanges=if ($arm -ne 'native') { @($games | Where-Object cutChanged).Count }
        cutUnavailable=if ($arm -in 'cut-only','buff-cut') { @($games | Where-Object cutDecision -eq unavailable).Count }
        cutOverrides=if ($arm -in 'cut-only','buff-cut') { @($games | Where-Object cutDecision -eq switched).Count }
        seeds=$games.seed -join ','
    }
}
