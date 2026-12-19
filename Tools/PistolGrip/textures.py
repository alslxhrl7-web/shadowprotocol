# 권총 재질 텍스처(이어 붙는 512px = 실제 2cm): 손잡이 까끌한 돌기, 폴리머 잔결, 강철 미세 흠집
import numpy as np,sys
from PIL import Image
O=sys.argv[1]; N=512; rng=np.random.default_rng(19)
f=np.fft.fftfreq(N)*N; FX,FY=np.meshgrid(f,f)
def noise(lo,hi,sx=1,sy=1):
    r=np.hypot(FX*sx,FY*sy); z=np.fft.ifft2(np.fft.fft2(rng.normal(size=(N,N)))*np.exp(-(r/hi)**2)*(1-np.exp(-(r/lo)**2))).real; return z/z.std()
def nrm(h,k,n):
    dx=(np.roll(h,-1,1)-np.roll(h,1,1))*k; dy=(np.roll(h,-1,0)-np.roll(h,1,0))*k   # 행은 아래로 → 초록은 위가 +
    v=np.dstack([-dx,dy,np.ones_like(h)]); v/=np.linalg.norm(v,axis=2,keepdims=True); Image.fromarray(((v*.5+.5)*255).round().astype('u1')).save(O+n)
def mask(m,ao,s,n): Image.fromarray((np.dstack([np.full((N,N),m),ao,np.zeros((N,N)),np.clip(s,0,1)])*255).round().astype('u1'),'RGBA').save(O+n)
y,x=np.mgrid[0:N,0:N]/N; c=13
u,v=(x*c)%1-.5,(y*c)%1-.5; d=np.maximum(abs(u),abs(v)); st=np.clip((.40-d)/.16,0,1); st=st*st*(3-2*st)
g=noise(20,120)
nrm(st*1.0+g*.01,4,'SP_GuardPistol_Grip_normal.png'); mask(0,.8+.2*st,.24+.10*st+.02*g,'SP_GuardPistol_Grip_mask.png')
nrm(g*.10+noise(6,40)*.06,1.1,'SP_GuardPistol_Polymer_normal.png'); mask(0,np.ones((N,N)),.36+.03*g,'SP_GuardPistol_Polymer_mask.png')
br=noise(3,90,.12,1); sc=np.clip(noise(4,200,.05,1)-2.4,0,1)
nrm(br*.02,1.6,'SP_GuardPistol_Steel_normal.png'); mask(1,np.ones((N,N)),.56+.03*br+.10*sc,'SP_GuardPistol_Steel_mask.png')
for n in ('Grip','Polymer','Steel'):   # 요철이 세면 옆면 전체에 빛이 번져 폴리머가 강철보다 밝아진다(13차 검사)
    v=np.asarray(Image.open(O+'SP_GuardPistol_%s_normal.png'%n),float)/127.5-1; print(n,'평균 기울기 %.1f도'%np.degrees(np.arccos(np.clip(v[...,2],-1,1))).mean())
