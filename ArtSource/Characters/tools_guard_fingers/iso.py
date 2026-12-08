# 엄지만 / 네 손가락만 굽힌 렌더(뾰족함 원인 찾기)
import bpy, sys, math
from mathutils import Vector
argv = sys.argv[sys.argv.index('--') + 1:]
IN, PLAN, SIDE, PRE = argv
exec(open(__file__.replace('iso.py', 'apply_core.py'), encoding='utf-8').read())
sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.show_cavity = True
sc.render.resolution_x = sc.render.resolution_y = 480
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 0.26
for tag, names in [('thumb', ['Thumb']), ('four', ['Index', 'Middle', 'Ring', 'Pinky'])]:
    for pb in arm.pose.bones: pb.rotation_mode = 'XYZ'; pb.rotation_euler = (0, 0, 0)
    for nm in names:
        for s in range(3):
            arm.pose.bones[f"{SIDE}Hand{nm}{s+1}"].rotation_euler = (math.radians(-45 if nm == 'Thumb' else -60), 0, 0)
    bpy.context.view_layer.update()
    hb = arm.pose.bones[SIDE + 'Hand']; AW = arm.matrix_world
    c = AW @ hb.head + (AW @ hb.tail - AW @ hb.head) * 0.45
    for vn, d in [('bottom', Vector((0, 0, -1))), ('tip', (AW @ hb.tail - AW @ hb.head).normalized()), ('front', Vector((0, -1, 0)))]:
        cam.location = c + d; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{PRE}_{tag}_{vn}.png"; bpy.ops.render.render(write_still=True)
