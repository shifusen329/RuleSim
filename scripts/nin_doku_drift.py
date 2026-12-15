#!/usr/bin/env python3
"""Dokumori against the party's raid buffs, from your own ACT log (2026-12-14).

  nin_doku_drift.py <ACT log> [...] [--me id] [--zone 553] [--min 100] [--own Dokumori] [--dur 21]

User, 2026-12-14: "calculate the Dokumori drift with party raid buffs". Per pull of the log's own player:

  - every Dokumori press (--own names another action of yours) with its interval since the one before and its drift
    against a 120 s clock started at the first one;
  - every other player's raid buff of that 2-minute window (Technical Finish, Divination, Battle Litany, Brotherhood,
    Arcane Circle, Searing Light, Embolden, Starry Muse, Battle Voice, Radiant Finale, Chain Stratagem): when it went
    out against your Dokumori (+ = after it) and how many of its seconds your Dokumori (--dur, 21 s as measured) covers;
  - the party's own drift (each buff against a 120 s clock started at its first use), so yours can be told from theirs;
  - Kunai's Bane against the same Dokumori;
  - the other players' damage on enemies inside your Dokumori's 21 s (what its 5% is worth to the party): as pressed, had
    it been pressed the moment it came off cooldown, on a 120.5 s clock from your first one, and at the best start within
    15 s before the press.

A summary over all pulls ends it: per window number, your offset to the middle party buff and the overlap.
"""
import collections
import datetime as dt
import statistics
import sys

RAID = {'Technical Finish': 20, 'Divination': 20, 'Battle Litany': 20, 'Brotherhood': 20, 'Arcane Circle': 20,
        'Searing Light': 20, 'Embolden': 20, 'Starry Muse': 20, 'Battle Voice': 20, 'Radiant Finale': 20,
        'Chain Stratagem': 20}


PETS = {'Eos', 'Selene', 'Seraph', 'Carbuncle', 'Ruby Carbuncle', 'Topaz Carbuncle', 'Emerald Carbuncle', 'Ifrit-Egi', 'Titan-Egi',
        'Garuda-Egi', 'Demi-Bahamut', 'Demi-Phoenix', 'Solar Bahamut', 'Esteem', 'Automaton Queen', 'Rook Autoturret', 'Earthly Star',
        'Liturgic Bell', 'Bunshin'}


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def clock(r):
    return f'{int(r // 60)}:{r % 60:04.1f}'


def dmg(s):
    """ACT's damage field: two bytes, or three when the third byte is 40."""
    s = s.rjust(8, '0')
    a, b, c, d = (int(s[i:i + 2], 16) for i in (0, 2, 4, 6))
    return (d << 16) | (a << 8) | ((b - d) & 0xFF) if c == 0x40 else (a << 8) | b


def pulls(path, me_arg, zone_arg, own):
    zone, me, job, cur = None, me_arg, None, None
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.decode('utf-8', 'replace').split('|')[2]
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
                cur = {'T': ts(l[1]), 'own': [], 'kb': [], 'buffs': collections.defaultdict(list), 'job': job, 'party': []}
            elif l[3] == '0' and cur is not None:
                cur['len'] = (ts(l[1]) - cur['T']).total_seconds()
                yield cur
                cur = None
        elif cur is None:
            continue
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me and l[5] in (own, "Kunai's Bane"):
                r = (ts(l[1]) - cur['T']).total_seconds()
                lst = cur['own'] if l[5] == own else cur['kb']
                if not lst or r - lst[-1] > 5:
                    lst.append(r)
            # the other players' (and their pets') damage on enemies
            if l[2] != me and l[6].startswith('4') and (l[2].startswith('10') or l[2].startswith('40') and l[3] in PETS):
                v = 0
                for i in range(8, 24, 2):
                    f = l[i]
                    if f and f != '0' and len(f) <= 8 and f[-2:] in ('03', '05', '06'):
                        try:
                            v += dmg(l[i + 1])
                        except ValueError:
                            pass
                if 0 < v < 2_000_000:
                    cur['party'].append(((ts(l[1]) - cur['T']).total_seconds(), v))
        elif p.startswith(b'26|'):
            l = raw.decode('utf-8', 'replace').split('|')
            # a raid buff from another player: on you, or (Chain Stratagem) on an enemy
            if l[3] in RAID and l[5] != me and l[5].startswith('10') and (l[7] == me or l[7].startswith('4')):
                r = (ts(l[1]) - cur['T']).total_seconds()
                lst = cur['buffs'][(l[3], l[6])]
                if not lst or r - lst[-1] > 40:
                    lst.append(r)
    if cur is not None and cur['own']:
        cur['len'] = max(cur['own'][-1], 0)
        yield cur


