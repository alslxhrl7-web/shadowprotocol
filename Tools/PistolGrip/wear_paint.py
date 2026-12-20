# 감독관형 옷 그림 정리: 새 조끼 밑 · 셔츠 소매 · 깃에 번진 주황/흰/검정 얼룩을 셔츠 남색으로. 살 · 얼굴 · 바지 주머니 선은 그대로
# python wear_paint.py 몸.npz super_wear.npz <손대기 전 그림 폴더> <나갈 폴더>
import numpy as np,sys
from PIL import Image
from scipy.ndimage import distance_transform_edt,binary_dilation
z=np.load(sys.argv[1]); P,T,U=z['P'],z['T'],z['U']; reg=np.load(sys.argv[2])['reg']; I,O=sys.argv[3:5]; im={k:Image.open(f'{I}/supervisor_v2_{k}.png') for k in('BaseColor','Normal','HDRPMask')}; A={k:np.asarray(v).astype(float) for k,v in im.items()}; N=2048
Q=np.full((N,N,3),np.nan); G=np.full((N,N),-9.)
for t,u in zip(T,U):
    p=u*[N,-N]+[0,N]; a,b,e=p; d=(b[0]-a[0])*(e[1]-a[1])-(b[1]-a[1])*(e[0]-a[0])
    if abs(d)<1e-9: continue
    x0,y0=np.floor(p.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(p.max(0)+1).astype(int).clip(0,N); X,Y=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); s=((X-a[0])*(e[1]-a[1])-(Y-a[1])*(e[0]-a[0]))/d; r=((b[0]-a[0])*(Y-a[1])-(b[1]-a[1])*(X-a[0]))/d; k=(s>=-.02)&(r>=-.02)&(s+r<=1.02); w=np.stack([1-s-r,s,r],2)
    Q[y0:y1,x0:x1][k]=(w@P[t])[k]; G[y0:y1,x0:x1][k]=(w@reg[t])[k]
on=~np.isnan(Q[...,0]); x,y,h=abs(Q[...,0]),Q[...,1],Q[...,2]; C=A['BaseColor'][...,:3]; R,Gc,Bc=C[...,0],C[...,1],C[...,2]
with np.errstate(invalid='ignore'):
    slv=on&(x>.13)&(x<.40)&(h>1.22); ref=slv&(x>.25)&(x<.36); navy=np.median(C[ref],0); ms=np.median(A['HDRPMask'][ref],0); print('남색',navy,ms)
    skin=(R>120)&(R-Bc>45)&(Gc/np.maximum(R,1)>.60); under=on&(G>.002)&(h>1.0)&(h<1.56); orange=on&(R>110)&(Gc/np.maximum(R,1)<.60)&(R-Bc>70)&(h>.80)&(h<1.56); silver=on&(Bc>120)&(abs(R-Bc)<60)&(h>1.0)&(h<1.56)&(x<.45)
    end=on&(x>=.40)&(x<.475)&(h>1.2)&~skin; low=on&(h>.80)&(h<1.10)&(x>.15)&(y<.02)&((orange)|(silver)); trim=on&(abs(G)<.022)&(h>1.1)&(h<1.56)&(C.sum(2)<200)&~skin
