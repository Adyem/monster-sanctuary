function Get-BattleRotation($Plan) {
    if ($Plan[0].suite -eq 'wild-rosters') {
        $teams=@($Plan.team | Select-Object -Unique)
        $regions=@($Plan.target | Select-Object -Unique)
        $lookup=@{}
        foreach ($case in $Plan) { $lookup["$($case.team)/$($case.target)"]=$case }
        for ($round=0; $round -lt $regions.Count; $round++) {
            for ($i=0; $i -lt $teams.Count; $i++) {
                $region=$regions[($i+$round)%$regions.Count]
                $lookup["$($teams[$i])/$region"]
            }
        }
        return
    }
    if ($Plan[0].suite -ne 'roster-duels') { throw 'Rotate requires roster-duels or wild-rosters.' }
    $teams=@($Plan.team + $Plan.target | Select-Object -Unique)
    # Circle schedule. A blank seat gives odd rosters one bye per round.
    $lookup=@{}
    foreach ($case in $Plan) {
        $lookup["$($case.team)/$($case.target)"]=$case
        $lookup["$($case.target)/$($case.team)"]=$case
    }
    if ($teams.Count%2) { $teams+=''}
    $last=$teams.Count-1
    for ($round=0; $round -lt $last; $round++) {
        for ($i=0; $i -lt $teams.Count/2; $i++) {
            $a,$b=$teams[$i],$teams[$last-$i]
            if ($a -and $b) { $lookup["$a/$b"] }
        }
        $teams=@($teams[0],$teams[$last])+$teams[1..($last-1)]
    }
}
