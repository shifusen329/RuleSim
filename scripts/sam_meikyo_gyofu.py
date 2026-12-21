#!/usr/bin/env python3
"""Samurai: Gyofu (or Hakaze) pressed while Meikyo Shisui is up (2026-12-21).

  sam_meikyo_gyofu.py <ACT log> [...] [--me id[,id]] [--zone substr] [--from YYYY-MM-DD] [--list] [--ctx 4]

User, 2026-12-21: "check the SAM logs and investigate wasted Gyofu uses under Meikyo". Under Meikyo Shisui every
weaponskill takes a stack, and a stack is worth a combo finisher (Gekko, Kasha, Yukikaze: a Sen without the two GCDs
before it). Gyofu there spends a stack on the combo starter: no Sen, and one finisher fewer from that Meikyo.

Per log: every Meikyo Shisui of yours (status gained to lost), the weaponskills used inside it, and each Gyofu / Hakaze
among them with its place in the Meikyo (seconds after the press, which weaponskill of the three it was), the seconds
into the pull, and --ctx actions either side. Totals by position and by what came just before.
"""
import collections
import datetime as dt
import sys

STARTERS = {'Gyofu', 'Hakaze', 'Fuko', 'Fuga'}
FINISHERS = {'Gekko', 'Kasha', 'Yukikaze', 'Mangetsu', 'Oka'}
SECOND = {'Jinpu', 'Shifu'}
WS = STARTERS | FINISHERS | SECOND | {'Enpi'}
MEIKYO = 'Meikyo Shisui'


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    mes = set(opt('--me', '1001A4A8,10041112').upper().split(','))
    zone_f = opt('--zone', None)
    since = opt('--from', None)
    ctx = int(opt('--ctx', '4'))
    listing = '--list' in args
    if listing:
        args.remove('--list')
    tot = collections.Counter(); pos = collections.Counter(); before = collections.Counter(); bypull = collections.Counter()
    rows = []
    for path in args:
        scan(path, mes, zone_f, since, ctx, tot, pos, before, bypull, rows)
    print(f"Meikyo Shisui uses {tot['meikyo']}; weaponskills under it {tot['ws']}: finishers {tot['fin']}, Jinpu/Shifu {tot['second']}, "
          f"Gyofu/Hakaze {tot['starter']} ({100 * tot['starter'] / max(tot['ws'], 1):.1f}%); Meikyos with a starter in them {tot['meikyoBad']}; "
          f"Meikyos that ran out with stacks left {tot['expired']} ({tot['lostStacks']} stacks)")
    print('  by place in the Meikyo:', ', '.join(f'weaponskill {k}: {v}' for k, v in sorted(pos.items())))
    print('  the action just before it:', ', '.join(f'{k} {v}' for k, v in before.most_common(8)))
    print('  seconds into the pull:', ', '.join(f'{k}: {v}' for k, v in sorted(bypull.items())))
    if listing:
        for r in rows:
            print(r)


def scan(path, mes, zone_f, since, ctx, tot, pos, before, bypull, rows):
    zone = '?'
    acts = []          # (t, name, target)
    meikyo_on = None; meikyo_ws = []; stacks = 0
    last_act = None; pull_start = None
    pending = []       # starters waiting for trailing context: [index in acts, row prefix]
    def close(t, lost):
        nonlocal meikyo_on, meikyo_ws
        if meikyo_on is None:
            return
        tot['meikyo'] += 1
        if any(n in STARTERS for _, n in meikyo_ws):
            tot['meikyoBad'] += 1
        if lost and len(meikyo_ws) < 3:
            tot['expired'] += 1; tot['lostStacks'] += 3 - len(meikyo_ws)
        meikyo_on = None; meikyo_ws = []
    for raw in open(path, 'rb'):
        k = raw[:3]
        if k == b'01|':
            zone = raw.decode('utf-8', 'replace').split('|')[3]; continue
        if k not in (b'21|', b'22|', b'26|', b'30|'):
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if k in (b'26|', b'30|'):
            if l[3] != MEIKYO or l[7].upper() not in mes:
                continue
            if since and l[1][:10] < since:
                continue
            t = ts(l[1])
            if l[0] == '26':
                if meikyo_on is None:
                    meikyo_on = t; meikyo_ws = []
            else:
                close(t, True)
            continue
        if l[2].upper() not in mes or l[5] in ('attack', 'Attack'):
            continue
        if since and l[1][:10] < since:
            continue
        if zone_f and zone_f.lower() not in zone.lower():
            continue
        t = ts(l[1])
        if acts and acts[-1][0] == t and acts[-1][1] == l[5]:
            continue
        if last_act is None or (t - last_act).total_seconds() > 25:
            pull_start = t
        last_act = t
        acts.append((t, l[5], l[7] if len(l) > 7 else ''))
        if len(acts) > 4000:
            drop = len(acts) - 2000
            del acts[:drop]
            pending[:] = [(i - drop, p) for i, p in pending if i - drop >= 0]
        for i, prefix in list(pending):
            if len(acts) - 1 - i >= ctx:
                rows.append(prefix + ' > ' + ' > '.join(a[1] for a in acts[i + 1:i + 1 + ctx]))
                pending.remove((i, prefix))
        if meikyo_on is not None and l[5] in WS:
            # the status line can come a moment after the weaponskill that ended it; only count while it is on
            meikyo_ws.append((t, l[5]))
            tot['ws'] += 1
            if l[5] in FINISHERS:
                tot['fin'] += 1
            elif l[5] in SECOND:
                tot['second'] += 1
            elif l[5] in STARTERS:
                tot['starter'] += 1
                n = len(meikyo_ws)
                pos[n] += 1
                prev = acts[-2][1] if len(acts) > 1 else '-'
                before[prev] += 1
                into = (t - pull_start).total_seconds()
                bypull['0-10' if into < 10 else '10-60' if into < 60 else '60+'] += 1
                age = (t - meikyo_on).total_seconds()
                prefix = (f"  {t.strftime('%m-%d %H:%M:%S')} {zone[:24]:24s} pull+{into:6.1f}s  Meikyo+{age:4.1f}s ws#{n}  "
                          + ' > '.join(a[1] for a in acts[-1 - ctx:-1]) + f' > [{l[5]}]')
                pending.append((len(acts) - 1, prefix))
    close(None, False)
    for i, prefix in pending:
        rows.append(prefix + ' > ' + ' > '.join(a[1] for a in acts[i + 1:i + 1 + ctx]))


if __name__ == '__main__':
    main()
