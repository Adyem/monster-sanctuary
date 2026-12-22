# Preview by default. Launch only on explicit request, from disposable inputs.
[CmdletBinding(DefaultParameterSetName='Rival')]
param(
    [Parameter(Mandatory)][string[]]$Builds,
    [Parameter(ParameterSetName='Rival')][switch]$AgainstFirst,
    [Parameter(Mandatory,ParameterSetName='Wild')][ValidateCount(1,9)][string[]]$Regions,
    [ValidateSet(137,5731,12007)][int]$Seed = 5731,
    [ValidateCount(1,64)][ValidateRange(1,2147470000)][int[]]$BattleSeeds = @(137),
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$Practice,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$ResumeFrom,
    [switch]$Launch,
    [int[]]$DeferSeeds,
    [switch]$FastPractice,
    [Parameter(ParameterSetName='Rival')][switch]$SharedLaunch,
    [Parameter(ParameterSetName='Rival')][switch]$Tactical,
    [ValidatePattern('^[a-z0-9][a-z0-9-]{0,47}$')][string]$Checkpoint,
    [ValidateRange(1,100000)][int]$Limit = 100000
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../BepInEx/config/menu-review'
$runner = Join-Path $PSScriptRoot 'test-paired-battles.ps1'
$teams = @(& "$PSScriptRoot/trial-profiles.ps1").team
$areas = (Get-Command $runner).Parameters['Region'].Attributes.ValidValues
if ($Checkpoint) {
    $journal = Join-Path $root "grid-$Checkpoint.txt"
    if (Test-Path -LiteralPath $journal) {
        if ($ResumeFrom -or $Practice) { throw 'Existing checkpoint: omit Practice and ResumeFrom.' }
        $entries = @(Get-Content -LiteralPath $journal)
        if (!$entries.Count -or @($entries -cnotmatch '^story-[a-f0-9]{32}$').Count) {
            throw 'Invalid grid checkpoint.'
        }
        $ResumeFrom = $entries
    } elseif (!$Launch) { throw 'Unknown grid checkpoint.' }
}
if ($Practice -and $ResumeFrom) { throw 'Resume from captures or start from practice, not both.' }
if ($Launch -and !$Practice -and !$ResumeFrom) { throw 'Launching requires a disposable practice source or resume IDs.' }
if ($Practice -and (!(Test-Path "$root/$Practice/complete.txt") -or (Test-Path "$root/$Practice/failed.txt"))) {
    throw 'Incomplete practice source.'
}
if ($Builds.Count -lt 2) { throw 'Choose at least two builds.' }
if (@($Builds | Sort-Object -Unique).Count -ne $Builds.Count -or
    @($BattleSeeds | Sort-Object -Unique).Count -ne $BattleSeeds.Count -or
    @($Regions | Sort-Object -Unique).Count -ne $Regions.Count) { throw 'Duplicate grid dimension.' }
foreach ($name in $Builds) {
    if ($name -cnotmatch '^([a-z]+)/(peak|peakguard|peakhybrid)$' -or $Matches[1] -cnotin $teams) {
        throw "Unknown finished build: $name"
    }
}
foreach ($area in $Regions) { if ($area -cnotin $areas) { throw "Unknown region: $area" } }

$jobs = [ordered]@{}
function Add-Fight($player,$target,$area,$battle) {
    $team,$variant = $player.Split('/')
    $opts = @{Team=$team; Variants=@($variant); Seed=$Seed; Region=$area; BattleSeed=$battle}
    if ($FastPractice) { $opts.FastPractice = $true }
    if ($Tactical) { $opts.Tactical = $true }
    if ($target) {
        $opponent,$outfit = $target.Split('/')
        $opts.Rival = $opponent
        $opts.RivalVariant = $outfit
    }
    $key = "$player>$target@$area#$battle"
    $jobs[$key] = [pscustomobject]@{ fight=$key; options=$opts; capture=$null }
}
foreach ($battle in $BattleSeeds) {
    if ($Regions) {
        foreach ($area in $Regions) {
            foreach ($player in $Builds) { Add-Fight $player '' $area $battle }
        }
    } else {
        for ($i=0; $i -lt $Builds.Count; $i++) {
            if ($AgainstFirst -and $i -gt 0) { break }
            for ($j=$i+1; $j -lt $Builds.Count; $j++) {
                Add-Fight $Builds[$i] $Builds[$j] Control $battle
                Add-Fight $Builds[$j] $Builds[$i] Control $battle
            }
        }
    }
}
$anchor = $null
foreach ($run in $ResumeFrom) {
    $r = Import-Csv "$root/$run/result.csv"
    $target = if ($r.rival) { "$($r.rival)/$($r.rivalVariant)" } else { '' }
    $key = "$($r.team)/$($r.variant)>$target@$($r.region)#$($r.battleSeed)"
    $job = $jobs[$key]
    if (!$job -or $job.capture) { throw "Unexpected or duplicate grid capture: $run" }
    $opts = $job.options
    & $runner @opts -ResumeFrom $run -VerifyOnly | Out-Null
    $digest = (Get-FileHash "$root/$run/original/checksums.txt").Hash
    if (!$anchor) { $anchor = $run; $original = $digest }
    elseif ($digest -cne $original) { throw 'Grid captures used different practice saves.' }
    $job.capture = $run
}
if ($DeferSeeds -and @($DeferSeeds | Where-Object { $_ -notin $BattleSeeds }).Count) { throw 'Deferred seed outside this panel.' }
# Scheduling only: do not write synthetic results or hide gaps from coverage.
$remaining = @($jobs.Values | Where-Object { !$_.capture -and $_.options.BattleSeed -notin $DeferSeeds })
if ($DeferSeeds) { Write-Warning "Leaving unresolved seeds pending: $($DeferSeeds -join ', ')" }
if ($Launch -and $remaining.Count) {
    & "$PSScriptRoot/test-balance-trials.ps1" -PeakCoverage | Out-Null
    if ($Checkpoint -and $ResumeFrom -and !(Test-Path -LiteralPath $journal)) {
        $ResumeFrom | Set-Content -LiteralPath $journal -Encoding Ascii
    }
    function Record-Fight($job,$id) {
        if (!$id) { throw "No capture for $($job.fight)" }
        $job.capture = $id
        if ($Checkpoint) {
            if ($job.capture -cnotmatch '^story-[a-f0-9]{32}$') { throw 'Invalid checkpoint capture.' }
            Add-Content -LiteralPath $journal -Value $job.capture -Encoding Ascii
        }
        Write-Host "Finished $($job.fight) $($job.capture)"
    }
    $batch = @($remaining | Select-Object -First $Limit)
    $source = if ($anchor) { @{QueueSource=$anchor} } else { @{Practice=$Practice} }
    $results=@(& $runner -Queue $batch.options @source -StageOnly)
    if ($results.Count -ne $batch.Count) { throw 'Incomplete grid queue' }
    for ($i=0;$i -lt $batch.Count;$i++) { Record-Fight $batch[$i] $results[$i].capture }
    if (@($jobs.Values | Where-Object { !$_.capture }).Count) {
        Write-Host 'Partial panel staged locally. No dashboard results published.'
    } elseif (Test-Path "$PSScriptRoot/publish-battle-batch.ps1") {
        & "$PSScriptRoot/publish-battle-batch.ps1" -Runs $jobs.Values.capture -Expected $jobs.Count
    }
    if (!@($jobs.Values | Where-Object { !$_.capture }).Count -and (Test-Path "$PSScriptRoot/../.secrets") -and
        (Test-Path "$PSScriptRoot/export-balance-dashboard.ps1")) {
        try {
            $done=@($jobs.Values | Where-Object capture | ForEach-Object { $_.capture })
            & "$PSScriptRoot/export-balance-dashboard.ps1" -Runs $done
        } catch { Write-Warning 'Dashboard export skipped. Check paired coverage and rerun export-balance-dashboard.ps1.' }
    }
}
$jobs.Values | Select-Object fight,capture
