# 주인공 몸 메시의 삼각형별 UV·쉼 자세 3D 위치와 팔 뼈 위치를 내보낸다
import bpy, numpy as np, json
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/Ghost7/ghost7.fbx")
arm=next(o for o in bpy.data.objects if o.type=='ARMATURE')
o=next(o for o in bpy.data.objects if o.type=='MESH' and o.name.endswith('body'))
me=o.data; me.calc_loop_triangles(); M=o.matrix_world
uv=me.uv_layers.active.data
P=np.array([tuple(M@v.co) for v in me.vertices])
T=[]; 
for t in me.loop_triangles:
    T.append([*P[t.vertices[0]],*P[t.vertices[1]],*P[t.vertices[2]],*uv[t.loops[0]].uv,*uv[t.loops[1]].uv,*uv[t.loops[2]].uv])
np.save(r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ghost7_emissive_20261216/tris.npy",np.array(T))
B={b.name:[list(arm.matrix_world@b.head_local),list(arm.matrix_world@b.tail_local)] for b in arm.data.bones}
json.dump(B,open(r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ghost7_emissive_20261216/bones.json","w"))
print("##N",len(T))
