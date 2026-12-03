# GHOST-7 "서서 찌르기"(등 뒤 암살) 동작 제작 — Blender 5.2 헤드리스
# 사용: blender -b --factory-startup --python make_stand_stab.py -- <리그 fbx> <출력 fbx> [렌더 폴더]
# 리그: VARCO 원본(키 약 0.9, 정면 -Y, Z 위). FBX로 들여온 뼈는 끝점(tail)이 자식 관절을 가리키지 않아
# Blender IK를 쓸 수 없다 → 관절 위치 기준 2관절 IK를 직접 풀어, 모든 뼈에 회전 키를 넣는다(제약·굽기 없음).
import bpy, sys, os, math
from mathutils import Euler, Vector, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
RENDER = argv[2] if len(argv) > 2 else None
FPS, END = 30, 46

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
mesh = next(o for o in bpy.data.objects if o.type == 'MESH')
scn = bpy.context.scene
scn.render.fps = FPS
scn.frame_start, scn.frame_end = 0, END

arm.animation_data.action = None
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
act = bpy.data.actions.new("StandStab")
arm.animation_data.action = act
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='POSE')
pbs = arm.pose.bones
bones = arm.data.bones

def rest_head(n): return bones[n].head_local.copy()
def reset_pose():
    for pb in pbs:
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = Quaternion()
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
reset_pose()

# ---------------- 키 포즈 ----------------
# root: 골반 이동(아마추어 공간, -y가 앞). spine/chest/head: 아마추어 공간 회전(도, X+ 앞으로 숙임, Z+ 왼쪽으로 비틂)
# lhand/rhand: 손목 위치, lfoot/rfoot: 발목 위치(아마추어 공간). 경비 중심은 y=-0.37(원본 단위, 게임 0.74m) 앞, 등 표면 -0.30.
H = {
    0:  dict(root=(0, 0.000, -0.035), spine=(12, 0, 0), chest=(4, 0, 0), head=(-10, 0, 0),
             lhand=(0.19, -0.10, 0.52), rhand=(-0.12, -0.04, 0.50),
             lfoot=(0.155, -0.04, 0.076), rfoot=(-0.056, 0.03, 0.076)),
    8:  dict(root=(0, -0.055, -0.052), spine=(20, 0, 8), chest=(8, 0, 12), head=(-16, 0, -6),
             lhand=(0.06, -0.33, 0.78), rhand=(-0.16, 0.03, 0.62),
             lfoot=(0.140, -0.15, 0.076), rfoot=(-0.056, 0.03, 0.076)),
    13: dict(root=(0, -0.080, -0.062), spine=(26, 0, -6), chest=(12, 0, -14), head=(-22, 0, 6),
             lhand=(0.04, -0.36, 0.74), rhand=(0.00, -0.31, 0.61),
             lfoot=(0.140, -0.15, 0.076), rfoot=(-0.050, 0.00, 0.076)),
    22: dict(root=(0, -0.085, -0.068), spine=(28, 0, -7), chest=(13, 0, -15), head=(-23, 0, 6),
             lhand=(0.04, -0.35, 0.72), rhand=(0.005, -0.33, 0.59),
             lfoot=(0.140, -0.15, 0.076), rfoot=(-0.050, 0.00, 0.076)),
    30: dict(root=(0, -0.080, -0.064), spine=(26, 0, -5), chest=(12, 0, -12), head=(-21, 0, 4),
             lhand=(0.05, -0.34, 0.69), rhand=(0.00, -0.32, 0.58),
             lfoot=(0.140, -0.15, 0.076), rfoot=(-0.050, 0.00, 0.076)),
    36: dict(root=(0, -0.045, -0.050), spine=(18, 0, 2), chest=(6, 0, 2), head=(-14, 0, 0),
             lhand=(0.14, -0.18, 0.60), rhand=(-0.10, -0.14, 0.53),
             lfoot=(0.148, -0.09, 0.076), rfoot=(-0.056, 0.02, 0.076)),
    46: dict(root=(0, 0.000, -0.035), spine=(12, 0, 0), chest=(4, 0, 0), head=(-10, 0, 0),
             lhand=(0.19, -0.10, 0.52), rhand=(-0.12, -0.04, 0.50),
             lfoot=(0.155, -0.04, 0.076), rfoot=(-0.056, 0.03, 0.076)),
}
# 리그 배율: 좌표는 VARCO 원본 단위(머리 높이 0.875)로 적었다 → 최종 리그(1.80m)면 머리 높이 비율로 늘린다
S = bones["Head"].head_local.z / 0.875
print("SCALE", round(S, 4))
# 위치는 원본 골반 휴지 위치(수평) 기준으로 옮겨 늘린다(최종 리그는 몸 중심을 다시 맞췄다). 높이(z)는 바닥 기준.
O0 = Vector((0.049, -0.053, 0.0))
O1 = bones["Hips"].head_local.copy(); O1.z = 0.0
def remap(v): return tuple((Vector(v) - O0) * S + O1)
for P in H.values():
    P["root"] = tuple(v * S for v in P["root"])
    for k in ("lhand", "rhand", "lfoot", "rfoot"):
        P[k] = remap(P[k])
