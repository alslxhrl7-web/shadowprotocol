# 실내 구역 재질 텍스처(코드 생성, 이어 붙는 무늬): BaseColor / Normal(OpenGL, +Y) / Mask(HDRP: R 금속, G AO, B 0, A 매끈함)
# python gen_textures.py <출력 폴더>
import sys, os, numpy as np
from PIL import Image
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(1215)

def fbm(n, beta=2.0, seed=0, aniso=(1.0, 1.0)):
    """주기 잡음(스펙트럼 1/f^beta). 0..1"""
    r = np.random.default_rng(seed)
    f = np.fft.fft2(r.standard_normal((n, n)))
    ky = np.fft.fftfreq(n)[:, None] * aniso[0]; kx = np.fft.fftfreq(n)[None, :] * aniso[1]
    k = np.sqrt(kx * kx + ky * ky); k[0, 0] = 1.0
    f = f / k ** (beta / 2.0); f[0, 0] = 0
    a = np.real(np.fft.ifft2(f)); a -= a.min(); a /= a.max() + 1e-9
    return a
def smooth(a, e0, e1):
    t = np.clip((a - e0) / (e1 - e0 + 1e-9), 0, 1); return t * t * (3 - 2 * t)
def blur(a, s):
    n = a.shape[0]; f = np.fft.fft2(a)
    ky = np.fft.fftfreq(n)[:, None]; kx = np.fft.fftfreq(n)[None, :]
    return np.real(np.fft.ifft2(f * np.exp(-2 * (np.pi * s) ** 2 * (kx * kx + ky * ky))))
