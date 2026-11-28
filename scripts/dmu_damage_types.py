#!/usr/bin/env python3
"""Dancing Mad boss hits on the party: damage type, size, source, and the Feint / Addle / Reprisal on it (2026-11-28).

  dmu_damage_types.py <ACT log> [--since 20261005] [--pull N] [--min-players 1]

User, 2026-11-28: a Red Mage in the M2 slot ("fake melee", DMU_Mit_RDM.json): one Feint and two Addles instead of two
Feints and one Addle. Addle is 10% magic / 5% physical, Feint the reverse, so where the M2 Addle goes depends on each
hit's damage type. Per pull (zone 0x553; one pull per combat window from the 260 lines, or the whole log when it has
none, as the Oct 5 clear excerpt), each boss hit on players (21/22 lines from an enemy, grouped by name within 1 s):
  - when (s from the pull's first hit by a player), the ability and its source name (helpers cast most mechanics under
    the boss's name; Graven Image, Chaos, Exdeath and the rest have their own);
  - the damage type from the effect flags (byte 2, low nibble: 1 slashing, 2 piercing, 3 blunt = physical; 5 magic;
    6 darkness; the high nibble is the element), the players hit, the average and total damage;
  - auto-attacks (C252 Kefka and Chaos, C250 Exdeath) as "auto-attack";
  - which of Feint, Addle and Reprisal were on an actor of the source's name at that moment (26/30 lines on enemies; as
    in dmu_press_timeline.py, an actor of the same name counts, since a debuff on the boss covers its helpers' hits but not
    another enemy's, such as Graven Image's).
"""
import argparse
import collections
import datetime as dt
import sys

KIND = {1: 'phys', 2: 'phys', 3: 'phys', 4: 'phys', 5: 'magic', 6: 'dark'}
DEBUFFS = ('Feint', 'Addle', 'Reprisal', 'Dismantled')
# A hit on a player under an invulnerability is left out (it is meant for the invulnerability: Revolting Ruin III #2, Exdeath's
# Thunder III #3 and #5, each Maddening Orchestra's Chaotic Holy); every hit is capped at the player's max HP.
# The bosses' auto-attacks (Kefka and Chaos C252, Exdeath C250; logged as unknown_c252 / unknown_c250).
AUTOS = ('C252', 'C250')
INVULN = ('Hallowed Ground', 'Holmgang', 'Living Dead', 'Walking Dead', 'Undead Rebirth', 'Superbolide')


def ts(s):
    return dt.datetime.fromisoformat(s[:26])


# Damage type by action id, learned from logs whose flags carry it (the game's own); FFLogs-converted logs (convert.py) write
# the bare effect type ("3"), so their hits take the type their action had in an ACT log read first (--types-from).
TYPES = {}


def hits(l):
    """(damage, kind) of each damage effect in a 21/22 line."""
    out = []
    for k in range(8, 24, 2):
        f = l[k]
        if not f or f[-2:] not in ('03', '05', '06') and f not in ('3', '5', '6'):
            continue
        v = int(f, 16)
        raw = int(l[k + 1], 16) if l[k + 1] else 0
        # The damage field: the high two bytes, unless the 0x4000 flag says the value is big (third byte first).
        if raw & 0x4000:
            d = ((raw >> 16) & 0xFFFF) | ((raw & 0xFF) << 16)
        else:
            d = (raw >> 16) & 0xFFFF
        t = (v >> 16) & 0xF
        if t:
            kind = KIND.get(t, f'type{t}')
            TYPES.setdefault(l[4], kind)
        else:
            kind = TYPES.get(l[4], 'unknown')
        out.append((d, kind))
    return out


