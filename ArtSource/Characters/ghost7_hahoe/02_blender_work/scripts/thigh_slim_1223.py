# 2026-12-23 달릴 때 허벅지 안쪽이 도포 앞자락을 뚫음 → 자락에 늘 가려지는 허벅지 윗부분만 뼈 축 쪽으로 줄인다(무릎·겉에 보이는 곳은 그대로)
# 사용: blender -b -P thigh_slim_1223.py -- 입력.fbx 출력.fbx
import bpy, sys, numpy as np
src, dst = sys.argv[-2:]
K = 0.45
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); body = bpy.data.objects["ghost7_body"]; me = body.data
par = list(range(len(me.vertices)))
def find(i):
    while par[i] != i: par[i] = par[par[i]]; i = par[i]
    return i
for e in me.edges: par[find(e.vertices[0])] = find(e.vertices[1])
root = np.array([find(i) for i in range(len(par))]); isl = np.bincount(root).argmax()  # 몸통 조각(자락은 다른 조각)
gi = {g.name: g.index for g in body.vertex_groups}; ss = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(min(1, max(0, (x - a) / (b - a))))
D = np.zeros((len(par), 3)); W = body.matrix_world; Wi = W.inverted()
for s in ("Left", "Right"):
    b = arm.data.bones[s + "UpLeg"]; p = arm.matrix_world @ b.head_local; q = arm.matrix_world @ arm.data.bones[s + "Leg"].head_local; d = q - p
    for v in me.vertices:
        if root[v.index] != isl: continue
        w = sum(g.weight for g in v.groups if g.group == gi[s + "UpLeg"])
        if w < 0.3: continue
        x = W @ v.co; k = ss(0.61, 0.69, x.z) * (1 - ss(0.86, 0.95, x.z)) * ss(0.3, 0.7, w)
        if k <= 0: continue
        ax = p + d * ((x - p).dot(d) / d.dot(d)); D[v.index] = np.array(Wi @ (x + (ax - x) * (1 - K) * k)) - np.array(v.co)
for kb in (me.shape_keys.key_blocks if me.shape_keys else []):
    c = np.empty(len(par) * 3); kb.data.foreach_get("co", c); kb.data.foreach_set("co", (c.reshape(-1, 3) + D).ravel())
c = np.empty(len(par) * 3); me.vertices.foreach_get("co", c); me.vertices.foreach_set("co", (c.reshape(-1, 3) + D).ravel()); me.update()
print("SLIM", int((np.linalg.norm(D, axis=1) > 1e-5).sum()), "max", np.linalg.norm(D, axis=1).max(), [k.name for k in me.shape_keys.key_blocks])
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
