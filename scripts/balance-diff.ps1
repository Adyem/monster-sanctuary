function Compare-BalanceSnapshot($Before,$After) {
    $index = @{}
    $fields = 'outcome','turns','responders','rivalActions','actions','enemyLoss','allyLoss','enemyTicks','allyTicks',
        'allyAbsorbed','enemyAbsorbed','healing','shielding','allyOneShots','enemyOneShots','lowMana','fallbacks'
    foreach ($side in 'old','new') {
        $rows = if ($side -eq 'old') { $Before } else { $After }
        foreach ($row in $rows) {
            if ($row.schema -cne '1' -or !$row.fight -or !$row.loadout -or !$row.room -or
                $row.outcome -cnotin 'win','loss' -or ($fields | Where-Object { !$row.PSObject.Properties[$_] })) {
                throw 'Malformed balance snapshot.'
            }
            $key = "$($row.scenario)/$($row.gearSeed)/$($row.fight)"
            if (!$index[$key]) { $index[$key] = @{} }
            if ($index[$key][$side]) { throw "Duplicate balance row: $key" }
            $index[$key][$side] = $row
        }
    }
    foreach ($key in ($index.Keys | Sort-Object)) {
        $a = $index[$key].old
        $b = $index[$key].new
        $changes = @()
        $status = if (!$a) { 'Added' }
        elseif (!$b) { 'Missing' }
        else {
            foreach ($field in (@('game','rules','infinityRule','openingRule','room','loadout') + $fields)) {
                if ([string]$a.$field -cne [string]$b.$field) {
                    $changes += "${field}: $($a.$field) -> $($b.$field)"
                }
            }
            if ($changes -match '^(game|rules|infinityRule|openingRule|room|loadout):') { 'InputsChanged' }
            elseif ($changes.Count) { 'Changed' }
            else { 'Unchanged' }
        }
        [pscustomobject]@{
            key=$key; status=$status; changes=$changes -join '; '
            baselinePlayback=$a.playback; currentPlayback=$b.playback
        }
    }
}
