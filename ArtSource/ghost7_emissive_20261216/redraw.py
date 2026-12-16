# 2026-12-16 주인공 팔·손등 발광 무늬 다시 그리기.
# 원래 무늬는 여러 UV 조각에 걸쳐 칠해져 조각 경계마다 획이 끊기고 굵기가 들쭉날쭉했다(게임에서 울퉁불퉁한 덩어리로 보임).
# 텍스처 점마다 3D 위치(raster.py → armpos.npy)를 구해, 팔 둘레 좌표(길이 t[m], 둘레각 θ)에서 깔끔한 모양을 거리 함수로 그린다.
# 입력 orig/ghost7_emissive.png → 출력 Assets/.../ghost7_emissive.png (팔 밖 발광은 그대로 둔다)
import numpy as np, os
from PIL import Image
from scipy import ndimage as nd
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,"..","..","Assets","ShadowProtocol","Models","Ghost7","Textures","ghost7_emissive.png")
pos=np.load(os.path.join(HERE,"armpos.npy")); E=np.array(Image.open(os.path.join(HERE,"orig","ghost7_emissive.png")).convert("RGB")).astype(np.float32)
H,W=E.shape[:2]; R=0.045
ok=~np.isnan(pos[...,0])
x,y,z=pos[...,0],pos[...,1],pos[...,2]
rad=np.sqrt((y-0.04)**2+(z-1.43)**2)
arm=ok&(np.abs(x)>0.40)&(rad<0.075)
t=np.abs(x); th=np.degrees(np.arctan2(z-1.43,y-0.04))
glowcol=np.median(E[arm&(E.max(2)>120)],0); print("원래 빛 색",glowcol)
u=t; v=np.radians(th)*R          # 둘레 방향도 m 단위
def rrect(u,v,u0,u1,v0,v1,rc):   # 둥근 사각형까지 부호 거리(안쪽 음수)
    cu,cv=(u0+u1)/2,(v0+v1)/2; hu,hv=(u1-u0)/2-rc,(v1-v0)/2-rc
    qu=np.abs(u-cu)-hu; qv=np.abs(v-cv)-hv
    return np.hypot(np.maximum(qu,0),np.maximum(qv,0))+np.minimum(np.maximum(qu,qv),0)-rc
def seg(u,v,a,b,c,d):            # 선분 (a,b)-(c,d)까지 거리
    pu,pv=u-a,v-b; du,dv=c-a,d-b; h=np.clip((pu*du+pv*dv)/(du*du+dv*dv),0,1)
    return np.hypot(pu-du*h,pv-dv*h)
th2v=lambda deg: np.radians(deg)*R
# 팔뚝 보호판 테두리(원래 자리: t 0.59~0.70, θ 60~150)
d_frame=np.abs(rrect(u,v,0.588,0.694,th2v(64),th2v(146),0.010))
# 안쪽 짧은 선 두 줄(길이 방향)
d_in=np.minimum(seg(u,v,0.604,th2v(92),0.660,th2v(92)),seg(u,v,0.604,th2v(118),0.640,th2v(118)))
# 손등 꺾쇠(손가락 쪽을 가리킴)
d_chev=np.minimum(seg(u,v,0.764,th2v(100),0.784,th2v(122)),seg(u,v,0.784,th2v(122),0.764,th2v(144)))
LW=0.0035/2; AA=0.0007
def ink(d,w=LW): return np.clip(1-(d-w)/AA,0,1)
# 어깨 위 짧은 두 줄(원래 번져 보이던 자리: t 0.19~0.25, 위쪽 θ 30~150)
rad2=np.sqrt((y-0.04)**2+(z-1.44)**2); th2=np.degrees(np.arctan2(z-1.44,y-0.04))
sh=ok&(t>0.18)&(t<0.28)&(rad2<0.11)&(th2>20)&(th2<160)
v2=np.radians(th2)*0.08
d_sh=np.minimum(seg(t,v2,0.198,np.radians(108)*0.08,0.242,np.radians(108)*0.08),seg(t,v2,0.198,np.radians(124)*0.08,0.232,np.radians(124)*0.08))
core=np.maximum.reduce([ink(d_frame)*arm,ink(d_in,0.0025/2)*arm,ink(d_chev,0.003/2)*arm,ink(d_sh,0.003/2)*sh])
halo=np.maximum(np.maximum.reduce([np.exp(-np.maximum(d_frame-LW,0)/0.0025),np.exp(-np.maximum(d_in-0.00125,0)/0.002),np.exp(-np.maximum(d_chev-0.0015,0)/0.002)])*arm,np.exp(-np.maximum(d_sh-0.0015,0)/0.002)*sh)*0.22
inten=np.nan_to_num(np.clip(np.maximum(core,halo),0,1))
new=E.copy()
new[arm|sh]=0                    # 팔·어깨 안의 옛 무늬 지우기
new=np.maximum(new,inten[...,None]*glowcol[None,None,:])
# UV 조각 바깥 여백으로 4px 번지게(밉맵에서 검은 테두리 생기지 않게)
from PIL import ImageDraw
cov=Image.new("L",(W,H),0); dr=ImageDraw.Draw(cov)
for tr in np.load(os.path.join(HERE,"tris.npy")):
    Uv=tr[9:].reshape(3,2); dr.polygon([(q[0]*W,(1-q[1])*H) for q in Uv],fill=255)
covered=np.array(cov)>0          # 어떤 삼각형이든 덮는 점(팔이 아닌 조각 포함)
m=inten>0.02; grow=nd.binary_dilation(m,iterations=4)&~covered
_,(iy,ix)=nd.distance_transform_edt(~m,return_indices=True)
new[grow]=np.maximum(new[grow],new[iy[grow],ix[grow]])
Image.fromarray(np.clip(new,0,255).astype(np.uint8)).save(OUT)
print("새 무늬 점",int((core>0.5).sum()),"저장",OUT)
