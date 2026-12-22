# A batch spans all chosen cases and seeds. Preview by default.
param([string]$Suite='native-keepers',[int]$Start=1,[ValidateRange(1,1000)][int]$Cases=1,
    [ValidateRange(1,32)][int]$SeedIndex=1,[ValidateRange(1,32)][int]$Seeds=1,[switch]$AllCases,
    [ValidatePattern('^story-[a-f0-9]{32}$')][string]$Practice,[switch]$Launch,[switch]$Rotate)
$ErrorActionPreference='Stop'
$coverage=@(& "$PSScriptRoot/battle-coverage.ps1")
if ($Suite -ceq 'all') {
    if ($Rotate) { throw 'Rotate one roster suite at a time.' }
    # Interleave suite families. An overlapping case should not weight the results twice.
    $seen=@{}
    $groups=@($coverage | Group-Object suite)
    $rounds=($groups | Measure-Object Count -Maximum).Maximum
    $plan=@(for ($i=0;$i -lt $rounds;$i++) {
        foreach ($group in $groups) {
            if ($i -ge $group.Count) { continue }
            $case=$group.Group[$i]
            $sides=@("$($case.team)/$($case.gear)","$($case.target)/$($case.other)") | Sort-Object
            $key="$($case.mode):$($sides -join ':')"
            if (!$seen[$key]) { $seen[$key]=$true; $case }
        }
    })
} else {
    $plan=@($coverage | Where-Object suite -ceq $Suite)
}
if ($Rotate) {
    . "$PSScriptRoot/battle-rotation.ps1"
    $plan=@(Get-BattleRotation $plan)
}
$panel=@(& "$PSScriptRoot/battle-seeds.ps1")
if ($AllCases) { $Cases=$plan.Count-$Start+1 }
if ($Start -lt 1 -or $Cases -lt 1 -or $Start+$Cases-1 -gt $plan.Count -or $SeedIndex+$Seeds-1 -gt $panel.Count) {
    throw 'Invalid suite, case range or seed range.'
}
$jobs=@(foreach ($seed in $panel[($SeedIndex-1)..($SeedIndex+$Seeds-2)]) {
    foreach ($case in $plan[($Start-1)..($Start+$Cases-2)]) {
        $a,$b=$case.team,$case.target
        $x,$y=$case.gear,$case.other
        foreach ($leg in 1..$(if ($case.mode -eq 'Wild') {1} else {2})) {
            $team,$reserve=$a.Split('+')
            $opts=@{Team=$team;Variants=@($x);Seed=5731;BattleSeed=$seed;StageOnly=$true;FastPractice=$true}
            if ($case.mode -eq 'Wild') { $opts.Region=$b }
            else {
                $rival,$bench=$b.Split('+')
                $opts.Rival=$rival
                $opts.RivalVariant=$y
                if ($reserve) { $opts.ReserveTeam=$reserve; $opts.RivalReserveTeam=$bench }
            }
            [pscustomobject]@{mode=$case.mode;opener=$a;target=$b;style=$x;other=$y;seed=$seed;options=$opts}
            $a,$b=$b,$a
            $x,$y=$y,$x
        }
    }
})
if (!$Launch) { return $jobs | Select-Object mode,opener,target,style,other,seed }
if (!$Practice) { throw 'Use a completed practice copy.' }
$runner="$PSScriptRoot/test-paired-battles.ps1"
$rows=@(& $runner -Queue $jobs.options -Practice $Practice -StageOnly)
$runs=@($rows.capture)
& "$PSScriptRoot/publish-battle-batch.ps1" -Runs $runs -Expected $jobs.Count
$runs
