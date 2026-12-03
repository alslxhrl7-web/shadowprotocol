# AI 티 정리(refine_ai_parts.py) 전후 비교 렌더: 앞·옆·뒤 전신 + 손 클로즈업 2장 + 왼팔뚝 클로즈업 2장을 한 장으로 붙인다.
# 사용: blender -b --factory-startup --python refine_render.py -- <blend> <out.png> [samples] [only=view1,view2]
# 휴지 자세(T자세) 그대로 렌더한다. 캐릭터는 -Y를 보고, 캐릭터의 왼쪽이 +X.
import bpy, sys, os, numpy as np
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--') + 1:]
blend, out = a[0], a[1]
samples = int(a[2]) if len(a) > 2 else 64
only = a[3].split("=")[1].split(",") if len(a) > 3 else None
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
LOD = int(os.environ.get("GH_LOD", "0"))
for i in range(3):
    ob = bpy.data.objects.get(f"ghost7_LOD{i}")
    if ob: ob.hide_render = (i != LOD)
# GH_TEXDIR: 다른 폴더의 텍스처로 렌더(예: 다듬기 전 백업 _backup_20261204/textures)
if os.environ.get("GH_TEXDIR"):
    for im in bpy.data.images:
        if im.filepath:
            im.filepath = os.environ["GH_TEXDIR"] + "/" + os.path.basename(bpy.path.abspath(im.filepath)); im.reload()
arm = bpy.data.objects["Armature"]
if arm.animation_data: arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
setup_render(sc, samples=samples)
# (이름, 위치, 목표, 렌즈, 해상도, 제목)
VIEWS = [
    ("front", (0, -3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
    ("side", (3.6, 0, 1.0), (0, 0, 0.93), 50, (800, 1000)),   # 캐릭터 왼쪽에서
    ("back", (0, 3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
    ("handL", (0.98, -0.42, 1.66), (0.79, -0.04, 1.45), 50, (800, 800)),
    ("handR", (-0.97, -0.46, 1.27), (-0.79, -0.04, 1.45), 50, (800, 800)),
    ("armL_front", (0.58, -0.62, 1.50), (0.56, 0.0, 1.46), 50, (800, 800)),
    ("armL_top", (0.58, -0.25, 2.05), (0.56, 0.0, 1.46), 50, (800, 800)),
    ("backgear", (0.55, 0.95, 1.85), (0.07, 0.12, 1.55), 50, (800, 800)),
    ("waist", (-0.75, -0.55, 1.20), (-0.15, -0.05, 1.12), 50, (800, 800)),
]
tiles = {}
tmp = os.path.splitext(out)[0] + "_tiles"
os.makedirs(tmp, exist_ok=True)
for name, loc, tgt, lens, res in VIEWS:
    if only and name not in only: continue
    add_camera(sc, loc, tgt, lens=lens, name="cam_" + name)
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = f"{tmp}/{name}.png"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath)
    p = np.empty(im.size[0] * im.size[1] * 4, np.float32); im.pixels.foreach_get(p)
    tiles[name] = p.reshape(im.size[1], im.size[0], 4); bpy.data.images.remove(im)
# 합치기: 위 3칸(전신 800x1000), 아래 2줄 3칸(800x800)
names = [v[0] for v in VIEWS if v[0] in tiles]
rows = [names[:3], names[3:6], names[6:9]]
W = 2400
canvas = []
for r in rows:
    if not r: continue
    hh = max(tiles[n].shape[0] for n in r)
    row = np.ones((hh, W, 4), np.float32) * 0.1
    x = 0
    for n in r:
        t = tiles[n]; row[hh - t.shape[0]:, x:x + t.shape[1]] = t; x += 800
    canvas.append(row)
C = np.concatenate(canvas[::-1], axis=0)  # Blender 픽셀은 아래→위
img = bpy.data.images.new("sheet", C.shape[1], C.shape[0], alpha=False)
img.pixels.foreach_set(np.ascontiguousarray(C).ravel())
img.filepath_raw = out; img.file_format = 'PNG'; img.save()
print("SHEET", out, C.shape)
