# -*- coding: utf-8 -*-
"""Paints BaseColor / Normal(OpenGL) / HDRP Mask (R metal, G AO, B 0, A smoothness)
for the GHOST-7 puzzle props.

    python -I pp_textures.py [model ...]
"""
import os, sys, math
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pp_common as C
from pp_tex import *

PAINT = (172, 170, 150)        # cabinet grey-beige (RAL 7032-ish)
STEEL = (150, 152, 153)
PEN = (28, 36, 92)


def swatch(T, name, col, metal=0.0, smooth=0.4, seed=1, vary=0.06, grain=0.04, aniso=(1, 1), ppm=2000, edge_wear=None):
    R = T.region(name, ppm=ppm)
    f = R.full()
    R.paint(f, col=col, metal=metal, smooth=smooth)
    R.vary(f, seed, vary, 8, aniso, 0.08)
    R.grain(f, seed + 1, grain, 64, aniso)
    if edge_wear:
        m = R.m_rect(R.bx0, R.by0, R.bx1, R.by1)
        e = 1 - edge(m, 5 * SS)
        n = R.noise(seed + 2, 24, 4)
        R.paint(np.clip(e * (0.4 + 1.3 * n) - 0.45, 0, 1), col=edge_wear, alpha=0.8)
    return R


def screw_head(R, x, y, r, seed=0, phillips=True, ang=0.5):
    m = R.m_circle(x, y, r)
    R.shadow(m, r * 0.5, 0.45)
    R.paint(m, col=(168, 170, 172), metal=1.0, smooth=0.62)
    R.paint(m * edge(m, R.Lp(r * 0.45)), h=0.35)
    R.darken(m * (1 - edge(m, R.Lp(r * 0.25))), 0.75, ao=False)
    l = r * 0.62
    ls = [[(x - l * math.cos(ang), y - l * math.sin(ang)), (x + l * math.cos(ang), y + l * math.sin(ang))]]
    if phillips:
        ls.append([(x + l * math.sin(ang), y - l * math.cos(ang)), (x - l * math.sin(ang), y + l * math.cos(ang))])
    s = R.m_lines(ls, r * 0.22)
    R.paint(s, col=(40, 40, 42), h=-0.35, smooth=0.3)


# =============================================================================
def paint_keypad():
    T = Tex('puzzle_keypad', (44, 47, 52))
    R = T.region('FRONT')
    f = R.full()
    # powder-coated cast housing
    R.paint(f, col=(46, 49, 54), metal=0.0, smooth=0.40)
    R.vary(f, 11, 0.08, 6, smooth_amt=0.06)
    R.grain(f, 12, 0.05, 160)
    # brushed stainless face plate
    fm = R.m_rect(-.146, -.216, .146, .216, .008)
    R.shadow(fm, .004, 0.6)
    R.paint(fm, col=STEEL, metal=1.0, smooth=0.60)
    n = R.noise(13, 3, 6, aniso=(1, 60)) - 0.5
    R.col *= (1 + fm * n * 0.22)[..., None]
    R.h += fm * n * R.mm(0.06)
    R.smooth += fm * n * 0.2
    R.paint(fm * (1 - edge(fm, R.Lp(.0018))), col=(205, 207, 208), alpha=0.5)      # chamfer highlight
    R.scratches(fm, 21, 90, .05, col=(215, 216, 218), alpha=0.28, w=.00025, h=-0.04)
    ln = R.m_rect(-.140, -.210, .140, .210, .005) - R.m_rect(-.1394, -.2094, .1394, .2094, .0045)
    R.paint(np.clip(ln, 0, 1), col=(60, 62, 64), h=-0.25, alpha=0.9)
    # screen bezel + recess
    sx0, sx1, sy0, sy1 = C.KP_SCREEN
    bz = R.m_rect(sx0 - .010, sy0 - .010, sx1 + .010, sy1 + .010, .004)
    R.shadow(bz, .003, 0.45)
    R.paint(bz, col=(20, 21, 23), metal=0.0, smooth=0.55)
    R.paint(bz * edge(bz, R.Lp(.0015)), h=0.4)
    rc = R.m_rect(sx0, sy0, sx1, sy1, .002)
    R.paint(rc, col=(6, 7, 8), smooth=0.7)
    slope = R.m_rect(sx0 - .006, sy0 - .006, sx1 + .006, sy1 + .006, .008) * (1 - rc)
    R.darken(slope * (1 - edge(slope + rc, R.Lp(.006))) * 0 + slope * 0.0, 1.0)
    R.paint(slope * blur(rc, R.Lp(.004)), col=(4, 4, 5), alpha=0.8)
    R.ao *= 1 - 0.5 * rc
    # top label
    t = R.m_text(0, .2005, '출 입 통 제', F_KR, .0125)
    R.paint(t, col=(28, 29, 31), h=-0.15, smooth=0.3, metal=0.2)
    t = R.m_text(0, .1865, 'AUTHORIZED PERSONNEL ONLY', F_EN, .0058)
    R.paint(t, col=(40, 41, 44), h=-0.1, smooth=0.3, metal=0.2)
    # strip between screen and buttons: buzzer grille, brand, LEDs
    holes = []
    for j in range(-2, 3):
        for i in range(-3, 4):
            x = -.102 + i * .0052 + (j % 2) * .0026; y = .045 + j * .0045
            if (x + .102) ** 2 + (y - .045) ** 2 < .0135 ** 2:
                holes.append((x, y, .0015))
    hm = R.m_circles(holes)
    R.paint(hm, col=(10, 10, 11), h=-0.6, metal=0.0, smooth=0.2)
    R.ao *= 1 - 0.7 * hm
    t = R.m_text(-.005, .048, 'GHOST SECURE', F_EN, .0085)
    R.paint(t, col=(30, 31, 33), h=-0.12, smooth=0.35, metal=0.2)
    t = R.m_text(-.005, .0385, 'ACCESS CONTROL UNIT  K7', F_EN, .0046)
    R.paint(t, col=(60, 61, 64), smooth=0.35, metal=0.2)
    for (cx, cy), c in zip(C.KP_LEDS, ((205, 38, 30), (40, 200, 80))):
        ring_m = R.m_circle(cx, cy, .0068)
        R.paint(ring_m, col=(24, 25, 27), metal=0.0, smooth=0.5)
        lm = R.m_circle(cx, cy, .0046)
        R.paint(lm, col=c, smooth=0.85)
        R.paint(blur(R.m_circle(cx - .001, cy + .0012, .0014), 2), col=(255, 235, 225), alpha=0.7)
    t = R.m_text(.109, .0335, 'LOCK   OPEN', F_EN, .0036)
    R.paint(t, col=(50, 51, 54), metal=0.2)
    # colour button wells
    h = C.KP_BTN_HALF
    for cx, cy in C.KP_BTN:
        w = R.m_rect(cx - h - .004, cy - h - .004, cx + h + .004, cy + h + .004, .008)
        R.shadow(w, .0025, 0.4)
        R.paint(w, col=(22, 23, 25), metal=0.0, smooth=0.5)
        R.paint(w * edge(w, R.Lp(.0012)), h=0.35)
        b = R.m_rect(cx - h, cy - h, cx + h, cy + h, .005)
        R.darken(blur(b, R.Lp(.002)), 0.35)
    # key well
    kx0, kx1 = -.099 - .022 - .0055, .009 + .022 + .0055
    ky1, ky0 = -.076 + .0135 + .0055, -.184 - .0135 - .0055
    well = R.m_rect(kx0, ky0, kx1, ky1, .006)
    R.shadow(well, .002, 0.35)
    R.paint(well, col=(24, 25, 28), metal=0.0, smooth=0.35)
    R.paint(well * edge(well, R.Lp(.001)), h=-0.5)
    hx, hy = C.KP_KEY_HALF
    sub = ['', 'ABC', 'DEF', 'GHI', 'JKL', 'MNO', 'PQRS', 'TUV', 'WXYZ', '', '', '']
    rng = np.random.default_rng(5)
    for (cx, cy), lg, sb in zip(C.KP_KEYS, C.KP_KEY_LEGEND, sub):
        k = R.m_rect(cx - hx, cy - hy, cx + hx, cy + hy, .004)
        R.darken(outer(k, R.Lp(.0025)), 0.45)
        R.paint(k, col=(38, 40, 45), metal=0.0, smooth=0.38)
        e = edge(k, R.Lp(.004))
        R.paint(k * (1 - sstep(e)), h=0.25)                 # slightly dished cap
        R.paint(k * (1 - edge(k, R.Lp(.0016))), col=(70, 73, 80), alpha=0.6)
        wornc = blur(R.m_circle(cx, cy, .008), R.Lp(.004)) * rng.uniform(0.2, 1.0)
        R.smooth += k * wornc * 0.3
        R.col *= (1 + k * wornc * 0.25)[..., None]
        if sb:
            t = R.m_text(cx - .006, cy + .0005, lg, F_ENB, .017)
            t2 = R.m_text(cx + .009, cy - .0015, sb, F_EN, .0052)
            R.paint(np.clip(t + t2, 0, 1), col=(226, 229, 232), smooth=0.3)
        else:
            t = R.m_text(cx, cy + (-.002 if lg == '*' else .0005), lg, F_ENB, .019 if lg == '*' else .017)
            R.paint(t, col=(226, 229, 232), smooth=0.3)
    # card reader rails
    for x0, x1, y0, y1 in (C.KP_READER_L, C.KP_READER_R):
        m = R.m_rect(x0, y0, x1, y1, .0035)
        R.shadow(m, .003, 0.5)
        R.paint(m, col=(26, 27, 30), metal=0.0, smooth=0.48)
        R.paint(m * (1 - edge(m, R.Lp(.0028))), col=(64, 66, 72), alpha=0.55)
        R.grain(m, 31, 0.04, 200)
    g = R.m_rect(C.KP_READER_L[1], C.KP_READER_L[2], C.KP_READER_R[0], C.KP_READER_L[3])
    R.paint(g, col=(5, 5, 6), smooth=0.2); R.ao *= 1 - 0.75 * g
    x0, x1, y0, y1 = C.KP_READER_R
    cxr = (x0 + x1) / 2
    ic = R.m_rect(cxr - .006, -.105, cxr + .006, -.087, .0015) - R.m_rect(cxr - .0052, -.1042, cxr + .0052, -.0878, .001)
    st = R.m_rect(cxr - .0052, -.0915, cxr + .0052, -.0895)
    ar = R.m_poly([(cxr - .005, -.118), (cxr + .005, -.118), (cxr, -.128)]) + R.m_rect(cxr - .0018, -.118, cxr + .0018, -.110)
    R.paint(np.clip(ic + st + ar, 0, 1), col=(205, 208, 212), smooth=0.3)
    for k in range(5):                                         # swipe wear lines on the groove edge
        yy = -.18 + k * .022
        R.paint(R.m_rect(C.KP_READER_L[1] - .0016, yy, C.KP_READER_L[1], yy + .012), col=(120, 122, 126), alpha=0.35, smooth=0.7)
    # asset tag sticker
    tg = R.m_rect(.068, -.2105, .128, -.1975, .001)
    R.paint(tg, col=(222, 222, 214), metal=0.0, smooth=0.35, h=0.1)
    rng = np.random.default_rng(9)
    x = .071
    bars = []
    while x < .108:
        w = rng.choice([.0005, .0009, .0014]); bars.append((x, x + w)); x += w + rng.choice([.0006, .001])
    im = np.zeros_like(tg)
    for a, b in bars:
        im += R.m_rect(a, -.2085, b, -.2005)
    R.paint(np.clip(im, 0, 1), col=(25, 25, 25))
    R.paint(R.m_text(.118, -.204, 'GS', F_ENB, .006), col=(25, 25, 25))
    # screws: shadow pad on the plate
    for cx, cy in C.KP_SCREWS:
        m = R.m_circle(cx, cy, .0055)
        R.shadow(m, .002, 0.5); R.paint(m, col=(120, 122, 124), metal=1.0, smooth=0.6)
    # wear + grime
    grime = blur(well, R.Lp(.012)) * (1 - well) * R.noise(22, 10, 4)
    R.paint(np.clip(grime * 1.6, 0, 1) * fm, col=(70, 62, 50), alpha=0.35, smooth=0.3)
    R.weather(f, 23, wear=0.3, dirt=0.45, edge_col=(120, 122, 128))
    hm_ = R.m_rect(-.16, -.23, .16, .23, .014)
    rim = (1 - edge(hm_, R.Lp(.0045))) * (1 - fm)
    n = R.noise(24, 30, 4)
    R.paint(np.clip(rim * (0.3 + 1.5 * n) - 0.55, 0, 1), col=(160, 162, 166), metal=0.9, smooth=0.6, alpha=0.9)
    # other rects
    swatch(T, 'SIDE_HOUSING', (46, 49, 54), 0.0, 0.40, 41, grain=0.05, edge_wear=(150, 152, 156))
    swatch(T, 'KEY_SIDE', (30, 31, 35), 0.0, 0.4, 42)
    swatch(T, 'PLATE_SIDE', STEEL, 1.0, 0.6, 43, aniso=(1, 30))
    swatch(T, 'BTN_SIDE', (214, 216, 220), 0.0, 0.55, 44, vary=0.02)
    B = T.region('BTN', bounds=(-h, h, -h, h))
    f = B.full()
    B.paint(f, col=(238, 240, 242), metal=0.0, smooth=0.62)
    b = B.m_rect(-h, -h, h, h, .005)
    e = edge(b, B.Lp(.006))
    B.paint(1 - sstep(e), col=(196, 199, 204), alpha=0.8)
    B.paint(f * (1 - sstep(edge(b, B.Lp(.012)))), h=0.3)
    B.ao *= 0.8 + 0.2 * sstep(e)
    B.vary(f, 45, 0.03, 10, smooth_amt=0.08)
    S = T.region('SCREW', bounds=(-.0055, .0055, -.0055, .0055))
    S.paint(S.full(), col=(120, 122, 124), metal=1.0, smooth=0.55)
    screw_head(S, 0, 0, .0052, ang=0.6)
    T.save()


