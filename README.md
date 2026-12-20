# Randomized Gear Mode for Monster Sanctuary

See the [expansion design](docs/randomized-gear-design.md) for planned features and balance tests.

This repository contains a BepInEx plugin that adds an opt-in, loot-driven
game mode to Monster Sanctuary. It is designed as an MMO-style equipment
progression layer: ordinary weapons and accessories are replaced by generated
items with an item level, rarity, random modifiers, and possible Legendary
power.

The repository is rooted in a local Steam installation. Game files, BepInEx,
managed references, logs, generated save data, and compiled DLLs are ignored
by Git.

## Installing the player ZIP

Tested locally with the Windows 64-bit Steam Mono game and BepInEx
5.4.23.5. The game and loader are not bundled. You don't need a compiler.

1. Close the game. If upgrading, first export your randomized saves and
   keep copies outside the game folder. Don't downgrade a save with newer gear.
2. With BepInEx already installed, extract the ZIP to a temporary folder.
   Copy only `BepInEx/plugins/MonsterSanctuaryMod.dll` into the game's
   `BepInEx/plugins` folder. Replace the old DLL; don't keep two copies.
3. Launch normally. Look for Randomized Gear on the new-game options
   screen and a successful plugin startup in `BepInEx/LogOutput.log`.
4. The optional transfer script expects to live in the game's `scripts`
   folder. Copy it there only if you want to use offline transfers.

To uninstall, close the game and move the plugin DLL outside the plugins
folder. Keep the gear files and exports. **Don't load or save randomized
slots without the plugin.** Reinstall a compatible version to resume them.

## Starting the mode

Install the plugin, then open Monster Sanctuary's new-game mode
selection screen. `Randomized Gear` has its own labeled row and On/Off button;
it does not reuse or cover the `Relics of Chaos` control. The plugin changes
gameplay only when Randomized Gear was selected for the new save or New Game
Plus run.

The mode label, description and purchase receipts follow the game's
language (English, French, Spanish, German, Italian, Portuguese, Russian,
Chinese or Japanese). Tooltip rarities, all 25 modifier labels, roll quality
and comparison stats also use these languages. Item level is abbreviated
as `iLvl` in every language. Blacksmith actions, forge balances, costs and
the Legendary Upgrade Token follow the same language selection. Inventory
actions, sorting, filters, comparisons and guide navigation also follow it.
Set names and bonuses, wearer progress, swap previews, guide counts and
power sources use the selected language. Region names use the game's
translations where available. All 61 legendary powers have localized names
and effects in the guide, forge and item tooltips. Some Relic Echo
descriptions still use English.

The mode marker is written into the game save. Generated item definitions are
stored separately under:

```text
BepInEx/config/RandomizedGearMode/slot-<number>.gear
```

Copying or deleting a save through the game also copies or removes its gear
registry. Slot numbers in the registry start at zero. Back up `Savegame6.dat`
with `slot-5.gear`, for example. Keep matching pairs together. Steam Cloud
may restore only the game file.

Starting with 0.7.1, a randomized story save records a fingerprint of its gear
data. If the current file doesn't match, the loader checks `.gear.bak`,
`.gear.bak2` and `.gear.bak3` for an exact match. Identical writes don't rotate
the backups. Recovery reads the matching version without overwriting the
primary file. The next normal save writes the current gear. If no version
matches, restore a matching pair from your own backup. Older saves have no
fingerprint and require the primary gear file until saved with this version.

When starting New Game Plus with Randomized Gear switched off, generated
equipment reverts to its original base item and upgrade tokens are omitted.

## Optional postgame scaling

After the plugin's first launch, close the game and set
`ScalePostgameEncounters = true` in the `[Gameplay]` section of
`BepInEx/config/com.adyem.monstersanctuary.randomizedgear.cfg`. This is off
by default. It affects Randomized Gear story saves only after the current
playthrough has completed the final tower event. Unlocking New Game Plus
on a different slot does not qualify.

Ordinary variable-level wild encounters that allow retreat scale up to the
highest **active** monster's level, capped at 42. A stronger encounter is
never lowered. The game assigns enemy skills using that level. Equipment
rewards follow the enemies that spawned, not a level gained during combat.
The map level itself is unchanged, so chests keep their original area level.
Fixed encounters, Champions, guaranteed egg fights, Keeper duels and Arena
runs keep their own rules. To switch back, turn the setting off and restart.

## Optional empowered Champion rematches

Set `ChampionRematchTier` in the same `[Gameplay]` section and restart.
This setting is independent of wild scaling. It applies to the enemy team
in Champion Challenge rematches after the final Tower event on a Randomized
Gear story save. First encounters, your monsters and the Arena are unaffected.

| Tier | Enemy Attack and Magic | Enemy Defense | Five-star Legendary chance | Bonus item rolls |
|---|---:|---:|---:|---:|
| 0 (default) | unchanged | unchanged | 25% | 85–115% |
| 1 | +5% | +10% | 35% | 90–115% |
| 2 | +10% | +20% | 45% | 95–115% |
| 3 | +15% | +30% | 55% | 100–115% |

After the three powers, the Champion guide shows the active rematch tier. The
minimum applies to variable modifiers on the single bonus item at any
star rating. The tier doesn't change regular rewards, later rerolls,
six-star guarantees, or the level cap.

**Champion Pressure (0.32.0)** is an extra challenge, off by default.
Set `ChampionPressure = true` under `[Gameplay]` and restart. In empowered
rematches, each enemy without a debuff gains +8% hit damage against your
team at tier 2 or +12% at tier 3. Debuff the attacker to suppress the bonus.
If it cleanses its last debuff, the bonus returns immediately. The rule
doesn't boost damage-over-time ticks or change rewards. The rematch guide
shows the active bonus. Tiers 0 and 1 ignore this option.

**Target a Champion power.** With an empowered tier active, open the
Champion section of the Gear guide and select a percentage row for the
power you want. It lists unlocked rematches that favor that power. If the
bonus item is Legendary, its favored power has a 60%, 70% or 80% chance at
tiers 1, 2 or 3. The other two powers split the remainder evenly. For example,
a five-star tier 2 win has a 45% chance of Legendary gear, so the chance of
the favored power is 45% × 70% = 31.5%. A six-star win guarantees the
Legendary item, not the specific power. The selection in the rematch menu
determines the focus, not the order of enemies on the battlefield.

## Optional seeded runs

After the plugin's first launch, close the game. In
`BepInEx/config/com.adyem.monstersanctuary.randomizedgear.cfg`, set
`LootSeed` under `[Gameplay]` to a number from 1 to 2147483647, for example
`LootSeed = 89423`. Start a fresh game with Randomized Gear enabled.
Check the Gear guide title for the saved seed. Set the option back to
`0` for normal random rolls in future games.

The setting is separate from the game's Randomizer seed. It cannot change
an existing run. New Game Plus that carries randomized equipment also
carries its loot sequence. Version 0.35.0 writes `RGM11` gear files for
both seeded and unseeded runs. It adds hunting progress, the restock counter
and fixed family traits while preserving collection history and
sold offers from `RGM9` onward. Existing `RGM8`
listings start available because previous purchases weren't tracked. Older saves upgrade
on their next save. Back up the story save and matching gear file together
before upgrading; older plugins cannot read the new format.

