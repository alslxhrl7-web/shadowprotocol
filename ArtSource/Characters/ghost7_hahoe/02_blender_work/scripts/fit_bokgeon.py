# 2026-12-13 사용자 "뒤머리는 다른복장으로 만들어서 바르코에 보내서 만들고 블랜더에 가져가서 매끈하게 다듬어"
# 바르코 복건(01_varco_source/bokgeon_3d.glb)은 안팎 두 겹의 얇은 껍질에 구멍·너덜한 테두리가 있어 다듬기만으로는 안 된다.
# 그래서 바르코 겉면을 "본"으로 삼아 깨끗한 격자 면으로 다시 뜬다(2차):
#   1) 머리 축(0,0) 둘레의 캡슐 좌표(각도, 줄)로 바르코 겉면 반지름과 몸 겉면 반지름을 광선으로 잰다.
#   2) 반지름 = max(몸 + 여유, 바르코) → 아래로 늘어뜨리기 → 다듬기(몸 여유는 끝까지 보장) → 좌우 대칭.
#   3) 얼굴 구멍(탈 윤곽을 따라), 아랫단, 뒷자락 두 갈래를 등값선 자르기로 매끈하게 잘라 낸다.
#   4) 정수리 솔기(가는 돋움선), 이마 띠(따로 만든 띠)를 붙이고 두께(Solidify)를 준다.
#   5) 가중치: 정수리 = Head, 아랫단 = Head/Neck, 뒷자락 = 몸 등에서 옮겨 받되 어깨·팔은 Spine2로 돌린다.
# 사용: blender -b --factory-startup --python fit_bokgeon.py -- [--preview] [--nosave] [--out 폴더]
import bpy, bmesh, os, sys, json, math, numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
ROOT = os.path.dirname(os.path.dirname(HERE)); EXP = ROOT + "/05_final_export"; WORK = ROOT + "/02_blender_work"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = ARGS[ARGS.index("--out") + 1] if "--out" in ARGS else ROOT + "/03_renders_check"
LOG = {}

# ---- 치수(미터) ----
ZC = 1.70            # 캡슐 중심 높이(이 위는 둥근 지붕, 아래는 원통)
NCAP = 13            # 지붕 줄 수
DZ = 0.014           # 원통 줄 간격
NU = 120             # 둘레 칸 수(3도)
ZBOT = 1.19
CLEAR = 0.009        # 몸 겉면에서 복건 겉면까지 여유
CLEAR_MIN = 0.008
CLEAR_MASK = 0.0045  # 탈 위(머리와 함께 움직이므로 조금만)
THICK = 0.0025       # 천 두께
CROWN_TOP = 1.845    # 정수리 높이(머리 꼭대기 1.80보다 4.5cm 위: 복건 모양)
HEM_SIDE, HEM_BACK = 1.557, 1.50
TAIL_W, TAIL_GAP = 0.078, 0.010
RIDGE = 0.0018       # 솔기 돋움 높이
BAND_H, BAND_OFF, BAND_TILT, BAND_END = 0.028, 0.0035, 25.0, 108.0
STEP = 360.0 / NU
RAD = math.pi / 180

bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
body = bpy.data.objects["ghost7_body"]; arm = bpy.data.objects["Armature"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
old = bpy.data.objects.get("ghost7_bokgeon")
if old:
    ome = old.data; bpy.data.objects.remove(old, do_unlink=True)
    if ome.users == 0: bpy.data.meshes.remove(ome)

# ---- 몸 겉면 ----
bmb = bmesh.new(); bmb.from_mesh(body.data); bmb.transform(body.matrix_world)
bmesh.ops.triangulate(bmb, faces=bmb.faces[:]); bmb.verts.ensure_lookup_table(); bmb.faces.ensure_lookup_table()
bvh_b = BVHTree.FromBMesh(bmb)
mask_mi = [i for i, m in enumerate(body.data.materials) if m.name == "ghost7_head"][0]
fmask = [f.material_index == mask_mi for f in bmb.faces]
hb = [hilt.matrix_world @ Vector(c) for c in hilt.bound_box]
LOG["hilt_z"] = [round(min(p.z for p in hb), 3), round(max(p.z for p in hb), 3)]
ZTAIL = 1.215

# ---- 바르코 복건: 1차와 같은 배율·위치로 놓고, 정수리를 위로 늘린다 ----
gi = body.vertex_groups["Head"].index
hv = np.array([(body.matrix_world @ v.co)[:] for v in body.data.vertices if any(g.group == gi and g.weight > 0.5 for g in v.groups)])
top = hv[:, 2].max(); band_ = hv[hv[:, 2] > top - 0.10]
keep = {k: set(getattr(bpy.data, k)) for k in ("objects", "meshes", "materials", "images", "textures")}
bpy.ops.import_scene.gltf(filepath=ROOT + "/01_varco_source/bokgeon_3d.glb")
vo = next(o for o in bpy.data.objects if o not in keep["objects"] and o.type == 'MESH')
co = np.array([(vo.matrix_world @ v.co)[:] for v in vo.data.vertices]); htop = co[:, 2].max()
s = 1.0
for _ in range(3):
    hb_ = co[co[:, 2] > htop - 0.10 / s]
    s = 1.07 * max((band_[:, 0].max() - band_[:, 0].min()) / (hb_[:, 0].max() - hb_[:, 0].min()), (band_[:, 1].max() - band_[:, 1].min()) / (hb_[:, 1].max() - hb_[:, 1].min()))
hb_ = co[co[:, 2] > htop - 0.10 / s]
off = np.array([-(hb_[:, 0].max() + hb_[:, 0].min()) / 2 * s, (band_[:, 1].max() + band_[:, 1].min()) / 2 - (hb_[:, 1].max() + hb_[:, 1].min()) / 2 * s, top + 0.012 - htop * s])
co = co * s + off
vtop = co[:, 2].max(); kz = (CROWN_TOP - 1.60) / (vtop - 1.60)
co[:, 2] = np.where(co[:, 2] > 1.60, 1.60 + (co[:, 2] - 1.60) * kz, co[:, 2])
bvh_v = BVHTree.FromPolygons([Vector(c) for c in co], [tuple(p.vertices) for p in vo.data.polygons])
LOG["varco_fit"] = dict(scale=round(float(s), 4), offset=[round(float(x), 4) for x in off], crown_stretch=round(float(kz), 3))
# 바르코 텍스처(기본색)와 UV를 보관해 둔다 → 천 결을 새 UV의 노멀맵에 옮길 때 쓴다
VTEX = None
try:
    vpol = [tuple(p.vertices) for p in vo.data.polygons]; vlp = [tuple(p.loop_indices) for p in vo.data.polygons]
    vuv = np.zeros(len(vo.data.loops) * 2); vo.data.uv_layers.active.data.foreach_get("uv", vuv); vuv = vuv.reshape(-1, 2)
    vimg = None
    for m_ in vo.data.materials:
        for n_ in m_.node_tree.nodes:
            if n_.type == 'TEX_IMAGE' and n_.image and any(l.to_socket.name == "Base Color" for o_ in n_.outputs for l in o_.links): vimg = n_.image
    if vimg is None: vimg = next(i for i in bpy.data.images if i not in keep["images"] and i.size[0] > 0)
    vpx = np.empty(vimg.size[0] * vimg.size[1] * 4, np.float32); vimg.pixels.foreach_get(vpx); vpx = vpx.reshape(vimg.size[1], vimg.size[0], 4)
    VTEX = (vpol, vlp, vuv, vpx, [Vector(c) for c in co]); LOG["varco_tex"] = [vimg.name, vimg.size[0], vimg.size[1]]
except Exception as e: LOG["varco_tex"] = "없음: %r" % (e,)
for k, before in keep.items():           # 가져온 바르코 원본·재질·그림은 blend에 남기지 않는다
    for d in [d for d in getattr(bpy.data, k) if d not in before]:
        getattr(bpy.data, k).remove(d)

# ---- 반지름 재기 ----
def dirv(th, phi=0.0):
    a = th * RAD; p = phi * RAD
    return Vector((math.sin(a) * math.cos(p), -math.cos(a) * math.cos(p), math.sin(p)))
def frame(t):
    if t <= NCAP: return Vector((0, 0, ZC)), 90.0 * (1 - t / NCAP)
    return Vector((0, 0, ZC - (t - NCAP) * DZ)), 0.0
J = int(round((ZC - ZBOT) / DZ)); R = NCAP + J + 1
THU = [-180 + STEP * c for c in range(NU)]
RB = np.zeros((R, NU)); RV = np.zeros((R, NU)); MK = np.zeros((R, NU), bool); ZP = np.zeros((R, NU))
for t in range(R):
    o, phi = frame(t)
    for c, th in enumerate(THU):
        d = dirv(th, phi)
        h = bvh_b.ray_cast(o + d * 0.7, -d, 0.7)
        if h[0] is not None: RB[t, c] = (h[0] - o).length; MK[t, c] = fmask[h[2]]; ZP[t, c] = h[0].z
        else: ZP[t, c] = o.z
        h = bvh_v.ray_cast(o + d * 0.7, -d, 0.7)
        if h[0] is not None: RV[t, c] = (h[0] - o).length
mir = [(NU - c) % NU for c in range(NU)]
zrow = np.array([frame(t)[0].z for t in range(R)])
LIM = np.array([0.15 + 0.05 * min(max((abs(th) - 130) / 20, 0), 1) for th in THU])   # 옆은 어깨에 닿기 전까지만, 뒤는 등까지
valid = (RB > 0) & ((RB < LIM[None, :]) | (np.arange(R)[:, None] <= NCAP))
zsh = np.full(NU, -1.0)                  # 칸마다: 어깨·팔에 막히는 가장 높은 줄
for t in range(NCAP + 1, R):
    if 1.38 <= zrow[t] <= 1.62: zsh = np.where(~valid[t], np.maximum(zsh, zrow[t]), zsh)
for t in range(NCAP + 1, R): RB[t] = np.where(valid[t], RB[t], RB[t - 1])   # 막힌 곳은 윗줄 값을 이어 쓴다
cl = np.where(MK, CLEAR_MASK, CLEAR); clm = np.where(MK, CLEAR_MASK, CLEAR_MIN)
TH2 = np.array(THU)[None, :].repeat(R, 0)
ssv = np.vectorize(lambda x: (lambda u: u * u * (3 - 2 * u))(min(max(x, 0.0), 1.0)))
# 바르코의 이마 띠 돌출은 쓰지 않는다(띠는 따로 만든다). 경계는 부드럽게 풀어 접힌 자국이 남지 않게 한다.
wz = np.maximum.reduce([ssv((np.abs(TH2) - 95) / 45), ssv((ZP - 1.79) / 0.03), ssv((1.655 - ZP) / 0.03)])
rv = np.minimum(RV, RB + cl + (0.05 - cl) * wz)
env = np.maximum(RB + cl, rv); base = RB + clm
env = np.maximum(env, env[:, mir]); base = np.maximum(base, base[:, mir]); zsh = np.maximum(zsh, zsh[mir])
for t in range(NCAP + 1, R): env[t] = np.maximum(env[t], env[t - 1] - 0.10 * DZ)   # 천은 거의 곧게 늘어진다
def sm(a, n=1):
    for _ in range(n):
        a = (np.roll(a, 1, 1) + 2 * a + np.roll(a, -1, 1)) / 4
        p = np.vstack([a[:1], a, a[-1:]]); a = (p[:-2] + 2 * p[1:-1] + p[2:]) / 4
        a[0, :] = a[0].mean()
    return a
RF = env.copy()
for _ in range(6): RF = np.maximum(sm(RF, 2), base)
RF = np.maximum(sm(RF, 1), base); RF[0, :] = RF[0].mean()
LOG["crown_top"] = round(ZC + float(RF[0, 0]), 3)

def rfield(th, t):
    cf = ((th + 180.0) / STEP) % NU; c0 = int(math.floor(cf)) % NU; fc = cf - math.floor(cf); c1 = (c0 + 1) % NU
    t0 = min(max(int(math.floor(t)), 0), R - 2); ft = t - t0
    return (RF[t0, c0] * (1 - fc) + RF[t0, c1] * fc) * (1 - ft) + (RF[t0 + 1, c0] * (1 - fc) + RF[t0 + 1, c1] * fc) * ft
def P(th, t):
    o, phi = frame(t); return o + dirv(th, phi) * rfield(th, t)
def t_of_z(th, z):
    lo, hi = 0.0, float(R - 1)
    for _ in range(30):
        m = (lo + hi) / 2
        if P(th, m).z > z: lo = m
        else: hi = m
    return (lo + hi) / 2
def S(th, z): return P(th, t_of_z(th, z))

# ---- 얼굴 구멍: 탈이 보이는 각도 폭을 높이마다 잰다 ----
ZG = np.arange(1.45, 1.86, 0.003); TM = np.full(len(ZG), -8.0)
for i, z in enumerate(ZG):
    lim = []
    for sg in (1, -1):
        last = None; miss = 0
        for a in np.arange(0, 121, 1.0):
            d = dirv(sg * a); h = bvh_b.ray_cast(Vector((0, 0, z)) + d * 0.7, -d, 0.7)
            if h[0] is not None and fmask[h[2]]: last = a; miss = 0
            else:
                miss += 1
                if miss > 6 and last is not None: break
        lim.append(last)
    if lim[0] is not None and lim[1] is not None: TM[i] = min(lim)
LOG["mask_halfangle"] = {("%.2f" % z): float(TM[i]) for i, z in enumerate(ZG) if i % 10 == 0}
n10 = int(round(0.010 / 0.003))
TO = np.array([TM[i:i + n10 + 1].min() for i in range(len(ZG))]) - 4.0      # 위쪽은 1cm 덮고, 옆은 4도 덮는다
ihold = int(np.argmin(np.abs(ZG - 1.64))); TO[:ihold] = TO[ihold]            # 턱 아래로는 볼 너비 그대로 내려 연다
for _ in range(3): TO = np.convolve(np.pad(TO, 1, mode='edge'), [0.25, 0.5, 0.25], 'valid')
def Theta(z): return float(np.interp(z, ZG, TO))
zb = [z for z in np.arange(1.70, 1.84, 0.0005) if Theta(z) <= 0]; Z_BROW = float(zb[0]) if zb else 1.775
LOG["opening"] = dict(brow_z=round(Z_BROW, 4), side_halfangle=round(Theta(1.66), 1), hold=round(Theta(1.58), 1))

# ---- 아랫단 높이 ----
AH = np.arange(0, 180.001, STEP)
def ss(x): x = min(max(x, 0.0), 1.0); return x * x * (3 - 2 * x)
des = np.array([HEM_SIDE + (HEM_BACK - HEM_SIDE) * ss((a - 115) / 35) for a in AH])
zs_ = np.array([zsh[int(round((a + 180) / STEP)) % NU] for a in AH])
ZH = np.maximum(des, zs_ + 0.022)
ZH = np.maximum(np.convolve(np.pad(ZH, 1, mode='edge'), [0.25, 0.5, 0.25], 'valid'), ZH)
ZH = np.convolve(np.pad(ZH, 1, mode='edge'), [0.25, 0.5, 0.25], 'valid')
ZH = np.maximum(ZH, des)
LOG["hem"] = {str(int(a)): round(float(z), 3) for a, z in zip(AH[::4], ZH[::4])}
def Zhem(a): return float(np.interp(a, AH, ZH))
def gap(z): return -0.004 + (TAIL_GAP + 0.004) * ss((1.55 - z) / 0.05)
def rmin(a, b, r):
    if a >= r or b >= r: return min(a, b)
    return r - math.hypot(r - a, r - b)
def K3(p):                                # > 0 이면 천이 있는 곳
    x, y, z = p; a = abs(math.degrees(math.atan2(x, -y)))
    k = rmin((a - Theta(z)) * RAD * 0.115, z - Zhem(a), 0.022)
    if y > 0:
        ax = abs(x); g = gap(z)
        k = min(k, ax - g)
        k = max(k, min(TAIL_W - ax, ax - g, z - ZTAIL, 1.56 - z))
    return k

# ---- 여유 보정: 반지름 방향이 아닌 실제 최근접 거리로 다시 재서 모자란 곳을 밀어낸다 ----
for it in range(8):
    short = 0; BUMP = np.zeros((R, NU))
    for t in range(1, R):
        for c, th in enumerate(THU):
            p = P(th, t)
            if K3(p) < -0.012 or p.z < 1.60: continue       # 아랫단 쪽은 반지름이 아니라 단 높이로 여유를 준다
            loc, nrm, fi, d = bvh_b.find_nearest(p)
            thr = CLEAR_MASK if fmask[fi] else CLEAR_MIN
            if d < thr - 0.0004: BUMP[t, c] = (thr - d) * 1.3; short += 1
    LOG.setdefault("clear_fix", []).append(short)
    if not short: break
    BUMP = np.maximum(BUMP, BUMP[:, mir]); RF = RF + sm(BUMP, 2) * 5; RF[0, :] = RF[0].mean()   # 한 칸만 솟지 않게 넓게 펴서 올린다(돌기 방지)

# ---- 주름(형상): 모두 바깥쪽(+)으로만 더해 몸과의 여유를 줄이지 않는다 ----
def nss(x): x = np.clip(x, 0, 1); return x * x * (3 - 2 * x)
PX = np.zeros((R, NU)); PY = np.zeros((R, NU)); PZ = np.zeros((R, NU))
for t in range(R):
    for c, th in enumerate(THU): PX[t, c], PY[t, c], PZ[t, c] = P(th, t)
A2 = np.abs(TH2); D = np.zeros((R, NU))
# (1) 바르코 원본의 굴곡: 겉면 반지름에서 큰 흐름을 빼고 남는 중간 크기 굴곡만(자글자글한 잡음은 걸러 냄)
okv = RV > 0; rvs = np.where(okv, RV, RF)
dvv = np.clip(sm(rvs, 1) - sm(rvs, 7), -0.004, 0.004) * sm(okv.astype(float), 2) * wz * (1 - (A2 < 130) * nss((PZ - 1.62) / 0.03) * nss((1.82 - PZ) / 0.03))   # 띠 둘레의 찌그러짐은 뺀다
D += np.maximum(dvv, 0) * 1.0; LOG["varco_relief_mm"] = round(float(np.maximum(dvv, 0).max() * 1500), 2)
# (2) 뒷목 아래로 처지는 큰 접힘(좌우가 다르게) + 옆 자락의 완만한 접힘
for c0, sg, amp, lean in ((157, 10, .008, 30), (131, 9, .0055, -20), (-151, 11, .007, -25), (-126, 8, .006, 15)):
    dth = (TH2 - (c0 + lean * (PZ - 1.56)) + 180) % 360 - 180
    D += amp * np.exp(-(dth / sg) ** 2) * nss((1.67 - PZ) / 0.09) * (1 - 0.55 * nss((1.47 - PZ) / 0.15))
for c0, sg, amp in ((86, 7, .003), (-93, 8, .0035)):
    dth = (TH2 - c0 + 180) % 360 - 180
    D += amp * np.exp(-(dth / sg) ** 2) * nss((1.67 - PZ) / 0.07)
# (3) 뒷자락 두 갈래: 길이 방향 물결, 가장자리 말림, 끝단 비틀림(두 갈래가 서로 다르게)
ax_ = np.abs(PX); mid_ = (TAIL_W + TAIL_GAP) / 2; hw_ = (TAIL_W - TAIL_GAP) / 2
uw = np.clip((ax_ - mid_) / hw_, -1.3, 1.3); down = np.clip((1.50 - PZ) / 0.285, 0, 1); tm = (PY > 0) * (ax_ < 0.095) * nss(down * 5)
for sgn, lam, ph, aw, co_, ci_, tw in ((1, .13, .6, .008, .007, .002, 1.0), (-1, .105, 2.4, .0065, .003, .006, -0.8)):
    D += tm * (PX * sgn > 0) * (aw * 0.5 * (1 + np.sin(2 * np.pi * (1.50 - PZ) / lam + ph))
        + (co_ * np.clip(uw, 0, None) ** 2 + ci_ * np.clip(-uw, 0, None) ** 2) * np.sqrt(down) + 0.008 * down ** 2 * (0.5 + 0.5 * tw * np.clip(uw, -1, 1)))
# (4) 뒤통수: 솔기 양옆으로 당겨진 얕고 긴 주름
sb = (180 - A2) * RAD * 0.11
for sgn, ph in ((1, 0.0), (-1, 1.7)):
    w_ = np.maximum(0, np.sin(2 * np.pi * (PZ + 0.55 * sb) / 0.036 + ph)) ** 2
    D += 0.0018 * w_ * nss((sb - 0.008) / 0.02) * (1 - nss((sb - 0.05) / 0.05)) * nss((PZ - 1.60) / 0.03) * (1 - nss((PZ - 1.79) / 0.03)) * (TH2 * sgn > 0)
# (5) 이마 띠 끝(띠가 조이는 곳)에서 뒤로 퍼지는 주름
Z_BEND = 1.722
s2_ = (A2 - BAND_END) * RAD * 0.115; psi = np.arctan2(PZ - Z_BEND, np.maximum(s2_, 1e-4)); rad_ = np.hypot(s2_, PZ - Z_BEND)
D += 0.0009 * np.maximum(0, np.sin(5 * psi + (TH2 > 0) * 1.3)) ** 2 * nss(rad_ / 0.015) * (1 - nss((rad_ - 0.03) / 0.05)) * (s2_ > 0)
D = sm(D, 1); RF = RF + D; RF[0, :] = RF[0].mean()
LOG["wrinkle_geo_max_mm"] = round(float(D.max() * 1000), 1)

# ---- 격자 면 ----
SEAM = [(-180 + 1.0, 1), (-180 + 2.0, 0), (-2.0, 0), (-1.0, 1), (1.0, 1), (2.0, 0), (180 - 2.0, 0), (180 - 1.0, 1)]
cols = sorted([(th, 1 if abs(th) < 1e-6 or abs(th + 180) < 1e-6 else 0) for th in THU] + SEAM)
NC = len(cols)
bm = bmesh.new()
L_th = bm.verts.layers.float.new("th"); L_t = bm.verts.layers.float.new("t"); L_k = bm.verts.layers.float.new("k"); L_r = bm.verts.layers.float.new("ridge")
apex = bm.verts.new(P(0, 0)); apex[L_th] = 0; apex[L_t] = 0; apex[L_r] = 1
grid = [None]
for t in range(1, R):
    row = []
    for th, rg in cols:
        v = bm.verts.new(P(th, t)); v[L_th] = th; v[L_t] = t; v[L_r] = rg; row.append(v)
    grid.append(row)
for i in range(NC):
    bm.faces.new((apex, grid[1][i], grid[1][(i + 1) % NC]))
for t in range(1, R - 1):
    for i in range(NC):
        j = (i + 1) % NC
        bm.faces.new((grid[t][i], grid[t + 1][i], grid[t + 1][j], grid[t][j]))
bm.normal_update()
bm.faces.ensure_lookup_table(); f0 = bm.faces[NC + 5]
if f0.normal.dot(f0.calc_center_median() - Vector((0, 0, f0.calc_center_median().z))) < 0:
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])

