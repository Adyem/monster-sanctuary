param([hashtable[]]$Queue, [ValidatePattern('^story-[a-f0-9]{32}$')][string]$QueueSource, [string]$Team = 'poison',
    [ValidateRange(1,2147470000)][int]$Seed = 137,
    [ValidateRange(1,2147470000)][int]$BattleSeed = $Seed,
    [ValidateSet('Control','AncientWoods','SunPalace','HorizonBeach','MagmaChamber','MysticalWorkshop',
        'Underworld','AbandonedTower','ForgottenWorld', IgnoreCase=$false)][string]$Region = 'Control',
    [ValidateSet('vanilla','first','best5','campaign','tempered','crafted','common','magic','rare','epic','legendary',
        'magma','underworld','palace','neutral','offense','defense','balanced','mixed','fortified','guard8','guard9','guard10',
        'bulwark','bastion','peak','peakguard','peakhybrid')][string[]]$Variants = @('vanilla','campaign'),
    [ValidateRange(1,100)][int]$Slot = 6,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$Practice,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string[]]$ResumeFrom,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$SeriesInput,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$GridInput,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$GearControlFrom,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$ChangeRivalGearFrom,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$ReverseFrom,
    [string]$Rival,
    [string]$ReserveTeam,
    [string]$RivalReserveTeam,
    [string]$RivalVariant = 'campaign',
    [switch]$FastPractice,
    [switch]$Tactical,
    [switch]$FirstFocus,
    [ValidateSet('buff-only','cut-only','buff-cut',IgnoreCase=$false)][string]$OpeningProbe,
    [switch]$ReturnLeg,
    [switch]$StageOnly,
    [switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$captures = Join-Path $root 'BepInEx/config/menu-review'
$installed = Join-Path $root 'BepInEx/plugins/MonsterSanctuaryMod.dll'
$build = (Get-FileHash $installed).Hash
if ($PSBoundParameters.ContainsKey('Queue') -and (!$Queue.Count -or $ReturnLeg -or $ResumeFrom -or
    ([bool]$QueueSource -eq [bool]$Practice))) { throw 'Queue needs exactly one disposable input.' }
$teams = @(& "$PSScriptRoot/trial-profiles.ps1")
$nativeKeeper = $PSBoundParameters.ContainsKey('ReserveTeam') -or $PSBoundParameters.ContainsKey('RivalReserveTeam')
if ($nativeKeeper -and (!$Practice -or !$Rival -or $ReturnLeg -or $Tactical -or $OpeningProbe -or $FirstFocus -or
    $ResumeFrom -or $SeriesInput -or $GridInput -or $ReverseFrom -or $ChangeRivalGearFrom -or $GearControlFrom -or
    $Variants.Count -ne 1 -or $ReserveTeam -cnotin $teams.team -or $RivalReserveTeam -cnotin $teams.team -or
    $Team -eq $ReserveTeam -or $Rival -eq $RivalReserveTeam)) {
    throw 'Native Keeper requires two different trios per side, one loadout, independent practice input and native AI.'
}
if ($FirstFocus -and (!$Tactical -or !$GridInput -or $ReturnLeg -or $FastPractice -or
    $Team -cne 'poison' -or $Rival -cne 'slime' -or $Variants.Count -ne 1)) {
    throw 'First focus requires an independent tactical Poison vs Slime control.'
}
if ($OpeningProbe) {
    if ($Tactical -or !$Practice -or $ReturnLeg -or $FastPractice -or $Variants.Count -ne 1 -or
        $Rival -cnotin 'critical','plaincrit') { throw 'Opening probes need one standalone Critical defense on a practice copy.' }
    $Tactical = $true
}
$policyName = if ($OpeningProbe) { $OpeningProbe } elseif ($Tactical) { 'roles-v1' }
if ($Tactical -and ((!$Practice -and !$GridInput -and !$ResumeFrom -and !$GearControlFrom) -or
    $Rival -cnotin 'slime','critical','plaincrit','poison' -or $Team -cnotin 'slime','critical','plaincrit','poison')) {
    throw 'Tactical practice requires supported Slime, Poison or Critical profiles and disposable inputs.'
}
foreach ($id in @($ResumeFrom) + @($GridInput) + @($GearControlFrom)) {
    if ($id -and [bool]$Tactical -ne (Test-Path "$captures/$id/tactics.txt")) { throw 'Practice policy mismatch.' }
    if ($id -and $Tactical -and (Get-Content "$captures/$id/tactics.txt" -Raw).Trim() -cne $policyName) { throw 'Practice policy mismatch.' }
}
if ($ReturnLeg -and ((!$Practice -and !$GridInput) -or !$Rival -or $Variants.Count -ne 1 -or $FastPractice -or
    $Variants[0] -cnotin 'peak','peakguard','peakhybrid' -or $RivalVariant -cnotin 'peak','peakguard','peakhybrid' -or
    ($Team -eq $Rival -and $Variants[0] -eq $RivalVariant))) {
    throw 'Return leg needs a disposable practice source and distinct finished rivals at default speed.'
}
if ($Team -cnotin $teams.team) { throw "Unknown team: $Team" }
if ($Rival) {
    $allowed = $MyInvocation.MyCommand.Parameters['Variants'].Attributes.ValidValues
    if ($Rival -cnotin $teams.team -or $RivalVariant -cnotin $allowed -or $Region -ne 'Control' -or
        ($RivalVariant -eq 'vanilla' -and ($Variants.Count -ne 1 -or $Variants[0] -ne 'vanilla')) -or
        ($RivalVariant -ne 'vanilla' -and $Variants -contains 'vanilla')) {
        throw 'Use a known rival, Control region and matching gear modes on both sides.'
    }
} elseif ($PSBoundParameters.ContainsKey('RivalVariant')) { throw 'Select a rival first.' }
if (!$Variants.Count -or @($Variants | Sort-Object -Unique).Count -ne $Variants.Count) {
    throw 'Choose distinct variants.'
}
$reuse = @{}
$baseline = $null
$sources = @($ReverseFrom,$ChangeRivalGearFrom,$GearControlFrom,$SeriesInput,$GridInput | Where-Object { $_ })
if ($sources.Count) {
    if ((!$SeriesInput -and !$GridInput -and (!$Rival -or $Variants.Count -ne 1)) -or $ResumeFrom -or $Practice -or $PSBoundParameters.ContainsKey('Slot') -or
        $sources.Count -ne 1) {
        throw 'Choose one prior rival match and no other save source.'
    }
    $reference = $sources[0]
    $prior = Join-Path $captures $reference
    & "$PSScriptRoot/compare-battles.ps1" -Runs $reference -Rotation | Out-Null
    $first = Import-Csv "$prior/result.csv"
    if ($GridInput) {
        if ($FirstFocus -and ($first.team -cne $Team -or $first.rival -cne $Rival -or
            $first.variant -cne $Variants[0] -or $first.rivalVariant -cne $RivalVariant -or
            $first.battleSeed -ne "$BattleSeed" -or (Test-Path "$prior/return-from.txt"))) {
            throw 'First focus requires the same builds and battle seed as its control.'
        }
        if ([bool]$FastPractice -ne (Test-Path "$prior/fast-practice.txt")) { throw 'Grid requires matching practice speed mode.' }
        $finished = 'peak','peakguard','peakhybrid'
        if ($Variants.Count -ne 1 -or $Variants[0] -cnotin $finished -or $first.variant -cnotin $finished -or
            $first.seed -cne "$Seed" -or [bool]$Rival -ne [bool]$first.rival -or
            ($Rival -and ($RivalVariant -cnotin $finished -or $first.rivalVariant -cnotin $finished))) {
            throw 'Grid input requires finished equipment, the same gear seed and the same ruleset.'
        }
    } elseif ($SeriesInput) {
        if (($Variants -join ',') -cnotin 'peak,peakguard','peak,peakguard,peakhybrid' -or $first.variant -cnotin $Variants -or
            $first.team -cne $Team -or $first.region -cne $Region -or [string]$first.rival -cne $Rival -or
            ($Rival -and $first.rivalVariant -cne $RivalVariant) -or
            $first.seed -ne "$Seed" -or $first.battleSeed -eq "$BattleSeed") {
            throw 'Only the finished matchup battle seed may change.'
        }
    } elseif ($GearControlFrom) {
        if ([bool]$FastPractice -ne (Test-Path "$prior/fast-practice.txt") -or
            (Test-Path "$prior/return-from.txt") -or $ReturnLeg) { throw 'Independent gear controls require matching speed.' }
        $stock = $Variants[0] -ceq 'vanilla' -and $RivalVariant -ceq 'vanilla' -and $first.variant -cne 'vanilla'
        $reroll = $first.variant -ceq $Variants[0] -and $first.rivalVariant -ceq $RivalVariant -and $first.seed -cne "$Seed"
        if ($first.team -cne $Team -or $first.rival -cne $Rival -or $first.battleSeed -cne "$BattleSeed" -or
            !($stock -or $reroll)) { throw 'Change only the gear seed or use vanilla on both teams.' }
    } elseif ($ChangeRivalGearFrom) {
        if ($first.team -cne $Team -or $first.variant -cne $Variants[0] -or $first.rival -cne $Rival -or
            $first.rivalVariant -ceq $RivalVariant -or $first.seed -cne "$Seed" -or $first.battleSeed -cne "$BattleSeed") {
            throw 'Only the rival gear variant may change.'
        }
    } elseif ($first.team -cne $Rival -or $first.variant -cne $RivalVariant -or
        $first.rival -cne $Team -or $first.rivalVariant -cne $Variants[0] -or
        $first.seed -cne "$Seed" -or $first.battleSeed -cne "$BattleSeed") {
        throw 'Reverse match changed the builds or seeds.'
    }
    $baseline = Join-Path $prior original
}
if ($ResumeFrom -and ($Practice -or $PSBoundParameters.ContainsKey('Slot'))) {
    throw 'Resume uses the original input bundle. Do not select another save.'
}
foreach ($run in $ResumeFrom) {
    $prior = Join-Path $captures $run
    # Validate the build, inputs and combat evidence before trusting a prior result.
    & "$PSScriptRoot/compare-battles.ps1" -Runs $run -Rotation | Out-Null
    $result = Import-Csv "$prior/result.csv"
    if ([bool]$FastPractice -ne (Test-Path "$prior/fast-practice.txt")) { throw 'Resume requires matching practice speed mode.' }
    if ([string]$result.rival -cne $Rival -or ($Rival -and $result.rivalVariant -cne $RivalVariant) -or
        $result.team -cne $Team -or $result.seed -cne "$Seed" -or $result.region -cne $Region -or
        ($result.battleSeed -and $result.battleSeed -cne "$BattleSeed") -or
        (!$result.battleSeed -and $Seed -ne $BattleSeed) -or
        $result.variant -cnotin $Variants -or $reuse.ContainsKey($result.variant)) {
        throw "Unmatched or duplicate resume result: $run"
    }
    if (!$baseline) { $baseline = Join-Path $prior original }
    if ((Get-FileHash "$prior/original/checksums.txt").Hash -cne (Get-FileHash "$baseline/checksums.txt").Hash) {
        throw 'Resume results used different saves.'
    }
    $reuse[$result.variant] = $result | Add-Member NoteProperty capture $run -PassThru
    Write-Host "Verified $($result.variant) $run"
}
if ($QueueSource) {
    if (!$Queue -or !(Test-Path "$captures/$QueueSource/complete.txt") -or (Test-Path "$captures/$QueueSource/failed.txt")) { throw 'Invalid queue input' }
    $baseline="$captures/$QueueSource/original"
}
if ($VerifyOnly -and !$Queue) {
    foreach ($variant in $Variants) {
        [pscustomobject]@{ team=$Team; variant=$variant; verified=$reuse.ContainsKey($variant); rival=$Rival; rivalVariant=if ($Rival) { $RivalVariant }; seed=$Seed; battleSeed=$BattleSeed }
    }
    return
}
function Originals {
    $files = @(Get-ChildItem -LiteralPath $profiles[0].FullName -Filter 'Savegame*.dat*' -File -Recurse)
    $files += @(Get-ChildItem -LiteralPath (Join-Path $root 'BepInEx/config/RandomizedGearMode') -Filter 'slot-*.gear*' -File)
    ($files | Sort-Object FullName | Get-FileHash | ForEach-Object { $_.Path + ':' + $_.Hash }) -join ';'
}
# Build the full queue before touching Steam. Each entry has one immutable loadout.
$jobs = if ($Queue) {
    foreach ($entry in $Queue) {
        if ($entry.Variants.Count -ne 1 -or $entry.Keys.Where({ $_ -notin @(
            'Team','Variants','Rival','RivalVariant','Region','Seed','BattleSeed','FastPractice',
            'ReserveTeam','RivalReserveTeam','Tactical','OpeningProbe','StageOnly') }).Count) {
            throw 'Unexpected battle queue option.'
        }
        $inputId=if ($Practice) { $Practice } else { $QueueSource }
        $plan = & $PSCommandPath @entry -VerifyOnly -Practice $inputId
        $job = $entry.Clone()
        $job.Seed=$plan.seed
        $job.BattleSeed=$plan.battleSeed
        if (!$job.Region) { $job.Region='Control' }
        if ($job.Rival) { $job.RivalVariant=$plan.rivalVariant }
        $job
    }
} else {
    foreach ($variant in $Variants) {
        if ($reuse.ContainsKey($variant)) { continue }
        @{Team=$Team;Variants=@($variant);Seed=$Seed;BattleSeed=$BattleSeed;Region=$Region;Rival=$Rival;
          RivalVariant=$RivalVariant;ReserveTeam=$ReserveTeam;RivalReserveTeam=$RivalReserveTeam;
          FastPractice=$FastPractice;Tactical=$Tactical;OpeningProbe=$OpeningProbe;FirstFocus=$FirstFocus}
    }
    if ($ReturnLeg) {
        @{Team=$Rival;Variants=@($RivalVariant);Seed=$Seed;BattleSeed=$BattleSeed;Region='Control';
          Rival=$Team;RivalVariant=$Variants[0];Tactical=$Tactical}
    }
}
$jobs=@($jobs | Where-Object { $_ })
if ($VerifyOnly) { return $jobs }
. (Join-Path $PSScriptRoot 'steam-launch.ps1')
$profiles = @(Get-ChildItem -Directory -LiteralPath (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games/Monster Sanctuary') |
    Where-Object Name -Match '^\d+$')
if ($profiles.Count -ne 1) { throw 'Expected one local game profile.' }
$before = Originals
$results=@()
if ($jobs.Count) {
    if ([version](Get-Item $installed).VersionInfo.FileVersion -lt [version]'0.64.78') {
        throw 'Install the single-process tester build (0.64.78 or later) before launching.'
    }
    Assert-RgmLaunchReady
    $ids=@(foreach ($job in $jobs) { 'story-'+[guid]::NewGuid().ToString('N') })
    $launch=$ids[0]
    $id=$launch.Substring(6)
    $dir="$captures/$launch"
    $source=$profiles[0].FullName
    $gear="$root/BepInEx/config/RandomizedGearMode"
    if ($Practice) {
        $prior="$captures/$Practice"
        if (!(Test-Path "$prior/complete.txt") -or (Test-Path "$prior/failed.txt")) { throw 'Incomplete practice source' }
        $source=$gear="$prior/sandbox"
        $Slot=1
    }
    for ($i=0;$i -lt $jobs.Count;$i++) {
        $job=$jobs[$i]
        $path="$captures/$($ids[$i])"
        $bundle="$path/original"
        $sandbox="$path/sandbox"
        if (!$baseline) {
            & "$PSScriptRoot/gear-save.ps1" -Action Export -Slot $Slot -SaveDirectory $source -GearDirectory $gear -Bundle $bundle | Out-Host
            $baseline=$bundle
        } else {
            New-Item -ItemType Directory -Path $bundle | Out-Null
            foreach ($file in 'story.dat','items.gear','checksums.txt') {
                [IO.File]::Copy("$baseline/$file","$bundle/$file")
            }
        }
        New-Item -ItemType Directory -Path $sandbox | Out-Null
        & "$PSScriptRoot/gear-save.ps1" -Action Import -Slot 1 -SaveDirectory $sandbox -GearDirectory $sandbox -Bundle $bundle | Out-Host
        $launch | Set-Content "$path/pending.batch" -Encoding ascii
        $settings=@($job.Team,[string]$job.Variants,$job.Seed,$job.Region,$job.BattleSeed)
        if ($job.Rival) { $settings+=@($job.Rival,$job.RivalVariant) }
        $settings | Set-Content "$path/benchmark.txt" -Encoding ascii
        if ($job.FastPractice) { '3' | Set-Content "$path/fast-practice.txt" }
        if ($job.ReserveTeam) { $job.ReserveTeam,$job.RivalReserveTeam | Set-Content "$path/keeper-rosters.txt" -Encoding ascii }
        if ($job.OpeningProbe) { $job.OpeningProbe | Set-Content "$path/tactics.txt" -Encoding ascii }
        elseif ($job.Tactical) { 'roles-v1' | Set-Content "$path/tactics.txt" -Encoding ascii }
        if ($job.FirstFocus) { $GridInput | Set-Content "$path/first-focus.txt" -Encoding ascii }
    }
    $ids | Set-Content "$dir/jobs.txt" -Encoding ascii
    Assert-RgmLaunchReady
    Write-Host "One game launch: $launch ($($ids.Count) battles)"
    try {
        $unityLog = "BepInEx/config/menu-review/story-$id/unity.log"
        Start-Process -FilePath (Join-Path $root 'Monster Sanctuary.exe') -WindowStyle Hidden -WorkingDirectory $root -ArgumentList @('-batchmode','-nographics','-noaudio','-rgmMenuReview','-storyReview',$id,'-logFile',$unityLog)
        $deadline=(Get-Date).AddMinutes(8)
        $active=''
        while (!(Test-Path "$dir/complete.txt")) {
            if (Test-Path "$dir/failed.txt") { throw (Get-Content -Raw "$dir/failed.txt") }
            if (Test-Path "$dir/active.txt") {
                $next=Get-Content "$dir/active.txt" -First 1
                if ($next -and $next -ne $active) {
                    $index=[array]::IndexOf($ids,$next)
                    if ($index -lt 0) { throw 'Unknown active fight' }
                    $active=$next
                    $deadline=(Get-Date).AddMinutes($(if ($jobs[$index].ReserveTeam) {14} else {9}))
                    Write-Host "Fight $($index+1)/$($ids.Count): $active"
                }
            }
            if ((Get-Date) -ge $deadline) { throw "Timeout: $launch $active. No automatic relaunch." }
            Start-Sleep -Seconds 1
        }
        Get-Process -Name 'Monster Sanctuary' -ErrorAction SilentlyContinue | Wait-Process -Timeout 30
        if (!(Test-Path "$dir/unity.log") -or !(Get-Item "$dir/unity.log").Length -or
            (Select-String -LiteralPath "$dir/unity.log" -Pattern '^[\w.]*Exception:' -Quiet)) {
            "Missing Unity log or runtime exception: $unityLog" | Set-Content "$dir/failed.txt"
            throw "Cannot certify battle. Inspect $unityLog"
        }
        $identity = Get-Content (Join-Path $dir build.txt)
        if ($identity[0] -ne 'Benchmark' -or !$identity[1].EndsWith($build)) { throw 'Wrong build or route' }
        & "$PSScriptRoot/verify-battle-process.ps1" -Root $captures -Runs $ids
        $results=@(for ($i=0;$i -lt $ids.Count;$i++) {
            $job=$jobs[$i]
            $run=$ids[$i]
            $path="$captures/$run"
            if ($i) {
                foreach ($file in 'build.txt','complete.txt') { Copy-Item "$dir/$file" $path }
            }
            $rows=@(Import-Csv "$path/result.csv")
            $r=$rows[0]
            if ($rows.Count -ne 1 -or $r.team -cne $job.Team -or $r.variant -cne [string]$job.Variants -or
                $r.region -cne $job.Region -or $r.seed -ne [string]$job.Seed -or $r.battleSeed -ne [string]$job.BattleSeed -or
                [string]$r.rival -cne [string]$job.Rival -or ($job.Rival -and $r.rivalVariant -cne $job.RivalVariant) -or
                $r.outcome -cnotin 'win','loss') { throw "Wrong queued result: $run" }
            if ($job.ReserveTeam) {
                if (((Get-Content "$path/keeper-rosters.txt") -join ',') -cne "$($job.ReserveTeam),$($job.RivalReserveTeam)") { throw 'Wrong reserves' }
                & "$PSScriptRoot/verify-keeper.ps1" -Directory $path | Out-Host
            } elseif ($job.FirstFocus) {
                & "$PSScriptRoot/compare-first-focus.ps1" -Probe $run | Out-Host
            } elseif ($job.Rival) { & "$PSScriptRoot/compare-battles.ps1" -Runs $run -Rotation | Out-Null }
            if ($job.FastPractice -and !(Select-String -LiteralPath "$path/steps.log" -Pattern '^combatSpeed 3$' -Quiet)) {
                throw 'Missing fast practice evidence.'
            }
            $r | Add-Member NoteProperty capture $run -PassThru
        })
    } finally {
        if ((Originals) -cne $before) { throw 'Live save files changed during practice.' }
    }
}
if (!$Queue -and !$ReturnLeg) {
    $results=@(foreach ($variant in $Variants) {
        if ($reuse.ContainsKey($variant)) { $reuse[$variant] } else { $results | Where-Object variant -eq $variant }
    })
    if (@($results.opponents | Select-Object -Unique).Count -ne 1 -or
        @($results.room | Select-Object -Unique).Count -ne 1) { throw 'Opponent or room mismatch' }
}
$expected=if ($Queue) {$Queue.Count} elseif ($ReturnLeg) {2} else {$Variants.Count}
if ($results.Count -ne $expected) { throw 'Incomplete battle queue' }
foreach ($run in $results.capture) {
    if (Test-Path "$captures/$run/pending.batch") { 'verified' | Set-Content "$captures/$run/validated.batch" }
}
if (!$StageOnly) { & "$PSScriptRoot/publish-battle-batch.ps1" -Runs $results.capture -Expected $expected }
if ($ReturnLeg) { return $results[0] | Add-Member NoteProperty returnCapture $results[1].capture -PassThru }
$results
