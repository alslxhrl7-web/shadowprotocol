# 화물선 "HAERYEONG STAR" (Blender 5.2)
#   blender -b --factory-startup --python build_ship.py -- <Textures/Ship 폴더> <Ship.fbx> <Ship.blend>
# 좌표는 장면 코드 ShadowProtocolScenePier.cs PierShip 과 같은 유니티 좌표(그룹 Pier/Ship 원점 = 세계 원점).
#   ShipX -68.6, 폭 14, 선미 z -8, 선체 평행부 끝 z 50, 뱃머리 끝 z 63, 갑판 y 6.5, 바닥 y -2.6, 안벽 쪽 뱃전 x -61.6
import bpy, sys, os, math, random, json
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "PierCommon"))
import pier_layout as PL
from meshlib import *

args = sys.argv[sys.argv.index("--") + 1:]
TEXDIR, OUT_FBX, OUT_BLEND = args[0], args[1], args[2]
bpy.ops.wm.read_factory_settings(use_empty=True)

X0, HB, Z0, Z1, ZBOW, DECK, KEEL = -68.6, 7.0, -8.0, 50.0, 63.0, 6.5, -2.6
FDECK, BULW, FBULW = 7.7, 7.5, 8.6
XE = X0 + HB
QUAYX = -60.0
rnd = random.Random(1214)

S = load_strips("Ship_Trim", PL.strips(PL.SHIP_TRIM))
HULL = "Ship_Hull"; CONT = "Ship_Container"
body = MB("Ship_Body", 1); win = MB("Windows", 2); lamps = MB("DeckLights", 3); nav = MB("NavLights", 4)
cont = MB("Containers", 5); moor = MB("MooringLines", 6)
UP = V(0, 1, 0)


# ============================================================ 선체 곡면
def ytop(z):
    if z <= 47: return BULW
    if z >= 50: return FBULW
    t = (z - 47) / 3.0
    return BULW + (FBULW - BULW) * t * t * (3 - 2 * t)


def ybot(z):
    return KEEL + 2.4 * ((-z) / 8.0) ** 1.6 if z < 0 else KEEL


def zstem(y):
    return 60.4 + (y - KEEL) / (FBULW - KEEL) * 2.6


def sect(st, y):
    kind, val = st
    if kind == "z":
        z = val; hb = HB; yb = ybot(z)
        if z < 0:
            t = -z / 8.0
            yn = min(1.0, max(0.0, (y - yb) / (ytop(z) - yb)))
            hb *= 1 - (0.06 + 0.22 * (1 - yn) ** 2) * t * t
    else:
        u = val; z = 50 + u * (zstem(y) - 50); yb = KEEL
        p = 1.7 + 0.7 * (y - KEEL) / 11.2
        hb = max(HB * (1 - u ** p), 0.07)
    r = min(1.2, 0.7 * hb)
    if y < yb + r:
        d = (yb + r - y) / r
        hb = hb - r + r * math.sqrt(max(0.0, 1 - d * d))
    return z, hb


def hb_at(z, y):
    if z <= 50: return sect(("z", z), y)[1]
    u = (z - 50) / (zstem(y) - 50)
    if u >= 1: return 0.07
    return sect(("u", u), y)[1]


def hull_n(side, z, y):
    d = (hb_at(z + 0.05, y) - hb_at(z - 0.05, y)) / 0.1
    return V(side, 0, -d).normalized()


def hp(side, z, y, off=0.0):
    return V(X0 + side * hb_at(z, y), y, z) + hull_n(side, z, y) * off


def rows(st):
    if st[0] == "z": yb = ybot(st[1]); yt = ytop(st[1])
    else: yb = KEEL; yt = FBULW
    r = 1.2
    ys = [yb, yb + r * 0.076, yb + r * 0.293, yb + r * 0.617, yb + r]
    for k in range(1, 10): ys.append(yb + r + (yt - yb - r) * k / 9)
    return ys


ZST = [("z", z) for z in [-8, -7, -6, -5, -4, -3, -2, -1, 0] + list(range(4, 45, 4)) + [47, 48, 49, 50]]
UST = [("u", u) for u in [0.08, 0.16, 0.24, 0.32, 0.4, 0.48, 0.56, 0.63, 0.7, 0.76, 0.82, 0.87, 0.91, 0.94, 0.97, 0.99, 1.0]]
STS = ZST + UST
HV = lambda y: (y - PL.HULL_Y0) / (PL.HULL_Y1 - PL.HULL_Y0)

# 가로 UV = 높이 3m 줄을 따라 잰 길이 / 24m
arc = [0.0]
for i in range(1, len(STS)):
    z0_, h0_ = sect(STS[i - 1], 3.0); z1_, h1_ = sect(STS[i], 3.0)
    arc.append(arc[-1] + math.hypot(z1_ - z0_, h1_ - h0_))
for side in (1, -1):
    P = []; UVs = []
    for i, st in enumerate(STS):
        col_ = []; uv_ = []
        for y in rows(st):
            z, hb = sect(st, y)
            col_.append(V(X0 + side * hb, y, z)); uv_.append((arc[i] / PL.HULL_ULEN, HV(y)))
        P.append(col_); UVs.append(uv_)
    b = body.add([p for c in P for p in c]); nr = len(P[0])
    for i in range(len(STS) - 1):
        for j in range(nr - 1):
            idx = [b + i * nr + j, b + (i + 1) * nr + j, b + (i + 1) * nr + j + 1, b + i * nr + j + 1]
            body.face(idx, [UVs[i][j], UVs[i + 1][j], UVs[i + 1][j + 1], UVs[i][j + 1]], HULL, True, V(side, -0.15, 0.35))
    if side == 1: PE = P
    else: PW = P
# 바닥, 선미 판, 뱃머리 끝
for i in range(len(STS) - 1):
    pts = [PW[i][0], PE[i][0], PE[i + 1][0], PW[i + 1][0]]
    b = body.add(pts)
    body.face([b, b + 1, b + 2, b + 3], [(p.z / 24, 0.02 + 0.001 * k) for k, p in enumerate(pts)], HULL, False, (0, -1, 0))
for (P_e, P_w, hint) in ((PE[0], PW[0], (0, 0, -1)), (PE[-1], PW[-1], (0, 0, 1))):
    for j in range(len(P_e) - 1):
        pts = [P_w[j], P_e[j], P_e[j + 1], P_w[j + 1]]
        b = body.add(pts)
        body.face([b, b + 1, b + 2, b + 3], [((p.x - X0 + 7) / PL.HULL_ULEN + 0.31, HV(p.y)) for p in pts], HULL, False, hint)

# 뱃전 안쪽 면 + 윗테(캡 레일), 주갑판·선수루 갑판
FST = [("u", 0.0)] + UST
for side in (1, -1):
    for (stl, dy) in ((ZST, DECK), (FST, FDECK)):
        prev = None
        for st in stl:
            yt = ytop(st[1]) if st[0] == "z" else FBULW
            zt, ht = sect(st, yt); zd, hd = sect(st, dy)
            cur = dict(ot=V(X0 + side * (ht + 0.03), yt + 0.05, zt), it=V(X0 + side * (ht - 0.16), yt + 0.05, zt),
                       ob=V(X0 + side * (ht + 0.03), yt - 0.03, zt), ib=V(X0 + side * (ht - 0.16), yt - 0.03, zt),
                       wt=V(X0 + side * max(ht - 0.12, 0.0), yt - 0.03, zt), wb=V(X0 + side * max(hd - 0.12, 0.0), dy, zd))
            if prev:
                inn = V(-side, 0, -0.4 if st[0] == "u" else 0)
                body.quad([prev["wb"], cur["wb"], cur["wt"], prev["wt"]], S["navy"], inn, fit=True, uo=prev["wb"].z / 12)
                body.quad([prev["it"], cur["it"], cur["ot"], prev["ot"]], S["navy"], UP, anchor="mid", uo=prev["wb"].z / 12)
                body.quad([prev["ob"], cur["ob"], cur["ot"], prev["ot"]], S["navy"], -inn, anchor="mid", uo=prev["wb"].z / 12)
                body.quad([prev["ib"], cur["ib"], cur["it"], prev["it"]], S["navy"], inn, anchor="mid", uo=prev["wb"].z / 12)
            prev = cur
