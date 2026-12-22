param([switch]$ReviewOnly, [ValidateSet('All','Gear','Setup','Story')] [string]$Scenario = 'All',
      [string]$Video, [switch]$ScreenshotsOnly, [ValidateRange(1,100)][int]$Slot = 6,
      [switch]$StageOnly, [switch]$AllowLegacy, [switch]$Stronghold, [switch]$SmithOnly, [switch]$MerchantOnly,
      [switch]$CombatOnly, [switch]$SupportOnly, [switch]$MarketBatch,
      [ValidatePattern('^(story-[a-f0-9]{32}|\d{8}-\d{6})$')][string]$RunName, [switch]$RequireCurrentBuild)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'menu-evidence.ps1')
if ($RunName -and !$ReviewOnly) { throw 'Use -RunName with -ReviewOnly.' }
$routes = @($Stronghold,$SmithOnly,$MerchantOnly,$CombatOnly,$SupportOnly,$MarketBatch | Where-Object { $_ })
if ($routes.Count -and ($Scenario -ne 'Story' -or $ReviewOnly)) { throw 'Use practice routes with -Scenario Story.' }
if ($routes.Count -gt 1) { throw 'Choose one practice route.' }
$requested = if ($SupportOnly) { 'SupportOnly' } elseif ($CombatOnly) { 'CombatOnly' }
    elseif ($MarketBatch) { 'MarketBatch' } elseif ($Stronghold) { 'Stronghold' }
    elseif ($SmithOnly) { 'SmithOnly' } elseif ($MerchantOnly) { 'MerchantOnly' } else { $Scenario }
if ($SupportOnly) { $CombatOnly = $true }
$root = Split-Path -Parent $PSScriptRoot
$captures = Join-Path $root 'BepInEx\config\menu-review'
function LatestRun {
    if (Test-Path -LiteralPath $captures) {
        Get-ChildItem -LiteralPath $captures -Directory |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'timeline.csv') } |
            Sort-Object CreationTimeUtc -Descending | Select-Object -First 1
    }
}

