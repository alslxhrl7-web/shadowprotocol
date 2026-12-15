# -*- coding: utf-8 -*-
"""바깥 건물 텍스처를 코드로 만든다(외부 그림 없음). Blender 5.2 안에서 실행:
blender -b --factory-startup --python bx_textures.py -- <출력 폴더>
모두 이음매 없는 타일. 배열 0행 = 그림 아래쪽(v=0). 마스크 = HDRP(R 금속, G AO, B 0, A 매끈함)."""
import bpy, sys, os
import numpy as np

OUT = sys.argv[sys.argv.index("--") + 1]
os.makedirs(OUT, exist_ok=True)


def fbm(n, beta=2.0, seed=0, ax=1.0, ay=1.0):
    """이음매 없는 잡음 0~1. ax 가 크면 가로 변화가 줄어 가로로 긴 무늬, ay 가 크면 세로로 긴 무늬"""
    rng = np.random.default_rng(seed)
    f = np.fft.fft2(rng.standard_normal((n, n)))
    fy = np.fft.fftfreq(n)[:, None] * ay; fx = np.fft.fftfreq(n)[None, :] * ax
    k = np.sqrt(fx * fx + fy * fy); k[0, 0] = 1.0
    f = f / k ** (beta / 2.0); f[0, 0] = 0
    a = np.real(np.fft.ifft2(f))
    return (a - a.min()) / (a.max() - a.min())


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def save(name, rgb, alpha=None):
    h, w = rgb.shape[:2]
    px = np.ones((h, w, 4), np.float32)
    px[..., :3] = np.clip(rgb, 0, 1)
    if alpha is not None: px[..., 3] = np.clip(alpha, 0, 1)
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.alpha_mode = "STRAIGHT"
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("[tex]", name, w, h)


