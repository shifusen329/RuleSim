#!/usr/bin/env python3
"""What a Dancer pressed instead of Saber Dance while it was available, from your own ACT log (2026-12-14).

  dnc_saber_audit.py <ACT log> [...] [--me id] [--zone 553] [--min 60] [--list] [--hold 80]

User, 2026-12-14: "Identify what ... is causing abilities with lower potency to be prioritized over Saber Dance when it's
available." The log's own gauge lines (type 31, Dancer: feathers in the third byte, Esprit in the fourth) give the Esprit
before every weaponskill; the status lines give Technical Finish and the procs. For every GCD pressed with 50 Esprit or
more that was not Saber Dance (or Dance of the Dawn, which spends the same 50):

  - the action, its potency against Saber Dance's 540, the Esprit, whether Technical Finish was up;
  - totals by action, split under Technical Finish / outside it at 50-79 Esprit / outside it at --hold (80) or more:
    outside the burst the standard rotation pools to 80 (DNC_ST.json's optStandardRotation, or optEspritHold), so the
    50-79 column is that hold at work; the other two columns are the rule order;
  - Esprit lost to the cap (gauge at 100 when more came in can't be seen; the time spent at 100 is printed).

--list prints each one with its time.
"""
import collections
import datetime as dt
import sys

POT = {'Cascade': 220, 'Fountain': 280, 'Reverse Cascade': 280, 'Fountainfall': 340, 'Saber Dance': 540, 'Last Dance': 540,
       'Tillana': 600, 'Starfall Dance': 600, 'Finishing Move': 850, 'Dance of the Dawn': 1000, 'Windmill': 120,
       'Bladeshower': 160, 'Rising Windmill': 160, 'Bloodshower': 200,
       'Standard Step': 0, 'Technical Step': 0, 'Emboite': 0, 'Entrechat': 0, 'Jete': 0, 'Pirouette': 0,
       'Double Standard Finish': 850, 'Single Standard Finish': 540, 'Standard Finish': 360,
       'Quadruple Technical Finish': 1300, 'Triple Technical Finish': 900, 'Double Technical Finish': 720,
       'Single Technical Finish': 540, 'Technical Finish': 350}
DANCE = {'Standard Step', 'Technical Step', 'Emboite', 'Entrechat', 'Jete', 'Pirouette'}
FINISH = {n for n in POT if n.endswith('Finish')}
WATCH = {'Technical Finish', 'Standard Step', 'Technical Step', 'Last Dance Ready', 'Finishing Move Ready',
         'Flourishing Finish', 'Flourishing Starfall', 'Dance of the Dawn Ready', 'Silken Symmetry', 'Silken Flow',
         'Flourishing Symmetry', 'Flourishing Flow'}


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def clock(r):
    return f'{int(r // 60)}:{r % 60:04.1f}'


