import bpy, numpy as np
bpy.ops.wm.open_mainfile(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/FamilyB_head.blend")
o=bpy.data.objects["FamilyB_Eyes"]; me=o.data
print("UVL",[l.name for l in me.uv_layers])
uv=np.array([d.uv[:] for d in me.uv_layers.active.data]); print("UVR",uv.min(0),uv.max(0))
# uv of the most forward verts
co=np.array([v.co[:] for v in me.vertices]); fr=co[:,1]<co[:,1].min()+0.002
for p in me.polygons:
    if all(fr[i] for i in p.vertices): print("FRONTUV",[tuple(np.round(me.uv_layers.active.data[l].uv,3)) for l in p.loop_indices]); break