# 주갑판(4줄, 이웃 줄 뒤집기)
for i in range(len(ZST) - 1):
    za, zb = ZST[i][1], ZST[i + 1][1]
    ha, hb_ = hb_at(za, DECK) - 0.12, hb_at(zb, DECK) - 0.12
    for k in range(4):
        fa, fb = -1 + k * 0.5, -1 + (k + 1) * 0.5
        if k % 2: fa, fb = fb, fa
        body.quad([(X0 + fa * ha, DECK, za), (X0 + fa * hb_, DECK, zb), (X0 + fb * hb_, DECK, zb), (X0 + fb * ha, DECK, za)], S["deck"], UP, fit=True, uo=za / 12)
for i in range(len(FST) - 1):
    za, ha = sect(FST[i], FDECK); zb, hb_ = sect(FST[i + 1], FDECK)
    ha = max(ha - 0.12, 0.0); hb_ = max(hb_ - 0.12, 0.0)
    for side in (1, -1):
        body.quad([(X0, FDECK, za), (X0, FDECK, zb), (X0 + side * hb_, FDECK, zb), (X0 + side * ha, FDECK, za)], S["deck"], UP, fit=True, uo=za / 12)
# 선수루 앞벽(주갑판에서 올라선 턱) + 사다리
body.box((X0 - 6.88, DECK, 49.9), (X0 + 6.88, FDECK, 50.0), S["white"], skip=("+z", "-y", "+y"))
for dx in (-4.5, 4.5):
    body.ladder((X0 + dx, DECK, 49.84), (X0 + dx, FDECK + 0.9, 49.84), S["white"], side=(1, 0, 0))


# ============================================================ 선체 옆 부착물
# 방현대(반원 띠) 두 줄: y 2.6 / 0.5, 0.11 돌출
zs_strake = [-7.8, -6, -4, -2, 0, 50, 51, 52, 53, 54, 55, 56, 57.2]
for side in (1, -1):
    for (yc, h) in ((2.6, 0.22), (0.5, 0.18)):
        prev = None
        for k, z in enumerate(zs_strake):
            off = 0.11 if 0 < k < len(zs_strake) - 1 else 0.0
            cur = [hp(side, z, yc - h / 2), hp(side, z, yc - h * 0.28, off), hp(side, z, yc + h * 0.28, off), hp(side, z, yc + h / 2)]
            if prev:
                n = hull_n(side, z, yc)
                body.quad([prev[0], cur[0], cur[1], prev[1]], S["navy"], n + V(0, -1.5, 0), anchor="bottom", uo=z / 12)
                body.quad([prev[1], cur[1], cur[2], prev[2]], S["navy"], n, anchor="mid", uo=z / 12)
                body.quad([prev[2], cur[2], cur[3], prev[3]], S["navy"], n + V(0, 1.5, 0), anchor="top", uo=z / 12)
            prev = cur

# 글자: 곡면을 따라 붙인다(안벽 쪽은 뱃머리 방향으로 읽힘)
_zmap = {}


def zmap(y):
    k = round(y, 1)
    if k not in _zmap:
        tb = [(0.0, -7.9)]; z = -7.9
        while z < zstem(y) - 0.3:
            z2 = z + 0.05
            tb.append((tb[-1][0] + math.hypot(0.05, hb_at(z2, y) - hb_at(z, y)), z2)); z = z2
        _zmap[k] = tb
    return _zmap[k]


def z_of_s(y, s):
    tb = zmap(y)
    lo, hi = 0, len(tb) - 1
    while hi - lo > 1:
        m = (lo + hi) // 2
        if tb[m][0] <= s: lo = m
        else: hi = m
    t = (s - tb[lo][0]) / max(1e-9, tb[hi][0] - tb[lo][0])
    return tb[lo][1] + (tb[hi][1] - tb[lo][1]) * min(1, max(0, t))


def s_of_z(y, z):
    tb = zmap(y)
    return min(tb, key=lambda e: abs(e[1] - z))[0]


def hull_text(side, s, z_start, y0, h, strip, mb=body):
    """z_start = 글자의 왼쪽 끝이 놓일 z. 안벽 쪽(side +1)은 z 가 커지는 쪽으로, 반대쪽은 작아지는 쪽으로 읽힌다."""
    sgn = (1 if side > 0 else -1) * (-1 if MIRROR else 1)
    s0 = s_of_z(y0, z_start)
    return mb.text_fn(s, h, strip, lambda gx, gy: hp(side, z_of_s(y0, s0 + sgn * gx), y0 + gy, 0.008),
                      lambda gx: hull_n(side, z_of_s(y0, s0 + sgn * gx), y0))


NAME = "HAERYEONG STAR"
wname = text2d(NAME, 0.7)[2]
hull_text(1, NAME, z_of_s(5.75, s_of_z(5.75, 59.6) - wname), 5.75, 0.7, S["white"])
hull_text(-1, NAME, 59.6, 5.75, 0.7, S["white"])
hull_text(1, "IMO 9412057", -6.6, 5.2, 0.3, S["white"])
# 선미 판: 선명·선적항·IMO 번호
body.text(NAME, (X0, 5.55, Z0), (0, 0, -1), UP, 0.55, S["white"], align="c", offset=0.008)
body.text("BUSAN", (X0, 4.75, Z0), (0, 0, -1), UP, 0.4, S["white"], align="c", offset=0.008)
body.text("IMO 9412057", (X0, 4.2, Z0), (0, 0, -1), UP, 0.26, S["white"], align="c", offset=0.008)
# 흘수표(안벽 쪽 앞·가운데·뒤): 바닥(y -2.6)에서 잰 깊이, 20cm마다
for zc in (47.2, 20.3, -5.6):
    for k in range(5, 21):
        d = k * 0.2
        lab = ("%dM" % round(d)) if k % 5 == 0 else str(int(round(d * 10)) % 10)
        hull_text(1, lab, zc, KEEL + d, 0.1, S["white"])
# 만재흘수선 표지(가운데): 고리 + 가로줄 + 글자
pm = hp(1, 23.4, 3.0, 0.008)
body.torus(pm, (1, 0, 0), 0.15, 0.012, S["white"], n1=20, n2=3)
body.box((XE + 0.004, 2.9875, 23.4 - 0.225), (XE + 0.012, 3.0125, 23.4 + 0.225), S["white"], skip=("-x",))
body.box((XE + 0.004, 3.0, 23.9), (XE + 0.012, 3.5, 23.925), S["white"], skip=("-x",))
for yy_ in (3.0, 3.12, 3.25, 3.4):
    body.box((XE + 0.004, yy_, 23.925), (XE + 0.012, yy_ + 0.025, 24.15), S["white"], skip=("-x",))
body.box((XE + 0.004, 6.44, 23.25), (XE + 0.012, 6.465, 23.55), S["white"], skip=("-x",))
body.text("K", (XE, 3.2, 23.17), (1, 0, 0), UP, 0.11, S["white"])
body.text("R", (XE, 3.2, 23.55), (1, 0, 0), UP, 0.11, S["white"])

# 타이어 방충재(밧줄로 매단 헌 타이어)
for z in (-4.5, 14.6, 19.4, 26.2, 31.0, 36.6, 43.6, 48.2):
    yc = 0.75 + rnd.uniform(-0.12, 0.25)
    body.torus((XE + 0.165, yc, z), (1, 0, 0), 0.37, 0.155, S["rubber"], n1=24, n2=10)
    zz = z + rnd.uniform(-0.05, 0.05)
    body.polytube([(XE + 0.33, yc + 0.37, z), (XE + 0.06, yc + 0.6, zz), (XE + 0.035, 4.0, zz), (XE + 0.045, BULW + 0.07, zz), (XE - 0.2, BULW + 0.06, zz), (XE - 0.21, BULW - 0.5, zz)], 0.02, S["rope"], n=6)
    body.polytube([(XE + 0.33, yc + 0.37, z), (XE + 0.165, yc + 0.28, z), (XE - 0.0, yc + 0.37, z)], 0.02, S["rope"], n=4)

# 도선사 사다리(밧줄 사다리)
zl = 40.2
for dz in (-0.22, 0.22):
    body.polytube([(XE + 0.06, 0.35, zl + dz), (XE + 0.06, BULW - 0.1, zl + dz), (XE + 0.04, BULW + 0.07, zl + dz), (XE - 0.2, BULW + 0.05, zl + dz), (XE - 0.2, BULW - 0.4, zl + dz)], 0.016, S["rope"], n=4)
