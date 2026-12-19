# Verify the player-facing thresholds without starting a game or reading a save.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$type = $assembly.GetType('MonsterSanctuaryMod.SetText', $true)
$setType = $assembly.GetType('MonsterSanctuaryMod.GearSet', $true)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$sets = $assembly.GetType('MonsterSanctuaryMod.GearSets', $true)
$areas = $sets.GetMethod('Areas', $flags)
$region = $sets.GetMethod('RegionalSet', $flags)
$routes = @{
    EternalFlame = 'Magma Chamber','Mystical Workshop','Abandoned Tower'
    FrozenGuardian = 'Mountain Path','Snowy Peaks','Blue Caves'
    BlightedKing = 'Ancient Woods','Underworld','Stronghold Dungeon','Forgotten World'
    Dawnkeeper = 'Sun Palace','Horizon Beach','Blob Burg'
}
foreach ($key in $routes.Keys) {
    $set = [Enum]::Parse($setType, $key)
    $shown = $areas.Invoke($null, @($set))
    if (($shown -join '|') -cne ($routes[$key] -join '|')) { throw "Wrong guide regions for $key" }
    foreach ($area in $shown) {
        $prefix = $area.Replace(' ', '')
        foreach ($scene in $prefix, "${prefix}_East1") {
            if ($region.Invoke($null, @($scene)) -ne $set) { throw "Wrong set in $scene" }
        }
    }
}
if ($region.Invoke($null, @('BlueCave_West1')).ToString() -ne 'FrozenGuardian' -or
    $region.Invoke($null, @('BlueCavesAnnex_Test')).ToString() -ne 'None') { throw 'Incorrect region alias or prefix' }
