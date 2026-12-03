# re-import exported FBX files and compare against ghost7_work.blend
import bpy, sys, json, numpy as np
from mathutils import Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
R = {}
bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
sc = bpy.context.scene; arm = bpy.data.objects["Armature"]
REST = {b.name: (b.matrix_local.copy(), b.parent.name if b.parent else None) for b in arm.data.bones}
REF = {}
for _, clip in CLIPS:
    act = bpy.data.actions[clip]; arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_start), int(act.frame_end)
    fr = sorted(set([f0, (f0 + f1) // 2, f1, f0 + 7]))
    d = {}
    for f in fr:
        sc.frame_set(f); d[f] = {pb.name: (arm.matrix_world @ pb.head).copy() for pb in arm.pose.bones}
    REF[clip] = (f0, f1, d)

def imp(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    a = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    ms = [o for o in bpy.data.objects if o.type == 'MESH']
    return a, ms

a, ms = imp(EXP + "/ghost7_final.fbx")
info = dict(armature=a.name, armature_scale=list(a.scale), bones=len(a.data.bones))
info["bone_names_ok"] = sorted(b.name for b in a.data.bones) == sorted(BONES)
info["hierarchy_ok"] = all((b.parent.name if b.parent else None) == REST[b.name][1] for b in a.data.bones)
info["rest_max_abs_diff"] = max(max(abs(x) for r in (b.matrix_local - REST[b.name][0]) for x in r) for b in a.data.bones)
meshes = {}
for m in ms:
    co = np.array([(m.matrix_world @ v.co)[:] for v in m.data.vertices])
    dg = {g.index: g.name for g in m.vertex_groups}
    infl = max(len([g for g in v.groups if g.weight > 0]) for v in m.data.vertices)
    meshes[m.name] = dict(tris=sum(len(p.vertices) - 2 for p in m.data.polygons), verts=len(m.data.vertices),
                          scale=[round(x, 4) for x in m.scale], parent=m.parent.name if m.parent else None,
                          height=round(float(co[:, 2].max()), 4), min_z=round(float(co[:, 2].min()), 5),
                          max_influences=infl, armature_mod=any(md.type == 'ARMATURE' for md in m.modifiers),
                          materials=[x.name for x in m.data.materials])
info["meshes"] = meshes
info["images"] = {i.name: [list(i.size), i.filepath] for i in bpy.data.images}
info["actions"] = [x.name for x in bpy.data.actions]
R["ghost7_final.fbx"] = info
for _, clip in CLIPS:
    a, ms = imp(f"{EXP}/ghost7@{clip}.fbx")
    sc = bpy.context.scene
    act = a.animation_data.action
    f0, f1, d = REF[clip]
    err = 0.0
    for f, heads in d.items():
        sc.frame_set(f)
        for pb in a.pose.bones:
            err = max(err, ((a.matrix_world @ pb.head) - heads[pb.name]).length)
    R[f"ghost7@{clip}.fbx"] = dict(action=act.name, frame_range=[round(x, 3) for x in act.frame_range], expected=[f0, f1],
                                   meshes=[(m.name, sum(len(p.vertices) - 2 for p in m.data.polygons)) for m in ms],
                                   bone_pos_max_err_vs_work_m=round(err, 6), armature_scale=list(a.scale),
                                   bones=len(a.data.bones))
print("VERIFY", json.dumps(R, indent=1, default=str))
json.dump(R, open(WORK + "/verify_log.json", "w"), indent=1, default=str)
