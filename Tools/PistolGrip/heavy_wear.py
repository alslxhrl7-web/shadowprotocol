# 중무장 허벅지의 뭉개진 주머니 덮개(h .885~.985)를 주변 면으로 이어 편다 + 그 선을 지우고, 천 자리만 짜임(디테일)을 받게 마스크 파랑을 칠한다
# python heavy_wear.py 몸.npz 나갈_move.txt <원본 그림 폴더> <나갈 폴더>
import numpy as np,sys
from PIL import Image
from scipy.ndimage import gaussian_filter,map_coordinates,binary_dilation,distance_transform_edt
z=np.load(sys.argv[1]); P,T,U=z['P'],z['T'],z['U']; I,O=sys.argv[3:5]; n=len(P); Q=P.copy(); tri=P[T]; c=tri.mean(1); hs=np.linspace(.80,1.02,23); NA=72; aa=np.linspace(-np.pi,np.pi,NA,False); moved=np.zeros(n,bool); NV=np.zeros((n,3)); sm=lambda t:(lambda u:u*u*(3-2*u))(np.clip(t,0,1))
def far(o,d,tr):
    a,e1,e2=tr[:,0],tr[:,1]-tr[:,0],tr[:,2]-tr[:,0]; R=np.full(len(o),np.nan)
    for i in range(len(o)):
        h=np.cross(d[i],e2); q=(e1*h).sum(1); ok=abs(q)>1e-12; f=np.where(ok,1/np.where(ok,q,1),0); s=o[i]-a; u=f*(s*h).sum(1); w=np.cross(s,e1); v=f*(w@d[i]); t=f*(e2*w).sum(1); k=ok&(u>=0)&(v>=0)&(u+v<=1)&(t>0)
        if k.any(): R[i]=t[k].max()
    return R
for s in (1,-1):
    sl=P[(P[:,0]*s>.02)&(abs(P[:,2]-.86)<.02)]; cx,cy=s*.115,(sl[:,1].min()+sl[:,1].max())/2; tl=tri[(c[:,0]*s>.0)&(c[:,2]>.76)&(c[:,2]<1.06)]
    R=np.array([far(np.tile([cx,cy,q],(NA,1)),np.c_[s*np.cos(aa),np.sin(aa),0*aa],tl) for q in hs]); bad=np.isnan(R)|((hs>.884)&(hs<.992))[:,None]&(abs(aa)<np.radians(112))[None]; R[np.isnan(R)]=np.nanmedian(R); F=R.copy(); F[bad]=np.median(R[~bad])
    for _ in range(4000):
        q=np.pad(F,((1,1),(0,0)),'edge'); q=np.pad(q,((0,0),(1,1)),'wrap'); A=(q[:-2,1:-1]+q[2:,1:-1]+q[1:-1,:-2]+q[1:-1,2:])/4; F[bad]=A[bad]
    G=gaussian_filter(F,(1,1.2),mode=('nearest','wrap')); F=np.where(bad,G,F)
    h=P[:,2]; d=P[:,:2]-[cx,cy]; an=np.arctan2(d[:,1],d[:,0]*s); r=np.hypot(*d.T); row=(h-.80)/.01; val=map_coordinates(np.pad(F,((0,0),(0,1)),'wrap'),[np.clip(row,0,22),((an+np.pi)/(2*np.pi)*NA)%NA],order=1)
    k=(P[:,0]*s>0)&(h>.886)&(h<.990)&(abs(an)<np.radians(108))&(r>val*.72); w=sm((h-.886)/.012)*sm((.990-h)/.008)*sm((np.radians(108)-abs(an))/.15); Q[k,:2]=[cx,cy]+(d*((r+(val-r)*w)/r)[:,None])[k]; moved|=k; print('허벅지',s,k.sum(),'중심',cx,round(cy,3))