To reproduce gear, use the same game and mod versions, modes, regions,
source items, levels and order of actions. Vendor restocks are independent
of ordinary drops. Crafting, bonus prizes and token rolls each advance
separately. Rerolling a weapon won't change your next chest roll. Reloading
a matching save continues each sequence from that checkpoint. The seed
doesn't determine which enemies appear or whether the base game drops gear.

Story saves omit sold or dismantled gear once neither a bag, a monster nor
a saved team references it. A team can still request a sold weapon without
giving you another copy. Cleanup skips uncertain saves, including pending
inventory grants. Older backups retain their own item records.

## In-game backup and gear recovery

Select a Randomized Gear save and open **Manage Savegame → Export gear save**.
The game copies the selected story and its matching gear into a new folder
under `BepInEx/config/RandomizedGearMode/Exports`. Keep that folder intact.
The name includes the slot, UTC time and a fingerprint prefix. This is a
local copy, not a Steam Cloud backup. Exports survive slot deletion.

If the primary gear file and rotating backups fail to match, loading checks
local exports for the exact gear fingerprint, even after a slot copy. This
doesn't replace your story or write to the slot. To restore a lost story,
use the offline import below with the exported folder and an empty slot.
Older saves without fingerprints require a successful load and save before
in-game export. Only import backups you trust.

## Offline save transfer

Close the game and use PowerShell in this directory. Use the **one-based**
save number (slot 6 means `Savegame6.dat` and `slot-5.gear`). For example:

```powershell
.\scripts\gear-save.ps1 -Action Verify -Slot 6
.\scripts\gear-save.ps1 -Action Export -Slot 6 -Bundle "$HOME\GearBackup"
.\scripts\gear-save.ps1 -Action Import -Slot 7 -Bundle "$HOME\GearBackup"
```

Export creates a new folder containing the story, matching gear and checksums.
Copy the whole folder to transfer it. Import only your own trusted backups.
Checksums detect unexpected changes, not who created the files. Import requires
an empty slot including its backups. Verify checks the marker and gear fingerprint,
not whether the game can complete a load. Use `-SaveDirectory` to specify the
account directory if multiple accounts exist. For pre-0.7.1 saves without a
fingerprint, use `-AllowLegacy` only if you know the primary gear file belongs
to that save. No automatic backup selection is possible for legacy saves.

**Recover an earlier autosave.** Verify and Export default to the primary
story. Use `-StorySource Backup` for `Backup\Savegame6.dat` or
`-StorySource PreviousBackup` for its older `.bak` copy. These choices
require a fingerprint even with `-AllowLegacy`. Neither changes the original.
For example, to recover the older backup into an empty slot 7:

```powershell
.\scripts\gear-save.ps1 -Action Verify -Slot 6 -StorySource PreviousBackup
.\scripts\gear-save.ps1 -Action Export -Slot 6 -StorySource PreviousBackup -Bundle "$HOME\GearRecovery"
.\scripts\gear-save.ps1 -Action Import -Slot 7 -Bundle "$HOME\GearRecovery"
```

Verify and Export check the slot's gear file, then its three rotations,
then in-game exports under `RandomizedGearMode\Exports`. A copy from
another slot works only if the full gear fingerprint matches. Import uses
only the supplied bundle and never fills in missing data from local saves.

Run `.\scripts\test-gear-save.ps1` for a disposable transfer and rejection test.

## Managing gear

Generated names contain only the base item name. Colour indicates rarity;
the tooltip shows the rarity, item level, protection markers and stats.
Legendary powers include the name and effect below the stats. At the smith,
look in the recipe panel. For equipped items, the Gear guide also shows
the effect under **Equipped gear**. Use **Inspect effects** in Inventory
for set thresholds, Legendary powers and Relic Echo details.
Select generated equipment in the regular Inventory menu to inspect its rolls,
mark it as a favourite (`*`), or lock it against sale (`[L]`). A favourite
alone does not prevent selling. Locks allow equipping and blacksmith changes.
Both marks belong to the individual item and persist across saves.

To star new loot automatically, open Weapons or Accessories in Inventory,
then choose **Sort gear → Auto favourites**. Toggle the first row to `[X]`,
choose the minimum rarity, item level and roll quality, and select any
modifiers you want. A star beside a modifier means it is selected. Use
**Next page** to cycle pages, **Back** to return with your edits,
or **Clear modifiers** to clear the stat selection. Under **Equipment sets**,
toggle one or more sets to require a matching piece. No selection allows
all gear, including items without a set. **Cancel** anywhere
discards the whole draft. **Apply to all saves** updates the rule immediately
for future randomized gear, without changing your current inventory.

Alternatively, edit the `[Loot]` section of
`BepInEx/config/com.adyem.monstersanctuary.randomizedgear.cfg` between sessions.
The feature is off by default. For example:

```ini
[Loot]
AutoFavourite = true
MinimumRarity = Rare
MinimumItemLevel = 20
AnyModifier = Health, CritChance
AnySet = Dawnkeeper, FrozenGuardian
MinimumRollPercent = 110
```

This stars Rare or better Dawnkeeper or Frozen Guardian pieces from level 20 with either Health or CritChance
rolled at 110% or higher. A strong unrelated stat won't count. Leave AnyModifier
blank for any stat; the config lists accepted names. Use 0 to ignore quality
or to match fixed DamageReduction. These settings apply across randomized
saves to new drops and purchases, never previews, existing gear or rerolls.
Unstarring is permanent until you mark the item again. Stars protect against
salvage and extraction, not sale. The filter never discards items.

Choose **Pin for comparison**, then select a second weapon or a second
accessory and choose **Compare with pinned**. Each row reads from pinned to
selected. Hybrid weapons show both attack values. The comparison describes
item modifiers, not final monster stats after skills or buffs.

Use the normal sort button in Inventory or Equipment to put rarity, item
level, favourites or locked items first. **Highest roll first** compares
the best variable modifier on each item, ignoring fixed Damage Reduction.
Ties keep their previous order. **Standard sorting** opens the
game's original choices. In Inventory, **Filter gear** narrows the visible
items by modifier, rarity, equipment set or Legendary power. Choose **Item name**
for an alphabetical picker with counts. It groups different rolls of the
same name. When narrowing, the counts reflect only the current results.
**More filters**
offers minimum rarity, minimum item level, favourites, locks, roll quality and, in Relics
of Chaos, individual Echoes. Thresholds come from the gear in your bag.

Choosing a new filter replaces your selection. To combine several, choose
**Narrow results** after applying the first one. For example, select Rare+
and then narrow to gear with Health. **More filters → Remove filter** drops
one condition; **Show all** clears the current tab. Weapons and accessories
have separate filters. Closing Inventory clears both but keeps the shopping
pin. Filters never sell, dismantle or discard anything.

For a specific high roll, choose **More filters → roll %**, select the
modifier, then pick a minimum quality (95%, 100%, 105%, 110% or 115%).
For example, Mana at 115% doesn't qualify an item for Health at 110%.
Damage Reduction is fixed, so it only appears in the regular modifier filter.
Select an affordable offer of the same type to choose **Buy** or **Compare
with pinned**. Comparing costs nothing and returns you to the merchant list.
To compare a shop offer with gear you're wearing, open **Gear guide →
Equipped gear**, select the monster and item, then **Pin for comparison**.
You can inspect its rolls or compare it with a pin here too. Pinning never
unequips the item. The pin follows the item between your bag and monsters
(including reserve and farm). Unpin in either menu to restore direct
checkout. Selling, dismantling or reloading clears the pin.

