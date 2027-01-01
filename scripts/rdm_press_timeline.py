#!/usr/bin/env python3
"""Red Mage: your presses in one stretch of a pull, with the gauge, the time to your next Embolden and the distance (2027-01-01).

  rdm_press_timeline.py <ACT log> "<pull start YYYY-MM-DD HH:MM:SS>" <from s> <to s>      (your own log)

Each action of yours (cast starts, cancelled casts and deaths too) between the two times, counted from the pull start you
give: the white/black gauge it was pressed on, seconds until your next Embolden press, and the distance from you to the
target's centre (its hitbox is not in the log). Used for "why did Manafication not go off at the 4 minute mark" (the
15:02 pull of Jan 1: it was on cooldown to 4:06.4, pressed by hand at 2:16.4 after Embolden and a paid combo).
"""
import datetime as dt, sys, math
# rdm_tl.py <log> "<pull start YYYY-MM-DD HH:MM:SS>" <from s> <to s> : your presses with gauge, seconds to the next Embolden, distance to the target
f=sys.argv[1]; start=dt.datetime.fromisoformat(sys.argv[2]); a=float(sys.argv[3]); b=float(sys.argv[4]); me='10041112'
rows=[]; g=(0,0); emb=[]
lo=start-dt.timedelta(seconds=30); hi=start+dt.timedelta(seconds=b+140)
for raw in open(f,'rb'):
    h=raw[:3]
    if h not in (b'21|',b'22|',b'31|',b'20|',b'23|',b'25|'): continue
    if raw[3:13]!=sys.argv[2][:10].encode(): continue
    r=raw.decode('utf-8','replace').split('|')
    t=dt.datetime.fromisoformat(r[1][:23])
    if t<lo: continue
    if t>hi: break
    if h==b'31|' and r[2]==me:
        v=int(r[3],16)
        if v&0xFF==0x23: g=((v>>16)&0xFF,(v>>24)&0xFF)
    elif h in (b'21|',b'22|') and r[2]==me:
        x=(t-start).total_seconds()
        try:
            tx,ty=float(r[30]),float(r[31]); sx,sy=float(r[40]),float(r[41]); d=math.hypot(tx-sx,ty-sy)
        except Exception: d=-1
        if rows and rows[-1][0]==x and rows[-1][1]==r[5]: continue
        rows.append((x,r[5],r[7],g,d))
        if r[5]=='Embolden': emb.append(x)
    elif h==b'20|' and r[2]==me:
        rows.append(((t-start).total_seconds(),'  cast> '+r[5],r[7],g,-1))
    elif h==b'23|' and r[2]==me:
        rows.append(((t-start).total_seconds(),'  CANCELLED '+r[5],'',g,-1))
    elif h==b'25|' and r[2]==me:
        rows.append(((t-start).total_seconds(),'  ** DEATH','',g,-1))
for x,n,tg,gg,d in rows:
    if a<=x<=b and n!='attack':
        ne=min((e-x for e in emb if e>=x),default=None)
        print('%6.1f %-28s -> %-16s %3d/%3d  Embolden in %s  dist %s'%(x,n,tg[:16],gg[0],gg[1],('%5.1f'%ne) if ne is not None else '    -',('%4.1f'%d) if d>=0 else '   -'))
