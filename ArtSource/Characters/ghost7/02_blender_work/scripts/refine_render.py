# AI 티 정리(refine_ai_parts.py) 전후 비교 렌더. 화면 묶음 여러 장을 3칸씩 줄지어 한 장으로 붙인다.
# 사용: blender -b --factory-startup --python refine_render.py -- <blend> <out.png> [samples] [only=view1,view2]
# 환경 변수: GH_SET=1|2|pose (화면 묶음, 기본 1), GH_LOD=0|1|2, GH_TEXDIR=<텍스처 폴더>(다른 텍스처로 렌더)
# 휴지 자세(T자세) 묶음은 캐릭터가 -Y를 보고 왼쪽이 +X. pose 묶음은 05_final_export/ghost7@<클립>.fbx에서 동작을 읽어
# 해당 프레임 자세를 걸고, 카메라는 그 순간 골반 위치·몸 방향(왼쪽 허벅지 - 오른쪽 허벅지)을 기준으로 놓는다.
import bpy, sys, os, math, numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--') + 1:]
blend, out = a[0], a[1]
samples = int(a[2]) if len(a) > 2 else 64
only = a[3].split("=")[1].split(",") if len(a) > 3 else None
SET = os.environ.get("GH_SET", "1")
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
LOD = int(os.environ.get("GH_LOD", "0"))
for i in range(3):
    ob = bpy.data.objects.get(f"ghost7_LOD{i}")
    if ob: ob.hide_render = (i != LOD)
if os.environ.get("GH_TEXDIR"):
    for im in bpy.data.images:
        if im.filepath:
            im.filepath = os.environ["GH_TEXDIR"] + "/" + os.path.basename(bpy.path.abspath(im.filepath)); im.reload()
arm = bpy.data.objects["Armature"]
def reset_pose():
    if arm.animation_data: arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
