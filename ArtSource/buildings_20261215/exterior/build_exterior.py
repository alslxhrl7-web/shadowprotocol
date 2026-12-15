# -*- coding: utf-8 -*-
"""7번 창고 바깥 건물 부품 + 먼 건물 8종 (Blender 5.2, 창 없이).
blender -b --factory-startup --python build_exterior.py -- <FBX 폴더> <텍스처 폴더> <저장할 .blend>
좌표는 Unity 씬 좌표 그대로(bx_lib 이 Blender 좌표로 바꾼다).
기준(씬 Level/Walls 상자에서 읽음): 홀 바깥면 x ±16, z -12 ~ 12, 높이 6 / 사무동 z 12 ~ 20.5, 높이 3.5 /
서벽 하역문 z -3~1 높이 3.5, 환기구 z -8.5~-7.3 높이 1.35, 사무동 서문 z 12~13.8 높이 2.4 / 채광창 z -9, -0.4, 8.6 (폭 1.6, x ±13).
충돌체는 만들지 않는다(걷는 곳으로 튀어나온 부품은 벽에서 25cm 이내이거나 머리 위 2.5m 이상)."""
import bpy, sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from bx_lib import M, Face, wbox, TILE

a = sys.argv[sys.argv.index("--") + 1:]
FBX_DIR, TEX_DIR, BLEND = a[0], a[1], a[2]
bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------------------------------------------------------------- 재질(이름 → 질감, 색(sRGB), 금속, 매끈함, 발광(색, 세기))
MATS = {
    "BX_SidingDark": ("BX_Siding", (0.42, 0.47, 0.52), None),
    "BX_SidingPale": ("BX_Siding", (0.86, 0.87, 0.85), None),
    "BX_Roof": ("BX_Roof", (0.50, 0.52, 0.55), None),
    "BX_RoofGreen": ("BX_Concrete", (0.30, 0.52, 0.36), None),
    "BX_Concrete": ("BX_Concrete", (0.80, 0.80, 0.78), None),
    "BX_ConcreteDark": ("BX_Concrete", (0.42, 0.42, 0.42), None),
    "BX_SteelDark": ("BX_Steel", (0.20, 0.22, 0.25), None),
    "BX_SteelGalv": ("BX_Steel", (0.68, 0.70, 0.72), None),
    "BX_SteelRed": ("BX_Steel", (0.62, 0.10, 0.08), None),
    "BX_SteelWhite": ("BX_Steel", (0.88, 0.88, 0.85), None),
    "BX_Tank": ("BX_Steel", (0.92, 0.80, 0.42), None),
    "BX_Shutter": ("BX_Shutter", (0.62, 0.66, 0.70), None),
    "BX_Hazard": ("BX_Hazard", (1, 1, 1), None),
    "BX_Black": (None, (0.02, 0.02, 0.022), None),
    "BX_GlassDark": (None, (0.03, 0.04, 0.05), None),
    "BX_WindowLit": ("BX_WindowLit", (1, 1, 1), ("BX_WindowLit_Emis", 2.5)),
    "BX_LampWarm": (None, (0.3, 0.22, 0.12), ((1.0, 0.72, 0.42), 14.0)),
    "BX_LampCool": (None, (0.25, 0.28, 0.3), ((0.82, 0.90, 1.0), 14.0)),
    "BX_Red": (None, (0.3, 0.02, 0.01), ((1.0, 0.08, 0.04), 16.0)),
    "BX_KeepEmissive": (None, (0.3, 0.28, 0.24), ((1.0, 0.92, 0.78), 10.0)),
    "BX_FacadeA": ("BX_FacadeA", (1, 1, 1), ("BX_FacadeA_Emis", 3.0)),
    "BX_FacadeB": ("BX_FacadeB", (1, 1, 1), ("BX_FacadeB_Emis", 3.0)),
    "BX_FarBody": ("BX_Concrete", (0.34, 0.34, 0.35), None),
    "BX_FarRoof": ("BX_Concrete", (0.22, 0.22, 0.23), None),
    "BX_FarTrim": ("BX_Steel", (0.22, 0.23, 0.25), None),
    "BX_FarLitCool": (None, (0.2, 0.22, 0.25), ((0.75, 0.86, 1.0), 6.0)),
    "BX_FarLitWarm": (None, (0.25, 0.2, 0.12), ((1.0, 0.70, 0.40), 6.0)),
    "BX_FarSign": (None, (0.1, 0.14, 0.2), ((0.30, 0.55, 1.0), 4.0)),
}


def make_materials():
    for name, (tex, col, emis) in MATS.items():
        m = bpy.data.materials.new(name); m.use_nodes = True
        nt = m.node_tree; bs = nt.nodes["Principled BSDF"]
        lin = [c ** 2.2 for c in col]
        bs.inputs["Base Color"].default_value = (*lin, 1); bs.inputs["Roughness"].default_value = 0.6
        if tex:
            p = os.path.join(TEX_DIR, tex + "_BaseColor.png")
            if os.path.exists(p):
                t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(p)
                mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.blend_type = "MULTIPLY"; mx.inputs[0].default_value = 1.0
                nt.links.new(t.outputs["Color"], mx.inputs[6]); mx.inputs[7].default_value = (*lin, 1)
                nt.links.new(mx.outputs[2], bs.inputs["Base Color"])
            pn = os.path.join(TEX_DIR, tex + "_Normal.png")
            if os.path.exists(pn):
                tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = bpy.data.images.load(pn); tn.image.colorspace_settings.name = "Non-Color"
                nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], bs.inputs["Normal"])
        if emis:
            src, strength = emis
            bs.inputs["Emission Strength"].default_value = strength
            if isinstance(src, str):
                te = nt.nodes.new("ShaderNodeTexImage"); te.image = bpy.data.images.load(os.path.join(TEX_DIR, src + ".png"))
                nt.links.new(te.outputs["Color"], bs.inputs["Emission Color"])
            else:
                bs.inputs["Emission Color"].default_value = (*src, 1)


make_materials()

X0, X1, ZS, ZN, AZ, HH, AH = -16.0, 16.0, -12.0, 12.0, 20.5, 6.0, 3.5
FW, FE, FS, FN, FHN = Face("W", X0), Face("E", X1), Face("S", ZS), Face("N", AZ), Face("N", ZN)
SKY_Z = (-9.0, -0.4, 8.6)


# ================================================================ 벽 부품
def downpipe(m, F, a, ytop, brackets=(1.2, 2.8, 4.4)):
    wbox(m, F, a - 0.12, a + 0.12, ytop, ytop + 0.10, 0.0, 0.20, "BX_SteelGalv")                 # 물구멍
    wbox(m, F, a - 0.17, a + 0.17, ytop - 0.32, ytop, 0.0, 0.24, "BX_SteelGalv", c=0.02)        # 물받이 통
    m.cyl(F.p(a, ytop - 0.32, 0.11), F.p(a, 0.34, 0.11), 0.05, "BX_SteelGalv", seg=10)
    m.cyl(F.p(a, 0.36, 0.11), F.p(a, 0.12, 0.25), 0.05, "BX_SteelGalv", seg=10)                  # 아래 굽은 끝
    for y in brackets:
        if y < ytop - 0.5:
            wbox(m, F, a - 0.075, a + 0.075, y - 0.02, y + 0.02, 0.0, 0.17, "BX_SteelDark")


def wall_pack(m, F, a, y, lamp="BX_LampCool"):
    wbox(m, F, a - 0.17, a + 0.17, y, y + 0.22, 0.0, 0.15, "BX_SteelDark", c=0.02)
    wbox(m, F, a - 0.13, a + 0.13, y + 0.02, y + 0.12, 0.15, 0.165, lamp)
    wbox(m, F, a - 0.19, a + 0.19, y + 0.22, y + 0.24, 0.0, 0.19, "BX_SteelDark")               # 갓
    m.cyl(F.p(a, y + 0.24, 0.02), F.p(a, y + 0.55, 0.02), 0.012, "BX_SteelGalv", seg=6)


