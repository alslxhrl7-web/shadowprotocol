# 2026-12-27 도포 남은 흠(국소 고르기) + 자락 박힘(자락 웨이트를 측정값으로 다리 쪽에 맞추기)
# 사용: blender -b --factory-startup -P robe_fix10.py -- 입력.fbx 출력.fbx [SPOTS=1] [WEIGHTS=1] [STEP=0.25] [ROUNDS=6]
# 정점 수 · 순서 · UV · 재질은 그대로. SPOTS는 위치(셰이프 키에도 같은 변위)와 그 자리 법선만, WEIGHTS는 허리 아래 자락 천 정점의 웨이트만 바꾼다.
import bpy, sys, os, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
SCR = "C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7_hahoe/02_blender_work/scripts"; sys.path.insert(0, SCR)
A = sys.argv[sys.argv.index("--") + 1:]; src, dst = A[:2]
O = dict(SPOTS=0, WEIGHTS=0, STEP=0.25, ROUNDS=6, DIFF=4)
for a in A[2:]:
    k, v = a.split("=", 1); O[k] = float(v)
import g7lib_1226 as g, g7pose as gp; rc = g.rc
arm, body, hilt = g.load(src); mesh = rc.Mesh(body); me = body.data; n = len(me.vertices)
tex = os.environ["G7_TEX"]
img = bpy.data.images.load(tex); px = np.array(img.pixels[:], np.float32).reshape(img.size[1], img.size[0], 4)
fc = rc.face_colors(mesh, px); r_, g_, b_ = fc[:, 0], fc[:, 1], fc[:, 2]
pm = np.array([p.material_index for p in me.polygons])
blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6) & (pm == 0)
W = np.array(body.matrix_world); Wi = np.linalg.inv(W); X0 = mesh.PW @ W[:3, :3].T + W[:3, 3]; X = X0.copy()
cb = np.zeros(mesh.nW); cnt = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): np.add.at(cb, p, float(blue[fi])); np.add.at(cnt, p, 1)
cloth_v = (cb / np.maximum(cnt, 1) > 0.5) & (np.abs(X0[:, 0]) < 0.50) & (X0[:, 2] > 0.58)
cloth_f = np.array([blue[fi] and cloth_v[p].all() for fi, p in enumerate(mesh.wpolys)])
m0 = np.ones(mesh.nW, bool)
for fi, p in enumerate(mesh.wpolys):
    if pm[fi] != 0: m0[p] = False
ss = lambda e0, e1, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - e0) / (e1 - e0), 0, 1))

