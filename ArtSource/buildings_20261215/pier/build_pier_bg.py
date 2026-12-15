# 부두 배경 모델 (Blender 5.2): 안벽·갓돌·계류주·타이어 방현재·물길 벽·건너편 안벽·보안등·바깥 땅
#   blender -b --factory-startup --python build_pier_bg.py -- <Textures 폴더> <PierBg.fbx> <PierBg.blend>
# 좌표는 장면(ShadowProtocolScenePier.cs PierFloor / PierWater, ScenePolishHarbor.cs)과 같은 유니티 세계 좌표. 객체 원점 = 세계 원점.
# 옛 도형과 같은 자리·크기: 안벽 x -60.7(면)·z -48~52, 갓돌 x -60~-59.56·높이 0.15, 계류주 (-59.05, z -48~48 8m), 방현재 (-60.86, -0.75, z -44~46 6m),
#   건너편 안벽 면 x -100.2·윗면 0.7, 보안등 (-100.6, z -92~95 11m), 물길 벽 x -60.4 (z 52~102, -98~-48), 끝 벽 z 102 / -98.
import bpy, sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "props_20261214", "PierCommon"))
from meshlib import *
sys.path.insert(0, HERE)
import pierbg_layout as L

args = sys.argv[sys.argv.index("--") + 1:]
TEXDIR, OUT_FBX, OUT_BLEND = args[0], args[1], args[2]
bpy.ops.wm.read_factory_settings(use_empty=True)

T = load_strips("Pier_Trim", L.strips())
WALLM, GROUNDM, LENSM = "Pier_QuayWall", "Pier_Ground", "Pier_BankLampEmis"
rnd = random.Random(3)


def wv(y):
    return max(0.004, (y - L.WALL_Y0) / (L.WALL_Y1 - L.WALL_Y0))


def wall_face(mb, a, b, ytop, ybot, n, groove=0.025):
    """세로 안벽 면: a → b (x, z), 바깥 법선 n (x, z). 4m마다 이음 홈. 가로 u = 세계 좌표 / 8m, 세로 = 높이(물때가 물 높이에 맞는다)."""
    ax, az = a; bx, bz = b
    Lh = math.hypot(bx - ax, bz - az); dx, dz = (bx - ax) / Lh, (bz - az) / Lh
    alongz = abs(dz) > abs(dx)
    c0, c1 = (az, bz) if alongz else (ax, bx)
    lo, hi = min(c0, c1), max(c0, c1)
    joints = [j * 4.0 for j in range(math.ceil((lo + 0.3) / 4), math.floor((hi - 0.3) / 4) + 1)]

    def P(c, off, y):
        s = (c - c0) / (c1 - c0) * Lh
        return V(ax + dx * s - n[0] * off, y, az + dz * s - n[1] * off)

    def quad(ca, oa, cb, ob, y1, y0, v1, v0):
        i = mb.add([P(ca, oa, y0), P(cb, ob, y0), P(cb, ob, y1), P(ca, oa, y1)])
        ua, ub = ca / L.WALL_ULEN, cb / L.WALL_ULEN
        mb.face([i, i + 1, i + 2, i + 3], [(ua, v0), (ub, v0), (ub, v1), (ua, v1)], WALLM, False, (n[0], 0, n[1]))
    ymid = max(ybot, -3.1)
    rows = [(ytop, ymid, wv(ytop), wv(ymid))]
    if ybot < -3.1: rows.append((-3.1, ybot, 0.02, 0.006))
    cuts = [lo] + joints + [hi]; g = 0.02
    for (y1, y0, v1, v0) in rows:
        for i in range(len(cuts) - 1):
            quad(cuts[i] + (g if i > 0 else 0), 0, cuts[i + 1] - (g if i < len(cuts) - 2 else 0), 0, y1, y0, v1, v0)
        for j in joints:
            quad(j - g, 0, j, groove, y1, y0, v1, v0); quad(j, groove, j + g, 0, y1, y0, v1, v0)


KERB = [(0, 0), (0, 0.11), (0.04, 0.15), (0.38, 0.15), (0.44, 0.09), (0.44, 0)]


