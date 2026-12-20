import json,sys,numpy as np
from scipy.optimize import least_squares
from scipy.spatial.transform import Rotation as Rn
import os
S=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'
CAP=S; K=1.18   # K = pistol_build.py의 SC(총 배율)
FN=['Index','Middle','Ring','Pinky']
# 총 = pistol_build.py가 만든 부호 거리 격자(총 로컬 m, 안쪽 음수)
from scipy.ndimage import map_coordinates
_g=np.load(S+'gun_sdf.npz'); _o=np.array([_g['X'][0],_g['Y'][0],_g['Z'][0]]); _h=.002; _D=_g['D'].astype(float)
def sdf(p):
    q=(p-_o)/_h; c=np.clip(q,0,np.array(_D.shape)-1); return map_coordinates(_D,c.T,order=1)+np.linalg.norm(q-c,axis=1)*_h
def ax(a,t): return Rn.from_rotvec(np.asarray(a)*t).as_matrix()
# 손 표면을 편 상태에서 16배로 나누고 다듬는다(ShadowProtocolPistolAssets.cs의 Hands가 게임 메시에 똑같이 한다)
def normals(v,f):
    n=np.zeros_like(v); c=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]])
    for k in range(3): np.add.at(n,f[:,k],c)
    return n/np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12)
def subdiv(v,f,w,alpha=.75):
    from collections import Counter
    n=normals(v,f); E={}; cnt=Counter(tuple(sorted((t[i],t[(i+1)%3]))) for t in f for i in range(3)); nv=[];nw=[];N=len(v)
    def mid(a,b):
        k=(min(a,b),max(a,b))
        if k in E: return E[k]
        m=(v[a]+v[b])/2
        if cnt[k]==2: m=m-alpha*(n[a]*((m-v[a])@n[a])+n[b]*((m-v[b])@n[b]))/2*1.0
        E[k]=N+len(nv); nv.append(m); nw.append((w[a]+w[b])/2); return E[k]
    F=[]
    for a,b,c in f:
        x,y,z=mid(a,b),mid(b,c),mid(c,a); F+=[[a,x,z],[x,b,y],[z,y,c],[x,y,z]]
    return np.r_[v,nv],np.array(F),np.r_[w,nw]
def smooth(v,f,it,lam=.5,mu=-.53):
    from collections import Counter
    c=Counter(tuple(sorted((t[i],t[(i+1)%3]))) for t in f for i in range(3)); pin=np.array(sorted({i for e,n in c.items() if n==1 for i in e}),int); v0=v[pin].copy()
    import scipy.sparse as sp
    e=np.r_[f[:,[0,1]],f[:,[1,2]],f[:,[2,0]]]; A=sp.coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),(len(v),)*2).tocsr(); A=((A+A.T)>0).astype(float); D=np.asarray(A.sum(1)).ravel()
    for i in range(it*2): v=v+(lam if i%2==0 else mu)*(A@v/D[:,None]-v); v[pin]=v0
    return v
class Hand:
    """human_fit.py가 만든 새 왼손(사람 손 모델). 손가락 뼈 자리 P는 새 마디 자리"""
    def __init__(s,name,dump=None):
        z=dict(np.load(S+'human/%s_Left.npz'%name)); s.z=z; s.v=z['v']; s.f=z['f']; s.w=z['w16'].copy(); s.heavy=name.startswith('heavy'); s.fa=z['fa']; s.bn=['rest']+[f'LeftHand{f}{k}' for f in FN+['Thumb'] for k in (1,2,3)]
        b=z['blend'][:,None]; s.w=s.w*(1-b); s.w[:,0]+=b[:,0]
        J=z['joints']; s.P={f'LeftHand{f}{k+1}':J[j,k] for j,f in enumerate(FN+['Thumb']) for k in range(3)}; s.tip={f:J[j,3] for j,f in enumerate(FN+['Thumb'])}; s.P0=s.P; s.q={n:q for n,q in zip(s.bn[1:],z['rot'])}; U=s.P
        s.dv,s.df,s.dw=s.v,s.f,s.w; s.dom=s.w.argmax(1)
        s.X=U['LeftHandPinky1']-U['LeftHandIndex1'];s.X/=np.linalg.norm(s.X)
        y=U['LeftHandMiddle1']; s.Y=y-s.X*(y@s.X); s.Y/=np.linalg.norm(s.Y)
        t=U['LeftHandThumb3']; z_=t-s.X*(t@s.X)-s.Y*(t@s.Y); s.Z=z_/np.linalg.norm(z_)  # 손바닥 쪽
        s.dirs={}
        for f in FN+['Thumb']:
            g=U[f'LeftHand{f}3']-U[f'LeftHand{f}1'];g/=np.linalg.norm(g); to=s.Z if f!='Thumb' else s.X+.5*s.Z
            a=np.cross(g,to);s.dirs[f]=(g,a/np.linalg.norm(a))
    def pad(s,f,k=.6): return s.P[f'LeftHand{f}3']+(s.tip[f]-s.P[f'LeftHand{f}3'])*k
    def pose(s,x):
        G=np.tile(np.eye(4),(16,1,1))
        for j,f in enumerate(FN+['Thumb']):
            g,a=s.dirs[f]; cur=np.eye(4)
            if f!='Thumb':
                sp,t1,t2,t3=x[6+4*j:10+4*j]; D=[ax(s.Z,sp)@ax(a,t1),ax(a,t2),ax(a,t3)]
            else:
                D=[Rn.from_rotvec(x[22:25]).as_matrix(),ax(a,x[25]),ax(a,x[26])]
            for k in range(3):
                p=s.P[f'LeftHand{f}{k+1}']; T=np.eye(4);T[:3,:3]=D[k];T[:3,3]=p-D[k]@p; cur=cur@T; G[1+j*3+k]=cur
        return G
    def skin(s,G):
        h=np.c_[s.v,np.ones(len(s.v))]; return np.einsum('ij,jkl,il->ik',s.w,G,h)[:,:3]
