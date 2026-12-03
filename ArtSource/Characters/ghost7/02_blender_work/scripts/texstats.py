import bpy, sys, numpy as np
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
bpy.ops.import_scene.fbx(filepath=SRC+"/ghost7_rigged.fbx")
def arr(im):
    w,h=im.size; a=np.empty(w*h*4,np.float32); im.pixels.foreach_get(a); return a.reshape(h,w,4)
b=arr(bpy.data.images["base_color"]); o=arr(bpy.data.images["orm"])
L=b[...,:3].mean(-1)
sat=b[...,:3].max(-1)-b[...,:3].min(-1)
cyan=(b[...,2]>0.5)&(b[...,0]<0.35)
print("cyan frac", cyan.mean())
for lo,hi in [(0,0.1),(0.1,0.2),(0.2,0.3),(0.3,0.4),(0.4,0.5),(0.5,0.7),(0.7,1.01)]:
    m=(L>=lo)&(L<hi)&~cyan
    if m.sum(): print(f"L {lo}-{hi} frac {m.mean():.3f} metalB mean {o[...,2][m].mean():.3f} p10 {np.percentile(o[...,2][m],10):.2f} p90 {np.percentile(o[...,2][m],90):.2f} roughG mean {o[...,1][m].mean():.3f} AO {o[...,0][m].mean():.3f}")
print("cyan metal", o[...,2][cyan].mean(), "rough", o[...,1][cyan].mean())
h,_=np.histogram(o[...,2],bins=10,range=(0,1)); print("B hist", (h/h.sum()).round(3))
h,_=np.histogram(L,bins=10,range=(0,1)); print("L hist", (h/h.sum()).round(3))
