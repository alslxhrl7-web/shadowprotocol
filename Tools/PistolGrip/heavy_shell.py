# 중무장 새 부품: 방탄조끼 아랫몸통(옆구리 띠 · 앞뒤 판) · 벨트 · 무릎보호대. 몸을 광선으로 재어 매끈한 껍질을 만든다(옛 것은 뭉개진 면)
# python heavy_shell.py 몸.npz 나갈_kit.npz 나갈_shell.npz(몸을 눌러 넣을 반지름)
import numpy as np,sys
from scipy.ndimage import gaussian_filter
z=np.load(sys.argv[1]); P,T=z['P'],z['T']; tri=P[T]; c=tri.mean(1); out={}; sh={}
def far(o,d,tr):
    a,e1,e2=tr[:,0],tr[:,1]-tr[:,0],tr[:,2]-tr[:,0]; R=np.full(len(o),np.nan)
    for i in range(len(o)):
        h=np.cross(d[i],e2); q=(e1*h).sum(1); ok=abs(q)>1e-12; f=np.where(ok,1/np.where(ok,q,1),0); s=o[i]-a; u=f*(s*h).sum(1); w=np.cross(s,e1); v=f*(w@d[i]); t=f*(e2*w).sum(1); k=ok&(u>=0)&(v>=0)&(u+v<=1)&(t>0)
        if k.any(): R[i]=t[k].max()
    return R
def fill(R,bad,it=5000):
    R=R.copy(); R[bad]=np.nanmedian(R[~bad])
    for _ in range(it): q=np.pad(R,((1,1),(0,0)),'edge'); q=np.pad(q,((0,0),(1,1)),'wrap'); A=(q[:-2,1:-1]+q[2:,1:-1]+q[1:-1,:-2]+q[1:-1,2:])/4; R[bad]=A[bad]
    return R
NA=144; th=np.arange(NA)*2*np.pi/NA; U=np.c_[np.sin(th),-np.cos(th),0*th]; deg=np.degrees(th); dd=np.minimum(deg,360-deg)   # th=0 앞, + = 왼쪽
def samp(R,hs,h,t):   # 반지름 표에서 값 읽기
    from scipy.ndimage import map_coordinates
    h,t=np.broadcast_arrays(np.asarray(h,float),np.asarray(t,float)); sp=h.shape; return map_coordinates(np.c_[R,R[:,:1]],[np.interp(h.ravel(),hs,np.arange(len(hs))),(t.ravel()%(2*np.pi))/(2*np.pi)*NA],order=1).reshape(sp)
def grid(zn,tn,cen,Rf,of,mf,close=True):   # zn 행 높이, tn 열 각, of(z,t) 두께, mf(z,t) 재질
    zn=np.r_[zn[0],zn,zn[-1]] if close else zn; n,m=len(zn),len(tn); ZZ,TT=np.meshgrid(zn,tn,indexing='ij'); o=of(ZZ,TT)
    if close: o[0]=o[-1]=-.006
    r=Rf(ZZ,TT)+o; cx,cy=cen(ZZ); V=np.stack([cx+np.sin(TT)*r,cy-np.cos(TT)*r,ZZ],2).reshape(-1,3); I=np.arange(n*m).reshape(n,m); J=np.roll(I,-1,1); F=np.stack([I[:-1],J[:-1],J[1:],I[1:]],2).reshape(-1,4)
    zc=((zn[:-1]+zn[1:])/2)[:,None]; t2=np.r_[tn[1:],tn[0]+2*np.pi]; tc=((tn+t2)/2)[None]; return V,F,mf(*np.broadcast_arrays(zc,tc)).reshape(-1)
MS=['Nylon','Strap','Holster','Polymer']
def put(name,L):
    V=[];F=[];M=[];k=0
    for v,f,m in L: V.append(v); F.append(f+k); M.append(m); k+=len(v)
    out[name+'_V']=np.concatenate(V); out[name+'_F']=np.concatenate(F); out[name+'_M']=np.concatenate(M); print(name,'면',len(out[name+'_F']))
