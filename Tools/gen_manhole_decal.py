# 맨홀 데칼 색 그림 다시 만들기(시험판). 노멀은 원래 생성기와 같은 높이로 만든다.
import os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

OUT = sys.argv[1]
FONT = "C:/Windows/Fonts/NotoSansKR-VF.ttf"

def font(size, weight=800):
    f = ImageFont.truetype(FONT, size)
    try: f.set_variation_by_axes([weight])
    except Exception: pass
    return f

def noise(h, w, scale, octaves=4, seed=0):
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32); amp, tot = 1.0, 0.0
    for o in range(octaves):
        sx = max(2, int(scale * (2 ** o) * w / max(h, w))); sy = max(2, int(scale * (2 ** o) * h / max(h, w)))
        g = r.random((sy + 1, sx + 1)).astype(np.float32)
        acc += np.asarray(Image.fromarray(g, "F").resize((w, h), Image.BICUBIC), np.float32) * amp
        tot += amp; amp *= 0.5
    return np.clip(acc / tot, 0, 1)

W = H = 512
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
cx = (xx + 0.5) / W - 0.5; cy = (yy + 0.5) / H - 0.5
rr = np.hypot(cx, cy); ang = np.arctan2(cy, cx)
frame = ((rr > 0.43) & (rr < 0.49)).astype(np.float32)
lid = (rr < 0.425).astype(np.float32)
gap = ((rr >= 0.425) & (rr <= 0.43)).astype(np.float32)
rings = (np.sin(rr * 2 * math.pi * 9) > 0.55).astype(np.float32) * (rr > 0.14) * lid
spokes = (np.cos(ang * 16) > 0.85).astype(np.float32) * (rr > 0.18) * (rr < 0.40)
# 가운데 원판 테두리 + 작은 마름모 미끄럼 방지 돌기(바깥 고리 사이)
hub = ((rr > 0.125) & (rr < 0.14)).astype(np.float32)
dia = ((np.abs(np.sin(ang * 40)) > 0.8) & (rr > 0.405) & (rr < 0.418)).astype(np.float32)
raised = np.clip(rings + spokes + hub + dia, 0, 1)
im = Image.new("L", (W, H), 0); d = ImageDraw.Draw(im); f = font(64, 900)
bb = d.textbbox((0, 0), "오수", font=f)
d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], (H - (bb[3] - bb[1])) / 2 - bb[1]), "오수", font=f, fill=255)
txt = np.asarray(im, np.float32) / 255
h = 0.5 + 0.35 * frame + 0.15 * lid + 0.2 * raised - 0.5 * gap + 0.2 * txt
h = ndimage.gaussian_filter(h, 0.8)

# 색: 밟혀 닳은 돌기·테는 밝은 쇠색, 오목한 곳은 어둡고 녹·흙이 낀다.
worn = np.array([0.36, 0.35, 0.33])   # 닳아 반짝이는 쇠
base = np.array([0.17, 0.16, 0.15])   # 뚜껑 바탕
deep = np.array([0.07, 0.065, 0.06])  # 오목한 곳 때
rust = np.array([0.30, 0.15, 0.07])
rn = noise(H, W, 12, 3, 1200); rn2 = noise(H, W, 40, 3, 1201)
top = np.clip(ndimage.gaussian_filter(raised + txt, 0.6), 0, 1)
rgb = base[None, None, :] * np.ones((H, W, 1))
rgb = rgb * (1 - top[..., None]) + worn * top[..., None]
rec = np.clip(ndimage.gaussian_filter((1 - raised) * lid, 1.2) - 0.3, 0, 1)   # 오목한 곳
rgb = rgb * (1 - 0.45 * rec[..., None] * rn2[..., None]) + deep * 0.45 * rec[..., None] * rn2[..., None]
# 테(프레임): 닳은 바깥 링
rgb = rgb * (1 - frame[..., None]) + (worn * 0.85) * frame[..., None]
# 녹: 가장자리와 얼룩
rmask = np.clip((rn - 0.45) * 2.2, 0, 1) * (0.5 + 0.5 * np.clip((rr - 0.3) / 0.15, 0, 1))
rgb = rgb * (1 - 0.55 * rmask[..., None]) + rust * 0.55 * rmask[..., None]
rgb = rgb * (1 - gap[..., None]) + 0.02 * gap[..., None]
rgb *= (0.85 + 0.3 * noise(H, W, 60, 2, 1202))[..., None]
a = np.clip((0.5 - rr) / 0.006, 0, 1)

def save(name, rgb, alpha):
    rgba = np.dstack([np.clip(rgb, 0, 1), np.clip(alpha, 0, 1)])
    Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, name)); print("saved", name)
save("ga_manhole.png", rgb, a)
# 확인용: 어두운 아스팔트 위에 얹은 모습
bg = np.ones((H, W, 3)) * np.array([0.22, 0.21, 0.2])
comp = bg * (1 - a[..., None]) + np.clip(rgb, 0, 1) * a[..., None]
Image.fromarray((comp * 255).astype(np.uint8)).resize((256, 256)).save(os.path.join(OUT, "manhole_preview.png"))
