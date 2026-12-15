#!/usr/bin/env python3
"""Audit of your own Ninja pulls from an ACT log: where the GCD time went, positionals, mudra timing (2026-12-14).

  nin_audit.py <ACT log> [...] [--me id] [--zone 553] [--min 60] [--slack 0.12] [--list] [--from s --to s]

User, 2026-12-14: "audit the most recent NIN pulls and optimize". The replay (`RuleSim.dll run <log> nin`) says what the
rule file would have scored on the same pulls; this says what the live presses did, from the log alone:

  - the GCD clock: every weaponskill, mudra and Ninjutsu with the time to the next one against what it locks (recast,
    0.5 s a mudra, 1.5 s a Ninjutsu, 1.0 s for Ten Chi Jin's first two). The time over the lock is "slack": summed by what
    came before, what was weaved in between and what came next; intervals over --gap seconds count as downtime instead;
  - mudra sequences: time from the GCD before to the first mudra, between mudras, and to the Ninjutsu;
  - positionals from the damage line's bonus byte (Aeolian Edge 2A hit / 24 miss, Armor Crush 34 hit / 2D miss), with
    where you stood (front / flank / rear from the positions in the line), whether True North was up, and the target;
  - weaves: abilities per GCD window and the windows where a weave pushed the next GCD (slack with 2+ abilities);
  - Kunai's Bane: how late each one came after the 60 s since the one before, with what was pressed around that moment
    (a late one is usually being out of melee range, or the weave slot going to something else);
  - abilities pressed between a mudra and its Ninjutsu (each makes a Rabbit Medium), deaths and Rabbit Mediums.

--list prints every clock event with its slack (between --from and --to seconds of each pull).
"""
import collections
import datetime as dt
import math
import statistics
import sys

WS = {'Spinning Edge', 'Gust Slash', 'Aeolian Edge', 'Armor Crush', 'Death Blossom', 'Hakke Mujinsatsu', 'Throwing Dagger',
      'Phantom Kamaitachi', 'Forked Raiju', 'Fleeting Raiju'}
MUDRA = {'Ten', 'Chi', 'Jin'}
NINJUTSU = {'Fuma Shuriken', 'Katon', 'Raiton', 'Hyoton', 'Huton', 'Doton', 'Suiton', 'Goka Mekkyaku', 'Hyosho Ranryu',
            'Rabbit Medium'}
POS = {'Aeolian Edge': ('rear', {'2A': True, '24': False}), 'Armor Crush': ('flank', {'34': True, '2D': False})}
TRUE_NORTH = '4E2'


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def clock(r):
    return f'{int(r // 60)}:{r % 60:04.1f}'


def where(l):
    """front / flank / rear of the target, from the positions in a 21 line (target at 30.., source at 40..)."""
    try:
        tx, ty, th = float(l[30]), float(l[31]), float(l[33])
        sx, sy = float(l[40]), float(l[41])
    except (ValueError, IndexError):
        return '?'
    a = math.degrees(math.atan2(sx - tx, sy - ty) - th) % 360
    return 'front' if a >= 315 or a <= 45 else 'rear' if 135 <= a <= 225 else 'flank'


