# 2026-12-27 도포(두루마기) 메시 다듬기 + 소매 끝 넓히기 (Fable 9차 평가: 소매 끝이 팔 보호대에 파묻힘, 울퉁불퉁한 덩어리 · 찢긴 가장자리)
# 실측(고치기 전): 소매 반지름 중앙 7.2cm < 팔꿈치 보호대 7.9~10.0cm, 소매 끝 들쭉날쭉, 어깨 솔기 · 고름 · 허리 뒤에 뾰족한 조각.
# 하는 일(위치만 바꾼다. 정점 수 · 순서 · UV · 웨이트 · 재질 그대로, 셰이프 키에도 같은 변위):
#   ① 뾰족한 조각 누르기: 이웃 평균에서 SPIKE 넘게 튀어나온 도포 정점을 이웃 평균 쪽으로
#   ② 고르기: 부피가 줄지 않는 고르기(Taubin λ/μ)를 허리 위 도포(몸통 · 소매 · 옷깃)에. 갑옷과 붙은 솔기 정점은 고정
#   ③ 소매 끝 곧게: 팔 축 둘레 각도마다 소매 끝 위치를 재서 한 평면으로
#   ④ 소매 넓히기: 둘레 +GIRTH(기본 2cm = 반지름 +3.2mm)에 더해, 끝 쪽은 보호대 반지름 + CLEAR 이상이 되게 벌린다(어깨 쪽으로 서서히 0)
#   허리 아래 자락(z < Z0)은 건드리지 않는다 → 8차에 고친 앉기 · 웅크려 걷기 아랫단 모양과 웨이트가 그대로다.
# 사용: blender -b --factory-startup -P robe_polish_1227.py -- 입력.fbx 출력.fbx [GIRTH=0.02 CLEAR=0.004 ITER=300 ...]
import bpy, sys, os, math, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
A = sys.argv[sys.argv.index("--") + 1:]; src, dst = A[:2]
P = dict(GIRTH=0.02,      # 소매 둘레를 넓히는 양(m)
         CLEAR=0.004,     # 소매 끝이 보호대 겉면보다 바깥에 있어야 하는 여유(m)
         FLARE_MAX=0.030, # 보호대를 덮으려고 더 벌리는 양의 상한(m)
         ITER=300, LAM=0.5, MU=-0.505,  # 고르기 횟수와 세기
         SPIKE=0.005,     # 이웃 평균에서 이만큼(m) 넘게 튀어나오면 조각으로 본다
         Z0=0.93, Z1=1.00,             # 이 높이 사이에서 「그대로 → 고르기」로 넘어간다(허리 아래 자락 보호)
         CUFF=0.35,       # 소매 끝을 곧게 맞추는 구간(아래팔 길이 비율)
         RES=0.001, PRESS=120,        # 남은 덩어리 누르기: 문턱(m)과 횟수
         BAND=0.003,      # 소매 끝 바로 아래 팔 겉면의 찢긴 조각 누르기 문턱(m, 보호대 모서리는 이보다 작아 그대로)
         RINGS=16,        # 쪽빛 천에서 이만큼(모서리 수) 안에 있는 몸통 정점까지 옷으로 본다(동정 · 고름 · 허리띠)
         TEX="")          # 바탕색 텍스처 경로(도포 판정용)
for a in A[2:]:
    k, v = a.split("=", 1); P[k] = v if k == "TEX" else float(v)
import robe_clean as rc
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); body = bpy.data.objects["ghost7_body"]; me = body.data; n = len(me.vertices)
mesh = rc.Mesh(body); W = np.array(body.matrix_world); Wi = np.linalg.inv(W)
X0 = mesh.PW @ W[:3, :3].T + W[:3, 3]; X = X0.copy()
def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ---- 도포 판정(바탕색이 쪽빛인 면) — robe_clean.py와 같은 기준
tex = P["TEX"] or os.path.join(os.path.dirname(src), "Textures", "ghost7_base_color.png")
img = bpy.data.images.load(tex); px = np.array(img.pixels[:], np.float32).reshape(img.size[1], img.size[0], 4)
fc = rc.face_colors(mesh, px); r_, g_, b_ = fc[:, 0], fc[:, 1], fc[:, 2]
blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6)
blue &= np.array([p.material_index for p in me.polygons]) == 0   # 머리(탈) 재질은 다른 텍스처를 쓴다 → 도포가 아니다(2026-12-27 첫 시험에서 탈이 뭉개졌다)
cb = np.zeros(mesh.nW); cnt = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): np.add.at(cb, p, float(blue[fi])); np.add.at(cnt, p, 1)
frac = cb / np.maximum(cnt, 1); blue_v = frac > 0.5
e0, e1 = mesh.edges[:, 0], mesh.edges[:, 1]
# 옷(다듬을 범위) = 본체 덩어리의 몸 재질 정점 가운데 허리 위 몸통 · 위팔 구간. 쪽빛 천뿐 아니라 그 위에 그려진 어깨 판 · 동정(흰 깃) · 고름 · 허리띠도 같은 겉면이라 함께 다듬는다
#   (2026-12-27 두 색 렌더로 확인: 찢긴 조각은 쪽빛/비쪽빛 경계에 몰려 있었고, 쪽빛만 고르면 경계가 고정돼 그대로 남았다).
#   허리 아래 자락(앞 · 뒤 판은 따로 떨어진 덩어리)과 칼집은 덩어리째 뺀다 → 8차에 고친 앉기 · 웅크려 걷기 모양 그대로.
parent = np.arange(mesh.nW)
def find(x):
    while parent[x] != x: parent[x] = parent[parent[x]]; x = parent[x]
    return x