# 새 조끼 아랫몸통 · 벨트 · 무릎보호대(heavy_shell.py) 밑으로 옛 정점을 넣는다
import os; SH=np.load(os.path.join(os.path.dirname(os.path.abspath(__file__)),'heavy_shell.npz')); cov=np.zeros(n); old=np.zeros(n); h=P[:,2]
def samp(R,hs,h,t): return map_coordinates(np.c_[R,R[:,:1]],[np.interp(h,hs,np.arange(len(hs))),(t%(2*np.pi))/(2*np.pi)*R.shape[1]],order=1)
def press(k,cx,cy,R,hs,gap,far_,hip=None,snap=None):
    d=Q[:,:2]-np.c_[cx,cy]; r=np.hypot(*d.T); t=np.arctan2(d[:,0],-d[:,1]); lim=samp(R,hs,h,t)
    if hip is not None: w=np.clip((h-.985)/.105,0,1); w=w*w*(3-2*w); lim=lim*w+np.interp(t%(2*np.pi),np.arange(len(hip)+1)*2*np.pi/len(hip),np.r_[hip,hip[:1]])*(1-w)   # 벨트에서 골반으로 매끈하게
    m=k&(r>lim-gap)
    if snap is not None: m|=k&(h>snap[0])&(h<snap[1])&(r>lim*.6)   # 끈 사이의 찢긴 면: 모두 한 면 위로
    Q[m,:2]=np.c_[cx,cy][m]+d[m]*((lim-gap)/r)[m,None]; moved[k]=True; cov[k]=1; old[k&(r>lim+far_)]=1; print('눌러 넣음',m.sum(),'옛 장비',(k&(r>lim+far_)).sum())
press((h>.985)&(h<1.412)&(abs(P[:,0])<.29)&~((abs(P[:,0])>.222)&(h>1.36)),np.zeros(n),np.full(n,float(SH['CY'])),SH['R'],SH['hs'],.004,.016,hip=SH['hip'])
for s,nm in ((1,'KneeL'),(-1,'KneeR')): press((P[:,0]*s>0)&(h>.440)&(h<.738),s*np.where(h>.62,.157-(h-.62)*.16,.157+(.62-h)*.087),.008+np.where(h<.62,(.62-h)*.09,0),SH['K'+nm],SH['kh'],.003,.012,snap=(.515,.680))
# 목 깃 · 어깨끈 둘레의 들쭉날쭉한 면을 고른다(줄어들지 않게 되돌림을 섞는다)
from scipy.sparse import coo_matrix
e=np.r_[T[:,:2],T[:,1:],T[:,[2,0]]]; Ad=coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),(n,n)).tocsr(); Ad=((Ad+Ad.T)>0).astype(float); dg=np.asarray(Ad.sum(1)).ravel().clip(1); wc=(np.maximum(sm((h-1.425)/.02)*sm((1.600-h)/.02)*sm((.235-abs(P[:,0]))/.02),sm((h-1.48)/.03)*sm((abs(P[:,0])-.13)/.02)*sm((.222-abs(P[:,0]))/.025)))[:,None]   # 어깨 덮개와 보호대 사이까지
for _ in range(60): Lp=np.asarray(Ad@Q)/dg[:,None]-Q; Q+=Lp*wc*.6; Lp=np.asarray(Ad@Q)/dg[:,None]-Q; Q-=Lp*wc*.5
moved|=wc[:,0]>0; print('깃 고름',(wc>0).sum())
f=Q[T]; fn=np.cross(f[:,1]-f[:,0],f[:,2]-f[:,0]); [np.add.at(NV,T[:,i],fn) for i in range(3)]
if ((z['N'].mean(1))*fn).sum()<0: NV=-NV
# 덮개가 겹쳐 있던 자리는 법선이 서로 지워지므로 바깥 방향과 섞는다
NV/=np.maximum(np.linalg.norm(NV,axis=1,keepdims=True),1e-12); out=np.c_[P[:,0]-np.sign(P[:,0])*.115,P[:,1]-.02,0*P[:,0]]; out/=np.linalg.norm(out,axis=1,keepdims=True); NV=np.where((((NV*out).sum(1)<.3)&(h<1.42))[:,None],out,NV)   # 어깨 · 목은 위를 보는 면이라 빼야 한다(넣으면 갈색 얼룩)
np.savetxt(sys.argv[2],np.c_[P,Q,NV,cov,old][moved],fmt='%.6f'); print('옮긴 정점',moved.sum(),'최대 %.1fmm'%(np.linalg.norm(Q-P,axis=1).max()*1000))
N=2048; H=np.full((N,N),np.nan); X=H.copy(); Y=H.copy()
for t,u in zip(T,U):
    p=u*[N,-N]+[0,N]; a,b,e=p; dd=(b[0]-a[0])*(e[1]-a[1])-(b[1]-a[1])*(e[0]-a[0])
    if abs(dd)<1e-9: continue
    x0,y0=np.floor(p.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(p.max(0)+1).astype(int).clip(0,N); gx,gy=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); s=((gx-a[0])*(e[1]-a[1])-(gy-a[1])*(e[0]-a[0]))/dd; r=((b[0]-a[0])*(gy-a[1])-(b[1]-a[1])*(gx-a[0]))/dd; k=(s>=-.02)&(r>=-.02)&(s+r<=1.02); w=np.stack([1-s-r,s,r],2); v=(w@P[t]); X[y0:y1,x0:x1][k]=v[k][:,0]; Y[y0:y1,x0:x1][k]=v[k][:,1]; H[y0:y1,x0:x1][k]=v[k][:,2]