def louver(m, F, a0, a1, y0, y1):
    """벽 환기 갤러리: 틀 + 비스듬한 살"""
    t = 0.05
    wbox(m, F, a0, a1, y0, y0 + t, 0.0, 0.07, "BX_SteelGalv"); wbox(m, F, a0, a1, y1 - t, y1, 0.0, 0.07, "BX_SteelGalv")
    wbox(m, F, a0, a0 + t, y0 + t, y1 - t, 0.0, 0.07, "BX_SteelGalv"); wbox(m, F, a1 - t, a1, y0 + t, y1 - t, 0.0, 0.07, "BX_SteelGalv")
    wbox(m, F, a0 + t, a1 - t, y0 + t, y1 - t, 0.0, 0.012, "BX_Black")
    n = max(3, int((y1 - y0 - 2 * t) / 0.085))
    step = (y1 - y0 - 2 * t) / n
    for i in range(n):
        yb = y0 + t + i * step
        p0 = F.p(a0 + t, yb + step * 0.55, 0.015); p1 = F.p(a1 - t, yb + step * 0.55, 0.015)
        q0 = F.p(a0 + t, yb + 0.005, 0.06); q1 = F.p(a1 - t, yb + 0.005, 0.06)
        dy = 0.012
        v = [p0, p1, q1, q0, (p0[0], p0[1] + dy, p0[2]), (p1[0], p1[1] + dy, p1[2]), (q1[0], q1[1] + dy, q1[2]), (q0[0], q0[1] + dy, q0[2])]
        m.add(v, [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], "BX_SteelGalv")


def window(m, F, a0, a1, y0, y1, lit=True, bars=True):
    t = 0.05
    wbox(m, F, a0 - t, a1 + t, y0 - t, y0, 0.0, 0.06, "BX_SteelDark"); wbox(m, F, a0 - t, a1 + t, y1, y1 + t, 0.0, 0.06, "BX_SteelDark")
    wbox(m, F, a0 - t, a0, y0, y1, 0.0, 0.06, "BX_SteelDark"); wbox(m, F, a1, a1 + t, y0, y1, 0.0, 0.06, "BX_SteelDark")
    wbox(m, F, a0, a1, y0, y1, 0.0, 0.02, "BX_WindowLit" if lit else "BX_GlassDark", uv="fit" if lit else None)
    n = max(1, round((a1 - a0) / 0.9))
    for i in range(1, n):
        x = a0 + (a1 - a0) * i / n
        wbox(m, F, x - 0.02, x + 0.02, y0, y1, 0.02, 0.045, "BX_SteelDark")
    wbox(m, F, a0 - t - 0.04, a1 + t + 0.04, y0 - t - 0.04, y0 - t, 0.0, 0.10, "BX_Concrete")                      # 창턱
    if bars:
        for k in (1, 2):
            y = y0 + (y1 - y0) * k / 3
            m.cyl(F.p(a0 - 0.02, y, 0.07), F.p(a1 + 0.02, y, 0.07), 0.009, "BX_SteelGalv", seg=6)


def ac_wall(m, F, a, y):
    """벽걸이 실외기(받침대 위)"""
    for s in (-0.3, 0.3):
        wbox(m, F, a + s - 0.015, a + s + 0.015, y - 0.04, y, 0.0, 0.48, "BX_SteelGalv")
        m.cyl(F.p(a + s, y - 0.36, 0.01), F.p(a + s, y - 0.03, 0.44), 0.012, "BX_SteelGalv", seg=6)
    wbox(m, F, a - 0.42, a + 0.42, y, y + 0.58, 0.10, 0.42, "BX_SteelWhite", c=0.02)
    m.cyl(F.p(a - 0.12, y + 0.29, 0.42), F.p(a - 0.12, y + 0.29, 0.432), 0.22, "BX_SteelDark", seg=16)
    m.cyl(F.p(a - 0.12, y + 0.29, 0.43), F.p(a - 0.12, y + 0.29, 0.44), 0.05, "BX_SteelGalv", seg=8)
    m.pipe([F.p(a + 0.42, y + 0.15, 0.2), F.p(a + 0.52, y + 0.15, 0.2), F.p(a + 0.52, y + 0.15, 0.0)], 0.015, "BX_Black", seg=6)


def conduit(m, F, pts, clamps=1.5):
    """pts: (a, y) 꺾은선. 벽에서 2.5cm 뜬 전선관 + 고정쇠"""
    P = [F.p(a, y, 0.025) for a, y in pts]
    m.pipe(P, 0.012, "BX_SteelGalv", seg=6)
    for (a0, y0), (a1, y1) in zip(pts, pts[1:]):
        L = math.hypot(a1 - a0, y1 - y0); n = int(L / clamps)
        for i in range(1, n + 1):
            t = i / (n + 1); a = a0 + (a1 - a0) * t; y = y0 + (y1 - y0) * t
            wbox(m, F, a - 0.02, a + 0.02, y - 0.02, y + 0.02, 0.0, 0.042, "BX_SteelDark")


def shutter_door(m, F, a0, a1, top, open_h, motor_side=1):
    """말아 올리는 셔터. open_h: 바닥에서 셔터 아랫단까지(0이면 닫힘). 벽 안쪽(d<0)으로 5~13cm 들어가 문틀 안에 선다"""
    # 문틀·모서리 보호대
    for (b0, b1, g0, g1) in ((a0 - 0.18, a0, a0 - 0.21, a0), (a1, a1 + 0.18, a1, a1 + 0.21)):
        wbox(m, F, b0, b1, 0.0, top, 0.0, 0.06, "BX_SteelDark")
        wbox(m, F, g0, g1, 0.0, 1.2, 0.0, 0.09, "BX_Hazard", c=0.012)
    # 길잡이 홈
    wbox(m, F, a0, a0 + 0.07, 0.0, top, -0.13, -0.03, "BX_SteelGalv"); wbox(m, F, a1 - 0.07, a1, 0.0, top, -0.13, -0.03, "BX_SteelGalv")
    # 덮개 상자
    wbox(m, F, a0 - 0.30, a1 + 0.30, top, top + 0.56, 0.0, 0.46, "BX_SteelDark", c=0.03)
    for b in (a0 - 0.33, a1 + 0.30):
        wbox(m, F, b, b + 0.03, top - 0.02, top + 0.58, 0.0, 0.48, "BX_SteelGalv")
    # 셔터 막과 아랫단
    wbox(m, F, a0 + 0.07, a1 - 0.07, open_h + 0.09, top, -0.10, -0.06, "BX_Shutter")
    wbox(m, F, a0 + 0.07, a1 - 0.07, open_h + 0.03, open_h + 0.09, -0.12, -0.04, "BX_Hazard")
    wbox(m, F, a0 + 0.07, a1 - 0.07, open_h, open_h + 0.03, -0.095, -0.065, "BX_Black")
    # 전동기·사슬·조작함
    ms = a1 + 0.30 if motor_side > 0 else a0 - 0.62
    wbox(m, F, ms, ms + 0.32, top + 0.05, top + 0.45, 0.0, 0.40, "BX_SteelGalv", c=0.02)
    ca = ms + 0.16
    for d in (0.16, 0.24):
        m.cyl(F.p(ca, top + 0.05, d), F.p(ca, 1.35, d), 0.008, "BX_SteelGalv", seg=5)
    wbox(m, F, ca - 0.11, ca + 0.11, 1.25, 1.60, 0.0, 0.10, "BX_SteelGalv", c=0.012)
    wbox(m, F, ca - 0.05, ca - 0.01, 1.47, 1.53, 0.10, 0.112, "BX_SteelRed"); wbox(m, F, ca + 0.01, ca + 0.05, 1.47, 1.53, 0.10, 0.112, "BX_SteelDark")
    m.cyl(F.p(ca + 0.07, 1.60, 0.03), F.p(ca + 0.07, top + 0.05, 0.03), 0.012, "BX_SteelGalv", seg=6)


def fake_door(m, F, a0, a1, h=2.1):
    t = 0.07
    wbox(m, F, a0 - t, a0, 0.0, h + t, 0.0, 0.05, "BX_SteelDark"); wbox(m, F, a1, a1 + t, 0.0, h + t, 0.0, 0.05, "BX_SteelDark")
    wbox(m, F, a0, a1, h, h + t, 0.0, 0.05, "BX_SteelDark")
    wbox(m, F, a0, a1, 0.02, h, 0.0, 0.03, "BX_SteelGalv")
    wbox(m, F, a0 + 0.08, a1 - 0.08, 0.15, 0.9, 0.03, 0.036, "BX_SteelDark"); wbox(m, F, a0 + 0.08, a1 - 0.08, 1.1, h - 0.15, 0.03, 0.036, "BX_SteelDark")
    wbox(m, F, a1 - 0.14, a1 - 0.10, 0.95, 1.08, 0.03, 0.09, "BX_SteelGalv")
    wbox(m, F, a0 - 0.1, a1 + 0.1, 0.0, 0.03, 0.0, 0.35, "BX_Concrete")


