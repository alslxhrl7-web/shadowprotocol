# 2026-12-13 하회탈 GHOST-7용 손 칼 소품: 기존 ghost7_prop_knife.fbx(정점 = 옛 리그 RightHand 뼈 로컬)를
# 새 리그 RightHand 뼈 로컬로 옮긴다(T자세에서 같은 세계 방향: v' = Rn^-1 Ro v, 손목 기준).
# 재질 칸 2개: 0 = 날(얇은 부분), 1 = 손잡이(두꺼운 부분). Unity ShadowProtocolGhost7.BuildProp이 칸마다 재질을 준다.
import bpy, bmesh, os, json, numpy as np
from mathutils import Matrix
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
ROOT = os.path.dirname(os.path.dirname(HERE)); OLDROOT = os.path.dirname(ROOT) + "/ghost7"
def hand(fbx):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=fbx)
    a = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    return (a.matrix_world @ a.data.bones["RightHand"].matrix_local).to_3x3().normalized()
Ro = hand(OLDROOT + "/05_final_export/ghost7_final.fbx")
Rn = hand(ROOT + "/05_final_export/ghost7_final.fbx")
C = (Rn.inverted() @ Ro).to_4x4()
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=OLDROOT + "/05_final_export/ghost7_prop_knife.fbx")
LOG = {"rot_deg": round(np.degrees(C.to_quaternion().angle), 2), "objects": [(o.name, o.type) for o in bpy.data.objects]}
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    me = o.data
    assert np.allclose(np.array(o.matrix_world), np.eye(4), atol=1e-4), (o.name, o.matrix_world)
    me.transform(C)
    # 두께로 날/손잡이 나누기: 주축을 따라 4mm 조각마다 단면 폭(두 번째로 큰 퍼짐)을 잰다
    P = np.array([v.co[:] for v in me.vertices]); c0 = P.mean(0)
    u, s, vt = np.linalg.svd(P - c0, full_matrices=False); ax = vt[0]
    t = (P - c0) @ ax; w2 = (P - c0) @ vt[1]; w3 = (P - c0) @ vt[2]
    bins = np.floor((t - t.min()) / 0.004).astype(int)
    thick = np.zeros(bins.max() + 1)
    for b in range(bins.max() + 1):
        s_ = bins == b
        if s_.sum() > 2: thick[b] = min(np.ptp(w2[s_]), np.ptp(w3[s_]))
    vthick = thick[bins]
    if len(me.materials) == 0: me.materials.append(bpy.data.materials.new("knife_blade"))
    me.materials[0].name = "knife_blade" if me.materials[0].users == 1 else me.materials[0].name
    while len(me.materials) < 2: me.materials.append(bpy.data.materials.new("knife_grip"))
    grip_n = 0
    for p in me.polygons:
        th = np.mean([vthick[i] for i in p.vertices])
        p.material_index = 1 if th > 0.012 else 0; grip_n += p.material_index
    LOG[o.name] = dict(verts=len(P), grip_faces=grip_n, faces=len(me.polygons), thick_mm=[round(float(x) * 1000, 1) for x in thick[::4]])
    o.data.materials[0].name = "knife_blade"; o.data.materials[1].name = "knife_grip"
bpy.ops.object.select_all(action='SELECT')
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='STRIP', embed_textures=False, use_triangles=False)
bpy.ops.export_scene.fbx(filepath=ROOT + "/05_final_export/ghost7_prop_knife.fbx", bake_anim=False, **COMMON)
json.dump(LOG, open(ROOT + "/02_blender_work/knife_prop_log.json", "w"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))
