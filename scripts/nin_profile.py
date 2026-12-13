#!/usr/bin/env python3
"""How a Ninja plays Dancing Mad, from ACT logs or FFLogs fights rebuilt by fflogs_pull.sh (2026-12-13).

  nin_profile.py <log> [...] [--me id] [--min 600] [--timeline] [--from s] [--to s] [--windows] [--gaps] [--defs] [--quiet]

User, 2026-12-13: "pull the built in ruleset for the NIN Simple Mode - Single Target and prepare to write DMU_Mit_NIN.json
and an optimized NIN_ST.json". This is the measuring side: what the five top FFLogs Ninjas press, in the terms a rule file
needs. One section per pull of the log's own player (or --me) on Ninja that lasted --min seconds:

  - GCD recast (most common gap), GCD count and uptime, gaps of 5 s or more (the phase changes and other downtime);
  - every action by phase (clock: Phase 2 from 208 s, 3 from 428 s, 4 from 731 s, 5 from 895 s);
  - the burst: each Kunai's Bane / Trick Attack with its time, how long it lasted on the target, the Suiton or Huton that
    paid for it (seconds before), Dokumori / Mug, Bunshin, Kassatsu, Ten Chi Jin, Meisui and Dream Within a Dream against
    it, and (--windows) every action pressed inside it in order;
  - Ninjutsu by kind, split into inside and outside Kunai's Bane, and how long two mudra charges sat unused;
  - Armor Crush / Aeolian Edge counts, Raiju by kind, Throwing Dagger;
  - (--gaps) around each gap of 5 s or more: the last 13 s before it, what was pressed during it (seconds before the
    first GCD back), and the first 16 s after;
  - (--defs) Feint, Shade Shift, Second Wind, Bloodbath, True North and Shukuchi: when, against the boss cast before
    (name #n + s) and the next cast to start;
  - (--timeline) everything in order with the boss's casts, between --from and --to.

A summary over all pulls ends the output: counts per action (mean and range) and each burst's time.
"""
import collections
import datetime as dt
import statistics
import sys

GCDS = {'Spinning Edge', 'Gust Slash', 'Aeolian Edge', 'Armor Crush', 'Death Blossom', 'Hakke Mujinsatsu',
        'Throwing Dagger', 'Phantom Kamaitachi', 'Forked Raiju', 'Fleeting Raiju', 'Fuma Shuriken', 'Katon', 'Raiton',
        'Hyoton', 'Huton', 'Doton', 'Suiton', 'Goka Mekkyaku', 'Hyosho Ranryu', 'Rabbit Medium'}
MUDRA = {'Ten', 'Chi', 'Jin'}
NINJUTSU = {'Fuma Shuriken', 'Katon', 'Raiton', 'Hyoton', 'Huton', 'Doton', 'Suiton', 'Goka Mekkyaku', 'Hyosho Ranryu',
            'Rabbit Medium'}
BURST = ["Kunai's Bane", 'Trick Attack', 'Dokumori', 'Mug', 'Bunshin', 'Kassatsu', 'Ten Chi Jin', 'Meisui',
         'Dream Within a Dream', 'Tenri Jindo']
