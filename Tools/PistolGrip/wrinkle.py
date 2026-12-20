# 관절(무릎 · 팔꿈치 · 사타구니 · 바짓단) 둘레 천에 주름 노멀을 더한다. heavy_wear.py / wear_paint.py 다음에 한 번만 돌린다(그 둘이 원본에서 다시 만든다)
# python wrinkle.py 몸.npz 노멀.png 마스크.png heavy|super
import numpy as np,sys
from PIL import Image
from scipy.ndimage import gaussian_filter,binary_erosion
z=np.load(sys.argv[1]); P,T,U=z['P'],z['T'],z['U']; hv=sys.argv[4]=='heavy'; im=Image.open(sys.argv[2]); A=np.asarray(im).astype(float); N=A.shape[0]; M=np.asarray(Image.open(sys.argv[3]).resize((N,N)))[...,2]
G=np.full((N,N,3),np.nan)
for t,u in zip(T,U):
    p=u*[N,-N]+[0,N]; a,b,e=p; dd=(b[0]-a[0])*(e[1]-a[1])-(b[1]-a[1])*(e[0]-a[0])
    if abs(dd)<1e-9: continue
    x0,y0=np.floor(p.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(p.max(0)+1).astype(int).clip(0,N); gx,gy=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); s=((gx-a[0])*(e[1]-a[1])-(gy-a[1])*(e[0]-a[0]))/dd; r=((b[0]-a[0])*(gy-a[1])-(b[1]-a[1])*(gx-a[0]))/dd; k=(s>=-.01)&(r>=-.01)&(s+r<=1.01); G[y0:y1,x0:x1][k]=(np.stack([1-s-r,s,r],2)@P[t])[k]
on=~np.isnan(G[...,0]); X,Y,H=np.nan_to_num(G).transpose(2,0,1); ax=abs(X); arm=H>(1.36 if hv else 1.28)
n=lambda a,b,c,f:np.sin(f*(a*X+b*Y+c*H)+1.7*np.sin(f*.61*(c*X-a*Y+b*H)+.9))   # 부드러운 흔들림
ga=lambda t,w:np.exp(-(t/w)**2); ridge=lambda p:np.maximum(0,np.sin(p))**1.6
def folds(s,c,w,lam,amp,back):   # s=팔다리 길이 방향 좌표, back=더 깊은 쪽(0~1)
    q=s+.012*n(.8,.5,.3,38)+.006*n(.3,.9,.6,83); brk=np.clip(.55+.6*n(.9,.4,.7,29),0,1); return amp*ga(s-c,w)*ridge(2*np.pi*q/lam)*(.35+.65*back)*brk
kz=.62 if hv else .55; ex=.509 if hv else .449; bk=np.clip((Y+.02)/.06+.5,0,1); fr=1-bk; h=np.zeros((N,N))
leg=~arm
h+=leg*folds(H,kz+.015,.085,.030,.0022,bk)                             # 무릎 뒤
h+=leg*folds(H+.35*ax,(1.0 if hv else .90)+.045,.060,.034,.0030 if hv else .0020,fr)    # 사타구니: 안쪽에서 비스듬히 퍼진다
h+=leg*folds(H,.27 if hv else .25,.060,.036,.0024,.8)                  # 바짓단
if hv: h+=arm*folds(ax,ex-.01,.085,.030,.0036,np.clip(.5-Y/.08,0,1))   # 팔꿈치 안쪽
h+=arm*folds(ax+.3*H,(.235 if hv else .25)+.3*(1.53 if hv else 1.40),.05,.030,.0014,.7)   # 겨드랑이
if hv:   # 풍선처럼 매끈하던 소매 · 허벅지 · 종아리에 넓은 접힘을 더한다
    h+=arm*folds(ax+.25*Y,.36,.10,.046,.0034,.75)+arm*folds(ax-.3*H,.47-.3*1.5,.06,.034,.0026,np.clip(.5-Y/.08,0,1))
    mk_=np.clip(.2+1.1*n(.6,.8,.5,15),0,1); h+=leg*mk_*(folds(H+.55*ax*np.sign(Y),.86,.10,.085,.0040,.5+.5*bk)+folds(H-.4*Y,.38,.07,.060,.0034,.4+.6*bk))
# 골은 어둡게 · 등은 밝게(멀리서도 주름이 읽힌다)
bp_=sys.argv[2].replace('_Normal','_BaseColor'); bi=Image.open(bp_); ba=np.asarray(bi).astype(float); kk=N//ba.shape[0]; hp=h-gaussian_filter(h,9); sh_=(hp*(M>128))[::kk,::kk]/.0016; ba[...,:3]*=(1+.07*np.clip(sh_,-1.4,1))[...,None]; Image.fromarray(ba.round().clip(0,255).astype('uint8'),bi.mode).save(bp_)
# 화소 1칸의 실제 크기(m)로 나눠 기울기를 낸다
d=lambda a,i:(np.roll(a,-1,i)-np.roll(a,1,i))/2; inn=binary_erosion(on,iterations=3); px=np.median(np.sqrt(sum(d(v,1)**2 for v in(X,Y,H)))[inn]); h=gaussian_filter(h,1.0); w=gaussian_filter(((M>128)&inn).astype(float),2)*inn; nx=-d(h,1)/px*w; ny=d(h,0)/px*w
l=np.hypot(nx,ny); k=np.minimum(1,.75/np.maximum(l,1e-9)); nx*=k; ny*=k
v=A[...,:3]/127.5-1; v[...,0]+=nx*np.maximum(v[...,2],.3); v[...,1]+=ny*np.maximum(v[...,2],.3); v/=np.linalg.norm(v,axis=2,keepdims=True); A[...,:3]=np.where(on[...,None],(v+1)*127.5,A[...,:3]); Image.fromarray(A.round().clip(0,255).astype('uint8'),im.mode).save(sys.argv[2]); print(sys.argv[4],'화소 %.2fmm'%(px*1000),'주름 자리',round(float((l>.05).sum()/on.sum()),3),'기울기 최대',round(float(l.max()),2))
