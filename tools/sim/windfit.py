import numpy as np
c,g,k=0.085,1.23,0.09
DT=0.02
cases=[
 # (dist, height, angle, power, wind, note)
 (5,0,85,95,4.0,"p72 5距4顺 93角95? 这里用85基准"),
 (4,0,78,92,-4.0,"4距4逆 78/92"),
 (17,0,65,97.5,-4.0,"17距4逆 65/97.5"),
 (12.2,0,78,94,0.3,"12.2距0.3顺 78/94"),
 (5.8,-8,86,63,3.2,"半抛 5.8距0.8屏3.2顺 86/63"),
]
def land(wc,dist,h,ang,p,wind):
    a=np.radians(ang); vx=c*p*np.cos(a); vy=c*p*np.sin(a)
    x=0.0;y=h; ax0=wc*wind
    for _ in range(6000):
        x0,y0=x,y
        vx=vx+(ax0-k*vx)*DT
        vy=vy+(-g-k*vy)*DT
        x=x+vx*DT; y=y+vy*DT
        if y0>=0 and y<0:
            f=y0/(y0-y); return x0+(x-x0)*f
    return float('nan')
best=None
for wc in np.arange(0.02,0.30,0.005):
    errs=[(land(wc,*cs[:5])-cs[0]) for cs in cases]
    L=np.sum(np.square(errs))
    if best is None or L<best[0]: best=(L,wc,errs)
print("best",best)
L,wc,errs=best
for cs,e in zip(cases,errs):
    print("%-40s 落点差 %+0.2f 距" % (cs[5], e))