for a_, b_ in mesh.edges:
    ra_, rb_ = find(a_), find(b_)
    if ra_ != rb_: parent[ra_] = rb_
root = np.array([find(i) for i in range(mesh.nW)]); ur, uc = np.unique(root, return_counts=True); main = root == ur[np.argmax(uc)]
m0 = np.ones(mesh.nW, bool)
for fi, p in enumerate(mesh.wpolys):
    if me.polygons[fi].material_index != 0: m0[p] = False
near = blue_v.copy()
for it in range(int(P["RINGS"])):
    nx = near.copy(); np.logical_or.at(nx, e0, near[e1]); np.logical_or.at(nx, e1, near[e0]); near = nx
ax = np.abs(X[:, 0]); z = X[:, 2]
# 소매 끝: 팔꿈치 근처까지의 쪽빛 천만 본다(아래팔 보호대의 푸른 발광 줄무늬는 쪽빛으로 잡히므로 뺀다)
xend = {}; armrad = np.full(mesh.nW, 9.0)
for s_, nm in ((1.0, "Left"), (-1.0, "Right")):
    Bn = arm.data.bones; sh_ = np.array(arm.matrix_world @ Bn[nm + "Arm"].head_local); el_ = np.array(arm.matrix_world @ Bn[nm + "ForeArm"].head_local); hd_ = np.array(arm.matrix_world @ Bn[nm + "Hand"].head_local)
    if (el_[0] > 0) != (s_ > 0): s_ = -s_
    lim = abs(el_[0]) + 0.3 * abs(hd_[0] - el_[0])
    side = np.sign(X[:, 0]) == np.sign(el_[0])
    xend[float(np.sign(el_[0]))] = float(np.percentile(ax[blue_v & main & side & (z > 1.2) & (ax < lim)], 98))
    dd = el_ - sh_; dd /= np.linalg.norm(dd); rr = X - sh_; pr = rr - np.outer(rr @ dd, dd); armrad[side] = np.linalg.norm(pr, axis=1)[side]
xe = np.where(X[:, 0] < 0, xend[-1.0], xend[1.0])
robe = main & m0 & (z > P["Z0"]) & (((ax <= 0.20) & near & (z < 1.60)) | ((ax > 0.17) & (ax < xe + 0.004) & (armrad < 0.17)))
print("SLEEVE END x", xend)
pin = np.zeros(mesh.nW, bool); np.logical_or.at(pin, e0, ~robe[e1]); np.logical_or.at(pin, e1, ~robe[e0]); pin &= robe
pin |= robe & (z < P["Z0"] + 0.002)
ring = np.zeros(mesh.nW, bool); np.logical_or.at(ring, e0, pin[e1]); np.logical_or.at(ring, e1, pin[e0])
wgt = robe.astype(float) * ss(P["Z0"], P["Z1"], z); wgt[pin] = 0; wgt[ring & ~pin] *= 0.5
print("ROBE", int(robe.sum()), "SMOOTHED", int((wgt > 0).sum()), "PINNED", int((robe & pin).sum()))
def rough(Xa, m): return np.linalg.norm(Xa - mesh.lap(Xa), axis=1)[m]
if "DEBUG" in P:
    bx = (ax < 0.09) & (z > 1.26) & (z < 1.40) & (X[:, 1] < -0.10); dev = np.linalg.norm(X - mesh.lap(X), axis=1)
    print("DEBUG knot box n", int(bx.sum()), "main", int((bx & main).sum()), "m0", int((bx & m0).sum()), "near", int((bx & near).sum()), "robe", int((bx & robe).sum()), "pin", int((bx & pin).sum()), "wgt>0.5", int((bx & (wgt > 0.5)).sum()), "rough>3mm", int((bx & (dev > 0.003)).sum()), "of which robe", int((bx & (dev > 0.003) & robe).sum()), "y range", X[bx, 1].min().round(3), X[bx, 1].max().round(3), "roots", np.unique(root[bx], return_counts=True)[1])
