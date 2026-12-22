# Synthetic outcomes test the report, never the game's balance.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/matchup-metrics.ps1"
foreach ($wins in 0..20) {
    $expected=if ($wins -in 8..12) { 'within' } elseif ($wins -le 4 -or $wins -ge 16) { 'investigate' } else { 'watch' }
    if ((Get-RivalReview $wins 10) -ne $expected) { throw "Wrong review for $wins/20" }
}
if ((Get-RivalReview 14 7) -ne 'collect') { throw 'Small panel treated as conclusive' }
$focus=@{
    '1/enemy/0'=@{hp=0;shield=0;effects='debuff.Poison=5'}
    '1/enemy/1'=@{hp=50;shield=100;effects='buff.Glory=1 debuff.Poison=2'}
    '1/enemy/2'=@{hp=100;shield=0;effects='debuff.Poison=1'}
}
if ((Get-PoisonFocusSeat $focus 1) -ne 1) { throw 'Incorrect poison or knockout priority' }
$focus['1/enemy/2'].effects='debuff.Poison=2 buff.Glory=1'
if ((Get-PoisonFocusSeat $focus 1) -ne 2) { throw 'Ignored shields in poison priority' }
$focus['1/enemy/2'].shield=50
if ((Get-PoisonFocusSeat $focus 1) -ne 1) { throw 'Unstable poison tie break' }
function Fight($team,$other,$seed,$outcome) {
    [pscustomobject]@{
        ruleset='KeeperScaledRival'; source='fixture'; seed=5731; battleSeed=$seed; policy='native'
        room='MountainPath_A'; team=$team; variant='peak'; scriptSkills=$team
        scriptBuilds="$team/kit"; rival=$other; rivalVariant='peak'
        rivalBuilds="$other/kit"; outcome=$outcome; responders=3; rivalActions=6; turns=3
    }
}
function Reject($data,$reason) {
    try { Measure-Matchups $data | Out-Null }
    catch { if ($_.Exception.Message -like "$reason*") { return }; throw }
    throw "Accepted $reason"
}
$grid = foreach ($seed in 137,5731) {
    Fight charge poison $seed win
    Fight poison charge $seed loss
    Fight slime charge $seed win
    Fight charge slime $seed win
    Fight poison slime $seed loss
    Fight slime poison $seed win
}
$report = @(Measure-Matchups $grid)
function CorrectedPair($seed,$left,$right) {
    foreach ($row in @((Fight charge poison $seed $left),(Fight poison charge $seed $right))) {
        $row | Add-Member NoteProperty openingRule 'offline-2'
        $row | Add-Member NoteProperty infinityRule 'offline-10' -PassThru
    }
}
$paired=@(
    foreach ($seed in 1..4) { CorrectedPair $seed win win }
    foreach ($seed in 5..8) { CorrectedPair $seed win loss }
)
$bias=@(Measure-FirstTurn $paired)
if ($bias.Count -ne 1 -or $bias[0].openerWinPct -ne 75 -or $bias[0].pairedSignP -ne 0.125 -or
    $bias[0].informativeSeeds -ne 4 -or $bias[0].teamAWonBoth -ne 4) { throw 'Incorrect paired opening test' }
$sweep=Measure-FirstTurn $paired[8..15]
if ($null -ne $sweep.pairedSignP -or $sweep.openerWinPct -ne 50) { throw 'Team sweeps counted as directional' }
$mixed=Measure-FirstTurn ($paired + @(CorrectedPair 9 loss loss))
if ($mixed.responderWonBoth -ne 1 -or $mixed.pairedSignP -ne 0.375) { throw 'Bad paired tail' }
$paired[0].responders=2
$paired[0] | Add-Member NoteProperty fallsBeforeReply 1
$strata=Measure-FirstTurn $paired
if ($strata.fullReplyGames -ne 15 -or $strata.openerWinsVsFullReply -ne 11 -or
    $strata.earlyFallGames -ne 1 -or $strata.openerWinsAfterEarlyFall -ne 1) { throw 'Bad response strata' }
