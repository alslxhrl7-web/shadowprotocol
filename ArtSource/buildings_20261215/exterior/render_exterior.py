# -*- coding: utf-8 -*-
"""바깥 건물 확인 렌더(밤 조명 흉내). Blender 5.2:
blender -b exterior.blend --python render_exterior.py -- <출력 폴더> <scene_dump.json> [보기 이름, 쉼표]
씬의 벽 상자(Level/Walls)를 임시 벽으로 세우고 그 위에 새 부품을 얹어 본다. 카메라는 Unity 좌표."""
import bpy, sys, os, json, math
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
OUT, DUMP = a[0], a[1]
ONLY = a[2].split(",") if len(a) > 2 else None
os.makedirs(OUT, exist_ok=True)
sc = bpy.context.scene


def U2B(p): return Vector((-p[0], -p[2], p[1]))


def box(name, c, s, mat):
    bpy.ops.mesh.primitive_cube_add(size=1, location=U2B(c))
    ob = bpy.context.object; ob.name = name; ob.scale = (s[0], s[2], s[1])
    ob.data.materials.append(bpy.data.materials[mat] if isinstance(mat, str) else mat)
    return ob


def flat(name, col, rough=0.8, emis=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree
    bs = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bs is None:
        bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
        out = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None) or nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(bs.outputs[0], out.inputs[0])
    bs.inputs["Base Color"].default_value = (*col, 1); bs.inputs["Roughness"].default_value = rough
    if emis: bs.inputs["Emission Color"].default_value = (*emis[0], 1); bs.inputs["Emission Strength"].default_value = emis[1]
    return m


NEAR = [o for o in bpy.data.objects if o.name.startswith(("WH7_", "BX_"))]
FAR = [o for o in bpy.data.objects if o.name.startswith("FB_")]
ctx = []
rows = json.load(open(DUMP, encoding="utf-8"))
wallmat = flat("PV_Wall", (0.045, 0.05, 0.058), 0.6)
for r in rows:
    if r["path"].startswith("Level/Walls/") and r.get("mesh") == "Cube" and r["active"]:
        ctx.append(box("PV_" + r["path"].split("/")[-1], r["pos"], r["scale"], wallmat))
ctx.append(box("PV_Ground", (0, -0.5, 0), (400, 1, 400), flat("PV_Asphalt", (0.035, 0.035, 0.037), 0.85)))
ctx.append(box("PV_HallFloor", (0, -0.49, 4.25), (30, 1, 31.5), flat("PV_Floor", (0.16, 0.16, 0.15), 0.6)))
ctx.append(box("PV_Sign", (-16.03, 4.7, -5.2), (0.01, 1.06, 3.4), flat("PV_SignFace", (0.02, 0.03, 0.05), 0.4, ((0.55, 0.75, 1.0), 1.6))))
ctx.append(box("PV_Ceil", (0, 6.0, -10.6), (30, 0.02, 1.6), wallmat))
# 옛 배수구·벽등 자리에 새 모델을 복사해 놓는다
drain = bpy.data.objects["BX_Drain"]; lampm = bpy.data.objects["BX_WallLamp"]
for p in ((-28.0, 0.0, -11.5), (-34.0, 0.0, 18.0), (-20.0, 0.0, 7.5)):
    d = drain.copy(); sc.collection.objects.link(d); d.location = U2B(p); ctx.append(d)
drain.location = U2B((-22.5, 0.0, -6.0))
lampm.location = U2B((-16.6, 1.6, 9.0)); lampm.rotation_euler = (0, 0, math.radians(90))

w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = next((n for n in w.node_tree.nodes if n.type == "BACKGROUND"), None)
if bg is None:
    bg = w.node_tree.nodes.new("ShaderNodeBackground")
    wo = next((n for n in w.node_tree.nodes if n.type == "OUTPUT_WORLD"), None) or w.node_tree.nodes.new("ShaderNodeOutputWorld")
    w.node_tree.links.new(bg.outputs[0], wo.inputs[0])
bg.inputs[0].default_value = (0.012, 0.018, 0.035, 1); bg.inputs[1].default_value = 1.0


