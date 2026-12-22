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

Profile the equipped build, not the species. Compare a monster switching between attack and support with one that triggers support during attacks. Keep actual healing, shielding, damage, resource availability and buff/debuff observations separate. A glass cannon can still support allies: 10/100 each for healing and shielding is an illustrative reference, not a minimum, cap or bonus. Do not assign these values to unmeasured builds.

### Run paired bot battles

Ordinary wild fights may become trivial with optimized postgame gear.
Fast clears, including victories before enemies act, are a reward for
finishing a build. Use these fights to check mechanics and farming speed;
do not increase wild enemy stats or nerf equipment to enforce a minimum
length. Evaluate campaign difficulty with gear available at that point.
Use Champions, native Keeper duels and optional endgame challenges as
separate difficulty tests. An offline rival with Keeper-scaled damage
is a build comparison, not a substitute for the native duel rules.

Prioritize counterplay and distinct winning strategies over equal stat
budgets. Look for teams that consistently beat diverse opponents from
both sides across several battle seeds. Investigate losses and counters
before changing a stat. For PvE, different encounters can favor different
specialists. Investigate when the same roster is the only observed winner
across varied encounters after testing alternatives at equal investment.
Neither one specialized fight nor a high durability reading justifies a nerf.

PvE is the balancing priority. Keep online PvP disabled. For diagnostic
offline build matchups, aim roughly for 40–60% wins across both opening
assignments. Small departures are fine. As a reporting convention, collect
at least eight paired seeds, watch moderate departures, and investigate
80–20 or wider splits with more seeds, controller checks and other opponents.
These are review flags, not automatic balance changes or PvE win targets.

Outside equipment, balance changes are numerical only: monster base stats
and existing skill values such as damage, healing or mana cost. Preserve
combat rules, targeting, turn order, skill behavior and passive triggers.
Reproduce the problem with representative gear and with vanilla equipment
under otherwise matching conditions. Check the tester's decisions before
assigning a cause. Document each proposed number, affected builds and a
measurable before/after test. Check unrelated builds for collateral effects
and leave normal saves unchanged. Experimental controller choices in the
isolated test harness are not changes to gameplay.

Diagnostic reference, not a balance gate: on the same roster, a dedicated
defensive outfit should reach 1.90–2.00 times the offensive outfit's
physical and magical effective HP separately, while removing 60–70% as
much enemy HP over equal completed rounds. Count indirect damage too.
Balance endgame around the strongest legally attainable builds, not the
median drop or the best of five rolls. Use level 42 Legendary equipment,
maximum eligible rolls, gems and enchantments. Optimize family and implicit
through reforging, target affixes, and select sets and powers for the
actual rotation. Respect restrictions, unique effects and usable slots.
Evaluate Relic Echoes separately in Relics mode. Optimize both teams;
include support and hybrid alternatives, not only raw damage. Separate
simulated defensive marks from attainable equipment. A fully upgraded
item is not proof of optimal stat choices. Use matched families and
rolls only for diagnostic controls. Keep the roster, skills and opponent
fixed when isolating a change, and test combined builds afterward.
Check multiple seeds and teams before tuning. This is a relative target
for gear choices, not a global multiplier or a change to vanilla saves.

Use offline practice saves and identical opponents, seeds and action policies. Compare vanilla, typical randomized drops, optimized campaign gear and endgame crafts at levels 1, 10, 20, 30 and 42 where applicable. Separate the effect of an implicit, set, Legendary power or Echo by changing one factor at a time. Never use online matchmaking.

Track win rate, turns, damage, healing, shielding, deaths, mana pressure and time spent acquiring gear. Report typical outcomes and outliers, including losing seeds. Flag situations where one build dominates, a support role disappears or a fight becomes unwinnable without farming. Replay anomalous battles in the game before tuning numbers.

### Community benchmarks and local adaptations

See the [build coverage matrix](build-benchmarks.md) for candidate teams,
sources and the combat evidence required for each playstyle.

The initial fixtures in `BalanceTrials.cs` target the local 2.2.2.1 build.
The posts below do not specify exact executable versions. Level 42 uses
local 43-node adaptations, a shift and one ultimate, without food or relics.
The test checks the game's prerequisite predicate and prioritizes specified
nodes before filling spare points. It is not a transcription of screenshots.
Lower-level snapshots retain the compact gear-only fixtures with three
passives and selected actions; don't use those to assess campaign skill access.