try { Measure-FirstTurn $grid; throw 'Legacy rules accepted' }
catch { if ($_.Exception.Message -notlike 'Use corrected Keeper*') { throw } }
$traces = foreach ($seed in 1..4) {
    $trace = Fight charge poison $seed win
    $trace | Add-Member NoteProperty openingMoves $(if ($seed -eq 4) { '2 Attack' } else { '2 HeavyPunch' })
    $trace | Add-Member NoteProperty responseMoves $(if ($seed -eq 3) { '0 Spore' } else { '' })
    $trace
}
$lines = @(Measure-OpeningLines $traces)
$double = @($lines | Where-Object games -eq 2)
if ($lines.Count -ne 3 -or $double.Count -ne 1 -or $double[0].seeds -ne '1,2' -or
    $double[0].reply -ne 'No round-one action') { throw 'Opening line grouping mismatch' }
$traces[2] | Add-Member NoteProperty responseTargets 'player-1'
$alternative = $traces[2].PSObject.Copy()
$alternative.responseTargets = 'player-2'
if (@(Measure-OpeningLines @($traces[2],$alternative)).Count -ne 2) { throw 'Different targets merged' }
$alternative.responseTargets='player-1'
$alternative | Add-Member NoteProperty openingTargets 'Ice Blob'
$traces[2] | Add-Member NoteProperty openingTargets 'Lava Blob'
if (@(Measure-OpeningLines @($traces[2],$alternative)).Count -ne 2) { throw 'Different opening targets merged' }
$alternative.openingTargets='Lava Blob'
$alternative | Add-Member NoteProperty replyOverrides '0 Attack->Spore'
if (@(Measure-OpeningLines @($traces[2],$alternative)).Count -ne 2) { throw 'Native and forced decisions merged' }
$alternative.responders=1
$alternative | Add-Member NoteProperty beforeFall @{}
$alternative | Add-Member NoteProperty openingFullHpFalls 0
$solo=Measure-RivalOpenings @($alternative)
if ($solo.oneResponder -ne 1 -or $solo.oneResponderOverrides -ne 1) { throw 'Missed lone responder override' }
$buffCases=foreach ($seed in 1..6) {
    $case=$alternative.PSObject.Copy()
    $case.rival='slime'
    $case.battleSeed=$seed
    $case | Add-Member NoteProperty fallsBeforeReply $(if ($seed -eq 3) { 1 } else { 2 })
    $case.rivalActions=if ($seed -eq 4) { 2 } else { 1 }
    $case.responseMoves=if ($seed -eq 5) { '1 AcidRain5' } else { '1 SorceryChannel3' }
    $case.replyOverrides=if ($seed -ne 2) { '1 AcidRain5->SorceryChannel3' }
    if ($seed -eq 6) { $case.outcome='loss' }
    $case
}
$lastBuffs=Measure-RivalOpenings $buffCases
if ($lastBuffs.lastBuffSeeds -ne '1,2' -or $lastBuffs.forcedLastBuffSeeds -ne '1') {
    throw 'Incorrect terminal Slime buff attribution'
}
$matrix = @(Get-WinMatrix $grid)
if ($matrix[0].Policy -ne 'native') { throw 'Missing matrix policy' }
if ($matrix.Count -ne 3 -or $matrix[0].'charge/peak' -ne 'x' -or $matrix[0].'poison/peak' -ne '4-0' -or
    $matrix[1].'charge/peak' -ne '0-4' -or $matrix[0].'slime/peak' -ne '2-2') { throw 'Incorrect W-L orientation or counts' }
$sparse = @(Get-WinMatrix $grid[0,1,2,3])
if ($sparse[1].'slime/peak' -ne '-') { throw 'Missing matchup counted as played' }
$charge = $report | Where-Object { $_.kind -eq 'Rival' -and $_.build -eq 'charge/peak' }
$split = $report | Where-Object { $_.build -eq 'charge/peak' -and $_.target -eq 'slime/peak' }
if ($report.Count -ne 9 -or !$charge.completeGrid -or $charge.opposingTeams -ne 2 -or
    $charge.wins -ne 6 -or $charge.games -ne 8 -or $charge.swept -ne 'poison/peak' -or
    $split.splits -ne 2 -or $split.aiWins -ne 0 -or $split.scriptWins -ne 2) { throw 'Incorrect reciprocal results' }
