# 2026-12-22 GHOST-7 주인공 도포 자락 드레이프(직접 평가 2차 3-9절: "자락이 종 모양의 굳은 판처럼 벌어져 있다")
#  1) 자락 6장을 다리 축 둘레로 '위에서 가장 튀어나온 곳에서 수직으로 늘어지는' 반지름까지 안으로 당긴다(벌어짐 제거, 두께 유지)
#  2) 세로 주름(바깥쪽으로만) + 아랫단 처짐·물결
#  3) 주름 골을 기본색에 살짝 어둡게 구워 어두운 화면에서도 세로 결이 읽히게
#  4) 어깨: 보호대 아래 검은 띠(몸판과 소매 사이)를 천으로 칠해 소매가 몸판에 이어지게(보호대는 소매 위에 얹힌 모양)
#  5) 도포 남색을 조금 밝고 푸르게(어둠에서 구분)
#  6) RobeSwayL/R/F/B 셰이프를 새 모양 위에 다시 만든다(어제와 같은 식)
# 입력은 항상 Tools/backup_look_1222/Ghost7(고치기 전 게임 파일) → 다시 돌려도 같은 결과. 정점 수·순서·UV·웨이트는 그대로.
# 사용: blender -b --factory-startup --python robe_drape_1222.py -- [noexport] [norender] [key=value ...]
import bpy, os, sys, json, math, shutil, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/"); sys.path.insert(0, HERE)
import robe_shape_fix as rs
rf = rs.rf; rc = rf.rc
PROJ, EXP, WORK = rc.PROJ, rc.EXP, rc.WORK
BK = PROJ + "/Tools/backup_look_1222/Ghost7"
GAME = PROJ + "/Assets/ShadowProtocol/Models/Ghost7"
OUT = os.environ.get("LOOK_OUT", WORK + "/renders_1222"); os.makedirs(OUT, exist_ok=True)
TAG = os.environ.get("LOOK_TAG", "after")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(
    gap_top=0.024, gap_hem=0.034,        # 늘어진 자락 안쪽 면과 몸 겉면 사이 틈(m): 허리 쪽 / 아랫단
    blend_z0=0.90, blend_z1=0.975,        # 이 높이 아래는 새 모양 100%, 위는 원래 모양
    fold_amp=0.022, fold_len=0.085,      # 세로 주름 깊이(m)·간격(m)
    drop=0.03, scallop=0.006,            # 아랫단 처짐(m)·주름 따라 물결(m)
    min_clear=0.010,                     # 몸 겉면과 최소 거리(m)
    shade=0.30,                          # 주름 골 어둡게(기본색 곱 1-shade)
    robe_gain=1.18, robe_blue=1.10,      # 도포 남색 밝기·푸른 기 곱
    sway_amp=0.03, sway_top=0.97,
    diag=0, shoulder=1, pad_z=1.503, band_it=14, band_max=0.012, band_keep=0.006, band_up=0.0, sh_near=0.04, dark_max=0.22, belt=1, belt_top=1.157, fringe_max=0.10, belt_it=30, belt_h=0.075, belt_max=0.02, belt_fill="belt", belt_line=9.0,   # belt_line: 이 높이 위만 천 색(9 = 섬 전체를 허리띠 색으로)
   
    valley=1, val_k=0.030, val_x0=0.12, val_x1=0.31, val_z0=1.42, val_max=0.05,   # 어깨 뒤 구덩이 메우기: 닫기 반경(m), 범위(|x|, 높이), 최대 올림
)
for a_ in ARGS:
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = float(v_)
DIAG = bool(P["diag"])
LOG = {"params": P}

rf.SRC = BK + "/ghost7.fbx"
arm, body, hilt = rf.load_src()
me = body.data
if me.shape_keys: body.shape_key_clear()
assert np.allclose(np.array(body.matrix_world), np.eye(4), atol=1e-5)

def load_px(path):
    im = bpy.data.images.load(path, check_existing=False); im.alpha_mode = 'CHANNEL_PACKED'
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a)
    return im, a.reshape(h, w, 4).copy()
def save_px(im, a, paths):
    im.pixels.foreach_set(np.clip(a, 0, 1).astype(np.float32).ravel()); im.file_format = 'PNG'
    for p in paths:
        os.makedirs(os.path.dirname(p), exist_ok=True); im.filepath_raw = p; im.save()
imB, B = load_px(BK + "/Textures/ghost7_base_color.png")
TH_, TW_ = B.shape[:2]
B0 = B.copy()

mesh = rc.Mesh(body); PW = mesh.PW
cols = rc.face_colors(mesh, B); cr, cg, cb_ = cols.T
fblue = (cb_ > cr * 1.25) & (cb_ > cg * 1.05) & (cb_ > 0.04) & (cb_ < 0.6)
cnt = np.zeros(mesh.nW); cbl = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): cnt[p] += 1; cbl[p] += fblue[fi]
robe = cbl / np.maximum(cnt, 1)
G, W0 = rc.read_weights(body); gi = {n: i for i, n in enumerate(G)}
WW = W0[mesh.first].copy()
vp, kinds, legs, names = rf.panels_of(mesh, robe); in_panel = vp >= 0
LOG["panels"] = {names[i]: int((vp == i).sum()) for i in range(len(names))}

