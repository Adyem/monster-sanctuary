$guardStyles = @('guard8','guard9','guard10','fortified')
$tankStyles = @('defense','mixed','bulwark','bastion') + $guardStyles

function Get-TrialCost($before, $after) {
    if ($before -gt 0 -and $null -ne $after) { [math]::Round(100 * (1 - $after / $before), 1) }
}

function Get-EnemyPressure($row) {
    # Older captures have no shield telemetry. Missing is not zero.
    if ($null -ne $row.sharedEnemyAbsorbed) {
        [long]$row.sharedEnemyLoss + [long]$row.sharedEnemyAbsorbed
    }
}

function Get-TickPressure($row) {
    if ($null -ne $row.sharedEnemyTickAbsorbed -and $null -ne $row.sharedEnemyAbsorbed) {
        [long]$row.sharedEnemyTicks + [long]$row.sharedEnemyTickAbsorbed
    }
}

function Compare-TankStyles($Rows) {
    foreach ($group in ($Rows | Group-Object team,seed,battleSeed,region)) {
        $peak = $group.Group.variant -contains 'peak'
        $reference = if ($peak) { 'peak' } else { 'offense' }
        $attack = @($group.Group | Where-Object variant -eq $reference)
        $tanks = if ($peak) { @($group.Group | Where-Object variant -in 'peakguard','peakhybrid') }
            else { @($group.Group | Where-Object variant -in $tankStyles) }
        if ($attack.Count -ne 1 -or !$tanks.Count -or !$attack[0].sharedRounds) {
            throw "Need both styles and a complete round: $($group.Name)"
        }
        $attack = $attack[0]
        $attackPressure = Get-EnemyPressure $attack
        $attackTicks = Get-TickPressure $attack
        $defense = $tanks | Where-Object variant -eq defense
        $bulwark = $tanks | Where-Object variant -eq bulwark
        foreach ($tank in $tanks) {
            if ($tank.sharedRounds -ne $attack.sharedRounds) { throw 'Unequal observation windows' }
            $physical = $tank.physicalEhp / $attack.physicalEhp
            $magical = $tank.magicalEhp / $attack.magicalEhp
            $tankPressure = Get-EnemyPressure $tank
            $tankTicks = Get-TickPressure $tank
            $damage = if ($attack.sharedEnemyLoss -gt 0) { $tank.sharedEnemyLoss / $attack.sharedEnemyLoss }
            $baselineNonTick = $attack.sharedEnemyLoss - $attack.sharedEnemyTicks
            $nonTick = $tank.sharedEnemyLoss - $tank.sharedEnemyTicks
            $control = if ($tank.variant -in $guardStyles) { $defense }
                elseif ($tank.variant -eq 'bastion') { $bulwark }
            if ($control -and $tank.keeperScale) {
                if ($tank.scriptBuilds -cne $control.scriptBuilds) {
                    throw "Marks comparison changed gear or skills: $($tank.variant)"
                }
                foreach ($seat in 0..2) {
                    $key = "ally/$seat"
                    $factor = $tank.beforeScale[$key] / $control.beforeScale[$key]
                    if ([math]::Abs($factor - 0.64) -gt 0.00001) {
                        throw "Wrong mark factor: $($tank.variant) / seat $seat"
                    }
                }
            }
            $markCost = Get-TrialCost $control.sharedEnemyLoss $tank.sharedEnemyLoss
            [pscustomobject]@{
                team=$attack.team; seed=$attack.seed; battleSeed=$attack.battleSeed; region=$attack.region
                variant=$tank.variant; rival=$attack.rival; rivalVariant=$attack.rivalVariant; rounds=$attack.sharedRounds
                physicalGainPct=[math]::Round(100 * ($physical - 1), 1)
                magicalGainPct=[math]::Round(100 * ($magical - 1), 1)
                damageCostPct=Get-TrialCost $attack.sharedEnemyLoss $tank.sharedEnemyLoss
                reference=$reference
                ruleset=$attack.ruleset
                offensePressure=$attackPressure
                tankPressure=$tankPressure
                pressureCostPct=Get-TrialCost $attackPressure $tankPressure
                offenseTickPressure=$attackTicks
                tankTickPressure=$tankTicks
                tickPressureCostPct=Get-TrialCost $attackTicks $tankTicks
                nonTickPressureCostPct=if ($null -ne $attackTicks -and $null -ne $tankTicks) {
                    Get-TrialCost ($attackPressure - $attackTicks) ($tankPressure - $tankTicks)
                }
                enemyAbsorbedDelta=if ($null -ne $attackPressure -and $null -ne $tankPressure) {
                    $tank.sharedEnemyAbsorbed - $attack.sharedEnemyAbsorbed
                }
                nonTickCostPct=if ($baselineNonTick -gt 0) {
                    [math]::Round(100 * (1 - $nonTick / $baselineNonTick), 1)
                }
                tickDelta=$tank.sharedEnemyTicks - $attack.sharedEnemyTicks
                costVsDefensePct=if ($tank.variant -in $guardStyles) { $markCost }
                costVsBulwarkPct=if ($tank.variant -eq 'bastion') { $markCost }
                unmarkedControl=$control.variant
                markPressureCostPct=Get-TrialCost (Get-EnemyPressure $control) $tankPressure
                markTickCostPct=Get-TrialCost $control.sharedEnemyTicks $tank.sharedEnemyTicks
                markNonTickCostPct=Get-TrialCost ($control.sharedEnemyLoss - $control.sharedEnemyTicks) $nonTick
                markShieldCostPct=Get-TrialCost $control.sharedShielding $tank.sharedShielding
                markHealingCostPct=Get-TrialCost $control.sharedHealing $tank.sharedHealing
                healingDelta=$tank.sharedHealing - $attack.sharedHealing
                shieldingDelta=$tank.sharedShielding - $attack.sharedShielding
                physicalInRange=if ($tank.variant -ne 'peakhybrid') { $physical -ge 1.90 -and $physical -le 2 }
                magicalInRange=if ($tank.variant -ne 'peakhybrid') { $magical -ge 1.90 -and $magical -le 2 }
                damageInRange=if ($tank.variant -ne 'peakhybrid' -and $null -ne $damage) { $damage -ge 0.60 -and $damage -le 0.70 }
            }
        }
    }
}