k = 0
y = 0.45
while y < BULW - 0.3:
    wdt = 0.9 if k % 8 == 4 else 0.27
    body.box((XE + 0.012, y, zl - wdt), (XE + 0.13, y + 0.03, zl + wdt), S["rope"], skip=("-x",))
    y += 0.33; k += 1

# 배수관(녹슨 짧은 관)
for (y, z) in ((1.15, 15.3), (0.9, 31.6), (3.25, -3.2), (1.0, 44.5)):
    body.tube((XE - 0.02, y, z), (XE + 0.08, y, z), 0.09, S["rust"], n=8, caps=True)

# 닻과 닻줄 구멍(양쪽)
for side in (1, -1):
    za = 57.4
    c = hp(side, za, 5.3, 0.03); n = hull_n(side, za, 5.3)
    body.torus(c, n, 0.36, 0.11, S["navy"], n1=12, n2=6)
    body.disc(c + n * 0.02, n, 0.27, S["black"], n=12)
    body.beam(hp(side, za, 5.35, 0.14), hp(side, za, 4.15, 0.13), 0.16, 0.16, S["rust"], up=n)
    tz = V(-n.z, 0, n.x)
    cr = hp(side, za, 4.1, 0.16)
    body.beam(cr - tz * 0.5, cr + tz * 0.5, 0.26, 0.22, S["rust"], up=n)
    for s2 in (-1, 1):
        body.beam(cr + tz * (0.42 * s2), hp(side, za, 4.85, 0.12) + tz * (0.52 * s2), 0.1, 0.3, S["rust"], up=n)

# 계류 구멍(파나마 초크)과 계류줄
chock_z = [-6.5, -5.0, 14.0, 29.0, 40.0, 46.0]
for z in chock_z:
    body.torus((XE + 0.03, 6.95, z), (1, 0, 0), 0.2, 0.075, S["navy"], n1=14, n2=6, sx=1.6)
    body.box((XE + 0.02, 6.78, z - 0.3), (XE + 0.045, 7.12, z + 0.3), S["black"], skip=("-x",))
for (z, zq, sag) in ((-6.5, -16.0, 0.55), (-5.0, 0.0, 0.3), (29.0, 24.0, 0.3), (46.0, 48.0, 0.25)):
    a = V(XE + 0.05, 6.95, z); b = V(QUAYX + 0.95, 0.43, zq)
    pts = [a - V(0.25, 0.0, 0)] + [a + (b - a) * t - V(0, sag * 4 * t * (1 - t), 0) for t in [i / 9 for i in range(10)]]
    moor.polytube(pts, 0.04, S["rope"], n=8)
    moor.torus((QUAYX + 0.95, 0.4, zq), (0, 1, 0), 0.22, 0.04, S["rope"], n1=10, n2=4)
    pr = a + (b - a) * 0.22 - V(0, sag * 4 * 0.22 * 0.78, 0); dr = (b - a).normalized()
    moor.tube(pr, pr + dr * 0.03, 0.3, S["grey"], n=12, caps=True)

# 뱃전 조명 4개(코드의 ShipSideLight 자리: 뱃전 밖 0.55m, 갑판 +1.25m)
for z in (6.0, 20.0, 34.0, 46.0):
    body.polytube([(XE - 0.06, BULW + 0.05, z), (XE - 0.06, 7.92, z), (XE + 0.2, 8.02, z), (XE + 0.5, 7.87, z)], 0.025, S["white"], n=5)
    body.box((XE + 0.43, 7.76, z - 0.16), (XE + 0.67, 7.88, z + 0.16), S["grey"], skip=("-y",))
    b = lamps.add([(XE + 0.44, 7.755, z - 0.15), (XE + 0.66, 7.755, z - 0.15), (XE + 0.66, 7.755, z + 0.15), (XE + 0.44, 7.755, z + 0.15)])
    lamps.face([b, b + 1, b + 2, b + 3], [(0, 0), (1, 0), (1, 1), (0, 1)], "Ship_Lamp", False, (0, -1, 0))

# 화물창 통풍관(뱃전 위로 올라온 거위목 관): 컨테이너 줄 사이
for z in (10.9, 17.25, 23.75, 30.25, 36.75, 43.25):
    for side in (1, -1):
        x = X0 + side * 6.55
        body.tube((x, DECK, z), (x, DECK + 1.45, z), 0.11, S["white"], n=8)
        body.sphere((x, DECK + 1.45, z), 0.2, S["white"], n1=8, n2=3, lat0=0, lat1=90)
        body.disc((x, DECK + 1.45, z), (0, -1, 0), 0.2, S["black"], n=8)

# 현문 사다리(코드의 Gangway 와 같은 두 끝점)
g0 = V(QUAYX - 0.15, 0.25, 3.0); g1 = V(XE + 0.45, DECK + 0.1, 11.5)
body.stair(g0, g1, S["alu"], S["alu"], width=0.72, rise=0.2, rail_strip=S["white"], stringer=(0.05, 0.24))
body.box((XE + 0.0, DECK + 0.02, 11.35), (XE + 0.92, DECK + 0.1, 12.6), S["alu"])
body.rail([(XE + 0.9, DECK + 0.1, 11.5), (XE + 0.9, DECK + 0.1, 12.58), (XE + 0.04, DECK + 0.1, 12.58)], S["white"], h=1.05, rails=(1.05, 0.55), spacing=1.2)
for z in (11.45, 12.5):
    body.tube((XE + 0.85, DECK + 0.03, z), (XE + 0.03, DECK - 0.9, z), 0.035, S["white"], n=5)
body.tube(g0 + V(-0.42, -0.1, -0.08), g0 + V(0.42, -0.1, -0.08), 0.11, S["grey"], n=10, caps=True)
body.box((QUAYX - 0.6, 0.16, 2.3), (QUAYX + 0.35, 0.2, 3.3), S["alu"])
# 뱃전을 넘는 발판
body.box((XE - 0.5, DECK, 11.6), (XE - 0.14, DECK + 0.5, 12.4), S["white"], skip=("-y",))
body.box((XE - 0.9, DECK, 11.6), (XE - 0.5, DECK + 0.25, 12.4), S["white"], skip=("-y",))


# ============================================================ 거주구
T = [6.5, 9.35, 12.2, 15.05, 17.9]
WHT = 20.7
AX = lambda dx: X0 + dx
GL = {"lit": "Ship_WindowLit", "dark": "Ship_WindowDark", "bridge": "Ship_BridgeGlass"}
FACE = {"+x": (V(1, 0, 0), V(0, 0, 1)), "-x": (V(-1, 0, 0), V(0, 0, 1)), "+z": (V(0, 0, 1), V(1, 0, 0)), "-z": (V(0, 0, -1), V(1, 0, 0))}
_row = [0]


def glass(pts, kind, hint):
    b = win.add(pts)
    win.face([b + i for i in range(len(pts))], [(0, 0), (1, 0), (1, 1), (0, 1)][:len(pts)] if len(pts) <= 4 else [(0.5, 0.5)] * len(pts), GL[kind], False, hint)


def window(c, face, w=0.75, h=0.62, kind=None, frame="black"):
    d, t = FACE[face]
    c = V(*c)
    lo = c - t * (w / 2 + 0.05) - UP * (h / 2 + 0.05)
    hi = c + t * (w / 2 + 0.05) + UP * (h / 2 + 0.05) + d * 0.035
    body.box(lo, hi, S[frame], skip=(("-" if face[0] == "+" else "+") + face[1],))
    g = c + d * 0.042
    glass([g - t * (w / 2) - UP * (h / 2), g + t * (w / 2) - UP * (h / 2), g + t * (w / 2) + UP * (h / 2), g - t * (w / 2) + UP * (h / 2)], kind, d)


def porthole(c, face, r=0.21, kind=None):
    d, t = FACE[face]
    c = V(*c)
    body.tube(c, c + d * 0.04, r + 0.06, S["white"], n=12)
    body.disc(c + d * 0.04, d, r + 0.06, S["white"], n=12)
    n = 12
    pts = [c + d * 0.046 + (t * math.cos(2 * math.pi * k / n) + UP * math.sin(2 * math.pi * k / n)) * r for k in range(n)]
    b = win.add(pts)
    win.face(list(range(b, b + n)), [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], GL[kind], False, d)


