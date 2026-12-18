#!/usr/bin/env python3
"""Where an Astrologian's GCD went late, from an ACT log: weaves that pushed the next spell (clipping) (2026-12-18).

  ast_clip_audit.py <ACT log> [...] [--me id] [--min 40] [--slack 0.12] [--from YYYY-MM-DD] [--list] [--zone substr]

User, 2026-12-18: "address the clipping the the AST ruleset". For every GCD spell of yours (a cast's start line, or an
instant's use line) the time to the next one is set against the recast (the commonest interval of the pull). What is
over it by more than --slack is "late"; each late interval is put down to what sat between the two spells:

  - weaves after a hard cast (Fall Malefic leaves about 1 s after its cast: one ability fits, two do not);
  - weaves after an instant spell (two fit, three do not);
  - a single ability pressed late in the window (the time from the ability to the next spell is printed);
  - nothing between them (moving with nothing instant, no target, or the button not pressed).

Intervals over 6 s are downtime and left out. The table by ability says which rules to look at; --list prints every
late interval with its abilities and their offsets from the first spell.
"""
import collections
import datetime as dt
import statistics
import sys

GCD = {'Malefic', 'Malefic II', 'Malefic III', 'Malefic IV', 'Fall Malefic', 'Combust', 'Combust II', 'Combust III',
       'Gravity', 'Gravity II', 'Benefic', 'Benefic II', 'Aspected Benefic', 'Helios', 'Aspected Helios',
       'Helios Conjunction', 'Ascend', 'Macrocosmos', 'Esuna', 'Repose'}
SKIP = {'attack', 'Attack', 'Sprint', 'Shot'}
LIGHTSPEED, SWIFT = '349', 'A7'


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    me = opt('--me', None)
    min_s = float(opt('--min', '40'))
    slack = float(opt('--slack', '0.12'))
    since = opt('--from', None)
    zone_f = opt('--zone', None)
    listing = '--list' in args
    if listing:
        args.remove('--list')
    for path in args:
        audit(path, me, min_s, slack, since, zone_f, listing)


def audit(path, me, min_s, slack, since, zone_f, listing):
    zone = '?'
    ev = []          # (time, kind 'cast'|'use'|'cancel', name, cast seconds, zone)
    pending = None
    for raw in open(path, 'rb'):
        k = raw[:3]
        if k not in (b'01|', b'02|', b'20|', b'21|', b'22|', b'23|'):
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if l[0] == '01':
            zone = l[3]; continue
        if l[0] == '02':
            if me is None:
                me = l[2]
            continue
        if me is None or l[2] != me:
            continue
        if since and l[1][:10] < since:
            continue
        t = ts(l[1])
        if l[0] == '20':
            ev.append((t, 'cast', l[5], float(l[8] or 0), zone))
        elif l[0] == '23':
            ev.append((t, 'cancel', l[5], 0.0, zone))
        elif l[5] not in SKIP and not l[5].startswith('unknown') and not l[5].startswith('item_'):
            if ev and ev[-1][0] == t and ev[-1][1] == 'use' and ev[-1][2] == l[5]:
                continue   # one line per target of an AoE
            ev.append((t, 'use', l[5], 0.0, zone))

    # GCD starts: a cast's start, or the use of a spell with no cast running for it.
    starts = []      # (time, name, cast seconds, zone)
    weaves = []      # (time, name)
    casting = None
    for t, kind, name, cast, z in ev:
        if kind == 'cast':
            if name in GCD:
                starts.append((t, name, cast, z)); casting = (name, t)
        elif kind == 'cancel':
            if casting and casting[0] == name and starts and starts[-1][1] == name and starts[-1][0] == casting[1]:
                starts.pop()   # a cancelled cast started no recast
            casting = None
        elif name in GCD:
            if casting and casting[0] == name and (t - casting[1]).total_seconds() < 8:
                casting = None
            else:
                starts.append((t, name, 0.0, z))
        else:
            weaves.append((t, name))

    # Pulls: runs of GCDs with no gap over 25 s.
    pulls, cur = [], []
    for s in starts:
        if cur and (s[0] - cur[-1][0]).total_seconds() > 25:
            pulls.append(cur); cur = []
        cur.append(s)
    if cur:
        pulls.append(cur)

    total = collections.Counter(); total_n = collections.Counter(); by_action = collections.Counter(); by_action_n = collections.Counter()
    active = 0.0
    rows = []
    for p in pulls:
        dur = (p[-1][0] - p[0][0]).total_seconds()
        if dur < min_s or (zone_f and zone_f.lower() not in p[0][3].lower()):
            continue
        gaps = [(b[0] - a[0]).total_seconds() for a, b in zip(p, p[1:])]
        near = [g for g in gaps if 2.0 <= g <= 2.7]
        if len(near) < 8:
            continue
        recast = statistics.mode(round(g, 2) for g in near)
        late = collections.Counter(); late_n = collections.Counter()
        for a, b in zip(p, p[1:]):
            g = (b[0] - a[0]).total_seconds()
            if g > 6:
                continue
            active += min(g, recast)
            over = g - recast
            if over <= slack:
                continue
            between = [(w[0], w[1]) for w in weaves if a[0] < w[0] < b[0]]
            hard = a[2] > 0
            n = len(between)
            if n == 0:
                cause = 'no ability between (moving / held / not pressed)'
            elif hard:
                cause = f'{min(n, 3)}{"+" if n >= 3 else ""} abilit{"y" if n == 1 else "ies"} after a hard cast'
            else:
                cause = f'{min(n, 3)}{"+" if n >= 3 else ""} abilit{"y" if n == 1 else "ies"} after an instant'
            late[cause] += over; late_n[cause] += 1
            total[cause] += over; total_n[cause] += 1
            for _, name in between:
                by_action[name] += over / n; by_action_n[name] += 1
            if listing:
                offs = ', '.join(f'{name}@+{(t - a[0]).total_seconds():.2f}' for t, name in between)
                rows.append(f'    {a[0].strftime("%m-%d %H:%M:%S")} {a[1]}{" (cast %.1f)" % a[2] if hard else " (instant)"} -> {b[1]} after {g:.2f} s (+{over:.2f})  [{offs}]')
        lost = sum(late.values())
        print(f'{p[0][0].strftime("%m-%d %H:%M:%S")}  {p[0][3][:34]:34s} {dur:5.0f} s  recast {recast:.2f}  GCDs {len(p):3d}  late {lost:5.1f} s ({100 * lost / max(dur, 1):.1f}%)  '
              + '; '.join(f'{c}: {late[c]:.1f} s in {late_n[c]}' for c, _ in late.most_common(3)))
        for r in rows:
            print(r)
        rows.clear()
    if not total:
        print(f'{path}: no Astrologian pulls of {min_s:.0f} s or more'); return
    lost = sum(total.values())
    print(f'\nTOTAL late {lost:.1f} s of {active:.0f} s of GCDs ({100 * lost / max(active, 1):.1f}%)')
    for c, s in total.most_common():
        print(f'  {s:6.1f} s in {total_n[c]:4d} intervals (mean +{s / total_n[c]:.2f})  {c}')
    print('by ability between the two spells (its share of the late time):')
    for name, s in by_action.most_common(16):
        print(f'  {s:6.1f} s in {by_action_n[name]:4d}  {name}')


if __name__ == '__main__':
    main()