act = wgt > 0.5; print("GARMENT bbox", X[robe].min(0).round(2), X[robe].max(0).round(2)); rb = rough(X, act); print("ROUGH before mean(mm) %.2f p95 %.2f max %.1f" % (rb.mean() * 1e3, np.percentile(rb, 95) * 1e3, rb.max() * 1e3))

# ---- ① 뾰족한 조각 누르기
for it in range(4):
    Lp = mesh.lap(X); d = np.linalg.norm(X - Lp, axis=1); k = ss(P["SPIKE"], P["SPIKE"] * 2, d) * wgt
    X += (Lp - X) * (0.85 * k)[:, None]
    if it == 0: print("SPIKES", int((k > 0.5).sum()))
# ---- ② 부피가 줄지 않는 고르기
for it in range(int(P["ITER"])):
    X += (mesh.lap(X) - X) * (P["LAM"] * wgt)[:, None]
    X += (mesh.lap(X) - X) * (P["MU"] * wgt)[:, None]
# ---- ②-2 남은 덩어리 누르기: 고른 뒤에도 이웃 평균에서 RES 넘게 벗어난 곳(구겨져 겹친 고름 매듭 · 솔기 조각)만 이웃 평균으로 눌러 편다
def press(Xa, w_, thr, iters):
    for it in range(iters):
        Lp = mesh.lap(Xa); dd_ = np.linalg.norm(Xa - Lp, axis=1); k = ss(thr, thr * 2, dd_) * w_
        k = np.maximum(k, mesh.lap(k) * (k > 0))          # 조각 둘레도 조금 따라오게
        Xa += (Lp - Xa) * (0.7 * k)[:, None]
    return Xa
X = press(X, wgt, P["RES"], int(P["PRESS"]))
for it in range(12):
    X += (mesh.lap(X) - X) * (P["LAM"] * wgt)[:, None]
    X += (mesh.lap(X) - X) * (P["MU"] * wgt)[:, None]
ra = rough(X, act); print("ROUGH smooth mean(mm) %.2f p95 %.2f max %.1f" % (ra.mean() * 1e3, np.percentile(ra, 95) * 1e3, ra.max() * 1e3))

# ---- ③④ 소매: 팔 축 둘레 좌표(t = 팔꿈치 0 · 어깨 -U/L, θ, 반지름)
NB = 48
def binmed(th, val, ok, fn):
    idx = ((th + math.pi) / (2 * math.pi) * NB).astype(int) % NB; out = np.full(NB, np.nan)
    for j in range(NB):
        m = ok & (idx == j)
        if m.sum() >= 2: out[j] = fn(val[m])
    good = np.isfinite(out)
    if good.sum() < NB // 3: return None, idx
    xs = np.arange(NB); out = np.interp(xs, xs[good], out[good], period=NB)
    out = np.convolve(np.concatenate([out[-2:], out, out[:2]]), np.ones(5) / 5, "valid")   # 둘레 방향으로 고르게
    return out, idx
