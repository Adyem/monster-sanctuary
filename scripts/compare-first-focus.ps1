param([Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Probe)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/matchup-metrics.ps1"
$root="$PSScriptRoot/../BepInEx/config/menu-review"
$control=(Get-Content "$root/$Probe/first-focus.txt" -Raw).Trim()
if ($control -cnotmatch '^story-[a-f0-9]{32}$' -or $control -eq $Probe) { throw 'Invalid focus control' }
$pair=foreach ($id in $control,$Probe) {
    $dir="$root/$id"
    if ((Test-Path "$dir/return-from.txt") -or (Test-Path "$dir/fast-practice.txt")) { throw 'Independent controls only' }
    & "$PSScriptRoot/compare-battles.ps1" -Runs $id -Rotation -FirstFocus:($id -eq $Probe) | Out-Null
    $row=Import-Csv "$dir/result.csv"
    $steps=Get-Content "$dir/steps.log"
    $prefix=foreach ($line in $steps) {
        if ($line -cmatch '^target ') { break }
        if ($line -cnotmatch '^(\d+ |firstFocus )') { $line }
    }
    if ($prefix[-1] -cne 'action 0 PoisonBomb5 -> PoisonBomb5' -or
        $prefix -cnotcontains 'keeperInfinityRule offline 10' -or $prefix -cnotcontains 'policy roles-v1') {
        throw 'Missing tactical Poison opener'
    }
    $states=@{}
    foreach ($line in $prefix) {
        if ($line -cmatch '^state 0 1 enemy ([012]) (\d+) (\d+) \d+ (.*)$') {
            $states["1/enemy/$($Matches[1])"]=@{hp=[int]$Matches[2];shield=[int]$Matches[3];effects=$Matches[4]}
        }
    }
    $inputs=foreach ($file in 'original/checksums.txt','benchmark.txt','build.txt') { (Get-FileHash "$dir/$file").Hash }
    [pscustomobject]@{
        signature=($inputs+$prefix) -join "`n"
        target=($steps -cmatch '^target ')[0].Substring(7)
        ranked=Get-PoisonFocusSeat $states 1
        names=@($row.opponents.Split('+') | ForEach-Object { $_.Split(':')[0] })
        winner=if ($row.outcome -eq 'win') { $row.team } else { $row.rival }
        turns=$row.turns; seed=$row.battleSeed
    }
}
$a,$b=$pair
if ($a.signature -cne $b.signature) { throw 'Different inputs or pre-selection events' }
$marker="firstFocus $([array]::IndexOf($a.names,$a.target)) $($a.ranked)"
if ($steps -cnotcontains $marker -or $b.target -cne $a.names[$a.ranked]) { throw 'Incorrect first focus target' }
[pscustomobject]@{seed=$a.seed; before=$a.target; after=$b.target; changed=$a.target -cne $b.target
    controlWinner=$a.winner; probeWinner=$b.winner; controlRounds=$a.turns; probeRounds=$b.turns}
