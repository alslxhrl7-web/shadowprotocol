# -*- coding: utf-8 -*-
"""원경 키트(도시 건물 11종 + 항만 8종) — Blender 5.2 -b --factory-startup --python build_skyline.py
결과: Assets/ShadowProtocol/Art/Buildings/Skyline/SK_Skyline.fbx, ArtSource/skyline_20261215/layout_{city,sign,lamp}.json, skyline.blend
모든 좌표는 Unity 좌표(미터). 건물 앞면(현관·발코니·간판) = +Z, 크레인 붐(바다 쪽) = +X, 배 뱃머리 = +Z.
간판 글자는 모두 가상 이름(실존 회사·상표 아님)."""
import bpy, sys, os, math, json, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sk_lib as L
from sk_lib import M, box, cyl, beam, lamp, facade_box, facade_quad, SW, LAMP, SGN

PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
FBX = os.environ.get("SK_FBX") or os.path.join(PROJ, "Assets", "ShadowProtocol", "Art", "Buildings", "Skyline", "SK_Skyline.fbx")

bpy.ops.wm.read_factory_settings(use_empty=True)
for n in L.MATS: bpy.data.materials.new(n)

C = L.ATL["city"] = L.Atlas("city", 4096, 4096, 12.0)
S = L.ATL["sign"] = L.Atlas("sign", 2048, 2048, 40.0)
P = L.ATL["lamp"] = L.Atlas("lamp", 128, 128, 1.0, pad=2)

# ---------------------------------------------------------------- 견본(색)
for k, rgb, sm in [
    ("roof_gravel", (.17, .17, .17), .1), ("roof_dark", (.10, .10, .11), .15), ("concrete", (.46, .45, .43), .2),
    ("concrete_dark", (.24, .24, .24), .2), ("steel_dark", (.11, .12, .13), .35), ("steel_grey", (.40, .42, .44), .35),
    ("white_paint", (.78, .78, .75), .3), ("crane_white", (.74, .75, .74), .3), ("crane_blue", (.08, .22, .45), .3),
    ("red_paint", (.50, .08, .06), .3), ("yellow", (.72, .55, .08), .3), ("black", (.025, .025, .028), .2),
    ("hull_navy", (.05, .07, .11), .3), ("deck_green", (.14, .22, .16), .2), ("glass_dark", (.035, .045, .055), .88),
    ("louver", (.30, .31, .32), .3), ("tank_roof", (.55, .55, .53), .25), ("apt_cream", (.76, .73, .66), .15),
    ("apt_accent", (.42, .30, .24), .15), ("apt_accent2", (.22, .36, .42), .15), ("tile_brown", (.42, .33, .27), .2),
    ("hotel_stone", (.55, .50, .44), .25), ("office_grey", (.36, .38, .40), .3), ("panel_white", (.80, .80, .78), .3),
    ("motel_wall", (.30, .22, .32), .2), ("funnel_blue", (.10, .25, .55), .3), ("rubber", (.03, .03, .03), .1),
    ("green_frame", (.12, .30, .20), .3), ("rope", (.35, .30, .22), .1), ("orange", (.75, .32, .06), .3),
    ("ind_blue", (.30, .38, .46), .3), ("ind_cream", (.66, .64, .57), .3)]:
    C.swatch(k, rgb, smooth=sm)
C.swatch("glass_lit", (.6, .55, .45), emis=(1.0, .78, .5), smooth=.6)       # 작은 불 켜진 유리(크레인 조종실 등)
C.swatch("glass_cool", (.5, .55, .6), emis=(.75, .85, 1.0), smooth=.6)
for k, rgb in [("red_avi", (1, .06, .02)), ("flood", (.80, .76, .68)), ("sodium", (.62, .38, .14)), ("cool_small", (.40, .44, .48)),
               ("green", (.05, .85, .28)), ("red_side", (.85, .06, .03)), ("white_mast", (.9, .9, .85)), ("warm_small", (.36, .26, .15)),
               ("cab", (.14, .11, .07))]:
    P.swatch(k, rgb, emis=rgb)
for k, rgb in [("led_white", (1, 1, 1)), ("led_cool", (.65, .82, 1)), ("led_magenta", (1, .2, .85)), ("led_blue", (.2, .45, 1)),
               ("neon_red", (1, .08, .05)), ("led_warm", (1, .75, .45)), ("led_dim", (.25, .28, .32)), ("led_cyan", (.2, .95, 1))]:
    S.swatch(k, rgb, emis=rgb)

ALL = []


def done(m):
    ALL.append(m)
    return m


def sign(m, key, text, w, h, c, n, y0, off=0.25, mode="channel", fg=(1, 1, 1), bg=(0, 0, 0), vertical=False, back=True, sub=""):
    """간판 한 장(바깥 법선 n 쪽으로 off 만큼 띄움). back: 뒤판(어두운 상자)"""
    k = S.facade("sg_" + key, w, h, "text", text=text, fg=list(fg), bg=list(bg), mode=mode, vertical=vertical, sub=sub)
    cx, cz = c[0] + n[0] * off, c[1] + n[2] * off
    facade_quad(m, (cx, cz), n, w, y0, y0 + h, k, atl="sign")
    if back and mode == "box":
        r = L.right_of(n)
        hx, hz = r[0] * w / 2, r[2] * w / 2
        lo = (min(cx - hx, cx + hx) - abs(n[0]) * off * 0.9, y0 - 0.05, min(cz - hz, cz + hz) - abs(n[2]) * off * 0.9)
        hi = (max(cx - hx, cx + hx) - abs(n[0]) * 0.02 if n[0] <= 0 else max(cx - hx, cx + hx), y0 + h + 0.05,
              max(cz - hz, cz + hz))
        # 뒤판: 간판과 벽 사이 얇은 상자
        x0 = min(cx - hx, cx + hx); x1 = max(cx - hx, cx + hx); z0 = min(cz - hz, cz + hz); z1 = max(cz - hz, cz + hz)
        if abs(n[2]) > 0.5:
            zz = (cz - n[2] * off, cz - n[2] * 0.02)
            box(m, (x0 - .05, y0 - .05, min(zz)), (x1 + .05, y0 + h + .05, max(zz)), SW("steel_dark"))
        else:
            xx = (cx - n[0] * off, cx - n[0] * 0.02)
            box(m, (min(xx), y0 - .05, z0 - .05), (max(xx), y0 + h + .05, z1 + .05), SW("steel_dark"))
    return k


def blade(m, key, text, w, h, x, z, along, y0, fg, bg, mode="box", vertical=True):
    """벽에서 튀어나온 세로 간판(양면). along: 판 면이 보는 방향 'x' 또는 'z'"""
    t = 0.35
    if along == "z":   # 판이 ±Z 를 본다
        box(m, (x - w / 2, y0, z - t / 2), (x + w / 2, y0 + h, z + t / 2), SW("steel_dark"))
        k = S.facade("sg_" + key, w, h, "text", text=text, fg=list(fg), bg=list(bg), mode=mode, vertical=vertical, sub="")
        facade_quad(m, (x, z + t / 2 + .02), (0, 0, 1), w, y0, y0 + h, k, atl="sign")
        facade_quad(m, (x, z - t / 2 - .02), (0, 0, -1), w, y0, y0 + h, k, atl="sign")
    else:
        box(m, (x - t / 2, y0, z - w / 2), (x + t / 2, y0 + h, z + w / 2), SW("steel_dark"))
        k = S.facade("sg_" + key, w, h, "text", text=text, fg=list(fg), bg=list(bg), mode=mode, vertical=vertical, sub="")
        facade_quad(m, (x + t / 2 + .02, z), (1, 0, 0), w, y0, y0 + h, k, atl="sign")
        facade_quad(m, (x - t / 2 - .02, z), (-1, 0, 0), w, y0, y0 + h, k, atl="sign")


def parapet(m, x0, x1, z0, z1, y, h=1.1, t=0.3, spec=None):
    spec = spec or SW("concrete")
    box(m, (x0, y, z0), (x1, y + h, z0 + t), spec); box(m, (x0, y, z1 - t), (x1, y + h, z1), spec)
    box(m, (x0, y, z0 + t), (x0 + t, y + h, z1 - t), spec); box(m, (x1 - t, y, z0 + t), (x1, y + h, z1 - t), spec)


