# -*- coding: utf-8 -*-
"""항만 건물 키트 다시 만들기(2026-12-16). Blender 5.2, 창 없이:
  blender -b --factory-startup --python build_harbor.py
→ Assets/ShadowProtocol/Models/Harbor/harbor_buildings.fbx (메시 19종, 이름 그대로)
  + layout_kit.json(아틀라스 칸 목록 → gen_tex.py 가 그림) + harbor_kit.blend(비교 렌더용)
다시 만드는 13종(HB_Kit 재질 하나, 아틀라스): WarehouseLong/LongB/Saw, ShedSmall/B, Workshop, PortOffice, Silo, TankFarm, LightMast, RTG, ContainerBlockA/B
그대로 두는 6종(옛 스크립트로 같은 모양, HB_* 단색 재질): STSCrane, STSCraneUp, Lighthouse, TowerA/B/C(게임에서 대부분 꺼져 있음)
좌표: Unity(+Z 정면, 바닥 가운데 피벗). 옛 스크립트(Blender 좌표) 위치는 Unity x = -bx, z = -by 로 옮겼다."""
import bpy, sys, os, json, math, random
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_FBX = os.environ.get("HB_OUT") or os.path.join(PROJ, "Assets/ShadowProtocol/Models/Harbor/harbor_buildings.fbx")
OLD_PY = os.path.join(PROJ, "ArtSource/blender_props_harbor_20261213/harbor/harbor_buildings.py")

# ---- 옛 스크립트의 함수만 빌려 온다(맨 끝 objs 목록·내보내기 전까지)
src = open(OLD_PY, encoding="utf-8").read()
src = src[:src.index("objs = [")]
sys.argv = [sys.argv[0], "--", "unused.fbx"]
G = {"__name__": "old_harbor"}
exec(compile(src, OLD_PY, "exec"), G)   # read_factory_settings(use_empty) 도 여기서

import hb_lib as L
from hb_lib import A, SW, M, wall, poly, box, cbox, cyl, beam, rail, ladder, stair, lamp, right_of

R = random.Random(20261216)

# ---------------------------------------------------------------- 색 견본(sRGB)
SWATCH = dict(
    steel_dark=((.16, .16, .17), 0, .35, .0), steel_galv=((.42, .43, .43), 0, .32, .55), rail_yellow=((.62, .50, .12), 0, .3, 0),
    trim_white=((.62, .62, .60), 0, .3, 0), trim_blue=((.16, .26, .40), 0, .3, 0), trim_grey=((.33, .34, .35), 0, .3, 0),
    trim_green=((.18, .30, .26), 0, .3, 0), trim_rust=((.36, .20, .12), 0, .25, 0), concrete=((.42, .41, .39), 0, .15, 0),
    concrete_dark=((.28, .28, .27), 0, .15, 0), rubber=((.05, .05, .05), 0, .2, 0), roof_under=((.20, .20, .21), 0, .25, 0),
    louver=((.12, .12, .13), 0, .3, 0), pipe_grey=((.45, .46, .45), 0, .35, 0), pipe_yellow=((.60, .48, .10), 0, .35, 0),
    pipe_red=((.45, .10, .07), 0, .35, 0), rtg_yellow=((.66, .50, .08), 0, .32, 0), tank_white=((.66, .66, .64), 0, .35, 0),
    glass_dark=((.04, .05, .06), 0, .8, 0), wood=((.42, .30, .17), 0, .15, 0), drum_blue=((.10, .20, .45), 0, .35, 0),
    drum_red=((.45, .10, .06), 0, .35, 0), tire=((.04, .04, .04), 0, .25, 0), water=((.10, .11, .12), 0, .3, 0),
    lamp_warm=((.2, .2, .2), (1.0, .78, .52), .5, 0), lamp_cool=((.2, .2, .2), (.80, .90, 1.0), .5, 0),
    lamp_sodium=((.2, .2, .2), (1.0, .62, .28), .5, 0), lamp_red=((.3, .05, .05), (1.0, .08, .04), .5, 0),
    lamp_amber=((.3, .2, .05), (1.0, .55, .10), .5, 0), cab_lit=((.1, .1, .1), (.55, .62, .70), .6, 0),
)
for k, (c, e, s, mt) in SWATCH.items():
    A.swatch(k, c, emis=e if e else (0, 0, 0), smooth=s, metal=mt)

# 벽 색(sRGB, 밤에 너무 밝지 않게 · 채도 낮게)
C_BLUEGREY = (.40, .48, .56); C_CREAM = (.66, .64, .57); C_GREY = (.53, .54, .54); C_TEAL = (.34, .49, .47)
C_RUST = (.54, .33, .22); C_GREEN = (.36, .45, .38); C_WHITE = (.68, .68, .66)
ROOF_GALV = (.48, .49, .49); ROOF_BLUE = (.30, .39, .47); ROOF_RED = (.46, .25, .19); ROOF_GREEN = (.30, .40, .35)


def tr(x, y, z=0.0):
    return Vector((x, y, z))


# ---------------------------------------------------------------- 공통: 박공 건물
def cellx(c, n, w, x, z):
    """벽(가운데 c=(x,z), 법선 n, 너비 w) 위 세계 점 (x,z) → 칸 x(m, 바깥에서 왼쪽 0)"""
    r = right_of(Vector(n))
    return w / 2 + (Vector((x, 0, z)) - Vector((c[0], 0, c[1]))).dot(r)


def gable_roof(m, key, Lx, Wz, ze, zr, ov, ovg, col, sky=(), rust=.3, seed=0):
    """박공 지붕(용마루 x 축). 위·아래 면, 처마 물받이, 박공 판, 용마루 덮개"""
    s = (zr - ze) / (Wz / 2)
    ye = ze - ov * s
    hl = Lx / 2 + ovg
    slope_len = math.hypot(Wz / 2 + ov, zr - ye)
    for sg in (1, -1):
        # 위 면: 처마(z=sg*(W/2+ov), y=ye) → 용마루(z=0, y=zr)
        p = [(-hl, ye, sg * (Wz / 2 + ov)), (hl, ye, sg * (Wz / 2 + ov)), (hl, zr, 0), (-hl, zr, 0)]
        n = Vector((0, Wz / 2 + ov, sg * (zr - ye))).normalized()
        n = Vector((0, n.y, n.z))
        r = right_of(n)
        org = Vector(p[0]) if r.x > 0 else Vector(p[1])
        k = f"{key}_roof{'F' if sg > 0 else 'B'}"
        A.cell(k, 2 * hl, slope_len, "roof", col=col, sky=list(sky), rust=rust, seed=seed + (1 if sg > 0 else 2))
        poly(m, p, n, k, org, 2 * hl, slope_len, center=(0, ze - 3, 0))
        # 아래 면(처마 밑)
        q = [(x, y - 0.18, z) for (x, y, z) in p]
        m.add(q, [(0, 1, 2, 3)], [SW("roof_under")], center=(0, zr + 5, 0))
        # 처마 물받이(빗물받이)
        beam(m, (-hl, ye - 0.15, sg * (Wz / 2 + ov + 0.12)), (hl, ye - 0.15, sg * (Wz / 2 + ov + 0.12)), 0.22, SW("trim_grey"), h=0.22)
    # 박공 판(가장자리 보)
    for sx in (-hl, hl):
        for sg in (1, -1):
            beam(m, (sx, ye - 0.05, sg * (Wz / 2 + ov)), (sx, zr - 0.05, 0), 0.08, SW("trim_grey"), h=0.35)
    beam(m, (-hl, zr + 0.05, 0), (hl, zr + 0.05, 0), 0.7, SW("steel_galv"), h=0.12)   # 용마루 덮개
    return ye


def gable_end(m, key, x, n_x, Wz, ze, zr, style_params):
    """박공 벽(오각형) x=±L/2. n_x=+1/-1"""
    n = Vector((n_x, 0, 0))
    r = right_of(n)
    pts = [(x, 0, -Wz / 2 * r.z), (x, 0, Wz / 2 * r.z), (x, ze, Wz / 2 * r.z), (x, zr, 0), (x, ze, -Wz / 2 * r.z)]
    A.cell(key, Wz, zr, "wall", gable=[ze, zr], **style_params)
    poly(m, pts, n, key, pts[0], Wz, zr)


def downpipe(m, x, z, n, top, spec="trim_grey"):
    n = Vector(n)
    b = Vector((x, 0, z)) + n * 0.12
    beam(m, b + Vector((0, 0.25, 0)), b + Vector((0, top, 0)), 0.11, SW(spec))
    beam(m, b + Vector((0, 0.25, 0)), b + n * 0.25 + Vector((0, 0.05, 0)), 0.11, SW(spec))


def shutter_3d(m, x, z, n, w, h, y0=0.0, canopy=True, lamp_key="lamp_sodium"):
    """셔터 문 입체: 셔터 함(머리 상자), 양옆 가이드, 차양(지지 막대), 위 등"""
    n = Vector(n).normalized(); r = right_of(n)
    c = Vector((x, y0, z))
    hb0 = c - r * (w / 2 + 0.25) + Vector((0, h, 0)); hb1 = c + r * (w / 2 + 0.25) + Vector((0, h + 0.6, 0)) + n * 0.5
    box(m, (min(hb0.x, hb1.x), hb0.y, min(hb0.z, hb1.z)), (max(hb0.x, hb1.x), hb1.y, max(hb0.z, hb1.z)), SW("trim_grey"))
    for s in (-1, 1):
        g = c + r * (s * (w / 2 + 0.08))
        beam(m, g + n * 0.08, g + n * 0.08 + Vector((0, h, 0)), 0.14, SW("steel_dark"))
    if canopy:
        y = y0 + h + 1.0
        a0 = c - r * (w / 2 + 0.6) + Vector((0, h + 1.0, 0)); a1 = c + r * (w / 2 + 0.6) + Vector((0, h + 0.85, 0)) + n * 1.8
        box(m, (min(a0.x, a1.x), a1.y, min(a0.z, a1.z)), (max(a0.x, a1.x), a1.y + 0.15, max(a0.z, a1.z)), SW("steel_galv"),
            sides={"-y": SW("roof_under")}, bottom=True)
        for s in (-1, 1):
            p0 = c + r * (s * (w / 2 + 0.4)) + n * 1.7 + Vector((0, h + 0.9, 0))
            beam(m, p0, c + r * (s * (w / 2 + 0.4)) + Vector((0, h + 2.4, 0)), 0.05, SW("steel_dark"), ends=False)
    lamp(m, tuple(c + Vector((0, h + 0.55, 0)) + n * 0.5), n, lamp_key)