function Measure-DefenseTradeoffs($Rows) {
    $controls = $Rows | Where-Object { $_.level -eq 42 -and $_.variant -in 'offense','balanced','defense','bulwark' }
    foreach ($group in ($controls | Group-Object team,slot,seed)) {
        $outfits = @{}
        foreach ($row in $group.Group) { $outfits.Add($row.variant, $row) }
        if ($outfits.Count -ne 4) { throw "Missing comparison for $($group.Name)" }
        $d = $outfits.defense
        foreach ($other in 'offense','balanced','bulwark') {
            $p = [int]$d.physicalEhp - [int]$outfits[$other].physicalEhp
            $m = [int]$d.magicalEhp - [int]$outfits[$other].magicalEhp
            [pscustomobject]@{
                team=$d.team; slot=$d.slot; species=$d.species; seed=$d.seed; reference=$other
                physicalDelta=$p; magicalDelta=$m
                floorDelta=[math]::Min([int]$d.physicalEhp,[int]$d.magicalEhp) -
                    [math]::Min([int]$outfits[$other].physicalEhp,[int]$outfits[$other].magicalEhp)
                weakerBoth=($p -lt 0 -and $m -lt 0)
                strongerBoth=($p -gt 0 -and $m -gt 0)
                split=($p -lt 0 -and $m -gt 0 -or $p -gt 0 -and $m -lt 0)
            }
        }
    }
}

