# Project only public game metrics. No save data, paths, capture IDs, hashes or account details.
param([Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$Runs)
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../BepInEx/config/menu-review"
$teams=@((& "$PSScriptRoot/trial-profiles.ps1").team)
$regions=(Get-Command "$PSScriptRoot/test-paired-battles.ps1").Parameters.Region.Attributes.ValidValues
$variants=(Get-Command "$PSScriptRoot/test-paired-battles.ps1").Parameters.Variants.Attributes.ValidValues
$entries=@{}
. "$PSScriptRoot/battle-publications.ps1"
$published=Get-PublishedBattles $root
foreach ($id in $Runs) {
    if (!$published[$id]) { throw 'Unpublished battle. Keeping the last complete dashboard.' }
    $dir="$root/$id"
    if ((Test-Path "$dir/return-from.txt") -or (Test-Path "$dir/first-focus.txt")) { throw 'Experimental capture in baseline' }
    $r=Import-Csv "$dir/result.csv"
    $a="$($r.team)/$($r.variant)"
    $b=if ($r.rival) { "$($r.rival)/$($r.rivalVariant)" } else { $r.region }
    $key="$a>$b#$($r.battleSeed)"
    if ($entries.ContainsKey($key)) { throw 'Duplicate battle in dashboard input' }
    $entries[$key]=[pscustomobject]@{id=$id; reverse=if ($r.rival) { "$b>$a#$($r.battleSeed)" }}
}
$ready=@($entries.Values | Where-Object { !$_.reverse -or $entries.ContainsKey($_.reverse) })
if (!$ready.Count -or $ready.Count -ne $Runs.Count) { throw 'Missing reciprocal fight. Nothing published.' }
$rows=@(& "$PSScriptRoot/compare-battles.ps1" -Runs $ready.id -RegressionRows)
$version=(Get-Content "$root/$($ready[0].id)/complete.txt" -First 1).Split(' ')[0]
if ($version -cnotmatch '^v\d+\.\d+\.\d+$') { throw 'Bad release label' }
$metrics=foreach ($r in $rows) {
    if ($r.team -cnotin $teams -or ($r.rival -and $r.rival -cnotin $teams) -or
        $r.region -cnotin $regions -or $r.policy -cnotin 'native','roles-v1' -or
        $r.variant -cnotin $variants -or
        ($r.rival -and ($r.rivalVariant -cnotin $variants -or $r.infinityRule -ne 'offline-10' -or
            $r.openingRule -ne 'offline-2'))) { throw 'Unsupported dashboard input' }
    $opponent=if ($r.rival) { "$($r.rival)/$($r.rivalVariant)" } else { $r.region }
    $actor="$($r.team)/$($r.variant)"
    $winner=if ($r.outcome -eq 'win') { $actor } else { $opponent }
    [pscustomobject]@{build=$version;mode=if ($r.rival) {'Keeper'} else {'PvE'}
        seed=[int]$r.battleSeed;opener=$actor;opponent=$opponent;winner=$winner;rounds=[int]$r.turns
        gear=[int]$r.seed;policy=$r.policy;falls=if ($r.rival) {[int]$r.fallsBeforeReply}
        infinity=if ($r.rival) {[math]::Max([int]$r.allyInfinityPeak,[int]$r.enemyInfinityPeak)}}
}
$out="$PSScriptRoot/../outputs/balance"
[IO.Directory]::CreateDirectory($out) | Out-Null
$mode=$metrics[0].mode
$summary=foreach ($group in ($metrics | Group-Object opener,opponent)) {
    $a=$group.Group[0].opener
    $b=$group.Group[0].opponent
    $reverse=@($metrics | Where-Object { $_.opener -eq $b -and $_.opponent -eq $a })
    [pscustomobject]@{team=$a;target=$b;games=$group.Count;first=@($group.Group | Where-Object winner -eq $a).Count
        second=if ($reverse.Count) { @($reverse | Where-Object winner -eq $a).Count }
        meanRounds=[math]::Round(($group.Group | Measure-Object rounds -Average).Average,2)
        longest=($group.Group | Measure-Object rounds -Maximum).Maximum
        late=@($group.Group | Where-Object rounds -gt 20).Count}
}
$dest=Join-Path $out "$mode.json"
$temp="$dest.$PID.tmp"
$payload=[ordered]@{build=$version; gear=$metrics[0].gear; policy=$metrics[0].policy
    openingRule=if ($mode -eq 'Keeper') {'offline-2'}
    summary=@($summary | Sort-Object { (@($_.team,$_.target) | Sort-Object) -join ':' },team)
    fights=@($metrics | Sort-Object seed,opener,opponent)}
ConvertTo-Json -InputObject $payload -Depth 4 -Compress | Set-Content -LiteralPath $temp -Encoding utf8
Move-Item -LiteralPath $temp -Destination $dest -Force
Write-Host "Dashboard ready: $mode / $($metrics.Count) fights"
$sync=Join-Path $PSScriptRoot 'sync-balance.py'
if ((Test-Path $sync) -and (Test-Path "$PSScriptRoot/../.secrets") -and
    (Select-String -Quiet -LiteralPath "$PSScriptRoot/../.secrets" -Pattern '^BALANCE_GOOGLE_SERVICE_ACCOUNT=')) {
    & python $sync $mode
    if ($LASTEXITCODE) { Write-Warning 'Local Sheet upload failed; export retained for scheduled refresh.' }
}
