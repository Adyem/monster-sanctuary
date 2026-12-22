$ErrorActionPreference = 'Stop'
$tool = Join-Path $PSScriptRoot 'gear-save.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('rgm-transfer-' + [Guid]::NewGuid().ToString('N'))
$folder = Join-Path $root 'bundle'
$backups = Join-Path $root 'Backup'
$exports = Join-Path $root 'Exports'
$wrong = $right = $null
$params = @{ SaveDirectory = $root; GearDirectory = $root; Bundle = $folder }
$files = @('Savegame1.dat','Savegame2.dat','slot-0.gear','slot-0.gear.bak','slot-1.gear',
    'bundle\story.dat','bundle\items.gear','bundle\checksums.txt',
    'Backup\Savegame1.dat','Backup\Savegame1.dat.bak','Savegame3.dat','slot-2.gear')
function Expect-Rejection([scriptblock]$test, [string]$reason) {
    try { & $test }
    catch {
        if ($_.Exception.Message -like "*$reason*") { return }
        throw
    }
    throw "Expected rejection: $reason"
}
[IO.Directory]::CreateDirectory($root) | Out-Null
try {
    $header = 'RGM10|1|1600000000|15|2|1|3,16|12345|101,20,1,87|7642|1234:0,2345:0|E981,P16,P3,P58,P59,P60,P61,S2,S4'
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($header))).Replace('-','') }
    finally { $sha.Dispose() }
    $marker = 'Adyem.RandomizedGearMode'
    $story = Join-Path $root 'Savegame1.dat'
    $gear = Join-Path $root 'slot-0.gear'
    [IO.File]::WriteAllText($story, $marker)
    [IO.File]::WriteAllText($gear, 'RGM3|1|1600000000')
    Expect-Rejection { & $tool @params -Action Verify -Slot 1 } 'Legacy save'
    $legacy = $header.Replace('RGM10|','RGM9|').Split('|')[0..10] -join '|'
    $current = $header.Replace('RGM10|','RGM11|') + '|9|4294967295'
    $keeper = $current.Replace('RGM11|','RGM12|') + '|15'
    $stash = $keeper.Replace('RGM12|','RGM13|')
    $build = $stash.Replace('RGM13|','RGM14|') + '|SGVhbA==:1600000000,0,0,0,0,0'
    $augmented = $build.Replace('RGM14|','RGM15|') + '|-5:1,15:3'
    foreach ($fixture in $legacy, $header, $current, $keeper, $stash, $build, $augmented) {
        $digest = [Security.Cryptography.SHA256]::Create()
        try { $fingerprint = [BitConverter]::ToString($digest.ComputeHash([Text.Encoding]::UTF8.GetBytes($fixture))).Replace('-','') }
        finally { $digest.Dispose() }
        [IO.File]::WriteAllText($story, "$marker.Snapshot.$fingerprint")
        [IO.File]::WriteAllText($gear, $fixture)
        & $tool @params -Action Verify -Slot 1
    }
    [IO.File]::WriteAllText($gear, 'RGM3|1|1600000000')
    [IO.File]::WriteAllText($story, "$marker.Snapshot.$hash")
    Expect-Rejection { & $tool @params -Action Export -Slot 1 } 'No matching gear'
    [IO.File]::WriteAllText("$gear.bak", "$header`r`n")
    & $tool @params -Action Export -Slot 1
    Expect-Rejection { & $tool @params -Action Export -Slot 1 } 'new bundle'
    $export = Join-Path $folder 'story.dat'
    [IO.File]::AppendAllText($export,'changed')
    Expect-Rejection { & $tool @params -Action Import -Slot 2 } 'checksum mismatch'
    if (Test-Path -LiteralPath (Join-Path $root 'slot-1.gear')) { throw 'Partial import' }
    [IO.File]::Copy($story, $export, $true)
    & $tool @params -Action Import -Slot 2
    & $tool @params -Action Verify -Slot 2
    if ([IO.File]::ReadAllText((Join-Path $root 'slot-1.gear')).TrimEnd() -cne $header) {
        throw 'Journal or merchant data changed during transfer'
    }
    Expect-Rejection { & $tool @params -Action Import -Slot 2 } 'not empty'
    if ([IO.File]::ReadAllText((Join-Path $root 'Savegame2.dat')) -cne "$marker.Snapshot.$hash") {
        throw 'Story data changed'
    }
    [void][IO.Directory]::CreateDirectory($backups)
    $previous = Join-Path $backups 'Savegame1.dat.bak'
    $backup = Join-Path $backups 'Savegame1.dat'
    [IO.File]::WriteAllText($backup, "$marker.Snapshot.$hash")
    [IO.File]::WriteAllText($previous, $marker)
    Expect-Rejection { & $tool @params -Action Verify -Slot 1 -StorySource PreviousBackup -AllowLegacy } 'exact gear fingerprint'
    Expect-Rejection { & $tool @params -Action Import -Slot 3 -StorySource Backup } 'cannot target'
    [IO.File]::WriteAllText($previous, "$marker.Snapshot.$hash $marker.Snapshot.bad")
    Expect-Rejection { & $tool @params -Action Verify -Slot 1 -StorySource PreviousBackup } 'Ambiguous'
    $old = "older story $marker.Snapshot.$hash"
    [IO.File]::WriteAllText($previous, $old)
    $hint = $hash.Substring(0,12)
    $wrong = Join-Path $exports "Slot-1-old-$hint"
    $right = Join-Path $exports "Slot-9-copy-$hint"
    foreach ($dir in $wrong, $right) {
        [void][IO.Directory]::CreateDirectory($dir)
        [IO.File]::WriteAllText((Join-Path $dir 'items.gear'), $legacy)
    }
    [IO.File]::WriteAllText("$gear.bak", $legacy)
    Expect-Rejection { & $tool @params -Action Verify -Slot 1 -StorySource Backup } 'No matching gear'
    [IO.File]::WriteAllText((Join-Path $right 'items.gear'), "$header`r`n")
    foreach ($which in 'Primary','Backup','PreviousBackup') {
        $result = & $tool @params -Action Verify -Slot 1 -StorySource $which
        if (!$result.Contains("Slot-9-copy-$hint")) { throw "Did not locate exact export for $which" }
    }
    # Imports must never silently repair a damaged bundle from local exports.
    [IO.File]::WriteAllText((Join-Path $folder 'items.gear'), $legacy)
    Expect-Rejection { & $tool @params -Action Import -Slot 3 } 'No matching gear'
    $params.Bundle = Join-Path $root 'recovery'
    $files += 'recovery\story.dat','recovery\items.gear','recovery\checksums.txt'
    & $tool @params -Action Export -Slot 1 -StorySource PreviousBackup
    & $tool @params -Action Import -Slot 3
    if ([IO.File]::ReadAllText((Join-Path $root 'Savegame3.dat')) -cne $old -or
        [IO.File]::ReadAllText((Join-Path $root 'slot-2.gear')) -cne $header -or
        [IO.File]::ReadAllText($story) -cne "$marker.Snapshot.$hash" -or
        [IO.File]::ReadAllText("$gear.bak") -cne $legacy) { throw 'Wrong recovery pair or changed original' }
    Write-Output 'Gear transfer checks passed, including both story backups, cross-slot gear recovery and import isolation.'
} finally {
    foreach ($file in $files) {
        $path = Join-Path $root $file
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    foreach ($dir in $wrong, $right) {
        if ($dir -and [IO.Directory]::Exists($dir)) {
            [IO.File]::Delete((Join-Path $dir 'items.gear'))
            [IO.Directory]::Delete($dir)
        }
    }
    foreach ($dir in $exports, $backups, $folder, (Join-Path $root 'recovery')) {
        if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir) }
    }
    [IO.Directory]::Delete($root)
}
