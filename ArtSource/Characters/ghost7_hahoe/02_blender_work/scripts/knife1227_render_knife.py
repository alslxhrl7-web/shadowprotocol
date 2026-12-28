# Blender -b: render old (game-emulated) or new knife from fixed cameras in the knife frame.
# args: -- <old|new> <fbx> <frame.json> <texdir> <outdir> <tag> [views csv] [lights csv] [ev]
import bpy, sys, json, numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, r"D:/Temp/claude/s/295217321348/scratchpad/kr10")
from knife_lib import code_measure
A = sys.argv[sys.argv.index("--") + 1:]
MODE, FBX, FRJ, TEX, OUT, TAG = A[:6]
VIEWS = A[6].split(",") if len(A) > 6 else ["side", "game", "hilt", "tip", "spine"]
LIGHTS = A[7].split(",") if len(A) > 7 else ["dark", "inspect"]
EV = float(A[8]) if len(A) > 8 else 1.0
FR = json.load(open(FRJ)); O, a, w, n = (np.array(FR[k]) for k in ("O", "a", "w", "n"))
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
for o in list(bpy.data.objects):
    if o.type == 'MESH' and "LOD0" not in o.name: bpy.data.objects.remove(o)
ob = next(o for o in bpy.data.objects if o.type == 'MESH'); me = ob.data
ob.parent = None; ob.matrix_world = Matrix.Identity(4)
GLOW = np.array([0.522, 0.694, 1.0])                              # (0.75,0.85,1) sRGB -> linear
def mat(name):
    m = bpy.data.materials.new(name); m.use_nodes = True; return m, m.node_tree, m.node_tree.nodes["Principled BSDF"]
if MODE == "old":
    P = np.array([v.co[:] for v in me.vertices]); cm = code_measure(P); k = FR["k"]; ax = cm["ax"]; L = cm["L"]
    # StabProps.FixKnifeMaterials: blade-material faces behind the grip middle (pommel cap) belong to the grip
    gm = np.mean([(P[i] - cm["butt"]) @ ax for p in me.polygons if p.material_index == 1 for i in p.vertices])
    for p in me.polygons:
        if p.material_index == 0 and np.mean([(P[i] - cm["butt"]) @ ax for i in p.vertices]) < gm: p.material_index = 1
    bi = sorted({i for p in me.polygons if p.material_index == 0 for i in p.vertices})
    frac = min((P[i] - cm["butt"]) @ ax for i in bi) / L
    a0 = frac * L + 0.008 / k; now = (L - a0) * k; f = float(np.clip((0.25 - 0.008) / now, 1, 1.5))
    al = (P - cm["butt"]) @ ax; P = P + np.outer(np.where(al > a0, (al - a0) * (f - 1), 0), ax)
    P = cm["grip"] + k * (P - cm["grip"])
    me.vertices.foreach_set("co", P.ravel()); me.update()
    print("##OLD stretch", f, "blade_frac", frac)
    mb, nt, b = mat("old_blade"); b.inputs["Base Color"].default_value = (0.90, 0.92, 0.96, 1); b.inputs["Metallic"].default_value = 0.5; b.inputs["Roughness"].default_value = 0.18
    e = GLOW * 9.0 / (1.2 * 2 ** EV)                                 # 9 nits through the game exposure
    b.inputs["Emission Color"].default_value = (*e, 1); b.inputs["Emission Strength"].default_value = 1.0
    mg, nt, g = mat("old_grip"); g.inputs["Base Color"].default_value = (0.035, 0.033, 0.03, 1); g.inputs["Metallic"].default_value = 0; g.inputs["Roughness"].default_value = 0.45
    me.materials.clear(); me.materials.append(mb); me.materials.append(mg)
else:
    def img(fn, cs):
        im = bpy.data.images.load(TEX + "/" + fn); im.colorspace_settings.name = cs; return im
    ims = dict(b=img("ghost7_knife_BaseColor.png", "sRGB"), m=img("ghost7_knife_Mask.png", "Non-Color"), n=img("ghost7_knife_Normal.png", "Non-Color"), e=img("ghost7_knife_Emissive.png", "Non-Color"))
    mats = []
    for nm, glow in (("knife_blade", 0.12), ("knife_grip", 0.0)):
        m, nt, b = mat(nm + "_new"); N = nt.nodes; Lk = nt.links
        tb = N.new("ShaderNodeTexImage"); tb.image = ims["b"]; Lk.new(tb.outputs["Color"], b.inputs["Base Color"])
        tm = N.new("ShaderNodeTexImage"); tm.image = ims["m"]
        sep = N.new("ShaderNodeSeparateColor"); Lk.new(tm.outputs["Color"], sep.inputs["Color"]); Lk.new(sep.outputs["Red"], b.inputs["Metallic"])
        inv = N.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0; Lk.new(tm.outputs["Alpha"], inv.inputs[1]); Lk.new(inv.outputs[0], b.inputs["Roughness"])
        # AO into base colour only for a rough preview of HDRP's occlusion (affects indirect there)
        tn = N.new("ShaderNodeTexImage"); tn.image = ims["n"]; nm_ = N.new("ShaderNodeNormalMap"); Lk.new(tn.outputs["Color"], nm_.inputs["Color"]); Lk.new(nm_.outputs["Normal"], b.inputs["Normal"])
        if glow > 0:
            te = N.new("ShaderNodeTexImage"); te.image = ims["e"]
            mx = N.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1.0
            mx.inputs[6].default_value = (*(GLOW * glow), 1); Lk.new(te.outputs["Color"], mx.inputs[7]); Lk.new(mx.outputs[2], b.inputs["Emission Color"]); b.inputs["Emission Strength"].default_value = 1.0
        mats.append(m)
    me.materials.clear(); [me.materials.append(m) for m in mats]