With a matching pin, **Interact** on a shop offer lets you choose between
roll details and comparison, even if you can't afford the item. When the pin
is equipped, the first comparison page checks the current wearer and shows
set bonuses lost or gained by replacing that exact slot. An incompatible
offer is flagged instead. You can still buy it for a different monster.

Open **Inventory → Weapons or Accessories → Sort → Gear guide** to browse
all powers, regional sets and the gear your monsters are wearing. If Relics
of Chaos is enabled, the guide also lists eligible Relic Echoes and their
restrictions. Select an entry for details and confirm to return to its page.

**Shop odds** lists the crafting tier, restock probability and gold price
multiplier at your current party level. Locked rows show where to unlock them.
These odds include the current story cap and exclude guaranteed prize rolls.
Browsing does not advance the loot seed. The odds describe new rolls;
buying an existing offer always gives you the gear shown in its tooltip.

The guide doubles as a collection journal for this save. Section totals
count distinct powers, regional sets and Echoes discovered so far. The
equipped section still shows current equipment. On each page:

- `*` means you have it on gear or stored in the forge.
- `+` means you found it earlier but no longer have it.
- No marker means you haven't collected it yet. Browsing a shop doesn't count.

Selling, dismantling or replacing an effect preserves the discovery.
Older saves start with what is still in the bags, on monsters or stored in
the forge. Previously discarded gear can't be reconstructed. The quantities
in the details always reflect current holdings, regardless of inventory filters.
Set ownership counts distinct items, while **Best equipped** counts the most
pieces worn by any one monster. After the four regional entries, **Equipment
sets** lists each monster's sets, highest piece counts first. Select a row to
see active bonuses and what one more piece would unlock. Two different sets
on the same monster have separate rows. **Equipped gear** shows each wearer's name,
item level, set progress and any Legendary power or Echo.

Generated item labels use green for Magic, blue for Rare, purple for Epic
and orange for Legendary. Common items retain the normal text color.
Comparisons mark gains in green (+) and losses in red (−).

When loading a saved team, the game tries exact equipment first. If a
randomized item is missing or its wearer no longer qualifies for it, the
team can use an unequipped spare from the bag. The replacement
must pass the monster's equip restrictions and match the weapon profile
(or be hybrid), or share an accessory modifier, Legendary power or active
Relic Echo. Among compatible spares, matching the original set improves
the score. An active Echo match carries the same weight as a Legendary
power match. The search excludes locked items, favourites and items requested by other team
members. Check the resulting loadout: the game saves the team after loading.

## Blacksmith forge

Select generated gear at the blacksmith and choose **Forge / salvage**.
Raising rarity, rerolling everything and replacing one modifier each show
the price before spending anything. The initial selection is Cancel. If
the item's rank, reroll count, roll strengths or quoted price change while
the prompt is open, reopen the item to review it again.
The heading shows the materials available in this save. Every destructive
choice shows a preview and defaults to Cancel. A sale lock still allows
upgrading the item, but blocks salvage and extraction.

| Salvaged gear | Equipment scrap | Extra material |
|---|---:|---|
| Common | 1 | |
| Magic | 2 | |
| Rare | 4 | |
| Epic | 8 | 1 Arcane Essence |
| Legendary | 15 | 1 Legendary Essence |

Bulk salvage works across **both** weapon and accessory bags, regardless of
inventory filters. Pick the highest rarity to include, up to Rare. It skips
equipped items, favourites, locked gear and anything used by a saved team.
The same protections apply to individual salvage and extraction.
If a quoted piece changes before you confirm, reopen the blacksmith menu
for a fresh quote. The forge skips ambiguous duplicate inventory entries
and checks that the full batch payout fits before removing any gear.

**Quick salvage after battle (0.31.0)** — set `BattleSalvage = true` under
`[Gameplay]` in the plugin config and restart. It is off by default. After
the normal battle reward popup, choose **Keep all** or inspect one eligible
Common, Magic or Rare drop from that fight. Review its modifiers, set and
scrap value. Select the set name to see all three bonus tiers; returning
leaves Cancel selected. Only the explicit destroy option spends gear.
Cancel a quote to inspect another drop, or back out of the list to keep
everything. Epic and Legendary
items still require the blacksmith.
If there are no eligible drops, combat continues without an extra prompt.

- **Attune set** appears on the main blacksmith menu for Legendary equipment.
  After reaching the Abandoned Tower, choose a different set already found
  in this save. You can also add a set to a Legendary item that has none.
  It costs 30 scrap, 2 Arcane Essence and 1 Legendary Essence. The confirmation
  shows the new set bonuses and marks any immediate gain or loss for the
  wearer. Your rolls, item level, legendary power and Echo stay the same.
  Changing the set again costs the full price.
- **Choose a modifier** lets you select a slot and preview its replacement
  before paying. Weapon attack profiles can only switch to another profile.
  Accessories cannot gain attack profiles, and no item can repeat a modifier.
  The new roll starts at 100% strength; all other rolls and powers stay intact.
  This counts as a reroll without advancing the random seed. From Common to
  Legendary, the price is 4/6/8/10/12 scrap. Epic also requires one Arcane
  Essence, and Legendary requires one Legendary Essence.
- **Upgrade previews:** Temper shows the chosen modifier before and after;
  Empower lists every modifier. These are item values, before wearer bonuses.
  Equal numbers mean the displayed value stays the same, even if the roll
  improved. Preview rows are read-only. Cancel is selected initially.
  If you lack materials you can still see the projected stats and cost.
- **Temper** adds five percentage points to one roll, capped at 115%.
  The cost is 2/3/4/5/6 scrap from Common through Legendary, plus one Arcane
  Essence if the current roll is at least 110%. Fixed Damage Reduction is excluded.
- **Empower** raises item level by up to five, stopping at party level or 42.
  Each gained level costs 1/2/3/4/5 scrap from Common through Legendary.
  Rarity, roll strengths and powers stay intact.
- **Extract** destroys a Legendary and stores one copy of its triggered power
  instead of awarding salvage materials. Relic Echoes cannot be extracted.
- **Imprint** spends one stored power, 10 scrap and one Legendary Essence to
  replace another Legendary's power. The old power is lost. The recipient
  keeps its modifiers, item level and any Relic Echo.

## Implemented rules

- Ordinary equipment acquired from combat, chests, reward items, scripts, or
  shops is replaced with generated equipment. Relics are preserved for
  compatibility with Relics of Chaos.
- Unequipping, swapping gear and switching or optimizing saved teams return
  owned equipment to inventory without generating a new item.
- Normal wild victories have a 10% chance of one extra piece of gear.
  The roll is separate from native rewards, crafting and shop stock. One
  species is chosen uniformly among distinct opponents. For Catzerker
  (Katana/Claws, critical chance), Frosty (Staff/Bracelet, shielding) or
  Rocky (Helmet/Vital Ring, physical defense), 3 in 4 selections use
  available preferred bases. Other rolls use the unrestricted equipment
  pool. The preferred modifier gets extra weight but must be legal for
  the slot. The usual regional set weights apply.
  Check their last unlocked lore page for hunting hints. The Rare+ figure
  is conditional on receiving gear at the displayed example level. Actual
  drops use the encounter level and respect the current story gate.
