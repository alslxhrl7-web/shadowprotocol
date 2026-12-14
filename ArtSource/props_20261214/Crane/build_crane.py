# 부두 컨테이너 크레인(STS 갠트리) "QC-07" (Blender 5.2)
#   blender -b --factory-startup --python build_crane.py -- <Textures/Crane 폴더> <Crane.fbx> <Crane.blend>
# 좌표는 장면 코드 ShadowProtocolScenePier.cs PierCrane 과 같은 유니티 좌표(그룹 Pier/Crane 원점 = 세계 원점).
#   바다 쪽 다리 x -58.8, 육지 쪽 다리 x -44, 다리 z 26 / 41, 꼭대기 틀 y 34, 문형 보 y 13, 붐 y 36(x -86 ~ -36), A틀 꼭대기 (-55.8, 51, 33.5)
import bpy, sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "PierCommon"))
import pier_layout as PL
from meshlib import *

args = sys.argv[sys.argv.index("--") + 1:]
TEXDIR, OUT_FBX, OUT_BLEND = args[0], args[1], args[2]
bpy.ops.wm.read_factory_settings(use_empty=True)

QUAYX = -60.0
XS, XL, ZA, ZB, ZM, TOP, MID, BOOMY = QUAYX + 1.2, -44.0, 26.0, 41.0, 33.5, 34.0, 13.0, 36.0
BX0, BX1 = -86.0, -36.0
APEX = V(XS + 3.0, 51.0, ZM)
TX = -68.6 + 1.5
SPREADY = 24.4
HINGE = -60.3
UP = V(0, 1, 0)
rnd = random.Random(7)

C = load_strips("Crane_Trim", PL.strips(PL.CRANE_TRIM))
ONE = dict(v_lo=0, v_hi=1, ulen=1, vlen=1)
body = MB("Crane_Body", 11); warn = MB("WarnLights", 12); cabw = MB("CabWindows", 13); flood = MB("FloodLights", 14); rails = MB("Rails", 15)
WARN = Strip("Crane_WarnLight", ONE); FLOOD = "Crane_Flood"; GLASS = "Crane_CabGlass"
Y = C["yellow"]; W = C["white"]; D = C["dark"]


def lens(mb, pts, mat, hint):
    b = mb.add(pts)
    mb.face(list(range(b, b + len(pts))), [(0, 0), (1, 0), (1, 1), (0, 1)] if len(pts) == 4 else [(0.5, 0.5)] * len(pts), mat, False, hint)


# ============================================================ 레일과 끝 막이
for x in (XS, XL):
    rails.box((x - 0.16, 0.0, 21.6), (x + 0.16, 0.025, 46.4), D, skip=("-y",))
    rails.box((x - 0.04, 0.025, 21.6), (x + 0.04, 0.13, 46.4), D, skip=("-y",))
    for z, s in ((21.6, 1), (46.4, -1)):
        rails.box((x - 0.3, 0.0, z - 0.25), (x + 0.3, 0.75, z + 0.25), C["hazard"], skip=("-y",))
        rails.tube((x, 0.5, z + s * 0.25), (x, 0.5, z + s * 0.42), 0.13, D, n=10, caps=True)

# ============================================================ 대차(바퀴 8개씩)
for x in (XS, XL):
    for zc in (ZA, ZB):
        for dz in (-1.8, -1.3, -0.8, -0.3, 0.3, 0.8, 1.3, 1.8):
            body.tube((x - 0.08, 0.35, zc + dz), (x + 0.08, 0.35, zc + dz), 0.22, D, n=12, caps=True)
            body.tube((x + 0.08, 0.35, zc + dz), (x + 0.1, 0.35, zc + dz), 0.255, D, n=12, caps=True)
        for dz in (-1.55, -0.55, 0.55, 1.55):          # 바퀴 2개짜리 작은 대차
            body.box((x - 0.24, 0.3, zc + dz - 0.47), (x + 0.24, 0.7, zc + dz + 0.47), C["col"], skip=("-y",))
            body.tube((x - 0.27, 0.62, zc + dz), (x + 0.27, 0.62, zc + dz), 0.07, D, n=8, caps=True)
        for dz in (-1.05, 1.05):                       # 가운데 균형 보
            body.box((x - 0.3, 0.7, zc + dz - 0.85), (x + 0.3, 0.93, zc + dz + 0.85), C["col"])
            body.tube((x - 0.34, 0.86, zc + dz), (x + 0.34, 0.86, zc + dz), 0.09, D, n=8, caps=True)
        body.box((x - 0.36, 0.9, zc - 1.5), (x + 0.36, 1.12, zc + 1.5), C["col"])
        body.tube((x - 0.42, 1.02, zc), (x + 0.42, 1.02, zc), 0.12, D, n=10, caps=True)
        for s in (-1, 1):                              # 끝 가림판(빗금)·완충기
            body.box((x - 0.32, 0.12, zc + s * 2.06), (x + 0.32, 0.72, zc + s * 2.12), C["hazard"])
            body.box((x - 0.2, 0.55, zc + s * 1.95), (x + 0.2, 0.7, zc + s * 2.06), C["col"])
            body.tube((x, 0.45, zc + s * 2.12), (x, 0.45, zc + s * 2.3), 0.11, D, n=10, caps=True)
        body.box((x - 0.14, 0.1, zc - 0.12), (x + 0.14, 0.9, zc + 0.12), D)     # 레일 물림쇠

