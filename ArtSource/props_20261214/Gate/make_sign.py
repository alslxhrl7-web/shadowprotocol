# -*- coding: utf-8 -*-
"""철문 경고 표지 텍스처(2048x512, 표지 면 UV 0~1). 글씨를 바꾸려면 TITLE/SUB만 고쳐 다시 돌린다.
python -I make_sign.py <출력 폴더>"""
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
TITLE = "관계자 외 출입금지"
SUB = "7번 창고 부두  ·  야간 통제구역  ·  AUTHORIZED PERSONNEL ONLY"
W, H = 2560, 512  # 실제 비율(1.6 m x 0.32 m = 5:1)로 그린 뒤 2048x512로 줄인다
rng = np.random.default_rng(7)
bold = "C:/Windows/Fonts/malgunbd.ttf"

img = Image.new("RGB", (W, H), (214, 158, 14))
d = ImageDraw.Draw(img)
d.rounded_rectangle((14, 14, W - 15, H - 15), radius=30, outline=(18, 18, 18), width=16)
# 경고 세모
cx, cy, s = 300, 262, 150
d.polygon([(cx, cy - s), (cx - s * 1.08, cy + s * 0.82), (cx + s * 1.08, cy + s * 0.82)], fill=(18, 18, 18))
s2 = 106
d.polygon([(cx, cy - s2 + 6), (cx - s2 * 1.08, cy + s2 * 0.82 + 14), (cx + s2 * 1.08, cy + s2 * 0.82 + 14)], fill=(214, 158, 14))
d.rounded_rectangle((cx - 15, cy - 52, cx + 15, cy + 62), radius=12, fill=(18, 18, 18))
d.ellipse((cx - 18, cy + 80, cx + 18, cy + 116), fill=(18, 18, 18))
f1 = ImageFont.truetype(bold, 205)
f2 = ImageFont.truetype(bold, 62)
tw = d.textlength(TITLE, font=f1)
x0 = 520 + (W - 520 - 110 - tw) / 2
d.text((x0, 62), TITLE, font=f1, fill=(16, 16, 16))
tw2 = d.textlength(SUB, font=f2)
d.rectangle((520, 356, W - 110, 363), fill=(16, 16, 16))
d.text((520 + (W - 630 - tw2) / 2, 378), SUB, font=f2, fill=(16, 16, 16))
base = np.asarray(img).astype(np.float32) / 255.0


def fbm(w, h, octaves, seed):
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        n = 2 ** (o + 2)
        g = r.random((max(2, n * h // w + 2), n + 2)).astype(np.float32)
        acc += amp * np.asarray(Image.fromarray((g * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC), np.float32) / 255.0
        tot += amp
        amp *= 0.55
    a = acc / tot
    return (a - a.min()) / (a.max() - a.min())


n_big, n_fine = fbm(W, H, 5, 1), fbm(W, H, 8, 2)
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
# 햇빛 바램·얼룩
base *= (0.62 + 0.5 * n_big)[..., None]
base = base * (0.86 + 0.28 * n_fine)[..., None]
# 볼트 자리(네 군데)와 거기서 흘러내린 녹물
bolts = [(70, 66), (W - 70, 66), (70, H - 66), (W - 70, H - 66)]
rust = np.zeros((H, W), np.float32)
for bx, by in bolts:
    dist = np.sqrt((xx - bx) ** 2 + (yy - by) ** 2)
    rust += np.clip(1 - dist / 46, 0, 1) ** 0.6 * 0.9
    streak = np.clip(1 - np.abs(xx - bx + 12 * (n_fine - 0.5)) / (16 + 10 * n_big), 0, 1) * np.clip((yy - by) / 20, 0, 1) * np.clip(1 - (yy - by) / (230 + 120 * n_big), 0, 1)
    rust += streak * 0.75
# 가장자리 녹·벗겨짐
edge = np.minimum(np.minimum(xx, W - xx), np.minimum(yy, H - yy))
rust += np.clip(1 - edge / (6 + 120 * n_big ** 2), 0, 1) * (0.2 + 1.3 * n_fine)
rust += np.clip((n_big * 0.55 + n_fine * 0.6 - 0.74) * 7, 0, 1) * 1.2
rust = np.clip(rust * (0.55 + 0.9 * n_fine), 0, 1)
rmask = np.clip((rust - 0.42) * 4, 0, 1)
rc = np.stack([0.30 + 0.22 * n_fine, 0.12 + 0.08 * n_fine, 0.04 + 0.02 * n_fine], -1)
base = base * (1 - 0.35 * np.clip(rust * 1.4, 0, 1))[..., None] * (1 - rmask[..., None]) + rc * rmask[..., None]
# 긁힌 자국
sc = Image.new("L", (W, H), 0)
ds = ImageDraw.Draw(sc)
for i in range(70):
    x, y = rng.integers(0, W), rng.integers(0, H)
    l, a = rng.integers(30, 260), rng.normal(0.1, 0.5)
    ds.line((x, y, x + l * np.cos(a), y + l * np.sin(a)), fill=int(rng.integers(60, 190)), width=int(rng.integers(1, 3)))
scr = np.asarray(sc.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0
base = base * (1 - scr[..., None] * 0.55) + np.array([0.55, 0.55, 0.52]) * scr[..., None] * 0.55
# 볼트 머리
height = np.zeros((H, W), np.float32)
for bx, by in bolts:
    dist = np.sqrt((xx - bx) ** 2 + (yy - by) ** 2)
    m = np.clip((22 - dist) / 3, 0, 1)
    base = base * (1 - m[..., None]) + np.array([0.20, 0.17, 0.15]) * m[..., None] * (0.7 + 0.6 * n_fine[..., None])
    height += m * 1.0
    rmask = np.maximum(rmask * (1 - m), m * 0.5)
height += -rmask * 0.25 + (n_fine - 0.5) * 0.08 - scr * 0.3
# 판이 살짝 우그러짐
height += (fbm(W, H, 2, 5) - 0.5) * 1.6

size = (2048, 512)
Image.fromarray((np.clip(base, 0, 1) * 255 + 0.5).astype(np.uint8)).resize(size, Image.LANCZOS).save(os.path.join(out, "GateSign_BaseColor.png"))
hs = np.asarray(Image.fromarray(height).resize(size, Image.BICUBIC), np.float32)
gy, gx = np.gradient(hs)
k = 5.0
nx, ny, nz = -gx * k, gy * k, np.ones_like(hs)  # OpenGL(+Y 위): 그림 위쪽이 +V
ln = np.sqrt(nx * nx + ny * ny + nz * nz)
nrm = np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
Image.fromarray((nrm * 255 + 0.5).astype(np.uint8)).save(os.path.join(out, "GateSign_Normal.png"))
rm = np.asarray(Image.fromarray(rmask).resize(size, Image.BICUBIC), np.float32)
nf = np.asarray(Image.fromarray(n_fine).resize(size, Image.BICUBIC), np.float32)
smooth = np.clip(0.42 + 0.2 * (nf - 0.5) - rm * 0.32, 0.05, 1)
mask = np.stack([np.zeros_like(rm), np.clip(1 - rm * 0.25, 0, 1), np.zeros_like(rm), smooth], -1)
Image.fromarray((mask * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(out, "GateSign_Mask.png"))
print("[sign] ok", size)
