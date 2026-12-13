# 2026-12-11: VARCO에서 새로 뽑은 파쿠르·던지기 동작을 최종 리그(1.80m)에 옮겨 05_final_export로 내보낸다.
# 사정: GHOST-7 로봇의 VARCO 리그 결과가 VARCO 흐름에서 사라져(공성계 흐름 노드 8dcc9070 결과 취소 상태) 같은 VARCO 인간형 뼈대인
#       요원 캐릭터 리그(Untitled 흐름 노드 d066a59b)로 동작을 뽑았다. 원본: 01_varco_source/agent_rig/ghost7@<key>.fbx
# 두 리그는 뼈 이름·키(1.0)가 같지만 휴지 자세가 뼈마다 최대 15°(아래팔) 다르다. 그래서 add_clips.py와 같은 load_all 뒤에
# 회전 키마다 C_b = (로봇 휴지 부모기준)^-1 @ (요원 휴지 부모기준)을 앞에 곱해, 요원이 취한 부모 기준 자세 그대로 로봇에 옮긴다.
# 사용: blender -b --factory-startup --python add_clips_agent.py
import bpy, sys, os
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import common
common.ROOT = os.path.dirname(os.path.dirname(HERE)).replace("\\", "/")
for _k, _d in (("SRC", "01_varco_source"), ("WORK", "02_blender_work"), ("REND", "03_renders_final"), ("EXP", "05_final_export")):
    setattr(common, _k, common.ROOT + "/" + _d)
from common import *
import numpy as np
import animproc
animproc.SRC = SRC + "/agent_rig"  # load_all은 f"{SRC}/ghost7@{srcname}.fbx"를 연다

NEW = [("forward_vault04", "Vault"), ("obstacle_vault06", "VaultHand"), ("forward_vault05", "Vault2"),
       ("forward_throw", "Throw"), ("kneeling_left_turn", "KneeSlide"),
       # 2026-12-13: 출발·멈춤·회전(언리얼식 거리 맞추기용, 몸 이동 포함으로 뽑음)
       ("left_foot_stop", "WalkStopL"), ("right_foot_stop", "WalkStopR"), ("run_stop_idle", "RunStop"),
       ("left_turn_idle", "TurnL"), ("right_turn_idle", "TurnR"), ("walk_left_90_turn", "WalkTurnL"),
       ("walk_right_90_turn", "WalkTurnR"), ("walk33", "WalkStart"),
       ("running_stop", "RunStopA"), ("forward_run_stop", "RunStopB"), ("sprint_forward_run", "RunStopC"),
       ("standing_turn03", "Turn90A"), ("standing_turn06", "Turn90R"), ("turn12", "Turn180L"), ("turn13", "Turn180R"), ("right_turn07", "Turn180R2")]
_args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if _args:  # 일부만: -- Vault,Throw
    want = set(_args[0].split(","))
    NEW = [x for x in NEW if x[1] in want]

def rest_rel(arm):
    return {b.name: (b.matrix_local if b.parent is None else b.parent.matrix_local.inverted() @ b.matrix_local).to_quaternion()
            for b in arm.data.bones}

# 1) 로봇 원본 리그의 휴지 자세·배율(add_clips.py와 같다), 요원 리그의 휴지 자세
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC + "/ghost7_rigged.fbx")
a0 = bpy.data.objects["Armature"]; m0 = bpy.data.objects["texture_mapping"]
REST0 = {b.name: (b.head_local.copy(), b.matrix_local.copy()) for b in a0.data.bones}
QR = rest_rel(a0)
zs = np.empty(len(m0.data.vertices) * 3, np.float32); m0.data.vertices.foreach_get("co", zs)
S = TARGET_H / float(zs.reshape(-1, 3)[:, 2].max())
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f"{animproc.SRC}/ghost7@{NEW[0][0]}.fbx")
QA = rest_rel(next(o for o in bpy.data.objects if o.type == 'ARMATURE'))
CORR = {b: QR[b].inverted() @ QA[b] for b in QR}
print("## S", S, "## corr deg", {b: round(np.degrees(CORR[b].angle), 1) for b in CORR if CORR[b].angle > 0.01})

# 2) 작업 파일에 클립을 얹고 휴지 자세 차이를 보정
bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
arm = bpy.data.objects["Armature"]
lods = [bpy.data.objects[f"ghost7_LOD{i}"] for i in range(3)]
animproc.CLIPS = NEW
LOG = {}
info = animproc.load_all(arm, lods[0], REST0, S, LOG)

