# GHOST-7 등 뒤 암살 "StandStab" 10차(2026-12-27) — Blender 5.2 헤드리스
# 사용: blender -b --factory-startup --python make_stand_stab10.py -- <지금 StandStab fbx(최종 리그)> <출력 fbx>
# 사용자 지시 "암살 할때 검하고 모션둘다 별로였으니까": 꼿꼿이 선 채 팔만 뻗던 동작을
#   다가붙기 → 왼손으로 입 · 목 감싸 당기기(몸을 낮추며 허리를 오른쪽으로 감음) → 허리 · 어깨를 왼쪽으로 돌려 깊이 찌르기
#   → 찌른 채 멈춤 → 손목을 비틀어 빼기 → 쓰러지는 몸을 따라 무릎을 깊이 굽혀 받쳐 눕히기 → 일어서며 앞발을 되돌림
# 으로 다시 잡는다. 30fps 69프레임, 찌름 18, 비틀어 뺌 34, 나감(애니메이터 exit) 54 — 54/69 = 36/46(옛 클립 exitTime 그대로라 컨트롤러를 다시 만들 필요 없음).
# 좌표: 최종 리그(키 1.80m) 아마추어 공간, -Y가 앞, +X가 왼쪽, Z 위. 2관절 IK는 make_stand_stab.py 방식 그대로(관절 위치 기준으로 직접 풂).
# 게임에서 찌르는 동안(18 전후)은 팔 IK(CharacterProceduralPose.Combat)가 칼 쥔 손 · 앞손을 맡고 상체 기울기를 12°로 묶는다
# → 이 클립이 맡는 것은 다리(무릎 굽힘 · 디딤) · 골반 높이와 이동 · 허리 비틂(기울기 묶음과 상관없음) · 머리, 그리고 IK 밖 구간의 팔이다.
import bpy, sys, os, math
from mathutils import Euler, Vector, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
FPS, END = 30, 69

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
scn = bpy.context.scene
scn.render.fps = FPS
old = arm.animation_data.action
pbs = arm.pose.bones
bones = arm.data.bones
FINGER = ("Thumb", "Index", "Middle", "Ring", "Pinky", "Little")
# 손가락: 옛 클립 찌르는 프레임(13, 가져오면 14)의 칼 쥔 모양을 그대로 둔다(게임에서는 손 장치가 다시 맡는다)
scn.frame_set(14)
finger_rot = {pb.name: pb.rotation_quaternion.copy() for pb in pbs if any(k in pb.name for k in FINGER)}
for pb in pbs: pb.rotation_mode = 'QUATERNION'

arm.animation_data.action = None
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
act = bpy.data.actions.new("StandStab")
arm.animation_data.action = act
scn.frame_start, scn.frame_end = 0, END
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='POSE')

def reset_pose():
    for pb in pbs:
        pb.rotation_quaternion = finger_rot.get(pb.name, Quaternion())
        pb.location = (0, 0, 0); pb.scale = (1, 1, 1)

