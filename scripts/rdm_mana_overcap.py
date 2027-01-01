#!/usr/bin/env python3
"""Red Mage mana lost to the 100 cap, from the gauge lines of your own ACT log (2026-12-31).

  rdm_mana_overcap.py <ACT log> [--me 10041112] [--from "YYYY-MM-DD HH:MM"] [--to "..."] [--min 60] [--list] [--bursts]

User, 2026-12-31: "address the RDM mana overcapping." ACT writes a gauge line (31) for the local player only: for Red Mage
its first field holds white mana (bits 16-23) and black mana (bits 24-31), over the job id 23 in the low byte. Every spell of yours that gives mana is checked
against the gauge it resolved on: what would take a colour over 100 is lost. Pulls follow the log's combat flag (line
260: from the game entering combat to leaving it); a log without those lines is split where you press nothing for 25 s and
the gauge is empty again (a phase transition keeps the gauge, so it stays one pull). --bursts prints a line for each
Embolden: the gauge at its Manafication, the paid combos started in the 60 s before it, and the mana lost in its 25 s. Per pull: mana lost by colour,
the spells it was lost on, where in the pull (seconds since the pull's first spell, and since / until your Embolden and
Manafication), and how long either colour sat at 90 or more. --list prints every
losing cast. The nominal gains are used (an unbalanced gauge gives less, so a loss there is slightly overstated).
"""
import collections
import datetime as dt
import sys

GAIN = {'Jolt III': (2, 2), 'Jolt II': (2, 2), 'Verthunder III': (0, 6), 'Veraero III': (6, 0), 'Verfire': (0, 5), 'Verstone': (5, 0),
        'Verthunder II': (0, 7), 'Veraero II': (7, 0), 'Impact': (3, 3), 'Grand Impact': (3, 3), 'Verflare': (0, 11), 'Verholy': (11, 0),
        'Scorch': (4, 4), 'Resolution': (4, 4)}
MELEE = {'Enchanted Riposte', 'Enchanted Zwerchhau', 'Enchanted Redoublement', 'Enchanted Reprise', 'Enchanted Moulinet',
         'Enchanted Moulinet Deux', 'Enchanted Moulinet Trois'}


def ts(s):
    return dt.datetime.fromisoformat(s[:23])


def read_pulls(path, me='10041112', lo=None, hi=None):
    """Your presses ('a', name) and gauge lines ('g', white, black) of one log, as a list of pulls (lists of events)."""
    ev = []; flags = []
    with open(path, 'rb') as f:
        for raw in f:
            h = raw[:3]
            if raw[:4] == b'260|':
                r = raw.decode('utf-8', 'replace').split('|')
                t = ts(r[1])
                if not (lo and t < lo or hi and t > hi):
                    flags.append((t, r[3] == '1'))
                continue
            if h not in (b'21|', b'22|', b'31|'):
                continue
            r = raw.decode('utf-8', 'replace').split('|')
            if r[2] != me:
                continue
            t = ts(r[1])
            if lo and t < lo or hi and t > hi:
                continue
            if h == b'31|':
                v = int(r[3], 16)
                if v & 0xFF != 0x23:
                    continue
                ev.append((t, 'g', (v >> 16) & 0xFF, (v >> 24) & 0xFF))
            else:
                ev.append((t, 'a', r[5], None))
    ev.sort(key=lambda e: (e[0], 0 if e[1] == 'a' else 1))
    pulls = []; cur = []; last = None; seen = set(); gauge = 0
    spans = []; start = None
    for t, fighting in flags:
        if fighting and start is None:
            start = t
        elif not fighting and start is not None:
            spans.append((start, t)); start = None
    if start is not None:
        spans.append((start, dt.datetime.max))
    if spans:
        # By the combat flag: 20 s before it (the countdown's presses) to 3 s after.
        k = 0; cur = None
        for e in ev:
            if e[1] == 'a':
                if (e[0], e[2]) in seen:
                    continue
                seen.add((e[0], e[2]))
            while k < len(spans) and spans[k][1] != dt.datetime.max and e[0] > spans[k][1] + dt.timedelta(seconds=3):
                k += 1; cur = None
            if k == len(spans):
                break
            if e[0] >= spans[k][0] - dt.timedelta(seconds=20):
                if cur is None:
                    cur = []; pulls.append(cur)
                cur.append(e)
        cur = []
    else:
        for e in ev:
            if e[1] == 'a':
                if (e[0], e[2]) in seen:
                    continue
                seen.add((e[0], e[2]))
                if last is not None and (e[0] - last).total_seconds() > 25 and gauge <= 10:
                    pulls.append(cur); cur = []
                last = e[0]
            else:
                gauge = max(e[2], e[3])
            cur.append(e)
    if cur:
        pulls.append(cur)
    return pulls


