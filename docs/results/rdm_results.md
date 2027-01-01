# Red Mage replay (2026-11-18)

Repo files: `WrathCombo/CustomRules/Examples/RDM_ST.json` (and its Dancing Mad layer `DMU_Mit_RDM.json`), on the Jolt button.
Model: `src/RuleSim/RdmSim.cs`, commands `src/RuleSim/RdmCommands.cs`, symbols `rdm_symbols.json` (`gen_symbols.py RDM`).

```
dotnet RuleSim.dll run all rdm [--me=HEX] [--rules=DIR] [--set=a=b,...] [--ab=a=b,...] [--seeds=5] [--from=YYYYMMDD] [--detail] [--fires]
dotnet RuleSim.dll timeline <log> <pull> rdm --me=HEX [--from=s --to=s] [--trace] [--set=a=b,...]
```

## The model

- Numbers from the game data at level 100 (`tools/GameDump actions ... --job=35`): Jolt III 360 (2.0 s cast), Verthunder III /
  Veraero III 440 (5.0 s), Verfire / Verstone 380 (2.0 s), Grand Impact 600, Verflare / Verholy 650, Scorch 750, Resolution 850,
  Enchanted Riposte 340 / Zwerchhau 380 / Redoublement 560 in combo (recasts 1.5 / 1.5 / 2.2 s), Fleche 480 (25 s), Contre Sixte 420
  (45 s), Engagement 180 (35 s x2), Corps-a-corps 130, Prefulgence 1200, Vice of Thorns 950, Acceleration 55 s x2, Swiftcast 40 s,
  Embolden 120 s (own magic damage +10%), Manafication 110 s (3 Magicked Swordplay, Prefulgence Ready).
- Casts scale with the logged GCD; a hard cast resolves at its end and grants Dualcast (15 s). Instant order for a cast: Acceleration
  (Verthunder/Veraero III; it keeps Dualcast), Dualcast, Swiftcast. Every GCD but Grand Impact spends Dualcast. While Grand Impact
  Ready is up, Jolt III is Grand Impact (the game's button change). Procs rolled: Verthunder/Veraero III 50% (100% with
  Acceleration), Verflare/Verholy 20% (100% for the lower colour).
- Movement from the log, with two corrections: inside the logged player's completed casts they stood still (the position samples
  come about once a second, and the World puts a step at the end of its interval), and a cast only starts with no movement in the
  next 1.5 s (players see it coming). Without those the sim cancelled 69 casts per 10 minutes against 5.5 in the logs; with them 4.3.
- Not modelled: the mana imbalance rule (the rules keep the colours within 24), MP, raise.

## Calibration: 894 Dancing Mad Red Mage pulls (Sep 18 - Nov 18), 22 Red Mages, 5 seeds

| | sim | real |
|---|---|---|
| potency/min | 16,242 | 16,385 (-0.9%) |
| GCD/min | 23.18 | 23.68 |
| Acceleration / 10 min | 14.7 | 12.5 |
| Grand Impact / 10 min | 14.4 | 13.6 |
| cancelled casts / 10 min | 4.3 | 5.5 |

The user's 476 pulls: sim 16,343 against 15,781 real (+3.6%); the best real Red Mages are 4-9% above the rules' potency on
their own pulls.

## Acceleration before the pull (optPrepullAcceleration)

The guide's "pre-pull Acceleration for an additional Grand Impact". The static counts down from 16 s (697 of 894 pulls; the rest
10-17 s), too short for the Acceleration buff (20 s) to run out before the 5 s Veraero III precast (that needs 26 s), and while it is
up Veraero III is instant (it would pull early).

**First version (instant opener), rejected.** No precast: Acceleration with 19 s or less left, its instant Veraero III at the pull,
Grand Impact, then Manafication's combo. `--ab=optPrepullAcceleration=1`, 5 seeds: -0.08% overall (Phase 1 -0.14%, 3:20-9:00 -0.18%,
9 min or more +1.24% on 21 pulls); the first 30 s -0.4% (the precast and its Dualcast Verthunder III lost).