def normal_map(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength * h.shape[0] / 512.0
    dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5 * strength * h.shape[0] / 512.0   # 그림 위쪽 = +V
    nz = np.ones_like(h); l = np.sqrt(dx * dx + dy * dy + 1)
    return np.stack([(-dx / l) * 0.5 + 0.5, (-dy / l) * 0.5 + 0.5, (nz / l) * 0.5 + 0.5], -1)
def lerp(a, b, t): return a + (b - a) * t
def col(c): return np.array(c, dtype=np.float64) / 255.0
def save(name, base, h, nstr, metal, smooth_, ao=None):
    n = base.shape[0]
    Image.fromarray((np.clip(base, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/BgInt_{name}_BaseColor.png")
    Image.fromarray((np.clip(normal_map(h, nstr), 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/BgInt_{name}_Normal.png")
    if ao is None: ao = np.ones((n, n))
    m = np.stack([np.broadcast_to(metal, (n, n)), ao, np.zeros((n, n)), np.broadcast_to(smooth_, (n, n))], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/BgInt_{name}_Mask.png")
    print("  ", name, n)

def paint(name, c, n=512, seed=1, chips=0.0, rust=0.0, scuff=0.0, sm=0.45, peel=1.0, dust=0.15, under=(52, 50, 48)):
    """칠한 강판: 색 얼룩 + 먼지 + 긁힘 + 벗겨진 자리(밑 강판·녹)"""
    big = fbm(n, 2.6, seed); mid = fbm(n, 1.8, seed + 1); fine = fbm(n, 0.8, seed + 2)
    base = col(c)[None, None, :] * (0.88 + 0.24 * big[..., None]) * (0.96 + 0.08 * fine[..., None])
    d = smooth(fbm(n, 2.2, seed + 3), 0.55, 0.9) * dust
    base = lerp(base, np.array([0.42, 0.40, 0.37])[None, None, :], d[..., None])
    h = fine * 0.25 * peel + mid * 0.15 * peel
    smo = sm * (0.85 + 0.3 * big) - d * 0.25; met = np.zeros((n, n)); ao = np.ones((n, n))
    if scuff > 0:
        s = smooth(fbm(n, 1.2, seed + 4, aniso=(14.0, 0.5)), 0.72, 0.8) * smooth(fbm(n, 2.0, seed + 5), 0.4, 0.7) * scuff
        base = lerp(base, base * 1.45 + 0.03, s[..., None]); smo = smo - s * 0.15; h = h - s * 0.2
    if chips > 0:
        m = fbm(n, 2.0, seed + 6) * 0.75 + fbm(n, 0.9, seed + 7) * 0.25
        thr = float(np.quantile(m, 1.0 - chips))
        ch = smooth(m, thr - 0.012, thr + 0.012)
        edge = smooth(m, thr - 0.05, thr) * (1 - ch)
        uc = col(under)[None, None, :] * (0.8 + 0.5 * fine[..., None])
        base = lerp(base, base * 0.8, edge[..., None]); base = lerp(base, uc, ch[..., None])
        met = met + ch * 0.75; smo = lerp(smo, 0.42, ch); h = h - ch * 0.9
    if rust > 0:
        m = fbm(n, 2.3, seed + 8) * 0.7 + fbm(n, 1.0, seed + 9) * 0.3
        thr = float(np.quantile(m, 1.0 - rust))
        r = smooth(m, thr - 0.03, thr + 0.05)
        rc = lerp(col((92, 48, 24)), col((132, 70, 30)), fbm(n, 1.4, seed + 10))[..., None] if False else None
        t = fbm(n, 1.4, seed + 10)[..., None]
        rc = col((84, 44, 24))[None, None, :] * (1 - t) + col((128, 68, 30))[None, None, :] * t
        base = lerp(base, rc, r[..., None] * 0.9); met = met * (1 - r); smo = lerp(smo, 0.16, r)
        h = h + r * fbm(n, 0.6, seed + 11) * 0.8; ao = ao - r * 0.15
    save(name, base, h, 2.2, met, smo, ao)

print("텍스처 생성 →", OUT)
paint("SteelDark", (50, 55, 62), seed=10, chips=0.035, rust=0.07, scuff=0.3, sm=0.42, under=(60, 44, 34))
paint("Yellow", (190, 142, 22), seed=30, chips=0.07, rust=0.05, scuff=0.5, sm=0.4, under=(48, 44, 40))
paint("Red", (140, 28, 20), n=256, seed=50, chips=0.05, rust=0.03, scuff=0.3, sm=0.5)
paint("White", (176, 180, 178), n=256, seed=70, chips=0.0, rust=0.015, scuff=0.15, sm=0.5, dust=0.3)
paint("PanelLight", (104, 114, 124), seed=90, chips=0.0, rust=0.0, scuff=0.18, sm=0.55, peel=0.5, dust=0.1)
paint("PanelDark", (40, 45, 52), seed=110, chips=0.012, rust=0.0, scuff=0.55, sm=0.48, peel=0.5, dust=0.2, under=(110, 112, 114))
paint("DoorBlue", (30, 50, 82), seed=130, chips=0.03, rust=0.02, scuff=0.6, sm=0.5, peel=0.6, under=(96, 98, 100))

# 아연 도금: 스팽글(결정 무늬) + 흰 녹
n = 512
pts = rng.random((180, 2)); val = rng.random(180)
yy, xx = np.mgrid[0:n, 0:n] / n
best = np.full((n, n), 9.0); cell = np.zeros((n, n))
for i in range(len(pts)):
    dx = np.abs(xx - pts[i, 0]); dx = np.minimum(dx, 1 - dx); dy = np.abs(yy - pts[i, 1]); dy = np.minimum(dy, 1 - dy)
    d = dx * dx + dy * dy; m = d < best; cell[m] = val[i]; best[m] = d[m]
cell = blur(cell, 1.2)
big = fbm(n, 2.4, 201); fine = fbm(n, 0.9, 202)
g = 0.50 + 0.10 * (cell - 0.5) + 0.08 * (big - 0.5) + 0.03 * (fine - 0.5)
base = np.stack([g * 0.97, g * 1.0, g * 1.03], -1)
wr = smooth(fbm(n, 2.2, 203), 0.62, 0.85) * 0.5
base = lerp(base, np.array([0.62, 0.63, 0.62])[None, None, :], wr[..., None])
_m = fbm(n, 2.1, 204) * 0.7 + fbm(n, 1.0, 205) * 0.3; _q = float(np.quantile(_m, 0.975)); rs = smooth(_m, _q - 0.02, _q + 0.03)
base = lerp(base, col((110, 62, 30))[None, None, :], rs[..., None] * 0.8)
save("Galv", base, fine * 0.2 + cell * 0.08, 1.6, np.clip(0.85 - wr * 0.6 - rs * 0.8, 0, 1), np.clip(0.5 + 0.12 * (cell - 0.5) - wr * 0.3 - rs * 0.3, 0, 1))

# 무늬 강판(마름모 돌기): 1장 = 0.4 m, 돌기 간격 5 cm
n = 1024; N = 8
yy, xx = np.mgrid[0:n, 0:n] / n
h = np.zeros((n, n))
for (ox, oy, ang) in ((0.25, 0.25, 1), (0.75, 0.75, 1), (0.75, 0.25, -1), (0.25, 0.75, -1)):
    u = (xx * N - ox) % 1.0 - 0.5; v = (yy * N - oy) % 1.0 - 0.5
    a = (u + ang * v) * 0.7071; b = (u - ang * v) * 0.7071       # a: 긴 축
    d = (a / 0.30) ** 2 + (b / 0.075) ** 2
    h = np.maximum(h, np.clip(1.0 - d, 0, 1) ** 0.6)
big = fbm(n, 2.4, 301); fine = fbm(n, 0.9, 302); mid = fbm(n, 1.7, 303)
wear = smooth(big, 0.3, 0.75)
g = 0.21 + 0.05 * (big - 0.5) + 0.03 * (fine - 0.5)
base = np.stack([g, g * 1.02, g * 1.05], -1)
base = lerp(base, base * 1.9, (h * (0.35 + 0.65 * wear))[..., None])               # 닳아 밝은 돌기 윗면
rr = smooth(mid, 0.6, 0.8) * (1 - h) * 0.7
base = lerp(base, col((96, 54, 28))[None, None, :] * (0.7 + 0.6 * fine[..., None]), rr[..., None])
grime = (1 - h) * 0.25
base = base * (1 - grime[..., None] * 0.5)
save("Checker", base, h * 1.0 + fine * 0.05, 5.0, np.clip(0.85 - rr * 0.8, 0, 1), np.clip(0.30 + 0.28 * h * (0.4 + 0.6 * wear) - rr * 0.15, 0, 1), 1 - (1 - h) * 0.2)

# 경고 빗금(노랑·검정 45도, 1장 = 0.4 m에 줄 두 쌍)
n = 512
yy, xx = np.mgrid[0:n, 0:n] / n
s = ((xx + yy) * 2.0) % 1.0
st = smooth(s, 0.48, 0.52) * (1 - smooth(s, 0.98, 1.0)) + (1 - smooth(s, 0.0, 0.02)) * 0
st = np.where(s < 0.5, 0.0, 1.0); st = blur(st, 0.8)
big = fbm(n, 2.5, 401); fine = fbm(n, 0.9, 402)
yel = col((196, 148, 20)); blk = col((22, 22, 24))
base = lerp(blk[None, None, :], yel[None, None, :], st[..., None]) * (0.85 + 0.3 * big[..., None]) * (0.95 + 0.1 * fine[..., None])
m = fbm(n, 2.0, 403) * 0.75 + fbm(n, 0.9, 404) * 0.25
q = float(np.quantile(m, 0.95)); ch = smooth(m, q - 0.012, q + 0.012)
base = lerp(base, (col((58, 52, 46))[None, None, :] * (0.8 + 0.5 * fine[..., None])), ch[..., None])
sc = smooth(fbm(n, 1.2, 405, aniso=(14.0, 0.5)), 0.7, 0.8) * 0.5
base = lerp(base, base * 1.3 + 0.03, sc[..., None])
save("Hazard", base, fine * 0.25 - ch * 0.9, 2.0, ch * 0.7, np.clip(0.4 - sc * 0.1 + ch * 0.05, 0, 1))
print("끝")
