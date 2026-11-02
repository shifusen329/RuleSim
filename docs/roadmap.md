# Roadmap: action resolution and party HP

The staged plan for answering actions the way the game server does and for simulating party HP, shared by AnoMech, WrathCombo and raid-replay. Update this file when a stage lands or a decision changes.

Who owns what:
- `RuleSim.Actions` (this repo) is the rules: pure, no dependencies, checked against log traces.
- AnoMech turns its results into packets. `world.Server` (`Core/Server/ActionServer.cs`) does that, and `world.Hp` (`Core/Game/PartyHp/`) keeps party HP.
- New encounter-sim logic (damage, heals, HP, mitigation models) goes in RuleSim. AnoMech's `PartyHp`, `Mitigation` and `MitDamage` predate that rule and are candidates to move here.

## Done

- **Action resolution, parity.** Every job's statuses, gauges, combos, procs, targets, animation lock and cast-time enablers. A press gets the server's whole reply: statuses, then the ActionEffect, then the gauge, then each target's EffectResult. Every traced job agrees with the server at level 100 (`tests/RuleSim.Actions.Tests/Traces`).
- **Party HP, part A (incoming damage), in AnoMech:**
  - `PartyHp` runs every Dancing Mad run with a full party. Each hit takes the class share of its logged raw damage (`MitHitDef.Raw`), cut by mitigation and barriers, and lands with the hit's EffectResult.
  - The mitigation plan is pressed for every seat no one is practising.
  - The "Out of HP" setting is Warn or Die. Bots never die of it; they stay on 1 HP.

### Still open from those stages

- **"Out of HP" defaults to Warn,** because `UmadHpTests` fails for P3 Black Hole and P3 Full phase: healthy players run out at Stomp-a-Mole and Cyclone. The cause hasn't been found.
- **`APeerSeesWhatTheHostSeesAfterAReset` fails for P3 Black Hole and P3 Full phase.** The first party EffectResult target for action 47850 differs between host and peer. It came with part A's damage confirmation.
- **Level sync isn't modelled.** Fights synced below 100 get level-100 rules.
- **UNVERIFIED in game:**
  - per-action animation locks;
  - whether the client honours Dualcast (1249) for cast time;
  - the follow-up ActionEffect (Technical Finish 33215–33218);
  - status flytext on your own actions;
  - the 0.5s EffectResult delay.
- **Optional (part A step 6):** send the pool's max HP to the client through a `maxHealth` parameter on `IBattleCharaProxy.ReceiveStatusList`. UNVERIFIED whether the client accepts it. Until then, flytext shows absolute numbers while the bar shows a share of the client's own max (100k for bots).

## Stage 1: healing (part B)

Heals restore `PartyHp`, so a healer can keep the party up and the refill can go.

1. **Heal results in the resolver.**
   - `ActionResult` gains per-target heals. Rules rows gain `Heal(potency, range?)`, `HealToFull` (Benediction) and `HealByMissingHp(400, 1100)` (Essential Dignity: linear from 100% HP down to 30%).
   - `Boost` scales heals as well as barriers, so Zoe boosts E.Prognosis's heal.
   - A circle with `CanTargetParty` centres on the aimed member. Only Cure III and Deployment Tactics have that combination.
   - The resolver reports potency × modifiers. The modifiers are the caster's Outgoing statuses and the target's Incoming statuses (table below).
   - AnoMech converts potency to HP with the fight profile's HP per potency: healer 86, tank 67, DPS 57. These are non-crit values from the Dancing Mad clear. Crits run about 26% at ×1.6, so leaving them out undercounts healing by about 15%, which errs on the safe side.
2. **Showing heals (AnoMech).**
   - `ActionEffectEntry.Heal(amount, crit)`: type 0x04, with the same large-value encoding as `Damage`. The log confirms it: Equilibrium's value `B9804001` decodes to 113,024. A crit sets flag 0x20.
   - `ActionServer` puts one Heal entry on each healed target, calls `PartyHp.Heal(target, amount, healer)`, and sends `ClientHealth` in the EffectResult. `Heal` caps at max HP, ignores dead and untracked members, and redraws the bar.
   - Retail's EffectResult comes about 0.6s after a single-target heal and 1.0–1.5s after an AoE.
   - Bots' and plan presses (Concitation, Helios Conjunction, E.Prognosis, Holos, Consolation) heal through the same path.