def gusset(corner, hdir, naxis, a=2.5):
    """문형 보 아래 모서리의 삼각 보강판(판 두 장 + 빗변 덮개)."""
    c0 = V(*corner); hd = V(*hdir); na = V(*naxis)
    for off in (-0.3, 0.3):
        c = c0 + na * off
        pts = [c - UP * a, c, c + hd * a]
        body.poly(pts, C["white"], na, uaxis=hd); body.poly(pts, C["white"], -na, uaxis=hd)
    body.beam(c0 - UP * a - hd * 0.02, c0 + hd * a + UP * 0.02, 0.66, 0.05, C["white"], up=na)


# ============================================================ 아래 보·다리·문형 보·꼭대기 틀
for x in (XS, XL):
    body.box((x - 0.5, 1.1, ZA - 0.65), (x + 0.5, 2.1, ZB + 0.65), C["beam"], fit=True, uo=0.0)
    for z, s in ((ZA - 0.65, -1), (ZB + 0.65, 1)):
        body.box((x - 0.52, 1.08, z - 0.02 if s < 0 else z - 0.0), (x + 0.52, 2.12, z + 0.0 if s < 0 else z + 0.02), C["hazard"], fit=True)
    for z in (ZA, ZB):
        body.box((x - 0.65, 2.1, z - 0.65), (x + 0.65, TOP - 0.8, z + 0.65), C["col"], skip=("+y", "-y"), ualong="y", fit=True)
        body.box((x - 0.72, MID - 0.75, z - 0.72), (x + 0.72, MID + 0.75, z + 0.72), C["white"], anchor="mid")     # 문형 보 이음 보강
    body.box((x - 0.5, MID - 0.65, ZA + 0.65), (x + 0.5, MID + 0.65, ZB - 0.65), C["beam"], skip=("+z", "-z"), fit=True)
    body.box((x - 0.6, TOP - 0.8, ZA - 0.65), (x + 0.6, TOP + 0.8, ZB + 0.65), C["beam"], fit=True)
    # 다리 사이 가로 버팀(높이 23.5) + 육지 쪽은 K 버팀
    body.tube((x, 23.5, ZA + 0.65), (x, 23.5, ZB - 0.65), 0.24, C["col"], n=8)
for z in (ZA, ZB):
    body.box((XS + 0.65, MID - 0.65, z - 0.5), (XL - 0.65, MID + 0.65, z + 0.5), C["beam"], skip=("+x", "-x"), fit=True)
    body.box((XS - 0.65, TOP - 0.8, z - 0.6), (XL + 0.65, TOP + 0.8, z + 0.6), C["beam"], fit=True)
    body.tube((XS + 0.3, MID + 0.75, z), (XL - 0.3, TOP - 0.9, z), 0.29, C["col"], n=8)                              # 위쪽 대각 버팀(코드의 Brace)
    body.tube((XS + 0.3, TOP - 0.9, z), ((XS + XL) / 2, (MID + TOP) / 2 + 0.3, z), 0.2, C["col"], n=8)
    # 문형 보 아래 모서리 보강(삼각 받침)
    for (xa, s) in ((XS, 1), (XL, -1)):
        gusset((xa + s * 0.65, MID - 0.65, z), (s, 0, 0), (0, 0, 1))
for x in (XS, XL):
    for (za, s) in ((ZA, 1), (ZB, -1)):
        gusset((x, MID - 0.65, za + s * 0.65), (0, 0, s), (1, 0, 0))
body.tube((XL, MID + 0.7, ZA + 0.3), (XL, 23.5, ZM), 0.18, C["col"], n=6)
body.tube((XL, MID + 0.7, ZB - 0.3), (XL, 23.5, ZM), 0.18, C["col"], n=6)
body.tube((XL, TOP - 0.85, ZA + 0.3), (XL, 23.5, ZM), 0.18, C["col"], n=6)
body.tube((XL, TOP - 0.85, ZB - 0.3), (XL, 23.5, ZM), 0.18, C["col"], n=6)

# ============================================================ 뒤 거더(육지 쪽) + 트러스 붐(바다 쪽)
GZ = (ZM - 3.0, ZM + 3.0)
for z in GZ:
    body.box((HINGE + 0.12, BOOMY - 1.1, z - 0.65), (BX1, BOOMY + 1.1, z + 0.65), C["beam"], fit=True, uo=0.1)
    body.box((BX0, BOOMY - 1.1, z - 0.4), (HINGE - 0.08, BOOMY + 0.0, z + 0.4), C["beam"], anchor="top", uo=0.3)
    body.box((BX0 - 0.02, BOOMY - 1.12, z - 0.42), (BX0 + 3.1, BOOMY + 0.02, z + 0.42), C["red"], anchor="mid")     # 붐 끝 빨간 띠
    body.box((BX0 + 6.2, BOOMY - 1.12, z - 0.42), (BX0 + 9.3, BOOMY + 0.02, z + 0.42), C["red"], anchor="mid")
    # 트롤리 레일
    s = 1 if z < ZM else -1
    body.box((BX0 + 0.3, BOOMY - 1.22, z + s * 0.55), (BX1 - 1.0, BOOMY - 1.1, z + s * 0.75), D, skip=("+y",))
    # 경첩(힌지)
    for dzz in (-0.75, 0.67):
        body.box((HINGE - 0.75, BOOMY - 1.35, z + dzz), (HINGE + 0.75, BOOMY + 0.45, z + dzz + 0.08), D)
    body.tube((HINGE, BOOMY - 0.2, z - 0.85), (HINGE, BOOMY - 0.2, z + 0.85), 0.2, D, n=10, caps=True)