# ---------------------------------------------------------------- 뚫림 재기(3차와 같은 정의)
panel_face = np.array([in_panel[p].all() and PW[p][:, 2].mean() < 0.9 for p in mesh.wpolys])
face_panel = np.array([vp[p[0]] for p in mesh.wpolys])
legw = sum(WW[:, gi[n]] for n in ("LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg"))
leg_vert = (legw > 0.6) & ~in_panel & (robe < 0.3)
clip_poses = []
for clip, fr in (("Walk", (0.0, 0.25, 0.5, 0.75)), ("Run", (0.0, 0.25, 0.5, 0.75)), ("CrouchWalk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)),
                 ("CrouchKneelIdle", (0.0, 0.5)), ("StandStab", (0.2, 0.4, 0.6, 0.8)), ("Roll", (0.3, 0.6))):
    if rf.load_clip(arm, clip): clip_poses += [f"clip:{clip}:{f}" for f in fr]
ALLP = rf.STATIC + clip_poses
body_tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if not in_panel[mesh.wpolys[fi]].any()]
pv = np.nonzero(in_panel & (PW[:, 2] < 0.9))[0]
def inside_count(pose):
    rf.apply_pose(arm, pose)
    dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
    Pd = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", Pd); PWd = Pd.reshape(-1, 3)[mesh.first]; ev.to_mesh_clear()
    bv = BVHTree.FromPolygons([Vector(p) for p in PWd], body_tris); n = 0
    for v in pv:
        if rs.point_inside(bv, PWd[v]): n += 1
    return n
def measure_all():
    R = {}
    for p in ALLP:
        m = rf.measure(arm, body, mesh, panel_face, face_panel, leg_vert, names, p)
        R[p.replace("clip:", "")] = [m["n"], m["worst"], inside_count(p)]
    rf.clear_pose(arm); return R
LOG["pen_before"] = measure_all()

# ---------------------------------------------------------------- 다리 둘레(위에서 늘어지는 반지름)
ZS = np.arange(0.54, 1.0001, 0.01); THS = np.arange(0, 360, 5.0)
bvh_body = BVHTree.FromPolygons([Vector(p) for p in PW], body_tris)
def bone_head(n): return np.array(arm.matrix_world @ arm.data.bones[n].head_local)
class Leg:
    def __init__(self, sg):
        side = "Left" if sg > 0 else "Right"
        self.up, self.kn = bone_head(side + "UpLeg"), bone_head(side + "Leg")
        R = np.full((len(ZS), len(THS)), np.nan)
        for iz, z in enumerate(ZS):
            cx, cy = self.axis(z)
            for it, th in enumerate(THS):
                a = math.radians(th); d = Vector((math.cos(a), math.sin(a), 0)); o = Vector((cx, cy, z))
                lim = 0.27
                if d.x * cx < -1e-6: lim = min(lim, abs(cx) / abs(d.x) + 0.0)   # 몸 가운데 면을 넘어 반대쪽 다리까지 가지 않게
                far = 0.0; st = 0.0
                for _ in range(16):
                    h = bvh_body.ray_cast(o + d * st, d, lim - st)
                    if h[0] is None: break
                    far = st + h[3]; st = far + 1e-4
                if far > 0: R[iz, it] = far
        for iz in range(len(ZS)):
            ok = np.isfinite(R[iz]); R[iz] = np.interp(THS, THS[ok], R[iz, ok], period=360) if ok.sum() >= 3 else 0.09
        self.R = R
        H = R.copy(); top = int(np.searchsorted(ZS, 0.955))
        H[top:] = R[top:]
        for iz in range(top - 1, -1, -1): H[iz] = np.maximum(H[iz + 1], R[iz])
        for _ in range(2):
            Hs = (np.roll(H, 1, 1) + 2 * H + np.roll(H, -1, 1)) / 4; H = np.maximum(H, Hs)
        self.H = H
    def axis(self, z):
        t = (self.up[2] - z) / (self.up[2] - self.kn[2])
        return self.up[0] + (self.kn[0] - self.up[0]) * t, self.up[1] + (self.kn[1] - self.up[1]) * t
    def look(self, A, th, z):
        th = np.asarray(th, float) % 360; ft = th / 5.0; i0 = np.floor(ft).astype(int) % 72; i1 = (i0 + 1) % 72; a = ft - np.floor(ft)
        fz = np.clip((np.asarray(z, float) - ZS[0]) / 0.01, 0, len(ZS) - 1.001); j0 = np.floor(fz).astype(int); b = fz - j0
        return (A[j0, i0] * (1 - a) + A[j0, i1] * a) * (1 - b) + (A[j0 + 1, i0] * (1 - a) + A[j0 + 1, i1] * a) * b