# 팔꿈치·무릎이 향할 방향(아마추어 공간 방향 벡터)
POLE = {"lhand": Vector((0.6, 0.5, -0.6)), "rhand": Vector((-0.6, 0.6, -0.5)),
        "lfoot": Vector((0.1, -1, 0)), "rfoot": Vector((-0.05, -1, 0))}
LIMB = {"lhand": ("LeftArm", "LeftForeArm", "LeftHand"), "rhand": ("RightArm", "RightForeArm", "RightHand"),
        "lfoot": ("LeftUpLeg", "LeftLeg", "LeftFoot"), "rfoot": ("RightUpLeg", "RightLeg", "RightFoot")}

delta = {}  # 뼈 이름 → 아마추어 공간 회전(휴지 자세 대비, 누적 절대값)

def apply(name, D):
    """아마추어 공간 절대 회전 D → 로컬 쿼터니언(부모의 D를 뺀다)"""
    pb = pbs[name]
    Dp = delta.get(pb.parent.name, Quaternion()) if pb.parent else Quaternion()
    M = pb.bone.matrix_local.to_quaternion()
    pb.rotation_quaternion = M.inverted() @ Dp.inverted() @ D @ M
    delta[name] = D

def E(deg): return Euler([math.radians(d) for d in deg], 'XYZ').to_quaternion()

def posed(name):
    """현재 키(delta)로 계산한 관절 위치(부모 체인 따라)"""
    chain = []
    b = bones[name]
    while b: chain.append(b); b = b.parent
    chain.reverse()
    p = None
    for i, bb in enumerate(chain):
        if i == 0:
            p = bb.head_local.copy() + (root_off if bb.name == "Root" else Vector())
        else:
            par = chain[i - 1]
            off = bb.head_local - par.head_local
            p = p + delta.get(par.name, Quaternion()) @ off
    return p

def two_bone(k, target, D_parent):
    up, lo, end = LIMB[k]
    a = posed(up)
    a0, b0, e0 = rest_head(up), rest_head(lo), rest_head(end)
    L1, L2 = (b0 - a0).length, (e0 - b0).length
    t = Vector(target)
    d = t - a
    dist = min(max(d.length, abs(L1 - L2) + 1e-4), L1 + L2 - 1e-4)
    dn = d.normalized()
    # 무릎·팔꿈치 위치(코사인 법칙), pole 쪽 평면
    cos_a = (L1 * L1 + dist * dist - L2 * L2) / (2 * L1 * dist)
    ang = math.acos(max(-1, min(1, cos_a)))
    pole = POLE[k] - dn * POLE[k].dot(dn)
    if pole.length < 1e-5: pole = Vector((0, -1, 0))
    pole.normalize()
    b = a + (dn * math.cos(ang) + pole * math.sin(ang)) * L1
    e = a + dn * dist
    # 위팔·허벅지: 휴지 방향(b0-a0) → (b-a), 부모 회전을 먼저 반영
    v_rest = D_parent @ (b0 - a0)
    D_up = (v_rest.rotation_difference(b - a)) @ D_parent
    apply(up, D_up)
    v2 = D_up @ (e0 - b0)
    D_lo = v2.rotation_difference(e - b) @ D_up
    apply(lo, D_lo)
    return D_lo