def normal_map(hm, px, strength=1.0):
    """hm: 높이(m), px: 픽셀 크기(m). OpenGL(Y+) 법선"""
    dx = (np.roll(hm, -1, 1) - np.roll(hm, 1, 1)) / (2 * px) * strength
    dy = (np.roll(hm, -1, 0) - np.roll(hm, 1, 0)) / (2 * px) * strength
    n = np.stack([-dx, -dy, np.ones_like(hm)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def mask(metal, ao, smooth):
    z = np.zeros_like(ao)
    return np.stack([np.broadcast_to(metal, ao.shape), ao, z], -1), smooth


def mix(a, b, t):
    return a * (1 - t[..., None]) + np.array(b, np.float32)[None, None, :] * t[..., None]


def save_set(name, alb, hm, px, metal, ao, smooth, nstr=1.0):
    save(name + "_BaseColor", alb)
    save(name + "_Normal", normal_map(hm, px, nstr))
    m, a = mask(metal, ao, smooth)
    save(name + "_Mask", m, a)


def grid(n):
    v, u = np.mgrid[0:n, 0:n].astype(np.float32)
    return (u + 0.5) / n, (v + 0.5) / n


# ---------------------------------------------------------------- 골강판 외벽 (2m 타일, 골 0.25m)
def siding():
    n = 1024; u, v = grid(n); T = 2.0
    t = (u * T / 0.25) % 1.0
    prof = np.clip((0.5 - np.abs(t - 0.5)) * 4.0 - 0.5, 0, 1)          # 사다리꼴 골
    hm = prof * 0.018
    streak = fbm(n, 2.2, 11, ay=9.0); blot = fbm(n, 2.6, 12); fine = fbm(n, 1.2, 13)
    base = 0.58 + (streak - 0.5) * 0.16 + (blot - 0.5) * 0.10 + (fine - 0.5) * 0.05
    base *= 0.84 + 0.16 * prof                                          # 골 바닥은 어둡게
    alb = np.repeat(base[..., None], 3, -1) * np.array([0.97, 1.0, 1.03], np.float32)
    # 가로 겹침 이음(1m 마다)과 나사
    seam = np.minimum(np.abs((v * T) % 1.0), 1.0 - (v * T) % 1.0)
    line = 1 - sstep(0.0, 0.006, seam)
    alb *= (1 - 0.45 * line)[..., None]; hm = hm - line * 0.002
    sy = np.abs(((v * T + 0.06) % 1.0) - 0.0); sy = np.minimum(sy, 1 - sy)
    sx = np.abs(t - 0.5)
    screw = (1 - sstep(0.004, 0.009, np.sqrt((sx * 0.25) ** 2 + sy ** 2)))
    alb = mix(alb, (0.30, 0.29, 0.28), screw * 0.9); hm = hm + screw * 0.003
    # 녹: 이음 아래로 번진 얼룩 + 점
    rust_src = sstep(0.70, 0.90, fbm(n, 2.0, 14)) * sstep(0.45, 0.8, fbm(n, 2.4, 15, ay=6.0))
    alb = mix(alb, (0.36, 0.20, 0.11), rust_src * 0.75)
    dirt = sstep(0.55, 0.95, fbm(n, 2.8, 16, ay=14.0)) * 0.35
    alb = mix(alb, (0.16, 0.15, 0.14), dirt)
    ao = 0.72 + 0.28 * prof - line * 0.2
    smooth = 0.40 - rust_src * 0.25 - dirt * 0.2 + (fine - 0.5) * 0.08
    metal = 0.35 * (1 - rust_src)
    save_set("BX_Siding", alb, hm, T / n, metal, ao, smooth, 1.0)


# ---------------------------------------------------------------- 지붕 강판 (2m 타일, 거멀접기 이음 0.5m)
def roof():
    n = 512; u, v = grid(n); T = 2.0
    t = (u * T / 0.5) % 1.0
    d = np.minimum(t, 1 - t) * 0.5
    seamr = 1 - sstep(0.008, 0.02, d)
    rib = (1 - sstep(0.0, 0.012, np.abs(t - 0.5) * 0.5)) * 0.25
    hm = seamr * 0.03 + rib * 0.004
    blot = fbm(n, 2.6, 21); streak = fbm(n, 2.2, 22, ay=8.0); fine = fbm(n, 1.0, 23)
    base = 0.46 + (blot - 0.5) * 0.14 + (streak - 0.5) * 0.10 + (fine - 0.5) * 0.05
    alb = np.repeat(base[..., None], 3, -1)
    dust = sstep(0.5, 0.9, fbm(n, 2.8, 24)) * 0.3
    alb = mix(alb, (0.42, 0.39, 0.34), dust)
    alb *= (1 - 0.25 * sstep(0.02, 0.0, d - 0.02) * (1 - seamr))[..., None]
    ao = 1 - 0.3 * (sstep(0.045, 0.02, d) * (1 - seamr))
    save_set("BX_Roof", alb, hm, T / n, 0.4 * (1 - dust), ao, 0.36 - dust * 0.2 + (fine - 0.5) * 0.06, 1.0)


# ---------------------------------------------------------------- 콘크리트 (2m 타일)
def concrete():
    n = 512; T = 2.0
    a = fbm(n, 2.6, 31); b = fbm(n, 1.6, 32); c = fbm(n, 0.8, 33); st = fbm(n, 2.4, 34, ay=7.0)
    base = 0.50 + (a - 0.5) * 0.20 + (b - 0.5) * 0.10 + (c - 0.5) * 0.05
    alb = np.repeat(base[..., None], 3, -1) * np.array([1.0, 0.99, 0.96], np.float32)
    pores = sstep(0.80, 0.92, fbm(n, 0.4, 35))
    alb *= (1 - 0.35 * pores)[..., None]
    stain = sstep(0.55, 0.9, st) * 0.4
    alb = mix(alb, (0.20, 0.19, 0.17), stain)
    crack = sstep(0.012, 0.0, np.abs(fbm(n, 2.2, 36) - 0.5)) * sstep(0.5, 0.7, fbm(n, 3.0, 37))
    alb *= (1 - 0.5 * crack)[..., None]
    hm = (b - 0.5) * 0.004 + (c - 0.5) * 0.0015 - pores * 0.002 - crack * 0.003
    save_set("BX_Concrete", alb, hm, T / n, 0.0, 1 - 0.25 * pores - 0.3 * crack, 0.22 + stain * 0.15 + (c - 0.5) * 0.06, 1.0)


# ---------------------------------------------------------------- 칠한 강철 (1m 타일) — 색은 재질 색으로 입힌다
def steel():
    n = 512; T = 1.0
    a = fbm(n, 2.4, 41); sx = fbm(n, 1.8, 42, ax=10.0); sy = fbm(n, 1.8, 43, ay=10.0); c = fbm(n, 0.8, 44)
    base = 0.66 + (a - 0.5) * 0.12 + (sx - 0.5) * 0.05 + (sy - 0.5) * 0.08 + (c - 0.5) * 0.04
    alb = np.repeat(base[..., None], 3, -1)
    chip = sstep(0.78, 0.86, fbm(n, 1.4, 45)) * sstep(0.4, 0.7, fbm(n, 2.6, 46))
    alb = mix(alb, (0.33, 0.19, 0.11), chip * 0.85)
    grime = sstep(0.5, 0.95, fbm(n, 2.6, 47, ay=9.0)) * 0.3
    alb = mix(alb, (0.22, 0.21, 0.20), grime)
    hm = -chip * 0.0012 + (c - 0.5) * 0.0005
    save_set("BX_Steel", alb, hm, T / n, 0.6 * (1 - chip), 1 - 0.15 * chip, 0.46 - chip * 0.3 - grime * 0.2 + (c - 0.5) * 0.06, 1.0)


# ---------------------------------------------------------------- 셔터 (1m 타일, 살 0.125m 가로)
def shutter():
    n = 512; u, v = grid(n); T = 1.0
    t = (v * T / 0.125) % 1.0
    prof = np.sin(np.pi * t) ** 0.6
    groove = 1 - sstep(0.0, 0.10, np.minimum(t, 1 - t))
    hm = prof * 0.010 - groove * 0.004
    a = fbm(n, 2.4, 51); sx = fbm(n, 2.0, 52, ax=12.0); c = fbm(n, 0.9, 53); sv = fbm(n, 2.4, 54, ay=10.0)
    base = 0.60 + (a - 0.5) * 0.10 + (sx - 0.5) * 0.10 + (c - 0.5) * 0.04
    alb = np.repeat(base[..., None], 3, -1) * np.array([0.98, 1.0, 1.02], np.float32)
    alb *= (1 - 0.5 * groove)[..., None]
    dirt = sstep(0.55, 0.95, sv) * 0.35
    alb = mix(alb, (0.19, 0.18, 0.17), dirt)
    rust = sstep(0.82, 0.92, fbm(n, 1.6, 55)) * groove
    alb = mix(alb, (0.36, 0.2, 0.11), rust)
    save_set("BX_Shutter", alb, hm, T / n, 0.55 * (1 - rust), 1 - 0.45 * groove, 0.42 - dirt * 0.2 - rust * 0.25 + (c - 0.5) * 0.06, 1.0)


# ---------------------------------------------------------------- 경고 줄무늬 (0.5m 타일)
def hazard():
    n = 256; u, v = grid(n)
    s = ((u + v) * 2.0) % 1.0
    yel = sstep(0.0, 0.03, s) * (1 - sstep(0.5, 0.53, s))
    alb = mix(np.full((n, n, 3), 0.07, np.float32), (0.86, 0.62, 0.05), yel)
    wear = sstep(0.6, 0.9, fbm(n, 1.8, 61)) * 0.6
    alb = mix(alb, (0.25, 0.23, 0.2), wear)
    c = fbm(n, 0.9, 62)
    save_set("BX_Hazard", alb, (c - 0.5) * 0.0006 - wear * 0.0008, 0.5 / n, 0.3 * wear, 1 - 0.1 * wear, 0.38 - wear * 0.15, 1.0)


# ---------------------------------------------------------------- 불 켜진 창(블라인드) — 기본색 + 발광
def window_lit():
    n = 256; u, v = grid(n)
    slat = 0.72 + 0.28 * sstep(0.15, 0.5, np.abs(((v * 22) % 1.0) - 0.5) * 2)       # 가로 블라인드
    grad = 0.65 + 0.35 * v
    glow = 0.80 + 0.20 * fbm(n, 2.6, 71)
    e = slat * grad * glow
    emis = np.stack([e * 1.0, e * 0.80, e * 0.52], -1)
    cord = 1 - sstep(0.0, 0.008, np.abs(u - 0.93))
    emis *= (1 - 0.6 * cord)[..., None]
    save("BX_WindowLit_Emis", emis)
    save("BX_WindowLit_BaseColor", emis * 0.25 + 0.03)


# ---------------------------------------------------------------- 먼 건물 창 질감 (한 장 51.2m = 3.2m 칸 16×16)
def facade(name, seed, kind):
    S, C = 1024, 16; P = S // C
    rng = np.random.default_rng(seed)
    base = np.zeros((S, S, 3), np.float32); emis = np.zeros((S, S, 3), np.float32)
    smooth = np.zeros((S, S), np.float32)
    yy, xx = np.mgrid[0:P, 0:P].astype(np.float32)
    fx, fy = (xx + 0.5) / P, (yy + 0.5) / P
    for cy in range(C):
        floor_off = rng.random() < (0.20 if kind == "office" else 0.08)
        for cx in range(C):
            if kind == "office":
                wall = np.array([0.105, 0.105, 0.11]) * (0.9 + 0.2 * rng.random())
                win = (fx > 0.10) & (fx < 0.90) & (fy > 0.26) & (fy < 0.80)
                mull = win & ((np.abs(fx - 0.365) < 0.018) | (np.abs(fx - 0.635) < 0.018))
                lit_p, warm_p = 0.36, 0.30
            else:
                wall = np.array([0.15, 0.145, 0.135]) * (0.9 + 0.2 * rng.random())
                win = (fx > 0.07) & (fx < 0.93) & (fy > 0.20) & (fy < 0.78)
                mull = win & ((np.abs(fx - 0.5) < 0.02) | (np.abs(fy - 0.36) < 0.014))
                lit_p, warm_p = 0.30, 0.72
            cell = np.empty((P, P, 3), np.float32); cell[:] = wall
            # 창 아래 물자국, 층 띠
            cell *= (1 - 0.25 * ((fy < 0.20) & (np.abs(fx - 0.5) < 0.42)) * (0.5 + 0.5 * rng.random()))[..., None]
            cell[fy > 0.92] *= 0.75
            cell[win] = (0.022, 0.027, 0.034)
            cell[mull] = (0.05, 0.05, 0.055)
            if kind == "apt" and rng.random() < 0.35:          # 실외기
                acm = (fx > 0.62) & (fx < 0.86) & (fy > 0.04) & (fy < 0.17)
                cell[acm] = (0.30, 0.30, 0.29)
            e = np.zeros((P, P, 3), np.float32)
            r = rng.random()
            if not floor_off and r < lit_p:
                k = rng.random(); val = 0.55 + 0.45 * rng.random()
                col = np.array([1.0, 0.74, 0.45]) if k < warm_p else (np.array([0.80, 0.88, 1.0]) if k < 0.92 else np.array([1.0, 0.95, 0.86]))
                g = 0.55 + 0.45 * sstep(0.2, 0.8, fy)                              # 천장 쪽이 밝다
                if kind == "office": g = g * (0.85 + 0.15 * (((fx * 6) % 1.0) > 0.12))   # 천장등 줄
                cur = np.ones((P, P), np.float32)
                if rng.random() < 0.45:                                                # 커튼·블라인드가 일부 가림
                    edge = 0.25 + 0.5 * rng.random()
                    cur = np.where((fx < edge) if rng.random() < 0.5 else (fx > edge), 0.35, 1.0).astype(np.float32)
                if rng.random() < 0.25: cur = cur * np.where(fy > 0.45 + 0.2 * rng.random(), 0.45, 1.0)
                e = (col[None, None, :] * (val * g * cur)[..., None]).astype(np.float32)
            elif r < lit_p + 0.10:
                e[:] = np.array([0.25, 0.32, 0.45]) * (0.20 + 0.25 * rng.random())    # TV·대기등
            e[~win] = 0; e[mull] = 0
            sm = np.where(win, 0.85, 0.3).astype(np.float32)
            base[cy * P:(cy + 1) * P, cx * P:(cx + 1) * P] = cell
            emis[cy * P:(cy + 1) * P, cx * P:(cx + 1) * P] = e
            smooth[cy * P:(cy + 1) * P, cx * P:(cx + 1) * P] = sm
    grime = fbm(S, 2.4, seed + 1, ay=8.0)
    base *= (0.82 + 0.36 * grime)[..., None]
    save(name + "_BaseColor", base ** (1 / 2.2))      # 선형 값으로 적었으니 sRGB로
    save(name + "_Emis", emis ** (1 / 2.2))
    m = np.stack([np.zeros_like(smooth), np.ones_like(smooth), np.zeros_like(smooth)], -1)
    save(name + "_Mask", m, smooth)


siding(); roof(); concrete(); steel(); shutter(); hazard(); window_lit()
facade("BX_FacadeA", 1215, "office"); facade("BX_FacadeB", 1216, "apt")
print("[tex] done")