Reject $grid[1..11] 'Missing or mismatched'
$sample = foreach ($seed in 1,2,3,4) {
    $a = Fight charge poison $seed win
    $a.turns = 2 + $seed
    if ($seed -eq 1) { $a.outcome = 'loss' }
    $a
    Fight poison charge $seed win
}
$rng = Measure-Matchups $sample | Where-Object { $_.kind -eq 'Matchup' -and $_.team -eq 'charge' }
if ($rng.seedCount -ne 4 -or $rng.scriptFlipPct -ne 50 -or $rng.aiFlipPct -ne 0 -or
    $rng.scriptMinRounds -ne 3 -or $rng.scriptMedianRounds -ne 4.5 -or $rng.scriptMaxRounds -ne 6) {
    throw 'Controller-specific seed sensitivity or fight length mismatch'
}
$one = Measure-Matchups $sample[0,1] | Where-Object kind -eq Matchup
if ($null -ne $one[0].scriptFlipPct -or $null -ne $one[0].aiFlipPct) { throw 'Single seed treated as stable' }
$sides = foreach ($row in $grid[2,3,8,9]) { $row.PSObject.Copy() }
$sides[0].responders = $sides[0].rivalActions = 0
$sides[1].responders = 0
$sides[1].rivalActions = 1
$sides[2].outcome = $sides[3].outcome = 'loss'
$sides[2].responders = 2
$pairs = @(Measure-Matchups $sides | Where-Object kind -eq Matchup | Sort-Object build -Descending)
foreach ($fight in $sides) {
    $fight | Add-Member NoteProperty beforeFall @{}
    $fight | Add-Member NoteProperty openingFullHpFalls 0
}
$sides[0].beforeFall.enemy = 0
$sides[0].openingFullHpFalls = 2
$sides[0].turns = 1
$sides[0] | Add-Member NoteProperty infinityRule 'offline-10'
$sides[0] | Add-Member NoteProperty allyInfinityPeak 0
$sides[0] | Add-Member NoteProperty enemyInfinityPeak 0
$sides[2] | Add-Member NoteProperty infinityRule 'offline-10'
$sides[2] | Add-Member NoteProperty allyInfinityPeak 1
$sides[2] | Add-Member NoteProperty enemyInfinityPeak 0
$openers = @(Measure-RivalOpenings $sides | Sort-Object opener -Descending)
if ($openers[0].infinityCovered -ne 2 -or $openers[0].infinityGames -ne 1 -or
    $openers[0].infinityOpenerWins -ne 0 -or $openers[1].infinityCovered -ne 0) { throw 'Incorrect Infinity coverage' }
if ($openers.Count -ne 2 -or $openers[0].opener -ne 'slime/peak' -or
    $openers[0].games -ne 2 -or $openers[0].openerWins -ne 1 -or $openers[0].winsRoundOne -ne 1 -or
    $openers[0].fallBeforeReply -ne 1 -or $openers[0].fullHpFalls -ne 2 -or
    $openers[0].noReplyWins -ne 1 -or $openers[1].noReplyWins -ne 0 -or
    $openers[1].zeroResponders -ne 1 -or $openers[1].meanResponders -ne 1.5) {
    throw 'Opening report confused late responses, first falls and unanswered wins'
}
if ($pairs[0].scriptWonBoth -ne 1 -or $pairs[0].aiWonBoth -ne 1 -or $pairs[0].splits -ne 2 -or
    $pairs[0].unansweredWins -ne 1 -or $pairs[1].unansweredLosses -ne 1 -or
    $pairs[1].unansweredWins -ne 0 -or $pairs[0].unansweredLosses -ne 0 -or
    $pairs[0].meanOwnResponders -ne 1.5 -or $pairs[0].meanOpposingResponders -ne 1) {
    throw 'Controller splits or late defender actions miscounted'
}
$sides[0].responders = 1
Reject $sides 'Missing or inconsistent defender'
$swaps = foreach ($seed in 137,5731) {
    Fight charge poison $seed loss
    Fight poison charge $seed loss
    if ($seed -eq 5731) { continue }
    $forward = Fight charge poison $seed win
    $forward.variant = 'peakguard'
    $forward.scriptBuilds = 'charge/tank'
    $forward
    $reverse = Fight poison charge $seed win
    $reverse.rivalVariant = 'peakguard'
    $reverse.rivalBuilds = 'charge/tank'
    $reverse
}
$swaps[2].turns = 2
foreach ($fight in $swaps[0..3]) {
    $fight | Add-Member NoteProperty enemyAbsorbed 25
    $fight | Add-Member NoteProperty absorption @{enemy=@{0=25};enemyTicks=@{0=5};ally=@{1=20};allyTicks=@{1=10}}
    $fight | Add-Member NoteProperty roundLoss @(75,500,999)
    $fight | Add-Member NoteProperty roundTicks @(10,10,999)
    $fight | Add-Member NoteProperty allyRoundLoss @(20,60,999)
    $fight | Add-Member NoteProperty allyRoundTicks @(0,5,999)
}
$swaps[2].roundLoss[0] = 45
$swaps[3].allyRoundLoss[1] = 50
$swap = Measure-Matchups $swaps | Where-Object kind -eq GearSwap
$scriptWindow,$aiWindow = $swap.pressureWindows
if ($scriptWindow.rounds -ne 1 -or $scriptWindow.beforeTicks -ne 15 -or $scriptWindow.changePct -ne -30 -or
    $aiWindow.rounds -ne 2 -or $aiWindow.afterTicks -ne 15 -or $aiWindow.changePct -ne -10) {
    throw 'Wrong shared window, shield totals or side attribution'
}
if ($null -ne (Measure-PressureWindow $swaps[2] 2 enemy)) { throw 'Terminal round counted' }
$stallCase=[pscustomobject]@{ turns=7; enemyAbsorbed=0; allyRoundLoss=@(0,1,0,0,0,0,0)
    absorption=@{ally=@(1,2,3,4,5,6,7);allyTicks=@(0,1,1,1,5,0,0)} }
