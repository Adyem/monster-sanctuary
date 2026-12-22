param([Parameter(Mandatory)][string[]]$Runs, [switch]$Breakdown, [switch]$Durability, [switch]$TankTarget, [switch]$Stacks, [switch]$Rotation, [switch]$Loadouts, [switch]$Actors,
    [switch]$Ramp, [switch]$SwapSides, [switch]$Opening, [switch]$GearSweep, [switch]$Reserves,
    [switch]$ShieldLoss, [switch]$PeakSeries, [switch]$Matchups, [switch]$RegressionRows, [switch]$Mechanics, [ValidateRange(1,90)][int]$Rounds,
    [switch]$FirstFocus)
if ($FirstFocus -and (!$Rotation -or $Runs.Count -ne 1)) { throw 'Inspect one focus probe with -Rotation.' }
if ($RegressionRows -and $Mechanics) { throw 'Select only one report.' }
if ($RegressionRows -or $Mechanics) { $Matchups = $true }
if ($Matchups -and $Rounds) { throw 'Matchups require whole fights.' }
if ($GearSweep) { $Opening = $true }
if ($Rounds -and ($Rotation -or $Loadouts)) { throw 'Fixed rounds require a paired aggregate report.' }
if (@($Actors,$Ramp,$SwapSides,$Opening,$Loadouts,$Rotation,$Breakdown,($Durability -or $TankTarget),$Stacks,$Reserves,$ShieldLoss,$PeakSeries,$Matchups | Where-Object { $_ }).Count -gt 1) {
    throw 'Select only one report.'
}
if ($TankTarget -or $PeakSeries -or $Matchups) { $Durability = $true }
if ($Opening -and $Rounds) { throw 'Opening always uses the first round.' }
if ($Actors -or $Ramp -or $Opening) { $Rotation = $true }
function Read-Stacks($moves, [string]$key) {
    $pattern = '(?:^| )' + [regex]::Escape($key) + '=(\d+)'
    $counts = foreach ($move in $moves) {
        if ($move.effects -cmatch $pattern) { [int]$Matches[1] } else { 0 }
    }
    $counts -join ','
}
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../BepInEx'
$build = (Get-FileHash (Join-Path $root 'plugins/MonsterSanctuaryMod.dll')).Hash
if ($Durability -or $Loadouts) {
    & "$PSScriptRoot/test-balance-trials.ps1" | Out-Null
    $snapshots = Import-Csv (Join-Path $root 'config/gear-trials.csv') | Where-Object level -eq 42
}
function Confirm-TrialGear($builds, $lineup, $run, $label) {
    if ($builds.Count -ne 3 -or $lineup.Count -ne 3) { throw "Missing gear evidence: $run" }
    $meals = @($steps -cmatch "^meals $label ")
    if ($lineup[0].PSObject.Properties['meals'] -or $meals.Count) {
        if ($meals.Count -ne 3) { throw "Incomplete meal evidence: $run / $label" }
        foreach ($seat in 0..2) {
            if (!$lineup[$seat].meals -or $meals[$seat] -cne "meals $label $seat $($lineup[$seat].meals)") {
                throw "Meals differ from stat trial: $run / $label seat $seat"
            }
        }
    }
    foreach ($seat in 0..2) {
        $actor = $lineup[$seat]
        $expectedGear = @($actor.weapon,$actor.accessory1,$actor.accessory2,$actor.accessory3) -join '|'
        if (($builds[$seat] -split ' / ',2)[1] -cne $expectedGear) {
            throw "Equipment differs from stat trial: $run / $($actor.species) / seat $seat"
        }
    }
}

