#!/usr/bin/env python3
"""A Samurai's Dancing Mad pulls, measured the same way for any set of logs, to put two players side by side (2026-12-13).

  sam_compare.py --name mine --me 10041112 <ACT log> [...] --name top5 <rebuilt FFLogs log> [...] [--to 600] [--min 600]

User, 2026-12-13: "compare against my logs" (the audit of SAM_Lv100_SlowMAL.json against the five top FFLogs Samurai).
Each --name starts a group; --me gives the player id for the logs after it (default: each log's own player, as
fflogs_pull.sh writes it). Only pulls where that player is a Samurai and that lasted --min seconds count, and only their
first --to seconds are measured, so wipes and kills compare over the same stretch. Phases by the clock (Phase 1 to 205 s,
Phase 2 to 420 s, Phase 3 after), which holds to a second or two in every pull that gets there.

Per group, the mean per pull (and the range):
  - GCDs, and GCD uptime: recast x GCDs / time, over the stretches where GCDs kept coming (a gap of 5 s or more is
    downtime and is listed apart), with the recast taken as that player's most common GCD gap;
  - how many of each action, by phase;
  - Meikyo Shisui: presses, and seconds spent with both charges up (two charges, 55 s each; one in hand and 14 s into the
    next at the pull, i.e. one pressed on the countdown);
  - what was left unspent when a phase's target went away: Ikishoten without an Ogi Namikiri or a Zanshin after it before
    the phase ended, and Higanbana applied in the last 30 s of Phases 1 and 2;
  - Meditate presses (the phase gaps).
"""
import collections
import datetime as dt
import statistics
import sys

GCD = {'Hakaze', 'Gyofu', 'Jinpu', 'Shifu', 'Yukikaze', 'Gekko', 'Kasha', 'Fuga', 'Fuko', 'Mangetsu', 'Oka', 'Enpi',
       'Higanbana', 'Tenka Goken', 'Tendo Goken', 'Midare Setsugekka', 'Tendo Setsugekka', 'Kaeshi: Setsugekka',
       'Tendo Kaeshi Setsugekka', 'Kaeshi: Goken', 'Tendo Kaeshi Goken', 'Ogi Namikiri', 'Kaeshi: Namikiri'}
SHOW = ['Meikyo Shisui', 'Midare Setsugekka', 'Kaeshi: Setsugekka', 'Tendo Setsugekka', 'Tendo Kaeshi Setsugekka',
        'Ogi Namikiri', 'Kaeshi: Namikiri', 'Higanbana', 'Hissatsu: Senei', 'Ikishoten', 'Zanshin', 'Shoha',
        'Hissatsu: Shinten', 'Hissatsu: Gyoten', 'Enpi', 'Meditate', 'True North']
PH = [(0, 205), (205, 420), (420, 9999)]


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def pulls(path, me_arg):
    zone, T, cur, me, job = None, None, None, me_arg, None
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
                T, cur = ts(l[1]), []
            elif l[3] == '0' and T is not None:
                yield T, cur, job, (ts(l[1]) - T).total_seconds()
                T = None
        elif T is not None and (p.startswith(b'21|') or p.startswith(b'22|')):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me and l[5].lower() != 'attack':
                r = (ts(l[1]) - T).total_seconds()
                if not cur or cur[-1][1] != l[5] or r - cur[-1][0] > 0.3:
                    cur.append((r, l[5]))
    if T is not None and cur:
        yield T, cur, job, cur[-1][0]