$stall=Measure-ShieldStall $stallCase ally
if ($stall.start -ne 3 -or $stall.rounds -ne 2 -or $stall.absorbed -ne 7 -or $stall.ticks -ne 2) {
    throw 'Shield stall crossed HP loss, tick-only or terminal rounds'
}
$stallCase.allyRoundLoss[2]=1
if (Measure-ShieldStall $stallCase ally) { throw 'Single shield round treated as sustained stall' }
$lateFight=Fight slime poison 137 win
$lateFight.turns=14
$lateFight | Add-Member NoteProperty enemyAbsorbed 0
$lateFight | Add-Member NoteProperty roundLoss (@(1)*14)
$lateFight | Add-Member NoteProperty allyRoundLoss (@(0)*14)
$lateFight | Add-Member NoteProperty absorption @{ally=(@(5)*14);allyTicks=(@(1)*14);enemy=(@(0)*14);enemyTicks=(@(0)*14)}
$lateFight | Add-Member NoteProperty allyInfinityTurns @(10,11,12,13)
$lateFight | Add-Member NoteProperty enemyInfinityTurns @(10,12,13)
if (Measure-ShieldStall $lateFight ally -DuringInfinity) { throw 'Counted defender grants, gap or terminal round' }
$lateFight.enemyInfinityTurns=@(10,11,12)
$latePanel=@(Measure-StallPanel @($lateFight))
if ($latePanel[0].infinityStalls -ne 1 -or $latePanel[0].infinityWindows -ne '137:11-13' -or
    $latePanel[0].windows -ne '137:1-13' -or $latePanel[1].infinityStalls) { throw 'Incorrect Infinity stall window' }
$stallGame=Fight slime poison 137 loss
$edge=Fight slime poison 10 win
$edge.turns=20
$extended=Fight slime poison 11 win
$extended.turns=22
$extended | Add-Member NoteProperty sequences @{ally=@{19='1:Earlier;';20='1:Heal;';21='1:Attack;'};enemy=@{20='2:Attack;'}}
$longReport=@(Measure-StallPanel @($edge,$extended))
if ($longReport[0].over20 -ne 1 -or $longReport[0].over20Seeds -ne '11' -or
    $longReport[0].movesAfter20 -cne '11:21=1:Heal; 22=1:Attack;' -or
    $longReport[1].movesAfter20 -cne '11:21=2:Attack;') { throw 'Incorrect post-20 action review' }
$loop=[pscustomobject]@{turns=9; sequences=@{ally=@{};enemy=@{}}}
foreach ($i in 0..8) {
    $loop.sequences.ally[$i]=if ($i % 2) { '1:Heal;' } else { '1:Attack;' }
    $loop.sequences.enemy[$i]='2:Attack;'
}
$loop.sequences.ally.Remove(2)
$cycle=Measure-Alternation $loop ally
if ($cycle.start -ne 4 -or $cycle.rounds -ne 6 -or $cycle.pattern -ne '1:Heal; / 1:Attack;' -or
    (Measure-Alternation $loop enemy)) { throw 'Incorrect alternating sequence detection' }
