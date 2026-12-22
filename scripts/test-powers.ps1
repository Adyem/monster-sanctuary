$ErrorActionPreference = 'Stop'
$dll = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MonsterSanctuaryMod\bin\Release\net472\MonsterSanctuaryMod.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$type = $assembly.GetType('MonsterSanctuaryMod.PowerText', $true)
$powers = $assembly.GetType('MonsterSanctuaryMod.LegendaryEffect', $true)
$lookup = $type.GetMethod('For', [Reflection.BindingFlags]'Static,NonPublic')
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$name = $type.GetField('Name', $flags)
$effect = $type.GetField('Effect', $flags)
$tooltip = $type.GetProperty('Tooltip', $flags)
function Bonuses([string]$line) {
    ([regex]::Matches($line, '[-+]?\d+%|[+]\d+') | ForEach-Object Value | Sort-Object) -join ','
}
$checks = 0
foreach ($language in 'English','French','Spanish','German','Italian','Portuguese','Russian','Chinese','Japanese') {
    $names = @{}
    foreach ($power in [Enum]::GetValues($powers)) {
        $english = $lookup.Invoke($null, @('English', $power))
        $row = $lookup.Invoke($null, @($language, $power))
        $title = $name.GetValue($row)
        $body = $effect.GetValue($row)
        $line = $tooltip.GetValue($row, $null)
        if ($power.ToString() -eq 'None') {
            if ($line -or $title -or $body) { throw 'Unexpected text for empty power' }
            continue
        }
        if (!$title -or !$body -or $names.ContainsKey($title) -or $line -cne "${title}: $body") {
            throw "Missing or ambiguous $language power: $power"
        }
        $names[$title] = $true
        if ((Bonuses $body) -cne (Bonuses $effect.GetValue($english))) {
            throw "Changed percentage or stack count in $language $power"
        }
        if ($language -ne 'English' -and
            ($title -ceq $name.GetValue($english) -or $body -ceq $effect.GetValue($english))) {
            throw "Missing translation for $language $power"
        }
        if ($lookup.Invoke($null, @('Unknown', $power)) -ne $english) { throw "Fallback failed: $power" }
        $checks++
    }
}
Write-Output "Passed $checks localized power label, tooltip, bonus and fallback checks."
$restore = $assembly.GetType('MonsterSanctuaryMod.TeamGear',$true).GetMethod('RestoresPower',[Reflection.BindingFlags]'Static,NonPublic')
$ranks = $assembly.GetType('MonsterSanctuaryMod.GearRarity',$true)
$tests = 0
foreach ($requested in [Enum]::GetValues($powers)) {
    foreach ($offered in [Enum]::GetValues($powers)) {
        foreach ($rank in [Enum]::GetValues($ranks)) {
            foreach ($active in $false,$true) {
                $expected = $rank.ToString() -eq 'Legendary' -and !$active -and
                    $requested.ToString() -ne 'None' -and $requested -eq $offered
                if ($restore.Invoke($null,@($requested,$offered,$rank,$active)) -ne $expected) {
                    throw "Team power match failed: $requested / $offered / $rank / active=$active"
                }
                $tests++
            }
        }
    }
}
Write-Output "Passed $tests saved-team power match checks."
