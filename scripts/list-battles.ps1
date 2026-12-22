# Inventory only. Historical captures span different rules, builds and probes.
param([string]$Team, [string]$Version, [switch]$Details, [switch]$IncludeStaged)
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../BepInEx/config/menu-review"
. "$PSScriptRoot/battle-publications.ps1"
$published=Get-PublishedBattles $root
$rows=foreach ($dir in Get-ChildItem -LiteralPath $root -Directory -Filter 'story-*') {
    if (!$IncludeStaged -and !$published[$dir.Name]) { continue }
    $path=$dir.FullName
    if (!(Test-Path "$path/result.csv")) { continue }
    $r=Import-Csv -LiteralPath "$path/result.csv"
    if ($Team -and $Team -notin $r.team,$r.rival) { continue }
    $build='unknown'
    if ((Test-Path "$path/complete.txt") -and (Get-Content "$path/complete.txt" -First 1) -match '^(v[\d.]+) ') {
        $build=$Matches[1]
    }
    if ($Version -and $build -ne $Version) { continue }
    $status=if ($published[$dir.Name]) {'complete'} elseif (Test-Path "$path/failed.txt") {'failed'} else {'unpublished'}
    $bench=if (Test-Path "$path/keeper-rosters.txt") { Get-Content "$path/keeper-rosters.txt" }
    $mode=if ($bench) {'Keeper 6v6'} elseif ($r.rival) {'3v3'} else {'Wild'}
    $a=$r.team
    $b=$r.rival
    if ($bench) { $a+='+'+$bench[0]; $b+='+'+$bench[1] }
    $match=if ($b) { (@($a,$b) | Sort-Object) -join ' vs ' }
        elseif ($r.region) { "$a @ $($r.region)" } else { "$a @ unspecified" }
    [pscustomobject]@{
        mode=$mode; matchup=$match; build=$build; status=$status
        opener=$a; gear=$r.variant; opponentGear=$r.rivalVariant; seed=$r.battleSeed
        outcome=$r.outcome; rounds=$r.turns; capture=$dir.Name
    }
}
if ($Details) { return $rows | Sort-Object build,matchup,seed }
$rows | Group-Object mode,matchup,status | Sort-Object Count -Descending | ForEach-Object {
    $first=$_.Group[0]
    [pscustomobject]@{mode=$first.mode; matchup=$first.matchup; status=$first.status; captures=$_.Count
        builds=($_.Group.build | Sort-Object -Unique) -join ', '}
}