def avi(m, pts, s=0.35):
    for p in pts: lamp(m, p, s, "red_avi")


def roof_clutter(m, rnd, x0, x1, z0, z1, y, n=6):
    """옥상 실외기·환기구·작은 상자"""
    for i in range(n):
        w = rnd.uniform(1.0, 2.6); d = rnd.uniform(1.0, 2.0); h = rnd.uniform(0.8, 1.6)
        cx = rnd.uniform(x0 + w, x1 - w); cz = rnd.uniform(z0 + d, z1 - d)
        box(m, (cx - w / 2, y, cz - d / 2), (cx + w / 2, y + h, cz + d / 2), SW(rnd.choice(["steel_grey", "louver", "white_paint"])), bottom=False)


def antenna(m, x, z, y, h, light=True):
    cyl(m, (x, y, z), (x, y + h, z), 0.12, SW("steel_grey"), seg=6, caps=False)
    for k in range(1, 4):
        yy = y + h * k / 4.0
        beam(m, (x - .9, yy, z), (x + .9, yy, z), .06, SW("steel_grey"))
    if light: lamp(m, (x, y + h + .2, z), .3, "red_avi")


def water_tank(m, x, z, y, r=1.6, h=2.4):
    cyl(m, (x, y, z), (x, y + h, z), r, SW("white_paint"), seg=10)
    for dx in (-r * .7, r * .7):
        box(m, (x + dx - .1, y - .8, z - .1), (x + dx + .1, y, z + .1), SW("steel_dark"))


def plan_cross(cx, cz, ax, az, bx, bz):
    """십자형 평면 꼭짓점(위에서 봐서 반시계): 팔 A(±ax, ±az), 팔 B(±bx, ±bz), ax>bx, bz>az"""
    return [(cx + ax, cz - az), (cx + ax, cz + az), (cx + bx, cz + az), (cx + bx, cz + bz), (cx - bx, cz + bz), (cx - bx, cz + az),
            (cx - ax, cz + az), (cx - ax, cz - az), (cx - bx, cz - az), (cx - bx, cz - bz), (cx + bx, cz - bz), (cx + bx, cz - az)]


def extrude_plan(m, key, pts, y0, y1, style, narrow_style=None, narrow=6.0, **params):
    """반시계 평면 다각형을 세운다. 변마다 고유 칸. 지붕은 따로"""
    n = len(pts)
    for i in range(n):
        a = pts[i]; b = pts[(i + 1) % n]
        dx, dz = b[0] - a[0], b[1] - a[1]
        w = math.hypot(dx, dz)
        nrm = (dz / w, 0, -dx / w)
        st = narrow_style if (narrow_style and w <= narrow) else style
        k = C.facade(f"{key}_e{i}", w, y1 - y0, st, **params)
        facade_quad(m, ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), nrm, w, y0, y1, k)


def roof_rects(m, rects, y, spec=None):
    for x0, x1, z0, z1 in rects:
        m.quad([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], spec or SW("roof_gravel"), (0, 1, 0))


def fins_plan(m, pts, y0, y1, spacing, depth=.45, w=.2, spec=None, skip_short=4.0):
    """평면 변마다 세로 핀(멀리언 덮개) — 유리벽에 빛이 걸리는 세로줄"""
    spec = spec or SW("steel_grey")
    n = len(pts)
    for i in range(n):
        a = pts[i]; b = pts[(i + 1) % n]
        dx, dz = b[0] - a[0], b[1] - a[1]; L_ = math.hypot(dx, dz)
        if L_ < skip_short: continue
        ux, uz = dx / L_, dz / L_; nx, nz = uz, -ux
        k = max(1, int(round(L_ / spacing)))
        for j in range(1, k):
            t = L_ * j / k
            cx, cz = a[0] + ux * t, a[1] + uz * t
            if abs(uz) < .5:
                x0, x1 = cx - w / 2, cx + w / 2; z0, z1 = sorted((cz, cz + nz * depth))
            else:
                z0, z1 = cz - w / 2, cz + w / 2; x0, x1 = sorted((cx, cx + nx * depth))
            box(m, (x0, y0, z0), (x1, y1, z1), spec, bottom=False)


def ledges(m, x0, x1, z0, z1, ys, depth=.35, t=.18, spec=None):
    """층마다 둘레 차양턱"""
    spec = spec or SW("concrete")
    for y in ys:
        box(m, (x0 - depth, y - t, z1), (x1 + depth, y, z1 + depth), spec)
        box(m, (x0 - depth, y - t, z0 - depth), (x1 + depth, y, z0), spec)
        box(m, (x1, y - t, z0), (x1 + depth, y, z1), spec)
        box(m, (x0 - depth, y - t, z0), (x0, y, z1), spec)


def rect_pts(x0, x1, z0, z1):
    return [(x1, z0), (x1, z1), (x0, z1), (x0, z0)]


def dish(m, x, z, y, r=.6):
    cyl(m, (x, y, z), (x, y + 1.0, z), .05, SW("steel_grey"), seg=4, caps=False)
    cyl(m, (x, y + 1.0, z), (x + .25, y + 1.3, z + .25), r, SW("white_paint"), seg=8, r2=r * .3, smooth=False)


# ================================================================ 도시 건물
def glass_tower():
    m = M("SK_GlassTower"); rnd = random.Random(11)
    # 포디움(3층): 로비 + 상가
    facade_box(m, C, "gt_pod", -21, 21, -17, 17, 0, 13, "podium", roof="roof_dark", fh=3.5, gf=6.0, bw=1.5, seed=1,
               wall=[.12, .14, .17], lit=.6)
    parapet(m, -21, 21, -17, 17, 13, h=.9, spec=SW("office_grey"))
    # 타워: 모서리를 따낸 십자 평면, 26층(층고 3.9)
    pts = plan_cross(0, 0, 16, 10, 13, 13)
    extrude_plan(m, "gt_tw", pts, 13, 114.4, "curtain", fh=3.9, gf=0.0, bw=1.5, seed=2, wall=[.10, .13, .16], lit=.4, top=2.0)
    fins_plan(m, pts, 13, 116.5, 3.0, depth=.5, w=.22, spec=SW("steel_grey"))
    # 기계층 띠(60m) — 기계실 층은 어둡고 루버
    for (a, b) in zip(pts, pts[1:] + pts[:1]):
        x0, x1 = sorted((a[0], b[0])); z0, z1 = sorted((a[1], b[1]))
        box(m, (x0 - .3, 63.0, z0 - .3), (x1 + .3, 64.2, z1 + .3), SW("office_grey"))
    # 크라운: 한 단 들여 유리 + LED 띠
    pts2 = plan_cross(0, 0, 15.2, 9.2, 12.2, 12.2)
    extrude_plan(m, "gt_cr", pts2, 114.4, 121.0, "crown", fh=6.6, bw=1.5, seed=3, wall=[.08, .1, .13])
    roof_rects(m, [(-15.2, 15.2, -9.2, 9.2), (-12.2, 12.2, 9.2, 12.2), (-12.2, 12.2, -12.2, -9.2)], 121.0, SW("roof_dark"))
    roof_rects(m, [(-16, 16, -10, 10), (-13, 13, 10, 13), (-13, 13, -13, -10)], 114.4, SW("roof_dark"))
    # 크라운 윗단 LED 띠(얇은 발광 상자)
    for (a, b) in zip(pts2, pts2[1:] + pts2[:1]):
        x0, x1 = sorted((a[0], b[0])); z0, z1 = sorted((a[1], b[1]))
        box(m, (x0 - .12, 120.6, z0 - .12), (x1 + .12, 121.0, z1 + .12), SGN("led_cool"))
    # 옥상: 기계실·헬기 착륙 표시는 생략, 안테나·장애등
    box(m, (-6, 121, -5), (6, 125, 5), SW("louver"), top=SW("roof_dark"), bottom=False)
    antenna(m, 0, 0, 125, 14)
    avi(m, [(15.2, 121.4, 9.2), (-15.2, 121.4, 9.2), (15.2, 121.4, -9.2), (-15.2, 121.4, -9.2)])
    # 간판: 앞(+Z)·왼(-X)
    sign(m, "gt_front", "해령금융센터", 20, 3.2, (0, 12.2), (0, 0, 1), 116.2, off=.2, fg=(.85, .93, 1))
    sign(m, "gt_side", "해령금융센터", 14, 2.3, (-15.2, 0), (-1, 0, 0), 116.8, off=.2, fg=(.85, .93, 1))
    # 로비 캐노피 + 등
    box(m, (-8, 5.2, 17), (8, 5.6, 21), SW("steel_grey"))
    for x in (-6, -2, 2, 6): lamp(m, (x, 5.1, 19.5), .18, "warm_small")
    return done(m)


