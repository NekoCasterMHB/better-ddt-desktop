import numpy as np
T20=[14,22,28,33,38,42,45.5,49.2,52.5,56,59,62,64.5,67,69.5,72,74.5,77,79.5,81.5,83.5,86,88,90,92,94,96,98,100]
T30=[13,20,25,29.5,33.5,37,40.2,43.3,46.5,49,52,54.5,57,59.5,61.5,64,66,68.2,70.5,72.5,74.5,76.5,78.5,80.5,82.5,84,86,88,89.5,91.5]
T40=[12,18,24,28,32,35.5,38.5,41.5,44,47,50,52,54.5,57,59,61.5,63.5,65.8,68,70,72,74,76,78,79.5,81.5,83.5,85,87,88.5]
T50=[13,19,24,28.5,32.5,36,39.5,42.5,45.5,48,51,53.5,56,58.5,61,63.5,66,68,70,72,74,76,78,80,82,84,86,88,90,92]
T60=[14,21,26,31,35.5,39,42.8,46.2,49.5,52.5,55.5,58.5,61.5,64,67,69.5,72.2,74.8,77.5,80,82.5,85,87,89.5,92,94,96,98.5]
T65=[15,22,28,33,38,42,46.5,50,53.5,57,60.5,63.5,66.5,69.5,72.5,75.5,78.5,81.5,84.5,87,89.5,92.5,95,97.5,100]
T75=[19,29,36.5,43,49,54.5,60.2,65,70,75,79.5,84,88.5,92.5,96.7]

cases=[]
for tbl,ang in [(T20,20),(T30,30),(T40,40),(T50,50),(T60,60),(T65,65),(T75,75)]:
    for i,p in enumerate(tbl): cases.append((i+1,ang,p))
for d,p in [(5,95),(6,95),(7,95.3),(8,95.4),(9,95.6),(10,95.7),(12,96),(15,96.6),(17,97),(20,98.5)]:
    cases.append((d,90-d,p))
D=np.array([c[0] for c in cases],float); A=np.radians([c[1] for c in cases]); P=np.array([c[2] for c in cases],float)
W=1.0/np.maximum(1.0,D)
DT=0.02
def sim(c,g,k):
    vx=c*P*np.cos(A); vy=c*P*np.sin(A); x=np.zeros_like(vx); y=np.zeros_like(vy)
    land=np.full_like(vx,np.nan); alive=np.ones_like(vx,bool)
    for _ in range(6000):
        pxx=x.copy(); pyy=y.copy()
        vx=vx-k*vx*DT; vy=vy+(-g-k*vy)*DT; x=x+vx*DT; y=y+vy*DT
        cr=alive&(pyy>=0)&(y<0)
        if cr.any():
            f=pyy[cr]/(pyy[cr]-y[cr]); land[cr]=pxx[cr]+(x[cr]-pxx[cr])*f; alive&=~cr
        if not alive.any(): break
    return land
def loss(c,g,k):
    l=sim(c,g,k)
    if np.isnan(l).any(): return 1e9
    return float(np.sum(W*(l-D)**2))
best=None
for c in np.arange(0.075,0.11,0.0025):
    for g in np.arange(1.0,1.5,0.025):
        for k in np.arange(0.06,0.13,0.01):
            L=loss(c,g,k)
            if best is None or L<best[0]: best=(L,c,g,k)
L,c,g,k=best
for it in range(4):
    for dc in (-0.002,-0.001,0,0.001,0.002):
        for dg in (-0.02,-0.01,0,0.01,0.02):
            for dk in (-0.008,-0.004,0,0.004,0.008):
                L2=loss(c+dc,g+dg,k+dk)
                if L2<L: L,c,g,k=L2,c+dc,g+dg,k+dk
print("best c=%.4f g=%.4f k=%.4f loss=%.3f"%(c,g,k,L))
land=sim(c,g,k); res=land-D
print("rmse=%.3f max=%.2f"%(np.sqrt(np.mean(res**2)),np.max(np.abs(res))))
for i in np.argsort(-np.abs(res))[:10]:
    print("d=%.0f a=%.0f p=%.1f land=%.2f res=%+.2f"%(D[i],np.degrees(A[i]),P[i],land[i],res[i]))
