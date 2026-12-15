# overlay: body (old head) + the fitted MPFB head, side/front, to check placement. usage: -- <outdir> [names]
import bpy, sys, os, math
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
a = sys.argv[sys.argv.index("--") + 1:]; out = a[0]; names = a[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
os.makedirs(out, exist_ok=True)
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{HERE}/{n}_body_copy.blend")
    with bpy.data.libraries.load(f"{HERE}/{n}_head.blend") as (src, dst): dst.objects = list(src.objects)
    sk = bpy.data.materials.new("sk"); sk.use_nodes = True; b = sk.node_tree.nodes["Principled BSDF"]
    t = sk.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{HERE}/tex/{n}_Skin_BaseColor.png"); sk.node_tree.links.new(t.outputs[0], b.inputs["Base Color"])
    red = bpy.data.materials.new("r"); red.diffuse_color = (1, 0, 0, 1); red.use_nodes = True; red.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.8, 0.1, 0.1, 1)
    for o in dst.objects:
        bpy.context.scene.collection.objects.link(o); o.data.materials.clear(); o.data.materials.append(sk if o.name.endswith("HeadSkin") else red)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    BH = arm.matrix_world @ arm.data.bones["Head"].head_local
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 500; sc.render.resolution_y = 600
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.6, 0.6, 0.6, 1)
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"; cam.data.ortho_scale = 0.45
    tgt = BH + Vector((0, 0, 0.05))
    for tag, yaw in (("front", 0), ("side", 90)):
        y = math.radians(yaw); d = Vector((math.sin(y), -math.cos(y), 0))
        cam.location = tgt + d * 2; cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = f"{out}/{n}_{tag}.png"; bpy.ops.render.render(write_still=True)
