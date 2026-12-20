# Exercise the compiled shop state without Unity, live saves or a running game.
$ErrorActionPreference = 'Stop'
$dll = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$type = $assembly.GetType('MonsterSanctuaryMod.VendorLedger', $true)
$read = $type.GetMethod('Read', [Reflection.BindingFlags]'Static,NonPublic')
$methods = @{}
foreach ($method in $type.GetMethods([Reflection.BindingFlags]'Instance,NonPublic,DeclaredOnly')) {
    $methods[$method.Name] = $method
}
$known = [Func[int,bool]]{ param($id) $id -in 1600000001,1600000002 }
function Read-Shop([string]$stock, [string]$version = 'RGM9') {
    [string[]]$header = "$version|1|1600000003|0|0|0||0|0,0,0,0|$stock".Split('|')
    if ($version -eq 'RGM10') { $header += 'E10,P1,S2' }
    $read.Invoke($null, @($header, $known))
}
$a = [uint32]11
$b = [uint32]::MaxValue
foreach ($seed in 1..100) {
    $initial = "$seed|11:1600000001,4294967295:1600000002"
    $shop = Read-Shop $initial 'RGM8'
    $price = $methods.PriceRoll.Invoke($shop, @($b))
    if ($methods.Sell.Invoke($shop, @($a,1600000002)) -or
        $methods.Serialize.Invoke($shop,$null) -cne $initial) { throw 'Stale sale changed stock' }
    if (!$methods.Sell.Invoke($shop, @($a,1600000001)) -or
        $methods.Sell.Invoke($shop, @($a,1600000001))) { throw 'Purchase did not settle once' }
    $saved = $methods.Serialize.Invoke($shop,$null)
    if ($saved -cne "$seed|11:0,4294967295:1600000002") { throw 'Wrong sold marker' }
    $shop = Read-Shop $saved 'RGM9'
    $shop = Read-Shop ($methods.Serialize.Invoke($shop,$null)) 'RGM10'
    if ($methods.Lookup.Invoke($shop,@($a)) -ne 0 -or
        $methods.Sell.Invoke($shop,@($a,1600000001)) -or
        $methods.PriceRoll.Invoke($shop,@($b)) -ne $price -or
        ($methods.get_LiveIds.Invoke($shop,$null) -join ',') -ne '1600000002') { throw 'Reload changed stock' }
    foreach ($win in 1..9) {
        $methods.BeginEncounter.Invoke($shop,$null)
        if ($methods.FinishEncounter.Invoke($shop,@($false))) { throw 'Loss counted' }
        $methods.BeginEncounter.Invoke($shop,$null)
        if ($methods.FinishEncounter.Invoke($shop,@($true)) -or
            $methods.FinishEncounter.Invoke($shop,@($true)) -or
            $methods.get_Wins.Invoke($shop,$null) -ne $win) { throw 'Victory counted incorrectly' }
    }
    $shop = Read-Shop "$saved||9|0" 'RGM11'
    if ($methods.Lookup.Invoke($shop,@($a)) -ne 0 -or
        $methods.PriceRoll.Invoke($shop,@($b)) -ne $price) { throw 'Nine-win reload changed stock' }
    $methods.BeginEncounter.Invoke($shop,$null)
    if (!$methods.FinishEncounter.Invoke($shop,@($true))) { throw 'Missing tenth victory' }
    $methods.Restock.Invoke($shop,$null)
    $level = Read-Shop "$saved||9|0" 'RGM11'
    $methods.BeginEncounter.Invoke($level,$null)
    $methods.Restock.Invoke($level,$null)
    if ($methods.FinishEncounter.Invoke($level,@($true)) -or
        $methods.get_Wins.Invoke($level,$null) -ne 0) { throw 'Double refresh on level gain' }
    $nextSeed = [Random]::new($seed).Next(1, [int]::MaxValue)
    if ($methods.Serialize.Invoke($shop,$null) -cne "$nextSeed|") {
        throw "Expected one seed advance and no residual rows after restock from $seed"
    }
    if ($null -ne $methods.Lookup.Invoke($shop,@($a)) -or
        $null -ne $methods.Lookup.Invoke($shop,@($b))) { throw 'Restock retained old state' }
    $methods.Remember.Invoke($shop,@($a,1600000002))
    if (!$methods.Sell.Invoke($shop,@($a,1600000002))) { throw 'Restocked item unavailable' }
}
foreach ($bad in '0|','1|1:3','1|2:0,2:0','1|1:1600000001,2:1600000001','1|2:0,3') {
    try { Read-Shop $bad }
    catch { if ($_.Exception.GetBaseException() -is [FormatException]) { continue }; throw }
    throw "Accepted malformed stock: $bad"
}
Write-Output 'Vendor checks passed: 100 purchase/reload/refill cycles and 5 malformed ledgers.'

$sale = $assembly.GetType('MonsterSanctuaryMod.VendorSale', $true)
$valid = $sale.GetMethod('Valid', [Reflection.BindingFlags]'Static,NonPublic')
$cases = 0
foreach ($quantity in -1,0,1,2,99) {
    foreach ($limit in 0,1,2) {
        foreach ($funds in -1,0,100,2147483617,2147483618,2147483647) {
            foreach ($value in -1,0,30) {
                foreach ($price in 99,100,101) {
                    foreach ($snapshot in 'original','rerolled') {
                        $expected = $quantity -eq 1 -and $limit -eq 1 -and $funds -ge 0 -and
                            $value -eq 30 -and $funds -le 2147483617 -and $price -eq 100 -and $snapshot -ceq 'original'
                        $inputs = @($quantity, $limit, $funds, $value, 100, $price, 'original', $snapshot)
                        if ($valid.Invoke($null, $inputs) -ne $expected) { throw "Incorrect sale guard: $inputs" }
                        $cases++
                    }
                }
            }
        }
    }
}
Write-Output "Vendor resale passed: $cases quantity, gold, price and item-state checks."

$stock = $assembly.GetType('MonsterSanctuaryMod.VendorStock', $true)
$terms = $stock.GetMethod('SameTerms', [Reflection.BindingFlags]'Static,NonPublic')
$cases = 0
foreach ($coupons in $false,$true) {
    foreach ($currency in $false,$true) {
        foreach ($shown in -1,0,1,5,430,2490) {
            foreach ($charged in -1,0,1,5,430,2490) {
                foreach ($roll in 'original','rerolled') {
                    $expected = $coupons -eq $currency -and $shown -gt 0 -and
                        $charged -eq $shown -and $roll -ceq 'original'
                    $inputs = @($coupons,$currency,$shown,$charged,'original',$roll)
                    if ($terms.Invoke($null, $inputs) -ne $expected) { throw "Incorrect checkout guard: $inputs" }
                    $cases++
                }
            }
        }
    }
}
Write-Output "Vendor checkout passed: $cases currency, quoted price and roll checks."
