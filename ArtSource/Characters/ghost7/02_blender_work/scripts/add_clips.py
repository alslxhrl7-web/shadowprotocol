# 2026-12-03: VARCO에서 추가로 뽑은 로봇 동작(대기·걷기·웅크린 대기)을 다듬은 최종 리그(1.80m)에 옮겨 05_final_export로 내보낸다.
# build.py·animproc.py·export.py와 같은 방식: 원본 리그 휴지 자세(REST0)·배율 S로 위치 곡선을 늘리고, FBX 시간이 원본과 같도록 1프레임 당겨 내보낸다.
# 사용: blender -b --factory-startup --python add_clips.py
import bpy, sys, numpy as np
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from mathutils import Matrix
from common import *
import animproc

NEW = [("walk_looping", "Walk"), ("standing_idle_1_looping", "Idle1"), ("standing_idle_2_looping", "Idle2"),
       ("crouch_kneel_idle_looping", "CrouchKneelIdle")]

# 1) 원본 리그의 휴지 자세와 배율(build.py와 같은 계산)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC + "/ghost7_rigged.fbx")
a0 = bpy.data.objects["Armature"]; m0 = bpy.data.objects["texture_mapping"]
REST0 = {b.name: (b.head_local.copy(), b.matrix_local.copy()) for b in a0.data.bones}
zs = np.empty(len(m0.data.vertices) * 3, np.float32); m0.data.vertices.foreach_get("co", zs)
S = TARGET_H / float(zs.reshape(-1, 3)[:, 2].max())
print("## S", S)

# 2) 다듬은 작업 파일에 새 클립을 얹는다
bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
arm = bpy.data.objects["Armature"]
lods = [bpy.data.objects[f"ghost7_LOD{i}"] for i in range(3)]
animproc.CLIPS = NEW
LOG = {}
info = animproc.load_all(arm, lods[0], REST0, S, LOG)

# 3) 내보내기(export.py와 같은 설정)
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
    print("EXPORTED", clip, sc.frame_start, sc.frame_end, info[clip]["root_motion_m"], info[clip]["facing_yaw_deg_first_last"], info[clip]["mesh_lowest_z_min_ours_vs_source_m"])
    arm.animation_data.action = None; bpy.data.actions.remove(act)
# 작업 파일은 덮어쓰지 않는다(Blender 작업자의 결과 보존)