def wallkit():
    m = M("WH7_WallKit")
    # ---- 바닥 콘크리트 띠(굽도리). 문·환기구 자리는 비운다
    ph, pd = 0.35, 0.05
    for (z0, z1) in ((-12.05, -8.56), (-7.24, -3.21), (1.21, 11.92), (13.88, 20.55)):
        wbox(m, FW, z0, z1, 0.0, ph, -0.01, pd, "BX_Concrete", c=0.015)
    wbox(m, FS, -16.05, 16.05, 0.0, ph, -0.01, pd, "BX_Concrete", c=0.015)
    wbox(m, FE, -12.05, 20.55, 0.0, ph, -0.01, pd, "BX_Concrete", c=0.015)
    wbox(m, FN, -16.05, 16.05, 0.0, ph, -0.01, pd, "BX_Concrete", c=0.015)
    # ---- 모서리 마감
    for F, a in ((FW, -11.95), (FE, -11.95)):
        wbox(m, F, a - 0.05, a + 0.07, ph, 5.75, 0.0, 0.02, "BX_SteelDark")
    for a in (-15.95, 15.95):
        wbox(m, FS, a - 0.07, a + 0.07, ph, 5.75, 0.0, 0.02, "BX_SteelDark")
        wbox(m, FN, a - 0.07, a + 0.07, ph, 3.30, 0.0, 0.02, "BX_SteelDark")
    for F in (FW, FE):
        wbox(m, F, 20.38, 20.50, ph, 3.30, 0.0, 0.02, "BX_SteelDark")
        wbox(m, F, 11.94, 12.06, AH + 0.45, 5.75, 0.0, 0.02, "BX_SteelDark")    # 홀·사무동 만나는 선(사무동 지붕 위)

    # ================= 서벽(야드 쪽) =================
    shutter_door(m, FW, -3.0, 1.0, 3.5, 3.05, motor_side=1)
    # 환기구 틀 + 떼어 벽에 기대 놓은 갤러리 덮개(남쪽, 07 숫자 아래)
    wbox(m, FW, -8.56, -8.50, 0.0, 1.41, -0.02, 0.035, "BX_SteelGalv"); wbox(m, FW, -7.30, -7.24, 0.0, 1.41, -0.02, 0.035, "BX_SteelGalv")
    wbox(m, FW, -8.56, -7.24, 1.35, 1.41, -0.02, 0.035, "BX_SteelGalv")
    for z in (-8.44, -7.36):
        wbox(m, FW, z - 0.02, z + 0.02, 1.40, 1.46, 0.0, 0.05, "BX_SteelDark")                                # 빈 경첩
    lean = lambda p: (p[0] - (1.30 - p[1]) * 0.17, p[1], p[2])                                                 # 아래가 벽에서 22cm
    g0, g1 = -10.05, -8.80
    for (b0, b1, y0, y1) in ((g0, g1, 0.01, 0.06), (g0, g1, 1.25, 1.30), (g0, g0 + 0.05, 0.06, 1.25), (g1 - 0.05, g1, 0.06, 1.25)):
        wbox(m, FW, b0, b1, y0, y1, 0.0, 0.04, "BX_SteelGalv", fn=lean)
    for i in range(13):
        y = 0.10 + i * 0.09
        wbox(m, FW, g0 + 0.05, g1 - 0.05, y, y + 0.012, 0.0, 0.035, "BX_SteelGalv", fn=lambda p, y=y: lean((p[0] - (p[1] - y) * 2.0, p[1], p[2])))
    # 간판 틀(간판 면은 기존 것 그대로: 가운데 y 4.7, z -5.2, 3.4 × 1.06) + 위에서 비추는 등 3개
    sa0, sa1, sy0, sy1 = -6.90, -3.50, 4.17, 5.23
    wbox(m, FW, sa0 - 0.03, sa1 + 0.03, sy0 - 0.03, sy1 + 0.03, 0.0, 0.015, "BX_SteelDark")
    b = 0.07
    wbox(m, FW, sa0 - b, sa1 + b, sy1, sy1 + b, 0.0, 0.075, "BX_SteelDark", c=0.012); wbox(m, FW, sa0 - b, sa1 + b, sy0 - b, sy0, 0.0, 0.075, "BX_SteelDark", c=0.012)
    wbox(m, FW, sa0 - b, sa0, sy0, sy1, 0.0, 0.075, "BX_SteelDark", c=0.012); wbox(m, FW, sa1, sa1 + b, sy0, sy1, 0.0, 0.075, "BX_SteelDark", c=0.012)
    for a in (sa0 - 0.035, sa1 + 0.035):
        for y in (sy0 + 0.1, sy1 - 0.1):
            m.cyl(FW.p(a, y, 0.075), FW.p(a, y, 0.083), 0.012, "BX_SteelGalv", seg=6)
    for a in (-6.3, -5.2, -4.1):
        wbox(m, FW, a - 0.05, a + 0.05, 5.57, 5.67, 0.0, 0.02, "BX_SteelDark")
        m.pipe([FW.p(a, 5.62, 0.02), FW.p(a, 5.70, 0.22), FW.p(a, 5.71, 0.40), FW.p(a, 5.64, 0.54), FW.p(a, 5.52, 0.58)], 0.013, "BX_SteelDark", seg=6)
        m.cyl(FW.p(a, 5.52, 0.58), FW.p(a, 5.40, 0.62), 0.035, "BX_SteelDark", seg=12, r2=0.12)
        m.cyl(FW.p(a, 5.415, 0.615), FW.p(a, 5.40, 0.62), 0.07, "BX_LampWarm", seg=10)
    conduit(m, FW, [(-6.3, 5.715), (-3.22, 5.715), (-3.22, 4.06)], clamps=1.1)
    # 하역문 옆·사무동 문 위 벽등
    wall_pack(m, FW, 1.95, 4.30); wall_pack(m, FW, -11.2, 4.30)
    # 물받이·홈통
    for a in (-11.55, 2.75, 10.9):
        downpipe(m, FW, a, 5.70)
    downpipe(m, FW, 20.1, 3.25, brackets=(1.3,))
    # 높은 환기 갤러리, 분전함, 소화전함, 전선관
    louver(m, FW, 4.3, 5.7, 4.55, 5.25); louver(m, FW, 7.5, 8.9, 4.55, 5.25)
    wbox(m, FW, 8.95, 9.85, 0.95, 1.95, 0.0, 0.24, "BX_SteelGalv", c=0.02)                                   # 분전함
    wbox(m, FW, 9.00, 9.80, 1.00, 1.90, 0.24, 0.247, "BX_SteelGalv")
    wbox(m, FW, 9.70, 9.74, 1.38, 1.52, 0.247, 0.275, "BX_SteelDark")
    wbox(m, FW, 9.15, 9.45, 1.55, 1.75, 0.247, 0.25, "BX_Hazard")
    conduit(m, FW, [(9.4, 1.95), (9.4, 3.75), (1.62, 3.75)], clamps=1.6)
    wbox(m, FW, 5.75, 6.45, 0.90, 1.60, 0.0, 0.18, "BX_SteelRed", c=0.02)                                    # 소화전함
    wbox(m, FW, 5.85, 6.35, 1.05, 1.45, 0.18, 0.185, "BX_GlassDark")
    wbox(m, FW, 6.02, 6.18, 1.66, 1.72, 0.0, 0.05, "BX_SteelRed")                                            # 표지(빛나지 않음: 경보등으로 읽히지 않게)
    # 사무동 서문: 문틀·차양·차양 아래 등
    wbox(m, FW, 11.92, 12.0, 0.0, 2.48, -0.03, 0.045, "BX_SteelDark"); wbox(m, FW, 13.8, 13.88, 0.0, 2.48, -0.03, 0.045, "BX_SteelDark")
    wbox(m, FW, 11.92, 13.88, 2.40, 2.48, -0.03, 0.045, "BX_SteelDark")
    wbox(m, FW, 11.6, 14.2, 2.62, 2.70, 0.0, 0.95, "BX_SteelDark", c=0.012)
    wbox(m, FW, 11.58, 14.22, 2.56, 2.74, 0.95, 0.99, "BX_SteelGalv")
    for a in (11.6, 14.17):
        wbox(m, FW, a, a + 0.03, 2.56, 2.74, 0.0, 0.95, "BX_SteelGalv")
    for a in (11.8, 14.0):
        m.cyl(FW.p(a, 3.22, 0.02), FW.p(a, 2.70, 0.86), 0.012, "BX_SteelGalv", seg=6)
        wbox(m, FW, a - 0.04, a + 0.04, 3.18, 3.26, 0.0, 0.03, "BX_SteelDark")
    wbox(m, FW, 12.55, 13.25, 2.585, 2.62, 0.30, 0.42, "BX_LampCool")
    wbox(m, FW, 12.50, 13.30, 2.60, 2.62, 0.27, 0.45, "BX_SteelDark")
    # 사무동 서벽: 실외기, 높은 창
    ac_wall(m, FW, 14.92, 2.80 - 0.25)
    window(m, FW, 15.8, 18.8, 2.25, 2.95, lit=True)

    # ================= 남벽 =================
    for a in (-9.3, -1.3, 6.7):
        louver(m, FS, a, a + 1.4, 4.55, 5.25)
    for a in (-8.0, 8.0):
        downpipe(m, FS, a, 5.70)
    fake_door(m, FS, 11.0, 12.0); wall_pack(m, FS, 11.5, 2.45, lamp="BX_LampWarm")
    conduit(m, FS, [(11.5, 3.0), (11.5, 3.9), (-9.0, 3.9)], clamps=2.5)

    # ================= 동벽 =================
    shutter_door(m, FE, -6.0, -2.0, 3.5, 0.0, motor_side=-1)
    wall_pack(m, FE, -4.0, 4.35); wall_pack(m, FE, 15.0, 2.9, lamp="BX_LampWarm")
    for a in (-9.5, 4.5):
        downpipe(m, FE, a, 5.70)
    downpipe(m, FE, 20.1, 3.25, brackets=(1.3,))
    louver(m, FE, 0.2, 1.6, 4.55, 5.25); louver(m, FE, 9.9, 11.3, 4.55, 5.25)
    ac_wall(m, FE, 17.0, 2.3)
    # 지붕 사다리(등받이 테 포함)
    la = 7.2
    for s in (-0.22, 0.22):
        m.cyl(FE.p(la + s, 0.35, 0.20), FE.p(la + s, 7.55, 0.20), 0.02, "BX_SteelGalv", seg=6)
        for y in (0.6, 2.2, 3.8, 5.4):
            wbox(m, FE, la + s - 0.02, la + s + 0.02, y - 0.02, y + 0.02, 0.0, 0.20, "BX_SteelGalv")
    y = 0.6
    while y < 6.65:
        m.cyl(FE.p(la - 0.22, y, 0.20), FE.p(la + 0.22, y, 0.20), 0.012, "BX_SteelGalv", seg=5); y += 0.30
    hoop = [(math.cos(math.radians(t)) * 0.36, math.sin(math.radians(t)) * 0.52) for t in range(-10, 191, 25)]
    for y in (2.5, 3.5, 4.5, 5.5, 6.5, 7.4):
        pts = [FE.p(la + hx, y, 0.20 + hd) for hx, hd in hoop]
        m.pipe(pts, 0.012, "BX_SteelGalv", seg=4)
    for i in (1, 3, 4, 5, 7):
        hx, hd = hoop[i]
        m.cyl(FE.p(la + hx, 2.5, 0.20 + hd), FE.p(la + hx, 7.4, 0.20 + hd), 0.010, "BX_SteelGalv", seg=4)

    # ================= 사무동 북벽 =================
    window(m, FN, -13.4, -10.4, 2.25, 2.95, lit=True); window(m, FN, -6.6, -3.6, 2.25, 2.95, lit=False); window(m, FN, -1.2, 1.8, 2.25, 2.95, lit=True)
    for a in (-8.4, 3.4, 12.0):
        ac_wall(m, FN, a, 2.3)
    for a in (-15.3, 5.5, 15.3):
        downpipe(m, FN, a, 3.25, brackets=(1.3,))
    conduit(m, FN, [(-8.9, 2.45), (-8.9, 3.1), (12.5, 3.1), (12.5, 2.45)], clamps=3.0)

    # ================= 홀 북벽(사무동 지붕 위) =================
    wbox(m, FHN, -15.8, 15.8, 3.68, 3.86, 0.0, 0.03, "BX_SteelGalv")                                         # 지붕 물막이 띠
    for a in (-9.7, -0.7, 8.3):
        louver(m, FHN, a, a + 1.4, 4.6, 5.3)
    return m.build()


