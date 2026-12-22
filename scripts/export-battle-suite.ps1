# Local only: identifiers, paths and source checksums are never exported.
param([switch]$Preview)
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../BepInEx/config/menu-review"
$teams=@((& "$PSScriptRoot/trial-profiles.ps1").team)
$params=(Get-Command "$PSScriptRoot/test-paired-battles.ps1").Parameters
$styles=$params.Variants.Attributes.ValidValues
$regions=$params.Region.Attributes.ValidValues
$version='v'+(Get-Item "$PSScriptRoot/../BepInEx/plugins/MonsterSanctuaryMod.dll").VersionInfo.FileVersion
$hash=(Get-FileHash "$PSScriptRoot/../BepInEx/plugins/MonsterSanctuaryMod.dll").Hash
if ($version -cnotmatch '^v\d+\.\d+\.\d+$') { throw 'Unexpected release' }
$plan=@(& "$PSScriptRoot/battle-coverage.ps1")
. "$PSScriptRoot/battle-publications.ps1"
$published=Get-PublishedBattles $root
if (!$published.Count) { throw 'No completed batches to export.' }
function Number($value) {
    if ("$value" -eq '') { return }
    if ("$value" -cnotmatch '^\d+$') { throw 'Unexpected battle metric' }
    [int]$value
}
$rows=foreach ($dir in Get-ChildItem -LiteralPath $root -Directory -Filter 'story-*' | Sort-Object Name) {
    $path=$dir.FullName
    if (!$published[$dir.Name]) { continue }
    $r=Import-Csv "$path/result.csv"
    $build=(Get-Content "$path/complete.txt" -First 1).Split(' ')[0]
    if ($build -cnotmatch '^v\d+\.\d+\.\d+$' -or $r.team -cnotin $teams -or $r.variant -cnotin $styles -or
        $r.outcome -cnotin 'win','loss' -or ($r.region -and $r.region -cnotin $regions) -or
        ($r.rival -and ($r.rival -cnotin $teams -or $r.rivalVariant -cnotin $styles))) { throw 'Unexpected battle identity' }
    $mode=if ($r.rival) {'3v3'} else {'Wild'}
    $a=$r.team
    $b=if ($r.rival) {$r.rival} elseif ($r.region) {$r.region} else {'unspecified'}
    $policy=if (Test-Path "$path/tactics.txt") {(Get-Content "$path/tactics.txt" -Raw).Trim()} else {'native'}
    if ($policy -cnotin 'native','roles-v1','buff-only','cut-only','buff-cut') { throw 'Unknown policy' }
    $scope=if ($build -eq $version -and (Test-Path "$path/build.txt") -and
        (Get-Content "$path/build.txt" -Raw).Contains($hash)) {'Current'} else {'Historical'}
    if ((Test-Path "$path/return-from.txt") -or (Test-Path "$path/first-focus.txt") -or
        (Test-Path "$path/return-leg") -or $policy -notin 'native','roles-v1') { $scope='Probe' }
    if (Test-Path "$path/keeper-rosters.txt") {
        $mode='6v6'
        $check=& "$PSScriptRoot/verify-keeper.ps1" -Directory $path
        $x,$y=Get-Content "$path/keeper-rosters.txt"
        $a+="+$x"
        $b+="+$y"
        $policy='keeper'
    }
    $speed=if (Test-Path "$path/fast-practice.txt") {'Fast'} else {'Normal'}
    [pscustomobject]@{build=$build;scope=$scope;mode=$mode;team=$a;target=$b;gear=$r.variant;other=[string]$r.rivalVariant
        policy=$policy;speed=$speed;seed=Number $r.battleSeed;gearSeed=Number $r.seed;outcome=$r.outcome
        rounds=Number $r.turns;actions=Number $r.actions;healing=Number $r.healing;shielding=Number $r.shielding
        knockouts=Number $r.knockouts;mana=Number $r.mana;hpLost=Number $r.allyLoss;enemyHP=Number $r.enemyLoss}
}
if (@($rows).Count -ne $published.Count) { throw 'Missing battle. Keeping the last complete export.' }
$ordered=@($rows | Sort-Object scope,mode,team,target,build,gear,seed)
$byCase=@{}
function Key($mode,$a,$b,$gear,$other) {
    if ($mode -eq 'Wild') { return "$mode/$a/$gear/$b" }
    "$mode/" + ((@("$a/$gear","$b/$other") | Sort-Object) -join '/')
}
foreach ($fight in $ordered) {
    $key=Key $fight.mode $fight.team $fight.target $fight.gear $fight.other
    if (!$byCase[$key]) { $byCase[$key]=@() }
    $byCase[$key]+=$fight
}
foreach ($case in $plan) {
    $key=Key $case.mode $case.team $case.target $case.gear $case.other
    $games=$byCase[$key]
    $current=@($games | Where-Object scope -eq Current)
    $case | Add-Member NoteProperty current $current.Count
    $case | Add-Member NoteProperty past @($games | Where-Object scope -eq Historical).Count
    $case | Add-Member NoteProperty probes @($games | Where-Object scope -eq Probe).Count
}
$results=foreach ($group in ($ordered | Group-Object build,scope,mode,team,target,gear,other,policy,speed,gearSeed)) {
    $g=$group.Group
    $row=$g[0] | Select-Object build,scope,mode,team,target,gear,other,policy,speed
    $row | Add-Member NoteProperty games $g.Count
    $row | Add-Member NoteProperty wins @($g | Where-Object outcome -eq win).Count
    $row | Add-Member NoteProperty rounds ($g | Measure-Object rounds -Sum).Sum
    $row | Add-Member NoteProperty gearSeed $g[0].gearSeed
    $row
}
$payload=[ordered]@{version=$version;plan=$plan;fights=$ordered;results=@($results | Sort-Object scope,mode,team,target,build,gear,other,policy,speed,gearSeed)}
if ($Preview) { return [pscustomobject]$payload }
$out="$PSScriptRoot/../outputs/balance"
[IO.Directory]::CreateDirectory($out) | Out-Null
$temp="$out/Suite.$PID.tmp"
ConvertTo-Json -InputObject $payload -Depth 4 -Compress | Set-Content -LiteralPath $temp -Encoding utf8
Move-Item -LiteralPath $temp -Destination "$out/Suite.json" -Force
$publisher="$PSScriptRoot/sync-balance.py"
if (Test-Path $publisher) {
    & python $publisher Files
    if ($LASTEXITCODE) { throw 'Report refresh failed. Completed suite retained. Retry with python scripts/sync-balance.py Files.' }
} else {
    & "$PSScriptRoot/battle-report.ps1" -Directory $out
}
Write-Host "Battle suite: $($ordered.Count) completed fights, $($plan.Count) scheduled cases."
