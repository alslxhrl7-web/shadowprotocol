# 2026-12-22 도포 2단계: 웅크림 보정 셰이프(RobeCrouch · RobeCrouchL · RobeCrouchR) + 안감(안쪽 겹) 법선
# 입력: 3차본(05_final_export/_robe5_backup_20261222/ghost7_final.fbx = 지금 게임 파일)과 게임 자세 기록(posedump CSV)
# 방법
#  1) 게임에서 받아 적은 자세(웅크려 걷기 걸음 주기 전체 · 서기↔웅크림 전환 · 암살 · 끌기 · 공중 암살 착지)를 뼈대에 그대로 건다.
#  2) 자세마다 자락 안쪽 겹을 위(골반 높이)에서부터 중력으로 늘어뜨린다(열마다 사슬, 몸 겉면에 닿으면 타고 넘음, 옆 열과 당김).
#  3) 켜는 값은 상태 이름이 아니라 뼈로 정한다(HoodSway.cs와 같은 식):
#       c  = smoothstep(hip_hi, hip_lo, 골반 높이)                     → RobeCrouch
#       aL = c · smoothstep(th0, th1, 왼 허벅지가 아래에서 벌어진 각)     → RobeCrouchL (오른쪽도 같은 식)
#  4) 세 셰이프의 정점 이동을 모든 자세에서 한꺼번에 최소제곱으로 맞춘다(서기·걷기·달리기는 켜는 값이 0이라 그대로).
#     좌우 대칭, 격자에서 고르기, 위쪽(골반에 붙은 줄)은 0.
#  5) 모든 자세에서 (가) 천 정점이 몸 안으로 들어가거나 (나) 몸 정점이 천 겉면을 뚫고 나오면 그 자리를 밖으로 미는 조건을 더해 다시 푼다.
#  6) 안감: 자락 안쪽 겹 면의 법선을 겉면과 같은 바깥쪽으로 돌린다. 트임에서 안쪽 면이 바깥으로 보이면(뒷면) 양면 재질이
#     법선을 뒤집어 몸 쪽을 보게 되므로 빛을 덜 받아 어두운 안감으로 보인다(찌르기 순간 옆구리 회색 노출 대책).
# 사용: blender -b --python crouch_psd.py -- [key=value ...] [norender] [noexport]  (환경변수 PSD_OUT: 사진·로그 폴더, PSD_STAGE: 내보낼 폴더)
import bpy, bmesh, sys, os, glob, json, math, time, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
PROJ = "C:/Users/나민재/Documents/user/ShadowProtocol"
SCR = PROJ + "/ArtSource/Characters/ghost7_hahoe/02_blender_work/scripts"
for p_ in (HERE, SCR):
    if p_ not in sys.path: sys.path.insert(0, p_)
import g7pose as gp
import robe_crouch_fix as rf
rc = rf.rc
EXP = PROJ + "/ArtSource/Characters/ghost7_hahoe/05_final_export"
SRC = os.environ.get("PSD_SRC", EXP + "/_robe5_backup_20261222/ghost7_final.fbx")
TEXD = PROJ + "/Assets/ShadowProtocol/Models/Ghost7/Textures"
SP = "D:/Nexon/AzurPromiliaTemp/claude/s/295217321348/scratchpad/runs"
DUMPS = os.environ.get("PSD_DUMP", SP + "/162613/shots/posedump;" + SP + "/163934/shots/posedump;" + SP + "/175048/shots/posedump").split(";")
SKIPF = ("164213", "164459", "164645", "164838", "165031", "165219", "175309", "175558", "175808", "180127")   # 163934의 같은 암살 시험 반복(165453 하나만 쓴다)
OUT = os.environ.get("PSD_OUT", HERE + "/out"); os.makedirs(OUT, exist_ok=True)
STAGE = os.environ.get("PSD_STAGE", "")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(
    hip_hi=0.87, hip_lo=0.76,        # 골반 높이(m, 모델 기준): 이보다 높으면 0, 낮으면 1 (서기 1.0, 달리기 최저 0.85, 웅크려 걷기 0.68~0.74)
    th0=25.0, th1=80.0,              # 허벅지 각(도, 아래에서 벌어진 각): 좌우 셰이프
    gap=0.010, stiff=0.35, relax=8, fit_z=0.97, ground=0.03, pbd_it=45, pbd_step=0.008, pbd_k=4, touch=0.008, mode=1, keep=0.035, shrink=0.6,   # mode 1 = drape_shrink   # pbd_*: 조금씩 내리는 횟수·한 번에 내리는 거리(m)·길이 맞추기 횟수   # 늘어뜨리기: 몸과 틈, 앞 마디 방향 유지, 옆 열 당김 횟수, 이 높이 위 줄은 골반에 붙임, 바닥 높이
    mu=0.02, smooth=4, wcon=300.0, clear=0.005, it=12, maxd=0.30, ramp=4, stand_every=6, walk_every=2,
)
for a_ in ARGS:
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = float(v_)
LOG = {"params": P}
def sst1(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0))); return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- 불러오기
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
TEXN = ("ghost7_base_color", "ghost7_normal", "ghost7_orm")
for img in bpy.data.images:
    bn = os.path.splitext(os.path.basename(img.filepath or img.name))[0]
    if os.path.isfile(f"{TEXD}/{bn}.png"): img.filepath = f"{TEXD}/{bn}.png"; img.reload()
