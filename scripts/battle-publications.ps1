# Only finalized receipts authorize a result for a report. A Unity completion
# file is not proof that its parent test passed.
function Get-PublishedBattles([string]$Root) {
    $published=@{}
    $folder=Join-Path $Root 'published'
    if (!(Test-Path -LiteralPath $folder -PathType Container)) { return $published }
    foreach ($file in Get-ChildItem -LiteralPath $folder -File -Filter '*.batch' -ErrorAction Stop) {
        $batch=@(Get-Content -LiteralPath $file.FullName)
        if ($batch.Count -lt 2 -or $batch[0] -cne [string]($batch.Count-1)) { throw 'Broken publication record' }
        $members=@{}
        foreach ($id in $batch[1..($batch.Count-1)]) {
            if ($id -cnotmatch '^story-[a-f0-9]{32}$' -or $members[$id]) { throw 'Invalid publication member' }
            $members[$id]=$true
            $path=Join-Path $Root $id
            if (!(Test-Path "$path/result.csv") -or !(Test-Path "$path/complete.txt") -or
                !(Test-Path "$path/steps.log") -or (Test-Path "$path/failed.txt") -or
                ((Test-Path "$path/pending.batch") -and !(Test-Path "$path/validated.batch"))) {
                throw 'Incomplete publication member'
            }
            $published[$id]=$true
        }
    }
    return $published
}
