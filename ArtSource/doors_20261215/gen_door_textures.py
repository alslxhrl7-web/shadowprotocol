# 문 모델 재질 텍스처(2026-12-15, 코드 생성): BaseColor / Normal(OpenGL, +Y) / Mask(HDRP: R 금속, G AO, B 0, A 매끈함)
#   python -I gen_door_textures.py <텍스처 출력 폴더> <작업 폴더(sign_atlas.json)>
# 재질: BgDoor_LeafA(사무동 문짝, 밝은 회색 분체 도장) · LeafB(방화문·바깥문, 적갈색) — 문짝 한 면 전체를 덮는 전용 그림(아래 때, 가장자리 벗겨짐, 손잡이 손때)
#       Frame(문틀 칠) · Metal(헤어라인 스테인리스) · Dark(고무·검은 플라스틱) · Hazard(경고 빗금) · Glass(망입 유리, 알파) · Signs(표지 모음, 한국어)
import sys, os, json, math, numpy as np
from PIL import Image, ImageDraw, ImageFont
OUT, WORK = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True); os.makedirs(WORK, exist_ok=True)

def fbm(h, w, beta=2.0, seed=0, aniso=(1.0, 1.0)):
    r = np.random.default_rng(seed)
    f = np.fft.fft2(r.standard_normal((h, w)))
    ky = np.fft.fftfreq(h)[:, None] * aniso[0] * (h / max(h, w)); kx = np.fft.fftfreq(w)[None, :] * aniso[1] * (w / max(h, w))
    k = np.sqrt(kx * kx + ky * ky); k[0, 0] = 1.0
    f = f / k ** (beta / 2.0); f[0, 0] = 0
    a = np.real(np.fft.ifft2(f)); a -= a.min(); a /= a.max() + 1e-9
    return a
def smooth(a, e0, e1):
    t = np.clip((a - e0) / (e1 - e0 + 1e-9), 0, 1); return t * t * (3 - 2 * t)
def lerp(a, b, t): return a + (b - a) * t
def col(c): return np.array(c, dtype=np.float64) / 255.0
def normal_map(h, strength, wrap=True):
    if wrap:
        dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5; dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5
    else:
        dx = np.gradient(h, axis=1); dy = -np.gradient(h, axis=0)
    dx = dx * strength * h.shape[1] / 512.0; dy = dy * strength * h.shape[1] / 512.0
    l = np.sqrt(dx * dx + dy * dy + 1)
    return np.stack([(-dx / l) * 0.5 + 0.5, (-dy / l) * 0.5 + 0.5, (1 / l) * 0.5 + 0.5], -1)
