# Randomized Gear Mode for Monster Sanctuary

See the [expansion design](docs/randomized-gear-design.md) for planned features and balance tests.

**Balance trials (0.63.0)** — after the disposable `-rgmSelfTest` run,
use `.\scripts\test-balance-trials.ps1` to validate and summarize
`BepInEx/config/gear-trials.csv`. The [community-derived lineups](docs/build-benchmarks.md)
hold talents and shifts fixed between equipment variants at each checkpoint.
Level 42 uses 43 prerequisite-checked nodes and a selected ultimate.
Starting with 0.64.65, the level-42 stat and combat fixtures also feed
three native meals to each trained monster, including rival builds.
Support priorities use health, mana and damage (which also scales healing
and shielding). Crit-damage priorities use two crit-damage meals and one
damage meal. Other seats use health and two damage meals. Each category
uses the highest positive amount in the installed food catalog, breaking
ties by ID. These are representative endgame choices, not a search for
the best possible diet. No player inventory is consumed. Wild enemies
keep their native setup. Compare meals in the trials CSV and battle log;
pre-food snapshots are different inputs, not evidence of balance drift.
Earlier snapshots use compact fixtures; don't compare level 38 to 42
as a gear-only change. Each
slot compares ordinary gear with the first randomized
roll of the same family and a choice from five rolls. The chooser uses
the same profile and roll priorities as the paired combat trials below.
Seeds are offset by 1,000 per lineup slot.
Both trial types default to the Mountain Path regional set pool. The report
estimates how much of a neutral 1,000-point physical or magical hit gets
through, averaged across seeds. This separates mitigation from HP.
The CSV records native armor reduction, combined reduction before typed
defense, and both typed ratings. These estimates exclude buffs, shields,
bypass, elemental matchups and damage-over-time effects.
There are 3,825 measurements. Poison and Charge use seven checkpoints.
The other thirteen teams are endgame-only comparisons. Each lineup uses three
seeds, four main gear choices and the applicable extra controls below.

| Test level | Assumed progress | Native upgrade | Campaign gear |
|---|---|---|---|
| 1 | Starting gear | +0 | Common |
| 10 | Before a Rare region | +1 | Magic |
| 20 | Woods or Palace explored | +2 | Rare |
| 30 | Before entering Underworld | +4 | Rare |
| 35 | Exploring Underworld | +4 | Epic |
| 38 | After Underworld, before Tower | +5 | Epic |
| 42 | Tower farming | +5 | Legendary |

