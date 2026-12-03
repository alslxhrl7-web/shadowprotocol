import bpy, sys
src = sys.argv[sys.argv.index("--")+1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
print("ARM", arm.name, "scale", tuple(round(v,3) for v in arm.scale), "rot", tuple(round(v,3) for v in arm.rotation_euler))
for b in arm.data.bones:
    h = arm.matrix_world @ b.head_local
    print("BONE", b.name, "parent=", b.parent.name if b.parent else None, "head=", tuple(round(v,3) for v in h), "len=", round(b.length,3))
act = arm.animation_data.action if arm.animation_data else None
print("ACTION", act.name if act else None, act.frame_range if act else None)
for o in bpy.data.objects: print("OBJ", o.name, o.type)
