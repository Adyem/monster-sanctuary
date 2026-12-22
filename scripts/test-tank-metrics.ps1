$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/tank-metrics.ps1"
$rows = foreach ($style in 'offense','defense','fortified','mixed','guard8','guard9','guard10','bulwark','bastion') {
    $p,$m,$damage = switch ($style) {
        offense { 1000,1000,1000 }
        defense { 1900,2000,700 }
        fortified { 2000,1900,600 }
        mixed { 1899,2001,1100 }
        guard8 { 1850,1900,630 }
        guard9 { 1900,1950,630 }
        guard10 { 1950,2010,630 }
        bulwark { 1500,1500,800 }
        bastion { 2220,2220,600 }
    }
    [pscustomobject]@{
        team='fixture'; seed=137; region='Control'; battleSeed=137; variant=$style
        physicalEhp=$p; magicalEhp=$m; sharedEnemyLoss=$damage; sharedRounds=3
        sharedEnemyTicks=if ($style -eq 'offense') { 200 } else { 300 }
        sharedShielding=if ($style -eq 'bulwark') { 500 } else { 600 }
        sharedHealing=0
    }
}
$result = @(Compare-TankStyles $rows)
$finished = @($rows[0].PSObject.Copy(), $rows[1].PSObject.Copy())
$finished[0].variant = 'peak'
$finished[1].variant = 'peakguard'
$guard = Compare-TankStyles $finished
if ($guard.reference -ne 'peak' -or $guard.variant -ne 'peakguard' -or
    $guard.damageCostPct -ne 30 -or $guard.unmarkedControl) { throw 'Incorrect finished gear baseline' }
$hybrid = $finished[1].PSObject.Copy()
$hybrid.variant = 'peakhybrid'
$hybrid.sharedHealing = 73
$hybrid.sharedShielding = 400
$three = @(Compare-TankStyles ($finished + $hybrid))
if ($three.Count -ne 2 -or $three[1].variant -ne 'peakhybrid' -or
    $three[1].reference -ne 'peak' -or $null -ne $three[1].damageInRange -or
    $null -ne $three[1].physicalInRange -or $null -ne $three[1].magicalInRange -or
    $three[1].healingDelta -ne 73 -or $three[1].shieldingDelta -ne -200) { throw 'Missing hybrid comparison' }
if ($null -ne $result[0].pressureCostPct -or $null -ne $result[0].enemyAbsorbedDelta) {
    throw 'Absent shield data treated as zero'
}
$shielded = foreach ($style in 'offense','bulwark','bastion') {
    $loss,$absorbed = switch ($style) {
        offense { 1000,0 }
        bulwark { 800,400 }
        bastion { 600,400 }
    }
    [pscustomobject]@{
        team='shield'; seed=137; region='Control'; battleSeed=137; variant=$style
        physicalEhp=1000; magicalEhp=1000; sharedEnemyLoss=$loss; sharedRounds=2
        sharedEnemyTicks=0; sharedEnemyAbsorbed=$absorbed
    }
}
$pressure = @(Compare-TankStyles $shielded)
if ($null -ne $pressure[0].tickPressureCostPct -or $null -ne $pressure[0].nonTickPressureCostPct) {
    throw 'Missing tick telemetry treated as zero'
}
foreach ($entry in $shielded) { $entry | Add-Member NoteProperty sharedEnemyTickAbsorbed 0 }
$shielded[0].sharedEnemyTicks = 200
$shielded[1].sharedEnemyTickAbsorbed = 300
$split = @(Compare-TankStyles $shielded)
if ($split[0].tickPressureCostPct -ne -50 -or $split[0].nonTickPressureCostPct -ne -12.5 -or
    $split[1].tickPressureCostPct -ne 100 -or $split[1].nonTickPressureCostPct -ne -25) {
    throw 'Incorrect periodic pressure split'
}
$shielded[0].sharedEnemyTicks = 0
if ($pressure[0].pressureCostPct -ne -20 -or $pressure[1].pressureCostPct -ne 0 -or
    $pressure[1].damageCostPct -ne 40 -or $pressure[1].enemyAbsorbedDelta -ne 400 -or
    $pressure[1].markPressureCostPct -ne 16.7) { throw 'Wrong HP plus shield comparison' }
