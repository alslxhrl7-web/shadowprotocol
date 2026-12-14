# 2026-12-14 GHOST-7 도포 3차: 웅크림·앉기에서 자락이 허벅지 위·옆을 덮도록 자락 '모양'을 고친다(+ 웨이트 미세 조정).
# 2차(robe_crouch_fix.py)는 웨이트만 바꿨다. 남은 문제: 앞자락이 허벅지 면에서 5~7.6cm 떠 있고(선반), 허벅지 안쪽 절반만 가리며,
# 앞자락과 옆자락 사이(허벅지 앞·바깥 약 50°)가 비어 있었다.
# 하는 일(정점 수·순서·UV·뼈·재질은 그대로, 자락 정점 위치만 옮긴다. 탈·복건(머리)은 건드리지 않는다):
#   앞자락: 허벅지 앞면 바로 앞(틈 gap)으로 당기고, 바깥쪽으로 넓혀 허벅지 앞·바깥을 감싸게 한다.
#   옆자락: 앞쪽으로 넓혀 앞자락 바깥 가장자리 위로 기와처럼 겹치게 한다(둘 사이 틈을 없앤다).
#   뒷자락: PARAMS["back"]에 따라(기본은 그대로).
# 입력은 항상 05_final_export/_robe2_backup_20261214/ghost7_final.fbx (2차 결과) → 다시 돌려도 같은 결과.
# 뚫림은 2차와 같은 방법(robe_crouch_fix.measure, 같은 면·정점 집합)으로 잰다.
# 사용: blender -b --factory-startup --python robe_shape_fix.py -- [diag] [noexport] [norender]
#   diag     : 고치지 않고 입력(2차본)을 그대로 재고 렌더한다(robe3_before_*)
#   noexport : 05_final_export에 쓰지 않는다(시험)
#   norender : 렌더를 건너뛴다
# 환경 변수 ROBE3_PARAMS(JSON 파일)로 조절 값을 덮어쓸 수 있다. ROBE3_RENDER=이름,이름 으로 렌더를 고를 수 있다. ROBE3_TAG=렌더 이름 앞에 붙는 말.
import bpy, os, sys, json, math, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
sys.path.insert(0, HERE)
import robe_crouch_fix as rf     # 2차 스크립트의 자락 찾기·뚫림 재기·자세를 그대로 쓴다
rc = rf.rc
EXP, WORK, REN = rc.EXP, rc.WORK, rc.REN
SRC = EXP + "/_robe2_backup_20261214/ghost7_final.fbx"
rf.SRC = SRC
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
LOG = {}

# ---------------------------------------------------------------- 조절 값
PARAMS = {
    "taper": 0.04,                            # 자락 면이 아래로 갈수록 좁아지는 것을 허용하는 기울기(m/m). 0이면 아래로 좁아지지 않는다
    "blend_z0": 0.86, "blend_z1": 0.96,       # 이 높이 아래는 새 모양 100%, 위는 원래 모양(허리 이음)
    "front": dict(on=1, gap_top=0.028, gap_hem=0.034, wrap_gap=0.015,   # 허벅지 앞면(가장 튀어나온 곳 기준)과 자락 가운데 면 사이 틈(m)
                  ang=40.0, ang_top=12.0, ang_t1=0.6,                             # 바깥 가장자리가 허벅지 축 둘레로 정면(270°)에서 바깥으로 도는 각(°)
                  wmax=1.6),                            # 너비를 늘이는 한도(배)
    "side": dict(on=1, ang_top=46.0, ang_t1=0.6, ang=62.0,                        # 앞 가장자리가 정옆(0°)에서 앞으로 도는 각(°)
                 over=0.020,                            # 앞자락 면보다 이만큼 바깥(기와처럼 겹침)
                 pull=0.0, wmax=1.5),                   # pull = 아랫단을 다리 쪽으로 당기는 양(m)
    "back": dict(on=0, pull=0.0),
    # 웨이트 추가 조정(2차 웨이트 위에 덧붙임, 2차와 같은 식): 그쪽 허벅지 몫을 아랫단에서 골반·정강이로 돌리는 비율
    #   body = 위쪽 구간에서 밑의 몸 표면 웨이트를 옮겨 받는 비율(body_z0 아래 0 → body_z1 위 1), shin_keep = 2차의 정강이 몫을 남기는 비율
    "w_front": dict(body=1.0, body_z0=0.74, body_z1=0.84, shin_keep=0.3, hip=0.0, hip_t0=0.0, hip_u0=1.0, hip_u1=1.0, shin=0.0, shin_t0=0.5),
    "w_side": dict(unhip=1.0, unhip_u0=0.5, unhip_u1=0.9, hip=0.0, hip_t0=0.0, hip_u0=1.0, hip_u1=1.0, shin=0.0, shin_t0=0.5),
    "w_back": dict(hip=0.0, hip_t0=0.0, hip_u0=1.0, hip_u1=1.0, shin=0.0, shin_t0=0.5),
}
if os.environ.get("ROBE3_PARAMS"):
    for k, v in json.load(open(os.environ["ROBE3_PARAMS"], encoding="utf-8")).items():
        if isinstance(v, dict): PARAMS[k].update(v)
        else: PARAMS[k] = v