def measure(acts, horizon):
    acts = [a for a in acts if a[0] <= horizon]
    g = [a for a in acts if a[1] in GCD]
    gaps = [round(g[i + 1][0] - g[i][0], 2) for i in range(len(g) - 1)]
    recast = statistics.mode([x for x in gaps if 1.9 <= x <= 2.6]) if gaps else 2.14
    live = sum(x for x in gaps if x < 5)
    down = sum(x for x in gaps if x >= 5)
    out = {'GCDs': len(g), 'recast': recast, 'uptime %': 100 * recast * sum(1 for x in gaps if x < 5) / live if live else 0,
           'downtime s (gaps of 5 s+)': down}
    for i, (a, b) in enumerate(PH):
        out[f'GCDs P{i + 1}'] = sum(1 for r, n in g if a <= r < b)
    # The long gaps: the two phase changes (the gap that spans 203 s and the one that spans 410 s) and the rest.
    spans = [(g[k][0], g[k + 1][0]) for k in range(len(g) - 1) if g[k + 1][0] - g[k][0] >= 5]
    for label, at in (('gap Phase 1 to 2 (s)', 203), ('gap Phase 2 to 3 (s)', 410)):
        hit = [(a, b) for a, b in spans if a <= at <= b]
        if hit:
            out[label] = hit[0][1] - hit[0][0]
            out[label.replace('(s)', 'starts at (s)')] = hit[0][0]
            out[label.replace('(s)', 'ends at (s)')] = hit[0][1]
    out['other gaps of 5 s+ (s)'] = sum(b - a for a, b in spans if not (a <= 203 <= b or a <= 410 <= b))
    out['other gaps of 5 s+ (count)'] = sum(1 for a, b in spans if not (a <= 203 <= b or a <= 410 <= b))
    for name in SHOW:
        for i, (a, b) in enumerate(PH):
            out[f'{name} P{i + 1}'] = sum(1 for r, n in acts if n == name and a <= r < b)
        out[name] = sum(1 for r, n in acts if n == name)
    # Meikyo charges: one in hand at the pull, the next 41 s away.
    ch, cd, capped, t = 1, 41.0, 0.0, 0.0
    for r, n in acts + [(horizon, None)]:
        dtm = r - t
        while dtm > 0:
            if ch >= 2:
                capped += dtm
                dtm = 0
            elif cd <= dtm:
                dtm -= cd
                ch += 1
                cd = 55.0
            else:
                cd -= dtm
                dtm = 0
        t = r
        if n == 'Meikyo Shisui' and ch > 0:
            ch -= 1
    out['both Meikyo charges up (s)'] = capped
    # Left unspent as a phase's target goes: the phase's last own GCD marks its end.
    for i, (a, b) in enumerate(PH[:2]):
        mine = [r for r, n in g if a <= r < b]
        if not mine or horizon < b:
            continue
        end = mine[-1]
        out[f'Higanbana in the last 30 s of P{i + 1}'] = sum(1 for r, n in acts if n == 'Higanbana' and end - 30 < r <= end)
        iki = [r for r, n in acts if n == 'Ikishoten' and a <= r <= end]
        if iki:
            last = iki[-1]
            out[f'P{i + 1} last Ikishoten, s before the phase\'s last GCD'] = end - last
            ogi = [r for r, n in acts if n == 'Ogi Namikiri' and last <= r <= end + 1]
            if ogi:
                out[f'P{i + 1} that Ogi, s after its Ikishoten'] = ogi[0] - last
            out[f'P{i + 1} last Ikishoten: no Ogi after it'] = 0 if any(n == 'Ogi Namikiri' and last <= r <= end + 1 for r, n in acts) else 1
            out[f'P{i + 1} last Ikishoten: no Zanshin after it'] = 0 if any(n == 'Zanshin' and last <= r <= end + 1 for r, n in acts) else 1
    return out


def main():
    args = sys.argv[1:]
    horizon, minlen, groups, cur, me = 600.0, 600.0, collections.OrderedDict(), None, None
    i = 0
    while i < len(args):
        a = args[i]
        if a == '--name':
            cur, me = args[i + 1], None
            groups[cur] = []
            i += 2
        elif a == '--me':
            me = args[i + 1]
            i += 2
        elif a == '--to':
            horizon = float(args[i + 1])
            i += 2
        elif a == '--min':
            minlen = float(args[i + 1])
            i += 2
        else:
            groups[cur].append((a, me))
            i += 1
    res = collections.OrderedDict()
    for name, logs in groups.items():
        rows = []
        for path, me in logs:
            for T, acts, job, length in pulls(path, me):
                if job != '22' or length < minlen or not acts:
                    continue
                rows.append(measure(acts, horizon))
        res[name] = rows
    names = list(res)
    print(f'first {horizon:.0f} s of pulls that lasted {minlen:.0f} s or more: ' + ', '.join(f'{n} {len(res[n])} pulls' for n in names))
    keys = []
    for rows in res.values():
        for r in rows:
            for k in r:
                if k not in keys:
                    keys.append(k)
    print(f"{'':52}" + ''.join(f'{n:>26}' for n in names))
    for k in keys:
        cells = []
        for n in names:
            v = [r[k] for r in res[n] if k in r]
            if not v:
                cells.append(f"{'-':>26}")
            else:
                m = statistics.mean(v)
                cells.append(f"{m:10.2f} ({min(v):.4g}-{max(v):.4g})".rjust(26))
        if any(statistics.mean([r[k] for r in res[n] if k in r] or [0]) for n in names):
            print(f'{k:52}' + ''.join(cells))


if __name__ == '__main__':
    main()
