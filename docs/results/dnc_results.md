# Dancer Custom Rules (2026-10-23)

Repo files: `WrathCombo/CustomRules/Examples/DNC_ST.json`, `DNC_AoE.json`, `DMU_Mit_DNC.json`; presets `DNC_ST_CustomRules` 4200 /
`DNC_AoE_CustomRules` 4230; `partner` target kind + `partnerNonOptimal` value (RuleSet.cs, RuleBuiltins.cs, DNC_Helper.cs
`CurrentPartnerNonOptimal` made internal). Harness DNC block in `scratchpad/harness/Program.cs` (Unit 77, E2E all passed).

## Data (raid-replay scan)
- `scratchpad/dnc/DncScan` (C#, RaidReplay.Core): `dotnet DncScan/out/DncScan.dll [--file=sub] [--player=HEX] [--out=DIR]` ->
  `scan/{pulls,actions,statuses,casts,enemies,phases,deaths,party_gcd}.csv`. 1,337 DMU pulls with a Dancer (Sep 20 - Oct 22),
  35 Dancers; 1,111 ended in P1, 218 in P2, 8 in P3. `clear/` = the AnoMech full clear with the MCH (1005A0DF) as D3.
- `report.py` (ranking, procs dropped, burst contents), `gaps.py`, `p1end.py`, `opener.py`, `trans.py`: `report.md`.
- Game data: `dnc_gamedata.txt` (Lumina). Lv100 potencies: Cascade 220, Fountain 280 combo/120, RC 280, FF 340, Saber 540,
  DotD 1000, Starfall 600 (crit DH), Tillana 600, LD 540, FM 850, SF2 850, TF4 1300, FD1 180, FD2 100, FD3 220, FD4 460.
  Shield Samba 15%, 90 s (trait), 15 s. Improvised Finish 5% barrier at 0 stacks, 30 s, 8 y. Finishes/Tillana/FM: 15 y self.
- Timing (logs): SS/TS GCD 1.5 s, steps 1.0, finishes 1.5. P1 Kefka untargetable 197.3-198.7 s, P2 Kefka 10.3 s later.
- Esprit (user's own gauge, Sep 29 / Oct 20, ACT 31: d0 byte2 feathers, byte3 Esprit, d1 steps, d2 step index): Cascade/Fountain
  +5, RC/FF +10 and a feather ~45%, Tillana +50; party weaponskill/spell under the Dancer's Esprit ~0.17 per cast (guide ~0.2).

## Replay (`scratchpad/dncsim`, copy of rulesim + DncSim.cs/DncCommands.cs)
`dotnet out/DncSim.dll run all dnc [--seeds=5] [--set=a=b] [--rules=DIR] [--rate=0.18] [--detail] [--fires] [--me=HEX]`;
`timeline <log> <pull> dnc --me=HEX [--from --to] [--trace]`; `sweep.sh name "set" ...`; `bydetail.py` (by phase reached).
Score: personal potency x (SF, TF, Devilment 1.155, others' raid buffs); contributed = party damage in the sim's Tech window x5%,
partner damage in Devilment x15.5% / Standard Finish x5% (real buffs taken out). Personal -> damage with the Dancer's own ratio.

Final (5 seeds, 897 Dancer-pulls >= 60 s): rules 14,485 pot/min vs real 13,317 (+8.8%), total +6.9%. Best real Dancer
Kyomi Alayna 14,187 -> rules 14,657 on her pulls (+3.3%); every Dancer +3.3% to +21.6%. GCD/min sim 27.68 vs real 26.05 (real
idle: top 3-6%, rest 8-12%). Procs expired /10 min: sim 0.1, real 7.6. Shield Samba covers 20.2% of raidwide damage (real 19.6%).
Plan layer costs 0.05% potency.

Sweeps (pot/min, all pulls): optEspritHold 80 -> 50: +0.55% at party rates 0.12/0.18/0.25 (burst overcaps when pooled);
feathers keep 3 always 14,310 / keep 0 14,494 / window 30 s 14,477 (P3 pulls favour keeping: 14,311 vs 14,198, 8 pulls only);
optStdHoldBeforeTech 0/3/6 equal, 10 worse; optFlourishHoldBeforeTech no effect; optTechFinishDelay 1 s = same total (more
party contribution, less personal), 2 s worse; Last Dance as filler after procs > before procs > not as filler.

Plan: Samba s1 moved to Revolting Ruin III #1 +12.4..14 s (23-24.5 s) so s2 (DTT 1:58.5) is back before the 2-minute Tech
dance (~1:55; nothing but steps while dancing): before that change the replay's s2 slid to 2:00.5 and Samba coverage was 12.5%.
Not modelled: LoS/position for Samba/Improvisation (8 y), barrier eaten by earlier damage, P4/P5 (no Dancer data; windows from
the clear only; s8 keyed on Ultima Upsurge #2 +29.5..36 s, falls back to Ultima Repeater #1's cast).

## Phase changes, gauge and feathers (2026-12-14)

User: "audit the dancer ruleset particularly around phase transitions and gauge/feathers retention optimization".

**The replay was attacking through absences.** The Dancer model took the log's targetable flags as "an enemy is there".
Dancing Mad keeps untouchable copies of its bosses on the field, and an FFLogs rebuild keeps Kefka targetable through the
31 s after Phase 4. The model now uses the Ninja replay's rule (an enemy is there while some player is damaging it,
`DncSim.Hittable`; `DNC_HITTABLE=0` restores the flags). Every earlier figure in this file is too high by that much:

| Set | Rules against the real Dancers, before | With the absences respected |
|---|---|---|
| Five top FFLogs kills (ranks 1-5 on 2026-12-14), the user's options | +3.7% potency, +3.4% total | -0.8% potency, -0.3% total (40 seeds; 5 seeds wander by 0.5) |
| 468 party pulls since 2026-11-20 | +5.0% potency | +3.3% potency |

GCDs per minute now agree with the real Dancers on the kills (27.93 against 27.91).

**What the rules hold at each change** (`run ... dnc --gaps`: the rules' state as the boss leaves, what they press and lose
while it is away, the state as it returns, and the logged Dancer's presses beside them). Five top kills, live options
(`optStandardRotation` 1, `optFlourishHoldBeforeTech` 10):

| Change | Feathers | Esprit | Procs | Dances and cooldowns |
|---|---|---|---|---|
| 2:55, Confused for 6 s | 0-2 | 35-85 | none lost | |
| Phase 1 -> 2, 3:18 for 10.3 s | 2-3 kept for the 4:00 burst | 40-70 | Last Dance Ready and Silken Flow carried over (30 s procs outlast it) | Finishing Move as Kefka leaves, nothing in the gap, Last Dance as he is back |
| Phase 2 -> 3, 6:22 for 45 s | 0-1 (the 6:00 burst emptied them) | 20-60 | a Silken or Flourishing proc lost in 2 of 5 | nothing in the gap; Standard Finish ran out before the return in 4 of 5; Standard Step, its finish and Flourish spent the first 4 s back |
| 12:00, 5 s | 3 | 55-80 | none | Technical Step danced through it, as the top Dancers do |
| Phase 4 -> 5, 14:17 for 31 s | 0 | 10-60 | Flourish pressed 2 s before the leave: its 3-5 procs lost; Technical Finish and Devilment with 10 s left | Standard Step only after the return |
| Kill | 0 | 0-55 | | the last burst ends on it |

Feathers and Esprit are never lost to a phase change, and feathers are only held where a burst follows within half a
minute (Phase 1's end). The losses are procs, cooldown time and the first seconds back.

**What the top Dancers do there.** Phase 1 -> 2: ranks 1, 2 and 4 click Finishing Move Ready off (it disappears 3-13 s
after Flourish with no Finishing Move cast), dance Standard Step as Kefka leaves and finish as he returns. Phase 2 -> 3:
four press Flourish 4-7 s before the return and open on Finishing Move; three press Finishing Move just after the leave
for its Standard Finish. Phase 4 -> 5: all five dance Standard Step from 6-12 s before the return.

**Changes, each tried alone on the five kills (40 seeds):**

| Change | Potency | Party contribution | Kept |
|---|---|---|---|
| Flourish 4 s before the return of a long absence | +0.4% | +0.5% | yes (`optLongGaps`) |
| Standard Step from 6 s before it when Flourish isn't ready | 0.0% | +0.4% | yes (`optLongGaps`) |
| Both | +0.4% | +0.65% | total -0.3% -> +0.2% (file defaults -0.2% -> +0.4%) |
| Flourish held when the boss leaves within 8 s (15 s) | -0.3% (-0.8%) | 0 | no: procs lost fall from 3.0 to 1.0 per 10 min, but its recast then misses the Phase 5 bursts |
| Every proc counted as running out 12 s before a long leave | 0.0% | 0 | no |
| No dance started that can't finish before a long leave | 0 | 0 | no (never happened) |
| Phase 2's kill check: Esprit from 50 and every feather in its last 12 s | 0.0% | 0 | yes: nothing lost, and it is the check the user's party misses 3 times in 10 |

The timings are flat (Flourish 2.5-7 s, Standard Step 5-9 s before the return). On 468 party pulls since 2026-11-20 the
pulls that reach Phase 3 gain 0.5% potency, the rest are unchanged, and Shield Samba's coverage is the same.

Phase 1 -> 2 stays: clicking Finishing Move Ready off moves 850 potency out of Phase 1 for one filler GCD there and a
second of GCD time in Phase 2 (the 2026-10-28 replay of the gap Standard Step found no difference either).