Z_TOP, Z_HEM = rf.Z_TOP, rf.Z_HEM
RMAX = 0.17
TAPER = float(PARAMS.get("taper", 0.04))
sstep = rc.smoothstep

# ---------------------------------------------------------------- 허벅지 둘레 재기
class LegEnv:
    """허벅지 축(엉덩 관절~무릎 관절) 둘레의 다리 겉면 반지름 R(각도, 높이). 각도 0 = 바깥, 270 = 앞, 90 = 뒤(왼다리 기준, 오른다리는 좌우를 뒤집는다)."""
    TH = np.arange(0, 360, 5.0); ZS = np.arange(0.58, 1.0001, 0.01)
    def __init__(self, bvh, up, kn, sg):
        self.up, self.kn, self.sg = np.array(up), np.array(kn), sg
        R = np.full((len(self.ZS), len(self.TH)), np.nan)
        for iz, z in enumerate(self.ZS):
            cx, cy = self.axis(z)
            for it, th in enumerate(self.TH):
                a = math.radians(th); d = Vector((sg * math.cos(a), math.sin(a), 0)); o = Vector((cx * sg, cy, z)); far = 0.0; st = 0.0
                for _ in range(12):
                    h = bvh.ray_cast(o + d * st, d, RMAX - st)
                    if h[0] is None: break
                    far = st + h[3]; st = far + 1e-4
                if far > 0: R[iz, it] = far
        self.raw = R.copy()
        for iz in range(len(self.ZS)):              # 빈 칸은 같은 높이의 이웃 각도로 메운다
            ok = np.isfinite(R[iz])
            R[iz] = np.interp(self.TH, self.TH[ok], R[iz, ok], period=360) if ok.sum() >= 3 else 0.09
        M = R.copy()                                 # 가장 튀어나온 곳 기준(±10°, ±2cm)
        for dz in (-2, -1, 0, 1, 2):
            zi = np.clip(np.arange(len(self.ZS)) + dz, 0, len(self.ZS) - 1)
            for dt in (-2, -1, 0, 1, 2): M = np.maximum(M, np.roll(R[zi], dt, axis=1))
        for _ in range(3):                           # 매끈하게
            M = (np.roll(M, 1, 1) + 2 * M + np.roll(M, -1, 1)) / 4
            Mz = M.copy(); Mz[1:-1] = (M[:-2] + 2 * M[1:-1] + M[2:]) / 4; M = np.maximum(M * 0 + Mz, R)
        # 높이 방향으로 곧은 선(각도마다): 0.64~0.92에서 겉면을 모두 덮는 가장 낮은 직선. 아래로 갈수록 좁아지는 기울기는 TAPER까지만 허용
        # → 자락이 갑옷 굴곡을 따라 울퉁불퉁해지지 않고 도포처럼 곧게 떨어진다
        zi = (self.ZS >= 0.635) & (self.ZS <= 0.925); zz = self.ZS[zi]; A = np.zeros(len(self.TH)); B = np.zeros(len(self.TH))
        for it in range(len(self.TH)):
            a = min(np.polyfit(zz, M[zi, it], 1)[0], TAPER); A[it] = a; B[it] = np.max(M[zi, it] - a * zz)
        for _ in range(3):
            A = (np.roll(A, 1) + 2 * A + np.roll(A, -1)) / 4; Bs = (np.roll(B, 1) + 2 * B + np.roll(B, -1)) / 4; B = np.maximum(B, Bs)
        self.R = A[None, :] * self.ZS[:, None] + B[None, :]
    def axis(self, z):
        """높이 z에서 축의 (x·좌우 뒤집은 값, y)"""
        t = (self.up[2] - z) / (self.up[2] - self.kn[2])
        return (self.up[0] + (self.kn[0] - self.up[0]) * t) * self.sg, self.up[1] + (self.kn[1] - self.up[1]) * t
    def r(self, th, z):
        th = np.asarray(th, float) % 360; z = np.asarray(z, float)
        ft = th / 5.0; i0 = np.floor(ft).astype(int) % 72; i1 = (i0 + 1) % 72; a = ft - np.floor(ft)
        fz = np.clip((z - self.ZS[0]) / 0.01, 0, len(self.ZS) - 1.001); j0 = np.floor(fz).astype(int); b = fz - j0
        return (self.R[j0, i0] * (1 - a) + self.R[j0, i1] * a) * (1 - b) + (self.R[j0 + 1, i0] * (1 - a) + self.R[j0 + 1, i1] * a) * b

