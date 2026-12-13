# 새 소품 FBX(공간 변환 구움)를 원본과 같은 방식(bake_space_transform=False, 노드 X -90°)으로 다시 내보낸다.
# 사용: blender -b --factory-startup --python reexport.py -- 새.fbx 원본.fbx 출력.fbx
import bpy, sys
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
new_path, ref_path, out_path = args

def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)

def world_bbox(objs):
    lo = Vector((1e9, 1e9, 1e9)); hi = -lo
    for o in objs:
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w)); hi = Vector(map(max, hi, w))
    return lo, hi

clear()
bpy.ops.import_scene.fbx(filepath=new_path)
new_objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects: o.select_set(o in new_objs)
bpy.context.view_layer.objects.active = new_objs[0]
# 빈 부모가 있으면 떼고 변환을 메시에 적용
for o in new_objs:
    if o.parent:
        mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in list(bpy.context.scene.objects):
    if o.type != "MESH": bpy.data.objects.remove(o, do_unlink=True)
nlo, nhi = world_bbox(new_objs)
names = [(o.name, o.data.name, [m.name for m in o.data.materials], [uv.name for uv in o.data.uv_layers]) for o in new_objs]

bpy.ops.import_scene.fbx(filepath=ref_path)
ref_objs = [o for o in bpy.context.scene.objects if o.type == "MESH" and o not in new_objs]
rlo, rhi = world_bbox(ref_objs)
ref_names = [(o.name, o.data.name) for o in ref_objs]
for o in ref_objs: bpy.data.objects.remove(o, do_unlink=True)
for o in list(bpy.context.scene.objects):
    if o not in new_objs: bpy.data.objects.remove(o, do_unlink=True)

for o in bpy.context.scene.objects: o.select_set(o in new_objs)
bpy.ops.export_scene.fbx(filepath=out_path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False, use_mesh_modifiers=False,
                         mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")
d = max(max(abs(a - b) for a, b in zip(nlo, rlo)), max(abs(a - b) for a, b in zip(nhi, rhi)))
print(f"[reexport] {out_path.split('/')[-1]} 경계차 최대 {d*100:.1f}cm 새{tuple(round(x,3) for x in nlo)}~{tuple(round(x,3) for x in nhi)} "
      f"원본{tuple(round(x,3) for x in rlo)}~{tuple(round(x,3) for x in rhi)} 이름 {names} 원본이름 {ref_names}")
