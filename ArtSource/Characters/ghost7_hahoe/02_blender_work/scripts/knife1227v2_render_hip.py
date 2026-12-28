# Blender -b: render the hip sheath + hilt of a ghost7.fbx from fixed cameras. args: -- <fbx> <report.json> <body_tex_dir> <knife_tex_dir> <outdir> <tag>
import bpy, sys, json, os, numpy as np
from mathutils import Matrix
A = sys.argv[sys.argv.index("--") + 1:]; FBX, REP, BT, KT, OUT, TAG = A[:6]
R = json.load(open(REP)); C = np.array(R["sheath"]["mouth"]) + np.array(R["frame"]["a"]) * -0.03
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
def img(p, cs):
    im = bpy.data.images.load(p); im.colorspace_settings.name = cs; return im
def setup(m, base, nrm=None, mask=None):
    m.use_nodes = True; nt = m.node_tree; b = nt.nodes.get("Principled BSDF"); N = nt.nodes; L = nt.links
    for l in list(b.inputs["Base Color"].links): L.remove(l)
    tb = N.new("ShaderNodeTexImage"); tb.image = img(base, "sRGB"); L.new(tb.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Metallic"].default_value = 0; b.inputs["Roughness"].default_value = 0.75
    if mask:
        tm = N.new("ShaderNodeTexImage"); tm.image = img(mask, "Non-Color"); sep = N.new("ShaderNodeSeparateColor"); L.new(tm.outputs["Color"], sep.inputs["Color"]); L.new(sep.outputs["Red"], b.inputs["Metallic"])
        inv = N.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0; L.new(tm.outputs["Alpha"], inv.inputs[1]); L.new(inv.outputs[0], b.inputs["Roughness"])
    if nrm:
        for l in list(b.inputs["Normal"].links): L.remove(l)
        tn = N.new("ShaderNodeTexImage"); tn.image = img(nrm, "Non-Color"); nm = N.new("ShaderNodeNormalMap"); L.new(tn.outputs["Color"], nm.inputs["Color"]); L.new(nm.outputs["Normal"], b.inputs["Normal"])
for m in bpy.data.materials:
    if m.name.startswith("ghost7_knife"): setup(m, KT + "/ghost7_knife_BaseColor.png", KT + "/ghost7_knife_Normal.png", KT + "/ghost7_knife_Mask.png")
    elif m.name.startswith("ghost7_head"): setup(m, BT + "/ghost7_head_base_color.png")
    elif m.name.startswith("ghost7"): setup(m, BT + "/ghost7_base_color.png", BT + "/ghost7_normal.png")
sc = bpy.context.scene
try: sc.render.engine = "BLENDER_EEVEE"
except Exception: sc.render.engine = "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y = 900, 760; sc.eevee.taa_render_samples = 40
try: sc.view_settings.view_transform = "AgX"
except Exception: pass
sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True; bg = sc.world.node_tree.nodes["Background"]
def look(o, pos, tgt, up=np.array([0, 0, 1.0])):
    f = tgt - pos; f /= np.linalg.norm(f); r = np.cross(f, up); r /= np.linalg.norm(r); u = np.cross(r, f)
    o.matrix_world = Matrix(((r[0], u[0], -f[0], pos[0]), (r[1], u[1], -f[1], pos[1]), (r[2], u[2], -f[2], pos[2]), (0, 0, 0, 1)))
cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam; cd.clip_start = 0.02
def light(pos, power, col, size):
    ld = bpy.data.lights.new("L", "AREA"); ld.energy = power; ld.color = col; ld.size = size; lo = bpy.data.objects.new("L", ld); sc.collection.objects.link(lo); look(lo, np.array(pos), C)
SETS = dict(inspect=((0.10, 0.105, 0.115), [(C + [1.2, -0.8, 0.9], 120, (1, 0.97, 0.93), 1.2), (C + [0.9, 1.0, 0.4], 60, (0.9, 0.95, 1), 1.0)]),
            dark=((0.020, 0.024, 0.034), [(C + [1.0, -1.2, 1.0], 70, (1.0, 0.86, 0.68), 0.7), (C + [0.6, 1.0, 0.2], 14, (0.6, 0.75, 1.0), 0.5)]))
CAMS = dict(side=(C + [0.75, -0.05, 0.10], 80), near=(C + np.array(R["frame"]["a"]) * -0.04 + [0.42, -0.10, 0.10], 85), backleft=(C + [0.55, 0.60, 0.25], 75), body=(np.array([1.9, -1.2, 1.25]), 60))
for ls in A[6].split(","):
    for o in [o for o in bpy.data.objects if o.type == "LIGHT"]: bpy.data.objects.remove(o)
    wc, Ls = SETS[ls]; bg.inputs["Color"].default_value = (*wc, 1)
    for pos, pw, col, size in Ls: light(pos, pw, col, size)
    for v in A[7].split(","):
        pos, fl = CAMS[v]; cd.lens = fl; tgt = C if v != "body" else np.array([0.05, 0, 1.0]); look(cam, np.array(pos, float), tgt)
        sc.render.filepath = f"{OUT}/{TAG}_{ls}_{v}.png"; bpy.ops.render.render(write_still=True); print("##RENDER", sc.render.filepath)