Write-Output 'Guide and drop regions match: 13 areas, scene suffixes, alias and unknown scene.'
$selectSet = $sets.GetMethod('Select', $flags)
$ranks = $assembly.GetType('MonsterSanctuaryMod.GearRarity', $true)
$sources = $assembly.GetType('MonsterSanctuaryMod.GearSource', $true)
$cases = 0
foreach ($key in @('EternalFlame','FrozenGuardian','BlightedKing','Dawnkeeper','None')) {
    $scene = if ($key -eq 'None') { 'Other' } else { $routes[$key][0].Replace(' ','') + '_Test' }
    foreach ($source in [Enum]::GetValues($sources)) {
        foreach ($rank in [Enum]::GetValues($ranks)) {
            $counts = @(0,0,0,0,0)
            for ($ticket = 0; $ticket -lt 360; $ticket++) {
                $choice = $selectSet.Invoke($null,@($rank,$source,$scene,$ticket))
                $counts[[int]$choice]++
                $cases++
            }
            $total = if ($source.ToString() -eq 'Migration') { 0 } else { 36 * [int]$rank }
            foreach ($set in [Enum]::GetValues($setType)) {
                $expected = if (!$set) { 360 - $total }
                    elseif ($key -eq 'None' -or $source.ToString() -eq 'Vendor') { $total / 4 }
                    elseif ($set.ToString() -eq $key) { 2 * $total / 3 }
                    else { $total / 9 }
                if ($counts[[int]$set] -ne $expected) { throw "Wrong $set rate: $rank $source $scene" }
            }
        }
    }
}
Write-Output "Passed $cases regional set tickets."
$lookup = $type.GetMethod('For', $flags)
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$progress = $type.GetMethod('Progress', $instance)
$bonuses = $type.GetMethod('Bonuses', $instance)
$bonus = $type.GetMethod('Bonus', $instance)
$nameOf = $type.GetMethod('Name', $instance)
$english = $lookup.Invoke($null, @('English'))
$effects = @{
    EternalFlame = @('+3% crit chance', '+10% crit damage', '+15% hit damage vs Burn')
    FrozenGuardian = @('+5% health', '+12% shielding', '+15% hit damage vs Chill')
    BlightedKing = @('+6% mana', '+10% mana regen', '+15% hit damage vs Poison')
    Dawnkeeper = @('+8% healing', '+8% mana regen', '+15% healing on shielded targets')
}
foreach ($set in [Enum]::GetValues($setType)) {
    $name = $set.ToString()
    $summary = $bonuses.Invoke($english, @($set))
    if ($name -ne 'None' -and !$effects.ContainsKey($name)) { throw "Missing set fixture: $name" }
    foreach ($count in 0..4) {
        $body = $progress.Invoke($english, @($set, [int]$count))
        if ($count -eq 0 -or $name -eq 'None') {
            if ($body) { throw "Unexpected set bonus: $body" }
            continue
        }
        foreach ($tier in 2..4) {
            $effect = $effects[$name][$tier - 2]
            if (!$summary.Contains("${tier}: $effect") -or
                $body.Contains("Active ($tier): $effect") -ne ($count -ge $tier) -or
                $body.Contains("Next ($tier): $effect") -ne ($count + 1 -eq $tier) -or
                $body.Contains($effect) -ne ($tier -le $count + 1)) {
                throw "Incorrect $name tier $tier at $count pieces: $body"
            }
        }
    }
}
$languages = 'English','French','Spanish','German','Italian','Portuguese','Russian','Chinese','Japanese'
$guide = $assembly.GetType('MonsterSanctuaryMod.GuideText', $true)
$pool = $assembly.GetType('MonsterSanctuaryMod.PowerPool', $true)
$source = $guide.GetMethod('Source', $instance)
foreach ($language in $languages) {
    $words = $guide.GetMethod('For', $flags).Invoke($null, @($language))
    $rules = $guide.GetMethod('Milestones', $flags).Invoke($null, @($language, 'Quality'))
    if (!$rules.StartsWith('+72: ') -or !$rules.Contains('+84: Quality 100-115%') -or
        !$rules.Contains('+96: Quality 105-115%')) { throw "Incorrect Arena guide: $rules" }
    foreach ($section in [Enum]::GetValues($pool)) {
        $locked = $source.Invoke($words, @($section, 'T5', 'Tower'))
        $open = $source.Invoke($words, @($section, 'T5', $null))
        if ($locked -cne 'T5: Tower' -or !$open -or $open.Contains('Tower')) { throw "Invalid $language $section unlock" }
        if ($section.ToString() -eq 'Champion' -and !$open.EndsWith('5* 25% / 6* 100%')) { throw $open }
        if ($section.ToString() -eq 'Arena' -and !$open.EndsWith('+36 30% / +60 100%')) { throw $open }
    }
    $catalog = $lookup.Invoke($null, @($language))
    if ($language -ne 'English' -and [object]::ReferenceEquals($catalog, $english)) { throw "Missing $language" }
    $labels = @{}
    foreach ($field in 'Active','Next','Gain','Lose','Owned','Best','Bag','Worn') {
        $labels[$field] = $type.GetField($field, $instance).GetValue($catalog)
        if ([string]::IsNullOrWhiteSpace($labels[$field])) { throw "Missing $language $field" }
    }
    $names = @()
    foreach ($key in $effects.Keys) {
        $set = [Enum]::Parse($setType, $key)
        $title = $nameOf.Invoke($catalog, @($set))
        if (!$title -or $title -in $names) { throw "Invalid $language set name: $title" }
        $names += $title
        $summary = $bonuses.Invoke($catalog, @($set))
        foreach ($tier in 2..4) {
            $effect = $bonus.Invoke($catalog, @($set, [int]$tier))
            $amount = [regex]::Match($effects[$key][$tier-2], '\+\d+%').Value
            if (!$summary.Contains("${tier}: $effect") -or [regex]::Match($effect, '\+\d+%').Value -ne $amount) {
                throw "Incorrect $language $key bonus $tier"
            }
            foreach ($count in 0..4) {
                $body = $progress.Invoke($catalog, @($set, [int]$count))
                if (($count -gt 0 -and !$body.StartsWith("${title}: $count/4")) -or
                    $body.Contains("$($labels.Active) ($tier): $effect") -ne ($count -ge $tier) -or
                    $body.Contains("$($labels.Next) ($tier): $effect") -ne ($count + 1 -eq $tier) -or
                    $body.Contains($effect) -ne ($tier -le $count + 1)) {
                    throw "Incorrect $language $key tier $tier at $count pieces"
                }
            }
        }
    }
}
Write-Output 'Set guide checks passed: 9 languages, 108 bonuses, 540 activation and next-tier cases.'