$shielded[0].sharedEnemyLoss = 0
$shielded[0].sharedEnemyAbsorbed = 2000
$pressure = @(Compare-TankStyles $shielded)
if ($null -ne $pressure[1].damageCostPct -or $null -ne $pressure[1].damageInRange -or
    $pressure[1].pressureCostPct -ne 50 -or $null -ne $pressure[1].tickPressureCostPct) {
    throw 'Shield-only offense misreported'
}
$shielded[2].sharedEnemyAbsorbed = $null
$pressure = @(Compare-TankStyles $shielded)
if ($null -ne $pressure[1].pressureCostPct -or $null -ne $pressure[1].markPressureCostPct) {
    throw 'Invented pressure for a partial capture'
}
if ($result[0].nonTickCostPct -ne 50 -or $result[0].tickDelta -ne 100) { throw 'Incorrect tick separation' }
$rows[0].sharedEnemyTicks = 1000
if ($null -ne @(Compare-TankStyles $rows)[0].nonTickCostPct) { throw 'Invented non-tick baseline' }
$rows[0].sharedEnemyTicks = 200
if (($result.variant -join ',') -ne 'defense,fortified,mixed,guard8,guard9,guard10,bulwark,bastion') { throw 'Missing comparison' }
if ($result[-1].costVsBulwarkPct -ne 25 -or $null -ne $result[-1].costVsDefensePct) { throw 'Wrong bastion baseline' }
if ($result[3..5].costVsDefensePct -ne 10) { throw 'Bad guard cost' }
if ($result[1].costVsDefensePct -ne 14.3 -or $null -ne $result[0].costVsDefensePct -or
    $null -ne $result[2].costVsDefensePct) { throw 'Wrong same-item comparison' }
if ($result[-1].unmarkedControl -ne 'bulwark' -or $result[-1].markTickCostPct -ne 0 -or
    $result[-1].markNonTickCostPct -ne 40 -or $result[-1].markShieldCostPct -ne -20 -or
    $null -ne $result[-1].markHealingCostPct -or $null -ne $result[0].markNonTickCostPct) {
    throw 'Wrong same-equipment damage or support split'
}
$matched = $rows | Where-Object variant -in 'offense','bulwark','bastion'
foreach ($entry in $matched) {
    $entry | Add-Member NoteProperty keeperScale $true
    $entry | Add-Member NoteProperty scriptBuilds 'fixture'
    $mult = if ($entry.variant -eq 'bastion') { 0.64 } else { 1.0 }
    $entry | Add-Member NoteProperty beforeScale @{'ally/0'=$mult;'ally/1'=$mult;'ally/2'=$mult}
}
Compare-TankStyles $matched | Out-Null
$matched[-1].beforeScale['ally/2'] = 1.0
try { Compare-TankStyles $matched | Out-Null; throw 'Missing marks accepted' }
catch { if ($_.Exception.Message -notlike 'Wrong mark factor*') { throw } }
$matched[-1].beforeScale['ally/2'] = 0.64
$matched[-1].scriptBuilds = 'other'
try { Compare-TankStyles $matched | Out-Null; throw 'Changed gear accepted' }
catch { if ($_.Exception.Message -notlike 'Marks comparison changed*') { throw } }
$matched[-1].scriptBuilds = 'fixture'
$withoutDefense = @(Compare-TankStyles ($rows | Where-Object variant -ne defense))
if ($null -ne $withoutDefense[0].costVsDefensePct) { throw 'Invented defense control' }
foreach ($r in $result[0..1]) {
    if (!$r.physicalInRange -or !$r.magicalInRange -or !$r.damageInRange) { throw 'Boundary rejected' }
}
if ($result[2].physicalInRange -or $result[2].magicalInRange -or $result[2].damageInRange -or
    $result[2].damageCostPct -ne -10) { throw 'Outlier not detected' }
$stats = foreach ($seed in 1,2,3) {
    foreach ($r in $rows) {
        foreach ($seat in 0..2) {
            [pscustomobject]@{
                team=$r.team; level=42; seed=$seed; variant=$r.variant
                physicalEhp=$r.physicalEhp; magicalEhp=$r.magicalEhp
            }
        }
    }
}
$coverage = @(Measure-TankCoverage $stats)
$low = $coverage | Where-Object variant -eq guard8
$high = $coverage | Where-Object variant -eq guard10
if ($low.meanMissPoints -ne 5 -or $low.belowRange -ne 3 -or $high.meanMissPoints -ne 1 -or
    $high.aboveRange -ne 3) { throw 'Incorrect two-sided miss distance' }
if ($coverage.Count -ne 8 -or ($coverage | Where-Object variant -eq 'mixed').bothInRange -ne 0 -or
    ($coverage | Where-Object variant -eq 'guard9').bothInRange -ne 3 -or
    ($coverage | Where-Object variant -eq 'defense').bothInRange -ne 3 -or
    ($coverage | Where-Object variant -eq 'fortified').physicalMedianPct -ne 100) { throw 'Bad coverage' }