def stepped_office():
    m = M("SK_SteppedOffice"); rnd = random.Random(12)
    facade_box(m, C, "so_a", -20, 20, -15, 15, 0, 30.2, "ribbon", roof="roof_gravel", fh=3.6, gf=5.0, bw=1.6, seed=4,
               wall=[.52, .50, .46], lit=.42, ground="lobby")
    parapet(m, -20, 20, -15, 15, 30.2, spec=SW("concrete"))
    ledges(m, -20, 20, -15, 15, [5.0 + 3.6 * k for k in range(7)], depth=.4)
    roof_clutter(m, rnd, -20, -16.5, -15, 15, 30.2, 3); roof_clutter(m, rnd, 16.5, 20, -15, 15, 30.2, 3)
    facade_box(m, C, "so_b", -16, 16, -12, 12, 30.2, 59.0, "ribbon", roof="roof_gravel", fh=3.6, gf=0, bw=1.6, seed=5,
               wall=[.50, .48, .45], lit=.38)
    parapet(m, -16, 16, -12, 12, 59.0)
    ledges(m, -16, 16, -12, 12, [30.2 + 3.6 * k for k in range(1, 8)], depth=.4)
    fins_plan(m, rect_pts(-11, 11, -9, 9), 59.0, 77.0, 3.0, depth=.4)
    roof_clutter(m, rnd, -16, -11.5, -12, 12, 59.0, 3)
    facade_box(m, C, "so_c", -11, 11, -9, 9, 59.0, 77.0, "curtain", roof="roof_dark", fh=3.6, gf=0, bw=1.5, seed=6,
               wall=[.12, .15, .18], lit=.45)
    # 기계 가림벽 + 간판
    facade_box(m, C, "so_d", -8, 8, -6, 6, 77.0, 82.0, "louver", roof="roof_dark", fh=5.0)
    sign(m, "so_front", "한바다해운", 13, 2.6, (0, 6), (0, 0, 1), 78.6, off=.2, fg=(.45, .7, 1))
    sign(m, "so_side", "한바다해운", 10, 2.0, (8, 0), (1, 0, 0), 79.0, off=.2, fg=(.45, .7, 1))
    antenna(m, -5, -3, 82, 8)
    avi(m, [(11, 77.4, 9), (-11, 77.4, 9), (11, 77.4, -9), (-11, 77.4, -9)])
    box(m, (-6, 4.4, 15), (6, 4.8, 18.5), SW("steel_grey"))
    for x in (-4, 0, 4): lamp(m, (x, 4.3, 17), .16, "warm_small")
    return done(m)