def kerb(mb, xw, sgn, y0, z0, z1, unit=2.0):
    """갓돌(프리캐스트 경계석, 모서리 깎임, 낱개 사이 틈). xw = 바다 쪽 모서리 x, sgn = 육지 방향(+1 / -1)."""
    S = T["curb"]; C = T["concrete"]
    n = max(1, round((z1 - z0) / unit)); step = (z1 - z0) / n
    t = [0.0]
    for i in range(1, len(KERB)): t.append(t[-1] + math.hypot(KERB[i][0] - KERB[i - 1][0], KERB[i][1] - KERB[i - 1][1]))
    for k in range(n):
        za = z0 + k * step + 0.008; zb = z0 + (k + 1) * step - 0.008
        ox = rnd.uniform(-0.005, 0.005); oy = rnd.uniform(-0.003, 0.003)

        def P(i, z):
            return V(xw + sgn * KERB[i][0] + ox, y0 + KERB[i][1] + (oy if KERB[i][1] > 0 else 0), z)
        for i in range(len(KERB) - 1):
            dw = KERB[i + 1][0] - KERB[i][0]; dy = KERB[i + 1][1] - KERB[i][1]
            v0 = S.v_hi - (S.v_hi - S.v_lo) * t[i] / S.vlen; v1 = S.v_hi - (S.v_hi - S.v_lo) * t[i + 1] / S.vlen
            b = mb.add([P(i, za), P(i, zb), P(i + 1, zb), P(i + 1, za)])
            mb.face([b, b + 1, b + 2, b + 3], [(za / S.ulen, v0), (zb / S.ulen, v0), (zb / S.ulen, v1), (za / S.ulen, v1)], S.mat, False, (-sgn * dy, dw, 0))
        for z, hz in ((za, -1), (zb, 1)):
            mb.poly([P(i, z) for i in range(len(KERB))], C, (0, 0, hz), uaxis=(1, 0, 0))


def revolve(mb, c, axis, groups, n=16, phase=0.0, smooth=True):
    """회전체. groups = [(띠, [(축 방향 거리, 반지름), ...])] — 묶음마다 매끈하게 이어지고 묶음 사이는 각진다. 가로 = 둘레, 세로 = 단면."""
    c = Vector(c); ax = Vector(axis).normalized(); e1, e2 = perp(ax)
    dirs = [e1 * math.cos(phase + 2 * math.pi * k / n) + e2 * math.sin(phase + 2 * math.pi * k / n) for k in range(n)]
    for strip, prof in groups:
        t = [0.0]
        for i in range(1, len(prof)): t.append(t[-1] + math.hypot(prof[i][0] - prof[i - 1][0], prof[i][1] - prof[i - 1][1]))
        sc = min(1.0, strip.vlen / max(t[-1], 1e-6))
        vs = [strip.v_lo + (strip.v_hi - strip.v_lo) * ti * sc / strip.vlen for ti in t]
        du = 2 * math.pi * max(r for a, r in prof) / n / strip.ulen; uo = mb.rnd.random()
        b = mb.add([c + ax * a + d * r for (a, r) in prof for d in dirs])
        for i in range(len(prof) - 1):
            da = prof[i + 1][0] - prof[i][0]; dr = prof[i + 1][1] - prof[i][1]
            for k in range(n):
                k1 = (k + 1) % n
                hint = ax * (-dr) + (dirs[k] + dirs[k1]) * 0.5 * da
                mb.face([b + i * n + k, b + i * n + k1, b + (i + 1) * n + k1, b + (i + 1) * n + k],
                        [(uo + k * du, vs[i]), (uo + (k + 1) * du, vs[i]), (uo + (k + 1) * du, vs[i + 1]), (uo + k * du, vs[i + 1])], strip.mat, smooth, hint)


def bollard(mb, x, z, y0=0.0, n=14, rope=False):
    """주철 계류주(단주): 볼트 6개 받침판, 잘록한 기둥, 버섯 머리(노란 도장). 높이 0.64m, 받침 반지름 0.31m."""
    I = T["iron"]; Yl = T["iron_yellow"]
    revolve(mb, (x, y0, z), (0, 1, 0), [
        (I, [(0.0, 0.31), (0.028, 0.31), (0.04, 0.297)]),
        (I, [(0.04, 0.297), (0.04, 0.215)]),
        (I, [(0.04, 0.215), (0.075, 0.185), (0.14, 0.162), (0.24, 0.152), (0.36, 0.152), (0.43, 0.165), (0.485, 0.2)]),
        (Yl, [(0.485, 0.2), (0.515, 0.255), (0.545, 0.275), (0.585, 0.272), (0.615, 0.245), (0.632, 0.19), (0.64, 0.10), (0.642, 0.03)]),
    ], n=n, phase=mb.rnd.random())
    mb.disc((x, y0 + 0.642, z), (0, 1, 0), 0.03, Yl, n=6)
    a0 = mb.rnd.random()
    for k in range(6):
        a = a0 + k * math.pi / 3
        px, pz = x + 0.258 * math.cos(a), z + 0.258 * math.sin(a)
        mb.tube((px, y0 + 0.04, pz), (px, y0 + 0.064, pz), 0.021, I, n=6, caps=True)
    if rope:
        mb.torus((x, y0 + 0.335, z), (0, 1, 0), 0.196, 0.042, T["rope"], n1=14, n2=6)
        mb.torus((x, y0 + 0.415, z), (0, 1, 0), 0.2, 0.042, T["rope"], n1=14, n2=6)