def pulls(path, me_arg, zone_arg):
    zone, me, job, cur = None, me_arg, None, None
    esprit, up = 0, {}
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.decode('utf-8', 'replace').split('|')[2]
        elif p.startswith(b'02|') and not me_arg:
            me = raw.decode('utf-8', 'replace').split('|')[2]
        elif p.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 4 and l[2] == me:
                job = l[4]
        elif zone_arg and zone != zone_arg:
            continue
        elif p.startswith(b'31|'):
            l = raw.decode().split('|')
            if l[2] == me and l[3][-2:].upper() == '26':
                v = int(l[3], 16)
                t = ts(l[1])
                if cur is not None:
                    cur['gauge'].append(((t - cur['T']).total_seconds(), (v >> 24) & 0xFF, (v >> 16) & 0xFF))
        elif p.startswith(b'26|') or p.startswith(b'30|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[7] == me and l[3] in WATCH and cur is not None:
                r = (ts(l[1]) - cur['T']).total_seconds()
                cur['st'].append((r, l[3], l[0] == '26', float(l[4] or 0)))
        elif p == b'260|':
            l = raw.decode().split('|')
            if l[3] == '1' and cur is None:
                cur = {'T': ts(l[1]), 'acts': [], 'gauge': [], 'st': [], 'job': job}
            elif l[3] == '0' and cur is not None:
                cur['len'] = (ts(l[1]) - cur['T']).total_seconds()
                yield cur
                cur = None
        elif cur is not None and (p.startswith(b'21|') or p.startswith(b'22|')):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me and l[5] in POT:
                r = (ts(l[1]) - cur['T']).total_seconds()
                if not cur['acts'] or cur['acts'][-1][1] != l[5] or r - cur['acts'][-1][0] > 0.3:
                    cur['acts'].append((r, l[5]))
    if cur is not None and cur['acts']:
        cur['len'] = cur['acts'][-1][0]
        yield cur


def main():
    args = sys.argv[1:]
    opt = {'me': None, 'zone': None, 'min': 60.0, 'list': False, 'hold': 80.0}
    logs, i = [], 0
    while i < len(args):
        a = args[i]
        if a == '--list':
            opt['list'] = True
        elif a.startswith('--'):
            k = a[2:]
            opt[k] = args[i + 1] if k in ('me', 'zone') else float(args[i + 1]); i += 1
        else:
            logs.append(a)
        i += 1
    tot = collections.defaultdict(lambda: [0, 0, 0])
    n_pulls = sabers = at_cap = mins = 0
    for path in logs:
        for pl in pulls(path, opt['me'], opt['zone']):
            if pl['job'] != '26' or pl['len'] < opt['min']:
                continue
            n_pulls += 1; mins += pl['len'] / 60
            g = pl['gauge']; st = pl['st']
            gi = si = 0
            esprit = 0
            up = {}
            rows = []
            for r, nm in pl['acts']:
                while gi < len(g) and g[gi][0] < r - 0.05:
                    esprit = g[gi][1]; gi += 1
                while si < len(st) and st[si][0] < r - 0.05:
                    _, name, gained, dur = st[si]
                    if gained: up[name] = st[si][0] + dur
                    else: up.pop(name, None)
                    si += 1
                tech = up.get('Technical Finish', 0) > r
                if nm == 'Saber Dance':
                    sabers += 1
                if esprit >= 100:
                    at_cap += 1
                if esprit >= 50 and nm not in ('Saber Dance', 'Dance of the Dawn'):
                    col = 0 if tech else 2 if esprit >= opt['hold'] else 1
                    key = 'dance steps' if nm in DANCE else 'dance finish' if nm in FINISH else nm
                    tot[key][col] += 1
                    procs = [k for k in ('Last Dance Ready', 'Finishing Move Ready', 'Flourishing Finish', 'Flourishing Starfall',
                                         'Dance of the Dawn Ready') if up.get(k, 0) > r]
                    rows.append((r, nm, esprit, tech, procs))
            if opt['list'] and rows:
                print(f"===== {pl['T']}  {pl['len']:.0f} s")
                for r, nm, e, tech, procs in rows:
                    print(f"  {clock(r)} {nm:26s} {POT[nm]:4d} potency  Esprit {e:3d}  {'Technical Finish' if tech else 'outside the burst':17s} {', '.join(procs)}")
    print(f"\n{n_pulls} Dancer pulls, {mins:.0f} min; Saber Dance {sabers}; GCDs pressed at 100 Esprit: {at_cap}")
    print(f"GCDs pressed with 50+ Esprit that were not Saber Dance (540) or Dance of the Dawn:")
    print(f"  {'action':24s} potency   under Technical Finish   outside, 50-{opt['hold'] - 1:.0f}   outside, {opt['hold']:.0f}+")
    for k, v in sorted(tot.items(), key=lambda kv: -sum(kv[1])):
        pot = '-' if k == 'dance steps' else '850' if k == 'dance finish' else str(POT[k])
        print(f"  {k:24s} {pot:>7s}   {v[0]:22d}   {v[1]:14d}   {v[2]:12d}")
    s = [sum(v[c] for v in tot.values()) for c in range(3)]
    low = [sum(v[c] for k, v in tot.items() if k in POT and POT[k] < 540 and k not in DANCE) for c in range(3)]
    print(f"  {'all':24s} {'':>7s}   {s[0]:22d}   {s[1]:14d}   {s[2]:12d}")
    print(f"  {'weaker than Saber Dance':24s} {'':>7s}   {low[0]:22d}   {low[1]:14d}   {low[2]:12d}")


if __name__ == '__main__':
    main()
