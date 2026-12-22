# Run against the Release callback guard without invoking Unity or touching a save.
$ErrorActionPreference = 'Stop'
$dll = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$type = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll)).GetType('MonsterSanctuaryMod.SalvageSession', $true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$review = $type.Assembly.GetType('MonsterSanctuaryMod.BatchReview', $true)
$choose = $review.GetMethod('Choose',$flags)
function CheckChoice([int]$index, [string]$action) {
    if ($choose.Invoke($page,@($index)).ToString() -ne $action) {
        throw "Wrong batch action: size $length, button $index, expected $action"
    }
}
foreach ($length in 1..25) {
    $page = $review.GetConstructors($flags)[0].Invoke(@($length))
    $prices = [int[]](1..$length | ForEach-Object { 100000000 + $_ })
    $quote = $review.GetMethod('QuoteGold',$flags)
    $expectedGold = [long]($prices | Measure-Object -Sum).Sum
    if ($quote.Invoke($page,(,$prices)) -ne $expectedGold) { throw 'Incorrect initial gold or overflow' }
    for ($offset=0; $offset -lt $length; $offset+=4) {
        $rows = [Math]::Min(4,$length-$offset)
        $last = $offset+$rows -eq $length
        $button = $rows + 1 + [int]($length -gt 4)
        CheckChoice -1 Cancel
        CheckChoice 0 Cancel
        CheckChoice $button $(if ($last) { 'Confirm' } else { 'Cancel' })
        CheckChoice ($button+1) Cancel
        foreach ($index in 1..$rows) {
            CheckChoice $index Review
            $expectedGold -= $prices[$offset+$index-1]
            if ($quote.Invoke($page,(,$prices)) -ne $expectedGold) { throw 'Excluded item in merchant quote' }
            if ($review.GetMethod('Includes',$flags).Invoke($page,@(($offset+$index-1))) -or
                $review.GetProperty('Count',$flags).GetValue($page) -ne ($length-$offset-$index)) {
                throw 'Incorrect salvage toggle or count'
            }
        }
        CheckChoice $button Cancel
        if ($last) {
            CheckChoice 1 Review
            if ($quote.Invoke($page,(,$prices)) -ne $prices[$offset]) { throw 'Restored wrong merchant row' }
            CheckChoice $button Confirm
        }
        if ($length -gt 4) { CheckChoice ($rows+1) Review }
    }
    if ($review.GetProperty('Offset',$flags).GetValue($page) -ne 0 -or
        $review.GetProperty('Count',$flags).GetValue($page) -ne 1) { throw 'Wrapping lost exclusions' }
}
Write-Output 'Smith and merchant review passed: 25 batch sizes, exclusions, cancellation, page wrap and empty selections.'
$ctor = $type.GetConstructors($flags)[0]
$listen = $type.GetMethod('Listen', $flags)
$finish = $type.GetMethod('Finish', $flags)
function Listen([Action[int]]$handler) { $listen.Invoke($session, @($handler)) }

$counts = @{ resume = 0; destroy = 0; inspect = 0; cancel = 0 }
$resume = [Action]{ $counts.resume++ }
$session = $ctor.Invoke(@($resume))
$destroy = [Action[int]]{ param($choice)
    if ($choice -eq 1) { $counts.destroy++ }
    $finish.Invoke($session, $null)
}
foreach ($i in 1..100) {
    $cancel = Listen { param($choice)
        if ($choice -eq 1) { $counts.destroy++ } else { $counts.cancel++ }
    }
    $cancel.Invoke(-1)
    $cancel.Invoke(1)
    $quote = Listen $destroy
    $details = Listen { $counts.inspect++ }
    $quote.Invoke(1)
    $details.Invoke(0)
    $details.Invoke(0)
}
if ($counts.resume -or $counts.destroy -or $counts.inspect -ne 100 -or $counts.cancel -ne 100) {
    throw 'Stale or repeated input reached an inactive handler.'
}
$confirm = Listen $destroy
$confirm.Invoke(1)
$confirm.Invoke(1)
$finish.Invoke($session, $null)
(Listen $destroy).Invoke(1)
if ($counts.resume -ne 1 -or $counts.destroy -ne 1) { throw 'Duplicate disposal or reward continuation.' }

$session = $ctor.Invoke(@($resume))
$bad = Listen { throw 'simulated popup failure' }
try { $bad.Invoke(1) } catch { if ($_.Exception.ToString() -notmatch 'simulated popup failure') { throw } }
$bad.Invoke(1)
if ($counts.resume -ne 2) { throw 'Failed menu did not resume exactly once.' }
Write-Host 'Battle salvage callbacks passed: 100 cancel/reopen cycles, stale quotes, double confirm and failure recovery.'

$materials = $type.Assembly.GetType('MonsterSanctuaryMod.ForgeMaterials', $true)
$yield = $materials.GetMethod('Yield',[Reflection.BindingFlags]'Static,NonPublic')
$rank = $type.Assembly.GetType('MonsterSanctuaryMod.GearRarity',$true)
$scraps = foreach ($rarity in 0,1,2,0,1,2) {
    $gain = $yield.Invoke($null,@([Enum]::ToObject($rank,$rarity)))
    $materials.GetField('Scrap',$flags).GetValue($gain)
}
$toggle = $review.GetMethod('ToggleInspected',$flags)
foreach ($mask in 0..63) {
    $page = $review.GetConstructors($flags)[0].Invoke(@(6))
    $expected = @()
    $cost = 0
    foreach ($i in 0..5) {
        if ($i -eq 4) { CheckChoice 5 Review }
        if ($mask -band (1 -shl $i)) {
            $expected += $i
            $cost += @(1,2,4,1,2,4)[$i]
        } else { $toggle.Invoke($page,@($i)) }
    }
    CheckChoice 3 Review
    CheckChoice 5 Review
    $selected = $review.GetMethod('SelectedIndices',$flags).Invoke($page,$null)
    $actual = 0
    foreach ($i in $selected) { $actual += $scraps[$i] }
    if (($selected -join ',') -ne ($expected -join ',') -or $actual -ne $cost) {
        throw "Battle review changed drop identity or scrap for mask $mask"
    }
    CheckChoice 4 $(if ($mask) { 'Confirm' } else { 'Cancel' })
}
Write-Host 'Passed all 64 mixed-rarity battle selections and payouts across two pages.'
$make = $materials.GetConstructors($flags)[0]
$fits = $materials.GetMethod('CanReceive', $flags)
$cases = 0
foreach ($gain in @(@(5,0,0), @(8,1,0), @(15,0,1), @(28,1,1))) {
    $reward = $make.Invoke($gain)
    foreach ($scrap in 0,4,5,8,15,28) {
        foreach ($arcane in 0,1) {
            foreach ($legendary in 0,1) {
                $balance = $make.Invoke(@(([int]::MaxValue - $scrap), ([int]::MaxValue - $arcane), ([int]::MaxValue - $legendary)))
                $expected = $gain[0] -le $scrap -and $gain[1] -le $arcane -and $gain[2] -le $legendary
                if ($fits.Invoke($balance, @($reward)) -ne $expected) { throw 'Incorrect salvage capacity check' }
                $cases++
            }
        }
    }
}
Write-Host "Passed $cases forge payout capacity checks."