def main():
    a = sys.argv[1:]
    def opt(n, d):
        return a[a.index(n) + 1] if n in a else d
    me = opt('--me', '10041112'); lo = opt('--from', ''); hi = opt('--to', ''); minimum = float(opt('--min', '60'))
    lo = dt.datetime.fromisoformat(lo) if lo else None; hi = dt.datetime.fromisoformat(hi) if hi else None
    pulls = read_pulls(a[0], me, lo, hi)
    tot = collections.Counter(); totw = totb = 0; secs = 0.0; by_min = collections.Counter(); reach = collections.Counter(); n = 0; high = 0.0
    for p in pulls:
        acts = [e for e in p if e[1] == 'a']
        if len(acts) < 10 or not any(e[2] in GAIN for e in acts):
            continue
        t0 = next(e[0] for e in acts if e[2] in GAIN); dur = (acts[-1][0] - t0).total_seconds()
        if dur < minimum:
            continue
        emb = [(e[0] - t0).total_seconds() for e in acts if e[2] == 'Embolden']
        mana = [(e[0] - t0).total_seconds() for e in acts if e[2] == 'Manafication']
        w = b = 0; lw = lb = 0; rows = []; hi_s = 0.0; prev = None
        for e in p:
            x = (e[0] - t0).total_seconds()
            if prev is not None and max(w, b) >= 90:
                hi_s += min(x - prev, 5.0)
            prev = x
            if e[1] == 'g':
                w, b = e[2], e[3]
            elif e[2] in GAIN:
                gw, gb = GAIN[e[2]]
                ow = max(0, w + gw - 100); ob = max(0, b + gb - 100)
                if ow or ob:
                    lw += ow; lb += ob
                    ne = min((y - x for y in emb if y >= x), default=None); pe = min((x - y for y in emb if y <= x), default=None)
                    nm = min((y - x for y in mana if y >= x), default=None)
                    rows.append((x, e[2], w, b, ow, ob, pe, ne, nm))
                    tot[e[2]] += ow + ob; by_min[int(x // 30)] += ow + ob
        n += 1; totw += lw; totb += lb; secs += dur; high += hi_s
        for k in range(int(dur // 30) + 1):
            reach[k] += 1
        print(f"{t0.strftime('%m-%d %H:%M:%S')}  {dur:5.0f} s  lost white {lw:3d} black {lb:3d}  ({(lw + lb) / max(1, dur) * 60:4.1f} a minute)  at 90+ for {hi_s:4.0f} s"
              + ("   " + ", ".join(f"{int(x // 60)}:{x % 60:04.1f} {nm} {w}/{b}" for x, nm, w, b, *_ in rows[:8]) + (" ..." if len(rows) > 8 else "") if rows else ""))
        if '--bursts' in a:
            # One line an Embolden: its Manafication's gauge, the paid combos started in the 60 s before it, the loss in 25 s.
            w = b = 0; state = []
            for e in p:
                if e[1] == 'g':
                    w, b = e[2], e[3]
                else:
                    state.append(((e[0] - t0).total_seconds(), e[2], w, b))
            for E in emb:
                m = [s for s in state if s[1] == 'Manafication' and abs(s[0] - E) < 25]
                m = min(m, key=lambda s: abs(s[0] - E)) if m else None
                first = m[0] if m else E
                # A combo opened under Manafication's Magicked Swordplay is free: the Riposte right after the press.
                paid = [s for s in state if s[1] == 'Enchanted Riposte' and E - 60 <= s[0] < first]
                lost = sum(r[4] + r[5] for r in rows if E - 8 <= r[0] <= E + 25)
                fins = sum(1 for s in state if s[1] in ('Verholy', 'Verflare', 'Scorch', 'Resolution') and E <= s[0] <= E + 20)
                print(f"      burst {int(E // 60)}:{E % 60:04.1f}  Manafication " + (f"{m[0] - E:+5.1f} s on {m[2]:3d}/{m[3]:3d}" if m else "  none           ")
                      + f"  paid combos in the 60 s before: {len(paid)}" + (" (" + ", ".join(f"{s[0] - E:+.0f} s on {s[2]}/{s[3]}" for s in paid) + ")" if paid else "")
                      + f"  finishers inside Embolden: {fins}  mana lost: {lost}")
        if '--list' in a:
            for x, nm, w, b, ow, ob, pe, ne, nmn in rows:
                f1 = lambda v: '   -' if v is None else f"{v:4.0f}"
                print(f"      {int(x // 60)}:{x % 60:04.1f}  {nm:15} gauge {w:3d}/{b:3d}  lost {ow}/{ob}   Embolden {f1(pe)} s ago, next in {f1(ne)} s; Manafication in {f1(nmn)} s")
    if n:
        print(f"\n{n} pulls, {secs / 60:.0f} min: lost white {totw}, black {totb} = {(totw + totb) / secs * 60:.1f} mana a minute ({(totw + totb) / n:.0f} a pull); a colour at 90+ for {high / secs * 100:.0f}% of the time")
        print("lost on: " + ", ".join(f"{k} {v}" for k, v in tot.most_common()))
        print("lost by time of the pull, a pull that reached it: " + ", ".join(f"{k // 2}:{k % 2 * 30:02d} {v / reach[k]:.1f} ({reach[k]})" for k, v in sorted(by_min.items())))


if __name__ == '__main__':
    main()
