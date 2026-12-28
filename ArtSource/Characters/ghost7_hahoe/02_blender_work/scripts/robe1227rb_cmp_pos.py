# position-matched comparison of ghost7_body between two FBX files (vertex order may differ).
# reports: original vertices that have no twin in the new mesh (by region), and max weight / UV / shape-key / normal difference of the twins.
import bpy, sys, numpy as np
A = sys.argv[sys.argv.index("--") + 1:]
def load(p):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=p)
    out = {}
    for o in bpy.data.objects:
        if o.type != "MESH": continue
        me = o.data; gi = {g.index: g.name for g in o.vertex_groups}
        P = np.array([v.co[:] for v in me.vertices]); W = [tuple(sorted((gi[g.group], round(g.weight, 4)) for g in v.groups if g.weight > 1e-4)) for v in me.vertices]
        SK = {k.name: np.array([d.co[:] for d in k.data]) - P for k in me.shape_keys.key_blocks[1:]} if me.shape_keys else {}
        cn = np.array([c.vector[:] for c in me.corner_normals]); uv = np.array([d.uv[:] for d in me.uv_layers[0].data]); lv = np.array([l.vertex_index for l in me.loops])
        fc = np.array([p.center[:] for p in me.polygons]); lf = np.repeat(np.arange(len(me.polygons)), [p.loop_total for p in me.polygons])
        out[o.name] = dict(P=P, W=W, SK=SK, cn=cn, uv=uv, lv=lv, fc=fc, lf=lf, nf=len(me.polygons), mats=[m.name for m in me.materials], bones=sorted(gi.values()))
    return out
a = load(A[0]); b = load(A[1]); R5 = lambda p: tuple(np.round(np.asarray(p) * 1e5).astype(int).tolist())
for name in a:
    if name not in b: print("##CMP", name, "없어짐"); continue
    x, y = a[name], b[name]
    if name != "ghost7_body":
        same = len(x["P"]) == len(y["P"]) and np.abs(x["P"] - y["P"]).max() < 1e-6 and np.abs(x["uv"] - y["uv"]).max() < 1e-6 and x["W"] == y["W"]
        print("##CMP", name, "정점", len(x["P"]), len(y["P"]), "동일" if same else "다름"); continue
    idx = {}
    for i, p in enumerate(y["P"]): idx.setdefault(R5(p), []).append(i)
    gone = []; wd = 0; skd = 0.0; nwd = 0
    for i, p in enumerate(x["P"]):
        c = idx.get(R5(p))
        if not c: gone.append(i); continue
        if not any(y["W"][j] == x["W"][i] for j in c):
            nwd += 1; j = c[0]; da = dict(x["W"][i]); db = dict(y["W"][j]); wd = max(wd, max(abs(da.get(k, 0) - db.get(k, 0)) for k in set(da) | set(db)))
        for k in x["SK"]: skd = max(skd, min(np.abs(x["SK"][k][i] - y["SK"][k][j]).max() for j in c))
    G = x["P"][gone]; reg = lambda q: "소매끝L" if q[0] > 0.33 and q[2] > 1.2 else "소매끝R" if q[0] < -0.33 and q[2] > 1.2 else "어깨뒤" if 0.10 < abs(q[0]) < 0.36 and 1.39 < q[2] < 1.53 and q[1] > -0.01 else "가슴" if abs(q[0]) < 0.19 and 1.12 < q[2] < 1.41 and q[1] < -0.03 else "허리가시" if 0.99 < q[2] < 1.18 else "기타"
    cnt = {}
    for q in G: cnt[reg(q)] = cnt.get(reg(q), 0) + 1
    print("##CMP ghost7_body 정점", len(x["P"]), "→", len(y["P"]), "면", x["nf"], "→", y["nf"], "| 제자리에 없는 원래 정점", len(gone), cnt)
    for q in [q for q in G if reg(q) == "기타"][:15]: print("##CMP   기타:", np.round(q, 3).tolist())
    print("##CMP 제자리 정점의 웨이트 다른 개수", nwd, "최대 차 %.4f" % wd, "| 셰이프 키 최대 차 %.6f" % skd, "| 셰이프 키", list(x["SK"]), list(y["SK"]), "| 뼈 묶음 같음", x["bones"] == y["bones"], "| 재질", x["mats"], y["mats"])
    # corner UV / normal by (vertex position, face centre)
    kb = {}
    for li in range(len(y["lv"])): kb[(R5(y["P"][y["lv"][li]]), R5(y["fc"][y["lf"][li]]))] = li
    n = 0; miss = 0; uvd = 0.0; nd = 0.0; nbig = 0; where = {}
    for li in range(len(x["lv"])):
        j = kb.get((R5(x["P"][x["lv"][li]]), R5(x["fc"][x["lf"][li]])))
        if j is None: miss += 1; continue
        n += 1; uvd = max(uvd, float(np.abs(x["uv"][li] - y["uv"][j]).max())); ang = float(np.degrees(np.arccos(np.clip(np.dot(x["cn"][li], y["cn"][j]), -1, 1)))); nd = max(nd, ang)
        if ang > 1.0: nbig += 1; r_ = reg(x["P"][x["lv"][li]]); where[r_] = where.get(r_, 0) + 1
    print("##CMP 같은 면 모서리", n, "/", len(x["lv"]), "(없어진 모서리", miss, ") UV 최대 차 %.6f" % uvd, "법선 최대 차 %.2f도" % nd, "1도 넘는 모서리", nbig, where)
