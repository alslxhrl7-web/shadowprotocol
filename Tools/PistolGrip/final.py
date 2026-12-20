# 맞춘 자세에서 손 표면을 다듬고(주름 · 총에 파고든 살) 게임용 자료로 낸다: hand_<이름>.json → ShadowProtocolPistolAssets.cs Hands()
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from grip import *
def grad(p,h=.0015): return np.stack([sdf(p+h*e)-sdf(p-h*e) for e in np.eye(3)],1)/(2*h)
def polish(p,f,w,it=30,sdf=sdf,grad=grad):
    move=np.clip(1-w[:,0],0,1)[:,None]; q=smooth(p,f,it); q=p+(q-p)*ss(move*2)
    for _ in range(4):   # 파고든 살은 총 표면으로 밀어내고 둘레를 고른다
        d=sdf(q); i=d<.0002; g=grad(q[i]); g/=np.maximum(np.linalg.norm(g,axis=1,keepdims=True),1e-9); q[i]+=g*np.minimum(.0002-d[i],.004)[:,None]
        r=smooth(q,f,2); q=q+(r-q)*ss(move*2)*.5
    d=sdf(q); i=d<0; g=grad(q[i]); g/=np.maximum(np.linalg.norm(g,axis=1,keepdims=True),1e-9); q[i]-=g*d[i][:,None]
    return q
def part(z,dv,dn):   # UV가 갈라지는 곳은 정점을 나눈다
    f=z['f']; uv=z['uv'].reshape(-1,2); vi=f.ravel(); key=np.c_[vi,np.round(uv*8192)].astype(np.int64); _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); inv=inv.ravel(); o=vi[first]
    fl=lambda a:np.round(np.asarray(a,float).ravel(),6).tolist()
    return dict(v=fl(z['v'][o]),n=fl(z['n'][o]),uv=fl(uv[first]),f=inv.tolist(),bi=z['bi'][o].ravel().tolist(),bw=fl(z['bw'][o]),dv=fl(dv[o]),dn=fl(dn[o]),joints=fl(z['joints'][:,:3]),ax=fl(z['ax']),t0=float(z['t0']),cut=z['cut'].ravel().tolist(),mid1=fl(z['mid1']))
def untwist(H,G,x):
    # 엄지 뿌리의 비틀림을 한 자리에 몰지 않고 첫 마디 길이에 걸쳐 편다(비틀림 뼈 역할). 안 펴면 살이 사탕 껍질처럼 꼬인다
    g=H.dirs['Thumb'][0]; a,b=H.P['LeftHandThumb1'],H.P['LeftHandThumb2']; L=(b-a)@g; Q=Rn.from_rotvec(x[22:25]); q=Q.as_quat(); th=2*np.arctan2(q[:3]@g,q[3]); th=(th+np.pi)%(2*np.pi)-np.pi
    u=ss(((H.v-a)@g/L+.35)/1.5); k=1+4*3; T=Rn.from_rotvec(g[None]*(-(1-u)*th)[:,None]).as_matrix(); v=np.einsum('ikl,il->ik',T,H.v-a)+a
    s1=H.v@G[k,:3,:3].T+G[k,:3,3]; s2=v@G[k,:3,:3].T+G[k,:3,3]; return H.skin(G)+H.w[:,k:k+1]*(s2-s1)
if __name__=='__main__':
    for name in ('heavyguard_v2','supervisor_v2'):
        H=Hand(name); z=np.load(S+name+'_fit.npz'); x,R=z['x'],z['R']; t=x[3:6]; G=H.pose(x); f=H.f; w=H.w
        p=(untwist(H,G,x)-t)@R; q=polish(p,f,w,8); A=np.einsum('ij,jkl->ikl',w,G); qh=q@R.T+t; r=np.stack([np.linalg.solve(a[:3,:3],v-a[:3,3]) for a,v in zip(A,qh)]); dv=r-H.v
        n0=normals(H.v,f); n1=normals(q,f)@R.T; n1=np.einsum('ikl,ik->il',A[:,:3,:3],n1); n1/=np.linalg.norm(n1,axis=1,keepdims=True); b=1-H.z['blend'][:,None]; dv=dv*b; dn=(n1-n0)*b
        if np.sum(n0*H.z['n'])<0: dn=-dn
        print('결과',name,'정점',len(q),'파고듦 %.2f → %.2fmm'%(-sdf(p).min()*1000,-sdf(q).min()*1000),'보정 최대 %.1fmm'%(np.linalg.norm(dv,axis=1).max()*1000)); obj(S+name+'_fit.obj',q,f)
        # 받침 손(support.py): 같은 방법으로 총 + 왼손에 파고든 살을 고른다
        from support import RHand,Field,obj2
        L=part(H.z,dv,dn); H=RHand(name); F=Field(name); z=np.load(S+name+'_sup.npz'); x,R=z['x'],z['R']; t=x[3:6]; G=H.pose(x); f=H.f; w=H.w; gF=lambda p,h=.0015: np.stack([F(p+h*e)-F(p-h*e) for e in np.eye(3)],1)/(2*h)
        p=(untwist(H,G,x)-t)@R; q=polish(p,f,w,8,F,gF); A=np.einsum('ij,jkl->ikl',w,G); qh=q@R.T+t; r=np.stack([np.linalg.solve(a[:3,:3],v-a[:3,3]) for a,v in zip(A,qh)]); dv=r-H.v
        n0=normals(H.v,f); n1=normals(q,f)@R.T; n1=np.einsum('ikl,ik->il',A[:,:3,:3],n1); n1/=np.linalg.norm(n1,axis=1,keepdims=True); b=1-H.z['blend'][:,None]; dv=dv*b; dn=(n1-n0)*b
        if np.sum(n0*H.z['n'])<0: dn=-dn
        print('받침 손',name,'파고듦 %.2f → %.2fmm'%(-F(p).min()*1000,-F(q).min()*1000),'보정 최대 %.1fmm'%(np.linalg.norm(dv,axis=1).max()*1000)); obj2(S+name+'_sup.obj',q,f,F)
        json.dump(dict(Left=L,Right=part(H.z,dv,dn)),open(S+'hand_%s.json'%name,'w'))
