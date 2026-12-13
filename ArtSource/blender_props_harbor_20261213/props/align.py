import bpy, sys, numpy as np
from mathutils.kdtree import KDTree
a=sys.argv[sys.argv.index("--")+1:]
for pair in a:
    o_, n_ = pair.split("|")
    res=[]
    for f in (o_, n_):
        bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=f)
        o=[x for x in bpy.data.objects if x.type=="MESH"][0]; bpy.context.view_layer.update()
        res.append(np.array([(o.matrix_world@v.co)[:] for v in o.data.vertices]))
    A,Bv=res
    kd=KDTree(len(A))
    for i,p in enumerate(A): kd.insert(p,i)
    kd.balance()
    d=np.array([kd.find(p)[2] for p in Bv[::max(1,len(Bv)//3000)]])
    print("[align]", o_.split("/")[-1], "new->orig mean mm", round(d.mean()*1000,2), "p95", round(np.percentile(d,95)*1000,1), "bbmin", np.round(A.min(0),3), np.round(Bv.min(0),3), "bbmax", np.round(A.max(0),3), np.round(Bv.max(0),3))
