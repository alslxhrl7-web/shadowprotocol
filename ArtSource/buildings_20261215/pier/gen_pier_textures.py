# 부두 배경 텍스처 생성 (파이썬 3.11 + numpy + PIL)
#   python -I gen_pier_textures.py <Art/Buildings/Pier/Textures 폴더> [wall trim ground]
# 결과: Pier_QuayWall / Pier_Trim / Pier_Ground 의 _BaseColor.png, _Normal.png(OpenGL), _Mask.png (R 금속성, G AO, B 0, A 매끈함)
import sys, os
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "props_20261214", "PierCommon"))
import numpy as np
from PIL import Image, ImageDraw
import gen_textures as G          # 어제 화물선·크레인 텍스처 도우미(fbm·drips·painted·normal_map)
sys.path.insert(0, HERE)
import pierbg_layout as L

F32 = np.float32
col = G.col


def layer(h, w, base):
    return dict(rgb=np.ones((h, w, 3), F32) * col(base), h=np.zeros((h, w), F32), smooth=np.full((h, w), 0.2, F32),
                ao=np.ones((h, w), F32), metal=np.zeros((h, w), F32))


def dots(h, w, pts, radius):
    m = np.zeros((h, w), F32)
    G.stamp(m, pts, radius, 1.0, "flat")
    return G.gblur(m, 0.8, 0.8)


