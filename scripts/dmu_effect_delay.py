#!/usr/bin/env python3
"""When does an enemy ability reach HP? (2026-12-30)

  dmu_effect_delay.py <ACT log> [...] [--min 5] [--over 1.0]

An ACT 21/22 line is the action; the damage (or whatever it does) reaches the target's HP when the matching line 37
(same sequence id, same target) arrives. For most hits that is 0.5-1.2 s later; for some it is much longer (Dancing Mad's
Earthquake: the action at cast +4.96 s, everyone's HP on 1 at +7.05). Rules and models that say "the hit lands at ..." must
use the second time when they heal, and may use the first only for mitigation (which is read when the action resolves).

Per enemy ability (name and id, at least --min uses): the delay from the action line to the HP line (p10 / median / p90),
the delay from the cast's start to the action line when it had a cast bar, and so the cast-to-HP time. --over lists only
abilities whose median delay is over that many seconds. Player-sourced lines are ignored.
"""
import collections
import datetime as dt
import statistics
import sys


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    def opt(name, default):
        return float(sys.argv[sys.argv.index(name) + 1]) if name in sys.argv else default
    minimum, over = int(opt('--min', 5)), opt('--over', 0.0)
    logs = [a for i, a in enumerate(sys.argv[1:], 1) if not a.startswith('--') and not sys.argv[i - 1] in ('--min', '--over')]
    delay = collections.defaultdict(list)      # (id, name) -> [action -> HP seconds]
    bar = collections.defaultdict(list)        # (id, name) -> [cast start -> action seconds]
    for path in logs:
        pending = {}                           # (sequence, target id) -> (time, key)
        casts = {}                             # (source id, ability id) -> time
        seen_cast = set()
        with open(path, 'rb') as f:
            for raw in f:
                head = raw[:3]
                if head not in (b'20|', b'21|', b'22|', b'37|'):
                    continue
                r = raw.decode('utf-8', 'replace').rstrip('\n').split('|')
                try:
                    if head == b'20|':
                        if r[2].startswith('4'):
                            casts[(r[2], r[4])] = ts(r[1])
                    elif head == b'37|':
                        hit = pending.pop((r[4], r[2]), None)
                        if hit:
                            delay[hit[1]].append((ts(r[1]) - hit[0]).total_seconds())
                    elif r[2].startswith('4') and r[6].startswith('10') and len(r) > 44:
                        t = ts(r[1])
                        key = (r[4], r[5])
                        pending[(r[44], r[6])] = (t, key)
                        start = casts.get((r[2], r[4]))
                        if start is not None and (r[2], r[4], start) not in seen_cast and (t - start).total_seconds() < 30:
                            seen_cast.add((r[2], r[4], start))
                            bar[key].append((t - start).total_seconds())
                        if len(pending) > 4000:
                            for k in [k for k, v in pending.items() if (t - v[0]).total_seconds() > 30]:
                                del pending[k]
                except (IndexError, ValueError):
                    continue
    rows = []
    for key, d in delay.items():
        if len(d) < minimum:
            continue
        d.sort()
        med = statistics.median(d)
        if med < over:
            continue
        b = statistics.median(bar[key]) if bar.get(key) else None
        rows.append((med, key, len(d), d[len(d) // 10], d[(len(d) * 9) // 10], b))
    print(f"{'ability':34} {'id':>6} {'n':>6}  action->HP p10 / med / p90   cast->action   cast->HP")
    for med, (aid, name), n, p10, p90, b in sorted(rows, reverse=True):
        print(f"{name[:34]:34} {aid:>6} {n:>6}        {p10:5.2f} / {med:5.2f} / {p90:5.2f}   {('%6.2f' % b) if b is not None else '     -':>12}   {('%6.2f' % (b + med)) if b is not None else '     -':>8}")


if __name__ == '__main__':
    main()
