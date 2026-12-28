import bpy, sys, json, bmesh, numpy as np
sys.path.insert(0, r"D:/Temp/claude/s/295217321348/scratchpad/kr10/rb"); import rlib
A = sys.argv[sys.argv.index("--") + 1:]; FBX, OUT, TAG = A[:3]; views = A[3].split(","); modes = A[4].split(",")
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
body = bpy.data.objects["ghost7_body"]; me = body.data
if "stats" in modes:
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
    P = np.array([v.co[:] for v in bm.verts]); M = np.array(body.matrix_world); P = P @ M[:3, :3].T + M[:3, 3]
    bnd = [e for e in bm.edges if e.is_boundary]; print("##STAT verts", len(bm.verts), "faces", len(bm.faces), "boundary edges", len(bnd), "nonmanifold", sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary))
    bv = np.array(sorted({v.index for e in bnd for v in e.verts}))
    for nm, box in (("왼소매", lambda p: (p[:, 0] > 0.30) & (p[:, 0] < 0.56)), ("오른소매", lambda p: (p[:, 0] < -0.30) & (p[:, 0] > -0.56)), ("고름", lambda p: (np.abs(p[:, 0]) < 0.16) & (p[:, 2] > 1.10) & (p[:, 2] < 1.40) & (p[:, 1] < 0))):
        m = box(P[bv]); q = P[bv][m]; print("##STAT", nm, "경계 정점", int(m.sum()), "x", np.round([q[:, 0].min(), q[:, 0].max()], 3).tolist() if m.any() else None, "x 히스토", np.histogram(q[:, 0], bins=8)[0].tolist() if m.any() else None)
    gi = {g.index: g.name for g in body.vertex_groups}
    def wsum(mask):
        acc = {}
        for i in np.nonzero(mask)[0]:
            for g in me.vertices[i].groups: acc[gi[g.group]] = acc.get(gi[g.group], 0) + g.weight
        return {k: round(v / mask.sum(), 2) for k, v in sorted(acc.items(), key=lambda kv: -kv[1])[:6]}
    for nm, mk in (("왼소매 끝 0.38<x<0.50", (P[:, 0] > 0.38) & (P[:, 0] < 0.50) & (P[:, 2] > 1.25)), ("고름 상자", (np.abs(P[:, 0]) < 0.12) & (P[:, 2] > 1.13) & (P[:, 2] < 1.37) & (P[:, 1] < -0.08))):
        print("##STAT", nm, "정점", int(mk.sum()), "웨이트 평균", wsum(mk))
    # x-slices of the left arm: radius profile (sleeve vs forearm)
    for x0 in np.arange(0.30, 0.62, 0.02):
        m = (P[:, 0] > x0) & (P[:, 0] < x0 + 0.02) & (P[:, 2] > 1.2)
        if m.sum() > 3:
            c = P[m][:, 1:].mean(0); r = np.linalg.norm(P[m][:, 1:] - c, axis=1); print("##SLICE x %.2f n %d r min %.3f p50 %.3f max %.3f c(y,z) %.3f %.3f" % (x0, m.sum(), r.min(), np.median(r), r.max(), c[0], c[1]))
    bm.free()
sc, cam = rlib.scene()
for mode in modes:
    if mode == "stats": continue
    if mode == "tex": rlib.tex_mats()
    else:
        cm = rlib.clay(mode == "wire")
        for o in bpy.data.objects:
            if o.type == "MESH": o.data.materials.clear(); o.data.materials.append(cm)
    for v in views:
        t, az, el, d = rlib.VIEWS[v]; rlib.shot(cam, t, az, el, d, f"{OUT}/{TAG}_{mode}_{v}.png")
