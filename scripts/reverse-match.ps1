param(
    [Parameter(Mandatory)][ValidatePattern('^story-[a-f0-9]{32}$')][string]$Run,
    [switch]$VerifyOnly
)
# One additional launch only. Use the original input, not post-fight sandbox data.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot "../BepInEx/config/menu-review/$Run"
& "$PSScriptRoot/compare-battles.ps1" -Runs $Run -Rotation | Out-Null
$first = Import-Csv "$dir/result.csv"
if (!$first.rival -or !$first.rivalVariant -or $first.region -cne 'Control') {
    throw 'Only an offline rival match can be reversed.'
}
$options = @{
    Team=$first.rival; Variants=@($first.rivalVariant)
    Rival=$first.team; RivalVariant=$first.variant
    Seed=[int]$first.seed; BattleSeed=[int]$first.battleSeed
    ReverseFrom=$Run
}
$second = & "$PSScriptRoot/test-paired-battles.ps1" @options -VerifyOnly:$VerifyOnly -StageOnly
if ($VerifyOnly) { return $second }
if (!$second.capture) { throw 'No reverse capture returned.' }
& "$PSScriptRoot/compare-battles.ps1" -Runs $Run,$second.capture -SwapSides
& "$PSScriptRoot/publish-battle-batch.ps1" -Runs $Run,$second.capture -Expected 2
