<#
Offline transfer of one randomized story save. Use only your own trusted
files. Never deserialize game saves in this helper or overwrite a slot.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Export','Import','Verify')][string]$Action,
    [Parameter(Mandatory)][ValidateRange(1,100)][int]$Slot,
    [string]$Bundle,
    [string]$SaveDirectory,
    [string]$GearDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'BepInEx\config\RandomizedGearMode'),
    [switch]$AllowLegacy,
    [ValidateSet('Primary','Backup','PreviousBackup')][string]$StorySource = 'Primary'
)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'Monster Sanctuary' -ErrorAction SilentlyContinue) { throw 'Close Monster Sanctuary first.' }
if (!$SaveDirectory) {
    $root = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Monster Sanctuary'
    $accounts = @(Get-ChildItem -LiteralPath $root -Directory | Where-Object Name -Match '^\d+$')
    if ($accounts.Count -ne 1) { throw 'Choose the account folder explicitly with -SaveDirectory.' }
    $SaveDirectory = $accounts[0].FullName
}
if (!(Test-Path -LiteralPath $SaveDirectory -PathType Container)) { throw 'Missing save directory.' }
if ($Action -ne 'Verify') {
    if (!$Bundle) { throw 'Specify a transfer folder with -Bundle.' }
    $Bundle = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Bundle)
    $bundleSave = Join-Path $Bundle 'story.dat'
    $bundleGear = Join-Path $Bundle 'items.gear'
    $manifest = Join-Path $Bundle 'checksums.txt'
}
$SaveDirectory = (Resolve-Path -LiteralPath $SaveDirectory).ProviderPath
$GearDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($GearDirectory)
$story = Join-Path $SaveDirectory "Savegame$Slot.dat"
$backup = Join-Path $SaveDirectory "Backup\Savegame$Slot.dat"
$gear = Join-Path $GearDirectory "slot-$($Slot-1).gear"
$suffixes = '', '.bak', '.bak2', '.bak3'