me = body.data
KEYS0 = [k.name for k in me.shape_keys.key_blocks] if me.shape_keys else []
assert KEYS0[:5] == ["Basis", "RobeSwayL", "RobeSwayR", "RobeSwayF", "RobeSwayB"], KEYS0
for nm in ("RobeCrouch", "RobeCrouchL", "RobeCrouchR"):
    if nm in me.shape_keys.key_blocks: body.shape_key_remove(me.shape_keys.key_blocks[nm])
NV = len(me.vertices); N_BODY = 17833; NR1, NC = 25, 57; PIECE = NR1 * NC
co = np.empty(NV * 3); me.shape_keys.key_blocks["Basis"].data.foreach_get("co", co); co = co.reshape(-1, 3)
G = [g.name for g in body.vertex_groups]; gi = {n: i for i, n in enumerate(G)}
W = np.zeros((NV, len(G)))
for v in me.vertices:
    for g in v.groups: W[v.index, g.group] = g.weight
INNER = [N_BODY + np.arange(PIECE).reshape(NR1, NC), N_BODY + 2 * PIECE + np.arange(PIECE).reshape(NR1, NC)]
allin = np.concatenate([g.ravel() for g in INNER]); allout = allin + PIECE; NI = len(allin)
assert abs(co[INNER[0][0, 0], 2] - 1.085) < 1e-4 and abs(co[INNER[1][-1, -1], 2] - 0.605) < 1e-4
assert np.allclose(W[allin], W[allout])
ZR = np.linspace(1.085, 0.605, NR1); KA = int(np.nonzero(ZR >= P["fit_z"])[0].max())
ROWK = np.concatenate([np.repeat(np.arange(NR1), NC)] * 2)
MASK = np.array([sst1(KA, KA + P["ramp"], k) for k in ROWK])
MIR = np.concatenate([g[:, ::-1].ravel() for g in INNER]); pos_in = {v: i for i, v in enumerate(allin)}; MIR = np.array([pos_in[v] for v in MIR])
def mirror(Dv): o = Dv[MIR].copy(); o[:, 0] *= -1; return o
NBI = np.zeros((NI, 4), int); NBW = np.zeros((NI, 4))
for p in range(2):
    for k in range(NR1):
        for c in range(NC):
            i = p * PIECE + k * NC + c; j = 0
            for dk, dc in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                kk, cc = k + dk, c + dc
                if 0 <= kk < NR1 and 0 <= cc < NC: NBI[i, j] = p * PIECE + kk * NC + cc; NBW[i, j] = 1; j += 1
NBW /= NBW.sum(1, keepdims=True)
def smooth_grid(Dv, n):
    for _ in range(n): Dv = 0.4 * Dv + 0.6 * np.einsum('nk,nki->ni', NBW, Dv[NBI])
    return Dv