def ss(x): x=np.clip(x,0,1); return x*x*(3-2*x)
def fit(H,seed):
    # 총 초기 자세: 앞=Y(손끝 쪽 아님, 팔뚝 방향), 위=-X
    fw=H.fa; up=-H.X-fw*(-H.X@fw); up/=np.linalg.norm(up); rt=np.cross(up,fw) # 왼손 좌표계: right = up x forward
    R0=np.array([rt,up,fw]).T
    rng=np.random.default_rng(seed)
    mid=(H.P['LeftHandIndex1']+H.P['LeftHandPinky1'])/2
    tg=np.array([0,-.053,-.026])*K # 손잡이 위쪽 가운데
    t0=mid*.85+H.Z*.04-R0@tg
    x0=np.zeros(27); x0[3:6]=t0; x0[:3]=rng.normal(0,.12,3); x0[3:6]+=rng.normal(0,.008,3)
    for j in range(4): x0[6+4*j:10+4*j]=[0,.9,1.2,.6] if j else [0,.5,.7,.3]
    x0[22:25]=rng.normal(0,.2,3); x0[25:27]=.2 if H.heavy else .6
    lo=np.r_[[-.6]*3,t0-.06]; hi=np.r_[[.6]*3,t0+.06]
    for j in range(4): lo=np.r_[lo,[-.16,-.2,0,0]];hi=np.r_[hi,[.16,1.6,1.75,1.2]]
    lt=1.3; lo=np.r_[lo,[-lt]*3,([-.1,-.1] if H.heavy else [.10,.45])]   # 맨손 엄지는 뒤로 젖혀지지 않게
    hi=np.r_[hi,[lt]*3,([.75,.85] if H.heavy else [1.0,1.0])]
    prior=np.r_[np.zeros(3),t0,np.tile([0,1.0,1.25,.7],4),np.zeros(3),.35,.45]; pw=np.r_[[.012]*3,[0]*3,np.tile([.03,.004,.004,.008],4),[.007]*3,.010,.010]
    prior[6:10]=[0,.35,1.05,.6]; pw[6:10]=[.03,.012,.012,.012]   # 검지는 첫 마디를 총 옆에 붙이고 둘째 마디에서 꺾어 방아쇠에 건다(블라인드 채점 1차: 곧게 펴면 건 것인지 애매함)
    # 본디 벌어진 손가락을 중지와 나란히 모은다(손 모델마다 벌어짐이 다르다)
    def yaw(f): g=H.dirs[f][0]; return np.arctan2(g@H.X,g@np.cross(H.Z,H.X))
    for j,f in enumerate(FN):
        c=yaw(f)-yaw('Middle')
        if j==0: c*=.5
        c+=((0,0,.06,.12) if H.heavy else (0,0,.13,.26))[j]   # 약지 · 새끼는 중지 쪽으로 조금 더 붙인다(손등 쪽에서 부채꼴로 안 보이게)
        prior[6+4*j]=x0[6+4*j]=c; lo[6+4*j]=c-.12; hi[6+4*j]=c+.12
    if seed==0: print('모음 각도',[round(float(np.degrees(prior[6+4*j]))) for j in range(4)],flush=True)
    side=-np.sign(np.array([1,0,0])@(R0.T@(-H.Z)))*-1.  # 손등 쪽(+면 오른쪽)
    side=np.sign(np.array([1.,0,0])@(R0.T@H.Z)) # 손바닥이 보는 쪽 = 손가락 끝 · 엄지 쪽
    # 계산은 정점 일부만(촘촘해서 충분). 엄지 · 검지 사이 골은 원본 자리로 고른다
    lo_=np.load(S+'human/low.npz')['v']; saddle=np.argsort(np.linalg.norm(lo_-np.array([-.172,-.03,.436]),axis=1))[:12]
    ok=np.where(H.z['blend']<.02)[0]; sub=np.unique(np.r_[ok[::2],saddle]); V_,W_=H.v[sub],H.w[sub]; V4=np.c_[V_,np.ones(len(V_))]; dom=H.dom[sub]; H=__import__('copy').copy(H); H.v=V_; web=np.searchsorted(sub,saddle)
    zf=lambda y:(.047-.22*(np.clip(-y/K*1000,40,110)-40)*.001*1.9-.05)*K if False else np.interp(-y/K,[.030,.045,.055,.065,.0755,.089,.101,.111],[.010,.0065,.003,-.002,-.0068,-.012,-.0164,-.0192])*K   # 손잡이 앞면 z
    palm=np.where(dom==0)[0]; palm=palm[(H.v[palm]@H.Z>.0)&(H.v[palm]@H.Y>.03)]
    
    upper=np.where((dom==0)|(dom>=13))[0]
    thb=np.where(dom>=14)[0]
    tipI=H.pad('Index',.55); tipT=H.pad('Thumb',.6)
    def st(x):
        G=H.pose(x); R=ax([1,0,0],0)@Rn.from_rotvec(x[:3]).as_matrix()@R0; p=(np.einsum('ij,jkl,il->ik',W_,G,V4)[:,:3]-x[3:6])@R
        tf=lambda q,j:((G[j][:3,:3]@q+G[j][:3,3])-x[3:6])@R
        return p,tf,R
    def res(x,PW=1.):
        p,tf,R=st(x); d=sdf(p)
        r=[np.minimum(d+.0004,0)*PW*1.3]
        tv=np.where(dom==15)[0]; r.append(np.sort(np.abs(d[tv]))[:8]*(1.3 if H.heavy else 2.5))
        for kk in (1,2,3): r.append([c*(x[6+4*j+kk]-x[10+4*j+kk]) for j,c in ((1,.03 if H.heavy else .008),(2,.008))])   # 중무장 장갑은 중지 · 약지가 반쯤 붙어 있어 같이 굽힌다
        def touch(i,dd,w): v=np.sort(dd[i])[:3]; r.append(v*w)
        for j in (1,2,3):
            for kk in (1,2): touch(np.where(dom==1+3*j+kk)[0],d,.5)
        v=np.sort(np.abs(d[palm]))[:(24 if H.heavy else 48)]; r.append(v*(.45 if H.heavy else .25))
        ti=tf(tipI,3); tgt=np.array([side*.001,-.029*K,.0370*K]); r.append((ti-tgt)*(np.array([2.5,2.5,2.]) if H.heavy else np.array([1.6,1.8,1.5])))
        tj=tf(H.P['LeftHandIndex3'],3); u=(ti-tj)/np.linalg.norm(ti-tj); r.append([max(0,u[2]-.30)*.03,(tj[2]-.0425*K)*1.0])   # 끝마디가 총을 가로질러 방아쇠를 누르는 방향  # 방아쇠 앞면, 울 한가운데까지 들어감
        tt=tf(tipT,15); r.append([max(0,.014-side*tt[0])*6,max(0,.010-side*tf(H.P['LeftHandThumb3'],15)[0])*6]); r.append((tt-np.array([side*(.0165+(.0125 if H.heavy else .0100)),(-.0480 if H.heavy else -.0480)*K,(.006 if H.heavy else -.002)*K]))*np.array([2.,3.,1.2])); r.append(np.maximum(p[thb][:,1]+.0035,0)*.8)
        r.append(pw*(x-prior)); r.append([.02*max(0,np.linalg.norm(x[22:25])-.85)]); r.append([.02*(x[22:25]@H.dirs['Thumb'][0])])   # 엄지 뿌리를 축 둘레로 비틀면 살이 사탕 껍질처럼 꼬인다
        # 중지 · 약지 · 새끼: 손잡이 앞을 감아 끝이 반대쪽 옆면에 오고, 바닥판 밑으로 빠지지 않게
        for j in (1,2,3):
            e=tf(H.pad(FN[j]),3+3*j); r.append([max(0,.0215-side*e[0])*1.6, max(0,e[2]-zf(e[1])+.004)*1.6, max(0,zf(e[1])-.040-e[2])*1.5]); touch(np.where(dom==3+3*j)[0],d,.8)   # 손바닥 안으로 말려들지도 않게
        m2=tf(H.P['LeftHandMiddle2'],5); r.append([(m2[1]+(.0590+(.0125 if H.heavy else .0105)))*1.2])   # 중지는 방아쇠울 바로 밑
        low=p[(dom>=10)&(dom<=12)]; r.append([max(0,-.104*K-np.sort(low[:,1])[len(low)//20])*2.5])
        # 손가락끼리 겹침: 이웃 손가락 마디 관절 간격
        for j in range(3):
            for kk in (2,3):
                a=tf(H.P[f'LeftHand{FN[j]}{kk}'],1+3*j+kk-1);b=tf(H.P[f'LeftHand{FN[j+1]}{kk}'],1+3*(j+1)+kk-1)
                D=np.linalg.norm(a-b); r.append([min(0,D-(.0225 if H.heavy else .0190))*1.0,max(0,D-(.0240 if H.heavy else .0205))*1.3])   # 겹치지도 벌어지지도 않게
        # 엄지-검지 사이가 손잡이 뒤 오목한 곳(비버테일 밑)에 닿고, 손이 슬라이드 위로 안 올라오게, 손목은 25도 안쪽
        r.append(np.sort(np.linalg.norm((p[web]-np.array([0,-.0225,-.0435])*K)*np.array([.4,1,1]),axis=1))[:5]*2.2)
        r.append(np.maximum(p[upper][:,1]-.012*K,0)*.8)
        r.append([max(0,np.arccos(np.clip(R[:,2]@H.fa,-1,1))-.42)*.06])
        return np.concatenate([np.ravel(q) for q in r])
    xx=x0
    for PW in (.5,2.,8.):
        o=least_squares(res,np.clip(xx,lo+1e-6,hi-1e-6),bounds=(lo,hi),x_scale=np.r_[[.2]*3,[.01]*3,[.3]*21],max_nfev=45,diff_step=1e-4,kwargs=dict(PW=PW)); xx=o.x
    p,tf,R=st(o.x); d=sdf(p); dc=d
    info=dict(penF=-dc.min()*1000,cost=o.cost*1e4,pen=-d.min()*1000,npen=int((d<-.002).sum()),low=float(p[(dom>=10)&(dom<=12)][:,1].min()*100),tip=[[round(float(v)*100,1) for v in tf(H.pad(FN[j]),3+3*j)] for j in (1,2,3)],idx=tf(tipI,3)*100,th=tf(tipT,15)*100,wrist=np.degrees(np.arccos(np.clip(R[:,2]@H.fa,-1,1))))
    return o.x,p,R,info
def obj(path,p,f):
    with open(path,'w') as w:
        n=0
        for nm,v,t in (('hand',p,f),('gun',_g['gv'],_g['gf'])):
            w.write('o '+nm+'\n'); [w.write('v %f %f %f\n'%(-a,b,c)) for a,b,c in v]; [w.write('f %d %d %d\n'%(i+1+n,k+1+n,j+1+n)) for i,j,k in t]; n+=len(v)
if __name__=='__main__':
    from concurrent.futures import ProcessPoolExecutor
    for name,dump in (('heavyguard_v2','handdump_1.txt'),('supervisor_v2','handdump_2.txt')):
        if len(sys.argv)>1 and not name.startswith(sys.argv[1]): continue
        H=Hand(name,dump)
        with ProcessPoolExecutor(8) as ex: rs=list(ex.map(fit,[H]*24,range(24)))
        rs.sort(key=lambda r:r[3]['cost'])
        for sd,r in enumerate(rs[:4]): print(sd,{a:(np.round(b,2).tolist() if hasattr(b,'tolist') else b if isinstance(b,list) else round(b,6)) for a,b in r[3].items()},flush=True)
        best=rs[0]; np.savez(S+name+'_fit.npz',x=best[0],R=best[2]); pd=(H.skin(H.pose(best[0]))-best[0][3:6])@best[2]; _d=sdf(pd); _k=_d.argmin(); print('0 촘촘한 손 파고듦 %.2fmm'%(-_d.min()*1000),'자리',pd[_k].round(3),H.dom[_k],'손목 이음',H.z['blend'][_k].round(2),'1mm 넘는 점',int((_d<-.001).sum())); obj(S+name+'_fit.obj',pd,H.df)
        print('각도',np.degrees(best[0][6:]).round(0).tolist())
