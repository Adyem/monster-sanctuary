# One Release build, one test process at a time. Never deploy or launch Unity.
param([switch]$IncludeTrialProfiles)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'src/MonsterSanctuaryMod/bin/Release/net472/MonsterSanctuaryMod.dll'
& "$PSScriptRoot/build.ps1" -BuildOnly -NoRestore
$hash = (Get-FileHash -LiteralPath $dll).Hash
$version = (Get-Item -LiteralPath $dll).VersionInfo.FileVersion
$tests = @('steam-launch','vendor','battle-salvage','bag-snapshot','powers','journal',
    'gear-prices','gear-sets','gear-save','menu-evidence','tank-metrics','matchups','keeper-branches','balance-regression','battle-support')
if ($IncludeTrialProfiles) { $tests += 'trial-profiles' }
$shell = (Get-Process -Id $PID).Path
foreach ($test in $tests) {
    Write-Host "Testing $test"
    # Reflection suites load the plugin by identity. Avoid sharing loaded assemblies.
    & $shell -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "test-$test.ps1")
    if ($LASTEXITCODE -ne 0) { throw "Offline suite failed: $test" }
    if ((Get-FileHash -LiteralPath $dll).Hash -cne $hash) { throw "Build changed during $test. Rerun the batch." }
}
Write-Output "Offline PASS: $($tests.Count) suites, Release $version, SHA256 $hash"
