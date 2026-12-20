# 받침 손(오른손): 총을 쥔 왼손 위를 감싸는 자세를 맞춘다. 장애물 = 총 + 총 쥔 왼손(final.py가 낸 _fit.obj)
# python support.py [heavy|superv] → <이름>_sup.npz(x, R), <이름>_sup.obj(확인용)
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from grip import *
from grip import _g
from scipy.spatial import cKDTree
def left(name):
    v=[];f=[];o=''
    for l in open(S+name+'_fit.obj'):
        t=l.split()
        if t[0]=='o': o=t[1]
        elif o=='hand' and t[0]=='v': v.append([-float(t[1]),float(t[2]),float(t[3])])
        elif o=='hand' and t[0]=='f': f.append([int(t[1])-1,int(t[3])-1,int(t[2])-1])
    return np.array(v),np.array(f)
class Field:   # 총 + 왼손 부호 거리(2.5mm 격자)
    def __init__(s,name):
        v,f=left(name); s.lv,s.lf=v,f; n=normals(v,f); c=v.mean(0)
        if np.sum((v-c)*n)<0: n=-n
        s.o=np.array([-.10,-.17,-.12]); s.h=.0025; s.sh=(81,91,101); g=np.stack(np.meshgrid(*[s.o[k]+s.h*np.arange(s.sh[k]) for k in range(3)],indexing='ij'),-1).reshape(-1,3)
        t=cKDTree(v); d,i=t.query(g,k=4); sg=np.sign(np.einsum('ijk,ijk->ij',g[:,None]-v[i],n[i]).mean(1)); hd=np.abs(np.einsum('ik,ik->i',g-v[i[:,0]],n[i[:,0]])); m=np.where(d[:,0]>.004,d[:,0],np.minimum(d[:,0],np.maximum(hd,d[:,0]*.5)))*sg
        s.D=np.minimum(sdf(g),m).reshape(s.sh); s.H=m.reshape(s.sh)
    def __call__(s,p,D=None):
        q=(p-s.o)/s.h; c=np.clip(q,0,np.array(s.sh)-1); return map_coordinates(s.D if D is None else D,c.T,order=1)+np.linalg.norm(q-c,axis=1)*s.h
class RHand(Hand):
    def __init__(s,name):
        _l=np.load; np_load=lambda p,*a,**k:_l(p.replace('_Left','_Right'),*a,**k); np.load=np_load
        try: super().__init__(name)
        finally: np.load=_l