def dock(m, x, z, n, w, depth=2.6, hgt=1.2):
    """하역장: 콘크리트 단, 고무 범퍼 2, 도크 레벨러 판, 가장자리 경고 줄"""
    n = Vector(n).normalized(); r = right_of(n)
    c = Vector((x, 0, z))
    p0 = c - r * (w / 2 + 0.8); p1 = c + r * (w / 2 + 0.8) + n * depth
    A.fixed("hazard", 64, 64, "hazard")
    box(m, (min(p0.x, p1.x), 0, min(p0.z, p1.z)), (max(p0.x, p1.x), hgt, max(p0.z, p1.z)), SW("concrete"),
        top=SW("concrete_dark"))
    # 앞 가장자리 경고 줄(얇은 판)
    e0 = c - r * (w / 2 + 0.8) + n * (depth + 0.01); e1 = c + r * (w / 2 + 0.8) + n * (depth + 0.01)
    pts = [tuple(e0 + Vector((0, hgt - 0.25, 0))), tuple(e1 + Vector((0, hgt - 0.25, 0))), tuple(e1 + Vector((0, hgt, 0))), tuple(e0 + Vector((0, hgt, 0)))]
    m.add(pts, [(0, 1, 2, 3)], [("hazard", [(0, 0), (w / 1.0, 0), (w / 1.0, .25), (0, .25)])], center=tuple(c + n * (depth - 1) + Vector((0, hgt - .1, 0))))
    for s in (-1, 1):
        b = c + r * (s * (w / 2 - 0.2)) + n * (depth + 0.12)
        box(m, (b.x - 0.13, hgt - 0.65, b.z - 0.13), (b.x + 0.13, hgt - 0.05, b.z + 0.13), SW("rubber"))
    lv0 = c - r * (w / 2 - 0.3) + n * 0.1; lv1 = c + r * (w / 2 - 0.3) + n * 2.3
    box(m, (min(lv0.x, lv1.x), hgt, min(lv0.z, lv1.z)), (max(lv0.x, lv1.x), hgt + 0.04, max(lv0.z, lv1.z)), SW("steel_galv"))


def bollards(m, x, z, n, w):
    n = Vector(n).normalized(); r = right_of(n)
    A.fixed("bollard", 16, 64, "bollard")
    for s in (-1, 1):
        b = Vector((x, 0, z)) + r * (s * (w / 2 + 0.5)) + n * 0.5
        cyl(m, b, b + Vector((0, 1.1, 0)), 0.14, SW("rail_yellow"), seg=6, cell="bollard")


def roof_fan(m, x, y, z):
    cyl(m, (x, y - 0.1, z), (x, y + 0.45, z), 0.32, SW("steel_galv"), seg=8)
    cyl(m, (x, y + 0.45, z), (x, y + 0.75, z), 0.36, SW("steel_galv"), seg=8, r2=0.1)


def ac_unit(m, x, y, z, n, big=False):
    """실외기(앞면 팬 그릴 칸)"""
    n = Vector(n).normalized(); r = right_of(n)
    w, h, d = (1.8, 1.4, 0.8) if big else (0.9, 0.75, 0.35)
    c = Vector((x, y, z))
    A.fixed("ac_front", 64, 48, "ac_front")
    p0 = c - r * (w / 2) - n * (d / 2); p1 = c + r * (w / 2) + n * (d / 2)
    lo = (min(p0.x, p1.x), y, min(p0.z, p1.z)); hi = (max(p0.x, p1.x), y + h, max(p0.z, p1.z))
    box(m, lo, hi, SW("trim_white"))
    f0 = c - r * (w / 2) + n * (d / 2 + 0.005)
    pts = [tuple(f0), tuple(f0 + r * w), tuple(f0 + r * w + Vector((0, h, 0))), tuple(f0 + Vector((0, h, 0)))]
    pts = [(p[0], p[1], p[2]) for p in pts]
    m.add(pts, [(0, 1, 2, 3)], [("ac_front", [(0, 0), (1, 0), (1, 1), (0, 1)])], center=tuple(c + Vector((0, h / 2, 0))))


def pallets_drums(m, x, z):
    box(m, (x - .6, 0, z - .5), (x + .6, 1.2, z + .5), SW("wood"))
    box(m, (x - .6, 0, z + .7), (x + .6, .45, z + 1.7), SW("wood"))
    cyl(m, (x + .2, 0, z - 1.4), (x + .2, .9, z - 1.4), .3, SW("drum_blue"), seg=8)
    cyl(m, (x - .5, 0, z - 1.6), (x - .5, .9, z - 1.6), .3, SW("drum_red"), seg=8)


