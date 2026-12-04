# 2026-12-04 3차: 웅크린 클립 팔 자세 렌더(Workbench). 한 줄 = 한 자세, 칸 = 앞 / 왼쪽 옆 / 오른쪽 옆 / 앞 3/4 / 뒤 위 3/4(게임 3인칭 카메라 비슷).
# 사용: blender -b --factory-startup --python render_arms3.py -- <base.blend> <clip_dir> <out.png> [shots_json]
#   shots: [["CrouchWalk", 63], ["CrouchKneelIdle", 100], ["MIX", 73, 100]]  (MIX = CrouchWalk 프레임 + CrouchKneelIdle 프레임 50% 섞음)
import bpy, sys, os, json, tempfile, numpy as np
from mathutils import Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from check_hands import Rig, heads_now, body_fwd
from check_blend import grab, apply_mix
a = sys.argv[sys.argv.index('--') + 1:]
base, cdir, out = a[0], a[1], a[2]
SHOTS = [["CrouchWalk", 63], ["CrouchWalk", 73], ["CrouchWalk", 84], ["CrouchKneelIdle", 100], ["MIX", 73, 100]]
if len(a) > 3: SHOTS = json.loads(a[3])
rig = Rig(base); sc = rig.sc
for o in bpy.data.objects:
    if o.type == 'MESH' and o != rig.o: o.hide_render = True
    if o.type in ('LIGHT', 'CAMERA'): o.hide_render = True
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'; sh.show_shadows = True; sh.show_object_outline = True
W, H = 400, 480
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
w = bpy.data.worlds.new("bg"); sc.world = w; w.color = (0.18, 0.19, 0.21)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
tmp = tempfile.mkdtemp()


def shot(target, frm, lens):
    cam.location = frm; cam.data.lens = lens
    cam.rotation_euler = (target - frm).to_track_quat('-Z', 'Y').to_euler()
    p = os.path.join(tmp, "t.png"); sc.render.filepath = p
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(p); px = np.array(im.pixels[:]).reshape(H, W, 4); bpy.data.images.remove(im)
    return px


acts = {c: rig.import_clip(f"{cdir}/ghost7@{c}.fbx") for c in ("CrouchWalk", "CrouchKneelIdle")}
rows = []
for s in SHOTS:
    if s[0] == "MIX":
        pa = grab(rig, acts["CrouchWalk"], [s[1]])[s[1]]; pb = grab(rig, acts["CrouchKneelIdle"], [s[2]])[s[2]]
        apply_mix(rig, pa, pb, 0.5)
    else:
        rig.use(acts[s[0]]); sc.frame_set(s[1])
    h = heads_now(rig.arm); fw = body_fwd(h); left = Vector((0, 0, 1)).cross(fw).normalized(); up = Vector((0, 0, 1))
    c = (h["Hips"] + h["Head"]) * 0.5; c.z -= 0.08
    D = 3.0
    tiles = [shot(c, c + fw * D + up * 0.15, 62), shot(c, c + left * D + up * 0.15, 62), shot(c, c - left * D + up * 0.15, 62),
             shot(c, c + (fw + left * 0.75).normalized() * D + up * 0.5, 62), shot(c, c + (-fw + left * 0.45).normalized() * D + up * 1.3, 62)]
    rows.append(np.concatenate(tiles, axis=1))
img = np.concatenate(rows[::-1], axis=0)
im = bpy.data.images.new("grid", img.shape[1], img.shape[0], alpha=True)
im.pixels = img.ravel().tolist(); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
print("RENDERED", out)