- Newly rolled gear has a fixed family trait in addition to its random
  modifiers. A Staff adds mana regeneration, for example. It scales with
  item level and survives rerolls. It uses 10% of a standard roll, paid
  for by reducing the first scalable random stat by 10%. Fixed damage
  reduction never changes. A matching random stat stacks with the trait.
  Old gear and previously rolled offers keep their original stats.
  Comparing against worn gear shows the change in the wearer's physical
  and magical reduction from typed defense, before other mitigation limits.
  Rows marked `~` estimate the wearer's Health, Mana, Attack and Magic.
  They use the actual slot, passive equipment multipliers and relevant
  set thresholds. Conditional combat effects and skill conversions can
  change the final totals. Unmarked item values compare the pieces directly.
- Inspect merchant gear before paying to see its level, rarity and modifiers.
  Highlight gear and press **Interact** to see individual roll quality, set
  bonuses, Legendary powers and Relic Echo restrictions, even if you lack
  gold or coupons. On long items, confirm page 1 to read effects on page 2.
  A `*` before the price means the offer matches your auto-favourite rule.
  **Inspect rolls** shows the same star beside **Auto favourites**. The
  item is marked only when purchased; browsing doesn't change the offer.
  Dismiss the details to return to the same offer. Confirm
  remains the purchase action.
  Each merchant keeps its offers across visits and save/load. When any active
  or reserve monster gains a level, all merchants refresh. New offers use
  the highest roster level and the campaign rarity cap. Each randomized
  equipment offer can be purchased once, for gold or coupons. Buying removes
  the row until the next refresh, even if you sell the item or reload.
  Once the highest roster level reaches the game cap, ten victories also
  refresh all merchants. The shop shows progress. Level gains reset it.
  Losses, retreats, online battles and Infinity Arena waves don't count.
  Other merchants keep their own stock. Non-gear items and native relics
  retain their original limits. The footer shows the mapped Interact button
  when available and indicates when you can compare with pinned gear.
  Switching between controller and keyboard updates the hint on the
  highlighted offer without moving the selection or changing its price.
  The Common base price is the higher of the original price and the item-level
  minimum (190 gold at level 1, 2,490 at level 42). Magic costs 1.25x,
  Rare 1.7x, Epic 2.4x and Legendary 4x that amount, rounded up to 10 gold.
  When a listing first appears, the merchant rolls its stats and adjusts
  the rarity price by up to 5% either way, in whole gold. For example, a
  250 gold base gives a Rare price of 430 before variation, or 409–451 gold.
  The displayed unit price stays fixed until restock, even after reloading.
  Highlight a gold offer to see the rarity price, adjustment and final cost
  in its tooltip (for example, `430 - 12 = 418 G`). An unchanged price
  appears as just the total. Coupon offers skip this gold calculation.
  Coupon gear adds one coupon per tier above Common. If stock refreshes
  or the roll, currency or amount changes during checkout, confirmation
  closes without payment. Select the current offer to buy it. Resale uses the
  game's normal payout. Each sale quote is valid once for that merchant
  and that exact piece. If the gear or price changes, reopen the quote.
- Combat equipment uses the encounter or enemy level. Chests and scripted
  world rewards use the current map encounter level when available, with the
  party level as a fallback.
  Item levels are clamped to 1-42.
- Common items have one modifier. Magic has two, Rare has three, Epic has
  four, and Legendary has five plus one power.
- Utility modifiers include Physical Defense, Magical Defense, flat and
  percentage Maximum Health, Critical Damage, Critical Chance, Mana, Mana
  Regeneration, Damage Reduction, Dodge Chance, Buff Effect, Healing Effect and Shield Effect.
- In 0.11.0, five additional modifiers can roll on either slot type. At
  standard roll quality, Maximum Mana scales from 3% to 8% (half in the
  secondary weapon slot). Healing Received and Shield Received each scale
  from 4% to 10% and improve incoming effects, not the wearer's output.
  Debuff Resistance scales from 2.5% to 7% and reduces chance-based debuffs
  multiplicatively: two 7% rolls turn a 50% chance into about 43.25%.
  Crit Resistance subtracts 1 to 3.5 percentage points from incoming crit
  chance per item. These stats do not remove existing debuffs or weaken
  critical hits that already landed.
- Attack, Magic, hybrid offense, Lifesteal, First Hit Damage, Non-Critical
  Damage and Poison/Burn/Congeal Damage are weapon-only modifiers.
- Every weapon has exactly one offensive profile: Attack, Magic, or hybrid.
  Hybrid weapons receive both Attack and Magic at 70% of the corresponding
  single-stat magnitude, making them flexible but individually weaker in each
  damage type. Increasing rarity never adds a second offensive profile.
- Some equipment families favour particular stats. Each preferred modifier
  has three times the weight of an ordinary eligible modifier. A Staff
  favours Magic and Mana Regen, a Bow favours Attack and both crit stats,
  and a Vital Ring favours flat and percentage health. The same preferences
  apply to new drops, rarity upgrades and rerolls. They do not change
  existing rolls or increase the number of modifiers.
- Physical and Magical Defense are separate mode-specific ratings. They
  reduce only the matching incoming damage type and are capped so they remain
  complementary to the base game's Defense stat.
- Each Damage Reduction modifier is exactly 5% at every item level and roll
  quality. While the mode is active, the combined reduction from Defense,
  percentage reduction, defensive buffs, and the mode's typed defenses is
  limited to 50% for player monsters. This cap does not turn shields into
  damage reduction; shields remain a separate resource.
- The blacksmith handles rarity and item level separately. Each rarity increase
  retains every existing modifier and roll, then adds one new utility
  modifier. The result shows the new roll and item level. A Legendary
  upgrade also explains its power and any Relic Echo it gained, including
  drawbacks and wearer restrictions. The same details are available later
  under **Equipped gear** in the guide.
  Only Empower raises item level.
- **Protect & reroll** appears on Magic and better gear. Select a modifier
  to toggle its temporary [L] mark. Keep at least one slot open, then
  select the reroll price. Confirm to keep marked modifiers at their exact
  strengths and replace every unmarked modifier with a different one.
  The material recipe is the same as a normal reroll. Each protected slot
  adds one normal reroll fee in gold (two protected slots cost 3× total).
  Marks expire after this craft or cancellation and do not affect sale locks.
- The blacksmith can reroll all modifiers and roll strengths for crafting
  materials plus a modest gold fee. Rerolling preserves item level, rarity,
  and any Legendary power. Weapons always receive a valid offensive profile
  after a reroll; accessories still exclude Attack and Magic.
- Choose **Inspect / replace one modifier** at the blacksmith for a free
  breakdown of each stat. A 100% roll is the baseline at that item level.
  Most rolls range from 85% to 115%, while Damage Reduction is fixed at 5%.
  Select one stat to see the price. The confirmation defaults to Cancel.
  Replacing it costs the same materials as a full reroll and twice the gold.
  You get a different eligible stat with a fresh roll. Other rolls, Legendary
  powers and Relic Echoes stay intact. Replacing a weapon's attack profile
  switches it to one of the other two profiles.
- Upgrades use the **destination rarity's** crafting tier. Rerolls and
  single-stat replacements use the **current rarity's** tier. Item level
  never substitutes a lower tier, even on a level 1 item. The precise material is
  varied using the source equipment, rarity, item level, reroll count, and
  operation, so different base items do not all have identical recipes.
