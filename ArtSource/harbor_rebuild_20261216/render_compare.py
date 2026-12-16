# -*- coding: utf-8 -*-
"""전·후 비교 렌더(Blender EEVEE, 밤·나트륨등). 게임 배치(ShadowProtocolScenePolishHarbor.cs Layout)대로 놓고 게임 카메라 높이에서 찍는다.
  blender -b --factory-startup --python render_compare.py -- <before|after> <출력 폴더> [fbx] [텍스처 폴더]
before = 옛 FBX(ArtSource/harbor_rebuild_20261216/old) + 옛 단색 재질, after = 새 FBX + 아틀라스."""
import bpy, os, re, sys, math
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__)); PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
a = sys.argv[sys.argv.index("--") + 1:]
MODE, OUT = a[0], a[1]
FBX = a[2] if len(a) > 2 else (os.path.join(HERE, "old", "harbor_buildings_20261213.fbx") if MODE == "before" else os.path.join(PROJ, "Assets/ShadowProtocol/Models/Harbor/harbor_buildings.fbx"))
TEX = a[3] if len(a) > 3 else os.path.join(PROJ, "Assets/ShadowProtocol/Models/Harbor/Textures")
CS = os.path.join(PROJ, "Assets/ShadowProtocol/Scripts/Editor/ShadowProtocolScenePolishHarbor.cs")
EMIS_K = 0.04   # Unity nits → Blender 발광 세기

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=FBX)
kit = {o.name: o for o in sc.objects if o.type == "MESH"}
for o in kit.values(): o.hide_render = True; o.hide_viewport = True


def U2B(p): return Vector((-p[0], -p[2], p[1]))


cs = open(CS, encoding="utf-8").read()
blk = cs[cs.index("Layout =") : cs.index("};", cs.index("Layout ="))]
lay = re.findall(r'\("(HB_\w+)",\s*(-?[\d.]+)f,\s*(-?[\d.]+)f,\s*(-?[\d.]+)f,\s*(-?[\d.]+)f\)', blk)
for (n, x, y, z, yaw) in lay:
    src = kit.get(n)
    if not src: print("[cmp] 없음", n); continue
    ob = src.copy(); sc.collection.objects.link(ob); ob.hide_render = False; ob.hide_viewport = False
    ob.matrix_world = Matrix.Translation(U2B((float(x), float(y), float(z)))) @ Matrix.Rotation(-math.radians(float(yaw)), 4, "Z") @ src.matrix_world


def mat_nodes(m):
    m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial"); bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bs.outputs[0], o.inputs[0])
    return nt, bs


def img(path, cs="sRGB"):
    im = bpy.data.images.load(path); im.colorspace_settings.name = cs; return im


if MODE == "after":
    m = bpy.data.materials.get("HB_Kit")
    nt, bs = mat_nodes(m)
    def tex(name, uv, cs="sRGB"):
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img(os.path.join(TEX, name), cs)
        u = nt.nodes.new("ShaderNodeUVMap"); u.uv_map = uv; nt.links.new(u.outputs[0], t.inputs[0]); return t
    tb = tex("HB_Kit_BaseColor.png", "UVMap"); tm = tex("HB_Kit_Mask.png", "UVMap", "Non-Color")
    tn = tex("HB_Kit_Normal.png", "UVMap", "Non-Color"); te = tex("HB_Kit_Emis.png", "UVMap"); td = tex("HB_Detail.png", "UVDetail", "Non-Color")
    nt.links.new(tb.outputs[0], bs.inputs["Base Color"])
    sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(tm.outputs[0], sep.inputs[0])
    nt.links.new(sep.outputs[0], bs.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
    nt.links.new(tm.outputs[1], inv.inputs[1]); nt.links.new(inv.outputs[0], bs.inputs["Roughness"])
    # detail 노멀(A=x, G=y) × 마스크(B) 를 본 노멀 색에 더한다(근사)
    sd = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(td.outputs[0], sd.inputs[0])
    cmb = nt.nodes.new("ShaderNodeCombineXYZ"); nt.links.new(td.outputs[1], cmb.inputs[0]); nt.links.new(sd.outputs[1], cmb.inputs[1]); cmb.inputs[2].default_value = 0.5
    sub = nt.nodes.new("ShaderNodeVectorMath"); sub.operation = "SUBTRACT"; sub.inputs[1].default_value = (.5, .5, .5)
    nt.links.new(cmb.outputs[0], sub.inputs[0])
    scl = nt.nodes.new("ShaderNodeVectorMath"); scl.operation = "SCALE"; nt.links.new(sub.outputs[0], scl.inputs[0]); nt.links.new(sep.outputs[2], scl.inputs["Scale"])
    add = nt.nodes.new("ShaderNodeVectorMath"); add.operation = "ADD"; nt.links.new(tn.outputs[0], add.inputs[0]); nt.links.new(scl.outputs[0], add.inputs[1])
    nm = nt.nodes.new("ShaderNodeNormalMap"); nm.uv_map = "UVMap"; nt.links.new(add.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], bs.inputs["Normal"])
    nt.links.new(te.outputs[0], bs.inputs["Emission Color"]); bs.inputs["Emission Strength"].default_value = 300 * EMIS_K
