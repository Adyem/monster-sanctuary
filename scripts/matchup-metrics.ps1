function Measure-FirstTurn([object[]]$Rows) {
    if (!$Rows.Count) { return }
    if (@($Rows | Where-Object { !$_.rival -or $_.openingRule -cne 'offline-2' -or
            $_.infinityRule -cne 'offline-10' -or $_.outcome -cnotin 'win','loss' }).Count -or
        @($Rows | Group-Object policy).Count -ne 1) {
        throw 'Use corrected Keeper pairs with one response policy.'
    }
    foreach ($pair in (Measure-Matchups $Rows)) {
        if ($pair.kind -ne 'Matchup' -or $pair.build -ge $pair.target) { continue }
        # A team sweeping both seats has no direction in a paired sign test.
        # Keep those seeds in the raw opening win rate, not the sign count.
        $n=$pair.splits
        $wins=$pair.seedCount+$pair.scriptWonBoth-$pair.aiWonBoth
        $p=if ($n) {
            $term=[math]::Pow(0.5,$n)
            $tail=$term
            for ($k=1; $k -le [math]::Min($pair.scriptWonBoth,$pair.aiWonBoth); $k++) {
                $term *= ($n-$k+1)/$k
                $tail += $term
            }
            [math]::Min(1.0,2*$tail)
        }
        $legs=@($Rows | Where-Object {
            $a="$($_.team)/$($_.variant)"
            $b="$($_.rival)/$($_.rivalVariant)"
            ($a -eq $pair.build -and $b -eq $pair.target) -or ($a -eq $pair.target -and $b -eq $pair.build)
        })
        $full=@($legs | Where-Object responders -eq 3)
        $early=@($legs | Where-Object fallsBeforeReply -gt 0)
        [pscustomobject]@{
            teamA=$pair.build; teamB=$pair.target; responsePolicy=$Rows[0].policy
            pairedSeeds=$pair.seedCount; openerWonBoth=$pair.scriptWonBoth; responderWonBoth=$pair.aiWonBoth
            teamAWonBoth=$pair.wonBoth; teamBWonBoth=$pair.lostBoth
            openerWins=$wins; games=$pair.games; openerWinPct=[math]::Round(100*$wins/$pair.games,2)
            informativeSeeds=$n; pairedSignP=$p; seeds=$pair.seeds
            fullReplyGames=$full.Count; openerWinsVsFullReply=@($full | Where-Object outcome -eq win).Count
            earlyFallGames=$early.Count; openerWinsAfterEarlyFall=@($early | Where-Object outcome -eq win).Count
        }
    }
}

function Get-RivalReview([int]$Wins,[int]$SeedCount) {
    # One independent sample includes both controller assignments.
    if ($SeedCount -lt 8) { return 'collect' }
    $games=2*$SeedCount
    $minority=[math]::Min($Wins,$games-$Wins)
    if (5*$minority -ge 2*$games) { return 'within' }
    if (5*$minority -le $games) { return 'investigate' }
    'watch'
}

function Get-PoisonFocusSeat($States,[int]$Decision) {
    $options=foreach ($seat in 0..2) {
        $state=$States["$Decision/enemy/$seat"]
        if (!$state) { throw "Missing target state at decision $Decision" }
        if ($state.hp -le 0) { continue }
        $poison=if ($state.effects -cmatch '(?:^| )debuff\.Poison=(\d+)(?: |$)') { [int]$Matches[1] } else { 0 }
        [pscustomobject]@{seat=$seat; poison=$poison; pool=$state.hp+$state.shield}
    }
    $best=$options | Sort-Object @{Expression='poison';Descending=$true},pool,seat | Select-Object -First 1
    if ($null -eq $best) { throw "Missing live Poison target at decision $Decision" }
    $best.seat
}

