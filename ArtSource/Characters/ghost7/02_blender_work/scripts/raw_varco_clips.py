# 2026-12-13 사용자 지시 "지금 애니메이션 게임에서 빼고 바르코3d 애니메이션 그대로 적용해":
# 이동 동작 6개(대기 2 · 걷기 · 뛰기 · 앉기(무릎 꿇기) · 앉아 걷기)를 VARCO 원본에서 다시 옮겨 내보낸다.
# add_clips.py와 같은 방식(원본 리그 휴지 자세 REST0 · 배율 S로 위치 곡선만 늘리고 FBX 시간이 원본과 같도록 1프레임 당김)이고,
# 그동안 덧입힌 팔 보정(fix_arm_clips / fix_idle_arms / fix_arm_crouch)과 손가락 키(fingers.py)는 넣지 않는다.
# 이전 파일은 05_final_export/_backup_clips_20261213_before_raw/에 있다.
# 사용: blender -b --factory-startup --python raw_varco_clips.py
import bpy, sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import common
ROOT = os.path.dirname(os.path.dirname(HERE)).replace("\\", "/")
for k, v in dict(ROOT=ROOT, SRC=ROOT + "/01_varco_source", WORK=ROOT + "/02_blender_work", EXP=ROOT + "/05_final_export").items():
    setattr(common, k, v)
from common import *
import animproc
animproc.SRC = common.SRC
SRC, WORK, EXP = common.SRC, common.WORK, common.EXP

NEW = [("walk_looping", "Walk"), ("run", "Run"), ("standing_idle_1_looping", "Idle1"), ("standing_idle_2_looping", "Idle2"),
       ("crouch_kneel_idle_looping", "CrouchKneelIdle"), ("crouch_forward_walk", "CrouchWalk")]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC + "/ghost7_rigged.fbx")
a0 = bpy.data.objects["Armature"]; m0 = bpy.data.objects["texture_mapping"]
REST0 = {b.name: (b.head_local.copy(), b.matrix_local.copy()) for b in a0.data.bones}
zs = np.empty(len(m0.data.vertices) * 3, np.float32); m0.data.vertices.foreach_get("co", zs)
S = TARGET_H / float(zs.reshape(-1, 3)[:, 2].max())
print("## S", S)

bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
arm = bpy.data.objects["Armature"]
lods = [bpy.data.objects[f"ghost7_LOD{i}"] for i in range(3)]
# 작업 파일에 같은 이름(이미 보정된) 동작이 있으면 새 동작 이름에 .001이 붙어 옛 것을 내보내게 된다 → 먼저 지운다(파일은 저장하지 않음)
if arm.animation_data: arm.animation_data.action = None
for _, clip in NEW:
    for a in [a for a in bpy.data.actions if a.name == clip or a.name.startswith(clip + ".")]:
        bpy.data.actions.remove(a)
animproc.CLIPS = NEW
LOG = {}
info = animproc.load_all(arm, lods[0], REST0, S, LOG)

sc = bpy.context.scene
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
def reset_pose():
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
for srcname, clip in NEW:
    src_act = bpy.data.actions[clip]
    assert src_act.name == clip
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
    i = info[clip]
    print("EXPORTED", clip, sc.frame_start, sc.frame_end, "pos_err", i["bone_pos_max_err_vs_source_x_scale_m"], "root", i["root_motion_m"], "hips", i["hips_z_min_max_m"])
    arm.animation_data.action = None; bpy.data.actions.remove(act)
