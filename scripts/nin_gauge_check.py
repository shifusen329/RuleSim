#!/usr/bin/env python3
"""Checks RuleSim's Ninja model against the game's own gauge in a real ACT log (2026-12-13).

  nin_gauge_check.py <ACT log> <player id> <gauge dump> [...] [--show 20]

The dumps come from `RuleSim.dll timeline <log> <pull> nin --me=<id> --gauge-dump=FILE`: the logged player's actions run
through NinSim (ReplayLogged) with the Ninki and Kazematoi the model holds after each. The log's type-31 lines hold the real
gauge (Ninja: Ninki = bits 16-23 of the first field, Kazematoi = the low byte of the second). For every action the change
the model makes is set against the change in the game's gauge (the last gauge line before the player's next action), so a
gauge carried into a pull drops out; changes at the 0/100 clamps are left out. Prints the share that match and each
mismatch with the action. FFLogs rebuilds have no gauge lines,
so this needs a real log: any content on Ninja at level 100.
"""
import bisect
import datetime as dt
import sys


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    show = 20
    if '--show' in sys.argv:
        show = int(sys.argv[sys.argv.index('--show') + 1])
        args.remove(str(show))
    log, me, dumps = args[0], args[1].upper(), args[2:]
    gauge = []
    for raw in open(log, 'rb'):
        if raw.startswith(b'31|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].upper() == me:
                d0, d1 = int(l[3], 16), int(l[4], 16)
                if d0 & 0xFF == 0x1E:
                    gauge.append((ts(l[1]), (d0 >> 16) & 0xFF, d1 & 0xFF))
    times = [g[0] for g in gauge]
    print(f'{len(gauge)} Ninja gauge lines for {me}')

    def settled(t, nxt):
        """The last gauge line from this action's own (it carries the action line's timestamp) to just before the next action's."""
        lo = bisect.bisect_left(times, t - dt.timedelta(seconds=0.02))
        hi = bisect.bisect_left(times, min(nxt, t + dt.timedelta(seconds=3)) - dt.timedelta(seconds=0.02))
        return gauge[hi - 1] if hi > lo else None

    total = ok = ok_n = ok_k = 0
    bad = []
    for path in dumps:
        rows = [r.rstrip('\n').split('\t') for r in open(path, encoding='utf-8')]
        rows = [(ts(r[0]), int(r[1]), r[2], int(r[3]), int(r[4])) for r in rows if len(r) >= 5]
        if not rows:
            continue
        # The dump's clock is the replay's (UTC); the log's is local: shift by the whole hours that put the gauge lines after the actions.
        best = max(range(-14, 15), key=lambda h: sum(1 for t, *_ in rows[:40] if settled(t + dt.timedelta(hours=h), t + dt.timedelta(hours=h, seconds=2.5))))
        rows = [(t + dt.timedelta(hours=best), ms, name, n, k) for t, ms, name, n, k in rows]
        prev = None   # (model Ninki, model Kazematoi, game Ninki, game Kazematoi) after the action before
        for i, (t, ms, name, ninki, kaze) in enumerate(rows):
            nxt = rows[i + 1][0] if i + 1 < len(rows) else t + dt.timedelta(seconds=3)
            g = settled(t, nxt)
            if g is None:
                prev = None
                continue
            _, rn, rk = g
            if prev is not None:
                # The change each action makes, model against game: a pull's starting gauge (carried over in a dungeon) drops out.
                dn, dk, gn, gk = ninki - prev[0], kaze - prev[1], rn - prev[2], rk - prev[3]
                capped = rn in (0, 100) or ninki in (0, 100) or rk in (0, 5) and dk != gk and kaze in (0, 5)
                if not (capped and dn != gn):
                    total += 1
                    ok_n += dn == gn
                    ok_k += dk == gk
                    if dn == gn and dk == gk:
                        ok += 1
                    else:
                        bad.append((path, ms / 1000, name, dn, gn, dk, gk, ninki, rn))
            prev = (ninki, kaze, rn, rk)
    if not total:
        print('no action had a gauge line after it')
        return
    print(f'{total} actions checked (the change each makes; changes at the 0/100 clamps left out): both right {100 * ok / total:.1f}%, '
          f'Ninki {100 * ok_n / total:.1f}%, Kazematoi {100 * ok_k / total:.1f}%')
    by = {}
    for b in bad:
        by[b[2]] = by.get(b[2], 0) + 1
    if by:
        print('mismatches by action: ' + ', '.join(f'{k} {v}' for k, v in sorted(by.items(), key=lambda x: -x[1])))
    for path, s, name, dn, gn, dk, gk, n, rn in bad[:show]:
        print(f'  {path.split("/")[-1].split(chr(92))[-1]} {s:7.1f} s {name:22s} Ninki change model {dn:+4d} game {gn:+4d} (now {n} / {rn})   Kazematoi change model {dk:+d} game {gk:+d}')


if __name__ == '__main__':
    main()