if ($StageOnly -and ($ReviewOnly -or $Scenario -ne 'Story')) { throw 'Use -StageOnly with -Scenario Story.' }
function LiveHashes {
    $files = @(Get-ChildItem -LiteralPath $account -Filter 'Savegame*.dat*' -File -Recurse)
    $files += @(Get-ChildItem -LiteralPath $gear -Filter 'slot-*.gear*' -File)
    ($files | Sort-Object FullName | Get-FileHash | ForEach-Object { $_.Path + ':' + $_.Hash }) -join ';'
}
$run = if ($RunName) { Get-Item -LiteralPath (Join-Path $captures $RunName) } else { LatestRun }
$binary = Join-Path $root 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
if (!$ReviewOnly) {
    if (!$StageOnly) {
        . (Join-Path $PSScriptRoot 'steam-launch.ps1')
        Assert-RgmLaunchReady
    }
    if (Get-Process -Name 'Monster Sanctuary' -ErrorAction SilentlyContinue) {
        throw 'Close Monster Sanctuary before testing.'
    }
    $previous = $run.Name
    if (!$StageOnly -and !$ScreenshotsOnly) { Write-Host 'Start ShadowPlay on launch. Leave the game focused without pressing buttons.' }
    $launch = @('-rgmMenuReview','-logFile','rgm-menu.log')
    if ($Scenario -eq 'Gear') { $launch += '-gearOnly' }
    if ($Scenario -eq 'Setup') { $launch += '-setupOnly' }
    if ($Scenario -eq 'Story') {
        $id = [guid]::NewGuid().ToString('N')
        $target = Join-Path $captures "story-$id"
        $sandbox = Join-Path $target 'sandbox'
        $bundle = Join-Path $target 'original'
        $gear = Join-Path $root 'BepInEx\config\RandomizedGearMode'
        $accounts = @(Get-ChildItem -Directory -LiteralPath (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Monster Sanctuary') |
            Where-Object Name -Match '^\d+$')
        if ($accounts.Count -ne 1) { throw 'Expected one local game profile.' }
        $account = $accounts[0].FullName
        $before = LiveHashes
        $transfer = Join-Path $PSScriptRoot 'gear-save.ps1'
        & $transfer -Action Export -Slot $Slot -Bundle $bundle -SaveDirectory $account -AllowLegacy:$AllowLegacy
        New-Item -ItemType Directory -Path $sandbox | Out-Null
        & $transfer -Action Import -Slot 1 -Bundle $bundle -SaveDirectory $sandbox -GearDirectory $sandbox -AllowLegacy:$AllowLegacy
        & $transfer -Action Verify -Slot 1 -SaveDirectory $sandbox -GearDirectory $sandbox -AllowLegacy:$AllowLegacy
        if ((LiveHashes) -cne $before) { throw 'Live files changed during staging.' }
        Write-Host "Practice directory: $target"
        if ($MarketBatch) { New-Item -ItemType File -Path (Join-Path $target 'market-batch') | Out-Null }
        if ($Stronghold) { New-Item -ItemType File -Path (Join-Path $target 'visit-smith') | Out-Null }
        if ($SmithOnly) { New-Item -ItemType File -Path (Join-Path $target 'smith-only') | Out-Null }
        if ($MerchantOnly) { New-Item -ItemType File -Path (Join-Path $target 'merchant-only') | Out-Null }
        if ($CombatOnly) { New-Item -ItemType File -Path (Join-Path $target 'combat-only') | Out-Null }
        if ($SupportOnly) { New-Item -ItemType File -Path (Join-Path $target 'support-only') | Out-Null }
        if ($StageOnly) { return }
        $launch += @('-storyReview',$id)
    }
    & (Join-Path $PSScriptRoot 'build.ps1')
    $build = Get-MenuBuild $binary
    $started = Get-Date
    Start-Process -FilePath (Join-Path $root 'Monster Sanctuary.exe') -WorkingDirectory $root -ArgumentList $launch
    # Steam may relaunch Unity with a new PID. Follow only the new run.
    $deadline = (Get-Date).AddMinutes($(if ($Stronghold -or $CombatOnly -or $MarketBatch) { 6 } else { 4 }))
    $absent = 0
    try { do {
        Start-Sleep -Milliseconds 500
        $run = if ($Scenario -eq 'Story') { Get-Item -LiteralPath $target } else { LatestRun }
        if ($run -and $run.Name -ne $previous -and
            (Test-Path -LiteralPath (Join-Path $run.FullName 'failed.txt'),(Join-Path $run.FullName 'complete.txt') | Where-Object { $_ })) {
            break
        }
        if ($run -and $run.Name -ne $previous -and (Test-Path (Join-Path $run.FullName 'timeline.csv'))) {
            if (Get-Process -Name 'Monster Sanctuary' -ErrorAction SilentlyContinue) { $absent = 0 }
            elseif (++$absent -ge 6) {
                'Game exited before completing the route. Check rgm-menu.log.' | Set-Content (Join-Path $run.FullName 'failed.txt')
                break
            }
        }
        if ((Get-Date) -ge $deadline) { throw "No new result. Last launch state: $(Get-RgmLaunchState). Check Steam and rgm-menu.log." }
    } while ($true) } finally {
        if ($Scenario -eq 'Story') {
            if ((LiveHashes) -cne $before) { throw 'Live save hashes changed during review.' }
            Write-Host 'Original story, backups and gear unchanged.'
        }
    }
}
if (!$run) { throw 'No captures found.' }
$failure = Join-Path $run.FullName 'failed.txt'
if (Test-Path -LiteralPath $failure) {
    if (Get-ChildItem -LiteralPath $run.FullName -Filter '??-*.png') {
        & (Join-Path $PSScriptRoot 'menu-report.ps1') -Run $run.FullName -Video $Video
    }
    throw (Get-Content -Raw -LiteralPath $failure)
}
$report = Join-Path $run.FullName 'complete.txt'
if (!(Test-Path -LiteralPath $report)) { throw 'Run incomplete.' }
$frames = @(Get-ChildItem -LiteralPath $run.FullName -Filter '??-*.png' | Sort-Object Name)
$legacy = $ReviewOnly -and !(Test-Path -LiteralPath (Join-Path $run.FullName 'build.txt'))
if ($legacy) {
    if ($RequireCurrentBuild) { throw 'Legacy capture has no DLL identity.' }
    Write-Warning 'Historical capture: build and route unverified.'
} elseif ($ReviewOnly) {
    $build = if ($RequireCurrentBuild) { Get-MenuBuild $binary } else { '' }
    $route = Test-MenuEvidence $run.FullName $build
    if (!$RequireCurrentBuild) { Write-Host "Replaying $route without checking against the current Release DLL." }
    $SupportOnly = $route -eq 'SupportOnly'
    $CombatOnly = $SupportOnly -or $route -eq 'CombatOnly'
    $MarketBatch = $route -eq 'MarketBatch'
    $Stronghold = $route -eq 'Stronghold'
    $SmithOnly = $route -eq 'SmithOnly'
    $MerchantOnly = $route -eq 'MerchantOnly'
    $Scenario = if ($route -in 'Setup','Gear','All') { $route } else { 'Story' }
} else {
    $null = Test-MenuEvidence $run.FullName $build $requested
}
$expected = if ($legacy) { [int]((Get-Content $report) -split ' ')[-1] } else { @{Setup=9; Gear=15; All=24; Story=29}[$Scenario] }
if ($Stronghold) {
    $expected += 11
    if (Test-Path -LiteralPath (Join-Path $run.FullName 'expect-return')) {
        $expected += 2
        foreach ($name in 'smith-returned','smith-returned-effects') {
            if (!($frames.BaseName -match "^[0-9]+-$name$")) { throw "Missing $name screenshot." }
        }
    }
}
if ($SmithOnly) { $expected = 10 }
if ($MerchantOnly -or $MarketBatch) {
    $expected = 30
    if ($MarketBatch) {
        $expected += 34
        foreach ($name in 'search-sort','search-filter','search-name','search-count','search-results','search-active',
            'search-clear','search-restored','loot-sort','loot-default','loot-enabled','loot-page','loot-stat','loot-marked',
            'loot-set-open','loot-set-pick','loot-set-marked','loot-apply','loot-reopen','loot-restored','loot-cancel',
            'refilled-stock','smith-options','smith-upgraded',
            'smith-preview','smith-spend','smith-receipt','smith-long-result') {
            if (!($frames.BaseName -match "^[0-9]+-$name$")) { throw "Missing $name screenshot." }
        }
    }
    foreach ($name in 'pin-guide','pin-equipped','pin-weapon','pin-action','pin-unaffordable','pin-browse','pin-comparison','pin-return') {
        if (!($frames.BaseName -match "^[0-9]+-$name$")) { throw "Missing $name screenshot." }
    }
}
if ($CombatOnly) {
    & (Join-Path $PSScriptRoot 'test-combat-log.ps1') -Log (Join-Path $run.FullName 'combat.csv') -Support:$SupportOnly -BattleSalvage:$SupportOnly
    $expected = 9
    if ($SupportOnly) {
        $expected += 6
        foreach ($name in 'heal-action','heal-target','heal-shield','salvage-drops','salvage-quote','salvage-set') {
            if (!($frames.BaseName -match "^[0-9]+-$name$")) { throw "Missing $name screenshot." }
        }
    }
    foreach ($name in 'encounter','battle-start','action','target','victory','exploration') {
        if (!($frames.BaseName -match "^[0-9]+-$name$")) { throw "Missing $name screenshot." }
    }
}
if ($frames.Count -ne $expected) { throw "Expected $expected views, found $($frames.Count)." }
Add-Type -AssemblyName System.Drawing
$sheet = [Drawing.Bitmap]::new(1920, [int](420 * [Math]::Ceiling($frames.Count / 3.0)))
$canvas = [Drawing.Graphics]::FromImage($sheet)
try {
    $canvas.Clear([Drawing.Color]::Black)
    for ($i = 0; $i -lt $frames.Count; $i++) {
        $frame = [Drawing.Image]::FromFile($frames[$i].FullName)
        try {
            $scale = [Math]::Min(640.0 / $frame.Width, 400.0 / $frame.Height)
            $x = ($i % 3) * 640
            $y = [int][Math]::Floor($i / 3) * 420
            $canvas.DrawString($frames[$i].BaseName, [Drawing.SystemFonts]::DefaultFont, [Drawing.Brushes]::White, $x, $y)
            $canvas.DrawImage($frame, $x, ($y + 20), [int]($scale * $frame.Width), [int]($scale * $frame.Height))
        } finally { $frame.Dispose() }
    }
    $path = Join-Path $run.FullName 'overview.png'
    $sheet.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    Get-Content -LiteralPath $report
    Write-Output $path
} finally {
    $canvas.Dispose()
    $sheet.Dispose()
}

if (!$ScreenshotsOnly -and !$ReviewOnly -and !$Video) {
    $folder = Join-Path $env:USERPROFILE 'Videos\Monster Sanctuary'
    $clips = @(Get-ChildItem -LiteralPath $folder -Filter '*.mp4' -ErrorAction SilentlyContinue |
        Where-Object { $_.CreationTime -ge $started -and $_.Length -gt 0 })
    if ($clips.Count -eq 1) { $Video = $clips[0].FullName }
}
& (Join-Path $PSScriptRoot 'menu-report.ps1') -Run $run.FullName -Video $Video
foreach ($frame in $frames | Where-Object BaseName -Match '^\d+-smith-(upgraded|long-result|returned-effects)$') {
    & (Join-Path $PSScriptRoot 'test-smith-popup.ps1') -Image $frame.FullName
}
