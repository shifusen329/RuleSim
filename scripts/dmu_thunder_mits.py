#!/usr/bin/env python3
"""Dancing Mad Phase 3: what each tank had for Exdeath's Thunder III sets, and who gave it (2026-12-03).

  dmu_thunder_mits.py <ACT log or folder> [...] [--from "2026-12-02 19:00"] [--to "2026-12-03 00:00"] [--you-job RDM]
                      [--quiet] [--sets 2,3,4,5,6]

For every pull that reached the second Thunder III cast and every Thunder III cast in it (TH#1 is Stray Flames' and hits
no tank), per tank (MT = whom Revolting Ruin III #1 was cast at, OT = #2's):
  - the hits it took (seconds after the cast starts, % of max HP, HP % before the hit);
  - its own mitigation presses from 15 s before the cast to 10 s after (same clock);
  - what anyone else pressed on it in that window (healers' Taurochole, Divine Benison, Exaltation, cards, heals...);
  - every mitigation status on it at its first hit, with the job that applied it.
Then a summary by slot and job: how often each press / status / outside help came, with the median time, and the
party-wide mitigation up at the hits. --you-job keeps the pulls the log's own player was on that job. Times are local
log time. The phase's other casts (The Decisive Battle, Earthquake) are printed against each Thunder III cast once, so
the windows of the rule files can be checked.
"""
import argparse
import collections
import datetime as dt
import os
import re
import statistics

JOB = {0x13: 'PLD', 0x15: 'WAR', 0x20: 'DRK', 0x25: 'GNB', 0x18: 'WHM', 0x1C: 'SCH', 0x21: 'AST', 0x28: 'SGE', 0x14: 'MNK',
       0x16: 'DRG', 0x1E: 'NIN', 0x22: 'SAM', 0x27: 'RPR', 0x29: 'VPR', 0x17: 'BRD', 0x1F: 'MCH', 0x26: 'DNC', 0x19: 'BLM',
       0x1B: 'SMN', 0x23: 'RDM', 0x2A: 'PCT', 0x24: 'BLU'}
TANKS = {'PLD', 'WAR', 'DRK', 'GNB'}
HEALERS = {'WHM', 'SCH', 'AST', 'SGE'}
# The tank's own presses.
OWN = {'Rampart', 'Camouflage', 'Nebula', 'Great Nebula', 'Heart of Stone', 'Heart of Corundum', 'Aurora', 'Superbolide',
       'Sentinel', 'Guardian', 'Bulwark', 'Sheltron', 'Holy Sheltron', 'Intervention', 'Hallowed Ground', 'Cover',
       'Vengeance', 'Damnation', 'Thrill of Battle', 'Raw Intuition', 'Bloodwhetting', 'Nascent Flash', 'Holmgang',
       'Equilibrium', 'Shadow Wall', 'Shadowed Vigil', 'Dark Mind', 'The Blackest Night', 'Oblation', 'Living Dead',
       "Arm's Length", 'Reprisal', 'Provoke', 'Shirk', 'Divine Veil', 'Shake It Off', 'Heart of Light', 'Dark Missionary',
       'Passage of Arms'}
# Statuses that mitigate, shield or heal over time (on the tank at the hit).
MIT = re.compile(
    r"^(Rampart|Guardian|Sentinel|Bulwark|Holy Sheltron|Sheltron|Knight's Resolve|Knight's Benediction|Intervention|"
    r"Divine Veil|Arms Up|Cover|Hallowed Ground|Damnation|Vengeance|Thrill of Battle|Bloodwhetting|Stem the Flow|"
    r"Stem the Tide|Raw Intuition|Nascent Flash|Nascent Glint|Holmgang|Shake It Off|Shadowed Vigil|Vigilant|Shadow Wall|"
    r"Dark Mind|The Blackest Night|Blackest Night|Oblation|Dark Missionary|Living Dead|Walking Dead|Undead Rebirth|"
    r"Great Nebula|Nebula|Camouflage|Heart of Corundum|Clarity of Corundum|Catharsis of Corundum|Heart of Stone|"
    r"Heart of Light|Aurora|Superbolide|Aquaveil|Divine Benison|Temperance|Divine Caress|Divine Aura|Regen|Medica II|"
    r"Medica III|Asylum|Liturgy of the Bell|Exaltation|The Bole|The Spire|The Ewer|The Arrow|Intersection|"
    r"Collective Unconscious|Wheel of Fortune|Sun Sign|Neutral Sect|Aspected Benefic|Aspected Helios|Helios Conjunction|"
    r"Horoscope|Horoscope Helios|Macrocosmos|Galvanize|Catalyze|Protraction|Excogitation|Sacred Soil|Fey Illumination|"
    r"Seraphic Illumination|Seraphic Veil|Desperate Measures|Expedience|Consolation|Haima|Haimatinon|Panhaima|"
    r"Panhaimatinon|Taurochole|Kerachole|Kerakeia|Holosakos|Holos|Krasis|Eukrasian Diagnosis|Differential Diagnosis|"
    r"Eukrasian Prognosis|Physis II|Philosophia|Eudaimonia|Autophysis|Zoe|Shield Samba|Tactician|Troubadour|"
    r"Magick Barrier|Radiant Aegis|Tempera Coat|Tempera Grassa|Improvised Finish|Reprisal|Addle|Feint|Dismantle)$")
