# 손가락 뼈 확인 렌더(작업본 + fingers.py의 자세 표 / 클립 FBX). 작업본은 저장하지 않는다.
# 사용: blender -b --factory-startup --python render_fingers.py -- poses <out.png> [samples]
#         줄 = POSES의 자세(양손에 건다), 칸 = 오른손 손등 / 손바닥 / 엄지 쪽 3/4 / 손끝 쪽 / 손바닥·엄지 쪽 3/4. grip 줄만 칼을 쥔다
#       blender -b --factory-startup --python render_fingers.py -- clips <clip_dir> <out.png> [samples] [Clip:프레임,Clip:프레임,...]
#         줄 = 클립의 프레임, 칸 = 전신 / 왼손(손등 쪽 3/4) / 오른손(손등 쪽 3/4) / 오른손(손바닥·엄지 쪽 3/4). KNIFE_ON 구간은 칼을 쥔다
#         손 화면이 몸에 가리면 다른 방향(손등, 손끝 쪽)으로 바꿔 찍는다
import bpy, sys, os, shutil, numpy as np
from mathutils import Matrix, Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
import fingers as F
from check_hands import Rig

TILE = 520
AIM = Vector((0.080, -0.012, -0.012))     # 손 확대가 보는 점(손 좌표: +X 손가락, -Y 엄지, +Z 손등)
VIEWS = dict(back=(0, 0, 0.42), palm=(0, 0, -0.42), thumb34=(0.02, -0.34, 0.24), tips=(0.42, -0.04, 0.08), palm34=(-0.03, -0.30, -0.28))
SHOTS = [("Idle1", 150), ("Idle2", 200), ("CrouchKneelIdle", 160), ("Walk", 60), ("CrouchWalk", 73), ("Run", 17), ("Run", 27), ("StandStab", 19),
         ("Roll", 8), ("Roll", 14), ("Roll", 26), ("Roll", 50), ("JumpStab", 30), ("JumpStab", 36), ("JumpStab", 39), ("JumpStab", 58), ("JumpStab", 76), ("JumpStab", 110)]
KNIFE_ON = dict(StandStab=(1, 47), JumpStab=(39, 153), **{c: (1, 999) for c in ("Attack1", "Attack2", "Attack3", "HitReact", "Block")})   # JumpStab 39 = Unity 클립 38(PropsFrame)   # 칼을 켜는 구간(refine_ai_parts.md "찌르기 소품")

a = sys.argv[sys.argv.index("--") + 1:]
mode = a[0]; clip_dir = a[1] if mode == "clips" else None; out = a[2 if mode == "clips" else 1]; rest = a[3 if mode == "clips" else 2:]
samples = int(rest[0]) if rest and rest[0].isdigit() else 48
if mode == "clips" and rest and not rest[-1].isdigit(): SHOTS = [(c, int(f)) for c, f in (x.split(":") for x in rest[-1].split(","))]

rig = Rig(WORK + "/ghost7_work.blend"); sc, arm, pb = rig.sc, rig.arm, rig.arm.pose.bones
HS = F.load_hands(rig.o); HL, HR = HS
for j in (1, 2): bpy.data.objects[f"ghost7_LOD{j}"].hide_render = True
setup_render(sc, samples=samples)
fixed = [(o, o.location.copy()) for o in sc.objects if o.type == 'LIGHT' or o.name == "ground"]
before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=EXP + "/ghost7_prop_knife.fbx")
new = [o for o in bpy.data.objects if o not in before]; socket = next(o for o in new if o.type == 'EMPTY')
for o in new:
    if o.type == 'MESH': o.data.materials[0] = rig.o.data.materials[0]; o.hide_render = "LOD0" not in o.name
knife = next(o for o in new if o.type == 'MESH' and "LOD0" in o.name)
lamp = bpy.data.objects.new("cam_light", bpy.data.lights.new("cam_light", 'AREA')); sc.collection.objects.link(lamp); lamp.data.size = 0.6

def hand_world(H):
    """손 좌표 -> 월드(지금 자세의 손 뼈를 따라간다)"""
    b = H.side + "Hand"; return arm.matrix_world @ pb[b].matrix @ arm.data.bones[b].matrix_local.inverted() @ H.X @ H.M0
