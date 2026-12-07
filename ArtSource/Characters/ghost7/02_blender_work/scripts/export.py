# export GHOST-7 final FBX files from ghost7_work.blend
# 사용: blender -b --factory-startup --python export.py -- [--model-only] [--no-split-hand]
#  --model-only: 모델 FBX만 쓴다. 이 인자 없이 돌리면 VARCO 클립 4개도 작업본에서 다시 써서, 뒤에 고친 클립(fix_arm_*.py)을 덮어쓴다.
#  손가락 뼈 30개는 작업본에 들어 있다(fingers.py -- rig). 클립의 손가락 키는 fingers.py -- clips가 넣으므로 모델만 낼 때는 --model-only를 붙인다.
#  --no-split-hand: 오른손을 떼지 않는다(기본은 ghost7_handR_LOD0~2로 뗀다. common.split_hand_r)
import bpy, sys
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
sc = bpy.context.scene
arm = bpy.data.objects["Armature"]
lods = [bpy.data.objects[f"ghost7_LOD{i}"] for i in range(3)]
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
hands = [] if "--no-split-hand" in ARGS else [split_hand_r(o) for o in lods]   # 작업본은 저장하지 않는다(손이 합쳐진 채로 둔다)
if "--model-only" in ARGS: CLIPS = []

def reset_pose():
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)

def select(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = arm

COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)

# model
arm.animation_data.action = None; reset_pose(); sc.frame_set(1)
select([arm] + lods + hands)
bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
print("EXPORTED ghost7_final.fbx")

for srcname, clip in CLIPS:
    src_act = bpy.data.actions[clip]
    # Blender's FBX importer adds anim_offset=1 frame; the VARCO files really start at FBX time 2/30 s.
    # Export a copy shifted by -1 so the written FBX times equal the source times (re-import shows the same 3..N as the source).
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
    select([arm, lods[0]] + hands[:1])
    bpy.ops.export_scene.fbx(filepath=f"{EXP}/ghost7@{clip}.fbx", bake_anim=True, bake_anim_use_all_bones=True,
                             bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, **COMMON)
    print("EXPORTED", clip, sc.frame_start, sc.frame_end)
    arm.animation_data.action = None; bpy.data.actions.remove(act)
arm.animation_data.action = None