- Raising Epic gear to Legendary also consumes one `Legendary Upgrade Token`.
  This encounter reward reuses the appearance and icon of a monster Level
  Badge but cannot be consumed as one. Tokens start dropping after reaching
  the Abandoned Tower. Their base drop chance rises from 0.5% near
  level 1 to 6% at level 42, with a 2.5 percentage-point champion bonus and a
  10% hard cap.
- Randomized saves block the Online Arena NPC, public matchmaking, private
  hosting and joining, and online battle startup, including during load.
  Generated item IDs are local to the save. Offline Keeper duels and the
  Infinity Arena remain available. Ordinary saves keep the game's PvP rules.
- Loading a randomized save leaves ordinary gear alone by default. To convert
  existing inventory and equipped gear, back up the save and its gear file,
  then enable `Gameplay.MigrateExistingEquipmentOnLoad` before loading.
  Existing Relics are excluded.

## Relics of Chaos compatibility

When both game modes are enabled, each generated Legendary item also receives
one `Relic Echo` selected from a Relics of Chaos item in the same equipment
category. Weapons use weapon donors and accessories use accessory donors.
Randomized Gear and Relics of Chaos remain independent save settings.

First-hit damage, non-critical damage and lifesteal from an Echo apply once
per eligible hit. A matching rolled modifier still works separately.
Toxic Pot and Slimy Ball each boost enemy debuffs once per team, including
copies of the original relic. Wearing both different effects gives a 38%
increase (1.20 × 1.15). Extra copies still provide their other stats.
Ancient Clock's bonus to allied Age stacks also applies once per team.

Worn gear draws from the same Echo pool as gear in your bag. If the new
Echo makes an item incompatible with its wearer, the item returns to your
bag with the Echo, modifiers and protection flags intact.
For restricted Echoes, **Can equip** lists up to three eligible monsters
from your active team and reserves, followed by the number of additional
matches. Check the smith result, **Inspect effects** in your bag, or use
**Interact** on a shop listing. This checks wearer restrictions, not free
slots. Farm monsters aren't included.

The installed build provides 34 effect-bearing donors used by this system: 9
weapons and 25 accessories. Relics whose identity consists only of flat stats
are not donors. A Relic Echo inherits the donor's special percentage fields,
drawbacks, runtime equipment callbacks, and equip restrictions. Examples
include extra attack hits, start-of-turn buffs or shields, elemental damage
and debuff procs, improved debuffs, additional buff stacks, lifesteal, and
type-limited effects.

Flat relic Attack, Magic, Defense, Health, Mana, critical, and regeneration
stats are not copied. The generated item's normal modifier budget remains in
control, so an accessory cannot gain Attack or Magic through a Relic Echo.
Restrictions such as `MonsterTypeRestriction`, `OnlyFamiliars`, and
`OnlyUnshifted` are retained so an effect intended for Dragons, Constructs,
Nature monsters, Spectral Familiars, or unshifted monsters keeps that identity.
The selected donor is shown in the Legendary item's tooltip and remains fixed
when modifiers are rerolled.

## Rarity progression

| Colour | Quality | Crafting tier | Available from |
|---|---|---|---|
| White | Common | 1 | Start |
| Green | Magic | 2 | Start |
| Blue | Rare | 3 | Ancient Woods or Sun Palace |
| Purple | Epic | 4 | Underworld |
| Orange | Legendary | 5 | Abandoned Tower |

Exploring Horizon Beach, Magma Chamber or Mystical Workshop also unlocks
Rare. The game checks the current area and explored rooms on this save;
returning to the Stronghold keeps those unlocks. Old items keep their rolls.
The cap applies to new loot, shop purchases, conversions, Champion and
Arena prizes, and smith upgrades. A roll above the cap awards the highest
unlocked quality instead. Stockpiling materials cannot bypass an area gate.

The base probabilities before applying that cap interpolate with item level:

| Rarity | Item level 1 | Item level 42 |
| --- | ---: | ---: |
| Legendary | 0.1% | 2% |
| Epic | 0.9% | 10% |
| Rare | 5% | 25% |
| Magic | 24% | 38% |
| Common | 70% | 25% |

There are 55 standard Legendary powers and six exclusive prize powers.
Each distinct power counts once per monster,
even if more than one equipped item carries it.

Four powers check the **wearer's** monster types. Matching either type
replaces the 8% bonus with 18%. Matching both still gives 18%. Changelings
qualify for each, and other monsters can use the base bonus. This does
not override any restrictions on a Relic Echo. Back up your save pair
before upgrading: older versions cannot read the four new power IDs.

| Power | Effect and limit |
| --- | --- |
| Barrier Bloom | Once per target per action, the first heal tick grants 25% of its base amount as shield, before shield modifiers |
| Purifying Touch | The first heal on each target per action removes a debuff |
| Rallying Light | The first heal on each target per action grants a random buff |
| Cleansing Ward | The first shield on each target per action removes a debuff |
| Empowering Ward | The first shield on each target per action grants a random buff |
| Spellbreaker | The first damaging hit on each target per action removes a buff |
| Inspiring Aegis | Receiving a buff grants shield equal to 8% of maximum health |
| Hexing Edge | The first damaging hit on each target per action applies a random debuff |
| Vampiric Pulse | The first damaging hit on each target per action heals for 10% of actual damage |
| Critical Momentum | The first critical damage or healing result per action grants a random buff |
| Mana Battery | The first completed action each turn restores 8% maximum mana |
| Mending Ward | The first shield on each target per action heals for 15% of its value |
| Arcane Shelter | The first heal on each target per action restores 5% maximum mana |
| Retaliatory Ward | The first hit taken from an action grants shield equal to 25% of that hit |
| Last Bastion | Once per combat, reaching 30% health or less grants 20% maximum-health shield |
| Phoenix Oath | Once per combat, fatal damage is survived with 10% health |
| Opening Gambit | Enter combat with two random buffs |
| Executioner | +20% hit damage against targets with 30% health or less |
| Siege Breaker | +15% hit damage against shielded targets |
| Arcane Overflow | +12% hit damage while the wearer has at least 75% mana |
| Blood Pact | +22% hit damage while the wearer has 40% health or less |
| Glass Cannon | Deal 16% more hit damage but take 10% more from hits |
| Iron Focus | +10% hit damage while the wearer has a shield |
| Deadeye | +12% damage on critical hits |
| Steady Hand | +10% damage on non-critical hits |
| Wildfire | +18% Fire hit damage |
| Winter's Embrace | +18% Water hit damage |
| Stormcaller | +18% Wind hit damage |
| Deep Roots | +18% Earth hit damage |
| Still Mind | +18% Neutral hit damage |
| Venomous Heart | +16% hit damage against poisoned targets |
| Fault Line | +16% hit damage against targets with Armor Break |
| Live Wire | +16% hit damage against shocked targets |
| Cold Snap | +16% hit damage against chilled targets |
| War Chant | +15% physical hit damage while you have Might |
| Spellweaver | +15% magical hit damage while you have Sorcery |
| Triage | +30% healing on targets at or below 35% health |
| Sanctuary | +18% healing on shielded targets |
| Antidote | +6% healing per target debuff, up to 24% |
| Soul Reservoir | +20% healing while you have at least 75% mana |
| First Shelter | +25% shielding on targets without a shield |
| Reinforcement | +18% shielding on already shielded targets |
| Rescue Ward | +25% shielding on targets at or below 50% health |
| Pack Leader | +15% healing and shielding on other allies |
| Twin Disciplines | Wearer can hold one extra stack each of Might and Sorcery |
| Hunting Party | Wearer can hold one extra stack each of Glory and Sidekick |
| Wellspring | Wearer can hold one extra stack each of Regeneration and Channel |
| Mirror Wall | Wearer can hold one extra stack each of Barrier and Spell Shield |
| Smoldering Venom | Wearer can apply one extra stack each of Burn and Poison |
| Thunder Ice | Wearer can apply one extra stack each of Shock and Chill |
| Shatterpoint | Wearer can apply one extra stack each of Weakness and Armor Break |
| Wild Charge | +8% physical hit damage, or +18% for Beast or Warrior |
| Astral Fury | +8% magical hit damage, or +18% for Mage or Occult |
| Verdant Grace | +8% healing, or +18% for Nature or Spirit |
| Titan Plating | +8% shielding, or +18% for Mechanical or Ancient |