def win_row(face, fixed, a0, a1, step, y, w=0.75, h=0.62, round_=False, skip=()):
    """한 면의 창 한 줄. 층마다 적어도 둘은 켠다."""
    n = int((a1 - a0) / step + 1e-6) + 1
    row = _row[0]; _row[0] += 1
    for i in range(n):
        a = a0 + i * step
        if any(abs(a - s) < step * 0.45 for s in skip): continue
        kind = "lit" if ((i + row) % 3 == 0 or rnd.random() < 0.28) else "dark"
        c = (fixed, y, a) if face[1] == "x" else (a, y, fixed)
        if round_: porthole(c, face, kind=kind)
        else: window(c, face, w, h, kind)


def door(c, face, strip="white"):
    """c = 문 아래 가운데(벽면 위)."""
    d, t = FACE[face]
    c = V(*c)
    sk = (("-" if face[0] == "+" else "+") + face[1],)
    body.box(c - t * 0.46 + UP * 0.12, c + t * 0.46 + UP * 2.12 + d * 0.02, S["grey"], skip=sk)
    body.box(c - t * 0.4 + UP * 0.18, c + t * 0.4 + UP * 2.06 + d * 0.06, S[strip], skip=sk)
    for (dx, dy) in ((0.34, 0.5), (0.34, 1.75), (-0.34, 0.5), (-0.34, 1.75), (-0.34, 1.12), (0.34, 1.12)):
        q = c + t * dx + UP * dy + d * 0.06
        body.box(q - t * 0.03 - UP * 0.07, q + t * 0.03 + UP * 0.07 + d * 0.03, S["grey"], skip=sk)
    g = c + UP * 1.55 + d * 0.066
    n = 8
    pts = [g + (t * math.cos(2 * math.pi * k / n) + UP * math.sin(2 * math.pi * k / n)) * 0.13 for k in range(n)]
    b = win.add(pts)
    win.face(list(range(b, b + n)), [(0.5, 0.5)] * n, GL["dark"], False, d)


def wall_lamp(c, face):
    d, t = FACE[face]
    c = V(*c)
    sk = (("-" if face[0] == "+" else "+") + face[1],)
    body.box(c - t * 0.09 - UP * 0.07, c + t * 0.09 + UP * 0.07 + d * 0.09, S["grey"], skip=sk)
    g = c + d * 0.095
    b = lamps.add([g - t * 0.07 - UP * 0.05, g + t * 0.07 - UP * 0.05, g + t * 0.07 + UP * 0.05, g - t * 0.07 + UP * 0.05])
    lamps.face([b, b + 1, b + 2, b + 3], [(0, 0), (1, 0), (1, 1), (0, 1)], "Ship_Lamp", False, d)
    b = lamps.add([g - t * 0.07 - UP * 0.05, g + t * 0.07 - UP * 0.05, c + t * 0.07 - UP * 0.075 + d * 0.02, c - t * 0.07 - UP * 0.075 + d * 0.02])
    lamps.face([b, b + 1, b + 2, b + 3], [(0, 0), (1, 0), (1, 1), (0, 1)], "Ship_Lamp", False, (0, -1, 0))


def house(x0, x1, z0, z1, y0, y1, top=True):
    body.box((AX(x0), y0, z0), (AX(x1), y1, z1), S["wall"], skip=("-y", "+y"), fit=True)
    if top: body.deck(AX(x0), AX(x1), z0, z1, y1, S["deck"])


def slab(x0, x1, z0, z1, y, t=0.12, top="deck"):
    body.box((AX(x0), y - t, z0), (AX(x1), y, z1), S["white"], skip=("+y",), anchor="mid")
    body.deck(AX(x0), AX(x1), z0, z1, y, S[top])


# 층: T0·T1 은 폭 12m, T2·T3 은 8.4m(옆에 보트 갑판·통로)
house(-6, 6, -7.0, 2.0, T[0], T[1])
house(-6, 6, -6.3, 2.0, T[1], T[2], top=False)
slab(-6.6, 6.6, -7.0, 2.0, T[2])
house(-4.2, 4.2, -5.8, 2.0, T[2], T[3], top=False)
slab(-5.2, 5.2, -6.0, 2.0, T[3])
house(-4.2, 4.2, -5.8, 2.0, T[3], T[4], top=False)
# 선교 갑판(뒤쪽: 안벽 쪽 계단 구멍을 비운다) + 날개
slab(-5.2, 4.25, -6.3, -3.0, T[4])
slab(-5.2, 5.2, -3.0, -2.3, T[4])
slab(-7.5, 7.5, -2.3, 2.0, T[4])
slab(-4.4, 4.4, 2.0, 2.06, T[4])
# 조타실(앞면이 앞으로 기운 상자)
WX, WZ0, WZ1, WZT = 4.4, -2.6, 2.0, 2.35
for sx in (-1, 1):
    body.quad([(AX(sx * WX), T[4], WZ0), (AX(sx * WX), T[4], WZ1), (AX(sx * WX), WHT, WZT), (AX(sx * WX), WHT, WZ0)], S["wall"], (sx, 0, 0), fit=True)
body.quad([(AX(-WX), T[4], WZ1), (AX(WX), T[4], WZ1), (AX(WX), WHT, WZT), (AX(-WX), WHT, WZT)], S["wall"], (0, 0, 1), fit=True)
body.quad([(AX(-WX), T[4], WZ0), (AX(WX), T[4], WZ0), (AX(WX), WHT, WZ0), (AX(-WX), WHT, WZ0)], S["wall"], (0, 0, -1), fit=True)
body.box((AX(-4.75), WHT, -2.95), (AX(4.75), WHT + 0.14, 2.85), S["white"], face_strips={"+y": S["grey"]}, anchor="mid")
# 조타실 창: 어두운 띠 위에 유리판(앞 9장, 옆 3장씩, 뒤 2장)
fz = lambda y: WZ1 + (WZT - WZ1) * (y - T[4]) / (WHT - T[4])
fn_ = V(0, -(WZT - WZ1) / (WHT - T[4]), 1).normalized()
yb0, yb1 = 19.15, 20.3
body.quad([V(AX(-4.3), yb0, fz(yb0)) + fn_ * 0.02, V(AX(4.3), yb0, fz(yb0)) + fn_ * 0.02, V(AX(4.3), yb1, fz(yb1)) + fn_ * 0.02, V(AX(-4.3), yb1, fz(yb1)) + fn_ * 0.02], S["black"], fn_, fit=True)
for i in range(9):
    xa = -4.2 + i * 0.9375 + 0.05; xb = xa + 0.8375
    glass([V(AX(xa), yb0 + 0.08, fz(yb0 + 0.08)) + fn_ * 0.035, V(AX(xb), yb0 + 0.08, fz(yb0 + 0.08)) + fn_ * 0.035,
           V(AX(xb), yb1 - 0.08, fz(yb1 - 0.08)) + fn_ * 0.035, V(AX(xa), yb1 - 0.08, fz(yb1 - 0.08)) + fn_ * 0.035], "bridge", fn_)
for sx in (-1, 1):
    x = AX(sx * WX)
    body.quad([(x + sx * 0.02, yb0, -1.0), (x + sx * 0.02, yb0, 1.9), (x + sx * 0.02, yb1, 1.9), (x + sx * 0.02, yb1, -1.0)], S["black"], (sx, 0, 0), fit=True)
    for i in range(3):
        za = -0.95 + i * 0.95; zb = za + 0.85
        glass([(x + sx * 0.035, yb0 + 0.08, za), (x + sx * 0.035, yb0 + 0.08, zb), (x + sx * 0.035, yb1 - 0.08, zb), (x + sx * 0.035, yb1 - 0.08, za)], "bridge", (sx, 0, 0))
    door((x, T[4], -1.75), "+x" if sx > 0 else "-x")
for xa in (-3.4, 2.4):
    window((AX(xa + 0.5), 19.7, WZ0), "-z", 0.9, 0.8, "bridge")
