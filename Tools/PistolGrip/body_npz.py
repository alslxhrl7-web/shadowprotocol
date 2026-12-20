import bpy,sys,numpy as np
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=sys.argv[-2]); o=[q for q in bpy.data.objects if q.type=='MESH'][0]; me=o.data; me.calc_loop_triangles()
P=np.array([o.matrix_world@v.co for v in me.vertices]); T=np.array([t.vertices[:] for t in me.loop_triangles]); L=np.array([t.loops[:] for t in me.loop_triangles]); U=np.array([u.uv[:] for u in me.uv_layers[0].data]); N=np.array([(o.matrix_world.to_3x3()@c.vector).normalized()[:] for c in me.corner_normals])
np.savez(sys.argv[-1],P=P,T=T,U=U[L],N=N[L]); print('OK',P.shape,T.shape,len(bpy.data.objects))
