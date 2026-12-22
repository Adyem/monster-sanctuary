param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string[]]$Runs)
$ErrorActionPreference='Stop'
if (!$Runs.Count -or @($Runs -cnotmatch '^story-[a-f0-9]{32}$').Count -or
    @($Runs | Sort-Object -Unique).Count -ne $Runs.Count) { throw 'Invalid process queue' }
$launch=$Runs[0]
$gameProcess=$null
if (((Get-Content "$Root/$launch/jobs.txt") -join ',') -cne ($Runs -join ',')) { throw 'Queue changed' }
for ($i=0;$i -lt $Runs.Count;$i++) {
    $dir="$Root/$($Runs[$i])"
    $proof=(Get-Content "$dir/process.txt" -Raw).Trim()
    if (!$i -and $proof -cmatch '^([1-9][0-9]*) ') { $gameProcess=$Matches[1] }
    if (!$gameProcess -or $proof -cne "$gameProcess $($i+1) $($Runs.Count)" -or
        (Get-Content "$dir/pending.batch" -Raw).Trim() -cne $launch -or
        (Test-Path "$dir/failed.txt") -or !(Test-Path "$dir/result.csv")) {
        throw "Missing or inconsistent single-process evidence: $($Runs[$i])"
    }
}
