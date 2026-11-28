# Roadmap: action resolution and party HP

The staged plan for answering actions the way the game server does and for simulating party HP, shared by AnoMech, WrathCombo and raid-replay. Update this file when a stage lands or a decision changes.

Who owns what:
- `RuleSim.Actions` (this repo) is the rules: pure, no dependencies, checked against log traces.
- AnoMech turns its results into packets. `world.Server` (`Core/Server/ActionServer.cs`) does that, and `world.Hp` (`Core/Game/PartyHp/`) keeps party HP.
- New encounter-sim logic (damage, heals, HP, mitigation models) goes in RuleSim. AnoMech's `PartyHp`, `Mitigation` and `MitDamage` predate that rule and are candidates to move here.

## Done

- **Action resolution, parity.** Every job's statuses, gauges, combos, procs, targets, animation lock and cast-time enablers. A press gets the server's whole reply: statuses, then the ActionEffect, then the gauge, then each target's EffectResult. Every traced job agrees with the server at level 100 (`tests/RuleSim.Actions.Tests/Traces`). Each status a press grants names its caster as its source.
- **Party HP, part A (incoming damage), in AnoMech:**
  - `PartyHp` runs every Dancing Mad run with a full party. Each hit takes the class share of its logged raw damage (`MitHitDef.Raw`), cut by mitigation and barriers, and lands with the hit's EffectResult.
  - The bosses' auto-attacks are in every hit table. A hit can also leave its targets on a set HP, past mitigation and barriers (`LeaveAtHp`: P3's Earthquake leaves everyone on 1).
  - The mitigation plan is pressed for every seat no one is practising. A press made for a seat reaches the whole party whatever its range, ground zones included: bots aren't positioned for mitigation ranges. The player's own presses keep their range.
  - The "Out of HP" setting is Warn or Die. Bots never die of it; they stay on 1 HP.
- **Healing, the first half of stage 1** (below): heals, regens and the new barriers restore `PartyHp`, for the player, the bots' plan presses and, on the host, a guest's presses.

### Still open from those stages

- **"Out of HP" defaults to Warn,** because `UmadHpTests` is skipped for P3 Black Hole and P3 Full phase. In the phase's last seconds a healer takes a boss auto and then a Stomp-a-Mole tower or Knock Down within a second, and a DPS takes Knock Down and a tower two seconds apart. The steady refill that stands in for healing can't cover that; real parties do it with GCD barriers and heals. It waits for healer bots (stage 1, step 5). Every other scenario passes with the player in each seat.
- **Ground zones go down at the caster,** not where the player aimed them (Asylum, Sacred Soil): the press's location isn't passed to the server.
- **Level sync isn't modelled.** Fights synced below 100 get level-100 rules.
- **UNVERIFIED in game:**
  - per-action animation locks;
  - whether the client honours Dualcast (1249) for cast time, and reads Lightspeed's cut from its param (65511);
  - whether the client's Horoscope and Microcosmos button swaps need the status to name the player as its source;
  - the follow-up ActionEffect (Technical Finish 33215–33218, Pneuma 27524);
  - status flytext and heal numbers on your own actions (a Heal entry, type 0x04, on each target);
  - what the client shows for the leave-at-HP entry (type 0x4A);
  - the 0.5s EffectResult delay.
- **Optional (part A step 6):** send the pool's max HP to the client through a `maxHealth` parameter on `IBattleCharaProxy.ReceiveStatusList`. UNVERIFIED whether the client accepts it. Until then, flytext shows absolute numbers while the bar shows a share of the client's own max (100k for bots).

## Stage 1: healing (part B)

Heals restore `PartyHp`, so a healer can keep the party up and the refill can go.

### Landed

1. **Heal results in the resolver.**
   - `ActionResult.Heals` holds one `HealResult` per target: potency after the caster's outgoing and the target's incoming modifiers (`Healing.Outgoing`, `Healing.Incoming`), whose stats it runs on (`HealSource`), or "to full" (Benediction).
   - Rules rows: `Heal`, `PartyHeal` (a fairy's heals), `HealToFull`, `HealByMissingHp(400, 1100)` (Essential Dignity, through `IActor.HpFraction`), `HealHolders` (Horoscope's second press: 200, or 400 once a Helios upgraded it) and `HealDamageTaken` (Microcosmos: 200 plus half the damage taken under Macrocosmos).
   - `Boost` scales heals as well as barriers, so Zoe boosts the heal too.
   - A circle the caster can aim at a party member centres on that member (Cure III).
   - Pneuma's heal is its own action, 27524, 0.6s after the cast (`FollowUps`).
   - **Checked against the traces:** for every traced action the rules heal with, the resolver heals exactly the targets the server's heal entries name. The exceptions are listed in `TraceTests.HealedApart`: the fairy's own action carries Fey Blessing's and Consolation's heals, and Microcosmos's heal comes as Macrocosmos ends, a moment after the action.