sc = bpy.context.scene
try: sc.render.engine = "BLENDER_EEVEE"
except Exception: sc.render.engine = "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y = 1100, 620
sc.eevee.taa_render_samples = 48
try: sc.view_settings.view_transform = "AgX"
except Exception: pass
sc.world = bpy.data.worlds.new("w"); sc.world.use_nodes = True; bg = sc.world.node_tree.nodes["Background"]
V3 = lambda x: Vector(x.tolist())
def look(cam, pos, tgt, up):
    f = (tgt - pos); f /= np.linalg.norm(f); r = np.cross(f, up); r /= np.linalg.norm(r); u = np.cross(r, f)
    M = Matrix(((r[0], u[0], -f[0], pos[0]), (r[1], u[1], -f[1], pos[1]), (r[2], u[2], -f[2], pos[2]), (0, 0, 0, 1))); cam.matrix_world = M
cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
cd.clip_start = 0.01
CAMS = dict(side=(O + 0.06 * a + 0.98 * n, O + 0.06 * a, -w, 85),
            game=(O - 0.42 * a + 0.26 * n - 0.16 * w, O + 0.09 * a, -w, 70),
            hilt=(O - 0.055 * a + 0.20 * n - 0.07 * w, O - 0.050 * a, -w, 85),
            tip=(O + 0.20 * a + 0.24 * n - 0.03 * w, O + 0.20 * a, -w, 85),
            spine=(O + 0.06 * a - 0.60 * w + 0.16 * n, O + 0.06 * a, n, 85),
            edge=(O + 0.30 * a + 0.34 * w + 0.20 * n, O + 0.07 * a, n, 85))
# backdrop: dark concrete-like wall behind the knife (far side of every camera) and a floor-like plane
def plane(name, center, normal, size, col):
    bpy.ops.mesh.primitive_plane_add(size=size); p = bpy.context.active_object; p.name = name
    z = normal / np.linalg.norm(normal); x = np.cross(z, a); x /= np.linalg.norm(x); y = np.cross(z, x)
    p.matrix_world = Matrix(((x[0], y[0], z[0], center[0]), (x[1], y[1], z[1], center[1]), (x[2], y[2], z[2], center[2]), (0, 0, 0, 1)))
    m, nt, b = mat(name); b.inputs["Base Color"].default_value = (*col, 1); b.inputs["Roughness"].default_value = 0.8; p.data.materials.append(m); return p
plane("wall", O - 0.5 * n + 0.2 * w, n, 6, (0.10, 0.105, 0.115)); plane("floor", O + 0.9 * w, -w, 6, (0.20, 0.19, 0.18))
def light(name, kind, pos, tgt, power, col, size=0.5):
    ld = bpy.data.lights.new(name, kind); ld.energy = power; ld.color = col
    if kind == "AREA": ld.size = size
    lo = bpy.data.objects.new(name, ld); sc.collection.objects.link(lo); look(lo, pos, tgt, a); return lo
tgt = O + 0.06 * a
SETS = dict(
    dark=dict(world=((0.020, 0.024, 0.034), 1.0), lights=[("AREA", O - 1.6 * w + 0.9 * n + 0.3 * a, 55, (1.0, 0.86, 0.68), 0.7), ("AREA", O + 0.5 * a - 0.3 * w - 0.9 * n, 10, (0.6, 0.75, 1.0), 0.4)]),
    inspect=dict(world=((0.10, 0.105, 0.115), 1.0), lights=[("AREA", O - 1.2 * w + 1.0 * n - 0.3 * a, 45, (1, 0.97, 0.93), 1.2), ("AREA", O + 0.8 * a + 0.3 * w + 0.8 * n, 18, (0.9, 0.95, 1), 1.0), ("AREA", O - 0.6 * a - 0.6 * w - 0.8 * n, 14, (1, 1, 1), 0.8)]))
for ls in LIGHTS:
    for o in [o for o in bpy.data.objects if o.type == "LIGHT"]: bpy.data.objects.remove(o)
    S = SETS[ls]; bg.inputs["Color"].default_value = (*S["world"][0], 1); bg.inputs["Strength"].default_value = S["world"][1]
    for i, (kind, pos, pw, col, size) in enumerate(S["lights"]): light(f"L{i}", kind, pos, tgt, pw, col, size)
    for v in VIEWS:
        pos, tg, up, fl = CAMS[v]; cd.lens = fl; look(cam, pos, tg, up)
        sc.render.filepath = f"{OUT}/{TAG}_{ls}_{v}.png"; bpy.ops.render.render(write_still=True)
        print("##RENDER", sc.render.filepath)