def pulls(path, me_arg, zone_arg):
    zone, T, me, job, zname = None, None, me_arg, None, ''
    cur = None
    tn_until = None
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            l = raw.decode('utf-8', 'replace').split('|')
            zone, zname = l[2], l[3]
        elif p.startswith(b'02|') and not me_arg:
            me = raw.decode('utf-8', 'replace').split('|')[2]
        elif p.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 4 and l[2] == me:
                job = l[4]
        elif zone_arg and zone != zone_arg:
            continue
        elif p == b'260|':
            l = raw.decode().split('|')
            if l[3] == '1' and cur is None:
                T = ts(l[1])
                cur = {'T': T, 'zone': zname, 'acts': [], 'pos': [], 'deaths': [], 'job': job}
            elif l[3] == '0' and cur is not None:
                cur['len'] = (ts(l[1]) - T).total_seconds()
                yield cur
                cur = None
        elif cur is None:
            continue
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] != me or l[5].lower() == 'attack':
                continue
            r = (ts(l[1]) - T).total_seconds()
            a = cur['acts']
            if l[5] == 'Bloodbath' and any(nm == 'Bloodbath' and r - x < 21 for x, nm in a[-60:]):
                continue
            if a and a[-1][1] == l[5] and r - a[-1][0] <= 0.3:
                continue
            a.append((r, l[5]))
            if l[5] in POS and l[6].startswith('4'):
                need, table = POS[l[5]]
                hit = table.get(l[8][:2].upper())
                tn = tn_until is not None and r < tn_until
                cur['pos'].append((r, l[5], need, hit, where(l), tn, l[7], l[8]))
        elif p.startswith(b'26|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].upper() == TRUE_NORTH and l[7] == me:
                try:
                    tn_until = (ts(l[1]) - T).total_seconds() + float(l[4])
                except ValueError:
                    pass
        elif p.startswith(b'30|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2].upper() == TRUE_NORTH and l[7] == me:
                tn_until = None
        elif p.startswith(b'25|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me:
                cur['deaths'].append((ts(l[1]) - T).total_seconds())
    if cur is not None and cur['acts']:
        cur['len'] = cur['acts'][-1][0]
        yield cur


def audit(pl, opt):
    acts = pl['acts']
    ws_gaps = []
    ev = []      # clock events: [t, name, kind, weaves-after]
    tcj = 0
    for r, nm in acts:
        if nm in WS:
            ev.append([r, nm, 'ws', []]); tcj = 0
        elif nm in MUDRA:
            ev.append([r, nm, 'mudra', []])
        elif nm in NINJUTSU:
            if tcj:
                ev.append([r, nm, 'tcj' if tcj > 1 else 'nin', []]); tcj -= 1
            else:
                ev.append([r, nm, 'nin', []])
        else:
            if nm == 'Ten Chi Jin':
                tcj = 3
            if ev:
                ev[-1][3].append((r, nm))
    for a, b in zip(ev, ev[1:]):
        if a[2] == 'ws' and b[2] == 'ws' and not a[3]:
            ws_gaps.append(b[0] - a[0])
    ws_gaps = sorted(g for g in ws_gaps if g < 2.6)
    # The recast is the shortest stable interval: the lower quartile of clean weaponskill pairs (the log's times come in
    # steps, so the same recast shows as 2.10 and 2.14).
    recast = ws_gaps[len(ws_gaps) // 4] if ws_gaps else 2.12
    lock = {'ws': recast, 'mudra': 0.5, 'nin': 1.5, 'tcj': 1.0}
    rows, down = [], 0.0
    for a, b in zip(ev, ev[1:]):
        dtm = b[0] - a[0]
        sl = dtm - lock[a[2]]
        if dtm > opt['gap']:
            down += dtm
            rows.append((a, b, sl, 'downtime'))
        else:
            rows.append((a, b, sl, ''))
    return ev, rows, recast, down


def main():
    args = sys.argv[1:]
    opt = {'me': None, 'zone': None, 'min': 60.0, 'slack': 0.12, 'gap': 4.5, 'list': False, 'from': 0.0, 'to': 1e9}
    logs, i = [], 0
    while i < len(args):
        a = args[i]
        if a == '--list':
            opt['list'] = True
        elif a.startswith('--'):
            k = a[2:]
            opt[k] = args[i + 1] if k in ('me', 'zone') else float(args[i + 1]); i += 1
        else:
            logs.append(a)
        i += 1
    tot = collections.Counter()
    for path in logs:
        for pl in pulls(path, opt['me'], opt['zone']):
            if pl['job'] != '1E' or pl['len'] < opt['min']:
                continue
            ev, rows, recast, down = audit(pl, opt)
            if not rows:
                continue
            L = ev[-1][0] - ev[0][0]
            active = L - down
            n_ws = sum(1 for e in ev if e[2] == 'ws')
            n_nin = sum(1 for e in ev if e[2] in ('nin', 'tcj'))
            print(f"\n===== {pl['T']}  {pl['zone']}  {pl['len']:.0f} s  recast {recast:.2f}  weaponskills {n_ws}  Ninjutsu {n_nin}"
                  f"  downtime (gaps > {opt['gap']:.1f} s) {down:.0f} s  deaths {len(pl['deaths'])}"
                  + (' at ' + ', '.join(clock(d) for d in pl['deaths']) if pl['deaths'] else ''))
            by = collections.defaultdict(lambda: [0, 0.0, 0])
            total = 0.0
            for a, b, sl, tag in rows:
                if tag:
                    continue
                nw = len(a[3])
                key = (a[2], 'no weave' if nw == 0 else '1 weave' if nw == 1 else '2+ weaves',
                       'mudra' if b[2] == 'mudra' else b[2])
                e = by[key]
                e[0] += 1
                if sl > opt['slack']:
                    e[1] += sl; e[2] += 1
                    total += sl
            print(f"  slack over {opt['slack']:.2f} s, by (before, weaves between, next): {total:.1f} s of {active:.0f} s active"
                  f" = {100 * total / max(active, 1):.1f}%")
            for key, e in sorted(by.items(), key=lambda kv: -kv[1][1]):
                if e[1] > 0:
                    print(f"    {key[0]:5s} > {key[1]:9s} > {key[2]:5s}  {e[0]:4d} intervals, {e[2]:3d} slow, {e[1]:5.1f} s lost"
                          f" (mean {e[1] / e[2]:.2f})")
            tot['slack'] += total; tot['active'] += active
            # which abilities sit in the slow weave windows
            wv = collections.defaultdict(lambda: [0, 0.0, 0])
            for a, b, sl, tag in rows:
                if tag or not a[3]:
                    continue
                k = ' + '.join(nm for _, nm in a[3])
                wv[k][0] += 1
                if sl > opt['slack']:
                    wv[k][1] += sl; wv[k][2] += 1
            slow = [(k, e) for k, e in wv.items() if e[1] > 0.2]
            if slow:
                print('  weave windows that pushed the next GCD:')
                for k, e in sorted(slow, key=lambda kv: -kv[1][1])[:14]:
                    print(f"    {e[1]:5.1f} s over {e[2]} of {e[0]}: {k}")
            # the worst single intervals
            worst = sorted((r for r in rows if not r[3] and r[2] > 0.45), key=lambda r: -r[2])[:14]
            if worst:
                print('  longest single waits (not downtime):')
                for a, b, sl, _ in sorted(worst, key=lambda r: r[0][0]):
                    w = ' [' + ', '.join(f'{nm}@+{t - a[0]:.1f}' for t, nm in a[3]) + ']' if a[3] else ''
                    print(f"    {clock(a[0])} {a[1]} -> {b[1]} after {b[0] - a[0]:.2f} s (+{sl:.2f}){w}")
            # mudra timing
            seqs, cur = [], None
            for a, b, sl, tag in rows:
                if b[2] == 'mudra' and a[2] != 'mudra':
                    cur = {'start': b[0], 'lead': sl, 'steps': [], 'first': b[1]}
                elif cur is not None and a[2] == 'mudra':
                    cur['steps'].append(b[0] - a[0])
                    if b[2] != 'mudra':
                        cur['end'] = b[1]; seqs.append(cur); cur = None
            if seqs:
                steps = [s for q in seqs for s in q['steps']]
                rab = sum(1 for q in seqs if q.get('end') == 'Rabbit Medium')
                print(f"  mudra sequences {len(seqs)}: step median {statistics.median(steps):.2f} s, mean {statistics.mean(steps):.2f},"
                      f" steps over 0.65 s: {sum(1 for s in steps if s > 0.65)} of {len(steps)}; Rabbit Medium {rab}")
            # Kunai's Bane against its 60 s
            acts = pl['acts']
            kb = [r for r, n in acts if n == "Kunai's Bane"]
            if len(kb) > 1:
                late = [(b, b - a - 60.0) for a, b in zip(kb, kb[1:])]
                print(f"  Kunai's Bane {len(kb)}: after the 60 s by " + ', '.join(f'{d:.1f}' for _, d in late)
                      + f" (mean {statistics.mean(d for _, d in late):.1f} s)")
                for b, d in late:
                    if d >= 1.0:
                        ctx = [(r, n) for r, n in acts if b - d - 3.0 <= r < b]
                        print(f"    {clock(b)} late {d:.1f}: " + ', '.join(f'{n}{r - (b - d):+.1f}' for r, n in ctx))
            # abilities inside a mudra
            for i, (r, n) in enumerate(acts):
                if n in WS or n in MUDRA or n in NINJUTSU:
                    continue
                j = i - 1
                while j >= 0 and not (acts[j][1] in WS or acts[j][1] in MUDRA or acts[j][1] in NINJUTSU):
                    j -= 1
                if j >= 0 and acts[j][1] in MUDRA and r - acts[j][0] < 6:
                    nxt = next((x for x in acts[i + 1:] if x[1] in NINJUTSU or x[1] in WS), (0, '-'))
                    print(f"  {clock(r)} {n} pressed {r - acts[j][0]:.1f} s after {acts[j][1]}, before its Ninjutsu: {nxt[1]}")
            # positionals
            ps = pl['pos']
            if ps:
                for nm in POS:
                    mine = [x for x in ps if x[1] == nm and x[3] is not None]
                    if not mine:
                        continue
                    hit = sum(1 for x in mine if x[3])
                    miss = [x for x in mine if not x[3]]
                    wh = collections.Counter(x[4] for x in miss)
                    print(f"  {nm}: {hit} of {len(mine)} with the positional ({100 * hit / len(mine):.0f}%); missed from "
                          + (', '.join(f'{k} {v}' for k, v in wh.most_common()) or '-')
                          + f"; hits under True North {sum(1 for x in mine if x[3] and x[5])}")
                    tot[nm + ' hit'] += hit; tot[nm + ' n'] += len(mine)
                    for x in miss:
                        tot[f'{nm} missed from {x[4]}'] += 1
                unk = [x for x in ps if x[3] is None]
                if unk:
                    print('  unknown bonus bytes: ' + ', '.join(sorted({x[1] + ' ' + x[7][:2] for x in unk})))
            if opt['list']:
                for a, b, sl, tag in rows:
                    if not (opt['from'] <= a[0] <= opt['to']):
                        continue
                    w = ' [' + ', '.join(f'{nm}@+{t - a[0]:.2f}' for t, nm in a[3]) + ']' if a[3] else ''
                    flag = ' <<' if sl > opt['slack'] and not tag else ''
                    print(f"    {clock(a[0])} {a[1]:20s} {b[0] - a[0]:5.2f} ({sl:+.2f}) {tag}{w}{flag}")
    if tot['active']:
        print(f"\n===== all pulls: slack {tot['slack']:.1f} s of {tot['active']:.0f} s active = {100 * tot['slack'] / tot['active']:.1f}%")
        for nm in POS:
            if tot[nm + ' n']:
                print(f"  {nm}: {tot[nm + ' hit']} of {tot[nm + ' n']} with the positional"
                      + ''.join(f"; {k.split(' missed ')[1]} {v}" for k, v in sorted(tot.items()) if k.startswith(nm + ' missed')))


if __name__ == '__main__':
    main()
