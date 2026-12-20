# 감독관형 새 조끼 · 벨트(옛 것은 찢기고 뭉개진 면). 몸통을 광선으로 재어 매끈한 껍질을 만들고, 조끼 모양 · 반사띠를 식으로 반듯하게 자른다
# 몸 정점도 다듬는다: 조끼 밑은 안으로 밀고, 셔츠 · 바지 면은 고른다 → wear_move.txt(옛 자리 → 새 자리 · 법선, ShadowProtocolGuardHands가 읽는다)
# python wear.py 몸.npz(body_npz.py) 나갈.npz 나갈_move.txt   좌표 = 모델(Blender: +x 왼쪽, -y 앞, z 위) m
import numpy as np,sys
from scipy.ndimage import gaussian_filter
from scipy.sparse import coo_matrix
z=np.load(sys.argv[1]); P,T=z['P'],z['T']; CY=.02; Z0,Z1=1.052,1.30; NT,N1,N2=112,28,36; rad=np.radians
th=np.arange(NT)*2*np.pi/NT; zl=np.linspace(Z0,Z1,N1); ph=rad(np.linspace(0,84,N2+1)[1:])
O=np.array([[0,CY,h] for h in zl]+[[0,CY,Z1]]*N2); EL=np.r_[np.zeros(N1),ph]
D=np.stack([np.sin(th)[None]*np.cos(EL)[:,None],-np.cos(th)[None]*np.cos(EL)[:,None],np.repeat(np.sin(EL)[:,None],NT,1)],2)   # th=0 앞
def far(org,dirs,tri):   # 가장 바깥에서 맞는 거리
    a,e1,e2=tri[:,0],tri[:,1]-tri[:,0],tri[:,2]-tri[:,0]; R=np.full(len(org),np.nan)
    for i in range(len(org)):
        h=np.cross(dirs[i],e2); d=(e1*h).sum(1); ok=abs(d)>1e-12; f=np.where(ok,1/np.where(ok,d,1),0); s=org[i]-a; u=f*(s*h).sum(1); q=np.cross(s,e1); v=f*(q@dirs[i]); t=f*(e2*q).sum(1); k=ok&(u>=0)&(v>=0)&(u+v<=1)&(t>0)
        if k.any(): R[i]=t[k].max()
    return R
tri=P[T]; c=tri.mean(1); gear=(abs(c[:,0])>.158)&(c[:,1]<.014)&(c[:,2]<1.25)&(c[:,2]>.88); scrap=(c[:,0]<-.183)&(c[:,1]>.07)&(c[:,2]<1.06)&(c[:,2]>.97)
tb=tri[(abs(c[:,0])<.30)&(c[:,2]>.95)&~gear&~scrap]; nr=N1+N2
R=far(np.repeat(O,NT,0),D.reshape(-1,3),tb).reshape(nr,NT); H=O[:,None]+D*R[...,None]; bad=np.isnan(R)
x,y,h=H[...,0],H[...,1],H[...,2]; front=y<.03
bad|=(abs(x)>.232)|(h>1.555)|(front&(abs(x)<.100)&(h>1.415))|(~front&(abs(x)<.092)&(h>1.505))|(front&(abs(x)<.022))
bad[:N1]|=zl[:,None]<1.098; bad[:N1]|=(abs(D[:N1,:,0])>.62)&(D[:N1,:,1]<.05)&(zl[:,None]<1.245)   # 옛 밑단 · 무전기 자리는 둘레에서 이어 채운다
def fill(R,bad,it=6000):
    R=R.copy(); R[bad]=np.nanmedian(R[~bad]); 
    for _ in range(it):
        Q=np.pad(R,((1,1),(0,0)),'edge'); Q=np.pad(Q,((0,0),(1,1)),'wrap'); A=(Q[:-2,1:-1]+Q[2:,1:-1]+Q[1:-1,:-2]+Q[1:-1,2:])/4; R[bad]=A[bad]
    return R
def smooth(R,s): return gaussian_filter(R,s,mode=('nearest','wrap'))
R=fill(R,bad); R=smooth(R,(1.6,1.6)); G=O[:,None]+D*(R+.0065)[...,None]
def gridnormal(G):
    a=np.roll(G,-1,1)-np.roll(G,1,1); b=np.gradient(G,axis=0); n=np.cross(a,b); n/=np.linalg.norm(n,axis=2,keepdims=True); return n*np.sign((n*D[:len(G)]).sum(2).mean()) if len(G)==len(D) else n
