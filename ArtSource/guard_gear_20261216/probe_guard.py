# 경비 FBX 뼈·손·골반 치수 측정 (Blender 5.2, -b)
import bpy, sys, json
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
out = {}
for path in argv[:-1]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    mw = arm.matrix_world
    bones = {}
    for b in arm.data.bones:
        if any(k in b.name for k in ("Hand", "Hips", "UpLeg", "Spine", "Leg", "Shoulder", "Arm", "Neck", "Head")) or b.parent is None:
            bones[b.name] = {"head": list(mw @ b.head_local), "tail": list(mw @ b.tail_local), "parent": b.parent.name if b.parent else None}
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    # 몸 단면: 골반 높이 근처 정점의 x 범위
    hips = arm.data.bones.get("Hips") or arm.data.bones[0]
    hz = (mw @ hips.head_local).z
    rng = {}
    dg = bpy.context.evaluated_depsgraph_get()
    allv = []
    for m in meshes:
        e = m.evaluated_get(dg)
        allv += [m.matrix_world @ v.co for v in e.data.vertices]
    for dz in (-0.25, -0.15, -0.05, 0.0, 0.05, 0.12, 0.25, 0.35):
        sl = [v for v in allv if abs(v.z - (hz + dz)) < 0.02]
        if sl:
            rng[f"{dz:+.2f}"] = {"xmin": min(v.x for v in sl), "xmax": max(v.x for v in sl), "ymin": min(v.y for v in sl), "ymax": max(v.y for v in sl)}
    bb = [min(v.x for v in allv), min(v.y for v in allv), min(v.z for v in allv), max(v.x for v in allv), max(v.y for v in allv), max(v.z for v in allv)]
    out[path] = {"armature": arm.name, "arm_matrix": [list(r) for r in mw], "bones": bones, "hips_z": hz, "slices": rng, "bbox": bb,
                 "meshes": [m.name for m in meshes], "nbones": len(arm.data.bones)}
json.dump(out, open(argv[-1], "w"), indent=1)