# ------------------------------------------------------------------ 안벽 면
def make_wall(out):
    W, H = L.WALL_W, L.WALL_H
    pxm = L.WALL_ULEN * 1000 / W
    span = L.WALL_Y1 - L.WALL_Y0
    row = lambda y: (L.WALL_Y1 - y) / span * H
    rng = np.random.default_rng(5)
    Y = (L.WALL_Y1 - (np.arange(H, dtype=F32) + 0.5) / H * span)[:, None]
    n1 = G.fbm(H, W, 2.4, 1); n2 = G.fbm(H, W, 1.1, 2); n3 = G.fbm(H, W, 2.0, 3, sy=12); n4 = G.fbm(H, W, 0.5, 4)
    A = layer(H, W, (86, 84, 77))
    rgb = A["rgb"] * (0.84 + 0.32 * n1)[..., None] * (0.94 + 0.12 * n2)[..., None]
    hgt = 0.35 * (n2 - 0.5) + 0.25 * (n4 - 0.5)
    ao = np.ones((H, W), F32); smooth = np.full((H, W), 0.16, F32) + 0.06 * n1
    # 거푸집 널 자국(0.4m마다 가로 줄)과 공기 구멍
    for k in range(11):
        ln = G.hline(H, row(L.WALL_Y1 - 0.2 - 0.4 * k), 1.1) * (0.6 + 0.4 * n1)
        hgt -= 0.45 * ln; rgb *= (1 - 0.13 * ln)[..., None]
    pores = G.sstep(0.80, 0.9, G.fbm(H, W, 0.2, 7))
    hgt -= 0.5 * pores; rgb *= (1 - 0.22 * pores)[..., None]
    # 세로 이음(4m마다): 깊은 홈 + 둘레 때
    for x in (0, W / 2):
        j = G.vline(W, x, 2.2) * np.ones((H, 1), F32)
        halo = G.vline(W, x, 16) * (0.4 + 0.6 * n3)
        hgt -= 3.5 * j; rgb *= (1 - 0.6 * j)[..., None]; rgb = G.mix(rgb, (40, 38, 33), 0.3 * halo); ao *= 1 - 0.45 * j
    # 거푸집 긴결 구멍(1m 간격)
    pts = [((i + 0.5) * W / 8, row(y)) for i in range(8) for y in (0.5, -0.1, -0.7)]
    hole = dots(H, W, pts, 5.5)
    G.stamp(hgt, pts, 5.5, -2.2)
    rgb *= (1 - 0.55 * hole)[..., None]; ao *= 1 - 0.35 * hole
    # 물빼기 구멍(u 0.25, 0.75 · y -0.75): 블렌더가 같은 자리에 짧은 관을 단다. 아래로 녹물·물때
    wp = [(W * 0.25, row(-0.75)), (W * 0.75, row(-0.75))]
    ring = dots(H, W, wp, 17); rgb = G.mix(rgb, (48, 34, 24), 0.55 * ring)
    dr = G.drips(H, W, [(x + rng.normal(0, 3), y + 8, row(-1.55) - y, 9) for (x, y) in wp for _ in range(3)], rng)
    rgb = G.mix(rgb, (104, 60, 30), np.clip(dr * 1.3, 0, 1) * 0.5); rgb = G.mix(rgb, (30, 36, 24), G.sstep(0.35, 1, dr) * 0.6)
    smooth += 0.25 * dr
    # 위 모서리에서 흘러내린 때(부두 안벽 윗면 y -0.02, 건너편 y 0.7)·백화
    items = [(rng.uniform(0, W), row(-0.02) + rng.uniform(0, 6), rng.uniform(30, 230), rng.uniform(2, 9)) for _ in range(70)]
    items += [(rng.uniform(0, W), row(0.7) + rng.uniform(0, 6), rng.uniform(30, 160), rng.uniform(2, 8)) for _ in range(40)]
    d1 = G.drips(H, W, items, rng)
    rgb = G.mix(rgb, (38, 36, 31), np.clip(d1, 0, 1) * 0.55)
    d2 = G.drips(H, W, [(rng.uniform(0, W), row(-0.02) + rng.uniform(20, 160), rng.uniform(40, 150), rng.uniform(3, 7)) for _ in range(14)], rng)
    rgb = G.mix(rgb, (150, 148, 138), np.clip(d2, 0, 1) * 0.28)
    # 모서리 보호 앵글 아래 녹물(부두 윗면 바로 아래 띠)
    edge = np.exp(-0.5 * ((Y - (-0.15)) / 0.03) ** 2).astype(F32) * G.sstep(0.5, 0.8, G.fbm(H, W, 1.5, 13, sx=3))
    rgb = G.mix(rgb, (96, 60, 34), edge * 0.3)
    # 물때: 젖은 띠 → 녹조 → 따개비 → 물속
    yb = Y + 0.16 * (n1 - 0.5) + 0.05 * (n2 - 0.5)
    wet = G.sstep(0.70, 1.25, -yb)
    rgb = G.mix(rgb, (34, 37, 30), wet * 0.82); smooth = smooth + (0.5 - smooth) * wet
    alg = np.exp(-0.5 * ((yb + 1.32) / 0.2) ** 2).astype(F32) * (0.35 + 0.65 * n3)
    rgb = G.mix(rgb, (40, 56, 30), alg * 0.6)
    zone = G.sstep(1.34, 1.5, -yb) * (1 - G.sstep(1.7, 1.86, -yb))
    barn = G.sstep(0.56, 0.72, G.fbm(H, W, 0.7, 9)) * zone
    rgb = G.mix(rgb, (128, 124, 108), barn * 0.75); hgt += 2.2 * barn; smooth = smooth + (0.12 - smooth) * barn
    uw = G.sstep(1.66, 1.92, -yb)
    rgb = G.mix(rgb, (11, 17, 15), uw * 0.93); smooth = smooth + (0.3 - smooth) * uw
    A.update(rgb=rgb, h=hgt, smooth=smooth, ao=ao)
    G.save_set(out, "Pier_QuayWall", A, pxm, span * 1000 / H, 1.4)


# ------------------------------------------------------------------ 트림 시트
def concrete(h, w, seed, base=(90, 88, 81)):
    n1 = G.fbm(h, w, 2.3, seed); n2 = G.fbm(h, w, 1.0, seed + 1); st = G.fbm(h, w, 2.0, seed + 2, sy=10)
    A = layer(h, w, base)
    A["rgb"] = A["rgb"] * (0.82 + 0.36 * n1)[..., None] * (0.93 + 0.14 * n2)[..., None]
    A["rgb"] = G.mix(A["rgb"], (44, 42, 36), 0.45 * G.sstep(0.5, 0.95, st))
    pores = G.sstep(0.8, 0.9, G.fbm(h, w, 0.2, seed + 3))
    A["rgb"] *= (1 - 0.25 * pores)[..., None]
    A["h"] = 0.4 * (n2 - 0.5) - 0.5 * pores
    A["smooth"] = (0.15 + 0.08 * n1).astype(F32)
    return A


