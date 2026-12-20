# 구운 그림을 게임 텍스처로: python -X utf8 human_tex.py <구운 폴더>. 맨손은 감독관형 피부색에 맞추고 손목 끝은 팔뚝 색으로 이어지게
import numpy as np,json,sys,os
from PIL import Image
from scipy.ndimage import gaussian_filter,distance_transform_edt
D=os.path.dirname(os.path.abspath(__file__))+'/'; I=sys.argv[1]+'/'; C='Assets/ShadowProtocol/Models/CharactersFinal/Textures/'; O='Assets/ShadowProtocol/Models/CharactersFinal/Hands/'; os.makedirs(O,exist_ok=True)
L=np.load(D+'human/low.npz'); uv=L['uv']; tri=L['t']; N=2048
def im(p): return np.asarray(Image.open(p).convert('RGB')).astype(float)/255
def raster(val):   # 정점 값을 UV 자리로
    R=np.zeros((N,N)); M=np.zeros((N,N),bool)
    for t,k in zip(uv,tri):
        q=np.c_[t[:,0]*N,(1-t[:,1])*N]; x0,y0=np.floor(q.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(q.max(0)+1).astype(int).clip(0,N); X,Y=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); a,b,c=q; d=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
        if abs(d)<1e-9: continue
        u=((X-a[0])*(c[1]-a[1])-(Y-a[1])*(c[0]-a[0]))/d; v=((b[0]-a[0])*(Y-a[1])-(b[1]-a[1])*(X-a[0]))/d; i=(u>=-.01)&(v>=-.01)&(u+v<=1.01); R[y0:y1,x0:x1][i]=(val[k[0]]*(1-u-v)+val[k[1]]*u+val[k[2]]*v)[i]; M[y0:y1,x0:x1]|=i
    return R,M
def fill(A,M): ix=distance_transform_edt(~M,return_distances=False,return_indices=True); return A[ix[0],ix[1]]
for name,kind in (('supervisor_v2','skin'),('heavyguard_v2','glove')):
    z=np.load(D+'human/%s_Left.npz'%name); w,M=raster(z['blend']); col=im(I+kind+'_color.png'); ao=im(I+kind+'_ao.png')[...,0]; nm=im(I+kind+'_normal.png')*2-1
    old=im(C+name+'_BaseColor.png'); msk=np.asarray(Image.open(C+name+'_HDRPMask.png').convert('RGBA')).astype(float)/255; h=len(old); e=np.concatenate([np.load(D+'human/%s_%s.npz'%(name,s))['edgeuv'] for s in ('Left','Right')]); px=(e[:,0]*h).astype(int)%h; py=((1-e[:,1])*h).astype(int)%h; ec=np.median(old[py,px],axis=0); es=np.median(msk[py,px,3]); hh=len(msk); es=np.median(msk[((1-e[:,1])*hh).astype(int)%hh,(e[:,0]*hh).astype(int)%hh,3])
    W=w[...,None]
    if kind=='skin':
        med=np.median(col[M],axis=0); rel=col/med; lum=rel.mean(-1,keepdims=True); rel=lum**.9*(rel/lum)**.75; new=ec*rel*(.45+.55*ao[...,None]**.8); sm=np.full((N,N),es)+.06*(lum[...,0]-1); ns=.62
    else:
        r=im(I+'glove_rough.png')[...,0]; new=col*(.35+.65*ao[...,None]); sm=(1-r)*.85+.03; ns=1.
    new=new*(1-W)+ec*W; sm=sm*(1-w)+es*w; a2=ao*(1-w)+w; nm[...,:2]*=ns*(1-W); nm[...,2]=np.sqrt(np.maximum(0,1-np.sum(nm[...,:2]**2,-1)))
    sv=lambda A,p:Image.fromarray((A.clip(0,1)*255).round().astype('uint8')).save(O+p)
    sv(fill(new,M),f'SP_Hand_{kind}_color.png'); sv(fill(nm*.5+.5,M),f'SP_Hand_{kind}_normal.png'); sv(fill(np.dstack([np.zeros((N,N)),a2,np.zeros((N,N)),sm]),M),f'SP_Hand_{kind}_mask.png'); print(kind,'팔뚝 색',(ec*255).round(),'매끈',round(float(es),2))
