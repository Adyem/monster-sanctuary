# Independent expectations in party order. Duplicate species occupy separate seats.
@'
team,species,shift,metric,bonus
poison,Fungi,Dark,magic,ManaRegeneration:Health
poison,Fungi,Dark,attack,ManaRegeneration:Health
poison,Troll,Light,attack,Health:ManaRegeneration
charge,Targoat,Light,hp,Health:ShieldEffect
charge,Caraglow,Light,magic,CritChance:HealingEffect
charge,Brutus,Light,attack,CritChance:CritDamage
chill,Yowie,Dark,hp,Health:HealingEffect
chill,Frosty,Light,magic,Health:ShieldEffect
chill,Spectral Wolf,Dark,magic,CritChance:CritDamage
sorcery,Beetloid,Light,magic,Health:ShieldEffect
sorcery,Manticorb,Dark,magic,CritChance:CritDamage
sorcery,Manticorb,Dark,magic,CritChance:CritDamage
burn,Magmapillar,Light,magic,Health:ShieldEffect
burn,Skorch,Light,magic,CritChance:HealingEffect
burn,Polterofen,Dark,magic,CritChance:CritDamage
slime,Ice Blob,Dark,magic,Health:ShieldEffect
slime,Blob,Light,magic,Health:HealingEffect
slime,Lava Blob,Dark,magic,CritChance:CritDamage
reptile,Kame,Light,attack,Health:ShieldEffect
reptile,Vasuki,Dark,magic,Health:HealingEffect
reptile,Imori,Dark,attack,CritChance:CritDamage
aquatic,Ucan,Light,attack,Health:ShieldEffect
aquatic,Akhlut,Dark,attack,CritChance:CritDamage
aquatic,Vodinoy,Dark,attack,CritChance:CritDamage
goblin,Goblin Miner,Light,attack,Health:ShieldEffect
goblin,Goblin King,Light,attack,CritChance:CritDamage
goblin,Goblin Pilot,Dark,attack,CritChance:CritDamage
shock,Beetloid,Light,magic,Health:ShieldEffect
shock,Crackle Knight,Light,attack,CritChance:CritDamage
shock,Qilin,Dark,magic,CritChance:CritDamage
regen,Ninki,Light,magic,Health:HealingEffect
regen,Ninki Nanka,Dark,attack,CritChance:CritDamage
regen,Asura,Dark,attack,CritChance:CritDamage
critical,Thanatos,Light,magic,Health:HealingEffect
critical,Dracomer,Light,magic,Health:ShieldEffect
critical,Blade Widow,Dark,attack,CritChance:CritDamage
age,Rocky,Light,magic,Health:HealingEffect
age,Vertraag,Light,magic,Health:HealingEffect
age,Mega Rock,Dark,attack,Health:ManaRegeneration
blind,Aazerach,Dark,magic,Health:HealingEffect
blind,Sycophantom,Light,magic,Health:HealingEffect
blind,Sizzle Knight,Dark,magic,CritChance:CritDamage
dragon,Draconov,Light,attack,Health:ShieldEffect
dragon,Dracomer,Light,magic,Health:ShieldEffect
dragon,Dracogran,Dark,attack,CritChance:CritDamage
plaincrit,Thanatos,Light,magic,Health:HealingEffect
plaincrit,Dracomer,Light,magic,Health:ShieldEffect
plaincrit,Blade Widow,Normal,attack,CritChance:CritDamage
plainage,Rocky,Normal,magic,Health:HealingEffect
plainage,Vertraag,Normal,magic,Health:HealingEffect
plainage,Mega Rock,Normal,attack,Health:ManaRegeneration
'@ | ConvertFrom-Csv
