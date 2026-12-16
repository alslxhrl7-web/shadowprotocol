# 렉·파란 상자·나무 상자 공용 텍스처 묶음(2048). 영역 좌표는 REG(픽셀, u0 v0 u1 v1, v는 위에서 아래)
import numpy as np, json, sys
from PIL import Image, ImageFilter
N=2048; rng=np.random.default_rng(7)
col=np.zeros((N,N,3),np.float32); hgt=np.zeros((N,N),np.float32)
REG={}
def wear(x0,y0,x1,y1):
    h,w=y1-y0,x1-x0
    m=noise(h,w,10,1.0)+noise(h,w,3,0.5)
    sc=(m>1.85)   # 벗겨진 곳: 어두운 철
    g=np.clip(noise(h,w,40,0.3),0,None)  # 때
    blk=col[y0:y1,x0:x1]
    blk*= (1-0.25*g)[...,None]
    blk[sc]=blk[sc]*0.35+np.array([0.10,0.09,0.09])*0.65
    hgt[y0:y1,x0:x1]-=sc*0.3
def noise(h,w,s,amp):
    a=rng.standard_normal((max(2,h//s+2),max(2,w//s+2))).astype(np.float32)
    im=Image.fromarray(a).resize((w,h),Image.BICUBIC); return np.asarray(im)*amp
def fill(name,x0,y0,x1,y1,rgb,var=0.05,grain=None):
    REG[name]=[x0,y0,x1,y1]; h,w=y1-y0,x1-x0
    c=np.array(rgb,np.float32)/255.
    n=noise(h,w,24,var)+noise(h,w,4,var*0.4)
    if grain=='u': n+=np.repeat(noise(h,1,3,var*1.4),w,1)
    if grain=='v': n+=np.repeat(noise(1,w,3,var*1.4),h,0)
    col[y0:y1,x0:x1]=np.clip(c[None,None,:]*(1+n[...,None]),0,1)
# 빨간 칠한 철(보·기둥 옆)
fill('paint',128,0,640,512,(150,36,26),0.07)
wear(128,0,640,512)
# 기둥 앞면: 세로 띠, 잠금 구멍(세로 긴 구멍) 줄
fill('upright',0,0,128,2048,(150,36,26),0.07)
wear(0,0,128,2048)
for y in range(20,2048,46):
    for cx in (40,88):
        col[y:y+26,cx-7:cx+7]=(0.03,0.02,0.02); hgt[y:y+26,cx-7:cx+7]=-1
# 아연 도금 회색(선반 바닥판·가새)
fill('galv',640,0,1152,512,(128,130,132),0.07)
for x in range(640,1152,32): hgt[:512, x:x+3]+=0.5; col[0:512,x:x+3]*=0.85
# 골판지 옆면 / 윗면(가운데 테이프)
fill('card',128,512,640,1024,(156,114,72),0.06)
fill('cardtop',640,512,1152,1024,(156,114,72),0.06)
col[512:1024,640+210:640+302]=np.clip(np.array((182,150,104))/255.*(1+noise(512,92,16,0.04)[...,None]),0,1); hgt[512:1024,850:942]=0.4
col[512+215:512+297,128:640]=np.clip(np.array((178,146,100))/255.*(1+noise(82,512,16,0.04)[...,None]),0,1); hgt[727:809,128:640]=0.4
for x in range(128,640,9): hgt[512:1024,x:x+2]-=0.15   # 골판지 결
# 비닐 감은 짐(희뿌연 회색, 가로 줄무늬)
REG['wrap']=[1152,512,1664,1024]
base=np.array((140,104,66),np.float32)/255.*(1+noise(512,512,24,0.06)[...,None])
for x in (0,170,341,511):  base[:,max(0,x-3):x+3]*=0.55     # 상자 이음(세로)
for y in (0,256,511): base[max(0,y-3):y+3,:]*=0.55             # 상자 이음(가로)
film=np.array((205,208,212),np.float32)/255.
a_=np.clip(0.55+noise(512,512,40,0.12)+np.repeat(noise(512,1,30,0.08),512,1),0.35,0.8)
wr=noise(512,512,14,1.0); streak=np.clip(np.abs(wr)<0.06,0,1)*0.08          # 필름 주름 하이라이트
col[512:1024,1152:1664]=np.clip(base*(1-a_[...,None])+film*a_[...,None]+streak[...,None],0,1)
hgt[512:1024,1152:1664]+=noise(512,512,14,0.8)
# 파레트 나무(결은 u 방향) / 나무 끝면
fill('wood',1152,0,2048,256,(146,106,66),0.07,'u')
fill('woodend',1152,256,1408,512,(120,86,52),0.08)
fill('dark',1664,512,2048,640,(18,18,20),0.03)
fill('card2',1408,256,1920,512,(128,90,56),0.07)
col[256+100:256+150,1408:1920]=np.clip(np.array((160,128,86))/255.*(1+noise(50,512,16,0.04)[...,None]),0,1); hgt[356:406,1408:1920]=0.4
for x in range(1408,1920,9): hgt[256:512,x:x+2]-=0.15
fill('cardlabel',1664,640,2048,1024,(162,120,78),0.06)
for x in range(1664,2048,9): hgt[640:1024,x:x+2]-=0.15
col[640+150:640+230,1664:2048]=np.clip(np.array((182,150,104))/255.*(1+noise(80,384,16,0.04)[...,None]),0,1)
col[640+250:640+340,1664+60:1664+200]=(0.86,0.86,0.83); hgt[890:980,1724:1864]=0.3
for k in range(4): col[640+262+k*18:640+268+k*18,1664+75:1664+(185 if k<3 else 140)]=(0.25,0.25,0.25)
col[640+60:640+100,1664+250:1664+330]=(0.12,0.12,0.12)
# 파란 플라스틱 상자 옆면(2026-12-16 5차: 물류 상자처럼 — 매끈한 플라스틱, 세로 갈비, 손잡이 홈, 라벨 자리)
fill('blue',128,1024,1152,1536,(30,80,148),0.015)
X0,Y0,X1,Y1=128,1024,1152,1536
def rect(x0,y0,x1,y1,mul=None,rgb=None,h=None):
    if rgb is not None: col[y0:y1,x0:x1]=rgb
    if mul is not None: col[y0:y1,x0:x1]*=mul
    if h is not None: hgt[y0:y1,x0:x1]=h
for k in range(1,8):
    x=X0+k*(X1-X0)//8
    rect(x-6,Y0+130,x+6,Y1-40,mul=0.88,h=0.7); rect(x-6,Y0+130,x-3,Y1-40,mul=1.15)
rect(X0,Y0+110,X1,Y0+130,mul=0.80,h=0.9); rect(X0,Y0+110,X1,Y0+114,mul=1.2)
rect(X0,Y1-40,X1,Y1-26,mul=0.82,h=0.8)
# 손잡이 홈: 어두운 구멍 + 위 가장자리 그늘 + 아래 가장자리 밝음
hx0,hx1,hy0,hy1=X0+360,X0+664,Y0+30,Y0+92
rect(hx0,hy0,hx1,hy1,rgb=(0.015,0.03,0.06),h=-1.2); rect(hx0,hy0,hx1,hy0+10,rgb=(0.04,0.08,0.14)); rect(hx0-6,hy1,hx1+6,hy1+6,mul=1.25)
# 라벨 자리(볼록한 테 + 연한 칸)
rect(X0+380,Y0+250,X0+644,Y0+420,mul=1.10,h=0.5); rect(X0+392,Y0+262,X0+632,Y0+408,rgb=(0.80,0.82,0.85),h=0.2)
for k in range(3): rect(X0+410,Y0+290+k*34,X0+(600 if k<2 else 520),Y0+300+k*34,rgb=(0.30,0.30,0.32))
# 뚜껑: 매끈 + 십자 갈비 + 테
fill('blueplain',1152,1024,1664,1536,(28,76,142),0.015)
rect(1152,1024+246,1664,1024+266,mul=0.85,h=0.7); rect(1152+246,1024,1152+266,1536,mul=0.85,h=0.7)
rect(1152,1024,1664,1040,mul=1.15,h=0.6); rect(1152,1520,1664,1536,mul=0.8); rect(1152,1024,1168,1536,mul=1.1); rect(1648,1024,1664,1536,mul=0.85)
# 나무 상자 판(결 u)·테두리 판·철 모서리
fill('crwood',128,1536,1152,2048,(158,92,40),0.07,'u')
for y in range(1536,2048,128): col[y:y+4,128:1152]*=0.45; hgt[y:y+4,128:1152]=-0.8
fill('crframe',1152,1536,1664,2048,(212,146,74),0.06,'u')
for yy in (1536+150,2048-150):
    for xx in (1152+22,1152+44,1664-44,1664-22):
        col[yy-6:yy+6,xx-4:xx+4]=(0.10,0.08,0.06); hgt[yy-6:yy+6,xx-4:xx+4]=-0.8
fill('metal',1664,1024,2048,1536,(44,44,48),0.06)
for cx in (1664+70,2048-70):
    for cy in (1024+70,1536-70):
        yy,xx=np.ogrid[-22:23,-22:23]; d=(xx*xx+yy*yy)<=22*22
        col[cy-22:cy+23,cx-22:cx+23][d]=(0.34,0.34,0.35); hgt[cy-22:cy+23,cx-22:cx+23][d]+=1.0
# 철판 가장자리 녹·닳음
col[1024:1536,1664:2048]*=(1+np.clip(noise(512,384,20,0.25),-0.2,0.4))[...,None]*np.array([1.0,0.92,0.85])
# 적재 표지판(노란 판, 검은 줄)
fill('sign',1664,1536,2048,1792,(214,170,30),0.04)
col[1536+30:1536+70,1664+30:2048-30]=(0.06,0.06,0.06)
for k in range(3): col[1536+110+k*40:1536+128+k*40,1664+30:1664+(330-k*60)]=(0.08,0.08,0.08)
# 2026-12-16 4차: 원본(생성 모델) 텍스처에서 깨끗한 조각을 잘라 넣는다(사진 같은 나무결·골판지·비닐). 모양은 새 것 그대로
BK='D:/Nexon/AzurPromiliaTemp/claude/s/295217321348/props_backup/'
CR=Image.open(BK+'Crate/base_color.png').convert('RGB'); SH=Image.open(BK+'Shelf/base_color.png').convert('RGB')
def put(name, src, box, tint=(1,1,1), detail=0.35, rect=None):
    x0,y0,x1,y1=rect or REG[name]
    im=src.crop(box).resize((x1-x0,y1-y0),Image.BICUBIC)
    a=np.asarray(im,np.float32)/255.*np.array(tint,np.float32)
    col[y0:y1,x0:x1]=np.clip(a,0,1)
    lum=a.mean(-1); bl=lum.copy()
    for ax in (0,1):
        for _ in range(3): bl=(np.roll(bl,4,ax)+bl*2+np.roll(bl,-4,ax))/4
    hgt[y0:y1,x0:x1]=(lum-bl)*detail*6
put('crwood', CR, (45,84,282,298), (0.98,0.95,0.92))
put('crframe', CR, (45,92,282,130), (1.10,1.06,1.0))
put('metal', CR, (282,318,314,352), (1,1,1), 1.2)
put('card', SH, (30,1565,174,1698))
put('cardtop', SH, (30,1565,174,1698))
put('card2', SH, (30,1565,174,1698), (0.86,0.84,0.80))
put('wrap', SH, (268,1240,392,1352))
put('wood', CR, (45,130,282,168), (0.95,0.90,0.82))
put('woodend', CR, (60,180,160,280), (0.78,0.72,0.64))
# 라벨 상자: 골판지 조각 위에 흰 라벨·바코드 칸
put('cardlabel', SH, (30,1565,174,1698), (1.02,1.0,0.97))
col[640+250:640+340,1664+60:1664+200]=(0.86,0.86,0.83); hgt[890:980,1724:1864]=0.3
for k in range(4): col[640+262+k*18:640+268+k*18,1664+75:1664+(185 if k<3 else 140)]=(0.25,0.25,0.25)
Image.fromarray((col**(1/1.0)*255).astype(np.uint8)).save(sys.argv[1]+'/base_color.png')
# 높이 → 법선
k=np.array([1,4,6,4,1],np.float32)/16; h=hgt.copy()
for ax in (0,1): h=sum(np.roll(h,i-2,ax)*k[i] for i in range(5))
dx=np.zeros_like(h); dy=np.zeros_like(h); dx[:,1:-1]=(h[:,2:]-h[:,:-2]); dy[1:-1]=(h[2:]-h[:-2])
s=0.6; nx=-dx*s; ny=dy*s; nz=np.ones_like(h); l=np.sqrt(nx*nx+ny*ny+nz*nz)
nm=np.stack([nx/l,ny/l,nz/l],-1)*0.5+0.5
Image.fromarray((nm*255).astype(np.uint8)).save(sys.argv[1]+'/normal.png')
# orm(지금 재질은 안 씀, 자리 맞춤): 가림 1, 거칠기 0.75, 금속 0
Image.new('RGB',(N,N),(255,191,0)).save(sys.argv[1]+'/orm.png')
json.dump(REG,open(sys.argv[1]+'/regions.json','w'))