def make_trim(out):
    S = L.strips(); W = L.ATLAS
    atlas = layer(W, W, (0, 0, 0)); nrm = np.zeros((W, W, 3), F32)
    pxx = L.ULEN * 1000 / W

    def put(name, A, ns=1.5):
        s = S[name]; r0, r1 = s["r0"], s["r1"]
        for k in ("rgb", "h", "smooth", "ao", "metal"): atlas[k][r0:r1] = A[k]
        nrm[r0:r1] = G.normal_map(A["h"], pxx, s["vlen"] * 1000 / (r1 - r0), ns)

    def hh(name): return S[name]["r1"] - S[name]["r0"]

    # 갓돌: 노랑/검정 빗금(1m 주기), 타이어·밧줄에 닳아 콘크리트가 드러남. 띠 위쪽 = 바다 쪽 모서리
    h = hh("curb")
    P = G.painted(h, W, (188, 142, 22), 21, chips=0.9, rust=0.0, dirt=0.55, grain="h", smooth0=0.34, tone=0.12)
    xm = (np.arange(W, dtype=F32) / W * L.ULEN)[None, :]; ym = (np.arange(h, dtype=F32) / h * 0.70)[:, None]
    black = (((xm + ym) % 1.0) < 0.5).astype(F32)
    black = G.gblur(black, 1.2, 1.2)
    P["rgb"] = G.mix(P["rgb"], np.asarray(P["rgb"]) * 0 + col((24, 24, 25)) * (0.8 + 0.4 * G.fbm(h, W, 2.0, 22))[..., None], black)
    C = concrete(h, W, 23)
    wear = np.clip(P["chips"] + 0.55 * np.exp(-0.5 * ((ym - 0.13) / 0.05) ** 2) * G.sstep(0.3, 0.6, G.fbm(h, W, 1.6, 24)), 0, 1).astype(F32)
    for k in ("rgb",): P[k] = P[k] * (1 - wear[..., None]) + C["rgb"] * wear[..., None]
    P["h"] = P["h"] * (1 - wear) + (C["h"] - 0.25) * wear
    P["smooth"] = P["smooth"] * (1 - wear) + C["smooth"] * wear
    P["rgb"] *= (0.78 + 0.1 * G.fbm(h, W, 2.5, 25))[..., None]      # 묵은 때
    put("curb", P)
    put("concrete", concrete(hh("concrete"), W, 31))
    # 주철(검은 도장, 녹)
    h = hh("iron")
    P = G.painted(h, W, (27, 28, 31), 41, chips=0.6, rust=1.0, dirt=0.4, smooth0=0.5, tone=0.14)
    cast = G.fbm(h, W, 0.6, 42); P["h"] = P["h"] + 0.25 * (cast - 0.5)
    rng = np.random.default_rng(43)
    d = G.drips(h, W, [(rng.uniform(0, W), rng.uniform(0, h * 0.5), rng.uniform(20, 90), rng.uniform(2, 5)) for _ in range(40)], rng)
    G.add_rust_drips(P, d, 0.6)
    P["metal"] = (0.25 * P["chips"]).astype(F32)
    put("iron", P)
    h = hh("iron_yellow")
    P = G.painted(h, W, (186, 138, 20), 51, chips=0.85, rust=1.0, dirt=0.5, smooth0=0.42, tone=0.12)
    P["h"] = P["h"] + 0.25 * (G.fbm(h, W, 0.6, 52) - 0.5)
    P["rgb"] *= 0.86
    put("iron_yellow", P)
    # 타이어 접지면: 둘레 홈 3줄 + 어깨 가로 홈
    h = hh("tread")
    A = layer(h, W, (21, 21, 22))
    n = G.fbm(h, W, 1.8, 61)
    A["rgb"] *= (0.75 + 0.5 * n)[..., None]
    g = np.zeros((h, W), F32)
    for f in (0.3, 0.5, 0.7): g = np.maximum(g, G.hline(h, h * f, 2.2) * np.ones((1, W), F32))
    ys = np.arange(h)[:, None] / h
    lug = (np.abs(((np.arange(W)[None, :] + ys * 20) % 16) - 8) < 1.6).astype(F32) * ((ys < 0.22) | (ys > 0.78))
    g = np.maximum(g, G.gblur(lug.astype(F32), 0.7, 0.7))
    A["h"] = -5.0 * g; A["rgb"] *= (1 - 0.5 * g)[..., None]; A["ao"] = 1 - 0.5 * g
    scuff = G.sstep(0.62, 0.9, G.fbm(h, W, 1.6, 62, sx=6))
    A["rgb"] = G.mix(A["rgb"], (70, 68, 62), scuff * 0.4 * (1 - g))
    A["smooth"] = (0.22 + 0.1 * n - 0.1 * scuff).astype(F32)
    put("tread", A, 1.2)
    h = hh("sidewall")
    A = layer(h, W, (20, 20, 21))
    n = G.fbm(h, W, 1.8, 71)
    A["rgb"] *= (0.75 + 0.5 * n)[..., None]
    rid = np.zeros((h, W), F32)
    for f in (0.12, 0.17, 0.62, 0.9): rid = np.maximum(rid, G.hline(h, h * f, 1.4) * np.ones((1, W), F32))
    A["h"] = 1.2 * rid
    scuff = G.sstep(0.6, 0.9, G.fbm(h, W, 1.5, 72, sx=5))
    A["rgb"] = G.mix(A["rgb"], (78, 76, 70), scuff * 0.45)
    salt = G.sstep(0.7, 0.95, G.fbm(h, W, 2.2, 73)) * (np.arange(h)[:, None] / h)
    A["rgb"] = G.mix(A["rgb"], (96, 98, 96), salt.astype(F32) * 0.3)
    A["smooth"] = (0.25 + 0.1 * n - 0.12 * scuff).astype(F32)
    put("sidewall", A, 1.2)
    # 사슬(녹)
    h = hh("chain")
    A = layer(h, W, (74, 50, 34))
    n = G.fbm(h, W, 1.2, 81); m = G.sstep(0.35, 0.7, G.fbm(h, W, 2.0, 82))
    A["rgb"] = G.mix(A["rgb"] * (0.7 + 0.6 * n)[..., None], (44, 42, 42), m * 0.7)
    A["h"] = 0.5 * (n - 0.5); A["metal"] = (0.55 * m).astype(F32); A["smooth"] = (0.15 + 0.3 * m).astype(F32)
    put("chain", A)
    # 아연 도금 기둥
    h = hh("galv")
    A = layer(h, W, (88, 92, 94))
    sp = G.fbm(h, W, 0.9, 91); lo = G.fbm(h, W, 2.4, 92)
    A["rgb"] *= (0.8 + 0.25 * sp + 0.15 * lo)[..., None]
    rng = np.random.default_rng(93)
    d = G.drips(h, W, [(rng.uniform(0, W), rng.uniform(-10, h * 0.6), rng.uniform(20, 70), rng.uniform(2, 5)) for _ in range(30)], rng)
    A["metal"] = np.full((h, W), 0.75, F32); A["smooth"] = (0.38 + 0.15 * sp).astype(F32)
    G.add_rust_drips(A, d, 0.55)
    A["metal"] = A["metal"] * (1 - 0.8 * np.clip(d, 0, 1))
    A["h"] = 0.1 * (sp - 0.5)
    put("galv", A, 1.0)
    # 밧줄(꼬임)
    h = hh("rope")
    A = layer(h, W, (112, 96, 68))
    xs = np.arange(W)[None, :]; ysr = np.arange(h)[:, None]
    tw = (0.5 + 0.5 * np.sin((xs * 2 * np.pi / 16.0) + ysr * 2 * np.pi / h * 3)).astype(F32)
    n = G.fbm(h, W, 1.5, 95)
    A["rgb"] *= (0.55 + 0.5 * tw)[..., None] * (0.75 + 0.5 * n)[..., None]
    A["rgb"] = G.mix(A["rgb"], (40, 38, 32), G.sstep(0.55, 0.9, G.fbm(h, W, 2.2, 96)) * 0.5)
    A["h"] = 2.0 * tw; A["ao"] = (0.6 + 0.4 * tw).astype(F32); A["smooth"] = np.full((h, W), 0.1, F32)
    put("rope", A, 1.0)
    G.save_set(out, "Pier_Trim", atlas, pxx, pxx, normal=nrm)