x = BX0 + 1.0
while x <= BX1 + 0.01:      # 가로 띠(코드의 BoomTie 간격)
    if x > HINGE: body.box((x - 0.25, BOOMY + 0.55, GZ[0] + 0.65), (x + 0.25, BOOMY + 1.05, GZ[1] - 0.65), C["white"], skip=("+z", "-z"))
    else: body.box((x - 0.2, BOOMY - 0.5, GZ[0] + 0.4), (x + 0.2, BOOMY - 0.1, GZ[1] - 0.4), C["white"], skip=("+z", "-z"))
    x += 6.0
body.box((BX0 - 0.35, BOOMY - 1.1, GZ[0] - 0.6), (BX0 + 0.05, BOOMY + 0.25, GZ[1] + 0.6), C["red"])
body.box((BX1 - 0.05, BOOMY - 1.1, GZ[0] + 0.65), (BX1 + 0.35, BOOMY + 1.1, GZ[1] - 0.65), C["white"])
# 트러스: 윗현재(관) + 수직·대각 + 윗면 가새
NP = 8
xn = [HINGE - 0.4 + (BX0 + 0.5 - (HINGE - 0.4)) * k / NP for k in range(NP + 1)]
ytop = lambda x: 39.6 + (37.2 - 39.6) * (HINGE - 0.4 - x) / (HINGE - 0.4 - (BX0 + 0.5))
for z in GZ:
    body.tube((xn[0], ytop(xn[0]), z), (xn[-1], ytop(xn[-1]), z), 0.2, C["col"], n=8, caps=True)
    for k, xk in enumerate(xn):
        body.tube((xk, BOOMY, z), (xk, ytop(xk), z), 0.11, W, n=6)
        if k < NP:
            if k % 2 == 0: body.tube((xk, BOOMY, z), (xn[k + 1], ytop(xn[k + 1]), z), 0.12, W, n=6)
            else: body.tube((xk, ytop(xk), z), (xn[k + 1], BOOMY, z), 0.12, W, n=6)
    # 힌지 위 버팀(윗현재 뿌리 → 꼭대기 틀)
    body.tube((xn[0], ytop(xn[0]), z), (XS + 0.2, TOP + 0.8, z), 0.16, W, n=6)
for k, xk in enumerate(xn):
    body.tube((xk, ytop(xk), GZ[0]), (xk, ytop(xk), GZ[1]), 0.1, W, n=6)
    if k < NP:
        a, b_ = (GZ[0], GZ[1]) if k % 2 == 0 else (GZ[1], GZ[0])
        body.tube((xk, ytop(xk), a), (xn[k + 1], ytop(xn[k + 1]), b_), 0.07, W, n=5)

# 붐 옆 통로(남쪽, 격자 발판 + 난간) — 붐 끝에서 기계실 앞까지
WZ0, WZ1 = GZ[0] - 0.65 - 0.95, GZ[0] - 0.65 - 0.1
WY = BOOMY - 1.0
segs = [(BX0 + 0.6, HINGE - 0.1, GZ[0] - 0.4 - 0.95, GZ[0] - 0.4 - 0.1), (HINGE - 0.1, BX1 - 0.3, WZ0, WZ1)]
for (xa, xb, za, zb) in segs:
    body.box((xa, WY - 0.05, za), (xb, WY, zb), C["grating"], fit=True, uo=xa / 12)
    body.rail([(xa, WY, za + 0.03), (xb, WY, za + 0.03)], Y, h=1.1, rails=(1.1, 0.55), spacing=1.6)
    x = xa + 0.4
    while x < xb:
        body.tube((x, WY - 0.03, za + 0.05), (x, WY - 0.75, zb + 0.1), 0.035, W, n=4)
        x += 3.1
body.box((HINGE - 0.4, WY - 0.05, WZ0), (HINGE + 0.3, WY, segs[0][3]), C["grating"], fit=True)
# 붐 끝 가로 통로
body.box((BX0 + 0.1, WY - 0.05, GZ[0] - 0.4), (BX0 + 0.9, WY, GZ[1] + 0.4), C["grating"], fit=True)
body.rail([(BX0 + 0.13, WY, GZ[0] - 1.3), (BX0 + 0.13, WY, GZ[1] + 0.4)], Y, h=1.1, spacing=1.6)

# 전선 걸이(북쪽 거더 아래 늘어진 전선 고리)
fy = BOOMY - 1.3; fz = GZ[1] + 0.95
body.beam((BX0 + 2, fy, fz), (BX1 - 2, fy, fz), 0.08, 0.1, D)
x = HINGE - 1.0
while x < BX1 - 3:
    body.tube((x, fy, fz), (x, BOOMY - 0.9, GZ[1] + 0.65), 0.03, D, n=4)
    x += 6.0
x = TX + 3.0; step = 1.5
while x < XL - 4:
    body.polytube([(x, fy - 0.05, fz), (x + step * 0.2, fy - 0.75, fz), (x + step * 0.5, fy - 1.0, fz), (x + step * 0.8, fy - 0.75, fz), (x + step, fy - 0.05, fz)], 0.028, D, n=4)
    body.box((x - 0.06, fy - 0.12, fz - 0.08), (x + 0.06, fy - 0.02, fz + 0.08), D)
    x += step