# 충돌 몸(자락 뺀 몸통·다리의 가장 큰 덩어리, 칼집 제외)
bw = np.zeros(NV)
for n in G:
    if any(t in n for t in ("Hips", "Spine", "Leg", "Foot", "Toe")): bw += W[:, gi[n]]
par = list(range(N_BODY))
def find(x):
    while par[x] != x: par[x] = par[par[x]]; x = par[x]
    return x
for e in me.edges:
    a, b = e.vertices
    if a < N_BODY and b < N_BODY: par[find(a)] = find(b)
roots = np.array([find(i) for i in range(N_BODY)]); ur, cnt = np.unique(roots, return_counts=True)
keepv = np.zeros(NV, bool); keepv[:N_BODY] = (roots == ur[np.argmax(cnt)]) & (bw[:N_BODY] > 0.5)
CT = []
for p_ in me.polygons:
    vs = list(p_.vertices)
    if all(keepv[v] for v in vs):
        for k in range(1, len(vs) - 1): CT.append((vs[0], vs[k], vs[k + 1]))
CV = np.unique(np.array(CT).ravel()); CVpos = {v: i for i, v in enumerate(CV)}; CTl = [tuple(CVpos[v] for v in t) for t in CT]
PROBE = [CVpos[v] for v in np.nonzero(keepv & (co[:, 2] > 0.625) & (co[:, 2] < 1.055))[0] if v in CVpos]
OT = []
for p in range(2):
    for k in range(NR1 - 1):
        for c in range(NC - 1):
            a0 = p * PIECE + k * NC + c; q = (a0, a0 + NC, a0 + NC + 1, a0 + 1)      # 원래 겉면과 같은 감기(법선이 바깥)
            OT.append((q[0], q[1], q[2])); OT.append((q[0], q[2], q[3]))
OT = np.array(OT); OTl = [tuple(int(x) for x in t) for t in OT]
LOG["coll"] = dict(tris=len(CT), probe=len(PROBE), ka=KA)

def skin_mats():
    bpy.context.view_layer.update()
    out = np.zeros((len(G), 4, 4))
    for gx, g in enumerate(G):
        pb = arm.pose.bones.get(g)
        out[gx] = np.array(pb.matrix @ arm.data.bones[g].matrix_local.inverted()) if pb else np.eye(4)
    return out
def skin(MB, idx):
    M = np.einsum('ng,gij->nij', W[idx], MB); return np.einsum('nij,nj->ni', M[:, :3, :3], co[idx]) + M[:, :3, 3], M[:, :3, :3]
def acts():
    hz = arm.pose.bones["Hips"].head.z
    ta = gp.thigh_angles(lambda n: (arm.pose.bones[n].head, arm.pose.bones[n].tail))
    c = sst1(P["hip_hi"], P["hip_lo"], hz)
    return np.array([c, c * sst1(P["th0"], P["th1"], ta["Left"]), c * sst1(P["th0"], P["th1"], ta["Right"])]), hz, ta

# ---------------------------------------------------------------- 늘어뜨리기(앞 작업의 사슬 방식, 게임 자세에서)
def drape(S, bv):
    T = S.copy(); gap = P["gap"]; st = P["stiff"]
    def coll(q):
        r_ = bv.find_nearest(Vector(q), 0.15)
        if r_[0] is None: return q
        sd = (Vector(q) - r_[0]).dot(r_[1])
        if sd < gap: q = q + np.array(r_[1]) * (gap - sd)
        return q
    for p in range(2):
        sl = slice(p * PIECE, (p + 1) * PIECE)
        R0 = co[allin[sl]].reshape(NR1, NC, 3); Lv = np.linalg.norm(R0[1:] - R0[:-1], axis=2)
        Tg = S[sl].reshape(NR1, NC, 3).copy()
        for c in range(NC):
            for k in range(KA + 1, NR1):
                prev = Tg[k - 1, c]; dp = Tg[k - 1, c] - Tg[k - 2, c]; dp = dp / max(np.linalg.norm(dp), 1e-9)
                dn = np.array((0.0, 0.0, -1.0)) * (1 - st) + dp * st; dn /= np.linalg.norm(dn)
                q = prev + dn * Lv[k - 1, c]
                for _ in range(5):
                    q = coll(q); d_ = q - prev; q = prev + d_ / max(np.linalg.norm(d_), 1e-9) * Lv[k - 1, c]
                q[2] = max(q[2], P["ground"]); Tg[k, c] = q
        for _ in range(int(P["relax"])):
            Tg[KA + 1:, 1:-1] = 0.5 * Tg[KA + 1:, 1:-1] + 0.25 * (Tg[KA + 1:, :-2] + Tg[KA + 1:, 2:])
            for c in range(NC):
                for k in range(KA + 1, NR1):
                    d_ = Tg[k, c] - Tg[k - 1, c]; q = Tg[k - 1, c] + d_ / max(np.linalg.norm(d_), 1e-9) * Lv[k - 1, c]
                    q = coll(q); q[2] = max(q[2], P["ground"]); Tg[k, c] = q
        T[sl] = Tg.reshape(-1, 3)
    return T