$loop.sequences.ally[8]='0:Attack;'
if (Measure-Alternation $loop ally) { throw 'Actor change ignored in alternating sequence' }
$stallGame.turns=4
$stallGame | Add-Member NoteProperty enemyAbsorbed 30
$stallGame | Add-Member NoteProperty roundLoss @(0,0,1,0)
$stallGame | Add-Member NoteProperty allyRoundLoss @(1,1,1,1)
$stallGame | Add-Member NoteProperty absorption @{ally=@(1,1,1,1);allyTicks=@(0,0,0,0);enemy=@(10,10,10,0);enemyTicks=@(1,2,3,0)}
$stalls=@(Measure-StallPanel @($stallGame,(Fight slime poison 5731 win)))
if ($stalls.Count -ne 2 -or $stalls[0].stalls -ne 0 -or $stalls[0].games -ne 2 -or
    $stalls[1].covered -ne 1 -or $stalls[1].shielded -ne 'poison/peak' -or $stalls[1].controller -ne 'native' -or
    $stalls[1].stallWins -ne 1 -or $stalls[1].windows -ne '137:1-2') { throw 'Wrong stall ownership or coverage' }
if ($swap.games -ne 2 -or $swap.winsGained -ne 1 -or $swap.winsLost -ne 1 -or
    $swap.changes -ne '+137/script,-137/ai' -or $swap.excludedSeeds -ne '5731') {
    throw 'Equal win totals concealed a gear reversal or missing seed'
}
$swaps[2].room = $swaps[3].room = 'MountainPath_B'
$unmatched = Measure-Matchups $swaps | Where-Object kind -eq GearSwap
if ($unmatched.games -ne 0 -or $unmatched.excludedSeeds -ne '137,5731') { throw 'Compared different rooms' }
Reject ($grid + $grid[0]) 'Duplicate'
$grid[0].rivalBuilds = 'other'
Reject $grid 'Missing or mismatched'
$grid[0].rivalBuilds = 'poison/kit'
$grid[0].source = 'other'
Reject $grid 'Use one'
$partial = @(Measure-Matchups $grid[2..11] | Where-Object completeGrid)
if ($partial.Count) { throw 'Unequal seed coverage marked complete' }
$wild = foreach ($seed in 137,5731) {
    foreach ($team in 'charge','slime','poison') {
        $fight = Fight $team '' $seed loss
        $fight.ruleset = 'WildPvE'
        $fight | Add-Member NoteProperty opponents 'fixed'
        $fight
    }
}
foreach ($i in 0..2) {
    $summary = Measure-Matchups $wild | Where-Object kind -eq Encounter
    if ($summary.teams -ne 3 -or $summary.winningTeams -ne $i -or
        $summary.coverage -ne @('No wins','One winning roster observed','Multiple winning rosters')[$i]) {
        throw "Wrong wild variety: $i"
    }
    $wild[$i].outcome = 'win'
}
Reject $wild[1..5] 'Unequal battle seeds'
$wildRng = Measure-Matchups $wild | Where-Object { $_.kind -eq 'Matchup' -and $_.team -eq 'charge' }
if ($wildRng.rivalReview -or $wildRng.winPct -ne 50 -or $wildRng.scriptFlipPct -ne 100 -or $null -ne $wildRng.aiFlipPct -or $wildRng.scriptMedianRounds -ne 3) {
    throw 'Wild seed comparison counted an AI assignment or missed a winner change'
}
$variants = foreach ($style in 'peak','peakguard','peakhybrid') {
    foreach ($row in $wild[0,3]) {
        $copy = $row.PSObject.Copy()
        $copy.variant = $style
        $copy.scriptBuilds = "charge/$style"
        $copy.outcome = if ($style -eq 'peakguard') { 'win' } else { 'loss' }
        $copy
    }
}
$pairs = @(Measure-Matchups $variants | Where-Object kind -eq GearSwap)
if ($pairs.Count -ne 3 -or $pairs[0].winsGained -ne 2 -or $pairs[1].lossesKept -ne 2 -or
    $pairs[2].winsLost -ne 2 -or $pairs[0].changes -ne '+137/script,+5731/script') {
    throw 'Incorrect PvE gear comparison'
}
foreach ($fight in $wild) { $fight.outcome = if ($fight.team -eq 'charge') { 'win' } else { 'loss' } }
$otherRoom = foreach ($fight in $wild) {
    $copy = $fight.PSObject.Copy()
    $copy.room = 'Tower_B'
    $copy
}
$series = Measure-Matchups ($wild + $otherRoom) | Where-Object kind -eq WildSeries
if ($series.onlyWinningTeam -ne 'charge' -or $series.singleWinnerEncounters -ne 2) { throw 'Missed repeated solution' }
$series = Measure-Matchups ($wild + $otherRoom[0,1,3,4]) | Where-Object kind -eq WildSeries
if (!$series -or $series.sameAlternatives -or $series.onlyWinningTeam) { throw 'Ignored missing alternative' }
$otherRoom[1].outcome = 'win'
$series = Measure-Matchups ($wild + $otherRoom) | Where-Object kind -eq WildSeries
if (!$series.sameAlternatives -or $series.onlyWinningTeam) { throw 'Ignored second winning roster' }
$runner = "$PSScriptRoot/test-matchup-grid.ps1"
$shiftPairs = foreach ($name in 'plainage','age','plaincrit','critical') {
    Fight poison $name 137 win
    Fight $name poison 137 loss
}
Reject $shiftPairs 'Shift control changed'
foreach ($fight in $shiftPairs) {
    foreach ($field in 'scriptBuilds','rivalBuilds') {
        $fight.$field = $fight.$field -replace '^plaincrit/', 'plaincritical/' -replace '^plain(.*)/kit$', '$1 Normal Attack / kit' -replace '^(age|critical)/kit$', '$1 Dark Attack / kit'
    }
}
$shiftPairs[0].outcome = 'loss'
$shiftPairs[0] | Add-Member NoteProperty meals 'different'
Reject $shiftPairs 'Shift control changed meals'
$shiftPairs[0].meals = $null
$shiftPairs[0] | Add-Member NoteProperty zeroHp @{ally=@(1);enemy=@(2,3)}
$shiftPairs[0] | Add-Member NoteProperty beforeFall @{ally=0;enemy=3}
$shiftPairs[0] | Add-Member NoteProperty enemyAbsorbed 123
$shiftReport = Measure-Matchups $shiftPairs
$coverage = $shiftReport | Where-Object { $_.kind -eq 'Rival' -and $_.build -eq 'poison/peak' }
$switched = @($shiftReport | Where-Object kind -eq ShiftSwap)
if ($switched[1].unshiftedFirstZero -ne 2 -or $switched[1].unshiftedMovesBeforeZero -ne 3 -or
    $switched[1].unshiftedShieldAbsorbed -ne 123 -or $null -ne $switched[0].unshiftedFirstZero) {
    throw 'Shift report mixed attacker and defender survival'
}
if ($switched.Count -ne 4 -or $switched[1].side -ne 'ai' -or !$switched[1].unshiftedWon -or
    $switched[1].shiftedWon -or $switched[0].unshiftedWon) { throw 'Incorrect shift attribution' }
if ($coverage.opponents -ne 4 -or $coverage.opposingTeams -ne 2) { throw 'Shifts inflated roster diversity' }
$panel = 'charge/peak','slime/peakguard','poison/peakhybrid'
$plan = @(& $runner -Builds $panel -BattleSeeds 137,5731)
if ($plan.Count -ne 12 -or @($plan.fight | Sort-Object -Unique).Count -ne 12 -or
    $plan[1].fight -ne 'slime/peakguard>charge/peak@Control#137') { throw 'Missing reciprocal schedule' }
foreach ($options in @(@{Builds=$panel; Launch=$true},@{Builds=$panel; Regions='Missing'},
    @{Builds=$panel; BattleSeeds=@(137,137)},@{Builds=@('charge/peak','charge/peak')},
    @{Builds=@('charge/peak','slime/campaign')})) {
    try { & $runner @options | Out-Null }
    catch { continue }
    throw 'Unsafe grid accepted'
}
Write-Output 'Matchup checks passed: side swaps, sweeps, splits, incomplete coverage and wild alternatives.'
