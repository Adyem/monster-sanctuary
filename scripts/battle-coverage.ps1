# A single plan feeds both the batch runner and the Sheet coverage report.
$ErrorActionPreference='Stop'
$plans=& "$PSScriptRoot/balance-scenarios.ps1"
function CaseRow($suite,$mode,$left,$right) {
    $a,$style=$left.Split('/')
    $b,$other=$right.Split('/')
    [pscustomobject]@{suite=$suite;mode=$mode;team=$a;gear=$style;target=$b;other=$other}
}
$duels=@(& "$PSScriptRoot/keeper-scenarios.ps1")
for ($i=0;$i -lt $duels.Count;$i+=2) {
    CaseRow 'native-keepers' '6v6' "$($duels[$i])/peak" "$($duels[$i+1])/peak"
}
foreach ($suite in ($plans.Keys | Sort-Object)) {
    $plan=$plans[$suite]
    $builds=$plan.Builds
    for ($i=0;$i -lt $builds.Count;$i++) {
        if ($plan.Regions) {
            foreach ($region in $plan.Regions) { CaseRow $suite Wild $builds[$i] $region }
        } else {
            for ($j=$i+1;$j -lt $builds.Count;$j++) { CaseRow $suite '3v3' $builds[$i] $builds[$j] }
            if ($plan.AgainstFirst) { break }
        }
    }
}
foreach ($build in $plans['roster-duels'].Builds) {
    foreach ($area in 'AncientWoods','SunPalace','HorizonBeach','MagmaChamber','MysticalWorkshop','Underworld','AbandonedTower','ForgottenWorld') {
        CaseRow 'wild-rosters' Wild $build $area
    }
}
foreach ($style in 'vanilla','first','best5','campaign','offense','defense','fortified','peak','peakhybrid','peakguard') {
    CaseRow 'gear-controls' Wild "poison/$style" Underworld
}
foreach ($style in 'offense','defense','fortified') {
    CaseRow 'durability' '3v3' "regen/$style" critical/offense
}