GROUND = 0.137  # 발목 높이(쉼 자세)
# ---------------- 키 자세 ----------------
# root = 골반 이동(m), hips = 골반 회전(도: X 앞으로 숙임, Y 옆(−는 머리가 오른쪽), Z 비틂(+는 왼쪽으로 돌아 오른 어깨가 앞으로))
# spine = 골반 위 척추 전체 회전, head = 가슴 위 머리 회전. lhand/rhand = 손목, lfoot/rfoot = 발목, rheel = 오른 뒤꿈치 듦(도), twist = 칼 쥔 손목 비틂(도)
R_FOOT = (-0.17, 0.12, GROUND)
L_FOOT0 = (0.17, -0.02, GROUND)
L_FOOT1 = (0.16, -0.25, GROUND)  # 경비 뒤꿈치(중심 0.68m 앞 − 약 0.12)와 겹치지 않게
K = {
    # 준비(웅크린 걸음에서 이어받음): 무릎을 굽힌 채 낮게
    0:  dict(root=(0, 0.00, -0.10), hips=(6, 0, 0), spine=(10, 0, 0), head=(-12, 0, 0),
             lhand=(0.24, -0.12, 0.95), rhand=(-0.27, 0.05, 0.93), lfoot=L_FOOT0),
    # 다가붙기: 오른발에 무게, 왼발을 들어 내딛기 시작, 앞손이 경비 머리 쪽으로 올라감(칼은 이때 허리 뒤에서 뽑힘 — 절차 코드)
    6:  dict(root=(0, -0.04, -0.12), hips=(6, 0, 4), spine=(10, 0, 4), head=(-12, 0, -6),
             lhand=(0.18, -0.38, 1.30), rhand=(-0.24, 0.12, 0.98), lfoot=(0.165, -0.12, GROUND + 0.055)),
    # 왼발 디딤: 몸이 들어가며 낮아지고, 앞손이 입 · 턱을 덮는다
    11: dict(root=(0, -0.11, -0.17), hips=(8, -2, -4), spine=(6, -4, -10), head=(-8, 0, 10),
             lhand=(0.07, -0.55, 1.42), rhand=(-0.25, 0.10, 0.97), lfoot=L_FOOT1),
    # 당기기 + 감기: 앞손으로 경비를 뒤로 당기며 골반이 더 내려앉고, 허리 · 어깨를 오른쪽으로 감아 칼 쥔 손을 허리 뒤로
    15: dict(root=(0, -0.09, -0.21), hips=(6, -2, -10), spine=(2, -6, -20), head=(-4, 0, 20),
             lhand=(0.05, -0.45, 1.40), rhand=(-0.25, 0.08, 0.95), lfoot=L_FOOT1),
    # 찌름(18): 뒤 다리로 밀어 골반이 앞 · 아래로, 허리 · 어깨를 왼쪽으로 돌려 오른 어깨째 깊이 넣는다(무게는 앞발)
    18: dict(root=(0, -0.16, -0.24), hips=(10, -2, 8), spine=(6, -6, 16), head=(-12, 0, -14),
             lhand=(0.05, -0.47, 1.38), rhand=(-0.28, -0.24, 1.00), lfoot=L_FOOT1),
    # 찌른 채 한 번 더 밀어 넣고 멈춤
    22: dict(root=(0, -0.17, -0.25), hips=(11, -2, 10), spine=(7, -6, 18), head=(-13, 0, -16),
             lhand=(0.05, -0.47, 1.37), rhand=(-0.28, -0.26, 1.00), lfoot=L_FOOT1),
    30: dict(root=(0, -0.165, -0.245), hips=(10, -2, 9), spine=(6, -5, 16), head=(-12, 0, -14),
             lhand=(0.05, -0.47, 1.36), rhand=(-0.28, -0.25, 1.00), lfoot=L_FOOT1),
    # 비틀어 빼기: 손목을 돌리며 어깨를 되감아 칼을 몸 쪽으로 뽑는다
    35: dict(root=(0, -0.15, -0.24), hips=(9, -1, 2), spine=(5, -4, 2), head=(-10, 0, -4),
             lhand=(0.06, -0.48, 1.30), rhand=(-0.31, -0.06, 1.02), lfoot=L_FOOT1, twist=60),
    40: dict(root=(0, -0.17, -0.29), hips=(12, 0, 2), spine=(8, -2, 3), head=(-12, 0, -2),
             lhand=(0.07, -0.48, 1.15), rhand=(-0.33, -0.08, 0.90), lfoot=L_FOOT1, twist=60,
             rfoot=(-0.17, 0.12, GROUND + 0.02), rheel=10),
    # 받쳐 눕히기: 무너지는 몸을 따라 무릎을 깊이 굽히고 상체를 숙인다(뒤 뒤꿈치가 들림). 칼은 몸 바깥 아래로
    46: dict(root=(0, -0.20, -0.36), hips=(18, 0, 4), spine=(14, 0, 6), head=(-16, 0, -4),
             lhand=(0.08, -0.48, 0.95), rhand=(-0.34, -0.15, 0.72), lfoot=L_FOOT1, twist=15,
             rfoot=(-0.17, 0.12, GROUND + 0.045), rheel=22),
    50: dict(root=(0, -0.20, -0.365), hips=(18, 0, 4), spine=(14, 0, 6), head=(-17, 0, -4),
             lhand=(0.09, -0.47, 0.92), rhand=(-0.34, -0.14, 0.72), lfoot=L_FOOT1, twist=10,
             rfoot=(-0.17, 0.12, GROUND + 0.045), rheel=22),
    # 일어서며 앞발을 되돌림(54에서 이동 동작으로 0.3초 섞여 나간다)
    54: dict(root=(0, -0.16, -0.29), hips=(12, 0, 2), spine=(10, 0, 2), head=(-12, 0, 0),
             lhand=(0.14, -0.35, 0.95), rhand=(-0.32, 0.00, 0.80), lfoot=(0.16, -0.20, GROUND + 0.03),
             rfoot=(-0.17, 0.12, GROUND + 0.02), rheel=10),
    58: dict(root=(0, -0.10, -0.20), hips=(8, 0, 0), spine=(10, 0, 0), head=(-12, 0, 0),
             lhand=(0.20, -0.22, 0.95), rhand=(-0.29, 0.03, 0.88), lfoot=(0.165, -0.12, GROUND + 0.05)),
    62: dict(root=(0, -0.05, -0.12), hips=(6, 0, 0), spine=(10, 0, 0), head=(-12, 0, 0),
             lhand=(0.23, -0.14, 0.95), rhand=(-0.27, 0.05, 0.92), lfoot=(0.17, -0.04, GROUND)),
    69: dict(root=(0, -0.03, -0.10), hips=(6, 0, 0), spine=(10, 0, 0), head=(-12, 0, 0),
             lhand=(0.24, -0.12, 0.95), rhand=(-0.27, 0.05, 0.93), lfoot=(0.17, -0.04, GROUND)),
}
POLE = {"lhand": Vector((0.6, 0.5, -0.6)), "rhand": Vector((-0.5, 0.45, -0.75)),  # 칼 쥔 팔꿈치는 뒤보다 아래로(감을 때 팔꿈치가 높이 들리지 않게)
        "lfoot": Vector((0.1, -1, 0)), "rfoot": Vector((-0.05, -1, 0))}
