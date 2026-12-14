# 확인 사진: blender -b <이름>.blend --python render_props.py -- <이름> <텍스처 폴더> <출력 폴더> [화면 그림]
import bpy, sys, math
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]; PROP, TEX, OUT = a[0], a[1], a[2]; sc = bpy.context.scene
def tex_mat(m):
    m.use_nodes = True; nt = m.node_tree; nt.nodes.clear(); out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b.outputs[0], out.inputs[0])
    def img(fn, nc):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{TEX}/{PROP}_{fn}.png")
        if nc: n.image.colorspace_settings.name = "Non-Color"; n.image.alpha_mode = "CHANNEL_PACKED"
        return n
    tb = img("BaseColor", False); tm = img("HDRPMask", True); tn = img("Normal", True); sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(tm.outputs[0], sep.inputs[0])
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 0.8; nt.links.new(tb.outputs[0], mx.inputs[6]); nt.links.new(sep.outputs[1], mx.inputs[7]); nt.links.new(mx.outputs[2], b.inputs["Base Color"])
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0; nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"]); nt.links.new(sep.outputs[0], b.inputs["Metallic"])
    nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
for m in bpy.data.materials:
    if m.name == PROP: tex_mat(m)
    elif m.name.endswith("_Glass"):
        m.use_nodes = True; nt = m.node_tree; nt.nodes.clear(); out = nt.nodes.new("ShaderNodeOutputMaterial"); g = nt.nodes.new("ShaderNodeBsdfPrincipled"); g.inputs["Transmission Weight"].default_value = 1.0; g.inputs["Roughness"].default_value = 0.03; g.inputs["IOR"].default_value = 1.1; nt.links.new(g.outputs[0], out.inputs[0])
    elif m.name.endswith("_Screen"):
        m.use_nodes = True; nt = m.node_tree; nt.nodes.clear(); out = nt.nodes.new("ShaderNodeOutputMaterial"); e = nt.nodes.new("ShaderNodeEmission"); e.inputs[1].default_value = 1.6; nt.links.new(e.outputs[0], out.inputs[0])
        if len(a) > 3: t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(a[3]); nt.links.new(t.outputs[0], e.inputs[0])
def plane(loc, rot, colr, size=10):
    bpy.ops.mesh.primitive_plane_add(size=size, location=loc, rotation=rot); p = bpy.context.active_object; m = bpy.data.materials.new("pl"); m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear(); o_ = nt.nodes.new("ShaderNodeOutputMaterial"); b_ = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b_.outputs[0], o_.inputs[0]); b_.inputs["Base Color"].default_value = colr; b_.inputs["Roughness"].default_value = 0.7; p.data.materials.append(m)
sc.render.engine = "CYCLES"; sc.cycles.samples = 128; sc.cycles.use_denoising = True; sc.render.resolution_x = 800; sc.render.resolution_y = 800
try: sc.view_settings.look = "AgX - Medium High Contrast"
except Exception: pass
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; wt = w.node_tree; wt.nodes.clear(); wo = wt.nodes.new("ShaderNodeOutputWorld"); wb = wt.nodes.new("ShaderNodeBackground"); wt.links.new(wb.outputs[0], wo.inputs[0]); wb.inputs[0].default_value = (0.5, 0.5, 0.55, 1); wb.inputs[1].default_value = 0.25
def light(loc, e, tgt, size=1.2, colr=(1, 1, 1)):
    l = bpy.data.lights.new("l", "AREA"); l.energy = e; l.size = size; l.color = colr; ob = bpy.data.objects.new("l", l); sc.collection.objects.link(ob); ob.location = loc
    ob.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam
def shot(tag, loc, tgt, lens=50):
    cam.data.lens = lens; cam.location = loc; cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = f"{OUT}/{PROP}_{tag}.png"; bpy.ops.render.render(write_still=True)
# Blender 좌표: Unity (x, y, z) = (-bx, bz, -by)
from mathutils import Matrix
if PROP == "VaultCase":
    plane((0, 0, 0.2), (0, 0, 0), (0.12, 0.12, 0.13, 1)); sc.view_settings.exposure = -0.6
    light((1.2, 2.2, 2.6), 260, (0, 0, 1.2)); light((-2.0, 1.2, 1.6), 90, (0, 0, 1.2)); light((0, 0.27, 1.555), 2.2, (0, 0, 1.15), 0.15, (1, 0.93, 0.82)); light((0.5, -2, 2.2), 80, (0, 0, 1.2)); light((-1.0, -1.6, 1.9), 60, (0, 0, 1.2))
    shot("a_full", (0.95, 2.3, 1.55), (0, 0, 0.92), 42); shot("b_close", (0.16, 0.62, 1.50), (0, 0.01, 1.17), 45); shot("c_back", (-0.30, -0.66, 1.40), (0.0, 0, 1.19), 50)
elif PROP == "DuctFan":
    plane((0, 0, -0.675), (0, 0, 0), (0.15, 0.15, 0.16, 1)); sc.view_settings.exposure = -0.4
    light((2.6, 1.6, 1.4), 420, (0.5, 0, 0)); light((2.0, -2.0, 0.6), 150, (0.5, 0, 0)); light((1.2, 0, 2.0), 120, (0.4, 0, 0))
    shot("a_closed", (2.5, 1.5, 0.5), (0.35, 0.05, -0.02), 50); shot("c_close", (1.25, 0.45, 0.2), (0.5, 0.12, 0.0), 40)
    h = Vector((0.5, -0.6, 0)); Mo = Matrix.Translation(h) @ Matrix.Rotation(math.radians(-90), 4, "Z") @ Matrix.Translation(-h)   # Unity에서는 Cassette를 Y +90°
    for n in ("Cassette", "Blades"): o = bpy.data.objects[n]; o.matrix_world = Mo @ o.matrix_world
    shot("b_open", (3.3, 1.9, 0.75), (0.75, -0.25, -0.05), 45)
else:
    plane((0, 0.037, 0), (math.pi / 2, 0, 0), (0.09, 0.095, 0.10, 1)); sc.view_settings.exposure = -0.6
    light((-1.5, -2.5, 1.4), 220, (0, 0, 0)); light((1.8, -1.5, -0.5), 70, (0, 0, 0)); light((0, -0.8, 1.6), 90, (0, 0, 0))
    shot("a_front", (0.0, -2.6, 0.0), (0, 0, 0), 50); shot("b_34", (1.55, -1.25, 0.45), (0.1, 0, 0), 45); shot("c_close", (-0.50, -0.50, -0.36), (-0.42, 0.0, -0.47), 40)
