# contact sheet of the 4 clips. usage: -- <src|ours> <out.png> [nframes] [view: 34|side|front]
import bpy, sys, math, numpy as np
from mathutils import Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--') + 1:]
mode, out = a[0], a[1]; NF = int(a[2]) if len(a) > 2 else 5; view = a[3] if len(a) > 3 else "34"
W, H = 360, 440
if mode == "ours":
    bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
    sc = bpy.context.scene
    arm = bpy.data.objects["Armature"]
    for n in ("ghost7_LOD1", "ghost7_LOD2"): bpy.data.objects[n].hide_render = True
    def setclip(clip, srcname):
        act = bpy.data.actions[clip]; arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
        return arm, int(act.frame_start), int(act.frame_end)
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    def setclip(clip, srcname):
        for o in [o for o in bpy.data.objects if o.type in ("ARMATURE", "MESH") and o.name != "ground"]: bpy.data.objects.remove(o)
        bpy.ops.import_scene.fbx(filepath=f"{SRC}/ghost7@{srcname}.fbx")
        arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); mesh = next(o for o in bpy.data.objects if o.type == 'MESH' and o.name != 'ground')
        h = max(v.co.z for v in mesh.data.vertices); s = TARGET_H / h; arm.scale = (s, s, s)
        m = mesh.data.materials[0]; imgs = {n.image.name.split(".")[0]: n.image for n in m.node_tree.nodes if n.type == "TEX_IMAGE"}
        wire_material(m, imgs["base_color"], imgs["normal"], imgs["orm"])
        fr = arm.animation_data.action.frame_range
        return arm, int(round(fr[0])), int(round(fr[1]))
cam = None
tiles = []
for srcname, clip in CLIPS:
    arm, f0, f1 = setclip(clip, srcname)
    if cam is None:
        setup_render(sc, res=(W, H), samples=24)
        cam = add_camera(sc, (0, 0, 0), (0, 0, 0), lens=40)
        sc.render.image_settings.file_format = 'PNG'
    frames = [int(round(f0 + (f1 - f0) * i / (NF - 1))) for i in range(NF)]
    row = []
    for f in frames:
        sc.frame_set(f)
        hp = arm.matrix_world @ arm.pose.bones["Hips"].head
        tgt = Vector((hp.x, hp.y, 0.85))
        off = {"34": Vector((3.0, -4.6, 0.9)), "side": Vector((5.4, 0, 0.5)), "front": Vector((0, -5.4, 0.5))}[view]
        cam.location = tgt + off
        for L in [o for o in sc.objects if o.type == "LIGHT"]:
            L["base"] = L.get("base", list(L.location)); L.location = Vector(L["base"]) + Vector((tgt.x, tgt.y, 0))
        gr = sc.objects.get("ground")
        if gr: gr.location = (tgt.x, tgt.y, 0)
        cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = out + f"_tmp_{clip}_{f}.png"
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(sc.render.filepath)
        px = np.empty(W * H * 4, np.float32); im.pixels.foreach_get(px); bpy.data.images.remove(im)
        import os; os.remove(sc.render.filepath)
        row.append(px.reshape(H, W, 4))
        print("TILE", clip, f, "hips", tuple(round(x, 3) for x in hp))
    tiles.append(np.concatenate(row, axis=1))
sheet = np.concatenate(tiles[::-1], axis=0)  # pixels are bottom-up: first clip on top
img = bpy.data.images.new("sheet", sheet.shape[1], sheet.shape[0])
img.pixels.foreach_set(sheet.ravel()); img.filepath_raw = out; img.file_format = 'PNG'; img.save()
print("SHEET", out, [c for _, c in CLIPS])