**Final version (click-off).** The user: Wrath's own Red Mage opener clicks the Acceleration off before the pull (RDM.cs,
`StatusManager.ExecuteStatusOff`, the First GCD opener). The rule engine got a `statusOff` rule field for it, and the option is
now: Acceleration with 25 s or less left, clicked off at once (its Grand Impact Ready, 30 s, stays), the usual Veraero III precast,
the Dualcast Verthunder III, Grand Impact, then Manafication's combo (one GCD later).

| pulls | n | potency/min | better / worse |
|---|---|---|---|
| all | 896 | 16,246 -> 16,367 (+0.75%) | 538 / 345 |
| under 3:20 (Phase 1) | 444 | +1.18% | 283 / 157 |
| 3:20 - 9:00 | 431 | +0.51% | 245 / 177 |
| 9:00 or more | 21 | +1.15% | 10 / 11 |
| the user's | 478 | +1.03% | 303 / 162 |

First 30 s 12,320 -> 12,460 a pull (+1.1%); Acceleration 4.90 -> 5.46 and Grand Impact 4.81 -> 5.41 a pull. Off by default (the user
asked for an option); it needs the plugin with `statusOff`.

## The gap to the top 5 through P2: luck, buffs and execution (2026-11-18)

`peers all rdm --from=20260918 --extra=<the top 5 converted FFLogs logs>`: the user's 24 complete pulls through P2 against FFLogs'
top 5 rDPS Red Mages. Gear is equal (the user's sheet x 1.05 party bonus = FFLogs' Intelligence; Jamie Jams' Crit 3,548 / DH 2,338
with food against the user's 3,457 / 2,230 without, both about 27.5% expected crit). The new columns:

- **no-luck DPS:** each hit divided by 1.62 if it crit and 1.25 if it direct-hit, and by the party's damage buffs (World.RaidBuffs
  without the rate buffs, plus a Dancer's Standard Finish on the player).
- **clean crit% / clean DH%:** hits under none of the rate buffs (Battle Litany, Battle Voice, Chain Stratagem, Devilment). With equal
  gear these differ only by luck.

| | pulls | DPS | no-buff | no-luck | crit% | clean crit% (hits) | clean DH% | GCD/min |
|---|---|---|---|---|---|---|---|---|
| the user | 24 | 36,385 | 35,464 | 27,696 | 28.5 | 27.7 (5,557) | 36.5 | 23.1 |
| FFLogs top 5 | 5 | 40,394 | 38,586 | 29,086 | 33.7 | 31.7 (1,187) | 36.2 | 24.6 |
| other Red Mages in the user's logs | 36 | 38,011 | 36,800 | 28,784 | 29.5 | 27.8 (8,509) | 33.9 | 24.3 |

- The user's crit is what their gear gives (27.7% against about 27.5%). The top 5's clean crit is 31.7%: 3.2 standard deviations
  (1.3 points on 1,187 hits) above it, and each of the five (30.4-34.1%) is above. Top parses are partly picked by luck. Direct hits
  are even.
- **Split of the -9.9%:**

  | Cause | Points |
  |---|---|
  | The party's damage buffs | 1.8 |
  | Crits | about 3.3: about 2 luck (the top 5's side), the rest the party's crit buffs covering more hits |
  | **Execution** | **4.8** |

  The 4.8 points remain with luck and buffs removed. They line up with GCDs per minute (23.1 against 24.6, -6%; against the other
  Red Mages in the user's logs, -3.8% and -4.9%).
- No Dancer partnered a Red Mage in any of these pulls (Devilment 0%).

### Interrupted casts through P2 (`peers ... --casts`, 2026-11-18)

An interrupt is a cast bar whose spell never landed before the player's next cast start (a 2 s cast normally lands about 1.47 s
in). ACT's cancel lines (23) don't decide it. 90 of the user's 408 sat on a cast that was restarted at once and landed, and many
interrupts have no cancel line. FFLogs logs (no cancel lines) are read the same way. `PEER_CAST_LOG=1` lists the user's interrupts.

| | pulls | casts/pull | P1 | P2 | per pull | % of casts | cast time lost/pull | restarted within 1 s |
|---|---|---|---|---|---|---|---|---|
| the user | 24 | 40.0 | 3.58 | 2.38 | **5.96** | 14.9% | 4.7 s | 1.83 |
| FFLogs top 5 | 5 | 35.4 | 0 | 0 | **0** | 0% | 0 | 0 |
| other Red Mages in the user's logs | 36 | 35.8 | 1.19 | 0.56 | 1.75 | 4.9% | 1.4 s | 0.56 |

- **Quick restarts.** The user had 666 casts restarted within 1 s over all their pulls. The other Red Mages had 116 over a similar
  number of pulls. The gaps spread over 0.1-0.7 s and the second cast always landed: a cast started just as the player stopped or
  started moving.
- **Cost.** 4.7 s of casting a pull is about 2 of the ~10 GCDs a pull the user is behind the top 5 on.

## The two cross-room runs (`moves`, 2026-11-18)

`moves all rdm --anchor=<cast>#n --win=a,b`: the user's longest standstill-to-standstill journey in the window. Steps are joined
across stops under 2.5 s, so a run around the edge stays one journey. Route: "middle" if it passes within 6 y of the centre, else
"edge" clockwise or counter-clockwise. Times are from the cast's start.

**P1, the second Graven Image** (cast at about 1:17.6; `--anchor="Graven Image#2" --win=9,25`; 419 of 428 pulls 15 y or more).
You wait at the north spot (y about -12), then run to the south (y about +10), down the middle or counter-clockwise around the west
edge. Since 10/20 (159 runs):

| route | pulls | start (p10-p90) | end | duration | moving | path |
|---|---|---|---|---|---|---|
| middle | 103 | +10.8 (+10.3-+11.1) | +15.1 (+14.6-+20.1) | 4.5 s | 3.1 s | 27 y |
| edge CCW | 56 | +10.5 (+10.3-+11.0) | +19.7 (+17.7-+21.7) | 8.8 s | 5.4 s | 47 y |

- **Start.** +5.5 s after the third Blizzard III Blowout's cast start (p10-p90 +4.4-+6.0). That is about 0.8 s after the Blowout
  resolves (4.7 s cast), and 4.4 s before Revolting Ruin III #2 starts.
- **Early runs.** Before 10/20, a few started from somewhere other than the north spot.

**P3, Bowels of Agony** (Chaos, cast at about 7:25.5; `--anchor="Bowels of Agony#1" --win=0,17 --min-disp=8`). You stand a few
yalms east of the centre and run to the wall, a different way each time (N, S, W, SE, NE, SW). Chaos moves from the centre to a
corner during it, but not one that maps to your direction.

| pulls | start (p10-p90) | end | duration | moving | displacement |
|---|---|---|---|---|---|
| 16 since 10/20 | +8.5 (+7.5-+9.9) | +13.9 (+13.0-+16.7) | 5.8 s | 3.4 s | 16.7 y |
| all 23 | +9.2 (+7.5-+12.1) | +14.6 | 5.4 s | 3.3 s | 16.2 y |

- **Start.** About 3.8 s after Bowels of Agony resolves (4.7 s cast). The first Thunder III starts 8.7 s later (+17.1).
- **Markers.** No head marker, tether or enemy status lands on you in the window.

### Both Acceleration charges for the two runs (`optAccelForRuns`, RDM_ST.json, 2026-11-18)

User: "Ensure that both charges of Acceleration are available during extended movement."

- **The guard.** No Acceleration press while the spent charge would still be recharging when a run starts (55 s a charge, one at a
  time, +1 s margin). Moving before the run uses Swiftcast, else holds the cast. The plan layer's `gcdHeld` and look-ahead mirror it.
- **Run start (`runIn`).** Timed 0.5 s before the 10th-percentile start of the user's run:
  - second Graven Image: #2 + 9.8 s, #1 + 60.8 s, before that 87.3 s of combat;
  - Bowels of Agony: + 7.0 s, Aero III Assault + 68.2 s, Light of Judgment #3 + 115.4 s.
- **Why the extra Phase 3 anchor.** With one charge already recharging, spending the other leaves both back only up to 110 s later.
  Aero III Assault alone left 41% of the Bowels runs with one charge.

`run all rdm --ab=optAccelForRuns=0 --seeds=3`, 909 pulls. The run probes count Acceleration charges at the run's start, then
presses in the 12 s after:

| run | | both charges | Accelerations | GCDs | cancels |
|---|---|---|---|---|---|
| second Graven Image (2,322 runs) | guard | 100% | 1.87 | 4.83 | 0.03 |
| | off | 0% (99% none) | 0.01 | 3.15 | 0.15 |
| Bowels of Agony (180 runs) | guard | 100% | 1.90 | 5.01 | 0.05 |
| | off | 3% | 0.62 | 4.14 | 0.14 |

Potency per minute, guard against off:

| pulls | guard against off |
|---|---|
| all | **+0.32%** |
| Phase 1 only | +0.70% |
| 3:20-9:00 | +0.02% |
| 9:00+ | +1.44% |
| the user's | +0.20% |

The first 30 s cost about 300 potency a pull: moving early with one charge left, the guard keeps it and uses Swiftcast or holds the
cast. Acceleration uses fall 0.5 a pull, and fill the runs instead.

## Opener clipping and the end of Phase 2 (2026-11-28)

User: "address the oGCD clipping in the opener and optimize for burst at the end of P2 to avoid enrage while retaining
cooldowns for P3 if they're not needed."

**Opener** (`scripts/rdm_opener.py`, the user's 71 Red Mage pulls of Nov 18-28, first 20 s): 52 GCDs started 0.08 s or more
late with oGCDs before them. 42 were the window after the Dualcast Verthunder III with Manafication, Embolden and the user's
hand-pressed Corps-a-corps (a third weave, 0.10-0.22 s); the rest also had that dash on top of the rules' weaves (Fleche +
Corps-a-corps after Enchanted Zwerchhau, 0.45 s), except four double Engagements after Enchanted Redoublement (0.08-0.10 s).
The rules now keep Engagement's charges in separate windows (replay: +0.01%). Leaving the second weave for the dash
(`optOpenerDashRoom`, Embolden a GCD later) cost -0.17% in the replay, more than the clip (about 0.13 s a pull, -0.05%), so it
is off; Manafication lets the combo start from 25 y, so the dash can go a window later.

**Phase 2's end** (`scripts/dmu_p2_end.py`, all of the user's pulls Nov 18-28 that reached Ultimate Embrace #2): Forsaken Kefka
must die before the fourth Light of Judgment, cast 43.7-44.7 s after the third. 32 pulls missed it (0.1-8.7% left, most
1-4.5%); 78 made it, killing him 37.5-44.4 s after the third (median 41.9, about 2 s to spare). Aero III Assault and Phase 3
come at fixed times whatever his HP. The user's 2-minute burst lands at +130-138 from the Forsaken, with the party's buffs, and
comes back with theirs in Phase 3 (+254-259).

The replay now scores no damage on a target at 0 HP (Kefka stays targetable a few seconds after he dies) and reads `ttk` from
the logged HP (it was always 999); `run --ab` prints the potency landed in the 44 s before the check and in Phase 3.
`optP2Check` (on) against off, 153 pulls: before the check 15,167 vs 15,159 a pull (the movement Acceleration charge, where
the Bowels of Agony reserve allows it), Phase 3 even. Two stricter versions were worse: "he'll die anyway" by ttk x 1.15 + 1 s
cut 845 potency before the check in 27 of 32 pulls (ttk runs short in the party's burst), and "ttk under 3 s and under 1%"
121 in 7, for +536-1,461 in Phase 3. Holding Embolden or Manafication into Phase 3 would put them 60 s out of step with the
party's buffs for the rest of the fight; the short cooldowns are back by Phase 3 anyway.

## Mana lost to the cap (2026-12-31)

User: "address the RDM mana overcapping." `scripts/rdm_mana_overcap.py <your ACT log>` reads your gauge lines and counts
what each spell would have put over 100. Dec 27-31, 21 pulls, 156 minutes: 249 mana lost (1.6 a minute), 208 of it on
Resolution, Scorch, Verholy and Verflare at the 4:00 and 8:00 bursts, none at 2:00 or 6:00. Both follow a phase change
(`scripts/rdm_transition_state.py`): Kefka is back at 3:29 with about 55|55 and Embolden 34 s away, Chaos and Exdeath at
7:08 with about 28|30 and Embolden 56 s away. From there the gauge climbs 1.2 a second with no paid combo (the file
started none under 70, then 100, in Embolden's last 40 s and 17 s, and none that left less than about 53), comes to
Manafication at about 90|90, and the free combo's finishers (+19 to the lower colour, +8 to the higher) run it into the cap.

What the burst needs at Manafication is 31 of the lower colour and 42 of the higher (42|42 on an even gauge): the free
combo's finishers make that 50|50 before the paid combo starts. A paid combo costs 31 | 42 net and takes 12.7 s. The file
now starts one outside Embolden whenever the burst stays covered (`optBurstMana` 42):

- far from Embolden, once it leaves 42 at 0.8 a second regained: 64 at 35 s, any 50|50 from 53 s;
- in Embolden's last 24 s, from 73|73: it leaves 42 | 31, the free combo's Verholy or Verflare evens that and Scorch and
  Resolution make it 50|50;
- none in Embolden's last 15 s (the old file started one at 92 or more however late, and Manafication then came after
  Embolden).

`run all rdm` now prints the mana lost, what each Manafication started on, the bursts short of a second combo, late second
combos, finishers and potency inside Embolden; `RDM_BURST_DEBUG=1` adds a line a burst and the mana lost by time of pull.
Old file -> 42 | 50, the user's Dec 24-31 pulls (21 pulls, 5 seeds):

| | old | 42 | 50 |
|---|---|---|---|
| mana lost per 10 minutes | 28.5 | 7.2 | 13.4 |
| potency a minute | 16,674 | 16,946 | 16,897 |
| Phase 1 / Phase 2 / after, a replay | 46,736 / 38,146 / 68,970 | 46,866 / 38,877 / 71,540 | 46,866 / 38,764 / 70,992 |
| the 4-minute burst (236-266 s) | 12,338 | 12,531 | 12,522 |
| potency inside Embolden, a burst | 10,390 | 10,468 | 10,493 |
| finishers inside Embolden, a burst (all six) | 5.19 (141 of 305) | 5.25 (130) | 5.27 (127) |
| bursts short of the second combo at Manafication | 10 | 10 | 10 |
| Manafication after Embolden | 20 | 0 | 0 |

Every Red Mage pull since Oct 18 (247 pulls, 3 seeds): lost 13.5 -> 4.6 per 10 minutes, potency +0.7% (Phase 2 +1.3%),
Manafication after Embolden 105 -> 0, late second combos 48 -> 40.

What is left (about 2 at 4:00 and 7 at 8:00 a pull in the replay) is the case where the gauge is under 73 at the last
GCD that can still start a combo 15 s before Embolden: a combo there would leave the burst short. Tried and dropped: a
lower floor (38-40) and a faster regain (1.0-1.2 a second) spend that case but left 17-19 bursts short against 10 and
made 6-7 second combos late against 1; starting as late as 13 s lost less (6.0) for fewer bursts with all six finishers
inside Embolden (99 against 118). A combo's worth of Enchanted Reprise is worse than letting the mana cap.

## Mana lost to the cap: the first live pulls and corrected replay figures (2027-01-01)

User: "audit the recent RDM pulls and identify how much mana was wasted from cap". `rdm_mana_overcap.py <log> --bursts`
now splits pulls by the log's combat flag (line 260; the 25 s gap merged pulls re-pulled within 30 s) and prints a line
for each Embolden: the gauge at its Manafication, the paid combos in the 60 s before, finishers inside, mana lost.

Jan 1, from the user's gauge lines:

| | old file (9 pulls, 58 min, 12:32-14:31) | new file (3 pulls, 29 min, 14:51-15:22) |
|---|---|---|
| mana lost | 117 (2.0 a minute) | 26 (0.9 a minute) |
| a pull past 4:00 | 12, 13, 41, 4, 47 | 7, 11, 8 |
| at the 4:00 burst | 4, 7, 4, 4, 9 | 6, 5, 1 |
| at the 8:00 burst | 8, 6, 11, 0 | 1, 6, 7 |
| at the 10:00 burst | 0, 26, 24 | 0, 0 |
| at the 12:00 burst | 14 | not reached |
| Manafication's gauge at 6:00 / 10:00 | 55-65, or 97-100 with no combo before | 52-63, a paid combo 32-57 s before |

One point of mana is worth about 14 potency (a combo's 3,530 potency against 12.7 s of spells at about 163 a second, for
100 mana): the old file's loss was about 0.2% of the damage, the new file's about 0.08%.

What is left is at 4:00 and 8:00, and no rule can spend it:
- 4:00: back from the phase change at 3:29 on 44-57 with Embolden 34-39 s away. The gauge is under 50|50 for the first
  seconds and under 73 until Embolden's last 15 s (68|68 at 18.5 s, 74|73 at 13.5 s), so Manafication starts on 82-87.
- 8:00: from about 7:17 to the burst the user is 7-18 y from the boss (Bowels of Agony); the gauge goes from 36 to 86-91
  with no melee range at all. The burst's free combo itself is pressed from range (Manafication's reach).

Corrections:
- The replay kept mana stacks through spells. The user's logs show a spell drops them (Jolt III and Grand Impact cast on 2
  stacks, next gauge line 0). With stacks stuck above 0 after a combo left unfinished (the target out of reach after
  Riposte) the file's `busy` never cleared: no Manafication, no combo, the gauge at the cap for the rest of the pull.
  Fixed in RdmSim. Figures again, old file -> new file (42) | 50:
  - Dec 24-31 (21 pulls, 5 seeds): lost per 10 minutes 17.3 -> 7.2 | 13.4; potency a minute 16,748 -> 16,946 (+1.2%) |
    16,899; Phase 1 +0.3%, Phase 2 +1.9%, after +2.0%; Manafication after Embolden 20 -> 0. (First written as 28.5 -> 7.2
    and +1.6%.)
  - Every pull Oct 18 - Dec 31 (247, 3 seeds): 12.3 -> 4.6; 16,676 -> 16,795 (+0.7%).
  - Jan 1 (12 pulls, 5 seeds): 13.0 -> 5.7; 16,407 -> 16,441 (+0.2%).
  - The two finished pulls on the new file alone (10 seeds): 23.3 -> 5.0, but 16,623 -> 16,454 (-1.0%), with 1.4-2.5
    fewer GCDs a replay: a combo started just before the logged player walks out of reach waits on Zwerchhau. `comboBy`
    20 / 25 (no late combo) gives 16,526 / 16,528 there and loses 10.1 / 12.2; on the other sets it is within 0.2%.
    The replay walks the path of a player who was not in a combo, so it overstates this; live, 13 of 777 combo steps
    since Dec 27 came more than 3 s late (one, 8.7 s, at 9:30 of the 15:02 pull) and one combo was left unfinished.
- `install_rules_out_of_combat.sh` read "out of combat" when the last 3 MB of the log held no combat flag, which is any
  pull longer than about 2.5 minutes: the Jan 1 install went in 2:29 into a pull. It now reads back to the last flag.

New in `run all rdm`: `--since` / `--until` (pulls by local start time), and with `RDM_BURST_DEBUG=1` a `PULLMANA` line a
replay (mana lost by 30 s, GCDs, potency by minute).

## Manafication late at the 4-minute mark: the burst without a weave window (2027-01-01)

User: "figure out why manafication didn't go off at the 4 minute mark, forcing a manual trigger on the 2nd to last pull",
then "do it" for the fix. `scripts/rdm_press_timeline.py` on the 15:02 pull:

- 2:00.1 a Swiftcast Verthunder III on the move, Manafication ready, Embolden 2.7 s away; then four Vercure casts on a party
  member cancelled by movement (2:02.7-2:04.5) and nothing woven.
- 2:06.2 Embolden with no GCD rolling (the file only weaves it: a hand press), 2:06.9 a paid combo (Embolden up, 50|50 is
  enough), Manafication at 2:16.4 after Scorch (Resolution lost; the file forbids that press).
- Manafication (110 s) was back at 4:06.4 and went at 4:07.4, Embolden at 4:08.0: the 4-minute burst 5 s late with 3 of 6
  finishers inside Embolden, and every later burst 5 s late (6:08.6, 8:10.1, 10:14.7).

Dec 28 19:26 went the same way (a hand Riposte just before Embolden on the move). Manafication after Embolden: 2 of the
110 bursts since Dec 27. The gap, in the old file and the Dec 31 one alike: Manafication and Embolden were weave-only
(nothing to weave behind = no burst from the button), and nothing put Manafication ahead of a paid combo once Embolden was
up.

`RDM_ST.json` now has `noWeave` (the GCD ready or in its queue window, not casting, the next spell not instant) and two
rules without a weave right behind the woven ones: Manafication whenever Embolden is up and it is ready, or in Embolden's
last 5 s after 0.5 s of movement within 20 y (its free combo is instant and reaches that far; Embolden is then woven after
Riposte or Redoublement); Embolden on the move only, when Manafication is more than 5 s from ready or held and no free
combo is about to start.

The incident through the replay (`RDM_HAND="idle=115.95-126.2,Embolden=126.2"`: the rule button left alone between those
seconds, Embolden pressed by hand at 2:06.2; new in RdmSim):

| | before | with the rules |
|---|---|---|
| after the hand Embolden at 2:06.2 | paid Riposte 2:06.2, Manafication 2:17.0 | Manafication 2:06.2, free Riposte 2:06.8, paid combo 2:17.6 |
| the 4-minute burst | Embolden 4:06.2, Manafication 4:07.6 | Manafication 4:03.3, Riposte 4:03.9, Embolden 4:06.2 |

The replay cannot press by hand in `run`, so only the on-the-move half shows there (RdmSim's `movingTime` is now the logged
movement, it was 0). Rules before -> after:

| | potency a minute | all six finishers inside Embolden | the rule fires |
|---|---|---|---|
| every pull Oct 18 - Dec 31 (247, 3 seeds) | 16,795 -> 16,805 | 682 -> 761 of 1,620 | in about one pull in seven |
| Jan 1 (13 pulls, 5 seeds) | 16,489 -> 16,523 | 73 -> 88 of 190 | 3 |
| Dec 24-31 (21 pulls, 5 seeds) | 16,946 -> 16,903 | 130 -> 138 of 305 | 2 |

The Dec 24-31 loss is one pull (Dec 28 20:23): the 6:00 burst starts 3 s sooner on the move, the gauge is at 50|50 a
little sooner after it, and in 4 of 5 replays a paid combo then starts at 7:12, just before the Bowels of Agony run, and
waits 20 s on Redoublement (185 GCDs against 200). That is the stall of the section above, not these rules; it is the
largest single cost left in the file.