from mathutils import Quaternion
for _, clip in NEW:
    act = bpy.data.actions[clip]
    fcs = fcurves_of(act, act.slots[0])
    byb = {}
    for fc in fcs:
        if fc.data_path.endswith(".rotation_quaternion"):
            byb.setdefault(fc.data_path.split('"')[1], {})[fc.array_index] = fc
    n = 0
    for b, comps in byb.items():
        c = CORR.get(b)
        if c is None or c.angle < 1e-4 or len(comps) != 4: continue
        keys = [comps[i].keyframe_points for i in range(4)]
        assert len({len(k) for k in keys}) == 1, f"{clip} {b} 키 수가 성분마다 다름"
        for j in range(len(keys[0])):
            q = Quaternion([keys[i][j].co.y for i in range(4)])
            q2 = c @ q
            for i in range(4):
                d = q2[i] - keys[i][j].co.y
                keys[i][j].co.y += d; keys[i][j].handle_left.y += d; keys[i][j].handle_right.y += d
        for i in range(4): comps[i].update()
        n += 1
    print("## CORRECTED", clip, n, "bones")

# 2.5) 2026-12-13: 출발·멈춤·회전 클립은 VARCO 결과에서 몸 전체가 조금씩 떠올라(멈춘 뒤 발끝 8~10cm, 골반 1.07→1.22m)
#      → 두 발 중 낮은 발끝 높이의 아래 포락선(±12프레임 최저값, 가우시안 σ8)을 첫 구간 값에 맞추도록 골반 위치를 내린다
FLOORFIX = {"WalkStopL", "WalkStopR", "RunStop", "TurnL", "TurnR", "WalkTurnL", "WalkTurnR", "WalkStart",
            "RunStopA", "RunStopB", "RunStopC", "Turn90A", "Turn90R", "Turn180L", "Turn180R", "Turn180R2"}
from mathutils import Vector
sc0 = bpy.context.scene
for _, clip in NEW:
    if clip not in FLOORFIX: continue
    act = bpy.data.actions[clip]
    arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    lo = []
    for f in range(f0, f1 + 1):
        sc0.frame_set(f)
        z = [(arm.matrix_world @ arm.pose.bones[n].head).z for n in ("LeftToeBase", "RightToeBase")]
        lo.append(min(z))
    lo = np.array(lo); n = len(lo)
    env = np.array([lo[max(0, i - 12):i + 13].min() for i in range(n)])
    k = np.exp(-0.5 * (np.arange(-24, 25) / 8.0) ** 2); k /= k.sum()
    envs = np.convolve(np.pad(env, 24, mode="edge"), k, "valid")
    base = float(np.median(envs[:min(n, 20)]))
    off = envs - base
    hb = arm.pose.bones["Hips"]
    m = (arm.matrix_world @ hb.bone.matrix_local).to_3x3().inverted()
    fcs = {fc.array_index: fc for fc in fcurves_of(act, act.slots[0]) if fc.data_path == 'pose.bones["Hips"].location'}
    vals = {i: [fcs[i].evaluate(f) for f in range(f0, f1 + 1)] for i in range(3)}
    for j, f in enumerate(range(f0, f1 + 1)):
        dl = m @ Vector((0.0, 0.0, -float(off[j])))
        for i in range(3):
            fcs[i].keyframe_points.insert(f, vals[i][j] + dl[i], options={'REPLACE', 'FAST'})
    for i in range(3): fcs[i].update()
    print("## FLOORFIX", clip, "base", round(base, 3), "max off", round(float(off.max()), 3), "min off", round(float(off.min()), 3))
arm.animation_data.action = None

# 3) 내보내기(add_clips.py와 같은 설정)
sc = bpy.context.scene
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='STRIP', embed_textures=False, use_triangles=False)
def reset_pose():
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
for srcname, clip in NEW:
    src_act = bpy.data.actions[clip]
    act = src_act.copy(); act.name = clip + "_export"
    for fc in fcurves_of(act, act.slots[0]):
        for k in fc.keyframe_points:
            k.co.x -= 1; k.handle_left.x -= 1; k.handle_right.x -= 1
        fc.update()
    reset_pose()
    arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    sc.frame_start, sc.frame_end = int(src_act.frame_start) - 1, int(src_act.frame_end) - 1
    sc.name = clip
    sc.frame_set(sc.frame_start)
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True); lods[0].select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{EXP}/ghost7@{clip}.fbx", bake_anim=True, bake_anim_use_all_bones=True,
                             bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, **COMMON)
    print("EXPORTED", clip, sc.frame_start, sc.frame_end, info[clip]["root_motion_m"], info[clip]["facing_yaw_deg_first_last"])
    arm.animation_data.action = None; bpy.data.actions.remove(act)
# 작업 파일은 덮어쓰지 않는다(Blender 작업자의 결과 보존)
