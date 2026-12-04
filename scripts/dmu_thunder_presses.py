#!/usr/bin/env python3
"""Dancing Mad Phase 3: what one player (the log's own, e.g. a ranked healer in an FFLogs fight rebuilt by fflogs_pull.sh)
pressed around each of Exdeath's Thunder III sets (2026-12-04).

  dmu_thunder_presses.py <log or folder> [...]

Per pull and per Thunder III cast #2-#6: which tank each hit landed on (MT = whom Revolting Ruin III #1 was cast at), every
non-damage action the player pressed from 12 s before the cast to 10 s after (single-target ones with their target), and
the statuses that player had on each tank at its first hit. Then a count per set. Uses dmu_thunder_mits.py's parser. A
tank whose name convert.py could not carry (quotes in it) is missing from the slots.
"""
import sys, os, re, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmu_thunder_mits as m
DPS = re.compile(r'Dosis|Toxikon|Phlegma|Psyche|Dyskrasia|^Eukrasia$|Lucid|Swiftcast|Sprint|Icarus|Rhizomata|Soteria|attack|Tincture|Egeiro|Surecast|Rescue', re.I)
logs = []
for p in sys.argv[1:]:
    if os.path.isdir(p):
        for root, _, files in os.walk(p):
            logs += [os.path.join(root, f) for f in files if re.match(r'Network_\d+_\d+\.log$', f)]
    else:
        logs.append(p)
tot = collections.defaultdict(lambda: collections.defaultdict(list))
for log in sorted(logs):
    for c in m.pulls(log, None, None):
        th = c['casts'].get('Thunder III', []); rr3 = c['cast_tgt'].get('Revolting Ruin III', [])
        jobs = {i: m.JOB.get(j, '?') for i, j in c['jobs'].items()}
        me = c['me']; slot = {}
        if len(rr3) >= 2: slot = {rr3[0]: 'MT', rr3[1]: 'OT'}
        print(f"== {os.path.basename(os.path.dirname(log))} {c['names'].get(me)} ({jobs.get(me)})  tanks: " + ', '.join(f"{s} {jobs.get(t,'?')}" for t, s in slot.items()))
        for n in range(2, min(len(th), 6) + 1):
            t0 = th[n - 1]
            hits = sorted((round(h[0] - t0, 1), slot.get(h[2], '?')) for h in c['hits'] if h[1] == 'Thunder III' and t0 <= h[0] < t0 + 12 and h[2] in slot)
            seen = {}; out = []
            for r, who, act, tgt in c['acts']:
                if who != me or DPS.search(act) or not (t0 - 12 <= r <= t0 + 10): continue
                k = (act, round(r))
                if k in seen:
                    if tgt in slot: seen[k].add(slot[tgt])
                    continue
                seen[k] = set([slot[tgt]] if tgt in slot else [])
                out.append((r - t0, act, tgt, k))
            parts = []
            for d, act, tgt, k in out:
                single = act in ('Taurochole', 'Druochole', 'Krasis', 'Haima', 'Eukrasian Diagnosis', 'Diagnosis', 'Kardia')
                to = (' -> ' + slot.get(tgt, c['names'].get(tgt, '?') if tgt != me else 'self')) if single else ''
                parts.append(f'{act}{to} {d:+.1f}')
                tot[n][act + (to if single and tgt in slot else '')].append(d)
            st = []
            for tk, s in slot.items():
                hh = [h for h in c['hits'] if h[2] == tk and h[1] == 'Thunder III' and t0 <= h[0] < t0 + 12]
                if hh:
                    up = m.up_at(c['status'], tk, hh[0][0] - 0.01)
                    mine = sorted({name for (name, src) in up if src == me})
                    st.append(f"{s}@{hh[0][0]-t0:+.1f}: " + (', '.join(mine) or '-'))
            print(f"  TH#{n} hits {' '.join(f'{s}{d:+.1f}' for d, s in hits) or 'none'}")
            print('     pressed: ' + (', '.join(parts) or '-'))
            print('     Sage statuses on the tank at its hit: ' + '; '.join(st))
print()
for n in sorted(tot):
    print(f'TH#{n}: ' + ', '.join(f'{k} x{len(v)}' for k, v in sorted(tot[n].items(), key=lambda kv: -len(kv[1]))))