These seven powers raise stack limits; they don't apply statuses on their
own. For example, a monster with Multi Burn (+2) and Smoldering Venom can
apply a fourth Burn. Its teammates still have the normal Multi Burn limit
of three. Equipping another Smoldering Venom won't open a fifth slot.
Keep version 0.11.1 or later for saves containing these items or their
extracted powers.

Elemental bonuses use the element after Neutral conversion. Quad Element
doesn't activate four separate bonuses. Healing and shielding powers above
apply to actions that call the game's target skill hooks, not to passive
regeneration or direct shield grants. Matching percentages add within
each action; repeated copies of one power count once.

For multi-tick shields, the preview tracks each recipient separately.
With First Shelter and Reinforcement, three 100-point ticks on an
unshielded ally give 125 + 118 + 118. An already shielded ally gets
118 on all three ticks. Previewing a skill does not grant the shield.

Healing previews also recalculate Triage after each tick. For example,
at 350/1000 HP, three base heals of 100 become 130 + 100 + 100.
Barrier Bloom can enable Sanctuary from the second tick onward. The
preview assumes noncritical heals and doesn't spend the first-tick bonus.
Potions don't trigger these legendary healing effects.

Conditional hit powers check each hit
independently. Their outgoing bonuses add together: Executioner and Siege
Breaker give +35% against a shielded enemy at 30% health. If the first hit
breaks the shield, later hits lose the Siege Breaker bonus. These powers
do not increase damage-over-time ticks.

Action, turn, and combat guards prevent multi-hit attacks, repeated callbacks,
or extra actions from multiplying effects beyond their stated limits. Powers
can still interact intentionally—for example, Opening Gambit can activate
Inspiring Aegis when both appear on a monster's equipped Legendary items.

## Champion and Infinity Arena prizes

The gear guide lists the unlock location before Legendary gear is available.
After unlocking it, the displayed odds refer to the **rarity of the prize**,
not the chance of any one specific power. The guide counts individual copies
of each power on owned gear and stored at the forge separately.

The mod adds one piece to the normal Champion payout. Champion Challenge
rematches qualify only when the game awards new loot. A repeat clear with
no new reward does not qualify. The bonus uses the encounter's item level.

| Stars | Bonus item |
|---|---|
| 0–3 | Rare |
| 4 | 60% Rare, 40% Epic |
| 5 | 75% Epic, 25% Legendary |
| 6 | Legendary |

Infinity Arena pays once at the end of a run. Subtract the starting level
for your Keeper rank from the level reached. The item's level is the level
reached, capped at 42. The thresholds are not cumulative.

| Levels gained | Bonus item |
|---|---|
| 0–11 | None |
| 12–23 | Rare |
| 24–35 | Epic |
| 36–59 | 70% Epic, 30% Legendary |
| 60+ | Legendary |

Deep Arena runs improve that same single prize. Once Legendary gear is
unlocked, these milestones stack:

- **+72 levels:** the power comes from the Arena powers missing from this
  save's journal. Once all three are discovered, all three can roll again.
- **+84 levels:** variable modifier rolls start at 100% instead of 85%.
- **+96 levels:** the minimum rises to 105%. The maximum remains 115%.

The last row of the Arena section in the Gear guide lists these milestones.
They apply only when the prize drops, not to later rerolls. Selling a power
doesn't make it undiscovered again. Reproducing a deep Arena prize requires
the same discovery history as well as the same seed and run progress.

Outside empowered rematches, Legendary bonus items roll uniformly among
the eligible powers for their source. Other drops, shops and rarity upgrades use the standard pool.
You can extract and imprint a prize power at the forge.

| Source | Power | Effect |
|---|---|---|
| Champion | Crown Breaker | +6% hit damage per buff on the target, capped at +24% |
| Champion | Plaguebearer | +5% hit damage per debuff on the target, capped at +20% |
| Champion | Perfect Form | +18% hit damage at full health |
| Arena | Attrition | +20% hit damage at 25% mana or less |
| Arena | Second Wind | +20% healing and shielding, −8% hit damage |
| Arena | Unbroken | +10% maximum health; +10% hit damage when unshielded |

## Regional equipment sets

Each newly generated Magic, Rare, Epic or Legendary piece has a 10%, 20%,
30% or 40% chance, respectively, to belong to a set. Common gear and
equipment converted during migration do not roll sets. Upgrading, rerolling
or imprinting a power preserves the item's original set (or lack of one).
Set membership does not use a modifier slot or replace a Legendary power.

| Set | Two pieces | Three pieces | Four pieces |
|---|---|---|---|
| Eternal Flame | +3 percentage points crit chance | +10 percentage points crit damage | +15% hit damage against burning enemies |
| Frozen Guardian | +5% health | +12% shielding | +15% hit damage against chilled enemies |
| Blighted King | +6% mana | +10% mana regeneration | +15% hit damage against poisoned enemies |
| Dawnkeeper | +8% healing | +8% mana regeneration | +15% healing on shielded targets |

Bonuses accumulate on one monster. Four distinct items grant all three
bonuses; two pairs grant both two-piece bonuses. Extra stacks of the same
debuff never multiply the four-piece damage bonus. Dawnkeeper checks the
recipient's shield on each heal tick, so a shield from Barrier Bloom can
activate it for later ticks. Its four-piece bonus adds to Sanctuary's
18% bonus before the outgoing healing multiplier. Check **Inspect effects**
for thresholds or use **Filter
gear → Equipment set** in Inventory.

When browsing generated replacements in Equipment, the tooltip shows **Gain**
and **Lose** for set bonuses that would switch on or off. For instance, replacing
one of two Eternal Flame pieces with a second Frozen Guardian piece trades
3 percentage points of crit chance for 5% health. An unchanged threshold
doesn't add a message. The preview doesn't move any items.

Of the set items found in a favoured region, two thirds belong to its local
set. Each other set gets one ninth. Vendors and unlisted areas have equal
odds for all four. Existing items keep their sets. As of 0.30.0, Sun Palace,
Horizon Beach and Blob Burg favor Dawnkeeper. Back up the paired saves
before upgrading; older plugins do not recognize the new set ID.

- Eternal Flame: Magma Chamber, Mystical Workshop, Abandoned Tower.
- Frozen Guardian: Mountain Path, Snowy Peaks, Blue Caves.
- Blighted King: Ancient Woods, Underworld, Stronghold Dungeon, Forgotten World.
- Dawnkeeper: Sun Palace, Horizon Beach, Blob Burg.

## Balance basis