on=~np.isnan(H); im={k:Image.open(f'{I}/heavyguard_v2_{k}.png') for k in('BaseColor','Normal','HDRPMask')}; A={k:np.asarray(v).astype(float) for k,v in im.items()}; assert A['BaseColor'].shape[0]==N; C=A['BaseColor'][...,:3]; L=C.mean(2)
with np.errstate(invalid='ignore'): flap=on&(H>.884)&(H<.985)&(abs(X)>.08); knee=on&(((H>.43)&(H<.745))|((H>.985)&(H<1.094)&(abs(X)<.30))); ref=on&(H>.80)&(H<.985)&(abs(X)>.04)&(L>80); tone=np.median(C[ref],0); cloth=on&(gaussian_filter(L,3)>78)
ms=np.median(A['HDRPMask'][ref],0); flap&=L<tone.mean()*1.6; flap|=knee
A['BaseColor'][...,:3][flap]=tone; A['Normal'][...,:3][flap]=[128,128,255]; A['HDRPMask'][flap]=ms; B=np.where(gaussian_filter(L,3)>78,255,0); B[flap]=255; # 방탄조끼 · 보호대는 천(나일론)인데 번들거려 녹은 금속처럼 보였다: 매끈함을 낮추고 노멀의 뭉개진 굴곡을 줄이고 짜임을 조금 받게 한다. 헬멧 · 장화는 그대로
with np.errstate(invalid='ignore'): gear=on&(gaussian_filter(L,3)<=78)&(H>.30)&(H<1.60)&~flap
g=gaussian_filter(gear.astype(float),2)*on; A['HDRPMask'][...,3]*=1-.52*g; B=np.maximum(B,g*150)
nn=A['Normal'][...,:3]/127.5-1; lo=np.stack([gaussian_filter(nn[...,i],2.2) for i in range(3)],2); lo[...,:2]*=.6; nn=nn*(1-g[...,None])+lo*g[...,None]; nn/=np.linalg.norm(nn,axis=2,keepdims=True); A['Normal'][...,:3]=(nn+1)*127.5
with np.errstate(invalid='ignore'):   # 새 어깨 덮개 틈으로 비치는 옛 어깨끈 · 깃의 밝은 조각을 장비색으로
    c_=A['BaseColor'][...,:3]; zn=on&(abs(X)<.27)&(H>1.50)&(H<1.735); ref_=on&(abs(X)<.15)&(H>1.30)&(H<1.45)&(Y<0); gc=np.median(c_[ref_],0); l_=c_.mean(2); br=zn&(c_[...,2]-c_[...,0]<14)&(l_>gc.mean()*1.25)&~((H>1.66)&(Y<-.02)); br=binary_dilation(br,iterations=2)&zn; c_[br]=gc*(.9+.1*(l_[br]/l_[br].mean()))[:,None].clip(.8,1.1); print('밝은 조각',br.sum(),gc)
