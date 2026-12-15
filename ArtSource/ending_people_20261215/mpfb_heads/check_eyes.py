# 2026-12-15 eye check renders: Blink 0 / 0.5 / 1 and the eye bones turned (yaw +-20, pitch +-10), close-up of the eyes.
# usage: blender -b --factory-startup --python check_eyes.py -- <dir> <suffix> <outdir> [names]
import bpy, sys, os, math
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
D, SUF, OUT = a[0], a[1], a[2]
names = a[3:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
os.makedirs(OUT, exist_ok=True)
CASES = [("blink0", 0.0, 0, 0), ("blink05", 0.5, 0, 0), ("blink1", 1.0, 0, 0),
         ("lookL20", 0.0, 20, 0), ("lookR20", 0.0, -20, 0), ("lookU10", 0.0, 0, -10), ("lookD10", 0.0, 0, 10)]
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{D}/{n}{SUF}.blend")
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    ob = next(o for o in bpy.data.objects if o.type == "MESH" and o.find_armature() == arm)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"; sc.view_settings.view_transform = "AgX"
    sc.render.resolution_x = 640; sc.render.resolution_y = 360; sc.render.film_transparent = False
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.5, 0.5, 0.52, 1); bg.inputs[1].default_value = 0.35
    le = arm.matrix_world @ arm.data.bones["LeftEye"].head_local; re = arm.matrix_world @ arm.data.bones["RightEye"].head_local
    mid = (le + re) / 2
    for x, e in ((-0.4, 40), (0.5, 25), (0.0, 15)):
        l = bpy.data.lights.new("A", "AREA"); l.energy = e; l.size = 0.4
        o = bpy.data.objects.new("A", l); sc.collection.objects.link(o)
        o.location = mid + Vector((x, -0.6, 0.25)); o.rotation_euler = (Vector((0, 0, 0)) - Vector((x, -0.6, 0.25))).to_track_quat("-Z", "Y").to_euler()
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 85; cam.data.sensor_fit = "HORIZONTAL"
    cam.location = mid + Vector((0, -0.32, 0.01))
    cam.rotation_euler = (mid - cam.location).to_track_quat("-Z", "Y").to_euler()
    kb = ob.data.shape_keys.key_blocks["Blink"]
    for tag, bv, yaw, pitch in CASES:
        kb.value = bv
        for side in ("LeftEye", "RightEye"):
            pb = arm.pose.bones[side]; M = arm.data.bones[side].matrix_local.to_3x3()
            R = Matrix.Rotation(math.radians(yaw), 3, "Z") @ Matrix.Rotation(math.radians(pitch), 3, "X")
            pb.matrix_basis = (M.inverted() @ R @ M).to_4x4()
        bpy.context.view_layer.update()
        sc.render.filepath = f"{OUT}/{n}_{tag}.png"
        bpy.ops.render.render(write_still=True)
    print("CHECK", n, "done")