LIMB = {"lhand": ("LeftArm", "LeftForeArm", "LeftHand"), "rhand": ("RightArm", "RightForeArm", "RightHand"),
        "lfoot": ("LeftUpLeg", "LeftLeg", "LeftFoot"), "rfoot": ("RightUpLeg", "RightLeg", "RightFoot")}

def rest_head(n): return bones[n].head_local.copy()
delta = {}
root_off = Vector()

def apply(name, D):
    pb = pbs[name]
    Dp = delta.get(pb.parent.name, Quaternion()) if pb.parent else Quaternion()
    M = pb.bone.matrix_local.to_quaternion()
    pb.rotation_quaternion = M.inverted() @ Dp.inverted() @ D @ M
    delta[name] = D

def E(deg): return Euler([math.radians(d) for d in deg], 'XYZ').to_quaternion()

def posed(name):
    chain = []; b = bones[name]
    while b: chain.append(b); b = b.parent
    chain.reverse(); p = None
    for i, bb in enumerate(chain):
        if i == 0: p = bb.head_local.copy() + (root_off if bb.name == "Root" else Vector())
        else:
            par = chain[i - 1]
            p = p + delta.get(par.name, Quaternion()) @ (bb.head_local - par.head_local)
    return p

def two_bone(k, target, D_parent):
    up, lo, end = LIMB[k]
    a = posed(up)
    a0, b0, e0 = rest_head(up), rest_head(lo), rest_head(end)
    L1, L2 = (b0 - a0).length, (e0 - b0).length
    t = Vector(target); d = t - a
    reach = d.length
    dist = min(max(reach, abs(L1 - L2) + 1e-4), L1 + L2 - 1e-4)
    dn = d.normalized()
    ang = math.acos(max(-1, min(1, (L1 * L1 + dist * dist - L2 * L2) / (2 * L1 * dist))))
    pole = POLE[k] - dn * POLE[k].dot(dn)
    if pole.length < 1e-5: pole = Vector((0, -1, 0))
    pole.normalize()
    b = a + (dn * math.cos(ang) + pole * math.sin(ang)) * L1
    e = a + dn * dist
    D_up = (D_parent @ (b0 - a0)).rotation_difference(b - a) @ D_parent
    apply(up, D_up)
    D_lo = (D_up @ (e0 - b0)).rotation_difference(e - b) @ D_up
    apply(lo, D_lo)
    return D_lo, reach / (L1 + L2), (e - b).normalized()

