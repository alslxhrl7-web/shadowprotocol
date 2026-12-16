# 2026-12-16 반장 SSS 마스크: 얼굴·목·손 면 중 피부색 픽셀만 1 (옷·모자·수염은 0)
import numpy as np, os
from PIL import Image, ImageDraw
from scipy import ndimage as nd
HERE=os.path.dirname(os.path.abspath(__file__))
TEX=os.path.join(HERE,"..","..","Assets","ShadowProtocol","Models","CharactersFinal","Textures")
B=np.array(Image.open(os.path.join(TEX,"supervisor_v2_BaseColor.png")).convert("RGB")).astype(float)
H,W=B.shape[:2]
T=np.load(os.path.join(HERE,"tris.npy")); FZ=np.load(os.path.join(HERE,"face_z.npy")); FH=np.load(os.path.join(HERE,"face_hand.npy"))
reg=Image.new("L",(W,H),0); dr=ImageDraw.Draw(reg)
for t,(z,y),h in zip(T,FZ,FH):
    if (z>1.40) or h>0.5:
        dr.polygon([(t[0]*W,(1-t[1])*H),(t[2]*W,(1-t[3])*H),(t[4]*W,(1-t[5])*H)],fill=255)
reg=np.array(reg)>0
r,g,b=B[...,0],B[...,1],B[...,2]
skin=(r>b*1.2)&(r>=g)&(g>b)&(g>r*0.5)&(b>r*0.28)&(r>90)&(r<250)
m=reg&skin
m=nd.binary_opening(m,iterations=1); m=nd.binary_closing(m,iterations=2)
lab,n=nd.label(m); sz=nd.sum(m,lab,range(1,n+1)); keep=np.isin(lab,1+np.nonzero(sz>=60)[0])
out=nd.gaussian_filter(keep.astype(float),1.0)
# 여백으로 번지게(밉맵 가장자리)
grow=nd.grey_dilation(out,size=5); out=np.where(reg,out,grow*0.0+np.maximum(out,grow*(~reg)))
Image.fromarray((np.clip(out,0,1)*255).astype(np.uint8)).save(os.path.join(TEX,"supervisor_v2_SSSMask.png"))
prev=(B*0.4).astype(np.uint8); prev[keep]=[255,120,60]
Image.fromarray(prev).resize((1024,1024)).save("D:/Nexon/AzurPromiliaTemp/claude/s/295217321348/sss_prev.jpg")
print("피부 픽셀",int(keep.sum()),"영역 픽셀",int(reg.sum()))
