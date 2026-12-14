# -*- coding: utf-8 -*-
"""마더의 배달 오토바이(MotherBike). 실행:
blender -b --factory-startup --python build_bike.py -- [quick]
좌표는 Unity의 MotherBike 지역 좌표(원점 = 두 바퀴 사이 바닥, +Z 앞, +Y 위). ShadowProtocolScenePier.cs PierBike(833~880행)와
같은 바퀴 자리(z -0.72 / 0.73, 반지름 0.31), 같은 전조등 자리(0, 0.9, 0.6), 손잡이 높이 약 1.05.
  MotherBike : 차체 전부
  HeadLamp   : 전조등 렌즈. 원점 (0, 0.9, 0.665)
  TailLamp   : 후미등 렌즈. 원점 (0, 0.60, -0.985)
옆 받침은 왼쪽(-X)이고 왼쪽으로 9° 기울였을 때 바닥에 닿는다.
"""
import bpy, os, sys, math, json
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "_common"))
from sp_lib import *

ART = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(ART, "..", "..", ".."))
NAME = "MotherBike"
FBX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2", NAME + ".fbx")
TEX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2/Textures", NAME)
QUICK = "quick" in args()
PROC = "proc" in args()
bpy.ops.wm.read_factory_settings(use_empty=True)

m = Model()
CH, AL, FB, RB, TI, PA, PT, EX, ST, BP = "chrome", "alu", "frameblack", "rubber", "tire", "paint", "paint_tank", "exhaust", "steel", "blackplastic"
WY, ZR, ZF = 0.31, -0.72, 0.73


def pw(zc, r, a, x=0.0):
    """바퀴 중심 둘레 극좌표(a: +Z에서 +Y 쪽으로 잰 각, 라디안)"""
    return (x, WY + r * math.sin(a), zc + r * math.cos(a))


# ---------------------------------------------------------------- 바퀴
def wheel(zc, front):
    c = (0, WY, zc)
    tw = 0.046 if front else 0.052
    tire = [(-tw * 0.85, 0.243), (-tw, 0.27), (-tw * 0.78, 0.3), (-tw * 0.3, 0.31), (tw * 0.3, 0.31), (tw * 0.78, 0.3), (tw, 0.27), (tw * 0.85, 0.243)]
    m.add(lathe(c, (1, 0, 0), tire, 28, closed=True), TI)
    rim = [(-0.036, 0.231), (-0.041, 0.247), (-0.03, 0.25), (-0.02, 0.236), (0.02, 0.236), (0.03, 0.25), (0.041, 0.247), (0.036, 0.231)]
    m.add(lathe(c, (1, 0, 0), rim, 28, closed=True), CH)
    if front:
        hub = [(-0.058, 0.02), (-0.056, 0.062), (-0.03, 0.066), (-0.022, 0.038), (0.022, 0.038), (0.03, 0.058), (0.046, 0.058), (0.05, 0.02)]
    else:
        hub = [(-0.06, 0.022), (-0.058, 0.058), (-0.046, 0.06), (-0.03, 0.04), (0.012, 0.04), (0.02, 0.072), (0.052, 0.074), (0.056, 0.022)]
    m.add(lathe(c, (1, 0, 0), hub, 14), AL)
    for s in (-1, 1):
        for i in range(18):
            ah = 2 * math.pi * i / 18 + (math.pi / 18 if s > 0 else 0)
            ar = ah + (0.62 if i % 2 else -0.62)
            m.add(tube([pw(zc, 0.058, ah, s * 0.042), pw(zc, 0.234, ar, s * 0.009)], 0.0026, 3, caps=False), CH)
    m.add(tube([(-0.105, WY, zc), (0.105, WY, zc)], 0.008, 6), ST)
    for s in (-1, 1):
        m.add(lathe((s * 0.092, WY, zc), (s, 0, 0), [(0, 0.015), (0.01, 0.015)], 6), ST)


wheel(ZF, True)
wheel(ZR, False)
m.add(lathe((-0.066, WY, ZR), (1, 0, 0), [(0, 0.09), (0.004, 0.09)], 16), ST)  # 뒤 스프로킷

# ---------------------------------------------------------------- 앞 포크·조향
FD = vnorm((0, 0.69, -0.27))
PB = (0, 0.364, 0.931)  # 포크에 수직(앞·위쪽)


def fk(s, x=0.0, off=0.0):
    return (x, WY + FD[1] * s + PB[1] * off, ZF + FD[2] * s + PB[2] * off)


