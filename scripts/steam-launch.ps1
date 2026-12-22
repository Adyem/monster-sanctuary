# Only use this game's launch events. Never display Steam arguments or other apps' logs.
function Get-RgmLaunchEvent([string[]]$Lines, [datetime]$Since, [datetime]$Now = (Get-Date)) {
    $state = 'Unknown'
    $action = $null
    foreach ($line in $Lines) {
        if ($line -notmatch '^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\] GameAction \[AppID 814370, ActionID (\d+)\] : LaunchApp (.+)$') { continue }
        $stamp,$id,$eventText = $Matches[1],$Matches[2],$Matches[3]
        $time = [datetime]::MinValue
        if (![datetime]::TryParseExact($stamp,'yyyy-MM-dd HH:mm:ss',[Globalization.CultureInfo]::InvariantCulture,
                [Globalization.DateTimeStyles]::None,[ref]$time) -or $time -lt $Since.AddSeconds(-1)) { continue }
        if ($id -ne $action) { $state = 'Unknown'; $action = $id }
        if ($eventText -match '^waiting for user response to ShowGameArgs\b') {
            # Match the runner's eight-minute launch window. Age is not evidence of cancellation.
            $state = if ($time -le $Now.AddMinutes(-8)) { 'UnresolvedRequest' } else { 'AwaitingConfirmation' }
        }
        elseif ($eventText -match '^(changed task to |)(Cancel|Fail|Abort)') { $state = 'Stopped' }
        elseif ($eventText -match '^changed task to Completed\b') { $state = 'HandedOff' }
        elseif ($eventText -match '^(continues with user response|changed task to) ') { $state = 'Launching' }
    }
    $state
}

function Get-RgmLaunchState {
    if (Get-Process -Name 'Monster Sanctuary' -ErrorAction SilentlyContinue) { return 'Running' }
    $client = Get-Process -Name steam -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$client) { return 'Unknown' }
    try {
        $path = Join-Path (Split-Path -Parent $client.Path) 'logs/console_log.txt'
        $lines = Get-Content -LiteralPath $path -Tail 3000 -ErrorAction Stop
        Get-RgmLaunchEvent $lines $client.StartTime
    } catch { return 'Unknown' }
}

function Assert-RgmLaunchReady {
    switch (Get-RgmLaunchState) {
        Running { throw 'Close Monster Sanctuary before starting another test.' }
        AwaitingConfirmation { throw 'Steam last reported a pending Monster Sanctuary launch prompt. Resolve it before retrying.' }
        UnresolvedRequest { throw 'Old Steam launch request without a recorded outcome. No visible dialog confirmed. If none appears, exit and reopen Steam before retrying.' }
        Launching { throw 'Steam last reported Monster Sanctuary launching. Check Steam before retrying.' }
    }
}
