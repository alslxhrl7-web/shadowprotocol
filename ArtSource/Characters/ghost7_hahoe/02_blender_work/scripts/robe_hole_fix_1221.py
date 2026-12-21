# 2026-12-21 GHOST-7 주인공 마감(검사 지적 4건)
#  1) 탈이 손전등에 하얗게 날아감 → 탈(살구색) 텍셀만 나무 색으로 낮추고 거칠기 0.7 이상(매끄러움 0.3 이하), 금속 0
#  2) 등 뒤 허리의 검은 구멍(칼집을 옆구리로 옮기며 남은 열린 구멍) → 면으로 메우고 빈 UV 자리에 천·띠 텍스처를 새로 그림
#  3) 구멍 둘레의 찢긴 가장자리(뾰족한 조각)·금색 얼룩 → 둘레 고르기 + 텍셀 정리. 그 밖의 열린 가장자리도 모두 메움
#  4) 자락 흔들림용 블렌드셰이프 RobeSwayL/R/F/B(아랫단 최대 3cm) 추가 → HoodSway.cs가 몸 움직임으로 약하게 흔든다
# 입력은 항상 Tools/backup_robe_1221b(고치기 전 게임 파일) → 다시 돌려도 같은 결과.
# 사용: blender -b --factory-startup --python robe_hole_fix_1221.py -- [noexport]
# 조절 값은 아래 P.
import bpy, os, sys, json, shutil, bmesh, numpy as np
from mathutils import Vector
from mathutils.geometry import tessellate_polygon
from mathutils.kdtree import KDTree
from collections import defaultdict
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/"); sys.path.insert(0, HERE)
import robe_crouch_fix as rf
rc = rf.rc
EXP, WORK, REN, PROJ = rc.EXP, rc.WORK, rc.REN, rc.PROJ
BK = PROJ + "/Tools/backup_robe_1221b"
GAME = PROJ + "/Assets/ShadowProtocol/Models/Ghost7"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(
    rim_zone=0.035, rim_it=30, rim_move=0.012,      # 구멍 둘레 고르기: 범위(m)·횟수·최대 이동(m)
    loop_it=8, loop_move=0.015,                     # 둘레 선 자체 고르기
    pad=6,                                          # 새 텍스처 자리 여백(px)
    mask_tint=(0.80, 0.70, 0.58),                   # 탈 색 곱(나무 색으로, 밝기 낮춤)
    mask_rough_min=0.70,                            # 탈 거칠기 하한 → 매끄러움 0.30 이하
    mask_rough_var=0.35,                            # 원래 거칠기 무늬를 남기는 비율
    sway_amp=0.03, sway_top=0.97, sway_hem=0.64,    # 자락 흔들림: 아랫단 이동(m), 시작 높이, 아랫단 높이
)
for a_ in ARGS:
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = float(v_)
LOG = {"params": {k: (list(v) if isinstance(v, tuple) else v) for k, v in P.items()}}

rf.SRC = BK + "/ghost7.fbx"
arm, body, hilt = rf.load_src()
assert np.allclose(np.array(body.matrix_world), np.eye(4), atol=1e-5), "body 행렬이 단위가 아님"
me = body.data

# ---------------------------------------------------------------- 텍스처 읽기
def load_px(path):
    im = bpy.data.images.load(path, check_existing=False); im.alpha_mode = 'CHANNEL_PACKED'
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a)
    return im, a.reshape(h, w, 4).copy()
def save_px(im, a, paths):
    im.pixels.foreach_set(np.clip(a, 0, 1).astype(np.float32).ravel()); im.file_format = 'PNG'
    for p in paths:
        im.filepath_raw = p; im.save()
