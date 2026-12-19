# Run against the Release callback guard without invoking Unity or touching a save.
$ErrorActionPreference = 'Stop'
$dll = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$type = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll)).GetType('MonsterSanctuaryMod.SalvageSession', $true)
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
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