2. **Showing heals (AnoMech).**
   - `ActionEffectEntry.Heal(amount)`: type 0x04, with the same large-value encoding as `Damage`. The log confirms it: Equilibrium's value `B9804001` decodes to 113,024.
   - `ActionServer` puts one Heal entry on each healed target and lands the heal with the target's EffectResult, which carries the healed bar. A press made with nothing shown (`Apply`) heals at once.
   - HP per potency comes from the fight profile (`MitProfile.HpPerPotency`): healer 86, tank 67, DPS 66, without critical hits. The level-100 traces put non-crit heals at 80–90 HP per potency for healers, 69 for Equilibrium and 61–77 for Second Wind and Curing Waltz.
   - Nothing is shown or restored where HP isn't tracked (a solo run, a guest's own client).
3. **Regens and barriers.**
   - `Healing.RegenTick` sums every regen the party holds, per member, on the server's 3s tick. `ActionServer` runs it on its own clock, never `world.Events`, because a run ends once that queue is empty. Only the bar shows a tick; the tick flytext (ActorControl 0x17) isn't sent.
   - Regen tick potencies and heal modifiers, by status:

     | Status | Tick | Modifier |
     |---|---|---|
     | Regen 158 | 250 | |
     | Medica II 150 | 150 | |
     | Medica III 3880 | 175 | |
     | Asylum 1912, on whoever stands in the zone | 100 | Incoming +10% |
     | Whispering Dawn 315 | 80 | |
     | Aspected Benefic 835 | 250 | |
     | Aspected Helios 836 | 150 | |
     | Helios Conjunction 3894 | 175 | |
     | Opposition 1879 | 100 | |
     | Wheel of Fortune 956 | 100 | |
     | Kerakeia 2938 | 100 | |
     | Physis II 2620 | 130 | |
     | Autophysis 2621 | | Incoming +10% |
     | Seraphism 3885 | 100 | |
     | Sacred Soil 299 | 100 | UNVERIFIED that the regen rides this id |
     | Equilibrium 2681 | 200 (tank) | |
     | Aurora 1835 | 200 (tank) | |
     | Knight's Benediction 2676 | 250 (tank) | |
     | Temperance 1872 | | Outgoing +20% |
     | Neutral Sect 1892 | | Outgoing +20% |
     | Dissipation 791 | | Outgoing +20% |
     | Fey Illumination 317 | | Outgoing +10% |
     | Philosophia 3898 | | Outgoing +20% |
     | Krasis 2622 | | Incoming +20% |
     | Protraction 2710 | | Incoming +10% |
     | Rampart 1191 | | Incoming +15% |
     | Thrill of Battle 87 | | Incoming +20% |

   - A regen ticks at its holder's own modifiers and keeps none of what its caster had up when it was cast.
   - **New barriers,** sized as potency × 86: E.Diagnosis 2607 (540), Divine Benison 1218 (500), Intersection 1889 (400), and Haima 2612 (300, over 5 hits). Adloquium is `Heal(300)` plus Galvanize ×1.5.
   - **New mitigation:** Aquaveil 2708 at 15% and Taurochole 2619 at 10%.
   - The traces corrected three guesses: Asylum puts 1911 on its caster and 1912 on whoever stands in it; Autophysis lasts 15s; Collective Unconscious's Wheel of Fortune and Seraphism's party regen come from auras on the server's tick.
4. **Multiplayer, the host's side.** A guest's own client resolves their presses and reports the statuses, now including regens and healing modifiers (`HostReport.IsReported`). The host works out the HP each press restores (`ActionServer.HealFor`, from the `ActedMessage`). The guest sees the bars rise but no heal numbers on their own actions.

### Left

5. **Healer bots (AnoMech `Core/Game/Healing/`).**
   - Kits for WHM and SCH only, the two healer presets. They press through `world.Server.Request`, so Lily and Aetherflow come from the resolver's gauge.
   - Rules work on projected HP (HP minus damage reserved but not landed). In priority order, oGCD before GCD:
     - emergency: missing ≥ 65%;
     - party: at least min(3, alive) members in range missing ≥ 20%;
     - single: whoever is missing the most, tank on ties, at ≥ 35%;
     - keep Regen on the tank;
     - skip a barrier a target already holds.
   - Recasts come from `ActionRow.RecastSeconds`. Heals resolve with no cast bar, and scripted movement always wins.
   - No kit oGCD may be in `MitCatalogue`, so the bots never spend a cooldown the plan needs. A test enforces this.
   - WHM:
     - oGCDs: Benediction (emergency), Tetragrammaton (single), Assize and Asylum (party), Divine Benison (tank).
     - GCDs: Afflatus Rapture, Cure III or Medica III (party), Afflatus Solace or Cure II (single), Regen (tank).
   - SCH:
     - oGCDs: Lustrate (single), Indomitability, Fey Blessing and Whispering Dawn (party).
     - GCDs: Concitation and Adloquium (barrier rule), Physick.
   - Do this once heal numbers and bars are confirmed in game: bots would press a heal every GCD.