LEG = {1: Leg(1), -1: Leg(-1)}
sstep = rc.smoothstep
Pn = PW.copy()
HEM0 = float(np.percentile(PW[in_panel, 2], 2))
LOG["hem_before"] = round(HEM0, 3)
foldv = np.zeros(mesh.nW)          # 주름 골(1) ~ 마루(0), 텍스처 음영용
if not DIAG:
    shift = np.zeros(mesh.nW); DIR = np.zeros((mesh.nW, 2)); THv = np.zeros(mesh.nW); Rv = np.zeros(mesh.nW)
    for i, nm in enumerate(names):
        L = LEG[legs[i]]; vs = np.nonzero(vp == i)[0]
        ptris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if (vp[mesh.wpolys[fi]] == i).all()]
        bv = BVHTree.FromPolygons([Vector(p) for p in PW], ptris)
        for v in vs:
            x, y, z = PW[v]; cx, cy = L.axis(z); dx, dy = x - cx, y - cy; r = math.hypot(dx, dy)
            if r < 1e-5: continue
            d = Vector((dx / r, dy / r, 0)); h = bv.ray_cast(Vector((cx, cy, z)), d, r + 0.03)
            r_in = min(h[3], r) if h[0] is not None else r
            th = math.degrees(math.atan2(dy, dx)); t = np.clip((P["blend_z1"] - z) / (P["blend_z1"] - HEM0), 0, 1)
            tgt = float(L.look(L.H, th, z)) + P["gap_top"] + (P["gap_hem"] - P["gap_top"]) * t
            shift[v] = max(0.0, r_in - tgt); DIR[v] = (d.x, d.y); THv[v] = th; Rv[v] = r
    raw = shift.copy()
    for _ in range(18):
        s2 = mesh.lap(shift); shift = np.where(in_panel, 0.5 * shift + 0.5 * s2, 0.0)
    shift = np.minimum(shift, raw + 0.01)
    bz = 1 - sstep(P["blend_z0"], P["blend_z1"], PW[:, 2])
    shift *= bz * in_panel
    Pn[:, 0] -= shift * DIR[:, 0]; Pn[:, 1] -= shift * DIR[:, 1]
    LOG["shift_cm"] = {names[i]: [round(float(shift[vp == i].mean()) * 100, 1), round(float(shift[vp == i].max()) * 100, 1)] for i in range(len(names))}
    # ---- 세로 주름 + 처짐
    for i, nm in enumerate(names):
        vs = np.nonzero(vp == i)[0]; XY = Pn[vs][:, :2]; c = XY.mean(0)
        _, _, Vt = np.linalg.svd(XY - c, full_matrices=False); u = (XY - c) @ Vt[0]
        tz = np.clip((P["blend_z1"] - PW[vs, 2]) / (P["blend_z1"] - HEM0), 0, 1)
        ph = 1.7 * i
        w = 0.5 + 0.5 * np.sin(2 * np.pi * u / P["fold_len"] + ph)
        w = np.clip(0.78 * w + 0.22 * (0.5 + 0.5 * np.sin(2 * np.pi * u / (P["fold_len"] * 1.73) + 2.1 * i + 0.6)), 0, 1)
        amp = P["fold_amp"] * sstep(0.12, 0.85, tz)
        Pn[vs, 0] += amp * w * DIR[vs, 0]; Pn[vs, 1] += amp * w * DIR[vs, 1]
        Pn[vs, 2] -= P["drop"] * tz ** 1.5 + P["scallop"] * (1 - w) * tz ** 2
        foldv[vs] = (1 - w) * sstep(0.10, 0.6, tz)
    # ---- 안전: 몸 겉면보다 min_clear 이상 바깥
    fixed = 0
    for i, nm in enumerate(names):
        L = LEG[legs[i]]
        for v in np.nonzero(vp == i)[0]:
            if bz[v] < 0.5: continue
            x, y, z = Pn[v]; cx, cy = L.axis(z); dx, dy = x - cx, y - cy; r = math.hypot(dx, dy)
            need = float(L.look(L.R, math.degrees(math.atan2(dy, dx)), z)) + P["min_clear"]
            if r < need and r > 1e-5: Pn[v, 0] = cx + dx / r * need; Pn[v, 1] = cy + dy / r * need; fixed += 1
    LOG["clear_fixed"] = fixed
    # ---- 자락과 이어진 이웃 정점(허벅지에 붙은 이음)으로 이동을 부드럽게 퍼뜨린다(경계에 턱이 생기지 않게)
    nbr = [[] for _ in range(mesh.nW)]
    for a_, b_ in mesh.edges: nbr[a_].append(int(b_)); nbr[b_].append(int(a_))
    ring = np.where(in_panel, 0, -1); fr = [int(v) for v in np.nonzero(in_panel)[0]]
    for k_ in range(1, 6):
        nx = []
        for v in fr:
            for u in nbr[v]:
                if ring[u] < 0 and PW[u, 2] > 0.74 and PW[u, 2] < 1.0: ring[u] = k_; nx.append(u)
        fr = nx
    ext = np.nonzero((ring >= 1) & (ring <= 4))[0]
    D = Pn - PW
    for _ in range(40):
        Dl = mesh.lap(D); D[ext] = Dl[ext]
    Pn[ext] = PW[ext] + D[ext]
    LOG["ext_verts"] = int(len(ext)); LOG["ext_move_mm"] = round(float(np.linalg.norm(D[ext], axis=1).max()) * 1000, 1) if len(ext) else 0
    me.vertices.foreach_set("co", Pn[mesh.inv].ravel()); me.update()
    mesh.PW = Pn
    LOG["hem_after"] = round(float(np.percentile(Pn[in_panel, 2], 2)), 3)
    LOG["pen_after"] = measure_all()
print("##PEN", json.dumps({k: [LOG["pen_before"][k], LOG.get("pen_after", {}).get(k)] for k in LOG["pen_before"]}))
print("##LOG1", json.dumps({k: v for k, v in LOG.items() if not k.startswith("pen")}, ensure_ascii=False))

# ---------------------------------------------------------------- 텍스처: 주름 골 음영 + 남색 올리기
uvl = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uvl); uvl = uvl.reshape(-1, 2)
def paint_tris(polys, vals, fn):
    """면들의 UV 삼각형 안 텍셀마다 정점 값(붙인 정점 기준 vals)을 보간해 fn(y, x, 값)"""
    for p in polys:
        ls = list(range(p.loop_start, p.loop_start + p.loop_total)); wv = mesh.inv[list(p.vertices)]
        for k in range(1, len(ls) - 1):
            t = uvl[[ls[0], ls[k], ls[k + 1]]] * (TW_, TH_); f = vals[[wv[0], wv[k], wv[k + 1]]]
            x0 = max(int(np.floor(t[:, 0].min())) - 1, 0); x1 = min(int(np.ceil(t[:, 0].max())) + 2, TW_)
            y0 = max(int(np.floor(t[:, 1].min())) - 1, 0); y1 = min(int(np.ceil(t[:, 1].max())) + 2, TH_)
            if x1 <= x0 or y1 <= y0: continue
            xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
            d = (t[1, 1] - t[2, 1]) * (t[0, 0] - t[2, 0]) + (t[2, 0] - t[1, 0]) * (t[0, 1] - t[2, 1])
            if abs(d) < 1e-9: continue
            a = ((t[1, 1] - t[2, 1]) * (xs - t[2, 0]) + (t[2, 0] - t[1, 0]) * (ys - t[2, 1])) / d
            b = ((t[2, 1] - t[0, 1]) * (xs - t[2, 0]) + (t[0, 0] - t[2, 0]) * (ys - t[2, 1])) / d
            c = 1 - a - b; e = 1.0 / max(abs(d) ** 0.5, 1)
            m = (a >= -e) & (b >= -e) & (c >= -e)
            if not m.any(): continue
            val = np.clip(a, 0, 1) * f[0] + np.clip(b, 0, 1) * f[1] + np.clip(c, 0, 1) * f[2]
            fn(slice(y0, y1), slice(x0, x1), m, val)
