# Exercise the compiled rules without loading Unity, Steam, or a save.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $root 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$prices = $assembly.GetType('MonsterSanctuaryMod.GearPrices', $true)
$rarity = $assembly.GetType('MonsterSanctuaryMod.GearRarity', $true)
$gold = $prices.GetMethod('Gold', [Reflection.BindingFlags]'Static,NonPublic')
$vary = $prices.GetMethod('Vary', [Reflection.BindingFlags]'Static,NonPublic')
$breakdown = $prices.GetMethod('PriceBreakdown', [Reflection.BindingFlags]'Static,NonPublic')
$rates = [ordered]@{ Common = 100; Magic = 125; Rare = 170; Epic = 240; Legendary = 400 }
if (([Enum]::GetNames($rarity) -join ',') -cne ($rates.Keys -join ',')) {
    throw 'Update the price fixtures for the new rarity tiers.'
}
$checks = 0
foreach ($level in 0..43) {
    $effective = [Math]::Max(1, [Math]::Min(42, $level))
    $minimum = [int](10 * [Math]::Ceiling((100 + 45 * $effective) / 8.0))
    foreach ($stock in @(0, 250, ($minimum - 1), $minimum, ($minimum + 1), 5001)) {
        $basis = [Math]::Max($stock, $minimum)
        $previous = 0
        foreach ($name in $rates.Keys) {
            $tier = [Enum]::Parse($rarity, $name)
            $expected = if ($name -eq 'Common') { $basis } else {
                10 * [Math]::Ceiling($basis * $rates[$name] / 1000.0)
            }
            $actual = $gold.Invoke($null, @([int]$stock, [int]$level, $tier))
            if ($actual -ne $expected -or $actual -le $previous) {
                throw "Level $level, stock $stock, $name expected $expected gold, got $actual after $previous."
            }
            $low = $vary.Invoke($null, @($actual, -500))
            $high = $vary.Invoke($null, @($actual, 500))
            $margin = [Math]::Floor($expected / 20.0)
            if ($low -ne $expected - $margin -or $high -ne $expected + $margin -or
                $low -le $previous -or $vary.Invoke($null, @($actual, 0)) -ne $expected) {
                throw "Incorrect 5% spread or overlapping tiers for $name at level $level"
            }
            $previous = $high
            if ($breakdown.Invoke($null, @($actual, $low)) -cne "$actual - $margin = $low G" -or
                $breakdown.Invoke($null, @($actual, $high)) -cne "$actual + $margin = $high G" -or
                $breakdown.Invoke($null, @($actual, $actual)) -cne "$actual G") {
                throw "Incorrect price explanation for $name at level $level"
            }
            $checks++
        }
    }
}
Write-Output "Passed $checks gold price checks."

$footer = $assembly.GetType('MonsterSanctuaryMod.ShopFooter', $true)
$compose = $footer.GetMethod('Compose', [Reflection.BindingFlags]'Static,NonPublic')
$cases = 0
foreach ($suffix in '', "`nFirst shield heals.", "`nPower`nRelic Echo") {
    foreach ($price in '', '319 G  |  ', '320 - 1 = 319 G  |  ', '10000 + 500 = 10500 G  |  ') {
        foreach ($action in 'Inspect rolls', 'Compare') {
            $stats = 'Magic  |  iLvl 2   +19 Attack / +12 Defense'
            foreach ($binding in 'F','Right Shoulder','A','Interact','F') {
                $hint = "${binding}: $action"
                $result = $compose.Invoke($null, @("$stats$suffix", $price, $hint))
                if ($result -cne "$stats  |  $price$hint$suffix") { throw "Shop footer changed: $result" }
                $cases++
            }
        }
    }
}
Write-Output "Passed $cases shop hint layouts for gold, coupon, compare and inspection."
