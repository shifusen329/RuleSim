# Ninja in the rule replay (2026-12-13)

The replay gained a Ninja model (`src/RuleSim/NinSim.cs`, commands in `NinCommands.cs`). It was built before any Ninja rule
file existed, so it is driven here by `fixtures/nin/NIN_Simple.json`: WrathCombo's Ninja *Simple Mode - Single Target*
written as Custom Rules, with the pre-pull Suiton and Kassatsu of Advanced Mode's level 100 openers.

```
dotnet RuleSim.dll run all|<log> nin [--me=HEX] --rules=<repo>/fixtures/nin --select=NIN_Simple.json [--by-action] [--lost] [--idle] [--fires]
dotnet RuleSim.dll timeline <log> <pull> nin [--me=HEX] [--from=s --to=s] [--trace] [--model] [--gauge-dump=FILE]
```

The default rules folder is WrathCombo's examples and the default file `NIN_ST.json`, for when that file exists.

## What the model holds

- **Mudras and Ninjutsu.** Two shared charges of 20 s. The Mudra status carries the value the game reports and Wrath reads
  (first mudra Ten 1, Chi 2, Jin 3; the second times 4; the third times 16; 255 after a repeat), so a rule file sequences a
  Ninjutsu with `buffStacks(Mudra)`. Kassatsu pays for one Ninjutsu and adds 30%. Ten Chi Jin runs its own three steps and
  locks everything else out. Anything other than its Ninjutsu breaks a mudra.
- **Gauge and procs.** Ninki, Kazematoi, Raiju Ready (lost to any melee weaponskill), Bunshin's five shadow hits, Phantom
  Kamaitachi Ready, Meisui's bonus and Higi (both spent by the first Bhavacakra or Zesho Meppo).
- **Timing.** Weaponskills on the logged player's skill-speed GCD, mudras 0.5 s, Ninjutsu 1.5 s, Ten Chi Jin's first two
  1.0 s.
- **Debuffs.** Kunai's Bane (+10% to your hits on that enemy) and Dokumori (+5%), on every enemy the hit reaches.
- **Score.** Potency x Kunai's Bane x Dokumori x other players' raid buffs. Positionals come from the log's geometry and
  True North on a real ACT log, and are assumed hit on an FFLogs rebuild (`--pos`).

Not modelled: auto-attacks, the shadow's lower pet damage, Doton's ground damage, Shukuchi's movement, and the lag between a
mudra press and its status showing (live, Wrath waits a press; here the status shows at once).

## Numbers taken from data, not tooltips

From the buff events of the five top FFLogs Ninjas in Dancing Mad (`scripts/nin_profile.py` lists the fights):

| Effect | Tooltip | Measured from the press |
|---|---|---|
| Kunai's Bane | 15 s | 16.25 s |
| Dokumori | 20 s | 21.0 s |
| Shadow Walker | 20 s | 20.1 s |
| Higi | 30 s | 31.0 s |
| Meisui | 30 s | 30.6 s |
| Tenri Jindo Ready | 30 s | 30.4 s |
| Raiju Ready | 30 s | 30.7 s |
| Phantom Kamaitachi Ready | 45 s | 45.1 s |
| True North | 10 s | 10.5 s |

The same events show Phantom Kamaitachi takes no Bunshin stack, a Raiju does, and Meisui and Higi end on the first
Bhavacakra or Zesho Meppo. Potencies, recasts and charges are the game data's (`tools/GameDump --job=30`).

## Checks

1. **Gauge against the game.** The user's level 100 dungeon run on Ninja (2026-12-13, a real ACT log) was run through
   the model action by action and set against the log's own gauge lines (`scripts/nin_gauge_check.py`): of 220 actions the
   change in Ninki matched for 99.5% and in Kazematoi for 98.6%. The four misses are gauge carried in from the pull before.
2. **Nothing impossible.** The five top Ninjas' kills (about 2,400 actions) run through the model with two events it calls
   impossible, both a tenth of a second past a buff's end: one Meisui and one Phantom Kamaitachi.
3. **Scale.** The Simple Mode port against those five players' own play, scored by the same table:

