# No game, saves or Steam required. Exercise the real report in a private fixture root.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("rgm-support-" + [guid]::NewGuid().ToString('N'))
try {
    $scripts = New-Item -ItemType Directory -Path "$root/scripts" -Force
    $publish="$PSScriptRoot/publish-battle-batch.ps1"
    . "$PSScriptRoot/battle-publications.ps1"
    $ids=@('story-'+('a'*32);'story-'+('b'*32))
    foreach ($id in $ids) {
        $staged=New-Item -ItemType Directory "$root/$id"
        $source=New-Item -ItemType Directory "$staged/original"
        'Benchmark',('fixture '+('A'*64)) | Set-Content "$staged/build.txt"
        foreach ($file in 'story.dat','items.gear') {
            'fixture' | Set-Content "$source/$file"
            (Get-FileHash "$source/$file").Hash | Add-Content "$source/checksums.txt"
        }
        foreach ($file in 'complete.txt','pending.batch','steps.log') { 'ready' | Set-Content "$staged/$file" }
        'outcome,turns','win,4' | Set-Content "$staged/result.csv"
    }
    'verified' | Set-Content "$root/$($ids[0])/validated.batch"
    foreach ($bad in @(@($ids[0]),@($ids[0],$ids[0]),$ids)) {
        try { & $publish -Root $root -Runs $bad -Expected 2 -NoExport; throw 'Partial publication' }
        catch { if ($_.Exception.Message -notmatch 'Incomplete or duplicate|Unverified battle') { throw } }
    }
    if (Test-Path "$root/published") { throw 'Partial run created a receipt' }
    if ((Get-PublishedBattles $root).Count) { throw 'Uncommitted results appeared in reports' }
    'verified' | Set-Content "$root/$($ids[1])/validated.batch"
    $ids | Set-Content "$root/$($ids[0])/jobs.txt"
    foreach ($id in $ids) { $ids[0] | Set-Content "$root/$id/pending.batch" }
    '42 1 2' | Set-Content "$root/$($ids[0])/process.txt"
    $verifyProcess="$PSScriptRoot/verify-battle-process.ps1"
    foreach ($invalid in '99 2 2','42 1 2','42 2 3') {
        $invalid | Set-Content "$root/$($ids[1])/process.txt"
        try { & $verifyProcess -Root $root -Runs $ids; throw 'Invalid process accepted' }
        catch { if ($_.Exception.Message -notlike 'Missing or inconsistent*') { throw } }
    }
    '42 2 2' | Set-Content "$root/$($ids[1])/process.txt"
    & $verifyProcess -Root $root -Runs $ids
    'Benchmark',('fixture '+('B'*64)) | Set-Content "$staged/build.txt"
    try { & $publish -Root $root -Runs $ids -Expected 2 -NoExport; throw 'Mixed build published' }
    catch { if ($_.Exception.Message -ne 'Mixed builds or practice saves.') { throw } }
    'Benchmark',('fixture '+('A'*64)) | Set-Content "$staged/build.txt"
    & $publish -Root $root -Runs $ids -Expected 2 -NoExport
    if (@(Get-Content "$root/published/*.batch").Count -ne 3) { throw 'Missing complete receipt' }
    'partial' | Set-Content "$root/published/unfinished.tmp"
    if ((Get-PublishedBattles $root).Count -ne 2) { throw 'Temporary receipt affected reports' }
    $receipt=Get-ChildItem "$root/published" -Filter '*.batch'
    foreach ($broken in @(@('2',$ids[0]),@('2',$ids[0],$ids[0]))) {
        $broken | Set-Content -LiteralPath $receipt.FullName
        try { Get-PublishedBattles $root; throw 'Accepted damaged publication' }
        catch { if ($_.Exception.Message -notmatch 'Broken publication|Invalid publication') { throw } }
    }
    @('2')+$ids | Set-Content -LiteralPath $receipt.FullName
    'failed' | Set-Content "$root/$($ids[1])/failed.txt"
    try { Get-PublishedBattles $root; throw 'Accepted a failed member' }
    catch { if ($_.Exception.Message -ne 'Incomplete publication member') { throw } }
    Copy-Item "$PSScriptRoot/compare-battles.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/compare-first-focus.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/compare-practice-speed.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/compare-rival-policies.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/test-opening-probes.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/balance-regression.ps1","$PSScriptRoot/balance-scenarios.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/battle-publications.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/battle-seeds.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/matchup-metrics.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/tank-metrics.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/test-battle-actors.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/trial-profiles.ps1" $scripts.FullName
    $duel=New-Item -ItemType Directory -Path "$root/duel"
    'slime','peak','5731','Control','137','poison','peak' | Set-Content "$duel/benchmark.txt"
    'chill','reptile' | Set-Content "$duel/keeper-rosters.txt"
    'team,variant,seed,region,battleSeed,rival,rivalVariant,outcome,actions,opponents,turns',
    'slime,peak,5731,Control,137,poison,peak,loss,2,a+b+c+d+e+f,2' | Set-Content "$duel/result.csv"
    $profiles=@(& "$PSScriptRoot/trial-profiles.ps1")
    $nativeTrace=@(
        'nativeKeeper chill reptile'
        foreach ($group in 'scriptBuild slime','scriptBench chill','rivalBuild poison','rivalBench reptile') {
            $label,$name=$group.Split(' ')
            $i=0
            foreach ($m in ($profiles | Where-Object team -eq $name)) {
                "$label $i $($m.species) $($m.shift) skills / gear"
                $i++
            }
        }
        'keeperSelect lead 0','keeperSelect lead 1','keeperSelect lead 2','keeperDeployment 3 3 3 3 native'
        'action 0','action 1','rivalMove 0'
        'keeperEntry 1 ally 1 3 2 False','keeperEntry 1 ally 2 4 1 False','keeperEntry 1 ally 0 5 0 False'
        'keeperResult loss 0 3'
    )
    $nativeTrace | Set-Content "$duel/steps.log"
    $verified=& "$PSScriptRoot/verify-keeper.ps1" -Directory $duel
    if ($verified.allyEntries -ne 3 -or $verified.enemyEntries -ne 0) { throw 'Incorrect reserve counts' }
    foreach ($bad in 'keeperEntry 1 ally 2 3 1 False','keeperEntry 1 ally 2 4 0 False','') {
        $nativeTrace -replace 'keeperEntry 1 ally 2 4 1 False',$bad | Set-Content "$duel/steps.log"
        try { & "$PSScriptRoot/verify-keeper.ps1" -Directory $duel; throw 'Bad bench accepted' }
        catch { if ($_.Exception.Message -ne 'Duplicate or missing reserve') { throw } }
    }
    Copy-Item "$PSScriptRoot/test-paired-battles.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/test-peak-series.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/test-matchup-grid.ps1" $scripts.FullName
    Copy-Item "$PSScriptRoot/reverse-match.ps1" $scripts.FullName
    $plugins = New-Item -ItemType Directory -Path "$root/BepInEx/plugins" -Force
    $dll = Join-Path $plugins.FullName 'MonsterSanctuaryMod.dll'
    'fixture' | Set-Content $dll
    $hash = (Get-FileHash $dll).Hash
    $runs = foreach ($variant in 'campaign','vanilla') {
        $id = 'story-' + [guid]::NewGuid().ToString('N')
        $dir = "$root/BepInEx/config/menu-review/$id"
        New-Item -ItemType Directory -Path "$dir/original" -Force | Out-Null
        foreach ($file in 'story.dat','items.gear') {
            'sample' | Set-Content "$dir/original/$file"
            (Get-FileHash "$dir/original/$file").Hash | Add-Content "$dir/original/checksums.txt"
        }
        'Benchmark',"fixture $hash" | Set-Content "$dir/build.txt"
        'slime',$variant,137,'Control',137 | Set-Content "$dir/benchmark.txt"
        'ok' | Set-Content "$dir/complete.txt"
        $opponents = 'Blob:42:Dark:500+Magmapillar:42:Light:500+Vaero:42:Dark:500'
        $result = [ordered]@{
            team='slime';variant=$variant;seed=137;battleSeed=137;region='Control';room='MountainPath_Test'
            opponents=$opponents;outcome='win';turns=3;actions=2;hits=0;damage=0;incoming=0
            mana=0;healing=1020;shielding=90;lowMana=0;allyLoss=150;enemyLoss=500;allyTicks=0
            enemyTicks=25;allyOneShots=0;enemyOneShots=0;knockouts=2
            allyAbsorbed=65; enemyAbsorbed=90
        }
        [pscustomobject]$result | Export-Csv "$dir/result.csv"
        $steps = @(
            'lineup Control MountainPath_Test Blob+Magmapillar+Vaero'
            'roster Ice Blob:500 Blob:500 Lava Blob:500'
            '0 Select Ice Blob True'
            "opponents $opponents"
            foreach ($side in 'ally','enemy') {
                foreach ($seat in 0..2) { "state 0 1 $side $seat 500 45 100 buff.Sorcery=2 special.Charge=12 buff.Regeneration=3 buff.Sidekick=1 buff.Glory=2 special.Age=4" }
            }
            'gain 0 shielding 10'
            'action 0 IceShield2 -> IceShield2'
            'target AllAllies'
            'gain 0 shielding 40'
            'absorbed 0 ally other 100 80'
            'absorbed 0 enemy other 90 60'
            'absorbed 0 enemy TriggerBurnDamage 60 0'
            'absorbed 1 ally other 45 0'
            'hp enemy TriggerBurnDamage Blob 500 475 500'
            '1 Select Lava Blob True'
            foreach ($side in 'ally','enemy') {
                foreach ($seat in 0..2) { "state 1 2 $side $seat 475 0 100 special.Age=5 debuff.Burn=1" }
            }
            'action 2 Ignite5 -> Attack'
            'target Blob'
            'hp enemy other Blob 475 400 500'
            'hp ally other Ice Blob 100 0 500'
            'hp ally other Ice Blob 50 0 500'
            'gain 1 healing 20'
            '2 Upkeep Blob False'
            'hp enemy other Blob 400 0 500'
            'gain 2 healing 1000'
            'gain 2 shielding 40'
        )
        $steps | Set-Content "$dir/steps.log"
        $id
    }
    'ArgumentOutOfRangeException: index' | Set-Content "$dir/unity.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Unity exception accepted' }
    catch { if ($_.Exception.Message -notlike 'Unity exception during battle:*') { throw } }
    'Normal shutdown' | Set-Content "$dir/unity.log"
    '3' | Set-Content "$dir/fast-practice.txt"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Missing speed evidence accepted' }
    catch { if ($_.Exception.Message -notlike 'Invalid practice speed*') { throw } }
    'combatSpeed 3' | Add-Content "$dir/steps.log"
    $replayId = 'story-' + [guid]::NewGuid().ToString('N')
    $replayDir = "$root/BepInEx/config/menu-review/$replayId"
    Copy-Item $dir $replayDir -Recurse
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Mixed playback accepted' }
    catch { if ($_.Exception.Message -notlike 'Cannot mix practice speeds*') { throw } }
    Remove-Item -LiteralPath "$dir/fast-practice.txt"
    $steps | Set-Content "$dir/steps.log"
    $replay = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId
    if (!$replay.sameTotals -or !$replay.identicalTrace) { throw 'Matching replay rejected' }
    'roles-v1' | Set-Content "$dir/tactics.txt"
    'policy roles-v1' | Add-Content "$dir/steps.log"
    try { & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId; throw 'Mixed replay accepted' }
    catch { if ($_.Exception.Message -ne 'Replay policies differ.') { throw } }
    Remove-Item -LiteralPath "$dir/tactics.txt"
    $steps | Set-Content "$dir/steps.log"
    'action 1 Attack -> Attack' | Add-Content "$replayDir/steps.log"
    $replay = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId
    if ($replay.identicalTrace -or !$replay.firstReplay) { throw 'Extra replay move ignored' }
    $origin = New-Item -ItemType Directory -Path "$dir/return-leg"
    Copy-Item "$dir/steps.log" $origin.FullName
    $runs[1] | Set-Content "$replayDir/return-from.txt"
    $snapshotRuns = @($runs[0],$runs[1],$replayId,('story-' + ('f' * 32)))
    try { & "$root/scripts/balance-regression.ps1" -Scenario aging-poison -Panel Smoke -Snapshot -Runs $snapshotRuns | Out-Null; throw 'Experimental baseline accepted' }
    catch { if ($_.Exception.Message -notlike 'Experimental return captures*') { throw } }
    Remove-Item -LiteralPath "$replayDir/fast-practice.txt"
    try { & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch | Out-Null; throw 'Changed return accepted' }
    catch { if ($_.Exception.Message -notlike 'Return capture differs*') { throw } }
    $steps | Set-Content "$replayDir/steps.log"
    Copy-Item "$dir/benchmark.txt","$dir/result.csv" $origin.FullName
    & "$root/scripts/compare-battles.ps1" -Runs $runs[0],$replayId | Out-Null
    'changed' | Add-Content "$origin/result.csv"
    try { & "$root/scripts/compare-battles.ps1" -Runs $replayId | Out-Null; throw 'Changed result accepted' }
    catch { if ($_.Exception.Message -notlike 'Changed return evidence:*result.csv') { throw } }
    Copy-Item "$dir/result.csv" $origin.FullName -Force
    $shared = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch
    if (!$shared.sameTotals -or !$shared.identicalTrace) { throw 'Shared launch replay failed' }
    $independentId='story-' + [guid]::NewGuid().ToString('N')
    $independentDir="$root/BepInEx/config/menu-review/$independentId"
    New-Item -ItemType Directory -Path $independentDir | Out-Null
    foreach ($item in 'steps.log','original','complete.txt','build.txt','benchmark.txt','result.csv') {
        Copy-Item "$dir/$item" $independentDir -Recurse
    }
    $firstAudit=& "$root/scripts/compare-practice-speed.ps1" -Reference $independentId -Replay $runs[1] -FirstLeg
    if (!$firstAudit.identicalTrace -or !$firstAudit.sameTotals) { throw 'First leg audit failed' }
    try { & "$root/scripts/compare-practice-speed.ps1" -Reference $independentId -Replay $replayId -FirstLeg; throw 'Return accepted as first' }
    catch { if ($_.Exception.Message -notlike 'Expected independent and shared first*') { throw } }
    'keeperScale enemy 0 1 0.32' | Add-Content "$dir/steps.log"
    $drift = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch
    if ($drift.identicalTrace -or !$drift.identicalCombat -or $drift.identicalSetupScale) { throw 'Setup drift misclassified' }
    'decisionDamage 0 1 enemy 0 0.32' | Add-Content "$dir/steps.log"
    $drift = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch
    if ($drift.identicalCombat -or !$drift.identicalActions) { throw 'Decision damage drift ignored' }
    $evidence = foreach ($line in $steps) {
        if ($line -cmatch '^state (\d+ \d+ (?:ally|enemy) [012]) ') { "decisionDamage $($Matches[1]) 0.32" }
        $line
    }
    foreach ($path in "$dir/steps.log","$replayDir/steps.log","$origin/steps.log") { $evidence | Set-Content $path }
    $stats = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch
    if (!$stats.identicalDecisionDamage) { throw 'Complete damage history rejected' }
    ($evidence -replace '^decisionDamage (\d+ \d+) enemy 1 ', 'decisionDamage $1 enemy 2 ') | Set-Content "$dir/steps.log"
    $stats = & "$root/scripts/compare-practice-speed.ps1" -Reference $runs[1] -Replay $replayId -SharedLaunch
    if ($stats.decisionStatsRecorded) { throw 'Wrong damage seat accepted' }
    $steps | Set-Content "$dir/steps.log"
    foreach ($bad in 'absorbed 3 ally other 100 80','absorbed 0 ally other 80 100','absorbed 0 ally other 100 79') {
        $steps -replace '^absorbed 0 ally other 100 80$', $bad | Set-Content "$dir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Bad absorption accepted' }
        catch { if ($_.Exception.Message -notmatch 'Invalid shield loss|Inconsistent allyAbsorbed') { throw } }
    }
    $steps | Set-Content "$dir/steps.log"
    $loss = @(& "$root/scripts/compare-battles.ps1" -Runs $runs[0] -ShieldLoss)
    if ($loss[0].enemyTickHp -ne 25 -or $loss[0].enemyTickShield -ne 60 -or
        $loss[0].allyTickHp -ne 0 -or $loss[1].allyTickShield -ne 0) { throw 'Incorrect enemy tick attribution' }
    $steps -replace 'absorbed 1 ally other','absorbed 1 ally TriggerBurnDamage' -replace 'hp ally other Ice Blob 50 ', 'hp ally TriggerPoisonDamage Ice Blob 50 ' |
        Set-Content "$dir/steps.log"
    $result.allyTicks = 50
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $ticks = @(& "$root/scripts/compare-battles.ps1" -Runs $runs[-1] -ShieldLoss)
    if ($ticks[1].allyTickHp -ne 50 -or $ticks[1].allyTickShield -ne 45 -or
        $ticks[1].allyHpLost -ne 150 -or $ticks[0].allyTickHp -ne 0) { throw 'Incorrect allied tick attribution' }
    $result.allyTicks = 0
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $steps | Set-Content "$dir/steps.log"
    if ($loss.Count -ne 3 -or $loss[0].enemyAbsorbed -ne 90 -or $loss[1].allyAbsorbed -ne 45 -or
        $loss[2].allyGained -ne 40 -or $loss[2].enemyHpLost -ne 400) { throw 'Bad whole fight shield report' }
    $reserves = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Rounds 1 -Reserves)
    if ($reserves.Count -ne 8 -or $reserves[0].shield -ne 135 -or $reserves[0].covered -ne 3 -or
        $reserves[2].shield -ne 0 -or $reserves[2].hp -ne 1425) { throw 'Incorrect shield snapshots' }
    foreach ($rounds in 1,2) {
        $rows = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Rounds $rounds)
        if ($rows.Count -ne 2) { throw 'Expected both variants' }
        foreach ($row in $rows) {
            $expectedRate = if ($rounds -eq 1) { 25 } else { 50 }
            if ($row.sharedAllyAbsorbed -ne (20 + 45 * ($rounds - 1)) -or
                $row.sharedEnemyAbsorbed -ne 90) { throw 'Incorrect absorption window' }
            if ($row.sharedActions -ne $rounds -or $row.sharedHpPerAction -ne $expectedRate -or
                $row.sharedEnemyTicks -ne 25) { throw 'Incorrect shared action rate or tick subtotal' }
            if ($row.sharedHealing -ne 20 * ($rounds - 1) -or $row.sharedShielding -ne 50 -or
                $row.healing -ne 1020 -or $row.shielding -ne 90) { throw 'Support window mismatch' }
        }
    }
    $ramp = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Ramp)
    if ($ramp.Count -ne 4) { throw 'Missing ramp decisions' }
    foreach ($move in $ramp) {
        if ($move.round -eq 1) {
            if ($move.age -ne 4 -or $move.buffTypes -ne 4 -or $move.buffStacks -ne 8 -or
                $move.enemyHpLostDuringMove -ne 0 -or $move.enemyShieldLostDuringMove -ne 30) { throw 'Incorrect opener or tick attribution' }
        } elseif ($move.age -ne 5 -or $move.buffStacks -ne 0 -or !$move.substituted -or
            $move.enemyHpLostDuringMove -ne 75 -or $move.enemyShieldLostDuringMove -ne 0) { throw 'Incorrect second-round payoff' }
    }
    $early = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Ramp -Rounds 1)
    if ($early.Count -ne 2 -or $early.round -contains 2) { throw 'Ramp window mismatch' }
    $actors = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Actors -Rounds 1)
    $singleActors = @(& "$root/scripts/compare-battles.ps1" -Runs $runs[0] -Actors)
    # One seat shields on turn one, then attacks without a support proc.
    $steps -replace '^action 2 ', 'action 0 ' -replace '^absorbed 0 enemy other', 'absorbed 0 enemy TriggerBurnDamage' -replace '^gain 1 healing', "1 Upkeep Blob False`ngain 1 healing" |
        Set-Content "$dir/steps.log"
    $alternating = @(& "$root/scripts/compare-battles.ps1" -Runs $runs[1] -Actors)
    if ($alternating[0].supportActions -ne 1 -or $alternating[0].pressureActions -ne 1 -or
        $alternating[0].hybridActions -ne 0 -or $alternating[0].teamHealingOutsideMoves -ne 20) {
        throw 'Alternating actions or upkeep mixed with simultaneous support'
    }
    $steps -replace '^gain 1 healing', 'gain 0 healing' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs[1] -Actors | Out-Null; throw 'Wrong support round accepted' }
    catch { if ($_.Exception.Message -notlike 'Support round mismatch*') { throw } }
    $steps | Set-Content "$dir/steps.log"
    if ($singleActors.Count -ne 3 -or $singleActors[2].healingDuringMoves -ne 20 -or
        $singleActors[2].hybridActions -ne 1 -or $singleActors[1].hybridActions -ne 0 -or
        $singleActors[0].teamHealingOutsideMoves -ne 0) { throw 'Hybrid healing or terminal round leaked' }
    if ($ramp[0].shieldingDuringMove -ne 40 -or $ramp[1].healingDuringMove -ne 20) {
        throw 'Per-action support mismatch'
    }
    & "$root/scripts/test-battle-actors.ps1" -Runs $runs -Rounds 1 | Out-Null
    if ($actors.Count -ne 6) { throw 'Expected six seats' }
    foreach ($actor in $actors) {
        if ($actor.teamShieldingOutsideMoves -ne 10 -or $actor.healingDuringMoves -ne 0) {
            throw 'Team support attributed to a move'
        }
        if ($actor.seat -eq 0) {
            if ($actor.shieldingDuringMoves -ne 40 -or $actor.hybridActions -ne 1) {
                throw 'Missing support during shield damage'
            }
            if ($actor.enemyShieldLostDuringMoves -ne 30 -or $actor.chargeBefore -cne '12' -or $actor.shieldBefore -cne '45' -or $actor.sorcery -cne '2' -or
                $actor.regenBefore -cne '3' -or $actor.sidekickBefore -cne '1' -or $actor.gloryBefore -cne '2' -or
                $actor.mightBefore -cne '0' -or $actor.ageBefore -cne '4') {
                throw 'Pre-action snapshot mismatch'
            }
        } elseif ($actor.chargeBefore -or $actor.shieldBefore) { throw 'Invented action snapshot' }
    }
    foreach ($bad in 'gain 0 healing 1','gain 3 healing 1','gain 0 healing -1') {
        ($steps + $bad) | Set-Content "$dir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null }
        catch {
            if ($_.Exception.Message -notmatch 'Invalid support gain|Inconsistent healing') { throw }
            continue
        }
        throw "Accepted malformed evidence: $bad"
    }
    $duel = @(& "$PSScriptRoot/test-paired-battles.ps1" -Team regen -Rival critical -RivalVariant offense -Variants offense,defense,fortified -VerifyOnly)
    if ($duel.Count -ne 3 -or $duel.rival -cne 'critical' -or $duel.rivalVariant -cne 'offense') { throw 'Incorrect rival plan' }
    foreach ($badRival in 'unknown','critical') {
        try {
            & "$PSScriptRoot/test-paired-battles.ps1" -Team regen -Rival $badRival -Variants vanilla -VerifyOnly | Out-Null
            throw 'Invalid rival configuration accepted'
        } catch { if ($_.Exception.Message -notlike 'Use a known rival*') { throw } }
    }
    $pairOpts = @{Team='age'; Variants='peakhybrid'; Rival='poison'; RivalVariant='peak'; ReturnLeg=$true; VerifyOnly=$true}
    foreach ($badPair in @(@{},@{Practice=$runs[0];FastPractice=$true})) {
        try { & "$root/scripts/test-paired-battles.ps1" @pairOpts @badPair | Out-Null; throw 'Unsafe return accepted' }
        catch { if ($_.Exception.Message -notlike 'Return leg needs*') { throw } }
    }
    & "$root/scripts/test-paired-battles.ps1" @pairOpts -Practice $runs[0] | Out-Null
    $steps | Set-Content "$dir/steps.log"
    $result.rival = 'slime'
    $result.rivalVariant = 'campaign'
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    'slime','campaign' | Add-Content "$dir/benchmark.txt"
    'challenger slime campaign' | Add-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -Ramp | Out-Null; throw 'Wrong roster accepted' }
    catch { if ($_.Exception.Message -notlike 'Wrong rival seat*') { throw } }
    $result.opponents = 'Ice Blob:42:Dark:600+Blob:42:Light:500+Lava Blob:42:Dark:450'
    $duelSteps = @(
        $steps -replace '^lineup .*','lineup Control MountainPath_Test Ice Blob+Blob+Lava Blob' -replace '^opponents .*',"opponents $($result.opponents)"
        'challenger slime campaign'
        'rivalBuild 0 Ice Blob Dark IceShield2 / Staff|Helmet|VitalRing|ShieldGenerator'
        'rivalBuild 1 Blob Light AcidRain5 / RestoringWand|Tome|VitalRing|SustainRing'
        'rivalBuild 2 Lava Blob Dark Ignite5 / Staff|Tome|CritRing|ImpactRing'
        'scriptBuild 0 Ice Blob Dark IceShield2 / Staff|Helmet|VitalRing|ShieldGenerator'
        'scriptBuild 1 Blob Light AcidRain5 / RestoringWand|Tome|VitalRing|SustainRing'
        'scriptBuild 2 Lava Blob Dark Ignite5 / Staff|Tome|CritRing|ImpactRing'
        'rivalMove 0 0 IceShield2'
    )
    foreach ($index in 0,1) {
        $dir = "$root/BepInEx/config/menu-review/$($runs[$index])"
        $result.variant = @('offense','defense')[$index]
        [pscustomobject]$result | Export-Csv "$dir/result.csv"
        'slime',$result.variant,137,'Control',137,'slime','campaign' | Set-Content "$dir/benchmark.txt"
        $duelSteps | Set-Content "$dir/steps.log"
    }
    $pairs = @(& "$root/scripts/compare-battles.ps1" -Runs $runs)
    # This fixture tests the battle reader, not the native self-test gate.
    New-Item -ItemType File -Path "$root/scripts/test-balance-trials.ps1" | Out-Null
    $controls = foreach ($style in 'offense','defense','campaign') {
        foreach ($seat in 0..2) {
            $gear = (($duelSteps -cmatch "^scriptBuild $seat ")[0] -split ' / ')[1].Split('|')
            [pscustomobject]@{
                team='slime'; seed=137; level=42; variant=$style; slot=$seat; hp=500
                species=@('Ice Blob','Blob','Lava Blob')[$seat]; physicalEhp=750; magicalEhp=700
                weapon=$gear[0]; accessory1=$gear[1]; accessory2=$gear[2]; accessory3=$gear[3]
            }
        }
    }
    $controls | Export-Csv "$root/BepInEx/config/gear-trials.csv"
    foreach ($rounds in 1,2) {
        $tank = & "$root/scripts/compare-battles.ps1" -Runs $runs -Rounds $rounds -TankTarget
        $expected = if ($rounds -eq 1) { 115 } else { 190 }
        if ($tank.offenseTickPressure -ne 85 -or $tank.tankTickPressure -ne 85 -or
            $tank.nonTickPressureCostPct -ne 0) { throw 'Periodic shield damage misclassified' }
        if ($tank.offensePressure -ne $expected -or $tank.tankPressure -ne $expected -or
            $tank.pressureCostPct -ne 0) { throw 'Incorrect shared HP plus shield window' }
    }
    & "$root/scripts/compare-battles.ps1" -Runs $runs -Durability | Out-Null
    foreach ($side in 'scriptBuild','rivalBuild') {
        $duelSteps -replace "^($side 0 .+ / )Staff",'${1}Sword' | Set-Content "$dir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $runs -Durability | Out-Null; throw 'Wrong gear accepted' }
        catch { if ($_.Exception.Message -notlike 'Equipment differs*') { throw } }
    }
    $duelSteps | Set-Content "$dir/steps.log"
    $reverse = & "$root/scripts/reverse-match.ps1" -Run $runs[0] -VerifyOnly
    if ($reverse.team -cne 'slime' -or $reverse.variant -cne 'campaign' -or $reverse.rivalVariant -cne 'offense' -or
        $reverse.seed -ne 137 -or $reverse.battleSeed -ne 137) { throw 'Incorrect reverse match plan' }
    try {
        & "$root/scripts/test-paired-battles.ps1" -Team slime -Variants campaign -Rival slime -RivalVariant offense -ReverseFrom $runs[0] -BattleSeed 138 -VerifyOnly
        throw 'Changed battle seed accepted'
    } catch { if ($_.Exception.Message -notlike 'Reverse match changed*') { throw } }
    if ($pairs.Count -ne 2 -or $pairs.rivalActions -ne 1 -or $pairs.rival -cne 'slime') { throw 'Bad rival summary' }
    $duelSteps -replace 'Tome','Helmet' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Rival item drift accepted' }
    catch { if ($_.Exception.Message -notlike 'Unpaired battles*') { throw } }
    $duelSteps -replace 'action 2 Ignite5 -> Attack','action 2 Ignite5 -> Firestorm3' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Untrained substitution accepted' }
    catch { if ($_.Exception.Message -notlike 'Untrained script action*') { throw } }
    $duelSteps -replace 'rivalMove 0 0 IceShield2','rivalMove 0 0 IceShield3' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs | Out-Null; throw 'Untrained action accepted' }
    catch { if ($_.Exception.Message -notlike 'Untrained rival action*') { throw } }
    $result.variant = 'campaign'
    $result.rivalVariant = 'offense'
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    'slime','campaign',137,'Control',137,'slime','offense' | Set-Content "$dir/benchmark.txt"
    $duelSteps -replace 'challenger slime campaign','challenger slime offense' | Set-Content "$dir/steps.log"
    $swapped = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -SwapSides)
    if ($swapped[0].shieldRemoved -ne 90 -or $swapped[1].shieldRemoved -ne 65 -or
        $swapped[0].shieldLost -ne 65 -or $swapped[1].shieldLost -ne 90) { throw 'Shield perspective reversed' }
    if ($swapped[0].sharedFalls -ne 2 -or $swapped[1].sharedRivalFalls -ne 2 -or
        $swapped[1].sharedFalls -ne 0 -or $swapped[1].firstFallRound -ne 3 -or
        $swapped[0].firstFallRound -ne 2) { throw 'Incorrect zero-HP window or side' }
    if ($swapped.Count -ne 2 -or !$swapped[0].won -or $swapped[1].won -or
        $swapped[0].hpRemoved -ne 100 -or $swapped[1].hpLost -ne 100) { throw 'Wrong matchup perspective' }
    $result.turns = 1
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $duelSteps -replace 'challenger slime campaign','challenger slime offense' -replace '^(gain|absorbed) [12] ','$1 0 ' -replace '^[12] ','0 ' -replace '^state 1 ','state 0 ' | Set-Content "$dir/steps.log"
    $fast = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -SwapSides)
    if ($null -ne $fast[0].shieldRemoved -or $null -ne $fast[1].shieldLost) { throw 'No complete shield window' }
    if ($fast[1].sharedRounds -ne 0 -or $null -ne $fast[0].hpRemoved -or $null -ne $fast[1].sharedFalls -or
        $fast[1].totalHpLost -ne 500 -or $fast[0].totalHpLost -ne 150 -or
        $fast[0].totalFalls -ne 2 -or $fast[1].totalFalls -ne 1) { throw 'Incorrect sudden finish totals' }
    $result.turns = 3
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $duelSteps -replace 'challenger slime campaign','challenger slime offense' -replace 'scriptBuild 1 Blob Light AcidRain5','scriptBuild 1 Blob Light AcidRain4' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -SwapSides | Out-Null; throw 'Changed skill accepted' }
    catch { if ($_.Exception.Message -notlike 'Reciprocal skills*') { throw } }
    'slime','campaign',137,'Control',137,'slime','defense' | Set-Content "$dir/benchmark.txt"
    $result.rivalVariant = 'defense'
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $duelSteps -replace 'challenger slime campaign','challenger slime defense' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -SwapSides | Out-Null; throw 'Nonreciprocal matchup accepted' }
    catch { if ($_.Exception.Message -notlike 'Expected the same two builds*') { throw } }
    $result.variant = 'offense'
    $result.actions = 3
    $openingSteps = @(
        $duelSteps -replace '^1 Select','0 Select' -replace '^state 1 2','state 0 3' -replace '^gain 1 ','gain 0 ' |
            ForEach-Object {
                if ($_ -eq '0 Select Lava Blob True') {
                    $duelSteps -cmatch '^state 0 1 ' -replace '^state 0 1 ','state 0 2 '
                    'action 1 AcidRain5 -> AcidRain5'
                    'target Blob'
                }
                $_
            }
        'rivalMove 0 0 IceShield2'
    )
    foreach ($index in 0,1) {
        $dir = "$root/BepInEx/config/menu-review/$($runs[$index])"
        $result.rivalVariant = @('campaign','defense')[$index]
        [pscustomobject]$result | Export-Csv "$dir/result.csv"
        'slime','offense',137,'Control',137,'slime',$result.rivalVariant | Set-Content "$dir/benchmark.txt"
        $openingSteps -replace 'challenger slime campaign',"challenger slime $($result.rivalVariant)" | Set-Content "$dir/steps.log"
    }
    $open = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -Opening)
    if ($open.Count -ne 2 -or $open.defendersActing -ne 1 -or $open.firstRoundHpLost -ne 100) { throw 'Incorrect opener report' }
    if ($open.firstRoundTickLoss -ne 25 -or $open.responses -cne '0 IceShield2;0 IceShield2') { throw 'Missing tick or response evidence' }
    $openingSteps -replace 'challenger slime campaign','challenger slime defense' -replace '^target Blob','target Lava Blob' | Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -Opening | Out-Null; throw 'Changed opener accepted' }
    catch { if ($_.Exception.Message -notlike 'Opening attacks*') { throw } }
    $runner = "$root/scripts/test-paired-battles.ps1"
    $plan = & $runner -Team slime -Rival slime -Variants vanilla -RivalVariant vanilla -GearControlFrom $runs[0] -VerifyOnly
    if ($plan.variant -ne 'vanilla') { throw 'Missing vanilla control' }
    try { & $runner -Team slime -Rival slime -Variants offense -RivalVariant campaign -GearControlFrom $runs[0] -Seed 5731 -VerifyOnly
        throw 'Changed battle seed accepted for gear control' }
    catch { if ($_.Exception.Message -notlike 'Change only the gear seed*') { throw } }
    $result.variant = $result.rivalVariant = 'vanilla'
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    'slime','vanilla',137,'Control',137,'slime','vanilla' | Set-Content "$dir/benchmark.txt"
    $openingSteps -replace 'challenger slime campaign','challenger slime vanilla' -replace 'Staff','NativeStaff' | Set-Content "$dir/steps.log"
    $sweep = @(& "$root/scripts/compare-battles.ps1" -Runs $runs -GearSweep)
    if ($sweep.Count -ne 2 -or $sweep.defenderHp -ne 1550) { throw 'Incorrect gear control comparison' }
    if ($sweep.firstRoundLossPct -ne 6.5 -or $sweep.firstRoundNonTickLoss -ne 75) { throw 'Incorrect opening pressure' }
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs[0] -GearSweep | Out-Null; throw 'Missing control accepted' }
    catch { if ($_.Exception.Message -notlike 'Include vanilla*') { throw } }
    $scale = foreach ($side in 'ally','enemy') {
        foreach ($seat in 0..2) { "keeperScale $side $seat 1.5 0.48" }
    }
    $scale[0..4] | Add-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -GearSweep | Out-Null; throw 'Missing scale accepted' }
    catch { if ($_.Exception.Message -notlike 'Incomplete Keeper*') { throw } }
    $scale[5] | Add-Content "$dir/steps.log"
    $single = & "$root/scripts/compare-battles.ps1" -Runs $runs[1] -Opening
    if (!$single.keeperScale) { throw 'Missing scale flag' }
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -GearSweep | Out-Null; throw 'Mixed scale accepted' }
    catch { if ($_.Exception.Message -notlike 'Cannot mix scaled*') { throw } }
    'keeperScale ally 0 1 0.64' | Add-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $runs -GearSweep | Out-Null; throw 'Bad factor accepted' }
    catch { if ($_.Exception.Message -notlike 'Wrong Keeper factor*') { throw } }
    $result.turns = 3
    $result.actions = 2
    $result.rivalVariant = 'peak'
    $finished = foreach ($style in 'peak','peakguard','peakhybrid') {
        foreach ($actor in ($controls | Where-Object variant -eq offense)) {
            $copy = $actor.PSObject.Copy()
            $copy.variant = $style
            $copy
        }
    }
    $finished | Export-Csv "$root/BepInEx/config/gear-trials.csv"
    $series = foreach ($battle in 137,5731) {
        foreach ($variant in 'peak','peakguard') {
            $id = 'story-' + [guid]::NewGuid().ToString('N')
            $dir = "$root/BepInEx/config/menu-review/$id"
            Copy-Item "$root/BepInEx/config/menu-review/$($runs[0])" $dir -Recurse
            $result.battleSeed = $battle
            $result.variant = $variant
            $result.outcome = if ($battle -eq 5731 -and $variant -eq 'peakguard') { 'loss' } else { 'win' }
            [pscustomobject]$result | Export-Csv "$dir/result.csv"
            'slime',$variant,137,'Control',$battle,'slime','peak' | Set-Content "$dir/benchmark.txt"
            $seriesSteps = @($duelSteps -replace 'challenger slime campaign','challenger slime peak') + $scale
            $seriesSteps | Set-Content "$dir/steps.log"
            $id
        }
    }
    $report = @(& "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries -Rounds 2)
    $returnId = 'story-' + [guid]::NewGuid().ToString('N')
    $returnDir = "$root/BepInEx/config/menu-review/$returnId"
    Copy-Item "$root/BepInEx/config/menu-review/$($series[1])" $returnDir -Recurse
    $back = Import-Csv "$returnDir/result.csv"
    $back.variant = 'peak'
    $back.rivalVariant = 'peakguard'
    $back | Export-Csv "$returnDir/result.csv"
    'slime','peak',137,'Control',137,'slime','peakguard' | Set-Content "$returnDir/benchmark.txt"
    $seriesSteps -replace 'challenger slime peak','challenger slime peakguard' | Set-Content "$returnDir/steps.log"
    $response = @(& "$root/scripts/compare-battles.ps1" -Runs $series[1],$returnId -Matchups |
        Where-Object kind -eq Matchup)
    $savedTrace = Get-Content "$returnDir/steps.log"
    $focusIds=foreach ($arm in 'control','probe') {
        $focusId='story-'+[guid]::NewGuid().ToString('N')
        $focusDir="$root/BepInEx/config/menu-review/$focusId"
        Copy-Item $returnDir $focusDir -Recurse
        $focusRow=Import-Csv "$focusDir/result.csv"
        $focusRow.team='poison'
        $focusRow | Export-Csv "$focusDir/result.csv"
        'poison','peak',137,'Control',137,'slime','peakguard' | Set-Content "$focusDir/benchmark.txt"
        'roles-v1' | Set-Content "$focusDir/tactics.txt"
        $focusTrace=@(
            'policy roles-v1','keeperInfinityRule offline 10'
            foreach ($event in $savedTrace) {
                if ($event -eq 'target AllAllies') {
                    if ($arm -eq 'probe') { 'firstFocus 0 2','target Lava Blob' } else { 'target Ice Blob' }
                    continue
                }
                if ($event -like 'rivalMove *') { 'tactic 0 0 IceShield2 IceShield2 IceShield2' }
                $event -replace '^scriptBuild 0 Ice Blob Dark IceShield2','scriptBuild 0 Fungi Dark PoisonBomb5' -replace '^scriptBuild 1 Blob Light AcidRain5','scriptBuild 1 Fungi Dark Beating5' -replace '^scriptBuild 2 Lava Blob Dark Ignite5','scriptBuild 2 Troll Light Ignite5' -replace '^action 0 IceShield2 -> IceShield2','action 0 PoisonBomb5 -> PoisonBomb5' -replace '^(state 0 1 enemy 2 .*)$', '$1 debuff.Poison=2'
            }
        )
        $focusTrace | Set-Content "$focusDir/steps.log"
        $focusId
    }
    $focusIds[0] | Set-Content "$focusDir/first-focus.txt"
    $gearPlan=@{Team='poison'; Rival='slime'; Variants='vanilla'; RivalVariant='vanilla'
        GearControlFrom=$focusIds[0]; Seed=137; BattleSeed=137; VerifyOnly=$true}
    try { & $runner @gearPlan | Out-Null; throw 'Tactical control paired with native AI' }
    catch { if ($_.Exception.Message -notlike 'Practice policy mismatch*') { throw } }
    & $runner @gearPlan -Tactical | Out-Null
    $focusResult=& "$scripts/compare-first-focus.ps1" -Probe $focusIds[1]
    if (!$focusResult.changed -or $focusResult.after -ne 'Lava Blob') { throw 'Incorrect focus replay' }
    $focusTrace -replace 'firstFocus 0 2','firstFocus 1 2' | Set-Content "$focusDir/steps.log"
    try { & "$scripts/compare-first-focus.ps1" -Probe $focusIds[1]; throw 'Wrong original target accepted' }
    catch { if ($_.Exception.Message -notlike 'Incorrect first focus target*') { throw } }
    ($savedTrace + 'firstFocus 0 2') | Set-Content "$returnDir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Probe entered baseline' }
    catch { if ($_.Exception.Message -notlike 'First focus probe cannot enter baseline:*') { throw } }
    $savedTrace | Set-Content "$returnDir/steps.log"
    $savedComplete=Get-Content "$returnDir/complete.txt"
    'v0.64.75 1424x804 0' | Set-Content "$returnDir/complete.txt"
    try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Missing Infinity marker accepted' }
    catch { if ($_.Exception.Message -notlike 'Missing Infinity rule marker:*') { throw } }
    'v0.64.76 1424x804 0' | Set-Content "$returnDir/complete.txt"
    try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Missing opener accepted' }
    catch { if ($_.Exception.Message -notlike 'Missing opening rule marker:*') { throw } }
    (@('keeperOpeningRule offline 2','action 0','action 1','action 2') + $savedTrace) | Set-Content "$returnDir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Extra opener accepted' }
    catch { if ($_.Exception.Message -notlike 'Excess opening actions:*') { throw } }
    $savedTrace | Set-Content "$returnDir/steps.log"
    $savedComplete | Set-Content "$returnDir/complete.txt"
    foreach ($badGrant in 'keeperInfinity 9 ally 0 0 1','keeperInfinity 10 enemy 2 0 2','keeperInfinity 10 enemy 2 0 1') {
        ($savedTrace + 'keeperInfinityRule offline 10' + $badGrant) | Set-Content "$returnDir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Bad Infinity grant accepted' }
        catch { if ($_.Exception.Message -notlike 'Invalid Infinity grant:*') { throw } }
    }
    ($savedTrace + 'keeperInfinityRule offline 10') | Set-Content "$returnDir/steps.log"
    & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null
    $savedTurns = $back.turns
    $back.turns = 12
    $back | Export-Csv "$returnDir/result.csv"
    $lateTrace = $savedTrace + 'keeperInfinityRule offline 10' + @(
        'keeperInfinity 10 enemy 0 0 1','rivalMove 10 0 IceShield2'
        'keeperInfinity 11 enemy 0 1 2','rivalMove 11 0 IceShield2'
    )
    $lateTrace | Set-Content "$returnDir/steps.log"
    & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null
    foreach ($case in @(
        @{ trace=($lateTrace -cnotmatch '^keeperInfinity 11 '); error='Missing Infinity upkeep' }
        @{ trace=($lateTrace + 'keeperInfinity 11 enemy 0 1 2'); error='Duplicate Infinity grant' }
        @{ trace=($lateTrace + 'state 11 1 ally 1 100 0 10 special.Infinity=2' + 'keeperInfinity 11 ally 1 1 2'); error='Missing Infinity upkeep' }
        @{ trace=($lateTrace -replace '^keeperInfinity 11 enemy 0 1 2$', 'keeperInfinity 11 enemy 0 1 3'); error='Invalid Infinity grant' }
    )) {
        $case.trace | Set-Content "$returnDir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Bad late upkeep accepted' }
        catch { if ($_.Exception.Message -notlike "$($case.error):*") { throw } }
    }
    $back.turns = $savedTurns
    $back | Export-Csv "$returnDir/result.csv"
    $savedTrace | Set-Content "$returnDir/steps.log"
    $venomId='story-' + [guid]::NewGuid().ToString('N')
    $venomDir="$root/BepInEx/config/menu-review/$venomId"
    Copy-Item $returnDir $venomDir -Recurse
    $venom=Import-Csv "$venomDir/result.csv"
    $venom.rival='poison'
    $venom.opponents='Fungi:42:Dark:600+Fungi:42:Dark:500+Troll:42:Light:450'
    $venom | Export-Csv "$venomDir/result.csv"
    'slime','peak',137,'Control',137,'poison','peakguard' | Set-Content "$venomDir/benchmark.txt"
    'roles-v1' | Set-Content "$venomDir/tactics.txt"
    $venomTrace=@(
        $savedTrace -cnotmatch '^(rivalBuild|rivalMove) ' -replace '^lineup .*','lineup Control MountainPath_Test Fungi+Fungi+Troll' -replace '^opponents .*',"opponents $($venom.opponents)" -replace 'challenger slime','challenger poison'
        'rivalBuild 0 Fungi Dark PoisonBomb5 / Staff|Helmet|VitalRing|ShieldGenerator'
        'rivalBuild 1 Fungi Dark Beating5 / RestoringWand|Tome|VitalRing|SustainRing'
        'rivalBuild 2 Troll Light PoisonEater2|CorrosiveJabs5 / Staff|Tome|CritRing|ImpactRing'
        'policy roles-v1','targetTrace 1'
        'poisonPlan 0 0 1 0:0:550 1:0:450 2:0:450','tactic 0 0 Spore5 PoisonBomb5 PoisonBomb5'
        'rivalMove 0 0 PoisonBomb5','rivalTarget 0 0 PoisonBomb5 player-1 player-1'
        'poisonPlan 0 1 2 2:2:600 1:1:350','tactic 0 1 Spore5 Beating5 Beating5'
        'rivalMove 0 1 Beating5','rivalTarget 0 1 Beating5 player-0 player-2'
        'poisonPlan 0 2 2 2:2:600 1:2:750','tactic 0 2 BoulderToss PoisonEater2 PoisonEater2'
        'rivalMove 0 2 PoisonEater2','rivalTarget 0 2 PoisonEater2 player-2 player-2'
        'poisonPlan 1 2 0 0:0:500','tactic 1 2 BoulderToss CorrosiveJabs5 CorrosiveJabs5'
        'rivalMove 1 2 CorrosiveJabs5','rivalTarget 1 2 CorrosiveJabs5 player-0 player-0'
    )
    $venomTrace | Set-Content "$venomDir/steps.log"
    & "$root/scripts/compare-battles.ps1" -Runs $venomId -Rotation | Out-Null
    foreach ($bad in '0:3:500','0:0:500 0:0:500') {
        $venomTrace -replace '0:0:500$',$bad | Set-Content "$venomDir/steps.log"
        try { & "$root/scripts/compare-battles.ps1" -Runs $venomId -Rotation | Out-Null; throw 'Bad Poison plan accepted' }
        catch { if ($_.Exception.Message -notlike '*Poison*:*') { throw } }
    }
    $probeId = 'story-' + [guid]::NewGuid().ToString('N')
    $probeDir = "$root/BepInEx/config/menu-review/$probeId"
    Copy-Item $returnDir $probeDir -Recurse
    $probe = Import-Csv "$probeDir/result.csv"
    $probe.rival = 'critical'
    $probe.opponents = 'Thanatos:42:Light:600+Dracomer:42:Light:500+Blade Widow:42:Dark:450'
    $probe | Export-Csv "$probeDir/result.csv"
    'slime','peak',137,'Control',137,'critical','peakguard' | Set-Content "$probeDir/benchmark.txt"
    $probeTrace = @(
        $savedTrace -replace '^lineup .*','lineup Control MountainPath_Test Thanatos+Dracomer+Blade Widow' -replace '^opponents .*',"opponents $($probe.opponents)" -replace 'challenger slime','challenger critical' -replace '^rivalBuild 0 Ice Blob Dark IceShield2','rivalBuild 0 Thanatos Light GloryMight3' -replace '^rivalBuild 1 Blob Light AcidRain5','rivalBuild 1 Dracomer Light FullOffense3' -replace '^rivalBuild 2 Lava Blob Dark Ignite5','rivalBuild 2 Blade Widow Dark FatalCut|AirSickle4' -replace 'rivalMove 0 0 IceShield2','rivalMove 0 0 GloryMight3'
        'targetTrace 1','rivalTarget 0 0 GloryMight3 rival-all none','tactic 0 0 GloryMight3 GloryMight3 GloryMight3'
        'rivalMove 0 1 FullOffense3','rivalTarget 0 1 FullOffense3 rival-2 none','tactic 0 1 FullOffense3 FullOffense3 FullOffense3'
        'rivalMove 0 2 FatalCut','rivalTarget 0 2 FatalCut player-all none','tactic 0 2 AirSickle4 FatalCut FatalCut'
    )
    $probeTrace = @($probeTrace -cnotmatch '^hp ally other Ice Blob (50|100) ') +
        @('hp ally other Ice Blob 50 0 500','1 MonsterTurn Blob True','hp ally other Ice Blob 100 0 500')
    foreach ($mode in 'cut-only','buff-cut','buff-only') {
        $mode | Set-Content "$probeDir/tactics.txt"
        ($probeTrace + "policy $mode") | Set-Content "$probeDir/steps.log"
        try {
            & "$root/scripts/compare-battles.ps1" -Runs $probeId -Rotation | Out-Null
            if ($mode -eq 'buff-only') { throw 'Attack override accepted in target-only probe' }
        } catch { if ($mode -ne 'buff-only' -or $_.Exception.Message -notlike 'Unexpected probe move*') { throw } }
    }
    $probe.rivalVariant='peak'
    $probe.seed=5731
    $probe | Export-Csv "$probeDir/result.csv"
    'slime','peak',5731,'Control',137,'critical','peak' | Set-Content "$probeDir/benchmark.txt"
    $probeTrace=$probeTrace -replace 'challenger critical peakguard','challenger critical peak'
    'buff-cut' | Set-Content "$probeDir/tactics.txt"
    ($probeTrace + 'policy buff-cut') | Set-Content "$probeDir/steps.log"
    $nativeId='story-' + [guid]::NewGuid().ToString('N')
    $nativeDir="$root/BepInEx/config/menu-review/$nativeId"
    Copy-Item $probeDir $nativeDir -Recurse
    Remove-Item -LiteralPath "$nativeDir/tactics.txt"
    $probeTrace -cnotmatch '^tactic ' -replace 'FullOffense3 rival-2','FullOffense3 rival-1' -replace '0 2 FatalCut','0 2 AirSickle4' |
        Set-Content "$nativeDir/steps.log"
    $panel=@(& "$root/scripts/test-opening-probes.ps1" -Runs $probeId,$nativeId -BattleSeeds 137,5731)
    if ($panel.Count -ne 8 -or !$panel[3].buffChanged -or !$panel[3].cutChanged -or
        $panel[3].flipped -or $panel[1].winner -or $panel[4].rounds -or $panel[3].hpLost -ne 50 -or
        $panel[3].zeroHpEvents -ne 1 -or $panel[3].finisherTarget -ne 'player-all') { throw 'Incorrect partial probe panel' }
    try { & "$root/scripts/test-opening-probes.ps1" -Runs $probeId,$probeId; throw 'Duplicate probe accepted' }
    catch { if ($_.Exception.Message -notlike 'Duplicate or unrelated probe*') { throw } }
    $badPractice=New-Item -ItemType Directory -Path "$probeDir/sandbox"
    'changed' | Set-Content "$badPractice/Savegame1.dat"
    'sample' | Set-Content "$badPractice/slot-0.gear"
    try {
        & "$root/scripts/test-opening-probes.ps1" -Launch -Practice $probeId -Runs $nativeId
        throw 'Changed practice source accepted'
    } catch { if ($_.Exception.Message -notlike 'Practice source no longer matches*') { throw } }
    $probeRuns=@($probeId,$nativeId)
    foreach ($arm in 'cut-only','buff-only') {
        $extra='story-' + [guid]::NewGuid().ToString('N')
        $probeRuns+=$extra
        $extraDir="$root/BepInEx/config/menu-review/$extra"
        Copy-Item $probeDir $extraDir -Recurse
        $arm | Set-Content "$extraDir/tactics.txt"
        $trace=$probeTrace + "policy $arm"
        if ($arm -eq 'buff-only') {
            $trace=$trace -replace '0 2 FatalCut player-all none','0 2 AirSickle4 player-2 player-2' -replace '0 2 FatalCut$','0 2 AirSickle4' -replace 'AirSickle4 FatalCut FatalCut','AirSickle4 AirSickle4 AirSickle4'
        } else {
            $trace=$trace -replace 'FullOffense3 rival-2','FullOffense3 rival-1'
        }
        $trace | Set-Content "$extraDir/steps.log"
    }
    $summary=@(& "$root/scripts/test-opening-probes.ps1" -Summary -Runs $probeRuns -BattleSeeds 137,5731)
    if ($summary.Count -ne 4 -or $summary[0].completeSeeds -ne 1 -or $summary[0].pendingSeeds -ne 1 -or
        $summary[1].buffChanges -ne 0 -or $summary[1].attackChanges -ne 1 -or $summary[1].cutOverrides -ne 1 -or
        $summary[2].buffChanges -ne 1 -or $summary[2].attackChanges -ne 0 -or
        $summary[3].defenseWins + $summary[3].defenseLosses -ne 1) { throw 'Incorrect matched panel totals' }
    $blockedDir="$root/BepInEx/config/menu-review/$($probeRuns[2])"
    (Get-Content "$blockedDir/steps.log") -replace '0 2 FatalCut player-all none','0 2 AirSickle4 player-2 player-2' -replace '0 2 FatalCut$','0 2 AirSickle4' -replace 'AirSickle4 FatalCut FatalCut','AirSickle4 FatalCut AirSickle4' |
        Set-Content "$blockedDir/steps.log"
    $blocked=@(& "$root/scripts/test-opening-probes.ps1" -Summary -Runs $probeRuns)
    'cutCheck 80 100 0 False False' | Add-Content "$blockedDir/steps.log"
    $diagnosed=@(& "$root/scripts/test-opening-probes.ps1" -Runs $probeRuns[2])
    if ($diagnosed[1].cutCheck -cne 'mana 80/100') { throw 'Incorrect mana diagnosis' }
    if ($blocked[1].cutUnavailable -ne 1 -or $blocked[1].cutOverrides -ne 0 -or $blocked[1].attackChanges -ne 0) {
        throw 'Blocked ultimate counted as a switch'
    }
    'roles-v1' | Set-Content "$returnDir/tactics.txt"
    'policy roles-v1','tactic 0 0 Attack IceShield2 IceShield2' | Add-Content "$returnDir/steps.log"
    $controlId = 'story-' + [guid]::NewGuid().ToString('N')
    $controlDir = "$root/BepInEx/config/menu-review/$controlId"
    Copy-Item $returnDir $controlDir -Recurse
    Remove-Item -LiteralPath "$controlDir/tactics.txt"
    $savedTrace | Set-Content "$controlDir/steps.log"
    foreach ($path in "$controlDir/steps.log","$returnDir/steps.log") {
        'targetTrace 1','rivalTarget 0 0 IceShield2 rival-all none' | Add-Content $path
    }
    $comparison = & "$root/scripts/compare-rival-policies.ps1" -Native $controlId -Tactical $returnId
    if ($comparison.firstRecordedDifference -ne 'none' -or $comparison.nativeTargets -ne 'rival-all' -or $comparison.tacticalTargets -ne 'rival-all') {
        throw 'Missing opening target evidence'
    }
    ($savedTrace + 'targetTrace 1' + 'rivalTarget 0 0 IceShield2 rival-0 none') | Set-Content "$controlDir/steps.log"
    $changed = & "$root/scripts/compare-rival-policies.ps1" -Native $controlId -Tactical $returnId
    if ($changed.firstRecordedDifference -cne 'rivalTarget 0 0 IceShield2 rival-0 none vs rivalTarget 0 0 IceShield2 rival-all none') {
        throw 'Missed a change in targeting with identical moves'
    }
    ($savedTrace + 'targetTrace 1') | Set-Content "$controlDir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $controlId -Rotation | Out-Null; throw 'Incomplete targets accepted' }
    catch { if ($_.Exception.Message -notlike 'Incomplete rival targets*') { throw } }
    'rivalTarget 0 1 IceShield2 rival-all none' | Add-Content "$controlDir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $controlId -Rotation | Out-Null; throw 'Wrong actor accepted' }
    catch { if ($_.Exception.Message -notlike 'Invalid rival target*') { throw } }
    if ($comparison.flipped -or $comparison.nativeReply -cne '0 IceShield2') { throw 'Incorrect native comparison' }
    ($savedTrace -replace 'special.Charge=12','special.Charge=11') | Set-Content "$controlDir/steps.log"
    try { & "$root/scripts/compare-rival-policies.ps1" -Native $controlId -Tactical $returnId; throw 'Changed initial stacks accepted' }
    catch { if ($_.Exception.Message -notlike 'Inputs or pre-response events differ*') { throw } }
    try { & "$root/scripts/compare-battles.ps1" -Runs $series[1],$returnId -Matchups | Out-Null; throw 'Mixed AI accepted' }
    catch { if ($_.Exception.Message -notlike 'Cannot mix practice policies*') { throw } }
    (Get-Content "$returnDir/steps.log") -replace 'IceShield2 IceShield2$', 'IceShield2 Attack' | Set-Content "$returnDir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $returnId -Rotation | Out-Null; throw 'Wrong AI choice accepted' }
    catch { if ($_.Exception.Message -notlike 'Tactical execution mismatch*') { throw } }
    Remove-Item -LiteralPath "$returnDir/tactics.txt"
    $savedTrace | Set-Content "$returnDir/steps.log"
    $coverage = @(& "$root/scripts/compare-battles.ps1" -Runs $series[1],$returnId -Mechanics)
    "@{ fixture = @{ Builds = 'slime/peakguard','slime/peak','charge/peak' } }" | Set-Content "$root/scripts/balance-scenarios.ps1"
    $matrixOpts = @{Scenario='fixture';Panel='Smoke';GearSeed=137;Matrix=$true}
    $matrixRunner = "$root/scripts/balance-regression.ps1"
    $partial = @(& $matrixRunner @matrixOpts -Runs $series[1] -WarningAction SilentlyContinue)
    if ($partial.Count -ne 3 -or $partial[0].'slime/peak' -ne '-') { throw 'Counted an unpaired fight' }
    $partial = @(& $matrixRunner @matrixOpts -Runs $returnId,$series[1])
    $lines = @(& $matrixRunner -Scenario fixture -Panel Smoke -GearSeed 137 -Openings -ByMove -Runs $returnId,$series[1])
    if ($lines.Count -ne 2 -or $lines[0].opening -cne '0 IceShield2' -or $lines[0].openingTargets -cne 'AllAllies' -or $lines[0].reply -cne '0 IceShield2') {
        throw 'Opening trace included a later move or lost a first-round response'
    }
    if ($lines[0].hpLostBeforeReply -ne '25' -or $lines[0].tickLossBeforeReply -ne '25' -or
        $lines[0].tickFallsBeforeReply -ne '0') { throw 'Pre-reply totals included shields or later rounds' }
    # Keep total HP loss unchanged but put two finishes before the reply
    # and a third after it in the same round.
    $pressureTrace=foreach ($event in $savedTrace) {
        if ($event -eq 'hp enemy TriggerBurnDamage Blob 500 475 500') {
            'hp enemy other Blob 75 0 500'
            'hp enemy TriggerBurnDamage Blob 25 0 500'
            'rivalMove 0 0 IceShield2'
            'hp enemy other Blob 400 0 500'
        } elseif ($event -notin 'hp enemy other Blob 475 400 500','hp enemy other Blob 400 0 500','rivalMove 0 0 IceShield2') {
            $event
        }
    }
    $pressureTrace | Set-Content "$returnDir/steps.log"
    $pressure=@(& $matrixRunner -Scenario fixture -Panel Smoke -GearSeed 137 -Openings -ByMove -Runs $returnId,$series[1] |
        Where-Object zeroHpBeforeReply -eq 2)
    if ($pressure.Count -ne 1 -or $pressure[0].hpLostBeforeReply -ne '100' -or
        $pressure[0].tickLossBeforeReply -ne '25' -or $pressure[0].tickFallsBeforeReply -ne '1' -or
        $pressure[0].finishWindows -cne 'Slot 0: IceShield2;Burn') { throw 'Incorrect opening finish windows' }
    $savedTrace | Set-Content "$returnDir/steps.log"
    if ($partial[0].'slime/peak' -ne '1-1' -or $partial[1].'charge/peak' -ne '-') { throw 'Partial grid mismatch' }
    try { & $matrixRunner @matrixOpts -Runs $returnId,$returnId; throw 'Duplicate matrix accepted' }
    catch { if ($_.Exception.Message -notlike 'Wrong gear seed*') { throw } }
    try { & $matrixRunner @matrixOpts -Runs $series[3]; throw 'Outside panel accepted' }
    catch { if ($_.Exception.Message -notlike 'Unexpected fight outside*') { throw } }
    if ($coverage.Count -ne 4 -or $coverage[0].movesBeforeZero -ne 2 -or
        $coverage[1].periodicHpLoss -ne 'Burn=25' -or $coverage[1].movesBeforeZero -ne 0 -or
        $coverage[0].sampledPeakStacks -notmatch 'special.Charge=12') { throw 'Incorrect mechanics coverage' }
    if ($response.Count -ne 2 -or $response[0].scriptWonBoth -ne 1 -or $response[0].meanOwnResponders -ne 1 -or
        $response[0].meanOpposingResponders -ne 1 -or $response[0].unansweredWins -ne 0) {
        throw 'Reciprocal report missed defender actions'
    }
    $gridOpts = @{Builds=@('slime/peakguard','slime/peak'); Seed=137; BattleSeeds=@(137,5731)}
    $resumeGrid = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -ResumeFrom $series[1],$series[3])
    if ($resumeGrid.Count -ne 4 -or $resumeGrid[0].capture -ne $series[1] -or $resumeGrid[1].capture -or
        $resumeGrid[2].capture -ne $series[3]) { throw 'Incorrect side-swap resume' }
    & "$root/scripts/test-paired-battles.ps1" -GridInput $series[1] -Team charge -Variants peak -Rival poison -RivalVariant peakguard -VerifyOnly | Out-Null
    try { & "$root/scripts/test-paired-battles.ps1" -GridInput $series[1] -Team charge -Variants peak -VerifyOnly | Out-Null; throw 'Mixed grid rules accepted' }
    catch { if ($_.Exception.Message -notlike 'Grid input requires*') { throw } }
    if ($report[1].winsLostVsPeak -ne 1 -or $report[1].winsGainedVsPeak -ne 0 -or
        $report[1].pressurePairs -ne 2 -or $report[1].pressureCostBySeed -ne '137:0%; 5731:0%') {
        throw 'Incorrect matched peak outcomes or pressure'
    }
    $mix = 'story-' + [guid]::NewGuid().ToString('N')
    $mixDir = "$root/BepInEx/config/menu-review/$mix"
    Copy-Item $dir $mixDir -Recurse
    $mixedResult = Import-Csv "$mixDir/result.csv"
    $mixedResult.variant = 'peakhybrid'
    $mixedResult | Export-Csv "$mixDir/result.csv"
    'slime','peakhybrid',137,'Control',5731,'slime','peak' | Set-Content "$mixDir/benchmark.txt"
    $comparison = @(& "$root/scripts/compare-battles.ps1" -Runs ($series[2..3] + $mix) -TankTarget)
    if ($comparison.Count -ne 2 -or $comparison[1].variant -ne 'peakhybrid' -or
        $null -ne $comparison[1].damageInRange) { throw 'Incorrect three-way finished comparison' }
    $opts = @{Team='slime'; Rival='slime'; Seed=137; BattleSeeds=@(137,5731)}
    $trio = @(& "$root/scripts/compare-battles.ps1" -Runs ($series[2..3] + $mix) -PeakSeries -Rounds 2)
    if ($trio.Count -ne 3 -or $trio[2].variant -ne 'peakhybrid' -or
        $trio[2].measuredSeeds -ne 1 -or $trio[2].meanShielding -ne 50) { throw 'Incorrect hybrid series' }
    try { & "$root/scripts/compare-battles.ps1" -Runs ($series + $mix) -PeakSeries | Out-Null; throw 'Uneven hybrid seeds accepted' }
    catch { if ($_.Exception.Message -notlike 'Expected one finished pair*') { throw } }
    $mixPlan = @(& "$root/scripts/test-peak-series.ps1" @opts -IncludeHybrid -ResumeFrom ($series + $mix) -VerifyOnly)
    $pending = @($mixPlan | Where-Object { !$_.verified })
    if ($mixPlan.Count -ne 6 -or $pending.Count -ne 1 -or $pending[0].variant -ne 'peakhybrid' -or
        $pending[0].battleSeed -ne 137) { throw 'Hybrid resume would replay a finished capture' }
    & "$root/scripts/test-paired-battles.ps1" -Team slime -Rival slime -RivalVariant peak -Seed 137 -BattleSeed 12007 -Variants peak,peakguard,peakhybrid -SeriesInput $mix -VerifyOnly | Out-Null
    $widePlan=@(& "$root/scripts/test-peak-series.ps1" -Team slime -Rival slime -Seed 137 -BattleSeeds 137,5731,12007 -IncludeHybrid -ResumeFrom $mix -VerifyOnly)
    if ($widePlan.Count -ne 9 -or @($widePlan | Where-Object verified).Count -ne 1) { throw 'Incorrect nine-fight series' }
    $plan = @(& "$root/scripts/test-peak-series.ps1" @opts -ResumeFrom $series[0..2] -VerifyOnly)
    if ($plan.Count -ne 4 -or @($plan | Where-Object verified).Count -ne 3 -or
        $plan[3].variant -ne 'peakguard') { throw 'Incorrect partial peak resume plan' }
    $next = @(& "$root/scripts/test-paired-battles.ps1" -Team slime -Rival slime -RivalVariant peak -Seed 137 -BattleSeed 12007 -Variants peak,peakguard -SeriesInput $series[0] -VerifyOnly)
    if ($next.Count -ne 2 -or $next[0].verified) { throw 'Wrong new seed plan' }
    $replayed = @(& "$root/scripts/test-peak-series.ps1" @opts -ResumeFrom $series -VerifyOnly)
    if (@($replayed | Where-Object verified).Count -ne 4) { throw 'Finished captures would be replayed' }
    if ($report.Count -ne 2 -or $report[0].wins -ne 2 -or $report[1].wins -ne 1 -or
        $report[0].totalFalls -ne 4 -or $report[1].fightsWithFalls -ne 2 -or
        $report[1].meanActions -ne 2 -or $report[1].meanFalls -ne 2 -or $report[1].meanEnemyFalls -ne 0 -or
        $report[0].meanPressure -ne 190 -or $report[1].meanTickPressure -ne 85 -or
        $report[1].meanShielding -ne 50 -or $report[1].measuredPairs -ne 2) { throw 'Incorrect peak series' }
    $seriesSteps -replace '^scriptBuild 0 Ice Blob Dark IceShield2 ', 'scriptBuild 0 Ice Blob Dark IceShield2|Attack ' |
        Set-Content "$dir/steps.log"
    try { & "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries | Out-Null; throw 'Skill drift accepted' }
    catch { if ($_.Exception.Message -notlike 'PeakSeries requires*') { throw } }
    $result.turns = 1
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $seriesSteps -replace '^(gain|absorbed) [12] ','$1 0 ' -replace '^[12] ','0 ' -replace '^state 1 ','state 0 ' |
        Set-Content "$dir/steps.log"
    $short = @(& "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries)
    $shortTrio = @(& "$root/scripts/compare-battles.ps1" -Runs ($series[2..3] + $mix) -PeakSeries)
    if ($shortTrio.Count -ne 3 -or ($shortTrio.measuredSeeds -ne 0) -or
        ($shortTrio.excludedSeeds -ne '5731')) { throw 'Unmatched hybrid rounds counted' }
    if ($short[1].firstRoundWins -ne 0 -or $short[1].winsBeforeObservedEnemyTurn -ne 0 -or
        $short[1].openingEnemyFalls -ne 1 -or $short[1].meanOpeningActions -ne 1.5) { throw 'Incorrect opening loss' }
    if ($short[1].firstRoundFinishes -ne 1 -or $short[1].medianTurns -ne 2 -or
        $short[1].openingFalls -ne 2 -or $short[0].openingFalls -ne 0 -or
        $short[0].excludedSeeds -ne '5731' -or $short[0].measuredPairs -ne 1 -or
        $short[1].meanPressure -ne 115 -or $short[1].fights -ne 2) { throw 'Early finish biased peak series' }
    $none = @(& "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries -Rounds 3)
    $result.outcome = 'win'
    [pscustomobject]$result | Export-Csv "$dir/result.csv"
    $fastWin = @(& "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries)
    if ($fastWin[1].firstRoundWins -ne 1 -or $fastWin[1].winsBeforeObservedEnemyTurn -ne 1) {
        throw 'Missing opening victory'
    }
    '0 MonsterTurn Blob False' | Add-Content "$dir/steps.log"
    $answered = @(& "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries)
    if ($answered[1].firstRoundWins -ne 1 -or $answered[1].winsBeforeObservedEnemyTurn -ne 0) {
        throw 'Observed enemy turn ignored'
    }
    if ($null -ne $none[0].meanPressure -or $null -ne $none[1].meanHealing) { throw 'Missing rounds counted as zero' }
    try { & "$root/scripts/compare-battles.ps1" -Runs $series[0..2] -PeakSeries | Out-Null; throw 'Missing pair accepted' }
    catch { if ($_.Exception.Message -notlike 'Expected one finished pair*') { throw } }
    if ($report[0].ruleset -ne 'KeeperScaledRival') { throw 'Incorrect rival rules' }
    foreach ($id in $series[0..1]) {
        $dir = "$root/BepInEx/config/menu-review/$id"
        $wild = Import-Csv "$dir/result.csv" | Select-Object * -ExcludeProperty rival,rivalVariant
        'slime',$wild.variant,137,'Control',137 | Set-Content "$dir/benchmark.txt"
        $steps | Set-Content "$dir/steps.log"
        $wild.opponents = $opponents
        $wild | Export-Csv "$dir/result.csv"
    }
    $pve = @(& "$root/scripts/compare-battles.ps1" -Runs $series[0..1] -PeakSeries)
    try { & "$root/scripts/compare-battles.ps1" -Runs $series[0..1] -Matchups | Out-Null; throw 'Missing gear accepted' }
    catch { if ($_.Exception.Message -notlike 'Incomplete script builds*') { throw } }
    foreach ($id in $series[0..1]) {
        $duelSteps -cmatch '^scriptBuild ' | Add-Content "$root/BepInEx/config/menu-review/$id/steps.log"
    }
    $grid = @(& "$root/scripts/compare-battles.ps1" -Runs $series[0..1] -Matchups)
    $meal = '1:Damage:0.03|2:Health:250|2:Health:250'
    $finished | Select-Object *,@{n='meals';e={$meal}} | Export-Csv "$root/BepInEx/config/gear-trials.csv"
    try { & "$root/scripts/compare-battles.ps1" -Runs $series[0] -Matchups | Out-Null; throw 'Missing meals accepted' }
    catch { if ($_.Exception.Message -notlike 'Incomplete meal evidence*') { throw } }
    $log = "$root/BepInEx/config/menu-review/$($series[0])/steps.log"
    $originalSteps = Get-Content $log
    foreach ($seat in 0..2) { "meals scriptBuild $seat $meal" | Add-Content $log }
    & "$root/scripts/compare-battles.ps1" -Runs $series[0] -Matchups | Out-Null
    (Get-Content $log) -replace '1:Damage:0.03','1:Damage:0.05' | Set-Content $log
    try { & "$root/scripts/compare-battles.ps1" -Runs $series[0] -Matchups | Out-Null; throw 'Changed meals accepted' }
    catch { if ($_.Exception.Message -notlike 'Meals differ from stat trial*') { throw } }
    $originalSteps | Set-Content $log
    $finished | Export-Csv "$root/BepInEx/config/gear-trials.csv"
    $wildGrid = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Regions Control,Underworld -ResumeFrom $series[0..1])
    if ($wildGrid.Count -ne 8 -or $wildGrid[0].capture -ne $series[1] -or $wildGrid[1].capture -ne $series[0] -or
        $wildGrid[2].capture) { throw 'Wrong wild grid resume' }
    if ($grid.Count -ne 4 -or $grid[3].kind -ne 'GearSwap' -or $grid[3].games -ne 1 -or
        $grid[2].teams -ne 1 -or $grid[2].builds -ne 2 -or
        $grid[2].coverage -ne 'Single roster tested') { throw 'Counted outfits as separate teams' }
    if ($pve.Count -ne 2 -or $pve[0].ruleset -ne 'WildPvE' -or $pve[0].rival) { throw 'Incorrect PvE rules' }
    if ($pve[0].purpose -ne 'Farming and mechanics' -or $report[0].purpose -ne 'Build comparison') {
        throw 'Incorrect endgame report purpose'
    }
    $wildPlan = @(& "$root/scripts/test-peak-series.ps1" -Team slime -Region Control -Seed 137 -BattleSeeds 137,5731 -ResumeFrom $series[0..1] -VerifyOnly)
    $wildMix = @(& "$root/scripts/test-peak-series.ps1" -Team slime -Region Control -Seed 137 -BattleSeeds 137,5731 -ResumeFrom $series[0..1] -IncludeHybrid -VerifyOnly)
    if ($wildMix.Count -ne 6 -or $wildMix[2].verified -or $wildMix[5].variant -ne 'peakhybrid') { throw 'Incorrect wild trio' }
    if ($wildPlan.Count -ne 4 -or @($wildPlan | Where-Object verified).Count -ne 2) { throw 'Wild resume failed' }
    & "$root/scripts/test-paired-battles.ps1" -Team slime -Region Control -Seed 137 -BattleSeed 5731 -SeriesInput $series[0] -Variants peak,peakguard -VerifyOnly | Out-Null
    try { & "$root/scripts/compare-battles.ps1" -Runs $series -PeakSeries | Out-Null; throw 'Mixed modes accepted' }
    catch { if ($_.Exception.Message -notlike 'Cannot mix scaled*') { throw } }
    # Replace the temporary runner before exercising -Launch. No Unity or Steam.
    $journal = "$root/BepInEx/config/menu-review/grid-resume.txt"
    '../bad' | Set-Content $journal
    try { & "$root/scripts/test-matchup-grid.ps1" @gridOpts -Checkpoint resume | Out-Null; throw 'Malformed checkpoint accepted' }
    catch { if ($_.Exception.Message -notlike 'Invalid grid checkpoint*') { throw } }
    $series[0..1] | Set-Content $journal
    $recovered = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Regions Control,Underworld -Checkpoint resume)
    if ($recovered[0].capture -ne $series[1] -or $recovered[1].capture -ne $series[0] -or $recovered[2].capture) {
        throw 'Checkpoint lost verified progress'
    }
    Copy-Item "$PSScriptRoot/mock-grid-runner.ps1" "$root/scripts/test-paired-battles.ps1" -Force
    $later=@(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Launch -Practice $series[0] -DeferSeeds 137 -Limit 1)
    if ($later.Count -ne 4 -or $later[0].capture -or $later[1].capture -or !$later[2].capture -or $later[3].capture) {
        throw 'Deferred battle counted or launch budget ignored'
    }
    try { & "$root/scripts/test-matchup-grid.ps1" @gridOpts -DeferSeeds 999; throw 'Unknown deferred seed accepted' }
    catch { if ($_.Exception.Message -notlike 'Deferred seed outside*') { throw } }
    $paired = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Launch -Practice $series[0] -SharedLaunch -Limit 4)
    if ($paired[1].capture -cne ('story-' + ('b' * 32)) -or $paired[2].capture -cne ('story-' + ('c' * 32)) -or
        $paired[3].capture -cne ('story-'+('d'*32))) { throw 'Queue stopped at loss' }
    $single = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Launch -Practice $series[0] -SharedLaunch -Limit 1)
    if (!$single[0].capture -or $single[1].capture) { throw 'Shared launch exceeded fight budget' }
    & "$root/scripts/test-matchup-grid.ps1" @gridOpts -Launch -Practice $series[0] -Checkpoint fresh -Limit 1 | Out-Null
    if ((Get-Content "$root/BepInEx/config/menu-review/grid-fresh.txt") -cne ('story-' + ('a' * 32))) {
        throw 'Missing checkpoint after first completed fight'
    }
    $batch = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Launch -Practice $series[0])
    if ($batch.Count -ne 4 -or @($batch | Where-Object capture).Count -ne 4 -or
        ((Get-Content "$root/scripts/launches.txt") -join ',') -ne '1,4,1,1,4') { throw 'Expected one launch for the entire grid' }
    $batch = @(& "$root/scripts/test-matchup-grid.ps1" @gridOpts -Regions Control,Underworld -Launch -Limit 1 -ResumeFrom $series[0..1])
    if ($batch[2].capture -ne "reused:$($series[0])" -or $batch[3].capture) { throw 'Resume launch budget or source changed' }
    'Passed shield accounting, support windows, ramp, rival planning, roster and peak series checks.'
} finally {
    $resolved = (Resolve-Path -LiteralPath $root).Path
    if ((Split-Path $resolved -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\','/') -and
        (Split-Path $resolved -Leaf) -match '^rgm-support-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
