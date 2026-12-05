#!/usr/bin/env python3
"""A tank's clipped GCDs in Dancing Mad, and the oGCDs that clipped them (2026-12-04).

  tank_gcd_clips.py <ACT log> [--from "2026-12-04 14:00"] [--to ...] [--me 10041112] [--job GNB] [--min 0.10] [--quiet]

User, 2026-12-04: "audit the recent pulls as GNB MT, address clipping and mits". Per pull (zone 553, combat windows from the
260 lines) where the player (the log's own, or --me) is on --job: every GCD-to-GCD gap that ran longer than the player's
recast (the most common gap that day, to 0.01 s) by --min or more, up to 2.5 s over (longer is downtime or a held GCD and
is listed separately). For each: when (pull time and the latest boss cast), the two GCDs, how much was lost, and every
oGCD pressed in the gap with its time after the first GCD. An oGCD is "plan" (the DMU mitigation plan's actions),
"rotation" or "manual" (Provoke, Shirk, Trajectory...). An oGCD's animation lock is ~0.6 s, so two fit in a 2.5 s GCD only
when the first goes within ~1.2 s of the GCD and a third never does; a weave that starts later than recast - 0.65 s clips.
Summary: GCDs, clips and seconds lost per pull; clips by the oGCDs in them and by the boss cast they came at.
"""
import argparse
import collections
import datetime as dt
import statistics

JOBS = {'PLD': 0x13, 'WAR': 0x15, 'DRK': 0x20, 'GNB': 0x25}
GCD = {
    'GNB': {'Keen Edge', 'Brutal Shell', 'Solid Barrel', 'Burst Strike', 'Gnashing Fang', 'Savage Claw', 'Wicked Talon',
            'Sonic Break', 'Double Down', 'Lightning Shot', 'Demon Slice', 'Demon Slaughter', 'Fated Circle',
            'Reign of Beasts', 'Noble Blood', 'Lion Heart'},
    'PLD': {'Fast Blade', 'Riot Blade', 'Royal Authority', 'Atonement', 'Supplication', 'Sepulchre', 'Holy Spirit',
            'Goring Blade', 'Confiteor', 'Blade of Faith', 'Blade of Truth', 'Blade of Valor', 'Total Eclipse',
            'Prominence', 'Holy Circle', 'Shield Lob', 'Clemency'},
    'WAR': {'Heavy Swing', 'Maim', "Storm's Path", "Storm's Eye", 'Fell Cleave', 'Inner Chaos', 'Primal Rend',
            'Primal Ruination', 'Overpower', 'Mythril Tempest', 'Decimate', 'Chaotic Cyclone', 'Tomahawk'},
    'DRK': {'Hard Slash', 'Syphon Strike', 'Souleater', 'Bloodspiller', 'Scarlet Delirium', 'Comeuppance', 'Torcleaver',
            'Disesteem', 'Unleash', 'Stalwart Soul', 'Quietus', 'Impalement', 'Unmend'},
}
PLAN = {'Rampart', 'Camouflage', 'Nebula', 'Great Nebula', 'Heart of Stone', 'Heart of Corundum', 'Aurora', 'Reprisal',
        'Heart of Light', 'Superbolide', 'Royal Guard', 'Release Royal Guard', 'Sprint', 'Sentinel', 'Guardian', 'Bulwark',
        'Sheltron', 'Holy Sheltron', 'Intervention', 'Divine Veil', 'Hallowed Ground', 'Passage of Arms', 'Iron Will',
        'Release Iron Will', 'Vengeance', 'Damnation', 'Thrill of Battle', 'Raw Intuition', 'Bloodwhetting', 'Nascent Flash',
        'Shake It Off', 'Holmgang', 'Defiance', 'Release Defiance'}
MANUAL = {'Provoke', 'Shirk', 'Trajectory', "Arm's Length", 'Interject', 'Low Blow', 'Cover', 'Intervene', 'Onslaught',
          'Equilibrium', 'Shadowstride', 'Limit Break'}


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def kind(a):
    return 'plan' if a in PLAN else 'manual' if a in MANUAL or 'Gemdraught' in a or 'Tincture' in a else 'rotation'