if not DIAG:
    # 남색 올리기: 도포 색 텍셀만(푸른 기가 있는 어두운 천). 흰 깃·금색·검은 갑옷은 그대로
    r_, g_, b_ = B[..., 0], B[..., 1], B[..., 2]
    clothpx = (b_ > r_ * 1.15) & (b_ > g_ * 1.03) & (b_ > 0.04) & (b_ < 0.6)
    k = np.array([P["robe_gain"] / P["robe_blue"] ** 0.5, P["robe_gain"], P["robe_gain"] * P["robe_blue"]], np.float32)
    B[..., :3] = np.where(clothpx[..., None], B[..., :3] * k, B[..., :3])
    LOG["cloth_px"] = int(clothpx.sum()); LOG["cloth_rgb"] = [B0[clothpx][:, :3].mean(0).round(3).tolist(), B[clothpx][:, :3].mean(0).round(3).tolist()]
    SH = np.zeros((TH_, TW_), np.float32)
    def put(ys, xs, m, val): SH[ys, xs] = np.where(m, np.maximum(SH[ys, xs], val), SH[ys, xs])
    paint_tris([p for p in me.polygons if in_panel[mesh.inv[list(p.vertices)]].all()], foldv, put)
    B[..., :3] *= (1 - P["shade"] * SH ** 1.5)[..., None]

