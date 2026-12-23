#!/usr/bin/env python3
"""Every tank death in a healer's pulls, with what led to it (2026-12-23).

  tank_death_audit.py <ACT log> [--me id] [--from "YYYY-MM-DD HH:MM"] [--zone substr] [--before 14] [--all]

User, 2026-12-23: "audit the AST pulls and identify why the fuck the tank was dying". For each pull the --me player is
in (from the first action to the wipe or the end of combat), every death of a tank that is not part of the wipe itself
(three or more players dead within 4 s; --all includes those): the killing blow, and the --before seconds leading up to
it in one timeline: hits on the tank (% of max HP, HP left), heals on it (who, how much, how much was overheal), the
tank's defensive statuses going on and off (invulnerabilities marked), and everything --me pressed, with its target.
"""
import collections
import datetime as dt
import sys

TANK = {'13': 'PLD', '15': 'WAR', '20': 'DRK', '25': 'GNB'}
HEALER = {'18': 'WHM', '1C': 'SCH', '21': 'AST', '28': 'SGE'}
INVULN = {'Hallowed Ground', 'Holmgang', 'Living Dead', 'Walking Dead', 'Undead Rebirth', 'Superbolide'}
DEF = INVULN | {'Rampart', 'Dark Mind', 'Shadow Wall', 'Shadowed Vigil', 'The Blackest Night', 'Oblation', 'Dark Missionary',
                'Sentinel', 'Guardian', 'Holy Sheltron', 'Intervention', 'Knight\'s Resolve', 'Knight\'s Benediction', 'Bulwark',
                'Divine Veil', 'Reprisal', 'Exaltation', 'the Bole', 'Intersection', 'Collective Unconscious', 'Neutral Sect',
                'Sun Sign', 'Kerachole', 'Taurochole', 'Haima', 'Panhaima', 'Holos', 'Eukrasian Diagnosis', 'Eukrasian Prognosis',
                'Eukrasian Prognosis II', 'Krasis', 'Aspected Benefic', 'the Spire', 'the Arrow', 'the Ewer', 'Macrocosmos',
                'Addle', 'Feint', 'Troubadour', 'Shield Samba', 'Tactician', 'Magick Barrier', 'Damage Down', 'Weakness',
                'Brink of Death', 'Vulnerability Up', 'Magic Vulnerability Up', 'Physical Vulnerability Up'}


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
    zone_f = opt('--zone', None)
    before = float(opt('--before', '14'))
    everything = '--all' in args
    if everything:
        args.remove('--all')
    path = args[0]
    jobs = {}; names = {}
    zone = '?'
    ev = []      # (t, kind, fields...)
    for raw in open(path, 'rb'):
        k = raw[:3]
        if k not in (b'01|', b'03|', b'20|', b'21|', b'22|', b'24|', b'25|', b'26|', b'30|', b'260'):
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if since and l[1][:16].replace('T', ' ') < since:
            if l[0] == '03':
                jobs[l[2]] = l[4]; names[l[2]] = l[3]
            if l[0] == '01':
                zone = l[3]
            continue
        t = ts(l[1])
        if l[0] == '01':
            zone = l[3]; ev.append((t, 'zone', zone))
        elif l[0] == '03':
            jobs[l[2]] = l[4]; names[l[2]] = l[3]
        elif l[0] == '260':
            ev.append((t, 'combat', l[2] == '1' or l[3] == '1'))
        elif l[0] == '25':
            ev.append((t, 'death', l[2], l[3], l[5] if len(l) > 5 else ''))
        elif l[0] in ('26', '30'):
            if l[7][:2] == '10':
                ev.append((t, 'st+' if l[0] == '26' else 'st-', l[7], l[3], l[4], l[6]))
        elif l[0] == '20':
            if l[2][:1] == '4':
                ev.append((t, 'cast', l[5], l[8], l[7]))
        elif l[0] in ('21', '22', '24'):
            if l[0] == '24':
                if l[2][:2] == '10' and l[4] == 'HoT':
                    ev.append((t, 'tick', l[2], int(l[6], 16) if l[6] else 0))
                continue
            d, h = effects(l)
            try:
                hp, mx = int(l[24]), int(l[25])
            except (ValueError, IndexError):
                hp = mx = 0
            ev.append((t, 'act', l[2], l[3], l[5], l[6], l[7], d, h, hp, mx))
    # pulls: combat on .. combat off
    pulls = []; start = None; cur_zone = '?'
    for e in ev:
        if e[1] == 'zone':
            cur_zone = e[2]
        elif e[1] == 'combat':
            if e[2] and start is None:
                start = (e[0], cur_zone)
            elif not e[2] and start is not None:
                pulls.append((start[0], e[0], start[1])); start = None
    if start is not None:
        pulls.append((start[0], ev[-1][0], start[1]))
    tanks = {i for i, j in jobs.items() if j in TANK}
    n = 0
    summary = collections.Counter()
    for p0, p1, z in pulls:
        if zone_f and zone_f.lower() not in z.lower():
            continue
        pe = [e for e in ev if p0 - dt.timedelta(seconds=20) <= e[0] <= p1 + dt.timedelta(seconds=2)]
        if not any(e[1] == 'act' and e[2] == me for e in pe) or (p1 - p0).total_seconds() < 20:
            continue
        deaths = [e for e in pe if e[1] == 'death' and e[2][:2] == '10']
        rel = lambda t: (t - p0).total_seconds()
        F = lambda t: '%d:%04.1f' % (rel(t) // 60, rel(t) % 60)
        print(f"\n===== pull {p0.strftime('%m-%d %H:%M:%S')}  {z}  {(p1 - p0).total_seconds():.0f} s  me {jobs.get(me, '?')}: {HEALER.get(jobs.get(me, ''), TANK.get(jobs.get(me, ''), 'dps'))}"
              f"  tanks {', '.join(names[i] + ' ' + TANK[jobs[i]] for i in tanks if any(e[1] == 'act' and e[2] == i for e in pe))}")
        print('   deaths: ' + ', '.join(f"{F(d[0])} {d[3]}{' (TANK)' if d[2] in tanks else ''}" for d in deaths))
        for d in deaths:
            if d[2] not in tanks:
                continue
            near = [x for x in deaths if abs((x[0] - d[0]).total_seconds()) <= 4]
            wipe = len(near) >= 3
            if wipe and not everything:
                summary['in a wipe'] += 1
                continue
            n += 1
            tid = d[2]
            print(f"   --- TANK DEATH {names[tid]} ({TANK[jobs[tid]]}) at {F(d[0])}{' [part of a wipe]' if wipe else ''}; first player down: "
                  + (F(min(x[0] for x in deaths)) if deaths else '-'))
            t0 = d[0] - dt.timedelta(seconds=before)
            for e in pe:
                if not (t0 <= e[0] <= d[0] + dt.timedelta(seconds=0.5)):
                    continue
                if e[1] == 'act':
                    _, _, src, sname, act, tgt, tname, dmg, heal, hp, mx = e
                    if tgt == tid and dmg and src[:1] == '4':
                        print(f"      {F(e[0])}  HIT   {act:26s} {dmg:7d} = {100 * dmg / max(mx, 1):3.0f}% of max   (HP before {100 * hp / max(mx, 1):3.0f}%)  from {sname}")
                    elif tgt == tid and heal:
                        over = max(0, heal - (mx - hp))
                        print(f"      {F(e[0])}  heal  {act:26s} {heal:7d} = {100 * heal / max(mx, 1):3.0f}% of max   (HP before {100 * hp / max(mx, 1):3.0f}%{', overheal %d' % over if over else ''})  by {sname}{' <- YOU' if src == me else ''}")
                    elif src == me and act not in ('attack',):
                        print(f"      {F(e[0])}  YOU   {act:26s} -> {tname or '-'}")
                elif e[1] == 'tick' and e[2] == tid and e[3] > 0:
                    print(f"      {F(e[0])}  heal  {'(heal over time tick)':26s} {e[3]:7d}")
                elif e[1] in ('st+', 'st-') and e[2] == tid and e[3] in DEF:
                    print(f"      {F(e[0])}  {'+' if e[1] == 'st+' else '-'}{'!!' if e[3] in INVULN else '  '} {e[3]}{' (%s s)' % e[4] if e[1] == 'st+' else ''}{'  from ' + e[5] if e[1] == 'st+' and e[5] else ''}")
                elif e[1] == 'cast':
                    print(f"      {F(e[0])}  boss casts {e[2]} ({e[3]} s){' on ' + e[4] if e[4] else ''}")
            print(f"      {F(d[0])}  DEAD  (killed by: {d[4] or 'unknown'})")
    print(f"\ntank deaths listed: {n}; left out as part of a wipe: {summary['in a wipe']}")


if __name__ == '__main__':
    main()
