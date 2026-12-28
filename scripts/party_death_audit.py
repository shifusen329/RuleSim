#!/usr/bin/env python3
"""Who died first in each pull, to what, and what the healer --me had done about it (2026-12-28).

  party_death_audit.py <ACT log> [--me id] [--from "YYYY-MM-DD HH:MM"] [--before 12] [--first 3] [--pull HH:MM:SS]

User, 2026-12-28: "audit the WHM pulls and fucking fix the issue with everyone dying". For each pull --me acted in: every
player death in order with the hit that killed them (the last damage on them: action, amount, % of max HP, HP before it,
and the statuses that mattered: Weakness, Brink of Death, vulnerability stacks, Doom ...), then for the first --first
deaths the --before seconds leading up to it in one timeline: every hit on the party (targets hit, the lowest HP it left),
every heal by --me (targets, total healed, total overheal), everything else --me pressed, boss casts, and the victim's
own hits and heals. A death with no hit in the 3 s before it is marked (Doom, a fall, a death wall, an instant kill).
"""
import collections
import datetime as dt
import sys

JOBS = {'13': 'PLD', '15': 'WAR', '20': 'DRK', '25': 'GNB', '18': 'WHM', '1C': 'SCH', '21': 'AST', '28': 'SGE', '14': 'MNK', '16': 'DRG',
        '1E': 'NIN', '22': 'SAM', '27': 'RPR', '29': 'VPR', '17': 'BRD', '1F': 'MCH', '26': 'DNC', '19': 'BLM', '1B': 'SMN', '23': 'RDM', '2A': 'PCT'}
BAD = ('Weakness', 'Brink of Death', 'Vulnerability Up', 'Magic Vulnerability Up', 'Physical Vulnerability Up', 'Damage Down', 'Doom',
       'Accretion', 'Primordial Crust', 'Bleeding', 'Burns', 'Dropsy', 'Sustained Damage', 'Confused', 'Sleep', 'Stun', 'Down for the Count',
       'Fire Resistance Down II', 'Lightning Resistance Down II', 'Ice Resistance Down II', 'Water Resistance Down II', 'Twice-come Ruin')


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def amount(v):
    v = v.zfill(8)
    x = int(v, 16)
    if x & 0x4000:
        a, b, d = int(v[0:2], 16), int(v[2:4], 16), int(v[6:8], 16)
        return (d << 16) + (a << 8) + ((b - d) & 0xFF)
    return x >> 16