for sx in (-1, 1):
    x = sx * 0.092
    m.add(lathe(fk(0, x), FD, [(-0.03, 0.019), (-0.022, 0.027), (0.02, 0.027), (0.04, 0.022), (0.30, 0.022), (0.305, 0.026), (0.32, 0.026)], 10), AL)
    m.add(lathe(fk(0, x), FD, [(0.32 + k * 0.03, 0.029 if k % 2 == 0 else 0.021) for k in range(7)], 10), RB)
    m.add(lathe(fk(0, x), FD, [(0.50, 0.021), (0.715, 0.021)], 10), PA)
    m.add(lathe(fk(0, x), FD, [(0.715, 0.016), (0.722, 0.016), (0.728, 0.009)], 8), CH)
    # 전조등 귀
    m.add(beam(fk(0.634, x * 1.02), (x * 1.0, 0.90, 0.60), 0.006, 0.055, up=(0, 1, 0)), PA)
m.add(sweep([fk(0.50, -0.125, -0.02), fk(0.50, 0.125, -0.02)], rect(0.085, 0.03), up=FD), FB, bevel=0.006)
m.add(sweep([fk(0.705, -0.125, -0.02), fk(0.705, 0.125, -0.02)], rect(0.085, 0.022), up=FD), AL, bevel=0.006)
m.add(tube([fk(0.48, 0, -0.04), fk(0.72, 0, -0.04)], 0.03, 10), FB)  # 조향 머리관
m.add(lathe(fk(0.72, 0, -0.04), FD, [(0, 0.018), (0.012, 0.018), (0.016, 0.01)], 6), CH)

# 전조등: 통 + 크롬 테 + 렌즈(따로 객체)
m.add(lathe((0, 0.90, 0.50), (0, 0, 1), [(0.0, 0.022), (0.012, 0.05), (0.05, 0.083), (0.10, 0.093), (0.148, 0.095)], 18), PA)
m.add(lathe((0, 0.90, 0.50), (0, 0, 1), [(0.143, 0.095), (0.15, 0.102), (0.168, 0.102), (0.174, 0.092), (0.166, 0.087), (0.15, 0.088)], 18, closed=True), CH)
m.add(lathe((0, 0.90, 0.665), (0, 0, 1), [(-0.004, 0.09), (0.006, 0.084), (0.015, 0.062), (0.021, 0.03), (0.023, 0.004)], 18), "lens_head", part="HeadLamp")

# 손잡이·조작부
bar_half = [(0.0, 0.995, 0.462), (0.07, 0.995, 0.462), (0.13, 1.035, 0.45), (0.22, 1.05, 0.42), (0.37, 1.045, 0.385)]
bar = [(-p[0], p[1], p[2]) for p in reversed(bar_half[1:])] + bar_half
m.add(tube(smooth(bar, 3), 0.011, 8, up=(0, 0, 1)), CH)
for sx in (-1, 1):
    m.add(box((sx * 0.045, 0.985, 0.463), (0.03, 0.04, 0.035)), AL, bevel=0.004)
gd = vnorm(vsub(bar_half[4], bar_half[3]))
gp = vadd(bar_half[3], vmul(gd, 0.05))
m.add(lathe(gp, gd, [(0, 0.019), (0.006, 0.021), (0.012, 0.018), (0.1, 0.017), (0.104, 0.021), (0.109, 0.015)], 10), RB, mirror=True)
m.add(box((0.228, 1.05, 0.417), (0.05, 0.042, 0.046)), BP, bevel=0.005, mirror=True)
m.add(box((0.196, 1.047, 0.44), (0.028, 0.024, 0.04)), AL, bevel=0.003, mirror=True)
m.add(tube(smooth([(0.2, 1.043, 0.455), (0.25, 1.042, 0.478), (0.32, 1.04, 0.462), (0.385, 1.04, 0.447)], 2), [0.007, 0.007, 0.006, 0.006, 0.006, 0.005, 0.007], 5), AL, mirror=True)
# 거울
m.add(tube(smooth([(0.19, 1.055, 0.435), (0.2, 1.12, 0.435), (0.255, 1.185, 0.41)], 2), 0.005, 6), CH, mirror=True)
m.add(lathe((0.27, 1.2, 0.405), vnorm((0.1, 0.05, -1)), [(-0.014, 0.014), (-0.007, 0.044), (0.0, 0.05), (0.006, 0.047)], 12), CH, mirror=True)
# 계기
gax = vnorm((0, 0.75, -0.66))
m.add(lathe((0, 0.975, 0.515), gax, [(0, 0.028), (0.012, 0.048), (0.05, 0.051), (0.056, 0.046)], 14), FB)
m.add(lathe((0, 0.975, 0.515), gax, [(0.05, 0.052), (0.058, 0.054), (0.062, 0.049), (0.056, 0.046)], 14, closed=True), CH)
# 줄(브레이크·클러치·가속·속도계)
for pth in ([(0.2, 1.04, 0.455), (0.17, 0.98, 0.57), (0.13, 0.8, 0.64), (0.115, 0.5, 0.69), (0.08, 0.37, 0.725)],
            [(-0.2, 1.04, 0.455), (-0.16, 0.97, 0.56), (-0.07, 0.86, 0.5), (-0.06, 0.74, 0.40), (-0.1, 0.52, 0.2)],
            [(0.235, 1.035, 0.44), (0.15, 0.96, 0.55), (0.05, 0.85, 0.5), (0.045, 0.74, 0.40), (0.03, 0.66, 0.08)],
            [(0.0, 0.965, 0.53), (-0.05, 0.86, 0.61), (-0.115, 0.6, 0.665), (-0.085, 0.38, 0.72)]):
    m.add(tube(smooth(pth, 3), 0.004, 4), RB)


