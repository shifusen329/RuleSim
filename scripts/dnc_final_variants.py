#!/usr/bin/env python3
"""Dancer rule variants scored on the final 2-minute burst of each phase (2026-12-29).

  dnc_final_variants.py <log|all|dir> [--me HEX] [--seeds 20] [--rules DIR] [--out DIR] [--base NAME] name=spec [name=spec ...]

User, 2026-12-29: "run variations of the ruleset including the Simple Mode - Single Target to optimize on the final 2min
burst of each phase". Each variant is one `RuleSim run ... dnc --final` over the same pulls: spec is a `--set` list
(optEspritHold=80,optFeatherKeep=0), or `select:FILE.json` for another rule file in --rules (the Simple Mode port is
fixtures/dnc/DNC_Simple.json), or `-` for the file as it is; `+` joins both (select:DNC_Simple.json+x=1). The table is
each variant against --base (the first by default), in damage: the whole pull (personal + contributed), and for every
finished phase its last party raid window ("burst": 5 s before it opens to 25 s after) and from there to the phase's
end ("to end"). Variants are compared with each other, not with the logged player: the logged burst holds the
tincture and real crits, which the replay's damage per potency averages over the whole pull.
"""
import os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
DLL = os.path.join(HERE, '..', 'src', 'RuleSim', 'bin', 'Release', 'net10.0', 'RuleSim.dll')


def main():
    args = sys.argv[1:]
    def opt(name, default):
        if name in args:
            i = args.index(name); v = args[i + 1]; del args[i:i + 2]; return v
        return default
    me = opt('--me', ''); seeds = opt('--seeds', '20'); rules = opt('--rules', ''); out = opt('--out', ''); base = opt('--base', '')
    extra = opt('--extra', '')
    log = args[0]; variants = [a.split('=', 1) for a in args[1:]]
    rows = {}
    for name, spec in variants:
        cmd = ['dotnet', DLL, 'run', log, 'dnc', '--final', f'--seeds={seeds}']
        if me: cmd.append(f'--me={me}')
        if rules: cmd.append(f'--rules={rules}')
        if extra: cmd += extra.split()
        for part in spec.split('+'):
            if part.startswith('select:'): cmd.append('--select=' + part[7:])
            elif part not in ('-', ''): cmd.append('--set=' + part)
        text = subprocess.run(cmd, capture_output=True, text=True, cwd=os.path.dirname(DLL)).stdout
        if out:
            os.makedirs(out, exist_ok=True); open(os.path.join(out, name + '.txt'), 'w', encoding='utf-8').write(text)
        r = {}
        m = re.search(r'^ALL\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s+\S+\s+(\d+)\s+(\d+)\s+(\S+)%', text, re.M)
        if not m:
            print(name, 'FAILED:', text[-400:]); continue
        r['pulls'] = int(m.group(1)); r['pot'] = int(m.group(3)); r['contrib'] = int(m.group(5)); r['total_vs_logged'] = float(m.group(7))
        el = re.search(r'Esprit lost/10m (\d+)', text); r['esprit_lost'] = int(el.group(1)) if el else -1
        for f in re.finditer(r'FINAL (\S+)\s+(\d+) pulls\s+burst: rules\s+(\d+) logged\s+(\d+).*?personal\s+(\d+) /\s+\d+\s+contributed\s+(\d+) /.*?end: rules\s+(\d+) logged\s+(\d+)', text):
            r[f.group(1)] = dict(n=int(f.group(2)), burst=int(f.group(3)), pers=int(f.group(5)), contrib=int(f.group(6)), tail=int(f.group(7)))
        rows[name] = r
    if not rows: return
    base = base or variants[0][0]
    b = rows[base]
    phases = sorted({k for r in rows.values() for k in r if k.startswith('P')})
    pct = lambda x, y: f'{100 * (x / y - 1):+5.1f}%' if y else '   n/a'
    print(f"{rows[base]['pulls']} pulls; each variant against '{base}' (damage)")
    head = f"{'variant':26s} {'whole pull':>10s} {'pot/min':>8s} {'Esprit lost/10m':>15s}"
    for ph in phases: head += f"  {ph + ' burst':>9s} {'pers.':>6s} {'contr.':>6s} {'to end':>7s}"
    print(head)
    # whole pull: (1 + total_vs_logged) is total damage over the logged total, the same denominator for every variant
    for name, _ in variants:
        if name not in rows: continue
        r = rows[name]
        line = f"{name:26s} {pct(1 + r['total_vs_logged'] / 100, 1 + b['total_vs_logged'] / 100):>10s} {r['pot']:8d} {r['esprit_lost']:15d}"
        for ph in phases:
            if ph in r and ph in b:
                line += f"  {pct(r[ph]['burst'], b[ph]['burst']):>9s} {pct(r[ph]['pers'], b[ph]['pers']):>6s} {pct(r[ph]['contrib'], b[ph]['contrib']):>6s} {pct(r[ph]['tail'], b[ph]['tail']):>7s}"
            else: line += ' ' * 33
        print(line)
    print('final bursts scored: ' + ', '.join(f"{ph} {b[ph]['n']} pulls" for ph in phases if ph in b))


if __name__ == '__main__':
    main()