imB, B = load_px(BK + "/Textures/ghost7_base_color.png")
imN, N = load_px(BK + "/Textures/ghost7_normal.png")
imO, O = load_px(BK + "/Textures/ghost7_orm.png")
imM, M = load_px(BK + "/Textures/ghost7_HDRPMask.png")
imE, E = load_px(BK + "/Textures/ghost7_emissive.png")
TH, TW = B.shape[:2]
assert O.shape[:2] == (TH, TW) and N.shape[:2] == (TH, TW), "텍스처 크기가 서로 다름"
SM = M.shape[0] / TH; SE = E.shape[0] / TH     # 마스크·발광 맵 크기 비
LOG["tex"] = dict(base=[TW, TH], mask=list(M.shape[:2]), emis=list(E.shape[:2]))
changed = np.zeros((TH, TW), bool)             # ORM·기본색을 바꾼 텍셀 → 마스크·발광 맵에 옮길 곳

def raster(tris, H, W):
    """UV 삼각형(픽셀 좌표 (N,3,2)) → 덮는 텍셀"""
    m = np.zeros((H, W), bool)
    for t in tris:
        x0 = max(int(np.floor(t[:, 0].min())), 0); x1 = min(int(np.ceil(t[:, 0].max())) + 1, W)
        y0 = max(int(np.floor(t[:, 1].min())), 0); y1 = min(int(np.ceil(t[:, 1].max())) + 1, H)
        if x1 <= x0 or y1 <= y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        d = (t[1, 1] - t[2, 1]) * (t[0, 0] - t[2, 0]) + (t[2, 0] - t[1, 0]) * (t[0, 1] - t[2, 1])
        if abs(d) < 1e-9: continue
        a = ((t[1, 1] - t[2, 1]) * (xs - t[2, 0]) + (t[2, 0] - t[1, 0]) * (ys - t[2, 1])) / d
        b = ((t[2, 1] - t[0, 1]) * (xs - t[2, 0]) + (t[0, 0] - t[2, 0]) * (ys - t[2, 1])) / d
        e = 0.6 / max(abs(d) ** 0.5, 1)          # 가장자리 텍셀도 넣게 조금 넉넉히
        m[y0:y1, x0:x1] |= (a >= -e) & (b >= -e) & (1 - a - b >= -e)
    return m
def dilate(m, n):
    for _ in range(n):
        o = m.copy(); o[1:] |= m[:-1]; o[:-1] |= m[1:]; o[:, 1:] |= m[:, :-1]; o[:, :-1] |= m[:, 1:]; m = o
    return m
def face_tris_px(polys):
    uvl = me.uv_layers.active.data; out = []
    for p in polys:
        L = [(uvl[li].uv[0] * TW, uvl[li].uv[1] * TH) for li in p.loop_indices]
        for k in range(1, len(L) - 1): out.append((L[0], L[k], L[k + 1]))
    return np.array(out, np.float64).reshape(-1, 3, 2)

# ---------------------------------------------------------------- 붙인 정점·열린 가장자리
W0 = np.array([tuple(v.co) for v in me.vertices])
kd = KDTree(len(W0)); [kd.insert(p, i) for i, p in enumerate(W0)]; kd.balance()
rep = np.arange(len(W0))
for i in range(len(W0)):
    if rep[i] != i: continue
    for (_, j, _) in kd.find_range(W0[i], 0.0005):
        if j > i and rep[j] == j: rep[j] = i
ecount = defaultdict(int); eface = {}
for f in me.polygons:
    vs = list(f.vertices)
    for a, b in zip(vs, vs[1:] + vs[:1]):
        ra, rb = int(rep[a]), int(rep[b])
        if ra == rb: continue
        k = (min(ra, rb), max(ra, rb)); ecount[k] += 1; eface[k] = (a, b)      # 그 면이 도는 방향 그대로의 실제 정점
bnd = [k for k, c in ecount.items() if c == 1]
adj = defaultdict(list)
for a, b in bnd: adj[a].append(b); adj[b].append(a)
nbr = defaultdict(set)
for (a, b) in ecount: nbr[a].add(b); nbr[b].add(a)
loops = []; seen = set()
for s in list(adj):
    if s in seen: continue
    if any(len(adj[x]) != 2 for x in [s]): continue
    lp = [s]; seen.add(s); prev = None; cur = s; ok = True
    while True:
        nx = [x for x in adj[cur] if x != prev]
        if len(adj[cur]) != 2: ok = False; break
        n = nx[0] if nx else adj[cur][0]
        if n == s: break
        if n in seen: ok = False; break
        lp.append(n); seen.add(n); prev, cur = cur, n
    if ok and len(lp) >= 3: loops.append(lp)
