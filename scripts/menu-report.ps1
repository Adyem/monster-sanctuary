param([Parameter(Mandatory)][string]$Run, [string]$Video)
$ErrorActionPreference = 'Stop'
function Find-Checkpoint([string]$Recording, [string]$Image, [double]$Estimate) {
    # File creation precedes the first encoded frame on some ShadowPlay builds.
    # Sample a short window and target the middle of the closest stable view.
    $start = [Math]::Max(0.0, $Estimate - 6.0)
    $seek = $start.ToString('0.000', [cultureinfo]::InvariantCulture)
    $filter = '[0:v]fps=5,scale=256:144,format=gray[a];[1:v]scale=256:144,format=gray[b];[a][b]ssim=stats_file=-'
    $argsIn = @('-ss', $seek, '-i', $Recording, '-i', $Image, '-filter_complex', $filter, '-t', '12', '-f', 'null', 'NUL')
    $stats = & ffmpeg -nostdin -v quiet @decoder @argsIn
    if ($LASTEXITCODE -ne 0) {
        # Older software AV1 decoders reject some NVIDIA recordings.
        if ($decoder.Count) { return }
        $stats = & ffmpeg -nostdin -v quiet -c:v av1_cuvid @argsIn
        if ($LASTEXITCODE -ne 0) { return }
        $script:decoder = @('-c:v', 'av1_cuvid')
    }
    $samples = @(foreach ($line in $stats) {
        if ($line -match '^n:(\d+) .*All:(\d+\.\d+)') {
            [pscustomobject]@{ Frame = [int]$Matches[1]; Score = [double]$Matches[2] }
        }
    })
    if (!$samples.Count) { return }
    $peak = $samples | Sort-Object Score -Descending | Select-Object -First 1
    if ($peak.Score -lt 0.90) { return }
    $left = $right = [array]::IndexOf($samples, $peak)
    $threshold = $peak.Score - 0.012
    while ($left -gt 0 -and $samples[$left-1].Score -ge $threshold) { $left-- }
    while ($right+1 -lt $samples.Count -and $samples[$right+1].Score -ge $threshold) { $right++ }
    if ($left -eq $right) { return }
    return $start + ($samples[$left].Frame + $samples[$right].Frame - 1) / 10
}
$timeline = @(Import-Csv -LiteralPath (Join-Path $Run 'timeline.csv'))
if (!$timeline.Count) { throw 'Empty review timeline.' }
$source = ''
$identityPath = Join-Path $Run 'build.txt'
$capture = if (Test-Path -LiteralPath $identityPath) {
    'Captured route / module / SHA-256: ' + [Net.WebUtility]::HtmlEncode(([IO.File]::ReadAllLines($identityPath) -join ' '))
} else { 'No recorded DLL identity. Do not use this capture to verify a release.' }
$notice = ''
$failure = Join-Path $Run 'failed.txt'
if (Test-Path -LiteralPath $failure) {
    $message = [Net.WebUtility]::HtmlEncode((Get-Content -LiteralPath $failure -First 1))
    $notice = "<p style='color:#ffb082'>Failed after last capture: $message</p>"
}
$events = @()
$battle = Join-Path $Run 'combat.csv'
if (Test-Path -LiteralPath $battle) {
    $log = @(Import-Csv -LiteralPath $battle)
    if ($log.Count) {
        $last = $log[-1]
        $summary = [Net.WebUtility]::HtmlEncode("Turn $($last.turn) · Lead hits: $($last.leadHits) · Enemy hits: $($last.enemyHits) · Last event: $($last.event)")
        $notice += "<p>$summary · <a style='color:#67e1c4' href='combat.csv'>Combat log</a></p>"
    }
}
$inputs = Join-Path $Run 'inputs.csv'
if (Test-Path -LiteralPath $inputs) { $events = @(Import-Csv -LiteralPath $inputs) }
$offset = '0'
$matchFrames = $false
$decoder = @()
if ($Video) {
    $clip = Get-Item -LiteralPath $Video
    if ($clip.Extension -ne '.mp4') { throw 'Expected a ShadowPlay MP4.' }
    $source = [Net.WebUtility]::HtmlEncode(([uri]$clip.FullName).AbsoluteUri)
    $start = [DateTimeOffset]::Parse($timeline[0].utc).UtcDateTime
    $lead = ($start - $clip.CreationTimeUtc).TotalSeconds - [double]$timeline[0].seconds
    $offset = $lead.ToString('0.00',[cultureinfo]::InvariantCulture)
    $matchFrames = $null -ne (Get-Command ffmpeg -CommandType Application -ErrorAction SilentlyContinue)
}
$previous = [DateTimeOffset]::MinValue
$buttons = foreach ($row in $timeline) {
    if ($row.frame -notmatch '^[0-9]{2}-[a-zA-Z0-9-]+$' -or $row.seconds -notmatch '^\d+\.\d+$') { throw 'Invalid timeline.' }
    $name = $row.frame
    if (!(Test-Path -LiteralPath (Join-Path $Run "$name.png"))) { throw "Missing $name" }
    $at = [DateTimeOffset]::Parse($row.utc)
    $keys = foreach ($eventRow in $events) {
        $time = [DateTimeOffset]::Parse($eventRow.utc)
        if ($time -gt $previous -and $time -le $at) { "$($eventRow.key) ($($eventRow.frames)f)" }
    }
    $previous = $at
    $hint = [Net.WebUtility]::HtmlEncode(($keys -join ' > '))
    $seconds = $row.seconds
    $method = 'Estimated'
    if ($matchFrames) {
        $found = Find-Checkpoint $clip.FullName (Join-Path $Run "$name.png") ([double]$seconds + $lead)
        if ($null -ne $found) {
            $seconds = ($found - $lead).ToString('0.000', [cultureinfo]::InvariantCulture)
            $method = 'Matched'
        }
    }
    "<button data-time='$seconds' data-method='$method' data-frame='$name' data-keys='$hint'>$name</button>"
}
$target = Join-Path $Run 'review.html'
@"
<!doctype html><meta charset="utf-8"><title>Randomized Gear | Menu review</title>
<style>body{background:#101820;color:#eee;font:16px system-ui;margin:2%}main{display:flex;gap:1%}main>*{width:49%;object-fit:contain}img{width:100%}button,input{font:inherit;padding:.45em;margin:.2em;border:0;border-radius:.3em}button{background:#263b50;color:white;cursor:pointer}button.active,button:hover{background:#67e1c4;color:#101820}input{width:5em}</style>
<h2>Randomized Gear · Menu review</h2>
<p style="overflow-wrap:anywhere">$capture</p>
$notice
<main><video muted controls></video><a target="_blank"><img alt="Game capture"></a></main>
<p id="controls">Recording offset (s) <input type="number" step=".1" value="$offset">
<button id="slow">Half speed</button><button id="free">Stop looping</button></p>
<p>Choose a step to inspect it. Click the screenshot for full size. Check clipping, highlights and prices visually.</p>
<p id="actions"></p><nav>$($buttons -join ' ')</nav>
<script>
const v=document.querySelector('video'), image=document.querySelector('img'), shift=document.querySelector('input');
const src='$source', steps=document.querySelectorAll('nav button');
if(src) v.src=src; else {v.hidden=true; document.getElementById('controls').hidden=true;}
let pick,from,to;
function show(b,play){
  if(pick) pick.classList.remove('active');
  pick=b; b.classList.add('active');
  image.parentNode.href=image.src=b.dataset.frame+'.png';
  const at=Number(b.dataset.time)+Number(shift.value);
  const timing=src ? b.dataset.method+' at '+at.toFixed(2)+'s. ' : '';
  document.querySelector('#actions').textContent=timing+(b.dataset.keys ? 'Inputs since previous capture: '+b.dataset.keys : '');
  from=Math.max(0,at-.65); to=at+.95;
  if(src && play){ v.currentTime=from; v.play().catch(()=>{}); }
}
steps.forEach(b=>b.onclick=()=>show(b,true));
shift.onchange=()=>show(pick,true);
v.ontimeupdate=()=>{if(!v.paused && v.currentTime>=to)v.currentTime=from;};
document.querySelector('#free').onclick=()=>to=Infinity;
document.querySelector('#slow').onclick=e=>{v.playbackRate=v.playbackRate===1?.5:1;e.target.textContent=v.playbackRate===1?'Half speed':'Normal speed';};
show(steps[0],false);
</script>
"@ | Set-Content -LiteralPath $target -Encoding UTF8
Write-Output $target
