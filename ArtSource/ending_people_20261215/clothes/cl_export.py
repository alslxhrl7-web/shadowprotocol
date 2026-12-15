# 2026-12-15 clothes pass, step 5: <n>_final_pre_clothes.blend + smoothed clothes vertices + tex_clothes textures
#  -> <n>_final.blend (WORK) and Assets/ShadowProtocol/Resources/Ending/People/<Name>.fbx + Textures (same settings as stage4).
#  Refuses a name whose _final.blend changed since the backup (another worker touched it).
# usage: blender -b --factory-startup --python cl_export.py -- [names...]
import bpy, sys, os, json, hashlib, shutil, time, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
from ep_lib import *
DST = PROJ + "/Assets/ShadowProtocol/Resources/Ending/People"
TEX = WORK + "/tex_clothes"
a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
names = a or NAMES
def md5(p): return hashlib.md5(open(p, "rb").read()).hexdigest()
def copy_retry(src, dst):
    data = open(src, "rb").read()
    for i in range(20):
        try:
            with open(dst, "wb") as f: f.write(data)
            return
        except OSError: time.sleep(0.5)
    raise OSError("copy failed: " + dst)
rep = {}
for n in names:
    fin, bak = f"{WORK}/{n}_final.blend", f"{WORK}/{n}_final_pre_clothes.blend"
    flag = f"{HERE}/{n}_exported.flag"
    mine = os.path.exists(flag) and open(flag).read().strip() == md5(fin)
    if md5(fin) != md5(bak) and not mine:
        print(f"[clexport] {n}: _final.blend changed since the backup -> skipped"); rep[n] = "skipped (changed)"; continue
    bpy.ops.wm.open_mainfile(filepath=bak)
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    co0 = np.zeros(len(ob.data.vertices) * 3, np.float32); ob.data.vertices.foreach_get("co", co0)
    co = np.load(f"{HERE}/{n}_cl_co.npy"); assert len(co) == len(ob.data.vertices)
    ob.data.vertices.foreach_set("co", co.ravel()); ob.data.update()
    if ob.data.has_custom_normals:
        bpy.context.view_layer.objects.active = ob; bpy.ops.mesh.customdata_custom_splitnormals_clear()
    for nd in ob.data.materials[0].node_tree.nodes:
        if nd.type == "TEX_IMAGE" and nd.image:
            nd.image.filepath = f"{TEX}/{os.path.basename(nd.image.filepath)}"; nd.image.reload()
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    bpy.ops.wm.save_as_mainfile(filepath=fin)
    open(f"{HERE}/{n}_exported.flag", "w").write(md5(fin))
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{DST}/{n}.fbx", use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                             use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False, use_armature_deform_only=False,
                             primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
                             axis_forward="-Z", axis_up="Y", path_mode="STRIP", embed_textures=False, use_custom_props=False, use_tspace=False)
    for t in ("BaseColor", "Normal", "Mask"):
        copy_retry(f"{TEX}/{n}_{t}.png", f"{DST}/Textures/{n}_{t}.png")
    d = np.linalg.norm(co.reshape(-1, 3) - co0.reshape(-1, 3), axis=1)
    rep[n] = {"verts": len(ob.data.vertices), "bones": len(arm.data.bones), "moved_max_mm": round(float(d.max() * 1000), 2)}
for n in names:
    if not isinstance(rep.get(n), dict): continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{DST}/{n}.fbx")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
    rep[n]["reimport"] = {"bones": len(arm.data.bones), "zmin": round(min(v.z for v in ws), 4), "zmax": round(max(v.z for v in ws), 4),
                          "toe_y": round((arm.matrix_world @ arm.data.bones["LeftToeBase"].head_local).y, 3),
                          "leftarm_x": round((arm.matrix_world @ arm.data.bones["LeftArm"].head_local).x, 3),
                          "file_mb": round(os.path.getsize(f"{DST}/{n}.fbx") / 1e6, 2)}
    print("[clexport]", n, rep[n])
json.dump(rep, open(f"{HERE}/cl_export.json", "w"), indent=1)