function Measure-PressureWindow($Fight, [int]$Rounds, [string]$Victim) {
    if ($Rounds -lt 1 -or $Rounds -ge [int]$Fight.turns -or $null -eq $Fight.enemyAbsorbed) { return }
    $loss = if ($Victim -eq 'enemy') { $Fight.roundLoss } else { $Fight.allyRoundLoss }
    $ticks = if ($Victim -eq 'enemy') { $Fight.roundTicks } else { $Fight.allyRoundTicks }
    $total = $periodic = 0
    for ($i=0; $i -lt $Rounds; $i++) {
        $total += $loss[$i] + $Fight.absorption[$Victim][$i]
        $periodic += $ticks[$i] + $Fight.absorption[$Victim+'Ticks'][$i]
    }
    [pscustomobject]@{total=$total; periodic=$periodic}
}

function Measure-OpeningLines([object[]]$Rows) {
    foreach ($line in ($Rows | Group-Object team,variant,rival,rivalVariant,openingMoves,openingTargets,responseMoves,responseTargets,replyOverrides,fallsBeforeReply -CaseSensitive)) {
        $games = $line.Group
        $first = $games[0]
        if (!$first.openingMoves) { throw 'Missing scripted opening moves' }
        [pscustomobject]@{
            opener="$($first.team)/$($first.variant)"
            policy=$first.policy
            defender="$($first.rival)/$($first.rivalVariant)"
            opening=$first.openingMoves
            openingTargets=$first.openingTargets
            poisonRankedTargets=($games.poisonRankedTargets -join ',')
            reply=if ($first.responseMoves) { $first.responseMoves } else { 'No round-one action' }
            overrides=$first.replyOverrides
            zeroHpBeforeReply=$first.fallsBeforeReply
            tickFallsBeforeReply=($games.preReplyTickFalls -join ',')
            finishWindows=($games.preReplyFinishes -join ',')
            hpLostBeforeReply=($games.preReplyLoss -join ',')
            tickLossBeforeReply=($games.preReplyTicks -join ',')
            targets=if ($first.responseTargets) { $first.responseTargets } elseif ($first.responseMoves) { 'unknown' }
            games=$games.Count
            wins=@($games | Where-Object outcome -eq win).Count
            rounds=($games.turns -join ',')
            seeds=($games.battleSeed -join ',')
        }
    }
}

function Measure-RivalOpenings([object[]]$Rows) {
    # Input: reciprocal rows already validated by compare-battles -RegressionRows.
    foreach ($pair in ($Rows | Group-Object team,variant,rival,rivalVariant)) {
        $games = $pair.Group
        $r = $games[0]
        $won = @($games | Where-Object outcome -eq win)
        $infinity=@($games | Where-Object infinityRule -eq 'offline-10')
        $late=@($infinity | Where-Object { $_.allyInfinityPeak -gt 0 -or $_.enemyInfinityPeak -gt 0 })
        # A team setup move with no subsequent action deserves review even
        # when the policy agreed with the native proposal.
        $lastBuff=@($games | Where-Object {
            $_.rival -eq 'slime' -and $_.fallsBeforeReply -ge 2 -and $_.rivalActions -eq 1 -and
            $_.responseMoves -ceq '1 SorceryChannel3' -and $_.outcome -eq 'win'
        })
        [pscustomobject]@{
            opener="$($r.team)/$($r.variant)"
            policy=$r.policy
            defender="$($r.rival)/$($r.rivalVariant)"
            games=$games.Count
            openerWins=$won.Count
            infinityCovered=$infinity.Count
            infinityGames=$late.Count
            infinityOpenerWins=@($late | Where-Object outcome -eq win).Count
            infinitySeeds=$late.battleSeed -join ','
            winsRoundOne=@($won | Where-Object turns -eq 1).Count
            noReplyWins=@($won | Where-Object rivalActions -eq 0).Count
            zeroResponders=@($games | Where-Object responders -eq 0).Count
            oneResponder=@($games | Where-Object responders -eq 1).Count
            oneResponderOverrides=@($games | Where-Object { $_.responders -eq 1 -and $_.replyOverrides }).Count
            lastBuffSeeds=($lastBuff.battleSeed -join ',')
            forcedLastBuffSeeds=(($lastBuff | Where-Object replyOverrides).battleSeed -join ',')
            meanResponders=[math]::Round(($games | Measure-Object responders -Average).Average,2)
            fallBeforeReply=@($games | Where-Object { $_.beforeFall.enemy -eq 0 }).Count
            fullHpFalls=($games | Measure-Object openingFullHpFalls -Sum).Sum
            fallsBeforeReply=($games | Measure-Object fallsBeforeReply -Sum).Sum
            tickFallsBeforeReply=($games | Measure-Object preReplyTickFalls -Sum).Sum
            hpLostBeforeReply=($games | Measure-Object preReplyLoss -Sum).Sum
            tickLossBeforeReply=($games | Measure-Object preReplyTicks -Sum).Sum
            seeds=($games.battleSeed -join ',')
        }
    }
}