3. **Regens and barriers.**
   - HoTs tick from the resolver's `Tick` on a 3s server tick, summed per member into one heal.
   - Tick flytext goes out as ActorControl 0x17 with arguments (0, 4, amount, source). UNVERIFIED; if nothing shows, ticks stay silent and only the bar rises.
   - The tick clock must never use `world.Events`, because a run ends once that queue is empty.
   - HoT tick potencies and heal modifiers, by status:

     | Status | Tick | Modifier |
     |---|---|---|
     | Regen 158 | 250 | |
     | Medica II 150 | 150 | |
     | Medica III 3880 | 175 | |
     | Asylum 1912 (ground zone) | 100 | Incoming +10% |
     | Whispering Dawn 315 | 80 | |
     | Aspected Benefic 835 | 250 | |
     | Aspected Helios 836 | 150 | |
     | Helios Conjunction 3894 | 175 | |
     | Opposition 1879 | 100 | |
     | Wheel of Fortune 956 | 100 | |
     | Kerakeia 2938 | 100 | |
     | Physis II 2620 | 130 | Incoming +10% |
     | Seraphism 3885 | 100 | |
     | Sacred Soil 299 | 100 | UNVERIFIED that the regen rides this id |
     | Equilibrium 2681 | 200 | |
     | Aurora 1835 | 200 | |
     | Knight's Benediction 2676 | 250 | |
     | Temperance 1872 | | Outgoing +20% |
     | Neutral Sect 1892 | | Outgoing +20% |
     | Dissipation 791 | | Outgoing +20% |
     | Fey Illumination 317 | | Outgoing +10% |
     | Philosophia 3898 | | Outgoing +20% |
     | Krasis 2622 | | Incoming +20% |
     | Rampart 1191 | | Incoming +15% |
     | Thrill of Battle 87 | | Incoming +20% |

   - **New barriers,** sized as potency × 86: E.Diagnosis 2607 (540), Divine Benison 1218 (500), Intersection 1889 (400), and Haima 2612 (300, over 5 hits).
   - **New mitigation:** Aquaveil 2708 at 15% and Taurochole 2619 at 10%.
   - Adloquium becomes `Heal(300)` plus Galvanize ×1.5.
   - A test checks the existing barrier sizes against potency × 86, within ±12%.
4. **Healer bots (AnoMech `Core/Game/Healing/`).**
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
5. **Remove the refill.**
   - Drop `HealPerSecond` and `TopUpGap` from `MitProfile`, `UmadMitigation.Profile` and `HpPool`. The warning hold becomes a 3s constant.
   - Keep `MitHitDef.Fresh` (Hyperdrive) as "lands on full HP": three ~176k hits 2.09s apart can't be healed between.
   - Tune the thresholds until `UmadHpTests` passes with zero deaths and heals actually happened. Then "Out of HP" can default to Die.
6. **Multiplayer.**
   - The host computes a peer's heal from the `ActedMessage` it already receives.
   - HoT and heal-modifier statuses are added to `HostReport.IsReported`, and `PacketRules.Controls` gets `[0x17] = Everyone`.
   - In the first version, the casting peer sees their bar rise but not their own numbers.

**Heal potencies to cover** (7.x level-100 tooltip values, written by hand and spot-checked against the log):
- **WHM:**
  - Cure 500, Cure II 800, Cure III 600 (10y around the target);
  - Medica 400, Medica II 250 + regen, Medica III 250 + regen;
  - Afflatus Solace 800, Afflatus Rapture 400, Tetragrammaton 700, Assize 400;
  - Regen, Benediction, Asylum, Divine Benison, Aquaveil.
- **SCH:**
  - Physick 450, Adloquium 300, Succor/Concitation 200, Lustrate 600, Indomitability 400;
  - Fey Blessing 320 (20y), Consolation 250 (30y);
  - Whispering Dawn, Seraphism, Dissipation.
- **AST:**
  - Benefic 500, Benefic II 800, Helios 400, Lady of Crowns 400;
  - Aspected Benefic, Aspected Helios / Helios Conjunction 250 + regen;
  - Celestial Intersection 200 + barrier, Celestial Opposition 200 + regen;
  - Essential Dignity, Collective Unconscious.
- **SGE:**
  - Diagnosis 450, Prognosis 300, Druochole 600, Ixochole 400, Taurochole 700;
  - E.Diagnosis, E.Prognosis (100 inside the Boost), Holos 300, Pneuma 600 (20y);
  - Kerachole, Physis II, Haima, Krasis.
- **Tank and DPS:**
  - Clemency 1000, Equilibrium 1200 + regen, Aurora;
  - Second Wind 800, Curing Waltz 300, Vercure 500.
- **Later:**
  - delayed or conditional heals: Excogitation, Liturgy of the Bell, Horoscope, Earthly Star, Macrocosmos, Exaltation, Haima/Panhaima expiry heals, Pepsis, Kardia, Eudaimonia, Confession;
  - crit heals (Recitation, Catalyze) and heals on weaponskills (Bloodwhetting, Nascent Flash, Storm's Path, PLD Blades);
  - other: Thrill of Battle's max-HP heal, healer LB3, AST and SGE bot kits, and snapshotting caster buffs onto HoTs.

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