N=gridnormal(G); idx=np.arange(nr*NT).reshape(nr,NT); a,b=idx[:-1],idx[1:]; r=lambda q:np.roll(q,-1,1)
F=np.concatenate([np.stack([a,r(a),r(b)],2).reshape(-1,3),np.stack([a,r(b),b],2).reshape(-1,3)]); V=np.c_[G.reshape(-1,3),N.reshape(-1,3),np.tile(th,nr)]   # 자리 · 법선 · 둘레각
f0=V[F]; g=np.cross(f0[:,1,:3]-f0[:,0,:3],f0[:,2,:3]-f0[:,0,:3]); 
if (g*f0[:,0,3:6]).sum()<0: F=F[:,::-1]
sm=lambda t:(lambda u:u*u*(3-2*u))(np.clip(t,0,1))
# ---- 조끼 모양(양수 = 조끼) ----
def region(v):
    x,y,h=abs(v[:,0]),v[:,1],v[:,2]; arm=.170+.9*np.maximum(0,1.40-h)**2+.14*sm((1.315-h)/.055)-x
    vn=np.interp(h,[1.335,1.36,1.40,1.45,1.50,1.60],[-.03,.013,.036,.064,.086,.092]); nf=x-vn
    nb=np.maximum(x-.090,1.515-h); fr=np.clip((y-.0)/.05,0,1); nk=np.where(y<0,nf,np.where(y>.05,nb,nf*(1-fr)+np.maximum(nb,nf)*fr)); return np.minimum(arm,nk)
def clip(V,F,fv):   # fv>0 쪽과 아닌 쪽으로 자른다(새 정점은 선 위)
    V=list(V); ed={}; pos=[];neg=[]
    def cut(i,j):
        k=(min(i,j),max(i,j))
        if k not in ed: t=fv[i]/(fv[i]-fv[j]); q=V[i]*(1-t)+V[j]*t; V.append(q); ed[k]=len(V)-1
        return ed[k]
    for t in F:
        s=[fv[i]>0 for i in t]
        if all(s): pos.append(t); continue
        if not any(s): neg.append(t); continue
        k=[i for i in range(3) if s[i]!=s[(i+1)%3] and s[i]!=s[(i+2)%3]][0]; a,b,c=t[k],t[(k+1)%3],t[(k+2)%3]; p,q=cut(a,b),cut(a,c)
        one=[(a,p,q)]; two=[(p,b,c),(p,c,q)]; (pos if s[k] else neg).extend(one); (neg if s[k] else pos).extend(two)
    return np.array(V),np.array(pos).reshape(-1,3),np.array(neg).reshape(-1,3)
# 이음새(둘레각 0/2π) 보정: 각은 자른 뒤 자리로 다시 잰다
def split(V,F,funcs):   # [(재질, 식)] 앞의 것이 이긴다
    out=[]
    for m,fn in funcs: V,a,F=clip(V,F,fn(V)); out.append((m,a))
    out.append(('VestOrange',F)); return V,out
V,F,_=clip(V,F,region(V))
B1,B2=(1.187,.0235),(1.118,.0235)
band=lambda q:(lambda v:q[1]-abs(v[:,2]-q[0]))
def vert(v): h=v[:,2]; cx=.098+.034*np.clip((h-1.21)/.29,0,1.2); return np.where(h>1.187,.0235-abs(abs(v[:,0])-cx),-1)
def zipf(v): return np.where((v[:,1]<0)&(v[:,2]<1.40),.0085-abs(v[:,0]),-1)
V,parts=split(V,F,[('VestTrim',zipf),('VestSilver',band(B1)),('VestSilver',band(B2)),('VestSilver',vert)])
alls=np.concatenate([f for _,f in parts]); e=np.concatenate([alls[:,[0,1]],alls[:,[1,2]],alls[:,[2,0]]]); K={}
for i,j in e: K[(i,j)]=1
# 잘린 정점 겹침 합치기(테두리 찾기용)
_,w=np.unique(np.round(V[:,:3]*1e5).astype(int),axis=0,return_inverse=True); w=w.ravel(); es={(w[i],w[j]) for i,j in e if w[i]!=w[j]}; bd={i:j for i,j in es if (j,i) not in es}; rep=np.zeros(w.max()+1,int); rep[w]=np.arange(len(w)); loops=[]
while bd:
    s=next(iter(bd)); L=[s]; 
    while L[-1] in bd:
        n=bd.pop(L[-1])
        if n==s: break
        L.append(n)
    if len(L)>12: loops.append(rep[L])
