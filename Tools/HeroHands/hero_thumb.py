# 엄지를 쥔 손가락 위에 얹는 각 찾기: python -X utf8 hero_thumb.py <자세> [대는 손가락 0=검지 1=중지 사이 비율] [띄움 cm]
import sys,json,numpy as np
from scipy.optimize import minimize
import hero_pose as hp
name=sys.argv[1]; mix=float(sys.argv[2]) if len(sys.argv)>2 else .5; gap=float(sys.argv[3])/100 if len(sys.argv)>3 else .018; sg=int(sys.argv[4]) if len(sys.argv)>4 else 1
z=np.load(hp.D+'work/ghost7_Right.npz'); J=z['joints']; P=dict(hp.POSES[name])
def pts(P):
    _,G,tips=hp.skin(z,P); T=lambda f,k:(G[1+3*f+max(k-1,0)]@np.r_[J[f,k],1])[:3] if k>0 else J[f,0]
    return G,[[T(f,k) for k in range(4)] for f in range(5)]
G,Q=pts(P); x,y,N=hp.frame(J)
def dorsal(f): return G[1+sg+3*f][:3,:3]@(-N)   # 가운데 마디의 손등 쪽(굽힌 뒤)
ci=(Q[0][sg]+Q[0][sg+1])/2; cm=(Q[1][sg]+Q[1][sg+1])/2; tgt=ci*(1-mix)+cm*mix+hp.nz(dorsal(0)*(1-mix)+dorsal(1)*mix)*gap
segs=[(Q[f][k],Q[f][k+1]) for f in range(4) for k in range(3)]
def dseg(p,a,b): u=np.clip((p-a)@(b-a)/((b-a)@(b-a)),0,1); return np.linalg.norm(p-a-u*(b-a))
def cost(xv):
    P2=dict(P); P2['Thumb']=list(xv); _,Q2=pts(P2); t=Q2[4]; c=np.sum((t[3]-tgt)**2)*1e4
    for p in (t[2],(t[2]+t[3])/2,t[3],(t[1]+t[2])/2):
        for a,b in segs: c+=max(0,.0165-dseg(p,a,b))**2*4e4
    return c+1e-4*np.sum((np.array(xv)-[25,20,25,20,35])**2)
best=None
for x0 in ([30,35,35,30,55],[45,20,40,25,50],[20,50,20,35,60],[50,40,50,15,40]):
    r=minimize(cost,x0,method='L-BFGS-B',bounds=[(0,60),(-20,70),(0,70),(0,55),(0,80)])
    if best is None or r.fun<best.fun: best=r
P['Thumb']=[round(float(v),1) for v in best.x]; _,Q2=pts(P); print(name,'엄지',P['Thumb'],'끝 어긋남 cm %.2f'%(np.linalg.norm(Q2[4][3]-tgt)*100),'비용 %.3f'%best.fun)
