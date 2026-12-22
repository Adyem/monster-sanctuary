param([string]$Catalog = "$PSScriptRoot/../BepInEx/config/gear-trial-skills.txt")
$ErrorActionPreference = 'Stop'
$src = "$PSScriptRoot/../src/MonsterSanctuaryMod"
$profiles = @(& "$PSScriptRoot/trial-profiles.ps1")
$skills = @{}
foreach ($line in Get-Content -LiteralPath $Catalog) {
    if ($line -cmatch '^# (.+) (\S+ \S+ \S+)$') {
        $name = $Matches[1]
        $skills[$name] = @($Matches[2].Split(' '))
    } elseif ($line -cmatch '^\d (.+)$') {
        $skills[$name] += $Matches[1].Split('|')
    }
}
$talents = @{}
foreach ($line in Get-Content "$src/TrialTalents.cs") {
    if ($line -cmatch '^\s*"([^"]+)"(?: when build.Team == "(\w+)")? => \("([^"]+)", "([^"]+)"\),') {
        $key = "$($Matches[2])/$($Matches[1])"
        $talents.Add($key, @($Matches[3]) + $Matches[4].Split('|'))
    }
}
$seat = 0
$issues = @()
foreach ($line in Get-Content "$src/BalanceTrials.cs") {
    if ($line -cnotmatch '^\s*new\("(\w+)", "([^"]+)", EShift\.(\w+), "([^"]+)", "([^"]+)",') { continue }
    $profile = $profiles[$seat++]
    $name = $Matches[2]
    if ($Matches[1] -cne $profile.team -or $name -cne $profile.species -or $Matches[3] -cne $profile.shift) {
        throw "Profile mismatch at seat $seat ($name)"
    }
    $tree = "$($profile.team)/$name"
    if (!$talents.ContainsKey($tree)) { $tree = "/$name" }
    if (!$skills[$name] -or !$talents[$tree]) { throw "Missing tree: $name" }
    if ($skills[$name][0..2] -cnotcontains $talents[$tree][0]) { throw "Wrong ultimate: $tree" }
    $required = $Matches[4].Split(' ') + $Matches[5].Split('|') + $talents[$tree]
    foreach ($key in $required) {
        if ($skills[$name] -cnotcontains $key) { $issues += "$name / $key" }
    }
}
if ($issues.Count) { throw "Unknown skills: $($issues -join '; ')" }
foreach ($line in Get-Content "$src/BalanceTrials.cs") {
    if ($line -cnotmatch 'ShiftControl\("(\w+)", "(\w+)", ([012, ]+)\)') { continue }
    $name = $Matches[1]
    $control = @($profiles | Where-Object team -eq $Matches[2])
    $normal = $Matches[3] -split ', '
    foreach ($i in 0..2) {
        $profile = $profiles[$seat++]
        $shift = if ("$i" -in $normal) { 'Normal' } else { $control[$i].shift }
        if ($profile.team -cne $name -or $profile.shift -cne $shift -or $profile.species -cne $control[$i].species -or
            $profile.metric -cne $control[$i].metric -or $profile.bonus -cne $control[$i].bonus) {
            throw "Shift control mismatch: $name seat $i"
        }
    }
}
if (!$seat -or $seat -ne $profiles.Count) { throw 'Build count mismatch' }
foreach ($group in ($profiles | Group-Object team)) {
    if ($group.Count -ne 3) { throw "Incomplete team: $($group.Name)" }
    $plan = @(& "$PSScriptRoot/test-paired-battles.ps1" -Team $group.Name -VerifyOnly)
    if (($plan.variant -join ',') -cne 'vanilla,campaign') { throw "Missing pair: $($group.Name)" }
}
"Checked $seat seats against local skill names, shifts and runner plans. No battles launched."