# 날개: 앞·끝 막이벽, 뒤 난간, 받침대, 선명판, 현등
for sx in (-1, 1):
    xa, xb = sorted((AX(sx * WX), AX(sx * 7.5)))
    body.box((xa, T[4], 1.94), (xb, T[4] + 1.15, 2.0), S["white"], skip=("-y",))
    xo = AX(sx * 7.5); xi = AX(sx * 7.44)
    body.box((min(xo, xi), T[4], -2.3), (max(xo, xi), T[4] + 1.15, 2.0), S["white"], skip=("-y",))
    body.box((min(xo, AX(sx * 7.38)) - 0.02, T[4] + 1.15, -2.32), (max(xo, AX(sx * 7.38)) + 0.02, T[4] + 1.2, 2.02), S["white"])
    body.rail([(AX(sx * 7.45), T[4], -2.26), (AX(sx * 4.45), T[4], -2.26)], S["white"], spacing=1.5)
    for z in (-1.3, 0.9):
        body.tube((AX(sx * 7.1), T[4] - 0.12, z), (AX(sx * 5.15), T[3] + 0.1, z), 0.06, S["white"], n=6)
    body.text(NAME, (xo, T[4] + 0.42, -0.15), (sx, 0, 0), UP, 0.27, S["black"], align="c", offset=0.008)
    # 현등: 가림판 + 등
    body.box((min(xo, AX(sx * 7.2)), T[4] + 1.22, 0.2), (max(xo, AX(sx * 7.2)), T[4] + 1.26, 1.0), S["black"])
    body.box((AX(sx * 7.22) - 0.02, T[4] + 1.22, 0.2), (AX(sx * 7.22) + 0.02, T[4] + 1.66, 1.0), S["black"])
    nav.box((AX(sx * 7.38) - 0.09, T[4] + 1.3, 0.45), (AX(sx * 7.38) + 0.09, T[4] + 1.52, 0.75), Strip("Ship_NavGreen" if sx > 0 else "Ship_NavRed", dict(v_lo=0, v_hi=1, ulen=1, vlen=1)))
# 앞면 글자 + 갑판 투광등 2개(코드의 DeckFloodHead 자리)
body.text("SAFETY FIRST", (X0, 18.25, fz(18.25)), fn_, V(0, 1, (WZT - WZ1) / (WHT - T[4])).normalized(), 0.5, S["red"], align="c", offset=0.01)
ONE = dict(v_lo=0, v_hi=1, ulen=1, vlen=1)
for dx in (-4.5, 4.5):
    p = V(AX(dx), DECK + 12.2, 2.2)
    body.box(p + V(-0.36, -0.16, -0.14), p + V(0.36, 0.16, 0.11), S["grey"], skip=("+z",))
    body.box(p + V(-0.05, -0.16, -0.2), p + V(0.05, 0.1, -0.14), S["grey"])
    b = lamps.add([p + V(-0.34, -0.14, 0.11), p + V(0.34, -0.14, 0.11), p + V(0.34, 0.14, 0.11), p + V(-0.34, 0.14, 0.11)])
    lamps.face([b, b + 1, b + 2, b + 3], [(0, 0), (1, 0), (1, 1), (0, 1)], "Ship_Lamp", False, (0, 0, 1))

# 창 줄
win_row("+x", AX(6), -6.0, 1.2, 1.44, T[0] + 1.75, round_=True, skip=(-4.56, 0.48))
win_row("-x", AX(-6), -6.0, 1.2, 1.44, T[0] + 1.75, round_=True, skip=(-4.56, 0.48))
win_row("-z", -7.0, AX(-4.8), AX(4.8), 1.6, T[0] + 1.75, round_=True, skip=(AX(-1.6), AX(1.6)))
win_row("+z", 2.0, AX(-4.5), AX(4.5), 1.8, T[0] + 1.7)
win_row("+x", AX(6), -5.6, 1.3, 1.38, T[1] + 1.6)
win_row("-x", AX(-6), -5.6, 1.3, 1.38, T[1] + 1.6)
win_row("-z", -6.3, AX(-5.0), AX(5.0), 1.43, T[1] + 1.6, skip=(AX(0.72),))
win_row("+z", 2.0, AX(-5.0), AX(5.0), 1.43, T[1] + 1.6)
for ti in (2, 3):
    win_row("+x", AX(4.2), -5.0, 1.3, 1.26, T[ti] + 1.6, skip=((1.3,) if ti == 2 else (0.02,)))
    win_row("-x", AX(-4.2), -5.0, 1.3, 1.26, T[ti] + 1.6, skip=(1.3,))
    win_row("-z", -5.8, AX(-3.3), AX(3.3), 1.32, T[ti] + 1.6, skip=(AX(1.98),))
    win_row("+z", 2.0, AX(-3.3), AX(3.3), 1.32, T[ti] + 1.6)
# 문과 벽등
for (c, f) in (((AX(6), T[0], -4.56), "+x"), ((AX(6), T[0], 0.48), "+x"), ((AX(-6), T[0], -4.56), "-x"), ((AX(-6), T[0], 0.48), "-x"),
               ((AX(-1.6), T[0], -7.0), "-z"), ((AX(1.6), T[0], -7.0), "-z"), ((AX(0.72), T[1], -6.3), "-z"),
               ((AX(4.2), T[2], 1.3), "+x"), ((AX(-4.2), T[2], 1.3), "-x"), ((AX(1.98), T[2], -5.8), "-z"),
               ((AX(4.2), T[3], 0.02), "+x"), ((AX(-4.2), T[3], 1.3), "-x"), ((AX(1.98), T[3], -5.8), "-z")):
    door(c, f)
    d, t = FACE[f]
    wall_lamp(V(*c) + UP * 2.32 + t * 0.0, f)
for (c, f) in (((AX(6), T[1] + 2.4, -2.0), "+x"), ((AX(-6), T[1] + 2.4, -2.0), "-x"), ((AX(4.2), T[2] + 2.4, -3.0), "+x"), ((AX(4.2), T[3] + 2.4, -3.6), "+x"),
               ((AX(-3.0), T[2] + 2.4, -5.8), "-z"), ((AX(-2.5), T[1] + 2.4, -6.3), "-z"), ((AX(4.0), T[0] + 2.4, -7.0), "-z"), ((AX(-4.0), T[0] + 2.4, -7.0), "-z")):
    wall_lamp(c, f)

# 난간
R = S["white"]
body.rail([(AX(-6), T[1], -6.3), (AX(-6), T[1], -6.97), (AX(6), T[1], -6.97), (AX(6), T[1], -6.3)], R, ends=True)
body.rail([(AX(6.55), T[2], 2.0), (AX(6.55), T[2], 0.9)], R)                       # 보트 갑판 안벽 쪽(구명정 자리는 비움)
body.rail([(AX(6.55), T[2], -5.3), (AX(6.55), T[2], -6.95), (AX(-6.55), T[2], -6.95), (AX(-6.55), T[2], 2.0), (AX(-4.25), T[2], 2.0)], R)
body.rail([(AX(4.25), T[2], 1.97), (AX(6.55), T[2], 1.97)], R)
body.rail([(AX(4.25), T[3], 1.97), (AX(5.15), T[3], 1.97), (AX(5.15), T[3], -5.95), (AX(0.65), T[3], -5.95)], R)
body.rail([(AX(-0.35), T[3], -5.95), (AX(-5.15), T[3], -5.95), (AX(-5.15), T[3], 1.97), (AX(-4.25), T[3], 1.97)], R)
body.rail([(AX(4.25), T[4], -3.0), (AX(4.25), T[4], -6.25), (AX(-5.15), T[4], -6.25), (AX(-5.15), T[4], -2.35)], R)
body.rail([(AX(5.15), T[4], -3.0), (AX(5.15), T[4], -2.35)], R)
body.rail([(AX(-4.7), WHT + 0.14, -2.9), (AX(4.7), WHT + 0.14, -2.9), (AX(4.7), WHT + 0.14, 2.8), (AX(-4.7), WHT + 0.14, 2.8)], R, closed=True, spacing=1.6)
# 계단: 선미 쪽(보트 갑판 → 위층), 안벽 쪽(위층 → 선교 갑판)
body.box((AX(-0.35), T[3] - 0.1, -6.87), (AX(0.65), T[3], -6.0), S["white"], face_strips={"+y": S["deck"]}, anchor="mid")
body.stair((AX(-3.0), T[2], -6.45), (AX(-0.35), T[3], -6.45), S["white"], S["grey"], width=0.78, rail_strip=R)
body.rail([(AX(-0.35), T[3], -6.85), (AX(0.65), T[3], -6.85), (AX(0.65), T[3], -6.0)], R, spacing=1.0)
body.stair((AX(4.72), T[3], -5.6), (AX(4.72), T[4], -3.0), S["white"], S["grey"], width=0.78, rail_strip=R)
# 수직 사다리(주갑판 → T1 발코니, 조타실 지붕)
body.ladder((AX(5.2), T[0], -7.06), (AX(5.2), T[1] + 1.0, -7.06), S["white"], side=(1, 0, 0))
body.ladder((AX(-3.9), T[4], WZ0 - 0.06), (AX(-3.9), WHT + 1.1, WZ0 - 0.06), S["white"], side=(1, 0, 0))

