# 2026-12-14 GHOST-7 도포(겉옷) 메시 정리.
# 출발점: 게임 모델 Assets/ShadowProtocol/Models/Ghost7/ghost7.fbx (+ Textures). 탈·머리·손·발·리그는 그대로 둔다.
# 하는 일: 허리 아래 자락 6장(앞 2·옆 2·뒤 2)을 매끈한 판으로 다시 펴고(아랫단·옆선 곧게, 두께 고르게, 큼직한 주름),
#          몸통·소매의 울퉁불퉁한 면을 고르고, 소매 끝을 곧게 하고, 자락의 스킨 웨이트를 다리 뼈에 부드럽게 다시 나눈다.
# 사용: blender -b --factory-startup --python robe_clean.py -- [before] [noexport] [norender]
#   before   : 고치기 전 렌더(robe_before_*.png)만 만들고 끝낸다
#   noexport : 05_final_export에 쓰지 않는다(시험)
#   norender : 렌더를 건너뛴다
import bpy, bmesh, os, sys, json, math, shutil, numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
ROOT = os.path.dirname(os.path.dirname(HERE))                      # ghost7_hahoe
PROJ = os.path.dirname(os.path.dirname(os.path.dirname(ROOT)))     # 프로젝트
GAME = PROJ + "/Assets/ShadowProtocol/Models/Ghost7"
EXP = ROOT + "/05_final_export"; WORK = ROOT + "/02_blender_work"; REN = ROOT + "/03_renders_check"
BACKUP = EXP + "/_mask5_backup_20261214"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
LOG = {}

# ---------------------------------------------------------------- 조절 값
HEM_Z = float(os.environ.get("ROBE_HEM_Z", "0.64"))   # 아랫단 높이(m). 무릎 관절 0.557, 원래 아랫단 0.66(앞)~0.70(옆·뒤)
PANEL_T = 0.012                                      # 자락 두께(m)
TOP_Z0, TOP_Z1 = 0.90, 0.97                          # 이 사이에서 '새 판 모양 → 원래 모양'으로 이어 붙인다
FOLD_AMP = 0.006                                     # 자락 세로 주름 깊이(m)
RELAX_ITERS = 25                                     # 자락 판 안에서 정점을 고르게 펴는 횟수
SMOOTH_ITERS = 30                                    # 몸통·소매 면 고르기 횟수

# ---------------------------------------------------------------- 불러오기
def load_game():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=GAME + "/ghost7.fbx")
    arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
    # FBX 안의 상대 경로(textures/…)가 Assets/…/Textures를 가리키게
    for img in bpy.data.images:
        key = {"base_color": "ghost7_base_color", "normal": "ghost7_normal", "orm": "ghost7_orm"}.get(img.name)
        if key: img.filepath = f"{GAME}/Textures/{key}.png"; img.reload()
    return arm, body, hilt

# ---------------------------------------------------------------- 렌더
def setup_scene(res=(700, 900)):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.55, 0.57, 0.6, 1); bg.inputs[1].default_value = 0.9
    for n, rot, e in (("key", (50, 0, -35), 3.0), ("fill", (60, 0, 140), 1.2), ("rim", (70, 0, 200), 1.0)):
        l = bpy.data.lights.new(n, 'SUN'); l.energy = e; l.angle = math.radians(20)
        o = bpy.data.objects.new(n, l); sc.collection.objects.link(o); o.rotation_euler = [math.radians(a) for a in rot]
    cam = bpy.data.cameras.new("cam"); cam.type = 'ORTHO'; co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); sc.camera = co
    cam.clip_start = 0.05; cam.clip_end = 50
    return co

def aim(co, target, az_deg, el_deg, scale, dist=6):
    # az 0 = 앞(캐릭터는 -Y를 본다), 90 = 캐릭터 왼쪽(+X)에서, 180 = 뒤
    az = math.radians(az_deg); el = math.radians(el_deg)
    d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
    t = Vector(target); co.location = t + d * dist
    co.rotation_euler = (t - co.location).to_track_quat('-Z', 'Y').to_euler()
    co.data.ortho_scale = scale

_clay = [None]
def clay_mat():
    if _clay[0] is None:
        m = bpy.data.materials.new("clay"); m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (0.62, 0.62, 0.64, 1); b.inputs["Roughness"].default_value = 0.45
        _clay[0] = m
    return _clay[0]

def render_one(path, meshes, clay):
    saved = []
    if clay:
        for o in meshes:
            saved.append((o, [s.material for s in o.material_slots]))
            for s in o.material_slots: s.material = clay_mat()
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    for o, ms in saved:
        for s, m in zip(o.material_slots, ms): s.material = m

def sheet(paths, out, cols):
    ims = []
    for p in paths:
        im = bpy.data.images.load(p); w, h = im.size
        a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); ims.append(a.reshape(h, w, 4)); bpy.data.images.remove(im)
    h, w = ims[0].shape[:2]; rows = (len(ims) + cols - 1) // cols
    S = np.ones((rows * h, cols * w, 4), np.float32)
    for i, a in enumerate(ims):
        r = rows - 1 - i // cols; c = i % cols
        S[r * h:(r + 1) * h, c * w:(c + 1) * w] = a
    o = bpy.data.images.new("sheet", cols * w, rows * h); o.pixels.foreach_set(S.ravel())
    o.filepath_raw = out; o.file_format = 'PNG'; o.save(); bpy.data.images.remove(o)
    for p in paths:
        try: os.remove(p)
        except OSError: pass

def views(co, meshes, out, specs, clay=False, cols=4):
    ps = []
    for i, (t, az, el, sc_) in enumerate(specs):
        aim(co, t, az, el, sc_); p = f"{os.path.dirname(out)}/_tmp_v{i}.png"; render_one(p, meshes, clay); ps.append(p)
    sheet(ps, out, cols)

# ---------------------------------------------------------------- 자세
def reset_pose(arm):
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()

def rot_bone(arm, name, axis, deg):
    """뼈를 자기 머리(관절) 둘레로, 세계 축 기준으로 돌린다. 부모부터 순서대로 부를 것."""
    pb = arm.pose.bones[name]; bpy.context.view_layer.update()
    h = pb.matrix.translation.copy()
    R = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h)
    pb.matrix = R @ pb.matrix
    bpy.context.view_layer.update()

