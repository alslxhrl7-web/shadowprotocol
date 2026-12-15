# 부두 배경 확인 렌더 (Blender 5.2, 밤 조명)
#   blender -b --factory-startup --python render_pier_bg.py -- <출력 폴더> <뷰 이름들, 쉼표> <blend ...>
# 유니티 좌표로 카메라를 놓는다. 부두 바닥(윗면 y 0, x > -60)과 물(y -1.7)을 임시로 깐다. 화물선·크레인 blend 를 같이 주면 함께 찍는다.
import bpy, sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "props_20261214", "PierCommon"))
from meshlib import U2B, flat_material

a = sys.argv[sys.argv.index("--") + 1:]
OUT, VIEWS, BLENDS = a[0], a[1].split(","), a[2:]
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


box("PV_Quay", (-60.0, -4, -48), (-20, 0.0, 52), flat_material("PV_Concrete", (0.2, 0.2, 0.19), rough=0.85))
box("PV_Water", (-200, -6, -150), (-60.0, -1.7, 200), flat_material("PV_Water", (0.01, 0.018, 0.025), rough=0.05))
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]
bg.inputs[0].default_value = (0.02, 0.03, 0.06, 1); bg.inputs[1].default_value = 0.5


def lamp(name, pos, watts, color, kind="POINT", aim=None, size=0.3, spot=None):
    d = bpy.data.lights.new(name, kind); d.energy = watts; d.color = color
    if kind == "SUN": d.angle = math.radians(3)
    else: d.shadow_soft_size = size
    if kind == "SPOT": d.spot_size = math.radians(spot or 100); d.spot_blend = 0.5
    ob = bpy.data.objects.new(name, d); sc.collection.objects.link(ob)
    ob.location = U2B(pos)
    if aim is not None: ob.rotation_euler = (U2B(aim) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()


lamp("Moon", (40, 70, -50), 0.25, (0.6, 0.72, 1.0), "SUN", aim=(0, 0, 0))
for z in (6, 20, 34, 46):
    lamp("Side%d" % z, (-61.05, 7.65, z), 700, (0.84, 0.92, 1.0), "SPOT", aim=(-61.3, 0, z), spot=115)
for (p, t) in (((-41.3, 5.5, -11.2), (-43, 0, -11.2)), ((-41.3, 5.5, 13), (-43, 0, 13)), ((-54.4, 5.5, -16.0), (-54.4, 0, -15))):
    lamp("PierLamp", p, 1800, (1.0, 0.74, 0.45), "SPOT", aim=t, spot=135)
for z in range(-40, 60, 20):
    lamp("Quay%d" % z, (-55, 9, z), 1500, (1.0, 0.72, 0.42), "SPOT", aim=(-59, 0, z), spot=130)
lamp("CraneQuay", (-51.4, 34.5, 33.5), 22000, (1.0, 0.93, 0.8), "SPOT", aim=(-51.4, 0, 29), spot=105)
for z in (-48, -15, 18, 51):
    lamp("BankGlow%d" % z, (-100, 5.4, z), 2600, (1.0, 0.7, 0.4), "SPOT", aim=(-90, 3.8, z), spot=150)
lamp("Fill", (-70, 25, -40), 6000, (0.55, 0.65, 1.0), "POINT", size=6)

CAMS = {
    # 이름: (위치, 바라보는 점, 렌즈 mm)
    "bollard_close": ((-57.5, 1.25, -13.6), (-59.2, 0.25, -16.4), 30),
    "quay_edge": ((-59.0, 1.7, -22.5), (-60.3, -0.3, -9.0), 22),
    "quay_north": ((-58.4, 1.7, 3.0), (-60.2, 0.2, 14.0), 24),
    "wall_water": ((-67.5, -0.3, -37.0), (-60.7, -0.9, -28.0), 28),
    "fender_close": ((-62.6, 0.2, -34.6), (-60.8, -0.6, -32.2), 30),
    "farbank": ((-60.4, 1.7, -30.0), (-100.0, 2.2, -12.0), 60),
    "farbank_close": ((-94.0, 2.4, -10.0), (-100.4, 2.6, 0.0), 30),
    "channel_south": ((-59.2, 1.7, -24.0), (-70.0, -2.0, -98.0), 35),
    "ending_bike": ((-52.85, 1.25, -10.1), (-57.45, 1.0, -14.3), 35),
    "top": ((-52.0, 9.0, -34.0), (-61.0, 0.0, -14.0), 28),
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
sc.view_settings.exposure = 0.6
sc.render.image_settings.file_format = "JPEG"; sc.render.image_settings.quality = 92
os.makedirs(OUT, exist_ok=True)
for name in VIEWS:
    pos, tgt, lens = CAMS[name]
    cd = bpy.data.cameras.new(name); cd.lens = lens; cd.clip_start = 0.05; cd.clip_end = 2000
    cam = bpy.data.objects.new(name, cd); sc.collection.objects.link(cam)
    cam.location = U2B(pos)
    cam.rotation_euler = (U2B(tgt) - U2B(pos)).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.filepath = os.path.join(OUT, "pier_%s.jpg" % name)
    bpy.ops.render.render(write_still=True)
    print("[render]", sc.render.filepath)
