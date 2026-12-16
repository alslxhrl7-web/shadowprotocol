# 2026-12-16 주인공 어깨: 남색 도포와 검은 소매 경계가 찢긴 듯 들쭉날쭉하게 그려진 것(AI 생성 텍스처)을 3D 공간에서 매끈하게.
# 텍스처 점마다 몸 위 3D 위치를 구하고(여러 UV 조각에 걸쳐도 같은 기준), 반경 R 안 다수결로 남색/검정을 다시 정한다.
# 바뀐 점은 새 편의 가까운 점 8개 평균색으로 칠한다. 흰 동정·발광 등 다른 색은 건드리지 않는다.
# 입력 orig/ghost7_base_color.png → 출력 Assets/.../ghost7_base_color.png
import numpy as np, os
from PIL import Image
from scipy.spatial import cKDTree
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,"..","..","Assets","ShadowProtocol","Models","Ghost7","Textures","ghost7_base_color.png")
B=np.array(Image.open(os.path.join(HERE,"orig","ghost7_base_color.png")).convert("RGB")).astype(np.float32)
H,W=B.shape[:2]; R=0.010
T=np.load(os.path.join(HERE,"tris.npy")); c=T[:,:9].reshape(-1,3,3).mean(1)
T=T[(np.abs(c[:,0])>0.11)&(np.abs(c[:,0])<0.36)&(c[:,2]>1.26)&(c[:,2]<1.60)]
pos=np.full((H,W,3),np.nan,np.float32)
for t in T:
    P=t[:9].reshape(3,3); U=t[9:].reshape(3,2); px=U[:,0]*W; py=(1-U[:,1])*H
    x0,x1=max(int(px.min()),0),min(int(np.ceil(px.max())),W-1); y0,y1=max(int(py.min()),0),min(int(np.ceil(py.max())),H-1)
    if x1<x0 or y1<y0: continue
    gx,gy=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
    d=(py[1]-py[2])*(px[0]-px[2])+(px[2]-px[1])*(py[0]-py[2])
    if abs(d)<1e-12: continue
    l0=((py[1]-py[2])*(gx-px[2])+(px[2]-px[1])*(gy-py[2]))/d; l1=((py[2]-py[0])*(gx-px[2])+(px[0]-px[2])*(gy-py[2]))/d; l2=1-l0-l1
    m=(l0>=-0.01)&(l1>=-0.01)&(l2>=-0.01)
    if m.any(): pos[(gy[m]-0.5).astype(int),(gx[m]-0.5).astype(int)]=l0[m,None]*P[0]+l1[m,None]*P[1]+l2[m,None]*P[2]
ok=~np.isnan(pos[...,0]); ys,xs=np.nonzero(ok); p=pos[ys,xs]; col=B[ys,xs]
r,g,b=col[:,0],col[:,1],col[:,2]; mx=col.max(1)
navy=(b>r+12)&(b>45)&(b<140)&(g<b)
black=(mx<62)&(np.abs(b-r)<14)
cls=np.full(len(p),-1); cls[navy]=1; cls[black]=0
k=cls>=0; pk=p[k]; ck=cls[k]
tree=cKDTree(pk)
nb=tree.query_ball_point(pk,R)
frac=np.array([ck[n].mean() for n in nb])
new=(frac>0.5).astype(int)
flip=new!=ck
print("남색",int(navy.sum()),"검정",int(black.sum()),"바뀌는 점",int(flip.sum()))
out=B.copy()
idx=np.nonzero(k)[0]
for cval in (0,1):
    src=(ck==cval)&~flip
    t2=cKDTree(pk[src]); tgt=flip&(new==cval)
    if tgt.any():
        _,ii=t2.query(pk[tgt],8)
        srcidx=idx[src]
        out[ys[idx[tgt]],xs[idx[tgt]]]=col[srcidx[ii]].mean(1)
Image.fromarray(np.clip(out,0,255).astype(np.uint8)).save(OUT)
print("저장")
# 2단계(같은 날): 팔뚝·손 기본색에 칠해진 옛 발광 무늬의 청록(빛을 새로 그린 뒤 흐린 얼룩으로 남았다)을 가까운 장갑 색으로 바꾼다.
pa=np.load(os.path.join(HERE,"armpos.npy")); oka=~np.isnan(pa[...,0])
ya,xa=np.nonzero(oka); pp=pa[ya,xa]
rad=np.sqrt((pp[:,1]-0.04)**2+(pp[:,2]-1.43)**2)
inarm=(np.abs(pp[:,0])>0.18)&(rad<0.11)
cc=out[ya,xa]
cyan=inarm&(cc[:,1]>cc[:,0]+30)&(cc[:,2]>cc[:,0]+30)
good=inarm&~cyan&(cc.max(1)<90)
tg=cKDTree(pp[good]); _,ii=tg.query(pp[cyan],8)
gi=np.nonzero(good)[0]
out[ya[cyan],xa[cyan]]=cc[gi[ii]].mean(1)
Image.fromarray(np.clip(out,0,255).astype(np.uint8)).save(OUT)
print("팔 기본색 청록 지움",int(cyan.sum()))
