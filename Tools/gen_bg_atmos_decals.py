# 배경 교체 — 대기·조명: 야드 바닥 데칼 텍스처 생성 (2026-12-15)
# 사용: python Tools/gen_bg_atmos_decals.py
# 출력: Assets/ShadowProtocol/Textures/BgAtmosphere/*.png (색+알파), *_n.png (노멀, 탄젠트 공간)
# 사진 텍스처는 쓰지 않는다. 모두 잡음·도형으로 직접 그린다.
# 젖은 바닥·물웅덩이는 만들지 않는다(사용자 결정). 매끈함은 건드리지 않는다.
# 글꼴: Noto Sans KR (SIL Open Font License) — C:/Windows/Fonts/NotoSansKR-VF.ttf
import os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "ShadowProtocol", "Textures", "BgAtmosphere")
os.makedirs(OUT, exist_ok=True)
FONT = "C:/Windows/Fonts/NotoSansKR-VF.ttf"
rng = np.random.default_rng(20261215)


def font(size, weight=800):
    f = ImageFont.truetype(FONT, size)
    try:
        f.set_variation_by_axes([weight])
    except Exception:
        pass
    return f


def noise(h, w, scale, octaves=4, seed=0):
    """부드러운 값 잡음 fbm, 0..1"""
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        sx = max(2, int(scale * (2 ** o) * w / max(h, w)))
        sy = max(2, int(scale * (2 ** o) * h / max(h, w)))
        g = r.random((sy + 1, sx + 1)).astype(np.float32)
        img = Image.fromarray(g, "F").resize((w, h), Image.BICUBIC)
        acc += np.asarray(img, np.float32) * amp
        tot += amp
        amp *= 0.5
    return np.clip(acc / tot, 0, 1)


def save(name, rgb, alpha):
    a = np.clip(alpha, 0, 1)
    rgba = np.dstack([np.clip(rgb, 0, 1), a])
    Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, name))
    print("saved", name, rgba.shape[1], "x", rgba.shape[0])