def tube(pts,nrm,r,k=10,closed=True):
    n=len(pts); d=np.r_[0,np.cumsum(np.linalg.norm(np.diff(np.r_[pts,pts[:1]],axis=0),axis=1))]; m=max(24,int(d[-1]/.009)); s=np.arange(m)*d[-1]/m; q=np.c_[np.r_[pts,pts[:1]],np.r_[nrm,nrm[:1]]]; q=np.stack([np.interp(s,d,q[:,i]) for i in range(6)],1)
    q=gaussian_filter(q,(2.2,0),mode='wrap'); c,nn=q[:,:3],q[:,3:]; t=np.roll(c,-1,0)-np.roll(c,1,0); t/=np.linalg.norm(t,axis=1,keepdims=True); nn-=t*(nn*t).sum(1,keepdims=True); nn/=np.linalg.norm(nn,axis=1,keepdims=True); bi=np.cross(t,nn); a=np.arange(k)*2*np.pi/k
    dirs=nn[:,None]*np.sin(a)[None,:,None]*.62+bi[:,None]*np.cos(a)[None,:,None]*1.35; X=c[:,None]+dirs*r; nd=nn[:,None]*np.sin(a)[None,:,None]*1.35+bi[:,None]*np.cos(a)[None,:,None]*.62; nd/=np.linalg.norm(nd,axis=2,keepdims=True)
    I=np.arange(m*k).reshape(m,k); J=np.roll(I,-1,0); f=np.concatenate([np.stack([I,np.roll(I,-1,1),np.roll(J,-1,1)],2).reshape(-1,3),np.stack([I,np.roll(J,-1,1),J],2).reshape(-1,3)]); Xf=X.reshape(-1,3); nf=nd.reshape(-1,3); g=np.cross(Xf[f[:,1]]-Xf[f[:,0]],Xf[f[:,2]]-Xf[f[:,0]])
    if (g*nf[f[:,0]]).sum()<0: f=f[:,::-1]
    return np.c_[Xf,nf,np.zeros(len(Xf))],f
for L in loops:
    tv,tf=tube(V[L,:3],V[L,3:6],.0052); parts.append(('VestTrim',tf+len(V))); V=np.r_[V,tv]; print('테두리',len(L),'z %.3f~%.3f x %.3f~%.3f'%(tv[:,2].min(),tv[:,2].max(),tv[:,0].min(),tv[:,0].max()))
# 지퍼 이: 앞 가운데 볼록한 줄
zz=np.linspace(Z0+.004,1.338,36); fr=np.array([np.interp(0,[0],[0])]); cy=[]
col=G[:,0]; cy=np.interp(zz,col[:,2],col[:,1]); zp=np.c_[np.zeros_like(zz),cy-.0012,zz]
def strip(c,hw,dep):   # 세로로 긴 볼록 띠
    n=len(c); a=np.linspace(0,np.pi,7); X=c[:,None]+np.stack([np.cos(a)*hw,-np.sin(a)*dep,0*a],1)[None]; nn=np.tile(np.stack([np.cos(a)/hw,-np.sin(a)/dep,0*a],1)[None],(n,1,1)); nn/=np.linalg.norm(nn,axis=2,keepdims=True); I=np.arange(n*7).reshape(n,7); f=np.concatenate([np.stack([I[:-1,:-1],I[:-1,1:],I[1:,1:]],2).reshape(-1,3),np.stack([I[:-1,:-1],I[1:,1:],I[1:,:-1]],2).reshape(-1,3)]); X=X.reshape(-1,3); nn=nn.reshape(-1,3); g=np.cross(X[f[:,1]]-X[f[:,0]],X[f[:,2]]-X[f[:,0]]); f=f if (g*nn[f[:,0]]).sum()>0 else f[:,::-1]; return np.c_[X,nn,np.zeros(len(X))],f
