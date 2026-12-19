# No game, profile, or previous captures needed. Run after a Release build.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'menu-evidence.ps1')
$dll = Join-Path $PSScriptRoot '..\src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$build = Get-MenuBuild $dll
if ($build.Split(' ')[1] -cne (Get-FileHash -LiteralPath $dll).Hash) { throw 'Incorrect DLL hash.' }
$dir = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))))
function Reject([string]$message, [string]$expectedBuild = $build, [string]$route = 'Setup') {
    try { $null = Test-MenuEvidence $dir.FullName $expectedBuild $route }
    catch {
        if ($_.Exception.Message -like "$message*") { return }
        throw
    }
    throw "Accepted invalid capture: $message"
}
try {
    $timeline = Join-Path $dir.FullName 'timeline.csv'
    $identity = Join-Path $dir.FullName 'build.txt'
    $summary = Join-Path $dir.FullName 'complete.txt'
    $rows = 'frame,seconds,utc','00-start,16.001,','01-relic,17.001,'
    [IO.File]::WriteAllLines($timeline, $rows)
    [IO.File]::WriteAllText($summary, 'v0.34.0 1920x1200 2')
    [IO.File]::WriteAllText($identity, "Setup`n$build")
    foreach ($name in '00-start.png','01-relic.png') {
        New-Item -ItemType File -Path (Join-Path $dir.FullName $name) | Out-Null
    }
    if ((Test-MenuEvidence $dir.FullName $build 'Setup') -cne 'Setup') { throw 'Lost route.' }
    Reject 'Expected MarketBatch' $build 'MarketBatch'
    Reject 'Review was captured' ("00000000-0000-0000-0000-000000000000 " + $build.Split(' ')[1])
    Reject 'Review was captured' ($build.Split(' ')[0] + ' ' + ('0' * 64))
    [IO.File]::WriteAllLines($timeline, ($rows -replace '17.001','15.001'))
    Reject 'Timeline mismatch'
    [IO.File]::WriteAllLines($timeline, ($rows -replace '01-relic','01-start'))
    Reject 'Timeline mismatch'
    [IO.File]::WriteAllText($summary, 'v0.34.0 1920x1200 3')
    Reject 'Capture counts disagree'
    [IO.File]::WriteAllText($identity, "Unexpected`n$build")
    Reject 'Malformed review identity'
    Write-Output 'Menu evidence passed: DLL identity, route, timeline, frame names and counts.'
} finally {
    $dir.Delete($true)
}
