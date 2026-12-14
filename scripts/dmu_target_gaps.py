#!/usr/bin/env python3
"""When there is nothing to hit in Dancing Mad, timed against the boss's casts (2026-12-13).

  dmu_target_gaps.py <log or folder> [...] [--min-gap 4] [--min-len 600] [--spread 0.8] [--window 70] [--since 20260915]

For rule files that must know a target is about to leave or about to come back (the Ninja's mudras made during downtime,
Raiton and Bunshin not started into a gap, the Samurai's phase-end spending). Reads ACT logs and FFLogs fights rebuilt by
fflogs_pull.sh. In every Dancing Mad pull of --min-len seconds or more, a gap is --min-gap seconds or more with no player
damage on any enemy. Gaps are grouped across pulls by when they start (within 6 s). For each group it prints how many pulls
have it, the start and the end (mean and range, seconds into the pull), and the boss casts that time it: every cast (name
#n, numbered per pull, simultaneous casts of one name counted once) in the --window seconds before the gap's start whose
offset to the start, or to the end, varies by no more than --spread seconds across those pulls. Those are the anchors a
rule can use: sinceCast(Name) with castsSeen(Name) == n.
"""
import collections
import datetime as dt
import glob
import os
import statistics
import sys


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def pulls(path):
    """Yields (seconds of each player damage on an enemy, boss casts [(s, name, nth)], length)."""
    zone, T = None, None
    hits, boss, seen, last_cast = [], [], collections.Counter(), {}
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
        elif zone != '553':
            continue
        elif p == b'260|':
            l = raw.decode().split('|')
            if l[3] == '1' and T is None:
                T, hits, boss, seen, last_cast = ts(l[1]), [], [], collections.Counter(), {}
            elif l[3] == '0' and T is not None:
                yield hits, boss, (ts(l[1]) - T).total_seconds()
                T = None
        elif T is None:
            continue
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].startswith('10') and l[6].startswith('4'):
                # effect pairs from field 8: the low byte 3 is damage
                for k in range(8, 24, 2):
                    try:
                        if int(l[k], 16) & 0xFF == 3:
                            hits.append((ts(l[1]) - T).total_seconds())
                            break
                    except (ValueError, IndexError):
                        break
        elif p.startswith(b'20|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].startswith('4'):
                r = (ts(l[1]) - T).total_seconds()
                if r - last_cast.get(l[5], -9) > 1.0:
                    seen[l[5]] += 1
                    boss.append((r, l[5], seen[l[5]]))
                last_cast[l[5]] = r
    if T is not None and hits:
        yield hits, boss, hits[-1]


def main():
    args = sys.argv[1:]
    opt = {'--min-gap': 4.0, '--min-len': 600.0, '--spread': 0.8, '--window': 70.0}
    since, paths = '20000101', []
    i = 0
    while i < len(args):
        if args[i] in opt:
            opt[args[i]] = float(args[i + 1])
            i += 2
        elif args[i] == '--since':
            since = args[i + 1]
            i += 2
        else:
            paths.append(args[i])
            i += 1
    files = []
    for p in paths:
        if os.path.isdir(p):
            files += sorted(f for f in glob.glob(os.path.join(p, '**', 'Network_*.log'), recursive=True) if os.path.basename(f)[-12:-4] >= since)
        else:
            files.append(p)
    runs = []
    for f in files:
        for hits, boss, length in pulls(f):
            if length < opt['--min-len'] or len(hits) < 100:
                continue
            hits.sort()
            gaps = [(a, b) for a, b in zip(hits, hits[1:]) if b - a >= opt['--min-gap']]
            runs.append((gaps, boss, length))
    print(f'{len(runs)} pulls of {opt["--min-len"]:.0f} s or more')
    groups = []   # [mean start, [(run index, a, b)]]
    for ri, (gaps, _, _) in enumerate(runs):
        for a, b in gaps:
            for g in groups:
                if abs(g[0] - a) <= 6:
                    g[1].append((ri, a, b))
                    g[0] = statistics.mean(x[1] for x in g[1])
                    break
            else:
                groups.append([a, [(ri, a, b)]])
    for mean, members in sorted(groups):
        n = len({m[0] for m in members})
        reached = sum(1 for r in runs if r[2] >= mean)
        a = [m[1] for m in members]
        b = [m[2] for m in members]
        print(f'\ngap at {mean:6.1f} s ({int(mean // 60)}:{mean % 60:04.1f}): {n} of {reached} pulls that got there; starts {min(a):.1f}-{max(a):.1f}, '
              f'ends {min(b):.1f}-{max(b):.1f}, lasts {statistics.mean(y - x for x, y in zip(a, b)):.1f} s')
        if n < max(2, reached // 2):
            continue
        offs = collections.defaultdict(list)
        for ri, ga, gb in members:
            for r, name, k in runs[ri][1]:
                if ga - opt['--window'] <= r <= gb:
                    offs[(name, k)].append((ga - r, gb - r))
        rows = []
        for (name, k), v in offs.items():
            if len(v) < len(members):
                continue
            s0 = max(x[0] for x in v) - min(x[0] for x in v)
            s1 = max(x[1] for x in v) - min(x[1] for x in v)
            if min(s0, s1) <= opt['--spread']:
                rows.append((statistics.mean(x[0] for x in v), name, k, s0, statistics.mean(x[1] for x in v), s1))
        for m0, name, k, s0, m1, s1 in sorted(rows, reverse=True):
            print(f'    {name} #{k}: leaves {m0:+6.1f} s after its start (spread {s0:.1f}), back {m1:+6.1f} s after (spread {s1:.1f})')


if __name__ == '__main__':
    main()