# ---------------------------------------------------------------- 흙받기
def fender(zc, R, a0, a1, n, sec, mat):
    rings = []
    for i in range(n + 1):
        a = math.radians(a0 + (a1 - a0) * i / n)
        rings.append([pw(zc, R + dr, a, x) for x, dr in sec])
    m.add(loft(rings), mat)


FSEC = [(-0.06, -0.03), (-0.052, 0.006), (-0.026, 0.02), (0.026, 0.02), (0.052, 0.006), (0.06, -0.03),
        (0.053, -0.03), (0.045, 0.0), (0.023, 0.012), (-0.023, 0.012), (-0.045, 0.0), (-0.053, -0.03)]
fender(ZF, 0.327, 32, 172, 14, FSEC, CH)
RSEC = [(x * 1.12, dr) for x, dr in FSEC]
fender(ZR, 0.337, 48, 162, 13, RSEC, CH)
for sx in (-1, 1):  # 앞 흙받기 지지대
    m.add(tube([(sx * 0.09, WY + 0.02, ZF), pw(ZF, 0.33, math.radians(150), sx * 0.062)], 0.004, 4), CH)
    m.add(tube([(sx * 0.09, WY + 0.02, ZF), pw(ZF, 0.33, math.radians(45), sx * 0.062)], 0.004, 4), CH)

# ---------------------------------------------------------------- 차대
m.add(tube([(0, 0.90, 0.445), (0, 0.84, 0.2), (0, 0.79, -0.02), (0, 0.775, -0.14)], 0.021, 8), FB)
m.add(tube([(0, 0.80, 0.485), (0, 0.6, 0.36), (0, 0.42, 0.285), (0, 0.36, 0.25)], 0.019, 8), FB)
m.add(tube(smooth([(0.06, 0.78, -0.02), (0.10, 0.775, -0.2), (0.11, 0.775, -0.55), (0.10, 0.79, -0.93)], 2), 0.011, 6), FB, mirror=True)
m.add(tube([(-0.10, 0.79, -0.93), (0.10, 0.79, -0.93)], 0.011, 6), FB)
m.add(tube([(0.11, 0.775, -0.44), (0.105, 0.6, -0.3), (0.10, 0.44, -0.17)], 0.011, 6), FB, mirror=True)
m.add(box((0.10, 0.42, -0.15), (0.012, 0.15, 0.11)), FB, bevel=0.004, mirror=True)
m.add(tube([(-0.105, 0.40, -0.15), (0.105, 0.40, -0.15)], 0.017, 8), FB)
# 스윙암
m.add(sweep([(0.098, 0.40, -0.15), (0.098, 0.325, -0.62), (0.098, 0.31, -0.76)], rect(0.022, 0.045)), FB, mirror=True)
# 뒤 완충기(위는 크롬 덮개, 아래는 용수철)
s0, s1 = (0.128, 0.745, -0.47), (0.128, 0.33, -0.69)
sd = vnorm(vsub(s1, s0))
sp = [(0.0, 0.013), (0.025, 0.013), (0.03, 0.029), (0.20, 0.029), (0.203, 0.02)]
for k in range(5):
    sp += [(0.215 + k * 0.03, 0.027), (0.23 + k * 0.03, 0.019)]
