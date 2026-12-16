import bpy, numpy as np
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/supervisor_v2_final.fbx")
o=next(o for o in bpy.data.objects if o.type=='MESH'); me=o.data; uv=me.uv_layers.active.data
tri=[]
for p in me.polygons:
    L=list(p.loop_indices)
    for k in range(1,len(L)-1):
        tri.append([uv[L[0]].uv[:],uv[L[k]].uv[:],uv[L[k+1]].uv[:],[p.index]*2])
np.save(r"D:/Nexon/AzurPromiliaTemp/claude/s/295217321348/skin/tris.npy",np.array([[a[0],a[1],b[0],b[1],c[0],c[1],f[0]] for a,b,c,f in tri],dtype=np.float64))
print("##N",len(tri),len(me.polygons))