def fit2(a):
    H,F,seed=a; hv=H.heavy; rng=np.random.default_rng(seed)
    # 총 좌표에서 손: 손끝 방향 = 앞 · 아래, 손바닥은 왼쪽(-x)을 본다
    y=np.array([-.10,-.50,.86]); y/=np.linalg.norm(y); z=np.array([-1.,0,0]); z-=y*(z@y); z/=np.linalg.norm(z); xx=np.cross(y,z); M=np.array([H.X,H.Y,H.Z]).T
    if np.linalg.det(M)<0: xx=-xx
    R0=M@np.array([xx,y,z]) if True else 0                 # 점(손) → 점(총): p@R0, 행 벡터
    mid=(H.P['LeftHandIndex1']+H.P['LeftHandPinky1'])/2; tg=np.array([.052,-.082*K,.004]); t0=mid-R0@tg
    x0=np.zeros(27); x0[:3]=rng.normal(0,.12,3); x0[3:6]=t0+rng.normal(0,.006,3)
    for j in range(4): x0[6+4*j:10+4*j]=[0,.75,1.0,.4]
    x0[22:25]=rng.normal(0,.15,3); x0[25:27]=.15
    lo=np.r_[[-.7]*3,t0-.05]; hi=np.r_[[.7]*3,t0+.05]
    for j in range(4): lo=np.r_[lo,[-.16,0,.1,0]]; hi=np.r_[hi,[.16,1.5,1.6,1.0]]
    lo=np.r_[lo,[-1.]*3,-.1,-.1]; hi=np.r_[hi,[1.]*3,.6,.6]
    prior=np.r_[np.zeros(3),t0,np.tile([0,.8,1.0,.45],4),np.zeros(3),.15,.15]; pw=np.r_[[.012]*3,[.05]*3,np.tile([.03,.004,.004,.008],4),[.006]*3,.010,.010]
    def yaw(f): g=H.dirs[f][0]; return np.arctan2(g@H.X,g@np.cross(H.Z,H.X))
    for j,f in enumerate(FN):
        c=yaw(f)-yaw('Middle'); c+=((0,0,.04,.08) if hv else (0,0,.06,.12))[j]; prior[6+4*j]=x0[6+4*j]=c; lo[6+4*j]=c-.14; hi[6+4*j]=c+.14
    ok=np.where(H.z['blend']<.02)[0]; sub=ok[::2]; V_,W_=H.v[sub],H.w[sub]; V4=np.c_[V_,np.ones(len(V_))]; dom=H.dom[sub]
    palm=np.where((dom==0)&(V_@H.Z>0)&(V_@H.Y>.03))[0]; heel=np.where((dom==0)&(V_@H.Z>0)&(V_@H.Y<.06))[0]
    def st(x):
        G=H.pose(x); R=Rn.from_rotvec(x[:3]).as_matrix()@R0; p=(np.einsum('ij,jkl,il->ik',W_,G,V4)[:,:3]-x[3:6])@R
        return p,(lambda q,j:((G[j][:3,:3]@q+G[j][:3,3])-x[3:6])@R),R
    def res(x,PW=1.):
        p,tf,R=st(x); d=F(p); r=[np.minimum(d+.0006,0)*PW*1.2]
        r.append(np.sort(np.abs(d[palm]))[:60]*.35); r.append(np.sort(np.abs(d[heel]))[:20]*.35)
        for j in range(4):
            for kk in (1,2): v=np.sort(np.abs(d[np.where(dom==1+3*j+kk)[0]]))[:6]; r.append(v*.8)
        # 손가락: 총 쥔 손가락 위를 감아 끝마디가 왼쪽 옆면까지. 검지는 방아쇠울 바로 밑
        ys=np.array([-.0600,-.0765,-.0915,-.1050])*K-(.004 if hv else 0)
        for j in range(4):
            e=tf(H.pad(FN[j]),3+3*j); m=tf(H.P[f'LeftHand{FN[j]}2'],2+3*j); r.append([max(0,e[0]+.018)*1.2,(m[1]-ys[j])*.5,(e[1]-ys[j])*.25,max(0,.018-m[2])*.8])
        t=np.where(dom>=14)[0]; r.append(np.sort(np.abs(d[t]))[:8]*1.2); tt=tf(H.pad('Thumb',.6),15); t2=tf(H.P['LeftHandThumb3'],15); u=(tt-t2)/np.linalg.norm(tt-t2)
        r.append((tt-np.array([.0275 if hv else .0255,-.0150*K,.058]))*np.array([1.2,2.6,1.2])); r.append([max(0,.93-u[2])*.05,max(0,abs(u[1])-.12)*.05]); r.append(np.maximum(p[t][:,1]+.004,0)*1.)   # 엄지는 총 몸통 옆을 따라 앞으로
        r.append(pw*(x-prior)); r.append([.02*max(0,np.linalg.norm(x[22:25])-.8),.02*(x[22:25]@H.dirs['Thumb'][0])])
        for j in range(3):
            for kk in (2,3):
                D=np.linalg.norm(tf(H.P[f'LeftHand{FN[j]}{kk}'],3*j+kk)-tf(H.P[f'LeftHand{FN[j+1]}{kk}'],3*(j+1)+kk)); r.append([min(0,D-(.0225 if hv else .0190)),max(0,D-(.0240 if hv else .0205))*1.3])
        fa=H.fa@R; r.append([max(0,fa[2]*-1+.60)*.05,max(0,fa[0]+.12)*.25,max(0,.0-fa[1]-.45)*.05])   # 팔뚝은 뒤 · 오른쪽에서 온다(손 축 = 팔꿈치 → 손)
        return np.concatenate([np.ravel(q) for q in r])
    q=x0
    for PW in (.4,1.5,6.):
        o=least_squares(res,np.clip(q,lo+1e-6,hi-1e-6),bounds=(lo,hi),x_scale=np.r_[[.2]*3,[.01]*3,[.3]*21],max_nfev=45,diff_step=1e-4,kwargs=dict(PW=PW)); q=o.x
    p,tf,R=st(q); d=F(p); return q,R,o.cost*1e4,dict(pen=round(-d.min()*1000,1),n2=int((d<-.002).sum()),fa=(H.fa@R).round(2).tolist(),pads=[(tf(H.pad(FN[j]),3+3*j)*100).round(1).tolist() for j in range(4)],th=(tf(H.pad('Thumb',.6),15)*100).round(1).tolist())
def obj2(path,p,f,F):
    with open(path,'w') as w:
        n=0
        for nm,v,t in (('hand',np.r_[p,F.lv],np.r_[f,F.lf+len(p)]),('gun',_g['gv'],_g['gf'])):
            w.write('o '+nm+'\n'); [w.write('v %f %f %f\n'%(-a,b,c)) for a,b,c in v]; [w.write('f %d %d %d\n'%(i+1+n,k+1+n,j+1+n)) for i,j,k in t]; n+=len(v)
if __name__=='__main__':
    from concurrent.futures import ProcessPoolExecutor
    for name in ('heavyguard_v2','supervisor_v2'):
        if len(sys.argv)>1 and not name.startswith(sys.argv[1]): continue
        H=RHand(name); F=Field(name)
        with ProcessPoolExecutor(8) as ex: rs=sorted(ex.map(fit2,[(H,F,i) for i in range(16)]),key=lambda r:r[2])
        for r in rs[:3]: print(name,round(r[2],3),r[3],flush=True)
        x,R=rs[0][:2]; np.savez(S+name+'_sup.npz',x=x,R=R); p=(H.skin(H.pose(x))-x[3:6])@R; print('각도',np.degrees(x[6:]).round(0).tolist()); obj2(S+name+'_sup.obj',p,H.f,F)
