# 2026-12-15 face pass: dump <name>_final.blend mesh (A-pose rest) -> <name>_final_mesh.npz (co, tri, uv, edges, weights, bone heads)
import bpy, sys, os
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
src = args[0] if args else "final"
for name in NAMES:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_{src}.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    me = ob.data
    nv = len(me.vertices)
    co = np.zeros(nv * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    me.calc_loop_triangles()
    lt = me.loop_triangles
    tri = np.zeros(len(lt) * 3, np.int32); lt.foreach_get("vertices", tri); tri = tri.reshape(-1, 3)
    loops = np.zeros(len(lt) * 3, np.int32); lt.foreach_get("loops", loops)
    uvl = me.uv_layers.active.data; uv = np.zeros(len(uvl) * 2, np.float32); uvl.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    uv = uv[loops].reshape(-1, 3, 2)
    ed = np.zeros(len(me.edges) * 2, np.int32); me.edges.foreach_get("vertices", ed); ed = ed.reshape(-1, 2)
    gn = [g.name for g in ob.vertex_groups]
    W = np.zeros((nv, len(gn)), np.float32)
    for v in me.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    bn = [b.name for b in arm.data.bones]; bh = np.array([b.head_local[:] for b in arm.data.bones])
    print("[dump]", name, nv, len(tri), len(me.polygons), "mw", tuple(ob.matrix_world.to_translation()), tuple(arm.matrix_world.to_translation()), "uvlayers", len(me.uv_layers), "mods", [m.type for m in ob.modifiers])
    np.savez(f"{WORK}/{name}_{src}_mesh.npz", co=co, tri=tri, uv=uv, edges=ed, W=W, gnames=np.array(gn), bone_names=np.array(bn), bone_heads=bh)