# ================================================================ 지붕
def hvac(m, cx, cz, y, sx=2.6, sz=1.4, h=1.3):
    for dz in (-sz * 0.35, sz * 0.35):
        m.box((cx - sx / 2 - 0.1, y, cz + dz - 0.06), (cx + sx / 2 + 0.1, y + 0.14, cz + dz + 0.06), "BX_SteelDark")
    y0 = y + 0.14
    m.cbox((cx - sx / 2, y0, cz - sz / 2), (cx + sx / 2, y0 + h, cz + sz / 2), "BX_SteelGalv", c=0.03)
    for dx in (-sx * 0.24, sx * 0.24):
        m.cyl((cx + dx, y0 + h, cz), (cx + dx, y0 + h + 0.10, cz), 0.42, "BX_SteelDark", seg=18)
        m.cyl((cx + dx, y0 + h + 0.10, cz), (cx + dx, y0 + h + 0.13, cz), 0.12, "BX_SteelGalv", seg=10)
    m.box((cx - sx / 2 + 0.15, y0 + 0.2, cz - sz / 2 - 0.012), (cx + sx / 2 - 0.15, y0 + h - 0.2, cz - sz / 2), "BX_Black")
    for i in range(7):
        yy = y0 + 0.25 + i * (h - 0.5) / 7
        m.box((cx - sx / 2 + 0.15, yy, cz - sz / 2 - 0.035), (cx + sx / 2 - 0.15, yy + 0.02, cz - sz / 2), "BX_SteelGalv")
    # 덕트: 옆으로 나와 지붕으로 내려간다
    m.cbox((cx + sx / 2, y0 + 0.35, cz - 0.3), (cx + sx / 2 + 1.5, y0 + 0.95, cz + 0.3), "BX_SteelGalv", c=0.02)
    m.cbox((cx + sx / 2 + 1.1, y, cz - 0.3), (cx + sx / 2 + 1.7, y0 + 0.95, cz + 0.3), "BX_SteelGalv", c=0.02)


def roof_vent(m, cx, cz, y):
    m.cyl((cx, y, cz), (cx, y + 0.45, cz), 0.22, "BX_SteelGalv", seg=12)
    m.cyl((cx, y + 0.45, cz), (cx, y + 0.52, cz), 0.40, "BX_SteelGalv", seg=14)
    m.cyl((cx, y + 0.52, cz), (cx, y + 0.68, cz), 0.40, "BX_SteelGalv", seg=14, r2=0.10)


def parapet_ring(m, x0, x1, z0, z1, y0, y1, t, mat, cap="BX_SteelGalv", sides="WSEN"):
    """바깥면이 x0/x1/z0/z1 인 난간벽 + 덮개"""
    segs = []
    if "W" in sides: segs.append(((x0, y0, z0), (x0 + t, y1, z1)))
    if "E" in sides: segs.append(((x1 - t, y0, z0), (x1, y1, z1)))
    if "S" in sides: segs.append(((x0 + t, y0, z0), (x1 - t, y1, z0 + t)))
    if "N" in sides: segs.append(((x0 + t, y0, z1 - t), (x1 - t, y1, z1)))
    for lo, hi in segs:
        m.box(lo, hi, mat)
        ex = 0.035
        m.cbox((lo[0] - ex, y1, lo[2] - ex), (hi[0] + ex, y1 + 0.06, hi[2] + ex), cap, c=0.012)


