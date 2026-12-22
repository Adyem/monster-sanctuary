$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/steam-launch.ps1"
$since = [datetime]::new(2026,1,1,10,0,0)
$prefix = '[2026-01-01 10:01:00] GameAction [AppID 814370, ActionID 10] : LaunchApp '
$pending = $prefix + 'waiting for user response to ShowGameArgs "-rgmSelfTest"'
$ok = $prefix + 'continues with user response "ShowGameArgs"'
$done = $prefix + 'changed task to Completed with ""'
function Expect([string]$state,[string[]]$lines,[int]$seconds = 120) {
    $result = Get-RgmLaunchEvent $lines $since $since.AddSeconds($seconds)
    if ($result -cne $state) { throw "Expected $state, got $result" }
}
Expect Unknown @()
Expect Unknown @($pending.Replace('10:01:00','09:59:58'))
Expect Unknown @($pending.Replace('814370','12345'))
Expect Unknown @($pending.Replace('2026-01','2026-99'))
Expect AwaitingConfirmation @($pending,$done.Replace('814370','12345'))
Expect Launching @($pending,$ok)
Expect HandedOff @($pending,$ok,$done)
Expect AwaitingConfirmation @($done,$pending.Replace('ActionID 10','ActionID 11'))
Expect AwaitingConfirmation @($pending) 539
Expect UnresolvedRequest @($pending) 540
Expect UnresolvedRequest @($pending,$done.Replace('814370','12345')) 5400
Expect HandedOff @($pending,$ok,$done) 5400
Expect AwaitingConfirmation @($pending,$pending.Replace('10:01:00','11:29:00').Replace('ActionID 10','ActionID 11')) 5400
foreach ($reason in 'Cancelled','Failed','Aborted') {
    Expect Stopped @($pending,($prefix + "changed task to $reason"))
}
foreach ($status in 'Running','AwaitingConfirmation','UnresolvedRequest','Launching','Unknown','Stopped','HandedOff') {
    function Get-RgmLaunchState { $status }
    $blocked = $false
    try { Assert-RgmLaunchReady } catch { $blocked = $true }
    if ($blocked -ne ($status -in 'Running','AwaitingConfirmation','UnresolvedRequest','Launching')) { throw "Wrong guard for $status" }
}
Write-Output 'Steam preflight passed: 16 launch histories and 7 guard states. No game launched.'
