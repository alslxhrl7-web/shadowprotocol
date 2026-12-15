# -*- coding: utf-8 -*-
"""미리보기: skyline.blend 의 키트를 Unity 배치(ShadowProtocolBgSkyline.cs Layout)대로 놓고 게임 카메라 자리에서 밤 렌더.
blender -b skyline.blend --python render_preview.py -- <출력 폴더>"""
import bpy, os, re, sys, math
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
out = sys.argv[sys.argv.index("--") + 1]
TEX = os.path.join(PROJ, "Assets/ShadowProtocol/Art/Buildings/Skyline/Textures")
cs = open(os.environ.get("SK_CS") or os.path.join(PROJ, "Assets/ShadowProtocol/Scripts/Editor/ShadowProtocolBgSkyline.cs"), encoding="utf-8").read()
lay = re.findall(r'\("(SK_\w+)",\s*(-?[\d.]+)f,\s*(-?[\d.]+)f,\s*(-?[\d.]+)f,\s*(-?[\d.]+)f\)', cs)
def U2B(p): return Vector((-p[0], -p[2], p[1]))
NITS = {"SK_City": 14, "SK_Sign": 34, "SK_Lamp": 400}
for name, nits in NITS.items():
    m = bpy.data.materials[name]; m.use_nodes = True
    nt = m.node_tree; nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial"); bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tb = nt.nodes.new("ShaderNodeTexImage"); tb.image = bpy.data.images.load(os.path.join(TEX, name + "_BaseColor.png"))
    te = nt.nodes.new("ShaderNodeTexImage"); te.image = bpy.data.images.load(os.path.join(TEX, name + "_Emis.png"))
    nt.links.new(tb.outputs[0], bs.inputs["Base Color"]); nt.links.new(te.outputs[0], bs.inputs["Emission Color"])
    bs.inputs["Emission Strength"].default_value = nits / 14.0 * 1.0
    bs.inputs["Roughness"].default_value = .7
    nt.links.new(bs.outputs[0], o.inputs[0])
kit = {o.name: o for o in bpy.data.objects if o.type == "MESH"}
for o in kit.values(): o.hide_render = True
for (n, x, y, z, yaw) in lay:
    src = kit.get(n)
    if not src: continue
    ob = src.copy(); bpy.context.scene.collection.objects.link(ob); ob.hide_render = False
    ob.location = U2B((float(x), float(y), float(z)))
    ob.rotation_euler = (0, 0, -math.radians(float(yaw)))
# 땅·물
bpy.ops.mesh.primitive_plane_add(size=1200, location=(0, 0, -0.05))
g = bpy.context.object; gm = bpy.data.materials.new("g"); gm.use_nodes = True; gm.node_tree.nodes.clear()
_o = gm.node_tree.nodes.new("ShaderNodeOutputMaterial"); _b = gm.node_tree.nodes.new("ShaderNodeBsdfPrincipled")
_b.inputs["Base Color"].default_value = (.02, .02, .022, 1); gm.node_tree.links.new(_b.outputs[0], _o.inputs[0]); g.data.materials.append(gm)
w = bpy.data.worlds.new("w"); bpy.context.scene.world = w; w.use_nodes = True
w.node_tree.nodes.clear(); _wo = w.node_tree.nodes.new("ShaderNodeOutputWorld"); _bg = w.node_tree.nodes.new("ShaderNodeBackground")
_bg.inputs[0].default_value = (.006, .008, .014, 1); w.node_tree.links.new(_bg.outputs[0], _wo.inputs[0])
moon = bpy.data.lights.new("moon", "SUN"); moon.energy = .04; mo = bpy.data.objects.new("moon", moon); bpy.context.scene.collection.objects.link(mo)
mo.rotation_euler = (math.radians(50), 0, math.radians(40))
sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 1280; sc.render.resolution_y = 720
sc.view_settings.view_transform = "AgX"; sc.view_settings.exposure = 0.0
try: sc.eevee.use_bloom = True
except Exception: pass
cams = [("skyline_north", (-20, 1.7, 15), (-20, 12, 120), 60), ("skyline_south", (-20, 1.7, -15), (-20, 12, -120), 60),
        ("overview_high", (-48, 16, -32), (-5, 0, 5), 55), ("ship_cranes", (-58, 1.7, -30), (-92, 12, -70), 60),
        ("west_industry", (-50, 25, -60), (-200, 10, 0), 55), ("pier_south", (-55, 1.7, -20), (-55, 2, 20), 60)]
os.makedirs(out, exist_ok=True)
for name, p, t, fov in cams:
    cd = bpy.data.cameras.new(name); cd.angle_y = math.radians(fov); cd.sensor_fit = "VERTICAL"; cd.clip_end = 1000
    co = bpy.data.objects.new(name, cd); sc.collection.objects.link(co)
    co.location = U2B(p); d = U2B(t) - U2B(p)
    co.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.camera = co; sc.render.filepath = os.path.join(out, name + ".png")
    bpy.ops.render.render(write_still=True)
print("[pv] done")