# 투광등(거더 아래, 양쪽 6개씩)
x = BX0 + 6.0
while x <= BX1 - 4.0 + 0.01:
    for z in GZ:
        s = 1 if z < ZM else -1
        zc = z - s * 0.2
        body.box((x - 0.6, BOOMY - 1.26, zc - 0.25), (x + 0.6, BOOMY - 1.1, zc + 0.25), D, skip=("-y",))
        lens(flood, [(x - 0.57, BOOMY - 1.265, zc - 0.22), (x + 0.57, BOOMY - 1.265, zc - 0.22), (x + 0.57, BOOMY - 1.265, zc + 0.22), (x - 0.57, BOOMY - 1.265, zc + 0.22)], FLOOD, (0, -1, 0))
    x += 8.0

# ============================================================ A틀·당김 막대·꼭대기
for z in GZ:
    body.beam((XS, TOP + 0.8, z), APEX + V(0, -0.3, (z - ZM) * 0.12), 0.9, 0.9, C["col"], up=(0, 0, 1), caps=False)
    body.beam((XS + 11.0, TOP + 0.8, z), APEX + V(0.3, -0.5, (z - ZM) * 0.12), 0.7, 0.7, C["col"], up=(0, 0, 1), caps=False)
    for (p, r, nj) in ((V(BX0 + 1.0, ytop(BX0 + 1.0) + 0.1, z), 0.13, 2), (V(xn[4], ytop(xn[4]) + 0.1, z), 0.11, 1), (V(BX1 - 0.5, BOOMY + 1.1, z), 0.13, 1)):
        a = APEX + V(0, 0.2, (z - ZM) * 0.1)
        body.tube(a, p, r, W, n=6)
        for j in range(1, nj + 1):          # 접히는 이음 마디
            q = a + (p - a) * (j / (nj + 1))
            dr = (p - a).normalized()
            body.beam(q - dr * 0.45, q + dr * 0.45, 0.16, 0.5, D, up=(0, 0, 1))
        dr = (p - a).normalized()
        body.beam(p - dr * 0.5, p + dr * 0.15, 0.2, 0.55, D, up=(0, 0, 1))
        body.box(p + V(-0.3, -0.9, -0.12), p + V(0.3, 0.0, 0.12), C["white"]) if p.x < HINGE else None
# A틀 가로 띠·꼭대기 머리·도르래·발판
fmid = lambda t, z: V(XS, TOP + 0.8, z) + (APEX + V(0, -0.3, (z - ZM) * 0.12) - V(XS, TOP + 0.8, z)) * t
bmid = lambda t, z: V(XS + 11.0, TOP + 0.8, z) + (APEX + V(0.3, -0.5, (z - ZM) * 0.12) - V(XS + 11.0, TOP + 0.8, z)) * t
for t in (0.33, 0.62):
    body.beam(fmid(t, GZ[0]), fmid(t, GZ[1]), 0.5, 0.5, W)
    body.beam(bmid(t, GZ[0]), bmid(t, GZ[1]), 0.4, 0.4, W)
    body.tube(fmid(t, GZ[0]), bmid(t, GZ[0]), 0.14, W, n=6)
    body.tube(fmid(t, GZ[1]), bmid(t, GZ[1]), 0.14, W, n=6)
body.tube(fmid(0.33, GZ[0]), bmid(0.62, GZ[0]), 0.1, W, n=5)
body.tube(fmid(0.33, GZ[1]), bmid(0.62, GZ[1]), 0.1, W, n=5)
body.box(APEX + V(-0.8, -0.9, -1.0), APEX + V(0.9, 0.35, 1.0), C["red"], anchor="mid")
for dz in (-0.6, 0.6):
    body.tube(APEX + V(0.05, 0.35, dz - 0.09), APEX + V(0.05, 0.35, dz + 0.09), 0.62, D, n=14, caps=True)
body.box(APEX + V(-1.4, 0.3, -1.5), APEX + V(1.5, 0.36, 1.5), C["grating"], fit=True)
body.rail([APEX + V(-1.37, 0.36, -1.47), APEX + V(1.47, 0.36, -1.47), APEX + V(1.47, 0.36, 1.47), APEX + V(-1.37, 0.36, 1.47)], Y, h=1.05, spacing=1.5, closed=True)
body.ladder(bmid(0.02, GZ[0]) + V(0.2, 0.45, 0.0), bmid(0.97, GZ[0]) + V(0.2, 0.45, 0.0), Y, width=0.45, side=(0, 0, 1), step=0.32)
# 항공 장애등(코드의 AviationLight 세 자리)
for p in (APEX + V(0, 0.8, 0), V(BX0, BOOMY + 1.6, ZM), V(BX1, BOOMY + 1.6, ZM)):
    body.tube(p + V(0, -0.45, 0), p + V(0, -0.2, 0), 0.07, W, n=6)
    body.tube(p + V(0, -0.22, 0), p + V(0, -0.14, 0), 0.3, D, n=10, caps=True)
    warn.tube(p + V(0, -0.14, 0), p + V(0, 0.28, 0), 0.24, WARN, n=10, r1=0.2, caps=True)
body.tube((BX0 - 0.15, BOOMY + 0.25, ZM), (BX0, BOOMY + 1.2, ZM), 0.06, W, n=6)
body.tube((BX1 + 0.15, BOOMY + 1.1, ZM), (BX1, BOOMY + 1.2, ZM), 0.06, W, n=6)

