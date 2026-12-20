# 감독관형 맨팔에 사람 피부 결을 넣는다(사람 손 모델과 이어지게): 잔주름 · 모공 · 잔털 · 얼룩 · 핏줄, 번들거림 줄임
# python -X utf8 arm_skin.py <손대기 전 그림 폴더(BaseColor · Normal · HDRPMask.png)> <uv.npz(P 삼각형 좌표 · U)>  (프로젝트 폴더에서)
import numpy as np,sys
from PIL import Image
from scipy.ndimage import gaussian_filter,distance_transform_edt,binary_dilation
I,UV=sys.argv[1:3]; O='Assets/ShadowProtocol/Models/CharactersFinal/Textures/supervisor_v2_'
z=np.load(UV); P,U=z['P'],z['U']; im={k:Image.open(f'{I}/{k}.png') for k in ('BaseColor','Normal','HDRPMask')}; A={k:np.asarray(v).astype(float) for k,v in im.items()}; N=A['BaseColor'].shape[0]; print({k:(v.shape,im[k].mode) for k,v in A.items()})
c=P.mean(1); sel=np.where((abs(c[:,0])>.436)&(abs(c[:,0])<.80))[0]; M=np.zeros((N,N),bool); Q=np.zeros((N,N,3)); sc=[]
for i in sel:
    t=U[i]*[N,-N]+[0,N]; a,b,e=t; d=(b[0]-a[0])*(e[1]-a[1])-(b[1]-a[1])*(e[0]-a[0])
    if abs(d)<1e-9: continue
    sc.append(np.sqrt(abs(d)/np.linalg.norm(np.cross(P[i,1]-P[i,0],P[i,2]-P[i,0]))))
    x0,y0=np.floor(t.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(t.max(0)+1).astype(int).clip(0,N); X,Y=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); u=((X-a[0])*(e[1]-a[1])-(Y-a[1])*(e[0]-a[0]))/d; v=((b[0]-a[0])*(Y-a[1])-(b[1]-a[1])*(X-a[0]))/d; k=(u>=-.02)&(v>=-.02)&(u+v<=1.02)
    M[y0:y1,x0:x1]|=k; Q[y0:y1,x0:x1][k]=(P[i,0]+u[...,None]*(P[i,1]-P[i,0])+v[...,None]*(P[i,2]-P[i,0]))[k]
ppm=np.median(sc); C=A['BaseColor'][...,:3]; skin=M&(C[...,0]>120)&(C[...,0]-C[...,2]>45); print('팔 텍셀',M.sum(),'살색',skin.sum(),'텍셀/m %.0f'%ppm,'살 중앙값',np.median(C[skin],0),'매끈',np.median(A['HDRPMask'][...,3][skin])/255)
sl=(abs(c[:,0])>.30)&(abs(c[:,0])<.41); s2=(U[sl].mean(1)*[N,-N]+[0,N]).astype(int).clip(0,N-1); col=np.median(C[s2[:,1],s2[:,0]],0)/255; lin=np.where(col<.04045,col/12.92,((col+.055)/1.055)**2.4); print('소매 색(선형)',lin.round(4),'매끈',np.median(A['HDRPMask'][...,3][s2[:,1],s2[:,0]])/255)
rng=np.random.default_rng(5); p=Q[skin]; x=abs(p[:,0]); s3=lambda f:None
def n3(freq,seed,st=(1,1,1)):   # 3차원 값 잡음(UV 이음매가 안 보인다)
    g=np.random.default_rng(seed).normal(size=(48,48,48)); q=p*np.array(st)*freq; i=np.floor(q).astype(int); f=q-i; f=f*f*(3-2*f); r=0
    for a in (0,1):
        for b in (0,1):
            for e in (0,1): r=r+g[(i[:,0]+a)%48,(i[:,1]+b)%48,(i[:,2]+e)%48]*(f[:,0] if a else 1-f[:,0])*(f[:,1] if b else 1-f[:,1])*(f[:,2] if e else 1-f[:,2])
    return r
hgt=np.zeros((N,N)); fade=np.clip((.735-x)/.05,0,1)*.65+.35   # 손 쪽으로 갈수록 손 그림에 맡긴다
px=1/ppm; pore=n3(min(700,.45*ppm),1); crease=-np.abs(n3(260,2,(1,.55,.55)))-.6*np.abs(n3(420,3,(1.5,.6,.6))); vein=np.exp(-(n3(26,4,(.35,1,1))/.085)**2)*np.clip(n3(9,5)+.35,0,1); back=np.clip((p[:,2]-1.39)/.05,0,1)
hgt[skin]=(pore*.30+crease*.55+vein*.9)*fade; hair=np.zeros(len(p))
hn=n3(900,6,(.07,1,1)); hair=np.clip(hn-1.45,0,.8)/.8*np.clip(n3(30,7)+.5,0,1)*(.35+.65*back)*np.clip((.72-x)/.06,0,1)
mot=n3(60,8)*.030+n3(17,9)*.035+pore*.028+crease*.030; mul=1+mot[:,None]*[.6,1.,1.1]; mul-=hair[:,None]*np.array([.34,.38,.34]); mul-=(vein*.07)[:,None]*[1.3,.6,.35]
mul-=(np.clip(n3(95,10)-1.75,0,.5)*.35)[:,None]*[.7,1,1]; und=np.clip((1.405-p[:,2])/.05,0,1); mul+=(und*.05)[:,None]*[.6,1,1.1]
B=A['BaseColor'].copy(); gm=C[skin].mean(1,keepdims=True); base=C[skin]*.90+gm*.10; B[...,:3][skin]=(base*mul).clip(0,255)   # 채도를 조금 낮춰 손 색에 맞춘다
n=A['Normal'].copy(); nn=n[...,:3]/127.5-1; h=hgt*1.0; hf=np.where(skin,h,0); gx=(np.roll(hf,-1,1)-np.roll(hf,1,1))*.5; gy=(np.roll(hf,-1,0)-np.roll(hf,1,0))*.5; ins=~binary_dilation(~skin,iterations=2); k=.16
nn[...,0]-=gx*k*ins; nn[...,1]+=gy*k*ins; nn/=np.maximum(np.linalg.norm(nn,axis=2,keepdims=True),1e-6); n[...,:3][skin]=((nn*.5+.5)*255)[skin]
m=A['HDRPMask'].copy(); s=m[...,3]; s[skin]=(s[skin]*.80+(crease*9+pore*7-hair*10)).clip(20,200)
for key,a in (('BaseColor',B),('Normal',n),('HDRPMask',m)): Image.fromarray(a.round().clip(0,255).astype('uint8'),im[key].mode).save(O+key+'.png')