# ---- 등값선 자르기(K3 = 0) ----
EPS = 1e-7
for v in bm.verts: v[L_k] = K3(v.co)
def par(v, ref=None):
    th = v[L_th]
    if v is apex and ref is not None: th = ref[L_th]
    return th, v[L_t]
def crossing(a, b):
    tha, ta = par(a, b); thb, tb = par(b, a)
    if thb - tha > 180: thb -= 360
    if tha - thb > 180: thb += 360
    ka = a[L_k] > 0; lo, hi = 0.0, 1.0
    for _ in range(16):
        m = (lo + hi) / 2
        if (K3(P(tha + (thb - tha) * m, ta + (tb - ta) * m)) > 0) == ka: lo = m
        else: hi = m
    m = (lo + hi) / 2
    return m, tha + (thb - tha) * m, ta + (tb - ta) * m
snap = {}
for e in bm.edges:
    a, b = e.verts
    if a[L_k] * b[L_k] < 0:
        m, th, t = crossing(a, b)
        for v, f in ((a, m), (b, 1 - m)):
            if f < 0.3 and v is not apex and (v not in snap or f * e.calc_length() < snap[v][0]): snap[v] = (f * e.calc_length(), th, t)
for v, (_, th, t) in snap.items():
    v[L_th] = th; v[L_t] = t; v.co = P(th, t); v[L_k] = 0.0
