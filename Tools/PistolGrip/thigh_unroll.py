import sys,numpy as np
from PIL import Image
z=np.load(sys.argv[1]); P,U=z['P'],z['U']; im=Image.open(sys.argv[2]).convert('RGB'); T=np.asarray(im).astype(float); H,W=T.shape[:2]; print(W,H)
# 오른쪽 허벅지를 펴서 본다: 가로 = 허벅지 축 둘레 각도, 세로 = 높이
s=(P[:,:,0].mean(1)<-.01)&(P[:,:,0].mean(1)>-.30)&(P[:,:,2].mean(1)>.62)&(P[:,:,2].mean(1)<1.0); P,U=P[s],U[s]; c=np.array([-.134,-.006])
O=np.zeros((760,1440,3)); M=np.full((760,1440,2),-1.); D=np.zeros((760,1440))
rng=np.random.default_rng(0)
for p,u in zip(P,U):
    n=int(max(60,np.linalg.norm(np.cross(p[1]-p[0],p[2]-p[0]))*6e6)); r=rng.random((n,2)); f=r.sum(1)>1; r[f]=1-r[f]; w=np.c_[1-r.sum(1),r]; q=w@p; t=w@u
    a=np.degrees(np.arctan2(q[:,1]-c[1],q[:,0]-c[0]))%360; x=(a*4).astype(int)%1440; y=((1.0-q[:,2])*2000).astype(int).clip(0,759); d=np.hypot(q[:,0]-c[0],q[:,1]-c[1])
    X=(t[:,0]*W).astype(int).clip(0,W-1); Y=((1-t[:,1])*H).astype(int).clip(0,H-1); k=d>D[y,x]; D[y[k],x[k]]=d[k]; O[y[k],x[k]]=T[Y[k],X[k]]; M[y[k],x[k]]=np.c_[X,Y][k]
np.savez(sys.argv[3]+'/unroll.npz',M=M,O=O); Image.fromarray(np.clip(O*1.6,0,255).astype('u1')).save(sys.argv[3]+'/unroll.png')