function Get-WinMatrix([object[]]$Rows, [string[]]$Schedule) {
    if ((!$Rows.Count -and !$Schedule) -or ($Rows.Count -and $Rows[0].ruleset -ne 'KeeperScaledRival') -or
        ($Rows | Where-Object { $_.outcome -cnotin 'win','loss' })) {
        throw 'Win matrix requires completed rival fights.'
    }
    # Measure-Matchups already includes the reverse assignment in each cell.
    $pairs = @(if ($Rows.Count) { Measure-Matchups $Rows | Where-Object kind -eq Matchup })
    $names = if ($Schedule) { $Schedule } else { $pairs.build | Sort-Object -Unique }
    foreach ($name in $names) {
        $line = [ordered]@{Build=$name; Policy=if ($Rows.Count) { $Rows[0].policy } else { 'pending' }}
        foreach ($other in $names) {
            $cell = $pairs | Where-Object { $_.build -eq $name -and $_.target -eq $other }
            $line[$other] = if ($name -eq $other) { 'x' }
                elseif (!$cell) { '-' }
                else { "$($cell.wins)-$($cell.games - $cell.wins)" }
        }
        [pscustomobject]$line
    }
}

function Measure-ShieldStall($Fight, [string]$Victim, [switch]$DuringInfinity) {
    if ($null -eq $Fight.enemyAbsorbed) { return }
    $attacker=if ($Victim -eq 'enemy') { 'ally' } else { 'enemy' }
    $granted=$Fight."${attacker}InfinityTurns"
    $loss=if ($Victim -eq 'enemy') { $Fight.roundLoss } else { $Fight.allyRoundLoss }
    $length=$best=$absorbed=$ticks=0
    # Only complete rounds with some non-periodic pressure. Ignore cleanup ticks.
    for ($i=0; $i -lt [int]$Fight.turns-1; $i++) {
        $amount=$Fight.absorption[$Victim][$i]
        $periodic=$Fight.absorption[$Victim+'Ticks'][$i]
        if ($loss[$i] -gt 0 -or $amount -le $periodic -or ($DuringInfinity -and $i -notin $granted)) {
            $length=$absorbed=$ticks=0
            continue
        }
        $length++
        $absorbed+=$amount
        $ticks+=$periodic
        if ($length -gt $best) {
            $best=$length
            $window=[pscustomobject]@{start=$i+2-$length; rounds=$length; absorbed=$absorbed; ticks=$ticks}
        }
    }
    if ($best -ge 2) { $window }
}

function Measure-Alternation($Fight,[string]$Side) {
    if (!$Fight.sequences) { return }
    $moves=$Fight.sequences[$Side]
    $length=$best=0
    for ($i=0; $i -lt [int]$Fight.turns; $i++) {
        $current=$moves[$i]
        $previous=$moves[($i-1)]
        if (!$current -or !$previous -or $current -ceq $previous) { $length=0; continue }
        if ($length -and $current -ceq $moves[($i-2)]) { $length++ } else { $length=2 }
        if ($length -ge 6 -and $length -gt $best) {
            $best=$length
            $start=$i-$length+1
            $pattern="$($moves[$start]) / $($moves[($start+1)])"
        }
    }
    if ($best) { [pscustomobject]@{start=$start+1; rounds=$best; pattern=$pattern} }
}