sp += [(0.365, 0.027), (0.38, 0.03), (0.39, 0.016), (0.45, 0.016), (0.47, 0.012)]
m.add(lathe(s0, sd, sp, 8), CH, mirror=True)

# ---------------------------------------------------------------- 엔진
m.add(loft([sell_x(-0.158, 0.41, 0.02, 0.07, 0.13, 14), sell_x(-0.14, 0.41, 0.02, 0.112, 0.2, 14),
            sell_x(0.14, 0.41, 0.02, 0.112, 0.2, 14), sell_x(0.158, 0.41, 0.02, 0.07, 0.13, 14)]), AL)
m.add(lathe((0.15, 0.40, -0.04), (1, 0, 0), [(0, 0.098), (0.022, 0.094), (0.034, 0.062), (0.037, 0.02)], 16), AL)
m.add(lathe((-0.15, 0.415, 0.075), (-1, 0, 0), [(0, 0.085), (0.03, 0.08), (0.042, 0.052), (0.045, 0.018)], 16), AL)
for a in range(6):  # 덮개 볼트
    an = math.radians(60 * a + 20)
    m.add(lathe((0.172, 0.40 + 0.082 * math.sin(an), -0.04 + 0.082 * math.cos(an)), (1, 0, 0), [(0, 0.007), (0.007, 0.007)], 6), ST)
B0, B1 = (0, 0.50, 0.095), (0, 0.685, 0.165)
bd = vnorm(vsub(B1, B0))
m.add(beam(B0, B1, 0.105, 0.105), AL)
for k in range(6):
    p = vadd(B0, vmul(bd, 0.035 + k * 0.028))
    m.add(beam(vadd(p, vmul(bd, -0.004)), vadd(p, vmul(bd, 0.004)), 0.155, 0.155), AL, flat=True)
H1 = vadd(B1, vmul(bd, 0.075))
m.add(beam(B1, H1, 0.135, 0.14), AL, bevel=0.006)
for k in range(2):
    p = vadd(B1, vmul(bd, 0.02 + k * 0.03))
    m.add(beam(vadd(p, vmul(bd, -0.004)), vadd(p, vmul(bd, 0.004)), 0.16, 0.16), AL, flat=True)