def roof():
    m = M("WH7_Roof")
    yd0, yd1 = 6.02, 6.20
    zs = [-11.8]
    for sz in SKY_Z: zs += [sz - 0.8, sz + 0.8]
    zs.append(11.8)
    for i in range(0, len(zs), 2):
        m.box((-15.8, yd0, zs[i]), (15.8, yd1, zs[i + 1]), "BX_Roof")
    for sz in SKY_Z:
        m.box((-15.8, yd0, sz - 0.8), (-13.0, yd1, sz + 0.8), "BX_Roof"); m.box((13.0, yd0, sz - 0.8), (15.8, yd1, sz + 0.8), "BX_Roof")
        # 채광창 턱과 살(안쪽 천장 살 1.3m 간격과 같은 자리)
        m.box((-13.12, yd0, sz - 0.92), (13.12, 6.46, sz - 0.80), "BX_SteelGalv"); m.box((-13.12, yd0, sz + 0.80), (13.12, 6.46, sz + 0.92), "BX_SteelGalv")
        m.box((-13.12, yd0, sz - 0.80), (-13.0, 6.46, sz + 0.80), "BX_SteelGalv"); m.box((13.0, yd0, sz - 0.80), (13.12, 6.46, sz + 0.80), "BX_SteelGalv")
        x = -13.0
        while x <= 13.01:
            if -12.9 < x < 12.9: m.box((x - 0.025, 6.40, sz - 0.80), (x + 0.025, 6.46, sz + 0.80), "BX_SteelDark")
            x += 1.3
        m.box((-13.0, 6.41, sz - 0.02), (13.0, 6.47, sz + 0.02), "BX_SteelDark")
    # 난간벽(외벽 위 띠 포함: 벽면에서 4cm 나온다)
    parapet_ring(m, X0 - 0.04, X1 + 0.04, ZS - 0.04, ZN + 0.04, 5.75, 6.62, 0.25, "BX_SteelDark")
    # 지붕 설비
    hvac(m, -6.5, -4.7, yd1); hvac(m, 6.0, 4.1, yd1)
    for (x, z) in ((-12.5, -4.7), (12.0, -4.7), (-11.0, 4.1), (0.5, 4.1), (13.5, 10.6), (-13.5, -11.0)):
        roof_vent(m, x, z, yd1)
    m.cyl((-14.0, yd1 + 0.17, 3.2), (3.0, yd1 + 0.17, 3.2), 0.06, "BX_SteelGalv", seg=8)
    x = -13.5
    while x < 3.0:
        m.box((x - 0.08, yd1, 3.05), (x + 0.08, yd1 + 0.11, 3.35), "BX_ConcreteDark"); x += 2.75
    # 안테나 기둥 + 항공 장애등
    m.cyl((14.6, yd1, -10.8), (14.6, 9.6, -10.8), 0.045, "BX_SteelGalv", seg=8)
    m.box((14.3, yd1, -11.1), (14.9, yd1 + 0.08, -10.5), "BX_ConcreteDark")
    for y in (8.2, 8.9):
        m.cyl((14.1, y, -10.8), (15.1, y, -10.8), 0.015, "BX_SteelGalv", seg=5)
    m.cbox((14.52, 9.6, -10.88), (14.68, 9.78, -10.72), "BX_Red", c=0.02)
    for k in range(3):
        ang = math.radians(90 + 120 * k)
        m.cyl((14.6, 8.0, -10.8), (14.6 + math.cos(ang) * 1.4, yd1, -10.8 + math.sin(ang) * 1.2), 0.006, "BX_SteelGalv", seg=4)
    return m.build()


def annex_roof():
    m = M("WH7_AnnexRoof")
    y1 = 3.66
    m.box((-15.8, 3.52, 12.02), (15.8, y1, 20.3), "BX_RoofGreen")
    parapet_ring(m, X0 - 0.04, X1 + 0.04, 12.0, AZ + 0.04, 3.30, 3.95, 0.24, "BX_Concrete", sides="WEN")
    # 물탱크(받침대 위)
    tx, tz = 10.5, 16.6
    for dx in (-0.8, 0.8):
        for dz in (-0.8, 0.8):
            m.box((tx + dx - 0.05, y1, tz + dz - 0.05), (tx + dx + 0.05, y1 + 0.8, tz + dz + 0.05), "BX_SteelDark")
    for dz in (-0.8, 0.8):
        m.box((tx - 0.9, y1 + 0.74, tz + dz - 0.05), (tx + 0.9, y1 + 0.82, tz + dz + 0.05), "BX_SteelDark")
    for dx in (-0.8, 0.8):
        m.box((tx + dx - 0.05, y1 + 0.74, tz - 0.9), (tx + dx + 0.05, y1 + 0.82, tz + 0.9), "BX_SteelDark")
    m.cyl((tx, y1 + 0.82, tz), (tx, y1 + 2.35, tz), 1.0, "BX_Tank", seg=20)
    for yy in (1.2, 1.9):
        m.cyl((tx, y1 + yy, tz), (tx, y1 + yy + 0.05, tz), 1.03, "BX_Tank", seg=20)
    m.cyl((tx, y1 + 2.35, tz), (tx, y1 + 2.62, tz), 1.0, "BX_Tank", seg=20, r2=0.35)
    m.cyl((tx, y1 + 2.62, tz), (tx, y1 + 2.68, tz), 0.36, "BX_SteelDark", seg=12)
    m.pipe([(tx - 1.0, y1 + 0.95, tz), (tx - 1.35, y1 + 0.95, tz), (tx - 1.35, y1 + 0.06, tz), (tx - 1.35, y1 + 0.06, 12.3)], 0.035, "BX_SteelGalv", seg=6)
    # 바닥 실외기 3대(홀 벽 쪽)와 배관
    for x in (-12.5, -9.8, -2.5):
        m.box((x - 0.5, y1, 12.55), (x + 0.5, y1 + 0.08, 12.65), "BX_ConcreteDark"); m.box((x - 0.5, y1, 13.05), (x + 0.5, y1 + 0.08, 13.15), "BX_ConcreteDark")
        m.cbox((x - 0.47, y1 + 0.08, 12.5), (x + 0.47, y1 + 0.85, 13.2), "BX_SteelWhite", c=0.02)
        m.cyl((x - 0.1, y1 + 0.46, 13.2), (x - 0.1, y1 + 0.46, 13.215), 0.27, "BX_SteelDark", seg=16)
        m.pipe([(x + 0.47, y1 + 0.2, 12.7), (x + 0.62, y1 + 0.2, 12.7), (x + 0.62, y1 + 0.2, 12.08)], 0.018, "BX_Black", seg=6)
    # 지붕 출입 뚜껑, 환기통
    m.cbox((3.2, y1, 17.6), (4.3, y1 + 0.35, 18.7), "BX_SteelGalv", c=0.02)
    m.box((3.25, y1 + 0.35, 17.65), (4.25, y1 + 0.39, 18.65), "BX_SteelDark")
    roof_vent(m, -6.0, 17.5, y1); roof_vent(m, 13.8, 19.0, y1)
    return m.build()


def apron():
    """하역문 앞 콘크리트 포장(슬래브 4장, 줄눈 4cm) + 문턱 철판. 두께 1cm"""
    m = M("WH7_Apron")
    for (x0, x1) in ((-21.0, -18.52), (-18.48, -16.02)):
        for (z0, z1) in ((-4.2, -1.02), (-0.98, 2.2)):
            m.box((x0, -0.02, z0), (x1, 0.010, z1), "BX_Concrete")
    m.box((-21.0, -0.02, -4.2), (-16.02, 0.004, 2.2), "BX_ConcreteDark")
    m.box((-16.2, -0.02, -3.0), (-15.85, 0.014, 1.0), "BX_SteelGalv")
    return m.build()


def drain():
    """배수구 0.7m: 틀 + 살(원점 = 바닥 가운데)"""
    m = M("BX_Drain")
    s = 0.35
    m.box((-s, -0.02, -s), (s, 0.003, s), "BX_Black")
    for (lo, hi) in (((-s, 0, -s), (s, 0.014, -s + 0.05)), ((-s, 0, s - 0.05), (s, 0.014, s)), ((-s, 0, -s + 0.05), (-s + 0.05, 0.014, s - 0.05)), ((s - 0.05, 0, -s + 0.05), (s, 0.014, s - 0.05))):
        m.box(lo, hi, "BX_SteelDark")
    for i in range(9):
        x = -0.24 + i * 0.06
        m.box((x - 0.012, 0.0, -s + 0.05), (x + 0.012, 0.012, s - 0.05), "BX_SteelDark")
    for z in (-0.1, 0.1):
        m.box((-s + 0.05, 0.0, z - 0.012), (s - 0.05, 0.010, z + 0.012), "BX_SteelDark")
    return m.build()


