#!/usr/bin/env python3
"""The Dancing Mad gauge hold through every job's replay: the rule files with the hold off, then on (2026-12-29).

  retain_ab.py [--me HEX] [--rules DIR] [--jobs dnc,nin,...] [--out DIR]

User, 2026-12-29: "run the new rulesets with the gauge hold options through the sim". For each job that has a replay
(Dancer, Ninja, Samurai, Gunbreaker, Red Mage, White Mage, Astrologian, Sage; Reaper, Warrior and Paladin have none) the
user's Dancing Mad pulls are replayed twice with RETAIN_REPORT=1: --set=optRetainP1Hp=0,optRetainFloor=0, then the
file as it is. The table is per replay: seconds inside the hold (Phase 1 under 15%; a target at 0.1% after it), the
rules' potency in those seconds, in the 30 s after the next target is up (where what was kept gets spent), over the
whole pull, and outside the hold (the whole pull less what went into a boss that needed no more); then what was pressed inside the hold with it on. Logs: the ACT folder (RR_LOGS to override).
"""
import os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
BIN = os.path.join(HERE, '..', 'src', 'RuleSim', 'bin', 'Release', 'net10.0')
LOGS = os.environ.get('RR_LOGS') or os.path.join(os.environ['APPDATA'], 'Advanced Combat Tracker', 'FFXIVLogs')
OFF = 'optRetainP1Hp=0,optRetainFloor=0'
# job -> list of (args before --me, extra --set for both runs)
JOBS = {
    'DNC': [(['run', 'all', 'dnc', '--from=20261201', '--seeds=5'], 'optFlourishHoldBeforeTech=10')],
    'NIN': [(['run', 'all', 'nin', '--from=20261201'], '')],
    'GNB': [(['run', 'all', 'gnb', '--from=20261101'], '')],
    'RDM': [(['run', 'all', 'rdm', '--from=20261101', '--seeds=3'], '')],
    'SAM': [(['run', f, 'sam'], '') for f in ('Network_30307_20261202.log', 'Network_30307_20261210.log', 'Network_30307_20261224.log')],
    'WHM': [(['run', f, 'whm', '--job=whm'], '') for f in ('Network_30307_20261202.log', 'Network_30307_20261210.log', 'Network_30307_20261215.log', 'Network_30307_20261224.log')],
    'AST': [(['run', f, 'ast', '--job=ast'], '') for f in ('Network_30307_20261215.log', 'Network_30307_20261221.log')],
    'SGE': [(['run', f, 'sge'], '') for f in ('Network_30307_20261215.log', 'Network_30307_20261221.log', 'Network_30307_20261224.log')],
}
PAT = re.compile(r'RETAIN (\w+): (\d+) replays; per replay: Phase 1 under 15% ([\d.]+) s, potency in it (\d+), in the next 30 s with a target (\d+); '
                 r'at 0\.1% after Phase 1 ([\d.]+) s, potency in it (\d+), in the next 30 s with a target (\d+); whole pull (\d+)')


def run(job, off, me, rules, out):
    tot = [0.0] * 8; n = 0; pressed = {}
    for base, extra in JOBS[job]:
        args = list(base)
        if base[1].endswith('.log'): args[1] = os.path.join(LOGS, base[1])
        sets = ','.join(x for x in (extra, OFF if off else '') if x)
        cmd = ['dotnet', 'RuleSim.dll'] + args + [f'--me={me}'] + ([f'--rules={rules}'] if rules else []) + ([f'--set={sets}'] if sets else [])
        text = subprocess.run(cmd, capture_output=True, text=True, cwd=BIN, env=dict(os.environ, RETAIN_REPORT='1')).stdout
        if out:
            os.makedirs(out, exist_ok=True)
            open(os.path.join(out, f"{job}_{'off' if off else 'on'}_{os.path.basename(base[1])}.txt"), 'w', encoding='utf-8').write(text)
        m = PAT.search(text)
        if not m or m.group(1) != job: continue
        k = int(m.group(2)); n += k
        for i in range(7): tot[i] += float(m.group(3 + i)) * k
        pm = re.search(r'RETAIN ' + job + r' pressed inside the hold, per replay: (.*)', text)
        if pm:
            for part in pm.group(1).split(', '):
                name, _, v = part.rpartition(' ')
                if name: pressed[name] = pressed.get(name, 0) + float(v) * k
    return n, [x / max(n, 1) for x in tot], {a: v / max(n, 1) for a, v in pressed.items()}


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    me = opt('--me', '10041112'); rules = opt('--rules', ''); out = opt('--out', '')
    jobs = [j.upper() for j in opt('--jobs', ','.join(JOBS)).split(',')]
    print(f"{'job':4s} {'replays':>7s} | {'P1 <15%':>8s} {'potency in it':>21s} {'next 30 s':>19s} | {'at 0.1%':>8s} {'potency in it':>21s} {'next 30 s':>19s} | {'whole pull':>20s} | {'outside the hold':>20s}")
    print(f"{'':4s} {'':>7s} | {'(s)':>8s} {'off -> on':>21s} {'off -> on':>19s} | {'(s)':>8s} {'off -> on':>21s} {'off -> on':>19s} | {'off -> on':>20s} | {'off -> on':>20s}")
    notes = []
    for job in jobs:
        n0, a, _ = run(job, True, me, rules, out)
        n1, b, pressed = run(job, False, me, rules, out)
        if not n1:
            print(f'{job:4s} no pulls'); continue
        pc = lambda x, y: f'({100 * (y / x - 1):+.1f}%)' if x else ''
        print(f"{job:4s} {n1:7d} | {b[0]:8.1f} {a[1]:8.0f} -> {b[1]:6.0f} {'':3s} {a[2]:7.0f} -> {b[2]:6.0f} {'':1s} | {b[3]:8.1f} {a[4]:8.0f} -> {b[4]:6.0f} {'':3s} {a[5]:7.0f} -> {b[5]:6.0f} {'':1s} | {a[6]:8.0f} -> {b[6]:7.0f} {pc(a[6], b[6])} | {a[6] - a[1] - a[4]:8.0f} -> {b[6] - b[1] - b[4]:7.0f} {pc(a[6] - a[1] - a[4], b[6] - b[1] - b[4])}")
        notes.append(f"{job} pressed inside the hold with it on, per replay: " + ', '.join(f'{k} {v:.2f}' for k, v in sorted(pressed.items(), key=lambda kv: -kv[1])[:12]))
    print()
    for x in notes: print(x)


if __name__ == '__main__':
    main()
