# Read only the committed dashboard export, never individual Unity captures.
param([string]$Directory="$PSScriptRoot/../outputs/balance")
$ErrorActionPreference='Stop'
$data=Get-Content -LiteralPath "$Directory/Suite.json" -Raw | ConvertFrom-Json
if (!$data.fights.Count) { throw 'No completed tests.' }
function EscapeHtml($s) { [Net.WebUtility]::HtmlEncode([string]$s) }
function Label([string]$s) {
    $labels=@{plainage='Unshifted aging';plaincrit='Neutral Blade Widow';peak='Peak';peakguard='Peak guard';peakhybrid='Peak hybrid';regen='Regeneration'}
    $parts=foreach ($part in $s.Split('+')) {
        if ($labels[$part]) { $labels[$part] }
        elseif ($part) { ($part.Substring(0,1).ToUpper()+$part.Substring(1)) -creplace '([a-z])([A-Z])','$1 $2' }
    }
    EscapeHtml ($parts -join ' + ')
}
function Score($rows) {
    if (!$rows.Count) { return '—' }
    $w=@($rows | Where-Object won).Count
    "$w–$($rows.Count-$w)"
}
$groups=@{}
foreach ($f in $data.fights) {
    if ($f.outcome -notin 'win','loss' -or $f.mode -notin 'Wild','6v6','3v3') { throw 'Invalid result.' }
    $wild=$f.mode -eq 'Wild'
    $a="$(Label $f.team) <small>$(Label $f.gear)</small>"
    $b=Label $f.target
    if (!$wild) { $b+=" <small>$(Label $f.other)</small>" }
    $first=$wild -or $a -le $b
    if (!$first) { $a,$b=$b,$a }
    $key=@($f.scope,$f.mode,$f.build,$f.policy,$f.speed,$f.gearSeed,$a,$b) -join '|'
    if (!$groups[$key]) { $groups[$key]=@() }
    $groups[$key]+=[pscustomobject]@{first=$first;won=($first -eq ($f.outcome -eq 'win'));seed=$f.seed;rounds=$f.rounds}
}
$html=@(
'<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Battle report</title>
<style>body{margin:3% auto;padding:0 3%;max-width:1180px;background:#f3f6fa;color:#172946;font:16px/1.5 system-ui}table{width:100%;border-collapse:collapse;background:white}td,th{text-align:left;padding:12px;border-bottom:1px solid #dce5ef}th{background:#19395b;color:white}small{display:block;color:#526682}h2{margin-top:32px}summary{cursor:pointer;font-weight:bold;padding:10px}progress{width:96px;display:block;accent-color:#147664}section{overflow:auto}b{color:#98500a}</style>
<h1>Battle report</h1>'
"$(EscapeHtml $data.version) · $(@($data.fights | Where-Object scope -eq Current).Count) current fights · $($data.fights.Count) across all builds"
'<p>Read each row from the left team perspective. W–L includes both positions. Opening and replying use different controllers, so the split alone cannot prove a first-turn advantage. A dash means untested.</p>'
foreach ($scope in 'Current','Historical','Probe') {
    if ($scope -ne 'Current') { "<details><summary>$scope · $(@($data.fights | Where-Object scope -eq $scope).Count) fights</summary>" }
    foreach ($mode in 'Wild','6v6','3v3') {
        $title=@{Wild='Wild encounters';'6v6'='Keeper duels · six per side';'3v3'='Practice · three per side'}[$mode]
        $keys=@($groups.Keys | Where-Object { $_.StartsWith("$scope|$mode|") } | Sort-Object)
        "<h2>$title</h2>"
        if (!$keys.Count) { '<p>No completed fights for this build group.</p>'; continue }
        $split=if ($mode -ne 'Wild') { '<th>Opened</th><th>Replied</th>' }
        "<section><table><tr><th>Team</th><th>Against</th><th>W–L</th><th>Win rate</th>$split<th>Avg rounds</th><th>Evidence</th></tr>"
        foreach ($k in $keys) {
            $s,$m,$build,$policy,$speed,$gearSeed,$a,$b=$k.Split('|')
            $rows=$groups[$k]
            $pct=[Math]::Round(100*@($rows | Where-Object won).Count/$rows.Count)
            $avg=[Math]::Round(($rows | Measure-Object rounds -Average).Average,1)
            $seeds=@($rows | Group-Object seed)
            $sample="$($rows.Count) fights · $($seeds.Count) seeds"
            $enough=$seeds.Count
            $cells=''
            if ($mode -ne 'Wild') {
                $opens=@($rows | Where-Object first)
                $replies=@($rows | Where-Object { !$_.first })
                $cells="<td>$(Score $opens)</td><td>$(Score $replies)</td>"
                $enough=@($seeds | Where-Object { $_.Group.first -contains $true -and $_.Group.first -contains $false }).Count
                $sample+=" · $enough paired"
            }
            $note=if ($enough -lt 8) { '<b>Small sample</b>' }
                elseif ($mode -ne 'Wild' -and ($pct -lt 40 -or $pct -gt 60)) { '<b>Review matchup</b>' }
            "<tr><td>$a</td><td>$b</td><td>$(Score $rows)</td><td>$pct%<progress max=100 value=$pct></progress></td>$cells<td>$avg</td><td>$note<small>$sample<br>$(EscapeHtml "$build · $policy · $speed · gear seed $gearSeed")</small></td></tr>"
        }
        '</table></section>'
    }
    if ($scope -ne 'Current') { '</details>' }
}
'<p>Small sample: fewer than eight seeds (paired for duels). Review flags use the 40–60% duel target, not a significance test. Wild encounters have no win-rate target.</p>'
)
$temp="$Directory/report.$PID.tmp"
$html | Set-Content -LiteralPath $temp -Encoding utf8
Move-Item -LiteralPath $temp -Destination "$Directory/report.html" -Force
Write-Host "Battle report: $Directory/report.html"
