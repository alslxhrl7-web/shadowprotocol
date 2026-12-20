# 중무장 오른쪽 허벅지 안쪽에 그려져 있던 뜻 없는 회색 네모를 주변 옷감으로 메운다
# python thigh_patch.py 펴서본좌표.npz 원본.png 나갈.png
import sys,numpy as np
from PIL import Image
from scipy.ndimage import binary_closing,binary_dilation,gaussian_filter
M=np.load(sys.argv[1])['M']; im=Image.open(sys.argv[2]); A=np.asarray(im).copy(); H,W=A.shape[:2]
def tex(x0,x1,y0,y1):
    q=M[y0:y1,x0:x1].reshape(-1,2); q=q[q[:,0]>=0].astype(int); m=np.zeros((H,W),bool); m[q[:,1],q[:,0]]=1; return m
hole=binary_dilation(binary_closing(tex(20,160,325,475),iterations=3),iterations=2); src=A[tex(170,300,325,475)][:,:3].astype(float)
med=np.median(src,0); yy,xx=np.where(hole); print('메우는 화소',hole.sum(),'색',med,'자리',xx.min(),xx.max(),yy.min(),yy.max())
rng=np.random.default_rng(1); n=gaussian_filter(rng.normal(size=(H,W)),1.2); n=n/n.std()*min(3.,src.mean(1).std()*.6)
f=gaussian_filter(hole.astype(float),1.5); f=np.where(hole,np.maximum(f,.0),0)*1.; f=np.clip(f*1.6,0,1)[...,None]
B=A.astype(float); B[...,:3]=B[...,:3]*(1-f)+(med+n[...,None])*f; Image.fromarray(np.clip(B,0,255).round().astype('u1'),im.mode).save(sys.argv[3])