# ---------------------------------------------------------------- 긴 박공 창고
def warehouse_long(name, Lx=60, Wz=24, ze=11.0, zr=13.6, col=C_BLUEGREY, roofcol=ROOF_GALV, doors=4, annex=True,
                   sign="한바다물류", num="A-3", trim="trim_blue", seed=1, docks=(1, 2)):
    m = M(name); rnd = random.Random(seed)
    sp = L.DETAIL_TILE
    span = Lx / (doors + 1)
    dxs = [Lx / 2 - span * (i + 1) for i in range(doors)]
    dw, dh = 5.0, 6.0
    # 앞 벽 특징
    nF = (0, 0, 1); cF = (0, Wz / 2)
    feats = []
    for i, x in enumerate(dxs):
        y0 = 1.2 if i in docks else 0.0
        feats.append(dict(t="shutter", x=cellx(cF, nF, Lx, x, 0), w=dw, y=y0, h=dh - y0 * 0.5, col=[.50, .50, .48]))
        feats.append(dict(t="paint", x=cellx(cF, nF, Lx, x, 0), y=dh + 1.2, w=1.6, h=1.0, text=str(i + 1), col=[.85, .82, .7]))
    for x in (Lx / 2 - span * 0.5, -Lx / 2 + span * 0.5):
        feats.append(dict(t="door", x=cellx(cF, nF, Lx, x, 0), w=1.0, h=2.2, y=0, col=[.30, .32, .34]))
    feats.append(dict(t="ribbon", x0=1.0, x1=Lx - 1.0, y=ze - 2.6, h=1.3, pane=1.5, lit=.22))
    feats.append(dict(t="sign", x=Lx * 0.30, y=ze - 1.0 - 1.5, w=14.0, h=1.6, text=f"{sign}  {num}동", fg=[.92, .90, .84], bg=[.12, .20, .34], emis=0))
    wall(m, f"{name}_F", cF, nF, Lx, 0, ze, "wall", mat="siding", col=col, base_h=1.2, feats=feats, rust=.35, seed=seed * 10 + 1, band=[ze - 0.45, 0.45, list(SWATCH[trim][0])])
    # 뒤 벽
    nB = (0, 0, -1); cB = (0, -Wz / 2)
    featsB = [dict(t="ribbon", x0=1.0, x1=Lx - 1.0, y=ze - 2.6, h=1.3, pane=1.5, lit=.12)]
    for x in (-Lx / 3, Lx / 3):
        featsB.append(dict(t="door", x=cellx(cB, nB, Lx, x, 0), w=1.2, h=2.4, y=0, col=[.30, .32, .34]))
    featsB.append(dict(t="louver", x=Lx * 0.5, y=2.8, w=2.0, h=1.2))
    featsB.append(dict(t="louver", x=Lx * 0.2, y=2.8, w=2.0, h=1.2))
    wall(m, f"{name}_B", cB, nB, Lx, 0, ze, "wall", mat="siding", col=col, base_h=1.2, feats=featsB, rust=.45, seed=seed * 10 + 2, band=[ze - 0.45, 0.45, list(SWATCH[trim][0])])
    # 박공 벽
    gable_end(m, f"{name}_E", Lx / 2, 1, Wz, ze, zr, dict(mat="siding", col=col, base_h=1.2, rust=.4, seed=seed * 10 + 3,
              feats=[dict(t="paint", x=Wz / 2, y=ze - 6.0, w=4, h=4.0, text=num.split("-")[-1], col=[.88, .86, .78]),
                     dict(t="louver", x=Wz / 2, y=ze + 0.6, w=2.4, h=1.0)]))
    if not annex:
        gable_end(m, f"{name}_W", -Lx / 2, -1, Wz, ze, zr, dict(mat="siding", col=col, base_h=1.2, rust=.4, seed=seed * 10 + 4,
                  feats=[dict(t="shutter", x=Wz / 2, w=4.0, y=0, h=4.6, col=[.5, .5, .48]), dict(t="louver", x=Wz / 2, y=ze + 0.6, w=2.4, h=1.0)]))
    else:
        gable_end(m, f"{name}_W", -Lx / 2, -1, Wz, ze, zr, dict(mat="siding", col=col, base_h=1.2, rust=.4, seed=seed * 10 + 4,
                  feats=[dict(t="louver", x=Wz / 2, y=ze + 0.6, w=2.4, h=1.0), dict(t="door", x=Wz * 0.2, w=1.0, h=2.2, y=0, col=[.3, .32, .34])]))
    sky = [i / 8.0 + 1 / 16.0 for i in range(8) if i % 2 == 0]
    gable_roof(m, name, Lx, Wz, ze, zr, 0.6, 0.4, roofcol, sky=sky, seed=seed * 10 + 5)
    # 모서리 마감·바닥 물끊기
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (sx * Lx / 2, 0, sz * Wz / 2), (sx * Lx / 2, ze, sz * Wz / 2), 0.22, SW(trim))
    for (a, b) in (((-Lx / 2, 1.2, Wz / 2 + .04), (Lx / 2, 1.2, Wz / 2 + .04)), ((-Lx / 2, 1.2, -Wz / 2 - .04), (Lx / 2, 1.2, -Wz / 2 - .04)),
                   ((Lx / 2 + .04, 1.2, -Wz / 2), (Lx / 2 + .04, 1.2, Wz / 2))):
        beam(m, a, b, 0.08, SW("trim_grey"), h=0.06)
    # 홈통
    for x in [-Lx / 2 + 0.6] + [Lx / 2 - span * (i + 0.5) for i in range(doors + 1)][1:-1:2] + [Lx / 2 - 0.6]:
        downpipe(m, x, Wz / 2, (0, 0, 1), ze - 0.6)
        downpipe(m, x, -Wz / 2, (0, 0, -1), ze - 0.6)
    # 셔터·하역장
    for i, x in enumerate(dxs):
        y0 = 1.2 if i in docks else 0.0
        shutter_3d(m, x, Wz / 2, (0, 0, 1), dw, dh - y0 * 0.5, y0=y0)
        if y0 > 0: dock(m, x, Wz / 2, (0, 0, 1), dw)
        else: bollards(m, x, Wz / 2, (0, 0, 1), dw)
    for x in (Lx / 2 - span * 0.5, -Lx / 2 + span * 0.5):
        lamp(m, (x, 2.6, Wz / 2), (0, 0, 1), "lamp_warm")
        box(m, (x - .8, 2.4, Wz / 2), (x + .8, 2.5, Wz / 2 + 1.0), SW("steel_galv"))
    for x in (-Lx / 3, Lx / 3):
        lamp(m, (x, 2.9, -Wz / 2), (0, 0, -1), "lamp_warm")
    # 뒤 실외기 줄
    for i in range(3):
        ac_unit(m, Lx * 0.1 + i * 1.1, 0.0, -Wz / 2 - 0.4, (0, 0, -1))
    # 지붕 환풍기·사다리
    ye = ze
    for i in range(6):
        x = -Lx / 2 + Lx * (i + 0.5) / 6
        roof_fan(m, x, zr - 0.25 - 0.9 * (zr - ze) / 2 * 0.3, Wz * 0.08)
    beam(m, (-Lx * 0.4, zr + 0.15, 0), (Lx * 0.4, zr + 0.15, 0), 1.2, SW("louver"), h=0.5)   # 용마루 환기
    box(m, (-Lx * 0.4, zr + 0.4, -0.85), (Lx * 0.4, zr + 0.5, 0.85), SW("steel_galv"))
    ladder(m, (Lx / 2, 0.0, -Wz / 2 + 2.0), ze, (1, 0, 0))
    if annex:
        ax1 = -Lx / 2; ax0 = ax1 - 10.0; z1 = Wz / 2; z0 = z1 - 9.0; H = 7.2
        fe = [dict(t="win", x=1.0 + i * 2.2, y=y, w=1.6, h=1.3, lit=.45) for i in range(4) for y in (1.2, 4.4)]
        fe.append(dict(t="door", x=9.0, w=1.0, h=2.2, y=0, col=[.3, .32, .34]))
        fe.append(dict(t="sign", x=2.0, y=6.1, w=6.0, h=0.8, text="현장사무소", fg=[.9, .9, .85], bg=[.12, .2, .34], emis=0))
        wall(m, f"{name}_AF", ((ax0 + ax1) / 2, z1), (0, 0, 1), 10.0, 0, H, "wall", mat="concrete", col=C_CREAM, base_h=0.6, feats=fe, rust=.2, seed=seed * 10 + 6)
        fs = [dict(t="win", x=0.8 + i * 2.1, y=y, w=1.5, h=1.3, lit=.4) for i in range(4) for y in (1.2, 4.4)]
        wall(m, f"{name}_AS", (ax0, (z0 + z1) / 2), (-1, 0, 0), 9.0, 0, H, "wall", mat="concrete", col=C_CREAM, base_h=0.6, feats=fs, rust=.2, seed=seed * 10 + 7)
        wall(m, f"{name}_AB", ((ax0 + ax1) / 2, z0), (0, 0, -1), 10.0, 0, H, "wall", mat="concrete", col=C_CREAM, base_h=0.6,
             feats=[dict(t="win", x=2.0, y=4.4, w=1.6, h=1.3, lit=.3), dict(t="louver", x=6.5, y=1.0, w=1.2, h=0.8)], rust=.2, seed=seed * 10 + 8)
        A.cell(f"{name}_AR", 10.4, 9.4, "roof_flat", col=[.30, .30, .30], seed=seed * 10 + 9)
        poly(m, [(ax0 - .2, H, z0 - .2), (ax1, H, z0 - .2), (ax1, H, z1 + .2), (ax0 - .2, H, z1 + .2)], (0, 1, 0), f"{name}_AR", (ax0 - .2, H, z0 - .2), 10.4, 9.4)
        for (a, b) in (((ax0 - .2, z0 - .2), (ax1, z0 - .2)), ((ax0 - .2, z1 + .2), (ax1, z1 + .2)), ((ax0 - .2, z0 - .2), (ax0 - .2, z1 + .2))):
            beam(m, (a[0], H + 0.35, a[1]), (b[0], H + 0.35, b[1]), 0.25, SW("concrete_dark"), h=0.7)   # 파라펫
        ac_unit(m, ax0 + 3, H, z0 + 3, (0, 0, 1), big=True)
        ac_unit(m, ax0 + 6, H, z0 + 3, (0, 0, 1), big=True)
        stair(m, (ax0 - 0.8, 0, z0 + 0.8), (ax0 - 0.8, H, z1 - 1.5), 1.0)
        rail(m, [(ax0 - .2, H + 0.7, z0 - .2), (ax0 - .2, H + 0.7, z1 + .2)], h=1.0)
        lamp(m, (ax0 + 1.0, 2.6, z1), (0, 0, 1), "lamp_warm")
    return m


# ---------------------------------------------------------------- 톱날 지붕 공장
def warehouse_saw(name, Lx=42, Wz=30, ze=9.0, teeth=5, col=C_GREY, seed=3):
    m = M(name)
    tw = Wz / teeth; th = 3.2
    cF = (0, Wz / 2); nF = (0, 0, 1)
    dxs = [Lx / 2 - Lx * (i + 1) / 4 for i in range(3)]
    fe = [dict(t="shutter", x=cellx(cF, nF, Lx, x, 0), w=4.5, y=0, h=5.6, col=[.48, .48, .46]) for x in dxs]
    fe += [dict(t="ribbon", x0=1.0, x1=Lx - 1.0, y=ze - 1.9, h=1.2, pane=1.4, lit=.25),
           dict(t="sign", x=Lx * 0.08, y=5.9, w=10.0, h=1.4, text="해솔기계  B-2동", fg=[.92, .9, .84], bg=[.30, .12, .10], emis=0)]
    wall(m, f"{name}_F", cF, nF, Lx, 0, ze, "wall", mat="siding", col=col, base_h=1.2, feats=fe, rust=.5, seed=seed * 10 + 1)
    wall(m, f"{name}_B", (0, -Wz / 2), (0, 0, -1), Lx, 0, ze, "wall", mat="siding", col=col, base_h=1.2, rust=.5, seed=seed * 10 + 2,
         feats=[dict(t="ribbon", x0=1, x1=Lx - 1, y=ze - 1.9, h=1.2, pane=1.4, lit=.1), dict(t="door", x=6, w=1.2, h=2.4, y=0, col=[.3, .32, .34])])
    # 옆 벽(톱니 윤곽)
    for sx in (-1, 1):
        n = Vector((sx, 0, 0)); r = right_of(n)
        pts = [(sx * Lx / 2, 0, -Wz / 2), (sx * Lx / 2, 0, Wz / 2)]
        prof = [(sx * Lx / 2, ze, Wz / 2)]
        for i in range(teeth):
            zlo = Wz / 2 - i * tw; zhi = zlo - tw
            prof.append((sx * Lx / 2, ze + th, zhi))
            if i < teeth - 1: prof.append((sx * Lx / 2, ze, zhi))
        pts = pts + prof
        if r.z < 0:
            pts = [pts[1], pts[0]] + prof[::-1]
            pts = [(sx * Lx / 2, 0, Wz / 2), (sx * Lx / 2, 0, -Wz / 2)] + prof[::-1]
        key = f"{name}_S{'E' if sx > 0 else 'W'}"
        A.cell(key, Wz, ze + th, "wall", mat="siding", col=col, base_h=1.2, rust=.5, seed=seed * 10 + 3 + sx,
               feats=[dict(t="ribbon", x0=1, x1=Wz - 1, y=ze - 1.9, h=1.2, pane=1.4, lit=.15)] + ([dict(t="shutter", x=Wz / 2, w=4.0, y=0, h=4.6, col=[.48, .48, .46])] if sx > 0 else []),
               saw=[ze, th, teeth])
        org = Vector((sx * Lx / 2, 0, -Wz / 2 * (1 if r.z > 0 else -1)))
        # 오목 다각형: 삼각형 부채꼴로 나눠 넣는다(톱니마다 사다리꼴)
        base0 = Vector((sx * Lx / 2, 0, Wz / 2)); base1 = Vector((sx * Lx / 2, 0, -Wz / 2))
        poly(m, [tuple(base0), tuple(base1), (sx * Lx / 2, ze, -Wz / 2), (sx * Lx / 2, ze, Wz / 2)], n, key, org, Wz, ze + th)
        for i in range(teeth):
            zlo = Wz / 2 - i * tw; zhi = zlo - tw
            poly(m, [(sx * Lx / 2, ze, zlo), (sx * Lx / 2, ze, zhi), (sx * Lx / 2, ze + th, zhi)], n, key, org, Wz, ze + th)
    A.cell(f"{name}_glass", Lx, th, "sawglass", seed=seed * 10 + 7)
    for i in range(teeth):
        zlo = Wz / 2 - i * tw; zhi = zlo - tw
        p = [(-Lx / 2, ze, zlo), (Lx / 2, ze, zlo), (Lx / 2, ze + th, zhi), (-Lx / 2, ze + th, zhi)]
        n = Vector((0, tw, th)).normalized()
        k = f"{name}_roof{i}"
        sl = math.hypot(tw, th)
        A.cell(k, Lx, sl, "roof", col=ROOF_GALV if i % 2 == 0 else (.37, .38, .38), sky=[], rust=.45, seed=seed * 10 + 20 + i)
        poly(m, p, n, k, (Lx / 2, ze, zlo), Lx, sl, center=(0, ze - 5, zlo - tw / 2))
        if i < teeth - 1 or True:
            g = [(Lx / 2, ze, zhi), (-Lx / 2, ze, zhi), (-Lx / 2, ze + th, zhi), (Lx / 2, ze + th, zhi)]
            poly(m, g, (0, 0, -1), f"{name}_glass", (-Lx / 2, ze, zhi), Lx, th, center=(0, ze + th / 2, zhi + 2))
        beam(m, (-Lx / 2 - .2, ze - 0.1, zlo + 0.1), (Lx / 2 + .2, ze - 0.1, zlo + 0.1), 0.25, SW("trim_grey"), h=0.25)   # 골 물받이
        beam(m, (-Lx / 2 - .1, ze + th + 0.05, zhi), (Lx / 2 + .1, ze + th + 0.05, zhi), 0.3, SW("steel_galv"), h=0.12)
        for j in range(3):
            roof_fan(m, -Lx / 2 + Lx * (j + 0.5) / 3 + (i % 2) * 3, ze + th * 0.55, zlo - tw * 0.55)
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (sx * Lx / 2, 0, sz * Wz / 2), (sx * Lx / 2, ze + (th if sz < 0 else 0), sz * Wz / 2), 0.22, SW("trim_grey"))
    for x in dxs:
        shutter_3d(m, x, Wz / 2, (0, 0, 1), 4.5, 5.6)
        bollards(m, x, Wz / 2, (0, 0, 1), 4.5)
    for x in (-Lx / 2 + .6, 0, Lx / 2 - .6):
        downpipe(m, x + (2.5 if x == 0 else 0), Wz / 2, (0, 0, 1), ze - 0.3)
    ladder(m, (-Lx / 2, 0, Wz / 2 - 3), ze + th, (-1, 0, 0))
    lamp(m, (Lx / 2 - 6, 2.9, -Wz / 2), (0, 0, -1), "lamp_warm")
    for i in range(2): ac_unit(m, -Lx / 2 + 4 + i * 1.1, 0, Wz / 2 + 0.4, (0, 0, 1))
    return m