SL = {}
for s in ("Left", "Right"):
    B = arm.data.bones; sh = np.array(arm.matrix_world @ B[s + "Arm"].head_local); el = np.array(arm.matrix_world @ B[s + "ForeArm"].head_local); hd = np.array(arm.matrix_world @ B[s + "Hand"].head_local)
    d = el - sh; U = np.linalg.norm(d); d /= U; L = float(np.linalg.norm(hd - el))
    ref = np.array([0.0, 0.0, 1.0]); ref -= d * (ref @ d); ref /= np.linalg.norm(ref); bi = np.cross(d, ref)
    def cyl(Xa):
        r = Xa - el; t = (r @ d) / L; perp = r - np.outer(r @ d, d); rad = np.linalg.norm(perp, axis=1)
        return t, np.arctan2(perp @ bi, perp @ ref), rad, perp
    t, th, rad, perp = cyl(X)
    tmin = -U / L
    zone = (rad < 0.17) & (t > tmin * 0.95) & (t < 0.6)
    slv = zone & robe & ((X[:, 0] - sh[0]) * d[0] > 0.02)        # 어깨 관절보다 팔 쪽에 있는 도포
    if slv.sum() < 50: print(s, "소매를 못 찾음"); continue
    # 소매 끝 바로 아래 팔 겉면에 달린 찢긴 조각(옷이 아닌 쪽)을 누른다
    band = (zone & main & m0 & ~robe & (t > -0.3) & (t < 0.6)).astype(float)
    nb0 = X.copy(); X = press(X, band, P["BAND"], 30); print(s, "BAND moved", int((np.linalg.norm(X - nb0, axis=1) > 0.002).sum()))
    t, th, rad, perp = cyl(X)
    # ③ 소매 끝 곧게
    tend, idx = binmed(th, t, slv, np.max)
    if tend is not None:
        T = float(np.median(tend)); te = tend[idx]; c0 = te - P["CUFF"]
        w = ss(0, 1, (t - c0) / P["CUFF"]) * slv
        dt = np.clip(T - te, -0.25, 0.25) * w
        X += np.outer(dt * L, d)
        print(s, "CUFF t=%.3f ragged before(cm) %.1f" % (T, (np.nanmax(tend) - np.nanmin(tend)) * L * 100))
        SL[s] = (el.copy(), d.copy(), L, ref.copy(), bi.copy(), slv.copy(), T)
        t, th, rad, perp = cyl(X)
        # ④ 넓히기: 끝 쪽 보호대 겉면(각도별 최대 반지름)을 덮는다
        # 고르기 · 누르기는 통을 조금 가늘게 한다 → 「고치기 전 반지름 + 둘레 늘림」이 되게 모자란 만큼을 더한다
        t0_, _, rad0_, _ = cyl(X0); mm_ = slv & (t > T - 0.6)
        base = max(0.0, float(np.median(rad0_[mm_])) + P["GIRTH"] / (2 * math.pi) - float(np.median(rad[mm_])))
        arm_zone = zone & main & ~robe & (t > T - 0.2) & (t < T + 0.30)
        amax, _ = binmed(th, rad, arm_zone, np.max)
        outer = slv & (t > T - 0.45)
        rmax, _ = binmed(th, rad, outer, lambda v: np.percentile(v, 85))
        flare = np.zeros(NB)
        if amax is not None and rmax is not None: flare = np.clip(amax + P["CLEAR"] - (rmax + base), 0, P["FLARE_MAX"])
        fall = ss(tmin * 0.85, tmin * 0.30, t)                       # 어깨 쪽 0 → 팔 가운데부터 전부
        fl = ss(T - 0.75, T - 0.05, t)                               # 끝 쪽으로 갈수록 종 모양으로 벌어짐
        mv = (base * fall + flare[idx] * fl) * slv
        X += perp / np.maximum(rad, 1e-6)[:, None] * mv[:, None]
        t2, th2, rad2, _ = cyl(X); m = slv & (t2 > T - 0.3)
        print(s, "WIDEN base(mm) %.1f flare max(mm) %.1f | 끝 반지름 중앙: 고치기 전 %.1f → %.1f cm (둘레 %+.1f cm), 보호대 최대 %.1f cm" % (base * 1e3, flare.max() * 1e3, np.median(rad0_[m]) * 100, np.median(rad2[m]) * 100, (np.median(rad2[m]) - np.median(rad0_[m])) * 2 * math.pi * 100, (np.nanmax(amax) * 100 if amax is not None else -1)))
# 넓힌 뒤 가볍게 한 번 더 고른다(넓힌 구간 경계)
for it in range(4):
    X += (mesh.lap(X) - X) * (P["LAM"] * wgt)[:, None]
    X += (mesh.lap(X) - X) * (P["MU"] * wgt)[:, None]
if os.environ.get("G7_DUMP"):   # 진단: 고리 단계 직전 상태를 내보낸다
    np.savez(os.environ["G7_DUMP"], X0=X0, X=X, robe=robe, main=main, m0=m0, edges=np.array(mesh.edges), polys=np.array([list(p) + [-1] * (4 - len(p)) for p in mesh.wpolys if len(p) <= 4]), blue=cb / np.maximum(cnt, 1),
             **{k + "_" + s_: v for s_, tup in SL.items() for k, v in zip(("el", "d", "L", "ref", "bi", "slv", "T"), tup)})
