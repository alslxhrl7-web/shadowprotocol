# 목 앞·옆 표면이 실제로 쓰는 UV 자리를 광선으로 뽑는다(수염 아래 ~ 깃 위)
import bpy, numpy as np, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/supervisor_v2_final.fbx")
o=next(o for o in bpy.data.objects if o.type=='MESH')
dg=bpy.context.evaluated_depsgraph_get(); eo=o.evaluated_get(dg); me=eo.to_mesh()
me.transform(o.matrix_world); me.calc_loop_triangles()
uvl=me.uv_layers.active.data
verts=[v.co.copy() for v in me.vertices]
tris=[(t.vertices[:],t.loops[:],t.polygon_index) for t in me.loop_triangles]
bvh=BVHTree.FromPolygons(verts,[t[0] for t in tris])
c=Vector((0.0035,0.06,1.48))
out=[]
for ang in range(-100,101,4):        # 몸 둘레(앞 -Y 기준 ±150°)
    a=math.radians(ang); d=Vector((math.sin(a),-math.cos(a),0))
    for zi in range(0,44):
        z=1.47+zi*0.003
        org=Vector((c.x,c.y,z))+d*0.4
        hit=bvh.ray_cast(org,-d,1.0)
        if hit[0] is None: continue
        p,n,ti,_=hit; vi,li,pi=tris[ti]
        P=[verts[i] for i in vi]
        # 무게중심 좌표
        v0,v1,v2=P[1]-P[0],P[2]-P[0],p-P[0]
        d00,d01,d11,d20,d21=v0.dot(v0),v0.dot(v1),v1.dot(v1),v2.dot(v0),v2.dot(v1)
        den=d00*d11-d01*d01 or 1e-9
        b1=(d11*d20-d01*d21)/den; b2=(d00*d21-d01*d20)/den; b0=1-b1-b2
        uv=Vector(uvl[li[0]].uv)*b0+Vector(uvl[li[1]].uv)*b1+Vector(uvl[li[2]].uv)*b2
        out.append((ang,z,uv.x,uv.y,pi))
np.save(r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/supervisor_skin_20261216/neck_rays.npy",np.array(out))
print("##N",len(out))
