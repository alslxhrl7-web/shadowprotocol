import bpy, numpy as np
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/supervisor_v2_final.fbx")
o=next(o for o in bpy.data.objects if o.type=='MESH'); me=o.data
names=[g.name for g in o.vertex_groups]
hand=set(i for i,n in enumerate(names) if any(k in n for k in ("Hand","Thumb","Index","Middle","Ring","Pinky","Finger")))
print("##G",[names[i] for i in sorted(hand)][:40])
vh=np.zeros(len(me.vertices))
for v in me.vertices:
    vh[v.index]=sum(g.weight for g in v.groups if g.group in hand)
fh=np.array([vh[list(p.vertices)].mean() for p in me.polygons])
np.save(r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/supervisor_skin_20261216/face_hand.npy",fh)
print("##N",(fh>0.5).sum())