def pulls(path, t_from, t_to, me_arg, job):
    zone, T, cur, me, myjob = None, None, None, me_arg, None
    for raw in open(path, 'rb'):
        p = raw[:4]
        if p.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
            continue
        if p.startswith(b'02|') and not me_arg:
            me = raw.decode('utf-8', 'replace').split('|')[2]
            continue
        if p.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 4 and l[2] == me:
                try:
                    myjob = int(l[4], 16)
                except ValueError:
                    pass
            continue
        if zone != '553':
            continue
        if p == b'260|':
            l = raw.decode().split('|')
            t = ts(l[1])
            if l[3] == '1' and T is None:
                if (t_from and t < t_from) or (t_to and t >= t_to) or myjob != JOBS[job]:
                    continue
                T = t
                cur = {'T': T, 'acts': [], 'casts': [], 'n': collections.Counter()}
            elif l[3] == '0' and T is not None:
                cur['len'] = (t - T).total_seconds()
                yield cur
                T = None
            continue
        if T is None:
            continue
        if p.startswith(b'20|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2][:1] == '4':
                r = (ts(l[1]) - T).total_seconds()
                if not cur['casts'] or cur['casts'][-1][1] != l[5] or r - cur['casts'][-1][0] > 2:
                    cur['n'][l[5]] += 1
                    cur['casts'].append((r, l[5], cur['n'][l[5]]))
        elif p.startswith(b'21|') or p.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2] == me and l[5].lower() != 'attack':
                r = (ts(l[1]) - T).total_seconds()
                a = cur['acts']
                if not a or a[-1][1] != l[5] or r - a[-1][0] > 0.3:
                    a.append((r, l[5]))
    if T is not None:
        cur['len'] = (cur['acts'][-1][0] if cur['acts'] else 0)
        yield cur


def anchor(casts, r):
    last = None
    for c in casts:
        if c[0] > r:
            break
        last = c
    return f'{last[1]} #{last[2]} {r - last[0]:+.1f}' if last else 'pull'


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('log')
    ap.add_argument('--from', dest='t_from')
    ap.add_argument('--to', dest='t_to')
    ap.add_argument('--me')
    ap.add_argument('--job', default='GNB')
    ap.add_argument('--min', type=float, default=0.10)
    ap.add_argument('--quiet', action='store_true')
    a = ap.parse_args()
    t_from = dt.datetime.fromisoformat(a.t_from) if a.t_from else None
    t_to = dt.datetime.fromisoformat(a.t_to) if a.t_to else None
    gcds = GCD[a.job]
    all_pulls = list(pulls(a.log, t_from, t_to, a.me, a.job))
    gaps = []
    for c in all_pulls:
        g = [x for x in c['acts'] if x[1] in gcds]
        gaps += [round(g[i + 1][0] - g[i][0], 2) for i in range(len(g) - 1)]
    if not gaps:
        print('no pulls')
        return
    recast = statistics.mode(gaps)
    print(f'{len(all_pulls)} pulls; recast {recast:.2f} s (the most common GCD gap; {gaps.count(recast)} of {len(gaps)})')
    by_cause, by_anchor = collections.defaultdict(list), collections.defaultdict(list)
    tot_g = tot_c = 0
    tot_lost = 0.0
    for c in all_pulls:
        acts = c['acts']
        gi = [i for i, x in enumerate(acts) if x[1] in gcds]
        clips, holds = [], []
        for k in range(len(gi) - 1):
            i, j = gi[k], gi[k + 1]
            gap = acts[j][0] - acts[i][0]
            over = gap - recast
            og = [(acts[m][0] - acts[i][0], acts[m][1]) for m in range(i + 1, j)]
            if over >= a.min and over <= 2.5:
                clips.append((acts[i][0], acts[i][1], acts[j][1], over, og))
            elif over > 2.5:
                holds.append((acts[i][0], gap, og))
        lost = sum(x[3] for x in clips)
        tot_g += len(gi)
        tot_c += len(clips)
        tot_lost += lost
        print(f"== {c['T']:%m-%d %H:%M:%S}  {c['len']:.0f} s  {len(gi)} GCDs  {len(clips)} clipped, {lost:.1f} s lost"
              f"  ({len(holds)} gaps over {recast + 2.5:.1f} s: downtime or held)")
        for r, g1, g2, over, og in clips:
            names = tuple(n for _, n in og)
            key = ' + '.join(names) or '(no oGCD: late press)'
            by_cause[key].append(over)
            an = anchor(c['casts'], r)
            by_anchor[an.rsplit(' ', 1)[0]].append(over)
            if not a.quiet:
                ogs = ', '.join(f'{n} [{kind(n)}] +{d:.2f}' for d, n in og) or '-'
                print(f"   {int(r // 60)}:{r % 60:04.1f}  {an:34}  {g1} -> {g2}  +{over:.2f} s   {ogs}")
    print(f'\n==== total: {tot_g} GCDs, {tot_c} clipped ({100 * tot_c / max(tot_g, 1):.1f}%), {tot_lost:.1f} s lost ====')
    print('\n==== by the oGCDs in the gap (count, seconds lost, median) ====')
    for k, v in sorted(by_cause.items(), key=lambda kv: -sum(kv[1])):
        tags = '/'.join(sorted({kind(n) for n in k.split(' + ')})) if not k.startswith('(') else '-'
        print(f'   {len(v):3}  {sum(v):5.1f} s  {statistics.median(v):.2f}  [{tags}]  {k}')
    print('\n==== by the boss cast before it ====')
    for k, v in sorted(by_anchor.items(), key=lambda kv: -sum(kv[1]))[:25]:
        print(f'   {len(v):3}  {sum(v):5.1f} s  {k}')


if __name__ == '__main__':
    main()
