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
nrm(st*1.0+g*.01,2.2,'SP_GuardPistol_Grip_normal.png'); mask(0,.8+.2*st,.24+.10*st+.02*g,'SP_GuardPistol_Grip_mask.png')
nrm(g*.10+noise(6,40)*.06,1.1,'SP_GuardPistol_Polymer_normal.png'); mask(0,np.ones((N,N)),.36+.03*g,'SP_GuardPistol_Polymer_mask.png')
br=noise(3,90,.12,1); sc=np.clip(noise(4,200,.05,1)-2.4,0,1)
nrm(br*.02,1.6,'SP_GuardPistol_Steel_normal.png'); mask(1,np.ones((N,N)),.56+.018*br+.10*sc,'SP_GuardPistol_Steel_mask.png')
# 나일론 천: 굵은 실이 엇갈린 짜임
c=16; a,b=(x*c*2)%2,(y*c*2)%2; over=((np.floor(x*c*2)+np.floor(y*c*2))%2); w1=np.sin(np.pi*(x*c*2%1)); w2=np.sin(np.pi*(y*c*2%1)); wv=np.where(over>0,w1*(.6+.4*w2),w2*(.6+.4*w1))
nrm(wv*.9+g*.03,1.2,'SP_GuardPistol_Weave_normal.png'); mask(0,.70+.30*wv,.24+.10*wv+.02*g,'SP_GuardPistol_Weave_mask.png')
# 몸 옷감에 얹는 디테일 맵(HDRP: 빨강 밝기 · 초록 노멀Y · 파랑 매끈함 · 알파 노멀X)
h=wv*.9+g*.03; dx=(np.roll(h,-1,1)-np.roll(h,1,1))*1.2; dy=(np.roll(h,-1,0)-np.roll(h,1,0))*1.2; l=np.sqrt(dx*dx+dy*dy+1); Image.fromarray((np.dstack([.40+.20*(wv-wv.min())/np.ptp(wv)*1.0,dy/l*.5+.5,.40+.06*(wv-wv.mean()),-dx/l*.5+.5]).clip(0,1)*255).round().astype('u1'),'RGBA').save(O+'SP_GuardPistol_Weave_detail.png')
for n in ('Grip','Polymer','Steel','Weave'):   # 요철이 세면 옆면 전체에 빛이 번져 폴리머가 강철보다 밝아진다(13차 검사)
    v=np.asarray(Image.open(O+'SP_GuardPistol_%s_normal.png'%n),float)/127.5-1; print(n,'평균 기울기 %.1f도'%np.degrees(np.arccos(np.clip(v[...,2],-1,1))).mean())

# 주머니 전용 그림(1024px): 위 왼쪽 = 몸통 앞면, 위 오른쪽 = 덮개 앞면, 아래 = 민천. 굵은 짜임 + 가장자리 겹박음 + 때 · 닳음
from scipy.ndimage import gaussian_filter as gf
M_=1024; yy,xx=np.mgrid[0:M_,0:M_].astype(float); rg=np.random.default_rng(23); nn_=lambda s:(lambda q:q/q.std())(gf(rg.normal(size=(M_,M_)),s,mode='wrap'))
pt=8.; a_,b_=xx/pt,yy/pt; ov=(np.floor(a_)+np.floor(b_))%2; th1,th2=np.sin(np.pi*(a_%1)),np.sin(np.pi*(b_%1)); wv2=np.where(ov>0,th1*(.55+.45*th2),th2*(.55+.45*th1))
H2=.55*wv2; col=np.ones((M_,M_)); n1,n2,n3=nn_(40),nn_(9),nn_(1.2); col*=1+.028*n1+.022*n2+.03*n3+.10*(wv2-.5)
for x0 in (0,512):
    X0,Y0=xx-x0,yy; ins=(X0>=0)&(X0<512)&(Y0<512); ed_=np.minimum(np.minimum(X0,511-X0),np.minimum(Y0,511-Y0)); al=np.where(np.minimum(X0,511-X0)<np.minimum(Y0,511-Y0),Y0,X0)
    for dst in (30,46):   # 겹박음: 실 9 · 빈칸 5 화소, 실 자리는 눌린 골
        ln=np.clip(1.6-abs(ed_-dst)/1.9,0,1)*ins; on_=((al%15)<10); H2-=.55*np.clip(1-abs(ed_-dst)/5,0,1)*ins; H2+=1.1*ln*on_; col*=1+(.42*ln*on_-.26*np.clip(1-abs(ed_-dst)/5,0,1)*(1-ln*on_))*ins
    col*=1+np.where(ins,.20*np.clip(1-ed_/11,0,1)*np.clip(.6+.5*n2,0,1.3)-.10*np.clip((Y0-330)/180,0,1)*np.clip(.6+.5*n1,0,1.4),0)   # 테두리 닳음 · 아래쪽 때
rgb=np.array([.205,.200,.176])*col[...,None]+np.array([.003,.001,-.002])*n1[...,None]
Image.fromarray((rgb.clip(0,1)*255).round().astype('u1')).save(O+'SP_GuardPistol_Pouch_color.png')
dx=(np.roll(H2,-1,1)-np.roll(H2,1,1))*.9; dy=(np.roll(H2,-1,0)-np.roll(H2,1,0))*.9; v=np.dstack([-dx,dy,np.ones_like(H2)]); v/=np.linalg.norm(v,axis=2,keepdims=True); Image.fromarray(((v*.5+.5)*255).round().astype('u1')).save(O+'SP_GuardPistol_Pouch_normal.png')
Image.fromarray((np.dstack([0*col,.72+.28*wv2.clip(0,1),0*col,np.clip(.14+.06*wv2,0,1)])*255).round().astype('u1'),'RGBA').save(O+'SP_GuardPistol_Pouch_mask.png')