# ============================================================ 기계실
HX0, HX1, HZ0, HZ1, HY0, HY1 = XL + 1.0 - 4.5, XL + 1.0 + 4.5, ZM - 2.7, ZM + 2.7, BOOMY + 1.1, BOOMY + 5.3
body.box((HX0, HY0, HZ0), (HX1, HY1, HZ1), C["house"], skip=("+y", "-y"), fit=True, uo=0.0)
body.box((HX0 - 0.15, HY1, HZ0 - 0.15), (HX1 + 0.15, HY1 + 0.1, HZ1 + 0.15), C["roof"], face_strips={"-y": W, "+x": W, "-x": W, "+z": W, "-z": W}, fit=False, ualong="x")
body.box((HX0, HY0 - 0.25, HZ0 - 0.6), (HX1, HY0, HZ1 + 0.6), C["white"], skip=("+y",), anchor="mid")
for (z, n) in ((HZ0, (0, 0, -1)), (HZ1, (0, 0, 1))):
    s = n[2]
    body.text("QC-07", ((HX0 + HX1) / 2 - 1.2 * s * 0, HY0 + 0.75, z), n, UP, 1.15, D, align="c", offset=0.02)
    for xa in (HX0 + 0.5, HX1 - 2.1):          # 통풍 덧문
        body.box((xa, HY1 - 1.05, z - 0.03 if s < 0 else z), (xa + 1.6, HY1 - 0.25, z if s < 0 else z + 0.03), D, fit=True)
        for k in range(5):
            yb = HY1 - 1.0 + k * 0.15
            body.box((xa + 0.05, yb, z - 0.07 if s < 0 else z + 0.03), (xa + 1.55, yb + 0.03, z - 0.03 if s < 0 else z + 0.07), W, skip=("-y",))
# 문(바다 쪽 면) + 앞 발판·난간
body.box((HX0 - 0.05, HY0 + 0.05, ZM - 0.5), (HX0, HY0 + 2.1, ZM + 0.5), C["yellow"], skip=("+x",))
body.box((HX0 - 0.08, HY0 + 1.0, ZM + 0.3), (HX0 - 0.05, HY0 + 1.1, ZM + 0.42), D)
body.box((HX0 - 2.6, HY0 - 0.06, HZ0 - 0.6), (HX0, HY0, HZ1 + 0.6), C["grating"], fit=True)
body.rail([(HX0 - 0.03, HY0, HZ0 - 0.57), (HX0 - 2.57, HY0, HZ0 - 0.57), (HX0 - 2.57, HY0, HZ1 + 0.57), (HX0 - 0.03, HY0, HZ1 + 0.57)], Y, h=1.1, spacing=1.5)
body.ladder((HX0 - 1.3, WY, WZ1 - 0.05), (HX0 - 1.3, HY0 + 1.0, HZ0 - 0.66), Y, width=0.5, side=(1, 0, 0))
# 지붕: 난간·환기통·작은 정비 크레인
body.rail([(HX0, HY1 + 0.1, HZ0), (HX1, HY1 + 0.1, HZ0), (HX1, HY1 + 0.1, HZ1), (HX0, HY1 + 0.1, HZ1)], Y, h=1.0, spacing=1.8, closed=True)
for (dx, dz) in ((1.5, -1.2), (4.0, 1.0), (6.8, -0.9)):
    body.box((HX0 + dx, HY1 + 0.1, ZM + dz - 0.45), (HX0 + dx + 0.9, HY1 + 0.75, ZM + dz + 0.45), W, skip=("-y",))
    body.box((HX0 + dx - 0.08, HY1 + 0.75, ZM + dz - 0.53), (HX0 + dx + 0.98, HY1 + 0.82, ZM + dz + 0.53), C["roof"])
body.tube((HX1 - 1.0, HY1 + 0.1, ZM + 1.6), (HX1 - 1.0, HY1 + 2.3, ZM + 1.6), 0.12, Y, n=8)
body.beam((HX1 - 1.2, HY1 + 2.3, ZM + 1.6), (HX1 + 1.6, HY1 + 2.6, ZM + 1.6), 0.16, 0.22, Y)
body.tube((HX1 + 1.5, HY1 + 2.5, ZM + 1.6), (HX1 + 1.5, HY1 + 1.2, ZM + 1.6), 0.015, D, n=3)
body.ladder((HX1 + 0.06, HY0, ZM - 1.5), (HX1 + 0.06, HY1 + 1.0, ZM - 1.5), Y, width=0.5, side=(0, 0, 1))
# 거더 옆 글자
body.text("HAERYEONG PORT", (-50.0, BOOMY - 0.35, GZ[0] - 0.65), (0, 0, -1), UP, 0.75, D, align="c", offset=0.015)
body.text("HAERYEONG PORT", (-50.0, BOOMY - 0.35, GZ[1] + 0.65), (0, 0, 1), UP, 0.75, D, align="c", offset=0.015)
body.text("SWL 40T", (-64.5, BOOMY - 0.82, GZ[0] - 0.4), (0, 0, -1), UP, 0.45, D, align="c", offset=0.015)
body.text("QC-07", (XS - 0.5, 1.3, ZM), (-1, 0, 0), UP, 0.6, D, align="c", offset=0.015)
body.text("QC-07", (XL + 0.5, 1.3, ZM), (1, 0, 0), UP, 0.6, D, align="c", offset=0.015)
body.text("07", (XL, 9.0, ZA - 0.65), (0, 0, -1), UP, 1.0, D, align="c", offset=0.015)
body.text("07", (XS, 9.0, ZA - 0.65), (0, 0, -1), UP, 1.0, D, align="c", offset=0.015)