# ---- 몸통 ----
CY=.012; hs=np.linspace(1.04,1.46,43); body=tri[(abs(c[:,0])<.27)&(c[:,2]>1.0)&(c[:,2]<1.5)&~((abs(c[:,0])>.222)&(c[:,2]>1.36))]
R=np.array([far(np.tile([0,CY,h],(NA,1)),U,body) for h in hs]); bad=np.isnan(R)
bad|=((hs<1.275)[:,None]&(dd>42)[None]&(dd<150)[None])|((hs>1.175)&(hs<1.395))[:,None]&((dd>24)&(dd<150))[None]|((hs>1.075)&(hs<1.205))[:,None]&True   # 주머니 · 통 · 벨트 자리
bad|=((hs>1.40)[:,None]&((dd>45)&(dd<135))[None])
# 기둥: 앞뒤 판(깨끗함), 허리 아래 1.04~1.075 앞뒤, 옆은 1.40 높이의 몸폭
R[:4,:]=np.where(((dd<42)|(dd>150))[None],R[:4],np.nan); side=np.interp(dd,[0,42,90,150,180],[np.nanmedian(R[0,dd<20]),.165,.185,.165,np.nanmedian(R[0,dd>170])]); R[0]=side; bad[0]=False
top=np.interp(dd,[0,30,60,90,120,150,180],[.176,.186,.196,.200,.196,.180,.168]); k=(hs>1.395)&(hs<1.405); R[k]=np.where(bad[k]|((dd>30)&(dd<145))[None],top[None],R[k]); bad[k]=False
R=gaussian_filter(fill(R,bad),(1.6,1.8),mode=('nearest','wrap')); R985=far(np.tile([0,CY,.985],(NA,1)),U,tri[(abs(c[:,0])<.30)&(c[:,2]>.9)&(c[:,2]<1.05)]); R985=gaussian_filter(np.where(np.isnan(R985),R[0],R985),3,mode='wrap'); sh['hip']=R985; print('골반 앞/옆/뒤',R985[[0,36,72]].round(3))
sh['R']=R; sh['hs']=hs; sh['CY']=CY; print('몸통 반지름 앞/옆/뒤',R[20,0].round(3),R[20,36].round(3),R[20,72].round(3))
Rt=lambda Z,A:samp(R,hs,Z,A)
zb,zt=1.160,1.402; e=.0012; webs=[1.186+i*.0385 for i in range(6)]; rows={zb,zb+.003,zt-.003,zt}
for w in webs: rows|={w-.0125-e,w-.0125,w+.0125,w+.0125+e}
slabs=np.linspace(zb+.006,zt-.006,5)
for s in slabs[1:-1]: rows|={s-.0032,s-.0018,s+.0018,s+.0032}
rows|={slabs[0],slabs[0]+.0015,slabs[-1]-.0015,slabs[-1]}; rows=np.array(sorted(rows)); rows=rows[(rows>=zb)&(rows<=zt)]; rows=rows[np.r_[True,np.diff(rows)>3e-4]]
rad=np.radians; PF,PB=31.,44.; cols=set(np.round(np.arange(0,360,3.),3)); 
for a in (PF,-PF,180-PB,180+PB): cols|={(a-.5)%360,(a+.5)%360,(a-1.4)%360,(a+1.4)%360}
st=[a for a in np.arange(0,360,12.) if min(a,360-a)>PF+4 and abs(a-180)>PB+4]
for a in st: cols|={a-.9,a-.5,a+.5,a+.9}
cols=np.array(sorted(cols)); cols=cols[np.r_[True,np.diff(cols)>.25]]; tn=rad(cols)
def carr(Z,A):
    d=np.degrees(A)%360; f=np.minimum(d,360-d); b=abs(d-180); web=np.zeros_like(Z)
    for w in webs: web=np.maximum(web,np.clip((.0125+e-abs(Z-w))/e,0,1))
    web=web*((Z<zt-.004)&(Z>zb+.002)); stch=np.zeros_like(Z)
    for a in st: stch=np.maximum(stch,np.clip((.9-abs(d-a))/.4,0,1))
    o=.0065+.0030*web*(1-.75*stch); p=np.maximum(np.clip((PF+.5-f)/.9,0,1),np.clip((PB+.5-b)/.9,0,1)); g=np.zeros_like(Z)
    for s in slabs[1:-1]: g=np.maximum(g,np.clip((.0032-abs(Z-s))/.0014,0,1))
    g=np.maximum(g,np.maximum(np.clip((slabs[0]+.0015-Z)/.0015,0,1),np.clip((Z-slabs[-1]+.0015)/.0015,0,1))); return np.where(p>0,(.0065*(1-p)+p*(.0165-.0065*g)),o)