for e in bm.edges[:]:
    a, b = e.verts
    if a[L_k] * b[L_k] < 0 and abs(a[L_k]) > EPS and abs(b[L_k]) > EPS:
        m, th, t = crossing(a, b); rg = a[L_r] * (1 - m) + b[L_r] * m
        res = bmesh.utils.edge_split(e, a, m)
        nv = res[0] if isinstance(res[0], bmesh.types.BMVert) else res[1]
        nv.co = P(th, t); nv[L_th] = th; nv[L_t] = t; nv[L_k] = 0.0; nv[L_r] = rg
queue = bm.faces[:]
while queue:
    f = queue.pop()
    vs = f.verts[:]; ks = [v[L_k] for v in vs]
    if not (any(k > EPS for k in ks) and any(k < -EPS for k in ks)): continue
    zi = [i for i, k in enumerate(ks) if abs(k) <= EPS]; n = len(vs); done = False
    for ia in range(len(zi)):
        for ib in range(ia + 1, len(zi)):
            i0, i1 = zi[ia], zi[ib]
            if (i1 - i0) in (1, n - 1): continue
            s1 = [ks[i] for i in range(i0 + 1, i1)]; s2 = [ks[i % n] for i in range(i1 + 1, i0 + n)]
            if (all(k >= -EPS for k in s1) and all(k <= EPS for k in s2)) or (all(k <= EPS for k in s1) and all(k >= -EPS for k in s2)):
                nf = bmesh.utils.face_split(f, vs[i0], vs[i1])[0]
                queue.extend([f, nf]); done = True; break
        if done: break
dead = []
for f in bm.faces:
    ks = [v[L_k] for v in f.verts]
    if any(k < -EPS for k in ks) and not any(k > EPS for k in ks): dead.append(f)
    elif any(k < -EPS for k in ks) and sum(ks) < 0: dead.append(f)
    elif all(abs(k) <= EPS for k in ks) and K3(f.calc_center_median()) < 0: dead.append(f)