# ---------------------------------------------------------------- 작은 창고
def shed_small(name, Lx=20, Wz=9, ze=6.5, zr=8.0, col=C_TEAL, roofcol=ROOF_GREEN, seed=5, num="C-1"):
    m = M(name)
    for sg, tag in ((1, "F"), (-1, "B")):
        c = (0, sg * Wz / 2); n = (0, 0, sg)
        fe = [dict(t="shutter", x=cellx(c, n, Lx, Lx / 4, 0), w=4.2, y=0, h=4.8, col=[.5, .5, .48]),
              dict(t="door", x=cellx(c, n, Lx, -Lx / 4, 0), w=1.0, h=2.2, y=0, col=[.3, .32, .34])]
        x0 = cellx(c, n, Lx, -(Lx / 2 - 1), 0); x1 = cellx(c, n, Lx, -(Lx / 4 + 1.5), 0)
        fe.append(dict(t="ribbon", x0=min(x0, x1), x1=max(x0, x1), y=1.2, h=1.4, pane=1.2, lit=.35))
        fe.append(dict(t="louver", x=cellx(c, n, Lx, -Lx / 2 + 1.2, 0), y=ze - 1.6, w=1.2, h=0.8))
        fe.append(dict(t="louver", x=cellx(c, n, Lx, 0, 0), y=ze - 1.6, w=1.2, h=0.8))
        fe.append(dict(t="sign", x=cellx(c, n, Lx, -Lx / 4, 0) + 0.9, y=2.6, w=2.4, h=0.6, text="관계자외 출입금지", fg=[.9, .9, .85], bg=[.55, .12, .08], emis=0))
        fe.append(dict(t="paint", x=cellx(c, n, Lx, 0, 0) + 1.0, y=ze - 3.2, w=4.0, h=1.4, text=num, col=[.9, .88, .8]))
        wall(m, f"{name}_{tag}", c, n, Lx, 0, ze, "wall", mat="siding", col=col, base_h=0.9, feats=fe, rust=.55, seed=seed * 10 + (1 if sg > 0 else 2))
        shutter_3d(m, Lx / 4, sg * Wz / 2, n, 4.2, 4.8, canopy=sg > 0)
        lamp(m, (-Lx / 4, 2.6, sg * Wz / 2), n, "lamp_warm")
        bollards(m, Lx / 4, sg * Wz / 2, n, 4.2)
    for sx in (-1, 1):
        gable_end(m, f"{name}_E{'p' if sx > 0 else 'n'}", sx * Lx / 2, sx, Wz, ze, zr,
                  dict(mat="siding", col=col, base_h=0.9, rust=.5, seed=seed * 10 + 3 + sx,
                       feats=[dict(t="louver", x=Wz / 2, y=ze + 0.3, w=1.4, h=0.7)] + ([dict(t="door", x=Wz * .7, w=1.0, h=2.2, y=0, col=[.3, .32, .34])] if sx > 0 else [])))
    gable_roof(m, name, Lx, Wz, ze, zr, 0.4, 0.3, roofcol, sky=[.25, .75], rust=.6, seed=seed * 10 + 5)
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(m, (sx * Lx / 2, 0, sz * Wz / 2), (sx * Lx / 2, ze, sz * Wz / 2), 0.18, SW("trim_white"))
            downpipe(m, sx * (Lx / 2 - 0.4), sz * Wz / 2, (0, 0, sz), ze - 0.4)
    for i in range(2): roof_fan(m, -Lx / 4 + i * Lx / 2, zr - 0.5, 1.0)
    pallets_drums(m, -(Lx / 2 + 1.4), -Wz / 4)
    ac_unit(m, Lx / 2 + 0.5, 0, 1.5, (1, 0, 0))
    return m