for f, P in sorted(H.items()):
    reset_pose(); delta.clear()
    root_off = Vector(P["root"])
    rb = pbs["Root"]
    rb.location = rb.bone.matrix_local.to_3x3().inverted() @ root_off
    sp, ch, hd = P["spine"], P["chest"], P["head"]
    apply("Root", Quaternion())
    apply("Hips", E((sp[0] * 0.25, 0, sp[2] * 0.3)))
    apply("Spine", E((sp[0] * 0.55, 0, sp[2] * 0.55)))
    apply("Spine1", E((sp[0] * 0.85 + ch[0] * 0.4, 0, sp[2] * 0.85 + ch[2] * 0.4)))
    chestQ = E((sp[0] + ch[0], 0, sp[2] + ch[2]))
    apply("Spine2", chestQ)
    apply("Neck", E((sp[0] + ch[0] + hd[0] * 0.5, 0, sp[2] + ch[2] + hd[2] * 0.5)))
    apply("Head", E((sp[0] + ch[0] + hd[0], 0, sp[2] + ch[2] + hd[2])))
    apply("LeftShoulder", chestQ); apply("RightShoulder", chestQ)
    hipsQ = delta["Hips"]
    Dl = two_bone("lhand", P["lhand"], chestQ)
    Dr = two_bone("rhand", P["rhand"], chestQ)
    # 손: 아래팔을 따르되, 찌르는 오른손은 손목을 살짝 세운다
    apply("LeftHand", E((0, 0, 0)) @ Dl)
    apply("RightHand", E((0, -15, 0)) @ Dr)
    two_bone("lfoot", P["lfoot"], hipsQ)
    two_bone("rfoot", P["rfoot"], hipsQ)
    # 발은 바닥과 평행(휴지 자세 그대로의 절대 방향, 몸 비틂만 조금)
    apply("LeftFoot", E((0, 0, sp[2] * 0.3))); apply("RightFoot", E((0, 0, sp[2] * 0.3)))
    apply("LeftToeBase", delta["LeftFoot"]); apply("RightToeBase", delta["RightFoot"])
    for pb in pbs:
        pb.keyframe_insert("rotation_quaternion", frame=f)
    rb.keyframe_insert("location", frame=f)

bpy.ops.object.mode_set(mode='OBJECT')

for f in (0, 8, 13, 22, 30, 46):
    scn.frame_set(f)
    g = lambda n: tuple(round(v, 3) for v in (arm.matrix_world @ arm.pose.bones[n].head))
    print(f"KEY f{f} 오른손목={g('RightHand')} 왼손목={g('LeftHand')} 골반={g('Hips')} 왼발={g('LeftFoot')} 오른발={g('RightFoot')}")

if RENDER:
    os.makedirs(RENDER, exist_ok=True)
    bpy.ops.mesh.primitive_cube_add(size=1, location=remap((0.05, -0.37, 0.42)))
    dummy = bpy.context.active_object
    dummy.scale = (0.22 * S, 0.14 * S, 0.84 * S)
    bpy.ops.mesh.primitive_plane_add(size=3 * S, location=(0, 0, 0))
    floor = bpy.context.active_object
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scn.collection.objects.link(cam); scn.camera = cam
    try: scn.render.engine = 'BLENDER_WORKBENCH'
    except TypeError: pass
    scn.render.resolution_x = scn.render.resolution_y = 480
    for vn, pos in {"side": (1.9, -0.2, 0.55), "back": (-1.0, 1.4, 0.8)}.items():
        cam.location = Vector(pos) * S
        cam.rotation_euler = (Vector((0.05, -0.2, 0.45)) * S - Vector(pos) * S).to_track_quat('-Z', 'Y').to_euler()
        for f in (0, 8, 13, 22, 36, 46):
            scn.frame_set(f)
            scn.render.filepath = os.path.join(RENDER, f"{vn}_f{f:02d}.png")
            bpy.ops.render.render(write_still=True)
    for o in (dummy, floor, cam): bpy.data.objects.remove(o)

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True); mesh.select_set(True)
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'ARMATURE', 'MESH'},
                         add_leaf_bones=False, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_anim=True, bake_anim_use_all_actions=False,
                         bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
                         bake_anim_simplify_factor=0.0)
print("EXPORTED", OUT)
