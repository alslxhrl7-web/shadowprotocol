# Stage 3: hook the cleaned textures to the material, save <name>_final.blend, export FBX + textures for Unity.
# FBX: Assets/ShadowProtocol/Resources/Ending/People/<Name>.fbx  (feet at y=0, front +Z in Unity, meters)
import bpy, sys, os, shutil, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
DST = PROJ + "/Assets/ShadowProtocol/Resources/Ending/People"
os.makedirs(DST + "/Textures", exist_ok=True)
rep = {}
def copy_retry(a, b):
    # the open Unity editor may briefly lock a file it is importing
    import time
    data = open(a, "rb").read()
    for i in range(20):
        try:
            with open(b, "wb") as f: f.write(data)
            return
        except OSError:
            time.sleep(0.5)
    raise OSError("copy failed: " + b)
for name in NAMES:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_final.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for m in list(bpy.data.materials): bpy.data.materials.remove(m)
    for im in list(bpy.data.images): bpy.data.images.remove(im)
    m = bpy.data.materials.new(name + "_Mat"); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    def tex(file, cs):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{WORK}/tex_out/{file}"); n.image.colorspace_settings.name = cs; return n
    b = tex(f"{name}_BaseColor.png", "sRGB"); nt.links.new(b.outputs[0], bsdf.inputs["Base Color"])
    r = tex(f"_{name}_rough.png", "Non-Color"); nt.links.new(r.outputs[0], bsdf.inputs["Roughness"])
    nm = tex(f"{name}_Normal.png", "Non-Color"); nmap = nt.nodes.new("ShaderNodeNormalMap"); nmap.inputs["Strength"].default_value = 0.7
    nt.links.new(nm.outputs[0], nmap.inputs["Color"]); nt.links.new(nmap.outputs[0], bsdf.inputs["Normal"])
    bsdf.inputs["Metallic"].default_value = 0.0
    ob.data.materials.clear(); ob.data.materials.append(m)
    ob.name = name + "_Body"; arm.name = name + "_Rig"
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    arm.location = (0, 0, 0)
    bpy.ops.wm.save_as_mainfile(filepath=f"{WORK}/{name}_final.blend")
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{DST}/{name}.fbx", use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                             use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False, use_armature_deform_only=False,
                             primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
                             axis_forward="-Z", axis_up="Y", path_mode="STRIP", embed_textures=False, use_custom_props=False, use_tspace=False)
    for t in ("BaseColor", "Normal", "Mask"):
        copy_retry(f"{WORK}/tex_out/{name}_{t}.png", f"{DST}/Textures/{name}_{t}.png")
    me = ob.data
    rep[name] = {"verts": len(me.vertices), "tris": len(me.polygons), "bones": len(arm.data.bones),
                 "height": max(v.co.z for v in me.vertices) - min(v.co.z for v in me.vertices),
                 "max_influences": max(sum(1 for g in v.groups if g.weight > 0) for v in me.vertices)}
# verify by re-import
for name in NAMES:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{DST}/{name}.fbx")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
    rep[name]["reimport"] = {"bones": len(arm.data.bones), "zmin": round(min(v.z for v in ws), 4), "zmax": round(max(v.z for v in ws), 4),
                             "toe_y": round((arm.matrix_world @ arm.data.bones["LeftToeBase"].head_local).y, 3),
                             "leftarm_x": round((arm.matrix_world @ arm.data.bones["LeftArm"].head_local).x, 3),
                             "file_mb": round(os.path.getsize(f"{DST}/{name}.fbx") / 1e6, 2), "names": sorted(b.name for b in arm.data.bones)[:6]}
    print("[s3]", name, rep[name])
json.dump(rep, open(f"{WORK}/stage3.json", "w"), indent=1)
