import bpy, sys, numpy as np
A = sys.argv[sys.argv.index("--") + 1:]
def snap(p):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=p)
    b = bpy.data.objects["ghost7_body"]; me = b.data; n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    G = sorted(g.name for g in b.vertex_groups); gi = {g.index: g.name for g in b.vertex_groups}
    W = np.zeros((n, len(G)))
    for v in me.vertices:
        for g in v.groups: W[v.index, G.index(gi[g.group])] = g.weight
    uv = np.empty(len(me.loops) * 2); me.uv_layers[0].data.foreach_get("uv", uv)
    keys = {k.name: np.array([d.co[:] for d in k.data]) for k in me.shape_keys.key_blocks}
    arm = bpy.data.objects["Armature"]
    return dict(n=n, co=co, W=W, G=G, uv=uv, keys=keys, polys=len(me.polygons), mats=[m.name for m in me.materials], bones=len(arm.data.bones), objs=sorted(o.name for o in bpy.data.objects))
a = snap(A[0]); b = snap(A[1]); d = np.linalg.norm(a["co"] - b["co"], axis=1)
print("CMP 정점 %d/%d 면 %d/%d 뼈 %d/%d 재질 %s 물체 같음 %s | 옮긴 정점 %d 최대 %.1f mm | 허리 아래(z<0.93) 최대 %.4f mm | 웨이트 차 최대 %.5f | UV 차 최대 %.6f | 그룹 같음 %s | 셰이프 키 %s 기준 대비 차 최대 %.5f mm" % (
    a["n"], b["n"], a["polys"], b["polys"], a["bones"], b["bones"], a["mats"] == b["mats"], a["objs"] == b["objs"], int((d > 1e-5).sum()), d.max() * 1000,
    d[a["co"][:, 2] < 0.93].max() * 1000 if (a["co"][:, 2] < 0.93).any() else -1, np.abs(a["W"] - b["W"]).max(), np.abs(a["uv"] - b["uv"]).max(), a["G"] == b["G"], list(b["keys"]),
    max(np.abs((a["keys"][k] - a["co"]) - (b["keys"][k] - b["co"])).max() for k in a["keys"]) * 1000))