# ============================================================ 트롤리·운전실·스프레더
TY = BOOMY - 1.6
body.box((TX - 2.0, TY - 0.3, ZM - 2.2), (TX + 2.0, TY + 0.3, ZM + 2.2), Y, anchor="mid")
body.box((TX - 1.2, TY + 0.3, ZM - 1.4), (TX + 1.2, TY + 0.8, ZM + 1.4), D, skip=("-y",))
for sx in (-1, 1):
    for z in GZ:
        s = 1 if z < ZM else -1
        zi = z + s * 0.4
        body.box((TX + sx * 1.6 - 0.22, TY - 0.2, zi + s * 0.02), (TX + sx * 1.6 + 0.22, BOOMY - 0.75, zi + s * 0.28), Y)
        body.tube((TX + sx * 1.6, BOOMY - 0.95, z + s * 0.38), (TX + sx * 1.6, BOOMY - 0.95, z + s * 0.78), 0.22, D, n=10, caps=True)
    for dz in (-1.62, 1.62):
        body.tube((TX + sx * 1.1 - 0.1, TY - 0.5, ZM + dz), (TX + sx * 1.1 + 0.1, TY - 0.5, ZM + dz), 0.36, D, n=12, caps=True)
        body.box((TX + sx * 1.1 - 0.16, TY - 0.6, ZM + dz - 0.1), (TX + sx * 1.1 + 0.16, TY - 0.3, ZM + dz + 0.1), Y)
# 운전실(코드의 Cab 자리: 트롤리에서 육지 쪽 3.2m, 북쪽 2.6m)
CX0, CX1, CY0, CY1, CZ0, CZ1 = TX + 2.1, TX + 4.3, BOOMY - 4.4, BOOMY - 2.2, ZM + 1.5, ZM + 3.7
body.box((CX0, CY0, CZ0), (CX1, CY1, CZ1), W, anchor="mid")
body.box((CX0 - 0.1, CY1, CZ0 - 0.1), (CX1 + 0.1, CY1 + 0.08, CZ1 + 0.1), W)
body.box((CX0 + 0.5, CY1 + 0.08, CZ0 + 0.5), (CX0 + 1.4, CY1 + 0.42, CZ0 + 1.3), C["roof"], skip=("-y",))          # 냉방기
for (xa, za) in ((CX0 + 0.3, CZ0 + 0.3), (CX1 - 0.3, CZ0 + 0.3), (CX0 + 0.3, CZ1 - 0.3), (CX1 - 0.3, CZ1 - 0.3)):
    body.beam((xa, CY1, za), (xa - 0.6, TY - 0.2, za - 1.3 if za > ZM + 2 else za - 0.3), 0.12, 0.12, Y)
# 운전실 창: 어두운 틀 + 유리(바다 쪽 큰 창·아래 기운 창, 남·북 옆창, 바닥창)


def pane(pts, hint, fr=0.05):
    pts = [V(*p) for p in pts]; h = V(*hint).normalized()
    c = sum(pts, V(0, 0, 0)) / 4
    fp = [p + (p - c).normalized() * fr * 1.4 + h * 0.012 for p in pts]
    b = body.add(fp)
    body.face([b, b + 1, b + 2, b + 3], [(0.1, C["dark"].v_lo), (0.2, C["dark"].v_lo), (0.2, C["dark"].v_hi), (0.1, C["dark"].v_hi)], "Crane_Trim", False, hint)
    lens(cabw, [p + h * 0.025 for p in pts], GLASS, hint)


pane([(CX0, CY0 + 0.75, CZ0 + 0.15), (CX0, CY0 + 0.75, CZ1 - 0.15), (CX0, CY1 - 0.2, CZ1 - 0.15), (CX0, CY1 - 0.2, CZ0 + 0.15)], (-1, 0, 0))
pane([(CX0, CY0 + 0.1, CZ0 + 0.15), (CX0, CY0 + 0.1, CZ1 - 0.15), (CX0, CY0 + 0.62, CZ1 - 0.15), (CX0, CY0 + 0.62, CZ0 + 0.15)], (-1, 0, 0))
for (z, n) in ((CZ0, (0, 0, -1)), (CZ1, (0, 0, 1))):
    pane([(CX0 + 0.15, CY0 + 0.75, z), (CX1 - 0.75, CY0 + 0.75, z), (CX1 - 0.75, CY1 - 0.2, z), (CX0 + 0.15, CY1 - 0.2, z)], n)
    pane([(CX0 + 0.15, CY0 + 0.1, z), (CX0 + 1.0, CY0 + 0.1, z), (CX0 + 1.0, CY0 + 0.62, z), (CX0 + 0.15, CY0 + 0.62, z)], n)
pane([(CX0 + 0.12, CY0, CZ0 + 0.3), (CX0 + 1.0, CY0, CZ0 + 0.3), (CX0 + 1.0, CY0, CZ1 - 0.3), (CX0 + 0.12, CY0, CZ1 - 0.3)], (0, -1, 0))
body.box((CX1 - 0.6, CY0 + 0.05, CZ0 - 0.04), (CX1 - 0.1, CY0 + 1.95, CZ0), Y, skip=("+z",))                          # 문
body.box((CX1 - 0.9, CY0 - 0.05, CZ0 - 0.9), (CX1 + 0.1, CY0, CZ0), C["grating"], fit=True)
body.rail([(CX1 - 0.88, CY0, CZ0 - 0.03), (CX1 - 0.88, CY0, CZ0 - 0.87), (CX1 + 0.07, CY0, CZ0 - 0.87), (CX1 + 0.07, CY0, CZ0 - 0.03)], Y, h=1.05, spacing=1.0)
# 감아올림 줄(8가닥)·머리 블록·스프레더
HBY = SPREADY + 0.75
for dx in (-1.1, 1.1):
    for dz in (-1.62, 1.62):
        for o in (-0.09, 0.09):
            body.tube((TX + dx + o, TY - 0.5, ZM + dz), (TX + dx + o, HBY + 0.3, ZM + dz), 0.022, D, n=4)
        body.tube((TX + dx - 0.09, HBY + 0.25, ZM + dz), (TX + dx + 0.09, HBY + 0.25, ZM + dz), 0.3, D, n=12, caps=True)
