#!/usr/bin/env python3
"""Where a second Addle (a caster in the M2 slot) does the most in Dancing Mad, around the R2 caster's sheet Addles (2026-11-28).

  dmu_addle_plan.py <ACT log> [--since 20261005] [--pull N] [--step 0.5] [--types-from <ACT log>]

User, 2026-11-28 (DMU_Mit_RDM.json): "a party composition where RDM takes the place of M2 (colloquially referred to as fake
melee) so that instead of 2 feints and 1 addle, the party has 1 feint and 2 addles ... R2 retains the mit plan from ikuya,
M2 has to work around it ensuring optimizing instead of replacing feint."

Per pull (dmu_damage_types.py's hits and casts):
  - R2's Addles where the sheet's D4 column puts them, pressed as DMU_Mit_RDM.json presses them (see R2 below);
  - every possible M2 Addle press (each --step s, on Kefka, Chaos or Exdeath while a player is hitting it): what it would
    take off the boss hits of that name it lands on (0.6 s after the press, for 15 s): 10% of magic damage, 5% of physical
    (Addle), on hits R2's Addle is not already on (a second Addle doesn't stack: R2's press replaces it). Logged damage
    under an Addle is scaled back up first (/0.9, /0.95), so the clear's own Addles don't hide what they covered;
  - the best M2 schedule (90 s recast; weighted interval scheduling), against Addle on the sheet's D2 (M2) Feint rows
    and against the Feint itself on those rows (10% physical, 5% magic, stacking with the Addles).
Hits on Graven Image, Neo Exdeath and the other untargetable enemies count for nobody (the sheet: "targeted mitigation
does not work on Wave Cannon").
"""
import argparse
import bisect
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dmu_damage_types import pulls  # noqa: E402

TARGETS = ('Kefka', 'Chaos', 'Exdeath')
DUR, LAND, RECAST = 15.0, 0.6, 90.0


def nth(casts, name, n):
    xs = [c for c in casts if c[1] == name]
    return xs[n - 1] if len(xs) >= n else None


def r2_presses(casts):
    """R2's Addles: DMU_Mit_RDM.json's addleWhen windows, pressed at each window's start (target, time)."""
    out = []

    def at(name, n, off, target='Kefka', from_end=False):
        c = nth(casts, name, n)
        if c:
            out.append((target, c[0] + (c[3] + off if from_end else off), f"{name} #{n}"))
    at('Mystery Magic', 1, 15.0)                   # dtt1: the first Double-trouble Trap, carried to Light of Judgment #1
    at('Forsaken', 1, -3.0, from_end=True)         # forsaken1, carried to Towers I
    at('Light of Judgment', 3, -4.0, from_end=True)  # loj3
    at('Thunder III', 2, 0.3, 'Exdeath')           # thunder1 (Exdeath)
    at('Thunder III', 6, 0.3, 'Exdeath')           # thunder5 (Exdeath)
    at('Ultima Upsurge', 1, 0.3)                   # upsurge1
    at('Ultima Repeater', 2, 0.3)                  # repeater2
    at('Forsaken', 5, 0.3)                         # forsakenHit5
    return sorted(out, key=lambda x: x[1])


def d2_rows(casts):
    """The sheet's D2 (M2) Feint rows, keyed to casts as the tank plans key them (target, time, row)."""
    out = []

    def at(name, n, off, target='Kefka', from_end=False, row=None):
        c = nth(casts, name, n)
        if c:
            out.append((target, c[0] + (c[3] + off if from_end else off), row or f"{name} #{n}"))
    at('Light of Judgment', 1, -2.0, from_end=True, row='P1 Light of Judgment #1 (late, for Hyperdrive)')
    at('Ultimate Embrace', 1, 1.0, row='P2 Ultimate Embrace #1')
    at('Wings of Destruction', 2, 0.5, row='P2 Wings of Destruction #2 -> Ultimate Embrace #2')
    at('Trance', 1, 18.0, 'Chaos', row='P3 Ultima Blaster -> Vacuum Wave, Cyclone (Chaos)')
    at('Thunder III', 6, 0.3, 'Chaos', row='P3 Thunder III 5th set (Chaos)')
    at('Kefka Says', 1, 10.0, row='P4 start (Grand Cross; for autos)')
    at('Maddening Orchestra', 1, 2.0, row='P5 Maddening Orchestra #1 -> Fell Forces')
    at('Forsaken', 2, 6.5, row='P5 Forsaken 1st hit -> 4th')
    return sorted(out, key=lambda x: x[1])