def carm(Z,A):
    d=np.degrees(A)%360; f=np.minimum(d,360-d); b=abs(d-180); web=np.zeros(Z.shape,bool)
    for w in webs: web|=abs(Z-w)<.0126
    return np.where((f<PF+1)|(b<PB+1),0,np.where(web&(Z<zt-.004)&(Z>zb+.002),1,0))
L=[grid(rows,tn,lambda Z:(0*Z,CY+0*Z),Rt,carr,carm)]; put('VestHeavy',L); out['webs']=np.array(webs)
mp=[]
for s in (1,-1):   # 앞 옆 탄창 주머니 셋씩: 가운데 자리(밖 면) · 방향
    for a in (40.5,54.,67.5):
        t=rad(a*s); r=float(Rt(1.27,t))+.030; mp.append([np.sin(t)*r,CY-np.cos(t)*r,np.sin(t),-np.cos(t)])
out['mags']=np.array(mp)
# 벨트
zr=np.array([1.094,1.0965,1.0985,1.1415,1.1435,1.146]); oo=np.array([.002,.0065,.0085,.0085,.0065,.002]); Rb=np.median(R[(hs>1.09)&(hs<1.15)],0); Rb=np.maximum(Rb,gaussian_filter(Rb,3,mode='wrap')); sh['Rb']=Rb
L=[grid(zr,th,lambda Z:(0*Z,CY+0*Z),lambda Z,A:np.interp(A%(2*np.pi),np.r_[th,2*np.pi],np.r_[Rb,Rb[0]]),lambda Z,A:np.interp(Z,zr,oo),lambda Z,A:np.full(Z.shape,1))]; put('BeltHeavy',L); out['buckleH']=np.array([0,CY-(Rb[0]+.0085),1.120])
# ---- 무릎 ----
def cen(s):
    def f(Z): Z=np.asarray(Z,float); return s*np.where(Z>.62,.157-(Z-.62)*.16,.157+(.62-Z)*.087),.008+0*Z+np.where(Z<.62,(.62-Z)*.09,0)
    return f