def tire(mb, c, axis, n=16, R=0.52, w=0.14):
    Tr = T["tread"]; Sw = T["sidewall"]; rb = R * 0.56
    revolve(mb, c, axis, [
        (Sw, [(-w * 0.8, rb), (-w, R * 0.70), (-w, R * 0.89), (-w * 0.82, R * 0.98)]),
        (Tr, [(-w * 0.82, R * 0.98), (-w * 0.5, R), (w * 0.5, R), (w * 0.82, R * 0.98)]),
        (Sw, [(w * 0.82, R * 0.98), (w, R * 0.89), (w, R * 0.70), (w * 0.8, rb)]),
        (Sw, [(w * 0.8, rb), (-w * 0.8, rb)]),
    ], n=n, phase=mb.rnd.random() * 6.28)


def loop_tube(mb, pts, nn, r, strip, n=3):
    """한 평면(법선 nn) 위 닫힌 고리를 따라가는 가는 관(사슬 고리)."""
    m = len(pts); rings = []
    for i in range(m):
        dd = (pts[(i + 1) % m] - pts[(i - 1) % m]).normalized()
        ea = dd.cross(nn).normalized()
        rings.append([pts[i] + (ea * math.cos(2 * math.pi * k / n) + nn * math.sin(2 * math.pi * k / n)) * r for k in range(n)])
    b = mb.add([p for ring in rings for p in ring])
    uo = mb.rnd.random(); vm = (strip.v_lo + strip.v_hi) * 0.5; dv = (strip.v_hi - strip.v_lo) * 0.3 / n
    for i in range(m):
        i1 = (i + 1) % m
        for k in range(n):
            k1 = (k + 1) % n
            hint = (rings[i][k] + rings[i][k1] + rings[i1][k] + rings[i1][k1]) * 0.25 - (pts[i] + pts[i1]) * 0.5
            mb.face([b + i * n + k, b + i * n + k1, b + i1 * n + k1, b + i1 * n + k],
                    [(uo + i * 0.01, vm + dv * k), (uo + i * 0.01, vm + dv * (k + 1)), (uo + (i + 1) * 0.01, vm + dv * (k + 1)), (uo + (i + 1) * 0.01, vm + dv * k)], strip.mat, True, hint)


def chain(mb, p0, p1, pitch=0.09, wire=0.011, hw=0.024):
    p0 = Vector(p0); p1 = Vector(p1); d = p1 - p0; Lc = d.length; d = d / Lc
    s1, s2 = perp(d)
    nl = max(2, round(Lc / pitch)); st = Lc / nl
    for i in range(nl):
        c = p0 + d * (st * (i + 0.5)); s = s1 if i % 2 == 0 else s2
        hl = st * 0.5 + wire * 1.3
        pts = [c + d * hl * f + s * hw * g for f, g in ((-1, 0), (-0.5, -1), (0.5, -1), (1, 0), (0.5, 1), (-0.5, 1))]
        loop_tube(mb, pts, d.cross(s).normalized(), wire, T["chain"], n=3)


# ============================================================ 1. 부두 안벽(면 x -60.7, z -48 ~ 52)
QX = -60.0; WZ0, WZ1 = -48.0, 52.0; FACE = QX - 0.7
wall = MB("Quay_Wall", 21)
wall_face(wall, (FACE, WZ0), (FACE, WZ1), -0.02, -3.58, (-1, 0))
for z, hz in ((WZ0, -1), (WZ1, 1)):      # 양 끝 마구리
    i = wall.add([V(FACE, -3.58, z), V(QX, -3.58, z), V(QX, -0.02, z), V(FACE, -0.02, z)])
    wall.face([i, i + 1, i + 2, i + 3], [(0.02, wv(-3.58)), (0.1, wv(-3.58)), (0.1, wv(-0.02)), (0.02, wv(-0.02))], WALLM, False, (0, 0, hz))