# @@SHOULDER@@
# ---------------------------------------------------------------- 어깨: 보호대 아래 검은 띠를 천으로
CH = {}
if not DIAG and P["shoulder"]:
    imN, N = load_px(BK + "/Textures/ghost7_normal.png"); imO, O = load_px(BK + "/Textures/ghost7_orm.png")
    imM, M = load_px(BK + "/Textures/ghost7_HDRPMask.png"); imE, E = load_px(BK + "/Textures/ghost7_emissive.png")
    assert N.shape[:2] == O.shape[:2] == M.shape[:2] == E.shape[:2] == (TH_, TW_)
    N0_, O0_, M0_ = N.copy(), O.copy(), M.copy()
    FC = np.array([PW[p].mean(0) for p in mesh.wpolys])
    reg = (np.abs(FC[:, 0]) > 0.13) & (np.abs(FC[:, 0]) < 0.36) & (FC[:, 2] > 1.25)
    comps = [np.array(c) for c in mesh.face_components(reg & ~fblue) if len(c) > 100]
    LOG["shoulder_comps"] = [int(len(c)) for c in comps]
    ZT = P.get("pad_z", 1.478)
    sel = np.zeros(len(mesh.wpolys), bool)
    for c in comps: sel[c] = True
    BAND = np.zeros((TH_, TW_), np.float32)
    def putb(ys, xs, m, val):
        w = np.clip((ZT + 0.004 - val) / 0.008, 0, 1) * m
        BAND[ys, xs] = np.maximum(BAND[ys, xs], w)
    paint_tris([p for p in me.polygons if sel[p.index]], PW[:, 2].copy(), putb)
    # 3차(2026-12-22 오후): 어깨 뒤의 틈 메우기. 열린 가장자리(구멍)는 없고, 보호대 판 가장자리가 들뜬 아래로 천이 깊게 말려 들어간
    # 구덩이(너비 3cm, 길이 12cm쯤)가 뒤에서 검은 틈으로 보인다. 어깨 관절에서 바깥으로 본 겉면 반지름 지도를 만들고,
    # 좁은 구덩이만 메운(닫기 연산) 지도까지 구덩이 바닥 정점을 들어 올려 주변 천과 같은 높이의 면으로 만든다. 정점·면 수와 웨이트는 그대로.
    if P["valley"]:
        Xv = mesh.PW.copy(); lifted = np.zeros(mesh.nW, bool); liftmm = 0.0
        G_ = 0.002; KK = int(round(P["val_k"] / G_))
        def filt(A_, fn):
            out_ = A_.copy()
            for dy in range(-KK, KK + 1):
                for dx in range(-KK, KK + 1):
                    if dx * dx + dy * dy > KK * KK: continue
                    out_ = fn(out_, np.roll(np.roll(A_, dy, 0), dx, 1))
            return out_
        # 뒤(+y)와 뒤 위(게임 사진기 쪽)에서 본 깊이 지도. 좁은 구덩이만 메운 지도(닫기)까지, 그 방향에서 보이는 바닥 정점을 끌어낸다.
        for dvec in ((0.0, 1.0, 0.0), (0.0, 0.8, 0.6)):
            d_ = np.array(dvec); d_ /= np.linalg.norm(d_); u_ = np.array([1.0, 0, 0]); v_ = np.cross(d_, u_)
            bvh_ = BVHTree.FromPolygons([Vector(p_) for p_ in Xv], [tuple(int(i_) for i_ in pw) for pw in mesh.wpolys])
            for sx_ in (-1.0, 1.0):
                vreg = (Xv[:, 0] * sx_ > P["val_x0"]) & (Xv[:, 0] * sx_ < P["val_x1"]) & (Xv[:, 2] > P["val_z0"]) & (Xv[:, 2] < 1.57) & (Xv[:, 1] > -0.02)
                if not vreg.any(): continue
                pu, pv, pd = Xv @ u_, Xv @ v_, Xv @ d_
                u0, v0 = pu[vreg].min() - 0.05, pv[vreg].min() - 0.05
                nu, nv = int((pu[vreg].max() + 0.05 - u0) / G_) + 1, int((pv[vreg].max() + 0.05 - v0) / G_) + 1
                Hm = np.full((nv, nu), -1.0, np.float32); Fm = np.full((nv, nu), -1, np.int64)
                for iv in range(nv):
                    for iu in range(nu):
                        o_ = u_ * (u0 + (iu + 0.5) * G_) + v_ * (v0 + (iv + 0.5) * G_) + d_ * 2.0
                        r_ = bvh_.ray_cast(Vector(o_), Vector(-d_), 4.0)
                        if r_[0] is not None: Hm[iv, iu] = 2.0 - r_[3]; Fm[iv, iu] = r_[2]
                C_ = filt(filt(Hm, np.maximum), np.minimum)
                iu = np.clip(((pu - u0) / G_).astype(int), 0, nu - 1); iv = np.clip(((pv - v0) / G_).astype(int), 0, nv - 1)
                need = C_[iv, iu] - pd
                m_ = vreg & (pd >= Hm[iv, iu] - 0.004) & (need > 0.004) & (Hm[iv, iu] > -0.5)
                add = np.minimum(need, P["val_max"]) - 0.0015
                # 구덩이 바닥 면은 크고 그 정점이 보호대 턱 밑에 숨어 있는 경우가 많다 → 구덩이로 보이는 면을 찾아 그 면의 정점도 같은 높이까지 올린다
                pit = (C_ - Hm > 0.006) & (Fm >= 0)
                vt = np.full(mesh.nW, -9.0)
                for f_, c_ in zip(Fm[pit], C_[pit]):
                    pw = mesh.wpolys[f_]
                    if vreg[pw].any(): vt[pw] = np.maximum(vt[pw], c_)
                vreg2 = (Xv[:, 0] * sx_ > P["val_x0"] - 0.02) & (Xv[:, 0] * sx_ < P["val_x1"]) & (Xv[:, 2] > P["val_z0"] - 0.02) & (Xv[:, 2] < 1.57)
                add2 = np.clip(vt - pd - 0.0015, 0, P["val_max"])
                m2 = vreg2 & (add2 > 0.003) & ~m_
                Xv[m_] += d_ * add[m_][:, None]
                Xv[m2] += d_ * add2[m2][:, None]
                LOG["valley_face_%s_%+.1f%+.1f" % ("R" if sx_ < 0 else "L", dvec[0], dvec[2])] = int(m2.sum())
                m_ = m_ | m2; add = np.where(m2, add2, add)
                lifted |= m_; liftmm = max(liftmm, float(add[m_].max()) * 1000 if m_.any() else 0.0)
                LOG["valley_%s_%s" % ("R" if sx_ < 0 else "L", "%+.1f%+.1f" % (dvec[0], dvec[2]))] = int(m_.sum())
        Xs = Xv.copy()
        for _ in range(4):
            Xl = mesh.lap(Xs); Xs[lifted] = 0.5 * Xs[lifted] + 0.5 * Xl[lifted]
        mesh.PW = Xs; me.vertices.foreach_set("co", Xs[mesh.inv].ravel()); me.update()
        LOG["valley_max_mm"] = round(liftmm, 1)
        # 들어 올린 면은 천으로 칠한다(구덩이 안쪽이라 어둡거나 검게 칠해져 있던 자리)
        liftf = np.array([lifted[pw].all() for pw in mesh.wpolys])
        def putv(ys, xs, m, val): BAND[ys, xs] = np.maximum(BAND[ys, xs], m.astype(np.float32))
        paint_tris([p for p in me.polygons if liftf[p.index]], PW[:, 2].copy(), putv)
        LOG["valley_faces"] = int(liftf.sum())
    # 2차(2026-12-22 오후): 보호대 아래에 남은 작은 검은 조각(톱니처럼 보임)과 허리띠 위 등 가운데 검은 타원 조각을 텍셀 단위로 천으로
    dark0 = (~clothpx) & (B0[..., :3].max(-1) < P["dark_max"])
    selc = FC[sel]; near = np.zeros(len(mesh.wpolys), bool)
    cand2 = np.nonzero(reg & ~sel & (FC[:, 2] < ZT + 0.01))[0]
    for i0 in range(0, len(cand2), 400):
        ii = cand2[i0:i0 + 400]; dmin = np.sqrt(((FC[ii][:, None, :] - selc[None, :, :]) ** 2).sum(-1)).min(1)
        near[ii[dmin < P["sh_near"]]] = True
    def putb2(ys, xs, m, val):
        w = np.clip((ZT + 0.004 - val) / 0.008, 0, 1) * m * dark0[ys, xs]
        BAND[ys, xs] = np.maximum(BAND[ys, xs], w)
    paint_tris([p for p in me.polygons if near[p.index]], PW[:, 2].copy(), putb2)
    LOG["shoulder_near_faces"] = int(near.sum())
    BT = P["belt_top"]
    backf = (FC[:, 1] > 0.03) & (np.abs(FC[:, 0]) < 0.17) & (FC[:, 2] > BT - 0.02) & (FC[:, 2] < BT + 0.09)
    BELTM = np.zeros((TH_, TW_), np.float32)
    ovalf = backf & ~fblue                      # 타원 조각 면(검은 면)
    # 타원 조각은 UV에서 따로 떨어진 작은 섬 하나다. 섬 안의 면을 전부 잡는다(면 분류가 섞여 있어 일부만 칠하면 얼룩이 남는다)
    uvd_ = me.uv_layers[0].data
    UVC = np.array([np.mean([uvd_[li].uv[:] for li in p.loop_indices], 0) for p in me.polygons])
    if ovalf.any():
        q0 = np.percentile(UVC[ovalf], 3, axis=0) - 0.004; q1 = np.percentile(UVC[ovalf], 97, axis=0) + 0.004
        xa, xb_ = np.percentile(FC[ovalf, 0], 1) - 0.012, np.percentile(FC[ovalf, 0], 99) + 0.012
        inbox = ((UVC > q0) & (UVC < q1)).all(1) & (FC[:, 1] > 0.0) & (FC[:, 0] > xa) & (FC[:, 0] < xb_) & (FC[:, 2] > BT - 0.06) & (FC[:, 2] < BT + 0.09)
        LOG["belt_island_uv"] = [q0.tolist(), q1.tolist()]; ovalf = inbox
    rimf = np.zeros(len(ovalf), bool)
    fringe = ~clothpx
    ZV = np.zeros((TH_, TW_), np.float32)
    def putb3(ys, xs, m, val):      # 타원 조각은 작은 UV 섬 하나(약 110x40 텍셀)라 섬 전체를 빠짐없이 칠한다
        BELTM[ys, xs] = np.maximum(BELTM[ys, xs], m.astype(np.float32)); ZV[ys, xs] = val
    sidef = (FC[:, 1] > 0.03) & (np.abs(FC[:, 0]) > 0.10) & (np.abs(FC[:, 0]) < 0.17) & (FC[:, 2] > BT - 0.035) & (FC[:, 2] < BT - 0.008) & ~fblue
    SIDE = np.zeros((TH_, TW_), bool)
    def puts(ys, xs, m, val): SIDE[ys, xs] |= m > 0.5
    paint_tris([p for p in me.polygons if sidef[p.index]], PW[:, 2].copy(), puts)
    LOG["belt_side_px"] = int(SIDE.sum())
    def putb3r(ys, xs, m, val):
        w = np.clip((val - BT) / 0.006, 0, 1) * m * fringe[ys, xs]
        BELTM[ys, xs] = np.maximum(BELTM[ys, xs], w)
    px0 = int((BAND > 0).sum())
    if P["belt"]:
        paint_tris([p for p in me.polygons if ovalf[p.index]], PW[:, 2].copy(), putb3)
        paint_tris([p for p in me.polygons if rimf[p.index]], PW[:, 2].copy(), putb3r)
        BAND = np.maximum(BAND, BELTM)
    LOG["belt_oval_faces"] = int(ovalf.sum()); LOG["belt_rim_faces"] = int(rimf.sum())
    LOG["belt_faces"] = int(backf.sum())
    # 천 무늬: 어제 구멍 메울 때 쓴 천 자리(기본색 1580,1656 120x59)를 거울 타일로
    x0, y0, w_, h_ = 1580, 1656, 120, 59
    src = B[y0:y0 + h_, x0:x0 + w_, :3]; sm = src.mean((0, 1))
    if not (sm[2] > sm[0] * 1.15): src = np.tile(B[clothpx][:, :3].mean(0), (h_, w_, 1)); LOG["cloth_src"] = "flat"
    tile = np.concatenate([np.concatenate([src, src[:, ::-1]], 1), np.concatenate([src[::-1], src[::-1, ::-1]], 1)], 0)
    yy, xx = np.nonzero(BAND > 0)
    wgt = BAND[yy, xx][:, None]
    Bpre = B.copy()
    cloth = tile[yy % tile.shape[0], xx % tile.shape[1]] * 0.93          # 겨드랑이 쪽이라 조금 어둡게
    B[yy, xx, :3] = B[yy, xx, :3] * (1 - wgt) + cloth * wgt
    orm_c = np.median(O[clothpx][::97, :3], 0); msk_c = np.median(M[clothpx][::97], 0)
    O[yy, xx, :3] = O[yy, xx, :3] * (1 - wgt) + orm_c * wgt
    M[yy, xx] = M[yy, xx] * (1 - wgt) + msk_c * wgt
    flat = np.array([0.5, 0.5, 1.0], np.float32)
    N[yy, xx, :3] = N[yy, xx, :3] * (1 - 0.75 * wgt) + flat * 0.75 * wgt
    E[yy, xx, :3] *= (1 - wgt)
    if P["belt"]:
        yb, xb = np.nonzero(BELTM > 0); wb = BELTM[yb, xb][:, None]
        def tile4(A, nrm=False):
            s_ = A[y0:y0 + h_, x0:x0 + w_].copy()
            sx = s_[:, ::-1].copy(); sy = s_[::-1].copy(); sxy = s_[::-1, ::-1].copy()
            if nrm: sx[..., 0] = 1 - sx[..., 0]; sy[..., 1] = 1 - sy[..., 1]; sxy[..., 0] = 1 - sxy[..., 0]; sxy[..., 1] = 1 - sxy[..., 1]
            return np.concatenate([np.concatenate([s_, sx], 1), np.concatenate([sy, sxy], 1)], 0)
        ky, kx = yb % (2 * h_), xb % (2 * w_)
        # 섬의 텍셀이 성겨(2mm) 무늬 타일을 쓰면 점박이가 된다 → 고른 색으로: 허리띠 높이 아래는 양옆 허리띠 색, 위는 윗옷 천 색
        isl = (ZV[yb, xb] != 0)
        up = np.where(isl, np.clip((ZV[yb, xb] - P["belt_line"]) / 0.004, 0, 1), 1.0)[:, None] if P["belt_fill"] == "belt" else np.ones((len(yb), 1), np.float32)
        def flat2(A0, cloth_src):
            cm = np.median(cloth_src.reshape(-1, cloth_src.shape[-1]), 0) if cloth_src.ndim == 3 else np.median(cloth_src)
            bm = np.median(A0[SIDE], 0) if SIDE.any() else cm
            return cm, bm
        for A, A0, nrm in ((B, B0, False), (O, O0_, False), (M, M0_, False)):
            ch = 3 if A.ndim == 3 and A is not M else None
            if A.ndim == 3:
                nc = min(3, A.shape[-1]) if A is not M else A.shape[-1]
                cm, bm = flat2(A0[..., :nc], A0[y0:y0 + h_, x0:x0 + w_, :nc])
                flat = cm[None, :] * up + bm[None, :] * (1 - up)
                A[yb, xb, :nc] = np.where(isl[:, None], flat, A[yb, xb, :nc] * (1 - wb) + cm[None, :] * wb)
            else:
                cm, bm = flat2(A0, A0[y0:y0 + h_, x0:x0 + w_]); flat = cm * up[:, 0] + bm * (1 - up[:, 0])
                A[yb, xb] = np.where(isl, flat, A[yb, xb] * (1 - wb[:, 0]) + cm * wb[:, 0])
        N[yb, xb, :3] = np.where(isl[:, None], np.array([0.5, 0.5, 1.0])[None, :], N[yb, xb, :3])
        E[yb, xb, :3] = 0
        LOG["belt_px"] = int(len(yb))
    LOG["band_px"] = int(len(yy)); LOG["band_orm"] = orm_c.round(3).tolist()
    CH = {"ghost7_normal.png": (imN, N), "ghost7_orm.png": (imO, O), "ghost7_HDRPMask.png": (imM, M), "ghost7_emissive.png": (imE, E)}
    # 띠 면 고르기(찢긴 듯 울퉁불퉁한 면 → 천처럼). 띠 안쪽 정점만, 최대 6mm
    cntb = np.zeros(mesh.nW); cnta = np.zeros(mesh.nW)
    for fi, pw in enumerate(mesh.wpolys):
        cnta[pw] += 1
        if (sel[fi] or near[fi]) and FC[fi, 2] < ZT + P["band_up"]: cntb[pw] += 1
    inner = (cntb == cnta) & (cnta > 0) & (mesh.PW[:, 2] < ZT - P["band_keep"])
    X = mesh.PW.copy(); X0 = X.copy()
    for _ in range(int(P.get("band_it", 8))):
        Xl = mesh.lap(X); X[inner] = 0.5 * X[inner] + 0.5 * Xl[inner]
    dlt = X - X0; ln = np.linalg.norm(dlt, axis=1, keepdims=True); dlt *= np.minimum(1, P["band_max"] / np.maximum(ln, 1e-9))
    X = X0 + dlt; mesh.PW = X
    me.vertices.foreach_set("co", X[mesh.inv].ravel()); me.update()
    LOG["band_smooth_verts"] = int(inner.sum())
    # 허리띠 위 타원 자리: 조각 둘레의 접힌 테두리(면의 단차)가 자국으로 보인다 → 그 둘레를 고르게 편다(허리띠 띠는 그대로)
    if P["belt"] and P["belt_it"] > 0:
        X = mesh.PW.copy()
        wv = (np.abs(X[:, 0]) < 0.17) & (X[:, 1] > 0.03) & (X[:, 2] > BT + 0.004) & (X[:, 2] < BT + P["belt_h"])
        X0 = X.copy()
        for _ in range(int(P["belt_it"])):
            Xl = mesh.lap(X); X[wv] = 0.5 * X[wv] + 0.5 * Xl[wv]
        dlt = X - X0; ln = np.linalg.norm(dlt, axis=1, keepdims=True); dlt *= np.minimum(1, P["belt_max"] / np.maximum(ln, 1e-9))
        X = X0 + dlt; mesh.PW = X; me.vertices.foreach_set("co", X[mesh.inv].ravel()); me.update()
        LOG["belt_smooth_verts"] = int(wv.sum()); LOG["belt_smooth_max_mm"] = round(float(np.linalg.norm(dlt, axis=1).max()) * 1000, 1)

