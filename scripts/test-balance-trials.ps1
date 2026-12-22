param([string]$Folder = (Join-Path $PSScriptRoot '../BepInEx/config'), [switch]$TankCoverage, [switch]$GuardSelection, [switch]$DefenseTradeoffs, [switch]$CraftCoverage, [switch]$PeakCoverage)
if (@($TankCoverage,$GuardSelection,$DefenseTradeoffs,$CraftCoverage,$PeakCoverage | Where-Object { $_ }).Count -gt 1) { throw 'Select only one report.' }
$ErrorActionPreference = 'Stop'
$report = Get-Content -LiteralPath (Join-Path $Folder 'gear-self-test.log')
$hash = (Get-FileHash -LiteralPath (Join-Path $Folder '../plugins/MonsterSanctuaryMod.dll')).Hash
if ($report[0] -notmatch ' PASS$' -or !$report[1].EndsWith($hash)) { throw 'No passing test for the installed build.' }
$file = Get-Item -LiteralPath (Join-Path $Folder 'gear-trials.csv')
if ((Get-Content -Raw -LiteralPath ($file.FullName + '.build')) -ne $report[1]) { throw 'Balance report build mismatch.' }
if ([math]::Abs(($file.LastWriteTimeUtc - [datetimeoffset]::Parse($report[0].Split(' ')[0]).UtcDateTime).TotalSeconds) -gt 60) {
    throw 'Stale balance measurements.'
}
$rows = @(Import-Csv -LiteralPath $file.FullName)
$profiles = @(& "$PSScriptRoot/trial-profiles.ps1")
$species = $profiles.species
$statNames = @{Health='hp';ManaRegeneration='regen';CritChance='crit';CritDamage='critDamage';ShieldEffect='shielding';HealingEffect='healing'}
$caps = @{1='Magic';10='Magic';20='Rare';30='Rare';35='Epic';38='Epic';42='Legendary'}
$qualities = @('common','magic','rare','epic','legendary')
$regions = @('magma','underworld','palace','neutral')
$changed = @{}
$healthFactors = [ordered]@{ mixed=1.24; guard8=1.32; guard9=1.36; guard10=1.40; fortified=1.48; bastion=1.48 }
$styles = @('offense','defense','balanced','mixed','guard8','guard9','guard10','fortified','bulwark','bastion')
$finishes = @('tempered','crafted','peak','peakguard','peakhybrid')
$expectedRows = 6 * (6 * 4 + 1) * 3 + $species.Count * (4 + $styles.Count + $regions.Count + $finishes.Count + $qualities.Count) * 3
if ($rows.Count -ne $expectedRows) { throw "Expected $expectedRows measurements." }
$groups = @($rows | Group-Object level,slot)
$shiftControls = @{plaincrit='critical'; plainage='age'}
$matchedKits = @{}
foreach ($row in $rows) {
    if ($row.level -ne 42 -or $row.variant -notin 'peak','peakguard','peakhybrid') { continue }
    $matchedKits["$($row.team)/$($row.species)/$($row.seed)/$($row.variant)"] = $row
}
foreach ($row in $matchedKits.Values) {
    if (!$shiftControls.ContainsKey($row.team)) { continue }
    $control = $matchedKits["$($shiftControls[$row.team])/$($row.species)/$($row.seed)/$($row.variant)"]
    foreach ($piece in 'weapon','accessory1','accessory2','accessory3','meals') {
        if (!$control -or $control.$piece -cne $row.$piece) {
            throw "Shift control gear differs: $($row.team) $($row.species) $($row.seed) $($row.variant) $piece"
        }
    }
}
foreach ($lineup in ($rows | Where-Object level -eq 42 | Group-Object team,seed,variant)) {
    $ordered = @($lineup.Group | Sort-Object { [int]$_.slot })
    $first = [int]$ordered[0].slot
    if ($first % 3 -or $ordered.Count -ne 3 -or [int]$ordered[1].slot -ne $first+1 -or
        [int]$ordered[2].slot -ne $first+2) { throw "Nonconsecutive combat seats: $($lineup.Name)" }
}
if ($groups.Count -ne (36 + $species.Count)) { throw 'Missing monster or checkpoint.' }
foreach ($group in $groups) {
    $actor = $group.Group
    $level = [int]$actor[0].level
    $slot = [int]$actor[0].slot
    $variants = @('vanilla','first','best5','campaign')
    if ($level -eq 30) { $variants = @('vanilla3') + $variants }
    if ($level -eq 42) { $variants += $styles + $regions + $finishes + $qualities }
    if (!$caps.ContainsKey($level) -or $slot -lt 0 -or $slot -ge $species.Count -or ($slot -ge 6 -and $level -ne 42) -or $actor.Count -ne 3 * $variants.Count -or
        $actor[0].level -cne "$level" -or $actor[0].slot -cne "$slot") { throw "Invalid group $($group.Name)" }
    $profile = $profiles[$slot]
    $mealPlans = @($actor.meals | Sort-Object -Unique)
    if ($mealPlans.Count -ne 1 -or ($level -lt 42 -and $mealPlans[0])) { throw "Meal drift L$level seat $slot" }
    if ($level -eq 42) {
        $foods = $mealPlans[0].Split('|')
        if ($foods.Count -ne 3 -or ($foods -cnotmatch '^[1-9]\d*:[A-Za-z]+:[0-9]+(?:\.[0-9]+)?$')) {
            throw "Expected three native meals at seat $slot"
        }
    }
    $baseline = $null
    foreach ($seed in 137,5731,12007) {
        $pair = @($actor | Where-Object seed -eq "$seed")
        if (($pair.variant -join ',') -ne ($variants -join ',')) { throw "Unpaired slot $slot / $seed" }
        foreach ($row in $pair) {
            foreach ($kind in 'physicalEhp','magicalEhp') {
                if ($row.$kind -notmatch '^[1-9]\d*$' -or [int]$row.$kind -lt [int]$row.hp) { throw "Invalid $kind" }
            }
            $powers = @()
            $sets = @()
            foreach ($piece in 'weapon','accessory1','accessory2','accessory3') {
                $fields = $row.$piece -split ':'
                if (!$fields[0]) { throw "Missing $piece" }
                if ($row.variant -like 'vanilla*') {
                    if ($fields.Count -ne 2 -or $fields[1] -ne 'native') { throw "Non-native control" }
                    continue
                }
                $quality = $fields[1].ToLowerInvariant()
                if ($qualities.IndexOf($quality) -gt $qualities.IndexOf($caps[$level].ToLowerInvariant())) {
                    throw "Above-cap $piece in $($row.variant) at L$level"
                }
                if ($row.variant -in $styles) {
                    $standard = ($pair | Where-Object variant -eq 'campaign').$piece.Split(':')
                    if ($fields[0] -cne $standard[0] -or $quality -ne 'legendary' -or
                        ($piece -eq 'weapon' -and $profile.metric -ne 'hp' -and
                         $fields[2].Split('@')[0] -ne $standard[2].Split('@')[0])) {
                        throw "Style changed family, tier or primary weapon profile: $slot / $seed"
                    }
                }
                if ($row.variant -eq 'campaign') {
                    $expected = if ($level -eq 1) { 'common' } else { $caps[$level] }
                    if ($quality -ne $expected) { throw "Campaign tier mismatch L$level $piece" }
                }
                $rolls = $fields[2] -split '\+'
                if ($fields.Count -ne 9 -or $quality -notin $qualities -or
                    ($row.variant -in $qualities -and $quality -ne $row.variant) -or
                    $rolls.Count -ne 1 + $qualities.IndexOf($quality) -or
                    ($rolls -notmatch '^[A-Za-z]+@\d+$')) { throw "Wrong $piece in $($row.variant): $($row.$piece)" }
                if ($row.variant -in $regions) {
                    $base = ($pair | Where-Object variant -eq 'campaign').$piece -split ':'
                    if ($base[4] -ne $fields[4]) { $changed[$row.variant] = $true }
                    $base[4] = $fields[4]
                    if (($base -join ':') -cne $row.$piece) { throw "Non-set drift in $piece / $slot / $seed" }
                }
                if ($row.variant -in 'tempered','crafted') {
                    $base = ($pair | Where-Object variant -eq 'campaign').$piece -split ':'
                    $base[2] = (($base[2] -split '\+' | ForEach-Object {
                        if ($_ -like 'DamageReduction@*') { $_ } else { $_ -replace '@\d+$','@11500' }
                    }) -join '+')
                    if (($base[0..6] -join ':') -cne ($fields[0..6] -join ':')) {
                        throw "Crafting changed base gear or missed a roll: $piece / $slot / $seed"
                    }
                }
                if ($row.variant -in 'peak','peakguard','peakhybrid') {
                    $names = @($rolls -replace '@\d+$','')
                    $primary = @($names -match '^(Attack|Magic|HybridOffense)$')
                    if ($quality -ne 'legendary' -or ($rolls -notmatch '@11500$') -or
                        @($names | Sort-Object -Unique).Count -ne 5 -or !$fields[3] -or
                        $fields[4] -notin 'FrozenGuardian','Dawnkeeper','EternalFlame','BlightedKing' -or
                        !$fields[5] -or $fields[5] -eq 'None' -or $fields[6] -ne '0' -or
                        $fields[7] -notin 'CritChance','Health' -or
                        $fields[8] -notin 'GeneralDamage','HealingEffect','ShieldEffect','HealthPercent' -or
                        ($piece -eq 'weapon' -and ($primary.Count -ne 1 -or
                            ($profile.metric -ne 'hp' -and $primary[0] -ne $profile.metric))) -or
                        ($piece -ne 'weapon' -and ($primary.Count -or
                            ($names -match '^(DamageOverTime|NonCritDamage|FirstHitDamage|Lifesteal)$')))) {
                        throw "Invalid finished outfit: $slot / $seed / $($row.variant) / $piece"
                    }
                    $powers += $fields[5]
                    $sets += $fields[4]
                    continue
                }
                $bonus = if ($row.variant -eq 'crafted') { $profile.bonus } else { ':' }
                if (($fields[7..8] -join ':') -cne $bonus) { throw "Wrong augments: $piece / $slot / $seed" }
            }
            if ($powers.Count) {
                $expected = if ($row.variant -eq 'peakhybrid') { '2,2' } else { '4' }
                $counts = @($sets | Group-Object | ForEach-Object Count) -join ','
                if (@($powers | Sort-Object -Unique).Count -ne 4 -or $counts -ne $expected) {
                    throw "Incomplete peak set or duplicate power: $slot / $($row.variant)"
                }
            }
            if ($row.variant -eq 'peakguard') {
                foreach ($rating in 'physicalRating','magicalRating') {
                    if ([double]$row.$rating -lt 110 -or [double]$row.$rating -gt 150) {
                        throw "Missing or redundant typed defense: $slot / $rating"
                    }
                }
            }
            if ($row.cap -ne $caps[$level] -or $row.species -cne $profile.species -or $row.shift -cne $profile.shift -or
                $row.team -cne $profile.team) { throw "Wrong lineup in slot $slot" }
            foreach ($stat in 'hp','attack','magic','mana','defense','regen','crit','critDamage','healing','shielding',
                'armorReduction','combinedReduction','physicalRating','magicalRating') {
                $n = [double]::Parse($row.$stat, [Globalization.CultureInfo]::InvariantCulture)
                if ([double]::IsInfinity($n) -or [double]::IsNaN($n) -or $n -lt 0 -or
                    ($stat -in 'hp','attack','magic','mana' -and !$n)) { throw "Invalid $stat" }
            }
            if ([double]$row.armorReduction -gt 1 -or [double]$row.combinedReduction -gt 1) {
                throw "Invalid armor multiplier: $slot / $seed"
            }
            foreach ($type in 'physical','magical') {
                $typed = [math]::Min(0.20, [double]$row.($type + 'Rating') / 550.0)
                $remaining = [math]::Max(0.50, (1.0 - [double]$row.combinedReduction) * (1.0 - $typed))
                $expectedHp = [double]$row.hp / $remaining
                if ([math]::Abs($expectedHp - [int]$row.($type + 'Ehp')) -gt 0.51) {
                    throw "Inconsistent $type armor: L$level $slot / $seed / $($row.variant)"
                }
            }
        }
        if ($level -eq 42) {
            $winner = $pair | Where-Object variant -eq bulwark
            $floor = [math]::Min([int]$winner.physicalEhp,[int]$winner.magicalEhp)
            foreach ($control in ($pair | Where-Object variant -in 'defense','balanced','offense')) {
                $low = [math]::Min([int]$control.physicalEhp,[int]$control.magicalEhp)
                if ($low -gt $floor -or ($low -eq $floor -and
                    ([int]$control.physicalEhp + [int]$control.magicalEhp) -gt
                    ([int]$winner.physicalEhp + [int]$winner.magicalEhp))) {
                    throw "Bulwark worse than $($control.variant): $slot / $seed"
                }
            }
            foreach ($style in $healthFactors.Keys) {
                $baseStyle = switch ($style) { mixed { 'balanced' } bastion { 'bulwark' } default { 'defense' } }
                $factor = $healthFactors[$style]
                $before = $pair | Where-Object variant -eq $baseStyle
                $after = $pair | Where-Object variant -eq $style
                foreach ($column in 'weapon','accessory1','accessory2','accessory3') {
                    if ($before.$column -cne $after.$column) { throw "Fortified item drift: $slot / $seed" }
                }
                if ([math]::Abs([double]$after.hp - $factor * [double]$before.hp) -gt 2) {
                    throw "Unexpected $style health $($before.hp) -> $($after.hp): $slot / $seed"
                }
            }
            $tempered = $pair | Where-Object variant -eq tempered
            $crafted = $pair | Where-Object variant -eq crafted
            foreach ($affix in ($profile.bonus -split ':')) {
                $stat = $statNames[$affix]
                if (!$stat) { throw "Unknown stat: $affix" }
                if ([double]$crafted.$stat -le [double]$tempered.$stat) {
                    throw "No $stat increase from augments: $slot / $seed"
                }
            }
        }
        $control = ($pair | Where-Object variant -Like 'vanilla*' | Select-Object -Property * -ExcludeProperty seed | ConvertTo-Json -Compress)
        if ($baseline -and $control -ne $baseline) { throw "Baseline drift in slot $slot" }
        $baseline = $control
    }
    if ($TankCoverage -or $GuardSelection -or $DefenseTradeoffs -or $CraftCoverage -or $PeakCoverage) { continue }
    $metric = $profile.metric
    $values = foreach ($variant in $variants) {
        $sample = @($actor | Where-Object variant -eq $variant | ForEach-Object { [int]$_.$metric } | Sort-Object)
        "$variant=$($sample[1]) [$($sample[0])..$($sample[2])]"
    }
    $durability = foreach ($kind in 'physicalEhp','magicalEhp') {
        $control = ($actor | Where-Object variant -eq vanilla | Measure-Object $kind -Average).Average
        $fitted = ($actor | Where-Object variant -eq campaign | Measure-Object $kind -Average).Average
        "$kind $([math]::Round(100 * ($fitted / $control - 1), 1))%"
    }
    $armor = foreach ($variant in 'vanilla','campaign','crafted') {
        $sample = @($actor | Where-Object variant -eq $variant)
        if (!$sample.Count) { continue }
        $hits = foreach ($kind in 'physicalEhp','magicalEhp') {
            $amounts = $sample | ForEach-Object { 1000.0 * [double]$_.hp / [double]$_.$kind }
            [math]::Round(($amounts | Measure-Object -Average).Average)
        }
        "$variant=$($hits -join '/')"
    }
    Write-Output "L$level $slot $($species[$slot]) $metric median [range]: $($values -join '; '); campaign mean vs vanilla: $($durability -join ', '); neutral 1000 physical/magic taken: $($armor -join '; ')"
}
if ($changed.Count -ne $regions.Count) { throw 'One or more regional pools never differed from Mountain Path.' }
if ($DefenseTradeoffs) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Measure-DefenseTradeoffs $rows
}
if ($CraftCoverage) {
    foreach ($group in ($rows | Where-Object { $_.level -eq 42 -and $_.variant -notlike 'vanilla*' } | Group-Object variant)) {
        $pieces = $legendary = $maxed = $gems = $enchants = $finished = 0
        foreach ($actor in $group.Group) {
            foreach ($slot in 'weapon','accessory1','accessory2','accessory3') {
                $fields = $actor.$slot.Split(':')
                $pieces++
                if ($fields[1] -ne 'Legendary') { continue }
                $legendary++
                $unfinished = @($fields[2].Split('+') | Where-Object {
                    $_ -notmatch '^DamageReduction@' -and $_ -notmatch '@11500$'
                })
                if (!$unfinished.Count) { $maxed++ }
                if ($fields[7]) { $gems++ }
                if ($fields[8]) { $enchants++ }
                if (!$unfinished.Count -and $fields[7] -and $fields[8]) { $finished++ }
            }
        }
        [pscustomobject]@{
            variant=$group.Name; pieces=$pieces; legendary=$legendary; maxedLegendary=$maxed
            socketedLegendary=$gems; enchantedLegendary=$enchants; finishedLegendary=$finished
        }
    }
}
if ($PeakCoverage) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Measure-PeakCoverage $rows
}
if ($TankCoverage) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Measure-TankCoverage $rows
}
if ($GuardSelection) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Measure-GuardSelection $rows
}
