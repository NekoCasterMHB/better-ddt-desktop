import numpy as np
c,g,k=0.0915,1.44,0.096
DT=0.02
def land(dist_units, angle, power, wind, W):
    # 从 (0,0) 发射，回到 y=0 的落点（下降段），单位：距
    a=np.radians(angle); vx=c*power*np.cos(a); vy=c*power*np.sin(a)
    x=0.0; y=0.0
    for _ in range(60000):
        x0,y0=x,y
        vx=vx+(W*wind-k*vx)*DT
        vy=vy+(-g-k*vy)*DT
        x=x+vx*DT; y=y+vy*DT
        if y0>=0 and y<0:
            f=y0/(y0-y); return x0+(x-x0)*f
    return float('nan')
def drift(dist,ang,p,wind,W):
    return land(dist,ang,p,wind,W)-land(dist,ang,p,0,W)

# 约束(书里的说法)：
# A 高抛 8距 0.1顺 → 落点 +0.2距
# B 抛类总纲：5距高差 1风 → 0.2距（用 8距屏距、目标高5距的飞行的水平漂移近似）
# C 65度：0.44风 ≡ 1角（顺风抬角）→ 风漂移=角度1°的距离差
# D 20度：0.4风 ≡ 1力（10距）→ 风漂移=1力的距离差
def predA(W): return drift(8,82,95.4,0.1,W)
def predC(W):
    a65=land(12,65,66,0,W); a66=land(12,66,66,0,W)
    return drift(12,65,66,0.44,W)-(a65-a66)   # 风漂移应等于抬1角带来的缩短量
def predD(W):
    r0=land(10,20,56,0,W); r1=land(10,20,55,0,W)
    return drift(10,20,56,0.4,W)-(r1-r0)
def predB(W):
    # 5距高差：比较同一发在-h5 的高度穿越点（上升段）的 x 偏移
    a=np.radians(80); vx=c*95*np.cos(a); vy=c*95*np.sin(a)
    def crossx(wind):
        x=0.0;y=0.0;vx0=vx;vy0=vy;X=None
        for _ in range(60000):
            x0,y0=x,y
            vx0=vx0+(W*wind-k*vx0)*DT
            vy0=vy0+(-g-k*vy0)*DT
            x=x+vx0*DT; y=y+vy0*DT
            if y0>=5 and y<5 and X is None: X=x0+(x-x0)*(y0-5)/(y0-y)
        return X
    return (crossx(1)-crossx(0))-0.2

best=None
for W in np.arange(0.02,0.09,0.001):
    errs=[predA(W)-0.2, predC(W), predD(W), predB(W)]
    L=sum(e*e for e in errs)
    if best is None or L<best[0]: best=(L,W,errs)
L,W,errs=best
print("W=%.4f loss=%.4f"%(W,L))
print("A(高抛0.1风漂移-0.2)=%+.3f  C(65度0.44风vs1角)=%+.3f  D(20度0.4风vs1力)=%+.3f  B(总纲5距1风-0.2)=%+.3f"%(errs[0],errs[1],errs[2],errs[3]))
for W in [0.04,0.045,0.05,0.055,0.06]:
    print("W=%.3f  A=%+.3f C=%+.3f D=%+.3f B=%+.3f"%(W,predA(W)-0.2,predC(W),predD(W),predB(W)))
