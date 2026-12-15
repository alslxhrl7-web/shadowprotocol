# Stage 1: import VARCO rig, weld UV-split verts, drop floating bits, scale to human height, feet on floor,
# rename finger bones to Mixamo-style names, save <name>_base.blend and dump mesh data (npz) for texture work.
import bpy, sys, os, json
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *

FINGER = {"0": "Thumb", "1": "Index", "2": "Middle", "3": "Ring", "4": "Pinky"}
def finger_name(n):
    # HandLoRA_Bip01_L_Finger0 / Finger01 / Finger02 -> LeftHandThumb1/2/3
    if not n.startswith("HandLoRA_Bip01_"): return None
    side = "Left" if "_L_" in n else "Right"
    tail = n.split("Finger")[1]
    return f"{side}Hand{FINGER[tail[0]]}{(int(tail[1]) + 1) if len(tail) > 1 else 1}"

rep = {}
for name in NAMES:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{SRC}/{name}_rig.fbx")
    ob = next(o for o in bpy.data.objects if o.type == "MESH")
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    ob.name = name + "_Body"; ob.data.name = name + "_Body"; arm.name = name + "_Rig"; arm.data.name = name + "_Rig"
    # weld + remove floating bits
    bm = bmesh.new(); bm.from_mesh(ob.data)
    n0 = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    isl = sorted(islands(bm), key=len, reverse=True)
    dropped = [len(g) for g in isl[1:]]
    for g in isl[1:]:
        bmesh.ops.delete(bm, geom=g, context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = True
    bm.to_mesh(ob.data); bm.free()
    # scale to target height, feet at z=0
    zs = [v.co.z for v in ob.data.vertices]
    s = HEIGHT[name] / (max(zs) - min(zs))
    arm.scale = (s, s, s)
    bpy.context.view_layer.update()
    for o in (arm, ob):
        bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    zmin = min(v.co.z for v in ob.data.vertices)
    ob.data.transform(Matrix.Translation((0, 0, -zmin))); arm.data.transform(Matrix.Translation((0, 0, -zmin)))
    # rename finger bones (vertex groups follow)
    for b in arm.data.bones:
        nn = finger_name(b.name)
        if nn:
            vg = ob.vertex_groups.get(b.name)
            if vg: vg.name = nn
            b.name = nn
    # material name, texture names
    m = ob.data.materials[0]; m.name = name + "_Mat"
    for im in bpy.data.images:
        if im.size[0]: im.name = f"{name}_{im.name}"
    ob.data.update()
    zs = [v.co.z for v in ob.data.vertices]
    rep[name] = {"verts_in": n0, "verts": len(ob.data.vertices), "tris": len(ob.data.polygons), "dropped_islands": dropped,
                 "scale": s, "height": max(zs) - min(zs), "bones": [b.name for b in arm.data.bones]}
    # dump mesh for texture tools
    me = ob.data
    co = np.array([v.co[:] for v in me.vertices], dtype=np.float32)
    tri = np.array([p.vertices[:] for p in me.polygons], dtype=np.int32)
    uvl = me.uv_layers[0].data
    uv = np.array([[uvl[l].uv[:] for l in p.loop_indices] for p in me.polygons], dtype=np.float32)
    bones = {b.name: np.array(b.head_local[:]) for b in arm.data.bones}
    np.savez(f"{WORK}/{name}_mesh.npz", co=co, tri=tri, uv=uv, bone_names=list(bones.keys()), bone_heads=np.array(list(bones.values())))
    bpy.ops.wm.save_as_mainfile(filepath=f"{WORK}/{name}_base.blend")
json.dump(rep, open(f"{WORK}/stage1.json", "w"), indent=1, ensure_ascii=False)
for k, v in rep.items(): print("[s1]", k, {a: b for a, b in v.items() if a != "bones"})
print("[s1] bones", rep["FamilyA"]["bones"])
