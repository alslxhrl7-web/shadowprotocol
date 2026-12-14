# -*- coding: utf-8 -*-
"""마더의 배달 오토바이 v2 (언더본형 소형 배달 오토바이, 처음부터 새 설계). 실행:
  blender -b --factory-startup --python build_bike_v2.py -- [proc|draft] [noexport] [v=front,side,...]
    proc  : 굽지 않고 절차 재질 그대로 렌더(형태 확인용, 내보내지 않음)
    draft : 1K로 굽고 렌더(내보내지 않음)
    (없음): 2K로 굽고 렌더 + FBX·텍스처 내보내기 + .blend 저장
좌표는 Unity의 MotherBike 지역 좌표(원점 = 두 바퀴 사이 바닥, +Z 앞, +Y 위, +X 오른쪽).
게임 규약: 객체 MotherBike(몸체) / HeadLamp(원점 (0,0.9,0.665)) / TailLamp(원점 (0,0.60,-0.985)),
바퀴 z -0.72 / 0.73 반지름 0.31, 옆 받침 왼쪽(-X) · 왼쪽으로 9° 기울이면 받침 발이 바닥에 닿는다.

설계: 가운데가 낮은 언더본 차대 + 흰 다리 가리개(레그실드) + 앞으로 누운 단기통 엔진 + 뒤 짐받이 위 배달통.
둥근 덮개류는 고리 뼈대를 만든 뒤 서브디비전(modgeo)으로 매끈하게 하고, 얇은 판은 두께(solidify)를 준다.
"""
import bpy, bmesh, os, sys, math, json, subprocess
import numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "_common"))
import sp_lib
from sp_lib import *

ART = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(ART, "..", "..", ".."))
NAME = "MotherBike"
FBX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2", NAME + ".fbx")
TEX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2/Textures", NAME)
A = args()
PROC = "proc" in A
DRAFT = "draft" in A
NOEXPORT = "noexport" in A or PROC or DRAFT
VSEL = None
for a_ in A:
    if a_.startswith("v="):
        VSEL = a_[2:].split(",")
bpy.ops.wm.read_factory_settings(use_empty=True)
rad, sin, cos, pi = math.radians, math.sin, math.cos, math.pi

# ================================================================ 도형 도우미
def modgeo(geo, sub=1, solid=0.0, corners=True, crease=None):
    """(점, 면) -> 서브디비전(+두께) 적용한 (점, 면). 좌표는 숫자 그대로 쓴다."""
    verts, faces = geo
    me = bpy.data.meshes.new("t")
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    if crease:
        lay = bm.edges.layers.float.new("crease_edge")
        for e in bm.edges:
            e[lay] = crease(tuple(e.verts[0].co), tuple(e.verts[1].co))
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("t", me)
    bpy.context.scene.collection.objects.link(ob)
    if sub:
        md = ob.modifiers.new("s", "SUBSURF")
        md.levels = sub
        md.boundary_smooth = "PRESERVE_CORNERS" if corners else "ALL"
    if solid:
        md = ob.modifiers.new("d", "SOLIDIFY")
        md.thickness = solid
        md.offset = 0.0
        md.use_even_offset = True
        md.use_rim = True
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me2 = ev.to_mesh()
    v = [tuple(x.co) for x in me2.vertices]
    f = [tuple(p.vertices) for p in me2.polygons]
    ev.to_mesh_clear()
    bpy.data.objects.remove(ob)
    bpy.data.meshes.remove(me)
    return v, f


def grid(rows):
    """rows[i][j] 점 격자 -> 열린 면"""
    n = len(rows[0])
    verts = [p for r in rows for p in r]
    faces = []
    for i in range(len(rows) - 1):
        for j in range(n - 1):
            faces.append((i * n + j, i * n + j + 1, (i + 1) * n + j + 1, (i + 1) * n + j))
    return verts, faces


def cen(ring):
    n = len(ring)
    return (sum(p[0] for p in ring) / n, sum(p[1] for p in ring) / n, sum(p[2] for p in ring) / n)


def rscale(ring, s, shift=(0, 0, 0)):
    c = cen(ring)
    return [vadd(vadd(c, vmul(vsub(p, c), s)), shift) for p in ring]


def capped(rings, inset=0.55, push=0.0):
    """양 끝에 줄인 고리를 덧대 끝이 둥글게 닫히게 한다."""
    a = vnorm(vsub(cen(rings[0]), cen(rings[1])))
    b = vnorm(vsub(cen(rings[-1]), cen(rings[-2])))
    return [rscale(rings[0], inset, vmul(a, push))] + list(rings) + [rscale(rings[-1], inset, vmul(b, push))]


def ptube(points, r, sides=6, caps=True):
    """비틀림 없는 관(틀을 이어 옮긴다). r: 숫자 또는 점마다 반지름"""
    n = len(points)
    tans = [vnorm(vsub(points[min(i + 1, n - 1)], points[max(i - 1, 0)])) for i in range(n)]
    t0 = tans[0]
    u = vnorm(vcross(t0, (0, 1, 0) if abs(t0[1]) < 0.9 else (1, 0, 0)))
    rings = []
    for i in range(n):
        t = tans[i]
        u = vnorm(vsub(u, vmul(t, vdot(u, t))))
        v = vcross(t, u)
        rr = r[i] if isinstance(r, (list, tuple)) else r
        rings.append([vadd(points[i], vadd(vmul(u, rr * cos(2 * pi * k / sides)), vmul(v, rr * sin(2 * pi * k / sides)))) for k in range(sides)])
    return loft(rings, caps)


def coil(a, b, r, wire, turns, seg=12, sides=5):
    ax = vnorm(vsub(b, a))
    L = vlen(vsub(b, a))
    e1 = vnorm(vcross(ax, (1, 0, 0) if abs(ax[0]) < 0.9 else (0, 1, 0)))
    e2 = vcross(ax, e1)
    n = int(turns * seg)
    pts = []
    for i in range(n + 1):
        t = i / n
        an = 2 * pi * turns * t
        pts.append(vadd(vadd(a, vmul(ax, L * t)), vadd(vmul(e1, r * cos(an)), vmul(e2, r * sin(an)))))
    return ptube(pts, wire, sides)


def rrect2(w, h, r, seg=3):
    """둥근 모서리 사각 단면(가로 w, 세로 h 전체 길이)"""
    pts = []
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for k in range(seg + 1):
            a = rad(a0 + 90 * k / seg)
            pts.append((cx + r * cos(a), cy + r * sin(a)))
    return pts


def rr_y(cx, y, cz, hw, hl, r, seg=3):
    """XZ 평면 둥근 사각 고리(y 고정)"""
    return [(cx + a, y, cz + b) for a, b in rrect2(hw * 2, hl * 2, r, seg)]


def poly_yz(pts, x):
    return [(x, p[0], p[1]) for p in pts]


def closed_smooth(pts, sub=3):
    """닫힌 2D 꺾은선을 Catmull-Rom으로 부드럽게"""
    n = len(pts)
    out = []
    for i in range(n):
        p0, p1, p2, p3 = pts[(i - 1) % n], pts[i], pts[(i + 1) % n], pts[(i + 2) % n]
        for s in range(sub):
            t = s / sub
            out.append(tuple(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t * t +
                                    (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t ** 3) for k in range(2)))
    return out


def pl(table, v):
    """구간별 직선 보간. table: [(입력, 출력)] 입력 오름차순"""
    if v <= table[0][0]:
        return table[0][1]
    for (a, fa), (b, fb) in zip(table[:-1], table[1:]):
        if v <= b:
            return fa + (fb - fa) * (v - a) / (b - a)
    return table[-1][1]


