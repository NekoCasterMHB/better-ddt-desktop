import numpy as np
c,g,k=0.0915,1.44,0.096
DT=0.02
cases=[
 (5,0,90,97,4.0),      # 高抛5距4顺(书93角→90)
 (17,0,65,97.5,-4.0),  # 17距4逆
 (12.2,0,78,94,0.3),   # 12.2距0.3顺
 (5.8,-4,86,63,3.2),   # 半抛
 (10,5,73,65.5,4.0),   # 65度10距1屏低打高顺4
]
def land(d,h,ang,p,wind,W):
    a=np.radians(ang); vx=c*p*np.cos(a); vy=c*p*np.sin(a)
    x=0.0;y=h
    for _ in range(80000):
        x0,y0=x,y
        vx=vx+(W*wind-k*vx)*DT
        vy=vy+(-g-k*vy)*DT
        x=x+vx*DT; y=y+vy*DT
        if y0>=0 and y<0:
            f=y0/(y0-y); return x0+(x-x0)*f
    return float('nan')
best=None
for W in np.arange(0.005,0.10,0.001):
    e=[]
    for (d,h,a,p,w) in cases:
        l=land(d,h,a,p,w,W); e.append((l-d) if l==l else 99)
    L=sum(v*v for v in e)
    if best is None or L<best[0]: best=(L,W,e)
L,W,e=best
print("best W=%.3f rmse=%.2f"%(W,np.sqrt(L/len(cases))))
for cs,v in zip(cases,e): print(cs,"偏差 %+0.2f"%v)
