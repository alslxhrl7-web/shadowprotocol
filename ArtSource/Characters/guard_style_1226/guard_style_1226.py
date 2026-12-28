# 2026-12-26 조끼(반장형) 경비 supervisor_v2 의 화풍을 방호복 경비 heavyguard_v2 쪽(낮은 채도·무광·촘촘한 텍스처)에 맞춘다. 새 생성 없이 텍스처 손질만.
# 사용: python guard_style_1226.py <원본 폴더(CharactersFinal)> <출력 폴더>
#  - 남색 옷: 채도 ×0.58, 밝기 ×0.86, 큰 얼룩(±7%)·천 결(±5%) 더함
#  - 피부: 채도 ×0.70, 밝기 ×0.90, 색상 살짝 붉은 쪽, 큰 얼룩(±5%)·잔결(±2.5%) → 단색 주황 「만화 피부」 제거
#  - 어두운 부분(모자·벨트·수염·신발): 잔결(±6%)
#  - 전체: 노멀 맵에서 뽑은 굴곡(골)을 색에 22% 곱해 옷 주름·얼굴 굴곡이 색에서도 읽히게(방호복 경비 텍스처 밀도에 맞춤)
#  - 손 텍스처(SP_Hand_skin_color)에도 같은 피부 식을 써서 손목 경계 색이 어긋나지 않게
import sys, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
src,out=sys.argv[1:3]
rng=np.random.default_rng(1226)
def hsv(a):
    mx=a.max(-1); mn=a.min(-1); d=mx-mn; s=np.where(mx>0,d/np.maximum(mx,1e-6),0); dd=np.maximum(d,1e-6)
    r,g,b=a[...,0],a[...,1],a[...,2]; h=np.zeros_like(mx); m=d>1e-6
    h=np.where(m&(mx==r),((g-b)/dd)%6,h); h=np.where(m&(mx==g)&(mx!=r),(b-r)/dd+2,h); h=np.where(m&(mx==b)&(mx!=r)&(mx!=g),(r-g)/dd+4,h)
    return h*60,s,mx
def rgb(h,s,v):
    h=(h%360)/60; i=np.floor(h).astype(int); f=h-i; p=v*(1-s); q=v*(1-s*f); t=v*(1-s*(1-f)); i=i%6
    r=np.choose(i,[v,q,p,p,t,v]); g=np.choose(i,[t,v,v,q,p,p]); b=np.choose(i,[p,p,t,v,v,q]); return np.stack([r,g,b],-1)
def noise(shape,sigma,amp):
    n=gaussian_filter(rng.standard_normal(shape),sigma,mode="wrap"); return 1+amp*n/np.abs(n).max()
def weave(shape,amp):
    y,x=np.mgrid[0:shape[0],0:shape[1]]; w=(np.sin(x*np.pi/2)*np.sin(y*np.pi/2)); n=rng.standard_normal(shape)*0.6
    return 1+amp*np.clip(0.6*w+0.4*n,-1,1)
def skin_fix(h,s,v,big,fine):
    return h-3.0, s*0.70, v*0.90*big*fine
def run_body():
    im=Image.open(src+"/Textures/supervisor_v2_BaseColor.png"); A=np.asarray(im.convert("RGBA")).astype(np.float64)/255; a=A[...,:3]; sh=a.shape[:2]
    h,s,v=hsv(a)
    skin=gaussian_filter(((h>10)&(h<45)&(s>0.25)&(v>0.45)).astype(float),1.2); navy=gaussian_filter(((h>200)&(h<245)&(s>0.25)&(v>0.08)).astype(float),1.2); dark=gaussian_filter((v<0.2).astype(float),1.2)
    big1=noise(sh,45,0.07); big2=noise(sh,30,0.05); fine=noise(sh,0.8,0.025); wv=weave(sh,0.05); grit=noise(sh,1.0,0.06)
    hs,ss,vs=skin_fix(h,s,v,big2,fine); c_skin=rgb(hs,ss,np.clip(vs,0,1))
    c_navy=rgb(h,s*0.58,np.clip(v*0.86*big1*wv,0,1))
    c_dark=a*grit[...,None]
    o=a.copy()
    for m,c in ((navy,c_navy),(skin,c_skin),(dark,c_dark)): o=o*(1-m[...,None])+c*m[...,None]
    # 굴곡: 노멀 맵 기울기의 발산 → 골(오목)은 어둡게, 마루는 조금 밝게
    N=np.asarray(Image.open(src+"/Textures/supervisor_v2_Normal.png").convert("RGB")).astype(np.float64)/255*2-1
    div=np.gradient(N[...,0],axis=1)+np.gradient(N[...,1],axis=0); div=gaussian_filter(div,1.5); cav=np.clip(div/ (np.percentile(np.abs(div),99)+1e-9),-1,1)
    O=np.asarray(Image.open(src+"/Textures/supervisor_v2_Occlusion.png").convert("L")).astype(np.float64)/255
    o=o*(1+0.22*cav[...,None])*(0.80+0.20*O[...,None])
    A2=A.copy(); A2[...,:3]=np.clip(o,0,1); Image.fromarray((A2*255+0.5).astype(np.uint8),"RGBA").save(out+"/supervisor_v2_BaseColor.png")
    h2,s2,v2=hsv(A2[...,:3]); m=v2>0.02
    print("BODY S mean",round(float(s[m].mean()),3),"->",round(float(s2[m].mean()),3),"V mean",round(float(v[m].mean()),3),"->",round(float(v2[m].mean()),3),"skin rgb",a[skin>0.9].mean(0).round(3),"->",A2[...,:3][skin>0.9].mean(0).round(3),"navy",a[navy>0.9].mean(0).round(3),"->",A2[...,:3][navy>0.9].mean(0).round(3))
def run_hand():
    im=Image.open(src+"/Hands/SP_Hand_skin_color.png"); A=np.asarray(im.convert("RGBA")).astype(np.float64)/255; a=A[...,:3]; sh=a.shape[:2]
    h,s,v=hsv(a); hs,ss,vs=skin_fix(h,s,v,noise(sh,30,0.05),noise(sh,0.8,0.025)); A2=A.copy(); A2[...,:3]=np.clip(rgb(hs,ss,np.clip(vs,0,1)),0,1)
    Image.fromarray((A2*255+0.5).astype(np.uint8),"RGBA").convert(im.mode).save(out+"/SP_Hand_skin_color.png"); print("HAND rgb",a.reshape(-1,3).mean(0).round(3),"->",A2[...,:3].reshape(-1,3).mean(0).round(3),im.mode)
run_body(); run_hand()