def wall_lamp():
    """사무동 벽등(옛 WallLamp 상자 0.6 × 0.08 × 0.12 자리). 원점 = 옛 상자 중심, 벽은 +Z 쪽 6cm, 빛나는 면은 -Z·아래"""
    m = M("BX_WallLamp")
    m.box((-0.32, -0.07, 0.045), (0.32, 0.07, 0.06), "BX_SteelDark")                        # 벽판
    m.cbox((-0.31, -0.045, -0.045), (0.31, 0.06, 0.045), "BX_SteelDark", c=0.012)           # 몸통
    m.cbox((-0.285, -0.062, -0.058), (0.285, 0.02, -0.02), "BX_KeepEmissive", c=0.01)       # 확산판
    for x in (-0.31, 0.31):
        m.cbox((x - 0.018, -0.068, -0.064), (x + 0.018, 0.064, 0.047), "BX_SteelGalv", c=0.006)
    m.cyl((0.22, 0.06, 0.03), (0.22, 0.30, 0.03), 0.010, "BX_SteelGalv", seg=6)
    return m.build()


# ================================================================ 먼 건물
def ring(m, x0, x1, z0, z1, y0, y1, d, mat):
    m.box((x0 - d, y0, z0 - d), (x1 + d, y1, z0), mat); m.box((x0 - d, y0, z1), (x1 + d, y1, z1 + d), mat)
    m.box((x0 - d, y0, z0), (x0, y1, z1), mat); m.box((x1, y0, z0), (x1 + d, y1, z1), mat)


def body(m, x0, x1, z0, z1, y0, y1, fac):
    m.box((x0, y0, z0), (x1, y1, z1), fac, top="BX_FarRoof")


def roof_parapet(m, x0, x1, z0, z1, y, h=1.0):
    ring(m, x0 + 0.3, x1 - 0.3, z0 + 0.3, z1 - 0.3, y, y + h, 0.3, "BX_FarBody")


def antenna(m, x, z, y, h=8.0):
    m.cyl((x, y, z), (x, y + h, z), 0.12, "BX_FarTrim", seg=6)
    m.box((x - 0.3, y + h, z - 0.3), (x + 0.3, y + h + 0.6, z + 0.3), "BX_Red")


def roof_units(m, rnd, x0, x1, z0, z1, y, n=3):
    for _ in range(n):
        cx = rnd.uniform(x0 + 2, x1 - 2); cz = rnd.uniform(z0 + 2, z1 - 2)
        sx, sz = rnd.uniform(1.6, 3.2), rnd.uniform(1.4, 2.4)
        m.box((cx - sx / 2, y, cz - sz / 2), (cx + sx / 2, y + rnd.uniform(1.2, 2.0), cz + sz / 2), "BX_FarTrim")


def sign_frame(m, x0, x1, z, y, h, mat):
    """옥상 광고판(글자 없는 빛 판) + 받침 격자"""
    for x in (x0 + 0.4, (x0 + x1) / 2, x1 - 0.4):
        m.box((x - 0.12, y, z - 0.12), (x + 0.12, y + h + 1.4, z + 0.12), "BX_FarTrim")
        m.cyl((x, y, z - 2.2), (x, y + h + 1.0, z - 0.1), 0.07, "BX_FarTrim", seg=4)
    m.box((x0, y + 1.4, z + 0.12), (x1, y + 1.4 + h, z + 0.30), "BX_FarTrim")
    m.box((x0 + 0.25, y + 1.65, z + 0.30), (x1 - 0.25, y + 1.15 + h, z + 0.34), mat)


def fb_office_a():
    m = M("FB_OfficeA"); m.fac = (0, 0); rnd = random.Random(1)
    w, d, pod, fl = 25.6, 16.0, 4.2, 9
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2; top = pod + fl * 3.2
    m.box((x0 - 0.4, -0.5, z0 - 0.4), (x1 + 0.4, pod, z1 + 0.4), "BX_FarBody")
    m.box((x0 + 2, 0.4, z1 + 0.4), (x1 - 2, 3.2, z1 + 0.46), "BX_FarLitCool")                # 1층 유리 로비
    for i in range(5):
        x = x0 + 2 + (w - 4) * i / 4
        m.box((x - 0.25, 0, z1 + 0.4), (x + 0.25, pod, z1 + 0.6), "BX_FarBody")
    m.box((-4, 3.4, z1 + 0.4), (4, 3.7, z1 + 3.0), "BX_FarTrim")
    body(m, x0, x1, z0, z1, pod, top, "BX_FacadeA")
    for k in range(fl + 1):
        ring(m, x0, x1, z0, z1, pod + k * 3.2 - 0.15, pod + k * 3.2 + 0.15, 0.22, "BX_FarBody")
    for (x, z) in ((x0, z0), (x1, z0), (x0, z1), (x1, z1)):
        m.box((x - 0.45, pod, z - 0.45), (x + 0.45, top, z + 0.45), "BX_FarBody")
    roof_parapet(m, x0, x1, z0, z1, top)
    m.box((-3.5, top, -3.0), (3.5, top + 3.4, 3.0), "BX_FarBody"); m.box((-3.8, top + 3.4, -3.3), (3.8, top + 3.7, 3.3), "BX_FarTrim")
    roof_units(m, rnd, x0, -4, z0, z1, top, 3); roof_units(m, rnd, 4, x1, z0, z1, top, 2)
    sign_frame(m, -6.0, 6.0, z1 - 1.2, top, 3.0, "BX_FarSign")
    antenna(m, 9.5, -5.0, top, 9.0)
    return m.build()


def fb_apt_slab():
    m = M("FB_AptSlab"); m.fac = (3, 2); rnd = random.Random(2)
    w, d, fl = 44.8, 12.8, 12
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2; base = 1.2; top = base + fl * 3.2
    m.box((x0 - 0.3, -0.5, z0 - 0.3), (x1 + 0.3, base, z1 + 0.3), "BX_FarBody")
    body(m, x0, x1, z0, z1, base, top, "BX_FacadeB")
    for k in range(fl):                                                                      # 앞 발코니(판 + 난간벽)
        y = base + k * 3.2
        m.box((x0, y - 0.12, z1), (x1, y + 0.06, z1 + 1.3), "BX_FarBody")
        m.box((x0, y + 0.06, z1 + 1.2), (x1, y + 1.05, z1 + 1.3), "BX_FarBody")
    for i in range(8):                                                                       # 세대 사이 날개벽
        x = x0 + i * 6.4
        m.box((x - 0.12, base, z1), (x + 0.12, top, z1 + 1.32), "BX_FarBody")
    m.box((x1 - 0.12, base, z1), (x1 + 0.12, top, z1 + 1.32), "BX_FarBody")
    for k in range(fl):                                                                      # 뒤 복도(난간 + 복도등 띠)
        y = base + k * 3.2
        m.box((x0, y - 0.12, z0 - 1.4), (x1, y + 0.06, z0), "BX_FarBody")
        m.box((x0, y + 0.06, z0 - 1.4), (x1, y + 1.1, z0 - 1.3), "BX_FarBody")
        if k % 2 == 0: m.box((x0 + 1, y + 2.75, z0 - 0.12), (x1 - 1, y + 2.9, z0 - 0.02), "BX_FarLitWarm")
    for sx in (x0 - 2.6, x1 - 1.4):                                                          # 계단실(양 끝)
        m.box((sx, -0.5, z0 - 1.6), (sx + 4.0, top + 3.2, z0 + 4.0), "BX_FarBody")
        m.box((sx + 1.6, base + 2, z0 - 1.66), (sx + 2.4, top + 1.5, z0 - 1.6), "BX_FarLitCool")
    roof_parapet(m, x0, x1, z0, z1, top, 0.9)
    for x in (-12, 10):
        m.box((x - 2.2, top, -1.8), (x + 2.2, top + 0.5, 1.8), "BX_FarTrim"); m.box((x - 2.0, top + 0.5, -1.6), (x + 2.0, top + 2.6, 1.6), "BX_Tank")
    antenna(m, x1 + 0.6, z0 + 1.0, top + 3.2, 5.0)
    return m.build()


