# 2026-12-15 clothes pass: write smoothed clothes vertices (<n>_cl_co.npy, same vertex order, weights untouched) + textures
# from <texdir> into a copy of <n>_final.blend -> <outdir>/<n>_final.blend. Head vertices are frozen in cl_mesh.py.
# usage: blender -b --factory-startup --python cl_apply.py -- <texdir> <outdir> [names...]
import bpy, sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE))
from ep_lib import *
a = sys.argv[sys.argv.index("--") + 1:]
texdir, outdir = a[0], a[1]; names = a[2:] or NAMES
SRC = os.environ.get("CL_SRC", "final_pre_clothes")
os.makedirs(outdir, exist_ok=True)
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{n}_{SRC}.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH")
    co = np.load(f"{HERE}/{n}_cl_co.npy")
    assert len(co) == len(ob.data.vertices), (n, len(co), len(ob.data.vertices))
    ob.data.vertices.foreach_set("co", co.ravel()); ob.data.update()
    if ob.data.has_custom_normals:
        bpy.context.view_layer.objects.active = ob; bpy.ops.mesh.customdata_custom_splitnormals_clear()
    m = ob.data.materials[0]; nt = m.node_tree
    for nd in nt.nodes:
        if nd.type == "TEX_IMAGE" and nd.image:
            fn = os.path.basename(nd.image.filepath)
            p = f"{texdir}/{fn}"
            if os.path.exists(p):
                nd.image.filepath = p; nd.image.reload()
            print("[clapply]", n, fn, "->", p if os.path.exists(p) else "(kept)")
    bpy.ops.wm.save_as_mainfile(filepath=f"{outdir}/{n}_final.blend")