tv,tf=strip(zp,.0036,.0034); parts.append(('Holster',tf+len(V))); V=np.r_[V,tv]
# ---- 벨트: 허리 단면을 둥글게 이은 띠 ----
zb=np.array([1.008,1.0105,1.016,1.034,1.050,1.0555,1.058]); off=np.array([.0005,.0045,.0062,.0066,.0062,.0045,.0005]); tz=np.array([1.015,1.03,1.045]); tw=tri[(abs(c[:,0])<.30)&(c[:,2]>.9)&(c[:,2]<1.1)&~gear&~scrap]
Rb=np.array([far(np.repeat([[0,CY,q]],NT,0),np.c_[np.sin(th),-np.cos(th),0*th],tw) for q in tz]); bb=np.isnan(Rb)|((abs(np.sin(th))>.60)&(-np.cos(th)<.10))[None]; Rb=np.median(fill(Rb,bb),0); pts=np.c_[np.sin(th)*Rb,CY-np.cos(th)*Rb]
from scipy.spatial import ConvexHull
hp=pts[ConvexHull(pts).vertices]; dr=np.c_[np.sin(th),-np.cos(th)]
def hull(d):
    best=0
    for i in range(len(hp)):
        a,b=hp[i]-[0,CY],hp[(i+1)%len(hp)]-[0,CY]; M=np.array([d,a-b]).T
        if abs(np.linalg.det(M))<1e-12: continue
        t,u=np.linalg.solve(M,a)
        if -1e-6<=u<=1+1e-6 and t>0: best=max(best,t)
    return best
Rh=gaussian_filter(np.array([hull(d) for d in dr]),1.5,mode='wrap'); X=np.stack([np.stack([dr[:,0]*(Rh+o),CY+dr[:,1]*(Rh+o),np.full(NT,q)],1) for q,o in zip(zb,off)]); a=np.roll(X,-1,1)-np.roll(X,1,1); b=np.gradient(X,axis=0); n=np.cross(a,b); n/=np.maximum(np.linalg.norm(n,axis=2,keepdims=True),1e-9); n*=np.sign((n[3]*np.c_[dr,0*th]).sum()); I=np.arange(len(zb)*NT).reshape(len(zb),NT); r=lambda q:np.roll(q,-1,1); f=np.concatenate([np.stack([I[:-1],r(I[:-1]),r(I[1:])],2).reshape(-1,3),np.stack([I[:-1],r(I[1:]),I[1:]],2).reshape(-1,3)]); Xf,nf=X.reshape(-1,3),n.reshape(-1,3); g=np.cross(Xf[f[:,1]]-Xf[f[:,0]],Xf[f[:,2]]-Xf[f[:,0]]); f=f if (g*nf[f[:,0]]).sum()>0 else f[:,::-1]
bV,bF=np.c_[Xf,nf,np.zeros(len(Xf))],f
out={}
def pack(name,V,parts):
    ms=sorted({m for m,_ in parts}); F=np.concatenate([f for _,f in parts]); M=np.concatenate([np.full(len(f),ms.index(m)) for m,f in parts]); u,inv=np.unique(F,return_inverse=True); out[name+'_V']=V[u,:3]; out[name+'_N']=V[u,3:6]; out[name+'_F']=inv.reshape(-1,3); out[name+'_M']=M; out[name+'_names']=np.array(ms); print(name,'정점',len(u),'삼각형',len(F),ms)
pack('Vest',V,parts); pack('Belt',bV,[('Strap',bF)]); out['buckle']=np.array([0,CY-(Rh[0]+.0066),1.033])
# ---- 몸 정점 ----
n=len(P); e=np.r_[T[:,:2],T[:,1:],T[:,[2,0]]]; A=coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),(n,n)).tocsr(); A=((A+A.T)>0).astype(float); dg=np.asarray(A.sum(1)).ravel(); Q=P.copy(); ax=abs(P[:,0]); h=P[:,2]
gearv=(ax>.158)&(P[:,1]<.016)&(h<1.25)&(h>.88); w=np.zeros(n)
w=np.maximum(w,.55*sm((ax-.135)/.03)*sm((.455-ax)/.02)*(h>1.2)); w=np.maximum(w,.40*sm((h-.16)/.05)*sm((1.045-h)/.02)*(ax<.40)); w=np.maximum(w,.6*(h>1.05)*(h<1.42)*(ax<.16)*(1-((P[:,1]<0)&(h>1.33)&(ax<.10)))); w=np.maximum(w,.55*sm((h-1.40)/.02)*sm((1.565-h)/.015)*sm((.16-ax)/.02)*~((P[:,1]<-.062)&(h>1.50))); w[gearv]=0   # 마지막: 찢긴 깃
seam=sm((ax-.14)/.02)*sm((.235-ax)/.03)*(h>1.3)
for k in range(26):
    L=np.asarray(A@Q)/dg[:,None]-Q; ww=w*(seam if k>=9 else 1); Q+=L*ww[:,None]; L=np.asarray(A@Q)/dg[:,None]-Q; Q-=L*(ww*.80)[:,None]   # 줄어들지 않게 되돌림을 섞는다
