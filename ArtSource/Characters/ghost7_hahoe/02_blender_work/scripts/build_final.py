# 2026-12-13 하회탈·도포 GHOST-7 최종본: VARCO 리그 결과 → 키 1.80m, 손가락 뼈 이름을 기존 리그(RightHandThumb1…)와 같게,
# 허리 뒤 칼집 단검의 손잡이(코등이 포함)를 ghost7_sheathHilt로 떼어(찌르는 동안 StabProps가 숨긴다) 05_final_export로 내보낸다.
# 사용: blender -b --factory-startup --python build_final.py
import bpy, bmesh, os, json, numpy as np
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
ROOT = os.path.dirname(os.path.dirname(HERE))
SRC = ROOT + "/01_varco_source/ghost7_hahoe_rigged.fbx"
EXP = ROOT + "/05_final_export"; WORK = ROOT + "/02_blender_work"
TARGET_H = 1.80
LOG = {}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); arm.name = "Armature"; arm.data.name = "Armature"
body = next(o for o in bpy.data.objects if o.type == 'MESH'); body.name = "ghost7_body"; body.data.name = "ghost7_body"

# 1) 손가락 뼈 이름(VARCO Bip01 → 기존 최종 리그 이름). Finger0=엄지, 1=검지, 2=중지, 3=약지, 4=새끼; 접미 ""/1/2 = 1·2·3마디
FN = ["Thumb", "Index", "Middle", "Ring", "Pinky"]
ren = 0
for side, S in (("L", "Left"), ("R", "Right")):
    for i, f in enumerate(FN):
        for j, suf in enumerate(["", "1", "2"]):
            old = f"HandLoRA_Bip01_{side}_Finger{i}{suf}"
            if old in arm.data.bones:
                arm.data.bones[old].name = f"{S}Hand{f}{j+1}"; ren += 1
LOG["finger_renamed"] = ren
LOG["vgroups_missing"] = [b.name for b in arm.data.bones if b.use_deform and b.name not in body.vertex_groups and "Hand" in b.name][:10]

# 2) 키 1.80m: 배율을 오브젝트에 준 뒤 적용
v = np.empty(len(body.data.vertices) * 3, np.float32); body.data.vertices.foreach_get("co", v)
S = TARGET_H / float(v.reshape(-1, 3)[:, 2].max()); LOG["scale"] = S
arm.scale = (S, S, S)
bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
v = np.empty(len(body.data.vertices) * 3, np.float32); body.data.vertices.foreach_get("co", v); P = v.reshape(-1, 3)
mw = np.array(body.matrix_world); P = P @ mw[:3, :3].T + mw[:3, 3]
LOG["height"] = float(P[:, 2].max() - P[:, 2].min()); LOG["feet_min"] = float(P[:, 2].min())
LOG["hips_h"] = float((arm.matrix_world @ arm.data.bones["Hips"].head_local).z)

# 3) 칼 손잡이 떼기: 등 뒤 가로 막대(정규화 좌표 z 0.598~0.645, y 0.039~0.072, |x|<0.135 → 배율 S) 안의 떨어진 조각 중
#    코등이(x≈+0.02, 금색 띠)보다 +x 쪽 면
bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
seen = set(); isl = []
for vv in bm.verts:
    if vv.index in seen: continue
    st = [vv]; comp = []; seen.add(vv.index)
    while st:
        x = st.pop(); comp.append(x)
        for e in x.link_edges:
            o = e.other_vert(x)
            if o.index not in seen: seen.add(o.index); st.append(o)
    isl.append(comp)
knife_verts = set()
for comp in isl:
    a = np.array([x.co[:] for x in comp]) / S
    inbox = ((a[:, 2] > 0.598) & (a[:, 2] < 0.655) & (a[:, 1] > 0.035) & (np.abs(a[:, 0]) < 0.14)).mean()
    if inbox > 0.9 and len(comp) > 3: knife_verts.update(x.index for x in comp)
CUT = 0.015 * S
hilt_faces = [f.index for f in bm.faces if all(l.vert.index in knife_verts for l in f.loops) and f.calc_center_median().x > CUT]
LOG["knife_verts"] = len(knife_verts); LOG["hilt_faces"] = len(hilt_faces)
bm.free()
bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
for i in hilt_faces: body.data.polygons[i].select = True
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
hilt = next(o for o in bpy.data.objects if o.type == 'MESH' and o != body); hilt.name = "ghost7_sheathHilt"; hilt.data.name = "ghost7_sheathHilt"
hv = np.array([hilt.matrix_world @ x.co for x in hilt.data.vertices])
LOG["hilt_bounds"] = [hv.min(0).round(3).tolist(), hv.max(0).round(3).tolist()]
LOG["hilt_tris"] = sum(len(p.vertices) - 2 for p in hilt.data.polygons)
LOG["body_tris"] = sum(len(p.vertices) - 2 for p in body.data.polygons)

# 4) 재질·텍스처: FBX 안 이미지를 textures/ghost7_*.png로
mat = body.data.materials[0]; mat.name = "ghost7"
for img in list(bpy.data.images):
    key = {"base_color": "ghost7_base_color", "normal": "ghost7_normal", "orm": "ghost7_orm"}.get(img.name)
    if key is None: continue
    path = f"{EXP}/textures/{key}.png"
    img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    LOG.setdefault("textures", []).append([key, list(img.size)])

# 5) 내보내기(ghost7/02_blender_work/scripts/export.py의 COMMON과 같다)
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0)
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='DESELECT')
for o in (arm, body, hilt): o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
LOG["bones"] = len(arm.data.bones)
LOG["hand_R_rest_world"] = [list(r) for r in (arm.matrix_world @ arm.data.bones["RightHand"].matrix_local).to_3x3()]
json.dump(LOG, open(WORK + "/build_final_log.json", "w"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))