# ---------------------------------------------------------------- 3층 정비동(평지붕)
def workshop(name, Lx=16, Wz=12, H=11, seed=7):
    m = M(name)
    for (c, n, w, tag) in (((0, Wz / 2), (0, 0, 1), Lx, "F"), ((0, -Wz / 2), (0, 0, -1), Lx, "B"), ((Lx / 2, 0), (1, 0, 0), Wz, "E"), ((-Lx / 2, 0), (-1, 0, 0), Wz, "W")):
        fe = []
        nw = int((w - 1.6) / 2.4)
        for fl, y in enumerate((4.6, 8.2)):
            for i in range(nw):
                fe.append(dict(t="win", x=0.8 + (w - 1.6) * (i + 0.5) / nw, y=y, w=1.6, h=1.5, lit=.4, sill=True))
        if tag == "F":
            fe.append(dict(t="shutter", x=w * 0.35, w=4.0, y=0, h=4.0, col=[.48, .48, .46]))
            fe.append(dict(t="door", x=w * 0.8, w=1.2, h=2.3, y=0, col=[.25, .35, .45], glass=True))
            fe.append(dict(t="sign", x=w * 0.6, y=1.1, w=4.0, h=1.0, text="해솔정비", fg=[.9, .9, .85], bg=[.10, .25, .22], emis=0))
        else:
            for i in range(nw):
                fe.append(dict(t="win", x=0.8 + (w - 1.6) * (i + 0.5) / nw, y=1.2, w=1.6, h=1.5, lit=.3, sill=True))
        fe.append(dict(t="band", y=3.85, h=0.3, col=[.30, .30, .30]))
        fe.append(dict(t="band", y=7.45, h=0.3, col=[.30, .30, .30]))
        wall(m, f"{name}_{tag}", c, n, w, 0, H, "wall", mat="concrete", col=(.58, .57, .54), base_h=0.5, feats=fe, rust=.25, seed=seed * 10 + len(tag) + ord(tag[0]))
    A.cell(f"{name}_R", Lx, Wz, "roof_flat", col=[.28, .28, .27], seed=seed * 10 + 9)
    poly(m, [(-Lx / 2, H, -Wz / 2), (Lx / 2, H, -Wz / 2), (Lx / 2, H, Wz / 2), (-Lx / 2, H, Wz / 2)], (0, 1, 0), f"{name}_R", (-Lx / 2, H, -Wz / 2), Lx, Wz)
    # 파라펫(안쪽 포함)
    for (a, b) in (((-Lx / 2, -Wz / 2), (Lx / 2, -Wz / 2)), ((Lx / 2, -Wz / 2), (Lx / 2, Wz / 2)), ((Lx / 2, Wz / 2), (-Lx / 2, Wz / 2)), ((-Lx / 2, Wz / 2), (-Lx / 2, -Wz / 2))):
        beam(m, (a[0], H + 0.45, a[1]), (b[0], H + 0.45, b[1]), 0.3, SW("concrete"), h=0.9)
    for y in (3.85, 7.45):   # 층 띠(살짝 나온 처마)
        for (a, b) in (((-Lx / 2 - .1, -Wz / 2 - .1), (Lx / 2 + .1, -Wz / 2 - .1)), ((Lx / 2 + .1, -Wz / 2 - .1), (Lx / 2 + .1, Wz / 2 + .1)),
                       ((Lx / 2 + .1, Wz / 2 + .1), (-Lx / 2 - .1, Wz / 2 + .1)), ((-Lx / 2 - .1, Wz / 2 + .1), (-Lx / 2 - .1, -Wz / 2 - .1))):
            beam(m, (a[0], y, a[1]), (b[0], y, b[1]), 0.12, SW("concrete_dark"), h=0.25, ends=False)
    # 옥상: 계단실, 물탱크, 실외기, 간판 틀(글자 발광)
    box(m, (-Lx / 2 + 1, H, -Wz / 2 + 1), (-Lx / 2 + 4.5, H + 2.8, -Wz / 2 + 4.5), SW("concrete"), top=SW("concrete_dark"))
    cyl(m, (5.5, H, -3), (5.5, H + 2.4, -3), 1.1, SW("tank_white"), seg=12)
    for k in range(4): beam(m, (5.5 + 1.2 * math.cos(k * 1.57), H, -3 + 1.2 * math.sin(k * 1.57)), (5.5 + 1.0 * math.cos(k * 1.57), H + .3, -3 + 1.0 * math.sin(k * 1.57)), .1, SW("steel_dark"))
    for i in range(3): ac_unit(m, -2 + i * 2.0, H, -2.0, (0, 0, 1), big=True)
    A.cell(f"{name}_sign", 8.0, 1.6, "sign_lit", text="해솔정비", fg=[1.0, .92, .80], bg=[.06, .06, .07], glow=.55)
    sp = [(4.0, H + 1.4, Wz / 2 - 0.4), (-4.0, H + 1.4, Wz / 2 - 0.4), (-4.0, H + 3.0, Wz / 2 - 0.4), (4.0, H + 3.0, Wz / 2 - 0.4)]
    poly(m, sp, (0, 0, 1), f"{name}_sign", sp[0], 8.0, 1.6)
    m.add([(q[0], q[1], q[2] - 0.03) for q in sp], [(0, 1, 2, 3)], [SW("steel_dark")], center=(0, sp[0][1] + 0.8, sp[0][2] + 2.0))
    for x in (-3.5, 0, 3.5):
        beam(m, (x, H, Wz / 2 - 0.6), (x, H + 3.0, Wz / 2 - 0.6), 0.12, SW("steel_dark"))
        beam(m, (x, H + 2.6, Wz / 2 - 0.6), (x, H, Wz / 2 - 2.4), 0.08, SW("steel_dark"))
    # 바깥 철골 계단(동쪽 벽, 지그재그 2단)
    xs = Lx / 2 + 0.9
    stair(m, (xs, 0, Wz / 2 - 1), (xs, 3.6, -0.5), 1.1)
    box(m, (xs - .6, 3.6, -2.4), (xs + .6, 3.75, -0.4), SW("steel_galv"), bottom=True)
    stair(m, (xs, 3.7, -2.3), (xs, 7.2, Wz / 2 - 1.5), 1.1)
    box(m, (xs - .6, 7.2, Wz / 2 - 1.6), (xs + .6, 7.35, Wz / 2 - 0.2), SW("steel_galv"), bottom=True)
    beam(m, (xs, 0, Wz / 2 - 0.3), (xs, 7.2, Wz / 2 - 0.3), 0.12, SW("steel_dark"))
    beam(m, (xs, 0, -2.3), (xs, 3.6, -2.3), 0.12, SW("steel_dark"))
    rail(m, [(xs + .6, 7.35, Wz / 2 - 1.6), (xs + .6, 7.35, Wz / 2 - 0.2)], h=1.0)
    for x in (-Lx / 2 + .4, Lx / 2 - .4):
        downpipe(m, x, -Wz / 2, (0, 0, -1), H)
    shutter_3d(m, Lx / 2 - Lx * 0.35, Wz / 2, (0, 0, 1), 4.0, 4.0, canopy=False)
    lamp(m, (-Lx / 2 + 2, 3.2, Wz / 2), (0, 0, 1), "lamp_warm"); lamp(m, (Lx / 2 - 2.2, 2.8, Wz / 2), (0, 0, 1), "lamp_cool")
    return m


# ---------------------------------------------------------------- 항만 사무동 + 관제탑
def port_office(name, seed=9):
    m = M(name)
    Lx, Wz, F, fh = 36.0, 16.0, 6, 3.8
    H = F * fh + 1.0
    for (c, n, w, tag) in (((0, Wz / 2), (0, 0, 1), Lx, "F"), ((0, -Wz / 2), (0, 0, -1), Lx, "B"), ((Lx / 2, 0), (1, 0, 0), Wz, "E"), ((-Lx / 2, 0), (-1, 0, 0), Wz, "W")):
        fe = [dict(t="office", floors=F, fh=fh, y0=1.0, x0=0.6, x1=w - 0.6, pane=1.5, lit=.38)]
        if tag == "F":
            fe.append(dict(t="lobby", x=w - 7.0, w=6.0, h=3.2, lit=True))
        wall(m, f"{name}_{tag}", c, n, w, 0, H, "wall", mat="concrete", col=(.52, .52, .50), base_h=1.0, feats=fe, rust=.15, seed=seed * 10 + ord(tag[0]))
    A.cell(f"{name}_R", Lx, Wz, "roof_flat", col=[.30, .30, .29], seed=seed * 10 + 1)
    poly(m, [(-Lx / 2, H, -Wz / 2), (Lx / 2, H, -Wz / 2), (Lx / 2, H, Wz / 2), (-Lx / 2, H, Wz / 2)], (0, 1, 0), f"{name}_R", (-Lx / 2, H, -Wz / 2), Lx, Wz)
    for (a, b) in (((-Lx / 2, -Wz / 2), (Lx / 2, -Wz / 2)), ((Lx / 2, -Wz / 2), (Lx / 2, Wz / 2)), ((Lx / 2, Wz / 2), (-Lx / 2, Wz / 2)), ((-Lx / 2, Wz / 2), (-Lx / 2, -Wz / 2))):
        beam(m, (a[0], H + 0.5, a[1]), (b[0], H + 0.5, b[1]), 0.35, SW("trim_grey"), h=1.0)
    # 옥상: 기계실, 실외기 줄, 안테나, 난간, 간판(발광 글자)
    box(m, (-2, H, -4), (6, H + 3.5, 4), SW("concrete"), top=SW("concrete_dark"))
    for i in range(5): ac_unit(m, -14 + i * 2.2, H, -4.5, (0, 0, 1), big=True)
    for i in range(3): ac_unit(m, 10 + i * 2.2, H, 3.0, (0, 0, -1), big=True)
    beam(m, (2, H + 3.5, 0), (2, H + 11, 0), 0.15, SW("steel_galv"))
    cbox(m, (2, H + 11, 0), (0.3, 0.3, 0.3), SW("lamp_red"))
    rail(m, [(-Lx / 2 + .3, H + 1.0, -Wz / 2 + .3), (-Lx / 2 + .3, H + 1.0, Wz / 2 - .3)], h=1.0)
    A.cell(f"{name}_sign", 16.0, 2.0, "sign_lit", text="항만운영센터", fg=[.92, .96, 1.0], bg=[.05, .06, .08], glow=.6)
    sp = [(8.0, H + 1.2, Wz / 2 - 0.3), (-8.0, H + 1.2, Wz / 2 - 0.3), (-8.0, H + 3.2, Wz / 2 - 0.3), (8.0, H + 3.2, Wz / 2 - 0.3)]
    poly(m, sp, (0, 0, 1), f"{name}_sign", sp[0], 16.0, 2.0)
    m.add([(q[0], q[1], q[2] - 0.03) for q in sp], [(0, 1, 2, 3)], [SW("steel_dark")], center=(0, sp[0][1] + 0.8, sp[0][2] + 2.0))
    for x in (-7, -2.3, 2.3, 7):
        beam(m, (x, H + 1.0, Wz / 2 - 0.5), (x, H + 3.2, Wz / 2 - 0.5), 0.12, SW("steel_dark"))
    # 현관 캐노피
    box(m, (5.0, 3.4, Wz / 2), (15.5, 3.8, Wz / 2 + 3.8), SW("trim_grey"), sides={"-y": SW("lamp_cool")}, bottom=True)
    for x in (5.4, 15.1): beam(m, (x, 0, Wz / 2 + 3.5), (x, 3.4, Wz / 2 + 3.5), 0.2, SW("trim_grey"))
    box(m, (4.0, 0, Wz / 2), (16.5, 0.3, Wz / 2 + 4.2), SW("concrete"))
    # 관제탑(Unity x = -28)
    tx = -(Lx / 2 + 10)
    A.cell(f"{name}_shaft", 2 * math.pi * 3.2, 40.0, "shaft", seed=seed * 10 + 3)
    cyl(m, (tx, 0, 0), (tx, 40, 0), 3.2, SW("concrete"), seg=16, cell=f"{name}_shaft", caps=False)
    cyl(m, (tx, 40, 0), (tx, 41, 0), 5.6, SW("trim_grey"), seg=16, r2=6.2)
    A.cell(f"{name}_cab", 2 * math.pi * 6.4, 4.2, "cab", seed=seed * 10 + 4)
    cyl(m, (tx, 41, 0), (tx, 45.2, 0), 6.2, SW("trim_grey"), seg=16, r2=6.6, cell=f"{name}_cab", caps=False)
    cyl(m, (tx, 45.2, 0), (tx, 46.0, 0), 6.9, SW("trim_grey"), seg=16)
    cyl(m, (tx, 46.0, 0), (tx, 49.0, 0), 1.2, SW("steel_galv"), seg=8)
    beam(m, (tx, 49, 0), (tx, 58, 0), 0.25, SW("steel_galv"))
    cbox(m, (tx, 58, 0), (0.6, 0.6, 0.6), SW("lamp_red"))
    for k in range(3):
        a = k * 2.1
        beam(m, (tx + 1.5 * math.cos(a), 46.5, 1.5 * math.sin(a)), (tx + 4.5 * math.cos(a), 47.5, 4.5 * math.sin(a)), 0.08, SW("steel_galv"))
    rail(m, [(tx + 7.2 * math.cos(k * math.pi / 8), 40.95, 7.2 * math.sin(k * math.pi / 8)) for k in range(16)], h=1.0, closed=True, post=3.0)
    cyl(m, (tx, 40.85, 0), (tx, 41.0, 0), 7.3, SW("steel_galv"), seg=16)
    beam(m, (-Lx / 2, 18, 0), (tx + 3.0, 18, 0), 3.0, SW("concrete"), h=3.6)   # 연결 통로
    A.cell(f"{name}_bridge", 7.0, 3.6, "wall", mat="concrete", col=(.5, .5, .48), base_h=0, rust=.1, seed=seed * 10 + 6,
           feats=[dict(t="ribbon", x0=0.3, x1=6.7, y=1.0, h=1.6, pane=1.2, lit=.6)])
    for sz in (1, -1):
        z = sz * 1.52
        p = [(-Lx / 2, 16.2, z), (tx + 3.0, 16.2, z), (tx + 3.0, 19.8, z), (-Lx / 2, 19.8, z)]
        poly(m, p if sz > 0 else p[::-1], (0, 0, sz), f"{name}_bridge", (-Lx / 2, 16.2, z) if sz > 0 else (tx + 3.0, 16.2, z), 7.0, 3.6)
    ladder(m, (tx, 41.0, -3.2), 46.0, (0, 0, -1), cage=False)
    lamp(m, (8.0, 3.0, Wz / 2), (0, 0, 1), "lamp_cool")
    return m