# 앞으로 드는 것 = X축 둘레 음수(아래(-Z)가 앞(-Y)으로)
POSES = {
    "walk": [("LeftUpLeg", 'X', -40), ("LeftLeg", 'X', 60), ("RightUpLeg", 'X', 25), ("RightLeg", 'X', 10)],
    "run": [("LeftUpLeg", 'X', -60), ("LeftLeg", 'X', 80), ("RightUpLeg", 'X', 35), ("RightLeg", 'X', 40)],
    "crouch": [("LeftUpLeg", 'X', -90), ("LeftLeg", 'X', 110), ("RightUpLeg", 'X', -90), ("RightLeg", 'X', 110)],
    # 팔: 왼팔 위로 60°, 오른팔 내리고(차렷 70°) 앞으로
    "arms": [("LeftArm", 'Y', -60), ("RightArm", 'Y', -70), ("RightForeArm", 'X', -60)],
    "armsdown": [("LeftArm", 'Y', 70), ("RightArm", 'Y', -70), ("LeftUpLeg", 'Y', -20), ("RightUpLeg", 'Y', 20)],
}
def set_pose(arm, name):
    reset_pose(arm)
    for b, ax, deg in POSES.get(name, []): rot_bone(arm, b, ax, deg)

FULL = [((0, 0, 0.9), az, 5, 1.95) for az in (0, 90, 180, 40)]
LOW = [((0, -0.05, 0.62), az, 8, 1.25) for az in (0, 90, 180, 40)]
LOWB = [((0, -0.05, 0.62), az, 8, 1.25) for az in (270, 140, 220, 320)]
UP = [((0, 0, 1.3), az, 5, 0.95) for az in (0, 90, 180, 40)]
SLEEVE = [((0.33, 0, 1.4), 0, 5, 0.6), ((0.33, 0, 1.4), 180, 5, 0.6), ((0.33, 0, 1.4), 60, 30, 0.6), ((-0.33, 0, 1.4), -60, -20, 0.6)]
def render_set(arm, meshes, tag):
    os.makedirs(REN, exist_ok=True)
    co = setup_scene((700, 900))
    set_pose(arm, "rest")
    views(co, meshes, f"{REN}/robe_{tag}_rest_tex.png", FULL)
    views(co, meshes, f"{REN}/robe_{tag}_rest_clay.png", FULL, True)
    views(co, meshes, f"{REN}/robe_{tag}_skirt_clay.png", LOW + LOWB, True)
    views(co, meshes, f"{REN}/robe_{tag}_skirt_tex.png", LOW + LOWB)
    views(co, meshes, f"{REN}/robe_{tag}_upper_clay.png", UP + SLEEVE, True)
    views(co, meshes, f"{REN}/robe_{tag}_upper_tex.png", UP + SLEEVE)
    for p in ("walk", "run", "crouch"):
        set_pose(arm, p)
        views(co, meshes, f"{REN}/robe_{tag}_pose_{p}.png", [((0, -0.15, 0.75), az, 8, 1.6) for az in (90, 270, 30, 150)], True)
    for p in ("arms", "armsdown"):
        set_pose(arm, p)
        views(co, meshes, f"{REN}/robe_{tag}_pose_{p}.png", [((0, 0, 1.05), az, 8, 1.9) for az in (0, 180, 50, 130)], True)
    set_pose(arm, "rest")
    for o in list(bpy.data.objects):
        if o.type in ('LIGHT', 'CAMERA'): bpy.data.objects.remove(o)

# ---------------------------------------------------------------- 메시 도우미(넘파이)
class Mesh:
    """원본 정점(UV 경계로 쪼개짐) ↔ 같은 위치끼리 합친 '붙인 정점' 사이를 오가며 계산한다. 원본 정점 수·순서는 바꾸지 않는다."""
    def __init__(self, obj):
        me = obj.data; self.obj = obj; self.me = me
        n = len(me.vertices); P = np.empty(n * 3, np.float64); me.vertices.foreach_get("co", P); self.P0 = P.reshape(-1, 3).copy()
        key = np.round(self.P0 * 1e5).astype(np.int64)
        _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
        self.inv = inv.ravel(); self.first = first; self.nW = len(first)
        self.PW = self.P0[first].copy()
        self.polys = [np.array(p.vertices) for p in me.polygons]
        self.wpolys = [self.inv[p] for p in self.polys]
        tris = []; tri_face = []
        for fi, p in enumerate(self.wpolys):
            for k in range(1, len(p) - 1): tris.append((p[0], p[k], p[k + 1])); tri_face.append(fi)
        self.tris = np.array(tris); self.tri_face = np.array(tri_face)
        e = set()
        for p in self.wpolys:
            for k in range(len(p)):
                a, b = int(p[k]), int(p[(k + 1) % len(p)])
                if a != b: e.add((min(a, b), max(a, b)))
        self.edges = np.array(sorted(e))
        self.deg = np.bincount(self.edges.ravel(), minlength=self.nW).astype(np.float64)
    def normals(self, PW):
        t = self.tris; fn = np.cross(PW[t[:, 1]] - PW[t[:, 0]], PW[t[:, 2]] - PW[t[:, 0]])
        vn = np.zeros_like(PW)
        for k in range(3): np.add.at(vn, t[:, k], fn)
        l = np.linalg.norm(vn, axis=1, keepdims=True); l[l < 1e-12] = 1
        return vn / l
    def lap(self, X):
        """이웃 평균(붙인 정점 기준)"""
        S = np.zeros_like(X); a, b = self.edges[:, 0], self.edges[:, 1]
        np.add.at(S, a, X[b]); np.add.at(S, b, X[a])
        d = self.deg.copy(); d[d == 0] = 1
        return S / (d[:, None] if X.ndim == 2 else d)
    def face_components(self, face_ok):
        """face_ok인 면끼리 모서리를 공유하면 같은 덩어리"""
        parent = {}
        def find(x):
            while parent[x] != x: parent[x] = parent[parent[x]]; x = parent[x]
            return x
        emap = {}
        for fi, p in enumerate(self.wpolys):
            if not face_ok[fi]: continue
            parent[fi] = fi
            for k in range(len(p)):
                a, b = int(p[k]), int(p[(k + 1) % len(p)]); key = (min(a, b), max(a, b))
                if key in emap:
                    ra, rb = find(emap[key]), find(fi)
                    if ra != rb: parent[ra] = rb
                else: emap[key] = fi
        comps = {}
        for fi in parent: comps.setdefault(find(fi), []).append(fi)
        return sorted(comps.values(), key=len, reverse=True)

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def face_colors(mesh, px):
    me = mesh.me; H, W = px.shape[:2]
    uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    out = np.zeros((len(me.polygons), 3))
    for p in me.polygons:
        u = uv[p.loop_start:p.loop_start + p.loop_total]; c = u.mean(0)
        pts = np.vstack([c[None], (u + c) / 2])
        out[p.index] = px[(pts[:, 1] % 1 * H).astype(int) % H, (pts[:, 0] % 1 * W).astype(int) % W, :3].mean(0)
    return out

