import bpy, sys, os, math, glob
from mathutils import Vector
D = sys.argv[sys.argv.index('--')+1]
res = []
for f in sorted(glob.glob(os.path.join(D, "ghost7@*.fbx"))):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=f); sc = bpy.context.scene
    arm = next(o for o in sc.objects if o.type == 'ARMATURE'); act = arm.animation_data.action if arm.animation_data else None
    if not act: continue
    f0, f1 = map(int, act.frame_range); PB = arm.pose.bones; B = arm.data.bones
    R0c = (arm.matrix_world @ B["Spine2"].matrix_local).to_quaternion(); R0h = (arm.matrix_world @ B["Head"].matrix_local).to_quaternion()
    Q0 = R0c.inverted() @ R0h
    ys, ps, rs = [], [], []
    for fr in range(f0, f1 + 1, 2):
        sc.frame_set(fr)
        Rc = (arm.matrix_world @ PB["Spine2"].matrix).to_quaternion(); Rh = (arm.matrix_world @ PB["Head"].matrix).to_quaternion()
        Dw = R0c @ (Rc.inverted() @ Rh) @ Q0.inverted() @ R0c.inverted()
        fw = Dw @ Vector((0, -1, 0)); up = Dw @ Vector((0, 0, 1))
        ys.append(math.degrees(math.atan2(fw.x, -fw.y))); ps.append(math.degrees(math.asin(max(-1, min(1, fw.z))))); rs.append(math.degrees(math.atan2(up.x, up.z)))
    pr = lambda a: f"{min(a):+5.0f}..{max(a):+5.0f}"
    print(f"CLIP {os.path.basename(f):28s} 좌우 {pr(ys)}  상하 {pr(ps)}  갸웃 {pr(rs)}")
