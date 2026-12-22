# Append scenarios here. Keep names and seed order stable across releases.
@{
    'slime-critical' = @{ Builds = 'slime/peak','critical/peak' }
    'poison-slime' = @{ Builds = 'slime/peak','poison/peak' }
    'roster-duels' = @{
        Builds = 'slime/peak','critical/peak','charge/peak','plainage/peakhybrid','poison/peak',
            'age/peakhybrid','plaincrit/peak','chill/peakhybrid','burn/peak','regen/peakguard',
            'aquatic/peak','blind/peakhybrid','dragon/peak','goblin/peak','reptile/peakhybrid',
            'shock/peak','sorcery/peak'
    }
    'charge-poison' = @{
        Builds = 'poison/peak','charge/peak','charge/peakguard','charge/peakhybrid'
        AgainstFirst = $true
    }
    'mixed-duels' = @{ Builds = 'charge/peak','chill/peakhybrid','slime/peakguard','poison/peak' }
    'aging-poison' = @{
        Builds = 'poison/peak','plainage/peakhybrid','age/peakhybrid'
        AgainstFirst = $true
    }
    'shift-controls' = @{
        Builds = 'poison/peak','plaincrit/peak','critical/peak','plainage/peakhybrid','age/peakhybrid'
        AgainstFirst = $true
    }
    'wild-endgame' = @{
        Builds = 'charge/peak','chill/peakhybrid','slime/peakguard','poison/peak'
        Regions = 'Underworld','AbandonedTower','ForgottenWorld'
    }
}
