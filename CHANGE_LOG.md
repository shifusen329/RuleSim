# Changelog

Notable changes to RuleSim. It has no versions; entries are by date.

## 2026-12-14

### Added

- **`scripts/nin_audit.py`:** an audit of live Ninja pulls from an ACT log: GCD slack by cause, mudra timing, positionals from the damage lines, Kunai's Bane lateness, abilities pressed inside a mudra.
- **`scripts/nin_live_bench.sh`:** a Ninja rule file replayed over a folder of your own cut runs (real positions and facing), with positionals missed by the rules and by the logged play.
- RuleHarness: checks for `NIN_ST.json`'s positional choice, True North timing, the pre-pull Rabbit Medium recovery and the longer mudra watch, and `NIN_Shukuchi.json`'s `optMudraGuard`.
- `docs/results/nin_results.md`: the audit of the first live pulls and what changed.
- **Dancer replay:** `run ... dnc --gaps[=4]` prints every stretch with nothing to hit: the rules' state at the leave and the return, what they pressed and lost in between, and the logged Dancer's presses; the trace shows the enemies within 15 y.
- RuleHarness: `DNC_ST.json` / `DNC_AoE.json` `optLongGaps` and Phase 2's Esprit and feather check.
- `docs/results/dnc_results.md`: the phase-change audit.

- **`plan <log> nin [--sim]`:** every window of the Ninja's Dancing Mad plan against the logged play (pressed, or missed and why), or with the rule files playing whole kills for either melee slot.
- **`bursts <log> <pull|all> nin`:** the rule files' big cooldowns against the party's 2-minute windows, with the potency landing inside them.
- **`scripts/nin_doku_drift.py`, `scripts/dnc_saber_audit.py`:** Dokumori against the party's raid buffs; what a Dancer pressed instead of Saber Dance.

### Fixed

- **Dancer replay attacked an absent boss.** It trusted the log's targetable flags; it now uses the Ninja replay's rule (an enemy is there while a player is damaging it). On FFLogs rebuilds the rules' lead over the five top Dancers was 4 points too high (Phase 4's 31 s exit), on party logs 1.7. `DNC_HITTABLE=0` restores the old behaviour.

## 2026-12-13

### Added

- **Ninja replay** (`NinSim.cs`, `NinCommands.cs`; `run all|<log> nin ...`, `timeline <log> <pull> nin`):
  - Mudras and Ninjutsu as the game runs them: two shared charges, the Mudra status value Wrath reads (`buffStacks(Mudra)`), Kassatsu, Ten Chi Jin, Rabbit Medium on a repeat.
  - Ninki, Kazematoi, Raiju Ready, Bunshin's shadow hits, Phantom Kamaitachi, Meisui and Higi; Kunai's Bane and Dokumori as debuffs on the enemies they hit.
  - The logged player's own actions run through the same model (`ReplayLogged`), so real play is scored by the same table, with a count of what the model says couldn't have happened.
  - A target counts only while some player is damaging it. FFLogs rebuilds keep a boss targetable after it leaves on a timer, which had the replay attacking through Dancing Mad's Phase 4 exit.
  - The logged player's Limit Breaks stop the replay too.
  - `--press`, `--queue`, `--lag`: the button pressed every so often, GCDs queued as the press chose them, and statuses shown late. A file that would make a Rabbit Medium live makes one in the replay.
  - Results and checks: `docs/results/nin_results.md`.
  - Run against WrathCombo's new `NIN_ST.json` and `DMU_Mit_NIN.json`: +0.4% on the five top kills, no Rabbit Medium in the stress run; RuleHarness checks for the Ninja mode and both files.
  - RuleHarness: the second Ninja mode (`NIN_Shukuchi_CustomRules`), `NIN_Shukuchi.json`, the `away(N)` target kind, and Forked Raiju only under `optForkedRaiju`.
- **`scripts/dmu_target_gaps.py`:** Dancing Mad's downtime timed against the boss's casts (the leave and return anchors for rule files).
- **`fixtures/nin/NIN_Simple.json`:** WrathCombo's Ninja Simple Mode written as Custom Rules, to drive the model. Not a bundled example.
- **`scripts/nin_profile.py`, `scripts/nin_gauge_check.py`, `scripts/nin_top5.sh`:** how a Ninja plays Dancing Mad from a log, the model's gauge against a real log's gauge lines, and the five top kills through a rule file (with a press-and-lag stress run).

## 2026-11-28

### Added