# 조금씩 늘어뜨리기(위치 기반): 지금 자락 모양(몸 밖)에서 출발해 한 번에 pbd_step씩 내리고, 천 길이(세로·가로)는 늘어나지 않게,
# 매번 몸 겉면 밖으로(gap). 조금씩 움직여 허벅지를 뚫고 지나가지 않는다 → 허벅지 위 천은 얹힌 채, 무릎 밖으로 말린 부분만 늘어진다.
EV, EL = [], []
for p in range(2):
    g = np.arange(PIECE).reshape(NR1, NC) + p * PIECE
    for a_, b_ in ((g[:-1, :], g[1:, :]), (g[:, :-1], g[:, 1:])):
        EV.append(np.stack([a_.ravel(), b_.ravel()], 1))
EV = np.concatenate(EV); EL = np.linalg.norm(co[allin[EV[:, 0]]] - co[allin[EV[:, 1]]], axis=1)
FREE = ROWK > KA
LV = np.linalg.norm(np.diff(co[allin].reshape(2, NR1, NC, 3), axis=1), axis=3)       # 세로 마디 길이 (2, NR1-1, NC)
LH = np.linalg.norm(np.diff(co[allin].reshape(2, NR1, NC, 3), axis=2), axis=3)       # 가로 마디 길이 (2, NR1, NC-1)
def vpass(X4):
    """위 줄부터 차례로: 세로 마디가 쉬는 길이보다 길면 아래 정점을 끌어올린다(천은 늘어나지 않는다)"""
    for k in range(KA + 1, NR1):
        d = X4[:, k] - X4[:, k - 1]; l = np.linalg.norm(d, axis=2, keepdims=True)
        X4[:, k] = np.where(l > LV[:, k - 1, :, None], X4[:, k - 1] + d * (LV[:, k - 1, :, None] / np.maximum(l, 1e-9)), X4[:, k])
def drape_pbd(S, bv):
    X = S.copy(); gap = P["gap"]; X4 = X.reshape(2, NR1, NC, 3); fr = np.nonzero(FREE)[0]
    touch = np.zeros(NI, bool)                               # 몸에 닿은 정점은 미끄러지지 않는다(마찰): 중력으로 내리지 않는다
    for _i in fr:
        r_ = bv.find_nearest(Vector(X[_i]), 0.06)
        if r_[0] is not None and (Vector(X[_i]) - r_[0]).dot(r_[1]) < gap + P["touch"]: touch[_i] = True
    for it in range(int(P["pbd_it"])):
        X[:, 2] -= P["pbd_step"] * (FREE & ~touch)
        vpass(X4)
        for _ in range(int(P["pbd_k"])):                    # 가로: 옆 정점과 벌어지지 않게(반씩)
            d = X4[:, KA + 1:, 1:] - X4[:, KA + 1:, :-1]; l = np.linalg.norm(d, axis=3, keepdims=True); L = LH[:, KA + 1:, :, None]
            c = np.where(l > L, d * (1 - L / np.maximum(l, 1e-9)) * 0.5, 0.0)
            X4[:, KA + 1:, :-1] += c; X4[:, KA + 1:, 1:] -= c
        vpass(X4)
        for i in fr:
            r_ = bv.find_nearest(Vector(X[i]), 0.06)
            if r_[0] is None: continue
            sd = (Vector(X[i]) - r_[0]).dot(r_[1])
            if sd < gap: X[i] += np.array(r_[1]) * (gap - sd)
            if sd < gap + P["touch"]: touch[i] = True
        vpass(X4)
        X[:, 2] = np.maximum(X[:, 2], P["ground"])
    return X