# 옛 재질(before 전부, after 의 그대로 둔 6종)
lit = re.findall(r'\("(HB_\w+)", ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)', cs)
emi = re.findall(r'\("(HB_\w+)", ([\d.]+)f, ([\d.]+)f, ([\d.]+)f, ([\d.]+)f\)', cs[cs.index("EmisDefs"):cs.index("Layout")])
for (n, r, g, b, mt, sm) in lit:
    m = bpy.data.materials.get(n)
    if not m: continue
    nt, bs = mat_nodes(m)
    bs.inputs["Base Color"].default_value = (float(r) ** 2.2 if False else float(r), float(g), float(b), 1)
    bs.inputs["Metallic"].default_value = float(mt); bs.inputs["Roughness"].default_value = 1 - float(sm)
for (n, r, g, b, nits) in emi:
    m = bpy.data.materials.get(n)
    if not m: continue
    nt, bs = mat_nodes(m)
    bs.inputs["Base Color"].default_value = (float(r) * .3, float(g) * .3, float(b) * .3, 1)
    bs.inputs["Emission Color"].default_value = (float(r), float(g), float(b), 1); bs.inputs["Emission Strength"].default_value = float(nits) * EMIS_K
m = bpy.data.materials.get("HB_Window")
if m:
    nt, bs = mat_nodes(m)
    tdir = os.path.join(PROJ, "Assets/ShadowProtocol/Textures/Harbor")
    tb = nt.nodes.new("ShaderNodeTexImage"); tb.image = img(os.path.join(tdir, "HB_WindowBase.png"))
    te = nt.nodes.new("ShaderNodeTexImage"); te.image = img(os.path.join(tdir, "HB_WindowEmis.png"))
    nt.links.new(tb.outputs[0], bs.inputs["Base Color"]); nt.links.new(te.outputs[0], bs.inputs["Emission Color"])
    bs.inputs["Emission Strength"].default_value = 9 * EMIS_K

# 땅, 가운데 7번 창고(어두운 덩어리), 빛
def slab(lo, hi, col):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.object
    c = [(lo[i] + hi[i]) / 2 for i in range(3)]; s = [hi[i] - lo[i] for i in range(3)]
    o.location = U2B(c); o.scale = (s[0], s[2], s[1])
    gm = bpy.data.materials.new("g"); nt, bs = mat_nodes(gm); bs.inputs["Base Color"].default_value = (*col, 1); bs.inputs["Roughness"].default_value = .8
    o.data.materials.append(gm)
slab((-400, -0.2, -400), (400, 0, 400), (.035, .035, .037))
slab((-27, 0, -12), (3, 9, 12), (.05, .055, .06))
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (.025, .026, .032, 1)


def spot(p, power, ang=115, col=(1, .72, .45)):
    l = bpy.data.lights.new("s", "SPOT"); l.energy = power; l.spot_size = math.radians(ang); l.spot_blend = .6; l.color = col
    l.shadow_soft_size = .5
    o = bpy.data.objects.new("s", l); sc.collection.objects.link(o); o.location = U2B(p)


for (n, x, y, z, yaw) in lay:
    if n == "HB_LightMast" and math.hypot(float(x), float(z)) < 70:
        spot((float(x), float(y) + 29.2, float(z)), 30000)
# 무대 둘레 가로등(게임: 울타리 따라 주황 가로등)
for x in range(-56, 20, 14):
    for z in (-19, 21):
        spot((x, 7.5, z), 5000, 120)
for z in range(-14, 22, 12):
    spot((18, 7.5, z), 5000, 120); spot((-40, 7.5, z), 5000, 120)
moon = bpy.data.lights.new("m", "SUN"); moon.energy = .025; moon.color = (.7, .8, 1)
mo = bpy.data.objects.new("m", moon); sc.collection.objects.link(mo); mo.rotation_euler = (math.radians(55), 0, math.radians(35))

sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 1280; sc.render.resolution_y = 720
sc.view_settings.view_transform = "AgX"; sc.view_settings.exposure = float(os.environ.get("HB_EXPO", "1.2"))
try:
    sc.eevee.use_shadows = True
except Exception: pass
CAMS = [("c40_north", (-12, 14, 6), (-6, 4, 40), 55),          # 정비동·작은 창고 35~45m
        ("c90_east", (-6, 17, -2), (74, 4, -14), 50),           # 톱날 공장·창고 B 75~95m
        ("c60_yard", (-22, 1.7, 14), (2, 9, 70), 60),           # 야적장 눈높이에서 북쪽 긴 창고(55m)
        ("c110_south", (-14, 16, -4), (20, 2, -75), 55)]       # 남쪽 창고·컨테이너·RTG·사무동 50~110m
only = os.environ.get("HB_CAMS")
os.makedirs(OUT, exist_ok=True)
for name, p, t, fov in CAMS:
    if only and name not in only.split(","): continue
    cd = bpy.data.cameras.new(name); cd.angle_y = math.radians(fov); cd.sensor_fit = "VERTICAL"; cd.clip_end = 1500
    co = bpy.data.objects.new(name, cd); sc.collection.objects.link(co)
    co.location = U2B(p); co.rotation_euler = (U2B(t) - U2B(p)).to_track_quat("-Z", "Y").to_euler()
    sc.camera = co; sc.render.filepath = os.path.join(OUT, f"{MODE}_{name}.png")
    bpy.ops.render.render(write_still=True)
print("[cmp] done", MODE)