function Get-Digest([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Write-New([string]$path, [byte[]]$bytes) {
    $stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
    try { $stream.Write($bytes, 0, $bytes.Length) }
    finally { $stream.Dispose() }
}

if ($Action -eq 'Import') {
    if ($StorySource -ne 'Primary') { throw 'Import cannot target a story backup.' }
    foreach ($path in $story, $backup, "$backup.bak", $gear, "$gear.bak", "$gear.bak2", "$gear.bak3", "$gear.tmp") {
        if (Test-Path -LiteralPath $path) { throw 'Destination is not empty. Choose a different slot.' }
    }
    $source = $bundleSave
    $sourceGear = $bundleGear
} else {
    $source = switch ($StorySource) {
        'Primary' { $story }
        'Backup' { $backup }
        'PreviousBackup' { "$backup.bak" }
    }
    $sourceGear = $gear
}
$bytes = [IO.File]::ReadAllBytes($source)
$text = [Text.Encoding]::UTF8.GetString($bytes)
if (!$text.Contains('Adyem.RandomizedGearMode')) { throw 'Randomized Gear marker missing.' }
$prefix = [regex]::Escape('Adyem.RandomizedGearMode.Snapshot.')
$markers = [regex]::Matches($text, $prefix + '([0-9A-F]{64})')
if ($markers.Count -gt 1 -or $markers.Count -ne [regex]::Matches($text, $prefix).Count) {
    throw 'Ambiguous or invalid gear fingerprint.'
}
if (!$markers.Count) {
    if ($StorySource -ne 'Primary') { throw 'Story backup requires an exact gear fingerprint.' }
    if (!$AllowLegacy) { throw 'Legacy save: verify the pair manually before using -AllowLegacy.' }
    Write-Warning 'Legacy save: gear ownership cannot be verified.'
}
if (!$markers.Count -or $Action -eq 'Import') { $suffixes = @('') }
# Try local versions first. Only inspect the export directory if they fail.
function Find-Gear([string[]]$paths) {
    foreach ($candidate in $paths) {
        if (![IO.File]::Exists($candidate)) { continue }
        try { $lines = [IO.File]::ReadAllLines($candidate) }
        catch [IO.IOException], [UnauthorizedAccessException] {
            if ($Action -eq 'Import') { throw }
            Write-Warning "Unreadable gear candidate: $candidate"
            continue
        }
        if (!$lines.Length) { continue }
        $header = $lines[0]
        if ($header.StartsWith('RGM15|')) {
            $fields = $header.Split('|')
            if ($fields.Length -ne 17) { continue }
            $stock = @{}
            $valid = $true
            if ($fields[16]) {
                foreach ($token in $fields[16].Split(',')) {
                    if ($token -cnotmatch '^(-[345789]|[3-9]|10|1[3457]|2[0-4]):([1-9][0-9]{0,9})$' -or
                        [long]$Matches[2] -gt [int]::MaxValue -or $stock.ContainsKey($Matches[1])) { $valid = $false; break }
                    $stock[$Matches[1]] = $true
                }
            }
            if (!$valid) { continue }
            $header = 'RGM14|' + ($fields[1..15] -join '|')
        }
        if ($header.StartsWith('RGM14|')) {
            $fields = $header.Split('|')
            if ($fields.Length -ne 16 -or $fields[15].Length -gt 2400) { continue }
            if ($fields[15]) {
                $builds = $fields[15].Split(';')
                if ($builds.Length -gt 12) { continue }
                $bad = $false
                $names = @{}
                foreach ($entry in $builds) {
                    if ($entry -cnotmatch '^([A-Za-z0-9+/]+={0,2}):([0-9]{1,10}(,[0-9]{1,10}){5})$') { $bad = $true; break }
                    try { $name = [Text.UTF8Encoding]::new($false,$true).GetString([Convert]::FromBase64String($Matches[1])) }
                    catch { $bad = $true; break }
                    $ids = @($Matches[2].Split(',') | Where-Object { $_ -ne '0' })
                    if (!$name -or $name.Trim() -ne $name -or $name.Length -gt 24 -or $name -match '\p{Cc}' -or
                        $names.ContainsKey($name) -or !$ids.Count -or ($ids | Where-Object { [long]$_ -lt 1600000000 -or [long]$_ -ge 2147483647 }) -or
                        @($ids | Select-Object -Unique).Count -ne $ids.Count) { $bad = $true; break }
                    $names[$name] = $true
                }
                if ($bad) { continue }
            }
            $header = 'RGM13|' + ($fields[1..14] -join '|')
        }
        if ($header.StartsWith('RGM13|') -or $header.StartsWith('RGM12|')) {
            $fields = $header.Split('|')
            if ($fields.Length -ne 15 -or $fields[14] -cnotmatch '^([0-9]|1[0-5])$') { continue }
            $header = 'RGM11|' + ($fields[1..13] -join '|')
        }
        if ($header.StartsWith('RGM11|')) {
            $fields = $header.Split('|')
            if ($fields.Length -ne 14 -or $fields[12] -cnotmatch '^[0-9]$' -or
                $fields[13] -cnotmatch '^[0-9]{1,10}$' -or [long]$fields[13] -gt [uint32]::MaxValue -or
                ($fields[7] -eq '0' -and $fields[13] -ne '0')) { continue }
            $header = 'RGM10|' + ($fields[1..11] -join '|')
        }
        if ($header.StartsWith('RGM10|')) {
            $fields = $header.Split('|')
            if ($fields.Length -ne 12) { continue }
            $tokens = @{}
            $valid = $true
            if ($fields[11]) {
                foreach ($token in $fields[11].Split(',')) {
                    if ($token -cnotmatch '^(P([1-9]|[1-5][0-9]|6[01])|S[1-4]|E[1-9][0-9]{0,9})$' -or
                        [long]$token.Substring(1) -gt [int]::MaxValue -or $tokens.ContainsKey($token)) {
                        $valid = $false
                        break
                    }
                    $tokens[$token] = $true
                }
            }
            if (!$valid) { continue }
            # Validate the shared merchant fields without changing the bytes used for the digest.
            $header = 'RGM9|' + ($fields[1..10] -join '|')
        }
        if ($header -notmatch '^(RGM[1-4]\|1\|\d+|RGM[56]\|1\|\d+\|\d+\|\d+\|\d+\|[0-9,]*|RGM7\|1\|\d+\|\d+\|\d+\|\d+\|[0-9,]*\|[1-9]\d*\|\d+(,\d+){3}|RGM[89]\|1\|\d+\|\d+\|\d+\|\d+\|[0-9,]*\|\d+\|\d+(,\d+){3}\|[1-9]\d*\|(\d+:\d+(,\d+:\d+)*)?)$') { continue }
        $content = [Text.Encoding]::UTF8.GetBytes([string]::Join("`n", $lines))
        if ($markers.Count -and (Get-Digest $content) -ne $markers[0].Groups[1].Value) { continue }
        return [pscustomobject]@{ Path = $candidate; Bytes = $content }
    }
}
$match = Find-Gear @($suffixes | ForEach-Object { "$sourceGear$_" })
if (!$match -and $markers.Count -and $Action -ne 'Import') {
    $exports = Join-Path $GearDirectory 'Exports'
    if ([IO.Directory]::Exists($exports)) {
        $hint = $markers[0].Groups[1].Value.Substring(0,12)
        $paths = @(Get-ChildItem -LiteralPath $exports -Directory -Filter "*-$hint" |
            Sort-Object Name | ForEach-Object { Join-Path $_.FullName 'items.gear' })
        $match = Find-Gear $paths
    }
}
if (!$match) { throw 'No matching gear file found.' }
$selected = $match.Path
$content = $match.Bytes
$checks = @((Get-Digest $bytes), (Get-Digest $content))
if ($Action -eq 'Export') {
    if (Test-Path -LiteralPath $Bundle) { throw 'Choose a new bundle directory.' }
    [IO.Directory]::CreateDirectory($Bundle) | Out-Null
    Write-New $bundleSave $bytes
    Write-New $bundleGear $content
    Write-New $manifest ([Text.Encoding]::ASCII.GetBytes($checks -join "`n"))
} elseif ($Action -eq 'Import') {
    if ([IO.File]::ReadAllText($manifest) -cne ($checks -join "`n")) { throw 'Transfer checksum mismatch.' }
    [IO.Directory]::CreateDirectory($GearDirectory) | Out-Null
    # Publish the story last. A failed transfer never exposes a partial story file.
    $pending = "$story.$([Guid]::NewGuid().ToString('N')).pending"
    Write-New $pending $bytes
    Write-New $gear $content
    [IO.File]::Move($pending, $story)
}
$origin = [IO.Path]::GetFileName($selected)
if ($Action -ne 'Import' -and $origin -eq 'items.gear') {
    $origin = "Exports/$([IO.Path]::GetFileName([IO.Path]::GetDirectoryName($selected)))/$origin"
}
Write-Output "$Action slot $Slot complete. Story: $StorySource. Gear source: $origin"