bmesh.ops.delete(bm, geom=dead, context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
# 솔기 돋움(앞은 이마에서 정수리까지, 뒤는 정수리에서 뒷목까지)
for v in bm.verts:
    if v[L_r] > 0:
        fade = (1.0 if v.co.y < 0 else ss((v.co.z - 1.56) / 0.04)) * ss((v[L_t] - 0.5) / 2.5)   # 꼭짓점에서는 뾰족해지지 않게 줄인다
        o, phi = frame(v[L_t]); v.co += dirv(v[L_th], phi) * (RIDGE * v[L_r] * fade)
bm.normal_update()

# UV: u = 둘레 각도, v = 줄(위가 정수리). 아래 10%는 이마 띠 자리.
V0 = 0.10
uvl = bm.loops.layers.uv.new("UVMap")
for f in bm.faces:
    ref = next(l.vert[L_th] for l in f.loops if l.vert is not apex); ths = []
    for l in f.loops:
        th = ref if l.vert is apex else l.vert[L_th]
        while th - ref > 180: th -= 360
        while ref - th > 180: th += 360
        ths.append(th)
    oth = [th for l, th in zip(f.loops, ths) if l.vert is not apex]; mth = sum(oth) / len(oth)
    sh = -360 if mth > 180 else (360 if mth < -180 else 0)
    for l, th in zip(f.loops, ths):
        if l.vert is apex: th = mth
        l[uvl].uv = ((th + sh + 180) / 360, V0 + (1 - V0) * (1 - l.vert[L_t] / (R - 1)))
me = bpy.data.meshes.new("ghost7_bokgeon"); bm.to_mesh(me)
hood = bpy.data.objects.new("ghost7_bokgeon", me); bpy.context.scene.collection.objects.link(hood)
LOG["tris_single_layer"] = sum(len(p.vertices) - 2 for p in me.polygons)

# ---- 가중치(한 겹일 때 넣는다 → 두께를 주면 안쪽 면이 그대로 물려받는다) ----
BN = ["Head", "Neck", "Spine2", "Spine1", "Spine"]
gname = {g.index: g.name for g in body.vertex_groups}
def remap(n):
    if n in BN: return n
    if n in ("Hips", "Root"): return "Spine"
    return "Spine2"                       # 어깨·팔 등은 등뼈로 돌린다(팔을 들어도 자락이 딸려 가지 않게)
bw = []
for v in body.data.vertices:
    d = np.zeros(5)
    for g in v.groups: d[BN.index(remap(gname[g.group]))] += g.weight
    bw.append(d)
nv = len(me.vertices); W = np.zeros((nv, 5)); pin = np.zeros(nv, bool)
for v in me.vertices:
    z = v.co.z
    hd = ss((z - 1.49) / 0.14); A = np.array([hd, 1 - hd, 0, 0, 0])
    ang = abs(math.degrees(math.atan2(v.co.x, -v.co.y)))
    zt = 1.53 + 0.035 * ss((ang - 115) / 20)        # 뒤쪽 아랫단은 더 위에서부터 등뼈를 따른다(고개를 돌려도 어깨를 쓸지 않게)
    if z < zt:
        loc, nrm, fi, dist = bvh_b.find_nearest(v.co)
        fv = bmb.faces[fi].verts; w3 = poly_3d_calc([q.co for q in fv], loc)
        T = sum(bw[q.index] * w for q, w in zip(fv, w3)); T = T / max(T.sum(), 1e-9)
        b = ss((zt - z) / 0.06); A = A * (1 - b) + T * b
    W[v.index] = A; pin[v.index] = z >= 1.66
nb = [[] for _ in range(nv)]
for e in me.edges: a, b = e.vertices; nb[a].append(b); nb[b].append(a)
for _ in range(4):
    W2 = W.copy()
    for i in range(nv):
        if not pin[i] and nb[i]: W2[i] = 0.5 * W[i] + 0.5 * W[nb[i]].mean(0)
    W = W2
W[W < 0.01] = 0; W /= W.sum(1, keepdims=True)
vgs = [hood.vertex_groups.new(name=n) for n in BN]
for i in range(nv):
    for k in range(5):
        if W[i, k] > 0: vgs[k].add([i], float(W[i, k]), 'REPLACE')

def apply_solid(obj, th):
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active = obj
    m = obj.modifiers.new("solid", 'SOLIDIFY'); m.thickness = th; m.offset = -1; m.use_rim = True; m.use_even_offset = True; m.use_quality_normals = True
    bpy.ops.object.modifier_apply(modifier="solid")
apply_solid(hood, THICK)

# ---- 이마 띠: 이마 앞에서 귀 뒤쪽으로 비스듬히 내려가는 띠(컨셉 그림) ----
zf = Z_BROW + 0.001 + BAND_H / 2; yf = S(0, zf).y; tn = math.tan(BAND_TILT * RAD)
bb = bmesh.new(); prev = None; buv = {}; bths = list(np.arange(-BAND_END, BAND_END + 0.01, 3.0))
def nrm_at(th, z):
    p = S(th, z); du = S(th + 1.0, z) - S(th - 1.0, z); dv = S(th, z + 0.004) - S(th, z - 0.004)
    n = du.cross(dv).normalized()
    if n.dot(p - Vector((0, 0, ZC))) < 0: n = -n
    return p, n
for th in np.arange(-BAND_END, BAND_END + 0.01, 3.0):
    z = zf
    for _ in range(5): z = zf - tn * (S(th, z).y - yf)
    pl, nl = nrm_at(th, z - BAND_H / 2); pu, nu = nrm_at(th, z + BAND_H / 2)
    n = (nl + nu).normalized()
    cur = (bb.verts.new(pl + n * BAND_OFF), bb.verts.new(pu + n * BAND_OFF))
    uu = 0.02 + 0.96 * (th + BAND_END) / (2 * BAND_END); buv[cur[0]] = (uu, 0.02); buv[cur[1]] = (uu, 0.08)
    if prev: bb.faces.new((prev[0], cur[0], cur[1], prev[1]))
    prev = cur
bul = bb.loops.layers.uv.new("UVMap")
for f in bb.faces:
    for l in f.loops: l[bul].uv = buv[l.vert]
bb.normal_update(); bb.faces.ensure_lookup_table()
if bb.faces[len(bb.faces) // 2].normal.dot(bb.faces[len(bb.faces) // 2].calc_center_median() - Vector((0, 0, ZC))) < 0:
    bmesh.ops.reverse_faces(bb, faces=bb.faces[:])
bme = bpy.data.meshes.new("band_tmp"); bb.to_mesh(bme); bb.free()
band = bpy.data.objects.new("band_tmp", bme); bpy.context.scene.collection.objects.link(band)
band.vertex_groups.new(name="Head").add(list(range(len(bme.vertices))), 1.0, 'REPLACE')
apply_solid(band, BAND_OFF + 0.002)
bpy.ops.object.select_all(action='DESELECT'); band.select_set(True); hood.select_set(True); bpy.context.view_layer.objects.active = hood
bpy.ops.object.join()
me = hood.data; me.name = "ghost7_bokgeon"
if bpy.data.meshes.get("band_tmp") and bpy.data.meshes["band_tmp"].users == 0: bpy.data.meshes.remove(bpy.data.meshes["band_tmp"])

# ---- 음영: 부드럽게, 테두리 모서리만 각지게 ----
b2 = bmesh.new(); b2.from_mesh(me)
for f in b2.faces: f.smooth = True
for e in b2.edges:
    e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(55))
b2.to_mesh(me); b2.free()

# ---- 재질: 무늬 없는 검은 비단(유니티에서 ghost7_bokgeon 재질 하나로 받는다) ----
me.materials.clear()
mat = bpy.data.materials.get("ghost7_bokgeon") or bpy.data.materials.new("ghost7_bokgeon")
mat.use_nodes = True; b = mat.node_tree.nodes.get("Principled BSDF")
b.inputs["Base Color"].default_value = (0.022, 0.022, 0.026, 1)
def argf(k, d): return float(ARGS[ARGS.index(k) + 1]) if k in ARGS else d
b.inputs["Roughness"].default_value = argf("--rough", 0.42)
if "Specular IOR Level" in b.inputs: b.inputs["Specular IOR Level"].default_value = argf("--spec", 0.5)
if "Sheen Weight" in b.inputs: b.inputs["Sheen Weight"].default_value = 0.0
me.materials.append(mat)
for p in me.polygons: p.material_index = 0

# ---- 노멀맵(2048): 잔주름·감침 단·박음질 선·비단 결·바르코 텍스처의 결. 접선 공간, OpenGL(Y+) 방식 ----
if "--nonormal" not in ARGS:
    NT = 2048; i0 = int(round(V0 * NT)); Hn = NT - i0
    uu = (np.arange(NT) + 0.5) / NT; vv = (np.arange(i0, NT) + 0.5) / NT
    TH = (-180 + 360 * uu)[None, :].repeat(Hn, 0); TT = ((1 - (vv - V0) / (1 - V0)) * (R - 1))[:, None].repeat(NT, 1)
    cf = ((TH + 180) / STEP) % NU; c0 = np.floor(cf).astype(int) % NU; fc = cf - np.floor(cf); c1 = (c0 + 1) % NU
    t0 = np.clip(np.floor(TT).astype(int), 0, R - 2); ft = TT - t0
    rr = (RF[t0, c0] * (1 - fc) + RF[t0, c1] * fc) * (1 - ft) + (RF[t0 + 1, c0] * (1 - fc) + RF[t0 + 1, c1] * fc) * ft
    ph_ = np.where(TT <= NCAP, 90 * (1 - TT / NCAP), 0) * RAD; oz = np.where(TT <= NCAP, ZC, ZC - (TT - NCAP) * DZ)
    X = rr * np.sin(TH * RAD) * np.cos(ph_); Y = -rr * np.cos(TH * RAD) * np.cos(ph_); Z = oz + rr * np.sin(ph_)
    del cf, c0, c1, fc, t0, ft, rr, ph_, oz
    A = np.abs(np.degrees(np.arctan2(X, -Y)))
    k1 = (A - np.interp(Z, ZG, TO)) * RAD * 0.115; k2 = Z - np.interp(A, AH, ZH); r_ = 0.022
    K = np.where((k1 >= r_) | (k2 >= r_), np.minimum(k1, k2), r_ - np.hypot(np.clip(r_ - k1, 0, None), np.clip(r_ - k2, 0, None)))
    axx = np.abs(X); g_ = -0.004 + (TAIL_GAP + 0.004) * nss((1.55 - Z) / 0.05)
    K = np.where(Y > 0, np.maximum(np.minimum(K, axx - g_), np.minimum.reduce([TAIL_W - axx, axx - g_, Z - ZTAIL, 1.56 - Z])), K)
    del k1, k2
    rng = np.random.default_rng(11); h = np.zeros((Hn, NT))
    # 감침 단: 테두리 8mm가 한 겹 접혀 도드라지고, 그 안쪽에 박음질 골
    h += 0.0007 * (1 - nss((K - 0.008) / 0.0015)) - 0.0004 * np.exp(-((K - 0.0062) / 0.0006) ** 2)
    # 솔기 양옆 박음질 골
    ds = np.minimum(A, 180 - A) * RAD * np.hypot(X, Y); smk = np.where(Y > 0, nss((Z - 1.56) / 0.03), 1.0)
    h -= 0.0003 * np.exp(-((ds - 0.0058) / 0.0006) ** 2) * smk
    # 천의 완만한 울렁임(큰 흐름과 작은 흐름)
    for _ in range(14):
        kth = int(rng.integers(3, 16)) * (1 if rng.random() < 0.5 else -1); kz = rng.uniform(25, 110) * (1 if rng.random() < 0.5 else -1)
        h += rng.uniform(0.00003, 0.00008) * np.sin(kth * TH * RAD + kz * Z + rng.uniform(0, 6.28))
    warp = 0.004 * np.sin(5 * TH * RAD + 40 * Z) + 0.003 * np.sin(11 * TH * RAD - 63 * Z + 1.0)
    # 뒤통수 솔기에서 당겨진 잔주름
    sbb = (180 - A) * RAD * 0.11
    h += 0.0002 * np.maximum(0, np.sin(2 * np.pi * (Z + 0.55 * sbb + warp) / 0.014 + np.where(X > 0, 0, 1.7))) ** 2 \
        * nss((sbb - 0.006) / 0.012) * (1 - nss((sbb - 0.045) / 0.05)) * nss((Z - 1.60) / 0.03) * (1 - nss((Z - 1.80) / 0.03))
    # 이마 띠 끝에서 퍼지는 잔주름
    s2n = (A - BAND_END) * RAD * 0.115; psn = np.arctan2(Z - Z_BEND, np.maximum(s2n, 1e-4)); rdn = np.hypot(s2n, Z - Z_BEND)
    h += 0.00018 * np.maximum(0, np.sin(15 * psn + warp * 300 + np.where(X > 0, 1.3, 0))) ** 2 * nss(rdn / 0.01) * (1 - nss((rdn - 0.02) / 0.05)) * (s2n > 0)
    # 뒷목: 천이 눌려 생기는 가로 잔주름
    h += 0.00015 * np.maximum(0, np.sin(2 * np.pi * (Z + warp * 1.5) / 0.016)) ** 2 * nss((A - 120) / 25) * nss((1.635 - Z) / 0.03) * nss((Z - 1.50) / 0.03)
    # 뒷자락: 길이 방향의 가는 주름(갈래마다 다르게)
    dwn = np.clip((1.50 - Z) / 0.285, 0, 1)
    h += (0.00012 * np.sin(2 * np.pi * (X + 0.012 * np.sin(Z * 21 + np.sign(X))) / 0.014 + np.sign(X) * 0.9) + 0.00005 * np.sin(2 * np.pi * X / 0.0061 + Z * 30)) * nss(dwn * 4) * (Y > 0)
    # 비단 결: 날실·씨실 방향의 아주 가는 줄
    h += 0.000007 * rng.standard_normal(NT)[None, :] + 0.000005 * rng.standard_normal(Hn)[:, None]
    # 바르코 텍스처의 결: 원본 기본색의 밝기 변화를 새 UV로 옮겨(512) 얼룩(큰 흐름)은 빼고 잡음은 흐린 뒤 얕게 더한다
    if VTEX:
        vpol, vlp, vuv, vpx, vcs = VTEX; gw, gh = 512, int(512 * Hn / NT); Lm = np.full((gh, gw), np.nan); ih, iw = vpx.shape[:2]
        for iy in range(gh):
            t_ = (1 - ((iy + 0.5) / gh)) * (R - 1); o_, phi_ = frame(t_)
            for ix in range(gw):
                d_ = dirv(-180 + 360 * (ix + 0.5) / gw, phi_); hh = bvh_v.ray_cast(o_ + d_ * 0.7, -d_, 0.7)
                if hh[0] is None: continue
                pv = vpol[hh[2]][:3]; w3 = poly_3d_calc([vcs[q] for q in pv], hh[0]); lp = vlp[hh[2]][:3]
                uq = sum(vuv[l] * w for l, w in zip(lp, w3)); c_ = vpx[int(uq[1] % 1 * ih) % ih, int(uq[0] % 1 * iw) % iw]
                Lm[iy, ix] = 0.2126 * c_[0] + 0.7152 * c_[1] + 0.0722 * c_[2]
        okL = ~np.isnan(Lm); LOG["varco_tex_cover"] = round(float(okL.mean()), 2)
        if okL.any():
            Lm = np.where(okL, Lm, np.nanmean(Lm))
            def bl(a, n):
                for _ in range(n):
                    a = (np.roll(a, 1, 1) + 2 * a + np.roll(a, -1, 1)) / 4; q = np.vstack([a[:1], a, a[-1:]]); a = (q[:-2] + 2 * q[1:-1] + q[2:]) / 4
                return a
            dL = bl(Lm, 3) - bl(Lm, 12); dL = np.clip(dL / (dL[okL].std() + 1e-9), -2, 2) * bl(okL.astype(float), 3)
            fy = (np.arange(Hn) + 0.5) / Hn * gh - 0.5; fx = (np.arange(NT) + 0.5) / NT * gw - 0.5
            y0 = np.clip(np.floor(fy).astype(int), 0, gh - 2); wy = np.clip(fy - y0, 0, 1)[:, None]; x0 = np.floor(fx).astype(int); wx = (fx - x0)[None, :]; x1 = (x0 + 1) % gw; x0 = x0 % gw
            up = (dL[y0][:, x0] * (1 - wx) + dL[y0][:, x1] * wx) * (1 - wy) + (dL[y0 + 1][:, x0] * (1 - wx) + dL[y0 + 1][:, x1] * wx) * wy
            h += 0.00007 * up[::-1]      # Lm은 위(정수리)부터, h는 아래부터라 뒤집는다
    h *= nss((TT - 1.0) / 1.5)[...]                       # 꼭짓점 근처는 줄인다(UV가 모이는 곳)
    su = np.maximum(np.sqrt((np.roll(X, -1, 1) - np.roll(X, 1, 1)) ** 2 + (np.roll(Y, -1, 1) - np.roll(Y, 1, 1)) ** 2 + (np.roll(Z, -1, 1) - np.roll(Z, 1, 1)) ** 2) / 2, 1e-4)
    sv = np.maximum(np.sqrt(np.gradient(X, axis=0) ** 2 + np.gradient(Y, axis=0) ** 2 + np.gradient(Z, axis=0) ** 2), 1e-4)
    nx = -(np.roll(h, -1, 1) - np.roll(h, 1, 1)) / 2 / su; ny = -np.gradient(h, axis=0) / sv
    nx = np.clip(nx, -1.2, 1.2); ny = np.clip(ny, -1.2, 1.2)
    img_n = np.zeros((NT, NT, 4), np.float32); img_n[..., 0] = 0.5; img_n[..., 1] = 0.5; img_n[..., 2] = 1; img_n[..., 3] = 1
    ln = np.sqrt(nx * nx + ny * ny + 1)
    img_n[i0:, :, 0] = nx / ln * 0.5 + 0.5; img_n[i0:, :, 1] = ny / ln * 0.5 + 0.5; img_n[i0:, :, 2] = 1 / ln * 0.5 + 0.5
    # 이마 띠 자리(v 0~0.1): 길이 방향으로 살짝 당겨진 잔주름
    hb2 = 0.0003 * np.sin(2 * np.pi * 38 * uu[None, :] + 2.5 * np.sin(np.arange(i0)[:, None] / i0 * 9)) * np.ones((i0, 1)) + 0.00002 * rng.standard_normal(NT)[None, :]
    nxb = -(np.roll(hb2, -1, 1) - np.roll(hb2, 1, 1)) / 2 / (0.47 / (0.96 * NT)); lb = np.sqrt(nxb * nxb + 1)
    img_n[:i0, :, 0] = nxb / lb * 0.5 + 0.5; img_n[:i0, :, 2] = 1 / lb * 0.5 + 0.5
    LOG["normal_slope_p99"] = round(float(np.percentile(np.hypot(nx, ny), 99)), 3)
    oi = bpy.data.images.get("ghost7_bokgeon_normal")
    if oi: bpy.data.images.remove(oi)
    nimg = bpy.data.images.new("ghost7_bokgeon_normal", NT, NT, alpha=False, is_data=True)
    nimg.pixels.foreach_set(img_n.ravel()); nimg.file_format = 'PNG'
    nimg.filepath_raw = (OUT if "--nosave" in ARGS else EXP + "/textures") + "/ghost7_bokgeon_normal.png"; nimg.save()
    nimg.colorspace_settings.name = 'Non-Color'
    nt_ = mat.node_tree
    for n_ in [n_ for n_ in nt_.nodes if n_.type in ('TEX_IMAGE', 'NORMAL_MAP')]: nt_.nodes.remove(n_)
    tx = nt_.nodes.new("ShaderNodeTexImage"); tx.image = nimg; tx.location = (-600, -200)
    nm = nt_.nodes.new("ShaderNodeNormalMap"); nm.location = (-250, -200); nm.uv_map = "UVMap"
    nt_.links.new(tx.outputs["Color"], nm.inputs["Color"]); nt_.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    del X, Y, Z, A, K, h, TH, TT, su, sv, nx, ny, img_n

am = hood.modifiers.new("Armature", 'ARMATURE'); am.object = arm
hood.parent = arm
LOG["tris"] = sum(len(p.vertices) - 2 for p in me.polygons); LOG["verts"] = len(me.vertices)
cov = np.array([v.co[:] for v in me.vertices]); LOG["hood_bounds"] = [cov.min(0).round(3).tolist(), cov.max(0).round(3).tolist()]
wsum = {}
for v in me.vertices:
    for g in v.groups: wsum[hood.vertex_groups[g.group].name] = wsum.get(hood.vertex_groups[g.group].name, 0) + g.weight
tot = sum(wsum.values())
LOG["weights"] = [(k, round(w, 1), "%.1f%%" % (100 * w / tot)) for k, w in sorted(wsum.items(), key=lambda x: -x[1])]
for vg in [g for g in hood.vertex_groups if g.name not in wsum]: hood.vertex_groups.remove(vg)
dmin = 9; dmask = 9; near = 0          # 탈 위(이마 테두리가 얹히는 곳)와 그 밖(머리·귀 원반·몸)을 따로 잰다
for v in me.vertices:
    loc, nrm, fi, d = bvh_b.find_nearest(v.co)
    if fmask[fi]: dmask = min(dmask, d)
    else: dmin = min(dmin, d); near += d < 0.003
LOG["clearance"] = dict(body_min_mm=round(dmin * 1000, 2), body_verts_under_3mm=int(near), mask_min_mm=round(dmask * 1000, 2))

def reset_pose():
    for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0)
