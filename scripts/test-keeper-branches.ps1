# Detect new or removed encounter checks on game updates. This is a coverage
# inventory, not proof that every effect executed or that the formulas match.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path "$root/BepInEx/core/Mono.Cecil.dll"
$areas=[ordered]@{
    Formulas=@(
        'EquipmentThornTendril.OnGettingAttacked','BuffManager.TriggerPoisonDamage','BuffManager.TriggerBurnDamage'
        'PassiveReflect.OnPostBeingHit','PassiveReflect.OnPostBeingCounterAttackHit'
        'PassiveReflectBleed.ReflectDamage','PassiveSingleStrike.OnCalculateStats'
    )
    PracticeRules=@('CombatController.AutoSelectMonster','Monster.TriggerUpkeepEffects','Monster.CalculateCurrentStats')
    MissingRosterAndAI=@(
        'CombatController.get_CurrentMonsterAI','CombatController.StartCombat','CombatController.SetupPlayerMonsters'
        'CombatController.SetupEnemies','CombatController.SetupEnemy','CombatController.SetupKeeperBattleEnemies'
        'CombatController.UpkeepUpdate','CombatController.MonsterEntersFromBackup','CombatController.CheckEndCombat'
    )
    PresentationAndLifecycle=@(
        'CombatController.StartEnemyTurn','CombatController.CleanUp','CombatController.StartResultScreen'
        'ComboMeter.ActionFinished','AudioController.StartCombat','MonsterEncounter.get_CanForfeit'
        'Monster.MonsterEntersCombat','ProgressManager.EncounteredMonster','MonsterStartCombatSummary.SetMonster'
        'StartCombatMenu.Open','StartCombatMenu.SetupKeeperMonsters','StartCombatMenu.CloseBackupSelect'
        'StartCombatMenu.Update','StartCombatMenu.MonsterSelectionCancelled'
    )
}
$module=[Mono.Cecil.ModuleDefinition]::ReadModule("$root/Monster Sanctuary_Data/Managed/Assembly-CSharp.dll")
try {
    $observed=foreach ($type in $module.GetTypes()) {
        foreach ($method in $type.Methods) {
            if (!$method.HasBody -or $method.Body.Instructions.Operand.Name -cnotcontains 'get_IsKeeperBattle') { continue }
            $calls=@($method.Body.Instructions | Where-Object {
                $_.Operand -is [Mono.Cecil.MethodReference] -and
                $_.Operand.FullName -ceq 'System.Boolean MonsterEncounter::get_IsKeeperBattle()'
            })
            if (!$calls.Count) { continue }
            $name="$($type.FullName).$($method.Name)"
            $expected=switch ($name) {
                'CombatController.CheckEndCombat' { 2 }
                'StartCombatMenu.SetupKeeperMonsters' { 3 }
                default { 1 }
            }
            if ($calls.Count -ne $expected) { throw "Keeper branch count changed in $name" }
            $name
        }
    }
    $known=foreach ($area in $areas.Values) { $area }
    $diff=Compare-Object $known $observed -CaseSensitive
    if ($diff) { throw "Re-audit Keeper branch coverage: $($diff.InputObject -join ', ')" }
    $source=Get-Content "$root/src/MonsterSanctuaryMod/PracticeBattle.cs"
    $hooks=foreach ($line in $source) {
        if ($line -cmatch '^\s+Formula\(typeof\((\w+)\), "(\w+)"') { "$($Matches[1]).$($Matches[2])" }
    }
    if (Compare-Object $areas.Formulas $hooks -CaseSensitive) { throw 'Practice formula targets changed.' }
    "Keeper inventory: $($known.Count) callers, $($hooks.Count) formula hooks, $($areas.MissingRosterAndAI.Count) roster/AI differences."
} finally { $module.Dispose() }
