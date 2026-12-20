# 사람 손(human/low.npz, 손등 사진 좌표)을 경비 양손 뼈에 맞춘다 → human/<이름>_<Left|Right>.npz
# 손 모양은 사람 비율 그대로 두고(억지로 늘이지 않는다), 손가락 뼈를 새 마디 자리로 옮긴다. 손목은 원래 팔뚝 표면으로 이어 붙인다
import numpy as np,json,sys,os
import scipy.sparse as sp
from scipy.spatial.transform import Rotation as Rn
D=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'; H=D+'human/'
FN=['Index','Middle','Ring','Pinky','Thumb']
# 손등 정면 사진(1400점, 1.05m)에서 잰 자리: 손가락 뿌리 · 가운데 · 끝 마디 · 손끝
PX=dict(Index=[(583,628),(547,400),(523,262),(507,128)],Middle=[(728,642),(730,378),(732,205),(735,50)],Ring=[(853,668),(890,455),(912,285),(935,145)],Pinky=[(940,748),(1035,590),(1078,480),(1115,380)],Thumb=[(520,1050),(398,862),(338,690),(287,562)])
CFG=dict(heavyguard_v2=dict(s=.276,glove=.0026,t1=.012,t0=-.030),supervisor_v2=dict(s=.272,glove=0.,t1=.016,t0=-.032))
def ss(x): x=np.clip(x,0,1); return x*x*(3-2*x)
def nz(a): return a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-12)
def normals(v,f):
    c=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]); n=np.zeros_like(v)
    for k in range(3): np.add.at(n,f[:,k],c)
    return nz(n)
def adj(n,f):
    e=np.r_[f[:,[0,1]],f[:,[1,2]],f[:,[2,0]]]; A=sp.coo_matrix((np.ones(len(e)),(e[:,0],e[:,1])),(n,n)).tocsr(); A=((A+A.T)>0).astype(float); return sp.diags(1/np.maximum(np.asarray(A.sum(1)).ravel(),1))@A
def seg(v,a,b): u=np.clip((v-a)@(b-a)/((b-a)@(b-a)),0,1); return np.linalg.norm(v-a-u[:,None]*(b-a),axis=1)
def source():
    z=np.load(H+'low.npz'); v=z['v']; f=z['t']; J={}
    for n,ps in PX.items():
        for k,(x,y) in enumerate(ps):
            X=(x-700)*.00075; Z=.49-(y-700)*.00075; r=.022 if k<3 else .02; i=(np.hypot(v[:,0]-X,v[:,2]-Z)<r); q=v[i,1]; lo,hi=q.min(),q.max(); J[n,k]=np.array([X,lo+(hi-lo)*(.42 if k==0 and n!='Thumb' else .5),Z])
    return v,f,z['uv'],z['palm'],J
def weights(v,f,J,s):   # 열: 0 손바닥, 1.. 손가락 5개 × 마디 3개. 길이는 m(v·J에 s를 곱해 잰다)
    v=v*s; J={k:p*s for k,p in J.items()}; W=np.zeros((len(v),16)); Dm=np.stack([np.min([seg(v,J[n,k],J[n,k+1]) for k in range(3)],0) for n in FN],1); K=np.zeros((len(v),5,16))
    for j,n in enumerate(FN):
        P=[J[n,k] for k in range(4)]; d=[nz(P[k+1]-P[k]) for k in range(3)]; hr=.011 if n!='Thumb' else .016; hb=.0065
        a1=ss(((v-P[0])@d[0]+hr)/(2*hr)); a2=a1*ss(((v-P[1])@nz(d[0]+d[1])+hb)/(2*hb)); a3=a2*ss(((v-P[2])@nz(d[1]+d[2])+hb)/(2*hb))
        if n=='Thumb':   # 엄지 밑 두덩: 첫 손허리뼈에서 멀수록 손바닥을 따른다
            r=seg(v,P[0],P[1]); a1=a1*ss((.036-r)/.022); a2=a2*ss((.030-seg(v,P[1],P[3]))/.012); a3=np.minimum(a3,a2); a1=np.maximum(a1,a2)   # a1≥a2≥a3라야 가중치가 음수가 안 된다(2026-12-19 갈고리 엄지의 원인)
        K[:,j,0]=1-a1; K[:,j,1+3*j]=a1-a2; K[:,j,2+3*j]=a2-a3; K[:,j,3+3*j]=a3
    fin=1-K[:,:,0]; Dm2=Dm+.05*(fin<1e-4); q=ss(1-(Dm2-Dm2.min(1,keepdims=True))/.007); q/=q.sum(1,keepdims=True); W=np.einsum('ij,ijk->ik',q,K)
    A=adj(len(v),f)
    for _ in range(6): W=.5*W+.5*(A@W)
    return W/W.sum(1,keepdims=True)