# =============================================================================
def warning_sticker(R, x0, y0, x1, y1, big, small, seed):
    w = x1 - x0; hh = y1 - y0
    m = R.m_rect(x0, y0, x1, y1, hh * 0.05)
    R.paint(m, col=(236, 190, 22), metal=0.0, smooth=0.55, h=0.12)
    brd = m - R.m_rect(x0 + hh * .05, y0 + hh * .05, x1 - hh * .05, y1 - hh * .05, hh * 0.03)
    R.paint(np.clip(brd, 0, 1), col=(22, 22, 22))
    # triangle + bolt
    s = 1 if not R.flipx else -1
    cx = x0 + hh * 0.55 if s > 0 else x1 - hh * 0.55
    cy = (y0 + y1) / 2
    r = hh * 0.36
    tri = R.m_poly([(cx - r, cy - r * 0.8), (cx + r, cy - r * 0.8), (cx, cy + r * 0.95)])
    tri_in = R.m_poly([(cx - r * .72, cy - r * 0.63), (cx + r * .72, cy - r * 0.63), (cx, cy + r * 0.62)])
    R.paint(tri, col=(22, 22, 22)); R.paint(tri_in, col=(236, 190, 22))
    b = r * 0.5
    bolt = R.m_poly([(cx + s * b * .25, cy + b * .75), (cx - s * b * .35, cy - b * .1), (cx + s * b * .02, cy - b * .1),
                     (cx - s * b * .2, cy - b * 1.0), (cx + s * b * .42, cy + b * .08), (cx + s * b * .05, cy + b * .08)])
    R.paint(bolt, col=(22, 22, 22))
    tx = cx + s * (hh * 0.55 + (w - hh * 1.1) / 2)
    R.paint(R.m_text(tx, cy + hh * 0.14, big, F_KR, hh * 0.36), col=(22, 22, 22))
    R.paint(R.m_text(tx, cy - hh * 0.24, small, F_KR, hh * 0.15), col=(22, 22, 22))
    # ageing
    n = R.noise(seed, 14, 4)
    R.paint(m * np.clip(n * 2.2 - 1.25, 0, 1), col=(150, 132, 90), alpha=0.6, smooth=0.25)
    R.col *= (1 - m * 0.12 * R.noise(seed + 1, 5, 4))[..., None]