def light(name, kind, pos, watts, col, aim=None, spot=120, size=0.25):
    d = bpy.data.lights.new(name, kind); d.energy = watts; d.color = col
    if kind == "SPOT": d.spot_size = math.radians(spot); d.spot_blend = 0.6
    if kind != "SUN": d.shadow_soft_size = size
    ob = bpy.data.objects.new(name, d); sc.collection.objects.link(ob); ob.location = U2B(pos)
    if aim is not None: ob.rotation_euler = (U2B(aim) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()
    return ob


moon = light("Moon", "SUN", (0, 50, 0), 0.25, (0.6, 0.72, 1.0), aim=(-20, 0, 30))
sod = (1.0, 0.62, 0.30)
for p in ((-38.2, 5.65, -9), (-17, 5.65, -18.2), (-38.2, 5.65, 9), (-17, 5.65, 18.2), (-29, 5.65, -18.2)):
    light("Street", "SPOT", p, 2600, sod, aim=(p[0], 0, p[2]), spot=140)
light("HallSpill", "POINT", (-13.0, 3.0, -1.0), 1500, (1.0, 0.86, 0.66), size=1.0)
light("DoorPack", "SPOT", (-16.35, 4.35, 1.95), 260, (0.8, 0.9, 1.0), aim=(-17.6, 0, 1.95), spot=150)
light("DoorPack2", "SPOT", (-16.35, 4.35, -11.2), 220, (0.8, 0.9, 1.0), aim=(-17.6, 0, -11.2), spot=150)
light("Canopy", "SPOT", (-16.36, 2.55, 12.9), 120, (0.8, 0.9, 1.0), aim=(-16.5, 0, 12.9), spot=150)
for z in (-6.3, -5.2, -4.1):
    light("Goose", "SPOT", (-16.62, 5.38, z), 25, (1.0, 0.75, 0.45), aim=(-16.0, 4.5, z), spot=110)
light("SouthPack", "SPOT", (11.5, 2.6, -12.3), 150, (1.0, 0.75, 0.45), aim=(11.5, 0, -13.5), spot=150)
light("EastPack", "SPOT", (16.35, 4.4, -4.0), 260, (0.8, 0.9, 1.0), aim=(17.6, 0, -4.0), spot=150)
light("RoofFill", "POINT", (0, 14, 0), 3000, (0.55, 0.65, 0.9), size=4.0)

cam = bpy.data.cameras.new("Cam"); co = bpy.data.objects.new("Cam", cam); sc.collection.objects.link(co); sc.camera = co
cam.clip_start = 0.05; cam.clip_end = 1500
sc.render.engine = "BLENDER_EEVEE"
sc.render.resolution_x = 1600; sc.render.resolution_y = 900
try:
    sc.eevee.taa_render_samples = 48
    sc.eevee.use_raytracing = True
except Exception as e:
    print("eevee", e)
sc.view_settings.view_transform = "AgX"; sc.view_settings.exposure = 1.2

# 이름, 카메라, 바라보는 곳, 렌즈(mm), 먼 건물 보기인가
VIEWS = [
    ("01_yard_east", (-30.0, 1.7, -3.5), (-16.0, 3.2, -1.5), 24, False),
    ("02_door_close", (-21.5, 1.6, 3.6), (-16.0, 3.0, -0.6), 24, False),
    ("03_sign_vent", (-21.0, 1.6, -9.5), (-16.0, 3.4, -6.0), 24, False),
    ("04_annex_door", (-22.5, 1.6, 9.0), (-16.0, 2.2, 14.5), 24, False),
    ("05_aerial_nw", (-42.0, 20.0, 34.0), (0.0, 3.5, 4.0), 30, False),
    ("06_aerial_se", (34.0, 17.0, -30.0), (2.0, 3.5, 2.0), 28, False),
    ("07_roof", (-20.0, 11.0, -16.0), (2.0, 5.5, 3.0), 24, False),
    ("08_drain_lamp", (-23.6, 1.0, -7.2), (-21.5, 0.2, -5.4), 35, False),
    ("09_north_annex", (-8.0, 2.2, 31.0), (-2.0, 2.4, 20.5), 24, False),
    ("10_far_row", (0.0, 18.0, -150.0), (0.0, 22.0, 0.0), 30, True),
    ("11_far_low", (-70.0, 2.0, -120.0), (10.0, 24.0, 0.0), 24, True),
]
FAR_POS = {"FB_OfficeA": (-95, 0, 0), "FB_AptSlab": (-50, 0, 30), "FB_AptTower": (-10, 0, 0), "FB_ParkingDeck": (40, 0, 5),
           "FB_ColdStore": (100, 0, 10), "FB_OfficeStep": (-125, 0, 45), "FB_Motel": (10, 0, 50), "FB_Customs": (60, 0, 60)}
for o in FAR:
    p = FAR_POS[o.name]; o.location = U2B(p); o.rotation_euler = (0, 0, math.radians(180))   # 앞(+Z)이 카메라(-Z) 쪽
for name, pos, look, lens, far in VIEWS:
    if ONLY and name not in ONLY and name[:2] not in ONLY: continue
    for o in NEAR + ctx: o.hide_render = far and o.name != "PV_Ground"
    for o in FAR: o.hide_render = not far
    for o in bpy.data.objects:
        if o.type == "LIGHT" and o.name != "Moon": o.hide_render = far
    moon.data.energy = 0.9 if far else 0.25
    co.location = U2B(pos); cam.lens = lens
    co.rotation_euler = (U2B(look) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[render]", name)
