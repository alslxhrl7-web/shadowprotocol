# 주인공 장갑 텍스처: 경비 전술 장갑(SP_Hand_glove_*)을 바탕으로 주인공 옛 장갑 색에 맞추고, 손목 끝은 주인공 팔뚝 색으로 잇고, 손등에 푸른 빛 표식(V)을 그린다
# python -X utf8 hero_tex.py  → Assets/ShadowProtocol/Models/Ghost7/Hands/SP_HeroGlove_{color,normal,mask,emis}.png
import numpy as np,json,sys,os
from PIL import Image
from scipy.ndimage import distance_transform_edt,gaussian_filter
D=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'; PG=D+'../PistolGrip/'; A=D+'../../Assets/ShadowProtocol/'
G=A+'Models/CharactersFinal/Hands/'; T=A+'Models/Ghost7/Textures/'; O=A+'Models/Ghost7/Hands/'; os.makedirs(O,exist_ok=True)
L=np.load(PG+'human/low.npz'); uv=L['uv']; tri=L['t']; v=L['v']; N=2048
def im(p,m='RGB'): return np.asarray(Image.open(p).convert(m)).astype(float)/255
def raster(val):
    R=np.zeros((N,N)); M=np.zeros((N,N),bool)
    for t,k in zip(uv,tri):
        q=np.c_[t[:,0]*N,(1-t[:,1])*N]; x0,y0=np.floor(q.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(q.max(0)+1).astype(int).clip(0,N); X,Y=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); a,b,c=q; d=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
        if abs(d)<1e-9: continue
        u=((X-a[0])*(c[1]-a[1])-(Y-a[1])*(c[0]-a[0]))/d; w=((b[0]-a[0])*(Y-a[1])-(b[1]-a[1])*(X-a[0]))/d; i=(u>=-.01)&(w>=-.01)&(u+w<=1.01); R[y0:y1,x0:x1][i]=(val[k[0]]*(1-u-w)+val[k[1]]*u+val[k[2]]*w)[i]; M[y0:y1,x0:x1]|=i
    return R,M
def fill(Aa,M): ix=distance_transform_edt(~M,return_distances=False,return_indices=True); return Aa[ix[0],ix[1]]
def normals(v,f):
    c=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]); n=np.zeros_like(v)
    for k in range(3): np.add.at(n,f[:,k],c)
    n/=np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12); return n*np.sign(np.sum(n*(v-v.mean(0))))
col=im(G+'SP_Hand_glove_color.png'); nm=im(G+'SP_Hand_glove_normal.png')*2-1; mk=im(G+'SP_Hand_glove_mask.png','RGBA')
zg=np.load(PG+'human/heavyguard_v2_Left.npz'); wg,M=raster(zg['blend']); zh=np.load(D+'work/ghost7_Left.npz'); wh,_=raster(zh['blend'])
# 경비 팔뚝 색이 섞인 손목 끝을 되돌린다(섞임 0.9 미만인 곳만, 나머지는 장갑 손목 띠 색으로)
hg=json.load(open(PG+'body_heavyguard_v2.json',encoding='utf-8')) if False else None
edge=col[(wg>.97)&M]; ecg=np.median(edge,axis=0) if len(edge) else col[M].mean(0); base=np.where((wg<.9)[...,None],(col-ecg*wg[...,None])/np.maximum(1-wg[...,None],.1),np.median(col[(wg>.3)&(wg<.6)&M],axis=0) if ((wg>.3)&(wg<.6)&M).any() else ecg)
# 주인공 옛 장갑 색 · 팔뚝 끝 색 · 매끈함
B=json.load(open(D+'body_ghost7.json',encoding='utf-8')); old=im(T+sys.argv[1]); msk=im(T+sys.argv[2],'RGBA'); h=len(old); hm=len(msk)
def samp(img,uvs): n=len(img); return img[((1-uvs[:,1])*n).astype(int)%n,(uvs[:,0]*n).astype(int)%n]
bn=B['boneNames']; S=B['Left']; hand=[i for i,w in enumerate(S['w']) if sum(w[k+1] for k in range(0,8,2) if 'Hand' in bn[int(w[k])])>.6]; huv=np.array([S['v'][i][6:] for i in hand])
gc=np.median(samp(old,huv),axis=0); e=np.concatenate([np.load(D+f'work/ghost7_{s}.npz')['edgeuv'] for s in ('Left','Right')]); ec=np.median(samp(old,e),axis=0); es=float(np.median(samp(msk,e)[:,3])); gs=float(np.median(samp(msk,huv)[:,3]))
print('옛 장갑 색',(gc*255).round(),'팔뚝 끝 색',(ec*255).round(),'매끈함 장갑 %.2f 팔뚝 %.2f'%(gs,es))
# 장갑 색 맞춤: 무늬(밝기 변화)는 두고 평균 색만 주인공 장갑 색으로
lum=base.mean(-1,keepdims=True); ml=np.median(lum[M]); tint=gc/max(gc.mean(),1e-4); new=(lum/ml)**.8*gc.mean()*tint*.85
W=wh[...,None]; new=new*(1-W)+ec*W
sm=mk[...,3]*(1-wh)+es*wh; ao=mk[...,1]*(1-wh)+wh; nm[...,:2]*=(1-W); nm[...,2]=np.sqrt(np.maximum(0,1-np.sum(nm[...,:2]**2,-1)))
# 손등 표식: 모델 좌표(x 검지→새끼 쪽 +, z 손가락 쪽)에서 V
X,_=raster(v[:,0]); Z,_=raster(v[:,2]); NY,_=raster(normals(v,tri)[:,1])
def seg(ax,az,bx,bz): 
    dx,dz=bx-ax,bz-az; u=np.clip(((X-ax)*dx+(Z-az)*dz)/(dx*dx+dz*dz),0,1); return np.hypot(X-ax-u*dx,Z-az-u*dz)
d=np.minimum(seg(-.020,.345,.035,.430),seg(.035,.430,.090,.345)); d2=d   # V: 꼭짓점이 손가락 쪽(늘어뜨린 손에서 아래) — 옛 장갑 표식과 같은 방향
line=np.clip(1-(np.minimum(d,d2)-.0045)/.003,0,1)*np.clip((-NY-.2)/.2,0,1)*M
glow=np.clip(1-(np.minimum(d,d2))/.02,0,1)**2*np.clip((-NY-.2)/.2,0,1)*M
ecol=np.array(json.loads(sys.argv[3])) if len(sys.argv)>3 else np.array([.25,.9,1.]); emis=(line[...,None]*ecol+glow[...,None]*ecol*.12)
new=new*(1-.6*line[...,None])+ecol*.5*line[...,None]
sv=lambda Aa,p,m=None:Image.fromarray((Aa.clip(0,1)*255).round().astype('uint8'),m).save(O+p)
sv(fill(new,M),'SP_HeroGlove_color.png'); sv(fill(nm*.5+.5,M),'SP_HeroGlove_normal.png'); sv(fill(np.dstack([np.zeros((N,N)),ao,np.zeros((N,N)),sm]),M),'SP_HeroGlove_mask.png','RGBA'); sv(emis,'SP_HeroGlove_emis.png')
print('끝',O)