# ---- ⑤ 소매 끝 고리(감독 지적 2026-12-27: 끝선이 고친 뒤에도 물결처럼 들쭉날쭉). 마지막 고르기 뒤에 한다(고르기가 끝선을 다시 흩뜨리므로).
#   끝 줄을 위상(팔 정점과 이어진 소매 정점)으로 집어 한 평면 · 고른 반지름 고리로, 팔 쪽 줄도 같은 평면에 놓아 끝면(두께)을 만든다 → sleeve_ring_1227.py
if P.get("RING", 1) > 0:
    import sleeve_ring_1227 as sr
    for s, (el, d, L, ref, bi, slv, T) in SL.items():
        X = sr.ring(X, mesh.edges, slv, main & ~robe, el, d, L, ref, bi, T, LIP=P.get("LIP", 0.006), name=s)
rf_ = rough(X, act); print("ROUGH after mean(mm) %.2f p95 %.2f max %.1f" % (rf_.mean() * 1e3, np.percentile(rf_, 95) * 1e3, rf_.max() * 1e3))
low = X0[:, 2] < P["Z0"]; print("MOVED max(mm) %.1f | 허리 아래 자락 이동 max(mm) %.3f" % (np.linalg.norm(X - X0, axis=1).max() * 1e3, np.linalg.norm((X - X0)[low], axis=1).max() * 1e3))

# ---- 적용(원본 정점 · 셰이프 키)
DL = ((X - X0) @ Wi[:3, :3].T)[mesh.inv]
c = np.empty(n * 3); me.vertices.foreach_get("co", c); L0 = c.reshape(-1, 3)
for kb in (me.shape_keys.key_blocks if me.shape_keys else []):
    c = np.empty(n * 3); kb.data.foreach_get("co", c); kb.data.foreach_set("co", (c.reshape(-1, 3) + DL).ravel())
me.vertices.foreach_set("co", (L0 + DL).ravel()); me.update()
# ---- ⑦ 법선 다시 넣기(2026-12-27): 이 모델은 사용자 지정 법선을 갖고 있고 Unity도 그대로 가져온다(normalImportMode 0).
#   정점만 옮기면 옛 법선(구겨진 모양의 음영)이 남아 네모난 조각 무늬로 보인다 → 고친 범위(허리 위 본체의 몸 재질, 손 · 머리 제외)는
#   새 모양에서 법선을 다시 계산해(붙인 정점 기준 = UV 솔기에서도 이어짐, NRM_IT번 고름) 넣는다. 그 밖(머리 · 탈 · 손 · 허리 아래)은 옛 법선 그대로.
if P.get("NRM", 1) > 0 and me.has_custom_normals:
    nl = len(me.loops); old = np.empty(nl * 3); me.corner_normals.foreach_get("vector", old); old = old.reshape(-1, 3)
    lv = np.empty(nl, np.int32); me.loops.foreach_get("vertex_index", lv)
    Nw = mesh.normals(X)
    for it in range(int(P.get("NRM_IT", 2))):
        Nw = mesh.lap(Nw) * 0.5 + Nw * 0.5; Nw /= np.maximum(np.linalg.norm(Nw, axis=1, keepdims=True), 1e-12)
    Nl = Nw @ W[:3, :3]; Nl /= np.maximum(np.linalg.norm(Nl, axis=1, keepdims=True), 1e-12)
    wv = (main & m0).astype(float) * ss(P["Z0"], P["Z0"] + 0.03, X0[:, 2]) * (1 - ss(0.62, 0.66, np.abs(X0[:, 0])))
    wl = wv[mesh.inv][lv][:, None]; new = old * (1 - wl) + Nl[mesh.inv][lv] * wl
    new /= np.maximum(np.linalg.norm(new, axis=1, keepdims=True), 1e-12)
    me.normals_split_custom_set(new.tolist()); me.update()
    chk = np.empty(nl * 3); me.corner_normals.foreach_get("vector", chk); chk = chk.reshape(-1, 3)
    print("NORMALS 다시 넣은 모서리 %d / %d | 옛 법선과의 각 평균 %.1f° · 95%% %.1f° | 넣은 값과 실제 값 차 최대 %.3f" % (int((wl[:, 0] > 0.5).sum()), nl,
          np.degrees(np.arccos(np.clip((old * new).sum(1)[wl[:, 0] > 0.5], -1, 1))).mean(), np.percentile(np.degrees(np.arccos(np.clip((old * new).sum(1)[wl[:, 0] > 0.5], -1, 1))), 95), np.abs(chk - new).max()))
print("KEYS", [k.name for k in me.shape_keys.key_blocks] if me.shape_keys else None, "VERTS", n, "PARAMS", P)
if dst != "-":
    if arm.animation_data: arm.animation_data.action = None
    bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=dst, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
        add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    print("EXPORTED", dst)
