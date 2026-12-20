import bpy,sys,numpy as np
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=a[0])
P=[];U=[]
for o in bpy.data.objects:
    if o.type!='MESH': continue
    me=o.data; me.calc_loop_triangles(); uv=me.uv_layers[0].data
    for t in me.loop_triangles:
        P.append([o.matrix_world@me.vertices[i].co for i in t.vertices]); U.append([uv[l].uv[:] for l in t.loops])
np.savez(a[1],P=np.array(P),U=np.array(U))