- **Healing in RuleSim.Actions** (roadmap stage 1, first half):
  - An action's result lists its heals (`ActionResult.Heals`): potency after the caster's and the target's healing modifiers, and whose stats it runs on. Benediction heals to full, Essential Dignity grows with what its target is missing, Horoscope's second press heals its holders, and Microcosmos returns half the damage taken under Macrocosmos.
  - Direct heals for the four healers, and Clemency, Equilibrium, Second Wind, Curing Waltz and Vercure.
  - `Healing.RegenTick`: every regen the party holds, per member, for the server's 3s tick.
  - New statuses: the regens (Regen, Medica II/III, Aspected Benefic/Helios, Helios Conjunction, Opposition, Wheel of Fortune, Kerakeia, Physis II, Whispering Dawn, Seraphism, Equilibrium, Aurora), Asylum, Divine Benison, Aquaveil, Intersection, Eukrasian Diagnosis, Haima, Taurochole, Krasis and Autophysis.
  - Pneuma's heal is its follow-up action (27524). A circle aimed at a party member is centred on them (Cure III).
  - The trace test now checks who is healed: for every traced action the rules heal with, the resolver heals exactly the targets the server's heal entries name.

### Fixed

- **Astrologian follow-ups in RuleSim.Actions:**
  - **Horoscope** (16557) puts Horoscope (1890) on the party around, a Helios turns each holder's into Horoscope Helios (1891), and the second press (16558) ends both on everyone. It had no rules, so the button never changed to its second press.
  - **Microcosmos** ends Macrocosmos on the whole party, not only on the Astrologian.
  - **Lightspeed** is granted with the param the server sends (65511, its 2.5s off cast times) instead of 0.

## 2026-11-03

### Added

- **`RuleSim downtime <log>... [--zone=1363] [--min=30] [--detail]`:** when the party had nothing to hit, for each pull, worked out three ways:
  - **meter:** Raid Replay's live DPS meter (`TargetWatch`), run through the same indexer the plugin uses;
  - **world:** this sim's "no target" rule (`World.Target`: no boss present, targetable and not hidden), from the loaded pull;
  - **gaps:** stretches of 3 s or more with no party damage on an enemy, which both should match.

  It lists every span for up to 3 pulls (or with `--detail`), then totals by phase, the gaps the meter didn't call downtime, and any meter downtime while the party was dealing damage.
  - On the 10-05 clear (18:27) the gaps add up to 93.3 s, the meter to 91.4 s and the world rule to 48.2 s.
  - Over the 92 Dancing Mad pulls of 09-27, 10-05 and 10-22, the meter called no downtime while the party was dealing damage, and covered 612 of the 688 s of gaps.
- **RuleSim is a submodule of raid-replay** at `RuleSim/`. `Directory.Build.props` already finds Core in the parent repository there.

### Known issues

- **`World.Target` misses Dancing Mad downtime.**
  - It misses the P2→P3 cutscene (46 s in the clear) and a moment in P3 at 12:03 with nothing targetable (5 s).
  - It starts P4's Kefka Says downtime 6.8 s early.

  The giant Kefka that spawns for the cutscene has no 34 line, so it counts as targetable, and the sims target it through the cutscene. P4's Kefka (base 18475), whom the party is hitting, is a helper in the pack, not a boss. Raid Replay's `TargetWatch` avoids both: an enemy counts only once the log shows it is targetable, through its name toggling on or a party hit. Not fixed here yet.

## 2026-11-02

### Added

- **`RuleSim.Actions`: action resolution shared by AnoMech, WrathCombo and raid-replay.** A dependency-free library that answers an action the way the game server does: the statuses it spends and grants, the job gauge, the combo, who it hits and the animation lock. AnoMech now answers the player's and the bots' presses with it.
  - Every job's statuses, gauges, combos, procs and Swiftcast/Dualcast/Triplecast rules, ported from AnoMech's job tables and per-job handlers. Gauge fields are named by their FFXIVClientStructs offsets and read and write the same 16 bytes the server sends.
  - `Rules.GrantsOf` and `Rules.StatusesSpentBy` let a planner ask what an action grants or spends without resolving it.
  - Damage and heal numbers are not modelled yet.
- **Log traces.** `RuleSim traces <log>... --out=DIR` writes one JSON line per logged action: what was pressed, the statuses and gauge before it, and everything the server sent back for it (ActionEffect, statuses, gauge, EffectResults). 14 fixtures from the Dancing Mad logs are checked in under `tests/RuleSim.Actions.Tests/Traces`.
- **`tests/RuleSim.Actions.Tests`.** For every traced job at level 100, the resolver agrees with what the server sent, including Junno's own Single Standard Finish. The few differences left are listed in `TraceTests` with a reason each.
- **`docs/jobs`:** how completely each job is resolved, moved here from AnoMech.

### Fixed

Compared with the rules carried over from AnoMech, most of them found by the traces:

- Dancer finishes after steps (16191–16196) end the dance. Before, only the no-step finishes (16003/16004) did.
- Technical Finish's party buff is a separate action (33215–33218) about 0.6s after the finish.
- Raid buffs reach the party within their radius, not just the caster.
- Each Samurai Kaeshi spends its own Tsubame-gaeshi status, and Kaeshi no longer spends Meikyo Shisui.
- Red Mage's Dualcast is status 1249, the server's id, not 1393.
- Barrage at level 100 is status 128.
- Viper's serpent and dread combos match the server's gauge. The first twin bite grants the other bite's venom, and Ready to Reawaken waives Reawaken's cost.
- Black Mage's Paradox grants Firestarter in Astral Fire.
