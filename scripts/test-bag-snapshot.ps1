$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$managed=Join-Path $root 'Monster Sanctuary_Data/Managed'
[void][Reflection.Assembly]::LoadFrom((Join-Path $managed 'UnityEngine.CoreModule.dll'))
$game=[Reflection.Assembly]::LoadFrom((Join-Path $managed 'Assembly-CSharp.dll'))
$gear=$game.GetType('Equipment',$true)
$entry=$game.GetType('InventoryItem',$true)
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $root 'src/MonsterSanctuaryMod/bin/Release/net472/MonsterSanctuaryMod.dll')))
$type=$assembly.GetType('MonsterSanctuaryMod.EquipmentBagSnapshot',$true)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
# Only use inert managed field values. No Unity constructors, callbacks or save access.
$list=[Collections.Generic.List`1].MakeGenericType($entry)
$weapons=[Activator]::CreateInstance($list)
$accessories=[Activator]::CreateInstance($list)
$ctor=$type.GetConstructors($flags) | Where-Object { $_.GetParameters().Length -eq 2 }
$removed=$type.GetMethod('Removed',$flags)
$added=$type.GetMethod('Added',$flags)
$restore=$type.GetMethod('Restore',$flags)
function New-Row([string]$kind) {
    $row=[Activator]::CreateInstance($entry)
    $row.Item=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($gear)
    $field=$gear.GetField('Type')
    $field.SetValue($row.Item,[Enum]::Parse($field.FieldType,$kind))
    $row.Quantity=1
    return $row
}
foreach ($kind in 'Weapon','Weapon','Weapon','Ring','Armor','Necklace') {
    $row=New-Row $kind
    if ($kind -eq 'Weapon') { $weapons.Add($row) } else { $accessories.Add($row) }
}
$rows=$weapons.ToArray()+$accessories.ToArray()
$originalItems=@($rows | ForEach-Object { $_.Item })
$snapshot=$ctor.Invoke(@($weapons,$accessories))
function Reset-Bags {
    $restore.Invoke($snapshot,$null)
    if ($weapons.Count -ne 3 -or $accessories.Count -ne 3) { throw 'Wrong bag lengths' }
    $after=$weapons.ToArray()+$accessories.ToArray()
    foreach ($i in 0..5) {
        if (![object]::ReferenceEquals($after[$i],$rows[$i]) -or
            ![object]::ReferenceEquals($after[$i].Item,$originalItems[$i]) -or
            $after[$i].Quantity -ne 1 -or $after[$i].Variation -ne 0) { throw "Restore failed at $i" }
    }
}
foreach ($i in 0..5) {
    foreach ($fieldName in 'Quantity','Variation') {
        $rows[$i].$fieldName = 2
        $bad=$ctor.Invoke(@($weapons,$accessories))
        if ($i -lt 3) { $weapons.RemoveAt($i) } else { $accessories.RemoveAt($i-3) }
        $single=[Array]::CreateInstance($gear,1)
        $single[0]=$originalItems[$i]
        if ($removed.Invoke($bad,(,$single))) { throw "Accepted malformed $fieldName on row $i" }
        Reset-Bags
    }
}
Write-Output 'Rejected 12 ambiguous single transfers across weapons and accessories.'
foreach ($mask in 1..63) {
    $donors=[Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($gear))
    foreach ($i in 0..5) {
        if (!($mask -band (1 -shl $i))) { continue }
        $donors.Add($rows[$i].Item)
        if ($removed.Invoke($snapshot,(,$donors))) { throw 'Incomplete removal accepted' }
        $rows[$i].Quantity=0
        if ($i -lt 3) { [void]$weapons.Remove($rows[$i]) } else { [void]$accessories.Remove($rows[$i]) }
    }
    if (!$removed.Invoke($snapshot,(,$donors))) { throw "Valid selection rejected: $mask" }
    Reset-Bags
}
foreach ($kind in 'Weapon','Ring') {
    foreach ($index in 0..3) {
        $row=New-Row $kind
        if ($kind -eq 'Weapon') { $weapons.Insert($index,$row) } else { $accessories.Insert($index,$row) }
        if (!$added.Invoke($snapshot,(,$row.Item))) { throw "Rejected $kind at $index" }
        $row.Quantity=2
        if ($added.Invoke($snapshot,(,$row.Item))) { throw 'Stacked withdrawal' }
        $row.Quantity=1
        $rows[1].Variation=1
        if ($added.Invoke($snapshot,(,$row.Item))) { throw 'Unrelated variation changed' }
        $rows[1].Variation=0
        $rows[3].Item=$rows[4].Item
        if ($added.Invoke($snapshot,(,$row.Item))) { throw 'Unrelated item changed' }
        Reset-Bags
    }
}
$donors.Clear()
$donors.Add($rows[0].Item)
$weapons.RemoveAt(0)
$accessories[0].Quantity=2
if ($removed.Invoke($snapshot,(,$donors))) { throw 'Quantity drift accepted' }
$accessories[0].Quantity=1
$weapons.Reverse()
if ($removed.Invoke($snapshot,(,$donors))) { throw 'Reordered bag accepted' }
$weapons.Reverse()
$weapons.RemoveAt(0)
$donors.Add($rows[0].Item)
if ($removed.Invoke($snapshot,(,$donors))) { throw 'Duplicate removal accepted' }
Reset-Bags
$ring=New-Row Ring
$weapons.Add($ring)
if ($added.Invoke($snapshot,(,$ring.Item))) { throw 'Wrong bag accepted' }
Reset-Bags
Write-Output 'Bag snapshot passed: 63 removal subsets, partial removals, 8 insertion positions, duplicate, order, quantity and bag checks.'
$addedAll=$type.GetMethod('AddedAll',$flags)
foreach ($mask in 0..63) {
    $donors.Clear()
    foreach ($i in 0..5) {
        if (!($mask -band (1 -shl $i))) { continue }
        $donors.Add($rows[$i].Item)
        if ($i -lt 3) { [void]$weapons.Remove($rows[$i]) } else { [void]$accessories.Remove($rows[$i]) }
    }
    if (!$removed.Invoke($snapshot,(,$donors))) { throw "Loadout removal rejected: $mask" }
    $intermediate=$ctor.Invoke(@($weapons,$accessories))
    $returned=[Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($gear))
    foreach ($i in 0..5) {
        if (!($mask -band (1 -shl $i))) { continue }
        $row=New-Row $(if ($i -lt 3) { 'Weapon' } else { 'Ring' })
        $returned.Add($row.Item)
        if ($addedAll.Invoke($intermediate,(,$returned))) { throw "Missing return accepted: $mask" }
        if ($i -lt 3) { $weapons.Insert(0,$row) } else { $accessories.Add($row) }
    }
    if (!$addedAll.Invoke($intermediate,(,$returned))) { throw "Mixed return rejected: $mask" }
    Reset-Bags
}
Write-Output 'Loadout checks passed: 64 bag exchanges including empty, partial return and rollback.'
$recordType=$assembly.GetType('MonsterSanctuaryMod.GearRecord',$true)
$ruleType=$assembly.GetType('MonsterSanctuaryMod.GearFilter+Rule',$true)
$filterList=[Activator]::CreateInstance([Collections.Generic.List`1].MakeGenericType($ruleType))
$records=[Array]::CreateInstance($recordType,12)
$results=$assembly.GetType('MonsterSanctuaryMod.GearStash',$true).GetMethod('Results',[Reflection.BindingFlags]'Static,NonPublic')
$idField=$recordType.GetField('Id',$flags)
$rank=$recordType.GetField('Rarity',$flags)
$level=$recordType.GetField('ItemLevel',$flags)
$stored=$recordType.GetField('Stashed',$flags)
foreach ($i in 0..11) {
    $item=[Activator]::CreateInstance($recordType,$true)
    $idField.SetValue($item,$i)
    $rank.SetValue($item,[Enum]::ToObject($rank.FieldType,[int]($i%3)))
    $level.SetValue($item,[int](10+$i%2))
    $stored.SetValue($item,($i -ne 11))
    $records[11-$i]=$item
}
function Check-Stash([string]$expected) {
    $view=$results.Invoke($null,@($records,$filterList))
    $ids=($view | ForEach-Object { $idField.GetValue($_) }) -join ','
    if ($ids -ne $expected) { throw "Stash result: $ids, expected $expected" }
}
Check-Stash '5,2,8,1,7,4,10,3,9,0,6'
$predicate=[Func`2].MakeGenericType($recordType,[bool])
$ruleCtor=$ruleType.GetConstructors($flags)[0]
foreach ($condition in @({param($r) $level.GetValue($r) -eq 11},{param($r) $idField.GetValue($r) -gt 3})) {
    $filterList.Add($ruleCtor.Invoke(@('test',($condition -as $predicate))))
}
Check-Stash '5,7,9'
$filterList.RemoveAt(0)
Check-Stash '5,8,7,4,10,9,6'
$filterList.Clear()
Check-Stash '5,2,8,1,7,4,10,3,9,0,6'
Write-Output 'Stash checks passed: combined filters, removal, reset, storage boundary and order.'
$buildType=$assembly.GetType('MonsterSanctuaryMod.GearLoadout',$true)
$staticFlags=[Reflection.BindingFlags]'Static,NonPublic'
$saved=$buildType.GetField('Saved',$staticFlags).GetValue($null)
$usage=$buildType.GetMethod('UsageCount',$staticFlags)
$reserved=$buildType.GetMethod('Reserved',$staticFlags)
$buildCtor=$buildType.GetConstructors($flags)[0]
$shared=$assembly.GetType('MonsterSanctuaryMod.GearRegistry',$true).GetField('FirstGeneratedId',$staticFlags).GetRawConstantValue()
$limit=$buildType.GetField('Limit',$staticFlags).GetRawConstantValue()
function Check-Usage([int]$id,[int]$expected) {
    if ($usage.Invoke($null,@($id)) -ne $expected -or
        $reserved.Invoke($null,@($id)) -ne ($expected -gt 0)) { throw "Loadout count disagrees for $id" }
}
Check-Usage $shared 0
foreach ($number in 1..$limit) {
    $ids=[int[]]@(0,0,0,0,0,0)
    $ids[$number % 6]=$shared
    $ids[($number+1) % 6]=$shared+$number
    $saved.Add($buildCtor.Invoke(@("Build $number",$ids)))
    Check-Usage $shared $number
    Check-Usage ($shared+$number) 1
    Check-Usage 0 0
}
while ($saved.Count) {
    $saved.RemoveAt($saved.Count-1)
    Check-Usage $shared $saved.Count
}
Write-Output "Smith references passed: all six slots, empty slots, shared items and 0-$limit builds."
$paymentType=$assembly.GetType('MonsterSanctuaryMod.SmithPayment',$true)
$reserve=$paymentType.GetMethod('Reserve',$flags)
$paid=$paymentType.GetMethod('Paid',$flags)
$refund=$paymentType.GetMethod('Restore',$flags)
foreach ($mask in 0..7) {
    $payment=[Activator]::CreateInstance($paymentType,$true)
    $rows[1].Quantity=4
    foreach ($i in 0,1,3) {
        $category=$weapons
        if ($i -eq 3) { $category=$accessories }
        if (!$reserve.Invoke($payment,@($category,$rows[$i].Item,1))) { throw 'Recipe rejected' }
    }
    if ($mask -band 1) { $weapons.RemoveAt(0) }
    if ($mask -band 2) { $rows[1].Quantity-- }
    if ($mask -band 4) { $accessories.RemoveAt(0) }
    if ($paid.Invoke($payment,$null) -ne ($mask -eq 7)) { throw "Partial recipe accepted: $mask" }
    $rows[4].Variation=1
    if ($paid.Invoke($payment,$null)) { throw 'Unrelated row mutation ignored' }
    $refund.Invoke($payment,$null)
    if ($weapons.Count -ne 3 -or $accessories.Count -ne 3 -or $rows[1].Quantity -ne 4 -or
        $rows[4].Variation -ne 0 -or $weapons[0] -ne $rows[0] -or $accessories[0] -ne $rows[3]) {
        throw "Recipe rollback failed: $mask"
    }
    Reset-Bags
}
Write-Output 'Smith payments passed: all eight partial/full recipes, stack changes and rollback.'
$choiceType=$assembly.GetType('MonsterSanctuaryMod.SmithChoice',$true)
$choice=[Activator]::CreateInstance($choiceType,$true)
$open=$choiceType.GetMethod('Open',$flags)
$accept=$choiceType.GetMethod('Accept',$flags)
$clear=$choiceType.GetMethod('Clear',$flags)
foreach ($depth in 1..12) {
    $tickets=@(foreach ($i in 1..$depth) { $open.Invoke($choice,$null) })
    for ($i=0; $i -lt $tickets.Count-1; $i++) {
        if ($accept.Invoke($choice,(,$tickets[$i]))) { throw 'Superseded smith choice accepted' }
    }
    if (!$accept.Invoke($choice,(,$tickets[-1]))) { throw 'Fresh smith choice rejected' }
    $child=$open.Invoke($choice,$null)
    if ($accept.Invoke($choice,(,$tickets[-1])) -or !$accept.Invoke($choice,(,$child)) -or
        $accept.Invoke($choice,(,$child))) { throw 'Repeated smith callback affected nested choice' }
    $abandoned=$open.Invoke($choice,$null)
    $clear.Invoke($choice,$null)
    if ($accept.Invoke($choice,(,$abandoned))) { throw 'Closed smith choice accepted' }
}
Write-Output 'Smith confirmations passed: superseded, nested, repeated and abandoned choices.'