# 구명환(주황 고리)·소화전 함·빗물 관
for (c, ax_) in (((AX(3.2), T[2] + 0.62, -7.02), (0, 0, 1)), ((AX(-3.6), T[2] + 0.62, -7.02), (0, 0, 1)), ((AX(4.4), T[1] + 0.62, -7.04), (0, 0, 1)), ((AX(-4.4), T[1] + 0.62, -7.04), (0, 0, 1)),
                 ((AX(5.22), T[3] + 0.62, -1.2), (1, 0, 0)), ((AX(6.62), T[2] + 0.62, 1.45), (1, 0, 0)), ((AX(-6.62), T[2] + 0.62, -4.5), (1, 0, 0)), ((AX(7.57), T[4] + 0.6, 1.3), (1, 0, 0)), ((AX(-7.57), T[4] + 0.6, 1.3), (1, 0, 0))):
    body.torus(c, ax_, 0.3, 0.06, S["orange"], n1=12, n2=5)
    for a_ in (0, 1, 2, 3):
        e1_, e2_ = perp(V(*ax_))
        q = V(*c) + (e1_ * math.cos(a_ * math.pi / 2 + 0.78) + e2_ * math.sin(a_ * math.pi / 2 + 0.78)) * 0.3
        body.torus(q, (e1_ * -math.sin(a_ * math.pi / 2 + 0.78) + e2_ * math.cos(a_ * math.pi / 2 + 0.78)), 0.065, 0.012, S["white"], n1=6, n2=3)
for (c, f) in (((AX(6), T[0] + 1.0, -2.2), "+x"), ((AX(-6), T[0] + 1.0, -2.2), "-x"), ((AX(-4.3), T[1] + 0.9, -6.3), "-z"), ((AX(4.2), T[3] + 0.9, -1.9), "+x"), ((AX(-0.9), T[2] + 0.9, -5.8), "-z")):
    d_, t_ = FACE[f]
    c = V(*c)
    body.box(c - t_ * 0.3 - UP * 0.35, c + t_ * 0.3 + UP * 0.35 + d_ * 0.2, S["red"], skip=(("-" if f[0] == "+" else "+") + f[1],))
for sx in (-1, 1):
    for z in (-6.85, 1.85):
        body.tube((AX(sx * 6.06), T[0] + 0.1, z), (AX(sx * 6.06), T[2] - 0.15, z), 0.045, S["white"], n=5)
    for z in (-5.65, 1.85):
        body.tube((AX(sx * 4.26), T[2] + 0.05, z), (AX(sx * 4.26), T[4] - 0.15, z), 0.045, S["white"], n=5)
# 선미 판: 계류 구멍 둘, 배수관, 가로 보강대
for dx in (-3.6, 3.6):
    body.torus((AX(dx), 6.95, Z0 - 0.03), (0, 0, 1), 0.2, 0.075, S["navy"], n1=14, n2=6, sx=1.6)
    body.box((AX(dx) - 0.3, 6.78, Z0 - 0.045), (AX(dx) + 0.3, 7.12, Z0 - 0.02), S["black"], skip=("+z",))
body.tube((AX(-4.6), 2.2, Z0 + 0.02), (AX(-4.6), 2.2, Z0 - 0.1), 0.11, S["rust"], n=8, caps=True)
hbT = hb_at(Z0, 3.4)
body.box((X0 - hbT + 0.05, 3.3, Z0 - 0.09), (X0 + hbT - 0.05, 3.5, Z0), S["navy"], skip=("+z",), anchor="mid")
# 세로 방충대(안벽 쪽, 두 방현대 사이)
for z in (1.0, 5.2, 9.0, 12.8, 17.0, 22.0, 28.6, 33.8, 38.6, 41.6, 46.0):
    body.box((XE, 0.59, z - 0.07), (XE + 0.085, 2.49, z + 0.07), S["navy"], skip=("-x", "+y", "-y"), ualong="y")

# 구명정(안벽 쪽 보트 갑판) + 대빗
bc = V(AX(5.5), T[2] + 1.62, -2.2)
rings = []
for t in (-1.0, -0.93, -0.75, -0.45, 0.0, 0.45, 0.75, 0.93, 1.0):
    s = max(0.14, (1 - abs(t) ** 2.6) ** 0.5)
    ring = []
    for k in range(14):
        a = 2 * math.pi * k / 14
        cy = math.sin(a)
        ring.append(bc + V(1.02 * s * math.cos(a), (1.12 if cy > 0 else 0.98) * s * cy + (0.06 * (1 - s)), t * 2.75))
    rings.append(ring)
body.loft(rings, S["orange"], vt=[0.5 + 0.4 * math.sin(i) for i in range(9)])
body.poly(rings[0][::-1], S["orange"], (0, 0, -1)); body.poly(rings[-1], S["orange"], (0, 0, 1))
body.box(bc + V(-0.5, 0.95, -2.1), bc + V(0.5, 1.42, -0.9), S["orange"], skip=("-y",))
for sx in (-1, 1):
    win.box(bc + V(sx * 0.505 - 0.004, 1.12, -1.95), bc + V(sx * 0.505 + 0.004, 1.32, -1.05), Strip(GL["dark"], ONE))
body.polytube([bc + V(1.03, 0.15, -2.2), bc + V(1.06, 0.12, 0.0), bc + V(1.03, 0.15, 2.2)], 0.02, S["white"], n=4)
for z in (-4.1, -0.3):
    body.box((AX(4.5), T[2], z - 0.12), (AX(6.5), T[2] + 0.55, z + 0.12), S["grey"], skip=("-y",))
for z in (-4.75, 0.35):
    pts = [(AX(4.48), T[2], z), (AX(4.48), T[2] + 2.3, z), (AX(4.9), T[2] + 3.25, z), (AX(5.9), T[2] + 3.4, z), (AX(6.5), T[2] + 3.1, z)]
    for a, b_ in zip(pts[:-1], pts[1:]):
        body.beam(a, b_, 0.2, 0.26, S["white"], up=(0, 0, 1))
    body.tube((AX(5.5), T[2] + 3.3, z), (AX(5.5), T[2] + 2.72, z + (0.6 if z < -2 else -0.6)), 0.015, S["black"], n=3)
# 구명뗏목 통(반대쪽)
for z in (-3.2, -1.4):
    body.tube((AX(-5.9), T[2] + 0.75, z - 0.6), (AX(-5.9), T[2] + 0.75, z + 0.6), 0.34, S["white"], n=10, caps=True)
    body.box((AX(-6.3), T[2], z - 0.45), (AX(-5.5), T[2] + 0.42, z + 0.45), S["grey"], skip=("-y",))

# 굴뚝(둥근 모서리, 붉은 띠와 흰 별, 배기관)
FZ = -4.6


def fring(ax_, az_, y, rake=0.0):
    out = []
    for k in range(24):
        a = 2 * math.pi * k / 24
        c, s = math.cos(a), math.sin(a)
        x = ax_ * (abs(c) ** 0.6) * (1 if c >= 0 else -1); z = az_ * (abs(s) ** 0.6) * (1 if s >= 0 else -1)
        out.append(V(X0 + x, y + rake * z, FZ + z))
    return out


fr = [fring(1.75, 1.95, T[4]), fring(1.65, 1.85, WHT), fring(1.6, 1.8, 24.15), fring(1.6, 1.8, 25.25), fring(1.55, 1.75, 26.05, 0.14)]
for i, st in enumerate(("black", "black", "red", "black")):
    body.loft([fr[i], fr[i + 1]], S[st], vt=[0, 1])
top_in = [V(p.x + (X0 - p.x) * 0.1, p.y - 0.12, p.z + (FZ - p.z) * 0.1) for p in fr[4]]
body.loft([fr[4], top_in], S["black"], vt=[0.4, 0.6], hint_out=False, center=(X0, 30, FZ))
body.poly(top_in, S["black"], (0, 1, 0))
for (dx, dz, r, h) in ((0, 0.5, 0.26, 0.85), (-0.55, -0.55, 0.2, 0.7), (0.55, -0.55, 0.2, 0.7)):
    body.tube((X0 + dx, 25.8, FZ + dz), (X0 + dx, 26.2 + h, FZ + dz), r, S["black"], n=10, caps=True)
