# 화물선·크레인 확인 렌더 (Blender 5.2)
#   blender -b --factory-startup --python render_preview.py -- <출력 폴더> <night|dusk> <뷰 이름들, 쉼표> <blend ...>
# 유니티 좌표로 카메라를 놓는다. 안벽(윗면 y 0, x > -60)과 물(y -1.7)을 임시로 깐다.
import bpy, sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from meshlib import U2B, flat_material
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
OUT, MODE, VIEWS, BLENDS = a[0], a[1], a[2].split(","), a[3:]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
for bl in BLENDS:
    with bpy.data.libraries.load(bl, link=False) as (src, dst):
        dst.objects = list(src.objects)
    for ob in dst.objects:
        if ob is not None: sc.collection.objects.link(ob)


def box(name, lo, hi, mat):
    lo = U2B(lo); hi = U2B(hi)
    bpy.ops.mesh.primitive_cube_add(size=1, location=((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, (lo.z + hi.z) / 2))
    ob = bpy.context.object; ob.name = name
    ob.scale = (abs(hi.x - lo.x), abs(hi.y - lo.y), abs(hi.z - lo.z))
    ob.data.materials.append(mat)
    return ob


conc = flat_material("PV_Concrete", (0.16, 0.16, 0.155), rough=0.85)
water = flat_material("PV_Water", (0.01, 0.018, 0.025), rough=0.06)
box("PV_Quay", (-60.7, -4, -60), (-20, 0.0, 80), conc)
box("PV_Coping", (-60.0, 0.0, -60), (-59.56, 0.15, 80), flat_material("PV_Coping", (0.5, 0.38, 0.06), rough=0.7))
box("PV_Water", (-200, -6, -150), (-60.7, -1.7, 200), water)
for z in range(-48, 49, 8):
    bpy.ops.mesh.primitive_cylinder_add(radius=0.2, depth=0.6, location=U2B((-59.05, 0.3, z)))
    bpy.context.object.data.materials.append(flat_material("PV_Bollard", (0.03, 0.03, 0.035), rough=0.5))

w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]


def sun(name, direction_from, strength, color):
    d = bpy.data.lights.new(name, "SUN"); d.energy = strength; d.color = color; d.angle = math.radians(3)
    ob = bpy.data.objects.new(name, d); sc.collection.objects.link(ob)
    ob.rotation_euler = (-U2B(direction_from)).to_track_quat("-Z", "Y").to_euler()


def lamp(name, pos, watts, color, kind="POINT", aim=None, size=0.3, spot=None):
    d = bpy.data.lights.new(name, kind); d.energy = watts; d.color = color
    if kind == "POINT": d.shadow_soft_size = size
    if kind == "SPOT": d.spot_size = math.radians(spot or 100); d.spot_blend = 0.5; d.shadow_soft_size = size
    ob = bpy.data.objects.new(name, d); sc.collection.objects.link(ob)
    ob.location = U2B(pos)
    if aim is not None: ob.rotation_euler = (U2B(aim) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()


if MODE == "dusk":
    bg.inputs[0].default_value = (0.32, 0.42, 0.6, 1); bg.inputs[1].default_value = 0.9
    sun("Sun", (0.8, 0.55, -0.45), 3.2, (1.0, 0.9, 0.78))
else:
    bg.inputs[0].default_value = (0.02, 0.03, 0.06, 1); bg.inputs[1].default_value = 0.6
    sun("Moon", (0.4, 0.7, -0.5), 0.25, (0.6, 0.72, 1.0))
    for z in (6, 20, 34, 46):   # 뱃전 조명
        lamp("Side%d" % z, (-61.05, 7.65, z), 700, (0.84, 0.92, 1.0), "SPOT", aim=(-61.3, 0, z), spot=115)
    for z in range(-40, 60, 16):    # 부두 가로등(임시)
        lamp("Quay%d" % z, (-52, 9, z), 2500, (1.0, 0.72, 0.42), "SPOT", aim=(-56, 0, z), spot=130)
    for dx in (-4.5, 4.5):
        lamp("Flood%d" % dx, (-68.6 + dx, 18.6, 2.5), 6000, (0.86, 0.93, 1.0), "SPOT", aim=(-68.6 + dx, 6, 30), spot=80)
    lamp("CraneShip", (-67.1, 34.5, 33.5), 22000, (1.0, 0.93, 0.8), "SPOT", aim=(-67.0, 0, 33.5), spot=96)
    lamp("CraneQuay", (-51.4, 34.5, 33.5), 22000, (1.0, 0.93, 0.8), "SPOT", aim=(-51.4, 0, 29), spot=105)
    lamp("Fill", (-40, 30, 10), 9000, (0.55, 0.65, 1.0), "POINT", size=6)

CAMS = {
    # 이름: (위치, 바라보는 점, 렌즈mm)
    "quay_side": ((-58.6, 1.7, 9.0), (-62.0, 4.2, 30.0), 22),
    "quay_close": ((-60.35, 1.7, 21.3), (-61.6, 1.9, 24.0), 24),
    "quay_stern": ((-56.5, 1.7, -15.0), (-66.5, 12.5, -2.0), 22),
    "quay_bow": ((-58.5, 1.7, 44.0), (-63.5, 6.0, 58.0), 22),
    "quay_gangway": ((-59.2, 1.7, 0.5), (-61.4, 4.0, 9.0), 24),
    "far_south": ((-22.0, 5.0, -52.0), (-64.0, 15.0, 22.0), 32),
    "far_east": ((12.0, 3.0, 28.0), (-64.0, 17.0, 26.0), 30),
    "far_north": ((-30.0, 8.0, 100.0), (-64.0, 14.0, 30.0), 35),
    "sea_side": ((-135.0, 12.0, -20.0), (-66.0, 12.0, 28.0), 35),
    "crane_base": ((-52.0, 1.7, 17.0), (-52.0, 9.0, 33.0), 20),
    "crane_up": ((-50.0, 1.7, 20.0), (-60.0, 36.0, 34.0), 18),
    "crane_top": ((-38.0, 44.0, 14.0), (-58.0, 37.0, 33.5), 30),
    "top": ((-40.0, 60.0, -30.0), (-66.0, 6.0, 24.0), 30),
}
sc.render.resolution_x = 1600; sc.render.resolution_y = 900
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try:
        sc.render.engine = eng; break
    except Exception: pass
try:
    sc.eevee.taa_render_samples = 24
    sc.eevee.use_raytracing = True
except Exception as e: print("eevee opt", e)
sc.view_settings.view_transform = "AgX"
sc.view_settings.exposure = 0.0 if MODE == "dusk" else 0.6
sc.render.image_settings.file_format = "JPEG"; sc.render.image_settings.quality = 92
os.makedirs(OUT, exist_ok=True)
for name in VIEWS:
    pos, tgt, lens = CAMS[name]
    cd = bpy.data.cameras.new(name); cd.lens = lens; cd.clip_start = 0.05; cd.clip_end = 2000
    cam = bpy.data.objects.new(name, cd); sc.collection.objects.link(cam)
    cam.location = U2B(pos)
    cam.rotation_euler = (U2B(tgt) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.filepath = os.path.join(OUT, "%s_%s.jpg" % (MODE, name))
    bpy.ops.render.render(write_still=True)
    print("[render]", sc.render.filepath)