def rust_drips(R, pts, seed, length=0.08, width=0.006):
    rng = np.random.default_rng(seed)
    for x, y in pts:
        blob = blur(R.m_circle(x, y, width * 0.8), R.Lp(width * 0.6))
        R.paint(np.clip(blob * 1.6, 0, 1), col=(96, 52, 26), alpha=0.75, smooth=0.15, metal=0.0)
        for k in range(3):
            xx = x + rng.uniform(-width, width) * 0.7; l = length * rng.uniform(0.3, 1.0)
            d = R.m_lines([[(xx, y), (xx + rng.uniform(-.002, .002), y - l)]], width * rng.uniform(0.25, 0.6))
            fade = blur(d, R.Lp(width * 0.35))
            yy = np.linspace(0, 1, R.H, dtype=np.float32)[:, None]
            y0p = R.Y(y) / R.H; y1p = R.Y(y - l) / R.H
            ramp = np.clip(1 - (yy - y0p) / max(y1p - y0p, 1e-4), 0, 1)
            R.paint(fade * ramp, col=(110, 64, 32), alpha=0.5, smooth=0.2)


def paint_breaker():
    T = Tex('puzzle_breaker', PAINT)
    R = T.region('FRONT')
    f = R.full()
    R.paint(f, col=PAINT, metal=0.0, smooth=0.42)
    R.vary(f, 101, 0.07, 5, smooth_amt=0.08)
    R.grain(f, 102, 0.06, 200)
    inner = R.m_rect(-.25, -.35, .25, .35, .003)
    # dead-front plate
    R.paint(inner, col=(186, 185, 172))
    R.vary(inner, 103, 0.05, 7)
    R.darken(inner * (1 - sstep(edge(inner, R.Lp(.03)))), 0.5)          # shadow cast by the 2 cm rim
    gap = inner - R.m_rect(-.2465, -.3465, .2465, .3465, .002)
    R.paint(np.clip(gap, 0, 1), col=(30, 30, 28), h=-0.8)
    # nameplate
    np_m = R.m_rect(-.075, .268, .215, .338, .003)
    R.shadow(np_m, .003, 0.35)
    R.paint(np_m, col=(196, 197, 196), metal=1.0, smooth=0.55, h=0.3)
    nz = R.noise(104, 3, 5, aniso=(1, 40)) - 0.5
    R.col *= (1 + np_m * nz * 0.15)[..., None]
    R.paint(R.m_text(.07, .314, '분  전  반', F_KR, .026), col=(20, 20, 22), h=-0.15, metal=0.0, smooth=0.3)
    R.paint(R.m_text(.07, .2855, '창고동 전등 · 동력  GS-B', F_KR_R, .0125), col=(30, 30, 32), metal=0.0, smooth=0.3)
    for sx in (-.067, .207):
        for sy in (.276, .330):
            screw_head(R, sx, sy, .0035, phillips=False, ang=0.3 + sx * 9)
    # lamp bezel + label
    lx, ly = C.BR_LAMP
    bz = R.m_circle(lx, ly, .022)
    R.shadow(bz, .004, 0.5)
    R.paint(bz, col=(176, 178, 180), metal=1.0, smooth=0.72)
    R.paint(R.m_circle(lx, ly, .017), col=(20, 20, 20), metal=0.0)
    lb = R.m_rect(lx - .028, ly - .041, lx + .028, ly - .028, .001)
    R.paint(lb, col=(20, 20, 22), metal=0.0, smooth=0.5, h=0.25)
    R.paint(R.m_text(lx, ly - .0352, '전 원', F_KR, .010), col=(230, 230, 225))
    # breakers: cutout shadow, ON/OFF print, label holders
    hx, hy = C.BR_SW_HALF
    rng = np.random.default_rng(7)
    for cx, cy in C.BR_SW:
        cut = R.m_rect(cx - hx - .003, cy - hy - .003, cx + hx + .003, cy + hy + .003, .004)
        R.shadow(cut, .006, 0.45)
        R.paint(cut, col=(18, 18, 18), h=-1.0, smooth=0.3)
        R.ao *= 1 - 0.6 * cut
        R.paint(R.m_text(cx - hx - .014, cy + .026, 'ON', F_ENB, .009), col=(40, 40, 40))
        R.paint(R.m_text(cx - hx - .014, cy - .026, 'OFF', F_ENB, .0075), col=(150, 30, 25))
        hold = R.m_rect(cx - .034, cy - .068, cx + .034, cy - .052, .001)
        R.shadow(hold, .002, 0.3)
        R.paint(hold, col=(60, 62, 64), metal=0.6, smooth=0.5, h=0.4)
        lab = R.m_rect(cx - .031, cy - .0655, cx + .031, cy - .0545)
        R.paint(lab, col=(228, 224, 206), metal=0.0, smooth=0.3)
        sc = scribble(rng, cx - .027, cx + .027, cy - .0635, .0065)
        R.paint(R.m_lines(sc, .0011), col=PEN, alpha=0.9)
    # vent louvres
    for k in range(6):
        y = -.245 - k * .016
        s = R.m_rect(-.215, y - .0045, -.045, y, .002)
        R.paint(s, col=(14, 14, 14), h=-1.2, smooth=0.2)
        R.ao *= 1 - 0.7 * s
        lip = R.m_rect(-.217, y - .008, -.043, y - .0045, .0015)
        R.paint(lip, h=0.7)
        R.paint(lip, col=(205, 204, 190), alpha=0.5)
    warning_sticker(R, .005, -.335, .225, -.245, '감전 위험', '충전부 접촉 금지', 110)
    for sx in (-.236, .236):
        for sy in (-.336, .336):
            screw_head(R, sx, sy, .006, phillips=True, ang=0.4 + sy * 3)
    # rim: chips, rust, scratches
    rim = f - inner
    n = R.noise(111, 26, 4)
    e = 1 - edge(R.m_rect(-.275, -.375, .275, .375, .006), R.Lp(.006))
    R.paint(np.clip(e * (0.2 + 1.6 * n) - 0.6, 0, 1) * rim, col=(118, 110, 100), metal=0.7, smooth=0.5)
    chips = np.clip(R.noise(112, 40, 3) * 3.2 - 2.1, 0, 1) * rim
    R.paint(chips, col=(104, 62, 34), smooth=0.15, h=-0.2)
    rust_drips(R, [(-.262, .27 - .035), (-.262, -.035), (-.262, -.27 - .035)], 113, 0.07, 0.006)
    R.scratches(f, 114, 60, .08, col=(210, 208, 195), alpha=0.3, w=.0006, h=-0.06)
    R.weather(f, 115, wear=0.35, dirt=0.6, edge_col=(205, 204, 192))
    yy = np.linspace(0, 1, R.H, dtype=np.float32)[:, None]
    R.paint(np.clip((yy - 0.75) * 2.2, 0, 1) * R.noise(116, 8, 4) * f, col=(70, 62, 50), alpha=0.5, smooth=0.2)

    # ---- door, inner face (seen from inside; x is flipped)
    B = (-.275, .275, -.375, .375)
    D = T.region('DOOR_IN', bounds=B, flipx=True)
    f = D.full()
    D.paint(f, col=(166, 164, 146), metal=0.0, smooth=0.4)
    D.vary(f, 121, 0.07, 5, smooth_amt=0.08); D.grain(f, 122, 0.06, 160)
    pan = D.m_rect(-.251, -.351, .251, .351, .004)
    D.darken(pan * (1 - sstep(edge(pan, D.Lp(.016)))), 0.6)
    D.paint(pan * (1 - edge(pan, D.Lp(.0015))), col=(40, 40, 36), h=-0.6)
    gk = D.m_rect(-.266, -.366, .266, .366, .005) - D.m_rect(-.259, -.359, .259, .359, .004)
    D.paint(np.clip(gk, 0, 1), col=(26, 26, 26), h=0.7, smooth=0.25)
    # circuit directory in a plastic pocket
    px0, px1, py0, py1 = -.19, .15, -.06, .30
    pk = D.m_rect(px0 - .008, py0 - .008, px1 + .008, py1 + .008, .003)
    D.shadow(pk, .004, 0.35)
    D.paint(pk, col=(196, 198, 196), metal=0.0, smooth=0.85, h=0.5)
    sh = D.m_rect(px0, py0, px1, py1)
    D.paint(sh, col=(232, 229, 214), smooth=0.8)
    hd = D.m_rect(px0, py1 - .04, px1, py1)
    D.paint(hd, col=(44, 48, 56))
    cxs = (px0 + px1) / 2
    D.paint(D.m_text(cxs, py1 - .020, '회로 명세표', F_KR, .024), col=(235, 235, 230))
    rows = 9; rh = (py1 - .04 - py0 - .01) / (rows + 1)
    xa, xb = (px1 - .05, px1 - .19) if D.flipx else (px0 + .05, px0 + .19)
    lines = []
    for k in range(rows + 2):
        y = py1 - .04 - k * rh
        lines.append([(px0 + .008, y), (px1 - .008, y)])
    ytop = py1 - .04; ybot = py1 - .04 - (rows + 1) * rh
    for x in (px0 + .008, px1 - .008, xa, xb):
        lines.append([(x, ytop), (x, ybot)])
    D.paint(D.m_lines(lines, .0012), col=(40, 40, 44))
    hdr_x = sorted([px0 + .008, px1 - .008, xa, xb], reverse=D.flipx)
    for (a, b), txt in zip(zip(hdr_x, hdr_x[1:]), ('차단기', '부하 명칭', '비 고')):
        D.paint(D.m_text((a + b) / 2, ytop - rh * 0.5, txt, F_KR, .0125), col=(30, 30, 34))
    rng = np.random.default_rng(17)
    sc = []
    for k in range(1, rows + 1):
        y = ytop - (k + 1) * rh + rh * 0.25
        for (a, b) in zip(hdr_x, hdr_x[1:]):
            lo, hi = sorted((a, b))
            if rng.random() < 0.85:
                sc += scribble(rng, lo + .006, hi - .004 - rng.uniform(0, (hi - lo) * 0.4), y, rh * 0.5)
    # scribble x is in V space; flipped regions mirror handwriting, acceptable for illegible scrawl
    D.paint(D.m_lines(sc, .0016), col=PEN, alpha=0.9)
    gl = D.noise(123, 2, 3, aniso=(3, 1))
    D.col += (pk * np.clip(gl * 2 - 1.1, 0, 1) * 0.10)[..., None]
    for cx in (px0 - .003, px1 + .003):
        for cy in (py0 - .003, py1 + .003):
            screw_head(D, cx, cy, .004, phillips=False, ang=cx * 20)
    # single-line diagram sticker
    sx0, sx1, sy0, sy1 = -.19, .15, -.30, -.11
    st = D.m_rect(sx0, sy0, sx1, sy1, .003)
    D.paint(st, col=(226, 224, 212), smooth=0.45, h=0.12)
    ls = [[(sx0 + .02, sy1 - .05), (sx1 - .02, sy1 - .05)], [((sx0 + sx1) / 2, sy1 - .012), ((sx0 + sx1) / 2, sy1 - .05)]]
    sq = np.zeros_like(st)
    for k in range(9):
        x = sx0 + .03 + k * (sx1 - sx0 - .06) / 8
        ls.append([(x, sy1 - .05), (x, sy1 - .08)]); ls.append([(x, sy1 - .105), (x, sy0 + .03)])
        ls.append([(x - .006, sy1 - .083), (x + .006, sy1 - .102)]); ls.append([(x + .006, sy1 - .083), (x - .006, sy1 - .102)])
        sq += D.m_rect(x - .007, sy0 + .014, x + .007, sy0 + .03)
    D.paint(D.m_lines(ls, .0016), col=(30, 30, 34))
    D.paint(np.clip(sq - blur(sq, 1) * 0, 0, 1), col=(30, 30, 34))
    D.paint(D.m_text((sx0 + sx1) / 2, sy0 + .0, '', F_KR, .01), col=(0, 0, 0))
    D.paint(D.m_text(sx1 - .05 if not D.flipx else sx0 + .05, sy1 - .02, '결선도', F_KR, .016), col=(30, 30, 34))
    n = D.noise(124, 10, 4)
    D.paint(st * np.clip(n * 2.4 - 1.4, 0, 1), col=(160, 140, 100), alpha=0.5)
    warning_sticker(D, -.19, -.345, -.02, -.312, '위험', '전원 차단 후 작업', 125)
    # latch scuffs
    arc = []
    for k in range(7):
        r = .03 + k * .004
        arc.append([(.235 - r * math.cos(a), r * math.sin(a)) for a in np.linspace(-1.1, 1.1, 16)])
    D.paint(D.m_lines(arc, .0012), col=(205, 204, 195), alpha=0.35, h=-0.05)
    D.scratches(f, 126, 40, .08, col=(205, 204, 192), alpha=0.28, w=.0007, h=-0.05)
    D.weather(f, 127, wear=0.35, dirt=0.55, edge_col=(205, 204, 192))

    # ---- door, outer face
    O = T.region('DOOR_OUT', bounds=B)
    f = O.full()
    O.paint(f, col=PAINT, metal=0.0, smooth=0.42)
    O.vary(f, 131, 0.08, 4, smooth_amt=0.08); O.grain(f, 132, 0.08, 120)
    warning_sticker(O, -.16, .05, .16, .20, '고압 위험', '관계자 외 조작 금지', 133)
    npm = O.m_rect(-.11, .265, .11, .325, .003)
    O.shadow(npm, .004, 0.3)
    O.paint(npm, col=(26, 27, 30), metal=0.0, smooth=0.5, h=0.3)
    O.paint(O.m_text(0, .295, '분전반  GS-B', F_KR, .030), col=(232, 232, 226))
    lt = O.m_circle(.235, 0, .02)
    O.shadow(lt, .008, 0.5)
    arc = []
    for k in range(6):
        r = .03 + k * .006
        arc.append([(.235 + r * math.cos(a), r * math.sin(a)) for a in np.linspace(1.9, 4.4, 14)])
    O.paint(O.m_lines(arc, .0018), col=(205, 204, 192), alpha=0.4, h=-0.05)
    dent = blur(O.m_circle(-.12, -.17, .03), O.Lp(.02))
    O.h -= dent * O.mm(2.0)
    n = O.noise(134, 30, 4)
    e = 1 - edge(O.m_rect(-.275, -.375, .275, .375, .006), O.Lp(.008))
    O.paint(np.clip(e * (0.2 + 1.6 * n) - 0.6, 0, 1), col=(118, 110, 100), metal=0.7, smooth=0.5)
    O.paint(np.clip(O.noise(135, 36, 3) * 3.2 - 2.2, 0, 1), col=(104, 62, 34), smooth=0.15, h=-0.2)
    rust_drips(O, [(-.2, -.30), (.1, -.33), (.21, .2)], 136, 0.06, 0.008)
    O.scratches(f, 137, 70, .12, col=(208, 206, 192), alpha=0.3, w=.001, h=-0.06)
    O.weather(f, 138, wear=0.3, dirt=0.6, edge_col=(205, 204, 192))
    yy = np.linspace(0, 1, O.H, dtype=np.float32)[:, None]
    O.paint(np.clip((yy - 0.7) * 2.0, 0, 1) * O.noise(139, 8, 4), col=(70, 62, 50), alpha=0.5, smooth=0.2)

    # ---- breaker body
    hx, hy = C.BR_SW_HALF
    S = T.region('SWITCH', bounds=(-hx, hx, -hy, hy))
    f = S.full()
    S.paint(f, col=(30, 31, 33), metal=0.0, smooth=0.45)
    S.vary(f, 141, 0.08, 8, smooth_amt=0.06); S.grain(f, 142, 0.03, 120)
    body = S.m_rect(-hx, -hy, hx, hy, .004)
    S.paint(body * (1 - edge(body, S.Lp(.003))), col=(74, 76, 80), alpha=0.6)
    bay = S.m_rect(-.015, -.020, .015, .030, .003)
    S.paint(bay, col=(46, 47, 50), h=0.5 * 0)
    S.paint(bay * (1 - edge(bay, S.Lp(.0012))), col=(10, 10, 10), h=-0.6)
    slot = S.m_rect(-.0095, -.012, .0095, .026, .002)
    S.paint(slot, col=(8, 8, 8), h=-0.8); S.ao *= 1 - 0.6 * slot
    lab = S.m_rect(-.028, .033, .028, .0415, .0008)
    S.paint(lab, col=(226, 226, 220), smooth=0.4, h=0.08)
    S.paint(S.m_text(0, .0372, 'GS  MCB  AC', F_ENB, .0062), col=(20, 20, 20))
    S.paint(S.m_text(-.025, .010, 'I', F_ENB, .012), col=(215, 215, 215))
    S.paint(S.m_text(-.025, -.010, 'O', F_ENB, .010), col=(215, 215, 215))
    win = S.m_rect(.019, .004, .029, .014, .001)
    S.paint(win, col=(200, 36, 28), smooth=0.7, h=-0.2)
    S.paint(S.m_rect(.019, .004, .029, .014, .001) - S.m_rect(.0198, .0048, .0282, .0132, .0008), col=(10, 10, 10))
    for sx in (-.02, .02):
        hole = S.m_circle(sx, -.033, .0065)
        S.paint(hole, col=(8, 8, 8), h=-1.0); S.ao *= 1 - 0.5 * hole
        screw_head(S, sx, -.033, .0048, phillips=True, ang=0.3 + sx * 30)
    seam = S.m_lines([[(-hx, -.023), (hx, -.023)]], .0008)
    S.paint(seam, col=(8, 8, 8), h=-0.4)
    S.weather(f, 143, wear=0.3, dirt=0.4, edge_col=(90, 92, 96))
    Lr = swatch(T, 'LEVER', (206, 203, 190), 0.0, 0.5, 144, vary=0.04)
    rr = Lr.m_rect(Lr.bx0, Lr.by0, Lr.bx1, Lr.by1)
    Lr.paint(1 - edge(rr, 6 * SS), col=(150, 147, 135), alpha=0.6)
    swatch(T, 'SWITCH_SIDE', (26, 27, 29), 0.0, 0.42, 145)
    swatch(T, 'CAB_SIDE', PAINT, 0.0, 0.42, 146, grain=0.06, edge_wear=(118, 110, 100))
    swatch(T, 'INNER_WALL', (128, 126, 110), 0.0, 0.38, 147)
    swatch(T, 'DOOR_EDGE', PAINT, 0.0, 0.42, 148, grain=0.06, edge_wear=(118, 110, 100))
    cd = swatch(T, 'CONDUIT', (150, 155, 160), 1.0, 0.45, 149, vary=0.14, grain=0.05)
    sp = cd.noise(150, 40, 2)
    cd.col *= (0.88 + 0.24 * (sp > 0.5))[..., None]
    swatch(T, 'HINGE', (96, 98, 102), 1.0, 0.5, 151, vary=0.12)
    lt = swatch(T, 'LATCH', (172, 174, 178), 1.0, 0.7, 152, vary=0.08, aniso=(1, 20))
    lt.scratches(lt.full(), 153, 30, .03, col=(220, 220, 222), alpha=0.4)
    T.save()