def fb_apt_tower():
    m = M("FB_AptTower"); m.fac = (7, 0); rnd = random.Random(3)
    w, fl = 19.2, 16
    x0, x1, z0, z1 = -w / 2, w / 2, -w / 2, w / 2; base = 1.0; top = base + fl * 3.2
    m.box((x0 - 0.4, -0.5, z0 - 0.4), (x1 + 0.4, base, z1 + 0.4), "BX_FarBody")
    body(m, x0, x1, z0, z1, base, top, "BX_FacadeB")
    for (x, z) in ((x0, z0), (x1, z0), (x0, z1), (x1, z1)):                                  # 모서리 기둥
        m.box((x - 0.7, base, z - 0.7), (x + 0.7, top + 1.2, z + 0.7), "BX_FarBody")
    for s in (-1, 1):                                                                        # 가운데 세로 띠(계단·승강기)
        m.box((-1.6, base, s * (w / 2) - 0.35), (1.6, top + 2.5, s * (w / 2) + 0.35), "BX_FarBody")
        m.box((s * (w / 2) - 0.35, base, -1.6), (s * (w / 2) + 0.35, top + 2.5, 1.6), "BX_FarBody")
        m.box((-0.3, base + 3, s * (w / 2 + 0.35) - 0.03), (0.3, top, s * (w / 2 + 0.35) + 0.03), "BX_FarLitWarm")
    for k in range(0, fl + 1, 4):
        ring(m, x0, x1, z0, z1, base + k * 3.2 - 0.2, base + k * 3.2 + 0.2, 0.3, "BX_FarBody")
    roof_parapet(m, x0, x1, z0, z1, top, 1.2)
    m.box((-5, top, -5), (5, top + 3.6, 5), "BX_FarBody"); m.box((-3.2, top + 3.6, -3.2), (3.2, top + 6.0, 3.2), "BX_FarBody")
    m.box((-5.3, top + 3.3, -5.3), (5.3, top + 3.6, 5.3), "BX_FarTrim")
    m.cyl((6.5, top, -6.0), (6.5, top + 2.4, -6.0), 1.4, "BX_Tank", seg=10)
    antenna(m, 0, 0, top + 6.0, 7.0)
    return m.build()


def fb_parking():
    m = M("FB_ParkingDeck"); rnd = random.Random(4)
    w, d, decks, fh = 35.2, 28.8, 5, 3.2
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2; top = decks * fh
    m.box((x0 + 1.6, -0.5, z0 + 1.6), (x1 - 1.6, top, z1 - 1.6), "BX_Black")                 # 속(어두운 주차층)
    for k in range(decks + 1):
        y = k * fh
        m.box((x0, y - 0.35, z0), (x1, y, z1), "BX_FarBody", top="BX_FarRoof")
        ring(m, x0 + 0.2, x1 - 0.2, z0 + 0.2, z1 - 0.2, y, y + 1.1, 0.2, "BX_FarBody")
        if 0 < k:
            m.box((x0 + 1.0, y - 0.47, z1 - 0.9), (x1 - 1.0, y - 0.37, z1 - 0.7), "BX_FarLitCool")
            m.box((x0 + 1.0, y - 0.47, z0 + 0.7), (x1 - 1.0, y - 0.37, z0 + 0.9), "BX_FarLitCool")
            m.box((x0 + 0.7, y - 0.47, z0 + 1.0), (x0 + 0.9, y - 0.37, z1 - 1.0), "BX_FarLitCool")
            m.box((x1 - 0.9, y - 0.47, z0 + 1.0), (x1 - 0.7, y - 0.37, z1 - 1.0), "BX_FarLitCool")
    nx, nz = 6, 5
    for i in range(nx + 1):
        for (z) in (z0, z1):
            x = x0 + w * i / nx
            m.box((x - 0.35, -0.5, z - 0.35), (x + 0.35, top, z + 0.35), "BX_FarBody")
    for j in range(1, nz):
        for (x) in (x0, x1):
            z = z0 + d * j / nz
            m.box((x - 0.35, -0.5, z - 0.35), (x + 0.35, top, z + 0.35), "BX_FarBody")
    # 나선 경사로 통 + 계단탑
    m.cyl((x1 + 5.5, -0.5, z0 + 6.5), (x1 + 5.5, top + 1.1, z0 + 6.5), 6.0, "BX_FarBody", seg=20)
    for k in range(1, decks + 1):
        m.cyl((x1 + 5.5, k * fh - 1.3, z0 + 6.5), (x1 + 5.5, k * fh - 1.0, z0 + 6.5), 6.08, "BX_FarLitCool", seg=20)
    m.box((x0 - 0.2, -0.5, z1 - 6.0), (x0 + 4.5, top + 3.6, z1 + 0.2), "BX_FarBody")
    m.box((x0 - 0.26, 2, z1 - 3.4), (x0 - 0.2, top + 2.4, z1 - 2.6), "BX_FarLitWarm")
    for (x, z) in ((-9, -7), (9, -7), (-9, 7), (9, 7)):                                      # 옥상 주차장 등
        m.cyl((x, top, z), (x, top + 6.0, z), 0.12, "BX_FarTrim", seg=6)
        m.box((x - 0.9, top + 6.0, z - 0.2), (x + 0.9, top + 6.15, z + 0.2), "BX_FarLitCool")
    return m.build()


def fb_cold_store():
    m = M("FB_ColdStore"); rnd = random.Random(5)
    w, d, h = 41.6, 24.0, 22.0
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2
    m.box((x0 - 0.3, -0.5, z0 - 0.3), (x1 + 0.3, 1.3, z1 + 0.3), "BX_FarBody")
    m.box((x0, 1.3, z0), (x1, h, z1), "BX_SidingPale", top="BX_FarRoof")
    for i in range(9):                                                                       # 단열 패널 이음 기둥
        x = x0 + w * i / 8
        for z in (z0 - 0.12, z1):
            m.box((x - 0.18, 1.3, z), (x + 0.18, h, z + 0.12), "BX_FarTrim")
    ring(m, x0, x1, z0, z1, h - 0.6, h + 0.5, 0.25, "BX_FarTrim")
    ring(m, x0, x1, z0, z1, 11.0, 11.35, 0.14, "BX_FarTrim")
    # 하역장: 차양, 문 6개(2개는 열려 빛남), 하역대
    m.box((x0 + 3, 5.6, z1), (x1 - 3, 6.0, z1 + 5.0), "BX_FarTrim")
    for i in range(6):
        x = x0 + 6.4 + i * 5.76
        lit = i in (1, 4)
        m.box((x - 1.7, 1.3, z1), (x + 1.7, 5.0, z1 + 0.14), "BX_FarLitWarm" if lit else "BX_Shutter")
        m.box((x - 1.95, 1.3, z1), (x - 1.7, 5.2, z1 + 0.3), "BX_Hazard"); m.box((x + 1.7, 1.3, z1), (x + 1.95, 5.2, z1 + 0.3), "BX_Hazard")
        m.box((x - 0.5, 5.45, z1 + 4.4), (x + 0.5, 5.6, z1 + 4.7), "BX_FarLitCool")
        m.cyl((x + 2.9, 5.6, z1 + 4.8), (x + 2.9, -0.5, z1 + 4.8), 0.14, "BX_FarTrim", seg=6)
    m.box((x0 + 3, -0.5, z1), (x1 - 3, 1.3, z1 + 3.2), "BX_FarBody")
    # 옥상 냉동기, 옆면 배관 선반, 바깥 계단탑
    for i in range(5):
        x = x0 + 5 + i * 7.8
        m.box((x - 2.2, h, -3.0), (x + 2.2, h + 2.2, 3.0), "BX_FarTrim")
        for dx in (-1.1, 1.1):
            m.cyl((x + dx, h + 2.2, 0), (x + dx, h + 2.5, 0), 0.9, "BX_FarBody", seg=10)
    for k, y in enumerate((7.5, 8.3, 9.1)):
        m.cyl((x1 + 0.9, y, z0 + 1), (x1 + 0.9, y, z1 - 1), 0.22, "BX_SteelGalv", seg=6)
    for j in range(5):
        z = z0 + 2 + j * (d - 4) / 4
        m.box((x1, 7.0, z - 0.12), (x1 + 1.4, 7.2, z + 0.12), "BX_FarTrim"); m.box((x1 + 1.2, 1.3, z - 0.12), (x1 + 1.4, 9.6, z + 0.12), "BX_FarTrim")
    m.box((x0 - 3.6, -0.5, z0 + 2), (x0, h + 3.0, z0 + 7.5), "BX_FarBody")
    m.box((x0 - 3.66, 3, z0 + 4.3), (x0 - 3.6, h + 1.5, z0 + 5.1), "BX_FarLitCool")
    m.box((x0 + 4, h - 3.2, z1 + 0.14), (x0 + 12, h - 1.4, z1 + 0.2), "BX_FarSign")
    antenna(m, x0 - 1.8, z0 + 4.7, h + 3.0, 5.0)
    return m.build()


