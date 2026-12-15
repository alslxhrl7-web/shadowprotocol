# Stage 4 (2026-12-15 face pass): write the smoothed rest-pose vertices (<n>_smooth_co.npy, weights untouched),
# back up <n>_final.blend -> <n>_final_pre_face.blend (once), hook tex_face textures, then the same export as stage 3.
# Stage 3 note: hook the cleaned textures to the material, save <name>_final.blend, export FBX + textures for Unity.
# FBX: Assets/ShadowProtocol/Resources/Ending/People/<Name>.fbx  (feet at y=0, front +Z in Unity, meters)
import bpy, sys, os, shutil, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
DST = os.environ.get("EP_DST") or (PROJ + "/Assets/ShadowProtocol/Resources/Ending/People")  # EP_DST = preview folder (no game files touched)
PREVIEW = bool(os.environ.get("EP_DST"))
os.makedirs(DST + "/Textures", exist_ok=True)
rep = {}
TEX = "tex_face"
import numpy as np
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
NAMES = [a for a in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])] or NAMES
for name in NAMES:
    if not os.path.exists(f"{WORK}/{name}_final_pre_face.blend"):
        shutil.copyfile(f"{WORK}/{name}_final.blend", f"{WORK}/{name}_final_pre_face.blend")
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_sub.blend")   # face_subdiv.py output (pre_face + clothes smoothing + face subdivided)
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    nco = np.load(f"{WORK}/{name}_sculpt_co.npy")   # face_sculpt.py
    assert len(nco) == len(ob.data.vertices)
    ob.data.vertices.foreach_set("co", nco.ravel()); ob.data.update()
    # the VARCO import carried custom split normals: after moving vertices they no longer match -> crumpled shading. Recompute.
    bpy.context.view_layer.objects.active = ob
    if ob.data.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
    # thin flaps (glasses band, fringe tips) collapse onto the face when faired -> two layers on top of each other.
    # merge the coincident vertices inside the face region, drop degenerate faces, re-triangulate
    import bmesh
    Fm = np.load(f"{WORK}/{name}_faceF.npy")
    nv0 = len(ob.data.vertices)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_mode(type="VERT"); bpy.ops.mesh.select_all(action="DESELECT")
    bm = bmesh.from_edit_mesh(ob.data); bm.verts.ensure_lookup_table()
    for i in np.nonzero(Fm)[0]: bm.verts[int(i)].select = True
    bmesh.update_edit_mesh(ob.data)
    bpy.ops.mesh.remove_doubles(threshold=0.0008)
    bpy.ops.mesh.dissolve_degenerate(threshold=0.0003)
    # faces of a collapsed flap end up turned inside-out (dark lines): delete the inward-facing faces inside the region, fill
    bm = bmesh.from_edit_mesh(ob.data); bm.faces.ensure_lookup_table()
    hb = arm.data.bones["Head"].head_local
    kill = []
    for f in bm.faces:
        if not all(v.select for v in f.verts): continue
        c = f.calc_center_median(); out_dir = Vector((c.x - hb.x, c.y - hb.y, 0.0))
        if out_dir.length < 1e-6: continue
        if f.normal.dot(out_dir.normalized()) < -0.15: kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context="FACES_ONLY")
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bmesh.update_edit_mesh(ob.data)
    nk = len(kill)
    bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.fill_holes(sides=0)
    print(f"[s4] {name} removed {nk} inward faces")
    bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.quads_convert_to_tris(quad_method="BEAUTY", ngon_method="BEAUTY")
    bpy.ops.object.mode_set(mode="OBJECT")
    print(f"[s4] {name} merged {nv0 - len(ob.data.vertices)} verts in the face region")
    for p in ob.data.polygons: p.use_smooth = True
    ob.data.update()
    for m in list(bpy.data.materials): bpy.data.materials.remove(m)
    for im in list(bpy.data.images): bpy.data.images.remove(im)
    m = bpy.data.materials.new(name + "_Mat"); m.use_nodes = True
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    def tex(file, cs):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{WORK}/{TEX}/{file}"); n.image.colorspace_settings.name = cs; return n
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
    bpy.ops.wm.save_as_mainfile(filepath=(f"{DST}/{name}_final.blend" if PREVIEW else f"{WORK}/{name}_final.blend"))
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{DST}/{name}.fbx", use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                             use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False, use_armature_deform_only=False,
                             primary_bone_axis="Y", secondary_bone_axis="X", bake_anim=False,
                             axis_forward="-Z", axis_up="Y", path_mode="STRIP", embed_textures=False, use_custom_props=False, use_tspace=False)
    for t in ("BaseColor", "Normal", "Mask"):
        copy_retry(f"{WORK}/{TEX}/{name}_{t}.png", f"{DST}/Textures/{name}_{t}.png")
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
json.dump(rep, open(f"{DST}/stage4.json" if PREVIEW else f"{WORK}/stage4.json", "w"), indent=1)