# =============================================================================
def paper_base(R, m, col, seed, yellow=0.5):
    R.paint(m, col=col, metal=0.0, smooth=0.16)
    R.vary(m, seed, 0.035, 5)
    fib = R.noise(seed + 1, 180, 2, aniso=(1, 3)) - 0.5
    R.col *= (1 + m * fib * 0.05)[..., None]
    R.h += m * fib * R.mm(0.03)
    R.h += m * (R.noise(seed + 2, 4, 3) - 0.5) * R.mm(0.5)           # gentle crumple


def paint_paper():
    T = Tex('puzzle_note_paper', (236, 230, 212))
    R = T.region('FRONT')
    f = R.full()
    paper_base(R, f, (236, 230, 212), 201)
    pm = R.m_rect(-.075, -.10, .075, .10)
    (bcx, bcy), (bw, bh) = C.BLANK['puzzle_note_paper']
    box = (bcx - bw / 2 - .004, bcy - bh / 2 - .003, bcx + bw / 2 + .004, bcy + bh / 2 + .003)
    boxm = R.m_rect(*box)
    # ruled lines + margin
    ls = [[(-.075, y), (.075, y)] for y in np.arange(.078, -.095, -.008)]
    R.paint(R.m_lines(ls, .00035) * (1 - boxm), col=(120, 160, 205), alpha=0.6)
    R.paint(R.m_lines([[(-.058, .1), (-.058, -.1)]], .0004) * (1 - boxm), col=(215, 110, 110), alpha=0.6)
    # torn pad edge at the top
    hs = R.m_circles([(-.07 + k * .0078, .0985, .0013) for k in range(19)])
    R.paint(hs, col=(150, 140, 120), alpha=0.8)
    rng = np.random.default_rng(31)
    ink = []
    ink += scribble(rng, -.05, .03, .0815, .0075)
    ink += [wobble(rng, [(-.05, .0795), (.035, .0790)], .0003, .006)]
    for y in (.0435, .0355, .0275, .0195, .0115):
        ink += scribble(rng, -.052, rng.uniform(.03, .066), y, .0062)
    for y in (-.0765, -.0845):
        ink += scribble(rng, -.052, rng.uniform(.0, .05), y, .0062)
    # hand-drawn box around the blank number area + arrow + underline
    x0, y0, x1, y1 = box
    ink += [wobble(rng, [(x0, y0), (x1 + .001, y0 + .0005), (x1, y1), (x0 - .0005, y1 - .0005), (x0, y0 - .001)], .00035, .008)]
    ink += [wobble(rng, [(x0 + .003, y0 - .0025), (x1 - .01, y0 - .003)], .0003, .008)]
    ink += arrow(rng, (.058, .010), (.047, y1 + .002), .006, .0003, .006)
    ink += [chaikin([(.03, -.090), (.04, -.083), (.046, -.092), (.05, -.082), (.058, -.091), (.066, -.086)], 3)]
    im = R.m_lines(ink, .00075)
    press = 0.75 + 0.25 * R.noise(202, 60, 2)
    R.paint(im * press, col=PEN, alpha=0.92, smooth=0.3)
    R.h -= blur(im, 1.2) * R.mm(0.04)
    # folds
    fold = R.m_lines([[(-.075, .004), (.075, .0045)], [(.001, .1), (-.0005, -.1)]], .0006)
    fb = blur(fold, R.Lp(.0012))
    R.h -= fb * R.mm(0.35)
    R.col *= (1 + 0.05 * blur(fold, R.Lp(.0006)) - 0.07 * fb)[..., None]
    # stains
    ringm = R.m_circle(-.047, -.078, .021) - R.m_circle(-.047, -.078, .0185)
    ringm = blur(np.clip(ringm, 0, 1), R.Lp(.0007)) * (0.3 + 0.9 * R.noise(203, 9, 3))
    R.paint(np.clip(ringm, 0, 1), col=(150, 105, 60), alpha=0.5)
    R.paint(blur(R.m_circle(-.047, -.078, .019), R.Lp(.002)), col=(190, 160, 110), alpha=0.12)
    sm = blur(R.m_circle(.055, -.07, .012), R.Lp(.008)) * R.noise(204, 12, 3)
    R.paint(sm, col=(90, 90, 95), alpha=0.35)
    e = 1 - sstep(edge(pm, R.Lp(.012)))
    R.col *= (1 - e[..., None] * np.array([0.05, 0.08, 0.16], np.float32))
    R.paint((1 - edge(pm, R.Lp(.0008))) * pm, col=(190, 180, 155), alpha=0.5)
    # curl shading (lower-right corner lifts toward the light)
    X, Y = np.meshgrid(np.arange(R.W, dtype=np.float32), np.arange(R.H, dtype=np.float32))
    d = np.clip(((X - R.X(0)) / R.Lp(.075)) * 0.55 + ((Y - R.Y(0)) / R.Lp(.10)) * 0.55 - 0.62, 0, 1)
    R.ao *= 1 - 0.0 * d
    # tape (yellowed, opaque approximation of clear tape)
    a = math.radians(-3); ca, sa = math.cos(a), math.sin(a)
    def tp(x, y): return (.004 + x * ca - y * sa, .1035 + x * sa + y * ca)
    teeth = []
    for k in range(8):
        teeth.append((-.03 - (.0012 if k % 2 else 0), -.0095 + k * (.0163 / 7)))
    poly = [tp(*p) for p in teeth] + [tp(.03 + (.0012 if k % 2 else 0), .0068 - k * (.0163 / 7)) for k in range(8)]
    tm = R.m_poly(poly)
    R.shadow(tm * pm, .0012, 0.12)
    R.paint(tm, col=(214, 196, 142), alpha=0.62, smooth=0.78, h=0.12)
    wr = R.noise(205, 30, 2, aniso=(4, 1)) - 0.5
    R.col *= (1 + tm * wr * 0.10)[..., None]
    R.h += tm * wr * R.mm(0.08)
    R.paint(tm * (1 - edge(tm, R.Lp(.0006))), col=(170, 150, 100), alpha=0.35)
    above = R.m_rect(-.08, .1, .08, .12) * tm
    R.paint(above, col=(206, 190, 140), alpha=0.5)
    b = T.region('BACK', ppm=4500)
    paper_base(b, b.full(), (226, 220, 202), 206)
    t = T.region('TAG', ppm=2800)
    ff = t.full()
    t.paint(ff, col=(250, 250, 250), metal=0.0, smooth=0.25)
    st = t.noise(207, 3, 5, aniso=(1, 24))
    t.col *= (0.86 + 0.14 * st)[..., None]
    T.save()


