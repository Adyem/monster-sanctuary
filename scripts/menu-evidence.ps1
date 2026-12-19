function Get-MenuBuild([string]$Dll) {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot '..\BepInEx\core\Mono.Cecil.dll'))
    $stream = [IO.File]::OpenRead($Dll)
    try {
        $module = [Mono.Cecil.ModuleDefinition]::ReadModule($stream)
        try {
            $stream.Position = 0
            $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            "$($module.Mvid.ToString('D')) $digest"
        } finally { $module.Dispose() }
    } finally { $stream.Dispose() }
}

function Test-MenuEvidence([string]$Directory, [string]$Build, [string]$Route) {
    $identity = [IO.File]::ReadAllLines((Join-Path $Directory 'build.txt'))
    if ($identity.Length -ne 2 -or $identity[0] -cnotmatch '^(All|Setup|Gear|Story|MarketBatch|Stronghold|MerchantOnly|SmithOnly|CombatOnly|SupportOnly)$' -or
        $identity[1] -cnotmatch '^[a-f0-9-]{36} [A-F0-9]{64}$') { throw 'Malformed review identity.' }
    if ($Route -and $identity[0] -cne $Route) { throw "Expected $Route, captured $($identity[0])." }
    if ($Build -and $identity[1] -cne $Build) { throw 'Review was captured with a different DLL.' }
    $summary = [IO.File]::ReadAllText((Join-Path $Directory 'complete.txt'))
    if ($summary -cnotmatch '^v\d+\.\d+\.\d+ \d+x\d+ (\d+)$') { throw 'Malformed capture summary.' }
    $count = [int]$Matches[1]
    $rows = @(Import-Csv -LiteralPath (Join-Path $Directory 'timeline.csv'))
    $images = @(Get-ChildItem -LiteralPath $Directory -File -Filter '??-*.png' | Sort-Object Name)
    if (!$count -or $count -ne $rows.Count -or $count -ne $images.Count) { throw 'Capture counts disagree.' }
    $last = -1
    for ($i = 0; $i -lt $count; $i++) {
        $row = $rows[$i]
        if ($row.frame -cne $images[$i].BaseName -or !$row.frame.StartsWith(('{0:D2}-' -f $i)) -or
            $row.seconds -notmatch '^\d+\.\d+$' -or [double]$row.seconds -lt $last) {
            throw "Timeline mismatch at frame $i."
        }
        $last = [double]$row.seconds
    }
    $identity[0]
}