# ---------------------------------------------------------------- 텍스처 저장(시험 때는 임시 폴더)
TMP = OUT + "/_tex_tmp"
if not DIAG:
    save_px(imB, B, [TMP + "/ghost7_base_color.png"])
    for f_, (im_, a_) in CH.items(): save_px(im_, a_, [TMP + "/" + f_])
    for im in bpy.data.images:
        if im in (imB,) or any(im is v[0] for v in CH.values()): continue
        bn = os.path.basename(im.filepath)
        for f_, (im_, a_) in CH.items():
            if bn == f_ and tuple(im.size) == (TW_, TH_): im.pixels.foreach_set(np.clip(a_, 0, 1).astype(np.float32).ravel()); im.update()
    for im in bpy.data.images:
        if im is not imB and "base_color" in os.path.basename(im.filepath) and "head" not in os.path.basename(im.filepath) and tuple(im.size) == (TW_, TH_):
            im.pixels.foreach_set(np.clip(B, 0, 1).astype(np.float32).ravel()); im.update()

# ---------------------------------------------------------------- 자락 흔들림 셰이프(어제와 같은 식, 새 모양 위에)
W1 = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", W1); W1 = W1.reshape(-1, 3)
HEM1 = float(np.percentile(W1[in_panel[mesh.inv], 2], 2))
inp = in_panel[mesh.inv]
z = W1[:, 2]; t = np.clip((P["sway_top"] - z) / (P["sway_top"] - HEM1), 0, 1) ** 2 * inp
A = P["sway_amp"]; xs, ys = W1[:, 0], W1[:, 1]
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
LOG["shape_keys"] = [k.name for k in me.shape_keys.key_blocks]; LOG["sway_verts"] = int((t > 0.01).sum())