$selection = foreach ($seed in 1,2,3) {
    foreach ($seat in 0..2) {
        foreach ($variant in 'offense','balanced','defense','fortified','bulwark','bastion') {
            $p,$m = switch ($variant) {
                offense { 1000,1000 }
                defense { 1300,1100 }
                balanced { 1290,1290 }
                fortified { 1924,1628 }
                bulwark { 1300,1300 }
                bastion { 1924,2010 }
            }
            [pscustomobject]@{team='test';seed=$seed;slot=$seat;variant=$variant;level=42;physicalEhp=$p;magicalEhp=$m}
        }
    }
}
$trade = @(Measure-DefenseTradeoffs $selection)
$peakRows = foreach ($sample in $selection) {
    if ($sample.variant -notin 'offense','defense','balanced') { continue }
    $item = $sample.PSObject.Copy()
    $item.variant = switch ($sample.variant) { offense { 'peak' } defense { 'peakguard' } balanced { 'peakhybrid' } }
    $item
}
$coverage = @(Measure-PeakCoverage $peakRows)
if ($coverage.Count -ne 1 -or $coverage[0].physicalGainPct -ne 30 -or
    $coverage[0].hybridPhysicalGainPct -ne 29 -or $coverage[0].hybridMagicalGainPct -ne 29 -or
    $coverage[0].magicalGainPct -ne 10 -or $coverage[0].bothInRange) { throw 'Bad peak EHP comparison' }
$peakRows[0].physicalEhp++
try { Measure-PeakCoverage $peakRows | Out-Null; throw 'Peak gear drift accepted' }
catch { if ($_.Exception.Message -notlike 'Inconsistent peak replicates*') { throw } }
if ($trade.Count -ne 27 -or @($trade | Where-Object floorDelta -eq -200).Count -ne 9 -or
    @($trade | Where-Object split).Count -ne 9 -or
    @($trade | Where-Object strongerBoth).Count -ne 9) { throw 'Incorrect defense tradeoffs' }
$selection[0].physicalEhp = 1400
$selection[0].magicalEhp = 1400
if (@(Measure-DefenseTradeoffs $selection | Where-Object weakerBoth).Count -ne 1) { throw 'Missed weaker defensive outfit' }
$selection[0].physicalEhp = $selection[0].magicalEhp = 1000
$results = @(Measure-GuardSelection $selection)
if ($results.Count -ne 12) { throw 'Incomplete guard projection' }
foreach ($r in $results) {
    if ($r.policy -eq 'defense') {
        if ($r.possibleWithHp -or $r.controlErrorEhp -ne 0 -or $r.measuredBoth) { throw 'Bad fixed defense check' }
    } elseif ($r.policy -eq 'bulwark') {
        if (!$r.projectedBoth -or $r.measuredBoth -or $r.control -ne 'bastion' -or
            $r.controlErrorEhp -ne 258) { throw 'Missed Bastion overshoot' }
    } elseif (!$r.projectedBoth -or $null -ne $r.measuredBoth -or $r.balancedSlots -ne 3) {
        throw 'Incorrect projection or mislabeled measurement'
    }
}
$rows[1].sharedRounds = 2
try { Compare-TankStyles $rows | Out-Null; throw 'Accepted different windows' }
catch { if ($_.Exception.Message -ne 'Unequal observation windows') { throw } }
$reference = @{}
$challengers = foreach ($seed in 3,2,1,4) {
    $reference[$seed] = [pscustomobject]@{
        outcome='win'; physicalEhp=100; magicalEhp=200; sharedRounds=2
        sharedEnemyLoss=60; sharedEnemyAbsorbed=40
    }
    $fight = $reference[$seed].PSObject.Copy()
    $fight | Add-Member battleSeed $seed
    $fight.physicalEhp=190
    $fight.magicalEhp=240
    switch ($seed) {
        1 { $fight.sharedEnemyLoss=30; $fight.outcome='loss' }
        2 { $fight.sharedEnemyAbsorbed=60; $reference[$seed].outcome='loss' }
        3 { $reference[$seed].sharedEnemyLoss=0; $reference[$seed].sharedEnemyAbsorbed=0 }
        4 { $fight.sharedRounds=0; $reference[$seed].sharedRounds=0 }
    }
    $fight
}
$pairs = @(Get-PeakTradeoffs $challengers $reference 2)
if ($pairs.Count -ne 4 -or $pairs[2].pressureCostPct -ne 30 -or $pairs[1].pressureCostPct -ne -20 -or
    $null -ne $pairs[0].pressureCostPct -or $null -ne $pairs[3].pressureCostPct -or
    $pairs[2].winChange -ne -1 -or $pairs[1].winChange -ne 1 -or
    $pairs[1].physicalGainPct -ne 90 -or $pairs[1].magicalGainPct -ne 20) { throw 'Incorrect peak tradeoffs' }
'Passed style selection, threshold, damage sign, coverage and round checks.'