def save_normal(name, height, strength):
    """높이(0..1) → 탄젠트 공간 노멀. 이미지 위쪽 = +v"""
    gy, gx = np.gradient(height.astype(np.float32))
    nx, ny = -gx * strength, gy * strength
    nz = np.ones_like(nx)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    rgb = np.dstack([nx / l, ny / l, nz / l]) * 0.5 + 0.5
    Image.fromarray((np.clip(rgb, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(OUT, name))
    print("saved", name)


def wander_path(w, h, n, seed, amp=0.18, along="x", jag=0.0):
    """한쪽 끝에서 다른 쪽 끝으로 가는 선(픽셀 좌표 목록). amp = 큰 굽이, jag = 잔 꺾임(실제 균열은 매끈한 곡선이 아니라 들쭉날쭉)"""
    r = np.random.default_rng(seed)
    pts = []
    y = h * (0.5 + r.uniform(-0.1, 0.1))
    dy = 0.0
    for i in range(n + 1):
        x = w * (0.04 + 0.92 * i / n) + r.normal(0, w / n * 0.25 * jag)
        dy = dy * 0.6 + r.normal(0, h * amp * 0.25)
        y = np.clip(y + dy, h * 0.2, h * 0.8)
        pts.append((x, y + r.normal(0, h * 0.02 * jag)))
    return pts


def end_fade(h, w, k=0.08):
    x = (np.arange(w) + 0.5) / w
    return np.clip(np.minimum(x, 1 - x) / k, 0, 1)[None, :] * np.ones((h, 1))


def draw_lines(size, lines, width, ss=2):
    """lines: [(pts, width_scale)] → 0..1 마스크(supersample)"""
    w, h = size
    im = Image.new("L", (w * ss, h * ss), 0)
    d = ImageDraw.Draw(im)
    for pts, ws in lines:
        p = [(x * ss, y * ss) for x, y in pts]
        d.line(p, fill=255, width=max(1, int(width * ws * ss)), joint="curve")
    im = im.resize((w, h), Image.LANCZOS)
    return np.asarray(im, np.float32) / 255.0


ASPH = np.array([0.075, 0.074, 0.072])       # 낡은 아스팔트(반사율 약 7%)
SEAL = np.array([0.034, 0.033, 0.031])       # 크랙 실링재(타르)
FRESH = np.array([0.045, 0.044, 0.043])      # 새로 덧씌운 아스팔트

# ---------------------------------------------------------------- 1. 실링한 균열(타르 띠) 3종, 4m x 1m
for k in range(3):
    W, H = 1024, 256
    main = wander_path(W, H, 60, 100 + k, amp=0.05, jag=0.6)
    lines = [(main, 1.0)]
    r = np.random.default_rng(200 + k)
    for b in range(r.integers(1, 3)):  # 곁가지
        i0 = r.integers(4, 20)
        x0, y0 = main[i0]
        br = [(x0, y0)]
        ang = r.uniform(0.5, 1.1) * (1 if r.random() < 0.5 else -1)
        for s in range(8):
            ang += r.normal(0, 0.25)
            x0 += 22 * math.cos(ang); y0 += 22 * math.sin(ang)
            br.append((x0, y0))
        lines.append((br, 0.7))
    band = draw_lines((W, H), lines, 9)
    band = ndimage.gaussian_filter(band, 1.0)
    edge = noise(H, W, 30, 3, 300 + k)
    band = np.clip(band * (0.75 + 0.5 * edge) * 1.3, 0, 1)
    # 덧바른 자국(넓게 번진 얇은 막)
    smear = ndimage.gaussian_filter(draw_lines((W, H), [(main, 1.0)], 34), 5.0) * 0.35 * noise(H, W, 8, 3, 310 + k)
    a = np.clip(np.maximum(band, smear), 0, 1)
    rgb = np.ones((H, W, 3)) * SEAL
    # 낡은 실링재는 먼지로 회색빛
    rgb += (noise(H, W, 20, 3, 320 + k)[..., None] * 0.02)
    save(f"ga_crack_seal_{k}.png", rgb, a * 0.8 * end_fade(H, W))

# ---------------------------------------------------------------- 2. 열린 균열(가는 선+부스러짐) 2종 + 노멀, 3m x 1.2m
for k in range(2):
    W, H = 1024, 384
    main = wander_path(W, H, 90, 400 + k, amp=0.05, jag=1.0)
    lines = [(main, 1.0)]
    r = np.random.default_rng(410 + k)
    for b in range(4):
        i0 = r.integers(3, 30)
        x0, y0 = main[i0]
        br = [(x0, y0)]
        ang = r.uniform(0.4, 1.3) * (1 if r.random() < 0.5 else -1)
        for s in range(r.integers(6, 16)):
            ang += r.normal(0, 0.6)
            x0 += 9 * math.cos(ang); y0 += 9 * math.sin(ang)
            br.append((x0, y0))
        lines.append((br, 0.55))
    crack = draw_lines((W, H), lines, 3)
    crack = np.clip(crack * np.clip((noise(H, W, 30, 3, 420 + k) - 0.25) * 3, 0.15, 1.2), 0, 1)  # 군데군데 끊김
    spall = ndimage.gaussian_filter(draw_lines((W, H), lines, 18), 3) * noise(H, W, 25, 3, 430 + k)
    spall = np.clip((spall - 0.25) * 2.0, 0, 1)
    a = np.clip(np.maximum(crack, spall * 0.55), 0, 1)
    rgb = np.ones((H, W, 3)) * ASPH * (1 - 0.8 * crack[..., None]) * (1 - 0.25 * spall[..., None])
    save(f"ga_crack_open_{k}.png", rgb, a * 0.85 * end_fade(H, W))
    save_normal(f"ga_crack_open_{k}_n.png", 1 - np.clip(crack + spall * 0.4, 0, 1), 3.0)

# ---------------------------------------------------------------- 3. 거북등 균열(피로 균열) 1종 + 노멀, 2.6m
W = H = 768
pts = []
r = np.random.default_rng(500)
for gy in range(-1, 15):
    for gx in range(-1, 15):
        pts.append((gx * 56 + r.uniform(-20, 20), gy * 56 + r.uniform(-20, 20)))
pts = np.array(pts)
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
# 가장 가까운 두 점까지 거리 차 → 경계선
from scipy.spatial import cKDTree
tree = cKDTree(pts)
dd, _ = tree.query(np.dstack([xx, yy]).reshape(-1, 2), k=2)
edge = (dd[:, 1] - dd[:, 0]).reshape(H, W)
cr = np.clip(1 - edge / 3.0, 0, 1)
blob = noise(H, W, 3, 3, 510)
rad = np.hypot(xx / W - 0.5, yy / H - 0.5)
mask = np.clip((blob * 0.5 - rad * 1.6 + 0.42) * 6, 0, 1) * np.clip((0.5 - rad) * 12, 0, 1)  # 가운데 덩어리, 가장자리 0
cr = cr * mask * (0.5 + 0.7 * noise(H, W, 30, 2, 520))
cr = np.clip(cr, 0, 1)
dark = mask * 0.35 * noise(H, W, 12, 3, 530)
a = np.clip(np.maximum(cr, dark), 0, 1)
rgb = np.ones((H, W, 3)) * ASPH * (1 - 0.75 * cr[..., None]) * (1 - 0.3 * dark[..., None])
save("ga_alligator.png", rgb, a)
save_normal("ga_alligator_n.png", 1 - cr, 2.5)

# ---------------------------------------------------------------- 4. 보수 자국(사각 덧씌움) 2종, 3m x 2m
for k in range(2):
    W, H = 768, 512
    r = np.random.default_rng(600 + k)
    m = Image.new("L", (W * 2, H * 2), 0)
    d = ImageDraw.Draw(m)
    x0, y0, x1, y1 = 40, 40, W * 2 - 40, H * 2 - 40
    poly = [(x0 + r.uniform(-8, 8), y0 + r.uniform(-8, 8)), (x1 + r.uniform(-8, 8), y0 + r.uniform(-8, 8)),
            (x1 + r.uniform(-8, 8), y1 + r.uniform(-8, 8)), (x0 + r.uniform(-8, 8), y1 + r.uniform(-8, 8))]
    if k == 1:  # L자로 이어 붙인 보수(두 번에 나눠 판 자국)
        xm, ym = (x0 + x1) / 2, (y0 + y1) / 2
        poly = [(x0, y0), (xm, y0 + 4), (xm - 3, ym), (x1, ym + 5), (x1 - 4, y1), (x0 + 3, y1)]
    d.polygon(poly, fill=255)
    inside = np.asarray(m.resize((W, H), Image.LANCZOS), np.float32) / 255
    border = np.clip(ndimage.gaussian_filter(inside, 1.2) * 4 * (1 - ndimage.gaussian_filter(inside, 1.2)), 0, 1)
    border = np.clip(ndimage.grey_dilation(border, size=(5, 5)) * 1.2, 0, 1)
    agg = noise(H, W, 90, 2, 610 + k)
    rgb = np.ones((H, W, 3)) * FRESH * (0.85 + 0.3 * agg[..., None])
    rgb = rgb * (1 - border[..., None]) + SEAL * border[..., None]
    # 오래된 보수는 가장자리부터 먼지가 껴 회색빛
    rgb += 0.012 * noise(H, W, 6, 3, 620 + k)[..., None]
    a = np.clip(inside * 0.92 + border, 0, 1) * (0.9 + 0.1 * noise(H, W, 20, 2, 630 + k))
    save(f"ga_patch_{k}.png", rgb, a)

# ---------------------------------------------------------------- 5. 바랜 차선(흰·노랑), 0.15m x 6m
for name, col in (("white", (0.72, 0.72, 0.69)), ("yellow", (0.74, 0.56, 0.12))):
    W, H = 64, 1536
    n1 = noise(H, W, 40, 4, 700 if name == "white" else 701)
    n2 = noise(H, W, 6, 3, 710 if name == "white" else 711)
    xx = (np.arange(W) + 0.5) / W
    side = np.clip((0.5 - np.abs(xx - 0.5)) * 30 - 1.5, 0, 1)[None, :]
    keep = np.clip((n1 * 0.55 + n2 * 0.45 - 0.33) / 0.1, 0, 1)
    # 바퀴가 지나는 자리는 더 벗겨짐
    keep *= np.clip(0.4 + n2 * 1.1, 0, 1)
    a = side * keep * 0.85
    rgb = np.ones((H, W, 3)) * np.array(col) * (0.85 + 0.25 * n1[..., None])
    save(f"ga_lane_{name}.png", rgb, a)

# ---------------------------------------------------------------- 6. 노면 글자 「서행」(노랑, 바램), 1.6m x 3.2m(세로로 늘인 도로 글씨)
W, H = 512, 1024
# 글자마다 정사각 칸에 그린 뒤 세로로 2배 늘여 붙인다(도로 글씨는 운전자 시점에서 줄어 보이므로 길게 칠한다)
im = Image.new("L", (W, H), 0)
for i, ch in enumerate(["행", "서"]):  # 이미지 위 = 먼 쪽. 가까운 쪽(아래)에 「서」 → 다가오며 「서행」으로 읽힘
    cell = Image.new("L", (W, W), 0)
    d = ImageDraw.Draw(cell)
    f = font(470)
    bb = d.textbbox((0, 0), ch, font=f)
    d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], (W - (bb[3] - bb[1])) / 2 - bb[1]), ch, font=f, fill=255)
    cell = cell.resize((W, H // 2), Image.LANCZOS)
    im.paste(cell, (0, i * H // 2))
txt = np.asarray(im.resize((W, H), Image.LANCZOS), np.float32) / 255
wearm = np.clip((noise(H, W, 30, 4, 800) * 0.6 + noise(H, W, 5, 3, 801) * 0.4 - 0.3) / 0.12, 0, 1)
a = txt * wearm * 0.85
rgb = np.ones((H, W, 3)) * np.array([0.74, 0.56, 0.12])
save("ga_text_slow.png", rgb, a)

# ---------------------------------------------------------------- 7. 제한속도 「10」 빨간 원, 2m
W = H = 768
im = Image.new("RGB", (W, H), (0, 0, 0))
am = Image.new("L", (W, H), 0)
d, da = ImageDraw.Draw(im), ImageDraw.Draw(am)
d.ellipse((30, 30, W - 30, H - 30), fill=(180, 30, 25)); da.ellipse((30, 30, W - 30, H - 30), fill=255)
d.ellipse((120, 120, W - 120, H - 120), fill=(200, 196, 186)); da.ellipse((120, 120, W - 120, H - 120), fill=255)
f = font(330, 900)
bb = d.textbbox((0, 0), "10", font=f)
d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], (H - (bb[3] - bb[1])) / 2 - bb[1]), "10", font=f, fill=(25, 25, 25))
rgb = np.asarray(im, np.float32) / 255
a = np.asarray(am, np.float32) / 255
# 글자 칠은 검정이 아니라 칠하지 않은 아스팔트 → 글자 자리는 투명
txtm = (rgb.sum(axis=2) < 0.3) & (a > 0.5)
a = np.where(txtm, 0, a)
wearm = np.clip((noise(H, W, 30, 4, 900) * 0.6 + noise(H, W, 5, 3, 901) * 0.4 - 0.3) / 0.12, 0, 1)
save("ga_speed10.png", rgb * 0.9, a * wearm * 0.85)

# ---------------------------------------------------------------- 8. 녹물 얼룩, 1.5m
W = H = 512
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
rad = np.hypot((xx + 0.5) / W - 0.5, (yy + 0.5) / H - 0.5)
n = noise(H, W, 5, 4, 1000)
a = np.clip((0.42 - rad + (n - 0.5) * 0.35) * 5, 0, 1) * (0.4 + 0.6 * noise(H, W, 25, 3, 1001))
rgb = np.ones((H, W, 3)) * np.array([0.20, 0.09, 0.035]) * (0.7 + 0.6 * noise(H, W, 15, 3, 1002)[..., None])
save("ga_rust.png", rgb, a * 0.8)

# ---------------------------------------------------------------- 9. 컨테이너 자리 흔적(20피트, 2.44m x 6.06m)
W, H = 256, 640
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
u, v = (xx + 0.5) / W, (yy + 0.5) / H
# 둘레에 낀 먼지 줄
dEdge = np.minimum(np.minimum(u, 1 - u) * 2.44, np.minimum(v, 1 - v) * 6.06)
line = np.exp(-((dEdge - 0.06) / 0.05) ** 2)
a = line * (0.35 + 0.65 * noise(H, W, 20, 3, 1100))
rgb = np.ones((H, W, 3)) * np.array([0.035, 0.032, 0.028])
# 네 모서리 받침 녹 자국
for cu, cv in ((0.06, 0.03), (0.94, 0.03), (0.06, 0.97), (0.94, 0.97)):
    rr = np.hypot((u - cu) * 2.44, (v - cv) * 6.06)
    sp = np.clip((0.16 - rr) / 0.08, 0, 1) * (0.6 + 0.4 * noise(H, W, 30, 2, int(cu * 100 + cv * 1000)))
    rgb = rgb * (1 - sp[..., None]) + np.array([0.17, 0.08, 0.03]) * sp[..., None]
    a = np.maximum(a, sp * 0.85)
a = np.maximum(a, 0.12 * noise(H, W, 6, 3, 1110))  # 안쪽은 아주 옅은 얼룩
save("ga_footprint.png", rgb, a)

# ---------------------------------------------------------------- 10. 맨홀 뚜껑(오수, 지름 0.75m) + 노멀
W = H = 512
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
cx = (xx + 0.5) / W - 0.5; cy = (yy + 0.5) / H - 0.5
rr = np.hypot(cx, cy)
ang = np.arctan2(cy, cx)
frame = ((rr > 0.43) & (rr < 0.49)).astype(np.float32)
lid = (rr < 0.425).astype(np.float32)
gap = ((rr >= 0.425) & (rr <= 0.43)).astype(np.float32)
# 뚜껑 무늬: 동심원 + 방사 돌기
rings = (np.sin(rr * 2 * math.pi * 9) > 0.55).astype(np.float32) * (rr > 0.14) * lid
spokes = (np.cos(ang * 16) > 0.85).astype(np.float32) * (rr > 0.18) * (rr < 0.40)
h = 0.5 + 0.35 * frame + 0.15 * lid + 0.2 * np.clip(rings + spokes, 0, 1) - 0.5 * gap
im = Image.new("L", (W, H), 0)
d = ImageDraw.Draw(im)
f = font(64, 900)
bb = d.textbbox((0, 0), "오수", font=f)
d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], (H - (bb[3] - bb[1])) / 2 - bb[1]), "오수", font=f, fill=255)
txt = np.asarray(im, np.float32) / 255
h += 0.2 * txt
h = ndimage.gaussian_filter(h, 0.8)
metal = np.array([0.10, 0.095, 0.09])
rust = np.array([0.16, 0.08, 0.04])
rn = noise(H, W, 12, 3, 1200)
rgb = np.ones((H, W, 3)) * metal * (0.8 + 0.5 * (h[..., None] - 0.5))
rgb = rgb * (1 - 0.5 * rn[..., None]) + rust * 0.5 * rn[..., None]
rgb = rgb * (1 - gap[..., None]) + 0.01 * gap[..., None]
# 둘레 아스팔트 패임(진한 테)
halo = np.clip((0.5 - rr) / 0.012, 0, 1) * (rr > 0.49)
a = np.clip((0.5 - rr) / 0.006, 0, 1)
save("ga_manhole.png", rgb, a)  # 2026-12-21: 색 무늬가 없어 밤에 검은 구멍으로 보임 → Tools/gen_manhole_decal.py 가 이 파일을 덮어쓴다(그것을 나중에 돌릴 것)
save_normal("ga_manhole_n.png", h, 6.0)