body.box((TX - 1.35, HBY - 0.3, ZM - 2.0), (TX + 1.35, HBY + 0.1, ZM + 2.0), Y, anchor="mid")
body.box((TX - 0.5, HBY - 0.55, ZM - 0.7), (TX + 0.5, HBY - 0.3, ZM + 0.7), D)
SY0, SY1 = SPREADY - 0.2, SPREADY + 0.2
body.box((TX - 0.95, SY0, ZM - 1.6), (TX + 0.95, SY1 + 0.05, ZM + 1.6), Y, anchor="mid")
for dx in (-0.6, 0.6):
    body.box((TX + dx - 0.16, SY0 + 0.05, ZM - 3.03), (TX + dx + 0.16, SY1 - 0.05, ZM + 3.03), Y, anchor="mid", skip=("+z", "-z"))
for s in (-1, 1):
    zc = ZM + s * 3.03
    body.box((TX - 1.3, SY0, zc - 0.14), (TX + 1.3, SY1, zc + 0.14), C["hazard"], fit=True)
    for sx in (-1, 1):
        cx = TX + sx * 1.13
        body.box((cx - 0.13, SY0 - 0.14, zc - 0.13), (cx + 0.13, SY0, zc + 0.13), D, skip=("+y",))
        body.beam((cx + sx * 0.15, SY1 - 0.05, zc + s * 0.1), (cx + sx * 0.3, SY0 - 0.55, zc + s * 0.28), 0.22, 0.06, C["hazard"], up=(sx, 0, 0))

# 줄: 기계실 → 붐 끝 도르래(감아올림 줄 4가닥), 기계실 지붕 → A틀 꼭대기 → 붐(붐 올림 줄)
for dz in (-1.7, -1.5, 1.5, 1.7):
    body.tube((HX0 + 0.02, HY0 + 0.5, ZM + dz), (HINGE + 2.0, BOOMY + 0.25, ZM + dz), 0.02, D, n=3)
    body.tube((HINGE + 2.0, BOOMY + 0.25, ZM + dz), (BX0 + 0.9, BOOMY - 0.25, ZM + dz), 0.02, D, n=3)
for dz in (-1.62, 1.62):
    body.tube((BX0 + 0.5, BOOMY - 0.3, ZM + dz - 0.12), (BX0 + 0.5, BOOMY - 0.3, ZM + dz + 0.12), 0.36, D, n=12, caps=True)
    body.box((BX0 + 0.2, BOOMY - 0.75, ZM + dz - 0.2), (BX0 + 0.8, BOOMY + 0.1, ZM + dz + 0.2), C["red"], skip=("+x",))
for dz in (-0.5, -0.3, 0.3, 0.5):
    body.tube((HX0 + 1.2, HY1 + 0.1, ZM + dz), APEX + V(0.4, 0.5, dz), 0.022, D, n=3)
    body.tube(APEX + V(-0.3, 0.5, dz), (xn[3], ytop(xn[3]) + 0.25, ZM + dz * 3), 0.022, D, n=3)
body.box((HX0 + 0.9, HY1 + 0.1, ZM - 0.8), (HX0 + 1.5, HY1 + 0.5, ZM + 0.8), D, skip=("-y",))
body.beam((xn[3], ytop(xn[3]) + 0.2, GZ[0]), (xn[3], ytop(xn[3]) + 0.2, GZ[1]), 0.3, 0.3, W)
# 북쪽 통로(거더 옆, 기계실 앞까지)
NZ0, NZ1 = GZ[1] + 0.65 + 0.1, GZ[1] + 0.65 + 0.85
body.box((HINGE + 0.5, WY + 1.95, NZ0), (HX0 - 0.1, WY + 2.0, NZ1), C["grating"], fit=True, uo=0.2)
body.rail([(HINGE + 0.5, WY + 2.0, NZ1 - 0.03), (HX0 - 0.1, WY + 2.0, NZ1 - 0.03)], Y, h=1.1, rails=(1.1, 0.55), spacing=1.6)

