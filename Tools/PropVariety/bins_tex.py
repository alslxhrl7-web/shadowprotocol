# 2026-12-21 홀 파란 상자 더미가 똑같이 되풀이된다는 검사 지적: 원래 그림에서 파란 칠만 회색·초록으로 바꾼 그림 두 장
import numpy as np, colorsys, sys
from PIL import Image
src='Assets/ShadowProtocol/Models/Props/Textures/Prop_Bins/base_color.png'; out='Assets/ShadowProtocol/Models/PropVariety/'
a=np.asarray(Image.open(src).convert('RGB')).astype('f4')/255
r,g,b=a[...,0],a[...,1],a[...,2]
blue=(b>r+0.12)&(b>g+0.06)                      # 파란 플라스틱만(흰 딱지 · 검은 손잡이 구멍 · 나무 · 종이는 그대로)
lum=0.30*r+0.59*g+0.11*b
def save(name,col,gain):
    o=a.copy(); v=(lum/ max(lum[blue].mean(),1e-3))*gain
    for i in range(3): o[...,i]=np.where(blue,np.clip(v*col[i],0,1),a[...,i])
    Image.fromarray((o*255+.5).astype('u1')).save(out+name)
    print(name,'바뀐 칸',int(blue.sum()))
save('bins_grey.png',(0.44,0.45,0.46),1.0)
save('bins_green.png',(0.16,0.33,0.20),1.0)