def raster(pts, tris, origin, res, shape):
    """2D 삼각형들을 칸에 칠한다. img[iz, is]"""
    img = np.zeros(shape, bool); g = (pts - origin) / res
    for a, b, c in tris:
        A, B, Cc = g[a], g[b], g[c]
        x0 = int(max(0, math.floor(min(A[0], B[0], Cc[0])))); x1 = int(min(shape[1] - 1, math.ceil(max(A[0], B[0], Cc[0]))))
        y0 = int(max(0, math.floor(min(A[1], B[1], Cc[1])))); y1 = int(min(shape[0] - 1, math.ceil(max(A[1], B[1], Cc[1]))))
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.0, np.arange(y0, y1 + 1) + 0.0)
        d = (B[1] - Cc[1]) * (A[0] - Cc[0]) + (Cc[0] - B[0]) * (A[1] - Cc[1])
        if abs(d) < 1e-9:
            img[min(shape[0] - 1, max(0, int(round(A[1])))), min(shape[1] - 1, max(0, int(round(A[0]))))] = True; continue
        l1 = ((B[1] - Cc[1]) * (xs - Cc[0]) + (Cc[0] - B[0]) * (ys - Cc[1])) / d
        l2 = ((Cc[1] - A[1]) * (xs - Cc[0]) + (A[0] - Cc[0]) * (ys - Cc[1])) / d
        m = (l1 >= -0.02) & (l2 >= -0.02) & (1 - l1 - l2 >= -0.02)
        img[y0:y1 + 1, x0:x1 + 1] |= m
    return img

def medfilt(a, k):
    n = len(a); out = a.copy(); h = k // 2
    for i in range(n):
        w = a[max(0, i - h):i + h + 1]; w = w[np.isfinite(w)]
        out[i] = np.median(w) if len(w) else np.nan
    return out

def robust_line(x, y):
    ok = np.isfinite(y)
    if ok.sum() < 4: return 0.0, (np.nanmedian(y) if ok.any() else 0.0)
    x, y = x[ok], y[ok]; c = np.polyfit(x, y, 1)
    for _ in range(3):
        r = np.abs(y - np.polyval(c, x)); keep = r <= max(np.percentile(r, 70), 1e-4)
        if keep.sum() < 4: break
        c = np.polyfit(x[keep], y[keep], 1)
    return float(c[0]), float(c[1])

# ---------------------------------------------------------------- 자락(허리 아래 판) 다시 펴기
def find_panels(mesh, robe, zcut=0.81):
    """자락 = 붙인 정점 가운데 z<zcut인 것끼리만 이었을 때 다리(발까지 이어짐)와 떨어져 있는, 천 색 덩어리.
    색이 아니라 연결로 잡으므로 가장자리·안쪽의 어두운 면도 빠짐없이 들어온다."""
    PW = mesh.PW; low = PW[:, 2] < zcut; parent = np.arange(mesh.nW)
    def find(x):
        while parent[x] != x: parent[x] = parent[parent[x]]; x = parent[x]
        return x
    for a_, b_ in mesh.edges:
        if low[a_] and low[b_]:
            ra, rb = find(a_), find(b_)
            if ra != rb: parent[ra] = rb
    comps = {}
    for v in np.nonzero(low)[0]: comps.setdefault(find(v), []).append(int(v))
    out = []; small = 0
    for c in comps.values():
        c = np.array(c)
        if PW[c, 2].min() < 0.5 or robe[c].mean() < 0.5: continue
        if len(c) < 60: small += 1; continue
        out.append(c)
    return sorted(out, key=len, reverse=True), small

