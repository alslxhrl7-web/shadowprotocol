# Step 4 (2026-12-15 MPFB head pass): export <Name>_final.blend (body + MPFB head, one skinned mesh) to Unity,
# same FBX settings as stage4_face_export.py; copy the head textures. Body textures are left as they are (clothes pass).
# usage: blender -b --factory-startup --python export_final.py -- [names...]
import bpy, sys, os, json, glob, time
HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.dirname(HERE)
PROJ = "C:/Users/나민재/Documents/user/ShadowProtocol"
DST = os.environ.get("EP_DST") or (PROJ + "/Assets/ShadowProtocol/Resources/Ending/People")
os.makedirs(DST + "/Textures", exist_ok=True)
names = (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []) or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]

def copy_retry(a, b):
    data = open(a, "rb").read()
    for i in range(20):
        try:
            with open(b, "wb") as f: f.write(data)
            return
        except OSError: time.sleep(0.5)
    raise OSError("copy failed: " + b)

rep = {}
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{n}_final.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH" and o.name.endswith("_Body"))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{DST}/{n}.fbx", use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                             use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False, use_armature_deform_only=False,
                             primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
                             axis_forward="-Z", axis_up="Y", path_mode="STRIP", embed_textures=False, use_custom_props=False, use_tspace=False)
    tex = []
    for f in sorted(glob.glob(f"{HERE}/tex/{n}_*_*.png")):
        b = os.path.basename(f)
        if b.split("_")[1] in ("Skin", "Hair", "HairFuzz", "Brow", "Lash", "Eye", "Glasses"):
            copy_retry(f, f"{DST}/Textures/{b}"); tex.append(b)
    me = ob.data
    rep[n] = {"tris": sum(len(p.vertices) - 2 for p in me.polygons), "verts": len(me.vertices), "materials": [m.name for m in me.materials],
              "max_influences": max(sum(1 for g in v.groups if g.weight > 0) for v in me.vertices), "textures": tex}
for n in names:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{DST}/{n}.fbx")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
    rep[n]["reimport"] = {"bones": len(arm.data.bones), "zmin": round(min(v.z for v in ws), 4), "zmax": round(max(v.z for v in ws), 4),
                          "front_toe_y": round((arm.matrix_world @ arm.data.bones["LeftToeBase"].head_local).y, 3),
                          "mats": [m.name for m in ob.data.materials],
                          "shape_keys": [k.name for k in ob.data.shape_keys.key_blocks] if ob.data.shape_keys else [],
                          "eye_bones": [b.name + "<-" + (b.parent.name if b.parent else "-") for b in arm.data.bones if b.name in ("LeftEye", "RightEye")],
                          "eye_group_verts": {g.name: sum(1 for v in ob.data.vertices for gg in v.groups if gg.group == g.index and gg.weight > 0.99) for g in ob.vertex_groups if g.name in ("LeftEye", "RightEye")},
                          "file_mb": round(os.path.getsize(f"{DST}/{n}.fbx") / 1e6, 2)}
    print("[export]", n, rep[n])
json.dump(rep, open(f"{HERE}/export_report.json", "w"), indent=1)