z = WZ0
while z < WZ1 - 0.01:                    # 윗면(4m 판)과 바다 쪽 모서리 보호 앵글
    wall.quad([V(FACE, -0.02, z), V(FACE, -0.02, z + 4), V(QX, -0.02, z + 4), V(QX, -0.02, z)], T["concrete"], (0, 1, 0), anchor="top")
    wall.box((FACE - 0.012, -0.13, z + 0.006), (FACE + 0.1, -0.012, z + 3.994), T["iron"], skip=("-y", "+x"), ualong="z")
    wall.tube((FACE + 0.01, -0.75, z + 2), (FACE - 0.06, -0.77, z + 2), 0.05, T["iron"], n=8, caps=True)   # 물빼기 관(텍스처의 녹물 자리)
    z += 4

# ============================================================ 2. 갓돌
coping = MB("Quay_Coping", 22)
kerb(coping, QX, 1, 0.0, WZ0, WZ1)

# ============================================================ 3. 계류주 13개(배 밧줄이 걸린 4곳은 밧줄 고리)
boll = MB("Quay_Bollards", 23)
for k in range(13):
    z = -48.0 + 8 * k
    bollard(boll, QX + 0.95, z, rope=z in (-16.0, 0.0, 24.0, 48.0))

# ============================================================ 4. 타이어 방현재 16개(사슬 2줄씩, 안벽 윗면 고리판)
fend = MB("Quay_Fenders", 24)
for k in range(16):
    z = -44.0 + 6 * k
    cy = -0.75 + fend.rnd.uniform(-0.03, 0.03)
    tire(fend, (QX - 0.86, cy, z), (1, 0, 0))
    for s in (-0.3, 0.3):
        fend.box((FACE - 0.07, -0.02, z + s - 0.06), (FACE + 0.06, -0.006, z + s + 0.06), T["iron"], skip=("-y",))
        fend.polytube([(FACE - 0.04, -0.008, z + s - 0.03), (FACE - 0.04, 0.03, z + s), (FACE - 0.04, -0.008, z + s + 0.03)], 0.011, T["chain"], n=4)
        chain(fend, (FACE - 0.04, 0.005, z + s), (QX - 0.86, cy + 0.415, z + s))

# ============================================================ 5. 물길 벽(부두 안벽의 남·북 연장)·끝 벽
hw = MB("Harbor_Walls", 25)
for (z0, z1) in ((52.0, 102.0), (-98.0, -48.0)):
    wall_face(hw, (-60.4, z0), (-60.4, z1), -0.05, -9.15, (-1, 0))
    hw.quad([V(-60.4, -0.05, z0), V(-60.4, -0.05, z1), V(-59.9, -0.05, z1), V(-59.9, -0.05, z0)], T["concrete"], (0, 1, 0), anchor="top")
    kerb(hw, QX, 1, -0.06, z0, z1)
for (zf, zb, nz) in ((102.0, 103.0, -1), (-98.0, -99.0, 1)):
    wall_face(hw, (-100.9, zf), (-59.9, zf), -0.05, -9.15, (0, nz))
    hw.quad([V(-100.9, -0.05, zf), V(-59.9, -0.05, zf), V(-59.9, -0.05, zb), V(-100.9, -0.05, zb)], T["concrete"], (0, 1, 0), anchor="top")

# ============================================================ 6. 건너편 안벽(면 x -100.2, 윗면 0.7)·갓돌·타이어 방현재
FBX_, FBY = -100.2, 0.7
fb = MB("FarBank_Wall", 26)
wall_face(fb, (FBX_, -100.0), (FBX_, 104.0), FBY, -3.1, (1, 0))
kerb(fb, FBX_, -1, FBY, -100.0, 104.0, unit=4.0)
for k in range(9):
    z = -90.0 + 23 * k
    tire(fb, (FBX_ + 0.16, -0.85, z), (1, 0, 0), n=10)
    for s in (-0.3, 0.3):
        fb.tube((FBX_ + 0.03, FBY - 0.02, z + s), (FBX_ + 0.16, -0.46, z + s), 0.016, T["chain"], n=3)