# ---------------------------------------------------------------- 11. 빗물받이 격자(0.5m x 1.0m) + 노멀
W, H = 256, 512
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
u, v = (xx + 0.5) / W, (yy + 0.5) / H
frame = ((u < 0.08) | (u > 0.92) | (v < 0.04) | (v > 0.96)).astype(np.float32)
bars = (np.mod(v * 18, 1.0) < 0.45).astype(np.float32)
hole = (1 - frame) * (1 - bars)
h = 0.6 + 0.3 * frame + 0.2 * bars * (1 - frame) - 0.6 * hole
h = ndimage.gaussian_filter(h, 0.7)
rgb = np.ones((H, W, 3)) * np.array([0.085, 0.08, 0.075]) * (0.8 + 0.4 * noise(H, W, 10, 3, 1300)[..., None])
rgb = rgb * (1 - hole[..., None]) + np.array([0.004, 0.004, 0.004]) * hole[..., None]
rust = noise(H, W, 14, 3, 1301)
rgb = rgb * (1 - 0.4 * rust[..., None]) + np.array([0.15, 0.07, 0.03]) * 0.4 * rust[..., None]
a = np.ones((H, W))
save("ga_grate.png", rgb, a)
save_normal("ga_grate_n.png", h, 5.0)

# ---------------------------------------------------------------- 12. 벽 밑·울타리 밑 먼지 띠, 6m x 0.8m(이미지 아래쪽 = 벽)
W, H = 1024, 128
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
v = (yy + 0.5) / H  # 0 = 위(벽에서 먼 쪽), 1 = 아래(벽)
n = noise(H, W, 18, 4, 1400)
a = np.clip((v - 0.35 + (n - 0.5) * 0.5) * 2.2, 0, 1) * (0.5 + 0.5 * noise(H, W, 40, 2, 1401))
rgb = np.ones((H, W, 3)) * np.array([0.10, 0.092, 0.08]) * (0.7 + 0.5 * n[..., None])
save("ga_edge_dirt.png", rgb, a * 0.8)

