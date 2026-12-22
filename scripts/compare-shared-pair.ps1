# Compare a shared launch to two independent, current-build reference fights.
param(
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$First,
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Reverse,
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$ReturnCapture
)
$ErrorActionPreference='Stop'
$root="$PSScriptRoot/../BepInEx/config/menu-review"
$parent=(Get-Content "$root/$ReturnCapture/return-from.txt" -Raw).Trim()
if ($parent -cnotmatch '^story-[a-f0-9]{32}$' -or
    @($First,$Reverse,$ReturnCapture,$parent | Sort-Object -Unique).Count -ne 4) {
    throw 'Four distinct captures required.'
}
foreach ($id in $First,$Reverse) {
    if ((Test-Path "$root/$id/return-leg") -or (Test-Path "$root/$id/return-from.txt")) {
        throw 'Use independent reference fights.'
    }
}
& "$PSScriptRoot/compare-battles.ps1" -Runs $First,$Reverse -Matchups | Out-Null
& "$PSScriptRoot/compare-battles.ps1" -Runs $parent,$ReturnCapture -Matchups | Out-Null
$opening=& "$PSScriptRoot/compare-practice-speed.ps1" -Reference $First -Replay $parent -FirstLeg
$returning=& "$PSScriptRoot/compare-practice-speed.ps1" -Reference $Reverse -Replay $ReturnCapture -SharedLaunch
foreach ($leg in $opening,$returning) {
    [pscustomobject]@{
        inputs=$leg.inputs; sameTotals=$leg.sameTotals; sameCombat=$leg.identicalCombat
        sameScale=$leg.identicalSetupScale; sameDecisionDamage=$leg.identicalDecisionDamage
        matched=$leg.sameTotals -and $leg.identicalTrace -and $leg.identicalSetupScale -and $leg.identicalDecisionDamage
        events=$leg.combatEvents; firstReference=$leg.firstReference; firstReplay=$leg.firstReplay
        independentSeconds=$leg.referenceSeconds; sharedSeconds=$leg.replaySeconds
        independentSetup=$leg.referenceSetupSeconds; sharedSetup=$leg.replaySetupSeconds
    }
}