loops.sort(key=len, reverse=True)
LOG["boundary_edges_before"] = len(bnd)
LOG["loops"] = [dict(n=len(l), center=W0[l].mean(0).round(3).tolist(), size=(W0[l].max(0) - W0[l].min(0)).round(3).tolist()) for l in loops]
BIG = [l for l in loops if len(l) >= 10]
MAIN = max(BIG, key=lambda l: W0[l][:, 1].mean())      # 등 쪽(+Y) 큰 구멍 = 허리 뒤

# ---------------------------------------------------------------- 사진(전)
co = rc.setup_scene((800, 1000)); rf.clear_pose(arm)
SP = [((0, 0, 1.12), 180, 5, 0.5), ((0, 0, 1.12), 150, 15, 0.5), ((0, 0, 1.12), 215, 20, 0.5), ((0, 0, 0.9), 180, 5, 1.95),
      ((0.2, 0, 1.05), 90, 5, 0.6), ((0, 0, 1.66), 0, 0, 0.42), ((0, 0, 1.66), 40, 5, 0.42), ((0, 0, 0.9), 0, 5, 1.95)]
if "norender" not in ARGS:
    for m_ in bpy.data.materials: m_.use_backface_culling = True
    rc.views(co, [body, hilt], f"{REN}/hole1221_before.png", SP, False)

# ---------------------------------------------------------------- 둘레 고르기(위치만, 짝 정점은 같이)
X = W0.copy()
for lp in BIG:
    L = np.array(lp); Q = X[L].copy()
    for _ in range(int(P["loop_it"])): Q = Q + 0.5 * ((np.roll(Q, 1, 0) + np.roll(Q, -1, 0)) / 2 - Q)
    d = Q - X[L]; n = np.linalg.norm(d, axis=1, keepdims=True); d = np.where(n > P["loop_move"], d * P["loop_move"] / np.maximum(n, 1e-9), d)
    X[L] += d
rimset = np.array(sorted(set(v for lp in BIG for v in lp)))
kr = KDTree(len(rimset)); [kr.insert(W0[i], j) for j, i in enumerate(rimset)]; kr.balance()
reps = np.array(sorted(set(rep.tolist())))
dist = np.array([kr.find(W0[i])[2] for i in reps])
zone = reps[dist < P["rim_zone"]]; wz = {int(i): float(np.clip(1 - d_ / P["rim_zone"], 0, 1)) for i, d_ in zip(reps, dist) if d_ < P["rim_zone"]}
nbl = {int(i): np.array(sorted(nbr[int(i)])) for i in zone if len(nbr[int(i)]) >= 3 and int(i) not in set(rimset.tolist())}
Y0 = X.copy()
for it in range(int(P["rim_it"])):
    f = 0.5 if it % 2 == 0 else -0.53; Y = X.copy()
    for i, n_ in nbl.items(): Y[i] = X[i] + f * wz[i] * (X[n_].mean(0) - X[i])
    X = Y
d = X - Y0; n = np.linalg.norm(d, axis=1, keepdims=True); d = np.where(n > P["rim_move"], d * P["rim_move"] / np.maximum(n, 1e-9), d)
X = Y0 + d
X = X[rep]
LOG["rim_zone_verts"] = len(nbl); LOG["rim_max_move_mm"] = float(np.linalg.norm(X - W0, axis=1).max() * 1000)