# ---------------------------------------------------------------- 사진
if "norender" not in ARGS:
    co = rc.setup_scene((700, 900))
    for m_ in bpy.data.materials: m_.use_backface_culling = True
    M = [body, hilt]
    rc.views(co, M, f"{OUT}/{TAG}_full_tex.png", rc.FULL)
    rc.views(co, M, f"{OUT}/{TAG}_skirt_clay.png", rc.LOW + rc.LOWB, True)
    rc.views(co, M, f"{OUT}/{TAG}_skirt_tex.png", rc.LOW + rc.LOWB)
    rc.views(co, M, f"{OUT}/{TAG}_upper_tex.png", rc.UP + rc.SLEEVE)
    rc.set_pose(arm, "armsdown")
    rc.views(co, M, f"{OUT}/{TAG}_armsdown.png", [((0, 0, 1.2), az, 8, 1.3) for az in (0, 180, 50, 230)])
    ps = []
    for label, pose in (("walk", "clip:Walk:0.25"), ("run", "clip:Run:0.25"), ("crouchwalk", "clip:CrouchWalk:0.33"), ("kneel", "clip:CrouchKneelIdle:0.0"), ("stab", "clip:StandStab:0.5")):
        if pose.startswith("clip:") and pose.split(":")[1] not in rf.CLIP_ACTIONS: continue
        rf.apply_pose(arm, pose)
        h = arm.matrix_world @ arm.pose.bones["Hips"].head; tg = (h.x, h.y - 0.05, h.z - 0.22); o = f"{OUT}/_p_{label}.png"
        rc.views(co, M, o, [(tg, az, 6, 1.5) for az in (90, 180, 0, 220)], False); ps.append(o)
    rc.sheet(ps, f"{OUT}/{TAG}_poses.png", 1)
    rf.clear_pose(arm)