def reshape_panel(mesh, PW, N0, vidx, taken, robe, nbr, name, info):
    """자락 하나: (s 가로, z 높이, n 바깥) 좌표로 옮겨 가장자리를 곧게 하고, 매끈한 가운데 면 ± 두께/2에 다시 놓는다."""
    V = PW[vidx]; low = V[:, 2] < 0.85
    c = V[low].mean(0); xy = V[low, :2] - c[:2]
    w, U = np.linalg.eigh(xy.T @ xy); sdir = U[:, 1]; ndir = np.array([-sdir[1], sdir[0]])
    if ndir @ c[:2] < 0: ndir = -ndir
    if abs(sdir[0]) > abs(sdir[1]):
        if sdir[0] < 0: sdir = -sdir
    elif sdir[1] < 0: sdir = -sdir
    s = (V[:, :2] - c[:2]) @ sdir; n = (V[:, :2] - c[:2]) @ ndir; z = V[:, 2].copy()
    # 가운데 면: n = f(s, z)
    def basis(s_, z_): return np.stack([np.ones_like(s_), z_, s_, s_ * s_, s_ * z_, s_ * s_ * z_], 1)
    fit = z < 0.87
    coef = np.linalg.lstsq(basis(s[fit], z[fit]), n[fit], rcond=None)[0]
    # 자락에 속하는 정점 넓히기: 아래쪽은 '판 두께 안'에 있는 이웃만(허벅지 정점이 딸려 오지 않게), 이음 구간(위)은 천 정점만
    s_lo, s_hi = s.min() - 0.012, s.max() + 0.012
    cur = set(int(v) for v in vidx); frontier = set(cur)
    for it in range(40):
        cand = set()
        for v in frontier:
            for u in nbr[v]:
                if u not in cur and not taken[u]: cand.add(u)
        if not cand: break
        ca = np.array(sorted(cand)); cs = (PW[ca, :2] - c[:2]) @ sdir; cn = (PW[ca, :2] - c[:2]) @ ndir; cz = PW[ca, 2]
        okc = ((robe[ca] > 0.5) | (np.abs(cn - basis(cs, cz) @ coef) < 0.012)) & (cz < 0.985) & (cs > s_lo) & (cs < s_hi)
        new = set(int(v) for v in ca[okc])
        if not new: break
        cur |= new; frontier = new
    vidx = np.array(sorted(cur)); V = PW[vidx]
    s = (V[:, :2] - c[:2]) @ sdir; n = (V[:, :2] - c[:2]) @ ndir; z = V[:, 2].copy()
    f0 = basis(s, z) @ coef
    nd = N0[vidx, :2] @ ndir
    side = np.where(np.abs(nd) > 0.35, np.sign(nd), np.sign(n - f0)); side[side == 0] = 1
    # 이 자락의 삼각형(세 꼭짓점이 모두 자락 안)
    loc = np.full(mesh.nW, -1); loc[vidx] = np.arange(len(vidx))
    t = loc[mesh.tris]; t = t[(t >= 0).all(1)]
    res = 0.002; ZT = 0.90
    def sil(s_, z_):
        o = np.array([s_.min() - 0.02, HEM_Z - 0.25]); shape = (int((1.0 - o[1]) / res) + 2, int((s_.max() + 0.02 - o[0]) / res) + 2)
        return raster(np.stack([s_, z_], 1), t, o, res, shape), o
    def hem_pass(s_, z_):
        img, o = sil(s_, z_); cols = np.arange(img.shape[1]); sc = o[0] + (cols + 0.5) * res
        zmin = np.full(len(cols), np.nan)
        for j in cols:
            r = np.nonzero(img[:, j])[0]
            if len(r): zmin[j] = o[1] + r[0] * res
        # 대표 아랫단(가운데 70% 칸의 중앙값) → 전체를 HEM_Z로 늘이고, 칸마다 남는 차이는 아랫단 근처에서만 흡수
        okc = np.isfinite(zmin); q0, q1 = np.percentile(sc[okc], [15, 85]); mid = okc & (sc >= q0) & (sc <= q1)
        zrep = float(np.median(zmin[mid])); k = (ZT - HEM_Z) / (ZT - zrep)
        zs = np.where(z_ < ZT, ZT + (z_ - ZT) * k, z_)
        zm = np.interp(s_, sc[okc], zmin[okc]); hem_s = ZT + (zm - ZT) * k            # 이 칸의 (늘인 뒤) 아랫단
        delta = np.clip(HEM_Z - hem_s, -0.12, 0.12)
        width = np.maximum(0.06, 2.5 * np.abs(delta))
        wv = 1 - smoothstep(0, 1, (zs - hem_s) / width)
        return np.where(z_ < ZT, zs + delta * wv, z_), zrep
    def side_pass(s_, z_, zlo):
        """줄(높이)마다 왼쪽·오른쪽 끝을 재서 곧은 선에 맞춘다. zlo 아래 줄(아직 톱니인 아랫단)은 건드리지 않는다."""
        img, o = sil(s_, z_); rows = np.arange(img.shape[0]); zr = o[1] + (rows + 0.5) * res
        smin = np.full(len(rows), np.nan); smax = np.full(len(rows), np.nan)
        for i in rows:
            cidx = np.nonzero(img[i])[0]
            if len(cidx): smin[i] = o[0] + cidx[0] * res; smax[i] = o[0] + (cidx[-1] + 1) * res
        sel = (zr > zlo + 0.01) & (zr < 0.86)
        a0, b0 = robust_line(zr[sel], medfilt(smin, 7)[sel]); a1, b1 = robust_line(zr[sel], medfilt(smax, 7)[sel])
        use = np.isfinite(smin) & (zr > zlo)
        smin = np.where(use, smin, a0 * zr + b0); smax = np.where(use, smax, a1 * zr + b1)
        mn = np.interp(z_, zr, smin); mx = np.interp(z_, zr, smax)
        tmn = a0 * z_ + b0; tmx = a1 * z_ + b1
        d0 = np.clip(tmn - mn, -0.08, 0.08); d1 = np.clip(tmx - mx, -0.08, 0.08)
        w0 = 1 - smoothstep(0, 1, (s_ - mn) / np.maximum(0.05, 2.5 * np.abs(d0)))
        w1 = 1 - smoothstep(0, 1, (mx - s_) / np.maximum(0.05, 2.5 * np.abs(d1)))
        return s_ + d0 * w0 + d1 * w1, (a0, b0, a1, b1)
    def hem_in_u(s_, z_, lines):
        """옆선 사이 비율 u(0~1)로 바꿔 아랫단을 잰다(비스듬한 옆선을 아랫단으로 착각하지 않게). z가 바뀐 만큼 s도 같은 u를 따라 옮긴다."""
        a0, b0, a1, b1 = lines
        def pos(u_, zz): return (a0 * zz + b0) + u_ * ((a1 - a0) * zz + (b1 - b0))
        wd = np.maximum((a1 - a0) * z_ + (b1 - b0), 0.03); u = (s_ - (a0 * z_ + b0)) / wd
        z2, zrep = hem_pass(u * 0.2, z_)
        return s_ + pos(u, z2) - pos(u, z_), z2, zrep
    s1, lines = side_pass(s, z, z.min() + 0.07)
    s1, z1, zrep = hem_in_u(s1, z, lines)
    s1, lines = side_pass(s1, z1, HEM_Z)
    s1, z1, _ = hem_in_u(s1, z1, lines)
    s1, lines = side_pass(s1, z1, HEM_Z)
    a0, b0, a1, b1 = lines
    # 가장자리 밖으로 삐져나온 것은 선 위로(톱니·가시가 남지 않게)
    z1 = np.where(z < ZT, np.maximum(z1, HEM_Z), z1)
    inz = z1 < 0.93
    s1 = np.where(inz, np.clip(s1, a0 * z1 + b0, a1 * z1 + b1), s1)
    # 안·밖 판정 바로잡기(이웃 다수결) → 가장자리 정점(rim: 안·밖이 만나는 곳) 찾기
    le = loc[mesh.edges]; le = le[(le >= 0).all(1)]; ea, eb = le[:, 0], le[:, 1]; nv = len(vidx)
    dg = np.bincount(le.ravel(), minlength=nv).astype(float); dg[dg == 0] = 1
    # 안·밖 점수: 법선 방향 + 가운데 면에서 떨어진 쪽 → 이웃끼리 고르게 한 뒤 부호로 정한다(외톨이 오판을 없앤다)
    sc = np.clip(nd, -1, 1) + np.clip((n - f0) / 0.005, -1, 1)
    for it in range(3):
        acc = np.zeros(nv); np.add.at(acc, ea, sc[eb]); np.add.at(acc, eb, sc[ea]); sc = 0.5 * sc + 0.5 * acc / dg
    side = np.where(sc >= 0, 1.0, -1.0)
    for it in range(4):
        acc = np.zeros(nv); np.add.at(acc, ea, side[eb]); np.add.at(acc, eb, side[ea])
        flip = (acc * side) < -0.5 * dg          # 이웃의 3/4 이상이 반대쪽
        if not flip.any(): break
        side = np.where(flip, -side, side)
    opp = np.zeros(nv); np.add.at(opp, ea, side[eb] != side[ea]); np.add.at(opp, eb, side[ea] != side[eb])
    rim = opp > 0
    # 판 안에서 고르게 다시 펴기(톱니를 직선으로 모으며 겹쳐 접힌 면을 편다).
    # 가장자리 정점은 자기가 놓인 선(왼쪽·오른쪽 옆선, 아랫단) 위에서만 미끄러진다. 선에 닿지 않은 가장자리(이음 구간 등)는 고정.
    bz = 1 - smoothstep(TOP_Z0, TOP_Z1, z)
    dist = np.stack([np.abs(s1 - (a0 * z1 + b0)), np.abs((a1 * z1 + b1) - s1), np.abs(z1 - HEM_Z)], 1)
    which = dist.argmin(1); on_edge = ((rim & (dist.min(1) < 0.015)) | (dist.min(1) < 0.003)) & (z < 0.90)
    corner = (dist[:, 2] < 0.004) & (np.minimum(dist[:, 0], dist[:, 1]) < 0.004)      # 아랫단 모서리는 제자리에
    wr = np.where((rim & ~on_edge) | corner, 0.0, bz) * 0.6
    for it in range(RELAX_ITERS):
        As = np.zeros(nv); Az = np.zeros(nv)
        np.add.at(As, ea, s1[eb]); np.add.at(As, eb, s1[ea]); np.add.at(Az, ea, z1[eb]); np.add.at(Az, eb, z1[ea])
        s1 = s1 + wr * (As / dg - s1); z1 = z1 + wr * (Az / dg - z1)
        z1 = np.where(on_edge & (which == 2), HEM_Z, np.maximum(z1, np.where(z < ZT, HEM_Z, -1)))
        s1 = np.where(on_edge & (which == 0), a0 * z1 + b0, s1); s1 = np.where(on_edge & (which == 1), a1 * z1 + b1, s1)
    s1 = np.where(z1 < 0.93, np.clip(s1, a0 * z1 + b0, a1 * z1 + b1), s1)
    # 가운데 면: 옆자락은 퍼짐을 조금 줄인다(길어진 만큼 너무 벌어지지 않게). 주름은 아래로 갈수록 깊게.
    is_side = abs(ndir[0]) > 0.8
    fl = 0.8 if is_side else 0.9
    fT = basis(s1, np.full_like(z1, ZT)) @ coef
    f1 = np.where(z1 < ZT, fT + (basis(s1, z1) @ coef - fT) * fl, basis(s1, z1) @ coef)
    tmn = a0 * z1 + b0; tmx = a1 * z1 + b1; sn = np.clip((s1 - tmn) / np.maximum(tmx - tmn, 1e-3), 0, 1)
    g = smoothstep(0, 1, (ZT - z1) / (ZT - HEM_Z))
    fold = -FOLD_AMP * g * np.cos(2 * math.pi * (1.0 if is_side else 1.5) * sn)
    n1 = f1 + fold + np.clip(sc / 0.25, -1, 1) * PANEL_T / 2      # 가장자리(점수 0 근처)는 둥글게 이어진다
    newV = np.empty_like(V)
    newV[:, :2] = c[:2] + s1[:, None] * sdir + n1[:, None] * ndir; newV[:, 2] = z1
    b = 1 - smoothstep(TOP_Z0, TOP_Z1, z)
    info.append(dict(name=name, verts=int(len(vidx)), center=np.round(c, 3).tolist(), hem_before=round(zrep, 3),
                     width_at_hem=round(float((a1 - a0) * HEM_Z + b1 - b0), 3)))
    return vidx, V + (newV - V) * b[:, None], b