| Ninja | Rules, potency/min | Logged | Difference |
|---|---|---|---|
| Legendary Ash | 22,237 | 22,523 | -1.3% |
| Shizu Kachan | 22,510 | 23,423 | -3.9% |
| Telinck Volant | 22,332 | 23,037 | -3.1% |
| Vergil Snow | 21,822 | 22,507 | -3.0% |
| Wrath Ocean | 22,178 | 22,739 | -2.5% |
| All five | 22,216 | 22,846 | -2.8% |

   GCDs per minute are equal (28.09 against 28.03), and so are the counts of Kunai's Bane, Dokumori, Kassatsu and Ten Chi
   Jin. Where Simple Mode trails: 43.6 Raiton a kill against 46.6, 39.4 Fleeting Raiju against 44.4, 3.2 Raiju stacks lost
   against 1.0, 2.8 mudras started and left to run out (as a target leaves), 18.4 Throwing Daggers against 2.0, and 47.0% of
   its potency inside Kunai's Bane against 50.1%.

## Where the 2.8% is (potency per kill, rules against logged)

| Action | Rules | Logged | Difference |
|---|---|---|---|
| Fleeting and Forked Raiju | 32,157 | 38,765 | -6,608 |
| Raiton | 40,587 | 42,666 | -2,079 |
| Goka Mekkyaku, Hellfrog and Deathfrog Medium (two bosses in Phase 3) | 0 | 5,422 | -5,422 |
| Hyosho Ranryu (where they cast Goka Mekkyaku) | 39,106 | 37,240 | +1,866 |
| Throwing Dagger | 3,807 | 404 | +3,403 |
| Spinning Edge, Gust Slash, Aeolian Edge, Armor Crush | 128,428 | 129,915 | -1,487 |
| Kunai's Bane and Dokumori (how many enemies they reach) | 22,731 | 20,665 | +2,066 |
| Everything else | | | -2,300 |

`nin_top5.sh <logs> --by-action` prints it. Around the downtimes (`nin_profile.py --gaps`) the five make their mudras while
the boss is away and come back with the Ninjutsu ready, spend Bunshin, Meisui, Tenri Jindo and Dream Within a Dream as the
boss leaves or just before it returns, and reach for Forked Raiju before a gap.

## How the button is pressed: lag, the queue, and Rabbit Medium

Live, the Mudra status shows a moment after the press, and a GCD pressed in the last half second of a recast is queued as
that press chose it. A rule file that says "no Mudra: press Ten" presses Ten twice, and the second makes a Rabbit Medium.
The replay can press that way: `--press=MS` (the gap between presses), `--queue=500`, `--lag=MS` (statuses shown late).
`nin_top5.sh <logs> stress` runs four settings. The fixture, with and without the waits that Wrath calls its anti-Rabbit
option (`optLagGuard`):

| Pressing | With the waits | Without |
|---|---|---|
| every step, no lag (the default) | -2.8%, 0 Rabbit Medium | the same |
| a held key (33 ms), 150 ms lag | -2.9%, 0 | 1.0 a kill |
| mashing every 250 ms, 200 ms lag | -5.4%, 0 | |
| mashing every 400 ms, 300 ms lag | -6.6%, 0 | -37%, 30.8 a kill |

The loss that remains with slow presses is stale decisions, not broken mudras.

## NIN_ST.json and DMU_Mit_NIN.json (2026-12-13)

WrathCombo's `NIN_ST.json` (level 100) with its Dancing Mad plan layer `DMU_Mit_NIN.json`, on the same five kills
(`nin_top5.sh <logs>`; positionals assumed hit and no movement seen, as for every rebuild):

| Ninja | Rules, potency/min | Logged | Difference |
|---|---|---|---|
| Legendary Ash | 22,784 | 22,523 | +1.2% |
| Shizu Kachan | 23,247 | 23,424 | -0.8% |
| Telinck Volant | 23,070 | 23,038 | +0.1% |
| Vergil Snow | 22,582 | 22,507 | +0.3% |
| Wrath Ocean | 22,967 | 22,739 | +1.0% |
| All five | 22,930 | 22,846 | +0.4% |