# ------------------------------------------------------------ 남은 흠: 국소 고르기
if O["SPOTS"] > 0:
    SP = [("왼 소매 끝 아래", lambda p: (p[:, 0] > 0.40) & (p[:, 0] < 0.475) & (p[:, 2] > 1.32) & (p[:, 2] < 1.40), 10, 0.022, 0.0006, 10),
          ("어깨 뒤 솔기(왼)", lambda p: (p[:, 0] > 0.10) & (p[:, 0] < 0.36) & (p[:, 2] > 1.39) & (p[:, 2] < 1.52) & (p[:, 1] > 0.0), 40, 0.022, 0.0005, 24),
          ("어깨 뒤 솔기(오른)", lambda p: (p[:, 0] < -0.10) & (p[:, 0] > -0.36) & (p[:, 2] > 1.39) & (p[:, 2] < 1.52) & (p[:, 1] > 0.0), 40, 0.022, 0.0005, 24),
          ("앞 고름 매듭", lambda p: (np.abs(p[:, 0]) < 0.15) & (p[:, 2] > 1.13) & (p[:, 2] < 1.37) & (p[:, 1] < 0.0), 50, 0.016, 0.0006, 8)]
    for name, box, K, rad, thr, iters in SP:
        if os.environ.get('G7_SPOTS') and os.environ['G7_SPOTS'] not in name: continue
        inb = box(X0) & m0
        rough = np.linalg.norm(X - mesh.lap(X), axis=1)
        def sharpness(Xa):
            t = mesh.tris; fn = np.cross(Xa[t[:, 1]] - Xa[t[:, 0]], Xa[t[:, 2]] - Xa[t[:, 0]]); fn /= np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
            Nv = mesh.normals(Xa); sh = np.zeros(mesh.nW)
            for k_ in range(3): np.maximum.at(sh, t[:, k_], np.degrees(np.arccos(np.clip((fn * Nv[t[:, k_]]).sum(1), -1, 1))))
            return sh
        sh0 = sharpness(X); rr = np.where(inb, sh0, 0); thr = thr * 40000      # 문턱: 꺾임 각(도)
        seeds = [i for i in np.argsort(-rr)[:K] if rr[i] > thr]
        if not seeds: print("SPOT %s: 문턱 %.1fmm 넘는 곳 없음(최대 %.2fmm)" % (name, thr * 1000, rr.max() * 1000)); continue
        w = np.zeros(mesh.nW)
        for s_ in seeds: w = np.maximum(w, 1 - ss(rad * 0.45, rad, np.linalg.norm(X0 - X0[s_], axis=1)))
        w *= m0; sel = w > 0.5; before = rough[sel]
        for it in range(int(iters)): X += w[:, None] * 0.5 * (mesh.lap(X) - X)
        sh1 = sharpness(X)
        print("   꺾임 각(씨앗) 평균 %.0f° → %.0f° · 최대 %.0f° → %.0f° | 이 흠에서 옮긴 거리 최대 %.1f mm" % (sh0[seeds].mean(), sh1[seeds].mean(), sh0[seeds].max(), sh1[seeds].max(), (np.linalg.norm(X - X0, axis=1) * (w > 0)).max() * 1000))
        after = np.linalg.norm(X - mesh.lap(X), axis=1)[sel]
        print("SPOT %s: 씨앗 %d곳 · 정점 %d | 거칠기 평균 %.2f → %.2f mm · 최대 %.2f → %.2f mm | 옮긴 거리 최대 %.1f mm | 중심 %s" % (
            name, len(seeds), int(sel.sum()), before.mean() * 1000, after.mean() * 1000, before.max() * 1000, after.max() * 1000,
            np.linalg.norm(X - X0, axis=1).max() * 1000, np.round(X0[seeds].mean(0), 3).tolist()))
    DL = ((X - X0) @ Wi[:3, :3].T)[mesh.inv]
    c = np.empty(n * 3); me.vertices.foreach_get("co", c); L0 = c.reshape(-1, 3)
    for kb in (me.shape_keys.key_blocks if me.shape_keys else []):
        c = np.empty(n * 3); kb.data.foreach_get("co", c); kb.data.foreach_set("co", (c.reshape(-1, 3) + DL).ravel())
    me.vertices.foreach_set("co", (L0 + DL).ravel()); me.update()
    if me.has_custom_normals:
        nl = len(me.loops); old = np.empty(nl * 3); me.corner_normals.foreach_get("vector", old); old = old.reshape(-1, 3)
        lv = np.empty(nl, np.int32); me.loops.foreach_get("vertex_index", lv)
        Nw = mesh.normals(X)
        for it in range(2): Nw = mesh.lap(Nw) * 0.5 + Nw * 0.5; Nw /= np.maximum(np.linalg.norm(Nw, axis=1, keepdims=True), 1e-12)
        Nl = Nw @ W[:3, :3]; Nl /= np.maximum(np.linalg.norm(Nl, axis=1, keepdims=True), 1e-12)
        mv = (np.linalg.norm(X - X0, axis=1) > 0.0001).astype(float)
        for it in range(3): mv = np.maximum(mv, mesh.lap(mv))
        wl = np.clip(mv * 2, 0, 1)[mesh.inv][lv][:, None]; new = old * (1 - wl) + Nl[mesh.inv][lv] * wl
        new /= np.maximum(np.linalg.norm(new, axis=1, keepdims=True), 1e-12)
        me.normals_split_custom_set(new.tolist()); me.update()
        print("NORMALS 다시 넣은 모서리 %d / %d" % (int((wl[:, 0] > 0.5).sum()), nl))
    print("MOVED 정점 %d · 최대 %.1f mm | 허리 아래(z<0.93) 이동 최대 %.3f mm" % (int((np.linalg.norm(X - X0, axis=1) > 1e-5).sum()), np.linalg.norm(X - X0, axis=1).max() * 1000, np.linalg.norm(X - X0, axis=1)[X0[:, 2] < 0.93].max() * 1000))

