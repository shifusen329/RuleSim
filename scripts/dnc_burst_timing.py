#!/usr/bin/env python3
"""A Dancer's 2:00 and 6:00 Technical Steps in Dancing Mad against the party's raid window and Phase 2's end (2026-12-29).

  dnc_burst_timing.py <ACT log> [--me id]

For every pull of 150 s or more that --me played as Dancer: when the second and fourth Technical Step and their finishes
went out, when the first of the other players' 2-minute raid buffs landed on --me (the party's window), when Phase 2's
Kefka leaves (44.8 s after the third Light of Judgment starts), --me's last hit before that and the GCDs between the
fourth Technical Finish and it, tinctures and deaths. Then the medians: Technical Finish minus the window's opening, the
time left in Phase 2 after the finish, and the drift between the two Technical Steps (240 s is none).
"""
import datetime as dt, statistics as S, sys

RB = {'Arcane Circle', 'Searing Light', 'Battle Litany', 'Divination', 'Chain Stratagem', 'Embolden', 'Brotherhood', 'Starry Muse', 'Battle Voice',
      'Radiant Finale', 'Dokumori', "Kunai's Bane"}
GCDS = ('Saber Dance', 'Dance of the Dawn', 'Starfall Dance', 'Tillana', 'Finishing Move', 'Last Dance', 'Fountainfall', 'Reverse Cascade', 'Cascade', 'Fountain')


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def main():
    args = sys.argv[1:]
    me = '10041112'
    if '--me' in args:
        i = args.index('--me'); me = args[i + 1].upper(); del args[i:i + 2]
    pulls = []; cur = None; job = None
    for raw in open(args[0], 'rb'):
        k = raw[:3]
        if k == b'03|':
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me: job = l[4]
            continue
        if k == b'260':
            l = raw.decode('utf-8', 'replace').split('|'); on = l[2] == '1' or l[3] == '1'; t = ts(l[1])
            if on and cur is None: cur = dict(t0=t, job=job, ts=[], tf=[], loj=[], rb=[], gcd=[], pot=[], dead=[])
            elif not on and cur is not None: cur['t1'] = t; pulls.append(cur); cur = None
            continue
        if cur is None or k not in (b'20|', b'21|', b'22|', b'26|', b'25|'): continue
        l = raw.decode('utf-8', 'replace').split('|'); r = (ts(l[1]) - cur['t0']).total_seconds()
        if k == b'20|':
            if l[5] == 'Light of Judgment' and (not cur['loj'] or r - cur['loj'][-1] > 5): cur['loj'].append(r)
        elif k == b'25|':
            if l[2] == me: cur['dead'].append(r)
        elif k == b'26|':
            if l[7] == me and l[5] != me and l[3] in RB: cur['rb'].append(r)
        elif l[2] == me:
            if l[5] == 'Technical Step': cur['ts'].append(r)
            elif 'Technical Finish' in l[5] and (not cur['tf'] or r - cur['tf'][-1] > 5): cur['tf'].append(r)
            elif 'Gemdraught' in l[5] or 'Tincture' in l[5]: cur['pot'].append(r)
            if l[6][:1] == '4' and l[5] != 'attack': cur['gcd'].append((r, l[5]))
    rows = []
    print('pull       TS#2   TF#2 window | TS#4   TF#4 window  leaves  last hit  GCDs after TF#4  tincture  deaths')
    for p in pulls:
        if p['job'] != '26' or (p['t1'] - p['t0']).total_seconds() < 150: continue
        def near(xs, a, b):
            v = [x for x in xs if a <= x <= b]; return v[0] if v else None
        ts2, tf2, w2 = near(p['ts'], 100, 135), near(p['tf'], 105, 140), near(sorted(p['rb']), 112, 135)
        ts4, tf4, w6 = near(p['ts'], 340, 385), near(p['tf'], 345, 390), near(sorted(p['rb']), 350, 380)
        leave = p['loj'][2] + 44.8 if len(p['loj']) >= 3 else None
        last = max([g[0] for g in p['gcd'] if g[0] <= leave + 3 and g[0] > 340], default=None) if leave else None
        n = len([g for g in p['gcd'] if tf4 < g[0] <= last and g[1] in GCDS]) if tf4 and last else None
        f = lambda x: '   - ' if x is None else '%5.1f' % x
        print(p['t0'].strftime('%d %H:%M'), f(ts2), f(tf2), f(w2), ' |', f(ts4), f(tf4), f(w6), ' ', f(leave), '  ', f(last), '        ', n if n is not None else '-',
              '         ', ','.join('%.0f' % x for x in p['pot']) or '-', '   ', ','.join('%.0f' % x for x in p['dead']) or '-')
        rows.append((ts2, tf2, w2, ts4, tf4, w6, leave, last))
    def med(i, j, label):
        v = [r[i] - r[j] for r in rows if r[i] is not None and r[j] is not None]
        if v: print('%s: median %.1f (%.1f..%.1f) n=%d' % (label, S.median(v), min(v), max(v), len(v)))
    med(1, 2, 'Technical Finish #2 minus the window opening'); med(4, 5, 'Technical Finish #4 minus the window opening')
    med(6, 4, "Phase 2 left after Technical Finish #4"); med(3, 0, 'Technical Step #4 minus #2 (240 = no drift)')


if __name__ == '__main__':
    main()
