# Sage (SGE)

_✅ works · ⚠️ partial · ❌ not simulated · ➖ nothing to simulate (pure damage/heal/mitigation, or a native game button-swap)._

## Actions
| Action | ID | Status | Note |
|--------|----|:------:|------|
| Dosis | 24283 | ➖ | |
| Diagnosis | 24284 | ✅ | Heals 450. |
| Kardia | 24285 | ➖ | Self-buff icon, no gate. |
| Prognosis | 24286 | ✅ | Heals 300. |
| Egeiro | 24287 | ➖ | Raise. |
| Physis | 24288 | ➖ | |
| Phlegma | 24289 | ➖ | |
| Eukrasia | 24290 | ⚠️ | Grants Eukrasia status (2606); gauge byte 0x0C not written. |
| Eukrasian Diagnosis | 24291 | ✅ | Consumes Eukrasia (in clear list). Heals 300 + barrier (2607). |
| Eukrasian Prognosis | 24292 | ✅ | At cap resolves to 37034 (in clear list). |
| Eukrasian Dosis | 24293 | ✅ | At cap resolves to 24314 (in clear list). |
| Soteria | 24294 | ➖ | |
| Icarus | 24295 | ➖ | |
| Druochole | 24296 | ✅ | −1 Addersgall. Heals 600. |
| Dyskrasia | 24297 | ➖ | |
| Kerachole | 24298 | ✅ | −1 Addersgall. |
| Ixochole | 24299 | ✅ | −1 Addersgall. Heals 400. |
| Zoe | 24300 | ➖ | |
| Pepsis | 24301 | ➖ | |
| Physis II | 24302 | ✅ | Physis II regen (2620) + Autophysis (2621). |
| Taurochole | 24303 | ✅ | −1 Addersgall. Heals 700 + Taurochole (2619), 10%. |
| Toxikon | 24304 | ⚠️ | −1 Addersting wired, but Addersting never generated in-sim → unusable. |
| Haima | 24305 | ✅ | Haima barrier (2612), 5 hits. |
| Dosis II | 24306 | ➖ | |
| Phlegma II | 24307 | ➖ | |
| Eukrasian Dosis II | 24308 | ✅ | At cap resolves to 24314 (in clear list). |
| Rhizomata | 24309 | ✅ | +1 Addersgall. |
| Holos | 24310 | ➖ | |
| Panhaima | 24311 | ➖ | |
| Dosis III | 24312 | ➖ | |
| Phlegma III | 24313 | ➖ | |
| Eukrasian Dosis III | 24314 | ✅ | Consumes Eukrasia (in clear list). |
| Dyskrasia II | 24315 | ➖ | |
| Toxikon II | 24316 | ⚠️ | Same as Toxikon — Addersting never generated. |
| Krasis | 24317 | ✅ | Krasis (2622), +20% heals received. |
| Pneuma | 24318 | ✅ | Its heal (600 within 20y) is the follow-up action 27524. |
| Eukrasian Dyskrasia | 37032 | ✅ | Consumes Eukrasia (in clear list). |
| Psyche | 37033 | ➖ | |
| Eukrasian Prognosis II | 37034 | ✅ | Consumes Eukrasia (in clear list). |
| Philosophia | 37035 | ✅ | Grants Philosophia (3898) + Eudaimonia (3899), 20s. |

## Traits
| Trait | Status | Note |
|-------|:------:|------|
| Addersting | ⚠️ | Gain-on-barrier-absorb (Max 3) — the source of the un-generated Addersting gauge; not simulated. |

## Role actions
Repose, Esuna, Lucid Dreaming, Surecast, Rescue — ➖. Swiftcast ✅ (167 → next spell instant).

## Not simulated
- **Toxikon / Toxikon II (24304 / 24316)** — Addersting spend is wired (`CostGauges[69]`) but the gauge is never generated in-sim; its only source is a fully-absorbed barrier, and the sim has no incoming damage, so it stays at 0 and both actions are permanently unusable.
- **Eukrasia gauge byte (SageGauge 0x0C)** — only the status (2606) is set, not the byte. The on-gauge Eukrasia indicator won't light, and if `GetAdjustedActionId` keys the augmented-spell swaps (Dosis III / Diagnosis / Prognosis → Eukrasian) on the gauge byte rather than the status, the upgraded spells won't surface. Needs an in-game check; if gauge-keyed, also write the byte.