These are test scenarios, not automatic unlock levels. The
[wild encounter table](https://monstersanctuary.wiki.gg/wiki/Level)
describes enemy minima, not expected party levels. The self-test logs
normal encounter metadata by region under `[Trials] Wild floors`.
In this installation all 16 normal Underworld entries have a minimum
of 30 and all 11 Tower entries have a minimum of 35. Ancient Woods
has 19 entries at 9, one at 11 and three at 20, so visiting it early
can unlock Rare before the level 20 test. No test threshold changes loot.

At level 30 an extra `vanilla3` control measures the same families at +3
alongside the +4 control, to distinguish a crafting tier jump from a
change in randomized equipment strength.
The `campaign` benchmark models a well-equipped player. It uses the
first Common roll at 1, then picks per slot from five same-quality
candidates. This tests matching stats, not acquisition time. The
five candidates represent a choice of builds, not five ordinary drops.
At 42 five extra controls each use one unselected roll per slot at one
fixed quality, from Common through Legendary. None force gems or enchants.
Two further level 42 controls reuse the campaign items. `tempered`
raises eligible rolls to 115% while leaving fixed damage reduction alone.
`crafted` adds a gem and an enchantment per piece: mana regeneration
and health for Fungi, health and mana regeneration for Troll, health
and shielding for Targoat, crit chance and healing for Caraglow, and
crit chance and crit damage for Brutus. This models postgame stats,
not the time or material cost of crafting. Powers and sets stay fixed.
Run `scripts/test-balance-trials.ps1 -CraftCoverage` to count level-42
equipment samples per preset. A finished Legendary has every temperable
roll at 115%, a gem and an enchant. This is a prerequisite for maximum
potential testing, not proof of optimal family, affixes, set, power or
rotation. The current `crafted` preset is a fixed-family control.
Do not tune postgame encounters from the unaugmented tank trials.

Use `-Variants peak,peakguard` and a fixed `-RivalVariant peak` with
`test-paired-battles.ps1` for finished gear on both sides. Compare the
two captures with `compare-battles.ps1 -TankTarget` and `-Actors`.
`peak` favors the rotation's attack or support priorities; `peakguard`
uses defensive rolls, Frozen Guardian and survival powers. Both wear a
four-piece set. For a third comparison use `-Variants peak,peakguard,peakhybrid`
in the paired runner. The hybrid keeps the primary weapon stat, combines
Dawnkeeper (healers) or Frozen Guardian with Eternal Flame (Blighted King
for non-crit builds), and retains damage alongside support or durability.
The two pairs give two passive bonuses instead of a four-piece effect.
`-TankTarget` reports healing and shielding differences over the same
complete rounds; hybrid target flags stay blank because the tank thresholds
do not apply. Add `-IncludeHybrid` to the repeated series to test all three.

None of these use the artificial damage penalty or HP multiplier. All use
legal families from the reward pool, four distinct standard powers,
maximum rolls, gems and enchants. The fixtures model the resulting gear,
not the materials or farming required. They are hand-built candidates,
not a proof of optimality. Gear seeds repeat the same planned choices;
vary the battle seed and opponent to measure combat variance.
`scripts/test-balance-trials.ps1 -PeakCoverage` checks that all three
gear seeds produce identical planned equipment and stats for each seat.
It reports guard and hybrid physical and magical EHP changes relative
to the role-focused team once per lineup. It does not
credit dodge, conditional defenses, revives or actual combat outcomes.

For repeated fights use `scripts/test-peak-series.ps1 -Team slime -Rival critical -BattleSeeds 137,5731 -Practice $practiceId -VerifyOnly`.
Supply an existing disposable practice capture ID. Review the plan before
removing `-VerifyOnly`. The two loadouts per seed (three with `-IncludeHybrid`)
share one Unity process across all requested seeds. `-RivalVariant peakhybrid` independently
selects a hybrid opponent. The runner checks the installed build against
the latest passing native measurements before launching. Later seeds
reuse the original input bundle. To resume, replace `-Practice` with
`-ResumeFrom` and the completed capture IDs for the requested seeds.

### Repeatable balance checks

Find published runs with `./scripts/list-battles.ps1`. Use `-IncludeStaged`
only for diagnostics: it includes failed and unpublished captures. Add `-Details` for capture
folder names, or filter by `-Team poison` or `-Version v0.64.76`. The inventory
reads local results from `BepInEx/config/menu-review/story-*/result.csv`.
Completion markers are not balance certification: never pool different
builds, policies, rule sets, or experimental probes for a win rate.

See [practice tactics](docs/practice-tactics.md) for native Keeper rosters
and first-turn analysis, [scenarios](scripts/balance-scenarios.ps1) for
planned grids, and [trial profiles](scripts/trial-profiles.ps1) for team seats.
The [regression runner](scripts/balance-regression.ps1) schedules and compares
panels; [test-paired-battles](scripts/test-paired-battles.ps1) drives individual
game launches. [Offline tests](scripts/test-offline.ps1) exercise the reports
without playing any fights.

`scripts/balance-regression.ps1` previews by default. Choose `charge-poison`
(three Charge outfits against one Poison build), `mixed-duels` (all pairings)
or `wild-endgame` (three regions). Rival tests swap scripted and AI seats
on each seed. Wild seeds select the encounter as well as battle RNG, so
compare teams within the same room and seed. These are not online PvP tests.

`-Scenario shift-controls` compares four teams against the same Poison
opponent in both directions. `plaincrit` keeps Thanatos and Dracomer Light,
but leaves Blade Widow unshifted. `plainage` leaves Rocky, Vertraag and
Mega Rock unshifted. Their references are `critical` and `age`. The game
calls unshifted `EShift.Normal`; these slots learn neither shift passive.
The controls deliberately share gear, talents and decision rules. They
measure the cost of forgoing a shift, not the best possible build using
unshifted-exclusive gear. Treat each pair as variants of one roster when
assessing diversity. Peak gear seeds are repeatability checks, not three
independent rolls; vary battle seeds to measure combat variance.

```powershell
$case = @{ Scenario='charge-poison'; Panel='Wide'; GearSeed=5731 }
./scripts/balance-regression.ps1 @case
# Only launch with a disposable practice ID. Keep the returned IDs locally.
$plan = ./scripts/balance-regression.ps1 @case -Practice $practiceId -Launch
$ids = @($plan.capture | Where-Object { $_ })
# Only if an explicit -Limit left pending fights:
$plan = ./scripts/balance-regression.ps1 @case -Runs $ids -Launch
$ids = @($plan.capture | Where-Object { $_ })
# Only for a complete panel:
./scripts/balance-regression.ps1 @case -Runs $ids -Summary
./scripts/balance-regression.ps1 @case -Runs $ids -Snapshot | ConvertTo-Csv
./scripts/balance-regression.ps1 @case -Runs $ids -Check -FailOnChange
```

Smoke (1), Panel (8) and Wide (32 battle seeds) are nested. Reuse completed
IDs when expanding on the same build. Repeat separately for gear seeds
137, 5731 and 12007; do not pool gear effects with combat variance.
Wide Charge vs Poison costs 192 fights per gear seed. Look at sweeps,
side splits and unanswered wins before drawing conclusions from average
damage. The two sides of a single seed are paired, not independent samples.

For reproducible playback across different local settings, pass
`-FastPractice` when launching or resuming a grid. This pins the native
speed multiplier to 3 in the disposable benchmark only. It doesn't raise
the 20 FPS cap or change saved options. No throughput gain is guaranteed.
Keep playback modes separate within a panel. Use
`./scripts/compare-practice-speed.ps1 -Reference $normalId -Replay $fastId`
to check ordered combat events, result totals and approximate elapsed time
between creation and final write of each steps log. Startup is excluded.
This diagnostic does not replace full same-build validation.

Use `./scripts/balance-regression.ps1 -Scenario aging-poison -Panel Smoke -Checkpoint aging-run1 -Matrix | Format-Table`
for row-team wins and losses against each column. Partial checkpoints work:
only completed reciprocal pairs count, and each side assignment counts once.
A dash means no paired results yet, x means self. Use `-Scenario roster-duels`
for one finished build per profile (272 fights per seed). Keep `-Limit` small;
the matrix does not launch the game. Summary, snapshot and regression checks
still require the entire requested schedule.

Replace `-Matrix` with `-Openings` for one row per scripted opener and AI
defender. The `slime-critical` scenario isolates this pairing across seeds.
`zeroResponders` counts battles with no recorded defending actor in round one;
`noReplyWins` requires a scripted victory without any opposing move all fight.
`fallBeforeReply` counts battles with an enemy reaching zero HP before its
team's first move. `fullHpFalls` counts individual full-to-zero HP events
in the opening round. Changing sides also changes the AI's action choices;
these results cannot isolate initiative alone.
Add `-ByMove` to `-Openings` to group by both round-one move sequences.
The [decision audit](docs/practice-tactics.md) compares these choices
with player guides and describes the optional `-Tactical` rival policy.
The number before a move is the zero-based party slot. The rounds and
seed lists correspond in order. A missing reply refers to round one only.

For matched gear swaps, inspect `pressureWindows` on each `GearSwap` summary.
Each side and seed gets its own comparison of HP plus shield removed,
including the periodic portion separately. Exclude both terminal rounds
by stopping before the shorter fight ends. No window is reported for a
first-round finish or missing shield telemetry. This measures whole-team
pressure, not the intrinsic damage multiplier on an individual attack.

For longer grids add `-Checkpoint aging-run1` to the first launch.
On subsequent calls use the same case and checkpoint without `-Practice`
or `-Runs`. Omit `-Launch` to preview remaining fights, or pass `-Summary`
or `-Check` after completion. The local journal under
`BepInEx/config/menu-review` stores capture IDs, not saves. Each resumed
capture is validated again. Use a new name after switching plugin builds,
practice sources or scenarios. Do not run two writers on one journal.

Single-process tester (0.64.78+). Preview the combined, deduplicated schedule
with `./scripts/run-battle-suite.ps1 -Suite all -AllCases`. Add `-Seeds 2` for
two seed passes, or replace `-AllCases` with `-Cases 4` for a short test.
Only `-Launch -Practice $practiceId` starts the game. A direct reciprocal pair:

```powershell
$pair = ./scripts/test-paired-battles.ps1 -Team poison -Variants peak -Rival plainage -RivalVariant peakhybrid -Seed 5731 -BattleSeed 137 -Practice $practiceId -ReturnLeg
./scripts/compare-battles.ps1 -Runs $pair.capture,$pair.returnCapture -Matchups
```

All queued fights share one muted process. The grid's old `-SharedLaunch`
switch is redundant. Each fight reloads an isolated save through the title
screen following a victory or defeat. A timeout, failed reset, unexpected
process ID or missing result aborts the queue. There is no restart fallback.
The runner stages all save copies up front, so check disk space before
selecting a large panel. Verify a short mixed run in-game before long tests.

For legacy two-leg captures only, compare against standalone references:

```powershell
./scripts/compare-shared-pair.ps1 -First $firstId -Reverse $reverseId -ReturnCapture $pair.returnCapture
```

Check both rows. A matching outcome alone is insufficient: `matched`
also requires matching setup scaling, decision damage and recorded events.
These replays are controls, not extra seeds. Setup time includes Steam
confirmation for fresh launches, so do not equate it with CPU time.

For a stalled battle, inspect `unity.log` in the first capture's directory.
It covers both fights. Check the first exception before the timeout: a
failed action callback can leave the menu waiting for an animation that
never starts. The runner rejects logs with unhandled exception headers.

For each fixed matchup, `scriptFlipPct` is the percentage of distinct
seed pairs with different winners while the named build is scripted.
`aiFlipPct` measures it defending under AI control. A blank means fewer
than two seeds, different rooms or an unavailable side. These are descriptive differences,
not independent trials or probabilities of a balance change. Scripted
round counts show the minimum, median and maximum. Wild comparisons
group by actual opponent lineup and room, not just region.

Use representative strategies, not every combination. Choose shifts, talents,
gear and augments that serve the build. Peak fixtures model the finished
item, not the cost or sequence of crafting it. Check what actually happens
with `./scripts/compare-battles.ps1 -Runs $ids -Mechanics`. Each side shows
the highest stacks sampled on living monsters before scripted decisions,
periodic HP damage taken by source, shield absorption, and moves started
before its first zero-HP event (including a move in progress). Zero HP
need not be permanent. Blank move counts mean no fall or no wild AI trace;
critical hits are only recorded for the scripted side. Effects between
samples may not appear.

Smoke references exist for `aging-poison` (fed, 0.64.65) and
`charge-poison` (pre-food, 0.64.62), gear seed 5731. The former isolates
the Aging pair from `shift-controls`; inspect `ShiftSwap` rows for
response counts, first zero HP and shields by side. Review snapshot
output before saving it as `scripts/balance-baselines/<Scenario>-<Panel>-<GearSeed>.csv`
or pass a reviewed CSV with `-Baseline`. Never replace it automatically.
Collect fresh captures after changing builds. Check compares exact outcomes
and combat metrics; input changes need separate review. A flag is not an
automatic balance failure. Keep raw logs, save data and capture IDs local.

Add matchups to `scripts/balance-scenarios.ps1`. For a new trio define
the builds in `BalanceTrials.cs`, training in `TrialTalents.cs` and three
ordered expectations in `scripts/trial-profiles.ps1`. Check the rotation,
run `test-offline.ps1 -IncludeTrialProfiles`, then refresh the in-game
trial measurements before taking a new baseline.

Schedule a level-42 comparison with `test-matchup-grid.ps1`. The default
is a preview. This example schedules six rival battles per seed, pairing
each team with each other team in both directions. Add
`-Regions Underworld,AbandonedTower` instead for a wild PvE panel.

```powershell
$panel = @{ Builds='charge/peak','slime/peakguard','poison/peakhybrid'; BattleSeeds=137,5731 }
./scripts/test-matchup-grid.ps1 @panel
# After a passing native self-test, use a completed disposable practice ID:
$plan = ./scripts/test-matchup-grid.ps1 @panel -Practice $practiceId -Launch
$ids = @($plan | Where-Object capture | ForEach-Object capture)
# Repeat the following two lines until all rows have captures.
$plan = ./scripts/test-matchup-grid.ps1 @panel -ResumeFrom $ids -Launch
$ids = @($plan | Where-Object capture | ForEach-Object capture)
```

Each grid launch runs all remaining fights unless explicitly bounded with
`-Limit`. Only fully verified queues can contribute checkpoint IDs. Keep
wild and rival panels separate for grid comparisons.

To check matchup diversity without launching, pass completed capture IDs to
`./scripts/compare-battles.ps1 -Runs $ids -Matchups`. Use one source save,
gear seed and ruleset per report, with finished Peak, Peakguard or Peakhybrid
loadouts. Use `Where-Object kind -eq Matchup` for individual results, or
filter on Rival or Encounter for summaries. Filter on GearSwap to ask
whether changing equipment on the same roster changed who won. Include
two or three outfits on that roster and a common external opponent.
Each pair reports wins kept, losses kept, and wins gained or lost from
baseline to replacement. For example, `+137/script,-137/ai` means the
new outfit turned a defeat into a victory when scripted, but lost a
previous win when controlled by the AI. No net change in wins does not
mean no change in matchups. Check `excludedSeeds` for missing comparisons;
zero matched games means no evidence. Same-roster duels don't count as
external opposition.

- Offline rivals: include each battle and its side swap (see
  `reverse-match.ps1`). A split means each build won once. Read script
  and AI wins separately: swapping also changes who controls a team.
  On Matchup rows, `scriptWonBoth` and `aiWonBoth` divide the splits by
  which controller won both games. This cannot isolate initiative from AI
  decisions. `meanOwnResponders` and `meanOpposingResponders` count distinct
  defenders acting in round one, averaged over seeds when that side defends.
  Unanswered wins and losses require no logged defending action in the
  entire battle; a late response still counts. These fields are blank for PvE.
  `completeGrid` means every supplied build faced every other supplied
  build on the same seeds. It says nothing about untested teams. Each
  matchup appears from both perspectives; don't add both as new fights.
- Wild PvE: use captures from 0.64.61 onward with logged gear. Each
  room and exact enemy lineup is reported separately. Compare the same
  battle seeds across builds within each encounter. Three outfits on the
  same team count as one roster. A single win counts as an observed
  solution; check the per-build results for reliability. Across multiple
  encounters, WildSeries names an `onlyWinningTeam` only if the same
  roster was the sole winner everywhere against the same tested alternatives.

To reanalyze without launching, use `compare-battles.ps1 -Runs $ids -PeakSeries -Rounds 2`.
The report requires one Peak and one Peakguard fight per battle seed
(plus one Peakhybrid per seed if any hybrid captures are supplied),
with identical learned actions, original save, gear seed and finished
opponent. Wins and median duration include all fights. Combat averages
use a fixed number of full rounds (default one), excluding the entire seed
if any fight ended too soon. Check `measuredSeeds` and `excludedSeeds`
before interpreting these averages; a blank means no eligible seeds.
`openingFalls` counts all allied drops to zero HP in round one, including
multi-hit kills. `fullHpFalls` counts individual HP loss events from full
to zero across the fight. Neither counts unique monsters: a revived ally
can fall again. Compare `meanActions` with pressure when a knockout
changes how many actions the team can take.

Read each style against the role-focused `peak` build on the same battle
seed. `winsGainedVsPeak` and `winsLostVsPeak` count reversals separately,
even for fights too short for the damage window. `physicalGainPct` and
`magicalGainPct` compare starting team EHP. `pressureCostBySeed` reports
the percentage of enemy HP **and shield** damage given up over the shared
rounds: 30% means 30% less pressure, −20% means 20% more. The minimum
and maximum show the spread across seeds, not confidence limits.
`pressurePairs` omits short fights and seeds with zero baseline pressure.
Check the win reversals and action counts before attributing a pressure
change to damage per hit.

Choose **one** benchmark ruleset. `-Rival critical` tests a trained
offline team under `KeeperScaledRival`: 0.32× outgoing damage on all six
level-42 participants and, from 0.64.75, offline Keeper Infinity upkeep
starting in round 11. Both sides gain one stack per normal upkeep through
the game's own callback. Switch-ins do not earn another stack. The
underlying encounter still uses normal turn rules and either native AI
or the explicitly selected practice policy. This is not
a native Keeper duel or online PvP. Replace the rival option with
`-Region AbandonedTower` for `WildPvE`: a normal wild trio at level 42
without the practice multiplier. Each regional seed is reported separately
because it can change the room and opponents. Never pool these results
when tuning campaign encounters. Wild captures check the roster against
the stat trial but lack rival mode's item-by-item equipment trace.
For short fights, compare `firstRoundWins` with
`winsBeforeObservedEnemyTurn`. The latter requires a round-one win with
no observed enemy MonsterTurn phase. Passive effects and upkeep damage
can still occur. `openingEnemyFalls` counts enemy drops to zero HP, not
distinct kills. These opening metrics include partial rounds even when
there are no eligible complete rounds.
At 42 the campaign items are also rolled with four alternative loot
origins: Magma Chamber (Eternal Flame), Underworld (Blighted King),
Sun Palace (Dawnkeeper) and no regional preference. The normal Mountain
Path profile favors Frozen Guardian. A region biases the set selection,
not the chance to receive a set. The validator checks that only set
membership changes between matching items.
Three level 42 style controls select complete outfits from the same
five Legendary candidates per slot as campaign. They retain the best
available weapon profile for the role. Offense favors attacker damage
or the support monster's healing/shielding; defense favors durability;
balanced adds both scores. The heuristic considers roll strength, selected
set thresholds and relevant powers, counting each power only once. It
doesn't guarantee optimal play or simulate every conditional trigger.
Two sandbox-only trials mark two balanced pieces (`mixed`) or four
defensive pieces (`fortified`). Each adds 12% health and costs 9% hit
damage additively. The full trio at four marks each also targets 64%
of normal poison, burn and congeal multipliers. No player equipment is
changed. Run `-Variants offense,mixed,fortified` for this experiment.
Compare `guard8`, `guard9` or `guard10` against unmarked defense with
`-Variants offense,defense,guard9` or as the rival variant. These use
the same defensive equipment and damage cost but add 8%, 9% or 10% HP
per piece. `test-balance-trials.ps1 -TankCoverage` reads each rate
from the in-game self-test. For each seed, `meanMissPoints` uses the larger distance of
the two EHP gains outside 90–100%, then averages over seeds. Below and
above counts can overlap if the two gains miss in opposite directions.
Use `-DefenseTradeoffs` instead to inspect individual wearers before
marking. Positive deltas favor defense over the named reference outfit.
`floorDelta` compares the smaller of the two EHP values for each outfit.

`bulwark` tests the defense, balanced and offense outfits with the
wearer's actual stats. It keeps the outfit with the highest lower EHP,
breaking ties on the higher EHP. With that weapon fixed, it tries each
accessory candidate in slot order, keeping improvements. This takes at
most 15 stat checks per wearer, not an exhaustive search. It ignores
dodge, revives and conditional effects not reflected in neutral EHP.
`bastion` uses that same outfit with four 12% marks. Compare using
`-Variants offense,bulwark,bastion` and `compare-battles.ps1 -TankTarget`.
`costVsBulwarkPct` measures damage lost against the same unmarked items.
The CSV includes neutral physical and magical effective HP and one
column per item: family, rarity, modifiers with roll basis points,
implicit, set, power, Echo ID, gem and enchant separated by colons. Native controls
show the family and `native`.
These are controlled comparisons, not team win rates or a claim that
every monster, skill or item is obtainable at those levels. Actual
rarity unlocks still depend on exploration. Combat trials use level 42.
Tome is a Misc accessory. New rolls favor Mana and Mana Regeneration;
this does not rewrite existing items.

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

In New Game Plus (0.46.0), keeping Randomized Gear on preserves your stash,
named loadouts, forge supplies and rolls. Shops refill and Keeper milestones
start over. If enabling Relics of Chaos makes a carried item incompatible
with its wearer, it returns to the bag after the new roster is set up.
It keeps its Echo, lock and favourite status. If you turn off only Relics
of Chaos, you can still reforge the item after the campaign. Its Echo stays
inactive until you enable Relics again in a later New Game Plus.
With Randomized Gear off, stashed gear returns to the bag and generated
items become their base equipment, including any family chosen by reforging.
Duplicate copies stack. Upgrade tokens and mod-only bonuses do not transfer.

Monster Army (0.47.0): each fixed strength milestone adds one party-level
piece at the current campaign rarity cap. Repeatable milestones don't grant
the bonus. Equipment rewards from donations roll like reward boxes. The
donated monster's own equipment returns without a reroll.

Monster Farm (0.48.0): after the final tower event, each ten-win level-cap
restock delivers one Scrap per resident (up to three), plus one Arcane
material for a full crew of three or more. Check the Basic journal's Farm
entry for the next delivery. Level-ups, moving monsters and starting New
Game Plus never trigger a delivery. Residents keep their equipment.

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

## Named equipment loadouts

From Weapons or Accessories, choose **Sort → Loadouts**, select an active
monster, then **Save current**. Give the build a unique name. Each save
holds up to 12 builds. Equip at least one piece and use only randomized
gear. Empty slots are saved too.

Select a monster and a saved build to preview the slots. **Apply** appears
only when the entire swap is possible. Missing items, gear on other
monsters, incompatible Echoes and unavailable extra slots block the swap.
Select a slot to inspect rolls and effects for the saved item or the
piece it would replace. Inspecting a slot never applies the build.
Choose **Selected: Loadouts** on an in-use piece to find its wearer.
For reserved gear in the bag, choose **Loadouts** directly on the item.
The number before each build name is the saved slot, including empty
slots in the numbering. Longer lists are split into pages of five.
When a swap changes set bonuses, Legendary powers or active Relic
Echoes, **Inspect effects** lists the changes five at a time. Select
a set to see each tier gained or lost, or a power or Echo to read its
description. Keeping one copy of a duplicate Legendary power retains
the effect. Echo counts show the net change in copies, not a guarantee
that every bonus stacks. The preview is hidden for unavailable builds.
If the wearer, rolls or effects no longer match the preview, reopen the
build before applying it. If an inventory step fails, the mod restores
the equipment slots, bag rows, HP and mana from before the swap.

**Equipped gear → Selected** compares the current outfit with the saved
one, showing only changed contributions. Attack, Magic, flat HP, flat Mana,
flat Mana Regen and critical bonuses use the wearer's equipment multipliers
and round each slot separately. Critical bonuses include Eternal Flame.
Percentage rows for HP, Mana and Mana Regen show gear multipliers separately
from flat points (100% is neutral). They include Frozen Guardian, Blighted
King, Dawnkeeper and one copy of Unbroken. General Damage combines item multipliers.
Physical and magical defense show the reduction from each rating alone
(up to 20%). Healing and shielding show separate outgoing and received
multipliers, with 100% meaning no change from gear. Outgoing values include
two-piece Dawnkeeper, three-piece Frozen Guardian and one copy of Second
Wind. Conditional set bonuses such as healing a shielded ally are excluded.
The comparison also shows damage reduction, dodge, debuff and crit
resistance, buff strength, damage over time, first-hit damage, non-critical
damage and lifesteal. First-hit and non-critical bonuses apply only on
qualifying hits. Lifesteal shows the combined share before individual
heals are modified and rounded. Damage reduction excludes armor, buffs
and the final combat cap; damage over time excludes other party members.
These are gear contributions, not final combat totals. Check
**Inspect effects** separately for set thresholds, powers and Echoes.
Unequip ordinary gear manually first. Applying returns displaced pieces
to the bag and doesn't change skills. Under **Manage**, **Overwrite**
replaces a build with the selected monster's equipment. **Delete** forgets
the build, not its gear. All three confirmations start on **Cancel**.
Referenced items are protected from sale, salvage, storage and automatic
fallback selection until no loadout uses them.

## Equipment stash

Select an unequipped weapon or accessory in Inventory and choose **Store**.
Unpin comparison items first. Gear reserved by a saved team cannot be
stored. Locked and favourite pieces keep both markings.
The stash changes an item's location only after checking that the game
moved exactly one copy. If the inventory operation fails mid-transfer,
the mod restores both equipment lists and leaves the stash flag unchanged.

Open **Sort → Stash** in either equipment category to see both types,
highest rarity and then highest level first. **Filter gear** searches both
categories using the same options as the bag. For example, choose an
equipment set, then narrow by rarity or a specific modifier. **All** clears
the current stash search. Inspecting an item keeps the filters and page;
reopening the stash starts fresh. Bag filters are separate.
Select a piece to inspect
its rolls or effects, or choose **Withdraw** to put it back in the bag.
Stored pieces count in the collection but aren't available for sale,
salvage or automatic equipping. Storage belongs to the save's gear file;
always back it up with the matching story file.

## Keeper duel milestones

The first story Keeper victory at each unlocked rarity cap grants one
encounter-level item at that rarity, directly to your bag. Check **Gear
guide → Champions → Keeper** for the four milestones. A win at Epic
doesn't grant skipped Magic or Rare prizes. Challenges, retreats and online
matches don't count. Legendary prizes draw from the ordinary power pool.
Older saves start with no milestones claimed; past wins aren't retroactive.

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
carries its loot sequence. Version 0.43.0 writes `RGM15` gear files for
both seeded and unseeded runs. It stores Keeper milestones, hunting progress, the restock counter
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

At a merchant, choose **Sell**, highlight randomized gear and use **Interact**
for **Bulk sell**. Pick one rarity (Common, Magic or Rare) across both weapons
and accessories. Select a piece to inspect its rolls or choose **Keep this
item**. Only checked rows are sold. Use **Include in sale** to put an item
back. Choices last for this review only, including when you cycle through
pages. The final page offers confirmation if at least one piece is checked.
The excluded count covers bag entries of that rarity that won't be sold.
Favourites, locks, pinned gear, worn items and saved-team pieces are protected.
The final prompt defaults to Cancel. Each item pays the same gold as a single
sale. A changed selection or insufficient room for the gold cancels the batch.
For single and bulk sales of randomized gear, the merchant pays only after
the selected items leave the bag. If removal fails or changes unrelated
rows, the mod restores the equipment lists, comparison pin and gold.
Reopen the sale to try again; a failed confirmation cannot be reused.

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

For optional **Drop notices**, use the same editor, select **Drop notices**,
enable the first row, then choose a minimum rarity and whether to show
only favourites. **Can equip** toggles the wearer hint for drops and
merchant inspection. Return and choose
**Apply to all saves**. Notifications work even with auto-favourites off.
These settings affect only the extra notice, never the reward or its popup.

Notices wait for exploration and show for three seconds each, keeping
the latest 12 pending drops. A monster name and slot number indicate an
empty slot or a raw gear improvement (`+`) with no lower stat or change
of power or Echo. A hint never suggests removing a set piece for a
different set. A matching drop can replace non-set gear with equal stats
if it unlocks a bonus. The hint favors the highest newly unlocked tier
across your active monsters and shows the effect. Ties follow party order.
For a given monster, a compatible open slot takes priority over replacing
gear. Flat stats and critical bonuses use the wearer's equipment multipliers
and slot rounding, so a gain that rounds away in the offhand doesn't earn
a plus on its own.
This isn't a combat forecast. Compare the item
before equipping it. Gear sold or salvaged before display is skipped.

At the merchant, use **Interact** to inspect rolls before buying, even if
you cannot afford the offer. With **Can equip** enabled, the rolls page
also suggests a monster and slot when there is room. For example, a set
name followed by **(2)** means the swap unlocks its two-piece bonus.
Read the set details for the effect. This hint works with drop notices
turned off; no suggestion does not mean the item is unusable.

Alternatively, edit the `[Loot]` section of
`BepInEx/config/com.adyem.monstersanctuary.randomizedgear.cfg` between sessions.
The feature is off by default. For example:

```ini
[Loot]
DropNotices = false
NoticeRarity = Rare
NoticeFavouritesOnly = false
NoticeWearer = true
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
selected. Hybrid weapons show both attack values. Gem and enchantment
rows identify the source of bonuses already included in the totals.
Health, Mana and Mana Regen use the item's individually rounded values.
General Damage, healing, shielding, dodge and damage reduction include active Echo
adjustments, including negative values. Choose **Inspect effects** and
then **Pinned** or **Selected** for set bonuses, Legendary abilities,
Echo restrictions and eligible roster members. Only sides with effects
appear in that picker. For an equipped pin,
rows marked **~** estimate the wearer's stats after an eligible swap.
Crit Chance and Crit Damage use the same offhand rounding and Eternal
Flame thresholds as the skill forecast. These totals exclude enemy
resistance and skill-specific bonuses. The average damage view applies
the selected target's crit modifier and limits hit probability to 100%.
The Mana Regen estimate includes offhand rounding and three-piece
Dawnkeeper or Blighted King changes. It starts from the rounded stat,
so a swap can differ by one point. It doesn't predict mana spent on
skills, temporary combat effects or passive conversions.
Healing and shielding previews show the wearer's outgoing and incoming
multipliers separately. A value of 100% is the normal multiplier, not
100% extra. Outgoing estimates include active Echo stat bonuses,
Dawnkeeper, Frozen Guardian and one copy of Second Wind. These effects
keep full strength in the offhand. They do not predict triggered heals,
overhealing or shield caps.
For offhand swaps the **~ General Damage (50%)** row shows just that slot's
contribution. The ordinary item row still shows the full bonus.
**~ EHP** estimates how much physical or magical damage a full-health
wearer can take before and after the swap. It includes Defense, passive
damage reduction and capped typed mitigation. It assumes a neutral hit
without bypass, temporary buffs, shields or procs. Removing mitigation
at the cap may overstate the loss if other bonuses already reached it.

**Healing skill estimates (0.64.20)** — pin worn gear and compare a
replacement to see how much each eligible ally heal would restore per
recipient before overhealing. The `~ skill (Nx)` row totals all pulses
using the caster's projected Magic, Attack, max HP, max Mana and healing
multiplier. It assumes a neutral recipient and excludes combat triggers,
critical heals and target bonuses. Potions, conditional heals, caster-only
effects, multiple healing components and damage-dependent heals are omitted.
Unchanged estimates don't take up a row.

**Shield skill estimates (0.64.19)** — pin worn gear and compare a
compatible replacement. Changed ally shields appear as `~ skill (Nx)`
rows with total output per neutral recipient, rounded once per pulse.
The estimate includes the caster's projected stats and shield multiplier.
It excludes target bonuses, caps, combat buffs and triggered effects.
Skills that depend on the target's HP, caster-only shields, composite
shield actions and swaps that change native flat Defense are omitted.

**Base skill damage (0.50.0)** — pin worn gear and compare it with a
compatible replacement. Choose **Base skill damage** and another active
party member as a sparring target. Each row shows a learned attack's
total across its listed hits against that one target, pinned → selected.
The target never takes damage. The option requires an eligible target
and at least one supported attack.

The default view assumes no critical hits. Choose **Average damage** to
weight normal and critical hits by the displayed chance against that
target. The comparison includes the skill's critical damage bonus,
offhand rounding and Eternal Flame thresholds. Non-critical bonuses only
count toward normal hits. Conditional passive bonuses aren't simulated.

Both views are neutral estimates, not the combat preview. They
use Attack or Magic, the skill's hit count and scaling, first-hit and
non-critical equipment bonuses, defense bypass, area mitigation and
typed defense. The estimate replaces the worn item's damage bonus,
including half-strength offhand bonuses, and accounts for One Punch Fist
and Static Loop Echoes. It leaves out elemental matchups, live combat buffs,
combo, charges, extra hits, Legendary triggers and other Echo callbacks.
Gravity, shield bursts and attacks with multiple
damage components are omitted.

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

**Modifier** finds a stat whether it comes from a roll, the item's inherent
bonus, a socketed gem or an enchantment. For a particular source, open
**More filters → Modifier** and choose **roll**, **fixed**, **Gem** or
**Enchant**. Only sources present in the current selection are offered.
For example, choose **Gem → Show all** to find every socketed item, or
**Gem → Mana** to find a Mana gem to remove. Roll quality, auto-favourites
and merchant markers still use the rolled modifiers only.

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

**Hunting** lets you search by item name or random modifier. It lists only
hatched species with preferred equipment, using the same tables as wild
drops. For example, look up critical chance to find both Catzerker and
Blade Widow once hatched. **Hunting → Modifier** ranks species that favor
the chosen stat by the chance of rolling it on bonus gear per eligible
single-species victory. The estimate uses the area level, story cap, both
item pools and the number of rolls at each rarity. A weapon reserves its
first slot for its attack profile. Each later draw removes the rolled
modifier from the pool. Fixed traits don't count, and the preferred items
listed under a monster are examples, not required for the stat to roll.

**Hunting → Item name** ranks preferred species by the chance of the named
item per eligible single-species victory. The Rare+ figure is the chance
of that item **and** at least Rare quality, using the current story cap and
estimated area level. The modifier shown is a preference, not guaranteed
or included in either percentage. For example, each of Catzerker's two
preferred items gets 3.75% per victory from the preferred pool plus its
share of the unrestricted 2.5%. Other species can still drop these items
through unrestricted rolls. Ordinary battle rewards aren't counted.

**Hunting → Item name + Modifier** lets you select a specific base item
and one legal random modifier, then ranks all hatched species by the chance
of both on the same bonus drop. For example, look up Katana with Crit Chance.
The calculation uses the species' preference when rolling that exact item,
including on unrestricted drops. It does not count fixed traits. A species
without preferred gear uses the whole item pool. Select a result to review
the estimated area level. Back returns to the previous selection page.

**Hunting → Weapon odds** ranks hatched species for physical, magical or
hybrid weapons. Each percentage is the chance of that profile from the
bonus drop per eligible victory against just that species, including
fights that award no gear. It accounts for accessories, the unrestricted
pool and both family and species preferences. In a mixed fight, average
the chances for the distinct species present. Two Catzerkers and one
Frosty count as one species each. The 70% in the hybrid label describes
stat strength, not drop probability. Browsing never advances the loot seed.

**Hunting → Set odds** estimates the chance per eligible wild victory of
getting each set through the extra hunt drop alone. The detail page
breaks the current area's total down by unlocked rarity and compares it
with favored areas at the same estimated item level. The actual encounter
level can differ. The estimate excludes ordinary rewards, chests and
other bonus sources. It does not depend on hatching a particular species.

Select a set to check its odds, inspect its effects or find pieces you
already own. The effects page shows your best count on a single monster.
Bonuses unlock at two, three and four matching pieces on that monster;
pieces split across teammates do not add together. Open an owned piece to
see its rarity, item level and location (wearer, inventory or stash).
Leaving a favored region does not turn off the bonuses.

For example, at item level 42 with Legendary unlocked, 2% of rolls are
Legendary. A Legendary has a 40% chance to carry a set. In Abandoned
Tower, two thirds of set rolls favor Eternal Flame. Including the 10%
hunt trigger gives about 0.053% per eligible win for a Legendary Eternal
Flame bonus item. A non-local set there has one sixth of those odds.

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
the score. A matching Legendary power qualifies a spare and earns bonus
points only if the monster isn't already wearing that power. A duplicate
can still qualify through other matches. An active Echo match carries
the same weight as restoring a missing power. The search excludes locked, favourited, pinned and worn pieces,
ambiguous stacks and items requested by **any** saved team. This protection
applies to substitutes, not to the team's own exact requests.
For either kind of randomized item taken from the bag, the mod checks
that one unique, unstacked copy left the right category and other rows
remained unchanged. An interrupted removal restores both bag lists for
that transfer. This does not undo earlier successful swaps in the team.

The fallback favours bonuses for learned healing, shielding, buffing and
damage actions. Since 0.64.22, compatible spares also get a smaller
preference for stats that increase a learned heal or shield. This checks
the skill's caster scaling, not target HP. For example, mana and mana %
can help a mana-based shield, while typed mitigation doesn't increase
the Defense used by a shield. Multiple scaling stats don't stack that
preference. All damage components of a learned action count. Hybrid weapons
get the attack preference when both damage types are learned, or the smaller
support preference when a heal or shield uses a stat not covered by the
monster's attacks. Neither preference bypasses the weapon profile check.
Potions are ignored. A learned physical or magical attack makes General Damage
useful on either slot. It doesn't qualify an unrelated accessory or replace
the required weapon profile. A piece that activates a two-, three- or four-piece set
bonus can beat a higher-level spare. When completing a set, the optimizer
gives extra weight to an attacker that can directly apply the corresponding
Burn, Chill or Poison, or a Dawnkeeper wearer that can both shield and heal.
Random debuffs and passive triggers don't count toward that extra preference.
Teammates can still enable the bonus in battle. A guaranteed debuff-resistance passive
means debuff resistance alone won't qualify a replacement accessory.
When scores tie, the team prefers stronger rolls on useful stats, including
matching inherent bonuses and enchantments. A tie after that goes to the
lower item ID. Socketed gear stays protected from automatic substitution.
Check the resulting loadout: the game saves the team after loading.

## Blacksmith forge

Select generated gear at the blacksmith and choose **Forge / salvage**.
If a piece belongs to a named build, **Loadouts (N)** on the initial menu
shows how many builds reference it. Select it to see their names and slot
numbers without paying or changing the item. These builds share one piece:
rerolling or changing its set affects every build that uses it.
Raising rarity, rerolling everything and replacing one modifier each show
the price before spending anything. The initial selection is Cancel. If
the item's rank, reroll count, roll strengths or quoted price change while
the prompt is open, reopen the item to review it again.
Only the current smith popup can accept a choice, and only once.
Cancelling and reopening the same recipe invalidates the first confirmation
even if the item and price are identical.
For these three operations the smith checks the gold and each ingredient
deduction before rolling. A failed payment restores the affected inventory
lists, including upgrade tokens. If applying the roll fails, the smith
also restores the previous modifiers and seeded crafting position.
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
The blacksmith lists eligible items four at a time. Select a row to
toggle it: `[x]` means salvage, `[ ]` means keep. The count, scrap payout
and exclusions update immediately. Next cycles through the pages without
resetting your choices. The last page offers a separate confirmation
only when something is selected. Cancel leaves both bags unchanged.
If a quoted piece changes before you confirm, reopen the blacksmith menu
for a fresh quote. The forge skips ambiguous duplicate inventory entries
and checks that the full batch payout fits before removing any gear.

**Battle batch rules (0.45.0)** — open **Inventory → Sort gear → Auto
favourites → Bulk salvage**. Enable the first row, choose the highest
rarity to include (Common, Magic or Rare), and set the best-roll cutoff.
Return and choose **Apply to all saves**. Alternatively, set `BattleBatch`,
`SalvageThrough` and `KeepRollPercent` under `[Loot]`. The defaults are
`false`, `Common` and `105`. Auto-favourites and notices need not be enabled.

Only newly awarded battle gear with every roll **below** the cutoff is
preselected. Set pieces, fixed damage reduction, starred, pinned, locked,
worn and reserved gear are excluded. Review the item count, total scrap
and excluded count. Select a drop to see its stats, then **Keep this item**
to uncheck it or **Include in salvage** to restore it. Next cycles pages
without losing your choices. **Keep all** is the default. Only checked
items count toward the scrap payout, and the final page offers a separate
confirmation only if at least one is checked. A changed offer cancels
the batch before any gear is removed.
This option takes precedence over single-item battle salvage.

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
- **Reforge** unlocks after the final Abandoned Tower event. Choose a new
  family of the same equipment type at the forge for 20 scrap, 2 Arcane
  Essence and 1 Legendary Essence. The preview shows the old and new fixed
  bonus and the resulting stats. The name, icon and future roll preferences
  follow the new family. Existing roll percentages, item level, rarity, set,
  power, Echo and loadout references stay intact. Older gear without a fixed
  bonus starts using the normal fixed-bonus stat budget when reforged.
- **Gem** (after the final Tower event): an Epic or Legendary piece can
  hold one gem. Choose health, mana, mana regeneration, critical chance,
  physical defense or magical defense. The bonus is 15% of a standard
  roll at that item's level. The forge uses a loose gem first, otherwise
  making one costs 15 scrap and 2 Arcane Essence. Choose None to remove
  it for free. Removing or replacing returns the previous gem to this
  save's forge. Remove it before selling or destroying the item.
- **Disenchant** (postgame): sacrifice one unprotected Rare or better
  spare to store one chosen utility modifier. This destroys the donor
  without salvage or Legendary power extraction. Weapon-only stats, flat
  damage reduction and previously applied enchantments can't be recovered.
  If the game reports a removal error or leaves a partial inventory change,
  the forge restores the equipment rows and quantities instead of granting
  the modifier. This handles in-session errors, not a game crash.
- **Enchant** (postgame): spend one stored modifier, 10 scrap and 1 Arcane
  Essence to add 10% of a standard roll at the recipient's level to an Epic
  or Legendary piece. Donor roll quality doesn't transfer. Each piece
  has one enchantment; replacing it consumes the old one.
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
- Chest gear uses the area's level and rolls between 95% and 115%.
  A multi-piece chest generates a separate item for each copy. The popup
  shows the first piece. Reward boxes use the highest roster level and
  roll between 90% and 115%, with equal weights for all four sets wherever
  you open the box. These ranges affect scalable modifiers only. Rarity
  gates, native box contents, eggs and guaranteed materials stay unchanged.
- Unequipping, swapping gear and switching or optimizing saved teams return
  owned equipment to inventory without generating a new item.
- Normal wild victories have a 10% chance of one extra piece of gear.
  The roll is separate from native rewards, crafting and shop stock. One
  species is chosen uniformly among distinct opponents. Three out of four
  selections use available preferred bases. The other rolls use the unrestricted equipment
  pool. The preferred modifier gets extra weight but must be legal for
  the slot. The usual regional set weights apply.
  As of 0.54.0 the original 18 species keep their individual preferences,
  such as Frosty's Scepter/Bracelet and shielding. Other species use
  their first listed non-empty monster type. For example, a Dragon
  favours Katana/Scepter and first-hit damage, while a Nature monster
  favours Harp/Vital Ring and healing. A second type doesn't add a
  second roll. The index describes preferences, not guaranteed spawns:
  only eligible normal fights can award this bonus. Unknown species
  without a matching type use the unrestricted pool. Existing items and
  merchant stock are unchanged; future seeded hunts can differ.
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
  closes without payment. Select the current offer to buy it. The merchant
  checks the gold or Arena coupon debit and the delivered bag row before
  marking an offer sold. An interrupted delivery restores the bag and payment
  and leaves the offer available. Resale uses the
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
set. Each other set gets one ninth. Vendors, reward boxes and unlisted areas have equal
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

**Weapon scaling (0.53.0)** — The local game reported median values of
35, 55, 85, 120, 170 and 240 for the stronger of Attack and Magic on
non-relic weapon families at base through +5. The strongest +5 measured
320. These are comparison points, not unlock levels.

| Item level | 1 | 8 | 16 | 24 | 32 | 42 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Base offense | 25 | 60 | 95 | 135 | 190 | 300 |
| Specialist with inherent trait, 100% roll | 22 | 54 | 86 | 122 | 171 | 270 |

Values interpolate between the listed levels. The family trait reserves
10% of the offensive roll. A level-42 hybrid at 100% with that trait gives
189 Attack and 189 Magic. Item level 1 is unchanged. Existing weapons
use the new curve when loaded, keeping the same level, profile and roll
quality. Older weapons without a trait use the full base value. Accessories
cannot roll any of the three offense profiles.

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
| General Damage | 1.5% | 5% | Weapons and accessories; physical and magical hits, including crits |
| Maximum Mana | 3% | 8% | Half strength in the offhand |
| Healing Received | 4% | 10% | Applies to incoming healing |
| Shield Received | 4% | 10% | Applies to incoming shields |
| Debuff Resistance | 2.5% | 7% | Reduces the remaining debuff probability |
| Crit Resistance | 1% | 3.5% | Subtracts percentage points from incoming crit chance |

General Damage uses the game's damage multiplier. Two +5% accessories give
10.25% more hit damage together. An offhand weapon contributes half its roll.
A Relic Echo's damage bonus adds to the roll on that same item. Healing and
periodic damage have separate modifiers. Flat Attack and Magic stay weapon-only.

Version 0.64.0 preserves existing saved rolls, but newly generated items can
differ for the same seed. Don't downgrade a save containing General Damage.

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
`MonsterSanctuaryMod.dll` to `BepInEx/plugins`. It checks for a running
game or pending Steam launch before copying and verifies the installed
file against the build. Use `-BuildOnly` to skip installation entirely.

If local PowerShell policy prevents scripts from running, build directly:

```powershell
dotnet build .\src\MonsterSanctuaryMod\MonsterSanctuaryMod.csproj --configuration Release
```

After launching the game, inspect `BepInEx/LogOutput.log`. Set
`VerboseLogging = true` in the generated BepInEx config only while diagnosing
item generation or save-load behavior.

## Offline regression batch

From the repository root, run `.\scripts\test-offline.ps1` after restoring
the project once. It builds without installing, runs the checks below plus
tank metrics and battle support sequentially, and checks that the Release
DLL stays unchanged. Add `-IncludeTrialProfiles` if you have the local
skill catalog from a game run. An offline pass is not a runtime pass.
To diagnose individual suites, use the commands below. The transfer test
uses temporary files.

```powershell
dotnet build src/MonsterSanctuaryMod/MonsterSanctuaryMod.csproj -c Release --no-restore
.\scripts\test-vendor.ps1
.\scripts\test-battle-salvage.ps1
.\scripts\test-bag-snapshot.ps1
.\scripts\test-powers.ps1
.\scripts\test-journal.ps1
.\scripts\test-gear-prices.ps1
.\scripts\test-gear-sets.ps1
.\scripts\test-gear-save.ps1
.\scripts\test-menu-evidence.ps1
.\scripts\test-steam-launch.ps1
```

The bag snapshot check uses temporary managed inventory rows from the
local game assembly to test rollback without touching saves. It verifies
row identity, order, quantity, variation and item references. It does not
run Unity inventory callbacks; those need the in-game interruption tests.

The gear set script checks slot rounding against the installed Unity math
library without starting Steam. It supplies test multipliers; the in-game
suite separately compares the preview with `Equipment.CalculateMonsterStats`
on a disposable wearer.

The menu and paired battle runners check for an existing game process and
recent Steam launch events for Monster Sanctuary before starting a test.
To check manually, run `. .\scripts\steam-launch.ps1` then
`Get-RgmLaunchState`. `AwaitingConfirmation` means Steam last reported a
prompt, not that it is visible. After eight minutes without an outcome,
`UnresolvedRequest` still prevents overlapping launches. If there is no
dialog, fully exit Steam and reopen it when convenient. `HandedOff`
only means Steam completed its launch task, not that tests passed.
An unavailable log yields `Unknown`. Review-only and planning runs do not
need Steam.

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

## Paired combat trials

With the current DLL installed and the game closed, use
`.\scripts\test-paired-battles.ps1 -Team poison -Seed 137 -Slot 6`.
Use `-Team charge`, `-Team chill`, `-Team sorcery`, `-Team burn`, `-Team slime`, `-Team reptile`, `-Team aquatic`, `-Team goblin`, `-Team shock`, `-Team regen`, `-Team critical`, `-Team age`, `-Team blind` or `-Team dragon` for other lineups. For a legacy slot, supply
`-Practice story-<id>` instead, naming a completed local test directory
whose sandbox contains a fingerprinted save pair. The runner does not
accept unverified legacy gear files.

For a gear-only seed sweep use the same `-BattleSeed 137` and region
with different `-Seed` values (137, 5731 and 12007 have stat snapshots).
For example, `-Team sorcery -Region Underworld -Seed 5731 -BattleSeed 137`
draws new gear but keeps the encounter selection and per-action random
seeds fixed. Different equipment can still change targeting, action order
and which effects consume random numbers. Without `-BattleSeed`, the
battle uses `-Seed` as before. Both seeds must match within each pair.
Pass the run IDs for multiple pairs from one build to
`scripts/test-battle-actors.ps1 -Runs` to check the totals independently.
For repeated vanilla controls with the same team, region and battle seed,
the check requires identical input saves and byte-identical combat logs.
Investigate any drift before treating differences as gear effects.
Use `scripts/compare-gear-seeds.ps1 -Runs <ids> -Rounds 3` for two or
more vanilla/campaign pairs on one build. The report checks replay
consistency, then shows the range and median percentage change in enemy
HP removed over the fixed window. In `samples`, positive `allyDelta`
means the randomized team lost more HP. Outcomes and mana shortages
are for entire fights. A repeated opponent is not a new matchup.

After an interruption, first check that the game and any pending Steam
launch have finished. Repeat the same team, seed, region and variant list
with `-ResumeFrom story-<id1>,story-<id2>` instead of `-Slot` or `-Practice`.
List only completed runs. The runner verifies their combat records and
installed build, then launches only missing variants from the original
pre-battle save bundle. A changed build needs a fresh comparison.
Add `-VerifyOnly` to check which variants can be reused without starting
Steam or touching a save.

Use `-Region Underworld` to change the opposing lineup independently
of the equipment rolls. Other options are AncientWoods, SunPalace,
HorizonBeach, MagmaChamber, MysticalWorkshop, AbandonedTower and
ForgottenWorld. The default Control keeps Blob, Magmapillar and Vaero.
The regional tests select a normal three-monster formation from local
map data in scene-name order. Consecutive positive seeds cycle through
the formations. Both sides of a comparison use the same source room
and level 42 opponents in the same Mountain Path practice arena.
This tests regional opponents, not traversal, room scripts or native
level scaling. The result includes the source region and room.

Each variant starts a separate muted batch process, stages a fresh copy,
and replaces the practice party only in that process. The bot selects
skills from the combat menu, confirms targets and records the game's win
or loss. Look under `BepInEx/config/menu-review/story-<id>` for
`steps.log` (including fallback actions) and `result.csv`.
Damage columns count direct post-hit callbacks, not poison ticks.
For actual health lost, compare `enemyLoss` and `allyLoss`. These sum
downward HP changes after shields and exclude overkill. Healing isn't
subtracted; killing a healed target can cost more than its starting HP.
`enemyTicks` and `allyTicks` are the subset during poison, burn, congeal
and bleed processing. Don't add these to the loss totals. The one-shot
columns count a drop from full HP to zero in a single health change,
not an entire multi-hit move. The comparison script recomputes these
columns from the HP events in each run's log.
`hpPerAction` divides total enemy HP removed, including ticks, by player
decisions. It is not a direct skill damage estimate. `sharedEnemyLoss`
counts enemy HP removed over the same opening rounds for every variant
in a group. `sharedRounds` excludes the shortest run's final round,
which can end before all monsters act. Zero shared rounds means there
is no full-round comparison.
Pass `-Breakdown` to the comparison script for HP lost by source over
these shared rounds. Poison, burn, congeal and bleed are tracked separately.
Other losses are grouped by the selected action until the next logged
combat phase, or marked Other outside that window. These windows may
include triggered effects. Event counts measure HP decreases, not casts,
debuff applications or hits absorbed entirely by shields.
Use `-Stacks` for peak status depth per living monster and the count of
monster snapshots containing each status during shared rounds. Snapshots
are taken just before each player decision, not on application. They
miss short-lived effects between decisions and don't measure proc rates.
Use `-Durability` instead to place both team EHP totals next to enemy
HP removed over shared rounds and the whole fight. This requires the
same build's passing stat trials and a matching seed, variant, species
and starting HP. Team EHP is the sum of three neutral estimates, not
a shared health pool or a prediction of which monster gets targeted.
For a five-style batch, `-TankTarget` compares defense to offense. For
three-style experiments it returns each available alternative (defense,
mixed or fortified) separately against the same offensive reference.
With `-Variants offense,defense,fortified`, the fortified row also shows
`costVsDefensePct` against the same items without marks. This is a
whole-team outcome including changes to healing decisions and targeting,
not the isolated hit multiplier. A missing or zero-damage defense control
leaves this field blank.
It checks for 90–100% more physical and magical EHP and 30–40% less
enemy HP removed over the shared rounds. Negative cost means the tank
did more damage. These are experimental goals, not enforced stats.
`offensePressure` and `tankPressure` add enemy HP removed to shield
lost during hits. `pressureCostPct` compares those totals, while
`markPressureCostPct` compares the marked outfit to its unmarked control.
Positive `enemyAbsorbedDelta` means the tank removed more shield.
These are observed losses, not raw damage before mitigation. A zero
offensive HP baseline leaves the HP cost and target check blank, even
when the shield data allows a pressure comparison. Missing shield
records leave the corresponding pressure fields blank.
`offenseTickPressure` and `tankTickPressure` include both shield and HP
lost to logged Poison, Burn, Congeal and Bleed ticks. Subtract these
from total pressure for everything else, including procs. Compare each
component against offense with `tickPressureCostPct` and
`nonTickPressureCostPct`. A positive cost means less damage; a component
with no baseline has no percentage. These are shared-round totals, not
damage per hit or a measure of how much a single modifier contributes.
`tickDelta` is the difference in HP removed by logged Poison, Burn,
Congeal and Bleed ticks (positive favors the tank). `nonTickCostPct`
excludes those events from both totals. It is blank when the offensive
control has no other damage. Other procs can still contribute.
For a four-mark trial, include its unmarked control (defense for the
guard rates and fortified, Bulwark for Bastion). `-TankTarget` then
reports `markTickCostPct`, `markNonTickCostPct`, `markShieldCostPct` and
`markHealingCostPct` against those same items. Blank means no matching
control or zero baseline. In scaled rival matches it verifies the skills,
gear and 0.64 starting damage factor on each marked wearer. The AI can
change its decisions, so these observed costs need not equal 36%.
Use `scripts/test-balance-trials.ps1 -TankCoverage` to screen level 42
teams before launching battles. Each percentage compares summed team
EHP against offense for the same gear seed. The report shows the median
and range across three seeds; `bothInRange` counts seeds meeting both
durability targets simultaneously. It does not measure damage output.
Mixed is an intermediate control, not expected to reach the full target.
Healing and shielding count actual gains, and lowMana counts decisions
where the requested move cost more than the acting monster had.
For equal windows, `sharedHpPerAction` divides enemy HP lost by all allied
decisions, including buffs and healing. It includes `sharedEnemyTicks`
(periodic HP loss). It is blank without an action. Use `-Actors` to see
non-periodic losses during each monster's moves instead.
Runs with different opponent signatures, timeouts, missing results or
changed live saves fail validation. A loss is a valid observation.

By default the vanilla control uses max-tier equipment against the level
42 campaign profile. To compare selection strategies use
`-Variants vanilla,campaign,offense,defense,balanced` or the shorter
`-Variants vanilla,campaign,offense`. For the postgame comparison use
`-Variants vanilla,campaign,tempered,crafted`. To test regional loot, use
`-Variants vanilla,campaign,magma,underworld,palace,neutral`. This keeps
the arena and opponents fixed; it doesn't sample native enemy groups
from those regions. For a rarity sweep use
`-Variants vanilla,common,magic,rare,epic,legendary`. For natural drops
use `-Variants vanilla,first,best5`. The first-roll group takes
the first item in each slot; best5 picks from the same first item plus
four alternatives per slot. For builds that prioritize Attack or Magic,
the bot prefers a matching weapon, then a hybrid, then the opposite type.
Within a match tier it scores rarity and preferred modifiers, breaking
ties by the sum of preferred roll percentages. Caraglow targets a living
Brutus with Full Utility followed by Full Heal. These rules only affect test parties.

To recheck a batch, pass all its printed folder names to
`.\scripts\compare-battles.ps1 -Runs story-<id1>,story-<id2>`.
The report checks build, input hashes, lineup, action counts and charge
team healing target. It reports fallback actions separately from low mana:
a move can also be unavailable because of cooldowns.
`sharedEnemyLoss` and `sharedAllyLoss` count HP removed on each side over
the same complete rounds, excluding the shortest fight's final round.
They include periodic damage, exclude absorbed hits and do not subtract
healing. A one-turn fight has no shared complete rounds to compare.
When comparing several pairs, use `-Rounds 3` on both the aggregate report
and the actor test to measure an identical three-round window. A pair
without three complete rounds is rejected rather than silently shortened.
Full-fight totals and outcomes still cover the whole fight.
Use `-Rotation` to see each requested move, actual move and target alongside
the actor's pre-action HP, shield, mana and effects. Seats start at zero;
rounds start at one. Enemy effects are grouped by seat, not species, so two
identical opponents can be tracked separately. Arcane Shield records the
target's party seat as well as its name. The bot chooses the lowest
(current HP + shield) / maximum HP among living active allies, breaking
ties by lower current HP and then party order. This report includes the
last partial round; `-Stacks` and `-Breakdown` use shared complete rounds.
### Offline build matchups

Use the isolated battle runner with `-Team regen -Rival critical -RivalVariant offense -Variants offense,defense,fortified`
and the usual verified disposable input. Add `-VerifyOnly` to check the plan
without launching the game. The rival stays fixed, in the Control arena.
Use both sides vanilla or both randomized; the mode switch is global.
This is not network play. The game AI controls the rival and the scripted
rotation controls the first team. Swap sides for a second batch before
interpreting a matchup. Inspect `rivalBuild` and `rivalMove` in the trace;
the AI may choose different actions from the scripted rotation.
The benchmark caps wild AI upgrades at trained action ranks. The report
rejects actions absent from the rival's recorded action list, except
DefaultAttack. Do not use 0.64.13 rival captures for balance decisions.

To change only the defender's gear, supply `-ChangeRivalGearFrom <run>`
to the paired runner with the original team, single attacking variant,
rival and seeds, and a different `-RivalVariant`. Compare the original
and new run names with `compare-battles.ps1 -Opening`. It checks the
scripted loadout, rival skill lists, action order and targets. It includes
round one even when it ends the fight. `defendersActing` counts distinct
opposing seats starting actions, not survivors. HP losses include upkeep
and can exceed starting HP after healing. `firstRoundLossPct` divides
gross HP loss by the team's combined starting HP. `firstRoundNonTickLoss`
excludes recorded Poison, Burn, Congeal and Bleed ticks; it isn't a
measure of damage before mitigation. Crit counts use positive hit
callbacks, not the number of attacks selected.

For a two-sided gear comparison, use `-GearControlFrom <randomized-run>`
instead. Keep the same teams and battle seed. Either set both variants
to vanilla, or retain both randomized strategies and change `-Seed`.
Specify `-BattleSeed` explicitly when changing gear seeds. Compare the
captures with `compare-battles.ps1 -GearSweep -Runs <vanilla>,<roll1>,<roll2>`.
From 0.64.15, level-42 rival trials apply the Keeper damage factor (0.32)
to both teams. Check `keeperScale` before interpreting old results. This
doesn't reproduce all Keeper rules and doesn't enable PvP.
The report requires one vanilla control and at least one randomized run.
It checks the skill lists, save, room, opening moves and targets, but
allows different equipment on both sides. A difference here cannot be
attributed solely to the attacking team. Use `-Opening` instead to hold
attacking gear constant.

To automatically reverse one completed rival fight, use
`scripts/reverse-match.ps1 -Run <story-folder-name> -VerifyOnly` to
inspect the plan. Omit `-VerifyOnly` to launch once using the same
original save bundle and seeds, then print the side-by-side report.

For manual reciprocal fights, run e.g. `-Team regen -Variants defense -Rival critical -RivalVariant offense`
then `-Team critical -Variants offense -Rival regen -RivalVariant defense`
with identical inputs and seeds. Pass the two run names to
`compare-battles.ps1 -SwapSides -Runs <first>,<second>`. Results are from
the first team's perspective in both rows. Wins use the full fight;
HP and shield comparisons stop before the shortest fight's final round.
`shieldRemoved` is the opposing team's shield loss during hits;
`shieldLost` is the first team's, even when it plays second. The report
checks the action lists and rolled gear across sides, not whether the AI
and script play equally.
The `sharedFalls` columns count transitions to zero HP in that same
window. A revived monster can fall again. First-fall rounds use the
whole fight, start at 1, and stay blank when no monster reached zero.
They describe HP events, not permanent squad losses.
When a match ends in round one, shared HP and fall counts are blank.
`totalHpRemoved`, `totalHpLost`, `totalActions` and `totalFalls` cover
the whole fight. `fullHpFalls` counts single HP events from full to zero.

The stat-only `-GuardSelection` option on `test-balance-trials.ps1`
compares defense, balanced, Bulwark and picking whichever of defense or
balanced has the higher minimum physical/magical EHP per wearer. It models
a 48% HP increase with fixed mitigation. Compare defense to Fortified and
Bulwark to Bastion using the measured controls. `controlErrorEhp` reports
the larger absolute error across physical and magical team EHP.
Defense that scales with HP can invalidate the projection. No player
gear is changed.

From 0.64.18, `sharedAllyAbsorbed` and `sharedEnemyAbsorbed` sum the
net decrease in shields during `Monster.Hit` calls over shared rounds.
They exclude passive decay between hits. Whole-fight totals in
`result.csv` are checked against the individual shield changes.
These numbers are separate from shields gained and HP lost.
`-Rotation` and `-Ramp` list enemy shield loss alongside HP loss for
each action window. `-Actors` sums those values per seat. These fields
exclude the four recognized damage-over-time triggers, not other procs.
Use `compare-battles.ps1 -Runs <one-run> -ShieldLoss` for the
round-by-round breakdown including the final, potentially partial round.
Tick HP and tick shield losses are subsets of the corresponding totals,
not additional damage. They track Poison, Burn, Congeal and Bleed callbacks
on each side. Other losses can include procs or debuff-amplified attacks.

Use `-Reserves` on paired runs to see both teams' living HP, total shields
and number of shielded survivors before the first scripted decision in
each round. `-Rounds 3` includes the first decision of round four as the
endpoint. If a team dies before that decision, request a shorter window;
the report won't invent an endpoint. Changes include upkeep and passive
effects and do not measure absorbed damage. In rival fights, `-Durability`
and `-Loadouts` also verify all equipped item descriptions against the
corresponding native stat trials on both teams.

Use `-Ramp` to pair each action with the acting monster's Age, number of
distinct buffs, total buff stacks and enemy HP lost during that move.
Compare the same move and target over shared rounds; this report cannot
isolate the effect of Age from changing buffs, defenses or critical hits.
Use `-Actors` on one capture to inspect a build or on paired runs to
compare each party seat over the same
complete rounds. Each entry lists actual moves, substitution count,
minimum mana before a decision, and Sorcery stacks in move order. A zero
means no Sorcery; an empty sequence means the monster never acted during
the shared rounds. Damage counts HP lost during that seat's actions,
not periodic ticks. Duplicate species have separate entries. Hit and crit
counts use positive damage callbacks against the opposing side, including
follow-ups. Spell counts are the subset marked Magical by the game.

`supportActions` counts moves during which allies actually gained HP or
shield. `pressureActions` counts moves with non-tick enemy HP or shield
loss. `hybridActions` counts their overlap, not every move by a hybrid
monster. Check both separate counts for builds that alternate jobs.
Buffs without immediate gains and delayed poison damage won't register
in these counts. Check `-Stacks` and `-Breakdown` for that context.
The totals include triggered effects during each action, not necessarily
caused by the actor. Team gains outside action windows appear on every
seat as `teamHealingOutsideMoves` and `teamShieldingOutsideMoves`; count
them once per fight. `-Ramp` and `-Rotation` show gains per action.
Use `-Loadouts` for the matching level 42 stat trial, including individual
physical and magical effective HP, mana regeneration and equipment rolls.
The report checks the build, seed, team, variant and starting HP. These
are pre-fight snapshots, not live buffed stats. `generalDamageRolls` lists
random affix quality in basis points (10000 means a standard roll), not
total damage bonuses from native gear, passives or powers. Both `-Rotation`
and `-Loadouts` accept one completed run for troubleshooting.
`enemyHpLostDuringMove` counts enemy HP removed during the action window,
including follow-up hits but excluding tagged Poison, Burn, Congeal and
Bleed ticks. It is not raw damage or a claim that every hit came from the
selected skill.

## Runtime check

With the game closed, build the plugin and run once from the game directory:

```powershell
.\scripts\build.ps1
& '.\Monster Sanctuary.exe' -batchmode -nographics -noaudio -rgmSelfTest -logFile rgm-test.log
```

Batch launches request no graphics device. Once loaded, the plugin
paces batch updates at about 20 FPS, requests below-normal process
priority and mutes Unity's listener in the test process. This does not
change Windows audio, saved game volume or graphical review sessions.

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
The `RGM15` sidecar keeps mod data outside the game's binary save
schema. It reads `RGM1` through `RGM14` without assigning fixed traits to
older items. Back up both files before upgrading. Earlier builds cannot
read `RGM15`. Generated
equipment still participates in inventory, equipment, upgrade, and save-load
flows that need in-game validation on the installed build.