6. **Remove the refill.**
   - Drop `HealPerSecond` and `TopUpGap` from `MitProfile`, `UmadMitigation.Profile` and `HpPool`. The warning hold becomes a 3s constant.
   - Keep `MitHitDef.Fresh` (Hyperdrive) as "lands on full HP": three ~176k hits 2.09s apart can't be healed between.
   - Tune the thresholds until `UmadHpTests` passes for every scenario with zero run-outs and heals actually happened. Then "Out of HP" can default to Die.
   - The refill is worth about what two healers put out (15% of max HP a second each), but it also fills a bar outright 3s after a hit, which no kit can; expect the tuning to take several rounds.

**Heal potencies covered** (7.x level-100 tooltip values, spot-checked against the traces):
- **WHM:**
  - Cure 500, Cure II 800, Cure III 600 (10y around the target);
  - Medica 400, Medica II 250 + regen, Medica III 250 + regen;
  - Afflatus Solace 800, Afflatus Rapture 400, Tetragrammaton 700, Assize 400;
  - Regen, Benediction, Asylum, Divine Benison, Aquaveil.
- **SCH:**
  - Physick 450, Adloquium 300, Succor/Concitation 200, Lustrate 600, Indomitability 400;
  - Accession 240, Manifestation 360, Fey Blessing 320 (20y), Consolation 250 (30y);
  - Whispering Dawn, Seraphism.
- **AST:**
  - Benefic 500, Benefic II 800, Helios 400, Lady of Crowns 400;
  - Aspected Benefic, Aspected Helios / Helios Conjunction 250 + regen;
  - Celestial Intersection 200 + barrier, Celestial Opposition 200 + regen;
  - Essential Dignity, Collective Unconscious's regen, Horoscope 200/400, Microcosmos.
- **SGE:**
  - Diagnosis 450, Prognosis 300, Druochole 600, Ixochole 400, Taurochole 700;
  - E.Diagnosis 300 + barrier, E.Prognosis 100 + barrier, Holos 300, Pneuma 600 (20y);
  - Kerachole's regen, Physis II, Haima, Krasis.
- **Tank and DPS:**
  - Clemency 1000, Equilibrium 1200 + regen, Aurora;
  - Second Wind 800, Curing Waltz 300, Vercure 500.
- **Later:**
  - heals when a status runs out: Horoscope, Macrocosmos, Exaltation, Haima/Panhaima, Divine Caress's regen, and Earthly Star;
  - other delayed or conditional heals: Excogitation, Liturgy of the Bell, Pepsis, Kardia, Eudaimonia, Confession;
  - crit heals (Recitation, Catalyze) and heals on weaponskills and spells (Bloodwhetting, Nascent Flash, Storm's Path, Brutal Shell, Souleater, PLD's Blades and Holy Spirit);
  - other: Thrill of Battle's and Great Nebula's max-HP heal, Divine Veil's heal, healer LB3, the Astrologian cards, AST and SGE bot kits, and snapshotting caster buffs onto regens.

**Risks:**
- Death is decided when a hit resolves, so a heal that lands between the resolve and the damage number saves no one.
- UNVERIFIED: whether a SourceSequence ActionEffect for a hard-cast heal replays its animation.

## Stage 2: outgoing damage numbers

Damage entries on enemies, so presses show numbers.
- This is cosmetic for practising mechanics. Bosses have no HP model and no scenario reads boss HP, so a boss bar would be display-only and never kill.
- **Potencies:** every damaging action needs one, and the Action sheet has none. RuleSim's job sims have them for SGE, SAM, WHM, DNC and AST only.
- **Inputs:** the player's stats and the damage formula, with buffs, combo and positional bonuses, critical hits and direct hits.
- **Checking:** the traces already hold the server's damage entries (type 3), so the formula can be checked the way statuses are.

## Stage 3: server ticks and rejections

- Damage-over-time ticks on the same 3s tick as regens.
- MP costs and MP regen.
- The server refusing a press, as it does when the target died or left range before the cast completed.

## Stage 4: auto-attacks through the server

`AutoAttackHandler` already sends each swing to `ActionServer.AutoAttack`, but only for gauge generation. Next: the swing's ActionEffect and damage, after stage 2.

## Stage 5: multiplayer through the server

The host resolves peers' presses. `ActedMessage` carries the press's sequence, and peers accept the ActionEffect and EffectResult addressed to them.

## Stage 6: consumers

- RuleSim's job sims (Sage, WHM, DNC, SAM, AST) move onto `RuleSim.Actions`.
- Then WrathCombo and raid-replay start using it.
