# 밤 목표 소품 그림: 기록지 · 이름판 · 꼬리표 · 도장 철판(2026-12-20)
import os, random, math, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
D=os.path.join(os.path.dirname(os.path.abspath(__file__)),'tex'); random.seed(7); np.random.seed(7)
F=lambda s,b=False: ImageFont.truetype('C:/Windows/Fonts/'+('malgunbd.ttf' if b else 'malgun.ttf'),s)
def noise(w,h,c):
    a=np.random.rand(max(2,h//c),max(2,w//c)).astype('f4'); return np.asarray(Image.fromarray((a*255).astype('u1')).resize((w,h),3)).astype('f4')/255
def hand(t,size,c,sign=False):
    # 손글씨: 가는 글꼴을 글자마다 크기 · 기울기 · 높이를 흔들고, 물결 왜곡으로 획을 떨리게
    K=3; s=size*K; im=Image.new('L',(int(s*(len(t)+2)*1.05),s*3),0); x=s*.6; f0='malgunsl.ttf'
    num=t[:1].isdigit()
    for ch in t:
        if ch==':': # 쌍점은 점 두 개로 또렷이
            x+=s*.05; d=ImageDraw.Draw(im); [d.ellipse((x+s*.04,s*(1.5+o)-s*.055,x+s*.15,s*(1.5+o)+s*.055),fill=255) for o in(-.16,.18)]; x+=s*.24; continue
        if ch==' ': x+=s*(.10 if sign else .30); continue
        z=int(s*random.uniform(.86,1.10)); f=ImageFont.truetype('C:/Windows/Fonts/'+f0,z); g=Image.new('L',(s*2,s*2),0); ImageDraw.Draw(g).text((s,s),ch,font=f,fill=255,anchor='mm',stroke_width=K*2 if ch==':' else max(1,K//2))
        g=g.rotate(random.uniform(-7,5),3); g=g.transform(g.size,Image.AFFINE,(1,(sh:=(.08 if num else .22)+random.uniform(-.04,.05)),-s*sh,0,1,0),3)
        w=f.getlength(ch); im.paste(255,(int(x+w/2-s),int(s*.5+random.uniform(-.07,.07)*s)),g); x+=w*(.80 if sign else 1.0 if num else .90)+random.uniform(-.03,.03)*s
    if sign: # 끝을 길게 뺀 획
        d=ImageDraw.Draw(im); p=[(x-s*.5+i*s*.055,s*1.72+math.sin(i*.42)*s*.16-i*s*.012) for i in range(22)]; d.line(p,fill=235,width=K+2,joint='curve')
    a=np.asarray(im).astype('f4'); h,w=a.shape; yy,xx=np.mgrid[0:h,0:w]; n1=(noise(w,h,int(s*.38))-.5)*s*.16; n2=(noise(w,h,int(s*.38))-.5)*s*.16
    a=a[np.clip(yy+n1,0,h-1).astype(int),np.clip(xx+n2,0,w-1).astype(int)]; a*=.72+.28*noise(w,h,int(s*.25))
    im=Image.fromarray(a.astype('u1')); b=im.getbbox(); im=im.crop(b).resize(((b[2]-b[0])//K,(b[3]-b[1])//K),Image.LANCZOS)
    o=Image.new('RGBA',im.size,c+(0,)); o.putalpha(im); return o
def grime(im,k=.16):
    a=np.asarray(im).astype('f4'); h,w=a.shape[:2]; n=(noise(w,h,160)*.5+noise(w,h,40)*.3+noise(w,h,6)*.2)
    return Image.fromarray(np.clip(a*(1-k*n[...,None]),0,255).astype('u1'))
# 기록지 1024x1344
W,H=1024,1344; p=Image.new('RGB',(W,H),(226,221,205)); d=ImageDraw.Draw(p); ink=(34,36,44); pen=(26,42,104)
d.text((W/2,70),'크레인 7  안전 정지 기록',font=F(54,True),fill=ink,anchor='mm'); d.text((W/2,128),'해령항 7번 창고 야드  ·  운전 전후 반드시 기입',font=F(27),fill=ink,anchor='mm')
xs=[50,190,400,700,974]; y0=180; rh=88
d.rectangle((50,y0,974,y0+64),fill=(196,192,178))
for i,t in enumerate(['시각','구분','내용','서명']): d.text(((xs[i]+xs[i+1])/2,y0+32),t,font=F(32,True),fill=ink,anchor='mm')
rows=[('18:05','정지','작업 교대','김 태 식'),('18:20','해제','야간 하역 개시','김 태 식'),('21:40','정지','줄걸이 점검','박 선 우'),('21:55','해제','점검 이상 없음','박 선 우'),('00:30','정지','하부 작업자 있음','한 도 윤'),('01:10','정지','작업 계속 중','한 도 윤'),('02:14','해제','',''),('','',' ',''),('','','',''),('','','','')]
y=y0+64
for k,r in enumerate(rows):
    hot=r[0]=='02:14'
    for i,t in enumerate(r):
        if not t.strip(): continue
        c=(150,22,18) if hot else pen
        im=hand(t.replace(' ','') if i==3 else t,50 if hot else 44 if i==3 else 40,c,i==3); m=xs[i+1]-xs[i]-14
        if im.width>m: im=im.resize((m,int(im.height*m/im.width)),Image.LANCZOS)
        p.paste(im,(int((xs[i]+xs[i+1])/2-im.width/2),int(y+rh/2-im.height/2+random.uniform(-4,4))),im)
    y+=rh
for k in range(len(rows)+2):
    yy=y0 if k==0 else y0+64+(k-1)*rh; d.line((50,yy,974,yy),fill=(90,90,90),width=3)
for x in xs: d.line((x,y0,x,y),fill=(90,90,90),width=3)
d.text((50,y+22),'※ 정지 해제는 하부 작업자 확인 뒤, 책임자 서명이 있어야 한다.',font=F(28,True),fill=(140,30,24))
d.text((50,y+68),'기록 보관: 안전관리실   /   서식 C-07',font=F(24),fill=(90,90,90))
p=grime(p.filter(ImageFilter.GaussianBlur(.6)),.2); p.save(D+'/NP_Sheet.png')
def plate(name,w,h,bg,fg,lines):
    im=Image.new('RGB',(w,h),bg); d=ImageDraw.Draw(im); d.rectangle((8,8,w-9,h-9),outline=fg,width=5)
    for (t,s,yy) in lines: d.text((w/2,h*yy),t,font=F(s,True),fill=fg,anchor='mm')
    grime(im,.35).save(f'{D}/{name}.png')
plate('NP_PlateLog',1024,200,(206,158,28),(22,20,16),[('크레인 7  안전 정지 기록',74,.5)])
plate('NP_PlateKey',512,128,(206,158,28),(22,20,16),[('경비실 열쇠함',54,.5)])
plate('TagOfficeWide',256,128,(226,172,20),(16,14,10),[('사무동',70,.5)]) # 카드 사진용(가로)
plate('NP_TagOffice',256,440,(226,172,20),(16,14,10),[('사',146,.19),('무',146,.50),('동',146,.81)]) # 걸린 꼬리표는 세로로 길다
plate('NP_TagOther',256,440,(188,186,176),(40,40,40),[('예',120,.32),('비',120,.68)])
# 도장 철판 1024 이음매 없는 무늬(색 · 마스크 · 법선)
N=1024
def tile(c):
    a=np.random.rand(N//c,N//c); a=np.pad(a,4,mode='wrap'); im=Image.fromarray((a*255).astype('u1')).resize(((N//c+8)*c,)*2,3); o=4*c; return np.asarray(im).astype('f4')[o:o+N,o:o+N]/255
n=tile(128)*.45+tile(32)*.35+tile(8)*.2; fine=tile(4)
v=np.clip((n-.5)*3+.5,0,1); chip=np.clip((tile(8)*.45+tile(32)*.35+tile(128)*.2-.715)*16,0,1)
col=np.ones((N,N,3),'f4')*np.array([118,126,122],'f4'); col*=(.80+.28*v)[...,None]; rust=np.array([74,44,28],'f4')*(.7+.6*fine)[...,None]; col=col*(1-chip[...,None])+rust*chip[...,None]
Image.fromarray(np.clip(col,0,255).astype('u1')).save(D+'/NP_Steel_color.png')
m=np.zeros((N,N,4),'u1'); m[...,0]=0; m[...,1]=255; m[...,3]=np.clip((.40+.16*v-.26*chip)*255,0,255); Image.fromarray(m,'RGBA').save(D+'/NP_Steel_mask.png')
hgt=tile(4)*.25-chip*1.1; gx=(np.roll(hgt,-1,1)-np.roll(hgt,1,1))*1.4; gy=(np.roll(hgt,-1,0)-np.roll(hgt,1,0))*1.4
nr=np.dstack([-gx,gy,np.ones_like(gx)]); nr/=np.linalg.norm(nr,axis=2,keepdims=True); Image.fromarray(((nr*.5+.5)*255).astype('u1')).save(D+'/NP_Steel_normal.png')