The Simple Mode fixture is at -2.9% on the same build. By phase the file is +0.6% in Phase 1, -1.9% in Phase 2, +3.6% in
Phase 3, +0.6% in Phase 4 and -2.5% in Phase 5 against the players. Phase 3's lead is the two-boss rule (`optTwoTargets`:
Goka Mekkyaku, Hellfrog and Deathfrog Medium when a second enemy is in reach): with it off the file is at -0.6% overall. It
makes 47.2 Raiton and 45.6 Fleeting Raiju a kill (the players 46.6 and 44.4), loses 1.0 Raiju stack, and throws 12.0 daggers
(the players 2.0) where the logged position is out of melee at the replay's own GCD times.

What moved the number, each measured by an A/B on these kills:

| Change | Effect |
|---|---|
| The buff-rush opener instead of "4th GCD Kunai's Bane" (`optOpener`) | +1.2% |
| Kunai's Bane in any weave after the opener, not only a late one (it slipped 0.7 s a minute and lost the 19th) | +0.5% |
| Dancing Mad's timed gaps: mudras made while the boss is away, no mudra into a leaving boss, Bunshin held for the return (`optDowntimePrep`) | +0.7% |
| Phantom Kamaitachi kept for a disengage while its Ready outlasts the next Kunai's Bane (`optHoldKamaitachi`) | +0.7% |
| Two enemies in reach (`optTwoTargets`) | +0.8% |
| Raiton before Raiju inside Kunai's Bane unless two stacks are up | +0.2% |
| A Bhavacakra before Ten Chi Jin "to make room for Meisui" | -0.8%, dropped |

Pressed like a person (`nin_top5.sh <logs> stress`): a held key with 150 ms of status lag +0.3%; mashing every 250 ms with
200 ms -1.6%; every 400 ms with 300 ms -2.9%; no Rabbit Medium in any of them. With `optLagGuard` off the last makes 43 a
kill.

The plan presses 6.6 Feints and 7.6 Shade Shifts a kill; every Shade Shift takes its full 20% of max HP, and the damage is
unchanged with the plan on.

The gap times in `NIN_ST.json` come from `scripts/dmu_target_gaps.py` over 193 pulls (the user's 183 of December 2 to 13
and ten top kills): no player damage on any enemy from the 3rd Graven Image +13.3 s to +19.6, the 3rd Mystery Magic +15.9
to +26.8, the 3rd Light of Judgment +44.8 (2nd Ultimate Embrace +9.1 to +55.3) and the 2nd Ultima Upsurge +4.9 to +36.1;
the returns spread by 0.3 to 0.6 s.

On the user's own level 100 dungeon boss (a real ACT log, geometry and movement on, a held key with 150 ms lag) the file
runs the opener without a countdown, True North before an off-side finisher, and no Rabbit Medium.

## Two fixes to the world that the Ninja needed