function Measure-GuardSelection($Rows) {
    # Choose only between measured outfits. Never use the offense baseline or
    # the desired gain to pick an outfit. Ties keep the defense selection.
    $teams = $Rows | Where-Object { $_.level -eq 42 -and $_.variant -in 'offense','defense','balanced','fortified','bulwark','bastion' } |
        Group-Object team,seed
    foreach ($team in $teams) {
        $slots = @($team.Group | Group-Object slot)
        if ($slots.Count -ne 3) { throw "Incomplete lineup: $($team.Name)" }
        $p = 0; $m = 0; $chosen = @()
        foreach ($slot in $slots) {
            $items = @{}
            foreach ($row in $slot.Group) { $items.Add($row.variant, $row) }
            if ($items.Count -ne 6) { throw "Incomplete controls: $($slot.Name)" }
            $p += [int]$items.offense.physicalEhp
            $m += [int]$items.offense.magicalEhp
            $d = $items.defense
            $b = $items.balanced
            if ([math]::Min([int]$b.physicalEhp,[int]$b.magicalEhp) -gt
                [math]::Min([int]$d.physicalEhp,[int]$d.magicalEhp)) { $chosen += $b }
            else { $chosen += $d }
        }
        foreach ($policy in 'defense','balanced','weakerSide','bulwark') {
            $outfit = if ($policy -eq 'weakerSide') { $chosen } else { $team.Group | Where-Object variant -eq $policy }
            $phys = ($outfit | Measure-Object physicalEhp -Sum).Sum / $p
            $magic = ($outfit | Measure-Object magicalEhp -Sum).Sum / $m
            # A common health multiplier must satisfy both target intervals.
            $floor = 1.90 / [math]::Min($phys,$magic)
            $ceiling = 2.00 / [math]::Max($phys,$magic)
            $factor = 1.48
            $errorHp = 0
            $control = switch ($policy) { defense { 'fortified' } bulwark { 'bastion' } }
            $actualInRange = $null
            if ($control) {
                $marked = $team.Group | Where-Object variant -eq $control
                foreach ($kind in 'physicalEhp','magicalEhp') {
                    $actual = ($marked | Measure-Object $kind -Sum).Sum
                    $estimated = $factor * ($outfit | Measure-Object $kind -Sum).Sum
                    $errorHp = [math]::Max($errorHp,[math]::Abs($estimated - $actual))
                }
                $actualP = ($marked | Measure-Object physicalEhp -Sum).Sum / $p
                $actualM = ($marked | Measure-Object magicalEhp -Sum).Sum / $m
                $actualInRange = $actualP -ge 1.9 -and $actualP -le 2 -and $actualM -ge 1.9 -and $actualM -le 2
            }
            [pscustomobject]@{
                team=$team.Group[0].team; seed=$team.Group[0].seed; policy=$policy
                balancedSlots=@($outfit | Where-Object variant -eq balanced).Count
                physicalGainPct=[math]::Round(100 * ($factor * $phys - 1),1)
                magicalGainPct=[math]::Round(100 * ($factor * $magic - 1),1)
                projectedBoth=($floor -le $factor -and $factor -le $ceiling)
                measuredBoth=$actualInRange
                possibleWithHp=($floor -le $ceiling -and $ceiling -ge 1)
                minBonusPct=[math]::Round(100 * ($floor - 1),2)
                maxBonusPct=[math]::Round(100 * ($ceiling - 1),2)
                control=$control
                controlErrorEhp=if ($control) { [math]::Round($errorHp,2) }
            }
        }
    }
}

function Get-PeakTradeoffs($Fights, $Reference, $Window) {
    foreach ($fight in $Fights) {
        $baseline = $Reference[[int]$fight.battleSeed]
        if (!$baseline -or $baseline.sharedRounds -ne $fight.sharedRounds) { throw 'Unpaired peak observation' }
        $cost = $null
        if ($fight.sharedRounds -eq $Window) {
            $cost = Get-TrialCost (Get-EnemyPressure $baseline) (Get-EnemyPressure $fight)
        }
        [pscustomobject]@{
            battleSeed=[int]$fight.battleSeed
            winChange=[int]($fight.outcome -eq 'win') - [int]($baseline.outcome -eq 'win')
            pressureCostPct=$cost
            physicalGainPct=if ($baseline.physicalEhp -gt 0) {
                [math]::Round(100 * ($fight.physicalEhp / $baseline.physicalEhp - 1),1)
            }
            magicalGainPct=if ($baseline.magicalEhp -gt 0) {
                [math]::Round(100 * ($fight.magicalEhp / $baseline.magicalEhp - 1),1)
            }
        }
    }
}