# ------------------------------------------------------------------ 바깥 땅(콘크리트·아스콘 에이프런)
def make_ground(out):
    S = L.GROUND_PX; pxm = L.GROUND_M * 1000 / S
    rng = np.random.default_rng(101)
    n1 = G.fbm(S, S, 2.7, 101); n2 = G.fbm(S, S, 0.9, 102); n3 = G.fbm(S, S, 2.0, 103)
    A = layer(S, S, (60, 60, 61))
    # 8m 판마다 밝기가 조금 다르다
    tone = np.ones((S, S), F32)
    for i, t in enumerate((1.0, 0.92, 1.07, 0.96)):
        tone[(i // 2) * S // 2:(i // 2 + 1) * S // 2, (i % 2) * S // 2:(i % 2 + 1) * S // 2] = t
    tone = G.gblur(tone, 2, 2)
    rgb = A["rgb"] * tone[..., None] * (0.78 + 0.44 * n1)[..., None] * (0.88 + 0.24 * n2)[..., None]
    hgt = 0.7 * (n2 - 0.5)
    smooth = 0.2 + 0.08 * n1
    # 줄눈(역청 채움)
    jt = np.zeros((S, S), F32)
    for p in (0, S / 2):
        jt = np.maximum(jt, G.vline(S, p, 1.8) * np.ones((S, 1), F32)); jt = np.maximum(jt, (G.vline(S, p, 1.8).T) * np.ones((1, S), F32))
    rgb *= (1 - 0.62 * jt)[..., None]; hgt -= 1.6 * jt; smooth = smooth + 0.2 * jt
    # 땜질 자국(새 아스콘) 3곳
    for (cx, cy, w, h_) in ((0.30, 0.22, 0.16, 0.09), (0.72, 0.64, 0.08, 0.2), (0.14, 0.78, 0.12, 0.07)):
        yy, xx = np.mgrid[0:S, 0:S].astype(F32) / S
        m = G.sstep(0, 0.004, w / 2 - np.abs(xx - cx)) * G.sstep(0, 0.004, h_ / 2 - np.abs(yy - cy))
        ed = np.clip(G.gblur(m, 3, 3) * 4 * (1 - m), 0, 1)
        rgb = G.mix(rgb, (42, 42, 44), m * 0.75); rgb *= (1 - 0.4 * ed)[..., None]; hgt += 0.8 * m
    # 실금(역청으로 메운 것 포함)
    img = Image.new("L", (S, S), 0); dr = ImageDraw.Draw(img)
    for _ in range(6):
        x, y = rng.uniform(0.1, 0.9) * S, rng.uniform(0.1, 0.9) * S; a = rng.uniform(0, 6.28); pts = [(x, y)]
        for _ in range(int(rng.uniform(12, 40))):
            a += rng.normal(0, 0.25); x += np.cos(a) * 14; y += np.sin(a) * 14
            if not (20 < x < S - 20 and 20 < y < S - 20): break
            pts.append((x, y))
        if len(pts) > 2: dr.line(pts, fill=255, width=1)
    cr = G.gblur(np.asarray(img, F32) / 255.0, 0.7, 0.7)
    rgb *= (1 - 0.4 * np.clip(cr * 1.5, 0, 1))[..., None]; hgt -= 1.0 * cr
    # 기름 얼룩·바퀴 자국
    oil = G.sstep(0.80, 0.93, n3)
    rgb *= (1 - 0.45 * oil)[..., None]; smooth = smooth + 0.3 * oil
    for p, sg in ((0.36, 34), (0.47, 34)):
        tr = G.vline(S, p * S, sg) * (0.4 + 0.6 * G.fbm(S, S, 2.0, 105, sy=20))
        rgb *= (1 - 0.14 * tr)[..., None]
    A.update(rgb=rgb, h=hgt, smooth=smooth.astype(F32))
    G.save_set(out, "Pier_Ground", A, pxm, pxm, normal=G.normal_map(hgt, pxm, pxm, 1.2, wrap_y=True))


if __name__ == "__main__":
    out = sys.argv[1]
    what = sys.argv[2:] or ["wall", "trim", "ground"]
    if "wall" in what: make_wall(out)
    if "trim" in what: make_trim(out)
    if "ground" in what: make_ground(out)