DEFS = ['Feint', 'Shade Shift', 'Second Wind', 'Bloodbath', 'True North', 'Shukuchi', "Arm's Length", 'Leg Sweep']
PH = [(0, 208), (208, 428), (428, 731), (731, 895), (895, 99999)]
TRICK = {"Kunai's Bane", 'Trick Attack'}


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def pulls(path, me_arg):
    """Yields (start, own actions [(s, name)], boss casts [(s, name, nth, cast s)], statuses on enemies from me, job, length)."""
    zone, T, me, job = None, None, me_arg, None
    acts, boss, seen, st = [], [], collections.Counter(), []
    last_cast = {}
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
        elif p.startswith(b'02|') and not me_arg:
            me = raw.decode('utf-8', 'replace').split('|')[2]
        elif p.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 4 and l[2] == me:
                job = l[4]
        elif zone != '553':
            continue
        elif p == b'260|':
            l = raw.decode().split('|')
            if l[3] == '1' and T is None:
                T, acts, boss, seen, st, last_cast = ts(l[1]), [], [], collections.Counter(), [], {}
            elif l[3] == '0' and T is not None:
                yield T, acts, boss, st, job, (ts(l[1]) - T).total_seconds()
                T = None
        elif T is None:
            continue
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me and l[5].lower() != 'attack':
                r = (ts(l[1]) - T).total_seconds()
                # Bloodbath's heals come through as more "Bloodbath" lines for its 20 s (FFLogs rebuilds): keep the press.
                if l[5] == 'Bloodbath' and any(nm == 'Bloodbath' and r - x < 21 for x, nm in acts[-60:]):
                    continue
                if not acts or acts[-1][1] != l[5] or r - acts[-1][0] > 0.3:
                    acts.append((r, l[5]))
        elif p.startswith(b'20|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].startswith('4'):
                r = (ts(l[1]) - T).total_seconds()
                # Several actors cast the same thing at once: one cast per name per second.
                if r - last_cast.get(l[5], -9) > 1.0:
                    seen[l[5]] += 1
                    try:
                        ct = float(l[8])
                    except ValueError:
                        ct = 0.0
                    boss.append((r, l[5], seen[l[5]], ct))
                last_cast[l[5]] = r
        elif p.startswith(b'26|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[5] == me and l[3] in TRICK:
                try:
                    st.append(((ts(l[1]) - T).total_seconds(), l[3], float(l[4])))
                except ValueError:
                    pass
    if T is not None and acts:
        yield T, acts, boss, st, job, acts[-1][0]


def anchor(boss, r):
    """The boss cast before r (name #n +s) and the next one to start."""
    before = [b for b in boss if b[0] <= r]
    after = [b for b in boss if b[0] > r]
    a = f'{before[-1][1]} #{before[-1][2]} +{r - before[-1][0]:.1f}' if before else '-'
    b = f'{after[0][1]} #{after[0][2]} in {after[0][0] - r:.1f} (bar {after[0][3]:.1f})' if after else '-'
    return a, b


def clock(r):
    return f'{int(r // 60)}:{r % 60:04.1f}'


def main():
    args = sys.argv[1:]
    opt = {'--min': 600.0, '--from': 0.0, '--to': 99999.0}
    flags, logs, me = set(), [], None
    i = 0
    while i < len(args):
        a = args[i]
        if a in opt:
            opt[a] = float(args[i + 1])
            i += 2
        elif a == '--me':
            me = args[i + 1]
            i += 2
        elif a.startswith('--'):
            flags.add(a)
            i += 1
        else:
            logs.append(a)
            i += 1
    quiet = '--quiet' in flags
    total = collections.defaultdict(list)
    bursts = collections.defaultdict(list)
    n = 0
    for path in logs:
        for T, acts, boss, st, job, length in pulls(path, me):
            if job != '1E' or length < opt['--min']:
                continue
            n += 1
            g = [a for a in acts if a[1] in GCDS]
            gaps = [round(g[k + 1][0] - g[k][0], 2) for k in range(len(g) - 1)]
            near = [x for x in gaps if 1.9 <= x <= 2.6]
            recast = statistics.mode(near) if near else 2.12
            live = sum(x for x in gaps if x < 5)
            up = 100 * recast * sum(1 for x in gaps if x < 5) / live if live else 0
            long_gaps = [(g[k][0], g[k + 1][0]) for k in range(len(g) - 1) if g[k + 1][0] - g[k][0] >= 5]
            tricks = [(r, nm) for r, nm in acts if nm in TRICK]
            win = []
            for r, nm in tricks:
                d = [s[2] for s in st if abs(s[0] - r) < 2.0]
                win.append((r, r + (d[0] if d else 15.0)))

            def inside(r):
                return any(a <= r <= b + 0.6 for a, b in win)

            counts = collections.Counter(nm for r, nm in acts if nm not in MUDRA)
            for nm, c in counts.items():
                total[nm].append(c)
            total['GCDs'].append(len(g))
            total['uptime %'].append(up)
            total['recast'].append(recast)
            for nm in NINJUTSU:
                total[f'{nm} in Kunai'].append(sum(1 for r, x in acts if x == nm and inside(r)))
            for k, (r, nm) in enumerate(tricks):
                bursts[k].append(r)
            if quiet:
                continue
            print(f'\n===== {path}\n      pull {T}  {length:.0f} s  recast {recast:.2f}  GCDs {len(g)}  uptime {up:.1f}%')
            print('  gaps of 5 s+: ' + ', '.join(f'{clock(a)}-{clock(b)} ({b - a:.1f})' for a, b in long_gaps))
            print('  first 12 actions: ' + ', '.join(f'{nm}@{r:.1f}' for r, nm in acts[:12]))
            names = sorted(counts, key=lambda x: -counts[x])
            print('  actions by phase (P1..P5 = total):')
            for nm in names:
                per = [sum(1 for r, x in acts if x == nm and a <= r < b) for a, b in PH]
                print(f'    {nm:24s} {" ".join(f"{x:3d}" for x in per)} = {counts[nm]}')
            print("  bursts (Kunai's Bane / Trick Attack):")
            for k, (r, nm) in enumerate(tricks):
                a, b = win[k]
                paid = [(x, y) for x, y in acts if y in ('Suiton', 'Huton') and x < r]
                paid_s = f'{paid[-1][1]} {r - paid[-1][0]:.1f} s before' if paid else 'no Suiton seen (pre-pull)'
                around = []
                for bn in BURST[2:]:
                    near_b = [x - r for x, y in acts if y == bn and -20 <= x - r <= 20]
                    if near_b:
                        around.append(f'{bn} {near_b[0]:+.1f}')
                prev = f'  +{r - tricks[k - 1][0]:.1f} since last' if k else ''
                print(f'    #{k + 1:2d} {clock(r)} ({r:6.1f}) {b - a:4.1f} s{prev}; {paid_s}; ' + ', '.join(around))
                if '--windows' in flags:
                    seq = [f'{y}' for x, y in acts if a - 0.1 <= x <= b + 0.6 and y not in MUDRA]
                    print('         ' + ' > '.join(seq))
            # Mudra charges: 2 charges, 20 s each; time spent at 2.
            ch, cd, capped, t = 2, 20.0, 0.0, 0.0
            kass = 0
            tcj_until = -1.0
            for r, nm in acts + [(length, None)]:
                d = r - t
                while d > 0:
                    if ch >= 2:
                        capped += d
                        d = 0
                    elif cd <= d:
                        d -= cd
                        ch += 1
                        cd = 20.0
                    else:
                        cd -= d
                        d = 0
                t = r
                if nm == 'Kassatsu':
                    kass = 1
                elif nm == 'Ten Chi Jin':
                    tcj_until = r + 7
                elif nm in NINJUTSU and r > tcj_until:
                    if kass:
                        kass = 0
                    elif ch > 0:
                        ch -= 1
            in_gaps = sum(min(b, length) - a for a, b in long_gaps)
            print(f'  both mudra charges up: {capped:.0f} s (of which gaps of 5 s+ cover up to {in_gaps:.0f} s)')
            print('  Ninjutsu inside / outside Kunai\'s Bane: ' + ', '.join(
                f'{nm} {sum(1 for r, x in acts if x == nm and inside(r))}/{sum(1 for r, x in acts if x == nm and not inside(r))}'
                for nm in sorted(NINJUTSU) if counts[nm]))
            if '--gaps' in flags:
                # Around each gap of 5 s+: what went out before the target left, what was made during it, and the re-opener.
                print('  around each gap of 5 s+ (before | during | after):')
                for a, b in long_gaps:
                    before = [nm for r, nm in acts if a - 13 <= r <= a + 0.05 and nm not in MUDRA]
                    during = [f'{nm}@{r - b:+.1f}' for r, nm in acts if a + 0.05 < r < b - 0.05]
                    after = [nm for r, nm in acts if b - 0.05 <= r <= b + 16 and nm not in MUDRA]
                    print(f'    {clock(a)}-{clock(b)} ({b - a:.1f} s)')
                    print(f'       before: {" > ".join(before)}')
                    print(f'       during: {", ".join(during) if during else "-"}')
                    print(f'       after:  {" > ".join(after)}')
            if '--defs' in flags:
                print('  defensives and movement:')
                for r, nm in acts:
                    if nm in DEFS:
                        a, b = anchor(boss, r)
                        print(f'    {clock(r)} ({r:6.1f}) {nm:12s} after {a:38s} next {b}')
            if '--timeline' in flags:
                rows = [(r, f'  {nm}') for r, nm in acts] + [(r, f'      << {nm} #{k} ({ct:.1f} s)') for r, nm, k, ct in boss]
                for r, s in sorted(rows):
                    if opt['--from'] <= r <= opt['--to']:
                        print(f'    {clock(r)} ({r:6.1f}){s}')
    if not n:
        print('no Ninja pulls found (is --me right, and --min short enough?)')
        return
    print(f'\n===== summary over {n} pull(s): mean (min-max)')
    for nm in sorted(total, key=lambda x: -statistics.mean(total[x])):
        v = total[nm] + [0] * (n - len(total[nm]))
        if max(v) == 0:
            continue
        print(f'  {nm:28s} {statistics.mean(v):7.1f}  ({min(v):.4g}-{max(v):.4g})')
    print("  Kunai's Bane times: " + ', '.join(
        f'#{k + 1} {statistics.mean(v):.0f} ({min(v):.0f}-{max(v):.0f})' for k, v in sorted(bursts.items())))


if __name__ == '__main__':
    main()