function Measure-StallPanel([object[]]$Rows) {
    # Distinguish the shielded side and the controller. Never pool reciprocal games as independent seeds.
    foreach ($pair in ($Rows | Group-Object team,variant,rival,rivalVariant)) {
        $games=$pair.Group
        $first=$games[0]
        foreach ($side in 'ally','enemy') {
            $opener=$side -eq 'ally'
            $covered=@($games | Where-Object { $null -ne $_.enemyAbsorbed })
            $longGames=@($games | Where-Object { [int]$_.turns -gt 20 })
            $lateActions=foreach ($game in $longGames) {
                if (!$game.sequences) { continue }
                $moves=for ($i=20; $i -lt [int]$game.turns; $i++) {
                    if ($game.sequences[$side][$i]) { "$($i+1)=$($game.sequences[$side][$i])" }
                }
                "$($game.battleSeed):$($moves -join ' ')"
            }
            $lateWindows=@(foreach ($game in $covered) {
                $late=Measure-ShieldStall $game $side -DuringInfinity
                if ($late) { "$($game.battleSeed):$($late.start)-$($late.start+$late.rounds-1)" }
            })
            $patterns=foreach ($game in $games) {
                $cycle=Measure-Alternation $game $side
                if ($cycle) { "$($game.battleSeed):$($cycle.start)-$($cycle.start+$cycle.rounds-1) $($cycle.pattern)" }
            }
            $windows=@(foreach ($game in $covered) {
                $stall=Measure-ShieldStall $game $side
                if ($stall) {
                    [pscustomobject]@{ seed=$game.battleSeed; rounds=$stall.rounds
                        won=($game.outcome -eq 'win') -eq $opener
                        window="$($game.battleSeed):$($stall.start)-$($stall.start+$stall.rounds-1)" }
                }
            })
            [pscustomobject]@{
                shielded=if ($opener) { "$($first.team)/$($first.variant)" } else { "$($first.rival)/$($first.rivalVariant)" }
                opponent=if ($opener) { "$($first.rival)/$($first.rivalVariant)" } else { "$($first.team)/$($first.variant)" }
                controller=if ($opener) { 'script' } else { $first.policy }
                games=$games.Count; covered=$covered.Count; stalls=$windows.Count
                stallWins=@($windows | Where-Object won).Count
                longest=($windows | Measure-Object rounds -Maximum).Maximum
                windows=($windows.window -join ';')
                infinityStalls=$lateWindows.Count
                infinityWindows=$lateWindows -join ';'
                over20=$longGames.Count
                over20Seeds=$longGames.battleSeed -join ','
                movesAfter20=$lateActions -join ' | '
                alternatingLines=$patterns -join ' | '
            }
        }
    }
}

function Measure-FightMechanics($Rows) {
    foreach ($r in $Rows) {
        foreach ($side in 'ally','enemy') {
            $effects = foreach ($group in ($r.samples | Where-Object side -eq $side | Group-Object effect)) {
                "$($group.Name)=$(($group.Group | Measure-Object stacks -Maximum).Maximum)"
            }
            $ticks = $r.tickKinds[$side]
            $stall = Measure-ShieldStall $r $side
            [pscustomobject]@{
                team=$r.team; variant=$r.variant; rival=$r.rival; rivalVariant=$r.rivalVariant
                room=$r.room; seed=$r.seed; battleSeed=$r.battleSeed; side=$side
                firstZeroRound=$r.zeroHp[$side] | Select-Object -First 1
                movesBeforeZero=$r.beforeFall[$side]
                sampledPeakStacks=$effects -join '; '
                periodicHpLoss=($ticks.Keys | Sort-Object | ForEach-Object { "$_=$($ticks[$_])" }) -join '; '
                shieldAbsorbed=$r."${side}Absorbed"
                infinityRule=$r.infinityRule; infinityPeak=$r."${side}InfinityPeak"
                shieldStallStart=$stall.start; shieldStallRounds=$stall.rounds
                stallAbsorbed=$stall.absorbed; stallPeriodic=$stall.ticks
                criticalHits=if ($side -eq 'ally') { @($r.hitEvents | Where-Object critical -eq 1).Count }
            }
        }
    }
}

