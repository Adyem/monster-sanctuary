$ErrorActionPreference = 'Stop'
$dll = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$type = $assembly.GetType('MonsterSanctuaryMod.GearJournal', $true)
$record = $assembly.GetType('MonsterSanctuaryMod.GearRecord', $true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$read = $type.GetMethod('Read', [Reflection.BindingFlags]'Static,NonPublic')
$write = $type.GetMethod('Serialize', $flags)
$add = $type.GetMethod('Record', $flags, $null, [type[]]@($record), $null)
$item = [Activator]::CreateInstance($record, $true)
$power = $record.GetField('LegendaryEffect', $flags)
$set = $record.GetField('Set', $flags)
$echo = $record.GetField('RelicEchoEquipmentId', $flags)
$journal = $read.Invoke($null,@(''))
$add.Invoke($journal,@($item))
if ($write.Invoke($journal,$null)) { throw 'Empty gear discovered' }
foreach ($i in 1..61) {
    $power.SetValue($item,[Enum]::ToObject($power.FieldType,[int]$i))
    $set.SetValue($item,[Enum]::ToObject($set.FieldType,[int](1 + $i % 4)))
    $echo.SetValue($item,[int](10 + $i % 2))
    $add.Invoke($journal,@($item))
    $add.Invoke($journal,@($item))
}
$snapshot = $write.Invoke($journal,$null)
$expected = @('E10','E11','S1','S2','S3','S4') + @(1..61 | ForEach-Object { "P$_" })
if ($snapshot -cne (($expected | Sort-Object) -join ',')) { throw 'Missing or duplicate discoveries' }
$restored = $read.Invoke($null,@($snapshot))
if ($write.Invoke($restored,$null) -cne $snapshot -or $write.Invoke($read.Invoke($null,@('')),$null)) {
    throw 'Journal changed on reload or leaked to new game'
}
foreach ($invalid in 'P0','S0','E0','P62','S5','P1,P1','P3,','E2147483648','P01','X2','S-1','E') {
    try { $read.Invoke($null,@($invalid)) }
    catch { if ($_.Exception.GetBaseException() -is [FormatException]) { continue }; throw }
    throw "Invalid journal accepted: $invalid"
}
Write-Output 'Journal passed: 61 powers, 4 sets, 2 Echoes, deduplication, reload, isolation and 12 invalid inputs.'

$forge = $assembly.GetType('MonsterSanctuaryMod.GearForge', $true)
$static = [Reflection.BindingFlags]'Static,NonPublic'
$allowed = $forge.GetMethod('CanAttune', $static)
$price = $forge.GetField('AttuneCost', $static).GetValue($null)
$amounts = 'Scrap','Arcane','Legendary' | ForEach-Object { $price.GetType().GetField($_, $flags).GetValue($price) }
if (($amounts -join ',') -ne '30,2,1') { throw 'Set price changed' }
$rarity = $record.GetField('Rarity', $flags)
$tiers = [Enum]::GetValues($rarity.FieldType)
$sets = [Enum]::GetValues($set.FieldType)
$cases = 0
foreach ($mask in 0..15) {
    $found = @(1..4 | Where-Object { $mask -band (1 -shl ($_ - 1)) } | ForEach-Object { "S$_" })
    $book = $read.Invoke($null, @($found -join ','))
    foreach ($rank in $tiers) {
        $rarity.SetValue($item,$rank)
        foreach ($old in $sets) {
            $set.SetValue($item,$old)
            foreach ($next in $sets) {
                foreach ($cap in $tiers) {
                    $expect = $rank.ToString() -eq 'Legendary' -and $cap.ToString() -eq 'Legendary' -and
                        $next -ne $old -and $found -contains "S$([int]$next)"
                    if ($allowed.Invoke($null,@($item,$next,$cap,$book)) -ne $expect) {
                        throw "Set attunement mismatch: mask $mask, $rank, $old -> $next, cap $cap"
                    }
                    $cases++
                }
            }
        }
    }
}
Write-Output "Passed $cases set attunement eligibility checks."

$arena = $assembly.GetType('MonsterSanctuaryMod.ArenaMilestones', $true)
$minimum = $arena.GetMethod('MinimumRoll', $static)
$pick = $arena.GetMethod('Pick', $static)
$pool = [Array]::CreateInstance($power.FieldType, 3)
foreach ($i in 0..2) { $pool[$i] = [Enum]::ToObject($power.FieldType, (29 + $i)) }
foreach ($gain in -1..120) {
    foreach ($rank in $tiers) {
        $floor = if ($rank.ToString() -ne 'Legendary' -or $gain -lt 84) { 8500 }
                 elseif ($gain -lt 96) { 10000 } else { 10500 }
        if ($minimum.Invoke($null,@([int]$gain,$rank)) -ne $floor) { throw "Wrong Arena floor: $rank +$gain" }
    }
}
foreach ($mask in 0..7) {
    $found = @(0..2 | Where-Object { $mask -band (1 -shl $_) } | ForEach-Object { "P$(29 + $_)" })
    $book = $read.Invoke($null, @($found -join ','))
    foreach ($gain in 60,71,72,84,96,120) {
        $choices = @($pool | Where-Object { $gain -lt 72 -or $mask -eq 7 -or "P$([int]$_)" -notin $found })
        $rng = [Random]::new(172)
        $control = [Random]::new(172)
        foreach ($i in 1..64) {
            $actual = $pick.Invoke($null, @($rng,$pool,$gain,$book))
            if ($actual -ne $choices[$control.Next($choices.Count)]) { throw "Wrong Arena power: $mask +$gain" }
        }
        if ($rng.Next() -ne $control.Next() -or $write.Invoke($book,$null) -cne ($found -join ',')) {
            throw 'Power selection advanced extra draws or recorded an undelivered prize'
        }
    }
}
Write-Output 'Arena checks passed: 610 quality floors and 3072 seeded power picks across 8 discovery histories.'