# The M2 plan (DMU_Mit_RDM.json, optSlot 2): each window as (row, target, anchor cast names, which one, from, to), in
# seconds after the anchor's start; the windows from the hit timings in six clears (dmu_damage_types.py, all within 0.3 s).
M2_PLAN = [
    ('P1 Revolting Ruin III #1 (both hits on the MT)', 'Kefka', ('Revolting Ruin III',), 1, 0.0, 4.4),
    ('P1 Gravity III + Light of Judgment #2', 'Kefka', ('Revolting Ruin III',), 2, 24.8, 27.8),
    ('P2 Towers II + III', 'Kefka', ("Past's End", "Future's End"), 1, 3.3, 6.1),
    ('P2 Wings of Destruction #2 + Ultimate Embrace #2', 'Kefka', ('Wings of Destruction',), 1, 5.9, 13.6),
    ('P3 Cyclone (Chaos)', 'Chaos', ('Trance',), 1, 17.0, 31.5),
    ('P3 Black Hole Earthquakes (Chaos)', 'Chaos', ('Slap Happy',), 4, 5.3, 10.0),
    ('P3 Knock Down (Chaos)', 'Chaos', ('Knock Down',), 1, 0.0, 10.0),
    ('P4 Ultima Upsurge #2', 'Kefka', ('Ultima Upsurge',), 2, 0.0, 4.4),
    ('P5 Celestriad', 'Kefka', ('Catastrophic Choice',), 1, 1.5, 4.3),
    ('P5 Forsaken hits 1-4', 'Kefka', ('Forsaken',), 2, 7.8, 9.4),
]


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser()
    ap.add_argument('log')
    ap.add_argument('--since')
    ap.add_argument('--pull', type=int)
    ap.add_argument('--step', type=float, default=0.5)
    ap.add_argument('--types-from', help='an ACT log to learn damage types from first (for FFLogs-converted logs)')
    a = ap.parse_args()
    if a.types_from:
        for _ in pulls(a.types_from, None):
            pass
    for i, p in enumerate(pulls(a.log, a.since), 1):
        if a.pull and i != a.pull:
            continue
        casts, groups = p['casts'], p['groups']
        end = groups[-1]['t'] if groups else 0
        r2 = r2_presses(casts)
        # Each hit as (t, src, addle-free magic damage, physical damage).
        hits = []
        for g in groups:
            if g['src'] not in TARGETS:
                continue
            mag = g['dmgk'].get('magic', 0) / (0.9 if 'Addle' in g['on'] else 1)
            phy = g['dmgk'].get('phys', 0) / (0.95 if 'Addle' in g['on'] else 1)
            hits.append((g['t'], g['src'], mag, phy, g['name']))
        times = [h[0] for h in hits]
        # When each target was being hit by the party (Addle needs it targetable).
        alive = {t: sorted(x for x in p.get('player_hits', {}).get(t, [])) for t in TARGETS}

        def r2_cover(target, t):
            return any(x[0] == target and x[1] + LAND <= t < x[1] + LAND + DUR for x in r2)

        def value(target, t, feint=False):
            """Damage taken off by an Addle (or Feint) on target pressed at t, and the hits it is on."""
            lo, hi = t + LAND, t + LAND + DUR
            if not feint:   # R2's next press on this target replaces it
                nxt = [x[1] + LAND for x in r2 if x[0] == target and x[1] + LAND > lo]
                if nxt:
                    hi = min(hi, min(nxt))
            v, on = 0.0, []
            for h in hits[bisect.bisect_left(times, lo):bisect.bisect_left(times, hi)]:
                if h[1] != target:
                    continue
                if feint:
                    dv = 0.05 * h[2] + 0.10 * h[3]
                else:
                    if r2_cover(target, h[0]):
                        continue
                    dv = 0.10 * h[2] + 0.05 * h[3]
                if dv > 0:
                    v += dv
                    on.append(h[4])
            return v, on

        def targetable(target, t):
            xs = alive[target]
            j = bisect.bisect_left(xs, t - 3.0)
            return j < len(xs) and xs[j] <= t + 1.0

        cands = []
        t = 0.0
        while t < end:
            best = max(((value(x, t)[0], x) for x in TARGETS if targetable(x, t)), default=(0, None))
            if best[1] and best[0] > 0:
                cands.append((t, best[1], best[0]))
            t += a.step
        # Weighted interval scheduling with a 90 s gap between presses.
        ts_ = [c[0] for c in cands]
        best = [0.0] * (len(cands) + 1)
        pick = [None] * (len(cands) + 1)
        for k, (t, x, v) in enumerate(cands, 1):
            j = bisect.bisect_right(ts_, t - RECAST)
            take = v + best[j]
            if take > best[k - 1]:
                best[k], pick[k] = take, (k, j)
            else:
                best[k], pick[k] = best[k - 1], None
        plan, k = [], len(cands)
        while k > 0:
            if pick[k]:
                plan.append(cands[k - 1])
                k = pick[k][1]
            else:
                k -= 1
        plan.reverse()

        def label(t):
            prev = [c for c in casts if c[0] <= t and c[2] in TARGETS + ('Neo Exdeath',)]
            c = prev[-1] if prev else None
            if not c:
                return ''
            n = sum(1 for x in casts if x[1] == c[1] and x[0] <= c[0])
            return f"{c[1]} #{n} +{t - c[0]:.1f}"

        def mmss(t):
            return f"{int(t // 60)}:{t % 60:04.1f}"

        print(f"== pull {i} {p['T']:%Y-%m-%d %H:%M:%S} (to {mmss(end)})")
        print("  R2 (sheet D4):", ', '.join(f"{mmss(t)} {x} ({row})" for x, t, row in r2))
        print("  best M2 Addles:")
        for t, x, v in plan:
            vv, on = value(x, t)
            print(f"    {mmss(t)}  {x:8} {label(t):34} -{vv / 1000:6.1f}k  on {', '.join(dict.fromkeys(on))}")
        print(f"    total -{best[-1] / 1000:.1f}k")
        tot_a = tot_f = 0.0
        print("  Addle (and Feint) on the sheet's D2 Feint rows:")
        last = -999
        for x, t, row in d2_rows(casts):
            va, on = value(x, t) if targetable(x, t) and t - last >= RECAST else (0.0, ['(not targetable or on cooldown)'])
            vf, _ = value(x, t, feint=True)
            if va > 0:
                last = t
            tot_a += va
            tot_f += vf
            print(f"    {mmss(t)}  {row:52} Addle -{va / 1000:6.1f}k  Feint -{vf / 1000:6.1f}k  on {', '.join(dict.fromkeys(on))}")
        print(f"    total Addle -{tot_a / 1000:.1f}k, Feint -{tot_f / 1000:.1f}k")
        # The M2 plan as the rules press it: at the window's first moment the Addle is back, the target is being hit, and no
        # other Addle has 2 s or more left on it (the rule's hold), pressed 0.3 s in (a weave window).
        print("  M2 plan (rules):")
        ready, tot_p = 0.0, 0.0
        for row, x, names_, n, lo, hi in M2_PLAN:
            xs = [c for c in casts if c[1] in names_]
            if len(xs) < n:
                print(f"    {'':7}  {row:52} (no {names_[0]} #{n})")
                continue
            a0 = xs[n - 1][0]
            t, done = max(a0 + lo, ready) + 0.3, None
            while t <= a0 + hi:
                held = any(r[0] == x and r[1] + LAND <= t < r[1] + LAND + DUR - 2 for r in r2)
                if targetable(x, t) and not held:
                    done = t
                    break
                t += 0.1
            if done is None:
                print(f"    {'':7}  {row:52} missed (Addle back {mmss(ready)})")
                continue
            v, on = value(x, done)
            ready = done + RECAST
            tot_p += v
            print(f"    {mmss(done)}  {row:52} -{v / 1000:6.1f}k  on {', '.join(dict.fromkeys(on))}")
        print(f"    total -{tot_p / 1000:.1f}k (best {best[-1] / 1000:.1f}k, Addle on the D2 rows {tot_a / 1000:.1f}k)")
        print(f"SUMMARY plan={tot_p / 1000:.1f} best={best[-1] / 1000:.1f} d2addle={tot_a / 1000:.1f} d2feint={tot_f / 1000:.1f} end={end:.0f}")


if __name__ == '__main__':
    main()