$loot = $assembly.GetType('MonsterSanctuaryMod.LootFilter', $true)
$gear = $assembly.GetType('MonsterSanctuaryMod.GearRecord', $true)
$newRule = $loot.GetConstructors($instance)[0]
$testRule = $loot.GetMethod('Matches', $instance)
$marker = $loot.GetMethod('OfferMarker', $flags)
$currentRule = $loot.GetField('Current', $flags)
$sample = [Activator]::CreateInstance($gear, $true)
$affix = $assembly.GetType('MonsterSanctuaryMod.GearAffix', $true)
$stats = $gear.GetField('Affixes', $instance).GetValue($sample)
$rolls = $gear.GetField('RollBasisPoints', $instance).GetValue($sample)
$stats.Add([Enum]::Parse($affix, 'Health'))
$stats.Add([Enum]::Parse($affix, 'Mana'))
$rolls.Add(11000)
$rolls.Add(11500)
$rankField = $gear.GetField('Rarity', $instance)
$minimum = [Enum]::Parse($rankField.FieldType, 'Rare')
$families = [Enum]::GetValues($setType)
$cases = 0
foreach ($mask in 0..15) {
    $names = foreach ($i in 1..4) {
        if ($mask -band (1 -shl ($i - 1))) { $families[$i].ToString().ToLowerInvariant() }
    }
    $rule = $newRule.Invoke(@($minimum, 20, 110, ' Health ', ($names -join ', ')))
    $currentRule.SetValue($null, $rule)
    foreach ($family in $families) {
        $gear.GetField('Set', $instance).SetValue($sample, $family)
        $allowed = !$mask -or ([int]$family -gt 0 -and ($mask -band (1 -shl ([int]$family - 1))))
        foreach ($rankValue in [Enum]::GetValues($rankField.FieldType)) {
            $rankField.SetValue($sample, $rankValue)
            foreach ($level in 19,20,42) {
                $gear.GetField('ItemLevel', $instance).SetValue($sample, $level)
                foreach ($quality in 10999,11000,11500) {
                    $rolls[0] = $quality
                    $expected = $allowed -and [int]$rankValue -ge 2 -and $level -ge 20 -and $quality -ge 11000
                    if ($testRule.Invoke($rule, @($sample)) -ne $expected) {
                        throw "Loot rule mismatch: $mask $family $rankValue $level $quality"
                    }
                    $prefix = if ($expected) { '* ' } else { '' }
                    if ($marker.Invoke($null, @($sample)) -cne $prefix) { throw 'Incorrect merchant prediction' }
                    $cases++
                }
            }
        }
    }
}
$currentRule.SetValue($null, $null)
if ($marker.Invoke($null, @($sample)) -cne '' -or $gear.GetField('Favourite', $instance).GetValue($sample) -or
    $gear.GetField('AwaitingDelivery', $instance).GetValue($sample)) { throw 'Shop prediction changed the preview' }
foreach ($bad in 'None','4','Dawnkeeper,','Dawnkeeper, typo','Frozen Guardian') {
    try { $null = $newRule.Invoke(@($minimum, 1, 0, '', $bad)) }
    catch { if ($_.Exception.GetBaseException() -is [ArgumentException]) { continue }; throw }
    throw "Accepted malformed set choice: $bad"
}
Write-Output "Auto-favourites passed: $cases combinations, $cases merchant predictions and 5 invalid set selections."
$forge = $assembly.GetType('MonsterSanctuaryMod.GearForge', $true)
$reset = $forge.GetMethod('Reset', $flags)
try {
    $header = [string[]]@('RGM10','1','1600000000','0','0','0','1,1,2,58,59,60,61')
    $forge.GetMethod('Restore', $flags).Invoke($null, (, $header))
    $bookType = $assembly.GetType('MonsterSanctuaryMod.GearJournal', $true)
    $book = $bookType.GetProperty('Current', $flags).GetValue($null, $null)
    if ($bookType.GetMethod('Serialize', $instance).Invoke($book, $null) -cne 'P1,P2,P58,P59,P60,P61') {
        throw 'Restored forge powers missing from first journal snapshot'
    }
    $copies = $forge.GetMethod('StoredCounts', $flags).Invoke($null, $null)
    if ($copies.Count -ne 6 -or (($copies.Values | Sort-Object) -join ',') -ne '1,1,1,1,1,2') { throw 'Incorrect forge count' }
    $copies.Clear()
    if ($forge.GetMethod('Serialize', $flags).Invoke($null, $null) -cne '0|0|0|1,1,2,58,59,60,61') { throw 'Guide changed forge' }
} finally { $reset.Invoke($null, $null) }
Write-Output 'Guide prize thresholds, gating and duplicate forge counts passed.'