# =============================================================================
def paint_clipboard():
    T = Tex('puzzle_note_clipboard', (112, 78, 48))
    R = T.region('FRONT')
    f = R.full()
    BOARD = (116, 80, 48)
    R.paint(f, col=BOARD, metal=0.0, smooth=0.38)
    R.vary(f, 301, 0.12, 6, smooth_amt=0.1)
    sp = R.noise(302, 220, 2)
    R.col *= (0.9 + 0.2 * sp)[..., None]
    R.grain(f, 303, 0.05, 200)
    bm = R.m_rect(-.115, -.16, .115, .16, .012)
    e = 1 - edge(bm, R.Lp(.005))
    n = R.noise(304, 30, 4)
    R.paint(np.clip(e * (0.3 + 1.4 * n) - 0.5, 0, 1), col=(170, 134, 96), smooth=0.25)
    R.scratches(f, 305, 50, .06, col=(160, 122, 84), alpha=0.4, w=.0004, h=-0.05)
    # paper sheet
    x0, x1, y0, y1 = -.10, .10, -.15, .115
    sh = R.m_rect(x0, y0, x1, y1)
    R.shadow(R.m_rect(x0 - .002, y0 - .003, x1 + .003, y1), .003, 0.4)
    paper_base(R, sh, (236, 236, 228), 306)
    INK = (36, 36, 42)
    R.paint(R.m_text(0, .092, '야간 순찰 점검표', F_KR, .0125) * sh, col=INK)
    R.paint(R.m_text(-.088, .0565, '점검자', F_KR_R, .0075, 'lm') * sh, col=INK)
    R.paint(R.m_text(.012, .0565, '근무조', F_KR_R, .0075, 'lm') * sh, col=INK)
    ls = [[(-.062, .053), (.0, .053)], [(.038, .053), (.088, .053)]]
    # table 1
    cols = (-.09, -.035, .03, .09)
    def table(yt, rows, rh):
        out = []
        for k in range(rows + 1):
            out.append([(cols[0], yt - k * rh), (cols[-1], yt - k * rh)])
        for x in cols:
            out.append([(x, yt), (x, yt - rows * rh)])
        return out
    rh = .0105
    ls += table(.047, 3, rh)
    ls += table(-.074, 5, rh)
    (bcx, bcy), (bw, bh) = C.BLANK['puzzle_note_clipboard']
    bx0, bx1, by0, by1 = -.09, .09, bcy - bh / 2 - .003, bcy + bh / 2 + .009
    ls += [[(bx0, by0), (bx1, by0), (bx1, by1), (bx0, by1), (bx0, by0)]]
    R.paint(R.m_lines(ls, .0005) * sh, col=INK)
    hdr = R.m_rect(cols[0], .047 - rh, cols[-1], .047) * sh
    R.paint(hdr, col=(206, 208, 206))
    R.paint(R.m_lines(table(.047, 1, rh), .0005) * sh, col=INK)
    for (a, b), t in zip(zip(cols, cols[1:]), ('구 역', '이상 유무', '서 명')):
        R.paint(R.m_text((a + b) / 2, .047 - rh / 2, t, F_KR, .0068) * sh, col=INK)
    names = ['하역장', '사무동', '', '서버실', '경비실', '배전반', '환기 덕트']
    ys = [.047 - rh * 1.5, .047 - rh * 2.5, None, -.074 - rh * .5, -.074 - rh * 1.5, -.074 - rh * 2.5, -.074 - rh * 3.5]
    rng = np.random.default_rng(41)
    pen = []
    for nm, y in zip(names, ys):
        if y is None: continue
        R.paint(R.m_text((cols[0] + cols[1]) / 2, y, nm, F_KR_R, .0066) * sh, col=INK)
        cx = (cols[1] + cols[2]) / 2 + rng.uniform(-.008, .008)
        if rng.random() < 0.8:
            pen.append(chaikin([(cx - .004, y), (cx - .001, y - .003), (cx + .006, y + .0045)], 2))
        else:
            pen.append([(cx - .003, y - .003), (cx + .003, y + .003)]); pen.append([(cx - .003, y + .003), (cx + .003, y - .003)])
        pen += scribble(rng, cols[2] + .006, cols[3] - rng.uniform(.006, .02), y - .0035, .0075)
    pen += scribble(rng, -.060, -.012, .0540, .007)
    pen += scribble(rng, .040, .07, .0540, .007)
    R.paint(R.m_text(bx0 + .004, by1 - .006, '특이 사항', F_KR, .0066, 'lm') * sh, col=INK)
    R.paint(R.m_text(.035, -.139, '확인', F_KR_R, .007, 'lm') * sh, col=INK)
    R.paint(R.m_lines([[(.05, -.142), (.09, -.142)]], .0005) * sh, col=INK)
    pen += [chaikin([(.052, -.140), (.058, -.132), (.062, -.141), (.068, -.130), (.074, -.140), (.086, -.135)], 3)]
    pm = R.m_lines(pen, .0008) * sh
    R.paint(pm * (0.75 + 0.25 * R.noise(307, 60, 2)), col=PEN, alpha=0.92)
    R.h -= blur(pm, 1.2) * R.mm(0.04)
    st = blur(np.clip(R.m_circle(.06, -.10, .02) - R.m_circle(.06, -.10, .0178), 0, 1), R.Lp(.0006)) * (0.3 + R.noise(308, 9, 3)) * sh
    R.paint(np.clip(st, 0, 1), col=(150, 105, 60), alpha=0.4)
    e = (1 - sstep(edge(sh, R.Lp(.01)))) * sh
    R.col *= (1 - e[..., None] * np.array([0.03, 0.05, 0.10], np.float32))
    # clip (front projection of clamp + base plate)
    cl = R.m_rect(-.052, .1035, .052, .170, .002)
    R.shadow(cl, .004, 0.45)
    R.h *= (1 - cl)
    R.paint(cl, col=(186, 189, 194), metal=1.0, smooth=0.58)
    yy = np.zeros_like(cl)
    for yc, wv, amt in ((.106, .004, 0.25), (.128, .012, -0.18), (.150, .006, 0.22), (.164, .006, -0.15)):
        band = blur(R.m_rect(-.06, yc - wv / 2, .06, yc + wv / 2), R.Lp(wv * 0.5))
        yy += band * amt
    R.col *= (1 + cl * yy)[..., None]
    nz = R.noise(309, 3, 5, aniso=(40, 1)) - 0.5
    R.col *= (1 + cl * nz * 0.12)[..., None]
    for x in (-.03, .03):
        rib = R.m_lines([[(x, .112), (x, .160)]], .003)
        R.paint(blur(rib, R.Lp(.001)) * cl, h=0.5)
        R.col *= (1 + 0.15 * blur(rib, R.Lp(.001)) * cl)[..., None]
    hole = R.m_circle(0, .160, .0055)
    R.paint(hole * cl, col=(60, 44, 30), metal=0.0, smooth=0.2, h=-0.8)
    R.paint((R.m_circle(0, .160, .0068) - hole) * cl, col=(210, 212, 216), alpha=0.6)
    R.scratches(cl, 310, 40, .02, col=(225, 226, 230), alpha=0.35, w=.0003)
    R.weather(f * (1 - sh), 311, wear=0.2, dirt=0.4, edge_col=(170, 134, 96))
    # back of the board
    B = T.region('BACK', bounds=(-.115, .115, -.16, .16), flipx=True)
    f = B.full()
    B.paint(f, col=(98, 68, 42), metal=0.0, smooth=0.2)
    B.vary(f, 321, 0.14, 5)
    X, Y = np.meshgrid(np.arange(B.W, dtype=np.float32), np.arange(B.H, dtype=np.float32))
    p = B.Lp(.0022)
    mesh = (np.sin((X + Y) * math.pi / p) * np.sin((X - Y) * math.pi / p))
    B.h += mesh * B.mm(0.12)
    B.col *= (1 + 0.06 * mesh)[..., None]
    lb = B.m_rect(-.04, -.13, .05, -.09, .002)
    B.paint(lb, col=(220, 216, 200), smooth=0.3, h=0.1)
    rng = np.random.default_rng(43)
    B.paint(B.m_lines(scribble(rng, -.045, .03, -.108, .008) + scribble(rng, -.045, .0, -.122, .008), .0014), col=(30, 30, 34), alpha=0.9)
    B.scratches(f, 322, 40, .08, col=(140, 104, 70), alpha=0.4, w=.0008)
    swatch(T, 'BOARD_EDGE', (92, 62, 38), 0.0, 0.25, 323, vary=0.12)
    u = T.region('PAPER_UNDER', ppm=1000)
    paper_base(u, u.full(), (226, 226, 216), 324)
    m = u.m_rect(u.bx0, u.by0, u.bx1, u.by1)
    u.darken(1 - edge(m, 10 * SS), 0.88, ao=False)
    c = swatch(T, 'CLIP', (170, 173, 178), 1.0, 0.7, 325, vary=0.08, aniso=(30, 1))
    c.scratches(c.full(), 326, 30, .03, col=(225, 226, 230), alpha=0.35)
    t = T.region('TAG', ppm=2000)
    t.paint(t.full(), col=(250, 250, 250), metal=0.0, smooth=0.25)
    t.col *= (0.86 + 0.14 * t.noise(327, 3, 5, aniso=(1, 24)))[..., None]
    T.save()


