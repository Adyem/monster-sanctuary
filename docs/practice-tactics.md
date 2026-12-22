# Practice decision audit

Keep native AI, role-directed practice and human footage separate. The
first measures normal game behavior, the second tests whether a particular
plan works, the third provides ideas about decisions under real constraints.
None is an optimal-play oracle. Compare identical gear, shifts, training,
food, room, seed and side. Report actual decisions, not just planned ones.

## Community advice vs recorded choices

- **Critical Burst.** Players build around [Blade Widow with Might, Charge
  or Bleed support](https://www.reddit.com/r/MonsterSanctuary/comments/rq33bd/)
  and [Full Offense on the finisher](https://www.reddit.com/r/MonsterSanctuary/comments/1cqgqxc/).
  [Dracomer can also buff itself to spread buffs](https://www.reddit.com/r/MonsterSanctuary/comments/x4ycy0/).
  On three 0.64.70 Slime seeds AI Widow used AirSickle4 once and
  MightSorcery2 twice in the opening. The scripted side used FatalCut
  after two buffs and won before a reply each time. This is a reason
  to test that plan as defender, not proof the other moves were mistakes.
  Targets of historical AI buffs weren't logged.
- **Slime.** [Shield first](https://www.reddit.com/r/MonsterSanctuary/comments/udcux5/)
  and [sustain with Chill](https://www.reddit.com/r/MonsterSanctuary/comments/153hl51/)
  are consistent with the scripted IceShield2 opener. The defending
  Slimes never moved in those three fights. Don't label this poor AI.
- **Poison.** [Fungi setup into Poison Eater](https://www.reddit.com/r/MonsterSanctuary/comments/qnygxe/)
  is a champion strategy, not an unconditional rule for three targets.
  Against unshifted Aging on seed 137, both AI Fungi used Spore5, then
  Troll used BoulderToss. Check remaining Poison, mana, enemy HP and
  available targets at Troll's decision before preferring PoisonEater2.
- **Charge.** A [Mad Lord plan](https://www.reddit.com/r/MonsterSanctuary/comments/kja3lv/)
  uses Full Protect, Full Heal and Power Focus before Brutus attacks.
  Our script instead requests FullUtility3 first. Against Poison on seed
  137, AI Brutus attacked immediately after both supports fell. A setup
  turn with no protection may be worse than attacking. Test both lines.
- **Aging.** [Community examples](https://www.reddit.com/r/MonsterSanctuary/comments/qz21j5/)
  use Vertraag for sustain while Mega Rock ramps. Vertraag used
  RegenerationSorcery3 in the recorded unshifted defense against Poison;
  Rocky had already fallen. No basis to penalize that choice.

## Experimental roles-v1

Use a fresh checkpoint and disposable practice source:
```powershell
./scripts/balance-regression.ps1 -Scenario slime-critical -Panel Smoke -Tactical -Checkpoint roles1 -Practice $practiceId -Launch -Limit 2
./scripts/balance-regression.ps1 -Scenario slime-critical -Panel Smoke -Checkpoint roles1 -Openings -ByMove
```

Omit -Tactical and use a different checkpoint for a native control.
Never append different policies to the same checkpoint. Scripted actors
still use their original rotation. Rival seats act in party order, using
only slots the game granted. The test prefers learned, usable moves and
retains native targeting except for FullOffense3 on a surviving finisher.
Two or more live targets favor FatalCut. Below 70% health on a living
ally, Blob can heal early. These thresholds and the exact rotation are
project hypotheses, not community consensus. The native move logged
alongside a decision was proposed before reordering, not an independent
counterfactual replay. The ordinary AI can consider trained ultimates;
the separate forced ultimate path in MonsterAIManager.StartTurn is
Arena-specific. Do not equate the two paths.

## Matched pilot — 0.64.71

Independent launches with Slime Peak opening against Critical Peak,
gear seed 5731 and battle seed 137. The original bundle, build, party
loadouts, meals and recorded events preceding the reply matched.

| Defender policy | First reply | Winner | Round |
|---|---|---|---:|
| Native | GloryMight3, FullOffense3, AirSickle4 | Slime | 10 |
| roles-v1 | GloryMight3, FullOffense3, FatalCut | Critical | 2 |

Dracomer targeted Blade Widow under roles-v1. Lava Blob fell to direct
damage, then Ice Blob and Blob to bleed. Native buff targeting was not
logged; the change is attributable to the policy as a whole, not necessarily
FatalCut alone. One matched seed cannot estimate a win rate. Do not combine
with the earlier native-only matrix.

Use `./scripts/compare-rival-policies.ps1 -Native $nativeId -Tactical $tacticalId`
for independent, normal-speed captures in the same direction.

## Target audit — 0.64.72

Repeating the pilot with target logging showed that both defenders opened
with GloryMight3 on the party. Native Dracomer cast FullOffense3 on itself;
the guided one targeted Blade Widow. Native Widow followed with AirSickle4
against Lava Blob and saved FatalCut for round two. Guided Widow used
FatalCut immediately. The first recorded difference was the buff target.
Slime again won the native fight in round 10 and Critical won the guided
fight in round 2. This repeats seed 137; it is not another independent seed.
To isolate either change, repeat with only the buff
target or only the attack changed. Self-buffing can distribute buffs, so
do not rate it a mistake just because the recipients differ.

`firstRecordedDifference` compares observed combat events, not hidden RNG
or the complete game state. Older captures without target evidence return
`unknown`. In `-Openings -ByMove`, read targets in reply order: player
means the scripted opener, rival means the defender, seats start at zero,
and `original>actual` indicates a redirected action. A missing reply is
different from unknown targeting.

## Separate opening decisions (0.64.73+)

Run one independent fight at a time. Use the same practice source and build
for all four arms. Start with native (no probe), then repeat with each of
`-OpeningProbe buff-only`, `-OpeningProbe cut-only`, `-OpeningProbe buff-cut`.

```powershell
$fight = @{ Team='slime'; Variants='peak'; Rival='critical'; RivalVariant='peak'
            Seed=5731; BattleSeed=137; Practice=$practiceId }
./scripts/test-paired-battles.ps1 @fight
./scripts/test-paired-battles.ps1 @fight -OpeningProbe buff-only
```

These are not roles-v1. Keep native order and subsequent decisions. The
buff arm redirects an opening FullOffense3 if Dracomer chooses it and
Widow is alive. The attack arm requests a usable FatalCut on Widow's
first move only after both allies acted, with multiple targets and no
prior ultimate. Do not force a missing setup. Compare each arm against
native with compare-rival-policies.ps1. Check both observed-switch fields
and the first difference; an unchanged choice is not a successful
intervention, and a missing opportunity is not a failed tactic. Keep
these seeds in the overall policy results and report exposure separately.
An earlier target change can affect later native decisions.

For repeatable batches use `scripts/test-opening-probes.ps1`. Its default
is a read-only preview. Supply the existing capture IDs as an array in
`-Runs` on each resume. Only rows with capture IDs have been played.
The runner checks the installed DLL and source bundle, and rejects
duplicates, shared launches and accelerated runs. Use `-Rival plaincrit`
for a separate unshifted panel. Keep gear seed 5731 fixed across arms.

```powershell
$panel = @{ BattleSeeds = 137,272321189; Practice = $practiceId }
$rows = ./scripts/test-opening-probes.ps1 @panel -Launch -Limit 2
$ids = @($rows.capture | Where-Object { $_ })
./scripts/test-opening-probes.ps1 @panel -Runs $ids
```

Add `-Launch -Limit 2` to the last command to play two missing fights.
If interrupted, recover IDs from the printed Practice lines and include
only completed runs. Never pool four related observations as four seeds.

`-Summary` excludes incomplete seeds from every arm. Wins are from the
defender's perspective; gained and lost count reversals against native.
Changes describe observed decisions rather than guaranteed overrides.
For each fight, HP loss and shield absorption cover the first reply up
to the next player turn, including upkeep. Bleed HP is part of HP loss,
not extra damage. These are gross losses, not net changes after healing.

`cutDecision` compares the actual action to the native proposal within
that fight. A request can be unavailable even if the build has the skill.
`cutChanged` compares to the independent native fight, so it can also
reflect a different native choice after a redirected buff. For 0.64.74+
an attempted override logs mana, required cost, cooldown, revival and
the game's usability result. A blank check is not evidence of low mana.

### First complete opening panel (0.64.73)

Slime Peak attacking Critical Peak, gear 5731, battle 137, separate
normal-speed launches. Losses below are on the Slime side during the
first reply and ensuing upkeep, not whole-fight damage.

| Policy | Widow's opening | HP lost | Shield lost | Bleed HP | Winner / round |
|---|---|---:|---:|---:|---|
| Native | AirSickle4 on Lava Blob | 6629 | 9707 | 0 | Slime / 10 |
| Cut only | AirSickle4 on Lava Blob | 6629 | 9707 | 0 | Slime / 10 |
| Buff only | AirSickle4 on Ice Blob | 8837 | 8720 | 0 | Critical / 3 |
| Both | FatalCut on all three | 28003 | 19897 | 9541 | Critical / 2 |

Cut only requested FatalCut but could not use it. Its recorded events
matched native. With FullOffense3 redirected to Widow, native targeting
changed and Critical won even before adding the attack override to the
policy. In the combined arm FatalCut became usable. The resource check
was not recorded in this build. Don't infer a specific cause, an isolated
FatalCut effect without the buff, or an overall win rate from this seed.

## Poison defender pilot (0.64.74)

Use the `poison-slime` scenario with `-Tactical` for the reciprocal smoke
test. Native practice retains the game's random living enemy selection.
The experimental defender uses PoisonBomb5 then Beating5, with Troll
requesting PoisonEater2 only when a living opponent has Poison, otherwise
CorrosiveJabs5. Each actor chooses afresh: highest Poison stacks first,
then lowest combined HP and shield, then lowest seat. This is a focus-fire
hypothesis, not a prediction of lethal damage. An unusable planned move
falls back without forcing the plan's target onto another ability.

`poisonPlan` records round, actor seat, intended seat and a list of
`seat:stacks:hpPlusShield` values before each decision. Compare with
`rivalTarget`'s original target, not the recipient after protection.
The game still handles protection and damage. Never pool native and
role-directed captures or compare different plugin builds as matched pairs.

On gear seed 5731 and battle seed 137, Poison won both directions in
independent Keeper-scaled practice fights. Defending, the two Fungi
raised Ice Blob from two to five Poison stacks and Troll used PoisonEater2
instead of the proposed BoulderToss. All nine target plans checked out;
Poison won in round four. Opening with the player script, Poison removed
Ice Blob and Lava Blob before Slime could act. Blob used SorceryChannel3
alone and fell in round two. Review that lone survivor's options before
attributing the loss to the move. These are two assignments of one seed,
not two independent seeds or a comparison against native Poison.

### Reading the two-seed check

The second seed (272321189) split by opening side: Slime won in four
rounds when opening, Poison in two. Together with seed 137 this is 3–1
for Poison, but only two independent seeds. With Poison opening, the
second seed left Blob and Lava Blob able to respond. Blob's SorceryChannel3
was the native proposal and Lava Blob followed with LavaWave4. On 137 the
tester had replaced AcidRain5 with SorceryChannel3 for a lone Blob.
Test whether preserving the native choice in that situation changes the
outcome before attributing the result to equipment.

Use `-Openings -ByMove` to see the proposal-to-execution changes and
round-one zero-HP events before the first reply. A zero-HP event isn't
necessarily a permanent knockout. A single responder means one distinct
seat acted, not necessarily that all other monsters were dead. The
proposals are local decisions within a tactical fight, not a native
control run. Different proposals now produce separate report lines.

For Slime defending, `-Openings` lists `lastBuffSeeds` when Blob's
SorceryChannel3 was the only response in a loss after two or more
zero-HP events. `forcedLastBuffSeeds` narrows that list to changed
proposals. Neither establishes that attacking would have won.

Opening pressure stops at the defender's first move or the end of round
one, whichever comes first. `hpLostBeforeReply` excludes shields;
`tickLossBeforeReply` is the part from Poison, Burn, Congeal and Bleed.
`tickFallsBeforeReply` counts zero-HP events from those sources within
`fallsBeforeReply`. The summary totals across games. With `-ByMove`,
comma-separated entries follow seed order; semicolons in `finishWindows`
separate multiple falls. A slot identifies the action window, not the
exact damage source: a triggered effect can finish the target.

`openingTargets` lists the scripted side's selected names in move order.
It cannot distinguish two monsters with the same name or guarantee who
received a redirected hit. For Poison openings, `poisonRankedTargets`
shows what the rival rule prefers at each recorded decision: most Poison,
then lowest HP plus shield, then earliest living seat. Semicolons separate
moves and commas separate seeds. Unsupported actions show `n/a`. After
the first disagreement the later states still belong to the original
fight, so replay the seed to measure any effect on the winner.

On 0.64.76 or later, pass `-FirstFocus -Tactical -GridInput $control`
to `test-paired-battles.ps1` with the same Poison attacking Slime builds
and seeds as a normal-speed, independent roles-v1 control on that build.
Only the first Poison Bomb selection follows the rival ranking. Inspect
the resulting capture with `compare-first-focus.ps1 -Probe $id`. It
checks the pre-selection evidence and reports whether the target actually
changed. Never count either arm as a new independent seed.

To isolate equipment instead, use `-Tactical -GearControlFrom $control`
with both gear variants set to `vanilla`. Keep the battle seed fixed.
`compare-battles.ps1 -GearSweep` requires matching opening actions and
targets. If gear changes the decision sequence, report that difference
separately instead of attributing the whole outcome to a stat.

### Shield stalls (0.64.74 control)

The third Poison/Slime seed (546570534) split by opening side. Poison
won in two rounds as opener. Slime won in 13 as opener after losing Lava
Blob. During rounds 9–12, Troll repeatedly targeted six-stack Blob while
Ice Blob kept shielding. Slime lost no HP and absorbed 27,348 damage,
22,140 from periodic sources. The terminal round added 5,535 absorption
but Troll died before acting.

`compare-battles.ps1 -Mechanics` reports the longest run of at least two
complete rounds where a side absorbed non-periodic damage and took no HP
damage from any source. Ties use the first run. The periodic subtotal is
included in the total. This team-level signal flags a replay for review;
it cannot identify the best target or prove that switching would win.

The `-Stalls` report also searches independently for consecutive complete
rounds with an observed Infinity grant to the attacking side. See
`infinityStalls` (games) and `infinityWindows` (seed and round range).
A grant to the defending side alone does not count. This measures team
pressure during Infinity, not whether an individual hit was boosted.
The 0.64.75 replay of 546570534 reports rounds 9–12 overall and 11–12
with grants to Troll. The fight still ended on round 13.

Review completed fights longer than 20 rounds via `-Stalls`:
`over20Seeds` identifies the replays and `movesAfter20` lists actions
by side from round 21, including the final partial round. The threshold
does not stop combat or classify a defensive win as a balance problem.
Check available attacks, mana, targeting and periodic damage before
concluding that the surviving monsters lacked offense.

### Shared-launch control (0.64.74)

Replaying seed 137 with Poison opening first matched all 222 recorded
combat events of the first fight and all 366 of the return. The return
failed the strict setup check: both Fungi first logged 0.425667137 rather
than 0.553367257 after scaling. By the first decision both read 0.553367257
and every recorded decision multiplier agreed. The setup line samples the
first stat rebuild only. This does not prove that earlier callbacks saw
identical state. Keep shared returns experimental and separate from the
independent panel. The return took 12.3 seconds to set up versus 79.9
independently, including any Steam wait in the latter.

### Historical sustain timeout (0.64.74)

On seed 854572528 with Slime opening, Blob and Troll survived until the
270-second benchmark limit during round 37. Blob alternated AcidRain5
and HealingWave3 for at least 30 rounds. That is a repeated action
pattern, not proof that HP was invariant, the game froze, or the battle
could never finish. The reverse was not run on this build. Exclude the
timeout from W/L totals; see the completed 0.64.75 replay below.

Use `./scripts/inspect-practice-timeout.ps1 -Run $id` for the incomplete
trace. It excludes the last observed decision round and cannot certify a
match result. Use `-Stalls` on a rival regression checkpoint for completed
pairs. The report separates shield absorption from six or more consecutive
rounds of alternating action sequences. Neither proves a tactical error.

To keep testing later seeds on the same build, add `-DeferSeeds 854572528`
to the launch command. Both assignments remain on the schedule. The switch
only changes which pending fights are launched in that invocation. Do not
silently omit unresolved seeds from coverage or call a partial panel final.

## Paired opening analysis

Run `./scripts/balance-regression.ps1 -Scenario poison-slime -Panel Panel -Checkpoint poison076 -FirstTurn`.
Unfinished pairs are excluded. Each matchup appears once. Within a seed either
one team sweeps, the opener wins both legs, or the responder wins both legs.
All games count toward openerWinPct. Only the last two cases contribute to
pairedSignP, a two-sided exact sign test assuming independent seeds and equally
likely directions under the null. No directional seeds means no p-value.
Repeated panel checks and multiple matchups are exploratory, not a basis for
automatic tuning. The opening script and response policy remain confounded.
Full reply means all three defenders acted in round one; early fall means a
zero-HP event before the first reply. These are descriptive, not causal or
necessarily complementary groups.

## Balance dashboard

The local Python publisher refreshes Battle balance.html and Battle balance.xlsx
from the completed Suite.json and copies both to the synced mod folder. Open
the HTML file in a browser, not Drive preview. No Google API login is needed.
The older native Sheet is separate. Close Excel before replacing the workbook.
Retry a failed copy with `python scripts/sync-balance.py Files` after closing it.
The next publish recovers an interrupted file replacement before installing the pair.
The publisher and machine paths stay out of Git. Without the Python publisher,
the exporter produces a local static HTML summary instead.

Run `node scripts/test-balance-view.mjs outputs/balance/Suite.json` for offline
filter checks. Supply the HTML path as a second argument to verify its contents.

Preview `./scripts/run-battle-suite.ps1 -Suite native-keepers -Start 3 -Cases 1 -Seeds 2`.
Use -Launch and -Practice with a completed disposable copy to opt in. One
invocation is one transaction in one Unity process. Use `-Suite all -AllCases`
to include every distinct scheduled case for the selected seeds. Both directions of
non-wild cases and every requested seed must finish. Until then the capture
directories are staging only. Grids publish only after the full schedule.
No scheduled refresh may use raw checkpoint files or scan for individual wins.

For broader samples use `./scripts/run-battle-suite.ps1 -Suite wild-rosters -Rotate -Cases 6`
or `./scripts/run-battle-suite.ps1 -Suite roster-duels -Rotate -Cases 3`.
With -Rotate, Start indexes the rotated order. Advance by Cases, keeping the
same seed index until the pass is complete. Omit -Rotate for the original order.

### Suite refresh

Suite.json is the authoritative approved collection. Only the publisher
creates final receipts, after checks and save verification. Never publish
partial or failed batches. Run export-battle-suite.ps1 to rebuild locally
from receipts if needed. This is separate from the last paired grid charts.
The initial migration included older completed captures without known
unfinished grid membership. Earlier builds lack transaction receipts and
cannot establish that every historical experiment finished.

Use the connected private Sheet. Verify title, tab names, headers and current
data first. Validate Suite.json against scripts/export-battle-suite.ps1.
Use one atomic Sheets batchUpdate for all suite ranges. Do not write formulas
from input. Update generated rows only, preserving formatting and clearing
surplus values. For row n, use relative formulas as currently in row 2.

- Fight log A2:T: fights in order build, scope, mode, team, target, gear,
  other, policy, speed, seed, gearSeed, outcome, rounds, actions, healing,
  shielding, knockouts, mana, hpLost, enemyHP.
- Results A2:O: results first nine fields as above, games, wins, J-K,
  wins/games, total rounds divided by games, gearSeed. Guard zero games.
- Test plan A2:J: plan suite, mode, team, gear, target, other, current,
  past, probes, then status formula copied from J2. Cases can overlap.
- Coverage G1: version. Preserve counts and rates. Extend counts beyond
  row 1000 as needed. Check Coverage B5:E7 totals against fights by scope
  and mode, summed Results fights, last rows, and Test plan statuses.
  Only after verification update Suite.synced to the hash of the read export.
  Never pool the historical rows with current builds for tuning.

The grid exports validated reciprocal results locally after a batch. Replace
the latest generated data for that mode; never append previous builds. The
optional hourly Codex refresh uses the connected Sheets account. Keep the
sheet ID in the ignored .secrets only. Never publish raw logs or save data.

Validate the export against scripts/export-balance-dashboard.ps1: only known
profiles and variants, numeric game metrics, one build/gear/policy per batch,
matching summary totals, distinct mirrored Keeper seeds and offline-2.
Read current fields first. Replace only generated values and clear stale
surplus result rows. Preserve formatting, charts, permissions and other edits.

- Keeper: Battles A2:J = build, seed, opener, opponent, winner, rounds,
  gear, policy, falls, infinity. Matchups B6:M = team, target, existing
  formulas D:F, meanRounds, longest, late, existing formulas J:M. Extend
  formulas relative to row 6. Keep reciprocal directions adjacent.
- Dashboard B5 = Offline 3v3 proxy, C5 build, E5 gear, G5 policy. B24:
  Two opening actions, no reserves. Charts show the first pair only.
  Matchups B2 = Offline 3v3 • Keeper formulas. Verify both charts and
  Dashboard B7:J8 against the first two summary rows.
- PvE only: PvE B6:I = team, target, games, first, meanRounds, longest,
  late, E6/D6 (relative to row). Do not clear the other mode.

## Native offline Keeper trials (experimental, 0.64.77+)

Use an existing completed disposable practice folder. The runner imports its
sandbox into a new isolated slot and checks live save hashes after the trial.

```powershell
./scripts/test-paired-battles.ps1 -Team slime -ReserveTeam chill -Rival poison -RivalReserveTeam reptile -Variants peak -RivalVariant peak -BattleSeed 137 -Seed 5731 -FastPractice -Practice $practiceId
```

Both reserve options are required together. Each names a second three-monster
profile using the same gear style as its starters. This path supplies the
enemy roster instead of NPC data, selects the first trio through the combat
menu and chooses living player reserves in order. The enemy uses Keeper AI.
Do not apply tactical overrides to Keeper fights. Mixed queues use separate
save copies and result folders for Keeper, wild and three-slot encounters.
Check the deployment, substitution and result evidence with
`./scripts/verify-keeper.ps1 -Directory $captureDirectory`. This is a staged
offline encounter, not a reproduction of any particular story keeper.

## Offline three-monster practice scope (0.64.76+)

Level 42, no native relics. The opening side may act twice on turn zero.
Require keeperOpeningRule, keeperFormulas and keeperInfinityRule markers.
The installed assembly branches for poison, burn, Thorn Tendril, both
Reflect callbacks, reflected bleed and Single Strike run in the isolated
match. Keeper monster flags cover healing, shielding and other actor checks.
Do not mix older three-action runs with these results.

This is not a full Keeper encounter. There is no six-slot selection,
reserve entry, replacement order or bench-aware victory check. The attacking
script and responding AI differ. The encounter retains wild setup, visuals,
combo display and result handling. Do not infer native NPC or PvP win rates.

## Offline Keeper Infinity (0.64.75+)

The original harness ran a normal encounter with Keeper damage scaling.
It missed the late-round Infinity branch. Do not use the historical
round-13 win or round-37 timeout as evidence for tuning equipment.
Start a new checkpoint. The installed Monster.TriggerUpkeepEffects
uses TurnCount >= 10 for ordinary offline Keeper upkeep (round 11).
Online battles and Infinity Arena have different rules. Neither is
enabled by this test. Wild practice is unchanged.

Look for `keeperInfinityRule offline 10` in rival logs. Each
`keeperInfinity` line records zero-based turn, side, seat, and stack
counts around the native AddInfinityBuff callback. A player decision
snapshot occurs before the opposing upkeep; compare each side at the
same phase, not necessarily at the same stack count.

Regression case: Slime Peak opens against Poison Peak, gear 5731,
battle 854572528, roles-v1. On 0.64.75 the first 745 trace lines before
round 11 matched the 0.64.74 timeout after removing the new rule marker.
Blob and Troll gained one stack on each own upkeep in rounds 11–18.
Troll knocked out Blob in round 18 with eight stacks each. In the reverse
fight Poison opened and won in round two before either side earned a stack.

Control case: same builds and gear, battle 546570534. Slime still won
in round 13. All decisions and combat values through round 10 matched
the legacy fight; one opening shield gain traded log positions with
the upkeep marker. Both surviving Blobs reached three stacks. Troll
died before its third grant, so two stacks on the losing side is correct.
The trace checker requires grants before live ally decision snapshots
and rival moves, not equal totals at the end of combat. These cases
test timing, not win rates.

Use `-Openings` to distinguish rule coverage (`infinityCovered`) from
matches with observed grants (`infinityGames`). `infinityOpenerWins` is
the number of those late fights won by the scripted opener. A side can
receive a stack and end combat before its opponent reaches upkeep.
`compare-battles.ps1 -Mechanics` reports each side's peak granted count.
Regression snapshots flag a change from legacy to offline Infinity as
changed inputs, including for short fights.

## Human reference

Use the player's Run 01 Story clips for progression and responses to
pressure, Exploration Postgame for ordinary farming and Infinite Arena
Grinding for scaling and sustained resource use. This was an unoptimized
Relics of Chaos run. Record clip and timestamp, visible party and gear,
round, condition, choice and outcome. Leave unavailable fields unknown.
Do not infer missing loadouts or fold clips into controlled W/L totals.
Keep recordings and machine-specific locations outside Git.