def edge_lines(s, z, z1=0.90):
    """높이 띠마다 가로 좌표 s의 양 끝을 재서 곧은 선 두 개(아래 끝·위 끝)로 맞춘다. 돌려주는 것: 높이 → (작은 쪽 끝, 큰 쪽 끝)"""
    zc, lo, hi = [], [], []
    for z0 in np.arange(Z_HEM, z1 - 0.019, 0.02):
        m = (z >= z0 - 0.002) & (z < z0 + 0.02)
        if m.sum() < 6: continue
        a, b = np.percentile(s[m], [2, 98]); zc.append(z0 + 0.01); lo.append(a); hi.append(b)
    zc = np.array(zc); l0 = rc.robust_line(zc, np.array(lo)); l1 = rc.robust_line(zc, np.array(hi))
    return lambda zz: (l0[0] * zz + l0[1], l1[0] * zz + l1[1])

def smax(a, b, w=0.012):
    m = b - a
    return a + np.where(m >= w, m, np.where(m <= -w, 0.0, (m + w) ** 2 / (4 * w)))

def shape_front(P, env, sg, pr, info):
    X, Y, Z = P[:, 0] * sg, P[:, 1], P[:, 2]; low = Z < 0.90
    cx, cy = env.axis(Z); t = np.clip((0.86 - Z) / (0.86 - Z_HEM), 0, 1)
    ym = rc.robust_line(Z[low], Y[low]); n_off = (ym[0] * Z + ym[1]) - Y          # 가운데 면에서 바깥(앞)으로 떨어진 양(두께·주름)
    s = X - cx; e_in, e_out = edge_lines(s[low], Z[low])(Z)
    g = pr["gap_top"] + (pr["gap_hem"] - pr["gap_top"]) * t
    thf = np.arange(240, 271, 5.0)
    rho_flat = np.max([env.r(a, Z) * abs(math.sin(math.radians(a))) for a in thf], axis=0) + g      # 평평한 안쪽 부분의 앞뒤 위치
    r_ref = np.mean([env.r(a, Z) for a in (275, 285, 295)], axis=0) + g
    ang = pr["ang_top"] + (pr["ang"] - pr["ang_top"]) * sstep(0, pr["ang_t1"], t)       # 위에서 아래로 서서히 넓어진다(사다리꼴)
    s_tgt = np.radians(ang) * r_ref
    k = np.clip((s_tgt - e_in) / np.maximum(e_out - e_in, 0.03), 1.0, pr["wmax"])
    s2 = e_in + (s - e_in) * k
    th = 270 + np.degrees(np.maximum(s2, 0) / r_ref)
    rho = env.r(th, Z) + g + pr.get("wrap_gap", 0.0) * sstep(275, 300, th) + (rho_flat - env.r(270, Z) - g) * (1 - sstep(270, 300, th)) + n_off
    a = np.radians(th)
    Xn = np.where(s2 <= 0, cx + s2, cx + rho * np.cos(a)); Yn = np.where(s2 <= 0, cy - rho_flat - n_off, cy + rho * np.sin(a))
    info.update(widen_hem=round(float(np.median(k[Z < 0.70])), 2), widen_mid=round(float(np.median(k[(Z > 0.76) & (Z < 0.82)])), 2),
                outer_angle_hem=round(float(th[Z < 0.70].max()), 1))
    return np.stack([Xn * sg, Yn, Z], 1)

