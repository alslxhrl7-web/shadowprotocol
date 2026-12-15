# -*- coding: utf-8 -*-
"""원경 아틀라스 그리기 — 시스템 Python(PIL, numpy). build_skyline.py 가 쓴 layout_*.json 을 읽어
SK_City / SK_Sign / SK_Lamp 의 BaseColor·Emis·Mask PNG 를 만든다.
창 불빛: 켜진 창 30~45%, 색(따뜻한 백열·전구색 LED·주광 LED·형광·TV 푸른빛), 커튼·블라인드·반쯤 가림, 층·세대마다 다른 무늬.
발광 지도는 sRGB 로 저장(Unity 에서 sRGB 로 읽음) → 값 = 선형 밝기(0~1) × 재질 nits."""
import json, math, os, random, sys, zlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "Assets", "ShadowProtocol", "Art", "Buildings", "Skyline", "Textures"))
FONT = "C:/Windows/Fonts/malgunbd.ttf"
STATS = {}


def s2l(c):
    c = np.asarray(c, dtype=np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def l2s(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


# 빛 색(선형)
WARM = s2l([1.0, .74, .46]); WARM_LED = s2l([1.0, .84, .64]); NEUTRAL = s2l([1.0, .95, .86]); COOL = s2l([.86, .93, 1.0])
FLUO = s2l([.90, 1.0, .96]); TV = s2l([.50, .66, 1.0]); SODIUM = s2l([1.0, .66, .30]); EXIT = s2l([.2, 1.0, .4])


class Canvas:
    def __init__(self, w, h, w_m=None, h_m=None):
        self.w = w; self.h = h
        self.ppx = w / w_m if w_m else 1.0; self.ppy = h / h_m if h_m else 1.0
        self.wm = w_m or w; self.hm = h_m or h
        self.base = np.zeros((h, w, 3), np.float32)     # sRGB 0~1
        self.emis = np.zeros((h, w, 3), np.float32)     # 선형 밝기
        self.smooth = np.full((h, w), .2, np.float32)
        self.metal = np.zeros((h, w), np.float32)
        self.lit_n = 0; self.win_n = 0

    def sl(self, x0, y0, x1, y1):
        """미터(아래 원점) → 배열 조각. 최소 1px"""
        c0 = int(round(x0 * self.ppx)); c1 = int(round(x1 * self.ppx))
        r0 = self.h - int(round(y1 * self.ppy)); r1 = self.h - int(round(y0 * self.ppy))
        if c1 <= c0: c1 = c0 + 1
        if r1 <= r0: r1 = r0 + 1
        c0 = max(0, min(self.w - 1, c0)); c1 = max(c0 + 1, min(self.w, c1))
        r0 = max(0, min(self.h - 1, r0)); r1 = max(r0 + 1, min(self.h, r1))
        return slice(r0, r1), slice(c0, c1)

    def fill(self, x0, y0, x1, y1, base=None, emis=None, smooth=None, add_emis=None):
        r, c = self.sl(x0, y0, x1, y1)
        if base is not None: self.base[r, c] = base
        if emis is not None: self.emis[r, c] = emis
        if add_emis is not None: self.emis[r, c] += add_emis
        if smooth is not None: self.smooth[r, c] = smooth


# ---------------------------------------------------------------- 벽
def wall(cv, col, rnd, grime=.12, floors=None, wash=True, wash_col=SODIUM, wash_k=.08):
    col = np.asarray(col, np.float32)
    h, w = cv.h, cv.w
    nz = np.asarray(rnd.random() * 0 + np.random.default_rng(rnd.randrange(1 << 30)).normal(0, .018, (h, w)), np.float32)
    rng = np.random.default_rng(rnd.randrange(1 << 30))
    # 세로 얼룩(위에서 흘러내림)
    streak = np.ones(w, np.float32)
    for _ in range(max(1, w // 10)):
        x = rng.integers(0, w); ww = rng.integers(1, 4); streak[x:x + ww] *= 1 - rng.uniform(.02, grime)
    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None]   # 0 위 → 1 아래
    grad = 1 - grime * .5 * (1 - yy) ** 3
    cv.base[:] = col[None, None, :] * (1 + nz[..., None]) * streak[None, :, None] * grad[..., None]
    cv.smooth[:] = .2
    if floors:
        for y in floors:
            r, c = cv.sl(0, y - .06, cv.wm, y + .06)
            cv.base[r, c] *= .82
    if wash:
        ym = (np.arange(h, dtype=np.float32)[::-1] + .5) / cv.ppy        # 행 → 높이(m)
        k = wash_k * np.exp(-ym / 4.0)
        mod = 0.6 + 0.4 * np.sin(np.arange(w, dtype=np.float32) / cv.ppx * 0.35 + rnd.random() * 6) ** 2
        cv.emis += (k[:, None, None] * mod[None, :, None]) * np.asarray(wash_col, np.float32)[None, None, :] * np.asarray(col)[None, None, :] * 1.6


# ---------------------------------------------------------------- 창
def pick(rnd, table):
    r = rnd.random(); acc = 0
    for p, v in table:
        acc += p
        if r <= acc: return v
    return table[-1][1]


RES_COLS = [(.33, COOL), (.20, NEUTRAL), (.30, WARM_LED), (.17, WARM)]
OFF_COLS = [(.45, NEUTRAL), (.40, COOL), (.15, FLUO)]
HOTEL_COLS = [(.5, WARM), (.4, WARM_LED), (.1, NEUTRAL)]


def window(cv, x0, y0, x1, y1, st, rnd, frame=(.16, .16, .17), mull=0, transom=False):
    """st: None(꺼짐) 또는 dict(col, b, mode)"""
    cv.win_n += 1
    r, c = cv.sl(x0, y0, x1, y1)
    hh = r.stop - r.start; ww = c.stop - c.start
    if st is None:
        g = .03 + rnd.random() * .03
        cv.base[r, c] = (g * .9, g, g * 1.15)
        cv.smooth[r, c] = .85
        cv.emis[r, c] = 0
        # 하늘·주변 반사 아주 약하게
        if rnd.random() < .25: cv.emis[r, c] += np.asarray(COOL) * .006
    else:
        cv.lit_n += 1
        col = np.asarray(st["col"], np.float32); b = st["b"]; mode = st.get("mode", "open")
        yy = np.linspace(1, 0, hh, dtype=np.float32)[:, None]   # 1 위 → 0 아래
        xx = np.linspace(0, 1, ww, dtype=np.float32)[None, :]
        prof = np.ones((hh, ww), np.float32)
        if mode == "office":
            prof = .78 + .22 * yy + 0 * xx
            if hh > 3: prof[0, :] *= 1.15
        elif mode == "open":
            cx = rnd.uniform(.2, .8)
            prof = .72 + .28 * yy - .15 * np.abs(xx - cx)
        elif mode == "curtain":
            col = col * np.asarray([1.0, .92, .8], np.float32)
            folds = .85 + .15 * (np.arange(ww)[None, :] % 3 == 0)
            prof = .5 * folds * (.9 + .1 * yy)
        elif mode == "blinds":
            rows = (np.arange(hh)[:, None] % 2 == 0)
            prof = np.where(rows, 1.0, .45) * (.85 + .15 * yy) + 0 * xx
            low = rnd.uniform(.0, .6)
            prof = np.where(yy < low, .9 + 0 * xx, prof)
        elif mode == "half":
            f = rnd.uniform(.3, .65)
            left = rnd.random() < .5
            cur = (xx < f) if left else (xx > 1 - f)
            prof = np.where(cur, .42, .75 + .25 * yy)
        elif mode == "tv":
            col = TV * rnd.uniform(.8, 1.1); b = rnd.uniform(.16, .30)
            prof = .8 + .4 * xx * yy
        elif mode == "dim":
            b = rnd.uniform(.08, .18); prof = .7 + .3 * yy + 0 * xx
        cv.base[r, c] = np.clip(np.asarray([.55, .52, .45]) * (.6 + .4 * b), 0, 1)
        cv.emis[r, c] = col[None, None, :] * (b * prof)[..., None]
        cv.smooth[r, c] = .6
    # 창틀·문살
    if ww >= 4:
        cv.base[r, c.start] = frame; cv.emis[r, c.start] *= .15
        cv.base[r, c.stop - 1] = frame; cv.emis[r, c.stop - 1] *= .15
    if hh >= 4:
        cv.base[r.start, c] = frame; cv.emis[r.start, c] *= .2
    if mull and ww >= 6:
        for k in range(1, mull + 1):
            cc = c.start + int(round(ww * k / (mull + 1)))
            if c.start < cc < c.stop - 1:
                cv.base[r, cc] = frame; cv.emis[r, cc] *= .2
    if transom and hh >= 8:
        rr = r.start + int(hh * .28)
        cv.base[rr, c] = frame; cv.emis[rr, c] *= .2


def res_state(rnd, col=None, lit=.4):
    if rnd.random() > lit: return None
    col = col if col is not None else pick(rnd, RES_COLS)
    mode = pick(rnd, [(.36, "open"), (.28, "curtain"), (.12, "blinds"), (.14, "half"), (.06, "tv"), (.04, "dim")])
    return dict(col=col, b=rnd.uniform(.45, 1.0), mode=mode)


# ---------------------------------------------------------------- 무늬(외벽)
def floor_list(p, h_m):
    fh = p.get("fh", 3.5); gf = p.get("gf", 0.0); top = p.get("top", 1.0)
    ys = []; y = gf
    while y + fh <= h_m - top + 1e-3:
        ys.append(y); y += fh
    return ys, fh, gf


def office_floor_states(rnd, n, lit):
    """한 층의 칸별 상태: 꺼진 층 / 일부 / 전부. lit 는 목표 비율"""
    r = rnd.random()
    pd = max(.2, .85 - lit * 1.3)       # 꺼진 층 확률
    pf = max(.05, lit * .45)            # 다 켜진 층
    col = pick(rnd, OFF_COLS)
    b = rnd.uniform(.55, .9)
    out = [None] * n
    if r < pd:
        for i in range(n):
            if rnd.random() < .05: out[i] = dict(col=WARM_LED, b=rnd.uniform(.15, .35), mode="open")
        return out, "dark"
    if r < pd + pf:
        for i in range(n):
            if rnd.random() < .9: out[i] = dict(col=col, b=b * rnd.uniform(.9, 1.05), mode="blinds" if rnd.random() < .18 else "office")
        return out, "full"
    runs = rnd.randint(1, 2)
    for _ in range(runs):
        L = max(1, int(n * rnd.uniform(.2, .55))); s = rnd.randint(0, max(0, n - L))
        for i in range(s, s + L):
            out[i] = dict(col=col, b=b * rnd.uniform(.88, 1.05), mode="blinds" if rnd.random() < .2 else "office")
    return out, "part"


def exit_dots(cv, x0, y, x1, rnd):
    for _ in range(rnd.randint(0, 2)):
        x = rnd.uniform(x0, x1)
        r, c = cv.sl(x, y + 2.0, x + .15, y + 2.15)
        cv.emis[r, c] += EXIT * .5


def lobby(cv, gf, rnd, bw=2.0, col=None, b=.9):
    n = max(1, int(round(cv.wm / bw)))
    col = col if col is not None else pick(rnd, [(.6, NEUTRAL), (.4, WARM_LED)])
    for i in range(n):
        x0 = i * cv.wm / n; x1 = (i + 1) * cv.wm / n
        on = rnd.random() < .85
        window(cv, x0 + .05, .15, x1 - .05, gf - .6, dict(col=col, b=b * rnd.uniform(.85, 1.0), mode="office") if on else None, rnd, transom=True)
    cv.fill(0, gf - .6, cv.wm, gf, base=(.12, .12, .13), emis=0)


def st_curtain(cv, p, rnd):
    wall(cv, p.get("wall", [.1, .12, .15]), rnd, grime=.05, wash=False)
    cv.smooth[:] = .55
    ys, fh, gf = floor_list(p, cv.hm)
    n = max(1, int(round(cv.wm / p.get("bw", 1.5)))); bw = cv.wm / n
    lit = p.get("lit", .4)
    if gf > 0: lobby(cv, gf, rnd)
    for y in ys:
        sts, kind = office_floor_states(rnd, n, lit)
        for i in range(n):
            window(cv, i * bw, y + .95, (i + 1) * bw, y + fh - .05, sts[i], rnd, frame=(.2, .22, .25))
        cv.fill(0, y, cv.wm, y + .95, base=np.asarray(p.get("wall", [.1, .12, .15])) * .9, smooth=.6)
        if kind == "dark": exit_dots(cv, 0, y, cv.wm, rnd)


def st_podium(cv, p, rnd):
    wall(cv, p.get("wall", [.12, .14, .17]), rnd, grime=.05, wash=False)
    gf = p.get("gf", 6.0)
    lobby(cv, gf, rnd, bw=2.5, b=.95)
    ys, fh, _ = floor_list(dict(p, gf=gf), cv.hm)
    n = max(1, int(round(cv.wm / p.get("bw", 1.5)))); bw = cv.wm / n
    for y in ys:
        sts, kind = office_floor_states(rnd, n, p.get("lit", .5))
        for i in range(n): window(cv, i * bw, y + .9, (i + 1) * bw, y + fh - .05, sts[i], rnd, frame=(.2, .22, .25))


def st_ribbon(cv, p, rnd):
    ys, fh, gf = floor_list(p, cv.hm)
    wall(cv, p.get("wall", [.55, .53, .5]), rnd, floors=ys)
    n = max(1, int(round(cv.wm / p.get("bw", 1.6)))); bw = cv.wm / n
    lit = p.get("lit", .4)
    if gf > 0 and p.get("ground") == "lobby": lobby(cv, gf, rnd)
    for y in ys:
        sts, kind = office_floor_states(rnd, n, lit)
        for i in range(n):
            window(cv, i * bw + .02, y + 1.05, (i + 1) * bw - .02, y + min(fh - .7, 2.8), sts[i], rnd)
        if kind == "dark": exit_dots(cv, 0, y, cv.wm, rnd)
    # 모서리 기둥
    cv.fill(0, gf, .5, cv.hm, base=np.asarray(p.get("wall", [.55, .53, .5])) * .95, emis=0)
    cv.fill(cv.wm - .5, gf, cv.wm, cv.hm, base=np.asarray(p.get("wall", [.55, .53, .5])) * .95, emis=0)


def st_punched(cv, p, rnd):
    ys, fh, gf = floor_list(p, cv.hm)
    col = p.get("wall", [.5, .48, .45])
    wall(cv, col, rnd, floors=ys)
    bw = p.get("bw", 2.0); n = max(1, int((cv.wm - .8) // bw)); m0 = (cv.wm - n * bw) / 2
    wf, hf = p.get("win", [.55, .5])
    use = p.get("use", "office"); lit = p.get("lit", .4)
    if gf > 0:
        if p.get("ground") == "store": lobby(cv, gf, rnd, bw=2.2, col=pick(rnd, [(.5, COOL), (.5, NEUTRAL)]), b=1.0)
        else: ys = [0.0] + ys if gf >= fh * .9 else ys
    for y in ys:
        if use == "office" or (use == "mix" and rnd.random() < .4):
            sts, kind = office_floor_states(rnd, n, lit)
        else:
            sts = [res_state(rnd, lit=lit) for _ in range(n)]
        for i in range(n):
            x0 = m0 + i * bw + bw * (1 - wf) / 2
            window(cv, x0, y + fh * .32, x0 + bw * wf, y + fh * .32 + fh * hf, sts[i], rnd, mull=1 if bw * wf > 1.6 else 0)


def st_hotel(cv, p, rnd):
    ys, fh, gf = floor_list(p, cv.hm)
    col = p.get("wall", [.55, .5, .44])
    wall(cv, col, rnd, floors=ys)
    bw = p.get("bw", 4.0); n = max(1, int((cv.wm - .6) // bw)); m0 = (cv.wm - n * bw) / 2
    lit = p.get("lit", .45)
    if gf > 0: lobby(cv, gf, rnd, bw=3.0, col=WARM, b=.95)
    for y in ys:
        for i in range(n):
            st = None
            if rnd.random() < lit:
                st = dict(col=pick(rnd, HOTEL_COLS), b=rnd.uniform(.5, 1.0), mode=pick(rnd, [(.55, "curtain"), (.22, "open"), (.13, "half"), (.1, "tv")]))
            x0 = m0 + i * bw + bw * .2
            window(cv, x0, y + .75, x0 + bw * .6, y + .75 + min(1.75, fh - 1.0), st, rnd, mull=1)
            if st is None and rnd.random() < .5:       # 닫힌 커튼(빛 없이 천 색)
                r, c = cv.sl(x0 + .1, y + .8, x0 + bw * .6 - .1, y + 2.4)
                cv.base[r, c] = (.22, .18, .15)


def st_apt_front(cv, p, rnd):
    ys, fh, gf = floor_list(dict(p, gf=0.0, top=1.6), cv.hm)
    col = p.get("wall", [.76, .73, .66]); acc = p.get("accent", [.42, .3, .24])
    wall(cv, col, rnd, floors=ys, grime=.10)
    uw = p.get("uw", 8.0); n = max(1, int(round((cv.wm - 1.2) / uw))); uw = (cv.wm - 1.2) / n; m0 = .6
    lit = p.get("lit", .4)
    # 양끝 색띠 + 꼭대기 띠
    cv.fill(0, 0, .6, cv.hm, base=acc); cv.fill(cv.wm - .6, 0, cv.wm, cv.hm, base=acc)
    cv.fill(0, cv.hm - 1.6, cv.wm, cv.hm, base=acc)
    for fi, y in enumerate(ys):
        for i in range(n):
            x = m0 + i * uw
            hh = rnd.random()
            col_u = pick(rnd, RES_COLS)
            on = rnd.random() < lit * 1.15
            liv = bed = None
            if on:
                k = pick(rnd, [(.45, "liv"), (.30, "both"), (.15, "bed"), (.10, "tv")])
                if k in ("liv", "both"): liv = dict(col=col_u, b=rnd.uniform(.5, 1.0), mode=pick(rnd, [(.45, "open"), (.25, "curtain"), (.15, "half"), (.15, "blinds")]))
                if k in ("bed", "both"): bed = dict(col=pick(rnd, RES_COLS), b=rnd.uniform(.35, .85), mode=pick(rnd, [(.4, "curtain"), (.3, "open"), (.3, "blinds")]))
                if k == "tv": liv = dict(col=TV, b=.25, mode="tv")
            window(cv, x + .3, y + .12, x + uw * .58, y + fh - .32, liv, rnd, frame=(.7, .7, .68), mull=3, transom=False)
            window(cv, x + uw * .64, y + .5, x + uw - .3, y + fh - .32, bed, rnd, frame=(.7, .7, .68), mull=1)
            # 난간 가로대
            r, c = cv.sl(x + .3, y + .95, x + uw * .58, y + 1.05)
            cv.base[r, c] = (.6, .6, .58); cv.emis[r, c] *= .3
            # 세대 사이 벽
    STATS.setdefault("apt", []).append(cv.lit_n / max(1, cv.win_n))


def st_apt_back(cv, p, rnd):
    ys, fh, gf = floor_list(dict(p, gf=0.0, top=1.6), cv.hm)
    col = p.get("wall", [.76, .73, .66]); acc = p.get("accent", [.42, .3, .24])
    wall(cv, col, rnd, floors=ys, grime=.14)
    cv.fill(0, cv.hm - 1.6, cv.wm, cv.hm, base=acc)
    cores = [cv.wm * .33, cv.wm * .67]
    lamp_dx = 5.5
    for fi, y in enumerate(ys):
        # 복도 개구부(어두운 안쪽)
        r, c = cv.sl(.6, y + 1.15, cv.wm - .6, y + fh - .25)
        cv.base[r, c] = (.05, .05, .055); cv.smooth[r, c] = .2
        floor_dark = rnd.random() < .06
        x = .6 + rnd.uniform(1, 3)
        while x < cv.wm - 1:
            if any(abs(x - cc) < 2.0 for cc in cores): x += lamp_dx; continue
            on = (not floor_dark) and rnd.random() < .88
            if on:
                bcol = COOL if rnd.random() < .75 else WARM_LED
                b = rnd.uniform(.75, 1.0)
                # 천장 등
                rr, cc_ = cv.sl(x - .3, y + fh - .45, x + .3, y + fh - .3)
                cv.emis[rr, cc_] = bcol * b
                # 등빛 번짐(복도 안 벽·문)
                rr, cc_ = cv.sl(x - 2.2, y + 1.15, x + 2.2, y + fh - .45)
                hh = rr.stop - rr.start; ww = cc_.stop - cc_.start
                gx = np.exp(-((np.linspace(-1, 1, ww)) ** 2) * 2.2)[None, :]
                gy = np.linspace(1, .6, hh)[:, None]
                cv.emis[rr, cc_] += (gx * gy)[..., None] * bcol * b * .16
                # 난간 위 턱이 밝음
                rr, cc_ = cv.sl(x - 2.0, y + 1.05, x + 2.0, y + 1.17)
                cv.emis[rr, cc_] += bcol * b * .08
            # 부엌 작은 창(복도 안)
            if rnd.random() < .28:
                kx = x + 1.8
                window(cv, kx, y + 1.5, kx + .9, y + 2.1, dict(col=pick(rnd, RES_COLS), b=rnd.uniform(.3, .6), mode="open"), rnd)
            x += lamp_dx
    # 계단실(층마다 불 켜짐)
    for cc in cores:
        cv.fill(cc - 1.5, 0, cc + 1.5, cv.hm - 1.6, base=np.asarray(col) * .92, emis=0)
        for y in ys:
            window(cv, cc - .8, y + fh * .55, cc + .8, y + fh * .55 + 1.0, dict(col=COOL, b=rnd.uniform(.5, .7), mode="office"), rnd, mull=1)
    # 1층 현관 유리
    for cc in [cv.wm * .25, cv.wm * .75]:
        window(cv, cc - 1.5, .1, cc + 1.5, 2.4, dict(col=WARM_LED, b=.8, mode="office"), rnd, mull=2)


def st_apt_side(cv, p, rnd):
    ys, fh, gf = floor_list(dict(p, gf=0.0, top=1.6), cv.hm)
    col = p.get("wall", [.76, .73, .66]); acc = p.get("accent", [.42, .3, .24])
    wall(cv, col, rnd, floors=None, grime=.12)
    # 크게 칠한 색면(세로 띠 + 기울어진 띠)
    cv.fill(cv.wm * .62, cv.hm * .35, cv.wm * .78, cv.hm - 1.6, base=acc)
    cv.fill(0, cv.hm - 1.6, cv.wm, cv.hm, base=acc)
    for y in ys:
        for x in (1.0, cv.wm - 2.0):
            st = res_state(rnd, lit=.32)
            window(cv, x, y + 1.0, x + .9, y + 2.2, st, rnd, frame=(.7, .7, .68))


def st_shops(cv, p, rnd):
    ys, fh, gf = floor_list(p, cv.hm)
    wall(cv, p.get("wall", [.52, .44, .38]), rnd, floors=ys, grime=.18)
    bw = p.get("bw", 2.2); n = max(1, int(round(cv.wm / bw))); bw = cv.wm / n
    # 1층 가게: 밝은 유리
    for i in range(n):
        col = COOL if i < n // 2 else NEUTRAL
        window(cv, i * bw + .05, .1, (i + 1) * bw - .05, gf - 1.5, dict(col=col, b=rnd.uniform(.85, 1.0), mode="office"), rnd, transom=True)
    film = [s2l(c) for c in ([1, .85, .1], [.95, .15, .1], [.15, .35, 1], [1, 1, 1], [.1, .8, .3], [1, .4, .8])]
    for fi, y in enumerate(ys):
        on = rnd.random() < p.get("lit", .75)
        base_col = FLUO if rnd.random() < .6 else COOL
        fc = film[rnd.randrange(len(film))]
        for i in range(n):
            x0 = i * bw + .05; x1 = (i + 1) * bw - .05
            window(cv, x0, y + .8, x1, y + fh - .25, dict(col=base_col, b=rnd.uniform(.6, .85), mode="office") if on else None, rnd)
            # 창 글씨 시트(색 덩어리)
            yy0 = y + 1.0; yy1 = y + fh - .55
            k = 0
            while k < 3:
                if rnd.random() < .7:
                    wx0 = rnd.uniform(x0 + .1, x1 - .5); wx1 = min(x1 - .1, wx0 + rnd.uniform(.3, .9))
                    wy0 = rnd.uniform(yy0, yy1 - .35); wy1 = wy0 + rnd.uniform(.25, .5)
                    r, c = cv.sl(wx0, wy0, wx1, wy1)
                    cv.base[r, c] = l2s(fc)
                    cv.emis[r, c] = fc * (.75 if on else .02)
                k += 1


def st_industrial(cv, p, rnd):
    col = np.asarray(p.get("wall", [.3, .38, .46]), np.float32)
    wall(cv, col, rnd, grime=.22, wash_k=.04)
    # 골판 세로줄
    period = max(2, int(round(.5 * cv.ppx)))
    stripes = (np.arange(cv.w) % period) < period // 2
    cv.base[:, stripes] *= .86
    cv.fill(0, 0, cv.wm, 1.2, base=(.40, .40, .38), emis=None)
    h = cv.hm
    # 높은 창 띠
    n = max(1, int(cv.wm // 3.0)); bw = cv.wm / n
    i = 0
    while i < n:
        L = rnd.randint(2, 6); on = rnd.random() < .5
        b = rnd.uniform(.22, .4)
        for k in range(i, min(n, i + L)):
            window(cv, k * bw + .1, h - 3.6, (k + 1) * bw - .1, h - 2.3, dict(col=FLUO, b=b, mode="office") if on else None, rnd)
        i += L
    # 큰 문 + 사람 문 + 등
    nd = int(p.get("doors", 3))
    for d in range(nd):
        cx = cv.wm * (d + .5) / nd
        r, c = cv.sl(cx - 3.0, 0, cx + 3.0, 6.2)
        cv.base[r, c] = (.22, .23, .24)
        for yy in np.arange(.4, 6.0, .6):
            rr, cc = cv.sl(cx - 3.0, yy, cx + 3.0, yy + .05); cv.base[rr, cc] = (.15, .15, .16)
        if rnd.random() < .3:   # 열린 문: 안쪽 불빛
            r, c = cv.sl(cx - 2.8, 0, cx + 2.8, 5.0); cv.emis[r, c] = FLUO * .45; cv.base[r, c] = (.4, .4, .38)
        px = cx + 4.2
        r, c = cv.sl(px, 0, px + 1.0, 2.1); cv.base[r, c] = (.18, .18, .19)
        r, c = cv.sl(px + .2, 2.4, px + .8, 2.7); cv.emis[r, c] = SODIUM * 1.0
        rr, cc = cv.sl(px - 1.5, 0, px + 2.5, 2.4)
        hh = rr.stop - rr.start; ww = cc.stop - cc.start
        g = np.exp(-(np.linspace(-1.2, 1.2, ww)[None, :] ** 2) * 1.5) * np.linspace(.6, 1, hh)[:, None]
        cv.emis[rr, cc] += g[..., None] * SODIUM * .12


def st_sawglass(cv, p, rnd):
    cv.base[:] = (.05, .06, .07); cv.smooth[:] = .8
    n = max(1, int(cv.wm // 1.2)); bw = cv.wm / n
    i = 0
    while i < n:
        L = rnd.randint(6, 20); on = rnd.random() < p.get("lit", .5)
        b = rnd.uniform(.25, .5)
        for k in range(i, min(n, i + L)):
            for j in range(int(cv.hm // 1.0)):
                window(cv, k * bw, j * 1.0 + .1, (k + 1) * bw, (j + 1) * 1.0, dict(col=FLUO, b=b * rnd.uniform(.85, 1.0), mode="office") if on else None, rnd, frame=(.2, .2, .21))
        i += L


def st_panel(cv, p, rnd):
    col = np.asarray(p.get("wall", [.8, .8, .78]), np.float32)
    wall(cv, col, rnd, grime=.10, wash_k=.05)
    for y in np.arange(1.0, cv.hm, 1.0):
        r, c = cv.sl(0, y, cv.wm, y + .06); cv.base[r, c] *= .85
    for x in np.arange(12, cv.wm, 12):
        r, c = cv.sl(x, 0, x + .08, cv.hm); cv.base[r, c] *= .8
    if p.get("ground") == "dock":
        x = 2.5
        while x < cv.wm - 18:
            r, c = cv.sl(x - .2, .9, x + 3.2, 4.4); cv.base[r, c] = (.03, .03, .03)
            r, c = cv.sl(x, 1.1, x + 3.0, 4.2)
            if rnd.random() < .3:
                cv.base[r, c] = (.5, .5, .48); cv.emis[r, c] = COOL * rnd.uniform(.4, .7)
            else:
                cv.base[r, c] = (.42, .44, .46)
                for yy in np.arange(1.3, 4.2, .45):
                    rr, cc = cv.sl(x, yy, x + 3.0, yy + .05); cv.base[rr, cc] = (.3, .32, .34)
            x += 5.0
    # 환기구
    for _ in range(int(cv.wm // 15)):
        vx = rnd.uniform(2, cv.wm - 3); vy = rnd.uniform(cv.hm * .5, cv.hm - 3)
        r, c = cv.sl(vx, vy, vx + 1.2, vy + 1.2); cv.base[r, c] = (.35, .36, .37)


def st_ship_accom(cv, p, rnd):
    ys, fh, gf = floor_list(dict(p, gf=0.0, top=.5), cv.hm)
    wall(cv, p.get("wall", [.84, .84, .81]), rnd, floors=ys, grime=.2, wash=False)
    n = max(1, int(cv.wm // 2.0)); bw = cv.wm / n
    for y in ys:
        for i in range(n):
            if rnd.random() < .12: continue
            st = dict(col=pick(rnd, [(.5, WARM_LED), (.3, COOL), (.2, WARM)]), b=rnd.uniform(.4, .85),
                      mode=pick(rnd, [(.5, "curtain"), (.3, "open"), (.2, "blinds")])) if rnd.random() < p.get("lit", .5) else None
            x0 = i * bw + bw * .25
            window(cv, x0, y + 1.0, x0 + bw * .5, y + 1.8, st, rnd, frame=(.5, .5, .5))
            # 녹물 줄
            r, c = cv.sl(x0 + .2, y + .2, x0 + .3, y + 1.0); cv.base[r, c] *= np.asarray([.85, .7, .6])


def st_bridge(cv, p, rnd):
    wall(cv, p.get("wall", [.84, .84, .81]), rnd, grime=.1, wash=False)
    n = max(1, int(cv.wm // 1.2)); bw = cv.wm / n
    for i in range(n):
        st = dict(col=s2l([.4, 1.0, .7]), b=rnd.uniform(.05, .12), mode="open") if rnd.random() < .35 else None
        window(cv, i * bw + .05, 1.0, (i + 1) * bw - .05, 2.5, st, rnd, frame=(.1, .1, .1))


def st_crown(cv, p, rnd):
    wall(cv, p.get("wall", [.08, .1, .12]), rnd, grime=.03, wash=False)
    cv.smooth[:] = .7
    n = max(1, int(round(cv.wm / p.get("bw", 1.5)))); bw = cv.wm / n
    for i in range(n):
        window(cv, i * bw, .4, (i + 1) * bw, cv.hm - .6, dict(col=COOL, b=.06, mode="dim") if rnd.random() < .15 else None, rnd, frame=(.15, .17, .2))
    cv.fill(0, cv.hm - .5, cv.wm, cv.hm - .2, base=(.8, .85, .9), emis=COOL * .9)


def st_louver(cv, p, rnd):
    wall(cv, [.30, .31, .32], rnd, grime=.15, wash=False)
    for y in np.arange(.2, cv.hm - .2, .25):
        r, c = cv.sl(0, y, cv.wm, y + .1); cv.base[r, c] *= .55
    cv.fill(0, cv.hm - .3, cv.wm, cv.hm, base=(.36, .37, .38))


FACADE = dict(curtain=st_curtain, podium=st_podium, ribbon=st_ribbon, punched=st_punched, hotel=st_hotel, apt_front=st_apt_front,
              apt_back=st_apt_back, apt_side=st_apt_side, shops=st_shops, industrial=st_industrial, sawglass=st_sawglass,
              panel=st_panel, ship_accom=st_ship_accom, bridge=st_bridge, crown=st_crown, louver=st_louver)


# ---------------------------------------------------------------- 고정 칸
def text_mask(text, w, h, vertical=False, margin=.12):
    img = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(img)
    if not text: return np.zeros((h, w), np.float32)
    if vertical:
        chars = list(text.replace(" ", ""))
        cs = int(min(w * (1 - 2 * margin), h * (1 - 2 * margin) / len(chars)))
        cs = max(cs, 6)
        f = ImageFont.truetype(FONT, cs)
        total = cs * len(chars)
        y = (h - total) // 2
        for ch in chars:
            bb = d.textbbox((0, 0), ch, font=f)
            d.text(((w - (bb[2] - bb[0])) // 2 - bb[0], y - bb[1] + (cs - (bb[3] - bb[1])) // 2), ch, fill=255, font=f)
            y += cs
    else:
        size = int(h * (1 - 2 * margin))
        while size > 6:
            f = ImageFont.truetype(FONT, size)
            bb = d.textbbox((0, 0), text, font=f)
            if bb[2] - bb[0] <= w * (1 - 2 * margin * .6): break
            size -= 1
        bb = d.textbbox((0, 0), text, font=f)
        d.text(((w - (bb[2] - bb[0])) // 2 - bb[0], (h - (bb[3] - bb[1])) // 2 - bb[1]), text, fill=255, font=f)
    return np.asarray(img, np.float32) / 255.0


def fx_text(cv, p, rnd):
    fg = np.asarray(p["fg"], np.float32); bg = np.asarray(p["bg"], np.float32)
    m = text_mask(p["text"], cv.w, cv.h, p.get("vertical", False))
    mode = p.get("mode", "channel")
    if mode == "box":
        cv.base[:] = bg; cv.emis[:] = s2l(bg) * .85
        cv.base[:] = cv.base * (1 - m[..., None]) + fg * m[..., None]
        lum = float(np.dot(fg, [.3, .5, .2]))
        cv.emis[:] = cv.emis * (1 - m[..., None]) + (s2l(fg) * (.9 if lum > .5 else .25))[None, None, :] * m[..., None]
        b = max(1, cv.w // 120)
        for s in (slice(0, b), slice(cv.h - b, cv.h)):
            cv.base[s, :] = (.08, .08, .09); cv.emis[s, :] = 0
        for s in (slice(0, b), slice(cv.w - b, cv.w)):
            cv.base[:, s] = (.08, .08, .09); cv.emis[:, s] = 0
    else:
        img = Image.fromarray((m * 255).astype(np.uint8))
        glow = np.asarray(img.filter(ImageFilter.GaussianBlur(max(1.5, cv.h * .06))), np.float32) / 255.0
        cv.base[:] = (.04, .04, .045); cv.smooth[:] = .3
        cv.base[:] = cv.base * (1 - m[..., None]) + fg * m[..., None]
        cv.emis[:] = s2l(fg)[None, None, :] * (m[..., None] * 1.0 + glow[..., None] * .07)   # 바탕 번짐은 약하게(나머지는 블룸)


def fx_paint_text(cv, p, rnd):
    fg = np.asarray(p["fg"], np.float32); bg = np.asarray(p["bg"], np.float32)
    wall(cv, bg, rnd, grime=.15, wash=False)
    m = text_mask(p["text"], cv.w, cv.h, False, .15)
    cv.base[:] = cv.base * (1 - m[..., None]) + fg * m[..., None]


def fx_swatch(cv, p, rnd):
    cv.base[:] = p["rgb"]; cv.emis[:] = np.asarray(p["emis"], np.float32)
    cv.smooth[:] = p.get("smooth", .25); cv.metal[:] = p.get("metal", 0)


def fx_hull(cv, p, rnd):
    yb, yd = p["ybot"], p["ydeck"]
    H = yd - yb
    rows = (np.arange(cv.h)[::-1] + .5) / cv.h * H + yb     # 행 → 높이
    navy = np.asarray([.05, .07, .11]); red = np.asarray([.32, .07, .05])
    rng = np.random.default_rng(rnd.randrange(1 << 30))
    for i, y in enumerate(rows):
        cv.base[i, :] = red if y < .5 else ((.03, .03, .03) if y < .9 else navy)
    cv.base *= (1 + rng.normal(0, .03, (cv.h, cv.w, 1))).astype(np.float32)
    # 녹물 줄(배수구 아래)
    for _ in range(40):
        x = rng.integers(0, cv.w); L = rng.integers(cv.h // 6, cv.h // 2)
        top = int(cv.h * (1 - (5.4 - yb) / H))
        cv.base[top:top + L, x:x + 2] = cv.base[top:top + L, x:x + 2] * .6 + np.asarray([.22, .1, .05]) * .4
    # 갑판 끝선(흰)
    cv.base[0:2, :] = (.75, .75, .72)
    # 배 이름(뱃머리 쪽): 우현 u≈0.82, 좌현 u≈0.18
    tw = int(cv.w * .2); th = int(cv.h * .2)
    m = text_mask(p["text"], tw, th, False, .05)
    cx = int(cv.w * (.80 if p["side"] == "s" else .20))
    y0 = int(cv.h * (1 - (4.6 - yb) / H))
    sl = (slice(y0, y0 + th), slice(cx - tw // 2, cx - tw // 2 + tw))
    cv.base[sl] = cv.base[sl] * (1 - m[..., None]) + np.asarray([.85, .85, .82]) * m[..., None]
    # 흘수 표시(작은 흰 눈금)
    for u in (.06, .5, .94):
        x = int(cv.w * u)
        for k in range(6):
            yy = int(cv.h * (1 - (k * .5 - .5 - yb) / H))
            cv.base[max(0, yy - 1):yy, x:x + 3] = (.8, .8, .8)
    cv.smooth[:] = .3


CTR = [[.55, .12, .08], [.12, .30, .55], [.15, .40, .22], [.62, .62, .60], [.60, .42, .10], [.75, .75, .72], [.08, .10, .25], [.45, .20, .10],
       [.20, .45, .50], [.35, .35, .36], [.70, .30, .10], [.12, .12, .12]]


def ctr_color(rng):
    c = np.asarray(CTR[rng.integers(0, len(CTR))], np.float32)
    return np.clip(c * rng.uniform(.75, 1.05), 0, 1)


def fx_ctr_side(cv, p, rnd):
    rng = np.random.default_rng(p["seed"])
    t = p["tiers"]
    for k in range(t):
        r0 = int(cv.h * k / t); r1 = int(cv.h * (k + 1) / t)
        c = ctr_color(rng)
        cv.base[r0:r1, :] = c
        stripes = (np.arange(cv.w) % 3) == 0
        cv.base[r0:r1, stripes] *= .75
        cv.base[r0, :] = (.05, .05, .05)
        cv.base[r1 - 1, :] *= .6
        if rng.random() < .45:   # 바랜 표시 칸
            a = rng.integers(10, cv.w - 40)
            cv.base[r0 + 4:r1 - 5, a:a + rng.integers(14, 34)] = cv.base[r0 + 4:r1 - 5, a:a + 1] * .3 + .6
    cv.base *= (1 + rng.normal(0, .04, (cv.h, cv.w, 1))).astype(np.float32)
    cv.smooth[:] = .3


def fx_ctr_end(cv, p, rnd):
    rng = np.random.default_rng(p["seed"])
    t = p["tiers"]; n = p["cols"]
    for k in range(t):
        r0 = int(cv.h * k / t); r1 = int(cv.h * (k + 1) / t)
        for j in range(n):
            c0 = int(cv.w * j / n); c1 = int(cv.w * (j + 1) / n)
            cv.base[r0:r1, c0:c1] = ctr_color(rng)
            cv.base[r0:r1, c0] = (.04, .04, .04)
            for q in (.3, .45, .55, .7):
                cc = c0 + int((c1 - c0) * q); cv.base[r0:r1, cc] *= .55
        cv.base[r0, :] = (.04, .04, .04)
    cv.smooth[:] = .3


def fx_ctr_top(cv, p, rnd):
    rng = np.random.default_rng(p["seed"])
    for j in range(6):
        c0 = int(cv.w * j / 6); c1 = int(cv.w * (j + 1) / 6)
        cv.base[:, c0:c1] = ctr_color(rng) * .7
        cv.base[:, c0] = (.03, .03, .03)
    cv.smooth[:] = .25


def fx_tank(cv, p, rnd):
    wall(cv, [.68, .68, .65], rnd, grime=.25, wash=False)
    for y in np.linspace(0, cv.h, 9)[1:-1]:
        cv.base[int(y), :] *= .85
    # 위쪽 녹 얼룩
    rng = np.random.default_rng(p["seed"])
    for _ in range(30):
        x = rng.integers(0, cv.w); L = rng.integers(5, cv.h // 2)
        cv.base[0:L, x:x + 1] = cv.base[0:L, x:x + 1] * .7 + np.asarray([.3, .18, .1]) * .3
    cv.smooth[:] = .35


def fx_chimney(cv, p, rnd):
    rng = np.random.default_rng(7)
    if p["banded"]:
        wall(cv, [.8, .78, .74], rnd, grime=.25, wash=False)
        for k in range(7):
            if k % 2 == 0:
                r0 = int(cv.h * k / 7); r1 = int(cv.h * (k + 1) / 7)
                cv.base[r0:r1, :] = cv.base[r0:r1, :] * 0 + np.asarray([.52, .09, .06]) * (1 + rng.normal(0, .03, (r1 - r0, cv.w, 1)))
    else:
        wall(cv, [.50, .49, .46], rnd, grime=.3, wash=False)
        for k in range(3):
            r0 = int(cv.h * k * .05); r1 = int(cv.h * (k + 1) * .05)
            cv.base[r0:r1, :] = (.52, .09, .06) if k % 2 == 0 else (.8, .78, .74)
    # 꼭대기 그을음
    top = int(cv.h * .04)
    cv.base[:top] *= np.linspace(.3, 1, top)[:, None, None]
    cv.smooth[:] = .2


FIXED = dict(text=fx_text, paint_text=fx_paint_text, swatch=fx_swatch, hull=fx_hull, ctr_side=fx_ctr_side, ctr_end=fx_ctr_end,
             ctr_top=fx_ctr_top, tank=fx_tank, chimney=fx_chimney)


# ---------------------------------------------------------------- 만들기
def render(layout_path, prefix):
    L = json.load(open(layout_path, encoding="utf-8"))
    W, H, pad = L["W"], L["H"], L["pad"]
    base = np.zeros((H, W, 3), np.uint8); emis = np.zeros((H, W, 3), np.uint8); mask = np.zeros((H, W, 4), np.uint8)
    base[:] = 40; mask[..., 1] = 255; mask[..., 3] = 50
    lit_tot = 0; win_tot = 0
    for it in L["items"]:
        x, y, w, h = it["rect"]
        p = it.get("params", {})
        seed = zlib.crc32(it["key"].encode("utf-8")) + (int(p["seed"]) * 7919 if "seed" in p else 0)
        rnd = random.Random(seed ^ 0x5EED)
        if it["kind"] == "facade":
            cv = Canvas(w, h, it["w_m"], it["h_m"])
            fn = FACADE.get(it["style"]) or FIXED.get(it["style"])
        else:
            cv = Canvas(w, h, w / 8.0, h / 8.0)
            fn = FIXED[it["style"]]
        fn(cv, p, rnd)
        lit_tot += cv.lit_n; win_tot += cv.win_n
        if it["kind"] == "facade" and cv.win_n > 0:
            STATS.setdefault("faces", []).append((it["key"], it["style"], cv.win_n, round(cv.lit_n / cv.win_n, 2)))
        r0 = H - (y + h)
        b8 = (np.clip(cv.base, 0, 1) * 255 + .5).astype(np.uint8)
        e8 = (l2s(cv.emis) * 255 + .5).astype(np.uint8)
        m8 = np.zeros((h, w, 4), np.uint8)
        m8[..., 0] = (np.clip(cv.metal, 0, 1) * 255).astype(np.uint8); m8[..., 1] = 255
        m8[..., 3] = (np.clip(cv.smooth, 0, 1) * 255).astype(np.uint8)
        for arr, src in ((base, b8), (emis, e8), (mask, m8)):
            arr[r0:r0 + h, x:x + w] = src
            # 여백을 가장자리 색으로(밉맵 번짐 막기)
            arr[max(0, r0 - pad):r0, x:x + w] = src[0:1]
            arr[r0 + h:r0 + h + pad, x:x + w] = src[-1:]
            arr[max(0, r0 - pad):r0 + h + pad, max(0, x - pad):x] = arr[max(0, r0 - pad):r0 + h + pad, x:x + 1]
            arr[max(0, r0 - pad):r0 + h + pad, x + w:x + w + pad] = arr[max(0, r0 - pad):r0 + h + pad, x + w - 1:x + w]
    os.makedirs(OUT, exist_ok=True)
    Image.fromarray(base).save(os.path.join(OUT, f"{prefix}_BaseColor.png"))
    Image.fromarray(emis).save(os.path.join(OUT, f"{prefix}_Emis.png"))
    Image.fromarray(mask, "RGBA").save(os.path.join(OUT, f"{prefix}_Mask.png"))
    print(f"[atlas] {prefix}: {len(L['items'])} 칸, 창 {win_tot}, 켜진 창 {lit_tot} ({lit_tot / max(1, win_tot) * 100:.1f}%)")
    return lit_tot, win_tot


if __name__ == "__main__":
    render(os.path.join(HERE, "layout_city.json"), "SK_City")
    render(os.path.join(HERE, "layout_sign.json"), "SK_Sign")
    render(os.path.join(HERE, "layout_lamp.json"), "SK_Lamp")
    with open(os.path.join(HERE, "atlas_stats.json"), "w", encoding="utf-8") as f:
        json.dump(STATS, f, ensure_ascii=False, indent=0)