def hit(o,d,tv,n_,uv_,w_):   # 광선 o+d*r 이 팔뚝 삼각형과 만나는 가장 먼 점(바깥면)
    a,b,c=tv[:,0],tv[:,1],tv[:,2]; e1,e2=b-a,c-a; h=np.cross(d,e2); det=np.sum(e1*h,1); ok=abs(det)>1e-14; det=np.where(ok,det,1); s=o-a; u=np.sum(s*h,1)/det; q=np.cross(s,e1); w=q@d/det; r=np.sum(e2*q,1)/det
    i=np.where(ok&(u>-1e-3)&(w>-1e-3)&(u+w<1+1e-3)&(r>.005)&(r<.09))[0]
    if len(i)==0: return None
    k=i[r[i].argmax()]; bc=np.array([1-u[k]-w[k],u[k],w[k]]); return o+d*r[k],nz(bc@n_[k]),bc@uv_[k],bc@w_[k]
def build(name,side,src):
    C=CFG[name]; s=C['s']; v,f,uv,palm,J=src; B=json.load(open(D+'body_%s.json'%name,encoding='utf-8')); S=B[side]; bn=B['boneNames']; nb=len(bn)
    P={k[len(side):].replace('Hand',''):np.array(x[:3]) for k,x in S['bones'].items()}; Qr={k[len(side):].replace('Hand',''):np.array(x[3:]) for k,x in S['bones'].items()}
    W16=weights(v,f,J,s)
    if C['glove']: import glove; v=glove.shape(v,f,J,s)
    # 좌표축: y 손가락 쪽, x 검지→새끼, z 손바닥 쪽
    fa=-nz(P['ForeArm']); yG=nz(P['Middle1']); xG=P['Pinky1']-P['Index1']; xG=nz(xG-yG*(xG@yG)); t=P['Thumb3']; zG=nz(t-xG*(t@xG)-yG*(t@yG)); zG=nz(zG-yG*(zG@yG)-xG*(zG@xG))
    wr=np.array([(715-700)*.00075,0,.185]); i=abs(v[:,2]-.185)<.02; wr[1]=(v[i,1].min()+v[i,1].max())/2; wr[0]=(v[i,0].min()+v[i,0].max())/2
    ys=nz(J['Middle',0]-wr); ys=nz(ys*[1,.3,1]); xs=J['Pinky',0]-J['Index',0]; xs=nz(xs-ys*(xs@ys)); zs=np.cross(xs,ys); zs*=np.sign(zs[1])
    bv=np.array([x[:3] for x in S['v']]); bnm=np.array([x[3:6] for x in S['v']]); buv=np.array([x[6:] for x in S['v']]); bw=np.zeros((len(bv),nb))
    for i,w in enumerate(S['w']):
        for k in range(0,8,2): bw[i,int(w[k])]+=w[k+1]
    T=np.array(S['t']); tri=T[:,:3]
    i=abs(bv@fa)<.012; i&=np.linalg.norm(bv,axis=1)<.085; c0=np.zeros(3)
    for a in (xG,zG): q=bv[i]@a; c0+=a*(q.min()+q.max())/2
    M=s*(np.outer(xG,xs)+np.outer(yG,ys)+np.outer(zG,zs)); mp=lambda p:(np.asarray(p)-wr)@M.T+c0
    V=mp(v); N={k:mp(p) for k,p in J.items()}; flip=np.linalg.det(M)<0; F=f[:,::-1] if flip else f; U=uv[:,::-1] if flip else uv
    # 손가락 방향을 경비 뼈의 기본 방향으로: 동작(달리기 · 봉 쥐기)의 손가락 회전이 그대로 맞는다
    G=np.tile(np.eye(4),(16,1,1)); ang={}
    for j,n in enumerate(FN):
        a=nz(N[n,2]-N[n,0]); b=nz(P[n+'3']-P[n+'1']); R=Rn.align_vectors([b],[a])[0]; ang[n]=round(float(np.degrees(R.magnitude())))
        if n=='Thumb': R=Rn.from_rotvec(R.as_rotvec()*min(1,np.radians(22)/max(R.magnitude(),1e-6)))
        R=R.as_matrix(); c=N[n,0].copy()
        for k in range(3): G[1+3*j+k][:3,:3]=R; G[1+3*j+k][:3,3]=c-R@c
        for k in range(4): N[n,k]=R@(N[n,k]-c)+c
    V=np.einsum('ij,jkl,il->ik',W16,G,np.c_[V,np.ones(len(V))])[:,:3]
    # 손목 잇기: 손목 축(팔뚝과 손바닥 사이)을 따라 원래 팔뚝 표면으로 서서히 옮긴다
    ax=nz(fa+yG*.5); t=V@ax; t1,t0=C['t1'],C['t0']; w=ss((t1-t)/(t1-t0)); tv=bv[tri]; nn=normals(V,F); out=np.sign(np.sum(nn*(V-V.mean(0)),1).sum()); nn*=out
    if out<0: F=F[:,::-1]; U=U[:,::-1]
    W=np.zeros((len(V),nb)); hi=bn.index(side+'Hand'); fi=[bn.index(f'{side}Hand{n}{k}') for n in FN for k in (1,2,3)]; W[:,hi]=W16[:,0]
    for q,k in enumerate(fi): W[:,k]+=W16[:,1+q]
    ca=lambda t_:c_of(t_); 
    def c_of(t_):
        i=(abs(bv@ax-t_)<.014)&(np.linalg.norm(bv-ax*t_,axis=1)<.1); c=ax*t_
        e1=nz(xG-ax*(xG@ax)); e2=np.cross(ax,e1)
        for a in (e1,e2): q=bv[i]@a; c=c+a*(q.min()+q.max())/2
        return c
    ts=np.linspace(t0-.02,t1+.005,12); cs=np.array([c_of(x) for x in ts]); miss=0; edge=[]
    for k in np.where(w>0)[0]:
        c=np.array([np.interp(t[k],ts,cs[:,a]) for a in range(3)]); d=V[k]-ax*(V[k]@ax)-(c-ax*(c@ax)); o=c+ax*(t[k]-c@ax); r=hit(o,nz(d),tv,bnm[tri],buv[tri],bw[tri])
        if r is None: miss+=1; continue
        p,n_,u_,w_=r; V[k]=V[k]*(1-w[k])+p*w[k]; nn[k]=nz(nn[k]*(1-w[k])+n_*w[k]); W[k]=W[k]*(1-w[k])+w_*w[k]
        if w[k]>.99: edge.append(u_)
    n2=normals(V,F); n2=nz(n2*(1-w[:,None])+nn*w[:,None]); sk=t<t0+.001; V[sk]-=n2[sk]*.0006   # 겹치는 끝은 살짝 안으로
    # 원래 손 지우기: 축 자리 t0에서 자른다
    tb=bv@ax; near=np.linalg.norm(bv-np.outer(tb,ax),axis=1)<.16; keep=[];cut=[]
    for (a,b,c,sm,ix) in T:
        k=[a,b,c]
        if not near[k].all(): continue
        q=tb[k]>t0
        if q.all(): cut.append([sm,ix,-1])
        elif q.any(): cut.append([sm,ix,1])
    print(name,side,'뒤집음',flip,'돌린 각',ang,'잇기 놓침',miss,'지운 삼각형',len(cut),'끝 자리 %.0f'%(t.min()*1000),'새 손가락 cm',{n:[round(float(np.linalg.norm(N[n,k+1]-N[n,k]))*100,1) for k in range(3)] for n in FN})
    o4=np.argsort(-W,1)[:,:4]; w4=np.take_along_axis(W,o4,1); w4/=w4.sum(1,keepdims=True)
    np.savez(H+f'{name}_{side}.npz',v=V,f=F,uv=U,palm=palm,n=n2,w16=W16,bi=o4,bw=w4,blend=w,joints=np.array([[N[n,k] for k in range(4)] for n in FN]),rot=np.array([Qr[n+str(k)] for n in FN for k in (1,2,3)]),fa=fa,ax=ax,t0=t0,cut=np.array(cut),edgeuv=np.array(edge),mid1=P['Middle1'],old=np.array([P[n+str(k)] for n in FN for k in (1,2,3)]))
    return bv,tri,tb,t0,near
if __name__=='__main__':
    src=source(); print({k:v.round(3).tolist() for k,v in src[4].items() if k[1]<1})
    for name in CFG:
        if name=='heavyguard_v2' and not os.path.exists(D+'glove.py'): CFG[name]['glove']=0
        for side in ('Left','Right'):
            bv,tri,tb,t0,near=build(name,side,src); z=np.load(H+f'{name}_{side}.npz')
            if len(sys.argv)>1:
                q=~((tb[tri]>t0+.004)&near[tri]).any(1)
                with open(sys.argv[1]+f'/{name}_{side}.obj','w') as o:
                    n=0
                    for nm,V,F in (('hand',z['v'],z['f']),('body',bv,tri[q])):
                        o.write('o '+nm+'\n'); [o.write('v %f %f %f\n'%tuple(p)) for p in V]; [o.write('f %d %d %d\n'%tuple(x+1+n)) for x in F]; n+=len(V)