for sx in (-1, 1):
    c = V(X0 + sx * 1.615, 24.7, FZ)
    pts = [c + V(0, math.cos(2 * math.pi * k / 10) * (0.44 if k % 2 == 0 else 0.18), sx * math.sin(2 * math.pi * k / 10) * (0.44 if k % 2 == 0 else 0.18)) for k in range(10)]
    for k in range(10):
        body.tri([c, pts[k], pts[(k + 1) % 10]], S["white"], (sx, 0, 0))
body.ladder((X0 + 0.5, T[4], FZ - 1.99), (X0 + 0.5, 25.9, FZ - 1.84), S["white"], side=(1, 0, 0))
# 굴뚝 옆 통풍통
for dx in (-3.3, 3.0):
    body.tube((AX(dx), T[4], -4.9), (AX(dx), T[4] + 1.1, -4.9), 0.22, S["white"], n=10)
    body.tube((AX(dx), T[4] + 1.1, -4.9), (AX(dx), T[4] + 1.25, -4.9), 0.4, S["white"], n=10, caps=True)

# 돛대(조타실 지붕, z 0.5 — 코드의 Mast 자리)·레이더·안테나
MZ = 0.5; RY = WHT + 0.14


def sq(h, y, cz=MZ):
    return [V(X0 - h, y, cz - h), V(X0 + h, y, cz - h), V(X0 + h, y, cz + h), V(X0 - h, y, cz + h)]


body.loft([sq(0.27, RY), sq(0.2, 24.0), sq(0.11, 28.3)], S["white"], vt=[0, 0.5, 1], smooth=False)
body.poly(sq(0.11, 28.3), S["white"], (0, 1, 0))
body.beam((X0 - 2.2, 26.9, MZ), (X0 + 2.2, 26.9, MZ), 0.12, 0.12, S["white"])
body.beam((X0 - 1.2, 25.0, MZ), (X0 + 1.2, 25.0, MZ), 0.09, 0.09, S["white"])
for sx in (-1, 1):
    body.tube((X0 + sx * 2.1, 26.9, MZ), (X0, 28.0, MZ), 0.012, S["black"], n=3)
    body.tube((X0 + sx * 2.15, 26.85, MZ), (X0 + sx * 4.6, RY + 1.0, -2.85), 0.008, S["black"], n=3)       # 깃발줄
    for (z, yy_) in ((-2.85, RY), (2.75, RY)):
        body.tube((X0 + sx * 0.1, 27.2, MZ), (X0 + sx * 4.6, yy_, z), 0.012, S["black"], n=3)                # 버팀줄
# 레이더 발판 두 개
body.box((X0 - 0.85, 23.38, MZ + 0.1), (X0 + 0.85, 23.45, MZ + 1.6), S["grey"])
body.rail([(X0 - 0.82, 23.45, MZ + 0.2), (X0 - 0.82, 23.45, MZ + 1.57), (X0 + 0.82, 23.45, MZ + 1.57), (X0 + 0.82, 23.45, MZ + 0.2)], R, h=0.9, rails=(0.9, 0.45), spacing=1.4)
for sx in (-1, 1):
    body.tube((X0 + sx * 0.7, 23.38, MZ + 1.5), (X0 + sx * 0.15, 22.2, MZ + 0.2), 0.035, S["white"], n=4)
body.box((X0 - 0.17, 23.45, MZ + 0.7), (X0 + 0.17, 23.85, MZ + 1.05), S["white"])
body.beam((X0 - 1.1, 23.97, MZ + 0.62), (X0 + 1.1, 23.97, MZ + 1.12), 0.16, 0.2, S["white"])
body.box((X0 - 0.5, 25.28, MZ - 1.0), (X0 + 0.5, 25.34, MZ - 0.1), S["grey"])
body.box((X0 - 0.12, 25.34, MZ - 0.7), (X0 + 0.12, 25.62, MZ - 0.45), S["white"])
body.beam((X0 - 0.5, 25.72, MZ - 0.9), (X0 + 0.7, 25.72, MZ - 0.3), 0.12, 0.15, S["white"])
# 돛대등·정박등, 선미등, 앞 돛대등
NW = Strip("Ship_NavWhite", ONE)
nav.tube((X0, 28.3, MZ), (X0, 28.62, MZ), 0.16, NW, n=10, caps=True)
nav.tube((X0, 27.2, MZ + 0.2), (X0, 27.42, MZ + 0.2), 0.11, NW, n=8, caps=True)
body.box((X0 - 0.12, 27.12, MZ + 0.1), (X0 + 0.12, 27.2, MZ + 0.42), S["white"])
body.box((X0 - 0.15, DECK + 2.85, -7.2), (X0 + 0.15, DECK + 2.9, -7.0), S["white"])
nav.tube((X0, DECK + 2.9, -7.12), (X0, DECK + 3.12, -7.12), 0.1, NW, n=8, caps=True)
# 채찍 안테나·위성 통신 돔·탐조등·나침반
for (dx, dz, top) in ((-3.9, -2.3, 26.6), (3.9, -2.3, 27.4), (1.6, -2.5, 25.2)):
    body.tube((AX(dx), RY, dz), (AX(dx), top, dz), 0.022, S["white"], n=4, r1=0.008)
for (dx, dz, r) in ((-2.9, -1.3, 0.6), (2.9, -1.5, 0.36)):
    body.tube((AX(dx), RY, dz), (AX(dx), RY + 0.7 + r * 0.4, dz), 0.12, S["white"], n=8)
    body.sphere((AX(dx), RY + 0.7 + r, dz), r, S["white"], n1=12, n2=6)
body.tube((X0, RY, 1.9), (X0, RY + 1.15, 1.9), 0.17, S["white"], n=10, caps=True)
body.tube((AX(2.6), RY, 2.2), (AX(2.6), RY + 0.6, 2.2), 0.04, S["white"], n=5)
body.tube((AX(2.6), RY + 0.72, 2.0), (AX(2.6), RY + 0.72, 2.42), 0.19, S["grey"], n=10, caps=True)
b = lamps.add([V(AX(2.6) + 0.15 * math.cos(2 * math.pi * k / 10), RY + 0.72 + 0.15 * math.sin(2 * math.pi * k / 10), 2.425) for k in range(10)])
lamps.face(list(range(b, b + 10)), [(0.5, 0.5)] * 10, "Ship_Lamp", False, (0, 0, 1))
body.tube((AX(-1.2), RY, 2.3), (AX(-1.2), RY + 0.5, 2.3), 0.03, S["white"], n=4)
body.tube((AX(-1.2), RY + 0.5, 2.1), (AX(-1.2), RY + 0.5, 2.9), 0.07, S["red"], n=8, r1=0.16, caps=True)   # 기적

# 선수루: 양묘기·계선주·앞 돛대·깃대
for sx in (-1, 1):
    body.box((AX(sx * 1.7 - 0.9), FDECK, 53.2), (AX(sx * 1.7 + 0.9), FDECK + 0.3, 55.0), S["grey"], skip=("-y",))
    body.tube((AX(sx * 1.2), FDECK + 0.85, 54.1), (AX(sx * 2.4), FDECK + 0.85, 54.1), 0.5, S["grey"], n=12, caps=True)
    body.tube((AX(sx * 0.75), FDECK + 0.85, 54.1), (AX(sx * 1.15), FDECK + 0.85, 54.1), 0.62, S["rust"], n=12, caps=True)
    body.polytube([(AX(sx * 0.95), FDECK + 1.45, 54.2), (AX(sx * 1.1), FDECK + 1.0, 55.6), (AX(sx * 1.5), FDECK + 0.25, 57.0), (AX(sx * 1.7), FDECK - 0.1, 57.6)], 0.07, S["rust"], n=5)
    body.torus((AX(sx * 1.7), FDECK + 0.03, 57.6), (0, 1, 0), 0.22, 0.06, S["navy"], n1=10, n2=4)
    for z in (51.2, 58.3):
        xq = AX(sx * (5.2 if z < 55 else 2.4))
        body.box((xq - 0.25, FDECK, z - 0.5), (xq + 0.25, FDECK + 0.08, z + 0.5), S["grey"], skip=("-y",))
        for dz in (-0.3, 0.3):
            body.tube((xq, FDECK + 0.08, z + dz), (xq, FDECK + 0.62, z + dz), 0.14, S["grey"], n=8)
            body.tube((xq, FDECK + 0.62, z + dz), (xq, FDECK + 0.68, z + dz), 0.19, S["yellow"], n=8, caps=True)