ENEMY_DEBUFF = {'Reprisal', 'Addle', 'Feint', 'Dismantle'}
ANCHORS = ['the Decisive Battle', 'Earthquake', 'Bowels of Agony', 'Trance', 'Slap Happy', 'Definition of Insanity']


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def amount(v):
    v = int(v, 16)
    return (v >> 16) + ((v & 0xFF) << 16 if v & 0x4000 else 0)


def pulls(path, t_from, t_to):
    zone, T, cur, jobs, names, me = None, None, None, {}, {}, None
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
            continue
        if p.startswith(b'02|'):
            me = raw.decode('utf-8', 'replace').split('|')[2]
            continue
        if p.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 4 and l[2][:1] == '1':
                try:
                    jobs[l[2]] = int(l[4], 16)
                except ValueError:
                    pass
                names[l[2]] = l[3]
            continue
        if zone != '553':
            continue
        if p == b'260|':
            l = raw.decode().split('|')
            t = ts(l[1])
            if l[3] == '1' and T is None:
                if (t_from and t < t_from) or (t_to and t >= t_to):
                    continue
                T = t
                cur = {'T': T, 'file': os.path.basename(path), 'casts': collections.defaultdict(list),
                       'cast_tgt': collections.defaultdict(list), 'hits': [], 'acts': [], 'status': [], 'hp': {}}
            elif l[3] == '0' and T is not None:
                cur['jobs'], cur['names'], cur['me'] = dict(jobs), dict(names), me
                yield cur
                T = None
            continue
        if T is None:
            continue
        if p.startswith(b'20|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2][:1] == '4':
                r = (ts(l[1]) - T).total_seconds()
                c = cur['casts'][l[5]]
                if not c or r - c[-1] > 2:
                    c.append(r)
                    cur['cast_tgt'][l[5]].append(l[6])
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            r = (ts(l[1]) - T).total_seconds()
            if l[2][:1] == '4' and l[6][:1] == '1':
                d = sum(amount(l[k + 1]) for k in range(8, 24, 2) if l[k] and int(l[k], 16) & 0xFF in (3, 5, 6))
                try:
                    hp, mx = int(l[24]), int(l[25])
                except (ValueError, IndexError):
                    hp, mx = 0, 0
                cur['hits'].append((r, l[5], l[6], d, hp, mx, l[2]))
            elif l[2][:1] == '1':
                a = cur['acts']
                # An area action logs one line per target: keep one per (source, action, target).
                a.append((r, l[2], l[5], l[6]))
        elif p.startswith(b'26|') or p.startswith(b'30|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 8 and MIT.match(l[3]):
                cur['status'].append(((ts(l[1]) - T).total_seconds(), p.startswith(b'26|'), l[3], l[7], l[5]))
    if T is not None:
        cur['jobs'], cur['names'], cur['me'] = dict(jobs), dict(names), me
        yield cur


def up_at(status, who, t):
    on = {}
    for r, gain, name, tgt, src in status:
        if r > t:
            break
        if tgt != who:
            continue
        if gain:
            on[(name, src)] = r
        else:
            on.pop((name, src), None)
    return on


def med(v):
    return statistics.median(v) if v else 0.0


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('paths', nargs='+')
    ap.add_argument('--from', dest='t_from')
    ap.add_argument('--to', dest='t_to')
    ap.add_argument('--you-job')
    ap.add_argument('--sets', default='2,3,4,5,6')
    ap.add_argument('--quiet', action='store_true', help='summary only')
    a = ap.parse_args()
    t_from = dt.datetime.fromisoformat(a.t_from) if a.t_from else None
    t_to = dt.datetime.fromisoformat(a.t_to) if a.t_to else None
    sets = [int(x) for x in a.sets.split(',')]
    logs = []
    for p in a.paths:
        if os.path.isdir(p):
            for root, _, files in os.walk(p):
                logs += [os.path.join(root, f) for f in files if re.match(r'Network_\d+_\d+\.log$', f)]
        else:
            logs.append(p)
    # summary[(slot, job)][set] -> dicts of lists
    S = collections.defaultdict(lambda: collections.defaultdict(lambda: {
        'n': 0, 'hit': collections.Counter(), 'own': collections.defaultdict(list), 'help': collections.defaultdict(list),
        'up': collections.Counter(), 'pct': [], 'died': 0}))
    gaps = collections.defaultdict(list)
    order = collections.defaultdict(collections.Counter)
    npulls = 0
    for log in sorted(logs):
        for c in pulls(log, t_from, t_to):
            th = c['casts'].get('Thunder III', [])
            rr3 = c['cast_tgt'].get('Revolting Ruin III', [])
            if len(th) < 2 or len(rr3) < 2:
                continue
            jobs = {i: JOB.get(j, '?') for i, j in c['jobs'].items()}
            if a.you_job and jobs.get(c['me']) != a.you_job:
                continue
            npulls += 1
            slot = {rr3[0]: 'MT', rr3[1]: 'OT'}
            tanks = sorted((i for i in slot if jobs.get(i) in TANKS), key=lambda i: slot[i])
            party = {i for r, i, _, _ in c['acts']}
            heal = sorted({jobs[i] for i in party if jobs.get(i) in HEALERS})
            if not a.quiet:
                print(f"== {c['file']} {c['T']:%Y-%m-%d %H:%M}  you {jobs.get(c['me'], '?')}  "
                      + '  '.join(f"{slot[t]} {jobs[t]} {c['names'].get(t, t)}" for t in tanks) + f"  healers {'+'.join(heal)}")
            for k in range(1, len(th)):
                gaps[f'TH#{k} -> TH#{k + 1}'].append(th[k] - th[k - 1])
            for an in ANCHORS:
                for i, t0 in enumerate(c['casts'].get(an, []), 1):
                    near = min(range(len(th)), key=lambda k: abs(th[k] - t0))
                    if abs(th[near] - t0) < 60:
                        gaps[f'{an} #{i} from TH#{near + 1}'].append(t0 - th[near])
            # The invulnerability set: A = the tank Thunder III #3 hits (twice), B = #5's. Known from either.
            tset = {}
            for n3, lab, oth in ((3, 'A', 'B'), (5, 'B', 'A')):
                if len(th) >= n3:
                    got = {h[2] for h in c['hits'] if h[1] == 'Thunder III' and th[n3 - 1] <= h[0] < th[n3 - 1] + 12 and h[2] in slot}
                    if len(got) == 1 and len(tanks) == 2:
                        one = got.pop()
                        tset.setdefault(one, lab)
                        tset.setdefault([t for t in tanks if t != one][0], oth)
            if not a.quiet and tset:
                print('  sets: ' + ', '.join(f"{slot[t]} {jobs[t]} = {tset.get(t, '?')}" for t in tanks))
            for n in sets:
                if len(th) < n:
                    continue
                t0 = th[n - 1]
                nxt = th[n] if len(th) > n else t0 + 30
                if not a.quiet:
                    tgt = c['cast_tgt']['Thunder III'][n - 1]
                    print(f"  TH#{n} at {int(t0 // 60)}:{t0 % 60:04.1f}, cast at {slot.get(tgt, '?')} {c['names'].get(tgt, tgt)}")
                for tk in tanks:
                    key = (slot[tk], jobs[tk])
                    s = S[key][n]
                    s['n'] += 1
                    if n in (2, 4, 6):
                        hh = [round(h[0] - t0) for h in c['hits'] if h[2] == tk and h[1] == 'Thunder III' and t0 <= h[0] < t0 + 12]
                        order[(tset.get(tk, '?'), n)]['/'.join(f'+{x}' for x in hh) or 'none'] += 1
                    hits = [h for h in c['hits'] if h[2] == tk and h[1] == 'Thunder III' and t0 <= h[0] < min(nxt, t0 + 12)]
                    s['hit'][tuple(round(h[0] - t0, 0) for h in hits)] += 1
                    for h in hits:
                        if h[5]:
                            s['pct'].append(100 * h[3] / h[5])
                    own, seen = [], set()
                    for r, who, act, tgt in c['acts']:
                        if who == tk and act in OWN and t0 - 15 <= r <= t0 + 10 and (act, round(r)) not in seen:
                            seen.add((act, round(r)))
                            own.append((r - t0, act))
                    for d, act in own:
                        s['own'][act].append(d)
                    helps, seen = [], set()
                    for r, who, act, tgt in c['acts']:
                        if who != tk and tgt == tk and t0 - 15 <= r <= t0 + 10 and act not in ('Attack', 'attack') \
                                and (who, act, round(r)) not in seen:
                            seen.add((who, act, round(r)))
                            helps.append((r - t0, act, jobs.get(who, '?')))
                    for d, act, j in helps:
                        s['help'][f'{act} ({j})'].append(d)
                    up = {}
                    if hits:
                        up = up_at(c['status'], tk, hits[0][0] - 0.01)
                        for (name, src), r in up.items():
                            s['up'][f"{name} ({jobs.get(src, 'self' if src == tk else '?')})"] += 1
                        # party-wide debuffs on the boss that cast the hit
                        boss = up_at(c['status'], hits[0][6], hits[0][0] - 0.01)
                        for (name, src), r in boss.items():
                            if name in ENEMY_DEBUFF:
                                s['up'][f"{name} on boss ({jobs.get(src, '?')})"] += 1
                    if not a.quiet:
                        hs = ', '.join(f"{h[0] - t0:+.1f} {100 * h[3] / h[5] if h[5] else 0:.0f}% (HP {100 * h[4] / h[5] if h[5] else 0:.0f}%)" for h in hits)
                        print(f"     {slot[tk]} {jobs[tk]}: hits [{hs}]")
                        print('        own:  ' + (', '.join(f'{act} {d:+.1f}' for d, act in own) or '-'))
                        print('        help: ' + (', '.join(f'{act} {j} {d:+.1f}' for d, act, j in helps) or '-'))
                        if hits:
                            print('        up at 1st hit: ' + (', '.join(sorted(
                                f"{name}<{jobs.get(src, '?')} {hits[0][0] - r:.1f}s" for (name, src), r in up.items())) or '-'))
    print(f'\n==== {npulls} pulls ====')
    print('\n==== Phase 3 clock (median seconds; n) ====')
    for k, v in gaps.items():
        print(f'   {k:38} {med(v):+7.1f}  ({min(v):+.1f} to {max(v):+.1f}; n {len(v)})')
    print()
    print('==== which hit is whose, by invulnerability set (A takes Thunder III #3 twice, B #5) ====')
    for (lab, n), cnt in sorted(order.items()):
        print(f"   set {lab}  TH#{n}: " + ', '.join(f'{k} x{v}' for k, v in cnt.most_common()))
    for key in sorted(S):
        print(f'\n==== {key[0]} {key[1]} ====')
        for n in sorted(S[key]):
            s = S[key][n]
            pat = ', '.join(f"{'/'.join(f'+{x:.0f}' for x in k) or 'none'} x{v}" for k, v in s['hit'].most_common())
            pct = f"  hit size median {med(s['pct']):.0f}% of max HP" if s['pct'] else ''
            print(f"  TH#{n}  ({s['n']} pulls)  hits: {pat}{pct}")
            print('     own:   ' + (', '.join(f'{k} {len(v)} ({med(v):+.1f})' for k, v in sorted(s['own'].items(), key=lambda kv: med(kv[1]))) or '-'))
            print('     help:  ' + (', '.join(f'{k} {len(v)} ({med(v):+.1f})' for k, v in sorted(s['help'].items(), key=lambda kv: -len(kv[1]))) or '-'))
            print('     up at the 1st hit: ' + (', '.join(f'{k} {v}' for k, v in s['up'].most_common()) or '-'))


if __name__ == '__main__':
    main()