def shape_side(P, env, sg, pr, prf, info):
    X, Y, Z = P[:, 0] * sg, P[:, 1], P[:, 2]; low = Z < 0.90
    cx, cy = env.axis(Z); t = np.clip((0.86 - Z) / (0.86 - Z_HEM), 0, 1)
    xm = rc.robust_line(Z[low], X[low]); n_off = X - (xm[0] * Z + xm[1])
    d = np.maximum((xm[0] * Z + xm[1]) - cx - pr["pull"] * t, 0.05)
    s = cy - Y; e_b, e_f = edge_lines(s[low], Z[low])(Z)                        # 앞쪽이 +
    ang = pr["ang_top"] + (pr["ang"] - pr["ang_top"]) * sstep(0, pr["ang_t1"], t)       # 위쪽은 앞자락과 맞닿는 데까지만, 아랫단 쪽에서 겹친다
    over = pr["over"] * sstep(360 - (270 + prf["ang"]) - 4, 360 - (270 + prf["ang"]) + 4, ang)
    s_tgt = np.radians(ang) * d
    k = np.clip((s_tgt - e_b) / np.maximum(e_f - e_b, 0.03), 1.0, pr["wmax"])
    s2 = e_b + (s - e_b) * k
    th = -np.degrees(np.maximum(s2, 0) / d)
    gf = prf["gap_top"] + (prf["gap_hem"] - prf["gap_top"]) * t
    rho = smax(d, env.r(th, Z) + gf + prf.get("wrap_gap", 0.0) * sstep(275, 300, th % 360) * (th < -1) + over) + n_off
    a = np.radians(th)
    Xn = np.where(s2 <= 0, cx + d + n_off, cx + rho * np.cos(a)); Yn = np.where(s2 <= 0, cy - s2, cy + rho * np.sin(a))
    info.update(widen_hem=round(float(np.median(k[Z < 0.70])), 2), widen_mid=round(float(np.median(k[(Z > 0.76) & (Z < 0.82)])), 2),
                front_angle_hem=round(float(th[Z < 0.70].min()), 1))
    return np.stack([Xn * sg, Yn, Z], 1)

def shape_back(P, env, sg, pr, info):
    Z = P[:, 2]; t = np.clip((0.86 - Z) / (0.86 - Z_HEM), 0, 1); out = P.copy(); out[:, 1] -= pr["pull"] * t
    return out

DIRS = [Vector(d).normalized() for d in ((1, 0.13, 0.07), (-1, 0.11, 0.05), (0.09, 1, 0.12), (0.12, -1, 0.06), (0.1, 0.07, 1))]
def point_inside(bv, q):
    """다섯 방향으로 쏜 선의 교차 횟수가 홀수인 쪽이 넷 이상이면 '속'"""
    odd = 0
    for d in DIRS:
        o = Vector(q); c = 0
        for _ in range(40):
            h = bv.ray_cast(o, d, 3.0)
            if h[0] is None: break
            c += 1; o = h[0] + d * 1e-5
        odd += c & 1
    return odd >= 4

