import numpy as np
c,g,k=0.0915,1.44,0.096
DT=0.02
# (dist, height, angle, power, wind) -> 书里认为这发能命中
cases=[
 (5,0,90,97,4.0),     # 高抛 5距 4顺(书93角超限，按90)
 (4,0,78,92,-4.0),    # 4距4逆
 (17,0,65,97.5,-4.0), # 17距4逆
 (12.2,0,78,94,0.3),  # 12.2距0.3顺
 (5.8,-4,86,63,3.2),  # 半抛
 (5,-5,72,28,3.0),    # 65度 5距1屏高打低顺3
 (10,5,73,65.5,4.0),  # 65度 10距1屏低打高顺4
 (8,5,64,61,3.0),     # 65度 8距1屏低打高顺3? (书: 8+1*2=10距 57力? 略)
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
def errs(W):
    out=[]
    for (d,h,ang,p,w) in cases:
        l=land(d,h,ang,p,w,W)
        out.append(l-d if l==l else 999)
    return np.array(out)
best=None
for W in np.arange(0.005,0.12,0.0025):
    e=errs(W); L=np.sum(e*e)
    if best is None or L<best[0]: best=(L,W,e)
L,W,e=best
print("best W=%.4f  rmse=%.2f"%(W,np.sqrt(L/len(cases))))
for (case,er) in zip(cases,e): print(case, "落点偏差 %+0.2f"%er)
print("--- 几个候选 W ---")
for W in [0.0,0.02,0.03,0.04,0.05,0.06]:
    e=errs(W); print("W=%.3f rmse=%.2f  "%(W,np.sqrt(np.sum(e*e)/len(cases))), ["%+.1f"%v for v in e])