with np.errstate(invalid='ignore'): nk_=gaussian_filter((on&(H>1.43)&(H<1.60)&(abs(X)<.22)).astype(float),4)*on*.85   # 목 둘레 · 어깨끈: 구워진 우글쭈글한 노멀을 편다
A['Normal'][...,:3]=A['Normal'][...,:3]*(1-nk_[...,None])+np.array([128,128,255.])*nk_[...,None]
A['HDRPMask'][...,2]=B; print('천색',tone,'덮개 자리',flap.sum(),'천 비율',cloth.sum()/on.sum())
# 목 둘레 · 어깨끈: 은색 버클 조각이 천으로 잡혀 하늘색 조각으로 흩어졌다 → 2.2cm 둘레 다수결로 천이냐 장비냐를 정하고 조각은 그 색으로
from scipy.spatial import cKDTree
with np.errstate(invalid='ignore'): nz_=on&(H>1.28)&(H<1.615)&(abs(X)<.25)&~((H>1.555)&(Y<-.05))
p_=np.dstack([X,Y,H])[nz_]; lt=(gaussian_filter(L,1)>78)[nz_].astype(float); sub=np.random.default_rng(0).permutation(len(p_))[:80000]; d_,j_=cKDTree(p_[sub]).query(p_,k=48,distance_upper_bound=.022); ok_=np.isfinite(d_); vt=(np.r_[lt[sub],0.][j_]*ok_).sum(1)/np.maximum(ok_.sum(1),1)
isc=np.zeros((N,N),bool); isc[nz_]=vt>.80; isg=np.zeros((N,N),bool); isg[nz_]=vt<.30; strap=on&np.isin(np.sign(np.nan_to_num(Y)),(-1,))&(abs(np.nan_to_num(X))>.075)&(abs(np.nan_to_num(X))<.185)&(np.nan_to_num(H)>1.395)&(np.nan_to_num(H)<1.56); strap|=on&(np.nan_to_num(Y)<0)&(abs(np.nan_to_num(X))<.185)&(np.nan_to_num(H)>1.395)&(np.nan_to_num(H)<1.502); isg|=strap; isc&=~strap; gt=np.median(C[isg&(L<78)],0); w1=isg&(L>72); w2=isc&((L<84)|(L>125)); A['BaseColor'][...,:3][w1]=gt; A['BaseColor'][...,:3][w2]=tone; A['HDRPMask'][w2]=ms; A['Normal'][...,:3][w1|w2]=[128,128,255]; L=A['BaseColor'][...,:3].mean(2); print('목 둘레 고침: 장비색',w1.sum(),'천색',w2.sum())
with np.errstate(invalid='ignore'): sh_=on&(abs(X)>.10)&(abs(X)<.245)&(H>1.45)&(H<1.62)&(L<78); sw=gaussian_filter(sh_.astype(float),2)*sh_; sg=np.median(A['BaseColor'][...,:3][sh_],0); A['BaseColor'][...,:3]+=(sg-A['BaseColor'][...,:3])*(.8*sw)[...,None]; A['Normal'][...,:3]+=(np.array([128,128,255.])-A['Normal'][...,:3])*(.8*sw)[...,None]; print('어깨끈 얼룩',sh_.sum())
# 옷 색: 회색 한 가지라 점토처럼 보였다 → 옅은 청회색 천에 얼룩 · 때, 팔 보호대는 조끼처럼 어둡게
q3=np.nan_to_num(np.dstack([X,Y,H])); bl=sum(np.sin(q3@np.array(k)*f+p) for k,f,p in (((1,.6,.4),19,.3),((-.5,1,.7),27,1.9),((.3,-.8,1),41,4.1),((.9,.2,-.6),63,2.2)))/4
with np.errstate(invalid='ignore'):
    seam_=binary_dilation((gaussian_filter(L,3)>78)|flap,iterations=9); seam_=~binary_dilation(~seam_,iterations=9); cl=gaussian_filter((on&(seam_|((H>.22)&(H<1.0)))&(H<1.62)).astype(float),1.5); guard=gaussian_filter((on&(abs(X)>.598)&(abs(X)<.775)&(H>1.2)).astype(float),1.5); low=np.clip((.42-np.nan_to_num(H))/.30,0,1)*(np.nan_to_num(H)>.1); kn=np.exp(-((np.nan_to_num(H)-.60)/.09)**2)
wt=np.maximum(gaussian_filter(on.astype(float),1.5),1e-3); cl=(cl/wt).clip(0,1)*on; guard=(guard/wt).clip(0,1)*on; cl*=(1-guard)*(1-gaussian_filter(isg.astype(float),1.2))*np.clip(1-np.clip((np.nan_to_num(H)-1.495)/.012,0,1)*np.clip((.135-abs(np.nan_to_num(X)))/.015,0,1),0,1); tint=np.array([.80,.86,.95])*(1+.10*bl-.20*low-.08*kn)[...,None]+np.array([.06,.03,-.03])*low[...,None]; A['BaseColor'][...,:3]*=1+(tint-1)*cl[...,None]; A['BaseColor'][...,:3]*=1-.22*guard[...,None]
ii=distance_transform_edt(~on,return_distances=False,return_indices=True); ed=~on   # 펼침 조각 바깥 14화소까지 색을 넓힌다(안 하면 조각 이음선이 실금으로 보인다)
for k in A: A[k][ed]=A[k][ii[0][ed],ii[1][ed]]
for k in A: Image.fromarray(A[k].round().clip(0,255).astype('uint8'),im[k].mode).save(f'{O}/heavyguard_v2_{k}.png')
