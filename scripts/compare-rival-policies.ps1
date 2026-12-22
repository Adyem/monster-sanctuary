# Matched single-direction A/B; never combine these runs as additional seeds.
param(
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Native,
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Tactical
)
$ErrorActionPreference = 'Stop'
$root = "$PSScriptRoot/../BepInEx/config/menu-review"
$pair = foreach ($id in $Native,$Tactical) {
    $dir = "$root/$id"
    if ((Test-Path "$dir/return-from.txt") -or (Test-Path "$dir/fast-practice.txt") -or
        (Test-Path "$dir/tactics.txt") -ne ($id -eq $Tactical)) {
        throw 'Use an independent native control and an independent tactical fight at normal speed.'
    }
    & "$PSScriptRoot/compare-battles.ps1" -Runs $id -Rotation | Out-Null
    $r = Import-Csv "$dir/result.csv"
    $steps = Get-Content "$dir/steps.log"
    $first = @($steps -cmatch '^rivalMove 0 ')
    $targets = @($steps -cmatch '^rivalTarget 0 ')
    if (!$first.Count) { throw 'Defender never chose a round-one action.' }
    $identity = foreach ($file in 'build.txt','original/checksums.txt','benchmark.txt') {
        (Get-FileHash "$dir/$file").Hash
    }
    $actors = $steps -cmatch '^(scriptBuild|rivalBuild|meals|lineup|roster|opponents|combatSpeed|keeperScale) '
    $opening = @()
    foreach ($step in $steps) {
        if ($step -cmatch '^(tactic|rivalMove) ') { break }
        if ($step -cmatch '^(action|target|state|decisionDamage|hit|gain|absorbed|hp) ') { $opening += $step }
    }
    if (!$opening.Count -or !$r.rival) { throw 'Missing attacker evidence.' }
    [pscustomobject]@{
        identity=($identity + $actors + $opening + $r.room) -join ';'
        events=@($steps -cmatch '^(action|target|state|decisionDamage|hit|gain|absorbed|hp|rivalMove|rivalTarget) ')
        policy=if ($id -eq $Tactical) { (Get-Content "$dir/tactics.txt" -Raw).Trim() } else { 'native' }
        buff=@($targets -cmatch '^rivalTarget 0 1 FullOffense3 ' | Select-Object -First 1)[0]
        widow=@($first -cmatch '^rivalMove 0 2 ' | Select-Object -First 1)[0]
        widowTarget=@($targets -cmatch '^rivalTarget 0 2 ' | ForEach-Object { $_.Split(' ')[4] })[0]
        reply=($first -creplace '^rivalMove 0 ', '') -join ';'
        targets=if ($targets.Count) { ($targets | ForEach-Object { $_.Split(' ')[4] }) -join ';' }
        turns=$r.turns; outcome=$r.outcome
        winner=if ($r.outcome -eq 'win') { $r.team } else { $r.rival }
        seed=$r.battleSeed
    }
}
$a,$b = $pair
if ($a.identity -cne $b.identity) { throw 'Inputs or pre-response events differ.' }
$difference = 'unknown'
if ($a.targets -and $b.targets) {
    $difference = 'none'
    for ($i=0; $i -lt [Math]::Max($a.events.Count,$b.events.Count); $i++) {
        $left = if ($i -lt $a.events.Count) { $a.events[$i] } else { '<end>' }
        $right = if ($i -lt $b.events.Count) { $b.events[$i] } else { '<end>' }
        if ($left -cne $right) {
            $difference = "$left vs $right"
            break
        }
    }
}
[pscustomobject]@{
    firstRecordedDifference=$difference
    policy=$b.policy
    nativeFinisherTarget=$a.widowTarget; tacticalFinisherTarget=$b.widowTarget
    buffRedirectObserved=if ($a.buff -and $b.buff) { $a.buff -cne $b.buff -and $b.buff -cmatch ' rival-2 none$' }
    cutSwitchObserved=if ($a.widow -and $b.widow) { $a.widow -cne $b.widow -and $b.widow -cmatch ' FatalCut$' }
    battleSeed=$a.seed; nativeReply=$a.reply; tacticalReply=$b.reply
    nativeTargets=$a.targets; tacticalTargets=$b.targets
    nativeWinner=$a.winner; tacticalWinner=$b.winner
    nativeRounds=$a.turns; tacticalRounds=$b.turns; flipped=$a.outcome -ne $b.outcome
}