# =============================================================================
def paint_whiteboard():
    T = Tex('puzzle_whiteboard', (236, 238, 238))
    R = T.region('FRONT')
    f = R.full()
    R.paint(f, col=(238, 240, 240), metal=0.0, smooth=0.88)
    bm = R.m_rect(-.582, -.382, .582, .382)
    # ghosting / wipe residue
    g1 = R.noise(401, 3, 5, aniso=(1, 3))
    g2 = R.noise(402, 5, 4, aniso=(3, 1))
    res = np.clip(g1 * 1.6 - 0.75, 0, 1) * 0.6 + np.clip(g2 * 1.8 - 0.95, 0, 1) * 0.5
    R.col *= (1 - bm[..., None] * res[..., None] * np.array([0.10, 0.085, 0.07], np.float32))
    R.smooth -= bm * res * 0.25
    rng = np.random.default_rng(51)
    wipes = []
    for _ in range(9):
        cx = rng.uniform(-.5, .5); cy = rng.uniform(-.3, .3); r = rng.uniform(.15, .4); a0 = rng.uniform(0, 6.28)
        wipes.append([(cx + r * math.cos(a0 + t), cy + r * 0.6 * math.sin(a0 + t)) for t in np.linspace(0, 2.2, 14)])
    wm = blur(R.m_lines(wipes, .07), R.Lp(.012)) * (0.4 + 0.6 * R.noise(403, 40, 2, aniso=(1, 6)))
    R.col *= (1 - bm[..., None] * wm[..., None] * np.array([0.05, 0.045, 0.035], np.float32))
    R.smooth -= bm * wm * 0.12
    eg = (1 - sstep(edge(bm, R.Lp(.035)))) * bm * (0.5 + R.noise(404, 20, 3))
    R.col *= (1 - np.clip(eg, 0, 1)[..., None] * np.array([0.16, 0.14, 0.11], np.float32))
    R.smooth -= np.clip(eg, 0, 1) * 0.3

    BLACK, BLUE, RED, GREEN = (26, 26, 30), (24, 52, 150), (196, 34, 30), (22, 120, 62)
    W = .0032

    def ink(lines, col, alpha=0.93, w=W, seed=0):
        m = R.m_lines(lines, w) * bm
        dry = 0.72 + 0.28 * R.noise(410 + seed, 90, 2, aniso=(3, 1))
        R.paint(m * dry, col=col, alpha=alpha, smooth=0.45)
        return m

    def ghost(lines, col, seed):
        m = blur(R.m_lines(lines, W * 1.3), R.Lp(.004)) * bm
        m = m * np.clip(R.noise(430 + seed, 14, 3) * 1.8 - 0.4, 0, 1)
        R.paint(m, col=col, alpha=0.22, smooth=0.6)

    def wl(pts, amp=.0012):
        return wobble(rng, pts, amp, .03)

    # old half-erased writing
    old = []
    for y in (-.20, -.26, -.32):
        old += scribble(rng, -.16, .18, y, .035)
    ghost(old, BLUE, 1)
    old = []
    for y in (.20, .13):
        old += scribble(rng, .22, .52, y - .42, .04)
    ghost(old, RED, 2)
    # ---- left: duty roster grid
    gx0, gx1, gy0, gy1 = -.555, -.215, -.27, .21
    ncol, nrow = 5, 5
    grid = [wl([(gx0, gy0), (gx1, gy0 + .004), (gx1 + .003, gy1), (gx0 - .002, gy1 - .003), (gx0, gy0)])]
    for k in range(1, ncol):
        x = gx0 + (gx1 - gx0) * k / ncol
        grid.append(wl([(x + rng.normal(0, .003), gy1), (x + rng.normal(0, .003), gy0)]))
    for k in range(1, nrow):
        y = gy0 + (gy1 - gy0) * k / nrow
        grid.append(wl([(gx0, y + rng.normal(0, .003)), (gx1, y + rng.normal(0, .003))]))
    ink(grid, BLACK, seed=1)
    cw = (gx1 - gx0) / ncol; ch = (gy1 - gy0) / nrow
    hdr = []; marks_b = []; marks_r = []; names = []
    for c in range(ncol):
        cx = gx0 + cw * (c + .5)
        hdr += scribble(rng, cx - cw * .32, cx + cw * .34, gy1 - ch * .66, .028)
        for r in range(1, nrow):
            cy = gy1 - ch * (r + .5)
            if c == 0:
                names += scribble(rng, cx - cw * .38, cx + cw * .38, cy - .012, .024)
                continue
            q = rng.random()
            if q < 0.45:
                marks_b.append([(cx + .017 * math.cos(a) + rng.normal(0, .0008), cy + .02 * math.sin(a)) for a in np.linspace(0.3, 6.8, 18)])
            elif q < 0.65:
                marks_r.append(wl([(cx - .015, cy - .018), (cx + .016, cy + .018)], .0008)); marks_r.append(wl([(cx - .015, cy + .018), (cx + .016, cy - .018)], .0008))
            elif q < 0.8:
                marks_b.append(wl([(cx - .018, cy - .014), (cx, cy + .02), (cx + .018, cy - .014), (cx - .018, cy - .014)], .0008))
    ink(hdr, BLUE, seed=2); ink(names, BLACK, seed=3); ink(marks_b, BLUE, seed=4); ink(marks_r, RED, seed=5)
    t = scribble(rng, -.53, -.30, .262, .045)
    ink(t, BLACK, seed=6)
    ink([wl([(-.54, .252), (-.28, .256)]), wl([(-.535, .243), (-.30, .246)])], RED, seed=7)
    # ---- right: floor-plan sketch with a route
    ox, oy = .23, -.05
    rooms = [wl([(ox, oy), (ox + .31, oy + .003), (ox + .312, oy + .24), (ox - .002, oy + .238), (ox, oy)]),
             wl([(ox + .12, oy), (ox + .122, oy + .10), (ox + .20, oy + .10)]),
             wl([(ox + .20, oy + .24), (ox + .20, oy + .15)]),
             wl([(ox, oy + .14), (ox + .07, oy + .14)]),
             wl([(ox + .245, oy + .10), (ox + .31, oy + .10)])]
    ink(rooms, BLACK, seed=8)
    route = [(ox + .035, oy + .035), (ox + .09, oy + .06), (ox + .10, oy + .13), (ox + .16, oy + .17), (ox + .255, oy + .165)]
    rp = chaikin(route, 3); dash = [rp[i:i + 3] for i in range(0, len(rp) - 3, 5)]
    ink(dash, RED, seed=9)
    ink(arrow(rng, rp[-4], (ox + .262, oy + .165), .02, .0005, .02)[1:], RED, seed=10)
    xm = (ox + .275, oy + .195)
    ink([wl([(xm[0] - .016, xm[1] - .016), (xm[0] + .016, xm[1] + .016)], .0006), wl([(xm[0] - .016, xm[1] + .016), (xm[0] + .016, xm[1] - .016)], .0006)], RED, seed=11)
    ink([[(ox + .035 + .012 * math.cos(a), oy + .035 + .012 * math.sin(a)) for a in np.linspace(0, 6.6, 16)]], BLUE, seed=12)
    lab = scribble(rng, ox + .02, ox + .10, oy + .19, .024) + scribble(rng, ox + .14, ox + .19, oy + .03, .022) + scribble(rng, ox + .215, ox + .30, oy + .035, .022)
    ink(lab, BLUE, seed=13)
    ink(scribble(rng, ox + .02, ox + .25, oy + .265, .04), BLACK, seed=14)
    lst = []
    for k, y in enumerate((-.13, -.185, -.24)):
        lst.append(wl([(ox + .005, y + .012), (ox + .022, y + .012)], .0005))
        lst += scribble(rng, ox + .04, ox + rng.uniform(.2, .3), y, .03)
    ink(lst, GREEN, seed=15)
    ink([wl([(ox + .035, -.262), (ox + .21, -.258)])], GREEN, seed=16)
    # ---- centre: brackets around the blank number area, heading, arrow
    (bcx, bcy), (bw, bh) = C.BLANK['puzzle_whiteboard']
    x0, x1, y0, y1 = bcx - bw / 2 - .02, bcx + bw / 2 + .02, bcy - bh / 2 - .015, bcy + bh / 2 + .015
    L_ = .045
    br = [wl([(x0, y1 - L_), (x0, y1), (x0 + L_, y1)], .0008), wl([(x1 - L_, y1), (x1, y1), (x1, y1 - L_)], .0008),
          wl([(x0, y0 + L_), (x0, y0), (x0 + L_, y0)], .0008), wl([(x1 - L_, y0), (x1, y0), (x1, y0 + L_)], .0008)]
    ink(br, RED, w=.0042, seed=17)
    ink(scribble(rng, -.15, .12, .165, .042), BLACK, seed=18)
    ink([wl([(-.155, .152), (.13, .156)])], BLACK, seed=19)
    ink(arrow(rng, (-.19, .19), (x0 + .01, y1 + .012), .022, .001, .03), RED, seed=20)
    ink([wl([(.150, .215), (.146, .165)], .0005), [(.1445, .148), (.1455, .1475)], wl([(.165, .215), (.161, .165)], .0005), [(.1595, .148), (.1605, .1475)]], RED, w=.0042, seed=21)
    # partial erase swipes through some of the ink
    sw = blur(R.m_lines([[(-.50, -.16), (-.42, -.20), (-.33, -.17)], [(.42, -.20), (.52, -.24)]], .05), R.Lp(.012)) * bm
    R.paint(sw, col=(226, 228, 230), alpha=0.8, smooth=0.75)
    # frame
    fr = f - R.m_rect(-.585, -.385, .585, .385)
    R.paint(fr, col=(174, 177, 181), metal=1.0, smooth=0.62)
    nz = R.noise(440, 3, 5, aniso=(1, 50)) - 0.5
    R.col *= (1 + fr * nz * 0.16)[..., None]
    R.h += fr * nz * R.mm(0.05)
    R.darken(outer(fr, R.Lp(.006)) * bm, 0.72)
    grv = (R.m_rect(-.5915, -.3915, .5915, .3915) - R.m_rect(-.5905, -.3905, .5905, .3905))
    R.paint(np.clip(grv, 0, 1), col=(110, 112, 116), h=-0.2)
    for sx in (-1, 1):
        for sy in (-1, 1):
            xa, xb = sorted((sx * .601, sx * .560)); ya, yb = sorted((sy * .401, sy * .360))
            cm = R.m_rect(xa, ya, xb, yb, .008)
            R.shadow(cm, .004, 0.4)
            R.paint(cm, col=(56, 58, 63), metal=0.0, smooth=0.42)
            R.paint(cm * (1 - edge(cm, R.Lp(.0028))), col=(104, 107, 114), alpha=0.6)
            R.grain(cm, 441, 0.05, 300)
    R.scratches(fr, 442, 60, .08, col=(215, 216, 220), alpha=0.3, w=.0006)
    # marker dust smudge above the tray
    sm = blur(R.m_rect(-.28, -.382, .28, -.345), R.Lp(.02)) * R.noise(443, 16, 3) * bm
    R.paint(np.clip(sm, 0, 1), col=(120, 122, 130), alpha=0.25, smooth=0.5)
    # ---- other rects
    swatch(T, 'FRAME_SIDE', (174, 177, 181), 1.0, 0.6, 451, aniso=(40, 1), ppm=1000)
    tr = swatch(T, 'TRAY', (170, 173, 177), 1.0, 0.58, 452, aniso=(40, 1), ppm=1300)
    spk = np.clip(tr.noise(453, 60, 2) * 4 - 2.9, 0, 1)
    tr.paint(spk, col=(40, 40, 60), metal=0.0, smooth=0.3, alpha=0.7)
    for name, capc, seed in (('MARKER_A', (22, 22, 24), 461), ('MARKER_B', (190, 30, 28), 462)):
        M = T.region(name, bounds=(0, .132, 0, .02))
        ff = M.full()
        M.paint(ff, col=(232, 232, 228), metal=0.0, smooth=0.6)
        M.paint(M.m_rect(.012, -.01, .08, .03), col=capc)
        M.paint(M.m_rect(.02, .004, .072, .016), col=(236, 236, 232))
        M.paint(M.m_text(.046, .010, 'BOARD MARKER', F_ENB, .0075), col=capc)
        M.paint(M.m_rect(.090, -.01, .14, .03), col=capc, smooth=0.5)
        M.paint(M.m_rect(-.01, -.01, .004, .03), col=capc)
        rib = np.zeros_like(ff)
        for k in range(12):
            rib += M.m_rect(.096 + k * .0026, -.01, .0968 + k * .0026, .03)
        M.paint(np.clip(rib, 0, 1), h=-0.3)
        M.col *= (1 - 0.25 * np.clip(rib, 0, 1))[..., None]
        M.vary(ff, seed, 0.05, 8)
    e = swatch(T, 'ERASER_TOP', (46, 78, 132), 0.0, 0.45, 471, ppm=3200)
    lb = e.m_rect(e.w * .2, e.hgt * .25, e.w * .8, e.hgt * .75, .002)
    e.paint(lb, col=(226, 226, 220), h=0.1)
    e.paint(e.m_text(e.w * .5, e.hgt * .5, 'ERASER', F_ENB, e.hgt * .28), col=(46, 78, 132))
    s = swatch(T, 'ERASER_SIDE', (46, 78, 132), 0.0, 0.4, 472, ppm=3200)
    felt = s.m_rect(s.bx0, s.by0, s.bx1, s.hgt * 0.45)
    s.paint(felt, col=(52, 52, 56), smooth=0.05)
    s.grain(felt, 473, 0.2, 200)
    s.paint(felt * np.clip(s.noise(474, 10, 3) * 2 - 0.8, 0, 1), col=(30, 30, 60), alpha=0.5)
    swatch(T, 'CAP_SIDE', (56, 58, 63), 0.0, 0.42, 475)
    t = swatch(T, 'TAG', (248, 248, 248), 0.0, 0.6, 476, vary=0.02, grain=0.0)
    T.save()


PAINTERS = {'puzzle_keypad': paint_keypad, 'puzzle_breaker': paint_breaker, 'puzzle_note_paper': paint_paper,
            'puzzle_note_clipboard': paint_clipboard, 'puzzle_whiteboard': paint_whiteboard}

if __name__ == '__main__':
    for m in (sys.argv[1:] or C.MODELS):
        PAINTERS[m]()
