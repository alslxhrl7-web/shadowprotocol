# 배경 다듬기용 데칼·표지·달 텍스처 생성 (2026-12-11)
# 사용: python Tools/gen_polish_decals.py
# 출력: Assets/ShadowProtocol/Textures/Polish/Decals/*.png
# 글꼴: Noto Sans KR (SIL Open Font License) — C:/Windows/Fonts/NotoSansKR-VF.ttf
import os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "ShadowProtocol", "Textures", "Polish", "Decals")
os.makedirs(OUT, exist_ok=True)
FONT = "C:/Windows/Fonts/NotoSansKR-VF.ttf"
rng = np.random.default_rng(20261211)


def font(size, weight=700):
    f = ImageFont.truetype(FONT, size)
    try:
        f.set_variation_by_axes([weight])
    except Exception:
        pass
    return f


def noise(h, w, scale, octaves=4, seed=0):
    """값 잡음(부드러운 fbm), 0..1"""
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        s = max(2, int(scale * (2 ** o)))
        g = r.random((s + 1, s + 1)).astype(np.float32)
        img = Image.fromarray((g * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
        acc += np.asarray(img, np.float32) / 255.0 * amp
        tot += amp
        amp *= 0.5
    return acc / tot


def save(name, rgb, alpha):
    a = np.clip(alpha, 0, 1)
    rgba = np.dstack([np.clip(rgb, 0, 1), a])
    Image.fromarray((rgba * 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, name))
    print("saved", name)


def radial(h, w, cx=0.5, cy=0.5):
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    return np.hypot((x + 0.5) / w - cx, (y + 0.5) / h - cy)


def wear(h, w, amount, seed):
    """칠이 벗겨진 정도(1 = 남음). amount가 클수록 많이 벗겨짐"""
    n = noise(h, w, 6, 5, seed) * 0.7 + noise(h, w, 40, 2, seed + 1) * 0.3
    return np.clip((n - amount) / 0.12, 0, 1)


S = 512
# ---- 기름 자국 3종: 진한 가운데 + 번진 테두리, 가장자리 불규칙
for k in range(3):
    r = radial(S, S)
    n = noise(S, S, 4, 5, 10 + k)
    shape = np.clip((0.36 + (n - 0.5) * 0.35 - r) / 0.12, 0, 1)
    core = np.clip((0.22 + (n - 0.5) * 0.3 - r) / 0.1, 0, 1)
    spk = (noise(S, S, 60, 1, 30 + k) > 0.8).astype(np.float32) * np.clip(0.45 - r, 0, 1) * 2
    a = np.clip(shape * 0.55 + core * 0.35 + spk * 0.25, 0, 0.92)
    rgb = np.dstack([np.full((S, S), 0.035), np.full((S, S), 0.03), np.full((S, S), 0.025)])
    save(f"decal_oil_{k}.png", rgb, a)

# ---- 넓은 때(바닥 얼룩): 아주 옅고 넓게
r = radial(S, S)
n = noise(S, S, 3, 6, 50)
a = np.clip((0.48 - r) / 0.3, 0, 1) * np.clip((n - 0.35) * 1.6, 0, 1) * 0.55
rgb = np.dstack([np.full((S, S), 0.10), np.full((S, S), 0.085), np.full((S, S), 0.07)])
save("decal_grime.png", rgb, a)

# ---- 타이어 자국: 두 줄 곡선, 트레드 무늬
W, H = 1024, 256
img = Image.new("L", (W, H), 0)
d = ImageDraw.Draw(img)
for off in (-55, 55):
    pts = [(x, H / 2 + off + 28 * math.sin(x / W * math.pi * 1.2)) for x in range(0, W, 4)]
    d.line(pts, fill=200, width=34)
a = np.asarray(img.filter(ImageFilter.GaussianBlur(3)), np.float32) / 255.0
tread = 0.6 + 0.4 * (np.sin(np.mgrid[0:H, 0:W][1] * 0.35) > 0)
fade = np.clip(np.sin(np.linspace(0, math.pi, W)) * 1.6, 0, 1)[None, :]
a = a * tread * fade * (0.4 + 0.6 * noise(H, W, 8, 3, 60)) * 0.7
save("decal_tire.png", np.dstack([np.full((H, W), 0.03)] * 3), a)

# ---- 노란 차선(길이 방향으로 늘려 씀): 칠 벗겨짐
W, H = 1024, 64
a = np.ones((H, W), np.float32) * wear(H, W, 0.28, 70)
a[:3, :] = a[-3:, :] = 0
yel = np.dstack([np.full((H, W), 0.85), np.full((H, W), 0.62), np.full((H, W), 0.08)])
save("decal_line_yellow.png", yel, a * 0.92)
wht = np.dstack([np.full((H, W), 0.82)] * 3)
save("decal_line_white.png", wht, a * 0.9)

# ---- 빗금 구역(하역문 앞): 노란 테두리 + 45° 빗금
S2 = 1024
y, x = np.mgrid[0:S2, 0:S2]
border = ((x < 40) | (x > S2 - 41) | (y < 40) | (y > S2 - 41)).astype(np.float32)
hatch = (((x + y) % 160) < 56).astype(np.float32)
a = np.clip(border + hatch, 0, 1) * wear(S2, S2, 0.3, 80) * 0.9
save("decal_hatch.png", np.dstack([np.full((S2, S2), 0.85), np.full((S2, S2), 0.6), np.full((S2, S2), 0.08)]), a)


def text_mask(size, lines, pad=0.08):
    """lines: [(글, 크기, y비율)] → 0..1 마스크"""
    w, h = size
    im = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(im)
    for txt, fs, yr in lines:
        f = font(fs)
        bb = d.textbbox((0, 0), txt, font=f)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        d.text(((w - tw) / 2 - bb[0], h * yr - th / 2 - bb[1]), txt, font=f, fill=255)
    return np.asarray(im, np.float32) / 255.0


# ---- 큰 창고 번호 "07"(외벽 페인트)
m = text_mask((1024, 1024), [("07", 760, 0.5)])
a = m * wear(1024, 1024, 0.33, 90) * 0.88
save("decal_number07.png", np.dstack([np.full((1024, 1024), 0.86)] * 3), a)

# ---- 하역장 표시(시작·탈출 지점 바닥): 모서리 꺾쇠 + 글자
S2 = 1024
y, x = np.mgrid[0:S2, 0:S2]
L, T = 210, 34
corner = np.zeros((S2, S2), np.float32)
for cx in (0, 1):
    for cy in (0, 1):
        xx = x if cx == 0 else S2 - 1 - x
        yy = y if cy == 0 else S2 - 1 - y
        corner = np.maximum(corner, (((xx < T) & (yy < L)) | ((yy < T) & (xx < L))).astype(np.float32))
tm = text_mask((S2, S2), [("하역장 2", 150, 0.42), ("LOADING BAY 2", 92, 0.6)])
a = np.clip(corner + tm, 0, 1) * wear(S2, S2, 0.3, 100) * 0.9
rgb = np.dstack([np.full((S2, S2), 0.88), np.full((S2, S2), 0.86), np.full((S2, S2), 0.8)])
save("decal_bay.png", rgb, a)

# ---- 홀 바닥 구역 글자
for name, txt in (("decal_zone_a.png", "A"), ("decal_zone_b.png", "B"), ("decal_zone_c.png", "C")):
    S3 = 512
    r = radial(S3, S3)
    ring = ((r < 0.47) & (r > 0.41)).astype(np.float32)
    tm = text_mask((S3, S3), [(txt, 330, 0.5)])
    a = np.clip(ring + tm, 0, 1) * wear(S3, S3, 0.3, hash(txt) % 1000) * 0.85
    save(name, np.dstack([np.full((S3, S3), 0.85), np.full((S3, S3), 0.62), np.full((S3, S3), 0.08)]), a)

# ---- 금 간 자국
S3 = 512
im = Image.new("L", (S3, S3), 0)
d = ImageDraw.Draw(im)
for k in range(5):
    px, py = S3 / 2, S3 / 2
    ang = rng.uniform(0, math.tau)
    pts = [(px, py)]
    for i in range(14):
        ang += rng.normal(0, 0.45)
        px += math.cos(ang) * 16
        py += math.sin(ang) * 16
        pts.append((px, py))
    d.line(pts, fill=255, width=3)
a = np.asarray(im.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0 * 0.85
save("decal_crack.png", np.dstack([np.full((S3, S3), 0.02)] * 3), a)


# ---- 표지판(발광 판, 데칼 아님): 회사 간판·비상구·서버실
def plate(name, size, bg, fg, lines, border=None):
    w, h = size
    im = Image.new("RGB", (w, h), bg)
    d = ImageDraw.Draw(im)
    if border:
        d.rectangle([6, 6, w - 7, h - 7], outline=border, width=8)
    for txt, fs, yr, col in lines:
        f = font(fs)
        bb = d.textbbox((0, 0), txt, font=f)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        d.text(((w - tw) / 2 - bb[0], h * yr - th / 2 - bb[1]), txt, font=f, fill=col or fg)
    arr = np.asarray(im, np.float32) / 255.0
    g = noise(h, w, 10, 4, len(name)) * 0.12 + 0.94  # 오래된 판 얼룩
    arr = arr * g[..., None]
    Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8)).save(os.path.join(OUT, name))
    print("saved", name)


plate("sign_velos.png", (1024, 320), (14, 22, 38), (235, 240, 245),
      [("VELOS SECURITY", 110, 0.36, (235, 240, 245)), ("벨로스 시큐리티  ·  제7창고", 64, 0.76, (120, 200, 255))], border=(120, 200, 255))
plate("sign_exit.png", (512, 192), (20, 150, 70), (240, 255, 240),
      [("비상구", 96, 0.4, None), ("EXIT  →", 48, 0.8, None)])
plate("sign_server.png", (768, 320), (235, 235, 230), (30, 30, 30),
      [("서버실", 120, 0.3, (25, 25, 25)), ("관계자 외 출입금지", 70, 0.72, (200, 30, 25))], border=(200, 30, 25))
plate("sign_case.png", (512, 160), (18, 18, 20), (220, 200, 150),
      [("#0417", 92, 0.45, (225, 195, 120)), ("VELOS ARCHIVE", 34, 0.85, (150, 150, 155))])

# ---- 달(가산 혼합 판): 원반 + 바다 무늬 + 달무리, 검은 바탕
S4 = 512
r = radial(S4, S4) * 2  # 0 가운데, 1 가장자리
disc_r = 0.16
rd = r / disc_r
limb = np.sqrt(np.clip(1 - rd ** 2, 0, 1))
maria = 0.78 + 0.22 * noise(S4, S4, 7, 4, 140)
disc = (rd < 1).astype(np.float32) * (0.6 + 0.4 * limb) * maria
edge = np.clip((1.03 - rd) / 0.06, 0, 1)
disc = disc * edge
halo = 0.10 * np.exp(-((r - disc_r) / 0.10) ** 2 * (r > disc_r)) + 0.035 * np.exp(-(r / 0.45) ** 2)
halo *= np.clip((1 - r) / 0.12, 0, 1)
moon = np.dstack([disc * 0.95 + halo * 0.75, disc * 0.97 + halo * 0.85, disc * 1.0 + halo * 1.0])
save("moon.png", np.clip(moon, 0, 1), np.ones((S4, S4)))

# ---- 별 묶음(8칸): 밝기 4단계 × 색 2종(흰·푸른/노란), 검은 바탕 가산
C = 64
star = np.zeros((C, C * 8, 3), np.float32)
yy, xx = np.mgrid[0:C, 0:C].astype(np.float32)
rr2 = ((xx + 0.5 - C / 2) ** 2 + (yy + 0.5 - C / 2) ** 2)
for k in range(8):
    lvl = [1.0, 0.55, 0.3, 0.16][k % 4]
    col = np.array([0.85, 0.92, 1.0]) if k < 4 else np.array([1.0, 0.9, 0.72])
    core = np.exp(-rr2 / (2 * 5.0 ** 2)) + 0.25 * np.exp(-rr2 / (2 * 11.0 ** 2))
    star[:, k * C:(k + 1) * C, :] = (core * lvl)[..., None] * col[None, None, :]
save("stars_atlas.png", np.clip(star, 0, 1), np.ones((C, C * 8)))