def fb_office_step():
    m = M("FB_OfficeStep"); m.fac = (5, 6); rnd = random.Random(6)
    pod = 4.2
    bx0, bx1, bz0, bz1 = -14.4, 14.4, -9.6, 9.6; btop = pod + 6 * 3.2
    tx0, tx1, tz0, tz1 = -14.4, 1.6, -8.0, 8.0; ttop = pod + 14 * 3.2
    m.box((bx0 - 0.4, -0.5, bz0 - 0.4), (bx1 + 0.4, pod, bz1 + 0.4), "BX_FarBody")
    m.box((bx0 + 3, 0.4, bz1 + 0.4), (bx1 - 3, 3.3, bz1 + 0.46), "BX_FarLitWarm")
    body(m, bx0, bx1, bz0, bz1, pod, btop, "BX_FacadeA")
    m.fac = (9, 3)
    body(m, tx0, tx1, tz0, tz1, btop, ttop, "BX_FacadeA")
    for k in range(0, 7, 2):
        ring(m, bx0, bx1, bz0, bz1, pod + k * 3.2 - 0.2, pod + k * 3.2 + 0.2, 0.3, "BX_FarBody")
    for k in range(6, 15, 2):
        ring(m, tx0, tx1, tz0, tz1, pod + k * 3.2 - 0.2, pod + k * 3.2 + 0.2, 0.3, "BX_FarBody")
    for x in (bx0, bx1):
        for z in (bz0, bz1): m.box((x - 0.5, pod, z - 0.5), (x + 0.5, btop, z + 0.5), "BX_FarBody")
    for x in (tx0, tx1):
        for z in (tz0, tz1): m.box((x - 0.5, btop, z - 0.5), (x + 0.5, ttop + 1.0, z + 0.5), "BX_FarBody")
    ring(m, 1.9, bx1 - 0.3, bz0 + 0.3, bz1 - 0.3, btop, btop + 1.1, 0.3, "BX_FarBody")       # 낮은 쪽 옥상 난간
    roof_units(m, rnd, 3, bx1, bz0, bz1, btop, 3)
    roof_parapet(m, tx0, tx1, tz0, tz1, ttop, 1.0)
    ring(m, tx0, tx1, tz0, tz1, ttop - 0.9, ttop - 0.55, 0.36, "BX_FarLitCool")              # 꼭대기 빛 띠
    m.box((-10, ttop, -4), (-3, ttop + 3.0, 4), "BX_FarBody")
    antenna(m, -6.5, 0, ttop + 3.0, 12.0)
    return m.build()


def fb_motel():
    m = M("FB_Motel"); m.fac = (11, 9); rnd = random.Random(7)
    w, d, pod, fl = 16.0, 12.8, 3.8, 7
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2; top = pod + fl * 3.2
    m.box((x0 - 0.3, -0.5, z0 - 0.3), (x1 + 0.3, pod, z1 + 0.3), "BX_FarBody")
    m.box((x0 + 1.5, 0.3, z1 + 0.3), (x1 - 5, 2.9, z1 + 0.36), "BX_FarLitWarm")
    m.box((x1 - 4.4, 0, z1 + 0.3), (x1 - 0.6, 3.0, z1 + 0.36), "BX_Black")                   # 주차장 들머리
    m.box((x0 - 0.3, 3.0, z1 + 0.3), (x1 + 0.3, 3.5, z1 + 2.2), "BX_FarTrim")
    body(m, x0, x1, z0, z1, pod, top, "BX_FacadeA")
    for (x, z) in ((x0, z1), (x1, z1), (x0, z0), (x1, z0)):                                  # 모서리 세로 빛 띠
        m.box((x - 0.4, pod, z - 0.4), (x + 0.4, top + 1.0, z + 0.4), "BX_FarBody")
    for x in (x0 - 0.42, x1 + 0.3):
        m.box((x, pod + 0.5, z1 + 0.3), (x + 0.12, top + 0.6, z1 + 0.42), "BX_FarLitWarm")
    ring(m, x0, x1, z0, z1, top - 0.2, top + 0.2, 0.3, "BX_FarBody")
    ring(m, x0, x1, z0, z1, top + 0.9, top + 1.05, 0.34, "BX_FarLitWarm")
    roof_parapet(m, x0, x1, z0, z1, top, 1.0)
    m.box((-2.5, top, -4.5), (2.5, top + 3.0, -0.5), "BX_FarBody")
    m.cyl((4.6, top, -3.0), (4.6, top + 2.2, -3.0), 1.3, "BX_Tank", seg=10)
    sign_frame(m, -5.0, 3.0, z1 - 1.0, top, 2.4, "BX_FarLitWarm")
    return m.build()


def fb_customs():
    m = M("FB_Customs"); m.fac = (2, 11); rnd = random.Random(8)
    w, d, pod, fl = 38.4, 19.2, 1.2, 4
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2; top = pod + fl * 3.2
    m.box((x0 - 0.5, -0.5, z0 - 0.5), (x1 + 0.5, pod, z1 + 0.5), "BX_FarBody")
    body(m, x0, x1, z0, z1, pod, top, "BX_FacadeA")
    for k in (0, fl):
        ring(m, x0, x1, z0, z1, pod + k * 3.2 - 0.25, pod + k * 3.2 + 0.25, 0.4, "BX_FarBody")
    for i in range(13):                                                                      # 세로 벽기둥
        x = x0 + w * i / 12
        for z in (z0 - 0.3, z1):
            m.box((x - 0.3, pod, z), (x + 0.3, top, z + 0.3), "BX_FarBody")
    # 가운데 현관: 기둥 6개 + 보 + 계단 + 안쪽 빛
    for i in range(6):
        x = -8 + i * 3.2
        m.box((x - 0.45, 0, z1 + 3.6), (x + 0.45, 10.2, z1 + 4.5), "BX_FarBody")
    m.box((-9.6, 10.2, z1 - 0.2), (9.6, 12.2, z1 + 5.0), "BX_FarBody"); m.box((-10.0, 12.2, z1 - 0.2), (10.0, 12.6, z1 + 5.4), "BX_FarTrim")
    for s in range(4):
        m.box((-9.6, -0.5, z1 + 0.5), (9.6, pod - s * 0.3, z1 + 5.0 + s * 0.7), "BX_FarBody")
    m.box((-6.0, pod, z1 + 0.3), (6.0, 6.5, z1 + 0.36), "BX_FarLitWarm")
    for x in (-8, -4.8, -1.6, 1.6, 4.8, 8):
        m.box((x - 0.3, 9.7, z1 + 3.9), (x + 0.3, 9.85, z1 + 4.3), "BX_FarLitWarm")
    # 지붕: 물매 대신 두 단
    roof_parapet(m, x0, x1, z0, z1, top, 1.0)
    m.box((x0 + 3, top, z0 + 3), (x1 - 3, top + 1.8, z1 - 3), "BX_FarBody", top="BX_FarRoof")
    m.box((-6, top + 1.8, -4), (6, top + 4.4, 4), "BX_FarBody", top="BX_FarRoof")
    for x in (-14, -12, 12):                                                                 # 깃대
        m.cyl((x, 0, z1 + 8), (x, 12.0, z1 + 8), 0.09, "BX_SteelGalv", seg=6)
    antenna(m, 0, 0, top + 4.4, 6.0)
    return m.build()


near = [wallkit(), roof(), annex_roof(), apron(), drain(), wall_lamp()]
far = [fb_office_a(), fb_apt_slab(), fb_apt_tower(), fb_parking(), fb_cold_store(), fb_office_step(), fb_motel(), fb_customs()]
for o in near + far:
    print(f"[bx] {o.name} 삼각형 {o['tris']} 크기 {[round(x, 2) for x in o.dimensions]}")
print("[bx] 가까운 것 합", sum(o["tris"] for o in near), "먼 건물 합", sum(o["tris"] for o in far))


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             embed_textures=False, use_custom_props=False, use_tspace=False)


os.makedirs(FBX_DIR, exist_ok=True)
export(near, os.path.join(FBX_DIR, "BX_Warehouse7.fbx"))
export(far, os.path.join(FBX_DIR, "BX_FarBuildings.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("[bx] done")