M=slv|under|end|(binary_dilation(orange,iterations=3)&on&~skin&(h>.80)&(h<1.56))|silver|trim; print('고친 텍셀',M.sum())
hole=on&(x>.150)&(y<.02)&(h>.87)&(h<1.06); M|=hole   # 옛 무전기 · 주머니 자리
scrap=on&(h>.925)&(h<1.08)&(x<.26)&(C.sum(2)<navy.sum()*.62); print('벨트 밑 검은 자국',scrap.sum()); M|=binary_dilation(scrap,iterations=4)&on&(h>.92)&(h<1.09)
# 깃 · 목: 8mm 둘레의 다수결로 살이냐 천이냐를 정한다(수염은 그대로)
from scipy.spatial import cKDTree
zone=on&~M&(h>1.36)&(h<1.60)&(x<.17)&~((h>1.524)&(y<-.045)); beard=(C.sum(2)<190)&(R>=Bc)&(h>1.515); zone&=~beard; idx=np.argwhere(zone); cloth=(Bc>R)|(C.sum(2)<190); p=Q[zone]; c=cloth[zone].astype(float); sub=np.random.default_rng(0).permutation(len(p))[:60000]; tr=cKDTree(p[sub]); d,j=tr.query(p,k=24,distance_upper_bound=.011); ok=np.isfinite(d); cc=np.r_[c[sub],0.]; vote=(cc[j]*ok).sum(1)/np.maximum(ok.sum(1),1); vc=np.zeros((N,N),bool); vc[zone]=vote>.45; vs=zone&~vc; sk=vs&(R>120)&(R-Bc>30); tone=np.median(C[sk],0)
# 깃은 목보다 바깥에 있다: 높이 · 방향별 목 반지름보다 7mm 넘게 나간 살색은 깃에 번진 얼룩
nk=sk&(h>1.495)&(h<1.53)&(y>-.045); cy=(np.percentile(y[nk],2)+np.percentile(y[nk],98))/2; rad=np.hypot(x,y-cy); nk&=rad>.045; print('목 중심',cy.round(3),'반지름',np.percentile(rad[nk],[5,25,50,75,95]).round(3))
th=np.arctan2(x,-(y-cy)); b=(np.nan_to_num(th)/np.pi*12).clip(0,11).astype(int); lim=np.array([np.percentile(rad[nk&(b==i)],25) if (nk&(b==i)).sum()>40 else np.nan for i in range(12)]); lim[np.isnan(lim)]=np.nanmedian(lim); print('방향별',lim.round(3))
with np.errstate(invalid='ignore'): out=vs&((rad>lim[b]+.007)|(h<1.495))&(h<1.575)
vc|=out; vs&=~out; print('깃 얼룩',out.sum()); M|=vc&(h<1.60)
fixs=vs&~sk; A['BaseColor'][...,:3][fixs]=tone
def major(zn,cl,rr,its):   # 표면 둘레 rr 안의 다수결: 톱니 경계를 펴고 작은 섬을 없앤다
    q=Q[zn]; v=cl[zn].astype(float); s_=np.random.default_rng(3).permutation(len(q))[:60000]; d1,j1=cKDTree(q[s_]).query(q,k=260,distance_upper_bound=rr); o1=np.isfinite(d1); wt=np.where(o1,1-(np.where(o1,d1,0)/rr)**2,0)
    for _ in range(its): v=((np.r_[v[s_],0.][j1]*wt).sum(1)/np.maximum(wt.sum(1),1e-9)>.5).astype(float)
    f=np.zeros((N,N),bool); f[zn]=v>.5; return f
