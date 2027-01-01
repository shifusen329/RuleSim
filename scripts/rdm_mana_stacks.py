#!/usr/bin/env python3
"""Red Mage: what a spell does to held mana stacks, from your own gauge lines (2027-01-01).

  rdm_mana_stacks.py <ACT log> [<ACT log> ...]

Every spell of yours cast on 1 or 2 mana stacks, with the stacks in the next gauge line. Both cases in the Dec 24 - Jan 1
logs read 0 afterwards (Jolt III and Grand Impact on 2 stacks): a spell drops the stacks, which the replay now does too.
"""
import sys, datetime as dt, collections
# What happens to Red Mage mana stacks when the melee combo is left for a spell? (gauge line 31: first field 0xBBWW0023, second field's low byte = mana stacks)
me='10041112'
MELEE={'Enchanted Riposte','Enchanted Zwerchhau','Enchanted Redoublement','Enchanted Moulinet','Enchanted Moulinet Deux','Enchanted Moulinet Trois','Riposte','Zwerchhau','Redoublement'}
SPELL={'Jolt III','Verthunder III','Veraero III','Verfire','Verstone','Grand Impact','Vercure','Verraise','Verthunder II','Veraero II','Impact'}
for f in sys.argv[1:]:
    stacks=0; ev=[]
    for raw in open(f,'rb'):
        h=raw[:3]
        if h not in (b'21|',b'22|',b'31|',b'25|'): continue
        r=raw.decode('utf-8','replace').split('|')
        if r[2]!=me: continue
        t=r[1][:23]
        if h==b'31|':
            v=int(r[3],16)
            if v&0xFF!=0x23: continue
            st=int(r[4],16)&0xFF
            ev.append((t,'g',st,(v>>16)&0xFF,(v>>24)&0xFF,r[3],r[4]))
        elif h==b'25|': ev.append((t,'d'))
        else: ev.append((t,'a',r[5]))
    cur=0; out=collections.Counter(); shown=0; pending=None; seen=set()
    for e in ev:
        if e[1]=='g':
            if pending and shown<12:
                print('  ',pending[0][5:],pending[1],'with',pending[2],'stack(s) -> next gauge line: stacks',e[2],'mana %d/%d'%(e[3],e[4]), e[5], e[6]); shown+=1
            if pending: out[(pending[2],e[2])]+=1; pending=None
            cur=e[2]
        elif e[1]=='a':
            if (e[0],e[2]) in seen: continue
            seen.add((e[0],e[2]))
            if e[2] in SPELL and cur in (1,2): pending=(e[0],e[2],cur)
        elif e[1]=='d': cur=0; pending=None
    print(f, 'spell cast holding 1-2 stacks: (stacks before, stacks in the next gauge line) ->', dict(out))