def set_pose(rots):
    reset_pose()
    for name, (ax, deg) in rots.items():
        pb = arm.pose.bones[name]; M = arm.data.bones[name].matrix_local.to_3x3()
        q = (M.inverted() @ Matrix.Rotation(math.radians(deg), 3, ax) @ M).to_quaternion()
        if pb.rotation_mode == 'QUATERNION': pb.rotation_quaternion = q
        else: pb.rotation_euler = q.to_euler(pb.rotation_mode)
    bpy.context.view_layer.update()
def pen_check():
    dg = bpy.context.evaluated_depsgraph_get(); dg.update()
    be = body.evaluated_get(dg); mb = be.to_mesh(); t = bmesh.new(); t.from_mesh(mb); t.transform(body.matrix_world)
    bv = BVHTree.FromBMesh(t); he = hood.evaluated_get(dg); mh = he.to_mesh(); cnt = 0; worst = 0.0; ins = []
    for v in mh.vertices:
        p = hood.matrix_world @ v.co; loc, n, fi, d = bv.find_nearest(p)
        if (p - loc).dot(n) < 0 and d > 0.001: cnt += 1; worst = max(worst, d); ins.append(me.vertices[v.index].co[:])
    he.to_mesh_clear(); be.to_mesh_clear(); t.free()
    res = dict(inside_verts=cnt, worst_mm=round(worst * 1000, 1))
    if ins: a = np.array(ins); res["where_rest_min"] = a.min(0).round(3).tolist(); res["where_rest_max"] = a.max(0).round(3).tolist()
    return res