# Consume only the verified whole-fight rows from compare-battles.ps1.
function Measure-Matchups([object[]]$Rows) {
    function RosterName($team) {
        switch ($team) {
            'plainage' { 'age' }
            'plaincrit' { 'critical' }
            default { $team }
        }
    }
    if (!$Rows.Count -or @($Rows | Group-Object ruleset,source,seed).Count -ne 1 -or
        $Rows[0].ruleset -notin 'WildPvE','KeeperScaledRival') {
        throw 'Use one practice source, gear seed and wild or Keeper-scaled ruleset.'
    }
    $wild = $Rows[0].ruleset -eq 'WildPvE'
    $styles = 'peak','peakguard','peakhybrid'
    $byFight = @{}
    $skills = @{}
    $loadouts = @{}
    $cells = foreach ($r in $Rows) {
        $build = "$($r.team)/$($r.variant)"
        $target = if ($wild) { "$($r.room):$($r.opponents)" } else { "$($r.rival)/$($r.rivalVariant)" }
        if ($r.variant -notin $styles -or (!$wild -and ($r.rivalVariant -notin $styles -or $target -eq $build))) {
            throw 'Supply distinct finished builds, not a mirror or campaign loadout.'
        }
        if (!$r.scriptSkills -or ($skills.ContainsKey($r.team) -and $skills[$r.team] -cne $r.scriptSkills) -or
            ($loadouts.ContainsKey($build) -and $loadouts[$build] -cne $r.scriptBuilds)) {
            throw "Changed trained actions or gear: $build"
        }
        $skills[$r.team] = $r.scriptSkills
        $loadouts[$build] = $r.scriptBuilds
        $id = "$build>$target#$($r.battleSeed)"
        if ($byFight.ContainsKey($id)) { throw "Duplicate fight: $id" }
        $byFight[$id] = $r
        [pscustomobject]@{ build=$build; team=$r.team; target=$target; battle=$r.battleSeed; fight=$r }
    }

    # Count both assignments separately. A scripted win and an AI loss
    # are a split, not evidence that the composition counters its opponent.
    $detail = foreach ($group in ($cells | Group-Object build,target)) {
        $first = $group.Group[0]
        $scriptWins = $aiWins = $sweeps = $swept = 0
        $scriptSplits = $aiSplits = $unansweredWins = $unansweredLosses = 0
        $responding = $opposing = 0
        foreach ($cell in $group.Group) {
            $r = $cell.fight
            $won = $r.outcome -eq 'win'
            if ($won) { $scriptWins++ }
            if ($wild) { continue }
            $reverse = $byFight["$($cell.target)>$($cell.build)#$($cell.battle)"]
            if (!$reverse -or $reverse.room -cne $r.room -or
                $reverse.scriptBuilds -cne $r.rivalBuilds -or $reverse.rivalBuilds -cne $r.scriptBuilds) {
                throw "Missing or mismatched reverse fight: $($cell.build) vs $($cell.target), seed $($cell.battle)"
            }
            $aiWon = $reverse.outcome -eq 'loss'
            # A turn marker does not prove a move occurred. Count distinct
            # first-round actors separately from whole-fight nonresponse.
            foreach ($fight in $r,$reverse) {
                if ($null -eq $fight.responders -or $null -eq $fight.rivalActions -or
                    $fight.responders -notin 0,1,2,3 -or $fight.rivalActions -lt $fight.responders) {
                    throw 'Missing or inconsistent defender action evidence.'
                }
            }
            $opposing += $r.responders
            $responding += $reverse.responders
            if ($won -and !$r.rivalActions) { $unansweredWins++ }
            if (!$aiWon -and !$reverse.rivalActions) { $unansweredLosses++ }
            if ($won -and !$aiWon) { $scriptSplits++ }
            if (!$won -and $aiWon) { $aiSplits++ }
            if ($aiWon) { $aiWins++ }
            if ($won -and $aiWon) { $sweeps++ }
            if (!$won -and !$aiWon) { $swept++ }
        }
        $count = $group.Count
        $games = if ($wild) { $count } else { 2 * $count }
        # Compare different seeds within the same controller assignment.
        # Each winning seed pairs with every losing seed exactly once.
        $fixedRoom = @($group.Group | ForEach-Object { $_.fight.room } | Sort-Object -Unique).Count -eq 1
        $pairs = if ($fixedRoom) { $count * ($count - 1) / 2 } else { 0 }
        $scriptChanges = $scriptWins * ($count - $scriptWins)
        $aiChanges = $aiWins * ($count - $aiWins)
        $lengths = @($group.Group | ForEach-Object { [int]$_.fight.turns } | Sort-Object)
        [pscustomobject]@{
            kind='Matchup'; rules=$Rows[0].ruleset; build=$first.build; team=$first.team; target=$first.target
            seedCount=$count
            scriptFlipPct=if ($pairs) { [math]::Round(100 * $scriptChanges / $pairs, 2) }
            aiFlipPct=if (!$wild -and $pairs) { [math]::Round(100 * $aiChanges / $pairs, 2) }
            scriptMinRounds=$lengths[0]
            scriptMedianRounds=($lengths[($count - 1) -shr 1] + $lengths[$count -shr 1]) / 2
            scriptMaxRounds=$lengths[-1]
            seeds=(($group.Group.battle | Sort-Object) -join ',')
            games=$games; wins=$scriptWins+$aiWins; scriptWins=$scriptWins
            winPct=[math]::Round(100*($scriptWins+$aiWins)/$games,2)
            rivalReview=if (!$wild) { Get-RivalReview ($scriptWins+$aiWins) $count }
            aiWins=if (!$wild) { $aiWins }
            wonBoth=if (!$wild) { $sweeps }
            lostBoth=if (!$wild) { $swept }
            splits=if (!$wild) { $count-$sweeps-$swept }
            scriptWonBoth=if (!$wild) { $scriptSplits }
            aiWonBoth=if (!$wild) { $aiSplits }
            unansweredWins=if (!$wild) { $unansweredWins }
            unansweredLosses=if (!$wild) { $unansweredLosses }
            meanOwnResponders=if (!$wild) { [math]::Round($responding / $count, 2) }
            meanOpposingResponders=if (!$wild) { [math]::Round($opposing / $count, 2) }
        }
    }

    $summary = if ($wild) {
        foreach ($group in ($detail | Group-Object target)) {
            if (@($group.Group.seeds | Sort-Object -Unique).Count -ne 1) {
                throw "Unequal battle seeds: $($group.Name)"
            }
            $teams = @($group.Group.team | ForEach-Object { RosterName $_ } | Sort-Object -Unique)
            $wins = @($group.Group | Where-Object wins -gt 0)
            $winningTeams = @($wins | ForEach-Object { RosterName $_.team } | Sort-Object -Unique)
            [pscustomobject]@{
                kind='Encounter'; rules='WildPvE'; target=$group.Name; seeds=$group.Group[0].seeds
                teams=$teams.Count; winningTeams=$winningTeams.Count; winners=($winningTeams -join ',')
                builds=$group.Count; winningBuilds=$wins.Count
                coverage=if ($teams.Count -lt 2) { 'Single roster tested' }
                    elseif (!$wins.Count) { 'No wins' }
                    elseif ($winningTeams.Count -eq 1) { 'One winning roster observed' }
                    else { 'Multiple winning rosters' }
            }
        }
    } else {
        $complete = @($detail.seeds | Sort-Object -Unique).Count -eq 1 -and
            $detail.Count -eq $loadouts.Count * ($loadouts.Count - 1)
        foreach ($group in ($detail | Group-Object build)) {
            $sweeps = @($group.Group | Where-Object { $_.wins -eq $_.games })
            $counters = @($group.Group | Where-Object { $_.wins -eq 0 })
            [pscustomobject]@{
                kind='Rival'; rules='KeeperScaledRival'; build=$group.Name; opponents=$group.Count
                opposingTeams=@($group.Group | ForEach-Object { RosterName ($_.target.Split('/')[0]) } |
                    Where-Object { $_ -ne (RosterName $group.Group[0].team) } | Sort-Object -Unique).Count
                completeGrid=$complete
                swept=($sweeps.target -join ','); sweptBy=($counters.target -join ',')
                wins=($group.Group | Measure-Object wins -Sum).Sum
                games=($group.Group | Measure-Object games -Sum).Sum
            }
        }
    }
    $detail
    $summary
    # Compare against a common opponent, never the shift mirror itself.
    # Profiles and reciprocal captures have already been checked above.
    foreach ($cell in $cells) {
        $original = RosterName $cell.team
        if ($original -eq $cell.team -or (!$wild -and (RosterName $cell.fight.rival) -eq $original)) { continue }
        $base = "$original/$($cell.fight.variant)"
        $target = $cell.target
        $seed = $cell.battle
        $a = $byFight["$base>$target#$seed"]
        $b = $cell.fight
        if (!$a) { continue }
        $shiftPattern = ' (Light|Dark|Normal) (?=\S+ / )'
        if ($a.room -cne $b.room -or
            ($a.scriptBuilds -creplace $shiftPattern,' ') -cne ($b.scriptBuilds -creplace $shiftPattern,' ')) {
            throw "Shift control changed room, actions or gear: $base vs $($cell.build)"
        }
        $sides = if ($wild) { 'script' } else { 'script','ai' }
        foreach ($side in $sides) {
            $before = $a
            $after = $b
            $victory = 'win'
            if ($side -eq 'ai') {
                $before = $byFight["$target>$base#$seed"]
                $after = $byFight["$target>$($cell.build)#$seed"]
                $victory = 'loss'
            }
            if ($before.meals -cne $after.meals) { throw "Shift control changed meals: $base vs $($cell.build)" }
            $party = if ($side -eq 'ai') { 'enemy' } else { 'ally' }
            [pscustomobject]@{
                kind='ShiftSwap'; rules=$b.ruleset; baseline=$base; replacement=$cell.build
                target=$target; battleSeed=$seed; side=$side
                shiftedWon=$before.outcome -eq $victory; unshiftedWon=$after.outcome -eq $victory
                shiftedRounds=$before.turns; unshiftedRounds=$after.turns
                shiftedResponders=if ($side -eq 'ai') { $before.responders }
                unshiftedResponders=if ($side -eq 'ai') { $after.responders }
                shiftedFirstZero=if ($before.zeroHp) { $before.zeroHp[$party] | Select-Object -First 1 }
                unshiftedFirstZero=if ($after.zeroHp) { $after.zeroHp[$party] | Select-Object -First 1 }
                shiftedMovesBeforeZero=if ($before.beforeFall) { $before.beforeFall[$party] }
                unshiftedMovesBeforeZero=if ($after.beforeFall) { $after.beforeFall[$party] }
                shiftedShieldAbsorbed=$before."${party}Absorbed"
                unshiftedShieldAbsorbed=$after."${party}Absorbed"
            }
        }
    }
    # Hold the roster, opponent, room, seed and controller side constant.
    # Mirrors are useful for other questions, but not a common external opponent.
    $external = @($cells | Where-Object { $wild -or $_.fight.rival -ne $_.team })
    foreach ($group in ($external | Group-Object team,target)) {
        $first = $group.Group[0]
        $team = $first.team
        $target = $first.target
        $variants = @($styles | Where-Object { $loadouts.ContainsKey("$team/$_") })
        for ($i=0; $i -lt $variants.Count; $i++) {
            for ($j=$i+1; $j -lt $variants.Count; $j++) {
                $base = "$team/$($variants[$i])"
                $swap = "$team/$($variants[$j])"
                $gained = $lost = $kept = $failed = 0
                $windows = @()
                $changes = @()
                $matched = @()
                $missing = @()
                $seeds = @($group.Group | Where-Object { $_.build -in $base,$swap } |
                    ForEach-Object battle | Sort-Object -Unique)
                if (!$seeds.Count) { continue }
                foreach ($seed in $seeds) {
                    $a = $byFight["$base>$target#$seed"]
                    $b = $byFight["$swap>$target#$seed"]
                    if (!$a -or !$b -or $a.room -cne $b.room) {
                        $missing += $seed
                        continue
                    }
                    $matched += $seed
                    $sides = if ($wild) { 'script' } else { 'script','ai' }
                    foreach ($side in $sides) {
                        if ($side -eq 'script') {
                            $old,$new,$victim = $a,$b,'enemy'
                            $before = $a.outcome -eq 'win'
                            $after = $b.outcome -eq 'win'
                        } else {
                            $old,$new,$victim = $byFight["$target>$base#$seed"],$byFight["$target>$swap#$seed"],'ally'
                            $before = $old.outcome -eq 'loss'
                            $after = $new.outcome -eq 'loss'
                        }
                        $rounds = [math]::Min([int]$old.turns,[int]$new.turns) - 1
                        $left = Measure-PressureWindow $old $rounds $victim
                        $right = Measure-PressureWindow $new $rounds $victim
                        if ($left -and $right) {
                            $windows += [pscustomobject]@{
                                seed=$seed; side=$side; rounds=$rounds
                                before=$left.total; after=$right.total
                                beforeTicks=$left.periodic; afterTicks=$right.periodic
                                changePct=if ($left.total) { [math]::Round(100*($right.total/$left.total-1),1) }
                            }
                        }
                        if ($before -and $after) { $kept++ }
                        elseif (!$before -and !$after) { $failed++ }
                        elseif ($after) { $gained++; $changes += "+$seed/$side" }
                        else { $lost++; $changes += "-$seed/$side" }
                    }
                }
                [pscustomobject]@{
                    kind='GearSwap'; rules=$Rows[0].ruleset; team=$team; target=$target
                    baseline=$base; replacement=$swap; seeds=($matched -join ',')
                    excludedSeeds=($missing -join ','); games=$kept+$failed+$gained+$lost
                    winsKept=$kept; lossesKept=$failed; winsGained=$gained; winsLost=$lost
                    changes=($changes -join ',')
                    pressureWindows=$windows
                }
            }
        }
    }
    if ($wild -and @($summary).Count -gt 1) {
        # A recurring winner is only meaningful if the alternatives were
        # actually tried everywhere. Different rooms can use different seeds.
        $panels = @($detail | Group-Object target | ForEach-Object {
            ($_.Group.build | Sort-Object) -join ','
        } | Sort-Object -Unique)
        $comparable = $panels.Count -eq 1 -and $summary[0].teams -gt 1
        $single = @($summary | Where-Object winningTeams -eq 1)
        $only = @($single | ForEach-Object winners | Sort-Object -Unique)
        [pscustomobject]@{
            kind='WildSeries'; rules='WildPvE'; encounters=$summary.Count
            sameAlternatives=$comparable; singleWinnerEncounters=$single.Count
            onlyWinningTeam=if ($comparable -and $single.Count -eq $summary.Count -and $only.Count -eq 1) { $only[0] }
        }
    }
}
