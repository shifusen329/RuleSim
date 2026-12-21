# scripts

Shareable analysis and run scripts (the user, 2026-11-03: every shareable script lives here, not in a session scratchpad).

- `ast_cards.py <ACT log> [--from ISO] [--to ISO] [--me ID] [--zones dungeon|all] [--dalamud dalamud.log ...] [--detail]`:
  an Astrologian's draws, cards, Lord/Lady and Divination per zone visit, each marked rules / manual from AnoMech's
  "Action pressed" lines in dalamud.log, with Divination's cooldown, how long the Play I card was held and how long the
  draw waited. Pure stdlib Python.
- `ast_top5.sh <logs dir> <rules dir> <out dir> <tag> [RuleSim args]`: replays the five top FFLogs Astrologians
  (`<logs dir>/ast1..5`, converted by WrathCombo's utils/convert.py) against a rules folder, five in parallel.
- `ast_manual.py <ACT log> --dalamud dalamud.log [...] [--from ISO] [--to ISO] [--zones dungeon|all] [--detail ACTION]`:
  every action an Astrologian used, by the rules or pressed by hand, and for the manual ones the situation (enemies, the
  tank's / party's / lowest HP, target HP, your Combust's time left). What the user does by hand is what the rules miss;
  it set DUN_AST.json's thresholds (2026-11-03).
- `install_when_closed.sh <staged plugin dir> <rules source dir> <backup dir> <hours> <rule file> [...]`: installs a staged
  WrathCombo Debug build and rule files only once the game (ffxiv_dx11.exe) is closed, with backups; a plugin reload
  under a running game crashed it (2026-11-03).
- `install_now.sh <staged plugin dir> <rules source dir> <backup dir> [rule file ...]`: when the user says "install",
  installs a staged build right away, game running or not: backs up, copies WrathCombo.pdb then WrathCombo.dll, waits for
  Dalamud's "Finished loading WrathCombo", then copies the rule files.
- `install_rules_out_of_combat.sh <rules source dir> <backup dir> <max hours> <rule file> [...]`: for "install when I'm out of
  combat": waits until the newest ACT log's last combat-state (260) line shows ACT and the game out of combat for 3 s, backs up
  the live rules folder, copies the rule files (JSON only, no plugin) and shows Dalamud's "Loaded N rule set(s)".
- `fflogs_pull.sh <out dir> <tag> <job or name> <zone "hex:name"> <code>/<fight> [...]`: downloads FFLogs fights and
  rebuilds each as an ACT log (WrathCombo utils/fetch.py + convert.py) in `<out dir>/<tag>1..N`, written as the given
  player and zone ("522:Mistwake" for a dungeon run, "553:Dancing Mad (Ultimate)" for DMU). FFLogs ranks dungeons by DPS,
  HPS or speed (no rDPS): `characterRankings(specName, metric: dps)` on the dungeon's encounter (Dawntrail expert
  dungeons: zone 57, Mistwake 4549, The Clyteum 4551).
- `act_runs.py <ACT log> [...] [--from ISO] [--job AST] [--dungeon] [--last N] [--out DIR] [--dalamud dalamud.log ...]`:
  your zone visits in ACT logs (job, level, combat time, completed), dungeons told apart by the duty's director id
  (InstanceContent under 10000; trials are 20000+); --out cuts each listed run into its own log with its "Action pressed"
  lines, ready for ast_manual.py / ast_cards.py.
- `ast_patterns.py <ACT log> [...] [--csv out.csv]`: how Astrologians play a run, in the rule files' terms: per action the
  rate, boss/trash, seconds into the pull, enemies alive and near the target, pack HP, the target's HP, Divination up,
  moving, and the next/last raidwide; the Malefic/Gravity split by enemies; Combust on trash. Reconciled the AST files with
  the top five Mistwake Astrologians (2026-11-04).
- `rules_dump.py <rule file> [...]`: a rule file's defines and rules in short form (name, action, target, when).
- `dmu_ue_hits.py <ACT log or folder> [...] [--since 20260915] [--mt-job WAR] [--invuln Holmgang] [--solo] [--csv out.csv]`: every
  Ultimate Embrace in Dancing Mad: who it was cast on, who it hit and for how much, invulnerabilities up at the hit, deaths, whether
  the other tank was alive, your job. `--solo` keeps hits that landed on one player.
- `dmu_buster_mits.py <ACT log or folder> [...] --cast "Ultimate Embrace" --n 2 [--you-job WHM]`: what was on each tank when the Nth cast of a
  Dancing Mad tankbuster landed: main tank and other tank, how long before or after the cast each was applied and by which job.
- `dmu_rr3_sge.py <ACT log or folder> [...] [--since 20261023] [--detail N]`: the first Revolting Ruin III as a Sage plays it: when its two hits land, how much
  they do, the tank's HP (from the real HP updates), when Taurochole went out and its overheal, and an estimate of landing it between the hits.
- `dmu_black_hole.py <ACT log or folder> [...] [--job SGE] [--since 20261024] [--breaks] [--order] [--detail N [--from s] [--to s]]`: every
  Black Hole in Dancing Mad (Phase 3, ~9:37): your job, and each death after the cast with the hit that did it and the mechanic
  statuses held. `--breaks` lists each earth-crystal pulse and what set it off: an Accretion healed off (whose heal), or a
  Primordial Crust broken by a hit that would have killed (whose hit, on what HP); two pulses within 1.96 s wipe the party.
  `--order`: each player's seat (role + First/Second/Third in Line, Accretion holders their own role) and, per laser set, who
  took a tether and who was clipped standing in a laser, against BossMod's D>S>A / S>D>A seatings.
  `--detail N` dumps one Black Hole: enemy casts and hits, mechanic statuses, deaths, your actions.
- `dmu_accretion_healers.py <ACT log or folder> [...] [--since 20261020] [--not-healer] [--clean] [--quiet]`: what the healers
  pressed for Dancing Mad's Phase 3 Accretions (Earthquake): every heal or shield on players from the cast to 3 s after the
  second Accretion came off, whose heal removed each and when, the party's HP just before; summary of the presses between
  the Accretions landing and the first removal. --not-healer: Earthquakes where you weren't a healer; --clean: ones that
  reached Black Hole with nobody dead (2026-11-16). --mits adds every mitigation press from 30 s before the cast and what
  was up at the first pulse (party mitigation and shields, debuffs on Chaos), with a count over the Earthquakes.
- `dmu_earthquake.py <ACT log or folder> [...] [--since 20261024] [--list]`: every Phase 3 Earthquake in Dancing Mad: the two Accretion
  holders' lines, when and by whose heal each came off, the lowest tank HP and how many others were under 45% at that moment, every
  earth-crystal pulse (what set it off, its largest hit as % of max HP) and the tank auto-attacks; the totals set the healer plans'
  Earthquake thresholds (optAccSafeHp, optAccTankHp, optCrustTankHp, 2026-11-11).
- `dmu_raid_windows.py <ACT log or folder> [...] [--since 20260920] [--action "No Mercy"] [--list] [--csv out.csv]`: the party's
  2-minute raid-buff windows in every Dancing Mad pull (clustered by phase: from the pull, Phase 2's first Forsaken, Phase 3's
  first Definition of Insanity) and where every player's uses of an action fell against them; set GNB_ST's optDmuAlign windows.
- `dmu_gnb_nomercy.py <ACT log or folder> [...] [--since 20261023]`: your Gunbreaker No Mercies in Dancing Mad: how long each
  waited after it was back, how far after the party's raid buffs it went, and which abilities took the weave slots meanwhile.
- `dmu_p1_end.py <ACT log or folder> [...] [--since 20260920]`: how Dancing Mad's Phase 1 ends: Kefka's HP at 185/190/195 s and
  at his last hit, for pulls that reached Phase 2 and for those that ended at 190-215 s (the Light of Judgment enrage), so
  the HP check at the transition (about 15%, 2026-11-14) and the margin by which pulls missed it.
- `dmu_ue_taurochole.py <ACT log or folder> [...] [--since 20261110] [--cast "Ultimate Embrace"] [--n 1]`: your Sage's Taurochole
  against the Nth cast of a Dancing Mad tankbuster: when the hit landed on each tank, when you pressed Taurochole, on whom,
  when it landed, and whether it was up for that tank's hit (on time, late, expired, or on someone not hit).
- `dmu_p2_start.py <ACT log or folder> [...] [--since 20261020]`: Dancing Mad's Phase 1 to 2 transition timed from Phase 1's third
  Mystery Magic (Phase 1 Kefka's last hit, Phase 2 Kefka targetable, the first Ultimate Embrace's cast and hit), and whether
  Revolting Ruin III #1 and #2 went to different tanks (the MT and OT); set SGE_ST_DPS's Phase 2 start block. `--actions
  [--me ids]` also lists your actions and the statuses you put on tanks from 14 to 40 s after that Mystery Magic.
- `fflogs_top.py <spec> [--encounter 1085] [--metric rdps] [--n 10]`: an encounter's top FFLogs parses for a job, with the
  `<code>/<fight>` that `fflogs_pull.sh` takes. Run without python -I.
- `dmu_tank_mits.py <ACT log or folder> [...] [--job GNB,PLD] [--bust "RR3#1,HD#2"] [--clears] [--quiet]`: each tank's
  tankbuster mitigation and invulnerabilities in Dancing Mad by slot (MT = Revolting Ruin III #1's target, OT = #2's):
  per buster the hits taken, the presses in order (seconds after the buster's cast) and what was up at the hit; then each
  pull's invulnerabilities per tank, and per job and slot how often each action was pressed for each buster. Reads real
  ACT logs and FFLogs fights rebuilt by `fflogs_pull.sh`. Set DMU_Mit_GNB/DMU_Mit_PLD's buster windows and invulnerability
  sets (2026-11-15).
- `dmu_thunder_mits.py <ACT log or folder> [...] [--from "2026-12-02 19:00"] [--to ...] [--you-job RDM] [--sets 2,3,4,5,6] [--quiet]`:
  Phase 3's Thunder III sets, per tank: its hits (s after the cast, % of max HP), its own mitigation presses, what anyone
  else pressed on it (Taurochole, Divine Benison, Exaltation, cards, heals), and every mitigation status on it at its first
  hit with the job that applied it. The summary adds the phase's clock (cast-to-cast gaps, The Decisive Battle, Earthquake)
  and which hit is whose by invulnerability set (A takes #3 twice, B #5). `--you-job` keeps the pulls the log's own player
  was on that job.
- `dmu_thunder_presses.py <log or folder> [...]`: around each Thunder III set, every non-damage action the log's own player
  pressed (single-target ones with their target) and the statuses that player had on each tank at its hit. For a ranked
  healer's fight rebuilt by `fflogs_pull.sh` (2026-12-04: the top five Sage clears).
- `tank_gcd_clips.py <ACT log> [--from "2026-12-04 14:00"] [--to ...] [--me id] [--job GNB|PLD|WAR|DRK] [--min 0.10] [--quiet]`:
  a tank's late GCDs in Dancing Mad: every GCD-to-GCD gap longer than the day's recast, with the boss cast before it and
  each oGCD pressed in the gap (plan, rotation or manual, with its time after the GCD); totals by the oGCDs involved and by
  boss cast. Three oGCDs in one GCD always clip (2026-12-04: DMU_Mit_GNB's slotHold).
- `sam_compare.py --name mine --me <id> <ACT log> [...] --name top5 <rebuilt FFLogs log> [...] [--to 600] [--min 600]`: two
  sets of Samurai Dancing Mad pulls measured the same way over the same stretch of the fight: GCDs and GCD uptime, the
  phase-change gaps and other long gaps, every major action by phase, seconds with both Meikyo charges up, and what was
  left unspent as a phase's target went (2026-12-13: the user's live pulls against the five top FFLogs Samurai).
- `nin_profile.py <log> [...] [--me id] [--min 600] [--windows] [--defs] [--timeline --from s --to s] [--quiet]`: how a
  Ninja plays Dancing Mad, in a rule file's terms: recast, GCD uptime and long gaps, every action by phase, each Kunai's
  Bane with the Suiton that paid for it and the cooldowns around it (`--windows`: everything pressed inside), Ninjutsu
  inside and outside the window, seconds with both mudra charges up, and (`--defs`) Feint, Shade Shift, Second Wind,
  Bloodbath, True North and Shukuchi against the boss cast before and after. Reads ACT logs and FFLogs fights rebuilt by
  `fflogs_pull.sh` (2026-12-13: the five top FFLogs Ninjas, before writing NIN_ST.json and DMU_Mit_NIN.json).
- `dmu_target_gaps.py <log or folder> [...] [--min-gap 4] [--min-len 600] [--spread 0.8] [--since 20260915]`: when there
  is nothing to hit in Dancing Mad (no player damage on any enemy for `--min-gap` seconds), grouped across pulls, with
  the boss casts whose offset to the gap's start or end holds within `--spread` seconds: the anchors a rule file can use
  to know a target is about to leave or about to be back (2026-12-13: NIN_ST.json's leaveIn / backIn, 193 pulls).
- `nin_top5.sh <folder of rebuilt logs> [stress] [RuleSim args]`: replays the five top FFLogs Ninjas' Dancing Mad kills
  through a Ninja rule file (default WrathCombo's `NIN_ST.json`; `--rules=<RuleSim>/fixtures/nin --select=NIN_Simple.json`
  for the Simple Mode fixture) and prints the rules against each player's own play; `--ab=define=value` for an A/B,
  `--by-action` for the gap by action. `stress` runs the file pressed four ways (held key and mashing, with status lag)
  and counts the Rabbit Mediums.
- `dnc_saber_audit.py <ACT log> [...] [--me id] [--zone 553] [--min 60] [--hold 80] [--list]`: what your Dancer pressed
  instead of Saber Dance while it had 50 Esprit or more, from the log's own gauge lines: by action and potency, split
  under Technical Finish / outside it at 50-79 Esprit / outside it at 80 or more, and the GCDs pressed at 100 Esprit
  (2026-12-14: 269 weaker GCDs in 40 minutes, all at 50-79 outside the burst, the standard rotation's pooling).
- Plan-window audit (a replay command, not a script): `dotnet RuleSim.dll plan <ACT log> nin [--me=HEX] [--slot=1|2] [--sim]
  [--rules=DIR]`: every Feint and Shade Shift window of `DMU_Mit_NIN.json` against a pull. The plan's own defines are read
  every 100 ms of the logged play, so a window is exactly when the rule file says; each one is "ok, pressed at", or MISSED
  with what stood in the way for how long (cooldown, another Feint on the target, a mudra or Ten Chi Jin, dead or no
  target, or free and not pressed) and the presses around it. The melee slot comes from the Feints really pressed. `--sim`
  lets the rule files play the pull instead (`--slot`), so every window of a whole kill is tried for both slots before a
  change ships (2026-12-14: the Forsaken Feint behind the Suiton mudras).
- Burst-window report (a replay command): `dotnet RuleSim.dll bursts <log> <pull|all> nin [--me=HEX] [--set=...] [--rules=DIR]
  [--min-buffs=2]`: where the rule files put Kunai's Bane, Dokumori, Kassatsu, Hyosho Ranryu, Ten Chi Jin, Meisui, Zesho
  Meppo, Tenri Jindo, Dream Within a Dream, Bunshin and Phantom Kamaitachi against the party's 2-minute windows (every
  stretch with two or more of the other players' raid buffs up): per window what was pressed in it and when, what was
  pressed outside every window, and the potency that lands in a window, under Kunai's Bane, and under both. Run it with
  `--set` (or two `--rules` folders) before and after a change (2026-12-14: a carried Kassatsu had moved Hyosho Ranryu out
  of the 6:00 window; Ten Chi Jin could fall a minute off the windows after a missed one).
- `nin_doku_drift.py <ACT log> [...] [--me id] [--zone 553] [--min 100] [--own Dokumori] [--dur 21]`: your Dokumori against
  the party's raid buffs: each press with its interval and drift on a 120 s clock, every other player's raid buff of that
  window (seconds after yours, how much of it Dokumori covers, their own drift), Kunai's Bane after it, and the other
  players' damage inside its 21 s as pressed, had it been pressed when it came up, on a 120.5 s clock and at the best
  start (2026-12-14: 13 s of drift by the sixth window, 47% of the party's buffs covered).
- `nin_audit.py <ACT log> [...] [--me id] [--zone 553] [--min 60] [--slack 0.12] [--gap 4.5] [--list --from s --to s]`: an audit
  of your own Ninja pulls from the log alone, any zone: the GCD clock (time over each weaponskill's, mudra's and
  Ninjutsu's lock, by what came before, what was woven and what came next; gaps over `--gap` are downtime), mudra step
  times, positionals from the damage line's bonus byte with where you stood and whether True North was up, each Kunai's
  Bane against its 60 s with what was pressed around a late one, abilities pressed between a mudra and its Ninjutsu, deaths
  and Rabbit Mediums (2026-12-14: the user's first live pulls on `NIN_ST.json`).
- `nin_live_bench.sh <folder of cut runs> [RuleSim args]`: replays your own Ninja runs (`act_runs.py --job NIN --out`, real
  ACT logs, any zone) through a Ninja rule file: per run and in total the rules against your logged play and the
  positionals each missed. Real logs hold positions and facing, so this is where positional and True North rules are
  measured (`nin_top5.sh`'s rebuilt logs assume every positional hit).
- `nin_gauge_check.py <ACT log> <player id> <gauge dump> [...] [--show 20]`: checks the Ninja model (`NinSim.cs`) against
  the game's own gauge. The dumps come from `RuleSim.dll timeline <log> <pull> nin --me=<id> --gauge-dump=FILE` (the logged
  play run through the model); the log's type-31 lines hold the real Ninki and Kazematoi. Compares the change each action
  makes. Needs a real ACT log on Ninja at level 100 (2026-12-13: a level 100 dungeon run, 220 actions, Ninki 99.5%).
- `dmu_p2_presses.py <ACT log> <dalamud.log> [...] [--since 20261114] [--from 14] [--to 31]`: your presses through that gap from
  AnoMech's press log next to your ACT actions: custom-button presses, queued and rule-fired actions, and actions pressed on
  their own key (MANUAL). A press a rule turns into Wait is never logged. Tells "the rule did not fire" from "the button
  was not pressed".
- `check_rules_docs.py <WrathCombo repo root>`: checks docs/CustomRules.md against the code and bundled rule files: options, files, rule values and
  functions, target kinds. Numbers in the prose still need reading by hand.
- `ast_clip_audit.py <ACT log> [--me id] [--list]`: where an Astrologian's GCD went late (weaves after a hard cast or an instant, a single late ability, nothing between), by pull and by ability (2026-12-18). The replay's `run ... --job=ast` idle report names the ability whose lock ran past the GCD and how it was pressed.
- `sge_ixo_pneuma.py <ACT log> [...] [--me id] [--gap 5] [--zone substr] [--list]`: Sage, how much of Ixochole's and Pneuma's healing is overheal when one follows the other within --gap seconds, against each alone, and how much of the second heal landed on HP the first had just restored (2026-12-18).
- The Astrologian replay's Earthquake model (`run <log> <pulls> --job=ast --me=<id> --eq[=pulse %] [--eq-log] [--eq-verbose] [--eq-others]`, src/RuleSim/AstEqModel.cs, 2026-12-18): from Earthquake's hit the party's HP, the Accretions, the Crusts and the pulses are simulated with the rules as the pure healer (the logged White Mage's or Astrologian's heals left out, the rules standing where they stood), and each Earthquake gets a verdict: ok, EXPIRED, WIPE (a pulse inside the last one's vulnerability), DEATH. `--eq-others` lets other players' logged heals take an Accretion off too.
- `sam_meikyo_gyofu.py <ACT log> [...] [--me id] [--zone substr] [--list]`: Samurai, every Gyofu (or Hakaze) pressed under Meikyo Shisui (a stack for no Sen): its place in the Meikyo, the actions around it, totals (2026-12-21). The Samurai replay's summary counts the same for the rules ("Meikyo stacks spent on a combo starter").