def save(name, base, h, nstr, metal, smo, ao=None, alpha=None, wrap=True):
    H, W = base.shape[:2]
    b8 = (np.clip(base, 0, 1) * 255 + 0.5).astype(np.uint8)
    if alpha is not None:
        b8 = np.concatenate([b8, (np.clip(alpha, 0, 1) * 255 + 0.5).astype(np.uint8)[..., None]], -1)
        Image.fromarray(b8, "RGBA").save(f"{OUT}/BgDoor_{name}_BaseColor.png")
    else:
        Image.fromarray(b8, "RGB").save(f"{OUT}/BgDoor_{name}_BaseColor.png")
    Image.fromarray((np.clip(normal_map(h, nstr, wrap), 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/BgDoor_{name}_Normal.png")
    if ao is None: ao = np.ones((H, W))
    m = np.stack([np.broadcast_to(metal, (H, W)), np.broadcast_to(ao, (H, W)), np.zeros((H, W)), np.broadcast_to(smo, (H, W))], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/BgDoor_{name}_Mask.png")
    print("  ", name, W, "x", H)

def scratches(h, w, n, seed, lmin, lmax, horiz=0.8, y0=0.0, y1=1.0):
    """가는 긁힘 선 마스크(0..1)"""
    im = Image.new("L", (w, h), 0); d = ImageDraw.Draw(im); r = np.random.default_rng(seed)
    for _ in range(n):
        x = r.uniform(0, w); y = r.uniform(y0, y1) * h; L = r.uniform(lmin, lmax) * w
        a = r.normal(0, 0.25) if r.random() < horiz else r.uniform(0, math.pi)
        d.line([(x, y), (x + L * math.cos(a), y + L * math.sin(a))], fill=int(r.uniform(90, 255)), width=1)
    return np.asarray(im, dtype=np.float64) / 255.0

# ------------------------------------------------------------------ 문짝(한 면 전체, 512 x 1024, 아래가 바닥)
def leaf(name, c, seed, under, rust, grime, sticker=True, sm=0.5):
    H, W = 1024, 512
    yy, xx = np.mgrid[0:H, 0:W]; v = 1.0 - (yy + 0.5) / H; u = (xx + 0.5) / W          # v: 0 = 바닥
    big = fbm(H, W, 2.6, seed); mid = fbm(H, W, 1.8, seed + 1); fine = fbm(H, W, 0.8, seed + 2)
    base = col(c)[None, None, :] * (0.90 + 0.20 * big[..., None]) * (0.97 + 0.06 * fine[..., None])
    hgt = fine * 0.10 + mid * 0.06                                                     # 분체 도장 오렌지 필
    smo = sm * (0.9 + 0.2 * big); met = np.zeros((H, W)); ao = np.ones((H, W))
    # 흘러내린 물때(세로 줄)
    drip = smooth(fbm(H, W, 1.6, seed + 3, aniso=(0.12, 6.0)), 0.60, 0.85) * smooth(v, 0.95, 0.4) * 0.35
    base = lerp(base, base * 0.62, drip[..., None]); smo = smo - drip * 0.15
    # 아래쪽 때·발자국 자국(바닥에서 35 cm)
    low = smooth(0.20 - v, -0.06, 0.20) * (0.5 + 0.9 * fbm(H, W, 2.0, seed + 4)) * grime
    low = np.clip(low, 0, 1)
    base = lerp(base, np.array([0.19, 0.17, 0.15])[None, None, :], low[..., None] * 0.75); smo = smo - low * 0.22
    # 수레·발에 긁힌 자국(아래 1 m)
    sc = scratches(H, W, 70, seed + 5, 0.03, 0.30, y0=0.50, y1=0.99) + scratches(H, W, 40, seed + 6, 0.02, 0.12, horiz=0.3)
    sc = np.clip(sc, 0, 1)
    base = lerp(base, np.clip(base * 1.5 + 0.05, 0, 1), sc[..., None] * 0.32); hgt = hgt - sc * 0.35; smo = smo - sc * 0.1
    # 손잡이 둘레 손때(u 0.93, 바닥에서 1.0 m ≈ v 0.43) — 번들거림
    hd = np.sqrt(((u - 0.90) / 0.16) ** 2 + ((v - 0.44) / 0.10) ** 2)
    hand = np.clip(1 - hd, 0, 1) ** 1.5 * (0.5 + 0.8 * mid)
    base = lerp(base, base * 0.70, hand[..., None] * 0.7); smo = smo + hand * 0.22
    # 떼어 낸 안내문 자국(위쪽 가운데, 테이프 자국)
    if sticker:
        r = np.random.default_rng(seed + 7); cx, cy, sw, sh = 0.47 + r.uniform(-0.05, 0.05), 0.70, 0.33, 0.115
        inside = (np.abs(u - cx) < sw / 2) & (np.abs(v - cy) < sh / 2)
        edge = (np.abs(u - cx) < sw / 2 + 0.012) & (np.abs(v - cy) < sh / 2 + 0.007) & ~inside
        base = np.where(inside[..., None], np.clip(base * 1.10 + 0.01, 0, 1), base)
        base = np.where(edge[..., None], base * (0.80 + 0.15 * fine[..., None]), base)
        for (tx, ty) in ((cx - sw / 2, cy + sh / 2), (cx + sw / 2, cy + sh / 2), (cx - sw / 2, cy - sh / 2), (cx + sw / 2, cy - sh / 2)):
            tp = (np.abs(u - tx) < 0.035) & (np.abs(v - ty) < 0.011)
            base = np.where(tp[..., None], lerp(base, np.array([0.55, 0.50, 0.36])[None, None, :], 0.55), base); smo = np.where(tp, 0.62, smo)
    # 가장자리·모서리 칠 벗겨짐 + 군데군데 찍힘
    ed = np.minimum(np.minimum(u, 1 - u) * W, np.minimum(v * 1.0, 1 - v) * H)        # 가장자리까지 픽셀
    m = fbm(H, W, 2.0, seed + 8) * 0.7 + fbm(H, W, 0.9, seed + 9) * 0.3
    edgew = np.clip(1 - ed / 16.0, 0, 1)
    lowb = smooth(0.30 - v, 0.0, 0.3)
    chips = smooth(m + edgew * 0.34 + lowb * 0.10, 0.80, 0.83)
    ring = smooth(m + edgew * 0.34 + lowb * 0.10, 0.74, 0.80) * (1 - chips)
    uc = col(under)[None, None, :] * (0.8 + 0.5 * fine[..., None])
    base = lerp(base, base * 0.78, ring[..., None]); base = lerp(base, uc, chips[..., None])
    met = met + chips * 0.7; smo = lerp(smo, 0.40, chips); hgt = hgt - chips * 0.8
    # 녹(아래 모서리와 벗겨진 자리에서 번짐)
    rm = fbm(H, W, 2.3, seed + 10) * 0.6 + fbm(H, W, 1.0, seed + 11) * 0.4 + lowb * 0.25 + edgew * 0.10 + chips * 0.2
    thr = float(np.quantile(rm, 1.0 - rust))
    rr = smooth(rm, thr - 0.03, thr + 0.05)
    t = fbm(H, W, 1.4, seed + 12)[..., None]
    rc = col((80, 42, 22))[None, None, :] * (1 - t) + col((126, 66, 30))[None, None, :] * t
    base = lerp(base, rc, rr[..., None] * 0.85); met = met * (1 - rr); smo = lerp(smo, 0.15, rr); hgt = hgt + rr * fbm(H, W, 0.6, seed + 13) * 0.6
    # 찌그러짐(낮은 주파수)
    r = np.random.default_rng(seed + 14)
    for _ in range(5):
        cx, cy, rad = r.uniform(0.1, 0.9), r.uniform(0.05, 0.6), r.uniform(0.03, 0.07)
        d2 = ((u - cx) ** 2 + ((v - cy) * 2.0) ** 2) / (rad * rad)
        hgt = hgt - np.exp(-d2) * 1.6
    ao = ao - low * 0.2 - rr * 0.12
    save(name, base, hgt, 2.0, met, smo, ao, wrap=False)

def paint(name, c, n=512, seed=1, chips=0.0, rust=0.0, scuff=0.0, sm=0.45, dust=0.15, under=(52, 50, 48)):
    big = fbm(n, n, 2.6, seed); mid = fbm(n, n, 1.8, seed + 1); fine = fbm(n, n, 0.8, seed + 2)
    base = col(c)[None, None, :] * (0.88 + 0.24 * big[..., None]) * (0.96 + 0.08 * fine[..., None])
    d = smooth(fbm(n, n, 2.2, seed + 3), 0.55, 0.9) * dust
    base = lerp(base, np.array([0.42, 0.40, 0.37])[None, None, :], d[..., None])
    h = fine * 0.2 + mid * 0.12
    smo = sm * (0.85 + 0.3 * big) - d * 0.25; met = np.zeros((n, n)); ao = np.ones((n, n))
    if scuff > 0:
        s = smooth(fbm(n, n, 1.2, seed + 4, aniso=(14.0, 0.5)), 0.72, 0.8) * smooth(fbm(n, n, 2.0, seed + 5), 0.4, 0.7) * scuff
        base = lerp(base, base * 1.45 + 0.03, s[..., None]); smo = smo - s * 0.15; h = h - s * 0.2
    if chips > 0:
        m = fbm(n, n, 2.0, seed + 6) * 0.75 + fbm(n, n, 0.9, seed + 7) * 0.25
        thr = float(np.quantile(m, 1.0 - chips)); ch = smooth(m, thr - 0.012, thr + 0.012); edge = smooth(m, thr - 0.05, thr) * (1 - ch)
        uc = col(under)[None, None, :] * (0.8 + 0.5 * fine[..., None])
        base = lerp(base, base * 0.8, edge[..., None]); base = lerp(base, uc, ch[..., None])
        met = met + ch * 0.75; smo = lerp(smo, 0.42, ch); h = h - ch * 0.9
    if rust > 0:
        m = fbm(n, n, 2.3, seed + 8) * 0.7 + fbm(n, n, 1.0, seed + 9) * 0.3
        thr = float(np.quantile(m, 1.0 - rust)); r = smooth(m, thr - 0.03, thr + 0.05)
        t = fbm(n, n, 1.4, seed + 10)[..., None]
        rc = col((84, 44, 24))[None, None, :] * (1 - t) + col((128, 68, 30))[None, None, :] * t
        base = lerp(base, rc, r[..., None] * 0.9); met = met * (1 - r); smo = lerp(smo, 0.16, r); h = h + r * fbm(n, n, 0.6, seed + 11) * 0.8; ao = ao - r * 0.15
    save(name, base, h, 2.2, met, smo, ao)

print("문 텍스처 생성 →", OUT)
leaf("LeafA", (168, 172, 166), 2100, under=(70, 72, 74), rust=0.012, grime=0.8)
leaf("LeafB", (108, 50, 38), 2200, under=(64, 62, 60), rust=0.05, grime=1.0)
paint("Frame", (56, 61, 66), seed=2300, chips=0.03, rust=0.03, scuff=0.35, sm=0.46, under=(96, 96, 98))

# 헤어라인 스테인리스(결은 가로): 손자국·잔 긁힘
n = 512
grain = fbm(n, n, 1.0, 2401, aniso=(60.0, 0.6)); big = fbm(n, n, 2.4, 2402); fine = fbm(n, n, 0.8, 2403)
g = 0.56 + 0.10 * (grain - 0.5) + 0.05 * (big - 0.5)
base = np.stack([g * 0.99, g, g * 1.01], -1)
sm_ = smooth(fbm(n, n, 2.2, 2404), 0.55, 0.85) * 0.35                                      # 손자국·기름때
base = lerp(base, base * 0.72, sm_[..., None])
sc = scratches(n, n, 60, 2405, 0.03, 0.25, horiz=0.4)
base = lerp(base, np.clip(base * 1.3, 0, 1), sc[..., None] * 0.5)
save("Metal", base, grain * 0.22 + fine * 0.05 - sc * 0.2, 1.4, np.clip(0.95 - sm_ * 0.3, 0, 1), np.clip(0.62 + 0.10 * (grain - 0.5) - sm_ * 0.3 - sc * 0.1, 0, 1))

# 고무·검은 플라스틱: 먼지 낀 무광
n = 256
big = fbm(n, n, 2.4, 2501); fine = fbm(n, n, 0.7, 2502)
g = 0.060 + 0.03 * (big - 0.5) + 0.015 * (fine - 0.5)
base = np.stack([g, g, g * 1.04], -1)
d = smooth(fbm(n, n, 2.0, 2503), 0.5, 0.85) * 0.5
base = lerp(base, np.array([0.30, 0.28, 0.25])[None, None, :], d[..., None] * 0.5)
save("Dark", base, fine * 0.3, 1.5, 0.0, np.clip(0.34 + 0.1 * (big - 0.5) - d * 0.2, 0, 1))

# 경고 빗금(노랑·검정 45도, 1장 = 0.4 m에 줄 두 쌍) — 닳고 긁힘
n = 512
yy, xx = np.mgrid[0:n, 0:n] / n
s = ((xx + yy) * 2.0) % 1.0
st = smooth(s, 0.0, 0.02) * (1 - smooth(s, 0.48, 0.52)) + smooth(s, 0.98, 1.0)
big = fbm(n, n, 2.4, 2601); fine = fbm(n, n, 0.8, 2602)
yel = col((196, 148, 20))[None, None, :] * (0.85 + 0.3 * big[..., None]); blk = col((24, 24, 26))[None, None, :] * (0.8 + 0.6 * fine[..., None])
base = lerp(blk, yel, np.clip(st, 0, 1)[..., None])
m = fbm(n, n, 2.0, 2603) * 0.7 + fbm(n, n, 0.9, 2604) * 0.3; thr = float(np.quantile(m, 0.92)); ch = smooth(m, thr - 0.012, thr + 0.012)
base = lerp(base, col((70, 66, 62))[None, None, :] * (0.8 + 0.5 * fine[..., None]), ch[..., None])
sc = smooth(fbm(n, n, 1.2, 2605, aniso=(14.0, 0.5)), 0.70, 0.8) * 0.6
base = lerp(base, base * 0.6 + 0.08, sc[..., None])
save("Hazard", base, fine * 0.2 - ch * 0.8, 2.0, ch * 0.7, np.clip(0.42 - sc * 0.15 + 0.1 * (big - 0.5), 0, 1))

# 망입 유리(마름모 철망 12.5 mm, 1장 = 0.25 m): 알파 = 유리 0.20 / 철선 0.95 / 먼지
n = 512; N = 14
yy, xx = np.mgrid[0:n, 0:n] / n
a1 = ((xx + yy) * N) % 1.0; a2 = ((xx - yy) * N) % 1.0
wd = 0.055
wire = np.clip(np.maximum(1 - np.minimum(a1, 1 - a1) / wd, 1 - np.minimum(a2, 1 - a2) / wd), 0, 1)
wire = smooth(wire, 0.15, 0.75)
big = fbm(n, n, 2.4, 2701); fine = fbm(n, n, 0.9, 2702)
dirt = smooth(big, 0.45, 0.9) * 0.45 + fine * 0.05
glass = col((120, 150, 140))[None, None, :] * (0.9 + 0.2 * big[..., None])
base = lerp(glass, np.array([0.33, 0.31, 0.27])[None, None, :], dirt[..., None])
base = lerp(base, col((34, 36, 36))[None, None, :], wire[..., None])
alpha = np.clip(0.20 + dirt * 0.5, 0, 1); alpha = lerp(alpha, 0.96, wire)
save("Glass", base, wire * 0.15 + fine * 0.04, 1.0, wire * 0.5, np.clip(0.92 - dirt * 0.6 - wire * 0.4, 0, 1), alpha=alpha)

# ------------------------------------------------------------------ 표지 모음(2048 x 2048). 칸 자리는 sign_atlas.json
AW, AH = 2048, 2048
at = Image.new("RGB", (AW, AH), (120, 122, 124)); dr = ImageDraw.Draw(at)
FB, FR = "C:/Windows/Fonts/malgunbd.ttf", "C:/Windows/Fonts/malgun.ttf"
def font(sz, bold=True): return ImageFont.truetype(FB if bold else FR, sz)
cells = {}; cur = [8, 8, 0]
def cell(name, w, h):
    if cur[0] + w + 8 > AW: cur[0] = 8; cur[1] += cur[2] + 16; cur[2] = 0
    x, y = cur[0], cur[1]; cur[0] += w + 16; cur[2] = max(cur[2], h)
    assert y + h <= AH, name
    cells[name] = [x, y, x + w, y + h]; return x, y
def text_c(x, y, w, h, s, f, fill, dy=0):
    bb = dr.textbbox((0, 0), s, font=f); tw, th = bb[2] - bb[0], bb[3] - bb[1]
    dr.text((x + (w - tw) / 2 - bb[0], y + (h - th) / 2 - bb[1] + dy), s, font=f, fill=fill)
def plate(name, w, h, bg, border=None, radius=10):
    x, y = cell(name, w, h)
    dr.rounded_rectangle([x, y, x + w - 1, y + h - 1], radius, fill=bg)
    if border: dr.rounded_rectangle([x + 6, y + 6, x + w - 7, y + h - 7], max(2, radius - 4), outline=border, width=4)
    return x, y

GREEN, WHITE, RED, NAVY, YEL, BLK = (0, 122, 62), (236, 238, 234), (186, 30, 28), (22, 34, 58), (232, 180, 22), (20, 20, 22)
def runner(x, y, s, c):
    """비상구 그림(달리는 사람 + 문틀). s = 높이"""
    k = s / 100.0; P = lambda px, py: (x + px * k, y + py * k)
    dr.ellipse([*P(52, 6), *P(68, 22)], fill=c)
    dr.line([P(56, 26), P(44, 56)], fill=c, width=int(11 * k))                       # 몸통
    dr.line([P(56, 30), P(74, 40), P(84, 32)], fill=c, width=int(7 * k))            # 앞 팔
    dr.line([P(54, 30), P(36, 30), P(26, 42)], fill=c, width=int(7 * k))            # 뒷 팔
    dr.line([P(44, 56), P(60, 68), P(58, 92)], fill=c, width=int(9 * k))            # 앞 다리
    dr.line([P(44, 56), P(30, 72), P(12, 76)], fill=c, width=int(9 * k))            # 뒷 다리
x, y = plate("exit", 640, 220, GREEN, WHITE)
dr.rectangle([x + 22, y + 26, x + 190, y + 194], fill=WHITE); runner(x + 50, y + 44, 132, GREEN)
dr.rectangle([x + 150, y + 26, x + 190, y + 194], fill=WHITE); dr.rectangle([x + 160, y + 40, x + 184, y + 194], fill=GREEN)
text_c(x + 200, y + 20, 420, 130, "비상구", font(104), WHITE); text_c(x + 200, y + 142, 420, 60, "EXIT", font(46), WHITE)
for nm, t1, t2 in (("room_guard", "경비실", "A-101"), ("room_office", "사무실", "A-102"), ("room_storage", "자재 보관실", "A-103"), ("room_annex", "사무동", "H-2"), ("room_west", "사무동 서문", "출입구 W-1")):
    x, y = plate(nm, 440, 140, NAVY, (150, 158, 170))
    text_c(x + 10, y + 8, 300 if len(t1) < 5 else 420, 96 if len(t1) >= 5 else 124, t1, font(72 if len(t1) < 5 else 60), WHITE)
    if len(t1) < 5: text_c(x + 290, y + 30, 140, 80, t2, font(30, False), (190, 198, 210))
    else: text_c(x + 10, y + 92, 420, 40, t2, font(26, False), (190, 198, 210))
x, y = plate("fire", 440, 210, WHITE, RED)
text_c(x, y + 14, 440, 110, "방 화 문", font(88), RED); text_c(x, y + 126, 440, 60, "항상 닫아 두십시오", font(38), BLK)
x, y = plate("noentry", 560, 170, RED, WHITE)
text_c(x, y + 12, 560, 90, "관계자 외 출입 금지", font(54), WHITE); text_c(x, y + 100, 560, 50, "허가 없이 들어오면 경보가 울립니다", font(27, False), WHITE)
for nm, t in (("push", "미시오"), ("pull", "당기시오")):
    x, y = plate(nm, 200, 120, (28, 74, 150), WHITE, 8); text_c(x, y, 200, 120, t, font(48 if len(t) < 4 else 40), WHITE)
for nm, code in (("secure_front", "S-01 정문"), ("secure_side", "S-02 옆문")):
    x, y = plate(nm, 620, 230, YEL, BLK)
    dr.rectangle([x + 14, y + 14, x + 606, y + 92], fill=BLK); text_c(x + 14, y + 14, 592, 78, "보안 구역 · 서버실", font(52), YEL)
    text_c(x, y + 98, 620, 70, "관계자 외 출입 금지", font(50), BLK); text_c(x, y + 168, 620, 46, "출입증 확인 · " + code, font(30, False), BLK)
x, y = plate("pinch", 190, 380, YEL, BLK)
dr.polygon([(x + 95, y + 26), (x + 30, y + 136), (x + 160, y + 136)], fill=BLK); dr.polygon([(x + 95, y + 50), (x + 50, y + 124), (x + 140, y + 124)], fill=YEL)
text_c(x + 60, y + 58, 70, 66, "!", font(60), BLK)
text_c(x, y + 150, 190, 60, "자동문", font(48), BLK); text_c(x, y + 214, 190, 60, "손 끼임", font(46), BLK); text_c(x, y + 276, 190, 60, "주의", font(54), BLK)
x, y = plate("loading", 560, 220, NAVY, WHITE)
text_c(x + 10, y + 10, 360, 130, "하역문", font(100), WHITE); text_c(x + 10, y + 140, 360, 60, "입고 · 출고 겸용", font(34, False), (190, 198, 210))
dr.ellipse([x + 380, y + 26, x + 548, y + 194], fill=YEL); text_c(x + 380, y + 26, 168, 168, "1", font(140), BLK, dy=-8)
x, y = plate("nostand", 560, 170, YEL, BLK)
text_c(x, y + 12, 560, 90, "셔터 아래 정지 금지", font(54), BLK); text_c(x, y + 100, 560, 50, "내려올 때 물건 · 사람 끼임 주의", font(28, False), BLK)
x, y = plate("shutter_ctrl", 220, 380, (58, 62, 66), (150, 154, 158))
for i, (lab, c) in enumerate((("올림", (30, 140, 70)), ("정지", RED), ("내림", (30, 140, 70)))):
    cy = y + 70 + i * 116
    dr.ellipse([x + 26, cy - 44, x + 114, cy + 44], fill=(20, 20, 22)); dr.ellipse([x + 34, cy - 36, x + 106, cy + 36], fill=c)
    if i == 0: dr.polygon([(x + 70, cy - 22), (x + 48, cy + 14), (x + 92, cy + 14)], fill=WHITE)
    elif i == 1: dr.rectangle([x + 54, cy - 16, x + 86, cy + 16], fill=WHITE)
    else: dr.polygon([(x + 70, cy + 22), (x + 48, cy - 14), (x + 92, cy - 14)], fill=WHITE)
    text_c(x + 116, cy - 30, 96, 60, lab, font(36), WHITE)
x, y = plate("exitbtn", 220, 300, (200, 204, 204), (90, 94, 98))
dr.ellipse([x + 40, y + 28, x + 180, y + 168], fill=(40, 44, 44)); dr.ellipse([x + 52, y + 40, x + 168, y + 156], fill=(26, 150, 76))
text_c(x + 52, y + 40, 116, 116, "퇴실", font(46), WHITE); text_c(x, y + 186, 220, 50, "나갈 때 누름", font(30), BLK); text_c(x, y + 236, 220, 40, "EXIT", font(26, False), BLK)
x, y = plate("emerg", 260, 300, GREEN, WHITE)
text_c(x, y + 16, 260, 70, "비상 열림", font(52), WHITE)
dr.rectangle([x + 60, y + 96, x + 200, y + 206], fill=(40, 44, 44)); dr.ellipse([x + 92, y + 112, x + 168, y + 188], fill=(230, 200, 30)); dr.ellipse([x + 102, y + 122, x + 158, y + 178], fill=RED)
text_c(x, y + 216, 260, 36, "비상시 덮개를 깨고", font(24, False), WHITE); text_c(x, y + 252, 260, 36, "단추를 누르십시오", font(24, False), WHITE)
x, y = plate("closeplease", 440, 120, WHITE, (28, 74, 150))
text_c(x, y, 440, 120, "문을 꼭 닫아 주세요", font(42), (28, 74, 150))
x, y = cell("blank", 48, 48); dr.rectangle([x, y, x + 47, y + 47], fill=(132, 134, 136))
json.dump({"size": [AW, AH], "cells": cells}, open(os.path.join(WORK, "sign_atlas.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
base = np.asarray(at, dtype=np.float64) / 255.0
big = fbm(AH, AW, 2.4, 2801); fine = fbm(AH, AW, 0.9, 2802)
dirt = smooth(big, 0.5, 0.95) * 0.35
base = base * (0.90 + 0.12 * fine[..., None]); base = lerp(base, np.array([0.30, 0.27, 0.22])[None, None, :], dirt[..., None])
sc = scratches(AH, AW, 260, 2803, 0.01, 0.06, horiz=0.5)
base = lerp(base, np.clip(base * 1.25 + 0.06, 0, 1), sc[..., None] * 0.5)
save("Signs", base, fine * 0.05 - sc * 0.15, 1.0, 0.0, np.clip(0.52 - dirt * 0.5 - sc * 0.1, 0, 1), wrap=False)
at2 = Image.fromarray((np.clip(base, 0, 1) * 255).astype(np.uint8)); at2.save(os.path.join(WORK, "sign_atlas_preview.png"))
print("표지 칸", len(cells), "개, 끝 줄 y", cur[1] + cur[2])
