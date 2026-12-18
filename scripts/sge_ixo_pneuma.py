#!/usr/bin/env python3
"""Sage: how much of Ixochole's and Pneuma's healing is overheal when one follows the other (2026-12-18).

  sge_ixo_pneuma.py <ACT log> [...] [--me id[,id]] [--gap 5] [--zone substr] [--from YYYY-MM-DD] [--list]

User, 2026-12-18: "How much overhealing is lost due to Ixochole and Pneuma firing one after the other?"

Every Ixochole and every Pneuma heal of yours is one event: the heal on each party member (the action line's heal
effect) set against the HP that member was missing on that line (max - current). What is over is overheal. A member's
HP on the line is from just before the effect lands, so when the other heal landed under 1.2 s earlier its effective
part is added first (its result may not have reached the client yet).

A pair is an Ixochole and a Pneuma (either order) within --gap seconds. For each pair: both heals, both overheals, and
what the second one would have overhealed had the first not gone out (the HP the first restored is taken back out), so
"lost to the pairing" = the second's overheal as it happened minus that. Events outside any pair give the base rate.
"""
import collections
import datetime as dt
import sys

IXO, PNEUMA = 'Ixochole', 'Pneuma'


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def amount(v):
    """A heal or damage value field: the high 16 bits, or the 24-bit form when the 0x4000 bit is set."""
    v = v.zfill(8)
    x = int(v, 16)
    if x & 0x4000:
        a, b, d = int(v[0:2], 16), int(v[2:4], 16), int(v[6:8], 16)
        return (d << 16) + (a << 8) + ((b - d) & 0xFF)
    return x >> 16


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    mes = set(opt('--me', '1001A4A8,10041112').upper().split(','))
    gap = float(opt('--gap', '5'))
    zone_f = opt('--zone', None)
    since = opt('--from', None)
    listing = '--list' in args
    if listing:
        args.remove('--list')
    events = []
    for path in args:
        events += read(path, mes, zone_f, since)
    report(events, gap, listing)


def read(path, mes, zone_f, since):
    zone = '?'
    cur = {}       # (time, action) -> event
    out = []
    for raw in open(path, 'rb'):
        k = raw[:3]
        if k == b'01|':
            zone = raw.decode('utf-8', 'replace').split('|')[3]; continue
        if k not in (b'21|', b'22|'):
            continue
        if b'|Ixochole|' not in raw and b'|Pneuma|' not in raw:
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if l[2].upper() not in mes or l[5] not in (IXO, PNEUMA) or not l[6].startswith('10'):
            continue
        if since and l[1][:10] < since:
            continue
        if zone_f and zone_f.lower() not in zone.lower():
            continue
        heal = 0
        for i in range(8, 24, 2):
            try:
                if int(l[i], 16) & 0xFF == 0x04:
                    heal += amount(l[i + 1])
            except ValueError:
                pass
        if heal <= 0:
            continue
        try:
            hp, mx = int(l[24]), int(l[25])
        except ValueError:
            continue
        key = (l[1][:21], l[5])
        e = cur.get(key)
        if e is None:
            e = cur[key] = {'t': ts(l[1]), 'a': l[5], 'zone': zone, 'tg': {}}
            out.append(e)
        e['tg'][l[6]] = (heal, hp, mx)
    return out


def report(events, gap, listing):
    events.sort(key=lambda e: e['t'])
    paired = set()
    pairs = []
    for i, e in enumerate(events):
        if i in paired:
            continue
        for j in range(i + 1, min(i + 4, len(events))):
            f = events[j]
            if (f['t'] - e['t']).total_seconds() > gap:
                break
            if f['a'] != e['a'] and j not in paired:
                pairs.append((e, f)); paired.add(i); paired.add(j); break

    def over(e, restored=None, undo=None):
        """(heal, overheal) of an event; restored: HP per target already put back by a heal whose result may not show yet;
        undo: HP per target to take back out (the counterfactual without the first heal)."""
        h = o = 0
        for tid, (heal, hp, mx) in e['tg'].items():
            if restored:
                hp = min(mx, hp + restored.get(tid, 0))
            if undo:
                hp = max(1, hp - undo.get(tid, 0))
            h += heal; o += max(0, heal - (mx - hp))
        return h, o

    def effective(e):
        return {tid: min(heal, mx - hp) for tid, (heal, hp, mx) in e['tg'].items()}

    solo = collections.defaultdict(lambda: [0, 0, 0])
    for i, e in enumerate(events):
        if i in paired:
            continue
        h, o = over(e)
        s = solo[e['a']]; s[0] += 1; s[1] += h; s[2] += o

    tot = collections.Counter(); by_order = collections.defaultdict(lambda: collections.Counter())
    rows = []
    for e, f in pairs:
        dtg = (f['t'] - e['t']).total_seconds()
        h1, o1 = over(e)
        eff1 = effective(e)
        fresh = eff1 if dtg < 1.2 else None            # the first's result not on the client yet
        h2, o2 = over(f, restored=fresh)
        # without the first heal: the HP it restored is missing again when the second lands
        h2b, o2b = over(f, restored=None if fresh else None, undo=None if fresh else eff1)
        if fresh:
            h2b, o2b = over(f)
        lost = o2 - o2b
        order = f"{e['a']} then {f['a']}"
        c = by_order[order]
        c['n'] += 1; c['h1'] += h1; c['o1'] += o1; c['h2'] += h2; c['o2'] += o2; c['lost'] += lost; c['gap'] += dtg
        tot['n'] += 1; tot['h'] += h1 + h2; tot['o'] += o1 + o2; tot['lost'] += lost
        rows.append((e['t'], e['zone'], order, dtg, h1, o1, h2, o2, lost))

    print(f'{len(events)} Ixochole / Pneuma heals; {len(pairs)} pairs within {gap:g} s')
    for a in (IXO, PNEUMA):
        n, h, o = solo[a]
        if n:
            print(f'  alone: {a:9s} {n:4d} uses  heal {h / n / 1000:6.0f}k each  overheal {100 * o / max(h, 1):5.1f}%')
    for order, c in sorted(by_order.items(), key=lambda kv: -kv[1]['n']):
        n = c['n']
        print(f'  pair:  {order:24s} {n:4d}  mean gap {c["gap"] / n:.1f} s'
              f'  first heal {c["h1"] / n / 1000:5.0f}k overheal {100 * c["o1"] / max(c["h1"], 1):5.1f}%'
              f'  second heal {c["h2"] / n / 1000:5.0f}k overheal {100 * c["o2"] / max(c["h2"], 1):5.1f}%'
              f'  lost to the pairing {c["lost"] / n / 1000:5.0f}k a pair ({100 * c["lost"] / max(c["h2"], 1):.0f}% of the second)')
    if tot['n']:
        print(f'  all pairs: heal {tot["h"] / 1e6:.2f}M, overheal {tot["o"] / 1e6:.2f}M ({100 * tot["o"] / tot["h"]:.0f}%),'
              f' of which {tot["lost"] / 1e6:.2f}M is the second heal landing on HP the first had just restored')
    if listing:
        for t, zone, order, dtg, h1, o1, h2, o2, lost in rows:
            print(f'    {t.strftime("%m-%d %H:%M:%S")} {zone[:22]:22s} {order:22s} +{dtg:.1f}s  first {h1 / 1000:4.0f}k (over {o1 / 1000:4.0f}k)  second {h2 / 1000:4.0f}k (over {o2 / 1000:4.0f}k)  lost {lost / 1000:4.0f}k')


if __name__ == '__main__':
    main()
