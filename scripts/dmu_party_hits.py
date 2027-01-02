#!/usr/bin/env python3
"""Every enemy hit on the party in a stretch of your pulls, with each player's HP after it and the mitigation that was up (2027-01-01).

  dmu_party_hits.py <ACT log> --from "YYYY-MM-DD HH:MM" [--a 375] [--b 450] [--me 10041112] [--low 40] [--who Name,Name]

User, 2027-01-01: "Is there a way to move some mits so the Mage and DNC don't end up with 10% hp at the beginning of P3?"
For each pull (by the log's combat flag) that reaches --a seconds: boss casts, and each enemy action that hit players
between --a and --b seconds: the damage as % of max HP and the HP left per player hit, the shield it took off where the
HP line shows one, and the party mitigation statuses up at that moment (on the player or on the boss). --low marks players
left under that HP %. --who limits the per-player columns. Your own actions (--me) are listed in between.
"""
import datetime as dt
import sys
from party_death_audit import JOBS, amount, effects, ts

MITS = {'Kerachole', 'Holosakos', 'Panhaima', 'Eukrasian Prognosis', 'Eukrasian Diagnosis', 'Haima', 'Physis II', 'Sacred Soil', 'Temperance', 'Divine Caress',
        'Divine Benison', 'Aquaveil', 'Plenary Indulgence', 'Liturgy of the Bell', 'Collective Unconscious', 'Neutral Sect', 'Shield Samba', 'Troubadour',
        'Tactician', 'Magick Barrier', 'Reprisal', 'Feint', 'Addle', 'Dismantle', 'Divine Veil', 'Passage of Arms', 'Shake It Off', 'Heart of Light',
        'Dark Missionary', 'Arms Length', 'Mantra', 'Nature\'s Minne', 'Zoe', 'Krasis', 'Expedient', 'Desperate Measures', 'Improvised Finish',
        'Radiant Aegis', 'Tempera Grassa', 'Tempera Coat', 'Eudaimonia', 'Galvanize', 'Intersection', 'Exaltation', 'Macrocosmos', 'the Spire',
        'Vulnerability Up', 'Magic Vulnerability Up', 'Weakness', 'Brink of Death', 'Damage Down'}


def main():
    a = sys.argv[1:]
    def opt(n, d):
        return a[a.index(n) + 1] if n in a else d
    me = opt('--me', '10041112').upper(); since = opt('--from', '')
    A = float(opt('--a', '375')); B = float(opt('--b', '450')); low = float(opt('--low', '40'))
    who = [w for w in opt('--who', '').split(',') if w]
    jobs = {}; names = {}; pulls = []; cur = None; status = {}
    for raw in open(a[0], 'rb'):
        k = raw[:3]
        if k not in (b'03|', b'20|', b'21|', b'22|', b'26|', b'30|', b'260', b'25|'):
            continue
        l = raw.decode('utf-8', 'replace').rstrip('\r\n').split('|')
        if l[0] == '03':
            jobs[l[2]] = l[4]; names[l[2]] = l[3]; continue
        if since and l[1][:16].replace('T', ' ') < since:
            continue
        t = ts(l[1])
        if l[0] == '260':
            if l[3] == '1' and cur is None:
                cur = {'t0': t, 'ev': []}; pulls.append(cur)
            elif l[3] == '0':
                cur = None
            continue
        if l[0] == '26':
            if l[3] in MITS:
                status.setdefault(l[7], {})[l[3]] = (t + dt.timedelta(seconds=float(l[4] or 0)), names.get(l[5], l[6])[:8])
            continue
        if l[0] == '30':
            status.get(l[7], {}).pop(l[3], None); continue
        if cur is None:
            continue
        x = (t - cur['t0']).total_seconds()
        if x < A - 1 or x > B:
            continue
        if l[0] == '20' and l[2].startswith('4'):
            cur['ev'].append((x, 'cast', l[3], l[5], l[8])); continue
        if l[0] == '25' and l[2].startswith('1'):
            cur['ev'].append((x, 'dead', l[3])); continue
        if l[0] in ('21', '22'):
            if l[2].startswith('4') and l[6].startswith('1'):
                dmg, _ = effects(l)
                try:
                    hp, mx, sh = int(l[24]), int(l[25]), 0
                except ValueError:
                    continue
                up = sorted(n for n, (e, _) in status.get(l[6], {}).items() if e > t)
                upb = sorted(n for n, (e, _) in status.get(l[2], {}).items() if e > t)
                cur['ev'].append((x, 'hit', l[5], l[7], dmg, hp, mx, up, upb, l[2]))
            elif l[2].upper() == me:
                if cur['ev'] and cur['ev'][-1][1] == 'me' and cur['ev'][-1][2] == l[5] and abs(cur['ev'][-1][0] - x) < 0.3:
                    continue
                cur['ev'].append((x, 'me', l[5], l[7]))
    for p in pulls:
        if not any(e[1] == 'hit' for e in p['ev']):
            continue
        print(f"===== pull {p['t0'].strftime('%m-%d %H:%M:%S')}")
        i = 0; ev = p['ev']
        while i < len(ev):
            e = ev[i]
            if e[1] == 'cast':
                print(f"   {int(e[0] // 60)}:{e[0] % 60:04.1f}  boss cast  {e[3]} ({e[4]} s) by {e[2]}")
            elif e[1] == 'dead':
                print(f"   {int(e[0] // 60)}:{e[0] % 60:04.1f}  DEAD  {e[2]}")
            elif e[1] == 'me':
                print(f"   {int(e[0] // 60)}:{e[0] % 60:04.1f}  YOU   {e[2]} -> {e[3]}")
            else:
                grp = [e]
                while i + 1 < len(ev) and ev[i + 1][1] == 'hit' and ev[i + 1][2] == e[2] and ev[i + 1][0] - e[0] < 0.25:
                    i += 1; grp.append(ev[i])
                parts = []; mits = set(); bm = set()
                for g in grp:
                    nm = g[3].split()[0]
                    if who and nm not in who:
                        continue
                    after = max(0, g[5] - g[4]); pct = 100.0 * after / g[6]
                    parts.append(f"{nm} {g[4] // 1000}k = -{100.0 * g[4] / g[6]:.0f}% -> {pct:.0f}%{'  <<<' if pct < low else ''} [{', '.join(g[7]) or 'nothing'}]")
                    mits |= set(g[7]); bm |= set(g[8])
                if parts:
                    # The debuffs on the actor that hit (often a helper, not the boss you target), on the same line: printed
                    # on a line of its own it was read against the wrong hit once the output was filtered (2027-01-02).
                    print(f"   {int(e[0] // 60)}:{e[0] % 60:04.1f}  HIT   {e[2]:22} (on its caster {e[9]}: {', '.join(sorted(bm)) or 'nothing'})  " + ", ".join(parts))
            i += 1


if __name__ == '__main__':
    main()