# ---------------------------------------------------------------- 텍스처 밀도·빈 자리
allmask = raster(face_tris_px(me.polygons), TH, TW)
LOG["uv_used_frac"] = float(allmask.mean())
free = ~dilate(allmask, 5)
c0 = W0[MAIN].mean(0)
near = [p for p in me.polygons if (Vector(c0) - p.center).length < 0.12]
uvA = sum(abs(np.cross(t[1] - t[0], t[2] - t[0])) / 2 for t in face_tris_px(near)); wA = sum(p.area for p in near)
dens = float((uvA / max(wA, 1e-9)) ** 0.5); LOG["texel_per_m"] = dens
mn = X[MAIN].min(0); mx = X[MAIN].max(0)
def find_rect(okmask, w, h, score=None):
    I = np.zeros((TH + 1, TW + 1), np.int64); I[1:, 1:] = np.cumsum(np.cumsum(okmask.astype(np.int64), 0), 1)
    S = I[h:, w:] - I[:-h, w:] - I[h:, :-w] + I[:-h, :-w]
    ys, xs = np.nonzero(S[::4, ::4] == w * h)
    if len(ys) == 0: return None
    if score is None: return int(xs[0] * 4), int(ys[0] * 4)
    best = min(range(0, len(ys), max(1, len(ys) // 400)), key=lambda k: score(int(xs[k] * 4), int(ys[k] * 4)))
    return int(xs[best] * 4), int(ys[best] * 4)
rect = None
for sc in (1.0, 0.8, 0.6, 0.45, 0.3):
    pw = int((mx[0] - mn[0]) * dens * sc) + 2 * int(P["pad"]); ph = int((mx[2] - mn[2]) * dens * sc) + 2 * int(P["pad"])
    r = find_rect(free, pw, ph)
    if r: rect = (r[0], r[1], pw, ph, sc); break
assert rect, "빈 UV 자리를 못 찾음"
RX, RY, PW_, PH_, SC = rect; LOG["patch_rect"] = rect
def patch_uv(p):
    return ((RX + P["pad"] + (p[0] - mn[0]) * dens * SC) / TW, (RY + P["pad"] + (p[2] - mn[2]) * dens * SC) / TH)

# 천 무늬 원본: 온통 도포 파랑인 자리 가운데 밝기 변화가 가장 적은 곳(없으면 작은 조각을 거울 이어 붙임)
r_, g_, b_ = B[..., 0], B[..., 1], B[..., 2]; lum = (r_ + g_ + b_) / 3
blue = (b_ > r_ * 1.2) & (b_ > g_ * 1.03) & (b_ > 0.2) & (b_ < 0.6) & allmask
src = None
for (sw, sh) in ((PW_, PH_), (96, 64), (64, 48), (48, 32), (32, 24)):
    sw, sh = min(sw, PW_), min(sh, PH_)
    r = find_rect(blue, sw, sh, score=lambda x, y: float(lum[y:y + sh, x:x + sw].std()))
    if r: src = (r[0], r[1], sw, sh); break
assert src, "천 무늬 원본 자리를 못 찾음"
LOG["cloth_src"] = src
def tile(A):
    s = A[src[1]:src[1] + src[3], src[0]:src[0] + src[2]]
    return np.pad(s, ((0, PH_ - src[3]), (0, PW_ - src[2]), (0, 0)), mode='symmetric')
cloth_col = np.median(B[blue][:, :3], 0)

# 띠(어두운 허리띠) 높이: 구멍 양옆 둘레 정점의 색으로
vuv = {}
uvl = me.uv_layers.active.data
for p in me.polygons:
    for vi, li in zip(p.vertices, p.loop_indices): vuv.setdefault(int(rep[vi]), uvl[li].uv[:])
def col_at(uv): return B[int(np.clip(uv[1] * TH, 0, TH - 1)), int(np.clip(uv[0] * TW, 0, TW - 1)), :3]
cx = (mn[0] + mx[0]) / 2; hw = (mx[0] - mn[0]) / 2
side = [v for v in MAIN if abs(W0[v][0] - cx) > 0.55 * hw]
dark = [v for v in side if col_at(vuv[v]).mean() < 0.13]
belt = None
if len(dark) >= 3:
    zs = np.array([W0[v][2] for v in dark]); belt = (float(np.percentile(zs, 10)), float(np.percentile(zs, 90)))
    belt_col = np.median(np.array([col_at(vuv[v]) for v in dark]), 0)
    belt_orm = np.median(np.array([O[int(vuv[v][1] * TH) % TH, int(vuv[v][0] * TW) % TW, :3] for v in dark]), 0)
    # 띠 높이는 구멍 양옆(5cm 안)의 어두운 면으로 다시 잰다(둘레 정점만으로는 그늘진 천까지 띠로 잡혔다)
    zs = []
    for p in me.polygons:
        c = p.center
        if c[1] > 0.04 and hw < abs(c[0] - cx) < hw + 0.05 and mn[2] - 0.04 < c[2] < mx[2] + 0.04:
            uvc = np.mean([uvl[li].uv[:] for li in p.loop_indices], 0); cc = col_at(uvc)
            if cc.mean() < 0.11 and cc[2] < cc[0] * 1.2 + 0.02: zs.append(c[2])
    LOG["belt_side_faces"] = len(zs)
    if len(zs) >= 8: belt = (float(np.percentile(zs, 8)), float(np.percentile(zs, 92)))
    if belt[1] - belt[0] < 0.012: belt = None
LOG["belt_z"] = belt; LOG["rim_side"] = len(side); LOG["rim_dark"] = len(dark)

# 새 자리 칠하기
sl = (slice(RY, RY + PH_), slice(RX, RX + PW_))
B[sl] = tile(B); N[sl] = tile(N); O[sl] = tile(O)
if belt:
    zz = mn[2] + (np.arange(PH_) + 0.5 - P["pad"]) / (dens * SC)
    k = np.clip((zz - belt[0]) / 0.004 + 0.5, 0, 1) * np.clip((belt[1] - zz) / 0.004 + 0.5, 0, 1)
    k = k[:, None, None]
    B[sl][..., :3] = B[sl][..., :3] * (1 - k) + belt_col * k
    O[sl][..., :3] = O[sl][..., :3] * (1 - k) + belt_orm * k
    N[sl][..., :3] = N[sl][..., :3] * (1 - k) + np.array([0.5, 0.5, 1.0]) * k
changed[sl] = True

# 구멍 둘레 금색 얼룩(옛 칼집 흔적) 정리: 둘레 6cm 안 면의 금색 텍셀 → 띠 높이면 띠 색, 아니면 천 색
gold_px = 0
kall = KDTree(len(MAIN)); [kall.insert(W0[v], j) for j, v in enumerate(MAIN)]; kall.balance()
for p in me.polygons:
    if kall.find(p.center)[2] > 0.06: continue
    m = raster(face_tris_px([p]), TH, TW)
    g = m & (r_ > b_ * 1.5) & (r_ > 0.3) & (r_ - b_ > 0.15)
    if not g.any(): continue
    inb = belt and belt[0] <= p.center[2] <= belt[1]
    B[g, :3] = belt_col if inb else cloth_col
    O[g, :3] = belt_orm if inb else np.median(O[blue][:, :3], 0)
    changed |= g; gold_px += int(g.sum())
LOG["gold_texels_cleaned"] = gold_px

# ---------------------------------------------------------------- 탈: 나무 색·무광
head = [p for p in me.polygons if p.center[2] > 1.52]
hm = dilate(raster(face_tris_px(head), TH, TW), 2)
r_, g_, b_ = B[..., 0], B[..., 1], B[..., 2]
skin = hm & (r_ > 0.33) & (r_ >= g_) & (g_ >= b_) & (r_ - b_ > 0.04) & (r_ - b_ < 0.4) & ((r_ - b_) / np.maximum(r_, 1e-6) < 0.55)
skin = dilate(skin, 1) & hm & (r_ > 0.25) & (r_ >= b_)
LOG["mask_texels"] = int(skin.sum())
LOG["mask_col_before"] = np.median(B[skin][:, :3], 0).round(3).tolist(); LOG["mask_rough_before"] = float(np.median(O[skin][:, 1])); LOG["mask_metal_before"] = float(np.mean(O[skin][:, 2]))
B[skin, :3] = B[skin][:, :3] * np.array(P["mask_tint"])
rg = O[skin][:, 1]
O[skin, 1] = np.clip(P["mask_rough_min"] + 0.06 + P["mask_rough_var"] * (rg - np.median(rg)), P["mask_rough_min"], 0.95)
O[skin, 2] = 0.0
changed |= skin
LOG["mask_col_after"] = np.median(B[skin][:, :3], 0).round(3).tolist(); LOG["mask_rough_after"] = float(np.median(O[skin][:, 1]))

# ---------------------------------------------------------------- 메시: 이동 반영 + 구멍 메우기
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
for v in bm.verts: v.co = Vector(X[v.index])
uvlay = bm.loops.layers.uv.active; dvert = bm.verts.layers.deform.active
nv0 = len(bm.verts); newfaces_all = []; fill_log = []
for lp in loops:
    # 둘레의 실제 정점(면이 쓰는 것)과 기존 면이 도는 방향
    act = {}
    for a, b in zip(lp, lp[1:] + lp[:1]):
        fa, fb = eface[(min(a, b), max(a, b))]
        act.setdefault(int(rep[fa]), fa); act.setdefault(int(rep[fb]), fb)
    bm.verts.ensure_lookup_table()                    # 앞 구멍에서 정점이 늘면 표가 낡는다(원래 정점 번호는 그대로)
    vs = [bm.verts[act[r]] for r in lp]
    a0, b0 = eface[(min(lp[0], lp[1]), max(lp[0], lp[1]))]
    same = int(rep[a0]) == lp[0]                       # 기존 면이 lp[0]→lp[1]로 돌면 새 면은 반대로 돌아야 한다
    tris = tessellate_polygon([[v.co for v in vs]])
    f_before = set(bm.faces)
    # tessellate가 준 방향을 둘레 순서와 맞춘 뒤 필요하면 뒤집는다
    def ccw(t): return ((t[1] - t[0]) % len(vs)) < ((t[2] - t[0]) % len(vs))
    made = []
    for t in tris:
        t = list(t)
        if not ccw(t): t = [t[0], t[2], t[1]]          # 이제 둘레 순서(lp 방향)로 돈다
        if same: t = [t[0], t[2], t[1]]
        try: made.append(bm.faces.new([vs[i] for i in t]))
        except ValueError: pass
    big = len(lp) >= 10
    if big:
        for _ in range(3):                              # 면 가운데에 정점을 넣고 모서리를 고르게 뒤집어 촘촘하게(둘레는 그대로 → 틈 없음)
            rim_e = set()
            for a, b in zip(vs, vs[1:] + vs[:1]):
                e = bm.edges.get((a, b))
                if e: rim_e.add(e)
            bmesh.ops.poke(bm, faces=made, center_mode='MEAN'); made = [f for f in bm.faces if f not in f_before]
            assert all(v.is_valid for v in vs)
            bmesh.ops.beautify_fill(bm, faces=made, edges=list({e for f in made for e in f.edges} - rim_e))
            made = [f for f in bm.faces if f not in f_before]
        inner_v = list({v for f in made for v in f.verts} - set(vs))
        for _ in range(40):
            new = {v: sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in inner_v}
            for v, c in new.items(): v.co = c
        # 새 정점 웨이트: 둘레 정점들의 거리 역제곱 평균(위에서 4개 뼈까지)
        for v in inner_v:
            if not dvert: break
            acc = defaultdict(float); tot = 0.0
            for r in vs:
                w_ = 1.0 / max((r.co - v.co).length_squared, 1e-8); tot += w_
                for g, w in r[dvert].items(): acc[g] += w * w_
            top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]; sm = sum(w for _, w in top)
            v[dvert].clear()
            for g, w in top: v[dvert][g] = w / sm
    for f in made:
        f.smooth = True; f.material_index = 0
        for l in f.loops:
            l[uvlay].uv = patch_uv(l.vert.co) if lp is MAIN else ((RX + PW_ / 2) / TW, (RY + (P["pad"] + ((belt[0] + belt[1]) / 2 - mn[2]) * dens * SC if belt else PH_ / 2)) / TH)
    newfaces_all += made
    fill_log.append(dict(n=len(lp), faces=len(made), center=W0[lp].mean(0).round(3).tolist()))
bm.normal_update()
# 새 면이 바깥을 보는지(허리 뒤 구멍은 +Y)
main_n = [f.normal.y for f in newfaces_all if f.is_valid and abs(f.calc_center_median().x - c0[0]) < 0.1 and abs(f.calc_center_median().z - c0[2]) < 0.06 and f.calc_center_median().y > 0.05]
LOG["main_patch_faces"] = len(main_n); LOG["main_patch_normal_y_mean"] = float(np.mean(main_n)) if main_n else None
LOG["fills"] = fill_log; LOG["new_verts"] = len(bm.verts) - nv0
bm.to_mesh(me); bm.free(); me.update()

# ---------------------------------------------------------------- 텍스처 저장(원본 폴더 + 게임 폴더)
M2 = M.copy(); E2 = E.copy()
def up(mask, s):
    if abs(s - 1) < 1e-6: return mask
    k = int(round(s)) if s >= 1 else None
    return np.repeat(np.repeat(mask, k, 0), k, 1) if k else mask[::int(round(1 / s)), ::int(round(1 / s))]
def upv(A, s):
    if abs(s - 1) < 1e-6: return A
    k = int(round(s)) if s >= 1 else None
    return np.repeat(np.repeat(A, k, 0), k, 1) if k else A[::int(round(1 / s)), ::int(round(1 / s))]
cm = up(changed, SM); Os = upv(O, SM)
M2[cm, 0] = Os[cm, 2]; M2[cm, 1] = Os[cm, 0]; M2[cm, 2] = 1.0; M2[cm, 3] = 1.0 - Os[cm, 1]      # PackOrm과 같은 식
ce = up(changed, SE); E2[ce, :3] = 0.0
if "noexport" not in ARGS:
    save_px(imB, B, [EXP + "/textures/ghost7_base_color.png", GAME + "/Textures/ghost7_base_color.png"])
    save_px(imN, N, [EXP + "/textures/ghost7_normal.png", GAME + "/Textures/ghost7_normal.png"])
    save_px(imO, O, [EXP + "/textures/ghost7_orm.png", GAME + "/Textures/ghost7_orm.png"])
    save_px(imM, M2, [GAME + "/Textures/ghost7_HDRPMask.png"])
    save_px(imE, E2, [GAME + "/Textures/ghost7_emissive.png"])
else:
    os.makedirs(WORK + "/_hole1221_tmp", exist_ok=True)
    save_px(imB, B, [WORK + "/_hole1221_tmp/ghost7_base_color.png"])
# 렌더용 재질이 새 기본색을 쓰게
for im in bpy.data.images:
    if im not in (imB, imN, imO, imM, imE) and "base_color" in os.path.basename(im.filepath) and "head" not in os.path.basename(im.filepath):
        w_, h_ = im.size
        if (w_, h_) == (TW, TH): im.pixels.foreach_set(np.clip(B, 0, 1).astype(np.float32).ravel()); im.update()

# ---------------------------------------------------------------- 검사: 남은 열린 가장자리
W1 = np.array([tuple(v.co) for v in me.vertices])
key = np.round(W1 / 0.0005).astype(np.int64); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.ravel()
ec2 = defaultdict(int)
for f in me.polygons:
    vs = [int(inv[v]) for v in f.vertices]
    for a, b in zip(vs, vs[1:] + vs[:1]):
        if a != b: ec2[(min(a, b), max(a, b))] += 1
LOG["boundary_edges_after"] = sum(1 for c in ec2.values() if c == 1)
LOG["verts"] = [len(W0), len(W1)]; LOG["faces_after"] = len(me.polygons)

# ---------------------------------------------------------------- 자락 흔들림 셰이프
mesh = rc.Mesh(body)
cols = rc.face_colors(mesh, B); cr, cg, cb_ = cols.T
fblue = (cb_ > cr * 1.25) & (cb_ > cg * 1.05) & (cb_ > 0.04) & (cb_ < 0.6)
cnt = np.zeros(mesh.nW); cbl = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): cnt[p] += 1; cbl[p] += fblue[fi]
robe = cbl / np.maximum(cnt, 1)
vp, kinds, legs, names = rf.panels_of(mesh, robe)
inp = (vp >= 0)[mesh.inv]
z = W1[:, 2]; t = np.clip((P["sway_top"] - z) / (P["sway_top"] - P["sway_hem"]), 0, 1) ** 2 * inp
LOG["sway_verts"] = int((t > 0.01).sum()); LOG["panels"] = {names[i]: int((vp == i).sum()) for i in range(len(names))}
A = P["sway_amp"]; xs, ys = W1[:, 0], W1[:, 1]
# 캐릭터 왼쪽 = +X, 앞 = -Y. 다리 쪽으로 밀리는 자락은 덜 움직인다(다리 뚫림 방지)
shapes = {
    "RobeSwayL": (np.stack([A * t * np.where(xs < -0.08, 0.45, 1.0), 0 * t, 0 * t], 1)),
    "RobeSwayR": (np.stack([-A * t * np.where(xs > 0.08, 0.45, 1.0), 0 * t, 0 * t], 1)),
    "RobeSwayF": (np.stack([0 * t, -A * t * np.where(ys > 0.03, 0.4, 1.0), 0 * t], 1)),
    "RobeSwayB": (np.stack([0 * t, A * t * np.where(ys < -0.03, 0.4, 1.0), 0 * t], 1)),
}
body.shape_key_add(name="Basis", from_mix=False)
for nm, D in shapes.items():
    sk = body.shape_key_add(name=nm, from_mix=False); sk.value = 0.0
    sk.data.foreach_set("co", (W1 + D).ravel())
LOG["shape_keys"] = [k.name for k in me.shape_keys.key_blocks]

# ---------------------------------------------------------------- 사진(후) + 자세
if "norender" not in ARGS:
    for m_ in bpy.data.materials: m_.use_backface_culling = True
    rc.views(co, [body, hilt], f"{REN}/hole1221_after.png", SP, False)
    rc.views(co, [body, hilt], f"{REN}/hole1221_after_clay.png", SP[:4], True)
    BACK = [((0, 0.1, 0.95), 180, 10, 1.3), ((0, 0.1, 0.95), 140, 20, 1.3), ((0, 0.1, 0.95), 220, 20, 1.3), ((0, 0.1, 0.95), 180, 45, 1.3)]
    ps = []
    for pose in ("crouchgame", "sit", "crouchwalk", "run"):
        rc.set_pose(arm, pose); o = f"{REN}/_hole1221_{pose}.png"; rc.views(co, [body, hilt], o, BACK, False); ps.append(o)
    rc.sheet(ps, f"{REN}/hole1221_poses.png", 1)
    rf.clear_pose(arm)
    ks = me.shape_keys.key_blocks; ps = []
    for nm in ("RobeSwayL", "RobeSwayF", "RobeSwayB"):
        for k in ks: k.value = 0
        ks[nm].value = 1.0; o = f"{REN}/_hole1221_{nm}.png"
        rc.views(co, [body, hilt], o, [((0, 0, 0.8), 0, 5, 1.0), ((0, 0, 0.8), 90, 5, 1.0), ((0, 0, 0.8), 180, 5, 1.0)], False); ps.append(o)
    for k in ks: k.value = 0
    rc.sheet(ps, f"{REN}/hole1221_sway.png", 1)

# ---------------------------------------------------------------- 내보내기
if "noexport" not in ARGS:
    for im in bpy.data.images:
        for key_ in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
            if im not in (imB, imN, imO) and os.path.basename(im.filepath).startswith(key_): im.filepath = f"{EXP}/textures/{key_}.png"
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    shutil.copyfile(EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx")
    LOG["exported"] = [EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx"]
json.dump(LOG, open(WORK + "/robe_hole_fix_1221_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))