m.add(beam(H1, vadd(H1, vmul(bd, 0.035)), 0.10, 0.12), AL, bevel=0.012)
m.add(tube([(-0.066, 0.725, 0.16), (-0.11, 0.75, 0.16)], 0.009, 6), ST)  # 점화 플러그
m.add(tube(smooth([(-0.11, 0.75, 0.16), (-0.12, 0.8, 0.1), (-0.05, 0.83, 0.0)], 2), 0.004, 4), RB)
# 기화기·공기통
m.add(lathe((0, 0.70, 0.10), vnorm((0, 0.1, -1)), [(0, 0.024), (0.05, 0.024), (0.055, 0.036), (0.10, 0.036), (0.105, 0.028)], 10), AL)
m.add(box((0, 0.655, 0.02), (0.05, 0.06, 0.05)), AL, bevel=0.008)
m.add(box((0, 0.66, -0.16), (0.17, 0.16, 0.17)), BP, bevel=0.02)
# 옆 덮개
sc = [(0.745, -0.04), (0.745, -0.30), (0.60, -0.325), (0.51, -0.21), (0.53, -0.06)]
cy_, cz_ = sum(p[0] for p in sc) / 5, sum(p[1] for p in sc) / 5
m.add(loft([[(0.10, y, z) for y, z in sc], [(0.135, y, z) for y, z in sc], [(0.146, cy_ + (y - cy_) * 0.8, cz_ + (z - cz_) * 0.8) for y, z in sc]]), PA, bevel=0.006, mirror=True)
# 배기관·소음기
ex = smooth([(0.03, 0.715, 0.235), (0.05, 0.68, 0.315), (0.09, 0.53, 0.35), (0.14, 0.37, 0.305), (0.172, 0.295, 0.16), (0.182, 0.29, -0.05), (0.186, 0.296, -0.2)], 3)
m.add(tube(ex, 0.018, 8), EX)
m.add(lathe((0.03, 0.715, 0.235), vnorm(vsub(ex[1], ex[0])), [(-0.012, 0.03), (0.008, 0.03), (0.012, 0.02)], 8), EX)
M0, M1 = (0.186, 0.296, -0.2), (0.2, 0.40, -0.98)
md = vnorm(vsub(M1, M0))
m.add(lathe(M0, md, [(-0.01, 0.019), (0.06, 0.03), (0.22, 0.046), (0.70, 0.05), (0.755, 0.049), (0.775, 0.032), (0.79, 0.032), (0.79, 0.016)], 12), EX)
m.add(sweep([vadd(vadd(M0, vmul(md, 0.25)), (0.05, 0.012, 0)), vadd(vadd(M0, vmul(md, 0.62)), (0.054, 0.012, 0))], rect(0.07, 0.006), up=(1, 0, 0)), CH, bevel=0.002)
m.add(beam((0.15, 0.46, -0.72), (0.128, 0.72, -0.5), 0.006, 0.028, up=(1, 0, 0)), FB)
# 발판·페달·시동 발걸이
m.add(tube([(-0.26, 0.288, -0.03), (0.26, 0.288, -0.03)], 0.011, 6), FB)
m.add(lathe((0.165, 0.288, -0.03), (1, 0, 0), [(0, 0.019), (0.1, 0.019), (0.1, 0.023), (0.106, 0.023)], 8), RB, mirror=True)
m.add(tube(smooth([(0.172, 0.41, -0.10), (0.205, 0.43, -0.125), (0.215, 0.6, -0.2), (0.215, 0.665, -0.225)], 2), 0.008, 6), CH)
m.add(lathe((0.21, 0.665, -0.225), (1, 0, 0), [(0, 0.013), (0.075, 0.013)], 8), RB)
m.add(tube([(0.165, 0.34, -0.13), (0.205, 0.305, 0.0), (0.225, 0.3, 0.09)], 0.007, 5), FB)
m.add(box((0.235, 0.302, 0.1), (0.05, 0.008, 0.035)), FB)
m.add(tube([(-0.165, 0.37, 0.03), (-0.205, 0.335, 0.11), (-0.205, 0.335, 0.165)], 0.007, 5), FB)
m.add(lathe((-0.2, 0.335, 0.165), (-1, 0, 0), [(0, 0.011), (0.045, 0.011)], 6), RB)
# 체인·체인 덮개
m.add(beam((-0.068, 0.36, -0.1), (-0.068, 0.225, -0.7), 0.01, 0.014), ST)
m.add(sweep([(-0.072, 0.455, -0.1), (-0.072, 0.41, -0.68)], rect(0.03, 0.06)), FB, bevel=0.01)
# 옆 받침(왼쪽, 9° 기울면 바닥에 닿는다)
m.add(tube([(-0.115, 0.275, -0.06), (-0.3, 0.056, -0.125)], 0.009, 6), FB)
m.add(box((-0.305, 0.051, -0.128), (0.055, 0.009, 0.04)), FB)

# ---------------------------------------------------------------- 연료통·안장
tank = [(0.425, 0.05, 0.05, 0.875), (0.395, 0.10, 0.085, 0.88), (0.30, 0.15, 0.11, 0.885), (0.15, 0.165, 0.115, 0.885),
        (0.0, 0.155, 0.105, 0.88), (-0.10, 0.125, 0.085, 0.87), (-0.15, 0.07, 0.05, 0.865)]
m.add(loft([sell(0, cy, z, w, h, 16, 2.8, 1.0, 0.75) for z, w, h, cy in tank]), PT)
m.add(lathe((0, 0.992, 0.2), (0, 1, 0), [(0, 0.032), (0.012, 0.032), (0.02, 0.02)], 12), CH)
seat = [(-0.13, 0.09, 0.03, 0.835), (-0.17, 0.125, 0.05, 0.83), (-0.30, 0.14, 0.05, 0.82), (-0.44, 0.14, 0.05, 0.825), (-0.50, 0.13, 0.045, 0.83), (-0.52, 0.10, 0.03, 0.83)]
m.add(loft([sell(0, cy, z, w, h, 14, 3.0, 1.0, 0.45) for z, w, h, cy in seat]), "seat")

# ---------------------------------------------------------------- 짐받이·배달 상자
RY = 0.797
for a, b in (((-0.15, RY, -0.54), (0.15, RY, -0.54)), ((-0.15, RY, -0.94), (0.15, RY, -0.94)), ((-0.15, RY, -0.74), (0.15, RY, -0.74))):
    m.add(tube([a, b], 0.007, 6), FB)