# ---------------------------------------------------------------- 곡물 사일로
def silo(name, seed=11):
    m = M(name)
    Rr, H = 4.2, 32.0
    cs = [(4.4, -4.4), (-4.4, -4.4), (4.4, 4.4), (-4.4, 4.4), (-13.2, -4.4), (-13.2, 4.4)]
    A.cell("silo_wall_a", 2 * math.pi * Rr, H, "silo", seed=seed * 10 + 1, text="")
    A.cell("silo_wall_b", 2 * math.pi * Rr, H, "silo", seed=seed * 10 + 2, text="한바다곡물")
    A.cell("silo_cone", 2 * math.pi * Rr, 3.0, "silo_cone", seed=seed * 10 + 3)
    for i, (x, z) in enumerate(cs):
        key = "silo_wall_b" if i in (2, 3) else "silo_wall_a"
        cyl(m, (x, 0, z), (x, H, z), Rr, SW("concrete"), seg=20, cell=key, caps=False)
        cyl(m, (x, H, z), (x, H + 2.2, z), Rr, SW("concrete_dark"), seg=20, r2=0.8, cell="silo_cone", caps=False)
    # 사일로 사이 메움(위에서 볼 때 빈틈 감추기)
    box(m, (-15.0, H - 0.5, -6.0), (6.0, H + 0.3, 6.0), SW("concrete_dark"))
    # 상부 컨베이어 하우스
    hh0, hh1 = (-18.0, 9.0)
    for (c, n, w, tag) in ((((hh0 + hh1) / 2, 6), (0, 0, 1), hh1 - hh0, "HF"), (((hh0 + hh1) / 2, -6), (0, 0, -1), hh1 - hh0, "HB"), ((hh1, 0), (1, 0, 0), 12, "HE"), ((hh0, 0), (-1, 0, 0), 12, "HW")):
        fe = [dict(t="ribbon", x0=0.8, x1=w - 0.8, y=1.6, h=1.4, pane=1.6, lit=.2)]
        if tag == "HF": fe.append(dict(t="sign", x=w * 0.3, y=3.6, w=12.0, h=1.6, text="한바다곡물  제2사일로", fg=[.95, .93, .88], bg=[.40, .14, .10], emis=0))
        wall(m, f"{name}_{tag}", c, n, w, H + 1.6, H + 7.5, "wall", mat="siding", col=C_WHITE, base_h=0, feats=fe, rust=.6, seed=seed * 10 + 5 + len(tag) + ord(tag[1]))
    A.cell(f"{name}_HR", hh1 - hh0, 12, "roof", col=ROOF_GALV, sky=[], rust=.5, seed=seed * 10 + 9)
    poly(m, [(hh0, H + 7.5, -6), (hh1, H + 7.5, -6), (hh1, H + 7.5, 6), (hh0, H + 7.5, 6)], (0, 1, 0), f"{name}_HR", (hh0, H + 7.5, -6), hh1 - hh0, 12)
    rail(m, [(hh0, H + 7.5, -6), (hh1, H + 7.5, -6), (hh1, H + 7.5, 6), (hh0, H + 7.5, 6)], h=1.0, closed=True, post=3.0)
    # 엘리베이터 탑(Unity x 10..15)
    for (c, n, w, tag) in (((12.5, 3), (0, 0, 1), 5, "TF"), ((12.5, -3), (0, 0, -1), 5, "TB"), ((15, 0), (1, 0, 0), 6, "TE"), ((10, 0), (-1, 0, 0), 6, "TW")):
        fe = [dict(t="slits", x=w / 2, y0=6, y1=H + 12, step=4.0, w=0.8, h=1.2, lit=.25)]
        if tag == "TE": fe.append(dict(t="paint", x=w / 2, y=H + 7, w=3.0, h=8.0, text="2", col=[.85, .8, .7]))
        wall(m, f"{name}_{tag}", c, n, w, 0, H + 14, "wall", mat="concrete", col=(.50, .49, .46), base_h=0.6, feats=fe, rust=.3, seed=seed * 10 + ord(tag[1]))
    A.cell(f"{name}_TR", 5, 6, "roof_flat", col=[.3, .3, .3], seed=seed * 10 + 7)
    poly(m, [(10, H + 14, -3), (15, H + 14, -3), (15, H + 14, 3), (10, H + 14, 3)], (0, 1, 0), f"{name}_TR", (10, H + 14, -3), 5, 6)
    box(m, (10.3, H + 14, -2.5), (14.7, H + 15.4, 2.5), SW("steel_galv"))
    cbox(m, (12.5, H + 15.4, 0), (0.5, 0.5, 0.5), SW("lamp_red"))
    rail(m, [(10, H + 14, -3), (15, H + 14, -3), (15, H + 14, 3), (10, H + 14, 3)], h=1.0, closed=True, post=2.5)
    # 컨베이어 갤러리(경사 상자 + 창 칸) 와 받침
    A.cell(f"{name}_gal", 38.2, 2.8, "wall", mat="siding", col=C_WHITE, base_h=0, rust=.6, seed=seed * 10 + 8,
           feats=[dict(t="ribbon", x0=1, x1=37.2, y=1.2, h=0.8, pane=2.0, lit=.15)])
    a = Vector((15, H + 4.5, 0)); b = Vector((38, 6, 0))
    for sz in (1, -1):
        z = sz * 1.2
        p = [tuple(a + Vector((0, -1.4, z))), tuple(b + Vector((0, -1.4, z))), tuple(b + Vector((0, 1.4, z))), tuple(a + Vector((0, 1.4, z)))]
        cuv = [(1, 0), (0, 0), (0, 1), (1, 1)] if sz > 0 else [(0, 0), (1, 0), (1, 1), (0, 1)]
        m.add(p, [(0, 1, 2, 3)], [(f"{name}_gal", cuv)], center=tuple((a + b) / 2))
    m.add([tuple(a + Vector((0, 1.4, -1.2))), tuple(b + Vector((0, 1.4, -1.2))), tuple(b + Vector((0, 1.4, 1.2))), tuple(a + Vector((0, 1.4, 1.2)))], [(0, 1, 2, 3)], [SW("steel_galv")], center=tuple((a + b) / 2))
    m.add([tuple(a + Vector((0, -1.4, -1.2))), tuple(b + Vector((0, -1.4, -1.2))), tuple(b + Vector((0, -1.4, 1.2))), tuple(a + Vector((0, -1.4, 1.2)))], [(0, 1, 2, 3)], [SW("roof_under")], center=tuple((a + b) / 2 + Vector((0, 2, 0))))
    for t in (0.45, 1.0):
        q = a + (b - a) * t
        for sz in (-1, 1):
            beam(m, (q.x, 0, sz * 1.2), (q.x, q.y - 1.4, sz * 1.2), 0.35, SW("steel_dark"))
        for k in range(int((q.y - 1.4) / 4)):
            beam(m, (q.x, 4 * k, -1.2), (q.x, 4 * k + 4, 1.2), 0.1, SW("steel_dark"))
    # 사다리(앞 사일로) · 사일로 둘레 띠·등
    ladder(m, (4.4, 0, 4.4 + Rr), H + 1.6, (0, 0, 1))
    lamp(m, (12.5, 4.0, 3.0), (0, 0, 1), "lamp_sodium")
    box(m, (10.5, 0, 3.0), (14.5, 0.3, 5.0), SW("concrete"))
    return m


