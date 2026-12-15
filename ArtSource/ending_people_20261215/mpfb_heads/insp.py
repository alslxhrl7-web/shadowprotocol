import bpy, sys, json
import numpy as np
out = {}
for n in ["FamilyA","FamilyB","Lawyer","Paramedic"]:
    bpy.ops.wm.open_mainfile(filepath=f"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/{n}_body_copy.blend")
    ob = next(o for o in bpy.data.objects if o.type=="MESH"); arm = next(o for o in bpy.data.objects if o.type=="ARMATURE")
    B = arm.data.bones
    d = {k: [round(x,4) for x in (arm.matrix_world @ B[k].head_local)] + [round(x,4) for x in (arm.matrix_world @ B[k].tail_local)] for k in ["Neck","Head","Spine2","LeftShoulder","RightShoulder"] if k in B}
    co = np.array([ (ob.matrix_world @ v.co)[:] for v in ob.data.vertices])
    d["objs"] = [(o.name,o.type, tuple(round(x,3) for x in o.location), tuple(round(x,3) for x in o.rotation_euler), tuple(round(x,3) for x in o.scale)) for o in bpy.data.objects]
    d["mw"] = [list(r) for r in ob.matrix_world]
    d["zmax"] = float(co[:,2].max()); d["nv"]=len(co); d["nf"]=len(ob.data.polygons)
    d["mats"] = [m.name for m in ob.data.materials]
    d["uv"] = [u.name for u in ob.data.uv_layers]
    d["vg"] = [g.name for g in ob.vertex_groups]
    nz = (arm.matrix_world @ B["Neck"].head_local).z
    d["verts_above_neck"] = int((co[:,2] > nz).sum())
    d["tris_above_neck"] = int(sum(1 for p in ob.data.polygons if all(co[i,2]>nz for i in p.vertices)))
    imgs = [(i.name, i.size[:], i.filepath) for i in bpy.data.images]
    d["imgs"]=imgs
    out[n]=d
json.dump(out, open("C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/insp.json","w"), indent=1)