# ============================================================ 7. 건너편 보안등 18개(물 쪽으로 기울인 투광등, 렌즈는 따로 — 발광 재질)
lamps = MB("FarBank_Lamps", 27); lens = MB("FarBank_LampLens", 28)
LENS = Strip(LENSM, dict(v_lo=0, v_hi=1, ulen=1, vlen=1))
Gv = T["galv"]; I = T["iron"]
for k in range(18):
    z = -92.0 + 11 * k; x = -100.6; y0 = FBY
    lamps.box((x - 0.16, y0, z - 0.16), (x + 0.16, y0 + 0.025, z + 0.16), Gv, skip=("-y",))
    lamps.tube((x, y0 + 0.025, z), (x, y0 + 0.5, z), 0.085, Gv, n=8, caps=True)
    lamps.tube((x, y0 + 0.5, z), (x, y0 + 4.96, z), 0.068, Gv, n=8, r1=0.044, caps=True)
    lamps.polytube([(x, y0 + 4.72, z), (x + 0.1, y0 + 4.9, z), (x + 0.3, y0 + 4.97, z)], 0.028, Gv, n=5)
    a = math.radians(35.0)
    nl = V(math.sin(a), -math.cos(a), 0); tl = V(math.cos(a), math.sin(a), 0); zz = V(0, 0, 1)
    hc = V(x + 0.36, y0 + 4.95, z)
    c8 = {}
    for st in (-1, 1):
        for sn in (-1, 1):
            for sz in (-1, 1):
                c8[(st, sn, sz)] = hc + tl * (0.13 * st) + nl * (0.055 * sn) + zz * (0.26 * sz)
    Q = lambda ks, hint: lamps.quad([c8[q] for q in ks], I, hint)
    Q([(-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)], nl)
    Q([(-1, -1, -1), (-1, -1, 1), (1, -1, 1), (1, -1, -1)], -nl)
    Q([(1, -1, -1), (1, -1, 1), (1, 1, 1), (1, 1, -1)], tl)
    Q([(-1, -1, -1), (-1, -1, 1), (-1, 1, 1), (-1, 1, -1)], -tl)
    Q([(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)], zz)
    Q([(-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1)], -zz)
    lp = [hc + nl * 0.058 + tl * (0.1 * st) + zz * (0.225 * sz) for (st, sz) in ((-1, -1), (-1, 1), (1, 1), (1, -1))]
    i = lens.add(lp)
    lens.face([i, i + 1, i + 2, i + 3], [(0, 0), (1, 0), (1, 1), (0, 1)], LENSM, False, nl)


# ============================================================ 8. 땅(건너편, 항구 바깥) — 16m 되풀이 무늬를 세계 좌표로
def slab(mb, x0, x1, z0, z1, top, thick=0.2):
    g = L.GROUND_M
    i = mb.add([V(x0, top, z0), V(x1, top, z0), V(x1, top, z1), V(x0, top, z1)])
    mb.face([i, i + 1, i + 2, i + 3], [(x0 / g, z0 / g), (x1 / g, z0 / g), (x1 / g, z1 / g), (x0 / g, z1 / g)], GROUNDM, False, (0, 1, 0))
    for (pa, pb, hn) in (((x0, z0), (x1, z0), (0, 0, -1)), ((x1, z0), (x1, z1), (1, 0, 0)), ((x1, z1), (x0, z1), (0, 0, 1)), ((x0, z1), (x0, z0), (-1, 0, 0))):
        i = mb.add([V(pa[0], top - thick, pa[1]), V(pb[0], top - thick, pb[1]), V(pb[0], top, pb[1]), V(pa[0], top, pa[1])])
        ca = (pa[0] + pa[1]) / g; cb = (pb[0] + pb[1]) / g
        mb.face([i, i + 1, i + 2, i + 3], [(ca, 0), (cb, 0), (cb, thick / g), (ca, thick / g)], GROUNDM, False, hn)


fbg = MB("FarBank_Ground", 29)
slab(fbg, -182.0, FBX_, -148.0, 152.0, 0.7, 0.4)
hg = MB("Harbor_Ground", 30)
for (x, z, sx, sz, top) in ((129.8, 195, 380.4, 250, -0.07), (129.8, -195, 380.4, 250, -0.07), (190, 0, 260, 140, -0.07),
                            (-250.75, 0, 297.5, 640, 0.66), (-80.95, 211, 40.9, 218, -0.07), (-80.95, -209, 40.9, 222, -0.07)):
    slab(hg, x - sx / 2, x + sx / 2, z - sz / 2, z + sz / 2, top)

# ============================================================ 재질·객체·내보내기
mats = {
    "Pier_Trim": tex_material("Pier_Trim", TEXDIR, "Pier_Trim"),
    WALLM: tex_material(WALLM, TEXDIR, WALLM),
    GROUNDM: tex_material(GROUNDM, TEXDIR, GROUNDM),
    LENSM: flat_material(LENSM, (1.0, 0.72, 0.42), emission=30.0),
}
obs = [m.build(mats) for m in (wall, coping, boll, fend, hw, fb, lamps, lens, fbg, hg)]
rep, tot = report(obs)
for r in rep: print("[pierbg]", r)
print("[pierbg] 삼각형 합계", tot)
export_fbx(OUT_FBX, obs)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
print("[pierbg] 끝", OUT_FBX)
