# compare ghost7_body of two FBX files; vertices listed in report["sheath_ids"] are allowed to move. args: -- a.fbx b.fbx report.json
import bpy, sys, json, numpy as np
A = sys.argv[sys.argv.index("--") + 1:]; ids = np.array(json.load(open(A[2]))["sheath_ids"])
def snap(p):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=p)
    b = bpy.data.objects["ghost7_body"]; me = b.data; n = len(me.vertices)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    G = sorted(g.name for g in b.vertex_groups); gi = {g.index: g.name for g in b.vertex_groups}; W = np.zeros((n, len(G)))
    for v in me.vertices:
        for g in v.groups: W[v.index, G.index(gi[g.group])] = g.weight
    uv = np.empty(len(me.loops) * 2); me.uv_layers[0].data.foreach_get("uv", uv)
    keys = {k.name: np.array([d.co[:] for d in k.data]) for k in me.shape_keys.key_blocks}
    fv = [tuple(p.vertices) for p in me.polygons]
    cn = np.array([c.vector[:] for c in me.corner_normals]); lv = np.array([l.vertex_index for l in me.loops])
    return dict(n=n, co=co, W=W, G=G, uv=uv, keys=keys, fv=fv, cn=cn, lv=lv, mats=[m.name for m in me.materials], bones=len(bpy.data.objects["Armature"].data.bones), objs=sorted(o.name for o in bpy.data.objects))
a = snap(A[0]); b = snap(A[1]); d = np.linalg.norm(a["co"] - b["co"], axis=1); rest = np.ones(a["n"], bool); rest[ids] = False
keep = rest[a["lv"]]; nd = np.degrees(np.arccos(np.clip((a["cn"] * b["cn"]).sum(1), -1, 1)))
print("CMPBODY 정점 %d/%d 면 같음 %s 뼈 %d/%d 재질 같음 %s | 칼집 조각 정점 %d개 중 옮긴 것 %d | 칼집 밖 정점 중 옮긴 것 %d (최대 %.5f mm) | 웨이트 차 최대 %.5f | UV 차 최대 %.6f | 그룹 같음 %s | 셰이프 키 %s 기준 대비 차 최대 %.5f mm | 칼집 밖 법선 차 최대 %.3f도 | 물체 %s → %s" % (
    a["n"], b["n"], a["fv"] == b["fv"], a["bones"], b["bones"], a["mats"] == b["mats"], len(ids), int((d[ids] > 1e-6).sum()), int((d[rest] > 1e-6).sum()), d[rest].max() * 1000,
    np.abs(a["W"] - b["W"]).max(), np.abs(a["uv"] - b["uv"]).max(), a["G"] == b["G"], list(b["keys"]),
    max(np.abs((a["keys"][k] - a["co"]) - (b["keys"][k] - b["co"])).max() for k in a["keys"]) * 1000, nd[keep].max(), a["objs"], b["objs"]))
