import bpy, sys, json
argv=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=argv[0])
arm=[o for o in bpy.data.objects if o.type=='ARMATURE'][0]
me=[o for o in bpy.data.objects if o.type=='MESH'][0]
out={'bones':{b.name:[list(arm.matrix_world@b.head_local),list(arm.matrix_world@b.tail_local),list(arm.matrix_world.to_3x3()@b.z_axis)] for b in arm.data.bones}}
gi={g.index:g.name for g in me.vertex_groups}
out['P']=[list(me.matrix_world@v.co) for v in me.data.vertices]
out['N']=[list((me.matrix_world.to_3x3()@v.normal).normalized()) for v in me.data.vertices]
out['W']=[{gi[g.group]:g.weight for g in v.groups if g.weight>0} for v in me.data.vertices]
out['E']=[list(e.vertices) for e in me.data.edges]
out['F']=[list(p.vertices) for p in me.data.polygons]
json.dump(out,open(argv[1],'w'))
