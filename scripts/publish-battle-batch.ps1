# Commit exactly one complete requested test, after every child has returned.
param([Parameter(Mandatory)][string[]]$Runs,[Parameter(Mandatory)][int]$Expected,
    [string]$Root="$PSScriptRoot/../BepInEx/config/menu-review",[switch]$NoExport)
$ErrorActionPreference='Stop'
if ($Expected -lt 1 -or $Runs.Count -ne $Expected -or @($Runs | Sort-Object -Unique).Count -ne $Expected) {
    throw 'Incomplete or duplicate battle batch.'
}
$reference=$null
foreach ($id in $Runs) {
    if ($id -cnotmatch '^story-[a-f0-9]{32}$') { throw 'Invalid capture.' }
    $dir="$Root/$id"
    if ((Test-Path "$dir/failed.txt") -or !(Test-Path "$dir/complete.txt") -or !(Test-Path "$dir/steps.log") -or
        !(Test-Path "$dir/result.csv") -or ((Test-Path "$dir/pending.batch") -and !(Test-Path "$dir/validated.batch"))) {
        throw 'Unverified battle batch.'
    }
    $r=@(Import-Csv "$dir/result.csv")
    if ($r.Count -ne 1 -or $r[0].outcome -cnotin 'win','loss' -or [int]$r[0].turns -lt 1) { throw 'Invalid battle outcome.' }
    if (Test-Path "$dir/pending.batch") {
        $identity=@(Get-Content "$dir/build.txt")
        $hashes=foreach ($file in 'story.dat','items.gear') { (Get-FileHash "$dir/original/$file").Hash }
        if ($identity[0] -cne 'Benchmark' -or $identity[1] -notmatch ' ([a-f0-9]{64})$' -or
            ($hashes -join ':') -cne ((Get-Content "$dir/original/checksums.txt") -join ':')) {
            throw 'Invalid benchmark inputs.'
        }
        $signature=$Matches[1]+':'+($hashes -join ':')
        if ($reference -and $reference -cne $signature) { throw 'Mixed builds or practice saves.' }
        $reference=$signature
    }
}
$journal="$Root/published"
[IO.Directory]::CreateDirectory($journal) | Out-Null
$path="$journal/$([guid]::NewGuid().ToString('N'))"
@($Expected)+$Runs | Set-Content -LiteralPath "$path.tmp" -Encoding ascii
[IO.File]::Move("$path.tmp","$path.batch")
if (!$NoExport) {
    & "$PSScriptRoot/export-battle-suite.ps1"
}