# ---------------------------------------------------------------- 소매 끝 곧게
def sleeve_cuff(mesh, PW, vidx, sgn, info, target=None):
    """소매(팔 둘레의 통): 팔 축 둘레 각도 θ마다 가장 바깥 x를 재서 한 평면으로 맞춘다."""
    V = PW[vidx]; x = V[:, 0] * sgn
    yc, zc = np.median(V[:, 1]), np.median(V[:, 2])
    th = np.arctan2(V[:, 2] - zc, V[:, 1] - yc)
    loc = np.full(mesh.nW, -1); loc[vidx] = np.arange(len(vidx))
    t = loc[mesh.tris]; t = t[(t >= 0).all(1)]
    # θ가 ±π를 넘는 삼각형은 뺀다(가장자리 재는 데만 쓰므로 무방)
    tt = th[t]; t = t[(tt.max(1) - tt.min(1)) < math.pi]
    res = np.array([math.radians(2.0), 0.002]); o = np.array([-math.pi, x.min() - 0.01])
    shape = (int((x.max() + 0.02 - o[1]) / res[1]) + 2, int(2 * math.pi / res[0]) + 1)
    img = raster(np.stack([th, x], 1), t, o, res, shape)
    cols = np.arange(shape[1]); thc = o[0] + (cols + 0.5) * res[0]; xmax = np.full(len(cols), np.nan)
    for j in cols:
        r = np.nonzero(img[:, j])[0]
        if len(r): xmax[j] = o[1] + (r[-1] + 1) * res[1]
    ok = np.isfinite(xmax)
    if target is None: target = float(np.median(xmax[ok]))
    xm = np.interp(th, thc[ok], xmax[ok], period=2 * math.pi)
    d = np.clip(target - xm, -0.08, 0.08)
    w = 1 - smoothstep(0, 1, (xm - x) / np.maximum(0.06, 2.5 * np.abs(d)))
    out = V.copy(); out[:, 0] = (x + d * w) * sgn
    if info is not None: info.append(dict(side="L" if sgn > 0 else "R", verts=int(len(vidx)), cuff_x=round(target, 3), ragged_before=round(float(np.nanmax(xmax) - np.nanmin(xmax)), 3)))
    return out, target

# ---------------------------------------------------------------- 웨이트
def read_weights(obj):
    G = [g.name for g in obj.vertex_groups]; W = np.zeros((len(obj.data.vertices), len(G)))
    for v in obj.data.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    return G, W

def write_weights(obj, W, changed):
    for gi, g in enumerate(obj.vertex_groups):
        idx = [int(i) for i in changed]
        g.remove(idx)
        nz = [i for i in idx if W[i, gi] > 1e-4]
        for i in nz: g.add([i], float(W[i, gi]), 'REPLACE')

def limit4(W):
    W = W.copy(); order = np.argsort(-W, axis=1); drop = order[:, 4:]
    np.put_along_axis(W, drop, 0, axis=1); W[W < 0.005] = 0
    s = W.sum(1, keepdims=True); s[s == 0] = 1
    return W / s