$trial = $assembly.GetType('MonsterSanctuaryMod.ChampionTrials', $true)
$resolve = $trial.GetMethod('Resolve', $flags)
$rank = $assembly.GetType('MonsterSanctuaryMod.PrizeDrops', $true).GetMethod('ChampionRank', $flags)
foreach ($tier in -1..4) {
    foreach ($mask in 0..15) {
        $argsForGate = @([int]$tier, [bool]($mask -band 1), [bool]($mask -band 2),
            [bool]($mask -band 4), [bool]($mask -band 8))
        $expected = if ($mask -eq 15 -and $tier -in 1..3) { $tier } else { 0 }
        if ($resolve.Invoke($null, $argsForGate) -ne $expected) { throw "Rematch gate $mask tier $tier" }
    }
}
foreach ($tier in 0..3) {
    $values = @{ Offense = 5 * $tier; Defense = 10 * $tier; MinimumRoll = 8500 + 500 * $tier }
    foreach ($name in $values.Keys) {
        if ($trial.GetMethod($name, $flags).Invoke($null, @([int]$tier)) -ne $values[$name]) {
            throw "Incorrect trial $name at tier $tier"
        }
    }
    foreach ($stars in 0..6) {
        foreach ($ticket in 0..99) {
            $expected = if ($stars -eq 6 -or ($stars -eq 5 -and $ticket -lt (25 + $tier * 10))) { 'Legendary' }
                elseif ($stars -eq 5 -or ($stars -eq 4 -and $ticket -lt 40)) { 'Epic' }
                else { 'Rare' }
            if ($rank.Invoke($null, @([int]$stars,[int]$ticket,[int]$tier)).ToString() -ne $expected) {
                throw "Incorrect trial payout: $stars stars, tier $tier, roll $ticket"
            }
        }
    }
}
Write-Output 'Champion trials passed: 96 gates, 12 stat and quality values, 2800 payout rolls.'

$pressure = $trial.GetMethod('Pressure', $flags)
$describe = $guide.GetMethod('Pressure', $flags)
foreach ($tier in -1..4) {
    foreach ($stacks in -1..10) {
        foreach ($sides in 0..3) {
            $params = @([int]$tier, [int]$stacks, [bool]($sides -band 1), [bool]($sides -band 2))
            $expected = if ($sides -eq 2 -and $stacks -eq 0 -and $tier -in 2,3) { 4 * $tier } else { 0 }
            if ($pressure.Invoke($null, $params) -ne $expected) {
                throw "Incorrect pressure: tier $tier, stacks $stacks, sides $sides"
            }
        }
    }
}
foreach ($percent in 8,12) {
    $messages = foreach ($language in $languages) {
        $line = $describe.Invoke($null, @($language, [int]$percent))
        if (!$line.Contains("$percent%")) { throw "Pressure amount missing: $language" }
        $line
    }
    if (@($messages | Select-Object -Unique).Count -ne 9) { throw 'Missing pressure translation' }
}
Write-Output 'Champion pressure passed: 288 tier/debuff/team cases and 18 guide messages.'

$focus = $assembly.GetType('MonsterSanctuaryMod.ChampionFocus', $true)
$forId = $focus.GetMethod('For', $flags)
$pick = $focus.GetMethod('Pick', $flags)
$names = 'CrownBreaker','Plaguebearer','PerfectForm'
foreach ($id in 0..299) {
    if ($forId.Invoke($null, @([int]$id)).ToString() -ne $names[$id % 3]) { throw "Focus drift for $id" }
}
$missing = $forId.Invoke($null, @(-1))
if ($missing.ToString() -ne 'None') { throw 'Invalid boss has a focus' }
foreach ($tier in 0..3) {
    foreach ($id in -1..2) {
        $preferred = $forId.Invoke($null, @([int]$id))
        $rng = [Random]::new(602)
        $control = [Random]::new(602)
        $tickets = @{}
        foreach ($i in 1..1000) {
            $actual = $pick.Invoke($null, @($rng,[int]$tier,$preferred))
            if (!$tier -or $id -lt 0) {
                if ($actual.ToString() -ne $names[$control.Next(3)]) { throw 'Unfocused prize changed' }
                continue
            }
            $ticket = $control.Next(100)
            if ($tickets.ContainsKey($ticket) -and $tickets[$ticket] -ne $actual) { throw 'Unstable focus' }
            $tickets[$ticket] = $actual
        }
        if ($rng.Next() -ne $control.Next()) { throw 'Extra prize draws' }
        if (!$tier -or $id -lt 0) { continue }
        if ($tickets.Count -ne 100) { throw 'Incomplete roll coverage' }
        foreach ($name in $names) {
            $expected = if ($name -eq $names[$id]) { 50 + 10 * $tier } else { 25 - 5 * $tier }
            if (@($tickets.Values | Where-Object { $_.ToString() -eq $name }).Count -ne $expected) {
                throw "Incorrect $name chance for $preferred at tier $tier"
            }
        }
    }
}
Write-Output 'Champion focus passed: 300 IDs, all 900 weighted tickets, uniform fallback and seed alignment.'