def main():
    args = sys.argv[1:]
    opt = {'me': None, 'zone': None, 'min': 100.0, 'own': 'Dokumori', 'dur': 21.0}
    logs, i = [], 0
    while i < len(args):
        a = args[i]
        if a.startswith('--'):
            k = a[2:]
            opt[k] = args[i + 1] if k in ('me', 'zone', 'own') else float(args[i + 1]); i += 1
        else:
            logs.append(a)
        i += 1
    own, dur = opt['own'], opt['dur']
    by_win = collections.defaultdict(lambda: {'off': [], 'cov': [], 'kb': [], 'drift': [], 'party': []})
    for path in logs:
        for pl in pulls(path, opt['me'], opt['zone'], own):
            if pl['job'] != '1E' or pl['len'] < opt['min'] or not pl['own']:
                continue
            print(f"\n===== {pl['T']}  {pl['len']:.0f} s  {own} x{len(pl['own'])}")
            first = pl['own'][0]
            for n, d in enumerate(pl['own']):
                iv = f"+{d - pl['own'][n - 1]:.1f} s since the last" if n else 'first'
                drift = d - first - 120.0 * round((d - first) / 120.0)
                kb = min(pl['kb'], key=lambda k: abs(k - d)) if pl['kb'] else None
                line = f"  #{n + 1} {clock(d)}  {iv:24s} drift {drift:+5.1f} s"
                if kb is not None and abs(kb - d) < 30:
                    line += f"   Kunai's Bane {kb - d:+.1f} s"
                    by_win[n]['kb'].append(kb - d)
                print(line)
                offs, covs = [], []
                for (name, src), times in sorted(pl['buffs'].items()):
                    near = [t for t in times if abs(t - d) < 45]
                    if not near:
                        print(f"       {name:16s} {src[:16]:16s} none within 45 s")
                        continue
                    t = min(near, key=lambda x: abs(x - d))
                    b_dur = RAID[name]
                    cov = max(0.0, min(d + dur, t + b_dur) - max(d, t))
                    their = t - times[0] - 120.0 * round((t - times[0]) / 120.0)
                    offs.append(t - d); covs.append(cov / b_dur)
                    by_win[n]['party'].append(their)
                    print(f"       {name:16s} {src[:16]:16s} {t - d:+5.1f} s   {own} covers {cov:4.1f} of its {b_dur} s   their own drift {their:+5.1f}")
                if offs:
                    by_win[n]['off'].append(statistics.median(offs)); by_win[n]['cov'].append(statistics.mean(covs))
                    by_win[n]['drift'].append(drift)
                if n:
                    def under(t0):
                        return sum(v for t, v in pl['party'] if t0 <= t < t0 + dur)
                    pressed, ready, onclock = under(d), under(pl['own'][n - 1] + 120.6), under(first + 120.5 * n)
                    best = max((under(d - x / 2), x / 2) for x in range(0, 31))
                    if pressed > 0:
                        print(f"       party damage under it {pressed / 1e6:5.2f}M; pressed when it came up ({d - pl['own'][n - 1] - 120:.1f} s earlier) {100 * (ready / pressed - 1):+.0f}%;"
                              f" on a 120.5 s clock from the first {100 * (onclock / pressed - 1):+.0f}%; best start ({best[1]:.1f} s earlier) {100 * (best[0] / pressed - 1):+.0f}%")
                        w = by_win[n].setdefault('dmg', [0.0, 0.0, 0.0, 0.0])
                        for k, v in enumerate((pressed, ready, onclock, best[0])):
                            w[k] += v
    if by_win:
        print(f"\n===== all pulls, by {own} number (window): your drift, the party's, and what {own} covers")
        print(f"  {'#':>2s} {'pulls':>5s}  {'time':>6s}  {'your drift':>10s}  {'party drift':>11s}  {'party buffs after yours (median)':>32s}  {'covered':>8s}  {'Kunai after':>11s}")
        for n in sorted(by_win):
            w = by_win[n]
            if not w['off']:
                continue
            print(f"  {n + 1:2d} {len(w['off']):5d}  {clock(120 * n):>6s}  {statistics.mean(w['drift']):+10.1f}  {statistics.mean(w['party']):+11.1f}"
                  f"  {statistics.median(w['off']):+10.1f} s ({min(w['off']):+.1f} to {max(w['off']):+.1f})        {100 * statistics.mean(w['cov']):6.0f}%"
                  f"  {statistics.mean(w['kb']) if w['kb'] else 0:+9.1f} s")
        print(f"\n  party damage inside {own} (its 5%), against the press as it was:")
        tot = [0.0, 0.0, 0.0, 0.0]
        for n in sorted(by_win):
            w = by_win[n].get('dmg')
            if not w or w[0] <= 0:
                continue
            for k in range(4):
                tot[k] += w[k]
            print(f"  {n + 1:2d}  as pressed {w[0] / 1e6:6.2f}M   when it came up {100 * (w[1] / w[0] - 1):+5.1f}%   120.5 s clock {100 * (w[2] / w[0] - 1):+5.1f}%   best start {100 * (w[3] / w[0] - 1):+5.1f}%")
        if tot[0] > 0:
            print(f"  all as pressed {tot[0] / 1e6:6.2f}M   when it came up {100 * (tot[1] / tot[0] - 1):+5.1f}%   120.5 s clock {100 * (tot[2] / tot[0] - 1):+5.1f}%   best start {100 * (tot[3] / tot[0] - 1):+5.1f}%")


if __name__ == '__main__':
    main()