function Measure-PeakSeries($Rows, $Window) {
    $reference = @{}
    foreach ($row in $Rows) {
        if ($row.variant -eq 'peak') { $reference.Add([int]$row.battleSeed, $row) }
    }
    $styles = @('peak','peakguard')
    if ($Rows.variant -contains 'peakhybrid') { $styles += 'peakhybrid' }
    foreach ($style in $styles) {
        $fights = @($Rows | Where-Object variant -eq $style)
        $eligible = @($fights | Where-Object sharedRounds -eq $Window)
        $paired = @(Get-PeakTradeoffs $fights $reference $Window)
        $costs = @($paired | Where-Object { $null -ne $_.pressureCostPct })
        $turns = @($fights | ForEach-Object { [int]$_.turns } | Sort-Object)
        $mid = [int][math]::Floor($turns.Count / 2)
        $median = if ($turns.Count % 2) { $turns[$mid] } else { ($turns[$mid-1] + $turns[$mid]) / 2 }
        $first = $fights[0]
        [pscustomobject]@{
            team=$first.team; variant=$style; rival=$first.rival; rivalVariant=$first.rivalVariant
            ruleset=$first.ruleset; region=$first.region; room=$first.room; opponents=$first.opponents
            purpose=if ($first.ruleset -eq 'WildPvE') { 'Farming and mechanics' } else { 'Build comparison' }
            gearSeed=$first.seed; battleSeeds=($fights.battleSeed | Sort-Object { [int]$_ }) -join ','
            fights=$fights.Count; wins=@($fights | Where-Object outcome -eq win).Count
            medianTurns=$median
            winsGainedVsPeak=@($paired | Where-Object winChange -eq 1).Count
            winsLostVsPeak=@($paired | Where-Object winChange -eq -1).Count
            physicalGainPct=$paired[0].physicalGainPct
            magicalGainPct=$paired[0].magicalGainPct
            pressurePairs=$costs.Count
            minPressureCostPct=($costs | Measure-Object pressureCostPct -Minimum).Minimum
            maxPressureCostPct=($costs | Measure-Object pressureCostPct -Maximum).Maximum
            pressureCostBySeed=($costs | Sort-Object battleSeed | ForEach-Object {
                "$($_.battleSeed):$($_.pressureCostPct)%"
            }) -join '; '
            firstRoundFinishes=@($fights | Where-Object turns -eq 1).Count
            firstRoundWins=@($fights | Where-Object { $_.turns -eq 1 -and $_.outcome -eq 'win' }).Count
            winsBeforeObservedEnemyTurn=@($fights | Where-Object {
                $_.turns -eq 1 -and $_.outcome -eq 'win' -and !$_.enemyTurnObserved
            }).Count
            openingEnemyFalls=($fights | ForEach-Object { @($_.zeroHp.enemy | Where-Object { $_ -eq 1 }).Count } |
                Measure-Object -Sum).Sum
            openingEnemyFullHpFalls=($fights | Measure-Object openingFullHpFalls -Sum).Sum
            meanOpeningActions=($fights | ForEach-Object { [int]$_.roundActions[0] } | Measure-Object -Average).Average
            fullHpFalls=($fights | Measure-Object allyOneShots -Sum).Sum
            openingFalls=($fights | ForEach-Object { @($_.zeroHp.ally | Where-Object { $_ -eq 1 }).Count } |
                Measure-Object -Sum).Sum
            totalFalls=($fights | Measure-Object knockouts -Sum).Sum
            fightsWithFalls=@($fights | Where-Object { [int]$_.knockouts -gt 0 }).Count
            physicalEhp=$first.physicalEhp; magicalEhp=$first.magicalEhp
            rounds=$Window; measuredPairs=$eligible.Count; measuredSeeds=$eligible.Count
            excludedSeeds=($fights | Where-Object sharedRounds -eq 0 | Sort-Object battleSeed).battleSeed -join ','
            meanPressure=if ($eligible.Count) {
                [math]::Round(($eligible | ForEach-Object { Get-EnemyPressure $_ } | Measure-Object -Average).Average,1)
            }
            meanTickPressure=if ($eligible.Count) {
                [math]::Round(($eligible | ForEach-Object { Get-TickPressure $_ } | Measure-Object -Average).Average,1)
            }
            meanHpLost=($eligible | Measure-Object sharedAllyLoss -Average).Average
            meanActions=($eligible | Measure-Object sharedActions -Average).Average
            meanFalls=($eligible | Measure-Object sharedAllyFalls -Average).Average
            meanEnemyFalls=($eligible | Measure-Object sharedEnemyFalls -Average).Average
            meanShieldLost=($eligible | Measure-Object sharedAllyAbsorbed -Average).Average
            meanHealing=($eligible | Measure-Object sharedHealing -Average).Average
            meanShielding=($eligible | Measure-Object sharedShielding -Average).Average
        }
    }
}