def effects(l):
    dmg = heal = 0
    for i in range(8, 24, 2):
        try:
            f = int(l[i], 16) & 0xFF
        except ValueError:
            continue
        if f in (0x03, 0x05, 0x06):
            dmg += amount(l[i + 1])
        elif f == 0x04:
            heal += amount(l[i + 1])
    return dmg, heal


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    me = opt('--me', '10041112').upper()
    since = opt('--from', None)
    before = float(opt('--before', '12'))
    first = int(opt('--first', '3'))
    only = opt('--pull', None)
    path = args[0]
    jobs = {}; names = {}; jobhist = []
    ev = []
    for raw in open(path, 'rb'):
        k = raw[:3]
        if k not in (b'03|', b'20|', b'21|', b'22|', b'24|', b'25|', b'26|', b'30|', b'37|', b'260'):
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if since and l[1][:16].replace('T', ' ') < since:
            if l[0] == '03':
                jobs[l[2]] = l[4]; names[l[2]] = l[3]
            continue
        t = ts(l[1])
        if l[0] == '03':
            jobs[l[2]] = l[4]; names[l[2]] = l[3]; jobhist.append((t, l[2], l[4]))
        elif l[0] == '260':
            ev.append((t, 'combat', l[2] == '1' or l[3] == '1'))
        elif l[0] == '25':
            ev.append((t, 'death', l[2], l[3], l[5] if len(l) > 5 else ''))
        elif l[0] in ('26', '30'):
            if l[7][:2] == '10':
                ev.append((t, 'st+' if l[0] == '26' else 'st-', l[7], l[3], l[4], l[6], l[9] if len(l) > 9 else ''))
        elif l[0] == '20':
            if l[2][:1] == '4':
                ev.append((t, 'cast', l[5], l[8], l[7], l[3]))
        elif l[0] == '37':
            if l[2][:2] == '10' and l[5] and l[6]:
                try:
                    ev.append((t, 'hp', l[2], int(l[5]), int(l[6])))
                except ValueError:
                    pass
        elif l[0] == '24':
            if l[2][:2] == '10' and l[4] in ('HoT', 'DoT') and l[6]:
                ev.append((t, 'tick', l[2], l[4], int(l[6], 16), int(l[7] or 0), int(l[8] or 0)))
        else:
            d, h = effects(l)
            try:
                hp, mx = int(l[24]), int(l[25])
            except (ValueError, IndexError):
                hp = mx = 0
            ev.append((t, 'act', l[2], l[3], l[5], l[6], l[7], d, h, hp, mx, l[44] if len(l) > 44 else ''))
    pulls = []; start = None
    for e in ev:
        if e[1] == 'combat':
            if e[2] and start is None:
                start = e[0]
            elif not e[2] and start is not None:
                pulls.append((start, e[0])); start = None
    if start is not None:
        pulls.append((start, ev[-1][0]))
    for p0, p1 in pulls:
        if only and p0.strftime('%H:%M:%S')[:len(only)] != only:
            continue
        pe = [e for e in ev if p0 - dt.timedelta(seconds=20) <= e[0] <= p1 + dt.timedelta(seconds=2)]
        if not any(e[1] == 'act' and e[2] == me for e in pe) or (p1 - p0).total_seconds() < 20:
            continue
        party = sorted({e[2] for e in pe if e[1] == 'act' and e[2][:2] == '10'}, key=lambda i: names.get(i, ''))
        pj = dict(jobs)      # the job each player had when this pull started (03 lines repeat on every job change)
        seen = set()
        for t, i, j in jobhist:
            if t <= p0 + dt.timedelta(seconds=5) or i not in seen:
                pj[i] = j
            seen.add(i)
        rel = lambda t: (t - p0).total_seconds()
        F = lambda t: '%d:%04.1f' % (rel(t) // 60, rel(t) % 60)
        N = lambda i: f"{names.get(i, i).split()[0]} {JOBS.get(pj.get(i, ''), '?')}"
        deaths = [e for e in pe if e[1] == 'death' and e[2][:2] == '10']
        print(f"\n===== pull {p0.strftime('%m-%d %H:%M:%S')}  {(p1 - p0).total_seconds():.0f} s  me {N(me)}  party: {', '.join(N(i) for i in party)}")
        # running state: HP and statuses per player, as of each event
        hp = {}; st = collections.defaultdict(dict)
        state_at = []    # per death: statuses snapshot
        last_hit = {}
        acts_by_seq = collections.defaultdict(list)
        for e in pe:
            if e[1] == 'act':
                _, _, src, sname, act, tgt, tname, dmg, heal, h, mx, *_ = e
                if tgt[:2] == '10' and mx:
                    hp[tgt] = (h, mx)
                    if dmg and src[:1] == '4':
                        last_hit[tgt] = (e[0], act, dmg, h, mx, sname, [f"{n}{' x' + s if s not in ('', '00', '0') else ''}" for n, s in st[tgt].items() if n in BAD])
            elif e[1] == 'hp':
                hp[e[2]] = (e[3], e[4])
            elif e[1] == 'st+':
                st[e[2]][e[3]] = e[6].lstrip('0')
            elif e[1] == 'st-':
                st[e[2]].pop(e[3], None)
            elif e[1] == 'death':
                state_at.append((e, last_hit.get(e[2]), [n for n in st[e[2]] if n in BAD]))
        print('   deaths in order:')
        for d, lh, bad in state_at:
            if lh and (d[0] - lh[0]).total_seconds() <= 4:
                why = f"{lh[1]} from {lh[5]} for {lh[2]} = {100 * lh[2] / max(lh[4], 1):.0f}% of max, HP before {100 * lh[3] / max(lh[4], 1):.0f}% ({(d[0] - lh[0]).total_seconds():.1f} s before the death line)" + (f"  [{', '.join(lh[6])}]" if lh[6] else '')
            else:
                why = f"NO HIT in the 4 s before (line says: {d[4] or '-'})" + (f"  [{', '.join(bad)}]" if bad else '')
            print(f"      {F(d[0])}  {N(d[2]):16s} {why}")
        # the first deaths in detail
        for d, lh, bad in state_at[:first]:
            vid = d[2]
            t0 = d[0] - dt.timedelta(seconds=before)
            print(f"   --- {F(d[0])} {N(vid)} died; the {before:.0f} s before:")
            cur = {}
            groups = []   # merge multi-target lines of one action into one row
            for e in pe:
                if e[1] == 'act' and e[5][:2] == '10' and e[10]:
                    cur[e[5]] = (e[9], e[10])
                elif e[1] == 'hp':
                    cur[e[2]] = (e[3], e[4])
                if not (t0 <= e[0] <= d[0] + dt.timedelta(seconds=0.3)):
                    continue
                if e[1] == 'act':
                    _, _, src, sname, act, tgt, tname, dmg, heal, h, mx, *_ = e
                    key = (round(rel(e[0]), 1), src, act)
                    if groups and groups[-1][0] == key:
                        groups[-1][1].append(e)
                    else:
                        groups.append((key, [e]))
                elif e[1] == 'cast':
                    groups.append(((round(rel(e[0]), 1), 'cast', e[2]), [e]))
                elif e[1] in ('st+', 'st-') and e[2] == vid and e[3] in BAD:
                    groups.append(((round(rel(e[0]), 1), 'st', e[3]), [e]))
            for key, es in groups:
                e = es[0]
                if key[1] == 'cast':
                    print(f"      {F(e[0])}  boss cast   {e[2]} ({e[3]} s) by {e[5]}")
                elif key[1] == 'st':
                    print(f"      {F(e[0])}  victim {'+' if e[1] == 'st+' else '-'} {e[3]}{' (%s s)' % e[4] if e[1] == 'st+' else ''}")
                else:
                    src, sname, act = e[2], e[3], e[4]
                    pl = [x for x in es if x[5][:2] == '10']
                    dmg = sum(x[7] for x in pl); heal = sum(x[8] for x in pl)
                    if src[:1] == '4' and dmg and pl:
                        worst = min(pl, key=lambda x: (x[9] - x[7]) / max(x[10], 1))
                        on_v = [x for x in pl if x[5] == vid]
                        print(f"      {F(e[0])}  HIT   {act:24s} on {len(pl)}: {', '.join('%s %d%%' % (N(x[5]).split()[0], 100 * x[7] / max(x[10], 1)) for x in pl[:8])}"
                              f"   lowest after: {N(worst[5]).split()[0]} {100 * max(0, worst[9] - worst[7]) / max(worst[10], 1):.0f}%"
                              + (f"   VICTIM {100 * on_v[0][9] / max(on_v[0][10], 1):.0f}% -> {100 * max(0, on_v[0][9] - on_v[0][7]) / max(on_v[0][10], 1):.0f}%" if on_v else ''))
                    elif src == me and act != 'attack':
                        if heal:
                            over = sum(max(0, x[8] - (x[10] - x[9])) for x in pl)
                            on_v = [x for x in pl if x[5] == vid]
                            print(f"      {F(e[0])}  YOU   {act:24s} healed {len(pl)}: {heal} ({100 * over / max(heal, 1):.0f}% overheal)" + (f"   victim +{on_v[0][8]} at {100 * on_v[0][9] / max(on_v[0][10], 1):.0f}%" if on_v else '   (not the victim)'))
                        else:
                            print(f"      {F(e[0])}  YOU   {act:24s} -> {e[6] or '-'}")
                    elif heal and any(x[5] == vid for x in pl) and src[:2] == '10':
                        x = [x for x in pl if x[5] == vid][0]
                        print(f"      {F(e[0])}  heal  {act:24s} by {N(src)}: victim +{x[8]} at {100 * x[9] / max(x[10], 1):.0f}%")
            print(f"      {F(d[0])}  DEAD")


if __name__ == '__main__':
    main()
