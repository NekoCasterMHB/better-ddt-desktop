import numpy as np
c,g,k=0.0915,1.44,0.096; DT=0.02
def req(d,h,ang,wind,W):
    def H(p):
        a=np.radians(ang); vx=c*p*np.cos(a); vy=c*p*np.sin(a)
        x=0.0;y=0.0
        for _ in range(60000):
            px=x;py=y
            vx=vx+(W*wind-k*vx)*DT
            vy=vy+(-g-k*vy)*DT
            x=x+vx*DT; y=y+vy*DT
            if px<=d and d<=x and x>px:
                return py+(y-py)*(d-px)/(x-px)
        return float('nan')
    lo,hi=5.0,200.0
    for _ in range(40):
        m=(lo+hi)/2; yy=H(m)
        if yy!=yy or yy<h: lo=m
        else: hi=m
    return (lo+hi)/2
for (d,h,w,ang) in [(10,5,3,83),(10,0,3,84),(8,5,3,83),(15,5,3,76),(12,0,3,80)]:
    a=req(d,h,ang,w,0.05); b=req(d,h,ang,w,0.04)
    print(f"d={d} h={h} w={w} ang={ang}: W0.05需{a:.1f}  W0.04需{b:.1f}  差{a-b:+.1f}力")
