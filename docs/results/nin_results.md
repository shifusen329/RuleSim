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
  only with events. Wrath's Simple Mode doesn't check movement before Ten Chi Jin; a rule file should.
- The level is 100 throughout. Synced content replays, but its numbers mean nothing.