report = []
for f, P in sorted(K.items()):
    reset_pose(); delta.clear()
    root_off = Vector(P["root"])
    rb = pbs["Root"]
    rb.location = rb.bone.matrix_local.to_3x3().inverted() @ root_off
    H, S, Hd = Vector(P["hips"]), Vector(P["spine"]), Vector(P["head"])
    apply("Root", Quaternion())
    apply("Hips", E(H))
    apply("Spine", E(H + S * 0.35))
    apply("Spine1", E(H + S * 0.7))
    chestQ = E(H + S)
    apply("Spine2", chestQ)
    apply("Neck", E(H + S + Hd * 0.5))
    apply("Head", E(H + S + Hd))
    apply("LeftShoulder", chestQ); apply("RightShoulder", chestQ)
    hipsQ = delta["Hips"]
    Dl, rl, _ = two_bone("lhand", P["lhand"], chestQ)
    Dr, rr, fdir = two_bone("rhand", P["rhand"], chestQ)
    apply("LeftHand", Dl)
    tw = P.get("twist", 0.0)
    # 칼 쥔 손: 손목을 살짝 세우고(옛 클립과 같은 −15°), 빼는 동안 아래팔 축으로 비튼다
    apply("RightHand", Quaternion(fdir, math.radians(-tw)) @ E((0, -15, 0)) @ Dr)
    _, rlf, _ = two_bone("lfoot", P["lfoot"], hipsQ)
    _, rrf, _ = two_bone("rfoot", P.get("rfoot", R_FOOT), hipsQ)
    # 발은 바닥과 평행(몸 비틂만 조금). 깊이 앉을 때 뒤 발은 뒤꿈치를 든다
    apply("LeftFoot", E((0, 0, H.z * 0.3)))
    apply("RightFoot", E((P.get("rheel", 0.0), 0, H.z * 0.3)))
    apply("LeftToeBase", E((0, 0, H.z * 0.3))); apply("RightToeBase", E((0, 0, H.z * 0.3)))
    for pb in pbs: pb.keyframe_insert("rotation_quaternion", frame=f)
    rb.keyframe_insert("location", frame=f)
    report.append(f"KEY f{f} 팔닿음 왼{rl:.2f} 오{rr:.2f} 다리 왼{rlf:.2f} 오{rrf:.2f}")
# 키 사이: 부드럽게(베지어 자동), 멈춤 구간은 그대로 잡힌다
for fc in act.fcurves if hasattr(act, "fcurves") else []:
    for kp in fc.keyframe_points: kp.interpolation = 'BEZIER'; kp.handle_left_type = kp.handle_right_type = 'AUTO_CLAMPED'
bpy.ops.object.mode_set(mode='OBJECT')
for r in report: print(r)
for f in (0, 11, 15, 18, 30, 35, 46, 54, 62, 69):
    scn.frame_set(f)
    g = lambda n: tuple(round(v, 3) for v in (arm.matrix_world @ arm.pose.bones[n].head))
    print(f"POS f{f} 골반={g('Hips')} 오른손목={g('RightHand')} 왼손목={g('LeftHand')} 머리={g('Head')} 왼발={g('LeftFoot')} 오른발={g('RightFoot')}")

bpy.ops.object.select_all(action='DESELECT')
for o in bpy.data.objects:
    if o.type in ('ARMATURE', 'MESH'): o.select_set(True)
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'ARMATURE', 'MESH'},
                         add_leaf_bones=False, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_anim=True,
                         bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                         bake_anim_simplify_factor=0.0)
print("EXPORTED", OUT)
