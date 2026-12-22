param(
    [Parameter(Mandatory)][string]$Team,
    [Parameter(Mandatory,ParameterSetName='Rival')][string]$Rival,
    [Parameter(Mandatory,ParameterSetName='Wild')][string]$Region,
    [Parameter(ParameterSetName='Rival')]
    [ValidateSet('peak','peakguard','peakhybrid')][string]$RivalVariant = 'peak',
    [switch]$IncludeHybrid,
    [ValidateSet(137,5731,12007)][int]$Seed = 5731,
    [Parameter(Mandatory)][ValidateRange(1,2147470000)][int[]]$BattleSeeds,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$Practice,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$ResumeFrom,
    [ValidateRange(1,90)][int]$Rounds = 1,
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
if (([bool]$Practice -eq [bool]$ResumeFrom) -or $BattleSeeds.Count -gt 3 -or
    @($BattleSeeds | Sort-Object -Unique).Count -ne $BattleSeeds.Count) {
    throw 'Select one practice source or resume list and one to three distinct battle seeds.'
}
$root = Join-Path $PSScriptRoot '../BepInEx/config/menu-review'
$runner = Join-Path $PSScriptRoot 'test-paired-battles.ps1'
$options = @{ Team=$Team; Seed=$Seed; Variants=@('peak','peakguard') }
if ($IncludeHybrid) { $options.Variants += 'peakhybrid' }
$size = $options.Variants.Count
if ($Rival) { $options.Rival=$Rival; $options.RivalVariant=$RivalVariant }
else { $options.Region=$Region }
$reuse = @{}
$original = $null
foreach ($run in $ResumeFrom) {
    $result = Import-Csv "$root/$run/result.csv"
    $battle = [int]$result.battleSeed
    if ($battle -notin $BattleSeeds) { throw "Unrequested battle seed: $battle" }
    $checksum = (Get-FileHash "$root/$run/original/checksums.txt").Hash
    if ($original -and $original -cne $checksum) { throw 'Resume inputs differ across seeds.' }
    $original = $checksum
    if (!$reuse.ContainsKey($battle)) { $reuse[$battle] = @() }
    $reuse[$battle] += $run
}
if ($Practice -and !(Test-Path "$root/$Practice/complete.txt")) { throw 'Incomplete practice source.' }
# Validate every supplied capture before launching even the first missing fight.
$plan = foreach ($battle in $BattleSeeds) {
    $prior = if ($reuse[$battle]) { @{ResumeFrom=$reuse[$battle]} } else { @{} }
    & $runner @options @prior -BattleSeed $battle -VerifyOnly
}
if ($VerifyOnly) { return $plan }
& "$PSScriptRoot/test-balance-trials.ps1" -PeakCoverage | Out-Null
$queue=@(foreach ($row in $plan) {
    if ($row.verified) { continue }
    $job=$options.Clone()
    $job.Variants=@($row.variant)
    $job.BattleSeed=$row.battleSeed
    $job
})
$all=@($ResumeFrom | Where-Object { $_ })
if ($queue.Count) {
    $source=if ($ResumeFrom) { @{QueueSource=$ResumeFrom[0]} } else { @{Practice=$Practice} }
    $new=@(& $runner -Queue $queue @source -StageOnly)
    $all+=$new.capture
}
$lookup=@{}
foreach ($run in $all) {
    $result=Import-Csv "$root/$run/result.csv"
    $lookup["$($result.battleSeed)/$($result.variant)"]=$run
}
$captures=@(foreach ($row in $plan) { $lookup["$($row.battleSeed)/$($row.variant)"] })
if ($Rival) { & "$PSScriptRoot/compare-battles.ps1" -Runs $captures -PeakSeries -Rounds $Rounds }
else {
    for ($i=0; $i -lt $captures.Count; $i+=$size) {
        & "$PSScriptRoot/compare-battles.ps1" -Runs $captures[$i..($i+$size-1)] -PeakSeries -Rounds $Rounds
    }
}
& "$PSScriptRoot/publish-battle-batch.ps1" -Runs $captures -Expected ($size*$BattleSeeds.Count)
