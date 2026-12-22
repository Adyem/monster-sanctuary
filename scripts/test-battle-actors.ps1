param([Parameter(Mandatory)][string[]]$Runs, [ValidateRange(1,90)][int]$Rounds)
$ErrorActionPreference = 'Stop'
$report = Join-Path $PSScriptRoot 'compare-battles.ps1'
$summary = @(& $report @PSBoundParameters)
$actors = @(& $report @PSBoundParameters -Actors)
if ($actors.Count -ne 3 * $Runs.Count) { throw 'Expected three seats per run.' }
$controls = @{}
foreach ($run in $Runs) {
    $dir = Join-Path $PSScriptRoot "../BepInEx/config/menu-review/$run"
    $r = Import-Csv "$dir/result.csv"
    $battleSeed = if ($r.battleSeed) { $r.battleSeed } else { $r.seed }
    $match = { $_.variant -eq $r.variant -and $_.team -eq $r.team -and $_.region -eq $r.region -and
        $_.seed -eq $r.seed -and $_.battleSeed -eq $battleSeed }
    $group = @($actors | Where-Object $match)
    if (($group.seat -join ',') -ne '0,1,2') { throw "Seat mismatch: $run" }
    $totals = $summary | Where-Object $match
    $window = $totals.sharedRounds
    $lines = Get-Content -LiteralPath "$dir/steps.log"
    if ($r.variant -eq 'vanilla') {
        $key = "$($r.team):$($r.region):$battleSeed"
        $inputs = (Get-Content "$dir/original/checksums.txt") -join ':'
        $trace = Get-FileHash "$dir/steps.log"
        if ($controls.ContainsKey($key)) {
            if ($controls[$key].inputs -cne $inputs) { throw "Different original saves: $key" }
            if ($controls[$key].hash -cne $trace.Hash) { throw "Vanilla trace changed with gear seed: $key" }
            Write-Output "Identical vanilla trace for $key across gear seeds."
        }
        $controls[$key] = @{ inputs=$inputs; hash=$trace.Hash }
    }
    $events = foreach ($line in $lines) {
        if ($line -cmatch '^(\d+) ' -and [int]$Matches[1] -ge $window) { break }
        $line
    }
    if ($totals.sharedActions -ne @($events -cmatch '^action ').Count) { throw "Wrong action window: $run" }
    $periodic = 0
    foreach ($event in ($events -cmatch '^hp enemy Trigger')) {
        $fields = $event.Split(' ')
        $periodic += [int]$fields[-3] - [int]$fields[-2]
    }
    if ($periodic -ne $totals.sharedEnemyTicks) { throw "Periodic loss mismatch: $run" }
    # Replay the raw decision windows independently of the rotation reader.
    # Index 3 holds team gains outside any allied action.
    $heals = @(0,0,0,0)
    $shields = @(0,0,0,0)
    $actions = @()
    $seat = 3
    foreach ($line in $events) {
        if ($line -cmatch '^\d+ ') { $seat = 3 }
        if ($line -cmatch '^action ([012]) ') {
            $seat = [int]$Matches[1]
            $actions += [pscustomobject]@{seat=$seat; support=$false; pressure=$false}
        }
        if ($line.StartsWith('gain ')) {
            $fields = $line.Split(' ')
            if ([int]$fields[1] -ge $window) { continue }
            if ($fields[2] -eq 'healing') { $heals[$seat] += [int]$fields[3] }
            else { $shields[$seat] += [int]$fields[3] }
            if ($seat -ne 3) { $actions[-1].support = $true }
        }
        if ($seat -ne 3 -and $line -cmatch '^(hp|absorbed \d+) enemy other ') {
            $actions[-1].pressure = $true
        }
    }
    if (($heals | Measure-Object -Sum).Sum -ne $totals.sharedHealing -or
        ($shields | Measure-Object -Sum).Sum -ne $totals.sharedShielding) {
        throw "Shared support mismatch: $run"
    }
    if ($null -ne $r.enemyAbsorbed) {
        $bySeat = @(0,0,0)
        $shieldLoss = @{ ally=0; enemy=0 }
        $acting = $null
        foreach ($line in $lines) {
            if ($line -cmatch '^\d+ ') { $acting = $null }
            if ($line -cmatch '^action ([012]) ') { $acting = [int]$Matches[1] }
            if (!$line.StartsWith('absorbed ')) { continue }
            $fields = $line.Split(' ')
            if ([int]$fields[1] -ge $window) { continue }
            $amount = [int]$fields[4] - [int]$fields[5]
            $shieldLoss[$fields[2]] += $amount
            if ($null -ne $acting -and $fields[2] -eq 'enemy' -and $fields[3] -eq 'other') {
                $bySeat[$acting] += $amount
            }
        }
        if ($shieldLoss.ally -ne $totals.sharedAllyAbsorbed -or $shieldLoss.enemy -ne $totals.sharedEnemyAbsorbed -or
            ($bySeat -join ',') -ne ($group.enemyShieldLostDuringMoves -join ',')) {
            throw "Shield attribution mismatch: $run"
        }
    }
    foreach ($row in $group) {
        $seat = $row.seat
        $own = @($actions | Where-Object seat -eq $seat)
        if ($heals[$seat] -ne $row.healingDuringMoves -or $shields[$seat] -ne $row.shieldingDuringMoves -or
            $heals[3] -ne $row.teamHealingOutsideMoves -or $shields[3] -ne $row.teamShieldingOutsideMoves -or
            @($own | Where-Object support).Count -ne $row.supportActions -or
            @($own | Where-Object pressure).Count -ne $row.pressureActions -or
            @($own | Where-Object { $_.support -and $_.pressure }).Count -ne $row.hybridActions) {
            throw "Hybrid action mismatch: $run seat $seat"
        }
        $hits = @($events -cmatch "^hit $seat ")
        $moves = @($events -cmatch "^action $seat " -replace '^.* -> ', '')
        if ($row.hits -ne $hits.Count -or $row.crits -ne @($hits -cmatch ' 1$').Count -or
            $row.spellHits -ne @($hits -cmatch ' Magical ').Count -or
            $row.spellCrits -ne @($hits -cmatch ' Magical 1$').Count -or
            $row.moves -cne ($moves -join ',') -or $row.actions -ne $moves.Count) {
            throw "Actor mismatch: $run seat $seat"
        }
    }
    foreach ($side in 'ally','enemy') {
        $loss = 0
        foreach ($event in ($events -cmatch "^hp $side ")) {
            $fields = $event.Split(' ')
            $loss += [int]$fields[-3] - [int]$fields[-2]
        }
        $field = "shared${side}Loss"
        if ($loss -ne $totals.$field) { throw "HP mismatch: $run $side" }
    }
    Write-Output "$($r.team) $($r.variant): seats, hits, hybrid actions, support and shared HP totals passed."
}
