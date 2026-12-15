# 2026-12-15 face pass: Blender. <n>_final_pre_face.blend + clothes-smoothed co (<n>_smooth_co.npy) ->
# subdivide the face region twice (UV + vertex weights interpolated), triangulate, max 4 influences -> <n>_sub.blend
import bpy, bmesh, sys, os
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
from face_landmarks import region_w
names = (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []) or NAMES
for name in names:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_final_pre_face.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    me = ob.data
    nco = np.load(f"{WORK}/{name}_smooth_co.npy"); me.vertices.foreach_set("co", nco.ravel()); me.update()
    hy = arm.data.bones["Head"].head_local.y
    co = nco.reshape(-1, 3)
    me.calc_normals_split() if hasattr(me, "calc_normals_split") else None
    vn = np.array([v.normal[:] for v in me.vertices])
    r = region_w(name, co[:, 0], co[:, 2], WORK)
    vsel = (r < 1.35) & (co[:, 1] < hy) & (vn[:, 1] < 0.1)
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_mode(type="FACE"); bpy.ops.mesh.select_all(action="DESELECT")
    bm = bmesh.from_edit_mesh(me); bm.verts.ensure_lookup_table()
    nf = 0
    for f in bm.faces:
        if all(vsel[v.index] for v in f.verts): f.select = True; nf += 1
    bmesh.update_edit_mesh(me)
    bpy.ops.mesh.subdivide(number_cuts=2, smoothness=0.0, quadcorner="INNERVERT")
    bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.quads_convert_to_tris(quad_method="BEAUTY", ngon_method="BEAUTY")
    bpy.ops.object.mode_set(mode="OBJECT")
    # max 4 influences + normalise (new verts got interpolated weights)
    bad = 0
    for v in me.vertices:
        gs = sorted([(g.weight, g.group) for g in v.groups], reverse=True)
        if len(gs) > 4 or abs(sum(w for w, _ in gs) - 1) > 1e-3:
            keep = [(w, g) for w, g in gs[:4] if w > 0.004]; s = sum(w for w, _ in keep) or 1
            for w, g in gs: ob.vertex_groups[g].remove([v.index])
            for w, g in keep: ob.vertex_groups[g].add([v.index], w / s, "REPLACE")
            bad += 1
    print(f"[sub] {name} faces selected {nf} -> verts {len(me.vertices)} tris {len(me.polygons)} reweighted {bad}")
    bpy.ops.wm.save_as_mainfile(filepath=f"{WORK}/{name}_sub.blend")