| Slot | Shift | Action priorities | Vanilla families |
|---|---|---|---|
| Fungi 1 | Dark | Poison Bomb | Abyssal Sword, Cauldron, Poisoned Dart, Lightning Sphere |
| Fungi 2 | Dark | Beating | Same as Fungi 1 |
| Troll | Light | Poison Eater on the highest poison count; otherwise Corrosive Jabs | Heavy Mace, Dumbbell, Tome, Vital Ring |
| Targoat | Light | Full Protect | Restoring Wand, Helmet, Vital Ring, Shield Generator |
| Caraglow | Light | Full Utility then Full Heal on Brutus, then Healing Wave | Fishing Rod, Ocarina, Vital Ring, Sustain Ring |
| Brutus | Light | Power Focus, Godly Strikes, Heavy Punch on cooldown | Katana, Dumbbell, Crit Ring, Impact Ring |

The poison roster follows [ThatD0esntG0There's champion guide](https://www.reddit.com/r/MonsterSanctuary/comments/1m8lgdr/6_star_champion_team_setup/).
Tome occupies a Misc slot; Vital Ring is our defensive choice.
The charge roster combines the [Mad Lord rotation](https://www.reddit.com/r/MonsterSanctuary/comments/kja3lv/)
with [weapon and crit recommendations](https://www.reddit.com/r/MonsterSanctuary/comments/kzn5ka/)
and [arena support suggestions](https://www.reddit.com/r/MonsterSanctuary/comments/kdzc0r/full_build_for_infinity_arena/).
The particular tank accessories and rings are project choices.

Randomized gear keeps the same families, not guaranteed vanilla effects.
In particular, losing debuff triggers on the Fungi can matter more than a
change in Attack. Stat comparisons alone cannot establish team viability.

### Future zones and encounter tuning

Use the [wild encounter reference](build-benchmarks.md#abandoned-tower-wild-reference-06427)
to calibrate custom encounters. Decide whether each fight is a farming
pack, an elite or a boss before setting difficulty goals. Compare the
same builds against existing and new lineups. Check both ordinary
postgame gear and optimized gear. Keep native Keeper fights separate.

Before producing a full tileset, prototype a single optional room with
original art and a return door. Verify collision, traversal abilities,
camera bounds, map discovery, encounter resets and rewards. Test
saving inside, reloading, leaving and returning. Plan a safe fallback
to a vanilla room before allowing saves there, including after a mod
update or removal. Keep new room identifiers distinct from existing
map and progression keys. Do not gate the original story on the zone.

### Later milestone: full campaign encounter coverage

Before tuning the campaign, inventory **every story Keeper battle** and
**every Champion monster** from the installed game. Track repeat opponents
with changed teams or rules as separate encounters. Include optional and
postgame Champions, identifying their earliest reachable point. Reconcile
the list against actual story triggers and the Champion roster. Report
unvisited or untested entries explicitly; a rematch or scaled rival is not
proof that the original encounter works.

At each milestone record the route, difficulty, story flags, encounter
identifier, enemy lineup and levels, and the player's active and reserve
levels **before** the fight. Estimate a typical range from actual runs
(direct progression, ordinary exploration, thorough exploration). Keep
sample counts and observed ranges. Until measured, mark levels unknown;
enemy levels and regional minimums aren't player-level estimates.

Sample normal wild encounters between milestones with reproducible random
seeds, recording room, enemy shifts, first visit and actual spawn levels.
Keep the sample fixed across comparisons. Replay native fights on disposable
saves with the same earned skill points, available monsters, gear sources,
rarity unlocks, crafting materials and budget. Compare vanilla, typical
random drops and strong but realistically obtainable gear. Keep perfect
postgame equipment out of campaign tests.

Report wins, rounds, casualties, actions before first knockout, consumable
use, and Champion ratings separately from ordinary clears. Check whether
different rosters and gear changes solve different fights, and whether
progression requires a specific rare drop or excessive grinding. Investigate
repeated reliance on one solution across regions, not single unfavorable
matchups. This milestone is separate from the level-42 matchup grid.

### Play the campaign manually

Play through each rarity gate, check what the player can actually afford and compare bot decisions with human choices. Test controller navigation, tooltip readability, save recovery and New Game Plus. Ask whether a drop prompted a meaningful decision and whether players could find a better alternative without consulting the code.

## Delivery order

Start with the ten-victory restock and baseline battle measurements. Next, pilot independent drops with three monster families, their implicits and Bestiary entries. Add wearer-aware comparisons and inventory safeguards before destructive automation. Expand game integrations one reward path at a time. Introduce advanced crafting and optional superbosses only after campaign balance and save compatibility pass review.