function Measure-PeakCoverage($Rows) {
    # Planned gear is deterministic. Do not treat repeated seeds as independent loadouts.
    $teams = $Rows | Where-Object { $_.level -eq 42 -and $_.variant -in 'peak','peakguard','peakhybrid' } | Group-Object team
    foreach ($team in $teams) {
        $stats = @{}
        foreach ($style in 'peak','peakguard','peakhybrid') {
            $bySeat = @($team.Group | Where-Object variant -eq $style | Group-Object slot)
            if ($bySeat.Count -ne 3) { throw "Missing peak seats: $($team.Name)" }
            $stats[$style] = foreach ($seat in $bySeat) {
                $distinct = @($seat.Group | ForEach-Object {
                    $_ | Select-Object * -ExcludeProperty seed | ConvertTo-Json -Compress
                } | Sort-Object -Unique)
                if ($distinct.Count -ne 1 -or @($seat.Group.seed | Sort-Object -Unique).Count -ne 3) {
                    throw "Inconsistent peak replicates: $($team.Name) / $style / $($seat.Name)"
                }
                $seat.Group[0]
            }
        }
        $ratios = foreach ($style in 'peakguard','peakhybrid') {
            foreach ($axis in 'physicalEhp','magicalEhp') {
                ($stats[$style] | Measure-Object $axis -Sum).Sum / ($stats.peak | Measure-Object $axis -Sum).Sum
            }
        }
        [pscustomobject]@{
            team=$team.Name
            physicalGainPct=[math]::Round(100 * ($ratios[0] - 1),1)
            magicalGainPct=[math]::Round(100 * ($ratios[1] - 1),1)
            bothInRange=(!($ratios[0..1] -lt 1.90) -and !($ratios[0..1] -gt 2.00))
            hybridPhysicalGainPct=[math]::Round(100 * ($ratios[2] - 1),1)
            hybridMagicalGainPct=[math]::Round(100 * ($ratios[3] - 1),1)
        }
    }
}

function Measure-TankCoverage($Rows) {
    $samples = foreach ($group in ($Rows | Where-Object { $_.level -eq 42 -and
        ($_.variant -eq 'offense' -or $_.variant -in $tankStyles) } | Group-Object team,seed)) {
        $stats = @{}
        foreach ($style in ($group.Group | Group-Object variant)) {
            if ($style.Count -ne 3) { throw "Incomplete team: $($group.Name)" }
            $stats[$style.Name] = @(
                ($style.Group | Measure-Object physicalEhp -Sum).Sum
                ($style.Group | Measure-Object magicalEhp -Sum).Sum
            )
        }
        if ($stats.Count -ne 1 + $tankStyles.Count) { throw "Incomplete styles: $($group.Name)" }
        foreach ($variant in $tankStyles) {
            $p = $stats[$variant][0] / $stats.offense[0]
            $m = $stats[$variant][1] / $stats.offense[1]
            [pscustomobject]@{
                team=$group.Group[0].team; variant=$variant
                physical=100 * ($p - 1); magical=100 * ($m - 1)
                miss=100 * [math]::Max(0.0,[math]::Max(1.9 - [math]::Min($p,$m), [math]::Max($p,$m) - 2))
                below=($p -lt 1.9 -or $m -lt 1.9)
                above=($p -gt 2 -or $m -gt 2)
                both=($p -ge 1.9 -and $p -le 2 -and $m -ge 1.9 -and $m -le 2)
            }
        }
    }
    foreach ($group in ($samples | Group-Object team,variant)) {
        if ($group.Count -ne 3) { throw "Expected three gear seeds: $($group.Name)" }
        $p = @($group.Group.physical | Sort-Object)
        $m = @($group.Group.magical | Sort-Object)
        [pscustomobject]@{
            team=$group.Group[0].team; variant=$group.Group[0].variant
            physicalMedianPct=[math]::Round($p[1],1); magicalMedianPct=[math]::Round($m[1],1)
            physicalMinPct=[math]::Round($p[0],1); physicalMaxPct=[math]::Round($p[2],1)
            magicalMinPct=[math]::Round($m[0],1); magicalMaxPct=[math]::Round($m[2],1)
            bothInRange=@($group.Group | Where-Object both).Count
            belowRange=@($group.Group | Where-Object below).Count
            aboveRange=@($group.Group | Where-Object above).Count
            meanMissPoints=[math]::Round(($group.Group | Measure-Object miss -Average).Average,2)
        }
    }
}
