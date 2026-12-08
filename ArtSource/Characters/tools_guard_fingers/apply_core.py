# plan.py가 만든 계획(손가락 뼈 위치·정점 가중치)을 경비 FBX에 적용해 확인 렌더와 새 FBX를 만든다.
# 사용: blender -b --factory-startup -P apply_plan.py -- in.fbx plan.json out.fbx render_prefix
import bpy, sys, json, math
from mathutils import Vector

plan = json.load(open(PLAN))
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=IN)
arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
me = [o for o in bpy.data.objects if o.type == 'MESH'][0]
AWi = arm.matrix_world.inverted()
NAMES = ['Thumb', 'Index', 'Middle', 'Ring', 'Pinky']

bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
# 부모가 먼저 생기게 이름 순(1→2→3)
for name in sorted(plan['bones'], key=lambda n: n[-1]):
    b = plan['bones'][name]
    e = eb.new(name)
    e.head = AWi @ Vector(b['head']); e.tail = AWi @ Vector(b['tail'])
    hand = eb[name.split('Hand')[0] + 'Hand']
    e.align_roll(hand.z_axis)
for name, b in plan['bones'].items():
    eb[name].parent = eb[b['parent']]; eb[name].use_connect = False
bpy.ops.object.mode_set(mode='OBJECT')

for name in plan['bones']:
    if name not in me.vertex_groups: me.vertex_groups.new(name=name)
for vi, d in plan['weights'].items():
    vi = int(vi)
    for gname, w in d.items():
        g = me.vertex_groups[gname]
        if w > 1e-4: g.add([vi], w, 'REPLACE')
        else:
            try: g.remove([vi])
            except RuntimeError: pass

