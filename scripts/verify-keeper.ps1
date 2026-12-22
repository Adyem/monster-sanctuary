param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
$lines=@(Get-Content -LiteralPath "$Directory/steps.log")
$bench=@(Get-Content -LiteralPath "$Directory/keeper-rosters.txt")
$inputTeams=@(Get-Content -LiteralPath "$Directory/benchmark.txt")
$result=@(Import-Csv -LiteralPath "$Directory/result.csv")
if ($result.Count -ne 1 -or $bench.Count -ne 2 -or $inputTeams.Count -ne 7 -or
    @($lines -ceq "nativeKeeper $bench").Count -ne 1 -or
    @($lines -ceq 'keeperDeployment 3 3 3 3 native').Count -ne 1 -or
    ($lines -cmatch '^keeper(Scale|Opening|Infinity|Formulas)') -or
    ($lines -cmatch '^keeperSelect lead ' -join ',') -cne 'keeperSelect lead 0,keeperSelect lead 1,keeperSelect lead 2') {
    throw 'Missing native Keeper setup or mixed practice rules.'
}
$r=$result[0]
if ($r.outcome -cnotin 'win','loss' -or $r.team -cne $inputTeams[0] -or $r.rival -cne $inputTeams[5] -or
    $r.variant -cne $inputTeams[1] -or $r.rivalVariant -cne $inputTeams[6] -or $r.seed -ne $inputTeams[2] -or
    $r.battleSeed -ne $inputTeams[4] -or $r.region -cne 'Control' -or ($r.opponents -split '\+').Count -ne 6) {
    throw 'Unexpected Keeper result.'
}
$profiles=@(& "$PSScriptRoot/trial-profiles.ps1")
$groups=@{scriptBuild=$r.team;scriptBench=$bench[0];rivalBuild=$r.rival;rivalBench=$bench[1]}
foreach ($group in $groups.Keys) {
    $trio=@($profiles | Where-Object team -ceq $groups[$group])
    if ($trio.Count -ne 3 -or @($lines -cmatch "^$group ").Count -ne 3) { throw "Invalid $group" }
    foreach ($seat in 0..2) {
        $prefix="$group $seat $($trio[$seat].species) $($trio[$seat].shift) "
        if (@($lines | Where-Object { $_.StartsWith($prefix) }).Count -ne 1) { throw "Wrong $group seat $seat" }
    }
}
$left=@{ally=3;enemy=3}
$seen=@{}
$opening=0
$reply=$false
$actions=0
foreach ($line in $lines) {
    if ($line -cmatch '^rivalMove ') { $reply=$true }
    if ($line -cmatch '^action ') {
        $actions++
        if (!$reply) { $opening++ }
    }
    if ($line -cnotmatch '^keeperEntry ') { continue }
    if ($line -cnotmatch '^keeperEntry (\d+) (ally|enemy) [012] ([345]) ([012]) False$') { throw 'Unexpected Keeper replacement' }
    $side=$Matches[2]
    $key="$side/$($Matches[3])"
    $left[$side]--
    if ($seen[$key] -or $left[$side] -ne [int]$Matches[4]) { throw 'Duplicate or missing reserve' }
    $seen[$key]=$true
}
$loser=if ($r.outcome -eq 'win') {'enemy'} else {'ally'}
if (!$reply -or $opening -ne 2 -or $actions -ne [int]$r.actions -or $left[$loser] -ne 0 -or
    @($lines -cmatch '^keeperResult ').Count -ne 1 -or
    $lines -cnotcontains "keeperResult $($r.outcome) $($left.ally) $($left.enemy)") {
    $actual=$lines -cmatch '^keeperResult ' -join '; '
    throw "Keeper mismatch: opener=$opening reply=$reply actions=$actions/$($r.actions) expected=$($r.outcome) $($left.ally) $($left.enemy) observed=$actual"
}
[pscustomobject]@{opening=$opening;allyEntries=3-$left.ally;enemyEntries=3-$left.enemy;outcome=$r.outcome;rounds=$r.turns}