# ---------------------------------------------------------------- 유류 탱크
def tanks(name, seed=13):
    m = M(name)
    defs = ((14, 0, 10.5, 14, "T-01"), (-12, 4, 9.0, 13, "T-02"), (-10, -18, 7.0, 11, "T-03"))
    for i, (x, z, Rr, H, lab) in enumerate(defs):
        key = f"tank_{i}"
        A.cell(key, 2 * math.pi * Rr, H, "tank", seed=seed * 10 + i, text=lab)
        cyl(m, (x, 0, z), (x, H, z), Rr, SW("tank_white"), seg=28, cell=key, caps=False)
        A.cell(f"tank_roof{i}", 2 * math.pi * Rr, 2.0, "tank_roof", seed=seed * 10 + 5 + i)
        cyl(m, (x, H, z), (x, H + 1.6, z), Rr, SW("tank_white"), seg=28, r2=Rr * 0.2, cell=f"tank_roof{i}", caps=False)
        cyl(m, (x, H + 1.6, z), (x, H + 1.9, z), Rr * 0.2, SW("steel_galv"), seg=10)
        cyl(m, (x, 0, z), (x, 0.35, z), Rr + 0.4, SW("concrete"), seg=28)   # 기초 링
        # 지붕 가장자리 난간
        rail(m, [(x + (Rr - 0.1) * math.cos(k * math.pi / 8), H, z + (Rr - 0.1) * math.sin(k * math.pi / 8)) for k in range(16)], h=1.0, closed=True, post=4.0, spec=SW("steel_galv"))
        # 감아 오르는 계단(바깥 옆판 + 손잡이)
        steps = 8
        a0d = 200 + i * 40
        for k in range(steps):
            t0 = math.radians(a0d + k * 10); t1 = math.radians(a0d + (k + 1) * 10)
            p0 = (x + (Rr + 0.6) * math.cos(t0), H * k / steps, z + (Rr + 0.6) * math.sin(t0))
            p1 = (x + (Rr + 0.6) * math.cos(t1), H * (k + 1) / steps, z + (Rr + 0.6) * math.sin(t1))
            beam(m, p0, p1, 0.9, SW("steel_galv"), h=0.12)
            q0 = (x + (Rr + 1.05) * math.cos(t0), H * k / steps + 1.0, z + (Rr + 1.05) * math.sin(t0))
            q1 = (x + (Rr + 1.05) * math.cos(t1), H * (k + 1) / steps + 1.0, z + (Rr + 1.05) * math.sin(t1))
            beam(m, q0, q1, 0.06, SW("rail_yellow"), ends=False)
            beam(m, (q0[0], q0[1] - 1.0, q0[2]), q0, 0.05, SW("rail_yellow"), ends=False)
        # 배관 노즐·밸브
        nz = Vector((x, 0, z)) + Vector((math.cos(math.radians(90)), 0, math.sin(math.radians(90)))) * 0
        for k, ang in enumerate((300, 330)):
            t = math.radians(ang + i * 25)
            p = Vector((x + Rr * math.cos(t), 1.0 + k * 0.6, z + Rr * math.sin(t)))
            q = p + Vector((math.cos(t), 0, math.sin(t))) * 2.0
            cyl(m, tuple(p), tuple(q), 0.25, SW("pipe_grey"), seg=6)
            cbox(m, tuple(q), (0.6, 0.6, 0.6), SW("pipe_red"))
        for k in range(4):
            t = math.radians(k * 90 + 30)
            cbox(m, (x + (Rr - 0.4) * math.cos(t), H + 1.0, z + (Rr - 0.4) * math.sin(t)), (0.3, 0.25, 0.3), SW("lamp_amber"))
    # 방유제(콘크리트 낮은 벽, 경고 칸)
    A.cell("bund", 52.0, 1.2, "wall", mat="concrete", col=(.46, .45, .42), base_h=0, rust=.2, seed=seed * 10 + 9,
           feats=[dict(t="paint", x=10, y=0.15, w=10, h=0.9, text="화기엄금", col=[.75, .15, .1]), dict(t="paint", x=36, y=0.15, w=12, h=0.9, text="위험물 저장소", col=[.75, .15, .1])])
    for (p0, p1) in (((-24, -28), (28, -28)), ((28, -28), (28, 16)), ((28, 16), (-24, 16)), ((-24, 16), (-24, -28))):
        beam(m, (p0[0], 0.6, p0[1]), (p1[0], 0.6, p1[1]), 0.5, SW("concrete"), h=1.2)
    bp = [(-6, 0, 16.26), (-18, 0, 16.26), (-18, 1.2, 16.26), (-6, 1.2, 16.26)]
    poly(m, bp, (0, 0, 1), "bund", (-6, 0, 16.26), 12.0, 1.2)
    # 위 줄: 방유제 좌표(옛 Blender y=-16..28 → Unity z=-28..16)
    # 배관 다리(Unity z=-10) 와 관 3줄
    z0 = -10.0
    for x in range(-22, 28, 6):
        beam(m, (x, 0, z0 - 0.8), (x, 5, z0 - 0.8), 0.3, SW("steel_dark")); beam(m, (x, 0, z0 + 0.8), (x, 5, z0 + 0.8), 0.3, SW("steel_dark"))
        beam(m, (x, 5, z0 - 1.0), (x, 5, z0 + 1.0), 0.3, SW("steel_dark"))
    for k, (dz, sp) in enumerate(((-0.5, "pipe_grey"), (0.0, "pipe_yellow"), (0.55, "pipe_grey"))):
        cyl(m, (-24, 5.35, z0 + dz), (28, 5.35, z0 + dz), 0.22 if k != 1 else 0.3, SW(sp), seg=6, caps=False)
    box(m, (20, 0, 18), (23, 2.6, 21), SW("trim_white"))   # 펌프실
    lamp(m, (21.5, 2.3, 21), (0, 0, 1), "lamp_sodium")
    return m


# ---------------------------------------------------------------- 조명탑
def light_mast(name, H=30.0):
    m = M(name)
    A.cell("mast_pole", 2 * math.pi * 0.45, H, "mast", seed=31)
    cyl(m, (0, 0.6, 0), (0, H, 0), 0.55, SW("steel_galv"), seg=8, r2=0.28, cell="mast_pole", caps=False)
    cyl(m, (0, 0, 0), (0, 0.6, 0), 0.95, SW("concrete"), seg=8)
    box(m, (0.55, 0.8, -0.3), (1.0, 2.0, 0.3), SW("trim_grey"))   # 배전함
    # 머리: 원판 플랫폼 + 난간 + 투광등 6(기울어진 상자, 아래 발광)
    cyl(m, (0, H - 0.2, 0), (0, H, 0), 1.9, SW("steel_galv"), seg=10)
    rail(m, [(1.85 * math.cos(k * math.pi / 5), H, 1.85 * math.sin(k * math.pi / 5)) for k in range(10)], h=1.0, closed=True, post=3.0, spec=SW("steel_galv"))
    beam(m, (-1.6, H + 1.6, 0), (1.6, H + 1.6, 0), 0.15, SW("steel_galv")); beam(m, (0, H + 1.6, -1.6), (0, H + 1.6, 1.6), 0.15, SW("steel_galv"))
    beam(m, (0, H, 0), (0, H + 1.6, 0), 0.2, SW("steel_galv"))
    for k in range(6):
        t = k * math.pi / 3
        c = Vector((1.35 * math.cos(t), H + 1.15, 1.35 * math.sin(t)))
        d = Vector((math.cos(t), 0, math.sin(t)))
        # 투광등: 등 몸통(어두운) + 바깥 아래를 보는 발광 면
        w = Vector((-d.z, 0, d.x)) * 0.45
        dn = Vector((0, -1, 0)) * 0.55 + d * 0.25
        q = [c - w, c + w, c + w + dn, c - w + dn]
        q2 = [p + d * 0.18 for p in q]
        m.add([tuple(p) for p in q2], [(0, 1, 2, 3)], [SW("lamp_sodium")], center=tuple(c - d * 0.5 + Vector((0, 0.3, 0))))
        m.add([tuple(p) for p in q], [(0, 1, 2, 3)], [SW("steel_dark")], center=tuple(c + d * 0.6))
        m.add([tuple(q[0]), tuple(q[1]), tuple(q2[1]), tuple(q2[0])], [(0, 1, 2, 3)], [SW("steel_dark")], center=tuple(c + dn * 2))
        m.add([tuple(q[3]), tuple(q[2]), tuple(q2[2]), tuple(q2[3])], [(0, 1, 2, 3)], [SW("steel_dark")], center=tuple(c - dn * 2))
    cbox(m, (0, H + 1.7, 0), (0.35, 0.35, 0.35), SW("lamp_red"))
    # 사다리(울 포함)
    ladder(m, (0, 0.6, 0.55), H - 0.2, (0, 0, 1))
    return m