print("끝")

# ---------------------------------------------------------------- 13. 실제 크기 달(판 5°, 원반 지름 0.55°) + 습한 도시 공기의 엷은 달무리
# 원반 무늬는 기존 달 그림(Textures/Polish/Decals/moon.png, 원반 = 판의 32%)에서 잘라 쓴다
src = Image.open(os.path.join(ROOT, "Assets", "ShadowProtocol", "Textures", "Polish", "Decals", "moon.png")).convert("RGBA")
S0 = src.size[0]
rd0 = 0.16 * S0
disc = src.crop((int(S0 / 2 - rd0), int(S0 / 2 - rd0), int(S0 / 2 + rd0), int(S0 / 2 + rd0)))
W = H = 512
PLATE_DEG, DISC_DEG = 5.0, 0.55
rd = DISC_DEG / PLATE_DEG / 2 * W  # 원반 반지름(픽셀)
dpx = int(round(rd * 2))
disc = np.asarray(disc.resize((dpx, dpx), Image.LANCZOS), np.float32) / 255
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
r = np.hypot(xx + 0.5 - W / 2, yy + 0.5 - H / 2)
rgb = np.zeros((H, W, 3), np.float32)
o = W // 2 - dpx // 2
dl = np.clip((rd - r) / 1.2, 0, 1)
rgb[o:o + dpx, o:o + dpx] = disc[..., :3] * 1.0
rgb *= dl[..., None]
# 달무리: 원반 밖으로 지수 감소(1° 안팎), 색은 살짝 따뜻한 회백(빛공해 섞인 습한 공기)
t = np.clip((r - rd) / (W / 2 - rd), 0, 1)
halo = 0.10 * np.exp(-t * 7.0) * (1 - t) ** 2
rgb += (1 - dl[..., None]) * halo[..., None] * np.array([1.0, 0.93, 0.82])
a = np.clip(dl + halo * 4, 0, 1)
Image.fromarray((np.clip(np.dstack([rgb, a]), 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, "moon_real.png"))
print("saved moon_real.png 원반 지름 px", dpx)