POSES = {"turnL": {"Neck": ('Z', 12), "Head": ('Z', 18)}, "turnR": {"Neck": ('Z', -12), "Head": ('Z', -18)},
         "nod": {"Neck": ('X', 8), "Head": ('X', 12)}, "lookup": {"Neck": ('X', -6), "Head": ('X', -9)},
         "armsdown": {"LeftArm": ('Y', 70), "RightArm": ('Y', -70)}}
LOG["penetration"] = {"rest": pen_check()}
for k, r in POSES.items(): set_pose(r); LOG["penetration"][k] = pen_check()
reset_pose(); bpy.context.view_layer.update()

if "--nosave" not in ARGS:
    bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt, hood): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    json.dump(LOG, open(WORK + "/fit_bokgeon_log.json", "w"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))

if "--preview" in ARGS:                   # 저장 뒤에 찍는다(조명·자세는 blend에 남지 않는다)
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 64; sc.cycles.use_denoising = True
    sc.render.resolution_x = 700; sc.render.resolution_y = 800
    try: sc.view_settings.look = ARGS[ARGS.index("--look") + 1] if "--look" in ARGS else 'AgX - Medium High Contrast'
    except Exception as e: print("##look", e)
    sc.view_settings.exposure = argf("--exposure", -1.2)   # 조명이 세서 검은 천이 회색으로 뜨므로 노출을 낮춘다
    VIEWS = ARGS[ARGS.index("--views") + 1].split(",") if "--views" in ARGS else None
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.5, 0.52, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.5
    def light(name, loc, energy):
        l = bpy.data.lights.new(name, 'AREA'); l.energy = energy; l.size = 1.0
        o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
        o.rotation_euler = (Vector((0, 0, 1.6)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    light("k", (-0.9, -1.3, 2.2), 150); light("f", (1.0, -1.0, 1.7), 60); light("r", (0.4, 1.3, 2.1), 50)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 60
    def shot(tag, az, el=0.05, dist=1.3, tz=1.58):
        t = Vector((0, 0.0, tz)); a = math.radians(az)
        cam.location = t + Vector((math.sin(a) * dist, -math.cos(a) * dist, el))
        cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
        if VIEWS and tag not in VIEWS: return
        sc.render.filepath = f"{OUT}/bokgeon_{tag}.png"; bpy.ops.render.render(write_still=True)
    for tag, az in (("front", 0), ("34", 40), ("side", 90), ("back34", 145), ("back", 180)): shot(tag, az)
    shot("top", 25, el=1.0, dist=1.0, tz=1.66)
    shot("faceclose", 20, el=0.0, dist=0.75, tz=1.66)
    shot("backclose", 155, el=0.08, dist=0.72, tz=1.67); shot("tailclose", 200, el=0.05, dist=0.85, tz=1.38); shot("sideclose", 100, el=0.0, dist=0.72, tz=1.67)
    set_pose(POSES["turnL"]); shot("pose_turnL", 0); shot("pose_turnL_back", 180)
    set_pose(POSES["turnR"]); shot("pose_turnR", 0); shot("pose_turnR_back34", 145)
    set_pose(POSES["nod"]); shot("pose_nod", 90); shot("pose_nod_back34", 145)
    set_pose(POSES["armsdown"]); shot("pose_armsdown", 25); shot("pose_armsdown_back", 180, dist=1.6, tz=1.5)
    reset_pose()