# ---------------------------------------------------------------- 야드 크레인(RTG)
def rtg(name):
    m = M(name)
    X, Y, H = 12.5, 6.0, 21.0
    A.fixed("rtg_leg", 32, 256, "rtg_leg")
    for x in (-X, X):
        for z in (-Y, Y):
            # 다리: 칸(노랑, 아래 경고 줄)
            for (nn, off) in (((1, 0, 0), (0.5, 0)), ((-1, 0, 0), (-0.5, 0)), ((0, 0, 1), (0, 0.5)), ((0, 0, -1), (0, -0.5))):
                c = Vector((x + off[0], 0, z + off[1])); n = Vector(nn); r = right_of(n)
                p0 = c - r * 0.5 + Vector((0, 1.6, 0))
                pts = [tuple(p0), tuple(p0 + r), tuple(p0 + r + Vector((0, H - 1.6, 0))), tuple(p0 + Vector((0, H - 1.6, 0)))]
                m.add(pts, [(0, 1, 2, 3)], [("rtg_leg", [(0, 0), (1, 0), (1, 1), (0, 1)])], center=(x, H / 2, z))
            for dz in (-1.0, 1.0):
                cyl(m, (x - 0.45, 0.8, z + dz), (x + 0.45, 0.8, z + dz), 0.8, SW("tire"), seg=10)
            box(m, (x - 0.6, 1.4, z - 1.9), (x + 0.6, 2.0, z + 1.9), SW("rtg_yellow"))
        beam(m, (x, 2.4, -Y), (x, 2.4, Y), 1.0, SW("rtg_yellow"))
        beam(m, (x, 2.9, -Y), (x, H - 1, Y), 0.5, SW("rtg_yellow"))
        beam(m, (x, 2.9, Y), (x, H - 1, -Y), 0.5, SW("rtg_yellow"))
        # 계단(다리 따라)
    for z in (-Y, Y):
        beam(m, (-X - 1, H, z), (X + 1, H, z), 1.5, SW("rtg_yellow"))
        so = 0.9 if z > 0 else -0.9
        rail(m, [(-X - 1, H + 0.75, z + so), (X + 1, H + 0.75, z + so)], h=1.0, post=3.0, spec=SW("rail_yellow"))
    # 트롤리(Unity x = -3), 기계실(x = +12.5), 운전실
    box(m, (-5, H + 0.1, -Y + 0.8), (-1, H + 1.7, Y - 0.8), SW("rtg_yellow"))
    box(m, (-4.6, H + 1.7, -2), (-1.4, H + 2.8, 2), SW("trim_white"))
    A.fixed("rtg_cab", 64, 48, "rtg_cab")
    cb0 = (-4.1, H - 2.4, Y - 2.8); cb1 = (-1.9, H - 0.4, Y - 0.8)
    box(m, cb0, cb1, SW("trim_white"), bottom=True)
    for (pts, n) in ((((cb1[0], cb0[1] + .3, cb1[2] + .005), (cb0[0], cb0[1] + .3, cb1[2] + .005), (cb0[0], cb1[1] - .2, cb1[2] + .005), (cb1[0], cb1[1] - .2, cb1[2] + .005)), (0, 0, 1)),
                     (((cb1[0] + .005, cb0[1] + .3, cb0[2]), (cb1[0] + .005, cb0[1] + .3, cb1[2]), (cb1[0] + .005, cb1[1] - .2, cb1[2]), (cb1[0] + .005, cb1[1] - .2, cb0[2])), (1, 0, 0))):
        m.add(list(pts), [(0, 1, 2, 3)], [("rtg_cab", [(0, 0), (1, 0), (1, 1), (0, 1)])], center=(-3.0, H - 1.4, Y - 1.8))
    box(m, (X - 1.8, H + 0.6, -2.5), (X + 1.8, H + 3.2, 2.5), SW("trim_white"), top=SW("steel_galv"))
    A.cell("rtg_house", 5.0, 2.6, "wall", mat="siding", col=(.62, .62, .60), base_h=0, rust=.4, seed=41,
           feats=[dict(t="paint", x=2.5, y=0.6, w=3.6, h=1.2, text="RTG-07", col=[.15, .2, .35]), dict(t="louver", x=0.8, y=0.6, w=0.8, h=1.2)])
    for sx in (1, -1):
        p = [(X + sx * 1.805, H + 0.6, -2.5 * sx), (X + sx * 1.805, H + 0.6, 2.5 * sx), (X + sx * 1.805, H + 3.2, 2.5 * sx), (X + sx * 1.805, H + 3.2, -2.5 * sx)]
        poly(m, p, (sx, 0, 0), "rtg_house", p[0], 5.0, 2.6)
    stair(m, (X + 1.0, 0.2, -Y - 1.6), (X + 1.0, H - 3.0, Y - 2.0), 0.8)
    for z in (-Y, Y):
        lamp(m, (0, H - 0.75, z), (0, 0, 1 if z > 0 else -1), "lamp_cool")
        lamp(m, (-8, H - 0.75, z), (0, 0, 1 if z > 0 else -1), "lamp_cool")
    cbox(m, (-X, H + 0.75, Y), (0.45, 0.45, 0.45), SW("lamp_amber"))
    cbox(m, (X, H + 3.2, 0), (0.3, 0.3, 0.3), SW("lamp_red"))
    return m


# ---------------------------------------------------------------- 컨테이너 야적 블록
CT_COLS = [(.48, .13, .09), (.14, .24, .44), (.18, .34, .22), (.46, .46, .44), (.58, .42, .14), (.66, .66, .64), (.10, .13, .26), (.50, .28, .12)]
CT_LOGO = ["새바람해운", "KSL", "청운로지스", "HBL", "해솔라인", "DSM", "", "", "한바다"]


def container_block(name, rows=8, bays=6, seed=1, maxh=4):
    m = M(name); r = random.Random(seed)
    Lc, Wc, Hc = 6.06, 2.44, 2.59
    # 색·로고별 칸(공유)
    for ci in range(len(CT_COLS)):
        A.cell(f"ct_side{ci}", Lc, Hc, "ctr_side", col=list(CT_COLS[ci]), logo=CT_LOGO[ci], seed=100 + ci)
        A.cell(f"ct_end{ci}", Wc, Hc, "ctr_end", col=list(CT_COLS[ci]), seed=200 + ci)
        A.cell(f"ct_door{ci}", Wc, Hc, "ctr_door", col=list(CT_COLS[ci]), seed=300 + ci)
        A.cell(f"ct_top{ci}", Lc, Wc, "ctr_top", col=list(CT_COLS[ci]), seed=400 + ci)
    for i in range(bays):
        for j in range(rows):
            h = r.choice([1, 2, 2, 3, 3, 3, 4, 4][:max(2, maxh * 2)]); h = min(h, maxh)
            for k in range(h):
                x = (i - (bays - 1) / 2) * (Lc + 0.35) + r.uniform(-0.05, 0.05); z = (j - (rows - 1) / 2) * (Wc + 0.28)
                ci = r.randrange(len(CT_COLS))
                y0 = Hc * k; y1 = y0 + Hc - 0.02
                x0, x1, z0, z1 = x - Lc / 2, x + Lc / 2, z - Wc / 2, z + Wc / 2
                full = [(0, 0), (1, 0), (1, 1), (0, 1)]
                # 옆(±z), 끝(+x 벽, -x 문), 위
                poly(m, [(x1, y0, z1), (x0, y0, z1), (x0, y1, z1), (x1, y1, z1)], (0, 0, 1), f"ct_side{ci}", (x1, y0, z1), Lc, Hc, center=(x, (y0 + y1) / 2, z))
                poly(m, [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)], (0, 0, -1), f"ct_side{ci}", (x0, y0, z0), Lc, Hc, center=(x, (y0 + y1) / 2, z))
                poly(m, [(x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0)], (1, 0, 0), f"ct_end{ci}", (x1, y0, z0), Wc, Hc, center=(x, (y0 + y1) / 2, z))
                poly(m, [(x0, y0, z1), (x0, y0, z0), (x0, y1, z0), (x0, y1, z1)], (-1, 0, 0), f"ct_door{ci}", (x0, y0, z1), Wc, Hc, center=(x, (y0 + y1) / 2, z))
                if k == h - 1:
                    poly(m, [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], (0, 1, 0), f"ct_top{ci}", (x0, y1, z0), Lc, Wc, center=(x, (y0 + y1) / 2, z))
    return m


# ---------------------------------------------------------------- 만들기
L.A.fixed("stair_tread", 32, 64, "stair_tread")
new = [
    warehouse_long("HB_WarehouseLong"),
    warehouse_long("HB_WarehouseLongB", Lx=48, Wz=20, ze=10, zr=12.2, col=C_CREAM, roofcol=ROOF_BLUE, doors=3, annex=False,
                   sign="동진창고", num="A-5", trim="trim_green", seed=2, docks=(0, 1)),
    warehouse_saw("HB_WarehouseSaw"),
    shed_small("HB_ShedSmall"),
    shed_small("HB_ShedSmallB", Lx=16, Wz=10, ze=7.5, zr=9.2, col=C_RUST, roofcol=ROOF_RED, seed=6, num="C-4"),
    workshop("HB_Workshop"),
    port_office("HB_PortOffice"),
    silo("HB_Silo"),
    tanks("HB_TankFarm"),
    light_mast("HB_LightMast"),
    rtg("HB_RTG"),
    container_block("HB_ContainerBlockA", seed=3),
    container_block("HB_ContainerBlockB", rows=6, bays=5, seed=9),
]
ppm = A.pack()
objs = [mm.build() for mm in new]
# 그대로 두는 6종(옛 함수, HB_* 단색 재질)
objs += [G["sts_crane"]("HB_STSCrane", boom_up=False), G["sts_crane"]("HB_STSCraneUp", boom_up=True), G["lighthouse"]("HB_Lighthouse"),
         G["tower"]("HB_TowerA", F=22, seed=1, crown=True), G["tower"]("HB_TowerB", F=14, w=22, d=14, setback=False, seed=2),
         G["tower"]("HB_TowerC", F=28, w=16, d=16, seed=3)]
info = []
tot_new = 0; tot_all = 0
for o in objs:
    o.data.calc_loop_triangles()
    t = len(o.data.loop_triangles)
    tot_all += t
    if o.name in [mm.name for mm in new]: tot_new += t
    d = o.dimensions
    info.append(dict(name=o.name, tris=t, size_unity=[round(d.x, 1), round(d.z, 1), round(d.y, 1)], new=o.name in [mm.name for mm in new]))
json.dump(dict(atlas=A.dump(), ppm=ppm), open(os.path.join(HERE, "layout_kit.json"), "w", encoding="utf-8"), ensure_ascii=False)
json.dump(dict(objects=info, tris_new=tot_new, tris_all=tot_all, ppm=ppm), open(os.path.join(HERE, "kit_info.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
L.export(objs, OUT_FBX)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "harbor_kit.blend"))
print("[hb] ppm", round(ppm, 2), "tris new", tot_new, "all", tot_all)
for i in info: print("[hb]", i)