m.add(tube([(0.15, RY, -0.54), (0.15, RY, -0.94)], 0.007, 6), FB, mirror=True)
m.add(tube([(0.15, RY, -0.9), (0.115, 0.64, -0.86), (0.07, 0.56, -0.93)], 0.006, 5), FB, mirror=True)
m.add(box((0, 0.967, -0.73), (0.42, 0.32, 0.42)), "box", bevel=0.016)
m.add(box((0, 1.137, -0.73), (0.44, 0.03, 0.44)), "box", bevel=0.008)
m.add(box((0, 1.10, -0.945), (0.05, 0.07, 0.012)), CH, bevel=0.003)
for sx in (-1, 1):
    m.add(tube([(sx * 0.12, 1.123, -0.515), (sx * 0.07, 1.123, -0.515)], 0.008, 6), CH)
for z in (-0.555, -0.905):  # 고무줄
    m.add(tube([(-0.15, RY, z), (-0.216, 0.83, z), (-0.226, 1.14, z), (-0.2, 1.158, z), (0.2, 1.158, z), (0.226, 1.14, z), (0.216, 0.83, z), (0.15, RY, z)], 0.006, 5, up=(0, 0, 1)), RB)

# ---------------------------------------------------------------- 후미등·번호판·방향등
m.add(lathe((0, 0.60, -0.945), (0, 0, -1), [(0, 0.03), (0.012, 0.046), (0.04, 0.048)], 12), BP)
m.add(lathe((0, 0.60, -0.985), (0, 0, -1), [(-0.002, 0.047), (0.014, 0.043), (0.028, 0.03), (0.034, 0.01)], 12), "lens_tail", part="TailLamp")
m.add(box((0, 0.475, -1.05), (0.19, 0.11, 0.005)), "plate")
m.add(box((0, 0.535, -1.03), (0.05, 0.03, 0.04)), FB)
for sx in (-1, 1):
    m.add(tube([(sx * 0.1, 0.86, 0.52), (sx * 0.17, 0.86, 0.525)], 0.006, 5), FB)
    m.add(lathe((sx * 0.185, 0.86, 0.50), (0, 0, 1), [(0, 0.012), (0.014, 0.029), (0.04, 0.031)], 10), CH)
    m.add(lathe((sx * 0.185, 0.86, 0.54), (0, 0, 1), [(0, 0.03), (0.012, 0.026), (0.02, 0.01)], 10), "amber")
    m.add(tube([(sx * 0.06, 0.63, -0.93), (sx * 0.135, 0.63, -0.935)], 0.006, 5), FB)
    m.add(lathe((sx * 0.15, 0.63, -0.915), (0, 0, -1), [(0, 0.012), (0.014, 0.029), (0.04, 0.031)], 10), CH)
    m.add(lathe((sx * 0.15, 0.63, -0.955), (0, 0, -1), [(0, 0.03), (0.012, 0.026), (0.02, 0.01)], 10), "amber")

ob = m.build("BikeBake")
print("[tris] 전체", tri_count(ob), flush=True)


# ---------------------------------------------------------------- 재질
def tire_hook(c):
    x, y, z = sepxyz(c["tc"])
    cy = mixf(M("LESS_THAN", y, 0.0), -ZR, -ZF)  # Blender y = -Unity z
    dy, dz = M("SUBTRACT", y, cy), M("SUBTRACT", z, WY)
    ang = M("ARCTAN2", dz, dy)
    rad = M("SQRT", M("ADD", M("MULTIPLY", dy, dy), M("MULTIPLY", dz, dz)))
    side = M("MULTIPLY", M("GREATER_THAN", x, 0.0), 0.5)
    t = M("FRACT", M("ADD", M("MULTIPLY", ang, 44 / (2 * math.pi)), side))
    groove = M("MULTIPLY", M("LESS_THAN", t, 0.28), M("GREATER_THAN", M("ABSOLUTE", x), 0.012))
    groove = M("MAXIMUM", groove, M("LESS_THAN", M("ABSOLUTE", x), 0.004))
    groove = M("MULTIPLY", groove, M("GREATER_THAN", rad, 0.287))
    c["height"] = M("MULTIPLY", groove, -3.0)
    c["base"] = scalec(c["base"], M("SUBTRACT", 1.0, M("MULTIPLY", groove, 0.6)))
    # 옆면 글씨 띠 느낌의 가는 줄
    ring = M("MULTIPLY", M("GREATER_THAN", rad, 0.262), M("LESS_THAN", rad, 0.266))
    c["height"] = M("ADD", c["height"], M("MULTIPLY", ring, 1.0))


