# -*- coding: utf-8 -*-
"""항만 건물 아틀라스 그리기 — 시스템 Python(PIL, numpy). build_harbor.py 가 쓴 layout_kit.json 을 읽어
HB_Kit_{BaseColor,Mask,Normal,Emis}.png (4096²) 와 반복 detail map HB_Detail.png(1024², 2m 한 장 골함석)를 만든다.
  BaseColor: sRGB, 구운 빛 없음(물때·녹·먼지·칠 벗겨짐만)
  Mask(HDRP): R 금속 · G AO · B detail 마스크(골판 부분 1) · A 매끈함
  Normal: 탄젠트 공간, +Y 위(OpenGL)
  Emis: sRGB, 값 = 선형 밝기 × 재질 nits(300). 창 ≈ 0.03~0.05(10~15 nits), 간판 ≈ 0.13, 등 1.0
  python -I gen_tex.py"""
import json, math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.environ.get("HB_TEX") or os.path.join(PROJ, "Assets", "ShadowProtocol", "Models", "Harbor", "Textures")
FONT = "C:/Windows/Fonts/malgunbd.ttf"
FIXED_PPM = 32.0


def s2l(c):
    c = np.asarray(c, dtype=np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def l2s(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


WARM = s2l([1.0, .76, .50]); NEUTRAL = s2l([1.0, .94, .84]); COOL = s2l([.84, .92, 1.0]); FLUO = s2l([.90, 1.0, .95])
RUST = np.array([.36, .20, .11], np.float32); RUST_D = np.array([.22, .12, .07], np.float32)
GRIME = np.array([.12, .11, .10], np.float32)
WIN_E = 0.042   # 켜진 창 ≈ 12.6 nits


def lfnoise(h, w, cell_px, rng, octaves=3):
    """저주파 잡음(-1..1)"""
    out = np.zeros((h, w), np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        cp = max(2.0, cell_px / (2 ** o))
        gh = max(2, int(h / cp) + 2); gw = max(2, int(w / cp) + 2)
        g = rng.random((gh, gw)).astype(np.float32)
        im = Image.fromarray((g * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
        out += (np.asarray(im, np.float32) / 127.5 - 1) * amp; tot += amp; amp *= 0.5
    return out / tot


class Canvas:
    def __init__(self, w, h, w_m, h_m, rng):
        self.w = w; self.h = h; self.wm = w_m; self.hm = h_m
        self.ppx = w / w_m; self.ppy = h / h_m; self.pp = (self.ppx + self.ppy) / 2
        self.rng = rng
        self.base = np.zeros((h, w, 3), np.float32)
        self.hgt = np.zeros((h, w), np.float32)        # 미터
        self.smooth = np.full((h, w), .25, np.float32)
        self.metal = np.zeros((h, w), np.float32)
        self.ao = np.ones((h, w), np.float32)
        self.dmask = np.zeros((h, w), np.float32)
        self.emis = np.zeros((h, w, 3), np.float32)    # 선형 0..1 (×300 nits)

    def sl(self, x0, y0, x1, y1):
        c0 = int(round(x0 * self.ppx)); c1 = int(round(x1 * self.ppx))
        r0 = self.h - int(round(y1 * self.ppy)); r1 = self.h - int(round(y0 * self.ppy))
        if c1 <= c0: c1 = c0 + 1
        if r1 <= r0: r1 = r0 + 1
        c0 = max(0, min(self.w - 1, c0)); c1 = max(c0 + 1, min(self.w, c1))
        r0 = max(0, min(self.h - 1, r0)); r1 = max(r0 + 1, min(self.h, r1))
        return slice(r0, r1), slice(c0, c1)

    def ys(self):
        """행 → 높이(m) 열벡터"""
        return ((self.h - np.arange(self.h, dtype=np.float32) - 0.5) / self.ppy)[:, None]

    def xs(self):
        return ((np.arange(self.w, dtype=np.float32) + 0.5) / self.ppx)[None, :]

    def rect(self, x0, y0, x1, y1, base=None, hgt=None, add_h=None, smooth=None, metal=None, emis=None, dmask=None, ao=None):
        r, c = self.sl(x0, y0, x1, y1)
        if base is not None: self.base[r, c] = base
        if hgt is not None: self.hgt[r, c] = hgt
        if add_h is not None: self.hgt[r, c] += add_h
        if smooth is not None: self.smooth[r, c] = smooth
        if metal is not None: self.metal[r, c] = metal
        if emis is not None: self.emis[r, c] = emis
        if dmask is not None: self.dmask[r, c] = dmask
        if ao is not None: self.ao[r, c] *= ao

    def frame(self, x0, y0, x1, y1, t, base, h=0.03):
        for (a, b, c, d) in ((x0, y0, x1, y0 + t), (x0, y1 - t, x1, y1), (x0, y0, x0 + t, y1), (x1 - t, y0, x1, y1)):
            self.rect(a, b, c, d, base=base, hgt=h, smooth=.3, dmask=0)


# ---------------------------------------------------------------- 글자
_font_cache = {}


def font(sz):
    sz = int(max(6, sz))
    if sz not in _font_cache: _font_cache[sz] = ImageFont.truetype(FONT, sz)
    return _font_cache[sz]


def text_mask(text, w, h, vertical=False):
    """글자 마스크(0..1), 상자 w×h 픽셀에 비율 유지로 맞춤"""
    if w < 4 or h < 4 or not text: return np.zeros((max(1, h), max(1, w)), np.float32)
    big = 200
    if vertical:
        chars = list(text)
        f = font(big)
        tiles = []
        for ch in chars:
            bb = f.getbbox(ch); im = Image.new("L", (bb[2] - bb[0] + 20, big + 40), 0)
            ImageDraw.Draw(im).text((10 - bb[0], 20 - bb[1] + (big - (bb[3] - bb[1])) // 2), ch, font=f, fill=255)
            tiles.append(im)
        tw = max(t.size[0] for t in tiles); th = sum(t.size[1] for t in tiles)
        im = Image.new("L", (tw, th), 0); y = 0
        for t in tiles: im.paste(t, ((tw - t.size[0]) // 2, y)); y += t.size[1]
    else:
        f = font(big)
        bb = f.getbbox(text)
        im = Image.new("L", (bb[2] - bb[0] + 20, bb[3] - bb[1] + 20), 0)
        ImageDraw.Draw(im).text((10 - bb[0], 10 - bb[1]), text, font=f, fill=255)
    sw, sh = im.size
    k = min(w / sw, h / sh)
    nw, nh = max(1, int(sw * k)), max(1, int(sh * k))
    im = im.resize((nw, nh), Image.LANCZOS)
    out = np.zeros((h, w), np.float32)
    ox = (w - nw) // 2; oy = (h - nh) // 2
    out[oy:oy + nh, ox:ox + nw] = np.asarray(im, np.float32) / 255
    return out


def put_text(cv, text, x0, y0, x1, y1, col, worn=0.25, emis=None, vertical=False, h=0.0):
    r, c = cv.sl(x0, y0, x1, y1)
    hh = r.stop - r.start; ww = c.stop - c.start
    mk = text_mask(text, ww, hh, vertical)
    if worn > 0:
        nz = lfnoise(hh, ww, max(2, ww / 30), cv.rng, 2)
        mk = mk * np.clip(1.2 - worn * 1.6 * (nz * .5 + .5) - cv.rng.random((hh, ww)) * worn * .5, 0, 1)
    col = np.asarray(col, np.float32)
    cv.base[r, c] = cv.base[r, c] * (1 - mk[..., None]) + col * mk[..., None]
    if emis is not None:
        cv.emis[r, c] = cv.emis[r, c] * (1 - mk[..., None]) + np.asarray(emis, np.float32) * mk[..., None]
    if h: cv.hgt[r, c] += mk * h
    return mk


# ---------------------------------------------------------------- 풍화
def streaks(cv, x0, x1, y_top, n, col, k, length=(1.0, 4.0), width=(0.03, 0.12)):
    """y_top 아래로 흘러내린 줄(물때·녹)"""
    rng = cv.rng
    col = np.asarray(col, np.float32)
    for _ in range(n):
        x = rng.uniform(x0, x1); L = rng.uniform(*length); wd = rng.uniform(*width)
        r, c = cv.sl(x - wd / 2, max(0, y_top - L), x + wd / 2, y_top)
        hh = r.stop - r.start
        if hh < 1: continue
        fall = np.linspace(1, 0, hh, dtype=np.float32)[:, None] ** 1.5 * rng.uniform(.4, 1) * k
        cv.base[r, c] = cv.base[r, c] * (1 - fall[..., None]) + col * fall[..., None]


def weather(cv, rust=.3, top_y=None, ground=True, peel=True, base_h=0.0):
    rng = cv.rng
    h, w = cv.h, cv.w
    # 넓은 얼룩(값 변화)
    n = lfnoise(h, w, max(8, cv.pp * 3), rng, 3)
    cv.base *= (1 + n[..., None] * 0.07)
    # 위 처마 밑 물때, 아래 흙 튐
    ys = cv.ys()
    if top_y is None: top_y = cv.hm
    cv.base = cv.base * (1 - 0.18 * np.exp(-(top_y - ys) / 0.8)[..., None] * (ys < top_y)[..., None])
    if ground:
        g = 0.35 * np.exp(-ys / 0.45) * (0.7 + 0.3 * lfnoise(h, w, cv.pp * .5, rng, 2))
        cv.base = cv.base * (1 - g[..., None]) + GRIME * g[..., None]
    # 세로 물때 줄
    streaks(cv, 0, cv.wm, top_y, int(cv.wm * 0.8), GRIME, .22, (0.5, min(6, top_y)), (0.05, 0.35))
    if rust > 0:
        streaks(cv, 0, cv.wm, top_y - 0.1, int(cv.wm * rust * 1.2), RUST, .45, (0.3, 2.5), (0.02, 0.08))
        # 녹 반점(아래쪽·모서리 많음)
        nr = lfnoise(h, w, max(4, cv.pp * .6), rng, 3)
        bias = np.exp(-np.maximum(ys - base_h, 0) / 1.2) * 0.6 + 0.25
        m = np.clip((nr * .5 + .5) * bias * (0.6 + rust) - 0.66, 0, 1) * 2.2
        m = np.clip(m, 0, 1)
        cv.base = cv.base * (1 - m[..., None]) + (RUST * (0.8 + 0.4 * rng.random()))[None, None, :] * m[..., None]
        cv.smooth = cv.smooth * (1 - m * .6)
        cv.dmask *= (1 - m * 0.3)
    if peel:
        np_ = lfnoise(h, w, max(3, cv.pp * .25), rng, 2)
        pm = np.clip((np_ - 0.72) * 8, 0, 1) * (rng.random((h, w)) > .3)
        lighter = np.clip(cv.base * 1.25 + .04, 0, 1)
        cv.base = cv.base * (1 - pm[..., None] * .7) + lighter * pm[..., None] * .7
    # 미세 잡음
    cv.base *= (1 + (rng.random((h, w, 1)).astype(np.float32) - .5) * 0.05)


# ---------------------------------------------------------------- 창·문·셔터
def window_pane(cv, x0, y0, x1, y1, lit_p, rng, kind=None):
    """유리 한 칸: 꺼짐(어두운 유리, 반사용 매끈함) 또는 켜짐(색·블라인드·커튼)"""
    cv.rect(x0, y0, x1, y1, base=np.array([.035, .04, .05]), smooth=.72, metal=0, dmask=0, hgt=-0.06)
    r = rng.random()
    if r < lit_p:
        k = rng.random()
        col = WARM if k < .35 else (FLUO if k < .7 else (COOL if k < .9 else NEUTRAL))
        v = WIN_E * rng.uniform(.55, 1.25)
        rr, cc = cv.sl(x0, y0, x1, y1)
        hh = rr.stop - rr.start; ww = cc.stop - cc.start
        e = np.ones((hh, ww), np.float32) * v
        # 실내 깊이감: 위쪽 밝고 아래 약간 어둡게, 블라인드 줄
        e *= np.linspace(1.1, .75, hh, dtype=np.float32)[:, None]
        t = rng.random()
        if t < .3:
            lines = (np.arange(hh) % 3 == 0)[:, None]
            e *= np.where(lines, .55, 1.0)
            bl = rng.uniform(.2, .7)
            e[:int(hh * bl)] *= .35
        elif t < .45:
            e[:, :int(ww * rng.uniform(.3, .6))] *= .25   # 커튼
        cv.emis[rr, cc] = col[None, None, :] * e[..., None]
        cv.base[rr, cc] = np.array([.06, .06, .06])
    elif r < lit_p + .08:
        rr, cc = cv.sl(x0, y0, x1, y1)
        cv.emis[rr, cc] = s2l([.45, .55, .8]) * WIN_E * 0.18   # TV·대기등


def f_win(cv, f, rng):
    x, y, w, h = f["x"], f["y"], f["w"], f["h"]
    x0, x1 = x - w / 2, x + w / 2
    fr = np.array([.55, .56, .56])
    cv.rect(x0 - .06, y - .06, x1 + .06, y + h + .06, base=fr, hgt=0.02, smooth=.35, dmask=0)
    window_pane(cv, x0, y, x1, y + h, f.get("lit", .35), rng)
    cv.rect(x - .025, y, x + .025, y + h, base=fr, hgt=0.0, smooth=.35)
    if f.get("sill", False) or True:
        cv.rect(x0 - .1, y - .14, x1 + .1, y - .04, base=np.array([.5, .5, .48]), hgt=.05, smooth=.2, dmask=0)
        streaks(cv, x0, x1, y - .14, 3, GRIME, .3, (0.4, 1.5), (0.05, 0.2))


def f_ribbon(cv, f, rng):
    x0, x1, y, h, pane = f["x0"], f["x1"], f["y"], f["h"], f.get("pane", 1.5)
    fr = np.array([.50, .51, .51])
    cv.rect(x0 - .08, y - .08, x1 + .08, y + h + .08, base=fr, hgt=.02, smooth=.3, dmask=0)
    n = max(1, int(round((x1 - x0) / pane))); pw = (x1 - x0) / n
    lit = f.get("lit", .25)
    # 켜진 칸은 뭉쳐서(작업 구역) 나온다
    state = rng.random() < lit
    for i in range(n):
        if rng.random() < .3: state = rng.random() < lit * 1.6
        a = x0 + i * pw
        window_pane(cv, a + .04, y, a + pw - .04, y + h, 1.0 if state else 0.0, rng)
    streaks(cv, x0, x1, y - .08, int((x1 - x0) * .7), GRIME, .28, (0.4, 2.5), (0.05, 0.25))


def f_shutter(cv, f, rng):
    x, w, y, h = f["x"], f["w"], f["y"], f["h"]
    x0, x1 = x - w / 2, x + w / 2
    col = np.asarray(f.get("col", [.5, .5, .48]), np.float32)
    rr, cc = cv.sl(x0, y, x1, y + h)
    hh = rr.stop - rr.start
    ys = (np.arange(hh, dtype=np.float32) / cv.ppy)[:, None]
    slat = (np.sin(ys * 2 * math.pi / 0.11) * .5 + .5)
    cv.base[rr, cc] = col * (0.88 + 0.12 * slat[..., None])
    cv.hgt[rr, cc] = -0.15 + slat * 0.012
    cv.smooth[rr, cc] = .3; cv.dmask[rr, cc] = 0; cv.metal[rr, cc] = 0
    # 아래 고무·녹, 손 닿는 곳 때
    cv.rect(x0, y, x1, y + .12, base=np.array([.05, .05, .05]), smooth=.2)
    streaks(cv, x0, x1, y + h, int(w * 2), RUST, .35, (0.3, 2.0), (0.02, 0.06))
    cv.rect(x - .25, y + .5, x + .25, y + 1.2, base=col * .75)
    cv.frame(x0 - .12, y, x1 + .12, y + h + .12, .12, np.array([.18, .18, .19]), h=.04)
    # 문 옆 경고 줄 기둥
    for sx in (x0 - .35, x1 + .1):
        r2, c2 = cv.sl(sx, y, sx + .25, y + 1.2)
        hh2 = r2.stop - r2.start
        band = ((np.arange(hh2)[:, None] / cv.ppy / 0.2).astype(int) % 2 == 0)
        cv.base[r2, c2] = np.where(band[..., None], np.array([.62, .5, .08]), np.array([.05, .05, .05]))


def f_door(cv, f, rng):
    x, w, h, y = f["x"], f["w"], f["h"], f.get("y", 0)
    x0, x1 = x - w / 2, x + w / 2
    col = np.asarray(f.get("col", [.3, .32, .34]), np.float32)
    cv.frame(x0 - .07, y, x1 + .07, y + h + .07, .07, np.array([.2, .2, .21]))
    cv.rect(x0, y, x1, y + h, base=col, hgt=-0.05, smooth=.3, dmask=0)
    if f.get("glass"):
        window_pane(cv, x0 + .1, y + .1, x1 - .1, y + h - .15, .7, rng)
    else:
        window_pane(cv, x0 + w * .3, y + h * .62, x1 - w * .3, y + h * .85, .5, rng)
        cv.rect(x0 + w * .75, y + h * .45, x0 + w * .9, y + h * .48, base=np.array([.6, .6, .6]))
    streaks(cv, x0, x1, y + h, 3, GRIME, .3, (0.3, 1.5), (0.05, 0.2))
    # 문 위 비상구 표지(초록 발광)
    if rng.random() < .5:
        cv.rect(x - .18, y + h + .15, x + .18, y + h + .32, base=np.array([.1, .5, .2]), emis=s2l([.2, 1.0, .4]) * 0.06)


def f_louver(cv, f, rng):
    x, y, w, h = f["x"], f["y"], f["w"], f["h"]
    x0, x1 = x - w / 2, x + w / 2
    rr, cc = cv.sl(x0, y, x1, y + h)
    hh = rr.stop - rr.start
    ys = (np.arange(hh, dtype=np.float32) / cv.ppy)[:, None]
    s = (ys % 0.1) / 0.1
    cv.base[rr, cc] = np.array([.14, .14, .15]) * (0.6 + 0.8 * s[..., None])
    cv.hgt[rr, cc] = -0.08 + s * 0.05
    cv.dmask[rr, cc] = 0
    cv.frame(x0 - .05, y - .05, x1 + .05, y + h + .05, .05, np.array([.3, .3, .3]))
    streaks(cv, x0, x1, y - .05, 4, RUST, .4, (0.3, 1.8), (0.02, 0.06))


def f_sign(cv, f, rng):
    x, y, w, h = f["x"], f["y"], f["w"], f["h"]
    bg = np.asarray(f.get("bg", [.1, .2, .34]), np.float32)
    cv.rect(x, y, x + w, y + h, base=bg, hgt=.02, smooth=.35, dmask=0)
    cv.frame(x, y, x + w, y + h, .06, bg * .6)
    em = None
    if f.get("emis", 0): em = s2l(f.get("fg")) * f["emis"]
    put_text(cv, f["text"], x + h * .25, y + h * .18, x + w - h * .25, y + h * .82, f.get("fg", [.9, .9, .85]), worn=.12, emis=em)
    streaks(cv, x, x + w, y, int(w), RUST, .3, (0.3, 1.5), (0.02, 0.05))


def f_paint(cv, f, rng):
    x, y, w, h = f["x"], f["y"], f["w"], f["h"]
    put_text(cv, f["text"], x - w / 2, y, x + w / 2, y + h, f.get("col", [.85, .82, .7]), worn=.35, vertical=f.get("vertical", False))


def f_band(cv, f, rng):
    cv.rect(0, f["y"], cv.wm, f["y"] + f["h"], base=np.asarray(f["col"], np.float32), dmask=0, hgt=.01)


def f_office(cv, f, rng):
    F, fh, y0, x0, x1, pane, lit = f["floors"], f["fh"], f["y0"], f["x0"], f["x1"], f["pane"], f["lit"]
    for fl in range(F):
        yb = y0 + fl * fh + 0.9
        fl_lit = lit * rng.choice([0.2, 0.7, 1.0, 1.3, 1.6])
        f_ribbon(cv, dict(x0=x0, x1=x1, y=yb, h=2.0, pane=pane, lit=min(.9, fl_lit)), rng)
        cv.rect(0, yb - .9, cv.wm, yb - .75, base=cv.base[cv.sl(0, yb - .5, .1, yb - .45)].mean(axis=(0, 1)) * .8, hgt=.02)


def f_lobby(cv, f, rng):
    x, w, h = f["x"], f["w"], f["h"]
    cv.rect(x - .1, 0, x + w + .1, h + .1, base=np.array([.3, .3, .3]), hgt=.02)
    rr, cc = cv.sl(x, 0.05, x + w, h)
    cv.base[rr, cc] = np.array([.05, .05, .05]); cv.smooth[rr, cc] = .9
    cv.emis[rr, cc] = NEUTRAL * 0.09
    for i in range(1, 4):
        cv.rect(x + w * i / 4 - .04, 0, x + w * i / 4 + .04, h, base=np.array([.3, .3, .3]))
    put_text(cv, "항만운영센터", x + .3, h + .3, x + w - .3, h + .9, [.8, .8, .78], worn=.05)


def f_slits(cv, f, rng):
    y = f["y0"]
    while y + f["h"] < f["y1"]:
        f_win(cv, dict(x=f["x"], y=y, w=f["w"], h=f["h"], lit=f.get("lit", .25)), rng)
        y += f["step"]


FEATS = dict(win=f_win, ribbon=f_ribbon, shutter=f_shutter, door=f_door, louver=f_louver, sign=f_sign, paint=f_paint,
             band=f_band, office=f_office, lobby=f_lobby, slits=f_slits)


# ---------------------------------------------------------------- 칸 무늬
def st_wall(cv, p, rng):
    col = np.asarray(p.get("col", [.4, .4, .4]), np.float32)
    mat = p.get("mat", "siding")
    base_h = p.get("base_h", 0.0)
    h, w = cv.h, cv.w
    xs = cv.xs(); ys = cv.ys()
    if mat == "siding":
        # 패널(1m 폭) 마다 약간 다른 색, 이음 줄, 그림에도 골(먼 거리 음영)
        pid = (xs / 1.0).astype(int)
        jit = np.asarray([rng.uniform(-.035, .035) for _ in range(int(cv.wm) + 2)], np.float32)
        cv.base[:] = col[None, None, :] * (1 + jit[pid][..., None])
        rib = np.sin(xs * 2 * math.pi / 0.25) * .5 + .5
        if cv.ppx >= 16:
            cv.base *= (0.93 + 0.1 * rib[..., None])
            cv.hgt[:] = rib * 0.0   # 골 노멀은 detail map 이 맡는다(아틀라스 해상도로는 계단짐)
        seam = (xs % 1.0) < (1.6 / cv.ppx)
        cv.base *= np.where(seam[..., None], .7, 1.0)
        cv.hgt += np.where(seam, -0.01, 0)
        cv.dmask[:] = 1.0
        cv.smooth[:] = .32
        # 칠 바랜 정도(위가 더 바램)
        cv.base = cv.base * (1 - 0.08 * (ys / max(cv.hm, 1))[..., None]) + 0.08 * (ys / max(cv.hm, 1))[..., None] * np.array([.55, .55, .53])
    else:
        n = lfnoise(h, w, max(4, cv.pp * 1.5), rng, 3)
        cv.base[:] = col[None, None, :] * (1 + n[..., None] * .05)
        # 거푸집 줄(가로 1.2m · 세로 2.4m)
        cv.base *= np.where(((ys % 1.2) < 1.5 / cv.ppy)[..., None], .88, 1.0)
        cv.base *= np.where(((xs % 2.4) < 1.5 / cv.ppx)[..., None], .9, 1.0)
        cv.smooth[:] = .18
    if base_h > 0:
        r, c = cv.sl(0, 0, cv.wm, base_h)
        n2 = lfnoise(r.stop - r.start, w, max(4, cv.pp), rng, 2)
        cv.base[r, c] = np.array([.40, .39, .37]) * (1 + n2[..., None] * .08)
        cv.hgt[r, c] = 0.03; cv.dmask[r, c] = 0; cv.smooth[r, c] = .15
        cv.rect(0, base_h - .05, cv.wm, base_h + .02, base=np.array([.3, .3, .3]), hgt=.05)
    band = p.get("band")
    if band:
        cv.rect(0, band[0], cv.wm, band[0] + band[1], base=np.asarray(band[2], np.float32), dmask=1, hgt=0)
    top = p["gable"][0] if p.get("gable") else cv.hm
    for f in p.get("feats", []):
        FEATS[f["t"]](cv, f, rng)
    weather(cv, rust=p.get("rust", .3), top_y=top, base_h=base_h, peel=mat == "siding")
    if p.get("gable"):
        # 박공 위 삼각형: 박공판 밑 물때
        ze, zr = p["gable"]
        d = np.abs(xs - cv.wm / 2) / (cv.wm / 2)
        roof_y = zr - (zr - ze) * d
        g = np.exp(-np.maximum(roof_y - ys, 0) / 0.5) * .25
        cv.base *= (1 - g[..., None])


def st_roof(cv, p, rng):
    col = np.asarray(p.get("col", [.4, .41, .41]), np.float32)
    h, w = cv.h, cv.w
    xs = cv.xs(); ys = cv.ys()
    pid = (xs / 1.0).astype(int)
    jit = np.asarray([rng.uniform(-.05, .05) for _ in range(int(cv.wm) + 2)], np.float32)
    cv.base[:] = col[None, None, :] * (1 + jit[pid][..., None])
    galv = col[0] > .36 and abs(col[0] - col[2]) < .03
    cv.metal[:] = .45 if galv else 0.0
    cv.smooth[:] = .34 if galv else .28
    cv.dmask[:] = 1.0
    # 바꿔 끼운 새 판(밝음)·오래된 판(어둡고 녹)
    for _ in range(int(cv.wm / 6)):
        x = rng.uniform(0, cv.wm); wd = rng.choice([1.0, 1.0, 2.0, 3.0])
        k = rng.choice([1.18, 0.82, 0.75])
        r, c = cv.sl(x, 0, x + wd, cv.hm)
        cv.base[r, c] *= k
    # 중도리 줄(볼트 녹 점선) 1.2m 마다
    ln = ((ys % 1.2) < 1.5 / cv.ppy)
    cv.base = np.where(ln[..., None], cv.base * .85 + RUST * .15, cv.base)
    # 천창(반투명 FRP 띠: 밝은 젖빛, 안의 불빛이 조금 비침)
    for u in p.get("sky", []):
        x = u * cv.wm
        for (a, b) in ((0.12, 0.42), (0.55, 0.88)):
            r, c = cv.sl(x - .5, a * cv.hm, x + .5, b * cv.hm)
            cv.base[r, c] = np.array([.42, .45, .40]) * (1 + lfnoise(r.stop - r.start, c.stop - c.start, 6, rng, 1)[..., None] * .1)
            cv.metal[r, c] = 0; cv.smooth[r, c] = .45
            lv = rng.uniform(.0, 1.0)
            if lv > .6:
                cv.emis[r, c] = (FLUO if rng.random() < .6 else WARM) * 0.0035 * lv
    # 물매 아래(처마 쪽 v=0) 이끼·물때, 위(용마루) 녹
    g = np.exp(-ys / 1.4) * .45 * (0.6 + 0.4 * lfnoise(h, w, cv.pp, rng, 2))
    cv.base = cv.base * (1 - g[..., None]) + np.array([.10, .11, .08]) * g[..., None]
    rust = p.get("rust", .3)
    nr = lfnoise(h, w, max(4, cv.pp * 1.2), rng, 3)
    m = np.clip(((nr * .5 + .5) - (0.84 - rust * .12)) * 4, 0, 1) * (0.5 + 0.5 * (cv.rng.random((h, w)) > .4))
    cv.base = cv.base * (1 - m[..., None] * .5) + RUST_D[None, None, :] * m[..., None] * .5
    cv.metal *= (1 - m); cv.smooth *= (1 - m * .5)
    streaks_h(cv, rng)
    cv.base *= (1 + (rng.random((h, w, 1)).astype(np.float32) - .5) * 0.06)


def streaks_h(cv, rng):
    """지붕: 물매 따라 흐른 물때(v 방향)"""
    for _ in range(int(cv.wm * 1.0)):
        x = rng.uniform(0, cv.wm); wd = rng.uniform(.05, .3); L = rng.uniform(.5, cv.hm * .8)
        r, c = cv.sl(x, 0, x + wd, L)
        hh = r.stop - r.start
        k = np.linspace(.0, 1, hh, dtype=np.float32)[:, None] * rng.uniform(.1, .3)
        cv.base[r, c] *= (1 - k[..., None])


def st_roof_flat(cv, p, rng):
    col = np.asarray(p.get("col", [.3, .3, .3]), np.float32)
    h, w = cv.h, cv.w
    xs = cv.xs(); ys = cv.ys()
    n = lfnoise(h, w, max(4, cv.pp * 2), rng, 3)
    cv.base[:] = col * (1 + n[..., None] * .08)
    cv.base *= np.where(((xs % 1.0) < 1.5 / cv.ppx)[..., None], .8, 1.0)        # 방수 시트 이음
    cv.smooth[:] = .2
    for _ in range(int(cv.wm * cv.hm / 30) + 1):   # 고인 물 자국
        x = rng.uniform(0, cv.wm); y = rng.uniform(0, cv.hm); rad = rng.uniform(.8, 2.5)
        d = np.sqrt((xs - x) ** 2 + (ys - y) ** 2)
        k = np.clip(1 - d / rad, 0, 1) ** .7 * .3
        cv.base *= (1 - k[..., None])
    for _ in range(3):   # 보수 덧댄 곳
        x = rng.uniform(1, cv.wm - 2); y = rng.uniform(1, cv.hm - 2)
        cv.rect(x, y, x + rng.uniform(.8, 2.5), y + rng.uniform(.6, 2), base=col * 1.25, hgt=.01)
    # 통행 패드(밝은 네모 줄)
    y = cv.hm * rng.uniform(.3, .6)
    for i in range(int(cv.wm / 1.2)):
        cv.rect(i * 1.2 + .1, y, i * 1.2 + 1.0, y + .7, base=np.array([.46, .45, .43]), hgt=.02)
    # 가장자리 때
    e = np.minimum(np.minimum(xs, cv.wm - xs), np.minimum(ys, cv.hm - ys))
    g = np.exp(-e / .6) * .3
    cv.base *= (1 - g[..., None])
    cv.base *= (1 + (rng.random((h, w, 1)).astype(np.float32) - .5) * 0.08)


def st_sawglass(cv, p, rng):
    cv.base[:] = np.array([.3, .3, .3])
    n = int(cv.wm / 1.4)
    pw = cv.wm / n
    lit_run = rng.random() < .4
    for i in range(n):
        if rng.random() < .25: lit_run = rng.random() < .4
        x = i * pw
        cv.rect(x + .06, .25, x + pw - .06, cv.hm - .2, base=np.array([.16, .18, .17]), smooth=.6, hgt=-.03)
        if lit_run:
            cv.rect(x + .06, .25, x + pw - .06, cv.hm - .2, emis=FLUO * WIN_E * rng.uniform(.5, .9))
    weather(cv, rust=.4, peel=False, ground=False)


def st_silo(cv, p, rng):
    h, w = cv.h, cv.w
    xs = cv.xs(); ys = cv.ys()
    n = lfnoise(h, w, max(4, cv.pp * 2), rng, 3)
    cv.base[:] = np.array([.52, .51, .48]) * (1 + n[..., None] * .06)
    cv.base *= np.where(((ys % 1.2) < 1.2 / cv.ppy)[..., None], .9, 1.0)
    cv.smooth[:] = .15
    if p.get("text"):
        txt = p["text"]
        L = len(txt); cw = 3.2
        put_text(cv, txt, cv.wm * .5 - cw / 2, cv.hm - 3 - L * 3.4, cv.wm * .5 + cw / 2, cv.hm - 3, [.55, .14, .10], worn=.25, vertical=True)
    else:
        put_text(cv, "2", cv.wm * .5 - 2, cv.hm - 9, cv.wm * .5 + 2, cv.hm - 3, [.75, .73, .68], worn=.3)
    weather(cv, rust=.15, peel=False)
    streaks(cv, 0, cv.wm, cv.hm, int(cv.wm * 1.5), GRIME, .3, (2, 14), (0.1, 0.6))


def st_silo_cone(cv, p, rng):
    n = lfnoise(cv.h, cv.w, max(4, cv.pp), rng, 2)
    cv.base[:] = np.array([.40, .39, .37]) * (1 + n[..., None] * .1)
    cv.smooth[:] = .15


def st_tank(cv, p, rng):
    h, w = cv.h, cv.w
    xs = cv.xs(); ys = cv.ys()
    n = lfnoise(h, w, max(4, cv.pp * 2), rng, 3)
    cv.base[:] = np.array([.66, .66, .63]) * (1 + n[..., None] * .03)
    cv.smooth[:] = .38
    for yy in np.arange(2.4, cv.hm, 2.4):   # 용접 줄
        cv.rect(0, yy - .02, cv.wm, yy + .02, base=np.array([.55, .55, .52]), hgt=.01)
        off = rng.uniform(0, 4)
        for xx in np.arange(off, cv.wm, 8.0):
            cv.rect(xx - .02, yy - 2.4, xx + .02, yy, base=np.array([.57, .57, .54]), hgt=.01)
    # 표기(앞 = u 0.5): 번호, 위험 표시 마름모, 문구
    put_text(cv, p.get("text", ""), cv.wm * .5 - 3.5, cv.hm * .45, cv.wm * .5 + 3.5, cv.hm * .45 + 2.6, [.12, .16, .30], worn=.15)
    put_text(cv, "인화성 액체 · 화기엄금", cv.wm * .5 - 3.5, cv.hm * .45 - 1.0, cv.wm * .5 + 3.5, cv.hm * .45 - .3, [.6, .1, .08], worn=.2)
    put_text(cv, "한바다에너지", cv.wm * .5 - 4.5, cv.hm - 2.4, cv.wm * .5 + 4.5, cv.hm - 1.2, [.12, .16, .30], worn=.2)
    cx, cy = cv.wm * .5 + 5.0, cv.hm * .5
    r, c = cv.sl(cx - .8, cy - .8, cx + .8, cy + .8)
    hh = r.stop - r.start; ww = c.stop - c.start
    yy, xx = np.mgrid[0:hh, 0:ww]
    d = np.abs(xx / ww - .5) + np.abs(yy / hh - .5)
    cv.base[r, c] = np.where((d < .5)[..., None], np.where((d < .42)[..., None], np.array([.70, .12, .08]), np.array([.9, .9, .9])), cv.base[r, c])
    # 녹 흘러내림(지붕 가장자리·용접 줄에서), 아래 흙
    streaks(cv, 0, cv.wm, cv.hm, int(cv.wm * 1.4), RUST, .45, (0.5, 7), (0.03, 0.15))
    streaks(cv, 0, cv.wm, cv.hm * .5, int(cv.wm * .6), RUST, .3, (0.3, 3), (0.02, 0.08))
    weather(cv, rust=.25, peel=True)


def st_tank_roof(cv, p, rng):
    n = lfnoise(cv.h, cv.w, max(4, cv.pp), rng, 2)
    cv.base[:] = np.array([.48, .48, .46]) * (1 + n[..., None] * .1)
    cv.smooth[:] = .3
    m = np.clip((lfnoise(cv.h, cv.w, max(3, cv.pp * .7), rng, 3) - .3) * 3, 0, 1)
    cv.base = cv.base * (1 - m[..., None] * .7) + RUST * m[..., None] * .7


def st_mast(cv, p, rng):
    cv.base[:] = np.array([.44, .45, .45]); cv.metal[:] = .5; cv.smooth[:] = .3
    weather(cv, rust=.4, peel=False)
    put_text(cv, "L-07", cv.wm * .5 - .4, 2.4, cv.wm * .5 + .4, 2.8, [.1, .1, .12], worn=.1)


def st_shaft(cv, p, rng):
    n = lfnoise(cv.h, cv.w, max(4, cv.pp * 2), rng, 3)
    cv.base[:] = np.array([.56, .56, .54]) * (1 + n[..., None] * .05)
    cv.smooth[:] = .2
    for y in np.arange(3, 38, 3.5):
        f_win(cv, dict(x=cv.wm * .5, y=y, w=.6, h=1.6, lit=.35), rng)
    weather(cv, rust=.1, peel=False)


def st_cab(cv, p, rng):
    cv.base[:] = np.array([.3, .3, .3])
    n = 24; pw = cv.wm / n
    for i in range(n):
        x = i * pw
        cv.rect(x + .08, .4, x + pw - .08, cv.hm - .3, base=np.array([.05, .06, .07]), smooth=.9, emis=s2l([.65, .75, .85]) * rng.uniform(.06, .12))


def st_sign_lit(cv, p, rng):
    cv.base[:] = np.asarray(p.get("bg", [.06, .06, .07]), np.float32); cv.smooth[:] = .4
    fg = p.get("fg", [1, .95, .85])
    put_text(cv, p["text"], .2, .15, cv.wm - .2, cv.hm - .15, fg, worn=0, emis=s2l(fg) * 0.15 * p.get("glow", .55) / .55)


def st_ctr_side(cv, p, rng):
    col = np.asarray(p["col"], np.float32)
    xs = cv.xs(); ys = cv.ys()
    rib = np.sin(xs * 2 * math.pi / 0.28) * .5 + .5
    cv.base[:] = col * (0.92 + 0.1 * rib[..., None])
    cv.dmask[:] = 1.0; cv.smooth[:] = .3
    cv.rect(0, 0, cv.wm, .16, base=col * .55, dmask=0); cv.rect(0, cv.hm - .12, cv.wm, cv.hm, base=col * .6, dmask=0)
    cv.rect(0, 0, .15, cv.hm, base=col * .55, dmask=0); cv.rect(cv.wm - .15, 0, cv.wm, cv.hm, base=col * .55, dmask=0)
    if p.get("logo"):
        lum = col.mean()
        put_text(cv, p["logo"], .6, cv.hm * .35, cv.wm - .6, cv.hm * .75, [.9, .9, .88] if lum < .45 else [.12, .14, .25], worn=.2)
    weather(cv, rust=.5, peel=True, ground=False)


def st_ctr_end(cv, p, rng):
    st_ctr_side(cv, dict(col=p["col"]), rng)


def st_ctr_door(cv, p, rng):
    col = np.asarray(p["col"], np.float32)
    cv.base[:] = col; cv.smooth[:] = .3
    cv.rect(cv.wm / 2 - .02, 0, cv.wm / 2 + .02, cv.hm, base=col * .4, hgt=-.02)
    for x in (.35, .85, 1.6, 2.1):
        cv.rect(x - .03, .15, x + .03, cv.hm - .12, base=np.array([.45, .45, .44]), hgt=.03)
    cv.frame(0, 0, cv.wm, cv.hm, .15, col * .55)
    put_text(cv, "HBLU 2041" + str(rng.randint(10, 99)), .3, cv.hm - .55, 1.1, cv.hm - .3, [.9, .9, .88], worn=.1)
    weather(cv, rust=.5, peel=True, ground=False)


def st_ctr_top(cv, p, rng):
    col = np.asarray(p["col"], np.float32)
    cv.base[:] = col * .85; cv.smooth[:] = .3
    m = np.clip((lfnoise(cv.h, cv.w, max(3, cv.pp * .5), rng, 3) - .2) * 2.5, 0, 1)
    cv.base = cv.base * (1 - m[..., None] * .6) + RUST * m[..., None] * .6
    g = lfnoise(cv.h, cv.w, max(3, cv.pp), rng, 2)
    cv.base *= (1 - np.clip(g, 0, 1)[..., None] * .3)


def st_stair_tread(cv, p, rng):
    ys = cv.ys()
    s = ((ys / 0.25) % 1) < .25
    cv.base[:] = np.where(s[..., None], np.array([.12, .12, .12]), np.array([.42, .43, .43]))
    cv.metal[:] = .4; cv.smooth[:] = .3


def st_hazard(cv, p, rng):
    xs = cv.xs(); ys = cv.ys()
    s = (((xs + ys) / 0.25).astype(int) % 2 == 0)
    cv.base[:] = np.where(s[..., None], np.array([.64, .52, .08]), np.array([.05, .05, .05]))
    weather(cv, rust=.2, peel=False, ground=False)


def st_bollard(cv, p, rng):
    ys = cv.ys()
    s = ((ys / (cv.hm / 4)).astype(int) % 2 == 0)
    cv.base[:] = np.where(s[..., None], np.array([.64, .52, .08]), np.array([.05, .05, .05]))
    cv.base = np.broadcast_to(cv.base, (cv.h, cv.w, 3)).copy()


def st_ac_front(cv, p, rng):
    cv.base[:] = np.array([.60, .60, .58]); cv.smooth[:] = .3
    xs = cv.xs(); ys = cv.ys()
    cx, cy, r = cv.wm * .38, cv.hm * .5, min(cv.wm, cv.hm) * .38
    d = np.sqrt((xs - cx) ** 2 + (ys - cy) ** 2)
    ring = (d < r)
    grille = ((d / (r / 6)) % 1 < .3) | (np.abs(xs - cx) < r * .05)
    cv.base = np.where(ring[..., None], np.where(grille[..., None], np.array([.25, .25, .25]), np.array([.03, .03, .03])), cv.base)
    cv.hgt = np.where(ring, -.05, 0).astype(np.float32)
    for y in np.arange(.15, cv.hm, .08):
        cv.rect(cv.wm * .8, y, cv.wm * .95, y + .03, base=np.array([.35, .35, .35]))
    weather(cv, rust=.3, peel=False, ground=False)


def st_rtg_leg(cv, p, rng):
    ys = cv.ys(); xs = cv.xs()
    cv.base[:] = np.array([.66, .50, .08]); cv.smooth[:] = .3
    s = (((xs + ys) / 0.3).astype(int) % 2 == 0) & (ys < 2.0)
    cv.base = np.where(s[..., None], np.array([.05, .05, .05]), cv.base)
    weather(cv, rust=.3, peel=True, ground=False)


def st_rtg_cab(cv, p, rng):
    cv.base[:] = np.array([.6, .6, .58])
    cv.rect(.08, .1, cv.wm - .08, cv.hm - .08, base=np.array([.05, .06, .07]), smooth=.9, emis=NEUTRAL * .05)


def st_swatch(cv, p, rng):
    col = np.asarray(p["rgb"], np.float32)
    cv.base[:] = col * (1 + (rng.random((cv.h, cv.w, 1)).astype(np.float32) - .5) * p.get("noise", .04))
    cv.smooth[:] = p.get("smooth", .3); cv.metal[:] = p.get("metal", 0)
    e = p.get("emis", [0, 0, 0])
    if any(e): cv.emis[:] = s2l(e) * 1.0


STYLES = dict(wall=st_wall, roof=st_roof, roof_flat=st_roof_flat, sawglass=st_sawglass, silo=st_silo, silo_cone=st_silo_cone,
              tank=st_tank, tank_roof=st_tank_roof, mast=st_mast, shaft=st_shaft, cab=st_cab, sign_lit=st_sign_lit,
              ctr_side=st_ctr_side, ctr_end=st_ctr_end, ctr_door=st_ctr_door, ctr_top=st_ctr_top, stair_tread=st_stair_tread,
              hazard=st_hazard, bollard=st_bollard, ac_front=st_ac_front, rtg_leg=st_rtg_leg, rtg_cab=st_rtg_cab, swatch=st_swatch)


# ---------------------------------------------------------------- 노멀·AO
def normal_from_height(hgt, ppx, ppy, strength=1.0):
    gy, gx = np.gradient(hgt)
    dx = gx * ppx * strength; dy = -gy * ppy * strength      # 행 아래로 = v 감소 → 부호 바꿈
    nz = np.ones_like(hgt)
    n = np.stack([-dx, -dy, nz], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n


def ao_from_height(hgt, pp):
    im = Image.fromarray(np.clip((hgt + 0.5) * 255, 0, 255).astype(np.uint8))
    bl = np.asarray(im.filter(ImageFilter.GaussianBlur(max(1, pp * 0.15))), np.float32) / 255 - 0.5
    cav = np.clip((bl - hgt) * 6, 0, 1)
    return 1 - cav * 0.6


# ---------------------------------------------------------------- detail map(골함석, 2m 한 장)
def detail_map(path, S=1024):
    """HDRP detail: R 알베도(0.5 중립) · G 노멀 Y · B 매끈함(0.5 중립) · A 노멀 X. 골 = 사다리꼴 0.25m 간격(세로)"""
    x = (np.arange(S, dtype=np.float32) + .5) / S * 2.0      # 미터
    ph = (x % 0.25) / 0.25
    # 사다리꼴 단면: 0~.15 위평면, .15~.3 경사, .3~.85 바닥, .85~1 경사
    prof = np.interp(ph, [0, .15, .3, .85, 1.0], [1, 1, 0, 0, 1]).astype(np.float32) * 0.018
    dh = np.gradient(prof) * S / 2.0
    nx = -dh / np.sqrt(1 + dh ** 2)
    nzz = 1 / np.sqrt(1 + dh ** 2)
    rng = np.random.default_rng(7)
    al = 0.5 + (prof / 0.018 - .5) * 0.06    # 골 꼭대기 살짝 밝게(먼지)
    img = np.zeros((S, S, 4), np.float32)
    img[..., 0] = al[None, :] + (rng.random((S, S)) - .5) * 0.04
    img[..., 1] = 0.5
    img[..., 2] = 0.5 + (rng.random((S, S)) - .5) * 0.06
    img[..., 3] = (nx[None, :] * .5 + .5)
    Image.fromarray((np.clip(img, 0, 1) * 255 + .5).astype(np.uint8), "RGBA").save(path)


# ---------------------------------------------------------------- 그리기
def render(layout_path):
    L = json.load(open(layout_path, encoding="utf-8"))
    at = L["atlas"]; W, H, pad, ppm = at["W"], at["H"], at["pad"], at["ppm"]
    base = np.zeros((H, W, 3), np.uint8); mask = np.zeros((H, W, 4), np.uint8)
    nrm = np.zeros((H, W, 3), np.uint8); emis = np.zeros((H, W, 3), np.uint8)
    base[:] = 100; mask[..., 1] = 255; mask[..., 3] = 80; nrm[:] = (128, 128, 255)
    lit_px = 0; win_px = 0
    for it in at["items"]:
        x, y, w, h = it["rect"]
        if it["kind"] == "facade":
            wm, hm = it["w_m"], it["h_m"]
        else:
            wm, hm = w / FIXED_PPM, h / FIXED_PPM
        p = it.get("params", {})
        seed = p.get("seed", abs(hash(it["key"])) % 100000)
        rng_np = np.random.default_rng(seed)
        rnd = random.Random(seed)

        class RR:
            """random.Random + numpy 둘 다 쓰는 얇은 묶음"""
            def __init__(s): pass
            random = lambda s, shape=None: rng_np.random(shape) if shape is not None else rnd.random()
            uniform = lambda s, a, b: rnd.uniform(a, b)
            choice = lambda s, seq: rnd.choice(seq)
            randint = lambda s, a, b: rnd.randint(a, b)
        rr = RR()
        cv = Canvas(w, h, wm, hm, rr)
        STYLES[it["style"]](cv, p, rr)
        n = normal_from_height(cv.hgt, cv.ppx, cv.ppy, 1.0)
        ao = cv.ao * ao_from_height(cv.hgt, cv.pp)
        lit_px += int((cv.emis.max(-1) > 0.02).sum())
        # 굽기 금지 원칙: 알베도는 0.02~0.8 범위로
        b8 = (np.clip(cv.base, 0.02, 0.8) * 255 + .5).astype(np.uint8)
        m8 = np.stack([cv.metal, ao, cv.dmask, cv.smooth], -1)
        m8 = (np.clip(m8, 0, 1) * 255 + .5).astype(np.uint8)
        n8 = ((n * .5 + .5) * 255 + .5).astype(np.uint8)
        e8 = (l2s(cv.emis) * 255 + .5).astype(np.uint8)
        for arr, src in ((base, b8), (mask, m8), (nrm, n8), (emis, e8)):
            padded = np.pad(src, ((pad, pad), (pad, pad), (0, 0)), mode="edge")
            arr[y - pad:y + h + pad, x - pad:x + w + pad] = padded
    os.makedirs(OUT, exist_ok=True)
    Image.fromarray(base, "RGB").save(os.path.join(OUT, "HB_Kit_BaseColor.png"))
    Image.fromarray(mask, "RGBA").save(os.path.join(OUT, "HB_Kit_Mask.png"))
    Image.fromarray(nrm, "RGB").save(os.path.join(OUT, "HB_Kit_Normal.png"))
    Image.fromarray(emis, "RGB").save(os.path.join(OUT, "HB_Kit_Emis.png"))
    detail_map(os.path.join(OUT, "HB_Detail.png"))
    print("[tex] atlas", W, "ppm", round(ppm, 2), "cells", len(at["items"]), "lit px", lit_px, "→", OUT)


if __name__ == "__main__":
    render(os.path.join(HERE, "layout_kit.json"))