def drape_shrink(S, bv):
    """보수적 목표: 자락을 떨어뜨리지 않고, 몸에서 keep보다 멀리 뜬 정점만 가장 가까운 몸 겉면 쪽으로 당긴다(부풂만 줄임).
    허벅지 위에 얹힌 천은 허벅지 위에 그대로 남는다."""
    X = S.copy(); keep = P["keep"]
    for i in np.nonzero(FREE)[0]:
        r_ = bv.find_nearest(Vector(X[i]), 0.6)
        if r_[0] is None: continue
        v = Vector(X[i]) - r_[0]; dist = v.length
        if dist > P["gap"] + keep: X[i] -= np.array(v.normalized()) * (dist - P["gap"] - keep) * P["shrink"]
    return X

# ---------------------------------------------------------------- 자세 모으기
POSES = []
def add_pose(name, kind):
    MB = skin_mats(); a, hz, ta = acts()
    S, R = skin(MB, allin); So, _ = skin(MB, allout); Pb, _ = skin(MB, CV)
    POSES.append(dict(name=name, kind=kind, a=a, S=S, So=So, R=R, Pb=Pb, hz=hz, ta=ta, T=None))
csvs = sorted(f for d in DUMPS for f in glob.glob(d + "/pose_*.csv"))
BYS = {}
nstand = 0
for f in csvs:
    tag = os.path.basename(f)[5:-4]
    for smp in gp.load_csv(f):
        BYS[f"{tag}#{smp['sample']}"] = smp
        if tag.endswith(SKIPF): continue
        if smp["state"] == "crouchwalk" and smp["sample"] % int(P["walk_every"]): continue
        if smp["state"] in ("stand", "move"):
            nstand += 1
            if nstand % int(P["stand_every"]): continue
        gp.apply_sample(arm, smp); add_pose(f"{tag}#{smp['sample']}:{smp['state']}", "game")
