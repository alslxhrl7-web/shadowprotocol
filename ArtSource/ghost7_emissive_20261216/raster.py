# 팔뚝·손 삼각형을 텍스처 해상도로 펼쳐 텍스처 점마다 3D 위치를 구한다(무게중심 보간)
import numpy as np, os
HERE=os.path.dirname(os.path.abspath(__file__)); W=2048
T=np.load(os.path.join(HERE,"tris.npy"))
cx=np.abs(T[:,[0,3,6]].mean(1))
T=T[cx>0.18]
pos=np.full((W,W,3),np.nan,np.float32)
for t in T:
    P=t[:9].reshape(3,3); U=t[9:].reshape(3,2)
    px=U[:,0]*W; py=(1-U[:,1])*W
    x0,x1=int(np.floor(px.min())),int(np.ceil(px.max())); y0,y1=int(np.floor(py.min())),int(np.ceil(py.max()))
    x0=max(x0,0);y0=max(y0,0);x1=min(x1,W-1);y1=min(y1,W-1)
    if x1<x0 or y1<y0: continue
    gx,gy=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
    d=(py[1]-py[2])*(px[0]-px[2])+(px[2]-px[1])*(py[0]-py[2])
    if abs(d)<1e-12: continue
    l0=((py[1]-py[2])*(gx-px[2])+(px[2]-px[1])*(gy-py[2]))/d
    l1=((py[2]-py[0])*(gx-px[2])+(px[0]-px[2])*(gy-py[2]))/d
    l2=1-l0-l1
    m=(l0>=-0.02)&(l1>=-0.02)&(l2>=-0.02)
    if not m.any(): continue
    p=l0[m,None]*P[0]+l1[m,None]*P[1]+l2[m,None]*P[2]
    pos[(gy[m]-0.5).astype(int),(gx[m]-0.5).astype(int)]=p
np.save(os.path.join(HERE,"armpos.npy"),pos)
print("팔 텍스처 점",int((~np.isnan(pos[...,0])).sum()))
