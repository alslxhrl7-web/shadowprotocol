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
class Hand:
    def __init__(s,name,dump):
        d=json.load(open(S+name+'.json')); U={}; s.fa=None
        s.q={}
        for l in open(CAP+dump,encoding='utf-8-sig'):
            t=l.split()
            if t and t[0]=='bone':
                o=np.array(list(map(float,t[3:6])))
                if t[2]=='LeftLowerArm': s.fa=-o/np.linalg.norm(o)
                U[t[10]]=o; s.q[t[10]]=np.array(list(map(float,t[6:10])))
        key={k.split(':')[-1]:k for k in d['bones']}
        ns=[n for n in U if n in key]; A=np.array([d['bones'][key[n]] for n in ns]);B=np.array([U[n] for n in ns])
        a0,b0=A.mean(0),B.mean(0);u,_,vt=np.linalg.svd((A-a0).T@(B-b0)); M=u@vt; sc=1.0
        print(name,'맞춤 오차 mm',np.abs((A-a0)@M+b0-B).max()*1000,'det',np.linalg.det(M))
        m=d['meshes'][0]; s.v=(np.array(m['v'])-a0)@M+b0; s.f=np.array(m['f'])
        s.P=U; s.bn=['rest']+[f'LeftHand{f}{k}' for f in FN+['Thumb'] for k in (1,2,3)]
        s.w=np.zeros((len(s.v),16))
        for i,w in enumerate(m['w']):
            for n,x in w.items():
                n=n.split(':')[-1]; j=s.bn.index(n) if n in s.bn else (s.bn.index(n[:-1]+'3') if n[:-1]+'3' in s.bn else 0); s.w[i,j]+=x
        s.w/=s.w.sum(1,keepdims=True); s.dom=s.w.argmax(1)
        s.X=U['LeftHandPinky1']-U['LeftHandIndex1'];s.X/=np.linalg.norm(s.X)
        y=U['LeftHandMiddle1']; s.Y=y-s.X*(y@s.X); s.Y/=np.linalg.norm(s.Y)
        t=U['LeftHandThumb3']; z=t-s.X*(t@s.X)-s.Y*(t@s.Y); s.Z=z/np.linalg.norm(z)  # 손바닥 쪽
        s.hand=np.sign(np.linalg.det(np.array([s.X,s.Y,s.Z])))
        s.dirs={}
        for f in FN+['Thumb']:
            g=U[f'LeftHand{f}3']-U[f'LeftHand{f}1'];g/=np.linalg.norm(g); to=s.Z if f!='Thumb' else s.X+.5*s.Z
            a=np.cross(g,to);s.dirs[f]=(g,a/np.linalg.norm(a))
        for j,f in enumerate(FN+['Thumb']):
            i=s.dom==1+j*3+2; g=s.dirs[f][0]; r=s.v[i]-U[f'LeftHand{f}3']; s_=r@g
            rad=np.linalg.norm(r-np.outer(s_,g),axis=1)
            print('  ',f,'끝 길이 %.1fcm 반지름 중간 %.1fcm 정점 %d'%(s_.max()*100,np.median(rad)*100,i.sum()))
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
    x0[22:25]=rng.normal(0,.2,3); x0[25:27]=.2
    lo=np.r_[[-.6]*3,t0-.06]; hi=np.r_[[.6]*3,t0+.06]
    for j in range(4): lo=np.r_[lo,[-.16,-.2,0,0]];hi=np.r_[hi,[.16,1.6,1.75,1.2]]
    lo=np.r_[lo,[-.8]*3,[-.15,-.1]];hi=np.r_[hi,[.8]*3,[.8,1.2]]
    prior=np.r_[np.zeros(3),t0,np.tile([0,1.0,1.25,.7],4),np.zeros(3),.2,.3]; pw=np.r_[[.012]*3,[0]*3,np.tile([.03,.004,.004,.008],4),[.014]*3,.010,.010]
    prior[6:10]=[0,.6,.8,.4]
    # 본디 벌어진 손가락을 중지와 나란히 모은다(손 모델마다 벌어짐이 다르다)
    def yaw(f): g=H.dirs[f][0]; return np.arctan2(g@H.X,g@np.cross(H.Z,H.X))
    for j,f in enumerate(FN):
        c=yaw(f)-yaw('Middle')
        if j==0: c*=.5
        prior[6+4*j]=x0[6+4*j]=c; lo[6+4*j]=c-.12; hi[6+4*j]=c+.12
    if seed==0: print('모음 각도',[round(float(np.degrees(prior[6+4*j]))) for j in range(4)],flush=True)
    side=-np.sign(np.array([1,0,0])@(R0.T@(-H.Z)))*-1.  # 손등 쪽(+면 오른쪽)
    side=np.sign(np.array([1.,0,0])@(R0.T@H.Z)) # 손바닥이 보는 쪽 = 손가락 끝 · 엄지 쪽
    dom=H.dom
    palm=np.where(dom==0)[0]; palm=palm[(H.v[palm]@H.Z>.0)&(H.v[palm]@H.Y>.03)]
    _m=(H.P['LeftHandThumb2']+H.P['LeftHandIndex1'])/2; _c=np.where((dom==0)|(dom==13)|(dom==14))[0]; web=_c[np.argsort(np.linalg.norm(H.v[_c]-_m,axis=1))[:14]] # 엄지-검지 사이
    upper=np.where((dom==0)|(dom>=13))[0]
    tipI=H.P['LeftHandIndex3']+H.dirs['Index'][0]*.012; tipT=H.P['LeftHandThumb3']+H.dirs['Thumb'][0]*.02
    def st(x):
        G=H.pose(x); R=ax([1,0,0],0)@Rn.from_rotvec(x[:3]).as_matrix()@R0; p=(H.skin(G)-x[3:6])@R
        tf=lambda q,j:((G[j][:3,:3]@q+G[j][:3,3])-x[3:6])@R
        return p,tf,R
    def res(x,PW=1.):
        p,tf,R=st(x); d=sdf(p); pc=p[H.f].mean(1); dc=sdf(pc)
        r=[np.minimum(d+.0002,0)*PW,np.minimum(dc+.0002,0)*PW]
        tv=np.where(dom==15)[0]; r.append(np.sort(d[tv])[:4]*.6)
        for kk in (1,2,3): r.append([.008*(x[6+4*j+kk]-x[10+4*j+kk]) for j in (1,2)])
        def touch(i,dd,w): v=np.sort(dd[i])[:5]; r.append(v*w)
        for j in (1,2,3):
            for kk in (1,2): touch(np.where(dom==1+3*j+kk)[0],d,.5)
        v=np.sort(d[palm])[:14]; r.append(v*.5)
        ti=tf(tipI,3); tgt=np.array([side*.002,-.029*K,.0425*K]); r.append((ti-tgt)*np.array([2.,1.5,1.5]))  # 방아쇠 앞면, 울 한가운데까지 들어감
        tt=tf(tipT,15); r.append((tt-np.array([side*(.0136*K+.011),-.010*K,.040*K]))*np.array([.8,.8,.6]))
        r.append(pw*(x-prior))
        # 중지 · 약지 · 새끼: 손잡이 앞을 감아 끝이 반대쪽 옆면에 오고, 바닥판 밑으로 빠지지 않게
        for j in (1,2,3):
            e=tf(H.P[f'LeftHand{FN[j]}3']+H.dirs[FN[j]][0]*.012,3+3*j); r.append([max(0,.006-side*e[0])*1.2])
        low=p[(dom>=10)&(dom<=12)]; r.append([max(0,-.104*K-np.sort(low[:,1])[len(low)//20])*1.5])
        # 손가락끼리 겹침: 이웃 손가락 마디 관절 간격
        for j in range(3):
            for kk in (2,3):
                a=tf(H.P[f'LeftHand{FN[j]}{kk}'],1+3*j+kk-1);b=tf(H.P[f'LeftHand{FN[j+1]}{kk}'],1+3*(j+1)+kk-1)
                r.append([min(0,np.linalg.norm(a-b)-.019)*1.0])
        # 엄지-검지 사이가 손잡이 뒤 오목한 곳(비버테일 밑)에 닿고, 손이 슬라이드 위로 안 올라오게, 손목은 25도 안쪽
        r.append(np.sort(np.linalg.norm((p[web]-np.array([0,-.018,-.047])*K)*np.array([.5,1,1]),axis=1))[:4]*1.0)
        r.append(np.maximum(p[upper][:,1]-.012*K,0)*.8)
        r.append([max(0,np.arccos(np.clip(R[:,2]@H.fa,-1,1))-.42)*.06])
        return np.concatenate([np.ravel(q) for q in r])
    xx=x0
    for PW in (.5,2.,8.):
        o=least_squares(res,np.clip(xx,lo+1e-6,hi-1e-6),bounds=(lo,hi),x_scale=np.r_[[.2]*3,[.01]*3,[.3]*21],max_nfev=40,diff_step=1e-4,kwargs=dict(PW=PW)); xx=o.x
    p,tf,R=st(o.x); d=sdf(p); pc=p[H.f].mean(1); dc=sdf(pc)
    info=dict(penF=-dc.min()*1000,cost=o.cost*1e4,pen=-d.min()*1000,npen=int((d<-.002).sum()),low=float(p[(dom>=10)&(dom<=12)][:,1].min()*100),tip=[[round(float(v)*100,1) for v in tf(H.P[f'LeftHand{FN[j]}3']+H.dirs[FN[j]][0]*.012,3+3*j)] for j in (1,2,3)],idx=tf(tipI,3)*100,th=tf(tipT,15)*100,wrist=np.degrees(np.arccos(np.clip(R[:,2]@H.fa,-1,1))))
    return o.x,p,R,info
def obj(path,p,f):
    with open(path,'w') as w:
        n=0
        for nm,v,t in (('hand',p,f),('gun',_g['gv'],_g['gf'])):
            w.write('o '+nm+'\n'); [w.write('v %f %f %f\n'%(-a,b,c)) for a,b,c in v]; [w.write('f %d %d %d\n'%(i+1+n,k+1+n,j+1+n)) for i,j,k in t]; n+=len(v)
if __name__=='__main__':
    from concurrent.futures import ProcessPoolExecutor
    for name,dump in (('heavyguard_v2','handdump_1.txt'),('supervisor_v2','handdump_2.txt')):
        H=Hand(name,dump)
        with ProcessPoolExecutor(8) as ex: rs=list(ex.map(fit,[H]*32,range(32)))
        rs.sort(key=lambda r:r[3]['cost'])
        for sd,r in enumerate(rs[:4]): print(sd,{a:(np.round(b,2).tolist() if hasattr(b,'tolist') else b if isinstance(b,list) else round(b,6)) for a,b in r[3].items()},flush=True)
        best=rs[0]; np.savez(S+name+'_fit.npz',x=best[0],R=best[2]); obj(S+name+'_fit.obj',best[1],H.f)
        print('각도',np.degrees(best[0][6:]).round(0).tolist())
