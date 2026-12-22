param([Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Run)
# Reuse one real completed capture; all runner calls are verification only.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot "../BepInEx/config/menu-review/$Run"
$result = Import-Csv "$dir/result.csv"
$runner = Join-Path $PSScriptRoot 'test-paired-battles.ps1'
$other = if ($result.variant -eq 'vanilla') { 'campaign' } else { 'vanilla' }
$options = @{
    Team=$result.team; Region=$result.region; Seed=[int]$result.seed
    Variants=@($result.variant,$other); ResumeFrom=@($Run)
}
$options.BattleSeed = if ($result.battleSeed) { [int]$result.battleSeed } else { $options.Seed }
if ($result.rival) {
    $options.Rival = $result.rival
    $options.RivalVariant = $result.rivalVariant
    if ($result.variant -eq 'vanilla') { throw 'Vanilla-only match has no second variant to resume.' }
    $other = if ($result.variant -eq 'offense') { 'defense' } else { 'offense' }
    $options.Variants = @($result.variant,$other)
}
$plan = @(& $runner @options -VerifyOnly)
if ($plan.Count -ne 2 -or !$plan[0].verified -or $plan[1].verified -or
    $plan[0].variant -cne $result.variant -or $plan[1].variant -cne $other) {
    throw 'Incorrect resume plan'
}
function Reject([hashtable]$changes, [string]$message) {
    $bad = $options.Clone()
    foreach ($key in $changes.Keys) { $bad[$key] = $changes[$key] }
    try { & $runner @bad -VerifyOnly | Out-Null }
    catch {
        if ($_.Exception.Message.StartsWith($message)) { return }
        throw
    }
    throw "Accepted invalid plan: $message"
}
Reject @{Seed=1 + ($options.Seed % 2147470000)} 'Unmatched or duplicate'
Reject @{BattleSeed=1 + ($options.BattleSeed % 2147470000)} 'Unmatched or duplicate'
Reject @{ResumeFrom=@($Run,$Run)} 'Unmatched or duplicate'
Reject @{Variants=@($other)} 'Unmatched or duplicate'
Reject @{Variants=@($other,$other)} 'Choose distinct'
Reject @{Slot=6} 'Resume uses the original'
Reject @{Practice=$Run} 'Resume uses the original'
Reject @{ResumeFrom=('story-' + [guid]::NewGuid().ToString('N'))} 'Incomplete:'
Write-Output 'Battle resume passed: one verified plan and eight rejected plans.'
if ($result.seed -in 137,5731,12007) {
    $actors = @(& "$PSScriptRoot/compare-battles.ps1" -Runs $Run -Loadouts)
    if ($actors.Count -ne 3 -or ($actors.seat -join ',') -ne '0,1,2' -or
        [int]$actors[1].slot -ne 1+[int]$actors[0].slot -or [int]$actors[2].slot -ne 1+[int]$actors[1].slot) {
        throw 'Loadout order changed'
    }
    Write-Output 'Loadout report passed: three consecutive combat seats.'
}