- **A target has to be there.** The replay took a boss as targetable from the log's flags. Dancing Mad keeps untouchable
  copies of its bosses on the field, and an FFLogs rebuild keeps a boss targetable after it leaves on a timer (Phase 4 ends
  5 s into Ultima Upsurge #2). The replay attacked for 33 s the real player couldn't, and area attacks hit three "enemies".
  A Ninja's target and area targets now need a player's damage on them between 0.3 s ago and 2 s ahead. An area attack
  reaches an enemy whose centre is in its radius: the five players' area attacks really hit 257 enemies, that rule says 263,
  and "hitbox edge in the radius" says 280. With it, Phase 4
  scores 48,270 against the logged 49,582; before, 57,000 against 48,000. The Samurai and Gunbreaker replays still use the
  flags.
- **Limit Breaks.** The logged player's Limit Break (cast and animation lock) stops the replay as well.

## Open

- Ten Chi Jin ends when the logged player moves (`--tcj-break`): on for real logs, off for rebuilds, whose positions come
  only with events (there the rules see no movement at all). `NIN_ST.json` starts it only while standing still.
- The Mudra status is taken to last 6 s from the first mudra: none of 367 Ninjutsu in the five kills came later than 5.7 s
  after its first mudra, so a later mudra isn't taken to refresh it.
- The Ninja's pulls run in parallel; the Samurai replay's static hitbox caches are read once under a lock (they raced).
- The level is 100 throughout. Synced content replays, but its numbers mean nothing.

## The first live pulls (2026-12-14)

The user's first day on `NIN_ST.json`: four Dancing Mad pulls (20 minutes, the longest to 11:50 in Phase 3), nine M3S
pulls and nine alliance raid pulls, 117 minutes in all. `scripts/act_runs.py --job NIN --out` cuts the runs,
`scripts/nin_audit.py` reads the live presses, `scripts/nin_live_bench.sh` replays the rule file over the same pulls.

What the logs show:

- **The key is pressed well.** Weaponskill to weaponskill is 2.10 / 2.14 s (the log's time steps), mean 2.13, the same as
  the five top Ninjas (2.12 to 2.13), with one or two abilities woven in or none. Time over the lock is 1.5 to 2% of a
  Dancing Mad pull, most of it two step-outs for the Gravitas puddles at 1:25 and 1:44. Mudra steps are 0.49 s; no mudra
  sequence of the rule file's own made a Rabbit Medium.
- **Three Rabbit Mediums, each from an ability between a mudra and its Ninjutsu:** a potion between the countdown's mudras
  and the Suiton (Dancing Mad, the pull then opened 3 s late), a Shukuchi 1.7 s after Chi (M3S, the Ninjutsu was being
  held for an absent boss), and a Feint 0.4 s after Chi (M3S; a hand press or the Mudra status blinking as its value
  changed, the log can't tell).
- **Positionals:** 141 of about 640 finishers missed. Aeolian Edge from the flank and Armor Crush from behind are a third
  of them: the file chose the finisher by Kazematoi and the burst, not by where the player stood.
- **True North before the opener's burst** (after Gust Slash, with Ninjutsu and Raiju next): it ran out unused and took
  the weave Dream Within a Dream needed.
- **Kunai's Bane comes 61.2 s apart** in the long pull (60.0 to 60.3 for the top five, 60.4 for the same file in the
  replay): 0.1 to 0.8 s is the wait for the next weave slot, the rest is being out of melee range when it comes up (2.1 s
  at 4:09 and 3.9 s at 6:12 in Phase 2, the same spots in two pulls). It cost the 12th use and left the windows before
  the gaps at 3:18 and 6:22 half used.
- Against the replay of the same file on the same pulls the logged play is 3.4% behind (4.0% in Dancing Mad): deaths,
  those late Kunai's Banes, and the idealised weaves of the replay.

What changed in `NIN_ST.json`, each measured on those 117 minutes and on the five top kills:

| Change | Live pulls | Top five |
|---|---|---|
| The finisher follows where you stand with 1 to 3 Kazematoi; True North for any finisher that would still miss, only when the finisher is the next weaponskill | positionals missed 139 to 82, +0.1% | unchanged (positionals are assumed there) |
| A mudra pressed in the last 0.9 s holds every ability while its status isn't showing (all six mudra ids; the plan and the Shukuchi file too) | unchanged | unchanged, no Rabbit Medium in the stress run |
| A pre-pull mudra broken by another action is cast out as Rabbit Medium with 3.2 s or more left, and the Suiton made again | not replayable | |

Tried and dropped: Dream Within a Dream ahead of Ten Chi Jin (-0.7% on the top five), Bunshin held for Kunai's Bane in
the opener (-0.7% on the live pulls: short pulls lose shadow hits), Dokumori 3 to 4 s ahead of Kunai's Bane (-0.1%), no
Ninjutsu started in the second before Kunai's Bane (+0.1% and -0.1%), and an opener with Kunai's Bane after the first
weaponskill (+0.05% and -0.2%).

`NIN_Shukuchi.json` gained `optMudraGuard` (off by default): the button does nothing during a mudra or Ten Chi Jin.

## The second evening (2026-12-14, 21:18-21:35: four Dancing Mad pulls on the changed file)

- Positionals hit 52 of 59 (88%; 72% the evening before). No True North before the opener's burst.
- **A potion between Jin and the Kassatsu Ninjutsu** (0:06.2, pressed by hand) turned the opener's Hyosho Ranryu into a
  Rabbit Medium. Second potion Rabbit in nine pulls; rules can't press items, and can't stop a hand press.
- **The Gravitas puddle drops.** The second Graven Image starts at 77.3-77.7 s in all eight pulls; the player is out of
  melee range from about 8.6 to 11.4 s after it and again from 26.9 to 29.9 s, and a weaponskill came due in both in every
  pull: 1.1-2.1 s late each time (3.6 s a pull, three of four pulls a whole GCD at the first). The five top Ninjas don't
  leave melee range there. `optGravitas` keeps one mudra charge from 1:10 so the out-of-melee Raiton rule has one at the
  first drop (it leaves the 1:05 Kunai's Bane), and holds Phantom Kamaitachi from the 1:34 Bunshin for the second.
  Replay: +0.5% on those four pulls, +0.1% on all eight, nothing on the top five.
- **An opener that starts out of melee** (the pre-pull Suiton is cast from range): one pull made a Raiton and a Raiju on
  the way in and put Kunai's Bane at 9.3 s; the others threw a dagger and had it at 6.4-6.5 s (4.5 s when in range at
  the pull). Now: no Raiton before the first Kunai's Bane, Dokumori after the dagger (8 y) and Kunai's Bane after
  Spinning Edge: 3.9 s in the replay, and every later one 2 s earlier. Scored with `--tcj-break=0` (+0.1%): shifted by
  2.5 s, the rules' Ten Chi Jin meets movement the logged player made before their own, which is the replay's artifact.

## Dokumori against the party's raid buffs (2026-12-14)

`scripts/nin_doku_drift.py` on the user's eight Dancing Mad pulls (party buffs: Chain Stratagem, Searing Light, Arcane
Circle, and Battle Voice and Radiant Finale or Technical Finish):

| Dokumori | Pulls | Drift on a 120 s clock | The party's own drift | Party buffs before it (median) | Of their 20 s covered |
|---|---|---|---|---|---|
| 1 (opener) | 8 | 0 | 0 | 1.6 s | 91% |
| 2 (2:00) | 6 | +1.4 s | +0.5 s | 2.7 s | 86% |
| 3 (4:00) | 3 | +3.9 s | +1.7 s | 3.3 s | 81% |
| 4 (6:00) | 1 | +9.4 s | +1.5 s | 8.1 s | 58% |
| 5 (8:00) | 1 | +11.3 s | +2.1 s | 9.5 s | 52% |
| 6 (10:00) | 1 | +13.2 s | +3.0 s | 9.4 s | 47% |

The file pressed Dokumori 2.2 s before Kunai's Bane came back, so it waited 1.2-5.0 s past its own cooldown every time
and took on all of Kunai's Bane's slip (weave-slot waits, and out of melee range at 4:09 and 6:12). The other players'
damage inside its 21 s, over the eleven later presses: 82.1M as pressed; +5.4% had each been pressed as it came up; +13%
on a 120.5 s clock from the first; +18.6% at the best start (windows 4 to 6: +40% to +107%).

Change: with two of the party's raid buffs up and Dokumori ready it goes at once (`optDokumoriParty`). Replay, own potency
only (the party's gain isn't scored): the user's pulls unchanged, the five top kills -0.4% (Dokumori's 40 Ninki arrives
before Kunai's Bane there). Dokumori simply on cooldown cost them 0.6%.

## The plan's windows against the pulls (2026-12-14, 23:00)

The user, mid-raid: Feint did not go out for Forsaken. `RuleSim.dll plan <log> nin` over the day's twelve Dancing Mad pulls
(M2 in the first eight, M1 in a party with a Samurai after 22:48):

| Window | Slot | Opened | Pressed | Missed, and why |
|---|---|---|---|---|
| Mystery Magic 1 (0:34.5, 3.0 s) | M1 | 4 | 3 | 1: True North took the weave, then a Raiton's mudras |
| Light of Judgment 2 (2:10.0, 2.5 s) | M1 | 3 | 1 | 2: inside the 2:07 burst's Hyosho Ranryu and Ten Chi Jin |
| Forsaken 1 (3:54.0, 1.8 s) | M1 | 2 | 0 | 1: the Suiton mudras for the 4:09 Kunai's Bane (Ten 0.6 s in); 1: pressed by hand 0.8 s early |
| Ultima Blaster (8:26.3, 1.4 s) | M2 | 1 | 0 | 1: opened as a Ten Chi Jin ended; Meisui and Tenri Jindo took the weaves |
| Light of Judgment 1, Ultimate Embrace 1, Wings 2, Thunder III | M2 | 12 | 12 | |
| Shade Shift, all windows | both | 21 | 20 | 1: nothing pressed in it (the pull was ending) |

The Suiton sits on Forsaken's window in every pull: it is made 16 s before Kunai's Bane, which is 4:09, and the window is
3:54.0-3:55.8. The two audits earlier that day never looked at the plan.

Fix (`NIN_ST.json`): no mudra sequence starts before a plan Feint window while Feint is ready and no Feint is on the target
(`planFeintSoon`), and Ten Chi Jin keeps 2.5 s further away (`planFeintSoonTcj`). With the rule files playing the five top
kills (`plan ... --sim --slot=1|2`): every Feint window of both slots is pressed or already covered by the other melee's
Feint; 7.4 Feints a kill (6.8 before) for -0.06% potency. Left alone on purpose: one Shade Shift in five kills (Ultima
Repeater's, behind the Phase 5 opening Ten Chi Jin); holding Ten Chi Jin for Shade Shift windows cost a Ten Chi Jin in 2 of
5 kills (-0.4%).

## The end of Phase 1, and the 2-minute windows (2026-12-14/15)

The user: resources that could be carried into Phase 2 were being spent at the end of Phase 1; then: "See that your fix
does not take high potency cooldowns out of the 2 minute burst window".

Phase 1 ends on a timer and asks only that Kefka is under 15%; Phase 2 ends on a kill check. Each thing spent in Phase 1's
last 15 s was held alone on the five top kills (Phase 2 potency, 66,655 a kill without): Kunai's Bane -6,800, Dream Within
a Dream -330, a Raiju stack -30, Phantom Kamaitachi +50, Ninki +170, Kassatsu (pressed in the last 3 s, Hyosho Ranryu cast
at the return) +400, Bunshin +900. The 60 s cooldowns get three uses in Phase 2 either way.

`RuleSim.dll bursts` then showed what the potency figure hid: with Kassatsu carried, Kassatsu comes back 12 s late for the
rest of the kill, Hyosho Ranryu lands 12-17 s into each 2-minute window instead of 5-7 s, and the 6:00 window has none
(Hyosho Ranryu in a party window 8 of 16 -> 6 of 14 on one kill). Kassatsu is not carried. `optP1Carry` holds Bunshin,
Ninki and Phantom Kamaitachi only: +660 potency in Phase 2 (+1.0%) for 590 less in Phase 1.

The same report on every version, the user's own 12 pulls (their party's windows), in a window / all uses:

| | Before 2026-12-14 | Live | With `optP1Carry` |
|---|---|---|---|
| Ten Chi Jin, Meisui, Zesho Meppo, Tenri Jindo | 35/35, 34/34, 33/33, 35/35 | the same | the same |
| Hyosho Ranryu | 33/59 | 33/59 | 33/59 |
| Kunai's Bane, seconds into the window | +4.0 | +2.9 | +2.9 |
| Potency in a party window, a pull | 33,736 | 33,706 | 33,696 |
| Potency under Kunai's Bane and a party window | 26,601 | 27,649 | 27,682 |

On the five top kills (other parties' buff timings) the evening's changes had put about 5% less potency inside the windows
than before: the opener that follows a dagger (Kunai's Bane 2 s earlier than those parties' buffs) and Dokumori going with
the party's buffs. Both suit the user's party, whose buffs come 1.6 s before their Dokumori.

One standing weakness found: after a missed window (Kefka leaving at Phase 4's end, a 1.5 s slip) Ten Chi Jin went in the
next Kunai's Bane a minute later and stayed a minute off the party's buffs (no Ten Chi Jin in the 14:13, 16:19 and 18:19
windows of one kill). It now waits for the Kunai's Bane that has Dokumori (`tcjEven`): Ten Chi Jin in a party window 44 of
48 -> 46 of 48 as M1 and 41 of 47 -> 45 of 47 as M2 on the five kills.

## A fifth opener, after ranks 2 to 4 (2026-12-15)

Of the five top kills, rank 5 plays Wrath's Buff Rush as written and rank 1 a close variant (Dokumori before Spinning
Edge). Ranks 2 to 4 play none of the four: Dokumori in the first weave, Kunai's Bane after the first weaponskill (2.5-3.2
s), Hyosho Ranryu and Ten Chi Jin back to back. `optOpener` 5 models that (Spinning Edge 1.2, Dokumori 1.8, Kunai's Bane
2.4, Hyosho Ranryu 4.3, Ten Chi Jin, Meisui 8.4, Raiton, Tenri Jindo, Raiju, Dream Within a Dream 12.4, Bunshin 13.0).

Potency with every buff counted (`bursts`), a kill or pull:

| Opener | Five top kills | against 4 | The user's 12 pulls | against 4 | Kunai's Bane |
|---|---|---|---|---|---|
| 1, 4th GCD Kunai's Bane | 378,569 | -1.2% | 101,861 | -0.5% | 8 s |
| 2, 3rd GCD Dokumori | 380,959 | -0.6% | 101,885 | -0.5% | 8 s |
| 3, 3rd GCD Kunai's Bane | 380,557 | -0.7% | 102,235 | -0.2% | 6 s |
| 4, Buff rush | 383,137 | | 102,407 | | 4 s |
| 5, early Kunai's Bane | 383,270 | +0.03% | 102,180 | -0.2% | 2 s |
| 5 with rank 2's Gust Slash, Dream Within a Dream and Bunshin before Hyosho Ranryu | 382,919 | -0.06% | 102,024 | -0.4% | 2 s |

Opener 5 puts the most potency under both Kunai's Bane and the party's buffs (82,728 a kill against 80,428; 28,153 a pull
against 27,682) and slightly less inside the party's windows, so 4 and 5 are level. The default stays 4.


## 2026-12-31: against the Ninja of the user's own parties, and the 3-minute Kunai's Bane

`run <log> nin --me=100F8B72` (Mio Vanderkam, M2, 27 Dancing Mad pulls of Dec 25 and Dec 28, 153 min): the rule files score
+1.1% over that player's own play (+3.1% with `--tcj-break=0`: the rules' Ten Chi Jin is broken 1.4 times a pull by the
logged player's movement), whose GCD slack is 1.9% of active time (`scripts/nin_audit.py`). Same opener (buff rush) and same
4-minute burst. What differs: they never press the Kunai's Bane that comes back at 3:05 (0 of 22 pulls that reach Phase 2),
use Forked Raiju as a gap closer (1.7 a pull; `optForkedRaiju=2` on their movement: +0.3%), spend Bunshin at 3:05, overcap
Ninki by 43 a pull (rules 17), and never press Shade Shift (0 of 79 plan windows).

Kunai's Bane after Dokumori in the even windows from 4:00 on (22 pulls, from `timeline`):

| | median | over 6 s |
|---|---|---|
| that player | 0.7 s | 0 of 47 |
| rules, 3-minute Kunai's Bane pressed | 2.4 s | 8 of 46 |
| rules, `optP1KunaiSkip` | 1.4 s | 1 of 47 |

`optP1KunaiSkip` (default 1), potency per pull by phase, new against old:

| pulls | Phase 1 | Phase 2 | Phase 3 | later |
|---|---|---|---|---|
| that player's 27 | 65,969 / 66,841 (-1.3%) | 34,248 / 33,880 (+1.1%) | 25,396 / 25,548 (-0.6%) | |
| the user's 16 (Dec 10-14) | 64,157 / 64,838 (-1.1%) | 18,938 / 18,659 (+1.5%) | | |
| the user's 32 (Dec 15) | 66,468 / 67,114 (-1.0%) | 36,515 / 36,365 (+0.4%) | 32,123 / 32,075 (+0.1%) | |
| five top kills (fetched Dec 31) | 72,573 / 73,851 (-1.7%) | 67,174 / 66,724 (+0.7%) | 116,905 / 116,732 (+0.1%) | P4 -0.2%, P5 +0.2% |

Phase 3's -0.6% on the first row is Goka Mekkyaku and Hellfrog Medium (whether two enemies are in reach at that moment on
that player's movement), not the window. Rank 1's kill (`bursts`): Kunai's Bane 3.7 s into the 4:01 party window (was 6.9),
potency under both Kunai's Bane and the party's buffs 59,430 (was 50,430), no cooldown leaves a window. `plan --sim` on the
five kills, both melee slots: the same windows pressed and missed as before. Stress run: no Rabbit Medium.

A hold written as `kunaiHold` over a fixed time (150-236 s) cost 7% of Phase 2: Kunai's Bane then went out before
Dokumori, and Kassatsu waited on it. The option instead shows the rest of the file a Kunai's Bane that comes back with
Dokumori (`kunaiIn`).