kh=np.linspace(.42,.76,35)
for s,nm in ((1,'KneeL'),(-1,'KneeR')):
    C=cen(s); leg=tri[(c[:,0]*s>.0)&(c[:,2]>.38)&(c[:,2]<.80)]; R=np.array([far(np.tile([float(C(h)[0]),float(C(h)[1]),h],(NA,1)),U,leg) for h in kh])
    old=R.copy(); bad=np.isnan(R)|((kh>.452)&(kh<.722))[:,None]&(dd<125)[None]|((kh>.545)&(kh<.668))[:,None]; R=gaussian_filter(fill(R,bad),(1.5,2),mode=('nearest','wrap')); R=np.minimum(R,.135); sh['K'+nm]=R; sh['kh']=kh; print(nm,'앞',R[17,0].round(3),'옛 앞',old[17,0].round(3),'뒤',R[17,72].round(3))
    Rk=lambda Z,A,R=R:samp(R,kh,Z,A); L=[]
    for zc in (.640,.548): L.append(grid(np.array([zc-.015,zc-.0138,zc+.0138,zc+.015]),th,C,Rk,lambda Z,A,zc=zc:np.where(abs(Z-zc)>.0145,.0010,.0042),lambda Z,A:np.full(Z.shape,1)))
    # 보호대: 둥근 네모 원판을 다리 앞에 감는다. rho = 중심에서 바깥으로
    rh=np.array([0,.12,.25,.36,.42,.445,.47,.6,.70,.755,.785,.80,.83,.90,.955,.985,1.,1.]); oz=np.array([.0285,.0283,.0277,.0268,.0262,.0238,.0236,.0222,.0206,.0190,.0160,.0105,.0100,.0098,.0092,.0070,.0040,-.006]); mz=[3]*10+[0]*7; K=56; ph=np.arange(K)*2*np.pi/K; q=3.0
    pw=(abs(np.cos(ph))**q+abs(np.sin(ph))**q)**(-1/q); X=rh[:,None]*pw*np.cos(ph); Y=rh[:,None]*pw*np.sin(ph); Z=.594+.118*Y; w=.074*(1-.16*np.clip(-Y,0,1)**2); cx,cy=C(Z); r0=.118; A=X*w/r0
    r=Rk(Z,A)+oz[:,None]+.004*np.exp(-((X/.10)**2))*(rh[:,None]<.75); V=np.stack([cx+np.sin(A)*r,cy-np.cos(A)*r,Z],2); n=len(rh); V=np.concatenate([V[:1,:1].reshape(1,3),V[1:].reshape(-1,3)]); I=1+np.arange((n-1)*K).reshape(n-1,K); J=np.roll(I,-1,1); f=[np.stack([I[0],J[0],J[0]*0,J[0]*0-1],1)]+[np.stack([I[i],I[i+1],J[i+1],J[i]],1) for i in range(n-2)]; m=[np.full(K,mz[0])]+[np.full(K,mz[i+1]) for i in range(n-2)]
    L.append((V,np.concatenate(f),np.concatenate(m))); put(nm,L)
    bk=[]
    for zc in (.640,.548):
        for a in (84.,): t=rad(a*s); x,y=C(zc); r=float(Rk(zc,t))+.0095; bk.append([float(x)+np.sin(t)*r,float(y)-np.cos(t)*r,np.sin(t),-np.cos(t),zc])
    out[nm+'_bk']=np.array(bk)
# ---- 어깨 덮개 + 깃 ---- (옛 어깨끈 덩어리 · 깃은 녹은 듯 뭉개졌다): 가슴 속 한 점에서 쏜 광선으로 바깥을 재고 매끈하게 감싼다
from scipy.ndimage import maximum_filter
MA=192; CC=np.array([0,.02,1.46]); ta=np.arange(MA)*2*np.pi/MA; ad=np.degrees(ta); af=np.minimum(ad,360-ad); es=np.radians(np.arange(-28,70,2.)); t2=tri[(abs(c[:,0])<.20)&(c[:,2]>1.34)&(c[:,2]<1.70)]
Rs=np.array([far(np.tile(CC,(MA,1)),np.c_[np.sin(ta)*np.cos(e),-np.cos(ta)*np.cos(e),np.full(MA,np.sin(e))],t2) for e in es]); E2,A2=np.meshgrid(np.degrees(es),af,indexing='ij')
x2=np.abs(Rs*np.cos(np.radians(E2))*np.sin(ta)[None]); lim=np.interp(af,[0,30,60,90,180],[34,38,50,55,57])[None]; bd=np.isnan(Rs)|(x2>.188)|(E2>lim); Rs=fill(Rs,bd,3000); Rs=.5*Rs+.5*np.minimum(maximum_filter(Rs,(3,5),mode=('nearest','wrap')),Rs+.02); Rs=gaussian_filter(Rs,(2.2,3.2),mode=('nearest','wrap')); sh['yokeR']=Rs
from scipy.ndimage import map_coordinates
def yr(e,t): return map_coordinates(np.c_[Rs,Rs[:,:1]],[np.interp(e,es,np.arange(len(es))),(t%(2*np.pi))/(2*np.pi)*MA],order=1)
ss=lambda q:np.clip(q,0,1)**2*(3-2*np.clip(q,0,1)); e0=np.radians(-19+66*ss((abs(np.sin(ta))-.70)/.28)); e1=np.radians(np.interp(af,[0,30,60,90,180],[38,42,55,60,64])); e0=gaussian_filter(e0,2,mode='wrap'); e1=gaussian_filter(e1,3,mode='wrap')
f=np.r_[0,0,.012,.035,.045,np.linspace(.06,.95,44),.965,1.]; n=len(f); of=np.r_[-.012,.004,.0085,.0085,.0060,np.full(44,.0060),.0060,.0050]; V=[]; 
for i in range(n):
    e=e0+(e1-e0)*f[i]; r=yr(e,ta); X=r*np.cos(e)*np.sin(ta); Yy=CC[1]-r*np.cos(e)*np.cos(ta); pad=ss((.036-abs(abs(X)-.128))/.006)
    q=np.clip(.5-abs(((Yy+.006)/.042)%1-.5)*1.0,0,.5)*.042; seam=1-.55*np.clip(1-q/.0035,0,1); o=of[i]+(.0075*pad*seam if 5<=i<n-2 else 0); r=r+o; V.append(np.c_[r*np.cos(e)*np.sin(ta),CC[1]-r*np.cos(e)*np.cos(ta),CC[2]+r*np.sin(e)])
