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
$notice = $sets.GetMethod('NoticeTier', $flags)
foreach ($prior in [Enum]::GetValues($setType)) {
    foreach ($next in [Enum]::GetValues($setType)) {
        foreach ($count in 0..6) {
            $expected = if ($prior -eq $next) { 0 } elseif ([int]$prior) { -1 }
                elseif ($count -in 1,2,3) { $count + 1 } else { 0 }
            if ($notice.Invoke($null, @($prior,$next,[int]$count)) -ne $expected) {
                throw "Incorrect notice: $prior -> $next with $count pieces"
            }
        }
    }
}
Write-Output 'Passed 175 set notice transitions.'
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
                    elseif ($key -eq 'None' -or $source.ToString() -in 'Vendor','RewardBox') { $total / 4 }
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
$changes = $type.GetMethod('TierChanges', $instance)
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
        foreach ($from in 0..6) {
            foreach ($to in 0..6) {
                $actual = $changes.Invoke($catalog, @($set, [int]$from, [int]$to))
                $expected = foreach ($tier in 2..4) {
                    if (($from -ge $tier) -eq ($to -ge $tier)) { continue }
                    $prefix = if ($from -lt $to) { $labels.Gain } else { $labels.Lose }
                    "$prefix ($tier): $($bonus.Invoke($catalog, @($set, [int]$tier)))"
                }
                if ($actual -cne (@($expected) -join "`n")) { throw "Loadout delta: $language $key $from -> $to" }
            }
        }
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
Write-Output 'Loadouts passed: 1764 localized set transitions including extra slots.'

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

# Run the same secondary scoring method as saved-team restoration.
$goal = [Activator]::CreateInstance($gear, $true)
$spare = [Activator]::CreateInstance($gear, $true)
$quality = $gear.GetMethod('MatchingQuality', $instance)
$role = [Activator]::CreateInstance($quality.GetParameters()[1].ParameterType)
$health = [Enum]::Parse($affix, 'Health')
$mana = [Enum]::Parse($affix, 'Mana')
$flat = [Enum]::Parse($affix, 'DamageReduction')
$resist = [Enum]::Parse($affix, 'DebuffResistance')
$wanted = $gear.GetField('Affixes', $instance).GetValue($goal)
$rolled = $gear.GetField('Affixes', $instance).GetValue($spare)
$strength = $gear.GetField('RollBasisPoints', $instance).GetValue($spare)
function Check-Quality([int]$expected, [bool]$immune = $false) {
    $actual = $quality.Invoke($spare, @($goal, $role, $immune))
    if ($expected -ne $actual) { throw "Team spare: expected $expected, found $actual" }
}
$wanted.Add($health)
$rolled.Add($health)
$strength.Add(10000)
foreach ($value in 8500,10000,11500) {
    $strength[0] = $value
    Check-Quality ($value * 10)
}
$gear.GetField('Implicit', $instance).SetValue($spare, $mana)
Check-Quality 103500
$gear.GetField('Enchant', $instance).SetValue($spare, $resist)
Check-Quality 103500
$null = $role.Add($mana)
Check-Quality 113500
$wanted.Add($resist)
Check-Quality 123500
Check-Quality 113500 $true
$wanted.Add($flat)
$rolled.Insert(0, $flat)
$strength.Insert(0, 8500)
Check-Quality 223500
$strength[0] = 11500
Check-Quality 223500
Write-Output 'Team quality passed: rolls, role, inherent budget, enchant, immunity and flat reduction.'

$hasModifier = $gear.GetMethod('HasModifier', $instance)
$filterItem = [Activator]::CreateInstance($gear, $true)
$randomStats = $gear.GetField('Affixes', $instance).GetValue($filterItem)
$randomStats.Add($health)
foreach ($mask in 0..7) {
    foreach ($field in 'Implicit','Gem','Enchant') {
        $bit = @{Implicit=1;Gem=2;Enchant=4}[$field]
        $value = if ($mask -band $bit) { $mana } else { $null }
        $gear.GetField($field, $instance).SetValue($filterItem, $value)
    }
    if (!$hasModifier.Invoke($filterItem, @($health)) -or
        $hasModifier.Invoke($filterItem, @($mana)) -ne ($mask -ne 0) -or
        $hasModifier.Invoke($filterItem, @($resist)) -or $randomStats.Count -ne 1) {
        throw "Modifier search mismatch for source mask $mask"
    }
}
Write-Output 'Inventory modifier search passed: all eight combinations of inherent, gem and enchant sources.'

