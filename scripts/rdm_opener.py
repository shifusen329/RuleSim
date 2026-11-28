#!/usr/bin/env python3
"""A Red Mage's Dancing Mad openers: GCDs, the oGCDs woven between them, and where the GCD was clipped (2026-11-28).

  rdm_opener.py <ACT log> [--since 20261128] [--me 10041112] [--to 30] [--quiet]

User, 2026-11-28: "address the oGCD clipping in the opener" (RDM_ST.json, DMU_Mit_RDM.json). Per pull (zone 0x553, combat
windows from the 260 lines), your actions in the first --to seconds, from the pull's start: each GCD with its cast start
(20 line) or, for an instant, its use (21/22), and the oGCDs after it. A GCD's slot ends when the next GCD could start:
its recast (2.5 s spells and finishers scaled by your measured spell speed, 1.5 s for Enchanted Riposte / Zwerchhau, 2.2 s
Enchanted Redoublement) or its cast, whichever is longer. Clipping = the next GCD started later than that, with oGCDs in
between (each oGCD locks ~0.6-0.7 s; two fit after an instant, none after a hard cast that ends on the GCD). Summary:
clips by the oGCD pair that caused them, and the delay they added.
"""
import argparse
import collections
import datetime as dt
import statistics
import sys

GCD = {'Jolt III', 'Jolt II', 'Verthunder III', 'Veraero III', 'Verfire', 'Verstone', 'Verflare', 'Verholy', 'Scorch',
       'Resolution', 'Grand Impact', 'Enchanted Riposte', 'Enchanted Zwerchhau', 'Enchanted Redoublement', 'Verthunder II',
       'Veraero II', 'Impact', 'Enchanted Moulinet', 'Enchanted Moulinet Deux', 'Enchanted Moulinet Trois', 'Vercure',
       'Verraise', 'Riposte', 'Zwerchhau', 'Redoublement'}
FIXED = {'Enchanted Riposte': 1.5, 'Enchanted Zwerchhau': 1.5, 'Enchanted Redoublement': 2.2, 'Enchanted Moulinet': 1.5,
         'Enchanted Moulinet Deux': 1.5, 'Enchanted Moulinet Trois': 1.5}
CAST = {'Jolt III': 2.0, 'Verthunder III': 5.0, 'Veraero III': 5.0, 'Verfire': 2.0, 'Verstone': 2.0, 'Verthunder II': 2.0,
        'Veraero II': 2.0, 'Impact': 5.0, 'Vercure': 2.0, 'Verraise': 10.0}


def ts(s):
    return dt.datetime.fromisoformat(s[:26])


def pulls(path, since, me):
    """Each pull's lines (yours, and the party's hits on enemies) from 15 s before ACT's combat flag (which comes up to ~3 s
    into the pull) to its end, timed from the party's first hit on an enemy."""
    zone, inc, buf, lines = None, False, collections.deque(), []
    for raw in open(path, 'rb'):
        h = raw[:4]
        if h.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
            continue
        if zone != '553':
            continue
        if h == b'260|':
            l = raw.decode().split('|')
            if since and l[1][:10].replace('-', '') < since:
                continue
            if l[3] == '1' and not inc:
                inc, lines = True, list(buf)
                buf.clear()
            elif l[3] == '0' and inc:
                inc = False
                p = build(lines, me)
                if p:
                    yield p
            continue
        if not (h.startswith(b'20|') or h.startswith(b'21|') or h.startswith(b'22|')):
            continue
        l = raw.decode('utf-8', 'replace').split('|')
        if len(l) < 8 or not (l[2] == me or h != b'20|' and l[2][:1] == '1' and l[6][:1] == '4'):
            continue
        t = ts(l[1])
        if inc:
            lines.append((t, h[:2], l))
        else:
            buf.append((t, h[:2], l))
            while buf and (t - buf[0][0]).total_seconds() > 15:
                buf.popleft()
    if inc:
        p = build(lines, me)
        if p:
            yield p