# 슬라이드 전용 그림(펼침은 pistol_build.py): 실제 모서리 자리에 닳음, 권총집에 쓸린 총구 쪽, 옅은 긁힘
from scipy.ndimage import gaussian_filter
W_,H_=2048,1024; zz=(np.arange(W_)+.5)/W_*180-2; out=[]; rng=np.random.default_rng(7)
def nz2(sx,sy): q=gaussian_filter(rng.normal(size=(H_//2,W_)),(sy,sx),mode='wrap'); return q/q.std()
for right in (1,0):   # 그림 윗줄 = 세로 값이 큰 쪽 = 오른쪽 면
    ss_=(1-(np.arange(H_//2)+.5)/(H_//2))*40; Z,S=np.meshgrid(zz,ss_); wear=np.zeros_like(Z); n1,n2=nz2(26,5),nz2(5,2); br=lambda b:np.clip(.62+b+.34*n1+.16*n2,0,1)
    front=np.exp(-((174-Z).clip(0)/26)); back=np.exp(-(Z.clip(0)/16))
    def line(d,w,b): return np.clip(1.25-d/w,0,1)*br(b)
    wear=np.maximum(wear,line(abs(S-16.9),.85+.15*front,.20+.12*front))            # 옆면 위 모서리
    wear=np.maximum(wear,line(abs(S-25.4),.50+.10*front,-.14+.12*front))           # 윗면 모서리
    wear=np.maximum(wear,line(abs(174-Z),.9,.28)); wear=np.maximum(wear,line(abs(Z),.8,.18))
    wear=np.maximum(wear,np.clip(front*1.1-1.0+.16*n1+.10*n2,0,.10)*(S<26))        # 총구 쪽 쓸림
    for z0,top,k in [(9+i*4.6,16.6,0) for i in range(6)]+[(136+i*4.6,15.5,1) for i in range(5)]:
        for e in (z0,z0+2.1): wear=np.maximum(wear,line(abs(Z-e),.42,-.10)*(S>2.4)*(S<top)*np.clip((S-top+7)/7,0,1)*.6)
    if right:
        in_=(Z>74)&(Z<106); wear=np.maximum(wear,line(abs(S-9.6),.6,.05)*in_); 
        for e in (76,104): wear=np.maximum(wear,line(abs(Z-e),.6,.05)*(S>9.6))
    scr=np.zeros_like(Z)
    for _ in range(70):   # 앞뒤로 난 가는 긁힘
        x0,y0=rng.uniform(0,W_),rng.uniform(0,H_//2); L=rng.uniform(40,320); sl_=rng.normal(0,.05); t=np.arange(int(L)); xi=(x0+t).astype(int)%W_; yi=(y0+sl_*t).astype(int); ok=(yi>=0)&(yi<H_//2); scr[yi[ok],xi[ok]]=np.maximum(scr[yi[ok],xi[ok]],(np.sin(np.pi*t/L)*rng.uniform(.2,.75))[ok])
    scr=gaussian_filter(scr,.8)*1.5; wear=gaussian_filter(np.maximum(wear,scr*.6).clip(0,1),.9); out.append((wear,nz2(9,9)*.5+nz2(60,30)*.5,nz2(22,.7)))
wear=np.vstack([o[0] for o in out]); bl=np.vstack([o[1] for o in out]); gr=np.vstack([o[2] for o in out]); SS=np.vstack([np.repeat(((1-(np.arange(H_//2)+.5)/(H_//2))*40)[:,None],W_,1)]*2); tp=np.clip((SS-25.9)/.8,0,1); wear*=1-.85*tp; gr*=1-.9*tp   # 윗면은 위 조명을 스쳐 받아 흰 점이 튄다: 결 · 닳음을 뺀다
base=np.array([.232,.238,.252]); hi=np.array([.56,.552,.53]); col=base*(1+.022*bl+.018*gr)[...,None]; col=col*(1-wear[...,None])+hi*wear[...,None]
Image.fromarray((col.clip(0,1)*255).round().astype('u1')).save(O+'SP_GuardPistol_Slide_color.png')
Image.fromarray((np.dstack([.82+.10*wear,np.ones_like(wear),0*wear,(.52-.10*tp+.06*wear+.008*gr+.006*bl).clip(0,1)])*255).round().astype('u1'),'RGBA').save(O+'SP_GuardPistol_Slide_mask.png')
h=gr*.015-wear*.10; dx=np.roll(h,-1,1)-np.roll(h,1,1); dy=np.roll(h,-1,0)-np.roll(h,1,0); v=np.dstack([-dx,dy,np.ones_like(h)]); v/=np.linalg.norm(v,axis=2,keepdims=True); Image.fromarray(((v*.5+.5)*255).round().astype('u1')).save(O+'SP_GuardPistol_Slide_normal.png'); print('슬라이드 닳음 평균',wear.mean().round(3))
