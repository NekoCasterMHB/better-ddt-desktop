import numpy as np, json, itertools, sys

T65=[15,22,28,33,38,42,46.5,50,53.5,57,60.5,63.5,66.5,69.5,72.5,75.5,78.5,81.5,84.5,87,89.5,92.5,95,97.5,100]
T60=[14,21,26,31,35.5,39,42.8,46.2,49.5,52.5,55.5,58.5,61.5,64,67,69.5,72.2,74.8,77.5,80,82.5,85,87,89.5,92,94,96,98.5]
T75=[19,29,36.5,43,49,54.5,60.2,65,70,75,79.5,84,88.5,92.5,96.7]
T50=[13,19,24,28.5,32.5,36,39.5,42.5,45.5,48,51,53.5,56,58.5,61,63.5,66,68,70,72,74,76,78,80,82,84,86,88,90,92]
T40=[12,18,24,28,32,35.5,38.5,41.5,44,47,50,52,54.5,57,59,61.5,63.5,65.8,68,70,72,74,76,78,79.5,81.5,83.5,85,87,88.5]
T30=[13,20,25,29.5,33.5,37,40.2,43.3,46.5,49,52,54.5,57,59.5,61.5,64,66,68.2,70.5,72.5,74.5,76.5,78.5,80.5,82.5,84,86,88,89.5,91.5]

cases=[]
def add(tbl, ang, extra=False):
    for i,p in enumerate(tbl):
        cases.append((i+1, ang, p))
add(T65,65); add(T60,60); add(T75,75); add(T50,50); add(T40,40); add(T30,30)
# 高抛: angle=90-d
for d,p in [(5,95),(6,95),(7,95.3),(8,95.4),(9,95.6),(10,95.7),(12,96),(15,96.6),(17,97),(20,98.5)]:
    cases.append((d, 90-d, p))

D=np.array([c[0] for c in cases],float)
A=np.array([c[1] for c in cases],float)*np.pi/180
P=np.array([c[2] for c in cases],float)
W=np.array([1.0/max(1.0,c[0]) for c in cases],float)  # 相对误差权重

DT=0.02
def simulate(c,g,k,dt=DT,steps=4000):
    vx=c*P*np.cos(A); vy=c*P*np.sin(A)
    x=np.zeros_like(vx); y=np.zeros_like(vy)
    land=np.full_like(vx,np.nan)
    alive=np.ones_like(vx,bool)
    for _ in range(steps):
        pxx=x.copy(); pyy=y.copy()
        vx= vx - k*vx*dt
        vy= vy + (-g - k*vy)*dt
        x= x + vx*dt
        y= y + vy*dt
        crossed=alive & (pyy>=0) & (y<0)
        if crossed.any():
            frac=(pyy[crossed])/(pyy[crossed]-y[crossed])
            land[crossed]=pxx[crossed]+(x[crossed]-pxx[crossed])*frac
            alive&= ~crossed
        if not alive.any(): break
    return land

def loss(c,g,k):
    land=simulate(c,g,k)
    bad=np.isnan(land)
    if bad.any(): return 1e9
    return float(np.sum(W*(land-D)**2))

best=None
for c in np.arange(0.08,0.145,0.005):
    for g in np.arange(0.7,1.6,0.05):
        for k in np.arange(0.05,0.30,0.02):
            L=loss(c,g,k)
            if best is None or L<best[0]: best=(L,c,g,k)
print("coarse best",best)
L,c,g,k=best
# local refine
for it in range(3):
    for dc in (-0.004,-0.002,0,0.002,0.004):
        for dg in (-0.04,-0.02,0,0.02,0.04):
            for dk in (-0.015,-0.008,0,0.008,0.015):
                L2=loss(c+dc,g+dg,k+dk)
                if L2<L: L,c,g,k=L2,c+dc,g+dg,k+dk
print("refined",L,c,g,k)
# 残差
land=simulate(c,g,k)
res=land-D
for i in range(len(D)):
    if abs(res[i])>0.8:
        print("case d=%.1f ang=%.0f p=%.1f -> land=%.2f res=%+.2f"%(D[i],A[i]*180/np.pi,P[i],land[i],res[i]))
print("rmse",np.sqrt(np.mean(res**2)))