def tank_hook(c):
    x, y, z = sepxyz(c["tc"])
    k = M("MULTIPLY", M("MULTIPLY", M("GREATER_THAN", z, 0.868), M("LESS_THAN", z, 0.905)), M("MULTIPLY", M("GREATER_THAN", y, -0.37), M("LESS_THAN", y, 0.08)))
    c["base"] = mixc(k, c["base"], scalec(col((0.72, 0.66, 0.50)), M("ADD", 0.8, M("MULTIPLY", c["n2"], 0.3))))


def seat_hook(c):
    x, y, z = sepxyz(c["tc"])
    v = N("ShaderNodeTexVoronoi")
    NT_ = v.id_data
    NT_.links.new(c["tc"], v.inputs["Vector"])
    v.inputs["Scale"].default_value = 260.0
    c["height"] = M("MULTIPLY", v.outputs["Distance"], 1.2)
    # 찢어진 데 붙인 청테이프
    k = M("MULTIPLY", M("MULTIPLY", M("GREATER_THAN", y, 0.33), M("LESS_THAN", y, 0.41)), M("GREATER_THAN", z, 0.80))
    c["base"] = mixc(k, c["base"], scalec(col((0.30, 0.31, 0.33)), M("ADD", 0.7, M("MULTIPLY", c["n3"], 0.5))))
    c["rough"] = mixf(k, c["rough"], 0.42)
    c["height"] = M("ADD", M("MULTIPLY", c["height"], M("SUBTRACT", 1.0, k)), M("MULTIPLY", k, 1.5))


def box_hook(c):
    x, y, z = sepxyz(c["tc"])
    nx = sepxyz(c["geo"].outputs["Normal"])[0]
    onside = M("GREATER_THAN", M("ABSOLUTE", nx), 0.9)
    z0, z1, y0, y1 = -0.89, -0.57, 0.835, 1.10  # Unity z, y 범위
    u_r = M("DIVIDE", M("SUBTRACT", M("MULTIPLY", y, -1.0), z0), z1 - z0)   # 오른쪽(+X Unity = Blender x<0)
    u_l = M("DIVIDE", M("ADD", y, z1), z1 - z0)
    u = mixf(M("LESS_THAN", x, 0.0), u_l, u_r)
    v = M("DIVIDE", M("SUBTRACT", z, y0), y1 - y0)
    dc, da = image_decal(c, os.path.join(ART, "_decal_box.png"), u, v, onside)
    c["base"] = mixc(da, c["base"], dc)
    # 긁힌 줄
    s = sstep(noise(c["tc"], 3.0, 2.0, 0.5, 5.5), 0.48, 0.5)
    s2 = sstep(noise(c["tc"], 3.0, 2.0, 0.5, 5.5), 0.52, 0.5)


def plate_hook(c):
    x, y, z = sepxyz(c["tc"])
    ny = sepxyz(c["geo"].outputs["Normal"])[1]
    u = M("DIVIDE", M("ADD", M("MULTIPLY", x, -1.0), 0.095), 0.19)
    v = M("DIVIDE", M("SUBTRACT", z, 0.42), 0.11)
    dc, da = image_decal(c, os.path.join(ART, "_decal_plate.png"), u, v, M("GREATER_THAN", ny, 0.9))
    c["base"] = mixc(da, c["base"], dc)


def lens_hook(c):
    x, y, z = sepxyz(c["tc"])
    c["height"] = M("MULTIPLY", M("SINE", M("MULTIPLY", x, 420.0)), 0.6)


def exhaust_hook(c):
    x, y, z = sepxyz(c["tc"])
    # 엔진 가까운 굽은 관은 열로 푸르고 누렇게 변색
    hot = sstep(y, -0.1, -0.35)
    c["base"] = mixc(M("MULTIPLY", hot, c["n4"]), c["base"], col((0.20, 0.16, 0.30)))
    c["base"] = mixc(M("MULTIPLY", hot, M("SUBTRACT", 1.0, c["n4"])), c["base"], col((0.45, 0.30, 0.10)))


