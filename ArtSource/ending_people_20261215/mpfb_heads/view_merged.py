# close-up renders of a merged blend: front / 3-4 / side / back-3-4 of the head + neck, and a torso shot
# usage: blender -b --factory-startup --python view_merged.py -- <blend> <out prefix> [lighting: studio|corridor]
import bpy, sys, os, math
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
path, outp = a[0], a[1]; light = a[2] if len(a) > 2 else "studio"
os.makedirs(os.path.dirname(outp), exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=path)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
BH = arm.matrix_world @ arm.data.bones["Head"].head_local
sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"
try: sc.eevee.taa_render_samples = 48
except Exception: pass
sc.view_settings.view_transform = "AgX"
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]
def area(loc, e, size, col=(1, 0.97, 0.93)):
    l = bpy.data.lights.new("A", "AREA"); l.energy = e; l.size = size; l.color = col
    o = bpy.data.objects.new("A", l); sc.collection.objects.link(o); o.location = loc
    o.rotation_euler = (Vector((0, 0, BH.z)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
if light == "studio":
    bg.inputs[0].default_value = (0.45, 0.47, 0.5, 1); bg.inputs[1].default_value = 0.6
    area((-1.2, -1.6, BH.z + 0.8), 160, 1.2); area((1.5, -1.0, BH.z + 0.2), 50, 1.5, (0.85, 0.9, 1)); area((0.5, 1.5, BH.z + 0.6), 70, 1)
else:   # dim hospital corridor-like, top lights (same feel as match_render.py)
    bg.inputs[0].default_value = (0.10, 0.16, 0.17, 1); bg.inputs[1].default_value = 0.25
    area((0, -0.7, 2.7), 55, 0.5, (0.85, 0.95, 1.0)); area((0, 0.6, 2.7), 30, 0.5, (0.85, 0.95, 1.0))
cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
def shoot(tgt, dist, yaw, pitch, lens, res, name):
    sc.render.resolution_x, sc.render.resolution_y = res
    y = math.radians(yaw); p = math.radians(pitch)
    d = Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
    cam.location = Vector(tgt) + d * dist; cam.rotation_euler = (Vector(tgt) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens; sc.render.filepath = f"{outp}_{name}.png"; bpy.ops.render.render(write_still=True)
ft = BH + Vector((0, -0.03, 0.06))
for nm, yaw in (("front", 0), ("q", 35), ("side", 90), ("backq", 150)):
    shoot(ft, 0.75, yaw, 4, 85, (600, 700), nm)
shoot(BH + Vector((0, 0, -0.12)), 1.6, 20, 5, 85, (600, 700), "bust")