if "nocheck" not in ARGS:
    # 확인 사진: 어깨 뒤(팔 내림)와 허리 뒤(서기·숙임 20°·40°: 게임의 웅크림 숙임과 같은 비율로 골반·척추·가슴)
    co = rc.setup_scene((900, 900)); M = [body, hilt]
    rc.set_pose(arm, "armsdown")
    rc.views(co, M, f"{OUT}/{TAG}_shoulder_back.png", [((sx * 0.24, 0.02, 1.42), az, el, 0.42) for sx, az, el in ((-1, 180, 10), (-1, 215, 25), (1, 180, 10), (1, 145, 25))])
    ps = []
    for label, d in (("rest", 0), ("lean20", 20), ("lean40", 40)):
        rc.reset_pose(arm)
        if d:
            rc.rot_bone(arm, "Hips", 'X', d * 0.4)
            for n_ in ("LeftUpLeg", "RightUpLeg"): rc.rot_bone(arm, n_, 'X', -d * 0.4)
            rc.rot_bone(arm, "Spine", 'X', d * 0.35); rc.rot_bone(arm, "Spine1", 'X', d * 0.25)
        h = arm.matrix_world @ arm.pose.bones["Spine"].head; o = f"{OUT}/_w_{label}.png"
        rc.views(co, M, o, [((h.x, h.y, h.z + 0.05), az, el, 0.6) for az, el in ((180, 10), (180, 40), (140, 20), (220, 20))]); ps.append(o)
    rc.sheet(ps, f"{OUT}/{TAG}_waist_lean.png", 1)
    rc.reset_pose(arm)

# ---------------------------------------------------------------- 내보내기
STAGE = os.environ.get("LOOK_STAGE", "")   # 주면 게임 폴더를 건드리지 않고 이 폴더에만 FBX·텍스처를 쓴다(확인 뒤 사람이 한 번에 복사)
if "noexport" not in ARGS and not DIAG:
    if STAGE: os.makedirs(STAGE, exist_ok=True)
    for f_ in os.listdir(TMP):
        if STAGE: shutil.copyfile(f"{TMP}/{f_}", f"{STAGE}/{f_}"); continue
        shutil.copyfile(f"{TMP}/{f_}", f"{GAME}/Textures/{f_}")
        if f_ in ("ghost7_base_color.png", "ghost7_normal.png", "ghost7_orm.png"): shutil.copyfile(f"{TMP}/{f_}", f"{EXP}/textures/{f_}")
    for im in bpy.data.images:
        for key_ in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
            if os.path.basename(im.filepath).startswith(key_): im.filepath = f"{EXP}/textures/{key_}.png"
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    if arm.animation_data: arm.animation_data.action = None
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    if STAGE:
        bpy.ops.export_scene.fbx(filepath=STAGE + "/ghost7.fbx", bake_anim=False, **COMMON); LOG["exported"] = [STAGE + "/ghost7.fbx"]
    else:
        bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
        shutil.copyfile(EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx")
        LOG["exported"] = [EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx"]
json.dump(LOG, open(WORK + f"/robe_drape_1222_{TAG}_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps({k: v for k, v in LOG.items() if not k.startswith("pen")}, ensure_ascii=False))
