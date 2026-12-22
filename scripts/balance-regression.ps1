[CmdletBinding(DefaultParameterSetName='Plan')]
param(
    [string]$Scenario='charge-poison',
    [ValidateSet('Smoke','Panel','Wide')][string]$Panel='Wide',
    [ValidateSet(137,5731,12007)][int]$GearSeed=5731,
    [Parameter(ParameterSetName='Plan')][string]$Practice,
    [Parameter(ParameterSetName='Plan')][switch]$Launch,
    [Parameter(ParameterSetName='Plan')][switch]$FastPractice,
    [Parameter(ParameterSetName='Plan')][switch]$SharedLaunch,
    [Parameter(ParameterSetName='Plan')][switch]$Tactical,
    [Parameter(ParameterSetName='Plan')][int[]]$DeferSeeds,
    [ValidatePattern('^[a-z0-9][a-z0-9-]{0,47}$')][string]$Checkpoint,
    [Parameter(ParameterSetName='Plan')][ValidateRange(1,100000)][int]$Limit=100000,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$Runs,
    [Parameter(ParameterSetName='Snapshot',Mandatory)][switch]$Snapshot,
    [Parameter(ParameterSetName='Summary',Mandatory)][switch]$Summary,
    [Parameter(ParameterSetName='Matrix',Mandatory)][switch]$Matrix,
    [Parameter(ParameterSetName='FirstTurn',Mandatory)][switch]$FirstTurn,
    [Parameter(ParameterSetName='Stalls',Mandatory)][switch]$Stalls,
    [Parameter(ParameterSetName='Openings',Mandatory)][switch]$Openings,
    [Parameter(ParameterSetName='Openings')][switch]$ByMove,
    [Parameter(ParameterSetName='Check',Mandatory)][switch]$Check,
    [Parameter(ParameterSetName='Check')][string]$Baseline,
    [Parameter(ParameterSetName='Check')][switch]$FailOnChange
)
$ErrorActionPreference = 'Stop'
$scenarios = & "$PSScriptRoot/balance-scenarios.ps1"
if ($Scenario -cnotin $scenarios.Keys) { throw "Choose a scenario: $($scenarios.Keys -join ', ')" }
# Nested, pinned panels. The first eight sample all eight bands of the wide panel.
$seeds = @(& "$PSScriptRoot/battle-seeds.ps1")
$count = @{Smoke=1;Panel=8;Wide=32}[$Panel]
$options = $scenarios[$Scenario]
$options.Seed = $GearSeed
$options.BattleSeeds = $seeds[0..($count-1)]
$grid = "$PSScriptRoot/test-matchup-grid.ps1"
if ($PSCmdlet.ParameterSetName -eq 'Plan') {
    if ($Checkpoint) { $options.Checkpoint = $Checkpoint }
    if ($SharedLaunch) { $options.SharedLaunch = $true }
    if ($Tactical) { $options.Tactical = $true }
    if ($DeferSeeds) { $options.DeferSeeds = $DeferSeeds }
    if ($Practice) { $options.Practice = $Practice }
    if ($Runs) { $options.ResumeFrom = $Runs }
    return & $grid @options -Launch:$Launch -Limit $Limit -FastPractice:$FastPractice
}
$plan = @(& $grid @options)
if ($Checkpoint) {
    if ($Runs) { throw 'Use either a checkpoint or explicit runs.' }
    $entries = @(Get-Content -LiteralPath "$PSScriptRoot/../BepInEx/config/menu-review/grid-$Checkpoint.txt")
    if (!$entries.Count -or @($entries -cnotmatch '^story-[a-f0-9]{32}$').Count) { throw 'Invalid grid checkpoint.' }
    $Runs = $entries
}
if ($Matrix -or $FirstTurn -or $Openings -or $Stalls) {
    if ($options.Regions) { throw 'Win matrices require a rival scenario.' }
    . "$PSScriptRoot/matchup-metrics.ps1"
    $matches = @{}
    foreach ($id in $Runs) {
        $result = @(Import-Csv -LiteralPath "$PSScriptRoot/../BepInEx/config/menu-review/$id/result.csv")
        $r = $result[0]
        $key = "$($r.team)/$($r.variant)>$($r.rival)/$($r.rivalVariant)@$($r.region)#$($r.battleSeed)"
        if ($result.Count -ne 1 -or $r.seed -cne "$GearSeed" -or $matches.ContainsKey($key)) {
            throw "Wrong gear seed, duplicate or invalid matrix capture: $id"
        }
        $matches[$key] = $id
    }
    $ready = @()
    # Rival plans always schedule the two assignments back to back.
    for ($i=0; $i -lt $plan.Count; $i+=2) {
        $a,$b = $plan[$i].fight,$plan[$i+1].fight
        if ($matches[$a] -and $matches[$b]) {
            $ready += $matches[$a],$matches[$b]
        } elseif ($matches[$a] -or $matches[$b]) {
            $single = if ($matches[$a]) { $matches[$a] } else { $matches[$b] }
            & "$PSScriptRoot/compare-battles.ps1" -Runs $single -Rotation | Out-Null
            Write-Warning "Waiting for reverse fight; excluded $single"
        }
        $matches.Remove($a)
        $matches.Remove($b)
    }
    if ($matches.Count) { throw 'Unexpected fight outside the matrix schedule.' }
    $rows = @(if ($ready.Count) { & "$PSScriptRoot/compare-battles.ps1" -Runs $ready -RegressionRows })
    if ($Stalls) { return Measure-StallPanel $rows }
    if ($FirstTurn) { return Measure-FirstTurn $rows }
    if ($ByMove) { return Measure-OpeningLines $rows }
    if ($Openings) { return Measure-RivalOpenings $rows }
    return Get-WinMatrix -Rows $rows -Schedule $options.Builds
}
if ($Runs.Count -ne $plan.Count) { throw "Expected $($plan.Count) captures; got $($Runs.Count). Preview with -Runs to find gaps." }
if ($Snapshot) {
    foreach ($id in $Runs) {
        if (Test-Path -LiteralPath "$PSScriptRoot/../BepInEx/config/menu-review/$id/return-from.txt") {
            throw 'Experimental return captures cannot define a baseline. Use independent launches.'
        }
    }
    . "$PSScriptRoot/battle-publications.ps1"
    $published=Get-PublishedBattles "$PSScriptRoot/../BepInEx/config/menu-review"
    foreach ($id in $Runs) {
        if (!$published[$id]) { throw 'Unpublished captures cannot define a baseline.' }
    }
}
$rows = @(& "$PSScriptRoot/compare-battles.ps1" -Runs $Runs -RegressionRows)
$pending = @{}
foreach ($job in $plan) { $pending[$job.fight] = $true }
$root = Split-Path -Parent $PSScriptRoot
$plugin = (Get-FileHash "$root/BepInEx/plugins/MonsterSanctuaryMod.dll").Hash
$game = (Get-FileHash "$root/Monster Sanctuary_Data/Managed/Assembly-CSharp.dll").Hash
$snapshotRows = foreach ($r in $rows) {
    $target = if ($r.rival) { "$($r.rival)/$($r.rivalVariant)" } else { '' }
    $key = "$($r.team)/$($r.variant)>$target@$($r.region)#$($r.battleSeed)"
    if ($r.seed -ne "$GearSeed" -or !$pending.ContainsKey($key)) { throw "Unexpected gear seed or fight: $key" }
    $pending.Remove($key)
    $identity = @($r.scriptBuilds,$r.rivalBuilds,($r.opponents -replace ':\d+(?=\+|$)','')) -join '~'
    if ($r.meals) { $identity += "~$($r.meals)" }
    if ($r.policy -ne 'native') { $identity += "~$($r.policy)" }
    $hash = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($identity))).Replace('-','') }
    finally { $hash.Dispose() }
    [pscustomobject]@{
        schema=1; scenario=$Scenario; gearSeed=$GearSeed; fight=$key; plugin=$plugin; game=$game
        rules=$r.ruleset; room=$r.room; loadout=$digest; playback=$r.speedMode
        infinityRule=if ($r.rival -and $r.infinityRule -ne 'legacy') { $r.infinityRule }
        openingRule=if ($r.rival -and $r.openingRule -eq 'offline-2') { $r.openingRule }
        outcome=$r.outcome; turns=$r.turns; responders=$r.responders; rivalActions=$r.rivalActions
        actions=$r.actions; enemyLoss=$r.enemyLoss; allyLoss=$r.allyLoss; enemyTicks=$r.enemyTicks; allyTicks=$r.allyTicks
        allyAbsorbed=$r.allyAbsorbed; enemyAbsorbed=$r.enemyAbsorbed; healing=$r.healing; shielding=$r.shielding
        allyOneShots=$r.allyOneShots; enemyOneShots=$r.enemyOneShots; lowMana=$r.lowMana; fallbacks=$r.fallbacks
    }
}
if ($pending.Count) { throw "Missing fights: $($pending.Keys -join ', ')" }
if ($Summary) {
    . "$PSScriptRoot/matchup-metrics.ps1"
    return Measure-Matchups $rows
}
if ($Snapshot) { return $snapshotRows | Sort-Object fight }
if (!$Baseline) { $Baseline = "$PSScriptRoot/balance-baselines/$Scenario-$Panel-$GearSeed.csv" }
. "$PSScriptRoot/balance-diff.ps1"
$before = @(Import-Csv -LiteralPath $Baseline)
if (!$before.Count) { throw 'Empty baseline.' }
$diff = @(Compare-BalanceSnapshot $before $snapshotRows)
$diff
if ($FailOnChange -and ($diff | Where-Object status -ne Unchanged)) { throw 'Balance review required.' }