z2=on&(h>1.44)&(h<1.578)&(x<.14)&~beard&~((h>1.524)&(y<-.045)); c2=M&z2; f2=major(z2,c2,.015,4); back=z2&~f2&c2; M|=f2; M&=~(z2&~f2); A['BaseColor'][...,:3][back|(z2&~f2&~skin)]=tone; print('깃 경계 살→천',(f2&~c2).sum(),'천→살',back.sum())
hat=on&(h>1.706)&(R>Bc-6)&(C.sum(2)>60)&~((y<-.06)&(h<1.732)&(R-Bc<25)); M|=binary_dilation(hat,iterations=3)&on&(h>1.706)&~((y<-.085)&(h<1.725)&(C.sum(2)<150))
brim=on&(h>1.680)&((h<1.706)|((h<1.718)&(y<-.105)))&(y<-.07)&((Bc>R+8)|(R>90)); M&=~(on&(h>1.677)&((h<1.706)|((h<1.718)&(y<-.105)))&(y<-.07)); A['BaseColor'][...,:3][binary_dilation(brim,iterations=2)&on&(h>1.677)&(h<1.720)&(y<-.07)]=[44,43,41]; print('깃',vc.sum(),'목',fixs.sum(),'모자',hat.sum(),'챙',brim.sum())
elb=on&(x>=.372)&(x<.478)&(h>1.2); ref2=on&(x>.478)&(x<.50)&(h>1.2)&skin; etone=np.median(C[ref2],0); ems=np.median(A['HDRPMask'][ref2],0); M&=~elb; print('팔꿈치',elb.sum(),'살색',etone)   # 줄인 소매 밖 팔꿈치는 맨살
edge=~on&(distance_transform_edt(~on)<7); ii=distance_transform_edt(~on,return_distances=False,return_indices=True); M|=edge&M[ii[0],ii[1]]
# 벨트 밑 바지: 옛 주머니 선 토막 · 검은/붉은 점을 바지색으로. 앞판과 옆판 색이 달라 가로 자리로 섞는다
t0=np.median(C[on&(h>.72)&(h<.86)&(x<.10)&(y<0)],0); t1=np.median(C[on&(h>.62)&(h<.86)&(x>.17)&(C.sum(2)>navy.sum()*.8)],0); M|=on&(h>.905)&(h<1.09)&(x>.045)&(x<.27)
bc=A['BaseColor'].copy(); bc[...,:3][M]=navy; lowp=M&np.nan_to_num(h<1.02)&np.nan_to_num(x<.27)&on; src_=on&(h>.79)&(h<.862)&(x<.27)&(C.sum(2)>t0.sum()*.86); sp_=np.random.default_rng(1).permutation(int(src_.sum()))[:30000]; f3=lambda q:np.c_[q[:,:2],np.full(len(q),.0)]; _,jj=cKDTree(f3(Q[src_][sp_])).query(f3(Q[lowp]),k=160); bc[...,:3][lowp]=C[src_][sp_][jj].mean(1); print('바지색',t0,t1)   # 바로 아래 허벅지 색을 위로 잇는다
n=A['Normal'].copy(); n[...,:3][M]=[128,128,255]; m=A['HDRPMask'].copy(); m[M]=ms; m[...,1][M]=255
# 아래팔(x .482~.552)의 피부결을 거울처럼 접어 팔꿈치로 옮긴다: 색 · 노멀 · 거칠기가 이어진다
for s in (1,-1):
    sd=Q[...,0]*s>0; src=on&sd&(x>.480)&(x<.556)&(h>1.2)&skin; dst=elb&sd; key=lambda q,xx:np.c_[xx,q[:,1]-np.interp(q[:,0],[.36,.48,.50,.52,.54,.56],[.0635,.064,.062,.055,.051,.047]),q[:,2]-np.interp(q[:,0],[.37,.48],[1.4045,1.415])]
    qs=np.c_[x[src],y[src],h[src]]; ks=key(qs,qs[:,0]); ks[:,1:]/=np.linalg.norm(ks[:,1:],axis=1,keepdims=True)/.055
    qd=np.c_[x[dst],y[dst],h[dst]]; f=(.482-qd[:,0])%.140; kd=key(qd,.482+np.where(f>.070,.140-f,f)); kd[:,1:]/=np.linalg.norm(kd[:,1:],axis=1,keepdims=True)/.055
    _,j=cKDTree(ks).query(kd); at=np.argwhere(src)[j]
    for im_,org in ((bc,A['BaseColor']),(n,A['Normal']),(m,A['HDRPMask'])): im_[dst]=org[at[:,0],at[:,1]]
ed=edge&elb[ii[0],ii[1]]
for im_ in (bc,n,m): im_[ed]=im_[ii[0][ed],ii[1][ed]]
# 모자챙: 밑에 남은 살색 조각은 챙색으로, 챙과 모자 천의 경계는 매끈하게
DK=np.array([44,43,41.]); k_=bc[...,:3]; r_,g_,b_=k_[...,0],k_[...,1],k_[...,2]; warm=(r_>b_+20)&(r_>70)
with np.errstate(invalid='ignore'):
    pk=on&warm&(y<0)&((h>1.688)|((h>1.672)&(g_<r_*.60)&(y<-.02)))&(h<1.75); pk=binary_dilation(pk,iterations=2)&on&(h>1.672)&(y<0)&~((h<1.686)&~warm); bc[...,:3][pk]=DK
    zb=on&(h>1.694)&(h<1.745)&(y<-.035); cb=(b_>r_+14)&zb; fb=major(zb,cb,.013,4); ch=zb&(fb!=cb); bc[...,:3][ch&fb]=navy; bc[...,:3][ch&~fb]=DK; n[...,:3][ch|pk]=[128,128,255]
print('챙 밑 살색',pk.sum(),'챙 경계',ch.sum()); e2=edge&(pk|ch)[ii[0],ii[1]]
for im_ in (bc,n,m): im_[e2]=im_[ii[0][e2],ii[1][e2]]
# 천(남색) 자리만 짜임 디테일을 받는다: 살 · 머리 · 장화는 뺀다
from scipy.ndimage import gaussian_filter
d_=gaussian_filter((bc[...,2]-bc[...,0]),2); m[...,2]=np.where(d_>10,255,0)
off=~on
for im_ in (bc,n,m): im_[off]=im_[ii[0][off],ii[1][off]]   # 조각 바깥 빈 자리는 모두 옆 색으로: 벨트 밑에 옛 색이 붉은 줄로 새어 나왔다
for k,a in(('BaseColor',bc),('Normal',n),('HDRPMask',m)): Image.fromarray(a.round().clip(0,255).astype('uint8'),im[k].mode).save(f'{O}/supervisor_v2_{k}.png')