def sst(a, b, v):
    t = min(max((v - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def bolt(p, axis, r=0.006, h=0.005):
    return lathe(p, axis, [(0, r), (h, r)], 6)


m = Model()
PR, PBODY, SH, CH, AL, FB, RB, TI, EX, ST, BP = "paint", "paint_body", "shield", "chrome", "alu", "frameblack", "rubber", "tire", "exhaust", "steel", "blackplastic"
SEAT, BOX, WOOD, PLATE, LH, LT, AM, GA, MI, BAG, CHN = "seat", "box", "wood", "plate", "lens_head", "lens_tail", "amber", "gauge", "mirror", "bag", "chain"
WY, ZR, ZF = 0.31, -0.72, 0.73
RAKE = rad(23.0)
SD = (0.0, cos(RAKE), -sin(RAKE))     # 조향축 방향(위·뒤)
PB = (0.0, sin(RAKE), cos(RAKE))      # 조향축에 수직(앞·위)


def pw(zc, r, a, x=0.0):
    """바퀴 중심 둘레 극좌표(a: +Z에서 +Y 쪽으로 잰 각, 라디안)"""
    return (x, WY + r * sin(a), zc + r * cos(a))


def fk(s, x=0.0, off=0.0):
    """앞 차축에서 포크 선을 따라 s만큼 올라간 점(off: 앞쪽으로 수직 이동)"""
    return (x, WY + SD[1] * s + PB[1] * off, ZF + SD[2] * s + PB[2] * off)


# ================================================================ 바퀴
def wheel(zc, front):
    c = (0, WY, zc)
    tw = 0.036 if front else 0.041
    tire = [(-0.027, 0.2235), (-tw * 0.9, 0.238), (-tw, 0.26), (-tw * 0.95, 0.282), (-tw * 0.72, 0.299), (-tw * 0.36, 0.3075), (0, 0.31),
            (tw * 0.36, 0.3075), (tw * 0.72, 0.299), (tw * 0.95, 0.282), (tw, 0.26), (tw * 0.9, 0.238), (0.027, 0.2235)]
    m.add(lathe(c, (1, 0, 0), tire, 56, closed=True), TI)
    rim = [(-0.037, 0.228), (-0.035, 0.237), (-0.030, 0.237), (-0.028, 0.226), (0.028, 0.226), (0.030, 0.237), (0.035, 0.237), (0.037, 0.228),
           (0.030, 0.214), (0.015, 0.2065), (-0.015, 0.2065), (-0.030, 0.214)]
    m.add(lathe(c, (1, 0, 0), rim, 44, closed=True), CH)
    if front:   # 통짜 드럼 허브(오른쪽이 제동판)
        hub = [(-0.052, 0.016), (-0.05, 0.046), (-0.044, 0.054), (-0.036, 0.056), (-0.031, 0.052), (-0.026, 0.04), (0.004, 0.038),
               (0.01, 0.058), (0.014, 0.066), (0.032, 0.068), (0.04, 0.066), (0.043, 0.058)]
        fl = ((-0.037, 0.053), (0.031, 0.065))
        panel = [(0.041, 0.064), (0.046, 0.064), (0.05, 0.056), (0.053, 0.03), (0.06, 0.026), (0.06, 0.012)]
    else:
        hub = [(-0.058, 0.018), (-0.056, 0.05), (-0.05, 0.06), (-0.043, 0.062), (-0.038, 0.058), (-0.032, 0.046), (0.002, 0.044),
               (0.008, 0.064), (0.012, 0.072), (0.034, 0.074), (0.043, 0.072), (0.047, 0.064)]
        fl = ((-0.044, 0.059), (0.031, 0.071))
        panel = [(0.045, 0.07), (0.05, 0.07), (0.054, 0.062), (0.057, 0.032), (0.064, 0.028), (0.064, 0.012)]
    m.add(lathe(c, (1, 0, 0), hub, 20), AL)
    m.add(lathe(c, (1, 0, 0), panel, 20), AL)
    # 살 36개(양쪽 18개씩, 세 번 엇갈림): 허브 구멍은 20° 간격, 살은 번갈아 앞·뒤로 60° 기운다
    for side, (fx, fr) in enumerate(fl):
        sg = -1 if side == 0 else 1
        for i in range(18):
            ar = rad(20 * i + (10 if side else 0))
            lead = (i % 2 == 0)
            ah = ar + rad(60 if lead else -60)
            a = pw(zc, fr, ah, fx + sg * (0.003 if lead else -0.003))
            b = pw(zc, 0.2075, ar, sg * 0.011)
            m.add(ptube([a, b], 0.0021, 4, caps=False), CH)
            d = vnorm(vsub(a, b))
            m.add(ptube([vadd(b, vmul(d, -0.002)), vadd(b, vmul(d, 0.013))], 0.0042, 4, caps=False), ST)
    hw = 0.112 if front else 0.128
    m.add(ptube([(-hw, WY, zc), (hw, WY, zc)], 0.0075, 6), ST)
    for s in (-1, 1):
        m.add(lathe((s * (hw - 0.012), WY, zc), (s, 0, 0), [(0, 0.014), (0.009, 0.014), (0.01, 0.011)], 6), ST)
    # 허브와 포크/스윙암 사이 간격 통
    m.add(ptube([(-0.07, WY, zc), (0.075, WY, zc)], 0.013, 8), ST)


wheel(ZF, True)
wheel(ZR, False)

# ---- 앞 제동 팔 + 줄 받침
m.add(beam((0.052, 0.375, 0.745), (0.064, 0.398, 0.762), 0.014, 0.012), AL, bevel=0.002)
m.add(lathe((0.064, 0.398, 0.762), SD, [(-0.008, 0.006), (0.016, 0.006), (0.018, 0.004)], 6), ST)
m.add(lathe((0.054, 0.272, 0.772), (1, 0, 0), [(0, 0.009), (0.01, 0.009)], 8), ST)
m.add(beam((0.0615, 0.272, 0.772), (0.0635, 0.336, 0.789), 0.016, 0.004, up=(1, 0, 0)), ST, bevel=0.0015)
m.add(ptube([(0.064, 0.398, 0.762), (0.064, 0.336, 0.789)], 0.0016, 4), ST)
m.add(lathe((0.064, 0.336, 0.789), (1, 0, 0), [(-0.004, 0.005), (0.005, 0.005)], 6), ST)
# ---- 속도계 구동부(왼쪽)
m.add(lathe((-0.052, WY, ZF), (-1, 0, 0), [(0, 0.03), (0.012, 0.03), (0.016, 0.02)], 12), AL)
m.add(lathe((-0.06, 0.335, 0.742), vnorm((-0.2, 1, 0.3)), [(0, 0.008), (0.03, 0.008), (0.034, 0.005)], 6), AL)

# ================================================================ 앞 포크
for sx in (-1, 1):
    x = sx * 0.085
    m.add(lathe(fk(0, x), SD, [(-0.036, 0.011), (-0.033, 0.019), (-0.014, 0.0235), (0.014, 0.0235), (0.032, 0.0205), (0.275, 0.0205),
                               (0.28, 0.0235), (0.297, 0.0235), (0.30, 0.019)], 12), AL)
    m.add(lathe((x - sx * 0.02, WY, ZF), (sx, 0, 0), [(0, 0.021), (0.036, 0.021), (0.04, 0.016)], 10), AL)   # 차축 받이
    boot = [(0.298, 0.02)]
    for k in range(5):
        boot += [(0.306 + k * 0.017, 0.0245), (0.3145 + k * 0.017, 0.0175)]
    boot += [(0.39, 0.0205), (0.396, 0.016)]
    m.add(lathe(fk(0, x), SD, boot, 10), RB)
    m.add(lathe(fk(0, x), SD, [(0.39, 0.0135), (0.47, 0.0135)], 10), CH)
    # 흙받기 고정 귀 + 볼트
    m.add(box(fk(0.262, sx * 0.064, 0.0), (0.008, 0.03, 0.03)), AL, bevel=0.003)
    m.add(bolt(fk(0.262, sx * 0.106, 0.0), (sx, 0, 0), 0.006, 0.004), ST)
# 아래 세 갈래(포크 다리를 조향축에 묶는 판)
m.add(sweep([fk(0.455, -0.1, -0.012), fk(0.455, 0.1, -0.012)], rrect2(0.07, 0.03, 0.008, 2), up=SD), FB)
for sx in (-1, 1):
    m.add(lathe(fk(0.44, sx * 0.085), SD, [(0, 0.022), (0.032, 0.022), (0.036, 0.018)], 10), FB)
# 조향 머리관(차대, 덮개 속)
m.add(lathe(fk(0.47, 0, -0.04), SD, [(0, 0.024), (0.004, 0.027), (0.17, 0.027), (0.174, 0.024)], 10), FB)

# ---- 앞 흙받기(깊은 치마가 있는 모양, 빨강)
def fender(zc, R, a0, a1, n, sec, mat, th=0.004, tip0=1.0, tip1=1.0):
    rows = []
    for i in range(n + 1):
        t = i / n
        a = rad(a0 + (a1 - a0) * t)
        k = 1.0
        if t < 0.18:
            k = tip0 + (1 - tip0) * sst(0, 0.18, t)
        if t > 0.82:
            k = tip1 + (1 - tip1) * sst(1.0, 0.82, t)
        rows.append([pw(zc, R + dr * k, a, x * (0.86 + 0.14 * k)) for x, dr in sec])
    m.add(modgeo(grid(rows), 1, th), mat)


FSEC = [(-0.060, -0.058), (-0.059, -0.022), (-0.047, -0.004), (-0.024, 0.004), (0.0, 0.006), (0.024, 0.004), (0.047, -0.004), (0.059, -0.022), (0.060, -0.058)]
fender(ZF, 0.34, 26, 160, 12, FSEC, PR, tip0=0.45, tip1=0.6)

# ================================================================ 손잡이 머리 덮개(전조등·속도계가 들어 있다)
cowl = [(0.335, 0.085, 0.030, 0.985), (0.362, 0.165, 0.058, 0.972), (0.43, 0.205, 0.082, 0.948), (0.515, 0.165, 0.094, 0.922),
        (0.595, 0.112, 0.092, 0.905), (0.648, 0.09, 0.09, 0.90)]
rings = [sell(0, cy, z, w, h, 16, 2.0 + 1.3 * min(1.0, (0.648 - z) / 0.2), 1.0 - 0.14 * min(1.0, (0.648 - z) / 0.15), 1.0) for z, w, h, cy in cowl]
rings = [rscale(rings[0], 0.5, (0, 0, -0.004))] + rings
m.add(modgeo(loft(rings, caps=True), 1), PR)
# 전조등 테(크롬) + 반사경 바닥 + 렌즈(따로 객체)
m.add(lathe((0, 0.90, 0.644), (0, 0, 1), [(0, 0.089), (0.006, 0.094), (0.016, 0.095), (0.022, 0.091), (0.022, 0.082), (0.014, 0.08)], 28), CH)
m.add(lathe((0, 0.90, 0.665), (0, 0, 1), [(-0.004, 0.082), (0.005, 0.078), (0.013, 0.062), (0.019, 0.036), (0.0215, 0.004)], 28), LH, part="HeadLamp")
# 속도계
GAX = (0.0, cos(rad(35)), -sin(rad(35)))        # 눈금판이 바라보는 쪽(위·운전자 쪽)
GW = (0.0, sin(rad(35)), cos(rad(35)))          # 눈금판 위쪽
GC0 = (0.0, 1.012, 0.404)
m.add(lathe(GC0, GAX, [(-0.02, 0.036), (0.016, 0.043), (0.026, 0.045), (0.031, 0.042), (0.031, 0.038), (0.024, 0.0365)], 20), BP)
m.add(lathe(GC0, GAX, [(0.024, 0.0368), (0.0245, 0.004)], 20), GA)
GC = vadd(GC0, vmul(GAX, 0.0245))
# 손잡이 대
bar_half = [(0.0, 0.955, 0.43), (0.10, 0.96, 0.428), (0.19, 0.985, 0.41), (0.375, 1.0, 0.372)]
bar = [(-p[0], p[1], p[2]) for p in reversed(bar_half[1:])] + bar_half
m.add(ptube(smooth(bar, 4), 0.011, 8), CH)
gd = vnorm(vsub(bar_half[3], bar_half[2]))
gp = vadd(bar_half[2], vmul(gd, 0.07))
grip = [(0, 0.021), (0.005, 0.022), (0.009, 0.0175)]
for k in range(4):
    grip += [(0.016 + k * 0.0245, 0.0182), (0.028 + k * 0.0245, 0.0168)]
grip += [(0.112, 0.0175), (0.116, 0.02), (0.121, 0.0195), (0.124, 0.012)]
m.add(lathe(gp, gd, grip, 10), RB, mirror=True)
sw = vadd(bar_half[2], vmul(gd, 0.035))
m.add(sweep([vadd(sw, vmul(gd, -0.022)), vadd(sw, vmul(gd, 0.022))], rrect2(0.044, 0.04, 0.01, 2)), BP, mirror=True)
m.add(box(vadd(sw, (0.0, 0.021, -0.004)), (0.014, 0.006, 0.012)), AM, mirror=True)      # 깜빡이·시동 단추
# 제동 손잡이(오른쪽만: 발로 바꾸는 반자동이라 왼쪽에는 없다)
pv = vadd(sw, (0.0, -0.002, 0.03))
m.add(box(vadd(sw, (0.0, 0.0, 0.022)), (0.03, 0.018, 0.03)), AL, bevel=0.004)
lev = smooth([pv, vadd(pv, (0.02, 0.0, 0.028)), vadd(pv, (0.085, 0.004, 0.026)), vadd(pv, (0.16, 0.008, 0.008))], 3)
m.add(ptube(lev, [0.0075 - 0.002 * i / (len(lev) - 1) for i in range(len(lev))], 6), AL)
m.add(lathe(lev[-1], vnorm(vsub(lev[-1], lev[-2])), [(-0.004, 0.005), (0.002, 0.0085), (0.008, 0.007), (0.011, 0.003)], 6), AL)
# 거울
for sx in (-1, 1):
    b0 = (sx * 0.2, 0.995, 0.405)
    m.add(lathe(b0, (0, 1, 0), [(-0.012, 0.009), (0.01, 0.009), (0.014, 0.006)], 6), ST)
    m.add(ptube(smooth([b0, (sx * 0.205, 1.08, 0.40), (sx * 0.24, 1.165, 0.39), (sx * 0.27, 1.205, 0.385)], 3), 0.0048, 6), CH)
    mc = (sx * 0.285, 1.218, 0.38)
    mr = [sell(mc[0], mc[1], 0.394, 0.03, 0.02, 20, 2.6), sell(mc[0], mc[1], 0.388, 0.057, 0.04, 20, 2.6),
          sell(mc[0], mc[1], 0.376, 0.062, 0.044, 20, 2.6), sell(mc[0], mc[1], 0.371, 0.059, 0.041, 20, 2.6)]
    m.add(loft(mr), BP)
    m.add(loft([sell(mc[0], mc[1], 0.3712, 0.055, 0.037, 20, 2.6), sell(mc[0], mc[1], 0.3698, 0.054, 0.036, 20, 2.6)]), MI)
# 앞 깜빡이
for sx in (-1, 1):
    m.add(ptube([(sx * 0.13, 0.885, 0.52), (sx * 0.19, 0.885, 0.522)], 0.006, 6), BP)
    m.add(lathe((sx * 0.2, 0.885, 0.495), (0, 0, 1), [(0, 0.01), (0.012, 0.026), (0.034, 0.029)], 12), BP)
    m.add(lathe((sx * 0.2, 0.885, 0.529), (0, 0, 1), [(0, 0.029), (0.008, 0.028), (0.015, 0.023), (0.021, 0.013), (0.023, 0.004)], 16), AM)

# ================================================================ 줄(제동·속도계·가속)
m.add(ptube(smooth([vadd(sw, (0.0, -0.004, 0.036)), (0.185, 0.94, 0.5), (0.125, 0.8, 0.585), (0.108, 0.6, 0.665), (0.082, 0.47, 0.74), (0.065, 0.412, 0.757)], 4), 0.0036, 5), RB)
m.add(ptube(smooth([(-0.062, 0.36, 0.75), (-0.078, 0.46, 0.745), (-0.108, 0.62, 0.66), (-0.085, 0.79, 0.585), (-0.03, 0.875, 0.53)], 4), 0.0036, 5), RB)
m.add(ptube(smooth([vadd(sw, (0.005, -0.012, -0.018)), (0.17, 0.92, 0.345), (0.075, 0.82, 0.345), (0.03, 0.74, 0.385)], 4), 0.0034, 5), RB)

# ================================================================ 차대 덮개: 앞머리 덮개 · 가운데 등뼈 · 뒤 몸통
def hd(s, back=0.0):
    p = fk(s, 0, -0.04)
    return (0.0, p[1] - PB[1] * back, p[2] - PB[2] * back)


# 앞머리 덮개(조향 머리관을 감싼다)
def sell2(A, B, n=14, p=3.0):
    out = []
    for k in range(n):
        a = 2 * pi * (k + 0.5) / n
        c_, s_ = cos(a), sin(a)
        out.append((math.copysign(abs(c_) ** (2 / p), c_) * A, math.copysign(abs(s_) ** (2 / p), s_) * B))
    return out


pod_s = [0.478, 0.50, 0.55, 0.60, 0.648, 0.668]
pod_sc = [(0.8, 0.74), (1.0, 0.93), (1.0, 1.0), (0.98, 0.97), (0.86, 0.8), (0.6, 0.52)]
pod = sweep([hd(s, 0.014) for s in pod_s], sell2(0.074, 0.088, 14, 3.0), scale=pod_sc, up=(1, 0, 0), caps=True)
m.add(modgeo(pod, 1), SH)
# 등뼈 덮개(머리에서 발 놓는 낮은 데를 지나 안장 밑으로)
spine = [(0.83, 0.452), (0.745, 0.412), (0.655, 0.348), (0.59, 0.245), (0.552, 0.105), (0.558, -0.02), (0.60, -0.085)]
sp_sc = [(0.9, 0.95), (1.0, 1.0), (1.0, 1.0), (1.0, 1.0), (1.05, 1.1), (1.25, 1.5), (1.5, 1.9)]
tun = sweep([(0.0, y, z) for y, z in spine], sell2(0.058, 0.047, 12, 3.4), scale=sp_sc, up=(1, 0, 0), caps=True)
m.add(modgeo(tun, 1), PR)
# 뒤 몸통(안장 밑 연료통·옆 덮개·꼬리까지 한 덩어리)
body = [(0.06, 0.07, 0.09, 0.602), (-0.04, 0.12, 0.118, 0.592), (-0.25, 0.136, 0.112, 0.598), (-0.45, 0.133, 0.084, 0.636),
        (-0.60, 0.124, 0.06, 0.676), (-0.80, 0.108, 0.046, 0.706), (-0.92, 0.09, 0.04, 0.716), (-0.955, 0.066, 0.03, 0.718)]
rings = [sell(0, cy, z, w, h, 16, 4.2, 1.0, 1.0) for z, w, h, cy in body]
m.add(modgeo(loft(capped(rings, 0.6, 0.008)), 1), PBODY)

# ---- 안장
seat = [(0.075, 0.07, 0.036, 0.722), (0.0, 0.12, 0.052, 0.716), (-0.15, 0.14, 0.056, 0.712), (-0.34, 0.145, 0.056, 0.714),
        (-0.47, 0.135, 0.058, 0.726), (-0.545, 0.102, 0.044, 0.738)]
rings = [sell(0, cy, z, w, h, 16, 3.4, 1.0, 0.78) for z, w, h, cy in seat]
m.add(modgeo(loft(capped(rings, 0.62, 0.008)), 1), SEAT)

# ================================================================ 다리 가리개(레그실드)
ZC = [(0.265, 0.298), (0.40, 0.335), (0.50, 0.375), (0.60, 0.415), (0.70, 0.445), (0.79, 0.472)]
WH = [(0.265, 0.205), (0.38, 0.255), (0.50, 0.27), (0.62, 0.25), (0.72, 0.205), (0.81, 0.135)]


def shield_pt(u, t):
    au = abs(u)
    ytop = 0.845 - 0.165 * au ** 1.5
    ybot = 0.505 - 0.24 * sst(0.3, 0.56, au) + 0.075 * sst(0.8, 1.0, au)
    y = ytop + (ybot - ytop) * t
    x = pl(WH, y) * u
    z = pl(ZC, y) - 0.125 * au ** 2.4
    if au > 0.86:   # 바깥 가장자리는 뒤로 말린다
        z -= 0.04 * ((au - 0.86) / 0.14) ** 1.6
    return (x, y, z)


US = [-1.0, -0.94, -0.84, -0.7, -0.56, -0.44, -0.34, -0.2, 0.0, 0.2, 0.34, 0.44, 0.56, 0.7, 0.84, 0.94, 1.0]
rows = [[shield_pt(u, t / 9.0) for u in US] for t in range(10)]
m.add(modgeo(grid(rows), 1, 0.005, corners=False), SH)
# 가리개를 차대에 묶는 나사(앞에서 보인다)
for sx in (-1, 1):
    for (u, t) in ((0.3, 0.12), (0.46, 0.62)):
        p = shield_pt(sx * u, t)
        m.add(lathe(vadd(p, (0, 0, -0.001)), (0, 0.25, 1), [(0, 0.008), (0.004, 0.008), (0.006, 0.004)], 8), ST)

# ---- 왼쪽 손잡이에 걸어 둔 검은 비닐봉지(생활 소품)
hb = (-0.214, 0.976, 0.409)       # 손잡이 대 바로 아래(손잡이 끈이 대를 감는다)
LEAN = rad(9.0)


def bagp(dx, dy, dz):
    """걸린 자리에서 dy만큼 내려간 점. 차가 왼쪽으로 9° 기울어 서 있으니 봉지는 그만큼 곧게 늘어진다."""
    return (hb[0] + dx * cos(LEAN) + dy * sin(LEAN), hb[1] + dy * cos(LEAN) - dx * sin(LEAN), hb[2] + dz)


bag_prof = [(-0.05, 0.011, 0.009), (-0.068, 0.026, 0.018), (-0.1, 0.047, 0.03), (-0.145, 0.063, 0.04), (-0.19, 0.068, 0.044), (-0.216, 0.056, 0.036)]
rings = []
for i, (dy, rx, rz) in enumerate(bag_prof):
    ring = []
    for k in range(12):
        a = 2 * pi * k / 12
        lump = 1.0 + 0.1 * sin(2 * a + i * 1.3) + 0.07 * sin(5 * a + i * 2.1) * (i / 5.0)
        ring.append(bagp(rx * cos(a) * lump, dy + 0.006 * sin(2 * a + i), rz * sin(a) * lump))
    rings.append(ring)
m.add(modgeo(loft(capped(rings, 0.5, 0.004)), 1), BAG)
for sgn in (-1, 1):   # 손잡이 끈 두 가닥이 대를 넘어간다
    lp_ = [bagp(sgn * 0.01, -0.052, 0.0)]
    for k in range(9):
        a = rad(-90 + sgn * (20 + 40 * k))
        lp_.append((hb[0] + sgn * 0.006, hb[1] + 0.011 + 0.0145 * sin(a), hb[2] + 0.0145 * cos(a)))
    lp_.append(bagp(sgn * 0.004, -0.05, 0.004))
    m.add(ptube(lp_, 0.003, 5), BAG)

# ================================================================ 엔진(앞으로 누운 단기통)
case2 = closed_smooth([(0.285, 0.125), (0.273, 0.0), (0.29, -0.12), (0.36, -0.163), (0.44, -0.125), (0.468, -0.02), (0.455, 0.10), (0.37, 0.163)], 2)
cc = (sum(p[0] for p in case2) / len(case2), sum(p[1] for p in case2) / len(case2))
def case_ring(x, s):
    return [(x, cc[0] + (p[0] - cc[0]) * s, cc[1] + (p[1] - cc[1]) * s) for p in case2]
m.add(modgeo(loft([case_ring(-0.108, 0.6), case_ring(-0.106, 0.9), case_ring(-0.09, 1.0), case_ring(0.09, 1.0), case_ring(0.106, 0.9), case_ring(0.108, 0.6)]), 1,
             crease=lambda a, b: 0.0), AL)
# 왼쪽 덮개(발전기) · 오른쪽 덮개(클러치)
LC, RC = (-0.104, 0.378, 0.03), (0.104, 0.368, -0.03)
m.add(lathe(LC, (-1, 0, 0), [(0, 0.094), (0.006, 0.095), (0.028, 0.092), (0.042, 0.078), (0.05, 0.05), (0.052, 0.024)], 24), AL)
m.add(lathe(vadd(LC, (-0.05, 0, 0)), (-1, 0, 0), [(0, 0.026), (0.006, 0.026), (0.009, 0.021), (0.009, 0.004)], 12), ST)
m.add(lathe(vadd(LC, (-0.04, 0, 0)), (-1, 0, 0), [(0, 0.064), (0.006, 0.062), (0.008, 0.054), (0.004, 0.05)], 24), AL)
m.add(lathe(RC, (1, 0, 0), [(0, 0.108), (0.006, 0.11), (0.032, 0.106), (0.048, 0.088), (0.057, 0.05), (0.06, 0.02), (0.06, 0.004)], 24), AL)
m.add(lathe(vadd(RC, (0.05, 0.035, 0.045)), (1, 0.15, 0), [(0, 0.016), (0.012, 0.016), (0.014, 0.01), (0.02, 0.01)], 8), BP)      # 기름 마개
for k in range(6):
    a = rad(60 * k + 15)
    m.add(lathe((RC[0] - 0.004, RC[1] + 0.112 * sin(a), RC[2] + 0.112 * cos(a)), (1, 0, 0), [(0, 0.011), (0.016, 0.011), (0.018, 0.008)], 8), AL)
    m.add(bolt((RC[0] + 0.014, RC[1] + 0.112 * sin(a), RC[2] + 0.112 * cos(a)), (1, 0, 0), 0.006, 0.005), ST)
for k in range(5):
    a = rad(72 * k + 40)
    m.add(lathe((LC[0] + 0.004, LC[1] + 0.097 * sin(a), LC[2] + 0.097 * cos(a)), (-1, 0, 0), [(0, 0.011), (0.016, 0.011), (0.018, 0.008)], 8), AL)
    m.add(bolt((LC[0] - 0.014, LC[1] + 0.097 * sin(a), LC[2] + 0.097 * cos(a)), (-1, 0, 0), 0.006, 0.005), ST)
# 실린더 + 냉각핀
CA0 = (0.0, 0.386, 0.135)
CD = vnorm((0.0, 0.033, 0.235))
CN = vnorm(vcross((1, 0, 0), CD))       # 실린더 축에 수직(위쪽)
if CN[1] < 0:
    CN = vmul(CN, -1)
def cyl(t):
    return vadd(CA0, vmul(CD, t))
def fin(t, w, h, th, mat=AL, r=0.016):
    return sweep([cyl(t - th / 2), cyl(t + th / 2)], rrect2(h, w, r, 2), up=(1, 0, 0))
m.add(sweep([cyl(-0.02), cyl(0.128)], rrect2(0.088, 0.09, 0.02, 2), up=(1, 0, 0)), AL)
for k in range(8):
    m.add(fin(0.018 + k * 0.0145, 0.128 - 0.004 * (k == 0), 0.128, 0.0045), AL, flat=False)
m.add(sweep([cyl(0.128), cyl(0.21)], rrect2(0.106, 0.104, 0.022, 2), up=(1, 0, 0)), AL)       # 실린더 머리
for k in range(5):
    m.add(fin(0.14 + k * 0.0145, 0.134, 0.13, 0.0045), AL)
head_end = [rscale([vadd(cyl(0.21), vadd(vmul(CN, a), (b, 0, 0))) for a, b in rrect2(0.106, 0.104, 0.022, 2)], s, vmul(CD, d))
            for s, d in ((1.0, 0.0), (0.97, 0.012), (0.8, 0.022), (0.45, 0.027))]
m.add(loft(head_end), AL)
for sg in (-1, 1):  # 밸브 마개(위·아래)
    m.add(lathe(vadd(cyl(0.178), vmul(CN, sg * 0.05)), vmul(CN, sg), [(0, 0.024), (0.014, 0.024), (0.017, 0.02), (0.019, 0.011), (0.024, 0.011)], 6), AL)
# 점화 플러그 + 고압선(왼쪽)
pg0 = vadd(cyl(0.186), (-0.05, 0.012, 0))
pgd = vnorm((-1, 0.35, 0.15))
m.add(lathe(pg0, pgd, [(0, 0.011), (0.012, 0.011), (0.014, 0.007), (0.03, 0.007)], 6), ST)
m.add(lathe(pg0, pgd, [(0.028, 0.01), (0.062, 0.011), (0.066, 0.007)], 8), RB)
pg1 = vadd(pg0, vmul(pgd, 0.064))
m.add(ptube(smooth([pg1, vadd(pg1, (-0.02, 0.04, -0.02)), (-0.07, 0.53, 0.22), (-0.035, 0.575, 0.12)], 4), 0.0042, 5), RB)
# 흡기관 + 기화기 + 공기 호스(등뼈 밑)
i0 = vadd(cyl(0.165), vmul(CN, 0.05))
i1 = (0.0, 0.508, 0.262)
m.add(ptube(smooth([i0, vadd(i0, vmul(CN, 0.03)), i1], 3), 0.015, 8), AL)
cbd = vnorm((0, 0.35, -1))
m.add(lathe(i1, cbd, [(-0.004, 0.02), (0.0, 0.025), (0.046, 0.025), (0.05, 0.02), (0.058, 0.02)], 10), AL)
m.add(lathe(vadd(i1, vmul(cbd, 0.024)), (0, -1, 0), [(0.0, 0.021), (0.04, 0.021), (0.046, 0.014)], 10), AL)      # 뜨개실
m.add(ptube([vadd(i1, vmul(cbd, 0.058)), (0, 0.548, 0.16), (0, 0.555, 0.11)], 0.021, 8), RB)
# 배기관·소음기(오른쪽)
e0 = vadd(cyl(0.172), vmul(CN, -0.05))
ex = smooth([e0, vadd(e0, (0.012, -0.04, 0.006)), (0.075, 0.262, 0.30), (0.14, 0.228, 0.17), (0.172, 0.222, 0.0), (0.186, 0.226, -0.14), (0.2, 0.236, -0.245)], 4)
m.add(ptube(ex, 0.0155, 8), EX)
m.add(lathe(e0, vnorm(vsub(ex[1], ex[0])), [(-0.004, 0.026), (0.008, 0.026), (0.011, 0.019)], 8), EX)
M0, M1 = (0.2, 0.236, -0.235), (0.215, 0.405, -0.99)
MD = vnorm(vsub(M1, M0))
ML = vlen(vsub(M1, M0))
m.add(lathe(M0, MD, [(-0.012, 0.0165), (0.0, 0.0185), (0.08, 0.033), (0.16, 0.044), (0.26, 0.048), (ML - 0.06, 0.05), (ML - 0.02, 0.049),
                     (ML - 0.004, 0.043), (ML, 0.034), (ML, 0.017), (ML - 0.03, 0.015)], 20), EX)
m.add(lathe(M0, MD, [(ML - 0.01, 0.016), (ML + 0.02, 0.016), (ML + 0.02, 0.0125), (ML - 0.01, 0.0125)], 10, closed=True), EX)    # 꼬리 관
# 소음기 열 가리개(바깥·위쪽을 덮는 크롬 판)
me1 = vnorm(vcross(MD, (1, 0, 0)))
if me1[1] < 0:
    me1 = vmul(me1, -1)
rows = []
for i in range(7):
    t = 0.2 + 0.36 * i / 6
    rr = 0.057
    rows.append([vadd(vadd(M0, vmul(MD, t)), vadd(vmul((1, 0, 0), rr * cos(rad(a))), vmul(me1, rr * sin(rad(a))))) for a in (-42, -20, 5, 30, 55, 78)])
m.add(modgeo(grid(rows), 1, 0.003), CH)
for t in (0.25, 0.51):
    p = vadd(vadd(M0, vmul(MD, t)), vadd(vmul((1, 0, 0), 0.049 * cos(rad(20))), vmul(me1, 0.049 * sin(rad(20)))))
    m.add(lathe(p, vnorm((cos(rad(20)), sin(rad(20)) * me1[1], sin(rad(20)) * me1[2])), [(0, 0.007), (0.012, 0.007), (0.013, 0.004)], 6), ST)
# 소음기 걸이(몸통 밑으로)
mh = vadd(M0, vmul(MD, 0.33))
m.add(beam(vadd(mh, (-0.02, 0.04, 0)), (0.128, 0.56, -0.5), 0.026, 0.005, up=(1, 0, 0)), FB, bevel=0.0015)
m.add(bolt(vadd(mh, (-0.017, 0.048, 0)), (1, 0.3, 0), 0.007, 0.006), ST)

# ================================================================ 뒤쪽 차대: 축받이 판 · 스윙암 · 완충기 · 흙받기
PV = (0.355, -0.20)
plate = [(0.5, -0.152), (0.5, -0.25), (0.41, -0.255), (0.325, -0.236), (0.314, -0.196), (0.356, -0.156)]
for sx in (-1, 1):
    m.add(loft([poly_yz(plate, sx * 0.111), poly_yz(plate, sx * 0.117)]), FB, bevel=0.002)
    m.add(bolt((sx * 0.117, PV[0], PV[1]), (sx, 0, 0), 0.011, 0.007), ST)
m.add(ptube([(-0.111, PV[0], PV[1]), (0.111, PV[0], PV[1])], 0.017, 10), FB)
for sx in (-1, 1):
    arm = sweep([(sx * 0.098, 0.355, -0.20), (sx * 0.098, 0.337, -0.44), (sx * 0.098, 0.312, -0.70), (sx * 0.098, 0.309, -0.765)],
                rrect2(0.05, 0.022, 0.007, 2), scale=[(1.1, 1), (1.0, 1), (0.82, 1), (0.8, 1)], up=(1, 0, 0))
    m.add(arm, FB)
    m.add(box((sx * 0.1105, WY, ZR - 0.012), (0.004, 0.036, 0.06)), ST, bevel=0.0015)          # 체인 당김 판
    m.add(ptube([(sx * 0.098, WY, -0.765), (sx * 0.098, WY, -0.79)], 0.004, 6), ST)
    m.add(bolt((sx * 0.098, WY, -0.782), (0, 0, -1), 0.0065, 0.006), ST)
m.add(sweep([(-0.09, 0.346, -0.335), (0.09, 0.346, -0.335)], rrect2(0.02, 0.044, 0.006, 2)), FB)
# 뒤 완충기(위는 덮개, 아래는 드러난 용수철)
for sx in (-1, 1):
    T, Bm = (sx * 0.134, 0.70, -0.50), (sx * 0.127, 0.347, -0.665)
    sd_ = vnorm(vsub(Bm, T))
    SL = vlen(vsub(Bm, T))
    m.add(lathe((T[0] - sx * 0.012, T[1], T[2]), (sx, 0, 0), [(0, 0.017), (0.024, 0.017)], 10), ST)
    m.add(bolt((T[0] + sx * 0.012, T[1], T[2]), (sx, 0, 0), 0.009, 0.007), ST)
    m.add(lathe(T, sd_, [(0.012, 0.009), (0.022, 0.022), (0.032, 0.0265), (0.165, 0.0265), (0.168, 0.022)], 12), CH)
    m.add(lathe(T, sd_, [(0.165, 0.013), (SL - 0.03, 0.013)], 8), BP)
    m.add(coil(vadd(T, vmul(sd_, 0.172)), vadd(T, vmul(sd_, SL - 0.04)), 0.0205, 0.0042, 6.5, 10, 4), ST)
    m.add(lathe(T, sd_, [(SL - 0.042, 0.026), (SL - 0.034, 0.026), (SL - 0.026, 0.013), (SL - 0.012, 0.011)], 12), ST)
    m.add(lathe((Bm[0] - sx * 0.011, Bm[1], Bm[2]), (sx, 0, 0), [(0, 0.016), (0.022, 0.016)], 10), ST)
    m.add(bolt((Bm[0] + sx * 0.011, Bm[1], Bm[2]), (sx, 0, 0), 0.008, 0.006), ST)
    m.add(box((sx * 0.107, 0.342, -0.665), (0.02, 0.03, 0.03)), FB, bevel=0.003)                # 스윙암 쪽 귀
# 뒤 흙받기
RSEC = [(-0.07, -0.05), (-0.069, -0.018), (-0.054, -0.003), (-0.028, 0.004), (0.0, 0.006), (0.028, 0.004), (0.054, -0.003), (0.069, -0.018), (0.07, -0.05)]
fender(ZR, 0.345, 62, 150, 9, RSEC, BP, tip0=1.0, tip1=0.7)

# ---- 뒤 제동: 제동 팔 · 당김 막대 · 버팀 막대
m.add(lathe((0.058, 0.292, -0.70), (1, 0, 0), [(0, 0.009), (0.01, 0.009)], 8), ST)
m.add(beam((0.066, 0.292, -0.70), (0.068, 0.234, -0.688), 0.016, 0.004, up=(1, 0, 0)), ST, bevel=0.0015)
m.add(ptube([(0.108, 0.249, -0.062), (0.069, 0.234, -0.67), (0.069, 0.2335, -0.71)], 0.003, 5), ST)
m.add(lathe((0.069, 0.2338, -0.694), (0, 0, -1), [(0, 0.0065), (0.012, 0.0065)], 6), ST)
m.add(coil((0.069, 0.2342, -0.64), (0.069, 0.234, -0.682), 0.0052, 0.0011, 7, 8, 3), ST)
m.add(beam((0.068, 0.35, -0.668), (0.09, 0.332, -0.52), 0.018, 0.004, up=(1, 0, 0)), FB, bevel=0.0015)
for p in ((0.066, 0.35, -0.668), (0.086, 0.332, -0.52)):
    m.add(bolt(p, (1, 0, 0), 0.0065, 0.008), ST)

# ================================================================ 체인 · 톱니
CX = -0.064
F2, R2 = (-0.105, 0.365), (ZR, WY)      # (z, y)
rF, rR = 0.029, 0.089
dz_, dy_ = R2[0] - F2[0], R2[1] - F2[1]
DD = math.hypot(dz_, dy_)
phi = math.atan2(dy_, dz_)
beta = math.acos((rF - rR) / DD)
path = []
def cpt(c, r, a):
    return (c[0] + r * cos(a), c[1] + r * sin(a))
nu, nl = phi - beta, phi + beta   # 뒤를 보는 방향 기준: 위쪽·아래쪽 접선의 법선 각
if cpt(F2, rF, nu)[1] < cpt(F2, rF, nl)[1]:
    nu, nl = nl, nu
path.append(cpt(F2, rF, nu))
N_ = 60
for i in range(N_ + 1):      # 뒤 톱니를 돌아 아래로
    a0, a1 = nu, nl
    d_ = (a1 - a0)
    while d_ > pi: d_ -= 2 * pi
    while d_ < -pi: d_ += 2 * pi
    # 뒤쪽(phi 방향)을 지나가도록
    mid = a0 + d_ / 2
    if cos(mid - phi) < 0:
        d_ = d_ - 2 * pi if d_ > 0 else d_ + 2 * pi
    path.append(cpt(R2, rR, a0 + d_ * i / N_))
for i in range(N_ // 3 + 1):   # 앞 톱니를 돌아 위로
    a0, a1 = nl, nu
    d_ = (a1 - a0)
    while d_ > pi: d_ -= 2 * pi
    while d_ < -pi: d_ += 2 * pi
    mid = a0 + d_ / 2
    if cos(mid - phi) > 0:
        d_ = d_ - 2 * pi if d_ > 0 else d_ + 2 * pi
    path.append(cpt(F2, rF, a0 + d_ * i / (N_ // 3)))
# 길이로 다시 나눠 마디마다 작은 판을 놓는다(안쪽·바깥쪽 마디가 번갈아)
segs = [math.hypot(path[i + 1][0] - path[i][0], path[i + 1][1] - path[i][1]) for i in range(len(path) - 1)]
tot = sum(segs)
nl_ = int(round(tot / 0.0127 / 2)) * 2
def at(s):
    s = s % tot
    for i, L in enumerate(segs):
        if s <= L:
            t = s / L if L > 0 else 0
            return (path[i][0] + (path[i + 1][0] - path[i][0]) * t, path[i][1] + (path[i + 1][1] - path[i][1]) * t)
        s -= L
    return path[-1]
pitch = tot / nl_
for k in range(nl_):
    a_, b_ = at(k * pitch - pitch * 0.12), at((k + 1) * pitch + pitch * 0.12)
    outer = (k % 2 == 0)
    m.add(sweep([(CX, a_[1], a_[0]), (CX, b_[1], b_[0])], rect(0.0095 if outer else 0.008, 0.0125 if outer else 0.0075), up=(1, 0, 0)), CHN)
CH_TOP = (path[0], path[1])   # 위쪽 직선(앞→뒤)


def gear(c, r_in, r_out, teeth, th, hub_r):
    ring0, ring1 = [], []
    for i in range(teeth * 2):
        a = 2 * pi * i / (teeth * 2)
        r = r_out if i % 2 == 0 else r_in
        ring0.append((c[0] - th / 2, c[1] + r * sin(a), c[2] + r * cos(a)))
        ring1.append((c[0] + th / 2, c[1] + r * sin(a), c[2] + r * cos(a)))
    m.add(loft([ring0, ring1]), ST, flat=True)
    m.add(lathe((c[0] - th / 2 - 0.003, c[1], c[2]), (1, 0, 0), [(0, hub_r), (th + 0.006, hub_r)], 12), ST)


gear((CX, WY, ZR), rR - 0.0045, rR + 0.0035, 36, 0.004, 0.05)
for k in range(4):
    a = rad(90 * k + 30)
    m.add(bolt((CX - 0.005, WY + 0.04 * sin(a), ZR + 0.04 * cos(a)), (-1, 0, 0), 0.006, 0.005), ST)
# 체인 윗덮개(얇은 철판) + 스윙암에 묶는 귀
g0 = (CX, CH_TOP[1][1] + 0.016, CH_TOP[1][0] + 0.08)
g1 = (CX, CH_TOP[0][1] + 0.02, CH_TOP[0][0] - 0.05)
USEC = [(0.006, -0.016), (0.006, 0.016), (-0.016, 0.016), (-0.016, 0.014), (0.004, 0.014), (0.004, -0.014), (-0.016, -0.014), (-0.016, -0.016)]
g0 = lerp(g1, g0, 0.62)
m.add(sweep([g0, lerp(g0, g1, 0.5), g1], USEC, up=(1, 0, 0)), FB, flat=True)
for t in (0.2, 0.8):
    p = lerp(g0, g1, t)
    q = (-0.098, 0.34 - 0.03 * (1 - t), p[2])
    m.add(beam((p[0] - 0.018, p[1] - 0.006, p[2]), q, 0.016, 0.003, up=(0, 0, 1)), FB)

# ================================================================ 발판 · 변속 발판 · 제동 발판 · 시동 발걸이 · 받침
m.add(sweep([(-0.1, 0.268, -0.02), (0.1, 0.268, -0.02)], rrect2(0.07, 0.02, 0.005, 2)), FB)
m.add(ptube([(-0.275, 0.265, -0.02), (0.275, 0.265, -0.02)], 0.011, 8), FB)
peg = [(0, 0.017), (0.004, 0.02)]
for k in range(4):
    peg += [(0.008 + k * 0.024, 0.02), (0.014 + k * 0.024, 0.0165), (0.026 + k * 0.024, 0.0165)]
peg += [(0.104, 0.02), (0.108, 0.02), (0.111, 0.014)]
m.add(lathe((0.168, 0.265, -0.02), (1, 0, 0), peg, 8), RB, mirror=True)
# 변속 발판(왼쪽, 앞꿈치·뒤꿈치로 밟는 시소 모양)
m.add(ptube([(-0.1, 0.312, -0.07), (-0.176, 0.312, -0.07)], 0.009, 8), ST)
m.add(ptube(smooth([(-0.172, 0.312, -0.07), (-0.2, 0.303, 0.02), (-0.214, 0.3, 0.118)], 3), 0.0068, 6), ST)
m.add(ptube(smooth([(-0.172, 0.312, -0.07), (-0.2, 0.318, -0.12), (-0.214, 0.324, -0.165)], 3), 0.0068, 6), ST)
for z_, y_ in ((0.118, 0.3), (-0.165, 0.324)):
    m.add(lathe((-0.21, y_, z_), (-1, 0, 0), [(0, 0.008), (0.006, 0.0115), (0.058, 0.0115), (0.062, 0.008)], 8), RB)
# 제동 발판(오른쪽) + 뒤로 가는 당김 막대의 지렛대
m.add(lathe((0.112, 0.262, -0.045), (1, 0, 0), [(0, 0.012), (0.05, 0.012)], 8), ST)
m.add(ptube(smooth([(0.158, 0.262, -0.045), (0.2, 0.252, 0.03), (0.236, 0.27, 0.108)], 3), 0.007, 6), ST)
m.add(box((0.252, 0.274, 0.118), (0.052, 0.008, 0.036)), ST, bevel=0.002)
m.add(beam((0.118, 0.262, -0.045), (0.108, 0.247, -0.066), 0.014, 0.005, up=(1, 0, 0)), ST)
# 시동 발걸이(오른쪽)
m.add(lathe((0.16, 0.352, -0.128), (1, 0, 0), [(0, 0.014), (0.014, 0.014), (0.016, 0.01)], 8), ST)
m.add(ptube(smooth([(0.172, 0.352, -0.128), (0.2, 0.36, -0.134), (0.218, 0.46, -0.19), (0.218, 0.532, -0.228)], 3), [0.0085] * 7 + [0.0075, 0.007, 0.007], 6), CH)
m.add(lathe((0.212, 0.535, -0.229), (1, 0, 0), [(0, 0.009), (0.004, 0.0125), (0.07, 0.0125), (0.074, 0.009)], 8), RB)
# 옆 받침(왼쪽). 왼쪽으로 9° 기울면 발판 밑면이 바닥에 닿는다: 밑면 y = -x·tan 9°
T9 = math.tan(LEAN)
m.add(box((-0.118, 0.258, -0.078), (0.03, 0.03, 0.03)), FB, bevel=0.004)
m.add(bolt((-0.118, 0.258, -0.06), (0, 0, 1), 0.008, 0.006), ST)
sf = (-0.3, 0.3 * T9 + 0.006, -0.158)
m.add(ptube([(-0.124, 0.254, -0.082), (-0.21, 0.155, -0.12), sf], [0.0105, 0.01, 0.0095], 8), FB)
fa, fb_ = (-0.268, 0.268 * T9 + 0.003, -0.16), (-0.338, 0.338 * T9 + 0.003, -0.16)
m.add(sweep([fa, fb_], rrect2(0.056, 0.006, 0.002, 1)), FB)
m.add(coil((-0.175, 0.2, -0.112), (-0.108, 0.285, -0.16), 0.0055, 0.0013, 10, 6, 3), ST)
# 가운데 받침(접혀 올라간 상태)
for sx in (-1, 1):
    m.add(ptube([(sx * 0.088, 0.25, -0.165), (sx * 0.118, 0.212, -0.3), (sx * 0.138, 0.198, -0.405)], 0.0105, 8), FB)
    m.add(sweep([(sx * 0.12, 0.196, -0.405), (sx * 0.16, 0.196, -0.405)], rrect2(0.045, 0.006, 0.002, 1)), FB)
m.add(ptube([(-0.095, 0.25, -0.165), (0.095, 0.25, -0.165)], 0.012, 8), FB)
m.add(ptube([(-0.115, 0.215, -0.29), (0.115, 0.215, -0.29)], 0.008, 6), FB)
for sx in (-1, 1):
    m.add(beam((sx * 0.07, 0.25, -0.165), (sx * 0.07, 0.305, -0.2), 0.03, 0.005, up=(1, 0, 0)), FB)

# ================================================================ 짐받이 + 배달통
RY = 0.80
def round_loop(hw, z0, z1, r, seg=4):
    pts = []
    for cx, cz, a0 in ((hw - r, z0 - r, 0), (-hw + r, z0 - r, 90), (-hw + r, z1 + r, 180), (hw - r, z1 + r, 270)):
        for k in range(seg + 1):
            a = rad(a0 + 90 * k / seg)
            pts.append((cx + r * cos(a), RY, cz + r * sin(a)))
    return pts
lp = round_loop(0.137, -0.498, -0.992, 0.035)
m.add(ptube(lp + [lp[0], lp[1]], 0.0075, 6, caps=False), FB)
for z_ in (-0.62, -0.745, -0.87):
    m.add(ptube([(-0.137, RY, z_), (0.137, RY, z_)], 0.006, 6), FB)
for sx in (-1, 1):
    m.add(ptube([(sx * 0.137, RY, -0.535), (sx * 0.137, 0.74, -0.515), (sx * 0.136, 0.703, -0.502)], 0.007, 6), FB)       # 앞다리 → 완충기 윗나사
    m.add(ptube([(sx * 0.105, RY, -0.90), (sx * 0.085, 0.76, -0.895), (sx * 0.062, 0.728, -0.89)], 0.007, 6), FB)          # 뒷다리 → 몸통 꼬리
    m.add(bolt((sx * 0.066, 0.738, -0.89), vnorm((sx, 0.6, 0)), 0.007, 0.006), ST)
# 합판 받침
m.add(box((0, 0.8165, -0.745), (0.43, 0.018, 0.47)), WOOD, bevel=0.003)
BXZ = -0.745
B0 = 0.8255
box_r = [rr_y(0, B0, BXZ, 0.186, 0.193, 0.03), rr_y(0, B0 + 0.014, BXZ, 0.199, 0.206, 0.034), rr_y(0, 1.158, BXZ, 0.213, 0.219, 0.036),
         rr_y(0, 1.161, BXZ, 0.221, 0.227, 0.038), rr_y(0, 1.187, BXZ, 0.221, 0.227, 0.038)]
m.add(loft(box_r), BOX)
lid_r = [rr_y(0, 1.187, BXZ, 0.229, 0.235, 0.042), rr_y(0, 1.217, BXZ, 0.23, 0.236, 0.042), rr_y(0, 1.23, BXZ, 0.222, 0.228, 0.04),
         rr_y(0, 1.236, BXZ, 0.2, 0.206, 0.034)]
m.add(loft(lid_r), BOX)
LIDTOP = 1.236
# 경첩(앞쪽 = 운전자 등 쪽) · 걸쇠(뒤쪽)
for sx in (-1, 1):
    m.add(ptube([(sx * 0.15, 1.19, BXZ + 0.2395), (sx * 0.095, 1.19, BXZ + 0.2395)], 0.0065, 8), ST)
    m.add(box((sx * 0.1225, 1.166, BXZ + 0.2285), (0.05, 0.04, 0.004)), ST, bevel=0.001)
    m.add(box((sx * 0.1225, 1.207, BXZ + 0.2375), (0.05, 0.026, 0.004)), ST, bevel=0.001)
m.add(box((0, 1.198, BXZ - 0.2385), (0.036, 0.05, 0.004)), ST, bevel=0.001)
m.add(box((0, 1.15, BXZ - 0.2295), (0.03, 0.03, 0.004)), ST, bevel=0.001)
m.add(ptube([(-0.008, 1.152, BXZ - 0.231), (-0.008, 1.152, BXZ - 0.244), (0.008, 1.152, BXZ - 0.244), (0.008, 1.152, BXZ - 0.231)], 0.0025, 5), ST)
# 뚜껑을 눌러 묶은 고무줄(걸쇠가 헐거워서): 짐받이 앞 가로대 → 뚜껑 위 → 뒤 가로대
SX_ = 0.108
strap = [(0.803, -0.4915), (0.83, -0.5035), (1.21, -0.5075), (LIDTOP + 0.0045, -0.5135), (LIDTOP + 0.006, -0.62), (LIDTOP + 0.006, -0.87),
         (LIDTOP + 0.0045, -0.9765), (1.21, -0.9825), (0.83, -0.9885), (0.803, -0.9985)]
m.add(sweep([(SX_, y, z) for y, z in strap], rect(0.0045, 0.024), up=(1, 0, 0)), RB, bevel=0.001)
for z_ in (-0.494, -0.996):   # 쇠 갈고리
    m.add(ptube([(SX_, 0.81, z_), (SX_, 0.798, z_ + (0.011 if z_ > -0.7 else -0.011)), (SX_, 0.787, z_), (SX_, 0.793, z_ - (0.009 if z_ > -0.7 else -0.009))], 0.0028, 5), ST)

# ================================================================ 후미등 · 번호판 · 뒤 깜빡이
th = [sell(0, 0.60, -0.918, 0.034, 0.026, 20, 3.5), sell(0, 0.60, -0.94, 0.054, 0.04, 20, 3.5), sell(0, 0.60, -0.983, 0.058, 0.043, 20, 3.5)]
m.add(loft(th), BP)
m.add(box((0, 0.575, -0.93), (0.06, 0.06, 0.04)), BP, bevel=0.006)        # 흙받기에 얹는 받침
tl = [sell(0, 0.60, -0.983, 0.053, 0.038, 20, 3.5), sell(0, 0.60, -0.992, 0.052, 0.037, 20, 3.4), sell(0, 0.60, -0.999, 0.047, 0.033, 20, 3.2),
      sell(0, 0.60, -1.004, 0.037, 0.025, 20, 3.0), sell(0, 0.60, -1.0065, 0.02, 0.013, 20, 2.6)]
m.add(loft(tl), LT, part="TailLamp")
PN = (0.0, sin(rad(15)), -cos(rad(15)))      # 번호판이 바라보는 쪽(뒤·살짝 위)
PW_ = (0.0, cos(rad(15)), sin(rad(15)))      # 번호판 위쪽
PC = (0.0, 0.468, -1.05)
m.add(sweep([vadd(PC, vmul(PW_, -0.0575)), vadd(PC, vmul(PW_, 0.0575))], rect(0.003, 0.21), up=(1, 0, 0)), PLATE)
m.add(sweep([vadd(vadd(PC, vmul(PW_, -0.06)), vmul(PN, -0.004)), vadd(vadd(PC, vmul(PW_, 0.075)), vmul(PN, -0.004))], rect(0.004, 0.12), up=(1, 0, 0)), FB)
m.add(beam((0, 0.565, -0.955), vadd(vadd(PC, vmul(PW_, 0.07)), vmul(PN, -0.006)), 0.07, 0.005, up=(1, 0, 0)), FB)
for sx in (-1, 1):
    m.add(bolt(vadd(PC, (sx * 0.08, 0.0575 * PW_[1] - 0.012, 0.0575 * PW_[2] - 0.004)), PN, 0.006, 0.004), ST)
    m.add(ptube([(sx * 0.05, 0.60, -0.95), (sx * 0.118, 0.60, -0.952)], 0.006, 6), BP)
    m.add(lathe((sx * 0.13, 0.60, -0.928), (0, 0, -1), [(0, 0.01), (0.012, 0.026), (0.032, 0.029)], 12), BP)
    m.add(lathe((sx * 0.13, 0.60, -0.96), (0, 0, -1), [(0, 0.029), (0.008, 0.028), (0.015, 0.023), (0.021, 0.013), (0.023, 0.004)], 16), AM)

ob = m.build("BikeBake")
print("[tris] 전체", tri_count(ob), flush=True)
# 재질별 삼각형 수(예산 확인)
cnt = {}
ob.data.calc_loop_triangles()
for t in ob.data.loop_triangles:
    nm = m.mat_names[t.material_index]
    cnt[nm] = cnt.get(nm, 0) + 1
print("[tris] 재질별", json.dumps(cnt, ensure_ascii=False), flush=True)
# 받침 확인: 왼쪽으로 9° 기울였을 때 가장 낮은 점(0에 가까워야 한다)
ys = [(v.co.x * -1) * sin(LEAN) + v.co.z * cos(LEAN) for v in ob.data.vertices]      # Blender x = -Unity x, z = Unity y
print("[lean] 기울였을 때 최저 높이 %.4f (받침 발 밑면 %.4f)" % (min(ys), fa[0] * sin(LEAN) + (fa[1] - 0.003) * cos(LEAN)), flush=True)


# ================================================================ 재질
def dotc(vec, c):
    n = N("ShaderNodeVectorMath", operation="DOT_PRODUCT")
    sp_lib.NT.links.new(vec, n.inputs[0])
    n.inputs[1].default_value = c
    return n.outputs["Value"]


def stretch_noise(tc, sv, scale, detail=3.0, rough=0.5):
    """축마다 다르게 늘인 잡음(긁힌 줄·흘러내린 때)"""
    mp = N("ShaderNodeVectorMath", operation="MULTIPLY")
    sp_lib.NT.links.new(tc, mp.inputs[0])
    mp.inputs[1].default_value = sv
    return noise(mp.outputs[0], scale, detail, rough)


def band(v, lo, hi, soft=0.002):
    return M("MULTIPLY", sstep(v, lo - soft, lo + soft), M("SUBTRACT", 1.0, sstep(v, hi - soft, hi + soft)))


def scratches(c, amount=1.0, colr=(0.42, 0.40, 0.38)):
    """길이 방향으로 길게 긁힌 줄: 속 도장/쇠가 드러난다"""
    n = stretch_noise(c["tc"], (170.0, 0.9, 170.0), 2.0, 0.0, 0.5)
    line = M("SUBTRACT", 1.0, sstep(M("ABSOLUTE", M("SUBTRACT", n, 0.5)), 0.0, 0.009))
    where = sstep(c["n1"], 0.62 - 0.2 * amount, 0.9)
    k = M("MULTIPLY", M("MULTIPLY", line, where), 0.75, clamp=True)
    c["base"] = mixc(k, c["base"], col(colr))
    c["rough"] = mixf(k, c["rough"], 0.55)
    c["height"] = M("SUBTRACT", c["height"], M("MULTIPLY", k, 0.5))
    return k


def paint_hook(c):
    x, y, z = sepxyz(c["tc"])
    nz = sepxyz(c["geo"].outputs["Normal"])[2]
    # 햇볕에 바랜 윗면
    fade = M("MULTIPLY", sstep(nz, 0.2, 0.9), M("ADD", 0.35, M("MULTIPLY", c["n1"], 0.4)))
    c["base"] = mixc(fade, c["base"], col((0.47, 0.13, 0.10)))
    c["rough"] = M("ADD", c["rough"], M("MULTIPLY", fade, 0.25), clamp=True)
    scratches(c, 0.8)


def body_hook(c):
    paint_hook(c)
    x, y, z = sepxyz(c["tc"])
    nx = sepxyz(c["geo"].outputs["Normal"])[0]
    # 옆 덮개 자리: 색이 다른 긴 타원 판 + 둘레 홈 (y = -Unity z)
    u = M("DIVIDE", M("SUBTRACT", y, 0.25), 0.165)
    v = M("DIVIDE", M("SUBTRACT", z, M("ADD", 0.592, M("MULTIPLY", M("SUBTRACT", y, 0.25), 0.2))), 0.052)
    d = M("ADD", M("POWER", M("ABSOLUTE", u), 4.0), M("POWER", M("ABSOLUTE", v), 4.0))
    side = sstep(M("ABSOLUTE", nx), 0.45, 0.6)
    inside = M("MULTIPLY", M("SUBTRACT", 1.0, sstep(d, 0.92, 1.0)), side)
    groove = M("MULTIPLY", band(d, 0.9, 1.12, 0.05), side)
    c["base"] = mixc(inside, c["base"], scalec(col((0.62, 0.58, 0.46)), M("ADD", 0.82, M("MULTIPLY", c["n2"], 0.25))))
    c["base"] = mixc(groove, c["base"], col((0.03, 0.025, 0.02)))
    c["height"] = M("SUBTRACT", c["height"], M("MULTIPLY", groove, 1.6))
    c["nochip"] = M("MULTIPLY", inside, 0.6)
    # 판 안의 통풍 틈 셋
    slot = M("MULTIPLY", M("MULTIPLY", band(u, 0.15, 0.7, 0.01), M("LESS_THAN", M("FRACT", M("MULTIPLY", v, 2.4)), 0.3)), M("MULTIPLY", inside, band(v, -0.55, 0.6, 0.01)))
    c["base"] = mixc(slot, c["base"], col((0.02, 0.02, 0.02)))
    c["height"] = M("SUBTRACT", c["height"], M("MULTIPLY", slot, 1.8))


def shield_hook(c):
    x, y, z = sepxyz(c["tc"])
    # 누렇게 뜬 플라스틱 + 바닥에서 튄 흙 + 세로로 흘러내린 얼룩
    c["base"] = mixc(M("MULTIPLY", c["n1"], 0.55), c["base"], col((0.56, 0.47, 0.27)))
    mud = M("MULTIPLY", sstep(z, 0.5, 0.27), M("ADD", 0.25, M("MULTIPLY", c["n4"], 0.75)), clamp=True)
    c["base"] = mixc(M("MULTIPLY", mud, 0.75), c["base"], col((0.14, 0.11, 0.08)))
    c["rough"] = mixf(mud, c["rough"], 0.85)
    run = sstep(stretch_noise(c["tc"], (30.0, 30.0, 1.6), 2.0, 3.0, 0.6), 0.56, 0.72)
    c["base"] = mixc(M("MULTIPLY", run, 0.4), c["base"], col((0.2, 0.17, 0.12)))
    k = scratches(c, 0.6, (0.80, 0.78, 0.72))


def tire_hook(c):
    x, y, z = sepxyz(c["tc"])
    cy_ = mixf(M("LESS_THAN", y, 0.0), -ZR, -ZF)       # Blender y = -Unity z
    dy, dz = M("SUBTRACT", y, cy_), M("SUBTRACT", z, WY)
    ang = M("ARCTAN2", dz, dy)
    rr = M("SQRT", M("ADD", M("MULTIPLY", dy, dy), M("MULTIPLY", dz, dz)))
    ax = M("ABSOLUTE", x)
    # 비스듬한 홈(가운데에서 바깥으로 갈수록 뒤로 밀린다) + 가운데 가는 홈
    t = M("FRACT", M("ADD", M("MULTIPLY", ang, 40 / (2 * pi)), M("MULTIPLY", ax, 22.0)))
    groove = M("MULTIPLY", M("LESS_THAN", t, 0.3), M("GREATER_THAN", ax, 0.007))
    t2 = M("FRACT", M("ADD", M("MULTIPLY", ang, 40 / (2 * pi)), 0.5))
    groove = M("MAXIMUM", groove, M("MULTIPLY", M("LESS_THAN", t2, 0.22), M("LESS_THAN", ax, 0.0045)))
    groove = M("MULTIPLY", groove, M("GREATER_THAN", rr, 0.288))
    c["height"] = M("MULTIPLY", groove, -3.5)
    c["base"] = scalec(c["base"], M("SUBTRACT", 1.0, M("MULTIPLY", groove, 0.55)))
    # 옆면: 도드라진 테 두 줄 + 글씨 자리처럼 보이는 잔 돋을새김
    ring = M("ADD", band(rr, 0.2445, 0.2465, 0.0005), band(rr, 0.2775, 0.2795, 0.0005))
    lett = M("MULTIPLY", band(rr, 0.254, 0.268, 0.0008), M("MULTIPLY", M("LESS_THAN", M("FRACT", M("MULTIPLY", ang, 34.0)), 0.6), M("LESS_THAN", M("FRACT", M("MULTIPLY", ang, 1.9)), 0.3)))
    c["height"] = M("ADD", c["height"], M("ADD", M("MULTIPLY", ring, 1.2), M("MULTIPLY", lett, 0.9)))
    # 닳은 접지면은 조금 더 밝고 먼지가 낀다
    tread = sstep(rr, 0.296, 0.306)
    c["base"] = mixc(M("MULTIPLY", tread, M("MULTIPLY", c["n4"], 0.5)), c["base"], col((0.10, 0.09, 0.08)))


def seat_hook(c):
    x, y, z = sepxyz(c["tc"])
    nz = sepxyz(c["geo"].outputs["Normal"])[2]
    v = N("ShaderNodeTexVoronoi")
    sp_lib.NT.links.new(c["tc"], v.inputs["Vector"])
    v.inputs["Scale"].default_value = 300.0
    c["height"] = M("MULTIPLY", v.outputs["Distance"], 1.0)
    # 엉덩이 자리는 닳아 번들거리고 색이 빠졌다
    worn_ = M("MULTIPLY", M("MULTIPLY", sstep(nz, 0.5, 0.95), band(y, 0.05, 0.36, 0.06)), M("ADD", 0.4, M("MULTIPLY", c["n1"], 0.6)))
    c["base"] = mixc(M("MULTIPLY", worn_, 0.6), c["base"], col((0.085, 0.075, 0.068)))
    c["rough"] = mixf(worn_, c["rough"], 0.3)
    # 옆 솔기(바느질 자국 두 줄)
    seam = M("MULTIPLY", band(z, 0.7015, 0.7045, 0.0006), M("LESS_THAN", M("FRACT", M("MULTIPLY", y, 130.0)), 0.62))
    c["height"] = M("ADD", c["height"], M("MULTIPLY", seam, 1.6))
    c["base"] = mixc(M("MULTIPLY", seam, 0.5), c["base"], col((0.12, 0.11, 0.1)))
    # 찢어져 속 스펀지가 보이는 자리(왼쪽 뒤) — 잡음으로 가장자리가 들쭉날쭉
    du = M("DIVIDE", M("SUBTRACT", y, 0.40), 0.07)
    dv = M("DIVIDE", M("SUBTRACT", x, 0.075), 0.03)      # Blender x = -Unity x → 왼쪽
    d = M("ADD", M("ADD", M("MULTIPLY", du, du), M("MULTIPLY", dv, dv)), M("MULTIPLY", M("SUBTRACT", c["n2"], 0.5), 0.9))
    tear = M("MULTIPLY", M("SUBTRACT", 1.0, sstep(d, 0.55, 0.7)), sstep(nz, 0.3, 0.6))
    lip = M("MULTIPLY", band(d, 0.6, 0.95, 0.08), sstep(nz, 0.3, 0.6))
    c["base"] = mixc(tear, c["base"], scalec(col((0.50, 0.38, 0.14)), M("ADD", 0.6, M("MULTIPLY", c["n3"], 0.7))))
    c["rough"] = mixf(tear, c["rough"], 0.95)
    c["height"] = M("ADD", M("SUBTRACT", c["height"], M("MULTIPLY", tear, 2.2)), M("MULTIPLY", lip, 1.2))
    # 다른 찢어진 데는 회색 천 테이프를 두 줄 붙였다(앞 오른쪽, 비스듬히)
    tu = M("ADD", M("MULTIPLY", y, 0.94), M("MULTIPLY", x, 0.34))
    tape = M("MULTIPLY", M("MAXIMUM", band(tu, 0.105, 0.153, 0.0012), band(tu, 0.163, 0.207, 0.0012)), M("MULTIPLY", sstep(x, 0.012, 0.008), sstep(z, 0.705, 0.712)))
    c["base"] = mixc(tape, c["base"], scalec(col((0.17, 0.18, 0.19)), M("ADD", 0.7, M("MULTIPLY", c["n3"], 0.5))))
    c["rough"] = mixf(tape, c["rough"], 0.45)
    wr = stretch_noise(c["tc"], (4.0, 60.0, 4.0), 2.0, 2.0, 0.5)
    c["height"] = M("ADD", M("MULTIPLY", c["height"], M("SUBTRACT", 1.0, tape)), M("MULTIPLY", tape, M("ADD", 1.4, M("MULTIPLY", wr, 1.2))))


def box_hook(c):
    x, y, z = sepxyz(c["tc"])
    nrm = sepxyz(c["geo"].outputs["Normal"])
    # 누렇게 바랜 정도가 면마다 다르고, 빗물이 흘러내린 때가 세로로 진다
    c["base"] = mixc(M("MULTIPLY", c["n1"], 0.5), c["base"], col((0.60, 0.53, 0.36)))
    run = sstep(stretch_noise(c["tc"], (34.0, 34.0, 1.2), 2.0, 3.0, 0.6), 0.5, 0.75)
    top_dirty = sstep(z, 0.95, 1.19)
    c["base"] = mixc(M("MULTIPLY", run, M("ADD", 0.18, M("MULTIPLY", top_dirty, 0.32))), c["base"], col((0.16, 0.13, 0.09)))
    low = M("MULTIPLY", sstep(z, 0.93, 0.83), M("ADD", 0.3, M("MULTIPLY", c["n4"], 0.6)))
    c["base"] = mixc(M("MULTIPLY", low, 0.55), c["base"], col((0.15, 0.12, 0.09)))
    # 옆면 글씨: 오른쪽(+X Unity = Blender x<0)은 뒤→앞, 왼쪽은 앞→뒤로 읽힌다
    z0, z1, y0, y1 = -0.932, -0.558, 0.888, 1.12
    onside = M("GREATER_THAN", M("ABSOLUTE", nrm[0]), 0.8)
    u_r = M("DIVIDE", M("SUBTRACT", M("MULTIPLY", y, -1.0), z0), z1 - z0)
    u_l = M("DIVIDE", M("ADD", y, z1), z1 - z0)
    u = mixf(M("LESS_THAN", x, 0.0), u_l, u_r)
    v = M("DIVIDE", M("SUBTRACT", z, y0), y1 - y0)
    dc, da = image_decal(c, os.path.join(ART, "_decal_box_side.png"), u, v, onside)
    c["base"] = mixc(da, c["base"], dc)
    c["height"] = M("ADD", c["height"], M("MULTIPLY", da, 0.5))
    c["rough"] = mixf(da, c["rough"], 0.42)
    # 뒷면: 떼다 만 스티커 자국
    onrear = M("GREATER_THAN", nrm[1], 0.8)
    u2 = M("DIVIDE", M("ADD", M("MULTIPLY", x, -1.0), 0.195), 0.26)
    v2 = M("DIVIDE", M("SUBTRACT", z, 0.875), 0.25)
    dc2, da2 = image_decal(c, os.path.join(ART, "_decal_box_rear.png"), u2, v2, onrear)
    c["base"] = mixc(da2, c["base"], dc2)
    c["height"] = M("ADD", c["height"], M("MULTIPLY", sstep(da2, 0.6, 0.9), 0.9))
    c["rough"] = mixf(da2, c["rough"], 0.8)
    rib = M("ADD", band(z, 0.846, 0.858, 0.003), band(z, 1.132, 1.146, 0.003))
    c["height"] = M("ADD", c["height"], M("MULTIPLY", rib, 1.6))
    c["base"] = mixc(M("MULTIPLY", band(z, 0.84, 0.846, 0.002), 0.5), c["base"], col((0.2, 0.17, 0.12)))
    scratches(c, 0.5, (0.78, 0.76, 0.70))
    # 모서리 아래 긁혀 까진 자리
    scuff = M("MULTIPLY", M("MULTIPLY", c["edge"], sstep(c["n2"], 0.4, 0.7)), 0.8)
    c["base"] = mixc(scuff, c["base"], col((0.24, 0.22, 0.18)))


def alu_hook(c):
    x, y, z = sepxyz(c["tc"])
    # 엔진 아래쪽·이음매에 눌어붙은 기름때(검고 번들거린다)
    oil = M("MULTIPLY", sstep(z, 0.5, 0.28), sstep(M("ADD", c["n1"], M("MULTIPLY", c["cav"], 0.8)), 0.35, 0.85), clamp=True)
    eng = M("MULTIPLY", band(y, -0.42, 0.25, 0.04), M("LESS_THAN", z, 0.56))        # 엔진 둘레만(바퀴 허브·포크는 빼고)
    oil = M("MULTIPLY", oil, eng)
    c["base"] = mixc(M("MULTIPLY", oil, 0.85), c["base"], col((0.018, 0.015, 0.012)))
    c["rough"] = mixf(oil, c["rough"], 0.28)
    c["metal"] = mixf(oil, c["metal"], 0.25)
    # 흰 녹(알루미늄 부식) 얼룩
    wh = M("MULTIPLY", sstep(c["n4"], 0.62, 0.85), M("SUBTRACT", 1.0, oil))
    c["base"] = mixc(M("MULTIPLY", wh, 0.5), c["base"], col((0.62, 0.62, 0.6)))
    c["rough"] = mixf(wh, c["rough"], 0.75)
    c["metal"] = mixf(wh, c["metal"], 0.55)


def exhaust_hook(c):
    x, y, z = sepxyz(c["tc"])
    hot = sstep(y, -0.05, -0.3)     # 엔진 가까운 굽은 관은 열로 변색
    c["base"] = mixc(M("MULTIPLY", hot, c["n4"]), c["base"], col((0.17, 0.13, 0.27)))
    c["base"] = mixc(M("MULTIPLY", hot, M("MULTIPLY", M("SUBTRACT", 1.0, c["n4"]), 0.8)), c["base"], col((0.42, 0.27, 0.09)))
    soot = sstep(y, 0.93, 1.0)      # 꼬리 관 둘레 그을음
    c["base"] = mixc(soot, c["base"], col((0.012, 0.012, 0.012)))
    c["rough"] = mixf(soot, c["rough"], 0.9)
    c["metal"] = mixf(soot, c["metal"], 0.1)
    c["rustadd"] = M("MULTIPLY", sstep(y, 0.2, 0.7), 0.12)


def chrome_hook(c):
    # 크롬이 들떠 생긴 점녹과 뿌연 얼룩
    pit = sstep(noise(c["tc"], 140.0, 2.0, 0.5, 4.2), 0.66, 0.74)
    k = M("MULTIPLY", pit, sstep(c["n1"], 0.3, 0.7))
    c["base"] = mixc(k, c["base"], col((0.2, 0.09, 0.035)))
    c["rough"] = mixf(k, M("ADD", c["rough"], M("MULTIPLY", c["n1"], 0.16)), 0.8)
    c["metal"] = mixf(k, c["metal"], 0.2)
    c["height"] = M("ADD", c["height"], M("MULTIPLY", k, 0.4))


def plate_hook(c):
    nrm = c["geo"].outputs["Normal"]
    u = M("DIVIDE", M("ADD", M("MULTIPLY", sepxyz(c["tc"])[0], -1.0), 0.105), 0.21)
    off = N("ShaderNodeVectorMath", operation="SUBTRACT")
    sp_lib.NT.links.new(c["tc"], off.inputs[0])
    off.inputs[1].default_value = tuple(U2B(PC))
    v = M("ADD", M("DIVIDE", dotc(off.outputs[0], tuple(U2B(PW_))), 0.115), 0.5)
    dc, da = image_decal(c, os.path.join(ART, "_decal_plate.png"), u, v, M("GREATER_THAN", dotc(nrm, tuple(U2B(PN))), 0.9))
    c["base"] = mixc(da, c["base"], scalec(dc, M("ADD", 0.72, M("MULTIPLY", c["n2"], 0.3))))


def gauge_hook(c):
    off = N("ShaderNodeVectorMath", operation="SUBTRACT")
    sp_lib.NT.links.new(c["tc"], off.inputs[0])
    off.inputs[1].default_value = tuple(U2B(GC))
    u = M("ADD", M("DIVIDE", dotc(off.outputs[0], (-1.0, 0.0, 0.0)), 0.0736), 0.5)
    v = M("ADD", M("DIVIDE", dotc(off.outputs[0], tuple(U2B(GW))), 0.0736), 0.5)
    dc, da = image_decal(c, os.path.join(ART, "_decal_gauge.png"), u, v, None)
    c["base"] = mixc(da, c["base"], scalec(dc, M("ADD", 0.6, M("MULTIPLY", c["n1"], 0.35))))


def lens_hook(c):
    x, y, z = sepxyz(c["tc"])
    c["height"] = M("MULTIPLY", M("SINE", M("MULTIPLY", x, 460.0)), 0.6)


def taillens_hook(c):
    x, y, z = sepxyz(c["tc"])
    g = M("MULTIPLY", M("SINE", M("MULTIPLY", x, 520.0)), M("SINE", M("MULTIPLY", z, 520.0)))
    c["height"] = M("MULTIPLY", g, 0.7)


def wood_hook(c):
    g = stretch_noise(c["tc"], (3.0, 60.0, 60.0), 2.0, 3.0, 0.6)
    c["base"] = mixc(sstep(g, 0.35, 0.7), c["base"], col((0.2, 0.12, 0.055)))
    c["height"] = M("MULTIPLY", g, 0.8)
    wet = sstep(c["n1"], 0.5, 0.8)
    c["base"] = mixc(M("MULTIPLY", wet, 0.5), c["base"], col((0.07, 0.05, 0.035)))


def bag_hook(c):
    w1 = noise(c["tc"], 22.0, 2.0, 0.5, 2.0)
    w2 = stretch_noise(c["tc"], (70.0, 70.0, 12.0), 2.0, 3.0, 0.6)
    c["height"] = M("ADD", M("MULTIPLY", M("ABSOLUTE", M("SUBTRACT", w1, 0.5)), 1.2), M("MULTIPLY", M("ABSOLUTE", M("SUBTRACT", w2, 0.5)), 3.0))
    c["rough"] = M("ADD", 0.22, M("MULTIPLY", w1, 0.25))


def chain_hook(c):
    c["base"] = mixc(M("MULTIPLY", c["n2"], 0.6), c["base"], col((0.03, 0.022, 0.014)))
    c["rough"] = mixf(c["n2"], 0.3, 0.6)


def mirror_hook(c):
    spot = sstep(noise(c["tc"], 90.0, 2.0, 0.5, 9.0), 0.62, 0.7)
    c["base"] = mixc(spot, c["base"], col((0.1, 0.09, 0.07)))
    c["rough"] = mixf(spot, c["rough"], 0.6)


subprocess.check_call([PY, "-I", os.path.join(ART, "make_decals_v2.py"), ART])
dust = (0.13, 0.11, 0.09)
grease = (0.02, 0.018, 0.015)
RED = (0.33, 0.035, 0.028)
mats = {
    PR: worn(PR, RED, 0.0, 0.26, rust=0.3, chip=0.3, dirt=0.4, bump=0.5, bevel=0.004, hook=paint_hook, under=(0.3, 0.29, 0.27)),
    PBODY: worn(PBODY, RED, 0.0, 0.26, rust=0.3, chip=0.28, dirt=0.4, bump=0.5, bevel=0.004, hook=body_hook, under=(0.3, 0.29, 0.27)),
    SH: worn(SH, (0.66, 0.62, 0.50), 0.0, 0.42, rust=0.0, dirt=0.55, bump=0.5, bevel=0.004, dirt_col=(0.11, 0.09, 0.065), hook=shield_hook),
    CH: worn(CH, (0.78, 0.78, 0.79), 1.0, 0.15, rust=0.34, dirt=0.45, bump=0.5, bevel=0.002, hook=chrome_hook),
    AL: worn(AL, (0.56, 0.56, 0.57), 1.0, 0.44, rust=0.0, dirt=0.65, bump=0.6, bevel=0.003, dirt_col=grease, hook=alu_hook),
    FB: worn(FB, (0.02, 0.02, 0.022), 0.0, 0.4, rust=0.52, chip=0.5, dirt=0.4, bump=0.5, bevel=0.003, dirt_col=dust),
    RB: worn(RB, (0.022, 0.022, 0.022), 0.0, 0.72, rust=0.0, dirt=0.55, bump=0.5, bevel=0.002, dirt_col=dust),
    TI: worn(TI, (0.028, 0.028, 0.028), 0.0, 0.82, rust=0.0, dirt=0.45, bump=1.0, bevel=0.003, dirt_col=dust, hook=tire_hook),
    EX: worn(EX, (0.5, 0.48, 0.45), 1.0, 0.36, rust=0.62, dirt=0.5, bump=0.8, bevel=0.003, hook=exhaust_hook),
    ST: worn(ST, (0.3, 0.3, 0.31), 1.0, 0.42, rust=0.56, dirt=0.65, bump=0.6, bevel=0.002, dirt_col=grease),
    BP: worn(BP, (0.03, 0.03, 0.032), 0.0, 0.5, rust=0.0, dirt=0.5, bump=0.4, bevel=0.004, dirt_col=dust),
    SEAT: worn(SEAT, (0.026, 0.023, 0.021), 0.0, 0.5, rust=0.0, dirt=0.3, bump=0.5, bevel=0.004, dirt_col=dust, hook=seat_hook),
    BOX: worn(BOX, (0.72, 0.70, 0.62), 0.0, 0.5, rust=0.0, dirt=0.6, bump=0.5, bevel=0.006, dirt_col=(0.10, 0.085, 0.065), hook=box_hook),
    WOOD: worn(WOOD, (0.33, 0.22, 0.11), 0.0, 0.8, rust=0.0, dirt=0.6, bump=0.6, bevel=0.002, dirt_col=(0.05, 0.04, 0.03), hook=wood_hook),
    PLATE: worn(PLATE, (0.8, 0.8, 0.76), 0.0, 0.45, rust=0.3, dirt=0.5, bump=0.4, bevel=0.002, hook=plate_hook),
    LH: worn(LH, (0.8, 0.8, 0.74), 0.0, 0.1, rust=0.0, dirt=0.3, bump=0.5, bevel=0.002, hook=lens_hook),
    LT: worn(LT, (0.5, 0.02, 0.02), 0.0, 0.12, rust=0.0, dirt=0.3, bump=0.5, bevel=0.002, hook=taillens_hook),
    AM: worn(AM, (0.8, 0.33, 0.02), 0.0, 0.14, rust=0.0, dirt=0.3, bump=0.4, bevel=0.002, hook=lens_hook),
    GA: worn(GA, (0.5, 0.48, 0.42), 0.0, 0.12, rust=0.0, dirt=0.0, bump=0.1, bevel=0.001, hook=gauge_hook),
    MI: worn(MI, (0.82, 0.84, 0.86), 1.0, 0.04, rust=0.0, dirt=0.2, bump=0.1, bevel=0.001, hook=mirror_hook),
    BAG: worn(BAG, (0.014, 0.014, 0.017), 0.0, 0.3, rust=0.0, dirt=0.1, bump=0.6, bevel=0.002, dirt_col=dust, hook=bag_hook),
    CHN: worn(CHN, (0.2, 0.19, 0.17), 1.0, 0.4, rust=0.45, dirt=0.5, bump=0.5, bevel=0.001, dirt_col=grease, hook=chain_hook),
}
assign_materials(ob, m, mats)


# ================================================================ 그래픽 카드 · UV · 굽기
def use_gpu():
    try:
        p = bpy.context.preferences.addons["cycles"].preferences
        p.compute_device_type = "OPTIX"
        p.get_devices()
        okd = False
        for d in p.devices:
            d.use = (d.type == "OPTIX")
            okd = okd or d.use
        return okd
    except Exception as e:
        print("[gpu]", e)
        return False


GPU = use_gpu()
print("[gpu]", GPU, flush=True)
# 재질별 UV 배율: 글씨가 있는 배달통·가까이 보이는 덮개는 크게, 잔 부품은 작게
UVW = {BOX: 1.7, SH: 1.2, PR: 1.15, PBODY: 1.2, SEAT: 1.2, PLATE: 2.0, GA: 2.5, CHN: 0.6, TI: 0.9, FB: 0.85, ST: 0.8, RB: 0.8, BAG: 0.8, WOOD: 0.6}


def unwrap2(ob, angle=66.0, margin=0.0016):
    bpy.context.view_layer.update()      # modgeo가 임시 객체를 지웠으니 목록을 새로 고친다
    select_only(ob)
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=rad(angle), island_margin=margin, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bm = bmesh.from_edit_mesh(me)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        k = UVW.get(m.mat_names[f.material_index], 1.0)
        if k != 1.0:
            for l in f.loops:
                l[uv].uv *= k
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.select_all(action="SELECT")
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=margin)
    except Exception as e:
        print("[pack]", e)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake_all2(ob, size, tmpdir, samples=12, ao_samples=48):
    os.makedirs(tmpdir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "GPU" if GPU else "CPU"
    sc.cycles.use_denoising = False
    select_only(ob)
    names = [s.material.name for s in ob.material_slots if s.material and s.material.name in MATS]

    def run(tag, btype, spp, wire):
        img = bpy.data.images.new("bake_" + tag, size, size, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Non-Color"
        for nm in names:
            d = MATS[nm]
            nt = d["mat"].node_tree
            d["img"].image = img
            for n in nt.nodes:
                n.select = False
            d["img"].select = True
            nt.nodes.active = d["img"]
            for l in list(d["out"].inputs[0].links):
                nt.links.remove(l)
            if wire is None:
                nt.links.new(d["bsdf"].outputs[0], d["out"].inputs[0])
            else:
                for l in list(d["em"].inputs[0].links):
                    nt.links.remove(l)
                nt.links.new(d[wire], d["em"].inputs[0])
                nt.links.new(d["em"].outputs[0], d["out"].inputs[0])
        sc.cycles.samples = spp
        sc.render.bake.margin = 8
        sc.render.bake.use_clear = True
        if btype == "NORMAL":
            sc.render.bake.normal_space = "TANGENT"
        try:
            bpy.ops.object.bake(type=btype)
        except Exception as e:
            print("[bake] 그래픽 카드 실패, CPU로 다시:", e, flush=True)
            sc.cycles.device = "CPU"
            bpy.ops.object.bake(type=btype)
        arr = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(arr)
        np.save(os.path.join(tmpdir, tag + ".npy"), arr.reshape(size, size, 4)[::-1])
        bpy.data.images.remove(img)
        print("[bake]", tag, "ok", flush=True)

    run("base", "EMIT", samples, "base")
    run("metal", "EMIT", 4, "metal")
    run("rough", "EMIT", samples, "rough")
    run("normal", "NORMAL", max(samples, 16), None)
    run("ao", "AO", ao_samples, None)
    for nm in names:   # 미리보기용으로 원래 연결을 되돌린다
        d = MATS[nm]
        nt = d["mat"].node_tree
        for l in list(d["out"].inputs[0].links):
            nt.links.remove(l)
        nt.links.new(d["bsdf"].outputs[0], d["out"].inputs[0])


TEXOUT = TEX if not NOEXPORT else os.path.join(ART, "_tex_draft")
if not PROC:
    unwrap2(ob)
    tmp = os.path.join(ART, "_bake")
    bake_all2(ob, 1024 if DRAFT else 2048, tmp, samples=8 if DRAFT else 12, ao_samples=24 if DRAFT else 48)
    compose(tmp, TEXOUT, NAME)
    single_material(ob, final_material(NAME, TEXOUT))

head = split_part(ob, m, "HeadLamp", "HeadLamp")
tail = split_part(ob, m, "TailLamp", "TailLamp")
ob.name = NAME
ob.data.name = NAME
set_origin(head, Matrix.Translation(U2B((0, 0.90, 0.665))))
set_origin(tail, Matrix.Translation(U2B((0, 0.60, -0.985))))
head.parent = ob
tail.parent = ob
bpy.context.view_layer.update()

rep = dict(name=NAME)
for o in (ob, head, tail):
    lo, hi = bounds_unity(o)
    rep[o.name] = dict(tris=tri_count(o), origin_unity=[round(v, 3) for v in B2U(o.matrix_world.translation)], bounds=[lo, hi])
rep["tris_total"] = sum(tri_count(o) for o in (ob, head, tail))
print("[report] " + json.dumps(rep, ensure_ascii=False), flush=True)

if not NOEXPORT:
    export_fbx(FBX, [ob, head, tail])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, "MotherBike_v2.blend"))


# ================================================================ 확인 렌더(중립 회색 배경 + 밤 조명)
def render_set(outdir, suffix=""):
    os.makedirs(outdir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "GPU" if GPU else "CPU"
    sc.cycles.samples = 72
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 1280, 960
    sc.render.image_settings.file_format = "PNG"
    try:
        sc.view_settings.view_transform = "Standard"
    except Exception:
        pass
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    gm = bpy.data.meshes.new("ground")
    s = 14
    gm.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
    go = bpy.data.objects.new("ground", gm)
    sc.collection.objects.link(go)
    gmat = bpy.data.materials.new("ground")
    gmat.use_nodes = True
    gb = gmat.node_tree.nodes["Principled BSDF"]
    gm.materials.append(gmat)

    def light(pos, energy, colr, size, target=(0, 0.55, 0), kind="AREA", spot=None):
        ld = bpy.data.lights.new("l", kind)
        ld.energy = energy
        ld.color = colr
        if kind == "AREA":
            ld.size = size
        else:
            ld.shadow_soft_size = size
            if spot:
                ld.spot_size = rad(spot)
                ld.spot_blend = 0.4
        lo_ = bpy.data.objects.new("l", ld)
        lo_.location = U2B(pos)
        lo_.rotation_euler = (U2B(target) - lo_.location).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo_)
        return lo_

    # (꼬리표, 카메라 자리, 보는 점, 렌즈, 기울임, 밤)
    views = [
        ("front", (0.5, 0.95, 3.7), (0, 0.62, 0.0), 62, False, False),
        ("side_left", (-3.7, 0.8, 0.05), (0, 0.62, 0.0), 62, False, False),
        ("side_right", (3.7, 0.8, 0.0), (0, 0.62, 0.0), 62, False, False),
        ("rear", (0.75, 1.0, -3.6), (0, 0.62, -0.1), 62, False, False),
        ("three", (-2.3, 1.35, 2.5), (0, 0.55, 0.0), 58, True, False),
        ("three_rear", (2.1, 1.4, -2.7), (0, 0.6, -0.1), 58, True, False),
        ("close_engine", (-1.15, 0.62, 0.55), (0.0, 0.42, -0.08), 38, True, False),
        ("close_box", (1.05, 1.3, -1.75), (0, 0.9, -0.7), 42, True, False),
        ("close_cockpit", (-0.5, 1.5, -0.45), (0, 0.9, 0.4), 36, True, False),
        ("close_rearwheel", (-1.05, 0.5, -1.3), (0, 0.36, -0.6), 40, True, False),
        ("night", (-2.0, 1.15, 2.4), (0, 0.55, 0.0), 50, True, True),
    ]
    made = []
    for tag, cpos, tgt, lens, lean, night in views:
        if VSEL and tag not in VSEL:
            continue
        ob.rotation_euler = (0, LEAN if lean else 0.0, 0)      # Unity의 Z +9°(왼쪽으로 기울임)
        bpy.context.view_layer.update()
        cam_d = bpy.data.cameras.new("cam")
        cam_d.lens = lens
        cam = bpy.data.objects.new("cam", cam_d)
        sc.collection.objects.link(cam)
        cam.location = U2B(cpos)
        cam.rotation_euler = (U2B(tgt) - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.camera = cam
        tmpm = []
        if night:
            bg.inputs[0].default_value = (0.02, 0.03, 0.06, 1)
            bg.inputs[1].default_value = 0.35
            gb.inputs["Base Color"].default_value = (0.03, 0.03, 0.032, 1)
            gb.inputs["Roughness"].default_value = 0.35
            ls = [light((-2.5, 4.2, -1.5), 2600, (1.0, 0.62, 0.3), 0.15, kind="SPOT", spot=70),       # 나트륨 가로등
                  light((3.0, 2.2, 3.0), 260, (0.45, 0.6, 1.0), 3.0),                                  # 달빛·바다 쪽 푸른 빛
                  light((0.5, 1.6, -3.5), 120, (0.5, 0.65, 1.0), 2.0)]
            for o_, colr, st in ((head, (1.0, 0.9, 0.7), 14.0), (tail, (1.0, 0.05, 0.03), 9.0)):
                em = bpy.data.materials.new("glow")
                em.use_nodes = True
                nt = em.node_tree
                nt.nodes.clear()
                e = nt.nodes.new("ShaderNodeEmission")
                e.inputs[0].default_value = (*colr, 1)
                e.inputs[1].default_value = st
                o_n = nt.nodes.new("ShaderNodeOutputMaterial")
                nt.links.new(e.outputs[0], o_n.inputs[0])
                tmpm.append((o_, [s.material for s in o_.material_slots]))
                o_.data.materials.clear()
                o_.data.materials.append(em)
        else:
            bg.inputs[0].default_value = (0.5, 0.5, 0.5, 1)
            bg.inputs[1].default_value = 0.4
            gb.inputs["Base Color"].default_value = (0.2, 0.2, 0.2, 1)
            gb.inputs["Roughness"].default_value = 0.85
            c = Vector(cpos)
            t = Vector(tgt)
            d = (c - t).normalized()
            r_ = d.cross(Vector((0, 1, 0))).normalized()
            dist = (c - t).length
            ls = [light(tuple(t + (d * 0.7 + r_ * 0.9 + Vector((0, 1.1, 0))).normalized() * dist * 0.9), 30 * dist * dist, (1, 0.96, 0.9), 1.6 * dist / 3, tgt),
                  light(tuple(t + (d * 0.6 - r_ * 1.2 + Vector((0, 0.35, 0))).normalized() * dist * 0.9), 10 * dist * dist, (0.9, 0.94, 1), 2.4 * dist / 3, tgt),
                  light(tuple(t + (-d * 1.0 + Vector((0, 1.2, 0))).normalized() * dist * 0.9), 18 * dist * dist, (1, 1, 1), 1.6 * dist / 3, tgt)]
        p = os.path.join(outdir, f"{NAME}_v2{suffix}_{tag}.png")
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        made.append(p)
        for o_, ms in tmpm:
            o_.data.materials.clear()
            for mm_ in ms:
                o_.data.materials.append(mm_)
        for l in ls + [cam]:
            bpy.data.objects.remove(l)
    ob.rotation_euler = (0, 0, 0)
    bpy.data.objects.remove(go)
    return made


if VSEL != ["none"]:
    render_set(os.path.join(ART, "renders"), "_proc" if PROC else ("_draft" if DRAFT else ""))
print("[done]", flush=True)