def shellR(q):   # 그 방향의 껍질 반지름
    low=q[:,2]<=Z1; d=q-[0,CY,0]; th_=np.arctan2(d[:,0],-d[:,1])%(2*np.pi); rr=np.hypot(d[:,0],d[:,1]); el=np.arctan2(q[:,2]-Z1,rr); row=np.where(low,(q[:,2]-Z0)/(Z1-Z0)*(N1-1),N1-1+np.degrees(el)/(84/N2)); from scipy.ndimage import map_coordinates
    RR=np.pad(R+.0065,((0,0),(0,1)),'wrap'); val=map_coordinates(RR,[np.clip(row,0,nr-1),th_/(2*np.pi)*NT],order=1); org=np.c_[np.zeros(len(q)),np.full(len(q),CY),np.where(low,q[:,2],Z1)]; return val,org
val,org=shellR(Q); d=Q-org; rr=np.linalg.norm(d,axis=1); ok=(ax<.24)&(h>1.047)&(h<1.56)&~gearv; cov=ok*sm((region(Q)-.004)/.012); lim=np.minimum(rr,val-.0095); Q=org+d/np.maximum(rr,1e-6)[:,None]*(rr*(1-cov)+lim*cov)[:,None]
# 벨트 밑: 벨트보다 안쪽으로
d2=Q[:,:2]-[0,CY]; r2=np.hypot(*d2.T); t2=(np.arctan2(d2[:,0],-d2[:,1])%(2*np.pi))/(2*np.pi)*NT; lb=np.interp(t2,np.arange(NT+1),np.r_[Rh,Rh[:1]])-.001; k=(h>1.004)&(h<1.075)&(r2>lb)&~gearv&(ax<.215); Q[k,:2]=[0,CY]+d2[k]/r2[k,None]*lb[k,None]; print('벨트 밑으로',k.sum())
sc=(P[:,0]<-.183)&(P[:,1]>.07)&(h<1.06)&(h>.97); Q[sc]=np.array([0,.03,1.0])+(P[sc]-P[sc].mean(0))*.05; print('떠 있는 조각',sc.sum())
# 무전기 · 주머니: 새 상자 속으로(kit.py와 같은 치수)
BX=[(0.1745,-0.0916,0.710,-0.704,.0330,.957,1.128,.050),(-.2260,-.0520,-.860,-.510,.0400,.908,1.092,.068)]; out['boxes']=np.array(BX)
# 옛 무전기 · 주머니 정점은 몸 표면 높이로 눌러 넣는다(상자 속에 넣으면 조끼까지 잇는 삼각형이 가시처럼 튀어나온다)
tk=gearv.copy(); val,org=shellR(Q); d=Q-org; rr=np.linalg.norm(d,axis=1); up=tk&(h>1.05); Q[up]=(org+d/np.maximum(rr,1e-6)[:,None]*np.minimum(rr,val-.0095)[:,None])[up]
zh=np.linspace(.80,1.0,11); th3=P[T]; hs=(h<1.06)&(h>.74)&(ax<.30); tl=th3[(c[:,2]<1.04)&(c[:,2]>.76)&(abs(c[:,0])<.30)&~gear&~scrap]
Rl=np.array([far(np.repeat([[0,CY,q]],NT,0),np.c_[np.sin(th),-np.cos(th),0*th],tl) for q in zh]); side=abs(np.sin(th))>.60; bl=np.isnan(Rl)|((side&(-np.cos(th)<.75)&(-np.cos(th)>-.12))[None]&(zh>.885)[:,None]); Rl=np.vstack([Rl,Rh[None]]); bl=np.vstack([bl,np.zeros((1,NT),bool)]); Rl=smooth(fill(Rl,bl),(.7,1.2))
from scipy.ndimage import map_coordinates
d2=Q[:,:2]-[0,CY]; r2=np.hypot(*d2.T); t2=(np.arctan2(d2[:,0],-d2[:,1])%(2*np.pi))/(2*np.pi)*NT; row=np.interp(h,np.r_[zh,1.03],np.arange(12.)); lb=map_coordinates(np.pad(Rl,((0,0),(0,1)),'wrap'),[row,t2],order=1)-.003; dn=tk&~up; Q[dn,:2]=([0,CY]+d2/np.maximum(r2,1e-6)[:,None]*np.minimum(r2,lb)[:,None])[dn]; print('눌러 넣음',up.sum(),dn.sum())
# 옛 무전기 자리: 눌러 넣은 면이 접혀 뒤집혔다(검은 세모) → 가장자리를 붙잡고 고르게 펴서(조화 사상) 다시 몸 표면에 얹는다
from scipy.sparse import coo_matrix
kw=np.unique(P.round(5),axis=0,return_inverse=True)[1].ravel(); nw=kw.max()+1; TW=kw[T]; ew=np.r_[TW[:,:2],TW[:,1:],TW[:,[2,0]]]; Aw=coo_matrix((np.ones(len(ew)),(ew[:,0],ew[:,1])),(nw,nw)).tocsr(); Aw=((Aw+Aw.T)>0).astype(float); dw=np.asarray(Aw.sum(1)).ravel().clip(1); first=np.unique(kw,return_index=True)[1]; QW=Q[first].copy()
rg=np.zeros(nw); rg[kw[tk]]=1
for _ in range(3): rg=np.maximum(rg,(Aw@rg>0))
hw=P[first][:,2]; rg=(rg>0)&(abs(P[first][:,0])>.06)&(hw>.86)&(hw<1.16)
for _ in range(3000): LQ=np.asarray(Aw@QW)/dw[:,None]; QW[rg]=LQ[rg]
d2=QW[:,:2]-[0,CY]; r2=np.hypot(*d2.T); t2=(np.arctan2(d2[:,0],-d2[:,1])%(2*np.pi))/(2*np.pi)*NT; row=np.interp(QW[:,2],np.r_[zh,1.03],np.arange(12.)); lb=map_coordinates(np.pad(Rl,((0,0),(0,1)),'wrap'),[row,t2],order=1)-.003; lo=rg&(QW[:,2]<1.05); nb=(np.asarray(Aw@(~rg).astype(float))>0); wd=np.where(nb,.35,1.)[:,None]
QW[lo,:2]=(QW[:,:2]*(1-wd)+([0,CY]+d2/np.maximum(r2,1e-6)[:,None]*lb[:,None])*wd)[lo]; m_=rg[kw]; Q[m_]=QW[kw][m_]; print('옛 무전기 자리 편 정점',m_.sum())
# 팔꿈치: 소매를 6.5cm 줄이고 접혀 있던 천 정점을 매끈한 팔 면 위로 모은다(굽히면 아래팔이 소매를 뚫었다)
arm=(ax>=.362)&(ax<.477)&(h>1.2); AN=np.zeros((n,3)); aa=np.arange(48)*2*np.pi/48
for s in (1,-1):
    ta=P[T]; ta=ta[(ta[:,:,0].mean(1)*s>.44)&(ta[:,:,0].mean(1)*s<.53)]; c1=np.array([.0640,1.4150]); r1=far(np.tile([s*.484,*c1],(48,1)),np.c_[0*aa,np.cos(aa),np.sin(aa)],ta); r1=gaussian_filter(np.where(np.isnan(r1),np.nanmedian(r1),r1),1,mode='wrap'); k=arm&(P[:,0]*s>0); x=ax[k]; u=sm((.484-x)/.115); cc=c1+(np.array([.0635,1.4045])-c1)*u[:,None]
    d=P[k,1:]-cc; an=np.arctan2(d[:,1],d[:,0]); r=np.interp(an%(2*np.pi),np.r_[aa,2*np.pi],np.r_[r1,r1[:1]])*(1-u)+.0600*u; dd=np.c_[np.cos(an),np.sin(an)]; Q[k]=np.c_[P[k,0],cc+dd*r[:,None]]; AN[k]=np.c_[0*an,dd]; print('팔',s,k.sum(),'손목쪽 반지름',r1.min().round(3),r1.max().round(3))
f=Q[T]; fn=np.cross(f[:,1]-f[:,0],f[:,2]-f[:,0]); NV=np.zeros((n,3)); [np.add.at(NV,T[:,i],fn) for i in range(3)]
if ((z['N'].mean(1))*fn).sum()<0: NV=-NV
NV/=np.maximum(np.linalg.norm(NV,axis=1,keepdims=True),1e-12); NV[arm]=AN[arm]; mv=(np.linalg.norm(Q-P,axis=1)>2e-5)|arm; print('옮긴 정점',mv.sum(),'최대 %.1fmm'%(np.linalg.norm(Q-P,axis=1)[~sc].max()*1000))
np.savetxt(sys.argv[3],np.c_[P,Q,NV,np.maximum(cov,tk),tk][mv],fmt='%.6f'); out['BQ']=Q; out['BT']=T; out['reg']=region(P); np.savez(sys.argv[2],**out)