# ---------------------------------------------------------------- 렌더
def render_all(arm, body, hilt, mesh, robe, in_panel, tag):
    os.makedirs(REN, exist_ok=True)
    only = os.environ.get("ROBE3_RENDER"); only = only.split(",") if only else None
    co = rc.setup_scene((700, 900))
    if not only or "rest_full" in only:
        rf.clear_pose(arm)
        rc.views(co, [body, hilt], f"{REN}/robe3_{tag}rest_full.png", [((0, 0, 0.9), az, 5, 1.95) for az in (0, 90, 180, 40)], False)
    robe_face = np.array([robe[p].mean() > 0.5 or in_panel[p].all() for p in mesh.wpolys])
    rf.two_tone(body, mesh, robe_face)
    poses = [("rest", "rest"), ("crouch", "crouch"), ("crouchgame", "crouchgame"), ("sit", "sit"), ("crouchwalk", "crouchwalk"), ("walk", "walk"), ("run", "run")]
    if "CrouchWalk" in rf.CLIP_ACTIONS: poses += [("clip_crouchwalk_a", "clip:CrouchWalk:0.0"), ("clip_crouchwalk_b", "clip:CrouchWalk:0.33")]
    if "CrouchKneelIdle" in rf.CLIP_ACTIONS: poses += [("clip_kneel", "clip:CrouchKneelIdle:0.0")]
    if only: poses = [p for p in poses if p[0] in only]
    for label, pose in poses:
        rf.apply_pose(arm, pose)
        h = arm.matrix_world @ arm.pose.bones["Hips"].head
        tgt = (h.x, h.y - 0.12, h.z - 0.28)
        rc.views(co, [body, hilt], f"{REN}/robe3_{tag}{label}.png", [(tgt, az, 6, 1.5) for az in (90, 270, 0, 40)], False)
    rf.clear_pose(arm)

