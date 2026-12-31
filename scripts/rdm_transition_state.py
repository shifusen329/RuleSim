#!/usr/bin/env python3
"""Red Mage: the gauge after each break in the fight, and what the next burst started on (2026-12-31).

  rdm_transition_state.py <ACT log> [<ACT log> ...]      (your own logs: the gauge line is written for the local player)

User, 2026-12-31: "address the RDM mana overcapping." For every pull of 215 s or more, each gap of 9 s or more between your
attacks (a phase change, a death) that has an Embolden within 60 s after it: when you were back, the gauge then, how long
until Embolden, how many paid combos you started before it, and the gauge at that burst's Manafication. This is where the
mana was lost in Dancing Mad: back at 3:29 on about 55|55 with Embolden 34 s away, and at 7:08 on about 28|30 with Embolden
56 s away, no combo, Manafication on about 90|90, and its free combo's finishers over the cap.
"""
import datetime as dt, sys, collections
ME = '10041112'
GAIN={'Jolt III','Verthunder III','Veraero III','Verfire','Verstone','Grand Impact','Verflare','Verholy','Scorch','Resolution'}
for f in sys.argv[1:]:
    ev=[]; 
    for raw in open(f,'rb'):
        h=raw[:3]
        if h not in (b'21|',b'22|',b'31|'): continue
        r=raw.decode('utf-8','replace').split('|')
        if r[2]!=ME: continue
        t=dt.datetime.fromisoformat(r[1][:23])
        if h==b'31|':
            v=int(r[3],16)
            if v&0xFF!=0x23: continue
            ev.append((t,'g',(v>>16)&0xFF,(v>>24)&0xFF))
        else: ev.append((t,'a',r[5],r[7]))
    ev.sort(key=lambda e:(e[0],0 if e[1]=='a' else 1))
    pulls=[]; cur=[]; last=None; seen=set(); gauge=0
    for e in ev:
        if e[1]=='a':
            if (e[0],e[2]) in seen: continue
            seen.add((e[0],e[2]))
            if last is not None and (e[0]-last).total_seconds()>25 and gauge<=10: pulls.append(cur); cur=[]
            last=e[0]
        else: gauge=max(e[2],e[3])
        cur.append(e)
    if cur: pulls.append(cur)
    for p in pulls:
        acts=[e for e in p if e[1]=='a']
        if len(acts)<10 or not any(e[2] in GAIN for e in acts): continue
        t0=next(e[0] for e in acts if e[2] in GAIN)
        dur=(acts[-1][0]-t0).total_seconds()
        if dur<215: continue
        emb=[(e[0]-t0).total_seconds() for e in acts if e[2]=='Embolden']
        man=[(e[0]-t0).total_seconds() for e in acts if e[2]=='Manafication']
        # walk: track gauge, offensive GCD gaps > 9 s (a transition), and for each Embolden the gauge at Manafication and paid combos since the gap
        w=b=0; prevoff=None; line=[]; gaps=[]
        for e in p:
            x=(e[0]-t0).total_seconds()
            if e[1]=='g': w,b=e[2],e[3]; continue
            n=e[2]
            if n in GAIN or n.startswith('Enchanted'):
                if prevoff is not None and x-prevoff>9 and x>60:
                    ne=min((y-x for y in emb if y>=x),default=None)
                    gaps.append((x,x-prevoff,w,b,ne))
                prevoff=x
        out=[]
        for (x,g,gw,gb,ne) in gaps:
            if ne is None or ne>60: continue
            E=x+ne
            m=[y for y in man if abs(y-E)<12]
            # gauge at Manafication
            mw=mb=None; w=b=0; rip=0
            for e in p:
                y=(e[0]-t0).total_seconds()
                if e[1]=='g': w,b=e[2],e[3]
                elif e[2]=='Manafication' and m and abs(y-m[0])<0.01: mw,mb=w,b
                elif e[2]=='Enchanted Riposte' and x<=y<(m[0] if m else E): rip+=1
            out.append(f"{int(x//60)}:{x%60:04.1f} back after {g:4.1f} s on {gw}/{gb}, Embolden in {ne:4.1f} s, paid combos before it {rip}, Manafication on {mw}/{mb}")
        print(t0.strftime('%m-%d %H:%M'),f"{dur:4.0f} s |"," | ".join(out))
