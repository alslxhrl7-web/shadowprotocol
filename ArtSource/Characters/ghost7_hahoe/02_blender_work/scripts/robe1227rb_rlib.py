# shared render helpers for the robe rebuild (Blender -b)
import bpy, os, numpy as np
from mathutils import Matrix
BT = "C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/Ghost7/Textures"
KT = "D:/Temp/claude/s/295217321348/scratchpad/kr10/v2/tex"
def img(p, cs):
    im = bpy.data.images.load(p, check_existing=True); im.colorspace_settings.name = cs; return im
def tex_mats(base_override=None):
    for m in bpy.data.materials:
        m.use_nodes = True; nt = m.node_tree; b = nt.nodes.get("Principled BSDF")
        if b is None: continue
        for l in list(b.inputs["Base Color"].links): nt.links.remove(l)
        if m.name.startswith("ghost7_knife"): base = KT + "/ghost7_knife_BaseColor.png"
        elif m.name.startswith("ghost7_head"): base = BT + "/ghost7_head_base_color.png"
        elif m.name.startswith("ghost7"): base = base_override or os.environ.get("G7BASE") or (BT + "/ghost7_base_color.png")
        else: continue
        tb = nt.nodes.new("ShaderNodeTexImage"); tb.image = img(base, "sRGB"); nt.links.new(tb.outputs["Color"], b.inputs["Base Color"])
        b.inputs["Metallic"].default_value = 0; b.inputs["Roughness"].default_value = 0.8
        for l in list(b.inputs["Normal"].links): nt.links.remove(l)
def clay(wire=False):
    m = bpy.data.materials.new("clay"); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.62, 0.62, 0.64, 1); b.inputs["Roughness"].default_value = 0.55
    if wire:
        w = nt.nodes.new("ShaderNodeWireframe"); w.use_pixel_size = True; w.inputs[0].default_value = 0.8
        mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.inputs[6].default_value = (0.62, 0.62, 0.64, 1); mx.inputs[7].default_value = (0.02, 0.02, 0.05, 1)
        nt.links.new(w.outputs[0], mx.inputs[0]); nt.links.new(mx.outputs[2], b.inputs["Base Color"])
    return m
def scene(res=(900, 760)):
    sc = bpy.context.scene
    try: sc.render.engine = "BLENDER_EEVEE"
    except Exception: sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x, sc.render.resolution_y = res; sc.eevee.taa_render_samples = 32
    try: sc.view_settings.view_transform = "AgX"
    except Exception: pass
    sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True; sc.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.16, 0.165, 0.18, 1)
    cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam; cd.clip_start = 0.02
    return sc, cam
def look(o, pos, tgt, up=(0, 0, 1.0)):
    pos = np.array(pos, float); tgt = np.array(tgt, float); up = np.array(up, float)
    f = tgt - pos; f /= np.linalg.norm(f); r = np.cross(f, up); r /= np.linalg.norm(r); u = np.cross(r, f)
    o.matrix_world = Matrix(((r[0], u[0], -f[0], pos[0]), (r[1], u[1], -f[1], pos[1]), (r[2], u[2], -f[2], pos[2]), (0, 0, 0, 1)))
def lights(C):
    for o in [o for o in bpy.data.objects if o.type == "LIGHT"]: bpy.data.objects.remove(o)
    C = np.array(C, float)
    for off, pw, size in (((1.2, -1.6, 1.2), 260, 1.5), ((-1.4, -1.0, 0.6), 120, 1.5), ((0.3, 1.8, 1.0), 200, 1.5), ((0.0, 0.0, -1.5), 60, 2.0)):
        ld = bpy.data.lights.new("L", "AREA"); ld.energy = pw; ld.size = size; lo = bpy.data.objects.new("L", ld); bpy.context.scene.collection.objects.link(lo); look(lo, C + off, C, (0, 1, 0.01))
def shot(cam, tgt, az, el, dist, path, lens=85):
    az, el = np.radians(az), np.radians(el); tgt = np.array(tgt, float)
    pos = tgt + dist * np.array([np.sin(az) * np.cos(el), -np.cos(az) * np.cos(el), np.sin(el)])   # az 0 = from the front (-Y), 90 = from +X (character's left)
    cam.data.lens = lens; look(cam, pos, tgt); lights(tgt); bpy.context.scene.render.filepath = path; bpy.ops.render.render(write_still=True)
VIEWS = dict(sleeveL_side=((0.44, 0, 1.40), 0, 8, 0.75), sleeveL_under=((0.44, 0, 1.40), 20, -55, 0.75), sleeveL_back=((0.44, 0, 1.40), 180, 10, 0.75), sleeveL_end=((0.44, 0, 1.40), 75, 10, 0.8),
             sleeveR_side=((-0.44, 0, 1.40), 0, 8, 0.75), sleeveR_under=((-0.44, 0, 1.40), -20, -55, 0.75),
             knot_front=((0.0, -0.1, 1.26), 0, 0, 0.85), knot_34=((0.0, -0.1, 1.26), 40, 10, 0.85), knot_side=((0.0, -0.1, 1.26), 80, 5, 0.85),
             backsh=((0.0, 0.1, 1.45), 180, 15, 1.3), backshL=((0.22, 0.08, 1.45), 170, 25, 0.8), backshR=((-0.22, 0.08, 1.45), 190, 25, 0.8),
             full_front=((0, 0, 0.95), 0, 5, 5.2), full_back=((0, 0, 0.95), 180, 5, 5.2),
             hipL=((0.19, -0.03, 1.06), 90, 5, 0.9), hipLf=((0.19, -0.03, 1.06), 50, 10, 0.9), belt_front=((0, -0.1, 1.07), 0, 0, 1.0), belt_back=((0, 0.1, 1.07), 180, 0, 1.0))