# ---------------------------------------------------------------- 뚫림 재기
def penetration(arm, body, mesh, panel_face, leg_vert, pose):
    """자세를 잡은 뒤, 다리 정점에서 살 안쪽으로 쏜 선이 6cm 안에서 자락 면을 만나면 '자락이 다리 속에 있다'(= 다리가 뚫고 나옴)."""
    set_pose(arm, pose)
    dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
    P = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    PWd = P[mesh.first]; Nd = mesh.normals(PWd)
    tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if panel_face[fi]]
    bvh = BVHTree.FromPolygons([Vector(p) for p in PWd], tris)
    cnt = 0; worst = 0.0
    for v in np.nonzero(leg_vert)[0]:
        o = Vector(PWd[v]); d = Vector(-Nd[v])
        hit = bvh.ray_cast(o + d * 0.002, d, 0.06)
        if hit[0] is not None: cnt += 1; worst = max(worst, hit[3])
    ev.to_mesh_clear(); set_pose(arm, "rest")
    return cnt, round(worst + 0.002, 3)

def section_img(mesh, PW, flags, axis, val, au, av, rng, size=420):
    (u0, u1, v0, v1) = rng; img = np.ones((size, size, 3), np.float32)
    pal = {0: (0.1, 0.1, 0.1), 1: (0.1, 0.2, 0.95)}
    for fi, p in enumerate(mesh.wpolys):
        vs = PW[p]; d = vs[:, axis] - val
        if (d < 0).all() or (d >= 0).all(): continue
        pts = []
        for i in range(len(p)):
            j = (i + 1) % len(p)
            if (d[i] < 0) != (d[j] < 0):
                tt = d[i] / (d[i] - d[j]); q = vs[i] + (vs[j] - vs[i]) * tt; pts.append((q[au], q[av]))
        if len(pts) >= 2:
            (a0, b0), (a1, b1) = pts[0], pts[1]; n = max(2, int(max(abs(a1 - a0) / (u1 - u0), abs(b1 - b0) / (v1 - v0)) * size * 2))
            ts = np.linspace(0, 1, n)
            xs = ((a0 + (a1 - a0) * ts - u0) / (u1 - u0) * size).astype(int); ys = ((b0 + (b1 - b0) * ts - v0) / (v1 - v0) * size).astype(int)
            ok = (xs >= 0) & (xs < size - 1) & (ys >= 0) & (ys < size - 1)
            for dx in (0, 1):
                for dy in (0, 1): img[ys[ok] + dy, xs[ok] + dx] = pal[int(flags[fi])]
    return img

def save_sections(mesh, PW, blue, path):
    zs = (0.95, 0.85, 0.75, 0.65, 0.56)
    top = [section_img(mesh, PW, blue, 2, z, 0, 1, (-0.45, 0.45, -0.45, 0.45)) for z in zs]
    bot = [section_img(mesh, PW, blue, 0, x, 1, 2, (-0.45, 0.45, 0.4, 1.3)) for x in (-0.16, 0.0, 0.16)] + \
          [section_img(mesh, PW, blue, 1, y, 0, 2, (-0.45, 0.45, 0.4, 1.3)) for y in (0.0,)] + \
          [section_img(mesh, PW, blue, 0, 0.4, 1, 2, (-0.25, 0.25, 1.2, 1.7))]
    a = np.concatenate([np.concatenate(bot, 1), np.concatenate(top, 1)], 0)
    h, w = a.shape[:2]; im = bpy.data.images.new("o", w, h); rgba = np.ones((h, w, 4), np.float32); rgba[..., :3] = a
    im.pixels.foreach_set(rgba.ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)

# ---------------------------------------------------------------- 내보낸 것 다시 가져와 검사
def _snapshot(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); d = {"objects": sorted((o.name, o.type) for o in bpy.data.objects)}
    d["bones"] = [(b.name, b.parent.name if b.parent else None) for b in arm.data.bones]
    d["bone_pos"] = np.array([list(arm.matrix_world @ b.head_local) + list(arm.matrix_world @ b.tail_local) for b in arm.data.bones])
    d["arm_xf"] = [list(arm.scale), list(arm.rotation_euler)]
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        me = o.data; P = np.array([o.matrix_world @ v.co for v in me.vertices])
        G, W = read_weights(o); uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uv)
        d[o.name] = dict(P=P, groups=G, W=W, uv=uv, polys=len(me.polygons), tris=sum(len(p.vertices) - 2 for p in me.polygons),
                         mats=[m.name for m in me.materials], uvname=me.uv_layers.active.name, xf=[list(o.scale), list(o.rotation_euler)],
                         images=sorted(os.path.basename(i.filepath) for i in bpy.data.images))
    return d