$power = $assembly.GetType('MonsterSanctuaryMod.GearBalance', $true).GetMethod('WeaponPower', $flags)
$anchors = @{1=25;8=60;16=95;24=135;32=190;42=300}
$previousPower = 0
foreach ($level in 1..42) {
    $currentPower = $power.Invoke($null, @($level))
    if ($currentPower -le $previousPower -or ($level -gt 1 -and ($currentPower - $previousPower) -gt 11) -or
        ($anchors.ContainsKey($level) -and $currentPower -ne $anchors[$level])) { throw "Weapon curve at $level" }
    $previousPower = $currentPower
}
if ($power.Invoke($null,@(0)) -ne 25 -or $power.Invoke($null,@(43)) -ne 300) { throw 'Weapon curve bounds' }
Write-Output 'Weapon progression passed: six anchors, 42 levels and both clamp boundaries.'

$general = [Enum]::Parse($affix, 'GeneralDamage')
$rolled.Add($general)
$strength.Add(11500)
Check-Quality 223500
$null = $role.Add($general)
Check-Quality 338500
$wanted.Add($general)
Check-Quality 338500
$strength[2] = 8500
Check-Quality 308500
Write-Output 'General Damage tie-break passed: role preference, roll scaling and no duplicate credit.'
$generator = $assembly.GetType('MonsterSanctuaryMod.GearGenerator', $true)
$allowed = $generator.GetMethod('IsAllowedForEquipment', $flags)
$primary = $generator.GetMethod('IsOffensiveAffix', $flags)
if ([int]$general -ne 25 -or $primary.Invoke($null, @($general))) {
    throw 'General Damage changed save ID or replaced a primary weapon stat'
}
$rollStats = $generator.GetMethod('RollAffixes', $flags)
$magicRank = [Enum]::Parse($assembly.GetType('MonsterSanctuaryMod.GearRarity', $true), 'Magic')
$rng = [Random]::new(640)
foreach ($weapon in $true, $false) {
    if (!$allowed.Invoke($null, @($general, $weapon))) { throw "General Damage unavailable: weapon=$weapon" }
    $seen = 0
    foreach ($attempt in 1..256) {
        $pair = $rollStats.Invoke($null, @($weapon, $magicRank, $rng, $null, $null))
        if ($pair.Contains($general)) {
            $seen++
            if ($pair.Count -ne 2 -or $pair[0] -eq $pair[1] -or $primary.Invoke($null, @($pair[0])) -ne $weapon) {
                throw "Invalid General Damage combination: $pair"
            }
        }
    }
    if (!$seen) { throw "General Damage never generated: weapon=$weapon" }
    foreach ($name in 'Attack','Magic','HybridOffense') {
        if ($allowed.Invoke($null, @([Enum]::Parse($affix, $name), $weapon)) -ne $weapon) {
            throw "Primary stat restriction changed: $name"
        }
    }
}
Write-Output 'General Damage passed: save ID, secondary slot, weapon and accessory eligibility.'
$balance = $assembly.GetType('MonsterSanctuaryMod.GearBalance', $true)
$change = $balance.GetMethod('NoticeChange', $flags)
foreach ($raw in -1,0,1) {
    foreach ($applied in -1,0,1) {
        $expected = if ($raw -lt 0) { -1 } else { $applied }
        if ($change.Invoke($null,@([single]$raw,[single]$applied)) -ne $expected) {
            throw "Wrong gear hint for raw $raw and slot contribution $applied"
        }
    }
}
Write-Output 'Wearer suggestions passed: 9 raw vs applied stat changes.'
# Use the installed managed Unity math, without initializing a scene or player.
$unity = [Reflection.Assembly]::LoadFrom((Join-Path $root 'Monster Sanctuary_Data/Managed/UnityEngine.CoreModule.dll'))
$round = $unity.GetType('UnityEngine.Mathf',$true).GetMethod('RoundToInt')
$points = $balance.GetMethod('SlotPoints', $flags)
$samples = 0
foreach ($slot in 0..5) {
    foreach ($critical in $false,$true) {
        foreach ($factor in 0.5,1,1.25,1.5,2) {
            foreach ($value in -43,-41,-3,-1,0,1,3,7,9,17,40,41,43,101) {
                $amount = if ($critical) { [single]($value / 100.0) } else { [single]$value }
                $scaled = $amount
                if ($value -gt 0) { $scaled = [single]($scaled * $factor) }
                if ($slot -eq 1) { $scaled = [single]($scaled / 2) }
                if ($critical) { $scaled = [single]($scaled * 100) }
                $expected = $round.Invoke($null,@($scaled))
                $actual = $points.Invoke($null,@($amount,[single]$factor,$slot,$critical))
                if ($actual -ne $expected) {
                    throw "Wrong slot contribution: $amount x $factor, slot $slot, crit=$critical, $actual vs $expected"
                }
                $samples++
            }
        }
    }
}
Write-Output "Passed $samples Unity slot checks for flat and critical bonuses and penalties."
$contribution = $balance.GetMethod('SlotDamageBonus', $flags)
$swap = $balance.GetMethod('SwapDamage', $flags)
foreach ($slot in 0..4) {
    $weight = if ($slot -eq 1) { 0.5 } else { 1.0 }
    foreach ($before in -0.1,0,0.04,0.1) {
        foreach ($after in -0.1,0,0.05,0.1) {
            $current = [single](1.25 * (1 + $before * $weight))
            $bonus = $contribution.Invoke($null, @([single]$after, $slot))
            $projected = $swap.Invoke($null, @($current, $slot, [single]$before, [single]$after))
            if ([Math]::Abs($bonus - $after * $weight) -gt 0.00001 -or
                [Math]::Abs($projected - 1.25 * (1 + $bonus)) -gt 0.00001) {
                throw "Incorrect damage swap: slot $slot, $before -> $after"
            }
        }
    }
}
Write-Output 'Damage comparison passed: 80 main, offhand and accessory swaps.'
$outfit = $balance.GetMethod('OutfitDamage', $flags)
foreach ($mask in 0..63) {
    $values = [single[]]@(0,0,0,0,0,0)
    foreach ($i in 0..5) {
        if ($mask -band (1 -shl $i)) { $values[$i] = @(0.12,0.2,0.04,-0.1,0.06,0.08)[$i] }
    }
    $expected = (1+$values[0])*(1+$values[1]/2)*(1+$values[2])*(1+$values[3])*(1+$values[4])*(1+$values[5])-1
    if ([Math]::Abs($outfit.Invoke($null,(,$values)) - $expected) -gt 0.00001) {
        throw "Loadout damage mismatch: $mask"
    }
}
Write-Output 'Loadout damage passed: 64 combinations including empty slots, offhand and penalties.'
$support = $assembly.GetType('MonsterSanctuaryMod.LoadoutStats', $true).GetMethod('SupportFactor', $flags)
$affixType = $assembly.GetType('MonsterSanctuaryMod.GearAffix', $true)
foreach ($name in 'HealingEffect','ShieldEffect','HealingReceived','ShieldReceived') {
    $stat = [Enum]::Parse($affixType, $name)
    foreach ($dawn in 0..4) {
        foreach ($frost in 0..(5-$dawn)) {
            foreach ($wind in $false,$true) {
                $expected = 1.1 * 1.05 * 0.96
                if ($name -eq 'HealingEffect' -and $dawn -ge 2) { $expected *= 1.08 }
                if ($name -eq 'ShieldEffect' -and $frost -ge 3) { $expected *= 1.12 }
                if ($wind -and $name.EndsWith('Effect')) { $expected *= 1.20 }
                $actual = $support.Invoke($null, @($stat, [single[]]@(0.1,0.05,0,-0.04), $dawn, $frost, $wind))
                if ([Math]::Abs($actual - $expected) -gt 0.00001) {
                    throw "Support mismatch: $name dawn=$dawn frost=$frost wind=$wind"
                }
            }
        }
    }
}
Write-Output 'Loadout support passed: 160 outgoing and incoming scenarios.'
$title = $assembly.GetType('MonsterSanctuaryMod.LoadoutStats', $true).GetMethod('PageTitle', $flags)
foreach ($count in 1..26) {
    $pages = [Math]::Ceiling($count / 5)
    foreach ($page in 1..$pages) {
        $expected = if ($pages -eq 1) { 'Gear' } else { "Gear ($page/$pages)" }
        if ($title.Invoke($null, @('Gear', $count, (($page-1)*5))) -ne $expected) {
            throw "Incorrect loadout title for $count rows on page $page"
        }
    }
}
Write-Output 'Loadout page titles passed for 1-26 rows.'
$resource = $assembly.GetType('MonsterSanctuaryMod.LoadoutStats', $true).GetMethod('ResourceFactor', $flags)
foreach ($name in 'HealthPercent','ManaPercent','ManaRegeneration') {
    $stat = [Enum]::Parse($affixType, $name)
    foreach ($frost in 0..2) {
        foreach ($blight in 0..3) {
            foreach ($dawn in 0..3) {
                foreach ($unbroken in $false,$true) {
                    $expected = 1.1 * 1.04 * 1.03
                    if ($name -eq 'HealthPercent') {
                        if ($unbroken) { $expected *= 1.10 }
                        if ($frost -ge 2) { $expected *= 1.05 }
                    } elseif ($name -eq 'ManaPercent') {
                        if ($blight -ge 2) { $expected *= 1.06 }
                    } else {
                        $expected = 1.0
                        if ($blight -ge 3) { $expected *= 1.10 }
                        if ($dawn -ge 3) { $expected *= 1.08 }
                    }
                    $actual = $resource.Invoke($null, @($stat, [single[]]@(0.1,0.08,0,0.03), $frost, $blight, $dawn, $unbroken))
                    if ([Math]::Abs($actual - $expected) -gt 0.00001) {
                        throw "Resource mismatch: $name frost=$frost blight=$blight dawn=$dawn unbroken=$unbroken"
                    }
                }
            }
        }
    }
}
Write-Output 'Loadout resources passed: 288 health, mana and regeneration scenarios.'
$effect = $assembly.GetType('MonsterSanctuaryMod.LoadoutStats', $true).GetMethod('EffectBonus', $flags)
foreach ($mask in 0..63) {
    $values = [single[]]@(0,0,0,0,0,0)
    foreach ($i in 0..5) {
        if ($mask -band (1 -shl $i)) { $values[$i] = @(0.1,0.2,0.05,0.04,0.03,0.01)[$i] }
    }
    $a,$b,$c,$d,$e,$f = $values
    $remaining = (1-$a)*(1-$c)*(1-$d)*(1-$e)*(1-$f)
    $gain = (1+$a)*(1+$b)*(1+$c)*(1+$d)*(1+$e)*(1+$f)-1
    $expectedByStat = @{
        DamageReduction = 1-$remaining*(1-$b/2)
        DodgeChance = 1-$remaining*(1-$b)
        DebuffResistance = 1-$remaining*(1-$b)
        CritResistance = $a+$b+$c+$d+$e+$f
        Lifesteal = $a+$b+$c+$d+$e+$f
        BuffEffect = $gain
        DamageOverTime = $gain
        FirstHitDamage = $gain
        NonCritDamage = $gain
    }
    foreach ($name in $expectedByStat.Keys) {
        $stat = [Enum]::Parse($affixType, $name)
        $actual = $effect.Invoke($null, @($stat, $values))
        if ([Math]::Abs($actual - $expectedByStat[$name]) -gt 0.00001) {
            throw "Loadout effect mismatch: $name mask=$mask"
        }
    }
}
Write-Output 'Loadout effects passed: 576 combinations across nine effects.'
$includeHybrid = $assembly.GetType('MonsterSanctuaryMod.TeamGear',$true).GetMethod('IncludeHybrid',$flags)
$hybridStat = [Enum]::Parse($affixType,'HybridOffense')
foreach ($attackMask in 0..3) {
    foreach ($supportMask in 0..3) {
        $roles = [Activator]::CreateInstance($quality.GetParameters()[1].ParameterType)
        $scales = [Activator]::CreateInstance($quality.GetParameters()[1].ParameterType)
        foreach ($bit in 1,2) {
            $key = if ($bit -eq 1) { 'Attack' } else { 'Magic' }
            if ($attackMask -band $bit) { [void]$roles.Add([Enum]::Parse($affixType,$key)) }
            if ($supportMask -band $bit) { [void]$scales.Add([Enum]::Parse($affixType,$key)) }
        }
        $includeHybrid.Invoke($null,@($roles,$scales))
        if ($roles.Contains($hybridStat) -ne ($attackMask -eq 3) -or
            $scales.Contains($hybridStat) -ne (($attackMask -bor $supportMask) -ne $attackMask)) {
            throw "Hybrid weapon preference mismatch: attack=$attackMask support=$supportMask"
        }
    }
}
Write-Output 'Hybrid weapon preferences passed for all 16 attack and support combinations.'
$game = [Reflection.Assembly]::LoadFrom((Join-Path $root 'Monster Sanctuary_Data/Managed/Assembly-CSharp.dll'))
$debuffType = $game.GetType('BuffManager+DebuffType',$true)
$breakpoint = $assembly.GetType('MonsterSanctuaryMod.TeamGear',$true).GetMethod('Breakpoint',$flags)
$conditions = @{ EternalFlame='Burn'; FrozenGuardian='Chill'; BlightedKing='Poison' }
$checked = 0
foreach ($mask in 0..7) {
    $roles = [Activator]::CreateInstance($breakpoint.GetParameters()[2].ParameterType)
    if ($mask -band 1) { [void]$roles.Add([Enum]::Parse($affixType,'GeneralDamage')) }
    if ($mask -band 2) { [void]$roles.Add([Enum]::Parse($affixType,'HealingEffect')) }
    if ($mask -band 4) { [void]$roles.Add([Enum]::Parse($affixType,'ShieldEffect')) }
    foreach ($effect in 'None','Burn','Chill','Poison','Random','Shock','All') {
        $known = [Activator]::CreateInstance($breakpoint.GetParameters()[3].ParameterType)
        if ($effect -eq 'All') { $known.UnionWith([Enum]::GetValues($debuffType)) }
        elseif ($effect -ne 'None') { [void]$known.Add([Enum]::Parse($debuffType,$effect)) }
        foreach ($set in [Enum]::GetValues($setType)) {
            $name = $set.ToString()
            foreach ($priorCount in 0..4) {
                $expected = 0
                if ($name -ne 'None' -and $priorCount -in 1,2,3) {
                    $expected = 18
                    if (($priorCount -eq 1 -and $name -eq 'Dawnkeeper' -and ($mask -band 2)) -or
                        ($priorCount -eq 2 -and $name -eq 'FrozenGuardian' -and ($mask -band 4)) -or
                        ($priorCount -eq 3 -and $name -eq 'Dawnkeeper' -and ($mask -band 6) -eq 6) -or
                        ($priorCount -eq 3 -and $conditions.ContainsKey($name) -and ($mask -band 1) -and
                            $effect -in 'All',$conditions[$name])) { $expected = 26 }
                }
                $actual = $breakpoint.Invoke($null,@($priorCount,$set,$roles,$known))
                if ($actual -ne $expected) { throw "Set preference: $name $priorCount $mask $effect got $actual expected $expected" }
                $checked++
            }
        }
    }
}
Write-Output "Saved-team set preferences passed: $checked combinations."
$chance = $assembly.GetType('MonsterSanctuaryMod.WildHunts',$true).GetMethod('ItemChance',$flags)
foreach ($size in 1,2,7,32,63) {
    foreach ($preferred in 0..([Math]::Min(3,$size))) {
        $sum = 0.0
        foreach ($i in 1..$size) {
            $hit = [int]($i -le $preferred)
            $value = $chance.Invoke($null,@($size,1,$preferred,$hit))
            $expected = if (!$preferred) { 10.0/$size } else { 2.5/$size + 7.5*$hit/$preferred }
            if ([Math]::Abs($value-$expected) -gt 1e-9) { throw "Incorrect item odds: $size/$preferred/$i" }
            $sum += $value
        }
        if ([Math]::Abs($sum-10.0) -gt 1e-9) { throw 'Item odds changed hunt rate' }
    }
}
if ($chance.Invoke($null,@(0,0,0,0)) -ne 0 -or $chance.Invoke($null,@(10,3,2,2)) -ne 8.25) {
    throw 'Incorrect empty or duplicate-name pool odds'
}
Write-Output 'Item hunting passed: preferred and unrestricted pools, duplicate names and total drop rate.'
$share = $assembly.GetType('MonsterSanctuaryMod.WildHunts',$true).GetMethod('RareShare',$flags)
$ranks = $assembly.GetType('MonsterSanctuaryMod.GearRarity',$true)
foreach ($level in 1..42) {
    foreach ($cap in [Enum]::GetValues($ranks)) {
        $expected = if ([int]$cap -lt 2) { 0.0 } else { 0.06 + 0.31*($level-1)/41 }
        if ([Math]::Abs($share.Invoke($null,@($level,$cap))-$expected) -gt 1e-6) {
            throw "Rare+ hunt share mismatch at $level / $cap"
        }
    }
}
Write-Output 'Rare+ hunting passed: all 210 level and rarity cap combinations.'
$modifierChance = $assembly.GetType('MonsterSanctuaryMod.GearFamilies',$true).GetMethod('ModifierChance',$flags)
$rng = [Random]::new(6454)
foreach ($family in 'Katana','Bracelet','Bow','Helmet') {
    $weapon = $family -in 'Katana','Bow'
    $targetStat = if ($weapon) { 'CritChance' } else { 'ShieldEffect' }
    $target = [Enum]::Parse($affixType,$targetStat)
    foreach ($rank in [Enum]::GetValues($ranks)) {
        $sum = 0.0
        foreach ($stat in [Enum]::GetValues($affixType)) {
            $p = $modifierChance.Invoke($null,@($family,$weapon,$target,$stat,$rank))
            if ($p -lt 0 -or $p -gt 1 -or (!$allowed.Invoke($null,@($stat,$weapon)) -and $p -ne 0)) {
                throw "Impossible odds: $family / $stat / $rank"
            }
            $sum += $p
        }
        if ([Math]::Abs($sum-1-[int]$rank) -gt 1e-8) { throw "Wrong slot total: $family / $rank" }
        $probability = $modifierChance.Invoke($null,@($family,$weapon,$target,$target,$rank))
        $seen = 0
        for ($i=0; $i -lt 1024; $i++) {
            $roll = $rollStats.Invoke($null,@($weapon,$rank,$rng,$family,$target))
            if ($roll.Contains($target)) { $seen++ }
        }
        if ([Math]::Abs($seen/1024.0-$probability) -gt 0.065) { throw "Seeded odds mismatch: $family / $rank" }
    }
}
Write-Output 'Modifier odds passed: 520 stat probabilities and 20,480 seeded gear rolls.'
$joint = $assembly.GetType('MonsterSanctuaryMod.WildHunts',$true).GetMethod('JointChance',$flags)
$attackStat = [Enum]::Parse($affixType,'Attack')
$critStat = [Enum]::Parse($affixType,'CritChance')
$commonOnly = [single[]]@(1,0,0,0,0)
$mixedRanks = [single[]]@(0.75,0.25,0,0,0)
foreach ($poolSize in 3,10,50) {
    foreach ($preferred in 0,1,2) {
        foreach ($favored in $true,$false) {
            if ($favored -and !$preferred) { continue }
            $itemPct = if (!$preferred) { 10.0/$poolSize } elseif ($favored) { 7.5/$preferred+2.5/$poolSize } else { 2.5/$poolSize }
            $arguments = @($poolSize,$preferred,$favored,'Katana',$true,$critStat)
            $attackPct = $joint.Invoke($null,($arguments + @($attackStat,$mixedRanks)))
            $critPct = $joint.Invoke($null,($arguments + @($critStat,$mixedRanks)))
            # 23 utility stats, +2 tickets for Katana's crit damage, +4 for species preference.
            if ([Math]::Abs($attackPct-$itemPct*0.6) -gt 1e-8 -or
                [Math]::Abs($critPct-$itemPct*0.25*5/29) -gt 1e-8 -or
                $joint.Invoke($null,($arguments + @($critStat,$commonOnly))) -ne 0 -or
                $joint.Invoke($null,@($poolSize,$preferred,$favored,'Bracelet',$false,$null,$attackStat,$mixedRanks)) -ne 0) {
                throw "Combined hunt odds mismatch: $poolSize / $preferred / $favored"
            }
        }
    }
}
Write-Output 'Combined hunting passed: 60 joint probability checks across 15 item pools.'