The level-42 affix endpoints were calibrated around the original +5 equipment
ranges rather than copied directly. The base game reaches level 42, ordinary
equipment normally upgrades five times, high-end single-stat accessories reach
roughly 100 Defense, 1000 Health, 120 Mana, or 60 Mana Regeneration, and basic
+5 weapons reach roughly 250 Attack or Magic. Generated items divide their
power budget among one to five independently rolled modifiers; Legendary
powers sit above that budget. A hybrid weapon applies 70% of the normal
weapon-offense curve to both Attack and Magic.

The percentage-effect modifiers use these unrolled level endpoints. Their
normal 85%-115% roll quality is then applied, except Damage Reduction, which
always remains exactly 5%:

| Modifier | Item level 1 | Item level 42 | Application |
| --- | ---: | ---: | --- |
| Maximum Health | 3% | 8% | Multiplies the wearer's final health calculation |
| Damage Reduction | 5% | 5% | Native equipment reduction; subject to the 50% combined cap |
| Poison, Burn & Congeal Damage | 5% | 12% | Weapon-only; raises enemies' incoming DOT multipliers through the game's enemy-stat pass |
| Buff Effect | 3% | 8% | Multiplies the strength of buffs affecting the wearer |
| Shield Effect | 5% | 15% | Uses the game's native outgoing shield multiplier |
| Healing Effect | 3% | 12% | Uses the game's outgoing healing multiplier |
| Lifesteal | 1% | 4% | Weapon-only; uses the game's post-hit lifesteal callback |
| Dodge Chance | 1% | 3.5% | Applies to remaining hit chance, not as flat percentage points |
| First Hit Damage | 4% | 15% | Weapon-only; first hit per target in the action queue |
| Non-Critical Damage | 2.5% | 9% | Weapon-only; no bonus on critical hits |
| Maximum Mana | 3% | 8% | Half strength in the offhand |
| Healing Received | 4% | 10% | Applies to incoming healing |
| Shield Received | 4% | 10% | Applies to incoming shields |
| Debuff Resistance | 2.5% | 7% | Reduces the remaining debuff probability |
| Crit Resistance | 1% | 3.5% | Subtracts percentage points from incoming crit chance |

DOT power deliberately excludes Shock because Shock is a debuff/resource
interaction rather than a periodic damage trigger in this game. Applying DOT
power through enemy-stat calculation also keeps Poison, Burn, and Congeal on
the same calculation path used by the base game's comparable passive effects.

Balance references:

- [Monster Sanctuary equipment overview](https://monster-sanctuary.fandom.com/wiki/Equipment)
- [Monster Sanctuary weapons](https://monster-sanctuary.fandom.com/wiki/Weapons)
- [Monster Sanctuary accessories](https://monster-sanctuary.fandom.com/wiki/Accessories)
- [Monster Sanctuary level cap](https://monster-sanctuary.fandom.com/wiki/Level)
- [Official Relics of Chaos update notes](https://steamcommunity.com/ogg/814370/announcements/detail/3692432394722364289)

These references were used for factual ranges and mode behavior. The plugin's
generation formulas, rarity curve, persistence design, code, and wording are
original to this repository.

## Build and install from source

Run:

```powershell
.\scripts\build.ps1
```

The script builds `src/MonsterSanctuaryMod/MonsterSanctuaryMod.csproj` in
Release mode for the game's Mono-compatible .NET Framework runtime and copies
`MonsterSanctuaryMod.dll` to `BepInEx/plugins`.

If local PowerShell policy prevents scripts from running, build directly:

```powershell
dotnet build .\src\MonsterSanctuaryMod\MonsterSanctuaryMod.csproj --configuration Release
```

After launching the game, inspect `BepInEx/LogOutput.log`. Set
`VerboseLogging = true` in the generated BepInEx config only while diagnosing
item generation or save-load behavior.

## Offline regression batch

From the repository root, run these commands in PowerShell. They do not
deploy a plugin or start Steam. The transfer test uses temporary files.

```powershell
dotnet build src/MonsterSanctuaryMod/MonsterSanctuaryMod.csproj -c Release --no-restore
.\scripts\test-vendor.ps1
.\scripts\test-battle-salvage.ps1
.\scripts\test-powers.ps1
.\scripts\test-journal.ps1
.\scripts\test-gear-prices.ps1
.\scripts\test-gear-sets.ps1
.\scripts\test-gear-save.ps1
.\scripts\test-menu-evidence.ps1
```

The vendor test loads synthetic RGM8 stock, buys one offer, reloads through
RGM9 and RGM10 and checks that the remaining offer keeps its price. It calls restock
directly. The in-game tests are still needed to verify the level-up hook,
gold deduction and removal of the row from the visible list.

## Packaging from source

After the runtime check below passes and the game exits, run
`.\scripts\package.ps1`. It builds without deploying, runs the vendor,
gold price and equipment set checks, checks the module ID
and SHA-256 against the in-game test report, runs the offline transfer
tests and verifies each ZIP entry. It extracts the ZIP and tests a new
install and an upgrade in a temporary game folder, checking that the DLL
matches and an unrelated file survives. This does not start the game.
The local `dist` folder receives a ZIP
named with the version and a prefix of the archive hash. Only the plugin,
this guide, the transfer script and their checksums are included. Nothing
is published automatically.

## Runtime check

With the game closed, build the plugin and run once from the game directory:

```powershell
.\scripts\build.ps1
& '.\Monster Sanctuary.exe' -batchmode -rgmSelfTest -logFile rgm-test.log
```

The game exits after the checks. Verify a **fresh timestamp**, the expected
mod version and `PASS` in `BepInEx/config/gear-self-test.log`. A stale result
or `RUNNING` does not count. Check `BepInEx/LogOutput.log` and `rgm-test.log`
for startup errors or a failed check. Remove any Steam test options before play.

The suite uses disposable inventories, temporary gear files and synthetic
save data. It samples 10,000 evenly spaced rarity rolls at each of 42 levels,
checks crafting and rejection paths, exercises the blacksmith popup, and
tests reward ordering, typed hits, Phoenix Oath, relic restrictions, older
gear formats, matching backup recovery, slot switching and New Game Plus
fallback. A 5,000-record registry test checks a complete round trip, pruning
to 1,250 records, ID allocation and restoration of the original snapshot.
It logs build/write and read times, excluding equipment instantiation and UI.
Temporary merchants exercise gold and coupon purchases, cancellation,
limited stock, stale checkout and resale. Check real merchants and full encounters manually along
with controller navigation, text fit and a reload after restarting the game.

## Graphical menu review

Close the game and run `.\scripts\test-menu.ps1`. This builds the plugin and
starts a graphical session with `-rgmMenuReview`. Confirm the Steam prompt
if shown. Start ShadowPlay on launch if recording, then leave the game focused
without moving the pointer or pressing buttons. The game exits after the
sequence; stop recording if it is still active.

- The default runs Setup and Gear without loading a campaign. Use
  `-Scenario Setup` for the mode toggles or `-Scenario Gear` for a disposable
  inventory and blacksmith previews. These directly exercise menu callbacks.
- For a playable practice copy use `.\scripts\test-menu.ps1 -Scenario Story -Slot 6`.
  Choose a local Randomized Gear slot that loads directly into safe exploration.
  Add `-StageOnly` to verify the copy without launching. For a trusted old save
  lacking a snapshot ID, `-AllowLegacy` accepts that ownership cannot be checked.
  Story is never part of the default run.
- Story redirects saves, backups and gear to a fresh practice folder, suppresses
  Steam stat and achievement updates and compares live file hashes. It simulates
  mapped actions inside the game, not keyboard hardware. It uses Continue,
  walks, checks all nine tab headers, inspects rolls, marks a supplied Epic
  weapon as a favourite, locks it, checks Shop odds through Sort and the
  gear guide, then compares and equips the weapon. The test pairs it with
  existing gear or supplies a matching accessory on the copy. It requires a
  visible set bonus preview, checks that equipping clears the preview, and
  verifies the set count, weapon and both flags after Save & Quit and Continue.
  Add `-Stronghold` to stage a
  trip to the smithy after reload. The test supplies materials and positions
  the character at the NPC, then attempts the upgrade through mapped inputs.
  With Relics of Chaos active, the full route picks a practice seed that
  rolls an incompatible Echo and checks the exact item returns once, still
  locked and favourited. A second Save & Quit verifies the entire Legendary
  record and its location. After the last reload the script builds an in-memory
  team entry requesting the returned weapon. It checks that the game leaves
  it in the bag during exact matching and equips a compatible spare during
  optimization, then opens Inspect effects from the weapon bag. The bag-only
  route leaves the seed alone.
  After the actual upgrade, the script shows a separate five-line War Chant
  and Grim Ripper layout fixture. Check `smith-long-result` for space around
  the last line. This second message doesn't change the item or charge materials.
  At 1920×1200 the review checks both smith results and, when available,
  the returned item's effects page. It looks for at least eight pixels above
  and below the text and checks both side margins for stray lettering.
  Other resolutions need visual review.
  For faster iteration, use `-SmithOnly` instead of `-Stronghold` to go straight
  from loading the copy to testing the smith with a weapon in the bag.
  Use `-MerchantOnly` instead to test the Stronghold shop on the copy. This
  route supplies practice gold, opens **Inspect rolls** with Interact,
  verifies that inspection preserves the offer and funds, checks checkout,
  cancels once, buys once and checks the receipt, rolled stats, party level,
  inventory and exact gold deduction. It then pins the purchase, compares
  the next weapon and verifies that closing comparison leaves the selected
  offer, funds and bag count unchanged. After Save & Quit and Continue
  it checks the purchase, remaining gold and cleared pin, then revisits
  the merchant to verify the unbought offer's identity, tooltip and price.
  The final visit uses zero practice gold and a two-piece set. The script
  pins the equipped weapon through the guide, compares the disabled offer
  via Interact, checks the wearer and set loss, then returns to the same row.
  The route expects 30 screenshots and an early save with two weapon offers.
  Use `-MarketBatch` with `-Scenario Story` to combine that route with the
  blacksmith, inventory search and loot editor in one launch (64 screenshots).
  Two same-name weapons with 85% and 115% rolls verify the sort order,
  name counts and restoration of the full bag after clearing a filter.
  The smith
  segment supplies practice scrap and party level, cancels Empower, then
  checks the price and all five preview rows against the receipt. The editor
  selects a modifier on page two, applies to a temporary config, reopens
  the rule and cancels a change. Use a party with a monster
  below the level cap. After confirming the sold row stays gone on reload,
  the script uses `Monster.AddExp` on the copy. It checks stock one XP short
  of a level, awards the final point, then verifies one refresh and reopens
  the shop to check the new offer. This test suppresses the level achievement
  callback and does not test how battle XP is split among monsters.
  Use the full Story route for equipping and protection flags.
- Use `-CombatOnly` with `-Scenario Story` for a standalone wild battle on a
  disposable Randomized Gear + Relics of Chaos copy. Use an early save with
  a healthy lead. The route stages a Legendary hybrid weapon with Glass
  Cannon, One Punch Fist and first-hit damage, plus a matching set piece.
  It looks for a normal encounter in the current room or nearby Mountain
  Path rooms, moves the player into range and starts the encounter if
  contact did not already do so. Menu choices use simulated game inputs.
  Check `combat.csv` for turn numbers, hit amounts and lead health. The
  test expects hits from the lead and opposition, multiple turns, victory,
  results, experience and resumed exploration. A one-turn clear does not
  exercise the complete route. Recheck a capture with
  `./scripts/test-combat-log.ps1 -Log <path-to-combat.csv>`.
  It never treats a timeout, loss or retreat as a win.
- Use `-SupportOnly` instead of `-CombatOnly` on a copy whose lead has
  a multi-tick Heal in its starting skill column. This route equips Barrier
  Bloom, Triage, Sanctuary and Last Bastion on four Dawnkeeper pieces.
  The practice party starts at 35% HP. The first heal should trigger Triage;
  subsequent hits should benefit from Sanctuary and Dawnkeeper after Bloom
  grants a shield. Look for `dawnkeeper-four` in the combat trace.
  It reads the game's preview on the target screen and checks that no HP
  or shield was granted before Confirm. Each tick must raise HP, the first
  alone must grant shield, and total HP gained must match the preview.
  Use a lead without critical heals and enough missing HP to avoid overheal.
  The remaining turns follow the attack route. Victory stages one Magic
  reward on the copy, backs out of its salvage quote, reopens it and verifies
  exactly two scrap and a return to exploration. Add `-Support -BattleSalvage` when running
  `test-combat-log.ps1` separately to require the healing checkpoints.
  The smith fixture simulates Tower access and supplies the exact tier 5
  recipe plus token on the practice copy. The merchant uses the copy's
  actual progression. Neither route writes fake map visits to the save.

Open `BepInEx/config/menu-review/<run>/review.html` for selectable checkpoints,
screenshots and video loops. Check highlights, panel edges, stat comparisons
and wrapping visually. Story also writes `inputs.csv`. The practice directories
contain private saves; keep them local. Use `-ScreenshotsOnly` without recording
or `-ReviewOnly -Video <path-to-mp4>` to attach footage to the latest completed
run without relaunching. With FFmpeg on PATH, the report compares screenshots
to nearby video frames locally. “Matched” marks a close visual match;
“Estimated” uses recording timestamps instead. Adjust the offset if needed.
This does not replace the full self-test.

To recheck a specific batch offline, replace RUN with its directory name:

```powershell
.\scripts\test-menu.ps1 -ReviewOnly -RunName RUN -RequireCurrentBuild
```

New captures record the route, loaded module ID and plugin file SHA-256.
Live runs check those against the requested route and Release build. Replay
checks the timeline against the numbered images and repeats the recorded
route's checks, including combat events where applicable. The strict switch
compares against the DLL in `bin/Release/net472`, so rebuild first if you
edited the source. Omit it to inspect a historical run. Captures without
build information get a warning and cannot pass strict review. The offline
evidence test uses synthetic metadata; it does not check the game's visuals.

## Testing warning

Use a disposable save until the mode has completed repeated runtime testing.
Back up before changing versions: builds before 0.11.0 cannot read gear
with the five new modifiers. Existing rolls are preserved, but the expanded
pool changes future seeded drops and rerolls compared with older builds.
The `RGM11` sidecar keeps mod data outside the game's binary save
schema. It reads `RGM1` through `RGM10` without assigning fixed traits to
older items. Back up both files before upgrading. Earlier builds cannot
read `RGM11`. Generated
equipment still participates in inventory, equipment, upgrade, and save-load
flows that need in-game validation on the installed build.