m=[1]*4+[0]*(n-5)
# 깃: 어깨 덮개 끝에서 바깥으로 벌어지며 서고, 안으로 접어 내려온다
bs=V[-1]; rr=np.interp(af,[0,30,60,90,180],[.180,.185,.156,.126,.113]); zz=np.interp(af,[0,30,60,90,180],[1.640,1.642,1.662,1.704,1.738]); rr=gaussian_filter(rr,4,mode='wrap'); zz=gaussian_filter(zz,4,mode='wrap'); tp=np.c_[rr*np.sin(ta),.03-rr*np.cos(ta),zz]; ot=np.c_[np.sin(ta),-np.cos(ta),0*ta]
for k,d in ((.04,.0015),(.10,.004),(.30,.006),(.55,.006),(.78,.005),(.84,.0075),(.96,.0075),(1.,.0045),(1.01,-.001),(.97,-.0055),(.72,-.0065)): V.append(bs+(tp-bs)*k+ot*d); m.append(1 if k>.80 else 0)
bk=[]   # 어깨끈 버클 · 가슴 부착띠 자리: 중심 · 바깥 방향 · 세로 방향
for a_,e_ in ((39,-4.),(-39,-4.),(0,4.),(0,-5.)):
    t=np.array([np.radians(a_)]); g=lambda e,t:(lambda r:np.array([r*np.cos(e)*np.sin(t),CC[1]-r*np.cos(e)*np.cos(t),CC[2]+r*np.sin(e)]).reshape(3))(yr(np.array([e]),t)); e=np.radians(e_); p=g(e,t); up=g(e+.06,t)-g(e-.06,t); up/=np.linalg.norm(up); sd=g(e,t+.06)-g(e,t-.06); sd/=np.linalg.norm(sd); nr=np.cross(sd,up); nr*=np.sign(nr@(p-CC)); bk.append(np.r_[p,nr/np.linalg.norm(nr),up])
out['yokeB']=np.array(bk)
V=np.array(V); n=len(V); I=np.arange(n*MA).reshape(n,MA); J=np.roll(I,-1,1); put('YokeHeavy',[(V.reshape(-1,3),np.stack([I[:-1],J[:-1],J[1:],I[1:]],2).reshape(-1,4),np.repeat(np.array(m[:n-1]),MA))])
np.savez(sys.argv[2],names=np.array(MS),**out); np.savez(sys.argv[3],**sh)
