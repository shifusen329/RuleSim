#!/usr/bin/env python3
"""Dancing Mad's Phase 2 end: Forsaken Kefka's HP, the transition or the enrage, and your burst around it (2026-11-28).

  dmu_p2_end.py <ACT log> [--since 20261118] [--me 10041112] [--types-from <ACT log>]

User, 2026-11-28 (RDM_ST.json): "optimize for burst at the end of P2 to avoid enrage while retaining cooldowns for P3 if
they're not needed". Per pull that reached Phase 2 (zone 0x553, combat windows from the 260 lines; the first Forsaken is
Phase 2's start): seconds from that Forsaken to
  - Phase 2's casts from the third Light of Judgment on (Trine, both Wings of Destruction, Ultimate Embrace #2, Aero III
    Assault, a fourth Light of Judgment = the enrage, Phase 3's Definition of Insanity);
  - Kefka's HP % at each of them, and when it reached 0 (from the 21/22/39 lines on the biggest Kefka actor);
  - your Embolden / Manafication (or any job's 2-minute buffs, by name) and the party's raid buffs after Forsaken.
"""
import argparse
import collections
import datetime as dt
import sys

CASTS = ('Light of Judgment', 'Trine', 'Wings of Destruction', 'Ultimate Embrace', 'Aero III Assault', 'Definition of Insanity')
MINE = ('Embolden', 'Manafication', 'Acceleration', 'Swiftcast', 'Fleche', 'Contre Sixte')
RAID = ('Embolden', 'Divination', 'Battle Litany', 'Brotherhood', 'Arcane Circle', 'Technical Finish', 'Searing Light',
        'Chain Stratagem', 'Starry Muse', 'Radiant Finale', 'Battle Voice', 'Dokumori', 'Mug')


def ts(s):
    return dt.datetime.fromisoformat(s[:26])


def pulls(path, since, me):
    zone, T, cur = None, None, None
    for raw in open(path, 'rb'):
        h = raw[:4]
        if h.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
            continue
        if zone != '553':
            continue
        if h == b'260|':
            l = raw.decode().split('|')
            if since and l[1][:10].replace('-', '') < since:
                continue
            if l[3] == '1' and T is None:
                T = ts(l[1])
                cur = {'T': T, 'casts': [], 'hp': [], 'mine': [], 'raid': [], 'kefka': {}}
            elif l[3] == '0' and T is not None:
                yield cur
                T = None
            continue
        if T is None:
            continue
        if h.startswith(b'20|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2][:1] == '4' and l[5] in CASTS + ('Forsaken',):
                r = (ts(l[1]) - T).total_seconds()
                if not any(c[1] == l[5] and r - c[0] < 3 for c in cur['casts'][-6:]):
                    cur['casts'].append((r, l[5]))
            continue
        if h.startswith(b'21|') or h.startswith(b'22|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) < 26:
                continue
            r = (ts(l[1]) - T).total_seconds()
            if l[2] == me and l[5] in MINE:
                if not cur['mine'] or cur['mine'][-1][1] != l[5] or r - cur['mine'][-1][0] > 1:
                    cur['mine'].append((r, l[5]))
            if l[2][:1] == '1' and l[5] in RAID:
                if not any(x[1] == l[5] and r - x[0] < 5 for x in cur['raid'][-10:]):
                    cur['raid'].append((r, l[5], l[3]))
            if l[7] == 'Kefka' and l[6][:1] == '4':
                try:
                    hp, mx = int(l[24]), int(l[25])
                except ValueError:
                    continue
                if mx > 10_000_000:
                    cur['hp'].append((r, hp, mx, l[6]))
                    if l[2][:1] == '1':
                        cur['kefka'][l[6]] = cur['kefka'].get(l[6], 0) + 1
    if T is not None:
        yield cur


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser()
    ap.add_argument('log')
    ap.add_argument('--since')
    ap.add_argument('--me', default='10041112')
    a = ap.parse_args()
    for p in pulls(a.log, a.since, a.me):
        f1 = next((t for t, n in p['casts'] if n == 'Forsaken'), None)
        if f1 is None:
            continue
        # Phase 2's Kefka: the actor the party hit most after Forsaken #1 (other Kefka actors are helpers at full HP).
        hp2 = [x for x in p['hp'] if x[0] >= f1]
        hits = collections.Counter(x[3] for x in hp2 if p['kefka'].get(x[3]))
        if not hits:
            continue
        boss = max(hits, key=lambda k: p['kefka'][k])
        hp2 = [x for x in hp2 if x[3] == boss]
        mx = hp2[0][2]

        def hp_at(t):
            prev = [x for x in hp2 if x[0] <= t]
            return 100.0 * prev[-1][1] / mx if prev else 100.0
        zero = next((x[0] - f1 for x in hp2 if x[1] <= mx * 0.0005), None)
        cnt = collections.Counter()
        marks = []
        for t, n in p['casts']:
            cnt[n] += 1
            if t < f1 or n == 'Forsaken':
                continue
            if n == 'Light of Judgment' and cnt[n] < 3:
                continue
            marks.append(f"{n} #{cnt[n]} +{t - f1:.1f} ({hp_at(t):.1f}%)")
        end = 'P3' if any(n == 'Definition of Insanity' for _, n in p['casts']) else (
            'ENRAGE' if cnt['Light of Judgment'] >= 4 else 'wipe')
        last = hp2[-1]
        print(f"== {p['T']:%Y-%m-%d %H:%M:%S}  {end:6}  Kefka 0% at {'+%.1f' % zero if zero is not None else '-'}  "
              f"last seen +{last[0] - f1:.1f} {100.0 * last[1] / mx:.1f}%")
        print('     ' + ' | '.join(marks))
        mine = [f"{n} +{t - f1:.1f}" for t, n in p['mine'] if t >= f1 - 5 and n in ('Embolden', 'Manafication')]
        raid = [f"{n} +{t - f1:.1f}" for t, n, w in p['raid'] if t >= f1 - 5]
        print(f"     yours: {', '.join(mine) or '-'}")
        print(f"     party: {', '.join(raid) or '-'}")


if __name__ == '__main__':
    main()
