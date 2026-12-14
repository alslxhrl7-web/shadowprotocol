import bpy, sys, math
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]; FBX, TEX, OUT = a[0], a[1], a[2]
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=FBX); o = [x for x in bpy.data.objects if x.type == "MESH"][0]
mat = bpy.data.materials.new("lk"); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear(); o.data.materials.clear(); o.data.materials.append(mat)
out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b.outputs[0], out.inputs[0])
def img(fn, nc):
    n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(TEX + "/" + fn)
    if nc: n.image.colorspace_settings.name = "Non-Color"
    return n
tb = img("base_color.png", False); to = img("orm.png", True); tn = img("lockers_normal.png", True)
sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(to.outputs[0], sep.inputs[0])
mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1.0
nt.links.new(tb.outputs[0], mx.inputs[6]); nt.links.new(sep.outputs[0], mx.inputs[7]); nt.links.new(mx.outputs[2], b.inputs["Base Color"])
nt.links.new(sep.outputs[1], b.inputs["Roughness"]); nt.links.new(sep.outputs[2], b.inputs["Metallic"])
nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
# 방: 바닥과 뒷벽
for nme, loc, rot in (("floor", (0, 0, 0), (0, 0, 0)), ("wall", (0, 0.30, 2), (math.pi / 2, 0, 0))):
    bpy.ops.mesh.primitive_plane_add(size=8, location=loc, rotation=rot); p = bpy.context.active_object
    m = bpy.data.materials.new(nme); m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.35, 0.35, 0.34, 1) if nme == "floor" else (0.10, 0.11, 0.12, 1); m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6; p.data.materials.append(m)
sc.render.engine = "CYCLES"; sc.cycles.samples = 96; sc.cycles.use_denoising = True; sc.render.resolution_x = 900; sc.render.resolution_y = 900
try: sc.view_settings.look = "AgX - Medium High Contrast"
except Exception: pass
sc.view_settings.exposure = -1.0
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.5, 0.52, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.35
def light(loc, e, size=1.5):
    l = bpy.data.lights.new("l", "AREA"); l.energy = e; l.size = size; ob = bpy.data.objects.new("l", l); sc.collection.objects.link(ob); ob.location = loc
    ob.rotation_euler = (Vector((0, 0, 1.0)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
light((-1.5, -2.5, 2.6), 400); light((2.0, -2.0, 1.5), 120); light((0, -1.0, 3.0), 150, 2.5)
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam
def shot(tag, az, dist, tgt, lens=50, el=0.1):
    cam.data.lens = lens; t = Vector(tgt); r = math.radians(az)
    cam.location = t + Vector((math.sin(r) * dist, -math.cos(r) * dist, el)); cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = f"{OUT}/lk_{tag}.png"; bpy.ops.render.render(write_still=True)
V = a[3].split(",") if len(a) > 3 else ["front", "34", "close", "low"]
if "front" in V: shot("front", 0, 3.4, (0, 0, 0.95))
if "34" in V: shot("34", 35, 3.4, (0, 0, 0.95))
if "close" in V: shot("close", 18, 1.0, (-0.45, -0.27, 1.05), lens=40)
if "low" in V: shot("low", -25, 1.0, (0.3, -0.27, 0.35), lens=40, el=0.25)
