# plan.py가 만든 계획(손가락 뼈 위치·정점 가중치)을 경비 FBX에 적용해 확인 렌더와 새 FBX를 만든다.
# 사용: blender -b --factory-startup -P apply_plan.py -- in.fbx plan.json out.fbx render_prefix
import bpy, sys, json, math
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
IN, PLAN, OUT, RENDER = argv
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

sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'; sc.display.shading.show_cavity = True
sc.render.resolution_x = sc.render.resolution_y = 480
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 0.30


def pose(curl, thumb, spreadK=0.0):
    for side in ['Left', 'Right']:
        for nm in NAMES:
            for s in range(3):
                pb = arm.pose.bones[f"{side}Hand{nm}{s + 1}"]
                pb.rotation_mode = 'XYZ'
                k = ([0.35, 0.8, 0.7][s] * thumb) if nm == 'Thumb' else ([0.9, 1.1, 0.75][s] * curl)
                pb.rotation_euler = (math.radians(k), 0, 0)
    bpy.context.view_layer.update()


def shoot(tag):
    for side in ['Right', 'Left']:
        hb = arm.pose.bones[side + 'Hand']
        AW = arm.matrix_world
        c = AW @ hb.head + (AW @ hb.tail - AW @ hb.head) * 0.45
        for vn, d in [('top', Vector((0, 0, 1))), ('front', Vector((0, -1, 0))), ('bottom', Vector((0, 0, -1))), ('tip', (AW @ hb.tail - AW @ hb.head).normalized())]:
            cam.location = c + d
            cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = f"{RENDER}_{tag}_{side}_{vn}.png"
            bpy.ops.render.render(write_still=True)


for tag, cu, th in [('rest', 0, 0), ('half', -40, -25), ('fist', -85, -45)]:
    pose(cu, th)
    shoot(tag)
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0)
bpy.context.view_layer.update()
if OUT != '-':
    bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=False, apply_unit_scale=True, apply_scale_options='FBX_SCALE_NONE',
                             axis_forward='-Z', axis_up='Y', primary_bone_axis='Y', secondary_bone_axis='X',
                             mesh_smooth_type='OFF', use_armature_deform_only=False, path_mode='STRIP')
print('적용 완료')