def pulls(path, since):
    zone, T, cur, names = None, None, None, {}
    have260 = False
    up = collections.defaultdict(dict)        # enemy id -> {status: expiry}
    for raw in open(path, 'rb'):
        h = raw[:4]
        if h.startswith(b'01|'):
            zone = raw.split(b'|')[2].decode()
            continue
        if h.startswith(b'03|'):
            l = raw.decode('utf-8', 'replace').split('|')
            names[l[2]] = l[3]
            continue
        if zone != '553':
            continue
        if h == b'260|':
            have260 = True
            l = raw.decode().split('|')
            if since and l[1][:10].replace('-', '') < since:
                continue
            if l[3] == '1' and cur is None:
                cur = {'T': None, 'groups': [], 'casts': [], 'player_hits': collections.defaultdict(list)}
            elif l[3] == '0' and cur is not None:
                if cur['T']:
                    yield cur
                cur = None
            continue
        if h.startswith(b'26|') or h.startswith(b'30|'):
            l = raw.decode('utf-8', 'replace').split('|')
            if len(l) > 8 and (l[3] in DEBUFFS and l[7][:1] == '4' or l[3] in INVULN and l[7][:1] == '1'):
                if h.startswith(b'26|'):
                    try:
                        up[l[7]][l[3]] = ts(l[1]) + dt.timedelta(seconds=float(l[4]))
                    except ValueError:
                        pass
                else:
                    up[l[7]].pop(l[3], None)
            continue
        if h.startswith(b'20|') and cur is not None and cur['T'] is not None:
            l = raw.decode('utf-8', 'replace').split('|')
            if l[2][:1] == '4' and l[5] and not l[5].startswith('unknown'):
                r = (ts(l[1]) - cur['T']).total_seconds()
                c = cur['casts']
                # One cast per name per burst: helpers cast most mechanics in parallel under one name (2 s, as the timeline).
                if not any(x[1] == l[5] and r - x[0] <= 2 for x in c[-12:]):
                    try:
                        c.append((r, l[5], l[3], float(l[8])))
                    except ValueError:
                        c.append((r, l[5], l[3], 0.0))
            continue
        if not (h.startswith(b'21|') or h.startswith(b'22|')):
            continue
        l = raw.decode('utf-8', 'replace').split('|')
        if len(l) < 26:
            continue
        if not have260 and cur is None:
            if since and l[1][:10].replace('-', '') < since:
                continue
            cur = {'T': None, 'groups': [], 'casts': [], 'player_hits': collections.defaultdict(list)}
        if cur is None:
            continue
        now = ts(l[1])
        if cur['T'] is None:
            if l[2][:1] == '1' and l[6][:1] == '4':
                cur['T'] = now
            continue
        if l[2][:1] == '1' and l[6][:1] == '4':
            # When the party was hitting each enemy name (a debuff needs it targetable).
            ph = cur['player_hits'][l[7]]
            r = (now - cur['T']).total_seconds()
            if not ph or r - ph[-1] >= 0.5:
                ph.append(r)
            continue
        if l[4] in AUTOS:
            l[5] = 'auto-attack'
        if l[2][:1] != '4' or l[6][:1] != '1' or not l[5] or l[5].startswith('unknown'):
            continue
        if any(e > now for s, e in up[l[6]].items() if s in INVULN):
            continue
        try:
            cap = int(l[25]) or 10 ** 9
        except ValueError:
            cap = 10 ** 9
        hs = [(min(d, cap), k) for d, k in hits(l) if d > 0]
        if not hs:
            continue
        r = (now - cur['T']).total_seconds()
        g = next((g for g in reversed(cur['groups'][-12:]) if g['name'] == l[5] and g['src'] == l[3] and r - g['t'] <= 1.0), None)
        if g is None:
            on = set()
            for actor in [a for a, n in names.items() if n == l[3] and a[:1] == '4'] or [l[2]]:
                on |= {s for s, e in up[actor].items() if e > now}
            g = {'t': r, 'name': l[5], 'src': l[3], 'players': set(), 'dmg': 0, 'kinds': collections.Counter(), 'on': on,
                 'dmgk': collections.Counter()}
            cur['groups'].append(g)
        g['players'].add(l[6])
        for d, k in hs:
            g['dmg'] += d
            g['kinds'][k] += 1
            g['dmgk'][k] += d
    if cur is not None and cur['T']:
        yield cur


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser()
    ap.add_argument('log')
    ap.add_argument('--since')
    ap.add_argument('--pull', type=int)
    ap.add_argument('--min-players', type=int, default=1)
    ap.add_argument('--types-from', help='an ACT log to learn each action damage type from first (for converted logs)')
    a = ap.parse_args()
    if a.types_from:
        for _ in pulls(a.types_from, None):
            pass
    for i, p in enumerate(pulls(a.log, a.since), 1):
        if a.pull and i != a.pull:
            continue
        print(f"== pull {i} {p['T']:%Y-%m-%d %H:%M:%S}")
        for g in p['groups']:
            n = len(g['players'])
            if n < a.min_players:
                continue
            kind = '/'.join(f"{k}" for k, _ in g['kinds'].most_common())
            on = ', '.join(sorted(g['on'])) or '-'
            print(f"  {int(g['t'] // 60)}:{g['t'] % 60:04.1f}  {g['name'][:30]:30} ({g['src'][:14]:14}) {kind:10} on {n}  "
                  f"avg {g['dmg'] // max(1, sum(g['kinds'].values())) // 1000:4}k  total {g['dmg'] // 1000:5}k  [{on}]")


if __name__ == '__main__':
    main()
