param([switch]$BuildOnly, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\MonsterSanctuaryMod\MonsterSanctuaryMod.csproj'
$output = Join-Path $root 'src\MonsterSanctuaryMod\bin\Release\net472'
$plugins = Join-Path $root 'BepInEx\plugins'

$buildArgs = @('build', $project, '--configuration', 'Release')
if ($NoRestore) { $buildArgs += '--no-restore' }
dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw "Release build failed. The installed plugin was left unchanged." }
if ($BuildOnly) { return }
. (Join-Path $PSScriptRoot 'steam-launch.ps1')
Assert-RgmLaunchReady
New-Item -ItemType Directory -Path $plugins -Force | Out-Null
$source = Join-Path $output 'MonsterSanctuaryMod.dll'
$destination = Join-Path $plugins 'MonsterSanctuaryMod.dll'
$expected = (Get-FileHash -LiteralPath $source).Hash
Copy-Item -LiteralPath $source -Destination $destination -Force
if ((Get-FileHash -LiteralPath $destination).Hash -cne $expected) {
    throw 'Installed plugin differs from the Release build. Do not start a test.'
}

Write-Host "Installed MonsterSanctuaryMod.dll into $plugins"