for clip, frs in (("Walk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)), ("Run", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)), ("Idle", (0.0,)), ("StandStab", (0.2, 0.5, 0.8)), ("Roll", (0.3, 0.6)),
                  ("CrouchWalk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)), ("CrouchKneelIdle", (0.0,))):
    if not rf.load_clip(arm, clip): continue
    for fr in frs: rf.apply_pose(arm, f"clip:{clip}:{fr}"); add_pose(f"clip:{clip}:{fr}", "clip")
rf.clear_pose(arm)
for nm in ("crouchgame", "crouchwalk"): rf.apply_pose(arm, nm); add_pose(nm, "proc")
rf.clear_pose(arm)
t0 = time.time()
CACHE = OUT + f"/drape_m{int(P['mode'])}_{P['keep']}_{P['shrink']}_{P['touch']}_{P['gap']}_{int(P['pbd_it'])}_{P['pbd_step']}_{int(P['pbd_k'])}_{P['fit_z']}.npz"
cache = dict(np.load(CACHE)) if os.path.isfile(CACHE) else {}
for ps in POSES:
    ps["bv"] = BVHTree.FromPolygons([Vector(x) for x in ps["Pb"]], CTl)
    if ps["a"][0] <= 0.01: ps["T"] = ps["S"]
    elif ps["name"] in cache: ps["T"] = cache[ps["name"]]
    else: ps["T"] = cache[ps["name"]] = (drape_shrink if P["mode"] == 1 else drape_pbd)(ps["S"], ps["bv"])
np.savez_compressed(CACHE, **cache)
LOG["drape_sec"] = round(time.time() - t0, 1); LOG["npose"] = len(POSES); LOG["npose_on"] = sum(1 for ps in POSES if ps["a"][0] > 0.001)
LOG["acts"] = {ps["name"]: [round(float(x), 2) for x in ps["a"]] + [round(ps["hz"], 3), round(ps["ta"]["Left"]), round(ps["ta"]["Right"])] for ps in POSES}
print("##POSES", len(POSES), LOG["npose_on"], "drape sec", LOG["drape_sec"], flush=True)

# ---------------------------------------------------------------- 맞추기
def sdist(bv, q, rmax=0.08):
    r_ = bv.find_nearest(Vector(q), rmax)
    return (None, None, 1.0) if r_[0] is None else (np.array(r_[0]), np.array(r_[1]), (Vector(q) - r_[0]).dot(r_[1]))
for ps in POSES:
    if ps["a"][0] > 0.001: ps["sd0"] = np.array([sdist(ps["bv"], q)[2] for q in ps["S"]])
H = np.zeros((NI, 9, 9)); F = np.zeros((NI, 9))
for ps in POSES:
    a = ps["a"]
    if a[0] <= 0.001: continue
    A = np.concatenate([a[k] * ps["R"] for k in range(3)], axis=2)
    r = ps["T"] - ps["S"]
    H += np.einsum('nki,nkj->nij', A, A); F += np.einsum('nki,nk->ni', A, r)
Hc = np.zeros_like(H); Fc = np.zeros_like(F)
mu = P["mu"] * max(1, LOG["npose_on"])
def solve():
    Dv = np.linalg.solve(H + Hc + mu * np.eye(9)[None], (F + Fc)[:, :, None])[:, :, 0]
    D0, DL, DR = Dv[:, :3], Dv[:, 3:6], Dv[:, 6:]
    D0 = 0.5 * (D0 + mirror(D0)); DL = 0.5 * (DL + mirror(DR)); DR = mirror(DL)
    out = []
    for Dk in (D0, DL, DR):
        Dk = smooth_grid(Dk, int(P["smooth"])) * MASK[:, None]
        ln = np.linalg.norm(Dk, axis=1, keepdims=True); Dk = Dk * np.minimum(1.0, P["maxd"] / np.maximum(ln, 1e-9))
        out.append(Dk)
    return out
def posed(ps, Ds):
    d = sum(ps["a"][k] * Ds[k] for k in range(3)); off = np.einsum('nij,nj->ni', ps["R"], d)
    return ps["S"] + off, ps["So"] + off
def check(Ds, add=True, base=False):
    wcon = P["wcon"]; res = {}
    for ps in POSES:
        a = ps["a"]
        if a[0] <= 0.001: continue
        Y, Yo = posed(ps, Ds); bad_in = 0; bad_out = 0; push = {}
        for i in range(NI):
            if MASK[i] <= 0: continue
            loc, nor, sd = sdist(ps["bv"], Y[i])
            if loc is not None and sd < P["clear"] and sd < ps["sd0"][i] - 0.002:
                bad_in += 1; push[i] = Y[i] + nor * (P["clear"] + 0.003 - sd)
        bvo = BVHTree.FromPolygons([Vector(x) for x in Yo], OTl)
        for v in PROBE:
            q = ps["Pb"][v]
            loc, nor, idx, dist = bvo.find_nearest(Vector(q), 0.08)
            if loc is None: continue
            d = (Vector(q) - loc).dot(nor)
            if d > 0.004 and d > 0.9 * dist:
                if base: ps.setdefault("poke0", set()).add(v); continue
                if v in ps.get("poke0", ()): continue
                bad_out += 1
                for i in OT[idx]:
                    t_ = Y[i] + np.array(nor) * (d + 0.008)
                    if i not in push or np.linalg.norm(t_ - Y[i]) > np.linalg.norm(push[i] - Y[i]): push[i] = t_
        res[ps["name"]] = [bad_in, bad_out]
        if add and push:
            for i, t_ in push.items():
                A = np.concatenate([a[k] * ps["R"][i] for k in range(3)], axis=1)
                Hc[i] += wcon * A.T @ A; Fc[i] += wcon * A.T @ (t_ - ps["S"][i])
    return res
def rms(Ds):
    o = {}
    for ps in POSES:
        if ps["a"][0] <= 0.01: continue
        Y, _ = posed(ps, Ds); m = MASK > 0
        o[ps["name"]] = [round(float(np.sqrt(((ps["S"] - ps["T"])[m] ** 2).sum(1).mean())) * 100, 1), round(float(np.sqrt(((Y - ps["T"])[m] ** 2).sum(1).mean())) * 100, 1)]
    return o
Ds0 = [np.zeros((NI, 3))] * 3
BASE = check(Ds0, add=False, base=True)
LOG["base_poke_by_pose"] = {ps["name"]: len(ps.get("poke0", ())) for ps in POSES if ps.get("poke0")}
print("##BASE pokes(before, excluded)", sum(LOG["base_poke_by_pose"].values()), "poses", len(LOG["base_poke_by_pose"]), flush=True); LOG["base_viol_total"] = [sum(v[0] for v in BASE.values()), sum(v[1] for v in BASE.values())]
Ds = solve()
for it in range(int(P["it"])):
    r_ = check(Ds); tot = [sum(v[0] for v in r_.values()), sum(v[1] for v in r_.values())]
    LOG[f"viol_{it}"] = tot; worst = sorted(r_.items(), key=lambda kv: -sum(kv[1]))[:4]; print("##IT", it, tot, worst, flush=True)
    if tot == [0, 0]: break
    Ds = solve()
FINAL = check(Ds, add=False); LOG["final_viol"] = {k: v for k, v in FINAL.items() if v != [0, 0]}
LOG["final_viol_total"] = [sum(v[0] for v in FINAL.values()), sum(v[1] for v in FINAL.values())]
LOG["rms_cm"] = rms(Ds)
rr = np.array(list(LOG["rms_cm"].values())); LOG["rms_mean_cm"] = [round(float(rr[:, 0].mean()), 1), round(float(rr[:, 1].mean()), 1)]
LOG["shape_cm"] = {nm: [round(float(np.linalg.norm(D, axis=1).mean()) * 100, 1), round(float(np.linalg.norm(D, axis=1).max()) * 100, 1)] for nm, D in zip(("RobeCrouch", "RobeCrouchL", "RobeCrouchR"), Ds)}
print("##FIT", json.dumps({k: LOG[k] for k in ("base_viol_total", "final_viol_total", "rms_mean_cm", "shape_cm")}), flush=True)

for nm, D in zip(("RobeCrouch", "RobeCrouchL", "RobeCrouchR"), Ds):
    X = co.copy(); X[allin] += D; X[allout] += D
    kb = body.shape_key_add(name=nm, from_mix=False); kb.value = 0.0; kb.data.foreach_set("co", X.ravel())
LOG["shape_keys"] = [k.name for k in me.shape_keys.key_blocks]
np.savez_compressed(OUT + "/psd_deltas.npz", D0=Ds[0], DL=Ds[1], DR=Ds[2], allin=allin)

# ---------------------------------------------------------------- 안감 법선: 안쪽 겹 면의 법선을 바깥으로
if "nolining" not in ARGS:
    ln = np.empty(len(me.loops) * 3); me.corner_normals.foreach_get("vector", ln); ln = ln.reshape(-1, 3)
    inner_set = set(allin.tolist()); nfl = 0
    for p in me.polygons:
        vs = p.vertices
        if vs[0] >= N_BODY and all(v in inner_set for v in vs):
            for li in p.loop_indices: ln[li] = -ln[li]
            nfl += 1
    me.normals_split_custom_set([tuple(x) for x in ln]); me.update()
    LOG["lining_faces_flipped"] = nfl

# ---------------------------------------------------------------- 사진: 게임 자세 정면·옆·뒤, 셰이프 끔/켬
def set_keys(a):
    kb = me.shape_keys.key_blocks
    for nm, v in zip(("RobeCrouch", "RobeCrouchL", "RobeCrouchR"), a): kb[nm].value = float(v)
SHOTS = [("웅크려 멈춤(게임 절차 자세)", "proc:crouchgame"), ("웅크려 걷기 왼발 앞", "20261222_162906#13"), ("웅크려 걷기 오른발 앞", "20261222_162906#16"),
         ("웅크려 걷기 두 발 모임", "20261222_162906#21"), ("서기→웅크림 전환 중간", "20261222_162906#10"), ("암살 접근(깊이 숙임)", "20261222_163459#8"),
         ("암살 찌름", "20261222_163459#9"), ("반장 찌르기 순간", "20261222_165453#13"), ("찌른 뒤 선 자세", "20261222_165453#19"),
         ("끌기 움직임", "20261222_163459#25"), ("끌기 멈춤", "20261222_163640#45"),
         ("경비 뒤 찌르기 충격(종 모양 사진)", "20261222_175951#12"), ("공중 암살 착지", "20261222_163824#9"), ("착지 뒤", "20261222_163824#12"), ("달리기(바뀌면 안 됨)", "clip:Run:0.83")]
if "norender" not in ARGS:
    camo = rc.setup_scene((360, 420)); M = [body, hilt]
    for m_ in bpy.data.materials: m_.use_backface_culling = False
    RD = OUT + "/shots"; os.makedirs(RD, exist_ok=True); meta = []
    for label, key in SHOTS:
        if key.startswith("proc:"): rf.apply_pose(arm, key[5:])
        elif key.startswith("clip:"): rf.apply_pose(arm, key)
        elif key in BYS: gp.apply_sample(arm, BYS[key])
        else: continue
        a, hz, ta = acts(); h = arm.pose.bones["Hips"].head; tg = (h.x, h.y - 0.08, max(h.z - 0.12, 0.45))
        n_ = len(meta)
        for on in (0, 1):
            set_keys(a if on else (0, 0, 0))
            for az, vn in ((0, "front"), (90, "side"), (270, "sideR"), (180, "back")):
                rc.aim(camo, tg, az, 8, 1.45); rc.render_one(f"{RD}/{n_:02d}_{on}_{vn}.png", M, False)
        if "notarget" not in ARGS and a[0] > 0.01:      # 늘어뜨린 목표(맞추기 전 기준)를 임시 셰이프로
            MB = skin_mats(); S_, R_ = skin(MB, allin); T_ = (drape_shrink if P["mode"] == 1 else drape_pbd)(S_, BVHTree.FromPolygons([Vector(x) for x in skin(MB, CV)[0]], CTl))
            Dt = np.linalg.solve(R_, (T_ - S_)[:, :, None])[:, :, 0]; X = co.copy(); X[allin] += Dt; X[allout] += Dt
            kt = body.shape_key_add(name="TGT", from_mix=False); kt.data.foreach_set("co", X.ravel()); kt.value = 1.0
            for az, vn in ((0, "front"), (90, "side")):
                rc.aim(camo, tg, az, 8, 1.45); rc.render_one(f"{RD}/{n_:02d}_2_{vn}.png", M, False)
            body.shape_key_remove(kt)
        meta.append(dict(label=label, key=key, a=[round(float(x), 2) for x in a], hz=round(hz, 3), th=[round(ta["Left"]), round(ta["Right"])]))
        set_keys((0, 0, 0))
    json.dump(meta, open(RD + "/meta.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    rf.clear_pose(arm)

# ---------------------------------------------------------------- 내보내기(PSD_STAGE 폴더에만)
if STAGE and "noexport" not in ARGS:
    os.makedirs(STAGE, exist_ok=True)
    for im in bpy.data.images:
        for key_ in TEXN:
            if os.path.splitext(os.path.basename(im.filepath))[0] == key_: im.filepath = f"{EXP}/textures/{key_}.png"
    set_keys((0, 0, 0)); rf.clear_pose(arm)
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    if arm.animation_data: arm.animation_data.action = None
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=STAGE + "/ghost7.fbx", bake_anim=False, **COMMON); LOG["exported"] = STAGE + "/ghost7.fbx"
json.dump(LOG, open(OUT + "/psd_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##DONE", json.dumps({k: LOG[k] for k in ("base_viol_total", "final_viol_total", "rms_mean_cm", "shape_cm", "npose", "drape_sec")}, ensure_ascii=False))