def verify(new_path, game_path):
    A = _snapshot(game_path); B = _snapshot(new_path); R = {}
    R["objects_same"] = A["objects"] == B["objects"]
    R["bones"] = len(B["bones"]); R["bones_same_names_parents"] = A["bones"] == B["bones"]
    R["bone_pos_maxdiff"] = float(np.abs(A["bone_pos"] - B["bone_pos"]).max())
    R["armature_transform_same"] = bool(np.allclose(A["arm_xf"], B["arm_xf"], atol=1e-6))
    for n in ("ghost7_body", "ghost7_sheathHilt"):
        a, b = A[n], B[n]; r = {}
        r["verts"] = [len(a["P"]), len(b["P"])]; r["polys"] = [a["polys"], b["polys"]]; r["tris"] = [a["tris"], b["tris"]]
        r["groups_same"] = a["groups"] == b["groups"]; r["groups"] = len(b["groups"])
        r["materials"] = b["mats"]; r["materials_same"] = a["mats"] == b["mats"]; r["uv_name_same"] = a["uvname"] == b["uvname"]
        r["images"] = b["images"]; r["images_same"] = a["images"] == b["images"]; r["object_transform_same"] = bool(np.allclose(a["xf"], b["xf"], atol=1e-6))
        if len(a["P"]) == len(b["P"]):
            d = np.linalg.norm(a["P"] - b["P"], axis=1); r["pos_maxdiff_all"] = float(d.max()); r["moved_verts"] = int((d > 1e-5).sum())
            r["uv_maxdiff"] = float(np.abs(a["uv"] - b["uv"]).max()) if len(a["uv"]) == len(b["uv"]) else "루프 수 다름"
            if n == "ghost7_body":
                gi = {g: i for i, g in enumerate(a["groups"])}
                head = a["W"][:, gi["Head"]] > 0.5; r["head_verts"] = int(head.sum()); r["head_pos_maxdiff"] = float(d[head].max())
                r["head_weight_maxdiff"] = float(np.abs(a["W"][head] - b["W"][head]).max())
                hand = sum(a["W"][:, i] for g, i in gi.items() if "Hand" in g) > 0.5; r["hand_pos_maxdiff"] = float(d[hand].max())
                foot = sum(a["W"][:, gi[g]] for g in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase")) > 0.5; r["foot_pos_maxdiff"] = float(d[foot].max())
                r["weights_changed_verts"] = int((np.abs(a["W"] - b["W"]).max(1) > 1e-3).sum())
                r["weight_sum_min_max"] = [float(b["W"].sum(1).min()), float(b["W"].sum(1).max())]
                r["max_influences"] = int((b["W"] > 0).sum(1).max())
                r["height"] = float(b["P"][:, 2].max() - b["P"][:, 2].min()); r["feet_min"] = float(b["P"][:, 2].min())
        R[n] = r
    return R

# ---------------------------------------------------------------- 본 작업
if __name__ == "__main__":
    arm, body, hilt = load_game()
    if "before" in ARGS:
        render_set(arm, [body, hilt], "before")
        sys.exit(0)
    me = body.data
    mesh = Mesh(body); PW = mesh.PW.copy(); N0 = mesh.normals(PW)
    LOG["verts"] = len(me.vertices); LOG["welded_verts"] = mesh.nW
    LOG["faces_before"] = len(me.polygons); LOG["tris_before"] = int(len(mesh.tris))
    img = bpy.data.images["base_color"]; TW, TH = img.size
    px = np.empty(TW * TH * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(TH, TW, 4)
    cols = face_colors(mesh, px); r_, g_, b_ = cols.T
    blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6)
    white = (r_ > 0.55) & (g_ > 0.55) & (b_ > 0.55)
    G, W0 = read_weights(body); gi = {n: i for i, n in enumerate(G)}
    WW = W0[mesh.first].copy()

    # 정점마다 '천' 정도(둘러싼 면 가운데 남색 비율)
    cnt = np.zeros(mesh.nW); cb = np.zeros(mesh.nW); cw = np.zeros(mesh.nW)
    for fi, p in enumerate(mesh.wpolys):
        cnt[p] += 1; cb[p] += blue[fi]; cw[p] += white[fi]
    robe = cb / np.maximum(cnt, 1); whitev = cw / np.maximum(cnt, 1)

    # ---- 1) 자락
    seeds, LOG["small_loose_pieces"] = find_panels(mesh, robe); comps = seeds; vpanel = np.full(mesh.nW, -1)
    nbr = [[] for _ in range(mesh.nW)]
    for a_, b2 in mesh.edges: nbr[a_].append(int(b2)); nbr[b2].append(int(a_))
    taken = PW[:, 2] < 0.81          # 아래쪽은 덩어리로 이미 정해졌다(다리 정점이 끼어들지 않게). 넓히기는 위쪽(이음 구간)으로만
    LOG["panels"] = []; panel_b = np.zeros(mesh.nW); panel_leg = np.zeros(mesh.nW); panel_kind = np.zeros(mesh.nW, int)
    Pn = PW.copy()
    for i in range(len(comps)):
        vidx = seeds[i]; c = PW[vidx].mean(0)
        if len(vidx) < 60: continue
        kind = "side" if abs(c[0]) > 0.2 else ("front" if c[1] < 0 else "back")
        name = kind + ("_L" if c[0] > 0 else "_R")
        vidx, newP, bb = reshape_panel(mesh, PW, N0, vidx, taken, robe, nbr, name, LOG["panels"])
        taken[vidx] = True; vpanel[vidx] = i; Pn[vidx] = newP
        panel_b[vidx] = bb; panel_leg[vidx] = 1 if c[0] > 0 else -1; panel_kind[vidx] = {"front": 1, "side": 2, "back": 3}[kind]
    in_panel = vpanel >= 0

    # ---- 2) 소매 끝
    fz = np.array([PW[p][:, 2].mean() for p in mesh.wpolys]); fx = np.array([PW[p][:, 0].mean() for p in mesh.wpolys])
    LOG["sleeves"] = []; sleeve_v = np.zeros(mesh.nW, bool)
    for sgn in (1, -1):
        cs = mesh.face_components(blue & (fz > 1.15) & (fx * sgn > 0.2))
        if not cs: continue
        vs = np.unique(np.concatenate([mesh.wpolys[fi] for fi in cs[0]]))
        # 소매 안쪽(컵 모양)·끝의 어두운 면도 포함: 소매 정점에 둘러싸인 면
        vset = np.zeros(mesh.nW, bool); vset[vs] = True; xcap = (PW[vs][:, 0] * sgn).max()
        # 소매 끝 근처에서 팔 축에서 충분히 떨어진(= 팔이 아니라 소매 통·안쪽 면인) 이웃 정점을 색과 상관없이 넣는다
        yc_, zc_ = np.median(PW[vs, 1]), np.median(PW[vs, 2])
        rad = np.hypot(PW[:, 1] - yc_, PW[:, 2] - zc_); xs_ = PW[:, 0] * sgn
        okv = (xs_ > xcap - 0.12) & (xs_ < xcap + 0.004) & (rad > 0.068)
        frontier = set(int(v) for v in vs)
        for it in range(40):
            new = set()
            for v in frontier:
                for u in nbr[v]:
                    if not vset[u] and okv[u]: new.add(u)
            if not new: break
            vset[list(new)] = True; frontier = new
        vs = np.nonzero(vset)[0]; sleeve_v[vs] = True
        Pn[vs], tgt = sleeve_cuff(mesh, Pn, vs, sgn, LOG["sleeves"])
        # 두 번째: 겉면(법선이 팔 축 바깥쪽)과 안쪽 면이 만나는 테두리 정점을 찾아 끝 평면에 붙인다(찢긴 홈 메우기)
        Nc = mesh.normals(Pn); rv = np.stack([Pn[:, 1] - yc_, Pn[:, 2] - zc_], 1); rv /= np.maximum(np.linalg.norm(rv, axis=1, keepdims=True), 1e-6)
        outw = (Nc[:, 1] * rv[:, 0] + Nc[:, 2] * rv[:, 1]) > 0
        e_ = mesh.edges[vset[mesh.edges].all(1)]; diff = outw[e_[:, 0]] != outw[e_[:, 1]]
        rimv = np.unique(e_[diff].ravel()); rimv = rimv[Pn[rimv, 0] * sgn > tgt - 0.07]
        Pn[rimv, 0] = tgt * sgn
        LOG["sleeves"][-1]["rim_snapped"] = int(len(rimv))
    # ---- 3) 몸통·소매·깃 면 고르기(토빈 방식: 줄지 않게 번갈아), 자락은 이음 구간만
    headw = WW[:, gi["Head"]] if "Head" in gi else np.zeros(mesh.nW)
    handw = sum(WW[:, i] for n, i in gi.items() if "Hand" in n)
    collar = (whitev > 0.5) & (headw < 0.05) & (PW[:, 2] > 1.3) & (PW[:, 2] < 1.62)
    mask = np.where(in_panel, 1 - panel_b, np.maximum(robe, collar * 0.7))
    mask[(headw > 0.3) | (handw > 0.3)] = 0
    mask = np.minimum(mask, mesh.lap(mask) * 1.5)          # 경계에서는 약하게
    mask = np.clip(mask, 0, 1)
    X = Pn.copy()
    for it in range(SMOOTH_ITERS):
        X = X + mask[:, None] * 0.55 * (mesh.lap(X) - X)
        X = X - mask[:, None] * 0.50 * (mesh.lap(X) - X)
    d = X - Pn; dl = np.linalg.norm(d, axis=1, keepdims=True); lim = 0.03
    Pn = Pn + d * np.minimum(1, lim / np.maximum(dl, 1e-9))
    moved = np.linalg.norm(Pn - PW, axis=1)
    LOG["moved_verts"] = int((moved > 1e-5).sum()); LOG["moved_max"] = round(float(moved.max()), 4)

    # ---- 4) 웨이트: 자락은 그쪽 허벅지 뼈를 따라가게(위는 골반과 부드럽게), 그 뒤 천 전체를 이웃끼리 조금 고르게
    Wn = WW.copy()
    for leg, bn in ((1, "LeftUpLeg"), (-1, "RightUpLeg")):
        sel = in_panel & (panel_leg == leg)
        tfrac = 1 - smoothstep(0.82, 0.99, PW[sel, 2])
        proc = np.zeros((sel.sum(), len(G))); proc[:, gi[bn]] = tfrac; proc[:, gi["Hips"]] = 1 - tfrac
        bsel = panel_b[sel][:, None]
        Wn[sel] = WW[sel] * (1 - bsel) + proc * bsel
    wmask = np.where(in_panel, 1.0, robe) * (PW[:, 2] < 1.02)
    for it in range(4):
        Wn = Wn + wmask[:, None] * 0.5 * (mesh.lap(Wn) - Wn)
    umask = robe * (PW[:, 2] >= 1.02) * (headw < 0.05) * (handw < 0.05)
    for it in range(2):
        Wn = Wn + umask[:, None] * 0.5 * (mesh.lap(Wn) - Wn)
    touched = in_panel | (wmask > 0.02) | (umask > 0.02)      # 도포와 무관한 정점(탈·머리·손·발 등)의 웨이트는 그대로
    Wn[~touched] = WW[~touched]; Wn[touched] = limit4(Wn[touched])
    wchg = np.abs(Wn - WW).max(1) > 1e-4

    # ---- 뚫림 재기(전): 같은 면·정점 집합으로
    panel_face = np.array([in_panel[p].all() and PW[p][:, 2].mean() < 0.9 for p in mesh.wpolys])
    legw = sum(WW[:, gi[n]] for n in ("LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg"))
    leg_vert = (legw > 0.6) & ~in_panel & (robe < 0.3)
    LOG["penetration_before"] = {p: penetration(arm, body, mesh, panel_face, leg_vert, p) for p in ("rest", "walk", "run", "crouch")}
    if "norender" not in ARGS: save_sections(mesh, PW, blue.astype(int), REN + "/robe_before_sections.png")

    # ---- 5) 원본 정점에 되돌려 쓰기(정점 수·순서 그대로), 법선: 움직인 곳만 새로
    ln0 = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get("vector", ln0); ln0 = ln0.reshape(-1, 3)
    lv = np.empty(len(me.loops), np.int32); me.loops.foreach_get("vertex_index", lv)
    Pfull = Pn[mesh.inv]
    me.vertices.foreach_set("co", Pfull.astype(np.float32).ravel()); me.update()
    Nn = mesh.normals(Pn)
    near = (moved > 1e-5).astype(float); near = np.maximum(near, (mesh.lap(near) > 0).astype(float)) > 0
    lw = mesh.inv[lv]; ln = np.where(near[lw][:, None], Nn[lw], ln0)
    me.normals_split_custom_set([tuple(x) for x in ln])
    write_weights(body, Wn[mesh.inv], np.nonzero(wchg[mesh.inv])[0])
    LOG["weights_changed_verts"] = int(wchg.sum())
    me.update()
    LOG["faces_after"] = len(me.polygons); LOG["tris_after"] = int(sum(len(p.vertices) - 2 for p in me.polygons))
    LOG["penetration_after"] = {p: penetration(arm, body, mesh, panel_face, leg_vert, p) for p in ("rest", "walk", "run", "crouch")}
    if "norender" not in ARGS:
        save_sections(mesh, Pn, blue.astype(int), REN + "/robe_after_sections.png")
        render_set(arm, [body, hilt], "after")
    bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_robe_work.blend")

    # ---- 6) 내보내기: 탈 5차 작업(05_final_export에 덮여 있던 것)을 먼저 보관하고, 게임과 같은 텍스처 + 고친 모델을 둔다
    if "noexport" not in ARGS:
        if not os.path.isdir(BACKUP):
            os.makedirs(BACKUP)
            shutil.copy2(EXP + "/ghost7_final.fbx", BACKUP + "/ghost7_final.fbx")
            shutil.copytree(EXP + "/textures", BACKUP + "/textures")
            LOG["backup"] = "새로 보관: " + BACKUP
        else: LOG["backup"] = "이미 있음(덮어쓰지 않음): " + BACKUP
        TEX = ["ghost7_base_color.png", "ghost7_normal.png", "ghost7_orm.png", "ghost7_head_base_color.png", "ghost7_head_normal.png", "ghost7_head_orm.png"]
        for t in TEX:
            if os.path.isfile(f"{GAME}/Textures/{t}"): shutil.copy2(f"{GAME}/Textures/{t}", f"{EXP}/textures/{t}")
        for im in bpy.data.images:
            key = {"base_color": "ghost7_base_color", "normal": "ghost7_normal", "orm": "ghost7_orm"}.get(im.name)
            if key: im.filepath = f"{EXP}/textures/{key}.png"
        # build_final.py의 COMMON과 같다(축·크기·뼈 축이 게임 모델과 같아야 한다)
        COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                      axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                      use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                      add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                      armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
        reset_pose(arm)
        if arm.animation_data: arm.animation_data.action = None
        bpy.ops.object.select_all(action='DESELECT')
        for o in (arm, body, hilt): o.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
        LOG["verify"] = verify(EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx")
    json.dump(LOG, open(WORK + "/robe_clean_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    print("##LOG", json.dumps(LOG, ensure_ascii=False))