def apt_slab(name, num, length, seed, accent):
    m = M(name); rnd = random.Random(seed)
    hl = length / 2; d = 6.5; top = 2.8 * 15 + 1.2
    facade_box(m, C, name.lower(), -hl, hl, -d, d, 0, top, "apt_front", roof="roof_gravel", seed=seed,
               fh=2.8, gf=2.8, uw=8.0, wall=[.76, .73, .66], accent=accent, lit=.40,
               per_face={"-z": dict(style="apt_back"), "+x": dict(style="apt_side"), "-x": dict(style="apt_side")})
    # 발코니 슬래브(층마다 가로줄) + 세대 칸막이 벽
    for f in range(1, 16):
        y = f * 2.8
        box(m, (-hl + .2, y - .18, d), (hl - .2, y, d + .55), SW("apt_cream"), bottom=True)
    nunit = int(length // 8.0)
    for i in range(nunit + 1):
        x = -hl + i * (length / nunit)
        box(m, (x - .15, 0, d), (x + .15, top - 1.2, d + .6), SW("apt_cream"))
    # 복도 쪽(뒤) 슬래브
    for f in range(1, 16):
        y = f * 2.8
        box(m, (-hl + .3, y - .2, -d - .5), (hl - .3, y, -d), SW("apt_cream"))
    parapet(m, -hl, hl, -d, d, top, h=1.0, spec=SW("apt_cream"))
    for k in range(5):
        dish(m, rnd.uniform(-hl + 3, hl - 3), rnd.uniform(-5, -4), top, r=rnd.uniform(.4, .7))
    antenna(m, hl * .3, 3.0, top, 5, light=False)
    # 실외기 받침(발코니 아래 작은 상자)
    for f in range(1, 16):
        for i in range(int(length // 8.0)):
            if rnd.random() < .35:
                x = -hl + i * 8.0 + rnd.uniform(5.2, 7.0)
                box(m, (x - .4, f * 2.8 - .95, d + .55), (x + .4, f * 2.8 - .18, d + 1.0), SW("white_paint"))
    # 옥탑: 승강기 기계실 3개 + 장식 지붕틀 + 물탱크
    for x in (-hl * .6, 0, hl * .6):
        box(m, (x - 2.6, top, -3.5), (x + 2.6, top + 4.0, 1.5), SW("apt_cream"), top=SW("apt_accent") if accent[0] > .3 else SW("apt_accent2"),
            bottom=False)
        lamp(m, (x, top + 3.4, 1.55), .12, "cool_small")
    box(m, (-hl + 1, top + 4.0, -.4), (hl - 1, top + 4.5, .4), SW("apt_accent") if accent[0] > .3 else SW("apt_accent2"))
    for x in (-hl + 1, hl - 1):
        box(m, (x - .3, top, -.4), (x + .3, top + 4.5, .4), SW("apt_cream"))
    # 박공벽 간판(단지명 + 동 번호), 양쪽
    for sx in (1, -1):
        sign(m, f"{name}_n{sx}", "푸른솔", 7.0, 2.2, (sx * hl, 0), (sx, 0, 0), top - 6.0, off=.15, fg=(1, .95, .85))
        sign(m, f"{name}_d{sx}", f"{num}", 5.0, 3.0, (sx * hl, 0), (sx, 0, 0), top - 10.0, off=.15, fg=(1, .95, .85))
    # 1층 현관 등(공동 현관 2곳)
    for x in (-hl * .5, hl * .5):
        box(m, (x - 2, 2.6, -d - 1.8), (x + 2, 2.9, -d), SW("apt_cream"))
        lamp(m, (x, 2.55, -d - 1.2), .15, "warm_small")
    return done(m)


def apt_tower():
    m = M("SK_AptTower"); rnd = random.Random(14)
    top = 3.0 + 2.8 * 28
    pts = plan_cross(0, 0, 15, 7, 7, 15)
    extrude_plan(m, "at", pts, 0, top, "apt_front", narrow_style="apt_side", narrow=8.5, seed=14, fh=2.8, gf=3.0, uw=7.0,
                 wall=[.80, .79, .76], accent=[.22, .36, .42], lit=.40)
    roof_rects(m, [(-15, 15, -7, 7), (-7, 7, 7, 15), (-7, 7, -15, -7)], top, SW("roof_gravel"))
    # 발코니 슬래브(긴 변 쪽)
    for f in range(1, 29):
        y = 3.0 + f * 2.8
        for (x0, x1, z0, z1) in [(-14.8, 14.8, 7, 7.5), (-14.8, 14.8, -7.5, -7), (7, 7.5, -14.8, 14.8), (-7.5, -7, -14.8, 14.8)]:
            box(m, (x0, y - .18, z0), (x1, y, z1), SW("white_paint"))
    # 크라운: 격자 틀 + LED
    ct = top
    for (x0, x1, z0, z1) in [(-15, 15, -7, 7), (-7, 7, -15, 15)]:
        for (a, b) in [((x0, z0), (x1, z0)), ((x1, z0), (x1, z1)), ((x1, z1), (x0, z1)), ((x0, z1), (x0, z0))]:
            beam(m, (a[0], ct + 6.0, a[1]), (b[0], ct + 6.0, b[1]), .5, SW("white_paint"))
            beam(m, (a[0], ct + 6.3, a[1]), (b[0], ct + 6.3, b[1]), .18, SGN("led_white"))
    for (x, z) in [(15, 7), (15, -7), (-15, 7), (-15, -7), (7, 15), (-7, 15), (7, -15), (-7, -15)]:
        box(m, (x - .3, ct, z - .3), (x + .3, ct + 6.2, z + .3), SW("white_paint"))
    box(m, (-4, ct, -4), (4, ct + 5, 4), SW("white_paint"), top=SW("roof_dark"), bottom=False)
    sign(m, "at_f", "해령 마리나뷰", 12, 2.0, (0, 15), (0, 0, 1), ct - 4.5, off=.2, fg=(1, 1, .95))
    sign(m, "at_s", "해령 마리나뷰", 12, 2.0, (15, 0), (1, 0, 0), ct - 4.5, off=.2, fg=(1, 1, .95))
    avi(m, [(15, ct + 6.8, 7), (-15, ct + 6.8, -7), (7, ct + 6.8, 15), (-7, ct + 6.8, -15)])
    return done(m)


def hotel():
    m = M("SK_Hotel"); rnd = random.Random(15)
    top = 6.0 + 3.1 * 18 + 1.0
    facade_box(m, C, "ht", -20, 20, -8, 8, 0, top, "hotel", roof="roof_gravel", seed=15, fh=3.1, gf=6.0, bw=4.0,
               wall=[.55, .50, .44], lit=.45, ground="lobby",
               per_face={"+x": dict(style="punched", bw=3.0, use="res", lit=.3), "-x": dict(style="punched", bw=3.0, use="res", lit=.3)})
    parapet(m, -20, 20, -8, 8, top, h=1.2, spec=SW("hotel_stone"))
    fins_plan(m, rect_pts(-20, 20, -8, 8), 6.0, top, 4.0, depth=.35, w=.5, spec=SW("hotel_stone"))
    ledges(m, -20, 20, -8, 8, [6.0], depth=.6, spec=SW("hotel_stone"))
    box(m, (-7, top, -5), (7, top + 4.0, 5), SW("louver"), top=SW("roof_dark"), bottom=False)
    # 옥상 간판틀 + 간판
    box(m, (-9, top + 4.0, 4.6), (9, top + 4.3, 5.0), SW("steel_dark"))
    sign(m, "ht_top", "바다솔 호텔", 17, 3.4, (0, 5.0), (0, 0, 1), top + 4.4, off=.1, fg=(1, .35, .25))
    # 모서리 세로 간판
    blade(m, "ht_blade", "바다솔호텔", 2.4, 16.0, 20.6, 6.5, "z", 26.0, fg=(1, .95, .9), bg=(.85, .12, .1), mode="box")
    # 차양(포르트코셰르) + 등
    box(m, (-9, 5.0, 8), (9, 5.6, 14), SW("hotel_stone"))
    for x in (-7, -3.5, 0, 3.5, 7):
        lamp(m, (x, 4.9, 11), .2, "warm_small")
    for x in (-8.6, 8.6):
        box(m, (x - .3, 0, 13.4), (x + .3, 5.0, 14.0), SW("hotel_stone"))
    avi(m, [(20, top + 1.5, 8), (-20, top + 1.5, 8), (20, top + 1.5, -8), (-20, top + 1.5, -8)])
    return done(m)


def old_shops():
    m = M("SK_OldShops"); rnd = random.Random(16)
    gf = 4.0; fh = 3.4; top = gf + 4 * fh + 0.8
    facade_box(m, C, "os", -11, 11, -8, 8, 0, top, "shops", roof="roof_gravel", seed=16, fh=fh, gf=gf, bw=2.2,
               wall=[.52, .44, .38], lit=.75,
               per_face={"-z": dict(style="punched", use="res", lit=.35, bw=2.6, wall=[.48, .44, .40]),
                         "+x": dict(style="punched", use="res", lit=.4, bw=2.6, ground="store"),
                         "-x": dict(style="punched", use="res", lit=.3, bw=2.6)})
    parapet(m, -11, 11, -8, 8, top, h=.9, spec=SW("tile_brown"))
    # 층마다 상자 간판(앞)
    sign(m, "os_1a", "늘편한마트", 10.0, 1.3, (-5.4, 8), (0, 0, 1), gf - 1.45, off=.35, mode="box", fg=(.05, .35, .15), bg=(1, .98, .9))
    sign(m, "os_1b", "해송약국", 9.4, 1.3, (5.6, 8), (0, 0, 1), gf - 1.45, off=.35, mode="box", fg=(.05, .5, .25), bg=(1, 1, 1))
    sign(m, "os_2", "포구식당", 20.0, 1.2, (0, 8), (0, 0, 1), gf + fh - 1.3, off=.35, mode="box", fg=(.85, .1, .05), bg=(1, .85, .2))
    sign(m, "os_3", "한빛수학학원", 20.0, 1.2, (0, 8), (0, 0, 1), gf + 2 * fh - 1.3, off=.35, mode="box", fg=(.1, .25, .75), bg=(.95, .97, 1))
    sign(m, "os_4", "별빛노래연습장", 20.0, 1.2, (0, 8), (0, 0, 1), gf + 3 * fh - 1.3, off=.35, mode="box", fg=(1, 1, .4), bg=(.55, .05, .55))
    sign(m, "os_5", "새소망교회", 14.0, 1.1, (0, 8), (0, 0, 1), gf + 4 * fh - 1.2, off=.35, mode="box", fg=(.7, .05, .05), bg=(1, 1, 1))
    blade(m, "os_bl", "노래연습장", 1.6, 7.5, 11.5, 7.0, "z", 7.0, fg=(1, 1, .6), bg=(.75, .05, .5), mode="box")
    blade(m, "os_bl2", "PC방", 1.5, 3.6, -11.5, 7.0, "z", 5.0, fg=(.1, .1, .2), bg=(.3, .95, 1), mode="box")
    # 옥상: 물탱크, 실외기, 붉은 네온 십자가(철골 위)
    water_tank(m, -6, -4, top + .9, 1.5, 2.2)
    roof_clutter(m, rnd, -10, 10, -7, 0, top, 5)
    cx, cz = 6.0, 2.0
    for dx in (-.8, .8):
        for dz in (-.8, .8):
            beam(m, (cx + dx, top, cz + dz), (cx + dx * .3, top + 4.0, cz + dz * .3), .12, SW("steel_dark"))
    box(m, (cx - .25, top + 3.6, cz - .15), (cx + .25, top + 9.6, cz + .15), SGN("neon_red"))
    box(m, (cx - 1.8, top + 7.2, cz - .15), (cx + 1.8, top + 7.7, cz + .15), SGN("neon_red"))
    # 가게 앞 차양
    box(m, (-10.8, 2.7, 8), (10.8, 2.9, 9.4), SW("green_frame"))
    return done(m)


def mid_office():
    m = M("SK_MidOffice"); rnd = random.Random(17)
    top = 4.5 + 3.5 * 11 + 1.0
    facade_box(m, C, "mo", -15, 15, -10, 10, 0, top, "ribbon", roof="roof_gravel", seed=17, fh=3.5, gf=4.5, bw=1.5,
               wall=[.62, .60, .55], lit=.35, ground="lobby")
    parapet(m, -15, 15, -10, 10, top, spec=SW("concrete"))
    ledges(m, -15, 15, -10, 10, [4.5 + 3.5 * k for k in range(11)], depth=.45, spec=SW("concrete"))
    fins_plan(m, rect_pts(-15, 15, -10, 10), 4.5, top, 4.5, depth=.3, w=.35, spec=SW("concrete"))
    facade_box(m, C, "mo_ph", -6, 6, -5, 5, top, top + 5.0, "louver", roof="roof_dark", fh=5.0)
    sign(m, "mo_f", "해령항만공사", 10.0, 1.8, (0, 5), (0, 0, 1), top + 2.6, off=.15, fg=(1, 1, 1))
    roof_clutter(m, rnd, -14, 14, -9, 9, top, 8)
    antenna(m, 4, -3, top + 5, 6, light=False)
    lamp(m, (4, top + 11.2, -3), .25, "red_avi")
    return done(m)


def officetel():
    m = M("SK_Officetel"); rnd = random.Random(18)
    top = 6.0 + 3.0 * 20
    facade_box(m, C, "ot", -9, 9, -8, 8, 0, top, "punched", roof="roof_dark", seed=18, fh=3.0, gf=6.0, bw=1.5, use="mix",
               wall=[.30, .33, .37], lit=.42, ground="store", win=[.75, .6])
    fins_plan(m, rect_pts(-9, 9, -8, 8), 6.0, top, 3.0, depth=.35, w=.25, spec=SW("steel_grey"))
    facade_box(m, C, "ot_cr", -8.2, 8.2, -7.2, 7.2, top, top + 4.5, "crown", fh=4.5, bw=1.5, seed=19, wall=[.08, .1, .12])
    for (x0, x1, z0, z1) in [(-8.4, 8.4, 7.2, 7.5), (-8.4, 8.4, -7.5, -7.2), (8.2, 8.5, -7.2, 7.2), (-8.5, -8.2, -7.2, 7.2)]:
        box(m, (x0, top + 4.2, z0), (x1, top + 4.5, z1), SGN("led_blue"))
    sign(m, "ot_f", "해령스카이", 9, 1.8, (0, 7.2), (0, 0, 1), top + 1.2, off=.15, fg=(.6, .85, 1))
    avi(m, [(8.2, top + 4.9, 7.2), (-8.2, top + 4.9, -7.2)])
    box(m, (-8, 3.6, 8), (8, 3.9, 10), SW("steel_grey"))
    return done(m)


def cold_store():
    m = M("SK_ColdStore"); rnd = random.Random(20)
    facade_box(m, C, "cs", -45, 45, -25, 25, 0, 26, "panel", roof="roof_gravel", seed=20, fh=26, wall=[.80, .80, .78],
               per_face={"+z": dict(ground="dock")})
    parapet(m, -45, 45, -25, 25, 26, h=.8, spec=SW("panel_white"))
    facade_box(m, C, "cs_of", 30, 45, 25, 32, 0, 13.2, "punched", roof="roof_gravel", seed=21, fh=3.3, gf=3.3, bw=1.6, use="office",
               wall=[.62, .64, .66], lit=.5, faces=("+z", "+x", "-x"))
    # 하역장 차양 + 등
    box(m, (-44, 4.6, 25), (28, 5.0, 30), SW("steel_grey"))
    for i in range(14):
        lamp(m, (-41 + i * 5.0, 4.5, 28.5), .18, "sodium")
    sign(m, "cs_f", "해령냉장", 22, 4.2, (-8, 25), (0, 0, 1), 19.5, off=.2, fg=(.15, .45, 1))
    sign(m, "cs_f2", "물류센터", 11, 2.0, (-8, 25), (0, 0, 1), 16.8, off=.2, fg=(.15, .45, 1))
    # 경사로(동쪽 끝)
    box(m, (-52, 0, -18), (-45, 1.2, 12), SW("concrete"))
    for i in range(10):
        lamp(m, (-48, 8.0, -15 + i * 3.0), .12, "sodium")
    beam(m, (-52, 0.5, -20), (-45, 13.0, -20), 1.0, SW("concrete"))
    roof_clutter(m, rnd, -40, 25, -20, 20, 26, 14)
    return done(m)


def motel():
    m = M("SK_Motel"); rnd = random.Random(22)
    top = 4.0 + 2.9 * 7 + 1.0
    facade_box(m, C, "mt", -7, 7, -6, 6, 0, top, "hotel", roof="roof_dark", seed=22, fh=2.9, gf=4.0, bw=3.4, wall=[.30, .22, .32],
               lit=.4, ground="lobby")
    # 모서리 LED 띠(분홍·파랑)
    for (x, z) in [(7, 6), (-7, 6), (7, -6), (-7, -6)]:
        box(m, (x - .12, 4, z - .12), (x + .12, top + 2.5, z + .12), SGN("led_magenta"))
    for (x0, x1, z0, z1) in [(-7.1, 7.1, 6, 6.25), (-7.1, 7.1, -6.25, -6), (7, 7.25, -6, 6), (-7.25, -7, -6, 6)]:
        box(m, (x0, top + 2.2, z0), (x1, top + 2.5, z1), SGN("led_blue"))
        box(m, (x0, 4.0, z0), (x1, 4.25, z1), SGN("led_magenta"))
    facade_box(m, C, "mt_cr", -7, 7, -6, 6, top, top + 2.2, "louver", roof="roof_dark", fh=2.2)
    blade(m, "mt_bl", "모텔은하", 2.2, 11.0, 7.6, 4.6, "z", 9.0, fg=(1, .8, 1), bg=(.25, .02, .35), mode="box")
    sign(m, "mt_top", "은하", 6, 2.6, (0, 6), (0, 0, 1), top + 2.6, off=.1, fg=(1, .45, .95))
    box(m, (-5, 3.0, 6), (5, 3.3, 9), SW("steel_dark"))
    for x in (-3, 0, 3): lamp(m, (x, 2.9, 8), .14, "warm_small")
    return done(m)


# ================================================================ 항만
def crane(boom_up):
    m = M("SK_CraneUp" if boom_up else "SK_CraneDown"); rnd = random.Random(30)
    W = SW("crane_white"); D = SW("steel_dark")
    for x in (0, -30):
        for z in (-9, 9):
            box(m, (x - .75, 1.6, z - .75), (x + .75, 44, z + .75), W)
            box(m, (x - 1.0, 0, z - 4.5), (x + 1.0, 1.6, z + 4.5), D)       # 바퀴 대차
    for z in (-9, 9):
        box(m, (-30, 13, z - .6), (0, 15, z + .6), W)
        box(m, (-30, 40.5, z - .6), (0, 43, z + .6), W)
        beam(m, (-30, 15, z), (0, 40.5, z), .3, W)
    for x in (0, -30):
        box(m, (x - .8, 41, -9), (x + .8, 44, 9), W)
        if x == -30: beam(m, (x, 15, -9), (x, 40, 9), .35, W); beam(m, (x, 15, 9), (x, 40, -9), .35, W)
    # 붐 뒤쪽(백리치)
    for z in (-3.2, 3.2):
        box(m, (-50, 44, z - .7), (0, 47.4, z + .7), W)
    for x in range(-48, 0, 8):
        beam(m, (x, 46.6, -3.2), (x, 46.6, 3.2), .4, W)
    # 붐 앞쪽(아웃리치)
    hinge = (0.0, 45.7)
    L_out = 52.0
    if boom_up:
        a = math.radians(78)
        tip = (hinge[0] + L_out * math.cos(a), hinge[1] + L_out * math.sin(a))
        for z in (-3.2, 3.2):
            beam(m, (hinge[0], hinge[1], z), (tip[0], tip[1], z), 1.4, W, h=3.0)
        for k in range(1, 6):
            t = k / 6.0
            p = (hinge[0] + (tip[0] - hinge[0]) * t, hinge[1] + (tip[1] - hinge[1]) * t)
            beam(m, (p[0], p[1], -3.2), (p[0], p[1], 3.2), .35, W)
        lamp(m, (tip[0], tip[1] + .8, 0), .45, "red_avi")
        for z in (-3.2, 3.2): lamp(m, (tip[0] - .5, tip[1] - 6, z), .3, "red_avi")
    else:
        for z in (-3.2, 3.2):
            box(m, (0, 44, z - .7), (L_out, 47.4, z + .7), W)
        for x in range(4, int(L_out), 8):
            beam(m, (x, 46.6, -3.2), (x, 46.6, 3.2), .4, W)
        lamp(m, (L_out, 48.0, 3.2), .4, "red_avi"); lamp(m, (L_out, 48.0, -3.2), .4, "red_avi")
    # A 프레임 + 지지 줄
    apex = (-9.0, 72.0)
    for z in (-3.6, 3.6):
        beam(m, (0, 47.4, z * 2.2), (apex[0], apex[1], z), 1.1, W)
        beam(m, (-30, 47.4, z * 2.2), (apex[0], apex[1], z), 1.1, W)
        beam(m, (apex[0], apex[1], z), (-50, 47.4, z * .9), .35, W)
        if boom_up:
            beam(m, (apex[0], apex[1], z), (tip[0], tip[1] - 2, z * .9), .2, D)
        else:
            beam(m, (apex[0], apex[1], z), (24, 47.4, z * .9), .2, D)
            beam(m, (apex[0], apex[1], z), (44, 47.4, z * .9), .2, D)
    box(m, (apex[0] - .8, apex[1] - .8, -3.6), (apex[0] + .8, apex[1] + .8, 3.6), W)
    lamp(m, (apex[0], apex[1] + 1.2, 0), .5, "red_avi")
    # 기계실(뒤 끝) + 도장 글씨(양옆)
    box(m, (-50, 47.4, -5), (-36, 53.4, 5), SW("crane_blue"), top=SW("white_paint"))
    k = C.fixed("paint_crane", 448, 48, "paint_text", text="해령국제터미널", fg=[.92, .92, .9], bg=[.08, .22, .45])
    facade_quad(m, (-43, 5.02), (0, 0, 1), 14, 49.0, 51.6, k)
    facade_quad(m, (-43, -5.02), (0, 0, -1), 14, 49.0, 51.6, k)
    # 승강 탑(육지 쪽 다리)
    box(m, (-32.6, 0, 9.8), (-30.8, 44, 11.6), SW("steel_grey"))
    for y in (14, 41): lamp(m, (-31.7, y, 11.7), .1, "warm_small")
    # 트롤리·조종실·스프레더
    tx = -20.0 if boom_up else 14.0
    box(m, (tx - 3, 47.4, -4.2), (tx + 3, 49.6, 4.2), W)
    box(m, (tx - 1.5, 41.0, .5), (tx + 1.5, 44.0, 3.8), SW("crane_white"), sides={"+x": SW("glass_lit"), "-z": SW("glass_lit")})
    lamp(m, (tx, 40.8, 2.2), .15, "cool_small")
    sy = 44 - 6 if boom_up else 18.0
    box(m, (tx - 1.2, sy, -6.1), (tx + 1.2, sy + 1.0, 6.1), SW("yellow"))
    for dz in (-4.5, 4.5):
        for dx in (-.8, .8):
            beam(m, (tx + dx, 44, dz * .5), (tx + dx, sy + 1.0, dz), .06, D)
    # 투광등(붐 아래, 다리 위)
    xs = [-30, 0] + ([] if boom_up else [10, 22, 36])
    for x in xs:
        for z in (-3.2, 3.2):
            box(m, (x - .6, 43.5, z - .25), (x + .6, 43.9, z + .25), LAMP("flood"))
    for x in (0, -30):
        for z in (-9, 9):
            box(m, (x - .3, 12.5, z - 1.0), (x + .3, 12.9, z + 1.0), LAMP("flood"))
    return done(m)


def ship():
    m = M("SK_Ship"); rnd = random.Random(31)
    Lh = 44.0; ydeck = 6.0; ybot = -5.0
    # 선체 단면: (z, 갑판 반폭, 바닥 반폭, 바닥 높이)
    st = [(-44.0, 7.2, 3.0, -1.6), (-41.0, 7.8, 5.0, -3.6), (-36.0, 8.0, 6.6, -4.8), (-28.0, 8.0, 7.0, -5.0), (20.0, 8.0, 7.0, -5.0),
          (28.0, 7.7, 5.6, -5.0), (34.0, 6.8, 3.6, -4.8), (39.0, 5.0, 1.6, -4.4), (42.5, 2.8, .5, -3.6), (44.5, .4, .2, -2.0)]
    hs = C.fixed("hull_s", 720, 96, "hull", text="한바다 5호", side="s", ybot=ybot, ydeck=ydeck)
    hp = C.fixed("hull_p", 720, 96, "hull", text="한바다 5호", side="p", ybot=ybot, ydeck=ydeck)
    zmin, zmax = st[0][0], st[-1][0]
    for side, key in ((1, hs), (-1, hp)):
        for i in range(len(st) - 1):
            a, b = st[i], st[i + 1]
            pa_top = (side * a[1], ydeck, a[0]); pb_top = (side * b[1], ydeck, b[0])
            pa_mid = (side * (a[1] * .55 + a[2] * .45), (a[3] + 0) * .5 - .6, a[0]); pb_mid = (side * (b[1] * .55 + b[2] * .45), (b[3]) * .5 - .6, b[0])
            pa_bot = (side * a[2], a[3], a[0]); pb_bot = (side * b[2], b[3], b[0])

            def uv(p):
                u = (p[2] - zmin) / (zmax - zmin)
                if side < 0: u = 1 - u
                return (u, (p[1] - ybot) / (ydeck - ybot))
            for q in ([pa_mid, pb_mid, pb_top, pa_top], [pa_bot, pb_bot, pb_mid, pa_mid]):
                m.add(q, [(0, 1, 2, 3)], [("city", key, [uv(p) for p in q])], center=(0, (q[0][1] + q[2][1]) / 2, (q[0][2] + q[1][2]) / 2))
            # 바닥(용골 쪽)
            m.add([pa_bot, pb_bot, (0, b[3] - .3, b[0]), (0, a[3] - .3, a[0])], [(0, 1, 2, 3)], [SW("hull_navy")], center=(0, 2.0, (a[0] + b[0]) / 2))
    # 갑판
    for i in range(len(st) - 1):
        a, b = st[i], st[i + 1]
        m.quad([(-a[1], ydeck, a[0]), (a[1], ydeck, a[0]), (b[1], ydeck, b[0]), (-b[1], ydeck, b[0])], SW("deck_green"), (0, 1, 0))
    # 갑판 난간(양현, 화물 구역 옆 통로)
    for sx in (-1, 1):
        x = sx * 7.75
        beam(m, (x, ydeck + 1.05, -40), (x, ydeck + 1.05, 30), .06, SW("white_paint"))
        beam(m, (x, ydeck + .55, -40), (x, ydeck + .55, 30), .04, SW("white_paint"))
        for z in range(-40, 31, 3):
            beam(m, (x, ydeck, z), (x, ydeck + 1.05, z), .05, SW("white_paint"))
    # 구명정(선미 거주구 양옆, 주황) + 승선 사다리(안벽 쪽)
    for sx in (-1, 1):
        box(m, (sx * 7.4 - .9, ydeck + 9.0, -40.0), (sx * 7.4 + .9, ydeck + 10.6, -33.0), SW("orange"), top=SW("white_paint"))
        beam(m, (sx * 7.0, ydeck + 11.2, -39), (sx * 7.6, ydeck + 9.8, -39), .2, SW("white_paint"))
        beam(m, (sx * 7.0, ydeck + 11.2, -34), (sx * 7.6, ydeck + 9.8, -34), .2, SW("white_paint"))
    beam(m, (-8.0, ydeck, -24), (-11.5, 2.4, -19), .5, SW("steel_grey"), h=.08)
    beam(m, (-8.0, ydeck + 1.0, -24), (-11.5, 3.4, -19), .05, SW("white_paint"))
    lamp(m, (-8.1, ydeck + 1.6, -24), .12, "warm_small")
    # 선미 판
    m.quad([(-st[0][1], ydeck, zmin), (st[0][1], ydeck, zmin), (st[0][2], st[0][3], zmin), (-st[0][2], st[0][3], zmin)], SW("hull_navy"), (0, 0, -1))
    # 선수루(앞 갑판 높임) + 난간벽
    box(m, (-5.6, ydeck, 34), (5.6, ydeck + 2.4, 41.0), SW("hull_navy"), top=SW("deck_green"))
    for sx in (-1, 1):
        beam(m, (sx * 7.6, ydeck + .6, 28), (sx * 6.6, ydeck + .6, 34), .25, SW("hull_navy"), h=1.2)
    lamp(m, (0, ydeck + 9.5, 40), .22, "white_mast")
    cyl(m, (0, ydeck + 2.4, 39), (0, ydeck + 9.3, 39), .18, SW("white_paint"), seg=6)
    # 거주구(선미): 5층 + 선교
    facade_box(m, C, "sh_acc", -7.0, 7.0, -41.0, -31.0, ydeck, ydeck + 14.0, "ship_accom", roof="white_paint", seed=31, fh=2.8,
               wall=[.84, .84, .81], lit=.5)
    facade_box(m, C, "sh_br", -8.2, 8.2, -36.0, -31.5, ydeck + 14.0, ydeck + 17.0, "bridge", roof="white_paint", seed=32, fh=3.0,
               wall=[.84, .84, .81], faces=("+z", "+x", "-x"))
    box(m, (-8.2, ydeck + 14, -41), (8.2, ydeck + 17, -36), SW("white_paint"), bottom=False)
    lamp(m, (8.4, ydeck + 15.5, -33.5), .25, "green"); lamp(m, (-8.4, ydeck + 15.5, -33.5), .25, "red_side")
    # 레이더 마스트
    cyl(m, (0, ydeck + 17, -35), (0, ydeck + 24, -35), .2, SW("white_paint"), seg=6)
    beam(m, (-2.2, ydeck + 21, -35), (2.2, ydeck + 21, -35), .2, SW("white_paint"))
    box(m, (-1.6, ydeck + 22.2, -35.3), (1.6, ydeck + 22.5, -34.7), SW("black"))
    lamp(m, (0, ydeck + 24.3, -35), .25, "white_mast")
    # 굴뚝
    box(m, (-2.2, ydeck + 14, -44.0), (2.2, ydeck + 21.5, -40.6), SW("funnel_blue"), top=SW("black"))
    box(m, (-2.25, ydeck + 19.6, -44.05), (2.25, ydeck + 20.6, -40.55), SW("white_paint"))
    # 거주구 앞 투광등(화물 쪽)
    for x in (-5, 0, 5):
        box(m, (x - .4, ydeck + 13.4, -30.95), (x + .4, ydeck + 13.8, -30.7), LAMP("flood"))
    lamp(m, (0, ydeck + 3, -44.2), .2, "white_mast")
    # 화물(컨테이너 4 베이)
    bays = [(-27.5, [4, 4, 4, 3, 3, 4]), (-13.5, [3, 4, 4, 4, 4, 3]), (0.5, [4, 4, 3, 2, 3, 4]), (14.5, [2, 3, 3, 3, 3, 2])]
    hy = ydeck + 1.2
    for bi, (zc, tiers) in enumerate(bays):
        z0, z1 = zc - 6.1, zc + 6.1
        box(m, (-7.2, ydeck, z0 - .3), (7.2, hy, z1 + .3), SW("hull_navy"), top=SW("deck_green"), bottom=False)
        # 같은 높이 열끼리 묶어 덩어리
        cols = []
        for ci, t in enumerate(tiers):
            if cols and cols[-1][2] == t: cols[-1][1] = ci
            else: cols.append([ci, ci, t])
        for c0, c1, t in cols:
            x0 = -7.32 + c0 * 2.44; x1 = -7.32 + (c1 + 1) * 2.44
            y1 = hy + t * 2.59
            v = (bi + c0) % 3
            ks = C.fixed(f"ctr_side_{t}_{v}", 98, int(t * 21), "ctr_side", tiers=t, seed=100 + bi * 7 + c0)
            ke = C.fixed(f"ctr_end_{bi}_{c0}", int((c1 - c0 + 1) * 20), int(t * 21), "ctr_end", tiers=t, cols=c1 - c0 + 1, seed=200 + bi * 7 + c0)
            kt = C.fixed(f"ctr_top_{v}", 48, 98, "ctr_top", seed=300 + v)
            spec_side = lambda n: ("city", ks, None)
            # 옆(±x)은 컨테이너 옆면, 앞뒤(±z)는 문짝, 위는 지붕
            W_ = x1 - x0
            facade_quad(m, (x1, zc), (1, 0, 0), 12.2, hy, y1, ks) if c1 == len(tiers) - 1 else None
            facade_quad(m, (x0, zc), (-1, 0, 0), 12.2, hy, y1, ks) if c0 == 0 else None
            facade_quad(m, ((x0 + x1) / 2, z1), (0, 0, 1), W_, hy, y1, ke)
            facade_quad(m, ((x0 + x1) / 2, z0), (0, 0, -1), W_, hy, y1, ke)
            m.quad([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], ("city", kt, [(0, 0), (1, 0), (1, 1), (0, 1)]), (0, 1, 0))
            # 옆 열과 높이가 다르면 드러나는 옆면
            if c1 < len(tiers) - 1 and tiers[c1 + 1] < t:
                facade_quad(m, (x1, zc), (1, 0, 0), 12.2, hy + tiers[c1 + 1] * 2.59, y1, ks)
            if c0 > 0 and tiers[c0 - 1] < t:
                facade_quad(m, (x0, zc), (-1, 0, 0), 12.2, hy + tiers[c0 - 1] * 2.59, y1, ks)
        # 고박 다리(베이 사이) + 투광등
        if bi < len(bays) - 1:
            zb = zc + 7.0
            for x in (-7.0, 0, 7.0):
                box(m, (x - .2, hy, zb - .2), (x + .2, hy + 5.4, zb + .2), SW("yellow"))
            box(m, (-7.2, hy + 5.2, zb - .4), (7.2, hy + 5.6, zb + .4), SW("yellow"))
            for x in (-5.5, 5.5):
                box(m, (x - .35, hy + 5.6, zb - .2), (x + .35, hy + 5.95, zb + .2), LAMP("flood"))
    # 계류줄(좌현 = 안벽 쪽 -X) → 안벽 위 볼라드(배 기준 높이 +2.4)
    for (zs, zq) in [(40, 54), (37, 30), (-40, -54), (-37, -28)]:
        beam(m, (-6.5, ydeck + .8, zs), (-12.5, 2.4, zq), .1, SW("rope"))
        cyl(m, (-12.5, 2.35, zq), (-12.5, 3.0, zq), .25, SW("black"), seg=6)
    # 펜더(안벽 쪽)
    for z in (-30, -10, 10, 30):
        cyl(m, (-9.2, -0.2, z - 1.5), (-9.2, -0.2, z + 1.5), .9, SW("rubber"), seg=8)
    return done(m)


def factory():
    m = M("SK_Factory"); rnd = random.Random(40)
    X = 55.0; Zb = -30.0; Zf = 30.0; H = 12.0
    facade_box(m, C, "fc", -X, X, Zb, Zf, 0, H, "industrial", roof=None, seed=40, wall=[.30, .38, .46], fh=H, doors=4,
               per_face={"+x": dict(doors=1), "-x": dict(doors=1)})
    # 톱니 지붕: 앞(+Z)을 보는 세로 유리 + 경사면, 이빨 6개
    n = 6; pitch = (Zf - Zb) / n; rise = 4.2
    for i in range(n):
        za = Zb + i * pitch; zb = za + pitch
        # 경사면(뒤 낮고 앞 높음)
        m.quad([(-X, H, za), (X, H, za), (X, H + rise, zb), (-X, H + rise, zb)], SW("roof_dark"), (0, .8, -.6))
        # 세로 유리(+Z)
        kg = C.facade(f"fc_saw{i}", 2 * X, rise, "sawglass", seed=41 + i, lit=.5)
        facade_quad(m, (0, zb), (0, 0, 1), 2 * X, H, H + rise, kg)
        # 양 끝 삼각 막음
        for sx in (-1, 1):
            m.add([(sx * X, H, za), (sx * X, H, zb), (sx * X, H + rise, zb)], [(0, 1, 2)], [SW("ind_blue")], center=(0, H + 1, (za + zb) / 2))
        # 환기구
        for x in range(-48, 49, 16):
            box(m, (x - .8, H + rise * .5, za + pitch * .45), (x + .8, H + rise * .5 + 1.4, za + pitch * .45 + 1.2), SW("steel_grey"), bottom=False)
    # 앞 사무동(3층)
    facade_box(m, C, "fc_of", 30, 52, 30, 40, 0, 11, "punched", roof="roof_gravel", seed=42, fh=3.4, gf=3.6, bw=1.8, use="office",
               wall=[.66, .64, .58], lit=.55, faces=("+z", "+x", "-x"))
    parapet(m, 30, 52, 30, 40, 11, h=.8, spec=SW("ind_cream"))
    sign(m, "fc_sign", "해령중공업", 34, 4.6, (-12, Zf), (0, 0, 1), H + rise + 0.6, off=-0.2, fg=(1, 1, 1), back=False)
    box(m, (-30, H + rise, Zf - .6), (6, H + rise + 6.0, Zf - .3), SW("steel_dark"))
    # 문 위 등(앞)
    for x in (-40, -14, 12):
        lamp(m, (x, 6.6, Zf + .3), .25, "sodium")
    # 옆 배관 랙
    for y in (5.0, 6.2):
        cyl(m, (-X - 2, y, Zb), (-X - 2, y, Zf), .35, SW("steel_grey"), seg=6, smooth=True)
    for z in range(int(Zb), int(Zf) + 1, 10):
        box(m, (-X - 3, 0, z - .2), (-X - 1, 6.8, z + .2), SW("steel_dark"))
    # 크레인 레일 끝 작은 탑
    box(m, (-X + 2, 0, Zb - 6), (-X + 8, 8, Zb), SW("concrete"), top=SW("roof_gravel"))
    return done(m)


def chimney(name, H, r0, r1, banded):
    m = M(name)
    key = C.fixed("chim_red" if banded else "chim_conc", 128, 256, "chimney", banded=banded)
    cyl(m, (0, 0, 0), (0, H, 0), r0, None, seg=16, r2=r1, uvrect=("city", key), caps=False)
    m.quad([(-r1, H, -r1), (r1, H, -r1), (r1, H, r1), (-r1, H, r1)], SW("black"), (0, 1, 0))
    for y in ([H * .5, H * .92] if H > 70 else [H * .6]):
        rr = r0 + (r1 - r0) * (y / H)
        cyl(m, (0, y - .3, 0), (0, y, 0), rr + 1.3, SW("steel_dark"), seg=12, smooth=False)
        for k in range(4):
            a = k * math.pi / 2 + .4
            lamp(m, (math.cos(a) * (rr + 1.0), y + .5, math.sin(a) * (rr + 1.0)), .35, "red_avi")
    for k in range(4):
        a = k * math.pi / 2
        lamp(m, (math.cos(a) * (r1 + .3), H + .4, math.sin(a) * (r1 + .3)), .4, "red_avi")
    box(m, (-r0 - 3, 0, -r0 - 3), (r0 + 3, 5, -r0 + 1), SW("concrete"), top=SW("roof_gravel"))
    # 사다리 줄
    beam(m, (r0 + .2, 0, 0), (r1 + .2, H, 0), .15, SW("steel_dark"))
    return done(m)


def tank_farm():
    m = M("SK_TankFarm"); rnd = random.Random(50)
    key = C.fixed("tank_side", 256, 96, "tank", seed=50)
    tanks = [(-30, -18, 13, 16), (0, -18, 13, 16), (30, -18, 13, 16), (-24, 17, 9, 13), (0, 17, 9, 13), (24, 17, 9, 13)]
    for (x, z, r, h) in tanks:
        cyl(m, (x, 0, z), (x, h, z), r, None, seg=24, uvrect=("city", key), urep=1.0, caps=False)
        # 낮은 원뿔 지붕
        seg = 16
        ring = [(x + math.cos(2 * math.pi * k / seg) * r, h, z + math.sin(2 * math.pi * k / seg) * r) for k in range(seg)]
        for k in range(seg):
            m.add([ring[k], ring[(k + 1) % seg], (x, h + r * .16, z)], [(0, 1, 2)], [SW("tank_roof")], center=(x, h - 1, z))
        # 나선 계단(띠)
        a0 = rnd.uniform(0, 2 * math.pi)
        pts = []
        for k in range(9):
            a = a0 + k * 0.16; y = h * k / 8
            pts.append((x + math.cos(a) * (r + .6), y, z + math.sin(a) * (r + .6)))
        for k in range(8):
            beam(m, pts[k], pts[k + 1], .5, SW("steel_dark"), h=.15)
            beam(m, (pts[k][0], pts[k][1] + 1.0, pts[k][2]), (pts[k + 1][0], pts[k + 1][1] + 1.0, pts[k + 1][2]), .06, SW("yellow"))
        lamp(m, (pts[-1][0], h + 1.2, pts[-1][2]), .2, "sodium")
        lamp(m, (x, h + r * .16 + .3, z), .25, "red_avi") if r > 10 else None
    # 방유벽
    for (x0, x1, z0, z1) in [(-48, 48, -36, -35), (-48, 48, 33, 34), (-48, -47, -35, 33), (47, 48, -35, 33)]:
        box(m, (x0, 0, z0), (x1, 1.4, z1), SW("concrete"), bottom=False)
    # 배관 랙
    for z in (-1.5, 1.5):
        for y in (3.0, 3.8):
            cyl(m, (-46, y, z), (46, y, z), .28, SW("steel_grey"), seg=6)
    for x in range(-44, 45, 11):
        box(m, (x - .15, 0, -2.2), (x + .15, 4.4, 2.2), SW("steel_dark"), bottom=False)
    # 조명탑 2
    for (x, z) in [(-46, 0), (46, 0)]:
        cyl(m, (x, 0, z), (x, 22, z), .35, SW("steel_grey"), seg=6)
        box(m, (x - 1.4, 22, z - .4), (x + 1.4, 22.6, z + .4), LAMP("sodium"))
    return done(m)


def lighthouse():
    m = M("SK_Lighthouse"); rnd = random.Random(60)
    box(m, (-4.5, 0, -4.5), (4.5, 1.6, 4.5), SW("concrete"), top=SW("concrete_dark"))
    for i in range(14):   # 소파 블록(테트라포드 대신 엇갈린 덩어리)
        a = i / 14 * 2 * math.pi; r = rnd.uniform(5.0, 6.5)
        x, z = math.cos(a) * r, math.sin(a) * r; s = rnd.uniform(.9, 1.4)
        box(m, (x - s, -.6, z - s), (x + s, rnd.uniform(.4, 1.3), z + s), SW("concrete_dark"))
    cyl(m, (0, 1.6, 0), (0, 15.0, 0), 1.9, SW("white_paint"), seg=14, r2=1.45)
    cyl(m, (0, 15.0, 0), (0, 15.35, 0), 2.4, SW("white_paint"), seg=14, smooth=False)
    for k in range(14):
        a = k / 14 * 2 * math.pi
        beam(m, (math.cos(a) * 2.3, 15.35, math.sin(a) * 2.3), (math.cos(a) * 2.3, 16.3, math.sin(a) * 2.3), .05, SW("steel_dark"))
    cyl(m, (0, 15.35, 0), (0, 17.3, 0), 1.1, LAMP("green"), seg=10, smooth=False)
    cyl(m, (0, 17.3, 0), (0, 18.5, 0), 1.35, SW("green_frame"), seg=10, r2=.2, smooth=False)
    box(m, (-.5, 1.6, 1.6), (.5, 3.6, 1.95), SW("green_frame"))
    lamp(m, (0, 3.9, 1.9), .12, "warm_small")
    return done(m)


# ================================================================ 만들기
glass_tower(); stepped_office()
apt_slab("SK_AptSlab", "103", 64.0, 13, [.42, .30, .24])
apt_slab("SK_AptSlabB", "105", 56.0, 113, [.22, .36, .42])
apt_tower(); hotel(); old_shops(); mid_office(); officetel(); cold_store(); motel()
crane(False); crane(True); ship(); factory()
chimney("SK_ChimneyA", 92.0, 4.4, 2.7, True); chimney("SK_ChimneyB", 62.0, 3.4, 2.3, False)
tank_farm(); lighthouse()

for a in L.ATL.values():
    ppm = a.pack()
    print(f"[sk] atlas {a.name}: {len(a.order)} items, ppm {ppm:.2f}")
    with open(os.path.join(HERE, f"layout_{a.name}.json"), "w", encoding="utf-8") as f:
        json.dump(a.dump(), f, ensure_ascii=False)

objs = []
info = {}
for m in ALL:
    ob = m.build()
    objs.append(ob)
    info[m.name] = dict(tris=int(ob["tris"]), dims=[round(x, 2) for x in ob.dimensions])
    print(f"[sk] {m.name} 삼각형 {ob['tris']} 크기 {[round(x, 1) for x in ob.dimensions]}")
with open(os.path.join(HERE, "kit_info.json"), "w", encoding="utf-8") as f:
    json.dump(info, f, ensure_ascii=False, indent=1)
os.makedirs(os.path.dirname(FBX), exist_ok=True)
L.export(objs, FBX)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "skyline.blend"))
print("[sk] done")