# ---------------------------------------------------------------- 본 작업
if __name__ == "__main__":
    DIAG = "diag" in ARGS
    arm, body, hilt = rf.load_src()
    me = body.data; mesh = rc.Mesh(body); PW = mesh.PW
    img = next(i for i in bpy.data.images if "base_color" in (i.filepath + i.name) and "head" not in (i.filepath + i.name))
    TW, TH = img.size; px = np.empty(TW * TH * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(TH, TW, 4)
    cols = rc.face_colors(mesh, px); r_, g_, b_ = cols.T
    blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6)
    cnt = np.zeros(mesh.nW); cb = np.zeros(mesh.nW)
    for fi, p in enumerate(mesh.wpolys): cnt[p] += 1; cb[p] += blue[fi]
    robe = cb / np.maximum(cnt, 1)
    G, W0 = rc.read_weights(body); gi = {n: i for i, n in enumerate(G)}
    WW = W0[mesh.first].copy()
    vp, kinds, legs, names = rf.panels_of(mesh, robe); in_panel = vp >= 0
    LOG["src"] = SRC; LOG["params"] = PARAMS
    LOG["panels"] = {names[i]: int((vp == i).sum()) for i in range(len(names))}

    # ---- 뚫림 재는 집합(2차와 같은 정의, 고치기 전 모양에서 정한다)
    panel_face = np.array([in_panel[p].all() and PW[p][:, 2].mean() < 0.9 for p in mesh.wpolys])
    face_panel = np.array([vp[p[0]] for p in mesh.wpolys])
    legw = sum(WW[:, gi[n]] for n in ("LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg"))
    leg_vert = (legw > 0.6) & ~in_panel & (robe < 0.3)
    LOG["sets"] = dict(panel_faces=int(panel_face.sum()), leg_verts=int(leg_vert.sum()))
    clip_poses = []
    for clip, fr in (("CrouchWalk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)), ("CrouchKneelIdle", (0.0, 0.5)), ("Run", (0.0, 0.25, 0.5, 0.75))):
        if rf.load_clip(arm, clip): clip_poses += [f"clip:{clip}:{f}" for f in fr]
    ALLP = rf.STATIC + clip_poses
    body_tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if not in_panel[mesh.wpolys[fi]].any()]
    pv = np.nonzero(in_panel & (PW[:, 2] < 0.9))[0]
    DEBUG = bool(os.environ.get("ROBE3_DEBUG")); DBG = {}
    def inside_count(pose):
        """보조 지표: 자세를 잡은 뒤 몸(자락 아닌 면) 속에 들어가 있는 자락 정점 수"""
        rf.apply_pose(arm, pose)
        dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
        P = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", P); PWd = P.reshape(-1, 3)[mesh.first]; ev.to_mesh_clear()
        bv = BVHTree.FromPolygons([Vector(p) for p in PWd], body_tris); n = 0; by = {}
        for v in pv:
            if point_inside(bv, PWd[v]):
                n += 1; k = names[vp[v]]; by[k] = by.get(k, 0) + 1
                if DEBUG: k = f"{k} z{int(PW[v, 2] * 20) / 20:.2f}"; DBG.setdefault(pose, {}); DBG[pose][k] = DBG[pose].get(k, 0) + 1
        return n, by
    def ray_detail(pose):
        """디버그: 2차 방법으로 세어지는 다리 정점이 어디인지(서 있을 때 위치·맞은 자락·거리)"""
        rf.apply_pose(arm, pose)
        dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
        P = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", P); PWd = P.reshape(-1, 3)[mesh.first]; ev.to_mesh_clear(); Nd = mesh.normals(PWd)
        sel = [(tuple(int(x) for x in t), fi) for t, fi in zip(mesh.tris, mesh.tri_face) if panel_face[fi]]
        bv = BVHTree.FromPolygons([Vector(p) for p in PWd], [t for t, _ in sel]); out = []
        for v in np.nonzero(leg_vert)[0]:
            d = Vector(-Nd[v]); h = bv.ray_cast(Vector(PWd[v]) + d * 0.002, d, 0.06)
            if h[0] is not None: out.append(f"{names[face_panel[sel[h[2]][1]]]} ({PW[v,0]:+.2f},{PW[v,1]:+.2f},{PW[v,2]:.2f}) d{h[3]*100:.1f}")
        return sorted(out)
    def measure_all():
        R = {p: rf.measure(arm, body, mesh, panel_face, face_panel, leg_vert, names, p) for p in ALLP}
        for p in ALLP: R[p]["inside"], R[p]["inside_by"] = inside_count(p)
        rf.clear_pose(arm); return R
    def brief(R):
        out = {p: R[p]["n"] for p in rf.STATIC}
        for c in rf.CLIP_ACTIONS: out["clip_" + c] = [R[p]["n"] for p in R if p.startswith(f"clip:{c}:")]
        out["inside"] = {p.replace("clip:", ""): R[p]["inside"] for p in R}
        return out
    LOG["pen_before"] = measure_all(); LOG["brief_before"] = brief(LOG["pen_before"])

    Pn = PW.copy()
    if not DIAG:
        # ---- 모양
        tr = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if not in_panel[mesh.wpolys[fi]].any()]
        bvh = BVHTree.FromPolygons([Vector(p) for p in PW], tr)
        mw = arm.matrix_world; envs = {}
        for sg, U, L in ((1, "LeftUpLeg", "LeftLeg"), (-1, "RightUpLeg", "RightLeg")):
            envs[sg] = LegEnv(bvh, mw @ arm.data.bones[U].head_local, mw @ arm.data.bones[L].head_local, sg)
        LOG["leg_radius"] = {("L" if sg > 0 else "R") + f"_z{z:.2f}": {int(a): round(float(envs[sg].r(a, z)), 3) for a in (240, 270, 300, 330, 0, 30, 60, 90)}
                             for sg in (1, -1) for z in (0.66, 0.74, 0.82, 0.90)}
        bz = 1 - sstep(PARAMS["blend_z0"], PARAMS["blend_z1"], PW[:, 2]); LOG["shape"] = {}
        for i, nm in enumerate(names):
            pr = PARAMS[kinds[i]]
            if not pr.get("on"): continue
            idx = np.nonzero(vp == i)[0]; info = {}
            if kinds[i] == "front": Q = shape_front(PW[idx], envs[legs[i]], legs[i], pr, info)
            elif kinds[i] == "side": Q = shape_side(PW[idx], envs[legs[i]], legs[i], pr, PARAMS["front"], info)
            else: Q = shape_back(PW[idx], envs[legs[i]], legs[i], pr, info)
            Pn[idx] = PW[idx] + (Q - PW[idx]) * bz[idx][:, None]
            # 안전: 몸 속에 들었거나 겉면에 5mm 안으로 붙은 정점은 허벅지 축에서 바깥으로 조금씩 민다
            fixed = 0; env = envs[legs[i]]
            for v in idx:
                if PW[v, 2] >= 0.93: continue
                cx, cy = env.axis(PW[v, 2]); rd = Vector((Pn[v, 0] - cx * legs[i], Pn[v, 1] - cy, 0)).normalized()
                for _ in range(8):
                    q = Vector(Pn[v])
                    if bvh.find_nearest(q)[3] >= 0.005 and not point_inside(bvh, q): break
                    Pn[v] = np.array(q + rd * 0.006); fixed += 1
            dd = np.array([bvh.find_nearest(Vector(Pn[v]))[3] for v in idx if PW[v, 2] < 0.86])
            mv = np.linalg.norm(Pn[idx] - PW[idx], axis=1)
            info.update(moved_max=round(float(mv.max()), 3), pushed_out=fixed, gap_min=round(float(dd.min()), 3), gap_med=round(float(np.median(dd)), 3),
                        x_range_hem=[round(float(v), 3) for v in (Pn[idx][PW[idx, 2] < 0.70][:, 0].min(), Pn[idx][PW[idx, 2] < 0.70][:, 0].max())],
                        y_range_hem=[round(float(v), 3) for v in (Pn[idx][PW[idx, 2] < 0.70][:, 1].min(), Pn[idx][PW[idx, 2] < 0.70][:, 1].max())],
                        hem_z=round(float(Pn[idx][:, 2].min()), 3))
            LOG["shape"][nm] = info
        moved = np.linalg.norm(Pn - PW, axis=1)
        LOG["moved_verts"] = int((moved > 1e-5).sum()); LOG["moved_outside_panels"] = int(((moved > 1e-5) & ~in_panel).sum())
        # ---- 원본 정점에 되돌려 쓰기(정점 수·순서 그대로), 법선은 움직인 곳만 새로
        ln0 = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get("vector", ln0); ln0 = ln0.reshape(-1, 3)
        lv = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", lv)
        me.vertices.foreach_set("co", Pn[mesh.inv].astype(np.float32).ravel()); me.update()
        Nn = mesh.normals(Pn)
        near = (moved > 1e-5).astype(float); near = np.maximum(near, (mesh.lap(near) > 0).astype(float)) > 0
        lw = mesh.inv[lv]; ln = np.where(near[lw][:, None], Nn[lw], ln0)
        me.normals_split_custom_set([tuple(float(c) for c in x) for x in ln]); me.update()

        # ---- 웨이트 추가 조정(2차와 같은 식을 2차 웨이트 위에)
        Wn = WW.copy(); t = np.clip((Z_TOP - PW[:, 2]) / (Z_TOP - Z_HEM), 0, 1)
        from mathutils.interpolate import poly_3d_calc
        for i, nm in enumerate(names):
            s = vp == i; pr = PARAMS["w_" + kinds[i]]; idx = np.nonzero(s)[0]
            U, L = ("LeftUpLeg", "LeftLeg") if legs[i] > 0 else ("RightUpLeg", "RightLeg")
            # (가) 위쪽(사타구니 접힘 구간)은 바로 밑 몸 표면의 웨이트를 옮겨 받는다 → 자락이 밑의 살과 같이 움직여 살이 뚫고 나오지 않는다
            if pr.get("body", 0) > 0:
                Wb = np.zeros((len(idx), len(G)))
                for j, v in enumerate(idx):
                    loc, _, fi, _ = bvh.find_nearest(Vector(Pn[v])); tri = body_tris[fi]
                    bw = poly_3d_calc([Vector(PW[k]) for k in tri], loc)
                    Wb[j] = sum(WW[k] * w_ for k, w_ in zip(tri, bw))
                full = WW.copy(); full[idx] = Wb
                for _ in range(int(pr.get("body_smooth", 6))):
                    full[idx] = 0.5 * full[idx] + 0.5 * mesh.lap(full)[idx]
                for ob, mine in ((("RightUpLeg", "RightLeg"), U) if legs[i] > 0 else (("LeftUpLeg", "LeftLeg"), U),):
                    for o_ in ob: full[idx, gi[mine]] += full[idx, gi[o_]]; full[idx, gi[o_]] = 0      # 반대쪽 다리는 따르지 않는다
                m = (pr["body"] * sstep(pr["body_z0"], pr["body_z1"], PW[idx, 2]))[:, None]
                Wn[idx] = Wn[idx] * (1 - m) + full[idx] * m
            # (나) 2차가 준 정강이 몫을 줄인다(자락이 붙은 만큼, 무릎을 접을 때 아랫단이 허벅지 속으로 끌려가지 않게)
            keep = pr.get("shin_keep", 1.0)
            if keep != 1.0:
                sh0 = Wn[idx, gi[L]].copy(); Wn[idx, gi[L]] = sh0 * keep; Wn[idx, gi[U]] += sh0 * (1 - keep)
            # (나2) 골반 몫을 허벅지로 되돌린다(unhip): 자락 너비 방향 u(0 = 앞쪽·몸 가운데 쪽 가장자리)가 unhip_u0보다 앞이면 전부, unhip_u1 뒤는 그대로
            if pr.get("unhip", 0) > 0:
                w_ = PW[idx, 1] if kinds[i] == "side" else np.abs(PW[idx, 0])
                lo, hi = np.percentile(w_[PW[idx, 2] < 0.9], [2, 98]); uu = np.clip((w_ - lo) / max(hi - lo, 1e-4), 0, 1)
                e2 = pr["unhip"] * (1 - sstep(pr["unhip_u0"], pr["unhip_u1"], uu)) * sstep(0.1, 0.4, t[idx])
                h0 = Wn[idx, gi["Hips"]].copy(); Wn[idx, gi["Hips"]] = h0 * (1 - e2); Wn[idx, gi[U]] += h0 * e2
            # (다) 2차와 같은 식: 그쪽 허벅지 몫을 골반·정강이로 돌린다
            if pr["hip"] == 0 and pr["shin"] == 0: continue
            w = PW[s, 1] if kinds[i] == "side" else np.abs(PW[s, 0])
            lo, hi = np.percentile(w[PW[s, 2] < 0.9], [2, 98]); u_ = sstep(0, 1, (w - lo) / max(hi - lo, 1e-4))
            across = pr["hip_u0"] + (pr["hip_u1"] - pr["hip_u0"]) * u_
            e = np.clip(pr["hip"] * across, 0, 1) * sstep(pr["hip_t0"], 1.0, t[s]); sh = pr["shin"] * sstep(pr["shin_t0"], 1.0, t[s])
            u = Wn[s, gi[U]].copy()
            Wn[s, gi[U]] = u * (1 - e) * (1 - sh); Wn[s, gi[L]] += u * (1 - e) * sh; Wn[s, gi["Hips"]] += u * e
        Wn[in_panel] = rc.limit4(Wn[in_panel])
        wchg = np.abs(Wn - WW).max(1) > 1e-4
        if wchg.any(): rc.write_weights(body, Wn[mesh.inv], np.nonzero(wchg[mesh.inv])[0]); me.update()
        LOG["weights_changed_verts"] = int(wchg.sum())
        DBG.clear()
        LOG["pen_after"] = measure_all(); LOG["brief_after"] = brief(LOG["pen_after"])
        if DEBUG: LOG["ray_detail"] = {p: ray_detail(p) for p in ("rest", "walk", "run")}; rf.clear_pose(arm)
        if DEBUG: LOG["inside_by_height"] = {p: dict(sorted(d.items())) for p, d in DBG.items()}

    # ---- 내보내기(1·2차와 같은 설정)
    if not DIAG and "noexport" not in ARGS:
        bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_robe3_work.blend")
        for im in bpy.data.images:
            for key in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
                if os.path.basename(im.filepath).startswith(key): im.filepath = f"{EXP}/textures/{key}.png"
        COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                      axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                      use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                      add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                      armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
        rf.clear_pose(arm)
        bpy.ops.object.select_all(action='DESELECT')
        for o in (arm, body, hilt): o.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
        LOG["exported"] = EXP + "/ghost7_final.fbx"

    if "norender" not in ARGS:
        render_all(arm, body, hilt, mesh, robe, in_panel, "before_" if DIAG else os.environ.get("ROBE3_TAG", ""))

    if not DIAG and "noexport" not in ARGS:
        LOG["verify_vs_robe2"] = rc.verify(EXP + "/ghost7_final.fbx", SRC)
    name = "robe_shape_fix_diag_log.json" if DIAG else ("robe_shape_fix_trial_log.json" if "noexport" in ARGS else "robe_shape_fix_log.json")
    name = os.environ.get("ROBE3_LOG", name)
    json.dump(LOG, open(WORK + "/" + name, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    print("##BRIEF", json.dumps({k: v for k, v in LOG.items() if k.startswith("brief") or k in ("shape", "sets", "moved_verts", "moved_outside_panels")}, ensure_ascii=False))