reset_pose()
setup_render(sc, samples=samples)
# (이름, 위치, 목표, 렌즈, 해상도)
SETS = {
    "1": [
        ("front", (0, -3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("side", (3.6, 0, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("back", (0, 3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("handL", (0.98, -0.42, 1.66), (0.79, -0.04, 1.45), 50, (800, 800)),
        ("handR", (-0.97, -0.46, 1.27), (-0.79, -0.04, 1.45), 50, (800, 800)),
        ("armL_front", (0.58, -0.62, 1.50), (0.56, 0.0, 1.46), 50, (800, 800)),
        ("armL_top", (0.58, -0.25, 2.05), (0.56, 0.0, 1.46), 50, (800, 800)),
        ("backgear", (0.55, 0.95, 1.85), (0.07, 0.12, 1.55), 50, (800, 800)),
        ("waist", (-0.75, -0.55, 1.20), (-0.15, -0.05, 1.12), 50, (800, 800)),
    ],
    "2": [
        ("front", (0, -3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("side", (3.6, 0, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("back", (0, 3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("chest", (0.25, -1.25, 1.42), (0.0, 0.0, 1.38), 50, (800, 800)),
        ("neck_front", (0.18, -0.75, 1.66), (0.0, 0.0, 1.55), 50, (800, 800)),
        ("neck_back", (-0.25, 0.85, 1.75), (0.0, 0.05, 1.55), 50, (800, 800)),
        ("arm_R", (-0.45, -0.95, 1.62), (-0.40, 0.0, 1.47), 50, (800, 800)),
        ("backgear", (0.55, 0.95, 1.85), (0.07, 0.12, 1.55), 50, (800, 800)),
        ("waist", (-0.75, -0.55, 1.20), (-0.15, -0.05, 1.12), 50, (800, 800)),
    ],
    # 3차: 비스듬한 빛 가슴(주름 확인), 부품(팩·포드·손)을 숨긴 등·엉덩이 옆모습(막 곡면 확인)
    "3": [
        ("front", (0, -3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("side", (3.6, 0, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("back", (0, 3.6, 1.0), (0, 0, 0.93), 50, (800, 1000)),
        ("chest_graze", (0.15, -1.0, 1.42), (0.0, 0.0, 1.36), 50, (800, 800)),
        ("back_graze", (-0.15, 1.0, 1.45), (0.0, 0.0, 1.42), 50, (800, 800)),
        ("arm_graze", (-0.40, -0.80, 1.62), (-0.38, 0.0, 1.47), 50, (800, 800)),
        ("back_side_noparts", (0.95, 0.55, 1.55), (0.08, 0.10, 1.50), 50, (800, 800)),
        ("back_34_noparts", (0.45, 1.0, 1.75), (0.08, 0.10, 1.50), 50, (800, 800)),
        ("hip_side_noparts", (-0.95, -0.25, 1.18), (-0.14, -0.06, 1.12), 50, (800, 800)),
    ],
    # 자세: (이름, 카메라 오프셋(몸 기준: x=왼쪽, y=뒤, z=위), 목표 높이 오프셋, 렌즈, 해상도, (클립, 구간 비율))
    "pose": [
        ("run_back", (1.1, 1.8, 0.4), 0.2, 45, (800, 800), ("Run", 0.45)),
        ("crouchwalk_back", (1.1, 1.8, 0.4), 0.0, 45, (800, 800), ("CrouchWalk", 0.35)),
        ("kneel_side", (-1.9, 0.4, 0.2), -0.1, 45, (800, 800), ("CrouchKneelIdle", 0.5)),
        ("kneel_back", (1.0, 1.8, 0.5), -0.1, 45, (800, 800), ("CrouchKneelIdle", 0.5)),
        ("jumpstab_a", (1.3, 1.7, 0.5), 0.2, 45, (800, 800), ("JumpStab", 0.30)),
        ("jumpstab_b", (-1.3, 1.7, 0.5), 0.2, 45, (800, 800), ("JumpStab", 0.55)),
        ("standstab", (-1.3, -1.8, 0.4), 0.2, 45, (800, 800), ("StandStab", 0.45)),
        ("jumpstab_c", (1.6, -0.6, 0.4), 0.1, 45, (800, 800), ("JumpStab", 0.80)),
        ("crouchwalk_front", (-1.0, -1.9, 0.4), 0.0, 45, (800, 800), ("CrouchWalk", 0.6)),
    ],
}
VIEWS = SETS[SET]
ACT = {}
def clip_action(clip):
    if clip in ACT: return ACT[clip]
    before = set(bpy.data.objects); acts0 = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=f"{EXP}/ghost7@{clip}.fbx")
    new = [o for o in bpy.data.objects if o not in before]
    act = [x for x in bpy.data.actions if x not in acts0][0]
    act.use_fake_user = True
    for o in new:
        d = o.data; bpy.data.objects.remove(o)
        if d is not None and d.users == 0:
            (bpy.data.meshes if isinstance(d, bpy.types.Mesh) else bpy.data.armatures).remove(d)
    ACT[clip] = act
    return act
tiles = {}
tmp = os.path.splitext(out)[0] + "_tiles"
os.makedirs(tmp, exist_ok=True)
for v in VIEWS:
    name = v[0]
    if only and name not in only: continue
    if SET == "pose":
        _, off, tz, lens, res, (clip, frac) = v
        act = clip_action(clip)
        reset_pose(); arm.animation_data_create()
        arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
        f0, f1 = act.frame_range
        sc.frame_set(int(round(f0 + (f1 - f0) * frac)))
        mw = arm.matrix_world
        hip = mw @ arm.pose.bones["Hips"].head
        left = (mw @ arm.pose.bones["LeftUpLeg"].head) - (mw @ arm.pose.bones["RightUpLeg"].head); left.z = 0; left.normalize()
        back = Vector((0, 0, 1)).cross(left)   # 몸 기준 뒤(+Y in rest: left=+X -> up x left = +Y)
        loc = hip + left * off[0] + back * off[1] + Vector((0, 0, off[2]))
        tgt = hip + Vector((0, 0, tz))
        add_camera(sc, loc, tgt, lens=lens, name="cam_" + name)
    else:
        _, loc, tgt, lens, res = v
        reset_pose(); sc.frame_set(1)
        add_camera(sc, loc, tgt, lens=lens, name="cam_" + name)
        graze = name.endswith("_graze")
        for ob in sc.objects:   # 비스듬한 빛: 기본 조명을 0.3배로 줄이고 카메라 옆에서 표면을 훑는 빛 하나
            if ob.type == 'LIGHT':
                if ob.name.startswith("graze"):
                    ob.data.energy = 260.0 if graze else 0.0
                else:
                    if "e0" not in ob: ob["e0"] = ob.data.energy
                    ob.data.energy = ob["e0"] * (0.3 if graze else 1.0)
        if graze:
            gl = bpy.data.objects.get("graze_light")
            if gl is None:
                Ld = bpy.data.lights.new("graze_light", 'AREA'); Ld.size = 0.25
                gl = bpy.data.objects.new("graze_light", Ld); sc.collection.objects.link(gl); gl["e0"] = 260.0
            gl.data.energy = 260.0
            t = Vector(tgt); cdir = (Vector(loc) - t).normalized(); sidev = cdir.cross(Vector((0, 0, 1))).normalized()
            gl.location = t + sidev * 0.9 + Vector((0, 0, 0.45)) + cdir * 0.15
            gl.rotation_euler = (t - gl.location).to_track_quat('-Z', 'Y').to_euler()
        if name.endswith("_noparts") and not bpy.data.objects.get("_parts_hidden"):
            # 부품 = 몸과 떨어진 작은 덩어리 중 한 뼈(Spine2/Hips/손)에 100% 붙은 것(1·2차 작업본에도 그대로 통함)
            import bmesh as _bm
            for i in range(3):
                ob = bpy.data.objects.get(f"ghost7_LOD{i}")
                if not ob: continue
                gi = {g.index: g.name for g in ob.vertex_groups}
                b_ = _bm.new(); b_.from_mesh(ob.data); b_.verts.ensure_lookup_table(); dl_ = b_.verts.layers.deform.active
                seen = set(); kill = []
                for v0 in b_.verts:
                    if v0.index in seen: continue
                    comp = [v0]; seen.add(v0.index); st = [v0]
                    while st:
                        x = st.pop()
                        for e in x.link_edges:
                            y = e.other_vert(x)
                            if y.index not in seen: seen.add(y.index); comp.append(y); st.append(y)
                    if len(comp) < 4000 and all(len(v[dl_]) == 1 and gi[list(v[dl_].keys())[0]] in ("Spine2", "Hips", "LeftHand", "RightHand")
                                                 and abs(list(v[dl_].values())[0] - 1) < 1e-4 for v in comp):
                        kill += comp
                _bm.ops.delete(b_, geom=kill, context='VERTS'); b_.to_mesh(ob.data); b_.free()
            bpy.data.objects.new("_parts_hidden", None)
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = f"{tmp}/{name}.png"
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath)
    p = np.empty(im.size[0] * im.size[1] * 4, np.float32); im.pixels.foreach_get(p)
    tiles[name] = p.reshape(im.size[1], im.size[0], 4); bpy.data.images.remove(im)
# 3칸씩 줄
names = [v[0] for v in VIEWS if v[0] in tiles]
rows = [names[i:i + 3] for i in range(0, len(names), 3)]
W = 2400
canvas = []
for r in rows:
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
import shutil; shutil.rmtree(tmp, ignore_errors=True)
print("SHEET", out, C.shape)