subprocess.check_call([PY, "-I", os.path.join(ART, "make_decals.py"), ART])
dust = (0.13, 0.11, 0.09)
mats = {
    CH: worn(CH, (0.78, 0.78, 0.79), 1.0, 0.16, rust=0.42, dirt=0.45, bump=0.5, bevel=0.002),
    AL: worn(AL, (0.56, 0.56, 0.57), 1.0, 0.46, rust=0.0, dirt=0.65, bump=0.6, bevel=0.004, dirt_col=(0.02, 0.018, 0.015)),
    FB: worn(FB, (0.018, 0.018, 0.02), 0.0, 0.38, rust=0.5, chip=0.5, dirt=0.4, bump=0.5, bevel=0.003, dirt_col=dust),
    RB: worn(RB, (0.022, 0.022, 0.022), 0.0, 0.75, rust=0.0, dirt=0.6, bump=0.5, bevel=0.002, dirt_col=dust),
    TI: worn(TI, (0.028, 0.028, 0.028), 0.0, 0.82, rust=0.0, dirt=0.45, bump=1.0, bevel=0.003, dirt_col=dust, hook=tire_hook),
    PA: worn(PA, (0.36, 0.035, 0.03), 0.0, 0.24, rust=0.45, chip=0.5, dirt=0.4, bump=0.5, bevel=0.004),
    PT: worn(PT, (0.36, 0.035, 0.03), 0.0, 0.22, rust=0.4, chip=0.42, dirt=0.35, bump=0.5, bevel=0.004, hook=tank_hook),
    EX: worn(EX, (0.50, 0.48, 0.45), 1.0, 0.36, rust=0.66, dirt=0.5, bump=0.8, bevel=0.003, hook=exhaust_hook),
    ST: worn(ST, (0.24, 0.24, 0.25), 1.0, 0.45, rust=0.6, dirt=0.7, bump=0.6, bevel=0.002, dirt_col=(0.02, 0.018, 0.015)),
    BP: worn(BP, (0.03, 0.03, 0.032), 0.0, 0.5, rust=0.0, dirt=0.5, bump=0.4, bevel=0.004, dirt_col=dust),
    "seat": worn("seat", (0.028, 0.024, 0.022), 0.0, 0.5, rust=0.0, dirt=0.35, bump=0.5, bevel=0.004, dirt_col=dust, hook=seat_hook),
    "box": worn("box", (0.72, 0.69, 0.60), 0.0, 0.5, rust=0.0, dirt=0.7, bump=0.5, bevel=0.006, dirt_col=(0.10, 0.085, 0.065), hook=box_hook),
    "plate": worn("plate", (0.8, 0.8, 0.76), 0.0, 0.45, rust=0.3, dirt=0.5, bump=0.4, bevel=0.002, hook=plate_hook),
    "lens_head": worn("lens_head", (0.80, 0.80, 0.74), 0.0, 0.1, rust=0.0, dirt=0.3, bump=0.5, bevel=0.002, hook=lens_hook),
    "lens_tail": worn("lens_tail", (0.55, 0.02, 0.02), 0.0, 0.12, rust=0.0, dirt=0.3, bump=0.5, bevel=0.002, hook=lens_hook),
    "amber": worn("amber", (0.80, 0.33, 0.02), 0.0, 0.14, rust=0.0, dirt=0.3, bump=0.4, bevel=0.002),
}
assign_materials(ob, m, mats)

if PROC:
    pass
elif QUICK:
    clay(ob)
else:
    unwrap(ob, margin=0.0018)
    tmp = os.path.join(ART, "_bake")
    bake_all(ob, 2048, tmp, samples=10, ao_samples=40)
    compose(tmp, TEX, NAME)
    single_material(ob, final_material(NAME, TEX))

head = split_part(ob, m, "HeadLamp", "HeadLamp")
tail = split_part(ob, m, "TailLamp", "TailLamp")
ob.name = NAME
ob.data.name = NAME
set_origin(head, Matrix.Translation(U2B((0, 0.90, 0.665))))
set_origin(tail, Matrix.Translation(U2B((0, 0.60, -0.985))))
head.parent = ob
tail.parent = ob
bpy.context.view_layer.update()

out = os.path.join(ART, "renders"); os.makedirs(out, exist_ok=True)
views = [("front", (0.12, 0.12, 1)), ("three", (-0.85, 0.33, 0.8)), ("side", (1, 0.08, 0.02)), ("rear", (0.6, 0.3, -1))]
render_views([ob, head, tail], out, NAME + ("_clay" if QUICK else ""), views if not QUICK else [views[1], views[2]], res=(960, 720), lens=60)

if not QUICK:
    export_fbx(FBX, [ob, head, tail])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, NAME + ".blend"))
rep = dict(name=NAME)
for o in (ob, head, tail):
    lo, hi = bounds_unity(o)
    rep[o.name] = dict(tris=tri_count(o), origin_unity=[round(v, 3) for v in B2U(o.matrix_world.translation)], bounds=[lo, hi])
rep["tris_total"] = sum(tri_count(o) for o in (ob, head, tail))
print("[report] " + json.dumps(rep, ensure_ascii=False))