# ============================================================ 계단탑(육지 쪽 남쪽 다리) + 꼭대기 통로
NF = 11
RISE = (TOP + 0.8) / NF
LA, LB = ZA - 1.15, ZA - 2.05          # 두 줄(안쪽·바깥쪽)
XA, XB = XL - 1.8, XL + 1.8
for i in range(NF):
    y0 = i * RISE; y1 = y0 + RISE
    if i % 2 == 0: p0 = V(XA, y0, LA); p1 = V(XB, y1, LA); ex = XB; sgn = 1
    else: p0 = V(XB, y0, LB); p1 = V(XA, y1, LB); ex = XA; sgn = -1
    body.stair(p0, p1, W, C["grating"], width=0.78, rise=0.211, rail_strip=Y)
    # 층계참(두 줄을 잇는 발판)
    xa, xb = sorted((ex, ex + sgn * 0.95))
    body.box((xa, y1 - 0.05, LB - 0.42), (xb, y1, LA + 0.42), C["grating"], fit=True)
    if i < NF - 1:
        body.rail([(ex, y1, LB - 0.4), (ex + sgn * 0.93, y1, LB - 0.4), (ex + sgn * 0.93, y1, LA + 0.4), (ex, y1, LA + 0.4)], Y, h=1.05, spacing=1.0)
    body.tube((ex + sgn * 0.5, y1 - 0.04, LA + 0.4), (XL + sgn * 0.5, y1 - 0.9, ZA - 0.65), 0.05, W, n=4)
    body.tube((ex + sgn * 0.5, y1 - 0.04, LB - 0.3), (XL + sgn * 0.5, y1 - 1.4, ZA - 0.65), 0.05, W, n=4)
# 계단 꼭대기 → 꼭대기 틀 위 통로 → 붐 옆 통로
topx = XB if (NF - 1) % 2 == 0 else XA
body.box((XL - 2.8, TOP + 0.75, ZA - 2.5), (XL + 2.8, TOP + 0.8, ZA - 0.6), C["grating"], fit=True)
body.rail([(XL + 2.77, TOP + 0.8, ZA - 0.62), (XL + 2.77, TOP + 0.8, ZA - 2.47), (XL - 2.77, TOP + 0.8, ZA - 2.47), (XL - 2.77, TOP + 0.8, ZA - 0.62)], Y, h=1.05, spacing=1.4)
body.box((XS - 0.6, TOP + 0.8, ZA - 0.55), (XL + 0.6, TOP + 0.85, ZA + 0.55), C["grating"], fit=True)
body.rail([(XS - 0.57, TOP + 0.85, ZA - 0.52), (XL - 2.9, TOP + 0.85, ZA - 0.52)], Y, h=1.05, spacing=1.6)
body.rail([(XS - 0.57, TOP + 0.85, ZA + 0.52), (-50.0, TOP + 0.85, ZA + 0.52)], Y, h=1.05, spacing=1.6)
body.rail([(-48.0, TOP + 0.85, ZA + 0.52), (XL + 0.57, TOP + 0.85, ZA + 0.52)], Y, h=1.05, spacing=1.6)
body.box((-50.0, TOP + 0.85, ZA + 0.5), (-48.0, TOP + 0.9, WZ0 + 0.05), C["grating"], fit=True)
body.box((-50.0, TOP + 0.9, WZ0 - 0.02), (-48.0, WY, WZ0 + 0.02), C["grating"], fit=True)
# 다리 아래: 전기함·케이블 감개(육지 쪽 아래 보)
body.box((XL + 0.5, 2.1, ZM + 0.8), (XL + 2.0, 4.4, ZM + 4.0), C["white"], skip=("-y",), anchor="top")
body.box((XL + 0.45, 4.4, ZM + 0.75), (XL + 2.05, 4.48, ZM + 4.05), C["roof"])
body.box((XL + 2.0, 2.25, ZM + 1.4), (XL + 2.03, 4.15, ZM + 2.2), Y, skip=("-x",))
body.box((XL + 0.4, 1.9, ZM + 0.6), (XL + 2.2, 2.1, ZM + 4.2), C["white"])
body.tube((XL + 0.75, 3.3, ZM - 3.2), (XL + 1.25, 3.3, ZM - 3.2), 1.15, D, n=16, caps=True)
for xx in (XL + 0.7, XL + 1.25):
    body.tube((xx, 3.3, ZM - 3.2), (xx + 0.05, 3.3, ZM - 3.2), 1.35, Y, n=16, caps=True)
body.box((XL + 0.55, 2.1, ZM - 3.45), (XL + 0.68, 3.45, ZM - 2.95), C["white"], skip=("-y",))
body.box((XL + 1.32, 2.1, ZM - 3.45), (XL + 1.45, 3.45, ZM - 2.95), C["white"], skip=("-y",))
body.polytube([(XL + 1.0, 4.45, ZM - 3.2), (XL + 1.0, 7.0, ZM - 3.5), (XL + 1.0, 12.3, ZM - 3.2)], 0.05, D, n=5)
# 꼭대기 틀 모서리 보강판 + 다리 이음 띠(용접 덧판)
for x in (XS, XL):
    for z in (ZA, ZB):
        for yy in (7.5, 18.5, 28.5):
            body.box((x - 0.69, yy - 0.12, z - 0.69), (x + 0.69, yy + 0.12, z + 0.69), C["white"], skip=("+y", "-y"), anchor="mid")


# ============================================================ 재질·객체·내보내기
mats = {
    "Crane_Trim": tex_material("Crane_Trim", TEXDIR, "Crane_Trim"),
    "Crane_WarnLight": flat_material("Crane_WarnLight", (1.0, 0.08, 0.05), emission=25.0),
    "Crane_CabGlass": flat_material("Crane_CabGlass", (0.7, 0.9, 1.0), emission=3.0, rough=0.1),
    "Crane_Flood": flat_material("Crane_Flood", (1.0, 0.93, 0.8), emission=40.0),
}
obs = [m.build(mats) for m in (body, warn, cabw, flood, rails)]
rep, tot = report(obs)
for r in rep: print("[crane]", r)
print("[crane] 삼각형 합계", tot)
export_fbx(OUT_FBX, obs)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
print("[crane] 끝", OUT_FBX)
