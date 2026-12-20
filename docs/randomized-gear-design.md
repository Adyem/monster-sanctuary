# Monster Sanctuary: Randomized Gear — Expansion Design

A player who wants a better weapon should know where to hunt, understand what makes the drop special and see what the swap does to their team. A campaign player should still be able to finish the story without farming a perfect item.

The [v0.34.0 baseline](https://github.com/Adyem/monster-sanctuary/blob/d3d3a62379d5637c72bab576b20a45fa04be1858/README.md) already includes randomized equipment, progression gates, one-time merchant offers, crafting, sets and Relic Echoes. Everything below describes future work. Examples are tuning proposals, not live drop rates or promised rewards.

## Campaign and endgame

Keep campaign items at levels 1–42. Start with Common and Magic, unlock Rare through midgame exploration, Epic in the Underworld and Legendary in the Abandoned Tower. Keep the existing crafting tiers. Reaching the Tower should not immediately grant every endgame crafting tool.

After the final Tower event, unlock advanced crafting and optional challenges. Start by improving control over rolls and build combinations. Only consider item levels 43–50 if combat tests show that the extra power serves a purpose. Potential superbosses should reward creative teams, not require a single perfect build.

## Merchant restocking

Keep the existing refresh on a real level gain by an active or reserve monster. Once the highest roster level reaches the game’s cap, refresh all merchants after 10 successful encounters. This proposed trigger avoids requiring every reserve to reach the cap. A level-up still refreshes immediately and resets the counter.

Count a victory once when its rewards settle. Do not count retreats, losses, repeated reward callbacks or individual waves of a single encounter. If a level-up also occurs on victory ten, refresh only once. Show progress in the shop, for example “Restock: 7/10 victories”. A paid refresh is not part of this rule.

Acceptance test: buy a Wand, win nine fights and reload. The Wand stays sold, the other prices stay fixed and the counter remains at nine. Win once more: regenerate stock, clear the counter and leave owned items untouched. Confirm that closing or reopening the shop never counts as a win.

## Hunt for equipment

### Independent loot rolls

Give eligible wild victories a chance to award gear even when the ordinary reward list contains no equipment. Roll once per encounter, then select a defeated species, an eligible base item and its modifiers. Use the actual encounter level and current story cap. Preserve eggs, materials, gold, quest rewards and ordinary equipment conversion. Never run this bonus twice for the same victory.

Start with at most one bonus piece per fight. Keep its random sequence separate from crafting and merchant rolls. Measure equipment per hour and time to the first useful upgrade before choosing probabilities. A missing species table should fall back to a safe regional pool, never interrupt the reward screen.

### Monster families and the Bestiary

Prototype different hunting targets. Catzerker could favour swords and claws with critical bonuses; Frosty could favour staves and bracelets with Magic or shielding; Rocky could favour defensive accessories. These are preferences, not guarantees. A bracelet cannot roll weapon damage even when its source favours Magic.

Show eligible equipment families and preferred modifiers in the Bestiary after discovery. Distinguish a chance to drop gear from the conditional chance that the gear is Rare or better. Check that the displayed odds agree with seeded samples at each story gate.

### Base identity and implicit modifiers

Give each equipment family a visible, inherent property separate from random modifiers. A Staff might grant mana regeneration, a Bow critical chance and a Bracelet magical defense. Fund the implicit by reducing the random stat budget where needed. Keep the existing one-to-five random modifier counts, one offensive profile per weapon and 70% hybrid scaling.

Show the implicit separately in inspection and comparison. Ordinary rerolls cannot erase it. Decide how old items receive implicits before migration: do not silently reroll existing gear or award a free extra stat budget. Test duplicate stats, offhand scaling, wearer restrictions and set thresholds.

## Compare gear for a specific monster

Start from the selected monster, slot, skills, shifted form and team. Preview the full swap without changing the inventory, spending resources or firing combat effects. Show current and projected stats, gained and lost set bonuses, Legendary powers, Echo drawbacks and any reason the monster cannot equip the item.

For example, a Staff may raise Magic but break a healing set. Show the lost bonus beside the Magic gain. Estimate damage for a named skill and target, and effective health for a specified damage type. Label conditional effects and unknowns rather than collapsing them into a misleading green arrow. Compare the preview against an actual equip, stat recalculation and combat action on a disposable save.

## Crafting after the campaign

Reforging takes priority over crafting a blank item. Let a player change the family of a promising drop within a compatible slot. Preview the new implicit, retained rolls, cost and any incompatible effects. Reject illegal combinations before spending materials. If a legal result no longer fits the wearer, return it to the bag with its restrictions intact.

Socketing adds a removable gem for a build-specific bonus. Start with one postgame socket and measure stacking before expanding. Disenchanting consumes a donor to recover a chosen modifier, distinct from existing Legendary power extraction. Enchanting applies a limited bonus to an eligible item. Prototype one replaceable enchantment rather than unlimited stacking.

Keep advanced options restricted during the campaign. Require explicit confirmation for destructive actions and show the result before payment. Prevent duplication through cancellation, reload or repeated confirmation. Base-item crafting is optional and low priority; add it only if targeted hunting and reforging still leave common build needs unmet.

## Integration with the rest of the game

Treat integration as the hardest workstream. Establish a normal-save control and a disposable randomized save for every route. Verify preview, reward delivery, equipment use and reload together. Preserve progression flags and leave online PvP disabled for randomized saves.

### Rewards and exploration

Connect wild loot to the Bestiary. Give Champions identifiable signature rewards and use Keeper duels for milestone rewards without making repeatable story fights exploitable. Expand Infinity Arena milestones with targeted prizes. Keep a single payout when special rewards and ordinary loot overlap.

Give treasure chests and reward boxes their own quality rules. Respect one-time flags and guaranteed contents. Explore Monster Army donation milestones and Monster Farm ingredient sources only after confirming that no generated gear is consumed accidentally and story rewards remain reachable.

### Teams and long-term saves

Make team optimization consider roles, immunities, set breakpoints and Echo eligibility. Do not steal protected pieces from other teams. Test saved loadouts after a sale, reforge, stash transfer or automatic unequip. For New Game Plus, define what carries over, how area gates reset and how disabling the mode restores ordinary equipment. Test paired save recovery before changing the gear file format.

## Quality of life

### Keep, find and switch gear

Add a per-save equipment stash and named gear loadouts. Preview missing, shared or incompatible items before swapping. Extend the existing journal into an equipment discovery collection with searchable loot sources. Distinguish items discovered in the past from items currently owned.

### Spend less time sorting

Add bulk selling and opt-in automatic salvage rules. Show a preview with item count, payout and exclusions; protect equipped, locked, favourited and loadout-reserved gear. Keep automatic destruction off by default. Give players configurable drop notifications, rarity and visibility filters, wearer-specific upgrade indicators and an in-game settings menu. Hiding an item notification must never delete the item.

## Balance testing

### Reproduce real builds

When testing begins, collect public build guides and record the URL, game version, monster team, shifts, ability loadouts, equipment sets and intended rotation. Include physical, magical, hybrid, healing, shielding, critical, damage-over-time and defensive teams. Document substitutions when randomized equipment has no exact vanilla equivalent.

### Run paired bot battles

Use offline practice saves and identical opponents, seeds and action policies. Compare vanilla, typical randomized drops, optimized campaign gear and endgame crafts at levels 1, 10, 20, 30 and 42 where applicable. Separate the effect of an implicit, set, Legendary power or Echo by changing one factor at a time. Never use online matchmaking.

Track win rate, turns, damage, healing, shielding, deaths, mana pressure and time spent acquiring gear. Report typical outcomes and outliers, including losing seeds. Flag situations where one build dominates, a support role disappears or a fight becomes unwinnable without farming. Replay anomalous battles in the game before tuning numbers.

### Play the campaign manually

Play through each rarity gate, check what the player can actually afford and compare bot decisions with human choices. Test controller navigation, tooltip readability, save recovery and New Game Plus. Ask whether a drop prompted a meaningful decision and whether players could find a better alternative without consulting the code.

## Delivery order

Start with the ten-victory restock and baseline battle measurements. Next, pilot independent drops with three monster families, their implicits and Bestiary entries. Add wearer-aware comparisons and inventory safeguards before destructive automation. Expand game integrations one reward path at a time. Introduce advanced crafting and optional superbosses only after campaign balance and save compatibility pass review.