# ------------------------------------------------------------ 자락 박힘: 웨이트 맞추기
if O["WEIGHTS"] > 0:
    touch = np.zeros(mesh.nW, bool)
    for fi, p in enumerate(mesh.wpolys):
        if cloth_f[fi]: touch[p] = True
    bodyv = m0 & ~touch
    region = np.where(X0[:, 2] < 0.93, 0, np.where(np.abs(X0[:, 0]) > 0.50, 1, 2)); bodyv &= region < 2
    S = g.samples(); ks = sorted(S)
    def pick(f, k):
        c = [x for x in ks if f(S[x])]; return c[::max(1, len(c) // k)][:k]
    sets = {"서기": pick(lambda s: s["state"] == "stand" and s["speed"] < 0.05 and s["crouch"] < 0.1, 3),
            "걷기": pick(lambda s: s["crouch"] < 0.1 and 1.5 < s["speed"] < 3.2, 6),
            "달리기": pick(lambda s: s["crouch"] < 0.1 and s["speed"] > 4.5, 6),
            "웅크려 걷기": pick(lambda s: s["crouch"] > 0.9 and s["speed"] > 0.5, 6),
            "앉기": pick(lambda s: s["crouch"] > 0.9 and s["speed"] < 0.05, 3)}
    tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if cloth_f[fi]]
    bidx = np.nonzero(bodyv)[0]
    G, Wt = rc.read_weights(body); Ww = Wt[mesh.first].copy(); Wbody = Ww.copy()
    low = cloth_v & (X0[:, 2] < 0.97); fall = np.clip((0.95 - X0[:, 2]) / 0.10, 0, 1)
    def measure():
        res = {}; T = np.zeros_like(Ww); D = np.zeros(mesh.nW); Dm = np.zeros(mesh.nW)
        for name, kk in sets.items():
            cnt_ = np.zeros(2)
            for k in kk:
                gp.apply_sample(arm, S[k]); bpy.context.view_layer.update()
                P = g.posed(body)[mesh.first]; Nd = mesh.normals(P)
                bvh = BVHTree.FromPolygons([Vector(p) for p in P], tris)
                for v in bidx:
                    o = Vector(P[v]); d = Vector(-Nd[v]); hit = bvh.ray_cast(o + d * 0.002, d, 0.03)
                    if hit[0] is None: continue
                    cnt_[region[v]] += 1
                    if region[v] == 0:
                        dep = hit[3] + 0.002
                        for c_ in tris[hit[2]]:
                            if low[c_]: T[c_] += dep * Wbody[v]; D[c_] += dep; Dm[c_] = max(Dm[c_], dep)
            res[name] = cnt_ / len(kk)
        return res, T, D, Dm
    def show(tag, res): print("WPIERCE %s | " % tag + " · ".join("%s 다리 %.0f 팔 %.0f" % (k, v[0], v[1]) for k, v in res.items()))
    legsum = lambda res: sum(v[0] for v in res.values())
    def write(Wnew):
        ch = np.nonzero(np.abs(Wnew - Wcur).max(1) > 1e-5)[0]
        Wt2 = Wnew[mesh.inv]; chg = np.nonzero(np.isin(mesh.inv, ch))[0]
        rc.write_weights(body, Wt2, chg); return len(ch)
    Wcur = Ww.copy(); res, T, D, Dm = measure(); show("기준", res); base = res; best = (legsum(res), Wcur.copy(), res)
    for rnd in range(int(O["ROUNDS"])):
        sel = D > 0
        if not sel.any(): break
        alpha = np.zeros(mesh.nW); alpha[sel] = np.clip(O["STEP"] * Dm[sel] / 0.03, 0.04, O["STEP"])
        tg = T[sel] / D[sel][:, None]; tg /= np.maximum(tg.sum(1, keepdims=True), 1e-9)
        dW = np.zeros_like(Wcur); dW[sel] = alpha[sel][:, None] * (tg - Wcur[sel]); d0 = dW.copy()
        for it in range(int(O["DIFF"])): dW = np.where(low[:, None], 0.5 * dW + 0.5 * mesh.lap(dW), 0)
        dW = (0.5 * d0 + dW) * (low * fall)[:, None]
        Wnew = rc.limit4(Wcur + dW); nch = write(Wnew); Wcur = Wnew
        res, T, D, Dm = measure(); show("%d회(바꾼 정점 %d)" % (rnd + 1, nch), res)
        ok = res["앉기"][0] <= base["앉기"][0] + 2 and res["서기"][0] <= base["서기"][0] + 3.01 and sum(v[1] for v in res.values()) <= sum(v[1] for v in base.values()) * 1.08
        if ok and legsum(res) < best[0]: best = (legsum(res), Wcur.copy(), res)
        elif legsum(res) > best[0] * 1.15: break
    nch = write(best[1]); Wcur = best[1]
    dmax = np.abs(best[1] - Ww).max(1)
    print("WBEST 다리 합 %.0f → %.0f | 바꾼 자락 정점 %d · 웨이트 변화 최대 %.2f 평균 %.3f" % (legsum(base), best[0], int((dmax > 1e-4).sum()), dmax.max(), dmax[dmax > 1e-4].mean() if (dmax > 1e-4).any() else 0))
    show("최종", best[2])
    for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()

print("KEYS", [k.name for k in me.shape_keys.key_blocks] if me.shape_keys else None, "VERTS", n)
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=dst, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
print("EXPORTED", dst)
