# 2026-12-04: 팔 동작 고치기 전/후 비교 렌더. Run·Walk·CrouchWalk 를 한 줄씩:
#   [팔 앞 흔들기 앞모습, 같은 프레임 옆모습, 손이 엉덩이 지나는 프레임 앞모습, 같은 프레임 옆모습, 그 손 엉덩이 클로즈업]
# 사용: blender -b --factory-startup --python render_arms.py -- <base.blend> <clip_dir> <out.png> [shots_json]
import bpy, sys, math, numpy as np
from mathutils import Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
from check_hands import Rig, heads_now, clip_fwd

a = sys.argv[sys.argv.index('--') + 1:]
base, cdir, out = a[0], a[1], a[2]
# 클립별 (팔 앞 흔들기 프레임, 손이 엉덩이 지나는 프레임, 그 손) - 수정 전 측정에서 가장 깊이 파고든 프레임 기준
SHOTS = {"Run": (8, 14, "Right"), "Walk": (13, 25, "Left"), "CrouchWalk": (45, 22, "Right")}
if len(a) > 3:   # 2차: 촬영 프레임을 JSON 으로 받음 {"클립": [프레임A, 프레임B, "손"]}
    import json; SHOTS = {k: tuple(v) for k, v in json.loads(a[3]).items()}
rig = Rig(base); sc = rig.sc
for o in bpy.data.objects:
    if o.type == 'MESH' and o != rig.o: o.hide_render = True
    if o.type in ('LIGHT', 'CAMERA'): o.hide_render = True
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'
sh.show_shadows = True; sh.show_object_outline = True
W, H = 420, 560
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
sc.render.film_transparent = False
w = bpy.data.worlds.new("bg"); sc.world = w; w.color = (0.18, 0.19, 0.21)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
import tempfile, os
tmp = tempfile.mkdtemp()


def shot(target, frm, lens):
    cam.location = frm; cam.data.lens = lens
    cam.rotation_euler = (target - frm).to_track_quat('-Z', 'Y').to_euler()
    p = os.path.join(tmp, "t.png"); sc.render.filepath = p
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(p); px = np.array(im.pixels[:]).reshape(H, W, 4); bpy.data.images.remove(im)
    return px


rows = []
for clip, (fa, fb, side) in SHOTS.items():
    act = rig.import_clip(f"{cdir}/ghost7@{clip}.fbx"); rig.use(act)
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    fw = clip_fwd(rig, f0, f1); left = Vector((0, 0, 1)).cross(fw).normalized()
    tiles = []
    for f in (fa, fb):
        sc.frame_set(f); h = heads_now(rig.arm); c = h["Hips"].copy(); c.z = h["Hips"].z * 0.95 + 0.1
        tiles.append(shot(c, c + fw * 3.3 + Vector((0, 0, 0.2)), 60))
        tiles.append(shot(c, c + left * (3.3 if side == "Left" else -3.3) + Vector((0, 0, 0.2)), 60))
    sc.frame_set(fb); h = heads_now(rig.arm)
    t = (h[side + "Hand"] + h["Hips"]) * 0.5
    sd = left if side == "Left" else -left
    tiles.append(shot(t, t + (sd * 0.8 + fw * 0.8).normalized() * 1.7 + Vector((0, 0, 0.15)), 50))
    rows.append(np.concatenate(tiles, axis=1))
    rig.reset(); bpy.data.actions.remove(act)
img = np.concatenate(rows[::-1], axis=0)   # 이미지 좌표는 아래에서 위로
im = bpy.data.images.new("grid", img.shape[1], img.shape[0], alpha=True)
im.pixels = img.ravel().tolist(); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
print("RENDERED", out)
