# Local release only. Never enumerate or archive the installation directory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\MonsterSanctuaryMod'
dotnet build (Join-Path $project 'MonsterSanctuaryMod.csproj') --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
& (Join-Path $PSScriptRoot 'test-gear-prices.ps1')
& (Join-Path $PSScriptRoot 'test-vendor.ps1')
& (Join-Path $PSScriptRoot 'test-battle-salvage.ps1')
& (Join-Path $PSScriptRoot 'test-bag-snapshot.ps1')
& (Join-Path $PSScriptRoot 'test-powers.ps1')
& (Join-Path $PSScriptRoot 'test-journal.ps1')
& (Join-Path $PSScriptRoot 'test-gear-sets.ps1')
& (Join-Path $PSScriptRoot 'test-menu-evidence.ps1')

Add-Type -AssemblyName System.IO.Compression
[void][Reflection.Assembly]::LoadFrom((Join-Path $root 'BepInEx\core\Mono.Cecil.dll'))
$binary = [IO.File]::ReadAllBytes((Join-Path $project 'bin\Release\net472\MonsterSanctuaryMod.dll'))
$stream = [IO.MemoryStream]::new($binary, $false)
try {
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($stream)
    try {
        $version = $module.Assembly.Name.Version.ToString(3)
        $id = $module.Mvid.ToString('D')
        $attr = $module.GetType('MonsterSanctuaryMod.Plugin').CustomAttributes |
            Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' }
        if ($attr.ConstructorArguments[0].Value -ne 'com.adyem.monstersanctuary.randomizedgear' -or
            $attr.ConstructorArguments[2].Value -ne $version) { throw 'Unexpected plugin identity.' }
    } finally { $module.Dispose() }
} finally { $stream.Dispose() }

function Digest([byte[]]$bytes) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-', '') }
    finally { $hash.Dispose() }
}
$digest = Digest $binary
$report = [IO.File]::ReadAllLines((Join-Path $root 'BepInEx\config\gear-self-test.log'))
if ($report.Length -ne 2 -or !$report[0].EndsWith(" v$version PASS") -or $report[1] -cne "$id $digest") {
    throw 'No passing runtime check for this exact DLL. Install it and run -rgmSelfTest first.'
}
& (Join-Path $PSScriptRoot 'test-gear-save.ps1')

$files = [ordered]@{
    'BepInEx/plugins/MonsterSanctuaryMod.dll' = $binary
    'README.md' = [IO.File]::ReadAllBytes((Join-Path $root 'README.md'))
    'scripts/gear-save.ps1' = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'gear-save.ps1'))
}
$checks = foreach ($name in $files.Keys) { "$(Digest $files[$name])  $name" }
$files['SHA256SUMS.txt'] = [Text.Encoding]::ASCII.GetBytes(($checks -join [Environment]::NewLine))
$output = [IO.MemoryStream]::new()
try {
    $zip = [IO.Compression.ZipArchive]::new($output, 'Create', $true)
    try {
        foreach ($name in $files.Keys) {
            $entry = $zip.CreateEntry($name)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $writer = $entry.Open()
            try { $writer.Write($files[$name], 0, $files[$name].Length) }
            finally { $writer.Dispose() }
        }
    } finally { $zip.Dispose() }
    $output.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($output, 'Read', $true)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP entry count.' }
        foreach ($name in $files.Keys) {
            $reader = $zip.GetEntry($name).Open()
            $copy = [IO.MemoryStream]::new()
            try {
                $reader.CopyTo($copy)
                if ((Digest $copy.ToArray()) -cne (Digest $files[$name])) { throw "ZIP mismatch: $name" }
            } finally { $copy.Dispose(); $reader.Dispose() }
        }
    } finally { $zip.Dispose() }
    $bytes = $output.ToArray()
} finally { $output.Dispose() }
$zipHash = Digest $bytes
$dist = Join-Path $root 'dist'
[void][IO.Directory]::CreateDirectory($dist)
$path = Join-Path $dist "RandomizedGear-$version-$($zipHash.Substring(0,12)).zip"
if ([IO.File]::Exists($path)) {
    if ((Get-FileHash -LiteralPath $path).Hash -ne $zipHash) { throw 'Existing ZIP differs.' }
} else {
    $file = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
    try { $file.Write($bytes, 0, $bytes.Length) }
    finally { $file.Dispose() }
}
# Exercise the documented installation from the on-disk ZIP, not the build tree.
# Only the allowlisted archive produced and checked above reaches extraction.
$stage = Join-Path ([IO.Path]::GetTempPath()) ("rgm-install-" + [Guid]::NewGuid().ToString('N'))
$unpacked = Join-Path $stage 'player package'
$mock = Join-Path $stage 'Monster Sanctuary'
$plugins = Join-Path $mock 'BepInEx\plugins'
$relative = 'BepInEx\plugins\MonsterSanctuaryMod.dll'
$installed = Join-Path $mock $relative
$sentinel = Join-Path $plugins 'unrelated.txt'
try {
    [void][IO.Directory]::CreateDirectory($plugins)
    [IO.File]::WriteAllText($sentinel, 'preserve')
    Expand-Archive -LiteralPath $path -DestinationPath $unpacked
    foreach ($name in $files.Keys) {
        $extracted = Join-Path $unpacked $name
        if ((Get-FileHash -LiteralPath $extracted).Hash -cne (Digest $files[$name])) {
            throw "Unexpected extracted file: $name"
        }
    }
    foreach ($mode in 'Install','Upgrade') {
        if ($mode -eq 'Upgrade') { [IO.File]::WriteAllText($installed, 'old build') }
        Copy-Item -LiteralPath (Join-Path $unpacked $relative) -Destination $plugins -Force
        if ((Get-FileHash -LiteralPath $installed).Hash -cne $digest -or
            @(Get-ChildItem -LiteralPath $mock -Recurse -File).Count -ne 2 -or
            [IO.File]::ReadAllText($sentinel) -cne 'preserve') { throw "$mode layout mismatch" }
    }
    Write-Output 'Clean extraction, install and replacement checks passed.'
} finally {
    foreach ($name in $files.Keys) { [IO.File]::Delete((Join-Path $unpacked $name)) }
    [IO.File]::Delete($installed)
    [IO.File]::Delete($sentinel)
    foreach ($folder in 'player package\BepInEx\plugins','player package\BepInEx','player package\scripts',
        'player package','Monster Sanctuary\BepInEx\plugins','Monster Sanctuary\BepInEx','Monster Sanctuary') {
        $dir = Join-Path $stage $folder
        if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir) }
    }
    if ([IO.Directory]::Exists($stage)) { [IO.Directory]::Delete($stage) }
}
Write-Output "$path  SHA256: $zipHash"