$profiles = @(& "$PSScriptRoot/trial-profiles.ps1")
if ($Matchups) { . "$PSScriptRoot/matchup-metrics.ps1" }
$rows = foreach ($run in $Runs) {
    if ($run -notmatch '^story-[a-f0-9]{32}$') { throw "Invalid run: $run" }
    $dir = Join-Path $root "config/menu-review/$run"
    function Read-Trial($file) { Get-Content -LiteralPath (Join-Path $dir $file) }
    if (!(Test-Path "$dir/complete.txt") -or (Test-Path "$dir/failed.txt")) { throw "Incomplete: $run" }
    $launch = $dir
    if (Test-Path "$dir/return-from.txt") {
        $parentId = (Get-Content -Raw -LiteralPath "$dir/return-from.txt").Trim()
        if ($parentId -cnotmatch '^story-[a-f0-9]{32}$' -or $parentId -eq $run) { throw "Invalid return origin: $run" }
        $launch = Join-Path $root "config/menu-review/$parentId"
        if (!(Test-Path "$launch/complete.txt") -or (Test-Path "$launch/failed.txt") -or
            (Test-Path "$launch/return-from.txt")) { throw "Incomplete return origin: $run" }
        foreach ($file in 'steps.log','benchmark.txt','result.csv','build.txt','original/checksums.txt') {
            $source = if ($file -in 'build.txt','original/checksums.txt') { $launch } else { "$launch/return-leg" }
            if ((Get-FileHash "$source/$file").Hash -cne (Get-FileHash "$dir/$file").Hash) {
                throw "Changed return evidence: $run / $file"
            }
        }
    }
    if ((Test-Path "$launch/unity.log") -and (Select-String -LiteralPath "$launch/unity.log" -Pattern '^[\w.]*Exception:' -Quiet)) {
        throw "Unity exception during battle: $run"
    }
    $identity = Read-Trial build.txt
    if ($identity[0] -ne 'Benchmark' -or !$identity[1].EndsWith(" $build")) { throw "Wrong build: $run" }
    $pair = foreach ($file in 'story.dat','items.gear') { (Get-FileHash "$dir/original/$file").Hash }
    if (($pair -join ':') -cne ((Read-Trial original/checksums.txt) -join ':')) { throw "Changed inputs: $run" }
    $data = @(Import-Csv "$dir/result.csv")
    $r = $data[0]
    $inputs = @($r.team,$r.variant,$r.seed,$r.region)
    if ($r.PSObject.Properties['battleSeed']) {
        if ($r.battleSeed -notmatch '^[1-9]\d*$') { throw "Invalid battle seed: $run" }
        $inputs += $r.battleSeed
    } else {
        $r | Add-Member NoteProperty battleSeed $r.seed
    }
    if ($r.rival) { $inputs += @($r.rival,$r.rivalVariant) }
    if ($data.Count -ne 1 -or $r.team -cnotin $profiles.team -or $r.seed -notmatch '^[1-9]\d*$' -or
        $r.outcome -notin 'win','loss' -or ($inputs -join ':') -cne ((Read-Trial benchmark.txt) -join ':')) {
        throw "Invalid result: $run"
    }
    $steps = Read-Trial steps.log
    if (($steps -cmatch '^nativeKeeper ') -or (Test-Path "$dir/keeper-rosters.txt")) {
        throw "Native six-monster tests cannot enter three-monster comparisons: $run"
    }
    $probeLines=@($steps -cmatch '^firstFocus ')
    if ($FirstFocus) {
        if (!(Test-Path "$dir/first-focus.txt") -or $probeLines.Count -ne 1 -or
            $probeLines[0] -cnotmatch '^firstFocus [012] [012]$' -or
            $r.team -cne 'poison' -or $r.rival -cne 'slime' -or $steps -cnotcontains 'policy roles-v1') {
            throw "Invalid first focus probe: $run"
        }
    } elseif ($probeLines.Count -or (Test-Path "$dir/first-focus.txt")) {
        throw "First focus probe cannot enter baseline: $run"
    }
    $openingRules=@($steps -cmatch '^keeperOpeningRule ')
    if ($r.rival -and !$openingRules.Count -and (Read-Trial complete.txt) -cmatch '^v(\d+\.\d+\.\d+) ' -and
        [version]$Matches[1] -ge [version]'0.64.76') { throw "Missing opening rule marker: $run" }
    if ($openingRules.Count -or ($steps -cmatch '^keeperOpening ')) {
        if (!$r.rival -or $openingRules.Count -ne 1 -or $openingRules[0] -cne 'keeperOpeningRule offline 2') {
            throw "Invalid opening rule: $run"
        }
        $stopped=$false
        $replied=$false
        $acted=0
        foreach ($line in $steps) {
            if ($line -cmatch '^keeperOpening ') {
                if ($line -cne 'keeperOpening stop 2' -or $stopped -or $replied -or $acted -ne 2) { throw "Invalid opening stop: $run" }
                $stopped=$true
            }
            if ($replied) { continue }
            if ($line -cmatch '^action ') {
                $acted++
                if ($acted -gt 2) { throw "Excess opening actions: $run" }
            }
            if ($line -cmatch '^rivalMove ') {
                if ($acted -eq 2 -and !$stopped) { throw "Missing opening stop: $run" }
                $replied=$true
            }
        }
    }
    $r | Add-Member NoteProperty openingRule $(if ($openingRules.Count) { 'offline-2' } else { 'legacy' })
    if ($openingRules.Count -and @($steps -ceq 'keeperFormulas native 7').Count -ne 1) {
        throw "Missing native formula marker: $run"
    }
    $rules=@($steps -cmatch '^keeperInfinityRule ')
    $grants=@($steps -cmatch '^keeperInfinity ')
    if ($r.rival -and !$rules.Count -and (Read-Trial complete.txt) -cmatch '^v(\d+\.\d+\.\d+) ' -and
        [version]$Matches[1] -ge [version]'0.64.75') { throw "Missing Infinity rule marker: $run" }
    if ($rules.Count -or $grants.Count) {
        if (!$r.rival -or $rules.Count -ne 1 -or $rules[0] -cne 'keeperInfinityRule offline 10') {
            throw "Invalid Infinity ruleset: $run"
        }
        $seenInfinity=@{}
        # A stack logged after the actor moves cannot validate that decision.
        foreach ($line in ($steps -cmatch '^(keeperInfinity |state |rivalMove )')) {
            if ($line.StartsWith('keeperInfinity ')) {
                if ($line -cnotmatch '^keeperInfinity (\d+) (ally|enemy) ([012]) (\d+) (\d+)$' -or
                    [int]$Matches[1] -lt 10 -or [int]$Matches[1] -ge [int]$r.turns -or
                    [int]$Matches[5] -ne 1+[int]$Matches[4]) { throw "Invalid Infinity grant: $run" }
                $key="$($Matches[1])/$($Matches[2])/$($Matches[3])"
                if ($seenInfinity.ContainsKey($key)) { throw "Duplicate Infinity grant: $run" }
                $seenInfinity[$key]=$true
                continue
            }
            if ($line -cmatch '^state (\d+) \d+ ally ([012]) [1-9]\d* ') { $side='ally' }
            elseif ($line -cmatch '^rivalMove (\d+) ([012]) ') { $side='enemy' }
            else { continue }
            if ([int]$Matches[1] -ge 10 -and !$seenInfinity.ContainsKey("$($Matches[1])/$side/$($Matches[2])")) {
                throw "Missing Infinity upkeep: $run"
            }
        }
    }
    $r | Add-Member NoteProperty infinityRule $(if ($rules.Count) { 'offline-10' } else { 'legacy' })
    if ($rules.Count) {
        foreach ($side in 'ally','enemy') {
            $sideGrants=@($grants -cmatch "^keeperInfinity \d+ $side ")
            $counts=@($sideGrants | ForEach-Object { [int]$_.Split(' ')[5] })
            $turnsWithGrant=@($sideGrants | ForEach-Object { [int]$_.Split(' ')[1] } | Sort-Object -Unique)
            $r | Add-Member NoteProperty "${side}InfinityTurns" $turnsWithGrant
            $r | Add-Member NoteProperty "${side}InfinityPeak" $(if ($counts.Count) { ($counts | Measure-Object -Maximum).Maximum } else { 0 })
        }
    }
    $tactical = Test-Path "$dir/tactics.txt"
    $policy = @($steps -cmatch '^policy ')
    $choicesAI = @($steps -cmatch '^tactic ')
    $policyName = 'native'
    if ($tactical) {
        $policyName = Read-Trial tactics.txt
        if ($policyName -cnotin 'roles-v1','buff-only','cut-only','buff-cut' -or $policy.Count -ne 1 -or $policy[0] -cne "policy $policyName" -or
            $steps -ccontains 'invalidTactic' -or $r.rival -cnotin 'slime','critical','plaincrit','poison') { throw "Invalid practice policy: $run" }
        if ($policyName -ne 'roles-v1' -and ($r.rival -cnotin 'critical','plaincrit' -or $steps -cnotcontains 'targetTrace 1' -or
            ($steps -cmatch '^tacticSupport ' | Where-Object { $policyName -eq 'cut-only' -or $_ -cne 'tacticSupport 0 1 2' }))) {
            throw "Invalid opening probe: $run"
        }
    } elseif ($policy.Count -or $choicesAI.Count) { throw "Missing practice policy: $run" }
    $r | Add-Member NoteProperty policy $policyName
    $speed = @($steps -cmatch '^combatSpeed ')
    $fast = Test-Path "$dir/fast-practice.txt"
    if ($speed.Count -gt 1 -or ($speed.Count -and $speed[0] -cnotmatch '^combatSpeed (1|1\.25|1\.5|1\.75|2|2\.5|3)$') -or
        ($fast -and ($speed.Count -ne 1 -or $speed[0] -cne 'combatSpeed 3'))) {
        throw "Invalid practice speed: $run"
    }
    $r | Add-Member NoteProperty speedMode "$fast/$($speed[0])"
    $rivalBuilds = @($steps -cmatch '^rivalBuild ')
    $scriptBuilds = @($steps -cmatch '^scriptBuild ' -creplace '^scriptBuild ', 'rivalBuild ')
    $rivalActions = @($steps -cmatch '^rivalMove ')
    $targetTrace = @($steps -cmatch '^targetTrace ')
    $rivalTargets = @($steps -cmatch '^rivalTarget ')
    if ($targetTrace.Count -or $rivalTargets.Count) {
        if (!$r.rival -or $targetTrace.Count -ne 1 -or $targetTrace[0] -cne 'targetTrace 1' -or
            $rivalTargets.Count -ne $rivalActions.Count) { throw "Incomplete rival targets: $run" }
        for ($i=0; $i -lt $rivalTargets.Count; $i++) {
            if ($rivalTargets[$i] -cnotmatch '^rivalTarget (\d+ [012] \S+) ((?:player|rival)-(?:[012]|all)) (none|player-[012])$' -or
                $rivalActions[$i] -cne "rivalMove $($Matches[1])") { throw "Invalid rival target: $run" }
            if ($tactical -and $Matches[1] -cmatch '^\d+ 1 FullOffense3$' -and
                $rivalTargets[$i] -cnotmatch ' rival-2 none$' -and
                $steps -ccontains "tacticSupport $($rivalTargets[$i].Split(' ')[1]) 1 2") {
                throw "Wrong tactical support target: $run"
            }
        }
    }
    if ($tactical) {
        if ($choicesAI.Count -ne $rivalActions.Count) { throw "Missing tactical decision: $run" }
        for ($i=0; $i -lt $choicesAI.Count; $i++) {
            if ($choicesAI[$i] -cnotmatch '^tactic (\d+ [012]) \S+ \S+ (\S+)$' -or
                $rivalActions[$i] -cne "rivalMove $($Matches[1]) $($Matches[2])") { throw "Tactical execution mismatch: $run" }
            if ($policyName -ne 'roles-v1') {
                $tag,$turn,$seat,$proposed,$wanted,$played = $choicesAI[$i].Split(' ')
                if (($played -cne $proposed -or $wanted -cne $proposed) -and
                    ($policyName -eq 'buff-only' -or $turn -ne '0' -or $seat -ne '2' -or
                     $wanted -cne 'FatalCut' -or $played -cnotin $proposed,'FatalCut')) {
                    throw "Unexpected probe move: $run"
                }
            }
        }
    }
    $plans=@($steps -cmatch '^poisonPlan ')
    if ($tactical -and $r.rival -eq 'poison') {
        if (!$targetTrace.Count -or $plans.Count -ne $choicesAI.Count) { throw "Missing Poison plan: $run" }
        for ($i=0; $i -lt $plans.Count; $i++) {
            $tag,$turn,$seat,$proposed,$wanted,$played=$choicesAI[$i].Split(' ')
            if ($plans[$i] -cnotmatch "^poisonPlan $turn $seat ([012]) ((?:[012]:\d+:[1-9]\d* ?){1,3})$") {
                throw "Invalid Poison plan: $run"
            }
            $focus=$Matches[1]
            $candidates=foreach ($entry in $Matches[2].Split(' ')) {
                if ($entry -cnotmatch '^([012]):(\d+):([1-9]\d*)$') { throw "Invalid Poison candidate: $run" }
                [pscustomobject]@{slot=$Matches[1]; stacks=[int]$Matches[2]; pool=[int]$Matches[3]}
            }
            $best=$candidates | Sort-Object @{Expression='stacks';Descending=$true},pool,slot | Select-Object -First 1
            if ($best.slot -ne $focus -or @($candidates | Group-Object slot | Where-Object Count -gt 1).Count) {
                throw "Invalid Poison priority: $run"
            }
            $expectedMove=if ($seat -eq '0') { 'PoisonBomb5' } elseif ($seat -eq '1') { 'Beating5' }
                elseif ($best.stacks -gt 0) { 'PoisonEater2' } else { 'CorrosiveJabs5' }
            if ($wanted -cne $expectedMove -or ($played -ceq $wanted -and $rivalTargets[$i] -cnotmatch " player-$focus$")) {
                throw "Unexpected Poison decision: $run"
            }
        }
    } elseif ($plans.Count) { throw "Unexpected Poison plan: $run" }
    $scaled = @{}
    foreach ($line in ($steps -cmatch '^keeperScale ')) {
        if (!$r.rival -or $line -cnotmatch '^keeperScale (ally|enemy) ([012]) (\S+) (\S+)$') { throw "Bad scale evidence: $run" }
        $key = "$($Matches[1])/$($Matches[2])"
        $before = [double]::Parse($Matches[3],[cultureinfo]::InvariantCulture)
        $after = [double]::Parse($Matches[4],[cultureinfo]::InvariantCulture)
        if ($scaled.ContainsKey($key) -or !($before -gt 0 -and $after -gt 0 -and
            [math]::Abs($after / $before - 0.32) -lt 0.00001)) { throw "Wrong Keeper factor: $run" }
        $scaled[$key] = $before
    }
    if ($scaled.Count -and $scaled.Count -ne 6) { throw "Incomplete Keeper scaling: $run" }
    $r | Add-Member NoteProperty keeperScale ($scaled.Count -eq 6)
    $rules = if (!$r.rival) { 'WildPvE' } elseif ($scaled.Count) { 'KeeperScaledRival' } else { 'UnscaledRival' }
    $r | Add-Member NoteProperty ruleset $rules
    $r | Add-Member NoteProperty beforeScale $scaled
    if (!$r.rival -and ($rivalBuilds.Count -or $rivalActions.Count -or $steps -cmatch '^challenger ')) {
        throw "Unexpected rival evidence: $run"
    }
    if ($r.rival) {
        $expected = @($profiles | Where-Object team -ceq $r.rival)
        $actual = @($r.opponents -split '\+')
        if ($expected.Count -ne 3 -or $r.region -ne 'Control' -or
            $steps -cnotcontains "challenger $($r.rival) $($r.rivalVariant)") { throw "Invalid rival: $run" }
        foreach ($seat in 0..2) {
            if (!$actual[$seat].StartsWith("$($expected[$seat].species):42:$($expected[$seat].shift):")) {
                throw "Wrong rival seat: $run / $seat"
            }
        }
        if ($rivalBuilds.Count -ne 3) { throw "Incomplete rival builds: $run" }
    }
    if ($r.rival -or $Matchups) {
        $players = @($profiles | Where-Object team -ceq $r.team)
        if ($scriptBuilds.Count -ne 3 -or $players.Count -ne 3) { throw "Incomplete script builds: $run" }
        $trained = @{}
        foreach ($seat in 0..2) {
            $prefix = "rivalBuild $seat $($players[$seat].species) $($players[$seat].shift) "
            $parts = $scriptBuilds[$seat] -split ' / '
            if (!$parts[0].StartsWith($prefix) -or $parts[0].Length -le $prefix.Length -or
                $parts.Count -ne 2 -or $parts[1].Split('|').Count -ne 4) { throw "Invalid script build: $run" }
            $trained[$seat] = $parts[0].Substring($prefix.Length).Split('|')
        }
        foreach ($line in ($steps -cmatch '^action ')) {
            if ($line -cnotmatch '^action ([012]) (\S+) -> (\S+)$') { throw "Invalid script move: $run" }
            $seat = [int]$Matches[1]
            foreach ($move in $Matches[2],$Matches[3]) {
                if ($move -cnotin 'DefaultAttack','Attack' -and $move -cnotin $trained[$seat]) {
                    throw "Untrained script action: seat $seat / $move in $run"
                }
            }
        }
    }
    if ($r.rival) {
        foreach ($seat in 0..2) {
            $prefix = "rivalBuild $seat $($expected[$seat].species) $($expected[$seat].shift) "
            $parts = $rivalBuilds[$seat] -split ' / '
            if (!$parts[0].StartsWith($prefix) -or $parts[0].Length -le $prefix.Length -or
                $parts.Count -ne 2 -or $parts[1].Split('|').Count -ne 4) { throw "Invalid rival build: $run" }
        }
        foreach ($line in $rivalActions) {
            if ($line -cnotmatch '^rivalMove (\d+) ([012]) (.+)$' -or [int]$Matches[1] -ge [int]$r.turns) {
                throw "Invalid rival action: $run"
            }
            $seat = [int]$Matches[2]
            $skill = $Matches[3]
            $prefix = "rivalBuild $seat $($expected[$seat].species) $($expected[$seat].shift) "
            $known = ($rivalBuilds[$seat].Substring($prefix.Length) -split ' / ')[0].Split('|')
            if ($skill -cne 'DefaultAttack' -and $skill -cnotin $known) {
                throw "Untrained rival action: seat $seat / $skill in $run"
            }
        }
    }
    $r | Add-Member NoteProperty rivalBuilds ($rivalBuilds -join ';')
    $r | Add-Member NoteProperty scriptBuilds ($scriptBuilds -join ';')
    $r | Add-Member NoteProperty rivalActions $rivalActions.Count
    $r | Add-Member NoteProperty scriptSkills (($scriptBuilds -replace ' / .*$', '') -join ';')
    if ($Opening -or ($Matchups -and $r.rival)) {
        if (!$r.rival) { throw 'Opening requires rival matches.' }
        $responders = @($rivalActions | Where-Object { $_ -cmatch '^rivalMove 0 ' } |
            ForEach-Object { $_.Split(' ')[2] } | Sort-Object -Unique)
        $r | Add-Member NoteProperty responders $responders.Count
        $changes = foreach ($choice in ($choicesAI -cmatch '^tactic 0 ')) {
            $tag,$turn,$seat,$native,$wanted,$played=$choice.Split(' ')
            if ($native -cne $played) { "$seat $native->$played" }
        }
        $r | Add-Member NoteProperty replyOverrides ($changes -join ';')
        $r | Add-Member NoteProperty responseMoves (($rivalActions -cmatch '^rivalMove 0 ' -creplace '^rivalMove 0 ', '') -join ';')
        $destinations = foreach ($entry in ($rivalTargets -cmatch '^rivalTarget 0 ')) {
            $actual,$original = $entry.Split(' ')[4,5]
            if ($original -eq 'none' -or $original -eq $actual) { $actual }
            else { "$original>$actual" }
        }
        $r | Add-Member NoteProperty responseTargets ($destinations -join ';')
        $r | Add-Member NoteProperty rivalSkills (($rivalBuilds -replace ' / .*$', '') -join ';')
    }
    if ($Durability -or $Loadouts) {
        $rosterStats = @($snapshots | Where-Object {
            $_.team -eq $r.team -and $_.seed -eq $r.seed -and $_.variant -eq $r.variant
        } | Sort-Object { [int]$_.slot })
        $roster = ($rosterStats | ForEach-Object { "$($_.species):$($_.hp)" }) -join ' '
        if ($rosterStats.Count -ne 3 -or $steps -cnotcontains "roster $roster") {
            throw "No matching level 42 roster for $run"
        }
        if ($r.rival -or $Matchups) { Confirm-TrialGear $scriptBuilds $rosterStats $run 'scriptBuild' }
        if ($r.rival) {
            $opposingStats = @($snapshots | Where-Object {
                $_.team -eq $r.rival -and $_.seed -eq $r.seed -and $_.variant -eq $r.rivalVariant
            } | Sort-Object { [int]$_.slot })
            Confirm-TrialGear $rivalBuilds $opposingStats $run 'rivalBuild'
        }
        $r | Add-Member NoteProperty meals (($steps -cmatch '^meals ') -join ';')
        foreach ($kind in 'physicalEhp','magicalEhp') {
            $r | Add-Member NoteProperty $kind ([int]($rosterStats | Measure-Object $kind -Sum).Sum)
        }
        if ($Loadouts) {
            $gearRows = for ($seat=0; $seat -lt 3; $seat++) {
                $actor = $rosterStats[$seat].PSObject.Copy()
                $actor | Add-Member NoteProperty seat $seat
                $actor | Add-Member NoteProperty region $r.region
                $actor | Add-Member NoteProperty battleSeed $r.battleSeed
                $actor | Add-Member NoteProperty generalDamageRolls @(
                    foreach ($piece in 'weapon','accessory1','accessory2','accessory3') {
                        if ($actor.$piece -cmatch 'GeneralDamage@(\d+)') { "$piece=$($Matches[1])" }
                    }
                ) -PassThru
            }
            $r | Add-Member NoteProperty loadouts $gearRows
        }
    }
    $members = @($r.opponents -split '\+')
    $names = ($members | ForEach-Object { $_.Split(':')[0] }) -join '+'
    $prefix = if ($r.region -ceq 'Control') { 'MountainPath' } else { $r.region }
    if (!$prefix -or !$r.room.StartsWith($prefix + '_') -or $members.Count -ne 3 -or
        ($members -notmatch '^[^:]+:42:\w+:[1-9]\d*$') -or
        $steps -cnotcontains "lineup $($r.region) $($r.room) $names") { throw "Invalid regional lineup: $run" }
    $actions = @($steps -cmatch '^action ')
    if (!$actions.Count -or $actions.Count -ne [int]$r.actions -or $steps -cnotcontains "opponents $($r.opponents)") {
        throw "Missing combat evidence: $run"
    }
    $fallback = @()
    $seen = @{}
    $preAction = @{}
    $samples = foreach ($line in ($steps -cmatch '^state ')) {
        if ($line -cnotmatch '^state (\d+) (\d+) (ally|enemy) ([012]) (\d+) (\d+) (\d+) (.*)$') {
            throw "Malformed state: $run"
        }
        $decision = [int]$Matches[2]
        $side = $Matches[3]
        $seat = $Matches[4]
        $key = "$decision/$side/$seat"
        if ($decision -lt 1 -or $decision -gt $actions.Count -or $seen.ContainsKey($key)) { throw "Bad state $key" }
        $seen[$key] = $true
        if ($Rotation -or $Reserves -or ($Matchups -and $r.team -eq 'poison' -and $Matches[1] -eq '0')) {
            $preAction[$key] = [pscustomobject]@{
                round=1+[int]$Matches[1]; hp=[int]$Matches[5]; shield=[int]$Matches[6]
                mana=[int]$Matches[7]; effects=$Matches[8]
            }
        }
        $roundNumber = [int]$Matches[1]
        $alive = [int]$Matches[5] -gt 0
        foreach ($stack in ($Matches[8] -split ' ')) {
            if (!$stack) { continue }
            if ($stack -cnotmatch '^((?:buff|debuff|special)\.\w+)=([1-9]\d*)$') { throw "Invalid stack: $stack" }
            if ($alive) {
                [pscustomobject]@{round=$roundNumber; side=$side; seat=$seat; effect=$Matches[1]; stacks=[int]$Matches[2]}
            }
        }
    }
    if ($seen.Count -ne 6 * $actions.Count) { throw "Missing combat states: $run" }
    $r | Add-Member NoteProperty samples @($samples)
    if ($Reserves) {
        $starts = @{}
        for ($i=1; $i -le $actions.Count; $i++) {
            $roundId = $preAction["$i/ally/0"].round
            if ($starts.ContainsKey($roundId)) { continue }
            $starts[$roundId] = foreach ($side in 'ally','enemy') {
                $members = foreach ($seat in 0..2) { $preAction["$i/$side/$seat"] }
                if ($members.round -ne $roundId) { throw "Inconsistent round at decision $i" }
                $alive = @($members | Where-Object hp -gt 0)
                [pscustomobject]@{
                    team=$r.team; variant=$r.variant; seed=$r.seed; battleSeed=$r.battleSeed; region=$r.region
                    rival=$r.rival; rivalVariant=$r.rivalVariant; round=$roundId; side=$side
                    alive=$alive.Count; covered=@($alive | Where-Object shield -gt 0).Count
                    hp=[int]($alive | Measure-Object hp -Sum).Sum
                    shield=[int]($alive | Measure-Object shield -Sum).Sum
                }
            }
        }
        $r | Add-Member NoteProperty starts $starts
    }
    if ($Rotation) {
        $roster = @($steps -cmatch '^roster ')
        if ($roster.Count -ne 1 -or $roster[0] -cnotmatch '^roster ([^:]+):\d+ ([^:]+):\d+ ([^:]+):\d+$') {
            throw "Missing team names: $run"
        }
        $namesBySeat = @($Matches[1],$Matches[2],$Matches[3])
        $startingHp = @([regex]::Matches($roster[0], ':(\d+)') | ForEach-Object { [int]$_.Groups[1].Value })
        $r | Add-Member NoteProperty namesBySeat $namesBySeat
        $shieldTargets = @{}
        foreach ($line in ($steps -cmatch '^shieldTarget ')) {
            if ($line -cnotmatch '^shieldTarget (\d+) ([012])$' -or $shieldTargets.ContainsKey($Matches[1])) {
                throw "Invalid shield target: $run"
            }
            $shieldTargets[$Matches[1]] = [int]$Matches[2]
        }
        $choices = @($steps -cmatch '^(action|target) ')
        if ($choices.Count -ne 2 * $actions.Count) { throw "Unpaired targets: $run" }
        $moves = for ($i=0; $i -lt $choices.Count; $i+=2) {
            if ($choices[$i+1] -cnotmatch '^target (.+)$') { throw "Missing target: $run" }
            $target = $Matches[1]
            if ($choices[$i] -cnotmatch '^action ([012]) (\S+) -> (\S+)$') { throw "Missing move: $run" }
            $decision = 1 + $i / 2
            $seat = [int]$Matches[1]
            $actor = $preAction["$decision/ally/$seat"]
            $targetSeat = $shieldTargets["$decision"]
            if ($Matches[3] -ceq 'ArcaneShield3') {
                if ($null -eq $targetSeat -or $namesBySeat[$targetSeat] -cne $target -or
                    $preAction["$decision/ally/$targetSeat"].hp -le 0) { throw "Bad Arcane Shield target: $run" }
                $expectedSeat = 0..2 | Where-Object { $preAction["$decision/ally/$_"].hp -gt 0 } |
                    Sort-Object { $m = $preAction["$decision/ally/$_"]; ($m.hp + $m.shield) / $startingHp[$_] },
                        { $preAction["$decision/ally/$_"].hp }, { $_ } | Select-Object -First 1
                if ($targetSeat -ne $expectedSeat) { throw "Shield priority mismatch at decision $decision in $run" }
                $shieldTargets.Remove("$decision")
            }
            $enemies = foreach ($slot in 0..2) {
                $enemy = $preAction["$decision/enemy/$slot"]
                if ($enemy.round -ne $actor.round) { throw "Mixed snapshots: $run" }
                "${slot}:HP=$($enemy.hp) shield=$($enemy.shield) mana=$($enemy.mana) $($enemy.effects)"
            }
            [pscustomobject]@{
                team=$r.team; rival=$r.rival; rivalVariant=$r.rivalVariant; seed=$r.seed; battleSeed=$r.battleSeed; region=$r.region; variant=$r.variant
                round=$actor.round; decision=$decision; seat=$seat; actor=$namesBySeat[$seat]
                requested=$Matches[2]; move=$Matches[3]; target=$target; shieldTargetSeat=$targetSeat
                hp=$actor.hp; shield=$actor.shield; mana=$actor.mana; effects=$actor.effects
                enemyHpLostDuringMove=0
                healingDuringMove=0
                shieldingDuringMove=0
                enemyShieldLostDuringMove=if ($null -ne $r.enemyAbsorbed) { 0 }
                enemies=$enemies -join '; '
            }
        }
        if ($shieldTargets.Count) { throw "Unmatched shield targets: $run" }
        $r | Add-Member NoteProperty rotation @($moves)
    }
    foreach ($line in $actions) {
        if ($line -cnotmatch '^action [012] (\S+) -> (\S+)$') { throw "Malformed decision: $run" }
        if ($Matches[1] -cne $Matches[2]) { $fallback += $line.Substring(7) }
    }
    if ($r.team -eq 'charge' -and ($steps -join "`n") -cnotmatch '(?m)^action 1 FullUtility3 -> FullUtility3\ntarget Brutus$') {
        throw "Missing Full Utility on Brutus: $run"
    }
    foreach ($metric in 'actions','turns','damage','incoming','mana','healing','shielding','lowMana','knockouts','hits') {
        if ($r.$metric -notmatch '^\d+(\.\d+)?$') { throw "Invalid $metric in $run" }
    }
    $totals = @{allyLoss=0;enemyLoss=0;allyTicks=0;enemyTicks=0;allyOneShots=0;enemyOneShots=0;knockouts=0;healing=0;shielding=0}
    $gains = @{healing=@{};shielding=@{}}
    $absorption = @{ally=@{};enemy=@{};enemyTicks=@{};allyTicks=@{}}
    if ($null -ne $r.allyAbsorbed -or $null -ne $r.enemyAbsorbed) {
        $totals.allyAbsorbed = $totals.enemyAbsorbed = 0
    }
    $round = 0
    $roundLoss = @{}
    $openingFullHpFalls = 0
    $zeroHp = @{ally=[Collections.Generic.List[int]]::new();enemy=[Collections.Generic.List[int]]::new()}
    $roundActions = @{}
    $roundTicks = @{}
    $hitEvents = [Collections.Generic.List[object]]::new()
    $allyRoundLoss = @{}
    $allyRoundTicks = @{}
    $lossEvents = [Collections.Generic.List[object]]::new()
    $window = 'Other'
    $currentMove = $null
    $outsideMoveShield = 0
    $moveIndex = 0
    $started = @{ally=0;enemy=0}
    $fallsBeforeReply = 0
    $preReplyLoss = $preReplyTicks = $preReplyTickFalls = 0
    $preReplyFinishes = @()
    $openingMoves = @()
    $openingTargets = @()
    $sequences = @{ally=@{};enemy=@{}}
    $beforeFall = @{}
    $tickKinds = @{ally=@{};enemy=@{}}
    foreach ($event in $steps) {
        if ($Matchups -and !$round -and $event -cmatch '^target (.+)$') {
            if ($openingTargets.Count + 1 -ne $openingMoves.Count) { throw "Unpaired opening target: $run" }
            $openingTargets += $Matches[1]
        }
        if ($event -cmatch '^rivalMove (\d+) ([012]) (\S+)$') {
            $started.enemy++
            $sequences.enemy[[int]$Matches[1]] += "$($Matches[2]):$($Matches[3]);"
        }
        if ($event -cmatch '^(\d+) \w+ .* (True|False)$') {
            $round = [int]$Matches[1]
            $window = 'Other'
            $currentMove = $null
            continue
        }
        if ($event -cmatch '^action ([012]) \S+ -> (\S+)$') {
            $sequences.ally[$round] += "$($Matches[1]):$($Matches[2]);"
            if ($round -eq 0) { $openingMoves += "$($Matches[1]) $($Matches[2])" }
            $started.ally++
            $roundActions[$round] += 1
            $window = "Slot $($Matches[1]): $($Matches[2])"
            if ($Rotation) {
                $currentMove = $moves[$moveIndex++]
                if ($currentMove.round -ne 1 + $round) { throw "Action round disagrees with snapshot: $run" }
            }
            continue
        }
        if ($event -cmatch '^hit ') {
            if ($event -cnotmatch '^hit ([012]) (\w+) ([01])$') { throw "Invalid hit: $run" }
            $hitEvents.Add([pscustomobject]@{
                round=$round; seat=[int]$Matches[1]; type=$Matches[2]; critical=[int]$Matches[3]
            })
            continue
        }
        if ($event -cmatch '^absorbed ') {
            if (!$totals.ContainsKey('allyAbsorbed') -or
                $event -cnotmatch '^absorbed (\d+) (ally|enemy) (other|Trigger(?:Poison|Burn|Congeal|Bleed)Damage) ([1-9]\d*) (\d+)$' -or
                [int]$Matches[1] -ge [int]$r.turns -or [int]$Matches[4] -le [int]$Matches[5]) {
                throw "Invalid shield loss: $run"
            }
            $amount = [int]$Matches[4] - [int]$Matches[5]
            $absorption[$Matches[2]][[int]$Matches[1]] += $amount
            if ($Matches[3] -ne 'other') {
                $absorption[$Matches[2] + 'Ticks'][[int]$Matches[1]] += $amount
            }
            $totals[$Matches[2] + 'Absorbed'] += $amount
            if ($Rotation -and $Matches[2] -eq 'enemy') {
                if ($null -ne $currentMove -and $Matches[3] -eq 'other') {
                    if ($currentMove.round -ne 1 + [int]$Matches[1]) { throw "Shield loss round mismatch: $run" }
                    $currentMove.enemyShieldLostDuringMove += $amount
                } else { $outsideMoveShield += $amount }
            }
            continue
        }
        if ($event -cmatch '^gain ') {
            if ($event -cnotmatch '^gain (\d+) (healing|shielding) ([1-9]\d*)$' -or
                [int]$Matches[1] -ge [int]$r.turns) { throw "Invalid support gain: $run" }
            $gains[$Matches[2]][[int]$Matches[1]] += [int]$Matches[3]
            $totals[$Matches[2]] += [int]$Matches[3]
            if ($null -ne $currentMove) {
                if ($currentMove.round -ne 1 + [int]$Matches[1]) { throw "Support round mismatch: $run" }
                $field = $Matches[2] + 'DuringMove'
                $currentMove.$field += [int]$Matches[3]
            }
            continue
        }
        if ($event -cnotmatch '^hp ') { continue }
        if ($event -cnotmatch '^hp (ally|enemy) (other|Trigger(?:Poison|Burn|Congeal|Bleed)Damage) .+ (\d+) (\d+) (\d+)$') {
            throw "Malformed HP evidence: $run"
        }
        $side = $Matches[1]
        $lost = [int]$Matches[3] - [int]$Matches[4]
        if ($lost -le 0 -or [int]$Matches[3] -gt [int]$Matches[5]) { throw "Invalid HP loss: $run" }
        $totals[$side + 'Loss'] += $lost
        if ($side -eq 'enemy') {
            $roundLoss[$round] += $lost
            if (!$round -and !$started.enemy) {
                $preReplyLoss += $lost
                if ($Matches[2] -ne 'other') {
                    $preReplyTicks += $lost
                    if ($Matches[4] -eq '0') { $preReplyTickFalls++ }
                }
            }
            if ($Matches[2] -ne 'other') { $roundTicks[$round] += $lost }
            if ($null -ne $currentMove -and $Matches[2] -eq 'other') {
                $currentMove.enemyHpLostDuringMove += $lost
            }
            $label = if ($Matches[2] -eq 'other') { $window } else { $Matches[2].Replace('Trigger','').Replace('Damage','') }
            $lossEvents.Add([pscustomobject]@{round=$round;label=$label;loss=$lost})
        } else {
            $allyRoundLoss[$round] += $lost
            if ($Matches[2] -ne 'other') { $allyRoundTicks[$round] += $lost }
        }
        if ($Matches[2] -ne 'other') {
            $totals[$side + 'Ticks'] += $lost
            $kind = $Matches[2].Replace('Trigger','').Replace('Damage','')
            $tickKinds[$side][$kind] += $lost
        }
        if ($Matches[4] -eq '0') {
            if ($side -eq 'enemy' -and !$started.enemy -and !$round) {
                $fallsBeforeReply++
                $preReplyFinishes += $label
            }
            if (!$beforeFall.ContainsKey($side) -and ($side -eq 'ally' -or $r.rival)) {
                $beforeFall[$side] = $started[$side]
            }
            if ($side -eq 'enemy' -and !$round -and $Matches[3] -eq $Matches[5]) { $openingFullHpFalls++ }
            $zeroHp[$side].Add($round + 1)
            if ($side -eq 'ally') { $totals.knockouts++ }
            if ($Matches[3] -eq $Matches[5]) { $totals[$side + 'OneShots']++ }
        }
    }
    if (!$totals.allyLoss -and !$totals.enemyLoss) { throw "Missing HP evidence: $run" }
    if ($Rotation) {
        $inActions = ($moves | Measure-Object enemyHpLostDuringMove -Sum).Sum
        $outside = ($lossEvents | Where-Object label -NotLike 'Slot *' | Measure-Object loss -Sum).Sum
        if ($inActions + $outside -ne $totals.enemyLoss) { throw "Incomplete move damage accounting: $run" }
        if ($totals.ContainsKey('enemyAbsorbed')) {
            $inMoves = ($moves | Measure-Object enemyShieldLostDuringMove -Sum).Sum
            if ($inMoves + $outsideMoveShield -ne $totals.enemyAbsorbed) { throw "Incomplete shield accounting: $run" }
        }
    }
    foreach ($key in $totals.Keys) {
        if ($r.$key -cne "$($totals[$key])") { throw "Inconsistent $key in $run" }
    }
    $r | Add-Member NoteProperty source ($pair -join ':')
    $r | Add-Member NoteProperty gains $gains
    $r | Add-Member NoteProperty absorption $absorption
    $r | Add-Member NoteProperty roundLoss $roundLoss
    $r | Add-Member NoteProperty openingFullHpFalls $openingFullHpFalls
    $r | Add-Member NoteProperty fallsBeforeReply $fallsBeforeReply
    $r | Add-Member NoteProperty preReplyLoss $preReplyLoss
    $r | Add-Member NoteProperty preReplyTicks $preReplyTicks
    $r | Add-Member NoteProperty preReplyTickFalls $preReplyTickFalls
    $r | Add-Member NoteProperty preReplyFinishes ($preReplyFinishes -join ';')
    $r | Add-Member NoteProperty enemyTurnObserved (@($steps -cmatch '^0 MonsterTurn .* False$').Count -gt 0)
    $r | Add-Member NoteProperty zeroHp $zeroHp
    $r | Add-Member NoteProperty roundActions $roundActions
    $r | Add-Member NoteProperty roundTicks $roundTicks
    $r | Add-Member NoteProperty allyRoundLoss $allyRoundLoss
    $r | Add-Member NoteProperty allyRoundTicks $allyRoundTicks
    $r | Add-Member NoteProperty lossEvents $lossEvents
    if ($hitEvents.Count -ne [int]$r.hits) { throw "Hit count mismatch: $run" }
    $r | Add-Member NoteProperty hitEvents $hitEvents
    if ($Matchups) {
        $r | Add-Member NoteProperty openingMoves ($openingMoves -join ';')
        if ($openingTargets.Count -ne $openingMoves.Count) { throw "Missing opening target: $run" }
        $r | Add-Member NoteProperty openingTargets ($openingTargets -join ';')
        if ($r.team -eq 'poison' -and $r.rival) {
            # Score the recorded state only. After a different choice, the next
            # real state would no longer be the one in this trace.
            $rankedTargets=for ($i=0; $i -lt $openingMoves.Count; $i++) {
                if ($openingMoves[$i] -cnotmatch '^\d (PoisonBomb5|Beating5|PoisonEater2|CorrosiveJabs5)$') {
                    'n/a'
                    continue
                }
                $best=Get-PoisonFocusSeat $preAction ($i+1)
                $expected[$best].species
            }
            $r | Add-Member NoteProperty poisonRankedTargets ($rankedTargets -join ';')
        }
        $r | Add-Member NoteProperty sequences $sequences
        $r | Add-Member NoteProperty beforeFall $beforeFall
        $r | Add-Member NoteProperty tickKinds $tickKinds
    }
    $r | Add-Member NoteProperty hpPerAction ([math]::Round($totals.enemyLoss / $actions.Count, 1))
    $r | Add-Member NoteProperty fallbacks $fallback.Count
    $r | Add-Member NoteProperty substitutions ($fallback -join '; ') -PassThru
}
if (@($rows | Group-Object speedMode).Count -ne 1) { throw 'Cannot mix practice speeds.' }
if (@($rows | Group-Object policy).Count -ne 1) { throw 'Cannot mix practice policies.' }
if (@($rows | Group-Object infinityRule).Count -ne 1) { throw 'Cannot mix Infinity rules.' }
if (@($rows | Group-Object openingRule).Count -ne 1) { throw 'Cannot mix opening rules.' }
if (@($rows | Group-Object keeperScale).Count -ne 1) { throw 'Cannot mix scaled and unscaled matches.' }
if ($Matchups) {
    $report = Measure-Matchups @($rows)
    if ($Mechanics) { return Measure-FightMechanics @($rows) }
    if ($RegressionRows) { return $rows }
    return $report
}
# A single completed fight can be inspected without claiming a comparison.
if ($ShieldLoss) {
    if ($Runs.Count -ne 1 -or $Rounds -or $null -eq $rows.allyAbsorbed) {
        throw 'ShieldLoss requires one full capture with hit-level shield evidence.'
    }
    for ($i=0; $i -lt [int]$rows.turns; $i++) {
        [pscustomobject]@{
            round=$i+1
            allyGained=[int]$rows.gains.shielding[$i]
            allyAbsorbed=[int]$rows.absorption.ally[$i]
            allyHpLost=[int]$rows.allyRoundLoss[$i]
            allyTickHp=[int]$rows.allyRoundTicks[$i]
            allyTickShield=[int]$rows.absorption.allyTicks[$i]
            enemyAbsorbed=[int]$rows.absorption.enemy[$i]
            enemyHpLost=[int]$rows.roundLoss[$i]
            enemyTickHp=[int]$rows.roundTicks[$i]
            enemyTickShield=[int]$rows.absorption.enemyTicks[$i]
        }
    }
    return
}
if ($Opening) {
    $seenStyles = @{}
    $reference = $null
    $strategy = $null
    $report = foreach ($match in $rows) {
        $moves = @($match.rotation | Where-Object round -eq 1)
        $opener = ($moves | ForEach-Object { "$($_.seat):$($_.move)>$($_.target)" }) -join ';'
        $identity = @($match.team,$match.variant,$match.rival,$match.seed,$match.battleSeed,
            $match.source,$match.room,$match.scriptBuilds,$match.rivalSkills,$opener) -join '~'
        $key = $match.rivalVariant
        if ($GearSweep) {
            $identity = @($match.team,$match.rival,$match.battleSeed,$match.source,$match.room,
                $match.scriptSkills,$match.rivalSkills,$opener) -join '~'
            if (($match.variant -eq 'vanilla') -ne ($match.rivalVariant -eq 'vanilla')) { throw 'Mixed vanilla modes' }
            if ($match.variant -eq 'vanilla') { $key = 'vanilla' }
            else {
                $key = $match.seed
                $pair = "$($match.variant)/$($match.rivalVariant)"
                if (!$strategy) { $strategy = $pair }
                if ($pair -cne $strategy) { throw 'Keep gear strategies fixed across randomized seeds.' }
            }
        }
        if (!$reference) { $reference = $identity }
        if ($identity -cne $reference -or $seenStyles.ContainsKey($key) -or
            ($moves.seat -join ',') -cne $(if ($match.openingRule -eq 'offline-2') {'0,1'} else {'0,1,2'})) { throw 'Opening attacks, inputs or rival builds do not match.' }
        $seenStyles[$key] = $true
        $startingHp = (($match.opponents -split '\+' | ForEach-Object { [int]$_.Split(':')[-1] }) | Measure-Object -Sum).Sum
        [pscustomobject]@{
            team=$match.team; attacker=$match.variant; rival=$match.rival; defender=$match.rivalVariant
            seed=$match.seed; battleSeed=$match.battleSeed; opener=$opener; keeperScale=$match.keeperScale
            defendersActing=$match.responders
            fallsBeforeReply=$match.fallsBeforeReply
            tickFallsBeforeReply=$match.preReplyTickFalls
            hpLostBeforeReply=$match.preReplyLoss
            tickLossBeforeReply=$match.preReplyTicks
            responses=$match.responseMoves
            defenderHp=$startingHp
            firstRoundFullHpFalls=$match.openingFullHpFalls
            firstRoundHits=@($match.hitEvents | Where-Object round -eq 0).Count
            firstRoundCrits=@($match.hitEvents | Where-Object { !$_.round -and $_.critical }).Count
            firstRoundFalls=@($match.zeroHp.enemy | Where-Object { $_ -eq 1 }).Count
            firstRoundHpLost=[int]$match.roundLoss[0]
            # Gross loss can exceed starting HP when healing or revives occur.
            firstRoundLossPct=[math]::Round(100.0 * [int]$match.roundLoss[0] / $startingHp, 1)
            firstRoundNonTickLoss=[int]$match.roundLoss[0] - [int]$match.roundTicks[0]
            firstRoundTickLoss=[int]$match.roundTicks[0]
            firstRoundReturnDamage=[int]$match.allyRoundLoss[0]
            firstRoundReturnTickHp=[int]$match.allyRoundTicks[0]
            firstRoundReturnShield=if ($null -ne $match.allyAbsorbed) { [int]$match.absorption.ally[0] }
            firstRoundReturnTickShield=if ($null -ne $match.allyAbsorbed) { [int]$match.absorption.allyTicks[0] }
            defenderWon=($match.outcome -eq 'loss'); turns=$match.turns
        }
    }
    if ($GearSweep -and (!$strategy -or !$seenStyles.ContainsKey('vanilla'))) { throw 'Include vanilla and randomized runs.' }
    return $report
}
if ($Rotation -and !$Actors -and !$Ramp -and $Runs.Count -eq 1) { return $rows.rotation }
if ($Loadouts -and $Runs.Count -eq 1) { return $rows.loadouts }
if ($SwapSides) {
    if ($rows.Count -ne 2) { throw 'Supply two reciprocal matches.' }
    $a,$b = $rows
    if (!$a.scriptBuilds -or !$b.scriptBuilds -or $a.scriptBuilds -cne $b.rivalBuilds -or
        $b.scriptBuilds -cne $a.rivalBuilds) { throw 'Reciprocal skills or equipment differ.' }
    if (!$a.rival -or $a.team -cne $b.rival -or $b.team -cne $a.rival -or
        $a.variant -cne $b.rivalVariant -or $b.variant -cne $a.rivalVariant -or
        $a.seed -ne $b.seed -or $a.battleSeed -ne $b.battleSeed -or
        $a.source -cne $b.source -or $a.room -cne $b.room -or $Runs[0] -eq $Runs[1]) {
        throw 'Expected the same two builds, input save, arena and seeds with sides reversed.'
    }
    $groups = @([pscustomobject]@{Group=$rows;Name='reciprocal matchup'})
} else { $groups = $rows | Group-Object team,seed,battleSeed,region }
if ($PeakSeries) {
    # Gear seeds reproduce the same planned builds; only battle RNG may vary.
    if (($rows[0].rival -and (!$rows[0].keeperScale -or $rows[0].rivalVariant -notin 'peak','peakguard','peakhybrid')) -or
        @($rows | Group-Object team,seed,source,room,rival,rivalVariant,rivalBuilds,scriptSkills,opponents).Count -ne 1 -or
        @($rows | Where-Object { $null -eq $_.enemyAbsorbed }).Count) {
        throw 'PeakSeries requires one wild or Keeper-scaled finished matchup, identical skills and shield evidence.'
    }
    $required = 'peak,peakguard'
    if ($rows.variant -contains 'peakhybrid') { $required += ',peakhybrid' }
    foreach ($pair in $groups) {
        if ((($pair.Group.variant | Sort-Object) -join ',') -cne $required) {
            throw "Expected one finished pair or trio ($required) per battle seed: $($pair.Name)"
        }
    }
    # Do not silently drop first-round victories. They have no complete shared round.
    $window = if ($Rounds) { $Rounds } else { 1 }
}
$details = foreach ($group in $groups) {
    $variants = ($group.Group.variant | Sort-Object) -join ','
    if (!$SwapSides -and $group.Group.variant -contains 'peak' -and
        @($group.Group.scriptSkills | Sort-Object -Unique).Count -ne 1) {
        throw 'Finished comparison changed learned actions.'
    }
    if (!$SwapSides -and !($Actors -and $Runs.Count -eq 1) -and (@($group.Group | Group-Object rival,rivalVariant,rivalBuilds).Count -ne 1 -or
        $variants -cnotin 'campaign,vanilla','campaign,crafted,tempered,vanilla',
        'peak,peakguard','peak,peakhybrid','peak,peakguard,peakhybrid','crafted,peak','crafted,peak,peakguard',
        'balanced,campaign,defense,offense,vanilla','campaign,offense,vanilla',
        'fortified,mixed,offense','defense,fortified,offense','defense,offense','fortified,offense',
        'guard8,offense','guard9,offense','guard10,offense',
        'defense,guard8,offense','defense,guard9,offense','defense,guard10,offense',
        'defense,fortified,guard10,guard8,guard9,offense',
        'bulwark,offense','bastion,offense','bastion,bulwark,offense','bulwark,defense,offense',
        'bastion,fortified,offense','bastion,bulwark,defense,fortified,offense',
        'campaign,magma,neutral,palace,underworld,vanilla',
        'best5,first,vanilla','common,epic,legendary,magic,rare,vanilla' -or
        @($group.Group.source | Select-Object -Unique).Count -ne 1 -or
        @($group.Group.room | Select-Object -Unique).Count -ne 1 -or
        @($group.Group.opponents | Select-Object -Unique).Count -ne 1)) {
        throw "Unpaired battles: $($group.Name)"
    }
    # Omit the shortest battle's terminal round; it can end partway through.
    $complete = [math]::Max(0, [int]($group.Group | Measure-Object turns -Minimum).Minimum - 1)
    if ($PeakSeries) {
        $complete = if ($complete -ge $window) { $window } else { 0 }
    } elseif ($Rounds -gt $complete) { throw "Only $complete shared complete rounds: $($group.Name)" }
    elseif ($Rounds) { $complete = $Rounds }
    foreach ($entry in $group.Group) {
        $sum = 0
        $taken = 0
        $healed = 0
        $shielded = 0
        $decisions = 0
        $ticks = 0
        for ($i = 0; $i -lt $complete; $i++) {
            $decisions += $entry.roundActions[$i]
            $ticks += $entry.roundTicks[$i]
            $healed += $entry.gains.healing[$i]
            $shielded += $entry.gains.shielding[$i]
            $sum += $entry.roundLoss[$i]
            $taken += $entry.allyRoundLoss[$i]
        }
        $rate = if ($decisions) { [math]::Round($sum / $decisions, 1) }
        $entry | Add-Member NoteProperty sharedActions $decisions
        $entry | Add-Member NoteProperty sharedEnemyTicks $ticks
        if ($null -ne $entry.enemyAbsorbed) {
            $tickShield = 0
            for ($i=0; $i -lt $complete; $i++) { $tickShield += $entry.absorption.enemyTicks[$i] }
            $entry | Add-Member NoteProperty sharedEnemyTickAbsorbed $tickShield
        }
        $entry | Add-Member NoteProperty sharedHpPerAction $rate
        $entry | Add-Member NoteProperty sharedHealing $healed
        $entry | Add-Member NoteProperty sharedShielding $shielded
        $entry | Add-Member NoteProperty sharedRounds $complete
        foreach ($side in 'ally','enemy') {
            $falls = $entry.zeroHp[$side]
            if ($null -ne $entry.allyAbsorbed) {
                $absorbed = 0
                for ($i=0; $i -lt $complete; $i++) { $absorbed += $entry.absorption[$side][$i] }
                $entry | Add-Member NoteProperty "shared${side}Absorbed" $absorbed
            }
            $entry | Add-Member NoteProperty "shared${side}Falls" @($falls | Where-Object { $_ -le $complete }).Count
            $entry | Add-Member NoteProperty "first${side}Fall" ($falls | Select-Object -First 1)
        }
        $entry | Add-Member NoteProperty sharedEnemyLoss $sum
        $entry | Add-Member NoteProperty sharedAllyLoss $taken
    }
    if (!$Breakdown) { continue }
    $labels = $group.Group | ForEach-Object { $_.lossEvents } | Where-Object round -lt $complete |
        Select-Object -ExpandProperty label -Unique | Sort-Object
    foreach ($entry in $group.Group) {
        $check = 0
        foreach ($label in $labels) {
            $events = @($entry.lossEvents | Where-Object { $_.round -lt $complete -and $_.label -ceq $label })
            $hp = [int]($events | Measure-Object loss -Sum).Sum
            $check += $hp
            [pscustomobject]@{
                team=$entry.team; rival=$entry.rival; rivalVariant=$entry.rivalVariant; seed=$entry.seed; battleSeed=$entry.battleSeed; region=$entry.region; variant=$entry.variant
                rounds=$complete; source=$label; events=$events.Count; hp=$hp
                mean=if ($events.Count) { [math]::Round($hp / $events.Count, 1) }
            }
        }
        if ($check -ne $entry.sharedEnemyLoss) { throw "Unaccounted HP loss: $($group.Name)" }
    }
}
if ($SwapSides) {
    foreach ($match in $rows) {
        $first = $match -eq $a
        [pscustomobject]@{
            team=$a.team; variant=$a.variant; rival=$b.team; rivalVariant=$b.variant
            gearSeed=$match.seed; battleSeed=$match.battleSeed
            controller=if ($first) { 'script' } else { 'game AI' }
            won=($first -eq ($match.outcome -eq 'win'))
            turns=$match.turns; sharedRounds=$match.sharedRounds
            hpRemoved=if ($match.sharedRounds) { if ($first) { $match.sharedEnemyLoss } else { $match.sharedAllyLoss } }
            hpLost=if ($match.sharedRounds) { if ($first) { $match.sharedAllyLoss } else { $match.sharedEnemyLoss } }
            shieldRemoved=if ($match.sharedRounds) { if ($first) { $match.sharedEnemyAbsorbed } else { $match.sharedAllyAbsorbed } }
            shieldLost=if ($match.sharedRounds) { if ($first) { $match.sharedAllyAbsorbed } else { $match.sharedEnemyAbsorbed } }
            sharedFalls=if ($match.sharedRounds) { if ($first) { $match.sharedAllyFalls } else { $match.sharedEnemyFalls } }
            sharedRivalFalls=if ($match.sharedRounds) { if ($first) { $match.sharedEnemyFalls } else { $match.sharedAllyFalls } }
            totalHpRemoved=if ($first) { [int]$match.enemyLoss } else { [int]$match.allyLoss }
            totalHpLost=if ($first) { [int]$match.allyLoss } else { [int]$match.enemyLoss }
            totalActions=if ($first) { [int]$match.actions } else { $match.rivalActions }
            totalFalls=if ($first) { $match.zeroHp.ally.Count } else { $match.zeroHp.enemy.Count }
            fullHpFalls=if ($first) { [int]$match.allyOneShots } else { [int]$match.enemyOneShots }
            firstFallRound=if ($first) { $match.firstAllyFall } else { $match.firstEnemyFall }
            firstRivalFallRound=if ($first) { $match.firstEnemyFall } else { $match.firstAllyFall }
        }
    }
    return
}
if ($Ramp) {
    foreach ($row in $rows) {
        foreach ($move in $row.rotation) {
            if ($move.round -gt $row.sharedRounds) { continue }
            $buffs = [regex]::Matches($move.effects, '(?:^| )buff\.\w+=(\d+)')
            $buffTotal = 0
            foreach ($buff in $buffs) { $buffTotal += [int]$buff.Groups[1].Value }
            [pscustomobject]@{
                team=$row.team; rival=$row.rival; rivalVariant=$row.rivalVariant; seed=$row.seed; battleSeed=$row.battleSeed; region=$row.region; variant=$row.variant
                round=$move.round; decision=$move.decision; seat=$move.seat; actor=$move.actor
                move=$move.move; target=$move.target; substituted=($move.requested -cne $move.move)
                age=[int](Read-Stacks $move 'special.Age')
                buffTypes=$buffs.Count; buffStacks=$buffTotal; effects=$move.effects
                enemyHpLostDuringMove=$move.enemyHpLostDuringMove
                enemyShieldLostDuringMove=$move.enemyShieldLostDuringMove
                healingDuringMove=$move.healingDuringMove
                shieldingDuringMove=$move.shieldingDuringMove
            }
        }
    }
    return
}
if ($Actors) {
    foreach ($row in $rows) {
        $shared = @($row.rotation | Where-Object round -le $row.sharedRounds)
        $outsideHealing = $row.sharedHealing - ($shared | Measure-Object healingDuringMove -Sum).Sum
        $outsideShielding = $row.sharedShielding - ($shared | Measure-Object shieldingDuringMove -Sum).Sum
        if ($outsideHealing -lt 0 -or $outsideShielding -lt 0) { throw 'Inconsistent support windows' }
        foreach ($seat in 0..2) {
            $moves = @($shared | Where-Object seat -eq $seat)
            $hits = @($row.hitEvents | Where-Object { $_.round -lt $row.sharedRounds -and $_.seat -eq $seat })
            $spells = @($hits | Where-Object type -eq Magical)
            [pscustomobject]@{
                team=$row.team; rival=$row.rival; rivalVariant=$row.rivalVariant; seed=$row.seed; battleSeed=$row.battleSeed; region=$row.region; variant=$row.variant
                rounds=$row.sharedRounds; seat=$seat; actor=$row.namesBySeat[$seat]
                actions=$moves.Count; moves=$moves.move -join ','
                substitutions=@($moves | Where-Object { $_.requested -cne $_.move }).Count
                minMana=($moves | Measure-Object mana -Minimum).Minimum
                healingDuringMoves=[int]($moves | Measure-Object healingDuringMove -Sum).Sum
                shieldingDuringMoves=[int]($moves | Measure-Object shieldingDuringMove -Sum).Sum
                teamHealingOutsideMoves=$outsideHealing
                teamShieldingOutsideMoves=$outsideShielding
                supportActions=@($moves | Where-Object { $_.healingDuringMove -or $_.shieldingDuringMove }).Count
                pressureActions=@($moves | Where-Object { $_.enemyHpLostDuringMove -or $_.enemyShieldLostDuringMove }).Count
                hybridActions=@($moves | Where-Object {
                    ($_.enemyHpLostDuringMove -or $_.enemyShieldLostDuringMove) -and
                    ($_.healingDuringMove -or $_.shieldingDuringMove)
                }).Count
                sorcery=Read-Stacks $moves 'buff.Sorcery'
                chargeBefore=Read-Stacks $moves 'special.Charge'
                regenBefore=Read-Stacks $moves 'buff.Regeneration'
                sidekickBefore=Read-Stacks $moves 'buff.Sidekick'
                gloryBefore=Read-Stacks $moves 'buff.Glory'
                mightBefore=Read-Stacks $moves 'buff.Might'
                ageBefore=Read-Stacks $moves 'special.Age'
                shieldBefore=$moves.shield -join ','
                hits=$hits.Count; crits=[int]($hits | Measure-Object critical -Sum).Sum
                spellHits=$spells.Count; spellCrits=[int]($spells | Measure-Object critical -Sum).Sum
                enemyHpLostDuringMoves=[int]($moves | Measure-Object enemyHpLostDuringMove -Sum).Sum
                enemyShieldLostDuringMoves=if ($null -ne $row.enemyAbsorbed) {
                    [int]($moves | Measure-Object enemyShieldLostDuringMove -Sum).Sum
                }
            }
        }
    }
    return
}
if ($Rotation) { return $rows.rotation }
if ($Loadouts) { return $rows.loadouts }
if ($Stacks) {
    foreach ($row in $rows) {
        foreach ($effect in ($row.samples | Where-Object round -lt $row.sharedRounds | Group-Object side,effect)) {
            [pscustomobject]@{
                team=$row.team; rival=$row.rival; rivalVariant=$row.rivalVariant; seed=$row.seed; battleSeed=$row.battleSeed; region=$row.region; variant=$row.variant
                rounds=$row.sharedRounds; side=$effect.Group[0].side; effect=$effect.Group[0].effect
                peak=($effect.Group | Measure-Object stacks -Maximum).Maximum
                activeSamples=$effect.Count
            }
        }
    }
    return
}
if ($Breakdown) { return $details }
if ($Reserves) {
    foreach ($row in $rows) {
        for ($i=1; $i -le $row.sharedRounds + 1; $i++) {
            if (!$row.starts.ContainsKey($i)) { throw "Missing first decision in round $i for $($row.variant)" }
            $row.starts[$i]
        }
    }
    return
}
if ($PeakSeries) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Measure-PeakSeries $rows $window
    return
}
if ($TankTarget) {
    . "$PSScriptRoot/tank-metrics.ps1"
    Compare-TankStyles $rows
    return
}
if ($Durability) {
    return $rows | Select-Object team,rival,rivalVariant,rivalActions,seed,battleSeed,region,variant,physicalEhp,magicalEhp,sharedRounds,sharedActions,sharedHpPerAction,sharedEnemyTicks,sharedEnemyLoss,sharedAllyLoss,sharedAllyAbsorbed,sharedEnemyAbsorbed,sharedAllyFalls,sharedEnemyFalls,firstAllyFall,firstEnemyFall,enemyLoss,allyLoss,turns,outcome
}
$rows | Select-Object team,rival,rivalVariant,rivalActions,seed,battleSeed,region,room,variant,outcome,turns,hits,damage,incoming,enemyLoss,allyLoss,enemyTicks,allyTicks,hpPerAction,sharedRounds,sharedActions,sharedHpPerAction,sharedEnemyTicks,sharedEnemyLoss,sharedAllyLoss,sharedAllyAbsorbed,sharedEnemyAbsorbed,sharedAllyFalls,sharedEnemyFalls,firstAllyFall,firstEnemyFall,sharedHealing,sharedShielding,enemyOneShots,allyOneShots,healing,shielding,mana,lowMana,knockouts,actions,fallbacks,substitutions
