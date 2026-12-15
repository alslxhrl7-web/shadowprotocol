# check renders: <texdir>/<n>_BaseColor.png (+ _Normal, _rough) on <blend dir>/<n>_final.blend
# usage: blender -b --factory-startup --python cl_view.py -- <texdir> <outdir> <lit|flat> [blenddir] [names...]
import bpy, sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
from ep_lib import *
a = sys.argv[sys.argv.index("--") + 1:]
texdir, outdir, mode = a[0], a[1], a[2]
bdir = a[3] if len(a) > 3 and a[3] != "-" else WORK
names = a[4:] or NAMES
os.makedirs(outdir, exist_ok=True)
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{bdir}/{n}_final.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH")
    m = bpy.data.materials.new("V"); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    def tex(p, cs):
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(p); t.image.colorspace_settings.name = cs; return t
    bc = tex(f"{texdir}/{n}_BaseColor.png", "sRGB")
    if mode == "flat":
        e = nt.nodes.new("ShaderNodeEmission"); nt.links.new(bc.outputs[0], e.inputs[0])
        nt.links.new(e.outputs[0], nt.nodes["Material Output"].inputs[0])
    else:
        nt.links.new(bc.outputs[0], b.inputs["Base Color"]); b.inputs["Metallic"].default_value = 0
        if os.path.exists(f"{texdir}/_{n}_rough.png"): nt.links.new(tex(f"{texdir}/_{n}_rough.png", "Non-Color").outputs[0], b.inputs["Roughness"])
        if os.path.exists(f"{texdir}/{n}_Normal.png"):
            nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = 0.7
            nt.links.new(tex(f"{texdir}/{n}_Normal.png", "Non-Color").outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
    ob.data.materials.clear(); ob.data.materials.append(m)
    cam = setup_render((600, 800), samples=16)
    if mode == "flat":
        bpy.context.scene.world.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    h = HERE and HEIGHT[n]
    for vn, yaw, pitch, tz, dist in [("front", 0, 3, 0.62, 1.55), ("back", 180, 3, 0.62, 1.55), ("q", 40, 8, 0.62, 1.55),
                                     ("legs", 20, 3, 0.28, 1.5), ("neck", 15, 10, 0.80, 0.75), ("side", 90, 3, 0.62, 1.55), ("torso", 10, 3, 0.66, 0.95), ("torsob", 170, 3, 0.66, 0.95)]:
        shoot(cam, (0, 0, tz * h), dist * h / 1.75, yaw, pitch, f"{outdir}/{n}_{vn}.png", lens=50)