def build(lines, me):
    T = next((t for t, k, l in lines if k != b'20' and l[2][:1] == '1' and l[6][:1] == '4' and l[8][-2:] in ('03', '05', '06')), None)
    if T is None:
        return None
    cur = {'T': T, 'ev': [], 'rdm': False}
    pend = {}
    for t, k, l in lines:
        if l[2] != me:
            continue
        r = (t - T).total_seconds()
        if k == b'20':
            pend[l[5]] = r
            continue
        if not l[5] or l[5] == 'attack' or l[5].startswith('unknown'):
            continue
        if cur['ev'] and cur['ev'][-1][1] == l[5] and r - cur['ev'][-1][2] < 0.3:
            continue          # one line per target of an AoE
        st = pend.pop(l[5], None)
        if st is None or r - st > 11:
            st = r
        cur['ev'].append((st, l[5], r))
        if l[5] in ('Verthunder III', 'Veraero III', 'Jolt III', 'Enchanted Riposte', 'Fleche', 'Embolden'):
            cur['rdm'] = True
    return cur if cur['rdm'] else None


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser()
    ap.add_argument('log')
    ap.add_argument('--since')
    ap.add_argument('--me', default='10041112')
    ap.add_argument('--to', type=float, default=30)
    ap.add_argument('--quiet', action='store_true')
    a = ap.parse_args()
    ps = list(pulls(a.log, a.since, a.me))
    # Spell speed: the median gap between an instant spell and the next GCD with nothing woven, over all pulls.
    gaps = []
    for p in ps:
        g = [e for e in p['ev'] if e[1] in GCD]
        for x, y in zip(g, g[1:]):
            woven = [e for e in p['ev'] if x[2] < e[2] < y[0] and e[1] not in GCD]
            if not woven and x[1] in ('Verthunder III', 'Veraero III', 'Grand Impact', 'Verflare', 'Verholy') and x[2] - x[0] < 0.3:
                gaps.append(y[0] - x[0])
    rec = statistics.median([v for v in gaps if 2.2 < v < 2.7]) if gaps else 2.5
    print(f"{len(ps)} pulls; spell recast {rec:.2f} s (median of {len(gaps)} clean instant -> GCD gaps)")
    clips = collections.Counter()
    lost = collections.defaultdict(float)
    per_pull = []
    for p in ps:
        ev = [e for e in p['ev'] if e[0] <= a.to]
        g = [e for e in ev if e[1] in GCD]
        total = 0.0
        lines = []
        for k, x in enumerate(g):
            slot = max(FIXED.get(x[1], rec), CAST.get(x[1], 0) if x[2] - x[0] > 0.3 else 0)
            nxt = g[k + 1] if k + 1 < len(g) else None
            woven = [e for e in ev if x[2] < e[2] and (nxt is None or e[2] < nxt[0]) and e[1] not in GCD]
            delay = (nxt[0] - x[0] - slot) if nxt else 0
            mark = ''
            if nxt and woven and delay > 0.08 and x[0] > -1:
                key = ' + '.join(e[1] for e in woven)
                clips[(x[1] + (' (cast)' if x[2] - x[0] > 0.3 else ''), key)] += 1
                lost[(x[1] + (' (cast)' if x[2] - x[0] > 0.3 else ''), key)] += delay
                total += delay
                mark = f'  CLIP +{delay:.2f}'
            lines.append(f"    {x[0]:6.2f} {x[1]:24} {'| ' + ', '.join(f'{e[1]} {e[2]:.2f}' for e in woven) if woven else '':60}{mark}")
        per_pull.append((p['T'], total))
        if not a.quiet:
            print(f"== {p['T']:%Y-%m-%d %H:%M:%S}  clipped {total:.2f} s in the first {a.to:.0f} s")
            print('\n'.join(lines))
    print("\nclips (GCD before | what was woven): count, total delay")
    for k, n in clips.most_common():
        print(f"  {n:3}  {lost[k]:6.2f} s  {k[0]:28} | {k[1]}")
    print(f"pulls: {len(per_pull)}, clipped per pull in the first {a.to:.0f} s: median {statistics.median([t for _, t in per_pull]) if per_pull else 0:.2f} s")


if __name__ == '__main__':
    main()