body.tube((X0 - 0.75, FDECK + 0.85, 54.1), (X0 + 0.75, FDECK + 0.85, 54.1), 0.12, S["grey"], n=6)
body.tube((X0, FDECK, 52.2), (X0, 17.6, 52.2), 0.15, S["white"], n=8, r1=0.07, caps=True)
body.beam((X0 - 0.9, 15.6, 52.2), (X0 + 0.9, 15.6, 52.2), 0.07, 0.07, S["white"])
body.ladder((X0, FDECK, 52.2 - 0.2), (X0, 15.4, 52.2 - 0.14), S["white"], width=0.36, side=(1, 0, 0))
nav.tube((X0, 17.6, 52.2), (X0, 17.85, 52.2), 0.11, NW, n=8, caps=True)
for sx in (-1, 1):
    body.tube((X0, 15.5, 52.2), (AX(sx * 6.0), FBULW, 50.6), 0.012, S["black"], n=3)
body.tube((X0, FBULW, 62.4), (X0, FBULW + 2.4, 62.55), 0.03, S["white"], n=5, r1=0.015)
body.tube((X0, BULW, -7.85), (X0, BULW + 2.8, -8.0), 0.03, S["white"], n=5, r1=0.015)                       # 선미 깃대


# ============================================================ 갑판 컨테이너(코드와 같은 줄·높이: System.Random(23) 재현)
class NetRandom:
    MBIG = 2147483647

    def __init__(self, seed):
        mj = 161803398 - abs(seed)
        sa = [0] * 56; sa[55] = mj; mk = 1
        for i in range(1, 55):
            ii = (21 * i) % 55
            sa[ii] = mk
            mk = mj - mk
            if mk < 0: mk += self.MBIG
            mj = sa[ii]
        for _ in range(4):
            for i in range(1, 56):
                sa[i] -= sa[1 + (i + 30) % 55]
                if sa[i] < 0: sa[i] += self.MBIG
        self.sa = sa; self.inext = 0; self.inextp = 21

    def sample(self):
        self.inext = self.inext + 1 if self.inext + 1 < 56 else 1
        self.inextp = self.inextp + 1 if self.inextp + 1 < 56 else 1
        r = self.sa[self.inext] - self.sa[self.inextp]
        if r == self.MBIG: r -= 1
        if r < 0: r += self.MBIG
        self.sa[self.inext] = r
        return r * (1.0 / self.MBIG)

    def next(self, n):
        return int(self.sample() * n)


nr = NetRandom(23)
for _ in range(44): nr.sample()          # 창 불빛 뽑기(4줄 × 11개)만큼 건너뛴다
bays = []
zb = Z0 + 15.5
while zb < Z1 - 4:
    hn = 1 + nr.next(3); hi_ = 2 + nr.next(3)
    bays.append((zb, hn, hi_)); zb += 6.5
CL, CW, CH = 6.06, 2.44, 2.59
cols_x = [X0 - 1.5 - 5.3 + 0.105 + CW / 2 + k * 2.65 for k in range(4)] + [XE - 1.55]
heights = []
for (zb, hn, hi_) in bays:
    hs = [max(1, hi_ - (1 if rnd.random() < 0.35 else 0)) for _ in range(4)] + [hn]
    heights.append(hs)


def cquad(c, n, w, h, uv, mb=cont):
    """n 쪽에서 볼 때 글자가 바로 읽히도록 붙이는 네모."""
    nb = U2B(n); rb = Vector((0, 0, 1)).cross(nb) * (-1.0 if MIRROR else 1.0)
    r = B2U(rb); c = V(*c)
    u0, v0, u1, v1 = uv
    b = mb.add([c - r * (w / 2) - UP * (h / 2), c + r * (w / 2) - UP * (h / 2), c + r * (w / 2) + UP * (h / 2), c - r * (w / 2) + UP * (h / 2)])
    mb.face([b, b + 1, b + 2, b + 3], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], CONT, False, n)


A = PL.ATLAS; SH = PL.CONT_SIDE_H
cont_info = []
for bi, (zb, hn, hi_) in enumerate(bays):
    for ci, cx in enumerate(cols_x):
        for k in range(heights[bi][ci]):
            col_i = rnd.randrange(6)
            y0 = DECK + 0.05 + k * 2.6; yc = y0 + CH / 2
            v1 = 1 - (col_i * SH + 1.0) / A; v0 = 1 - ((col_i + 1) * SH - 1.0) / A
            side_uv = (0.001, v0, 0.999, v1)
            left_h = heights[bi][ci - 1] if ci > 0 else 0
            right_h = heights[bi][ci + 1] if ci < 4 else 0
            if k >= left_h: cquad((cx - CW / 2, yc, zb), (-1, 0, 0), CL, CH, side_uv)
            if k >= right_h: cquad((cx + CW / 2, yc, zb), (1, 0, 0), CL, CH, side_uv)
            door_n = 1 if (bi + ci + k) % 2 == 0 else -1
            du0 = (col_i * PL.CONT_DOOR_W + 1.0) / A; du1 = ((col_i + 1) * PL.CONT_DOOR_W - 1.0) / A
            cquad((cx, yc, zb + door_n * CL / 2), (0, 0, door_n), CW, CH, (du0, 1 - (A - 1.0) / A, du1, 1 - (6 * SH + 1.0) / A))
            cquad((cx, yc, zb - door_n * CL / 2), (0, 0, -door_n), CW, CH, (0.52, v0, 0.76, v1))
            if k == heights[bi][ci] - 1:
                b = cont.add([(cx - CW / 2, y0 + CH, zb - CL / 2), (cx - CW / 2, y0 + CH, zb + CL / 2), (cx + CW / 2, y0 + CH, zb + CL / 2), (cx + CW / 2, y0 + CH, zb - CL / 2)])
                cont.face([b, b + 1, b + 2, b + 3], [(0.52, v0), (0.76, v0), (0.76, v1), (0.52, v1)], CONT, False, (0, 1, 0))
            if k == 0:
                body.box((cx - CW / 2 + 0.05, DECK, zb - CL / 2 + 0.05), (cx + CW / 2 - 0.05, DECK + 0.05, zb + CL / 2 - 0.05), S["grey"], skip=("+y", "-y"))
    cont_info.append((round(zb, 2), heights[bi]))


# ============================================================ 재질·객체·내보내기
mats = {
    "Ship_Hull": tex_material("Ship_Hull", TEXDIR, "Ship_Hull"),
    "Ship_Trim": tex_material("Ship_Trim", TEXDIR, "Ship_Trim"),
    "Ship_Container": tex_material("Ship_Container", TEXDIR, "Ship_Container"),
    "Ship_WindowLit": flat_material("Ship_WindowLit", (1.0, 0.8, 0.52), emission=4.0),
    "Ship_WindowDark": flat_material("Ship_WindowDark", (0.02, 0.025, 0.03), rough=0.15),
    "Ship_BridgeGlass": flat_material("Ship_BridgeGlass", (0.3, 0.6, 0.55), emission=0.8, rough=0.1),
    "Ship_Lamp": flat_material("Ship_Lamp", (0.86, 0.93, 1.0), emission=30.0),
    "Ship_NavWhite": flat_material("Ship_NavWhite", (1.0, 0.97, 0.9), emission=20.0),
    "Ship_NavRed": flat_material("Ship_NavRed", (1.0, 0.08, 0.05), emission=20.0),
    "Ship_NavGreen": flat_material("Ship_NavGreen", (0.1, 1.0, 0.35), emission=20.0),
}
obs = [m.build(mats) for m in (body, win, lamps, nav, cont, moor)]
rep, tot = report(obs)
print("[ship] containers(z, 높이: 안쪽 4줄 + 안벽 쪽 1줄):", cont_info)
for r in rep: print("[ship]", r)
print("[ship] 삼각형 합계", tot)
export_fbx(OUT_FBX, obs)
bpy.ops.file.pack_all() if False else None
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
print("[ship] 끝", OUT_FBX)