def shoot(tiles, tmp, cam, tgt, lens, light):
    hip = arm.matrix_world @ pb["Hips"].head
    for o, l0 in fixed: o.location = l0 + Vector((hip.x, hip.y, min(hip.z - 0.9, 0.0) if o.name == "ground" else hip.z - 1.0))   # 조명·바닥이 캐릭터를 따라간다
    c = add_camera(sc, cam, tgt, lens=lens, name=f"cam{len(tiles)}")
    lamp.location = cam; lamp.rotation_euler = c.rotation_euler; lamp.data.energy = light
    sc.render.resolution_x = sc.render.resolution_y = TILE; sc.render.filepath = f"{tmp}/{len(tiles)}.png"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath); p = np.empty(TILE * TILE * 4, np.float32); im.pixels.foreach_get(p)
    tiles.append(p.reshape(TILE, TILE, 4)); bpy.data.images.remove(im)
def shoot_hand(tiles, tmp, H, views, lens=75):
    """views 가운데 몸에 가리지 않는 첫 화면으로 찍는다(손 밖 12cm부터 카메라까지 막힌 것이 없는 화면)"""
    M = hand_world(H); dg = bpy.context.evaluated_depsgraph_get(); tgt = M @ AIM
    def clear(v): d = (M @ (AIM + Vector(VIEWS[v])) - tgt); n = d.normalized(); return not sc.ray_cast(dg, tgt + n * 0.12, n, distance=d.length - 0.12)[0]
    v = next((v for v in views if clear(v)), views[0]); shoot(tiles, tmp, M @ (AIM + Vector(VIEWS[v])), tgt, lens, 12)
def sheet(tiles, cols, path):
    rows = [np.concatenate(tiles[r:r + cols], axis=1) for r in range(0, len(tiles), cols)]
    px = np.concatenate(rows[::-1], axis=0)                                    # Blender 픽셀은 아래 -> 위
    img = bpy.data.images.new("sheet", px.shape[1], px.shape[0], alpha=False); img.pixels.foreach_set(np.ascontiguousarray(px).ravel())
    img.filepath_raw = path; img.file_format = 'PNG'; img.save(); print("SHEET", path, px.shape)
def place_knife(on):
    socket.matrix_world = arm.matrix_world @ pb["RightHand"].matrix; knife.hide_render = not on; bpy.context.view_layer.update()

tmp = os.path.splitext(out)[0] + "_tiles"; os.makedirs(tmp, exist_ok=True); tiles = []
if mode == "poses":
    rig.reset(); sc.frame_set(1)
    for name in F.POSES:
        for H in HS:
            for n, q in F.pose_quats(F.vec(name), H).items(): pb[n].rotation_quaternion = q
        bpy.context.view_layer.update(); place_knife(name == "grip")
        for v in VIEWS: shoot_hand(tiles, tmp, HR, [v])
    sheet(tiles, len(VIEWS), out)
else:
    acts = {}
    for clip, f in SHOTS:
        if clip not in acts: acts[clip] = rig.import_clip(f"{clip_dir}/ghost7@{clip}.fbx")
        rig.use(acts[clip]); sc.frame_set(f); bpy.context.view_layer.update()
        on = clip in KNIFE_ON and KNIFE_ON[clip][0] <= f <= KNIFE_ON[clip][1]; place_knife(on)
        mw = arm.matrix_world; hip = mw @ pb["Hips"].head; mid = (hip + mw @ pb["Head"].head) / 2
        left = (mw @ pb["LeftUpLeg"].head) - (mw @ pb["RightUpLeg"].head); left.z = 0; left.normalize(); back = Vector((0, 0, 1)).cross(left)
        shoot(tiles, tmp, mid - left * 1.5 - back * 2.6 + Vector((0, 0, 0.5)), mid, 50, 0)
        shoot_hand(tiles, tmp, HL, ("thumb34", "back", "tips")); shoot_hand(tiles, tmp, HR, ("thumb34", "back", "tips")); shoot_hand(tiles, tmp, HR, ("palm34", "palm", "tips", "back"))
    sheet(tiles, 4, out)
shutil.rmtree(tmp, ignore_errors=True)
