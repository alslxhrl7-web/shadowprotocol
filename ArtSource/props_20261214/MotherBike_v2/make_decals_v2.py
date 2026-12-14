# -*- coding: utf-8 -*-
"""마더 오토바이 v2 그림: 배달통 옆면 붓글씨("새벽분식" / "배달"), 뒷면 스티커 자국, 번호판, 속도계 눈금판.
글씨는 글꼴이 아니라 획(붓 자국)을 직접 그린다 — 가게 주인이 페인트 붓으로 쓴 느낌.
python -I make_decals_v2.py <출력 폴더>"""
import sys, os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

out = sys.argv[1]
rng = np.random.default_rng(11)
BOLD = "C:/Windows/Fonts/malgunbd.ttf"

# ---------------------------------------------------------------- 붓글씨
# 글자마다 획 목록. 좌표는 글자 칸(0~1, y 아래로). 'c'로 시작하는 획은 부드럽게 휜다.
G = {
    "새": [("c", (0.31, 0.10), (0.24, 0.44), (0.05, 0.80)), ("c", (0.27, 0.36), (0.36, 0.60), (0.52, 0.80)),
          ("l", (0.66, 0.12), (0.655, 0.86)), ("l", (0.66, 0.47), (0.89, 0.46)), ("l", (0.895, 0.03), (0.89, 0.97))],
    "벽": [("l", (0.10, 0.07), (0.105, 0.52)), ("l", (0.46, 0.06), (0.455, 0.52)), ("l", (0.10, 0.29), (0.46, 0.285)), ("l", (0.10, 0.52), (0.46, 0.515)),
          ("l", (0.61, 0.21), (0.85, 0.205)), ("l", (0.61, 0.39), (0.85, 0.385)), ("l", (0.855, 0.03), (0.85, 0.61)),
          ("l", (0.17, 0.71), (0.83, 0.70), (0.80, 0.985))],
    "분": [("l", (0.22, 0.03), (0.225, 0.40)), ("l", (0.77, 0.03), (0.765, 0.40)), ("l", (0.22, 0.215), (0.77, 0.21)), ("l", (0.22, 0.40), (0.77, 0.395)),
          ("l", (0.05, 0.555), (0.95, 0.54)), ("l", (0.50, 0.55), (0.495, 0.70)),
          ("l", (0.20, 0.755), (0.205, 0.965), (0.88, 0.955))],
    "식": [("c", (0.35, 0.05), (0.27, 0.34), (0.05, 0.61)), ("c", (0.30, 0.29), (0.41, 0.46), (0.58, 0.60)),
          ("l", (0.855, 0.02), (0.85, 0.65)),
          ("l", (0.17, 0.73), (0.83, 0.72), (0.80, 0.99))],
    "배": [("l", (0.08, 0.13), (0.085, 0.80)), ("l", (0.45, 0.12), (0.445, 0.80)), ("l", (0.08, 0.45), (0.45, 0.445)), ("l", (0.08, 0.80), (0.45, 0.795)),
          ("l", (0.665, 0.08), (0.66, 0.90)), ("l", (0.66, 0.49), (0.90, 0.48)), ("l", (0.905, 0.02), (0.90, 0.98))],
    "달": [("l", (0.52, 0.075), (0.12, 0.085), (0.125, 0.47), (0.54, 0.46)),
          ("l", (0.785, 0.02), (0.78, 0.59)), ("l", (0.78, 0.30), (0.97, 0.295)),
          ("l", (0.15, 0.665), (0.80, 0.655), (0.80, 0.805), (0.165, 0.81), (0.17, 0.975), (0.86, 0.965))],
}


def catmull(pts, sub=24):
    P = [pts[0]] + list(pts) + [pts[-1]]
    o = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = [np.array(q, float) for q in P[i - 1:i + 3]]
        for s in range(sub):
            t = s / sub
            o.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    o.append(np.array(pts[-1], float))
    return o


def stroke_points(kind, pts):
    if kind == "c":
        return catmull(pts)
    o = []
    for a, b in zip(pts[:-1], pts[1:]):
        a, b = np.array(a, float), np.array(b, float)
        for s in range(24):
            o.append(a + (b - a) * s / 24)
    o.append(np.array(pts[-1], float))
    return o


def brush_text(draw_mask, text, x0, y0, size, gap, width):
    """draw_mask: L 그림에 붓 자국을 찍는다. size: 글자 칸 한 변(픽셀)"""
    d = ImageDraw.Draw(draw_mask)
    x = x0
    for ch in text:
        if ch == " ":
            x += size * 0.5
            continue
        rot = rng.normal(0, 0.025)
        dy = rng.normal(0, size * 0.018)
        sc = 1 + rng.normal(0, 0.03)
        for st in G[ch]:
            pts = stroke_points(st[0], [(p[0] + rng.normal(0, 0.008), p[1] + rng.normal(0, 0.008)) for p in st[1:]])
            # 실제 길이로 다시 나눈다
            L = sum(np.linalg.norm(pts[i + 1] - pts[i]) for i in range(len(pts) - 1)) * size
            n = max(int(L / 1.5), 8)
            idx = np.linspace(0, len(pts) - 1, n)
            w0 = width * (1 + rng.normal(0, 0.07))
            for k, fi in enumerate(idx):
                i = min(int(fi), len(pts) - 2)
                p = pts[i] + (pts[i + 1] - pts[i]) * (fi - i)
                t = k / (n - 1)
                # 붓을 댈 때 굵고, 끝에서 가늘게 빠진다
                r = w0 * (1.12 - 0.22 * t - 0.35 * max(t - 0.82, 0) / 0.18 + 0.10 * math.exp(-t * 14))
                u, v = (p[0] - 0.5) * sc, (p[1] - 0.5) * sc
                px = x + size * (0.5 + u * math.cos(rot) - v * math.sin(rot))
                py = y0 + dy + size * (0.5 + u * math.sin(rot) + v * math.cos(rot))
                d.ellipse((px - r, py - r * 0.92, px + r, py + r * 0.92), fill=255)
        x += size + gap
    return x


def noise_img(w, h, cell, blur=0):
    n = rng.random((max(h // cell, 2), max(w // cell, 2))).astype(np.float32)
    im = Image.fromarray((n * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
    if blur:
        im = im.filter(ImageFilter.GaussianBlur(blur))
    return np.asarray(im, np.float32) / 255


def paint_layer(mask, color, wear_amt=0.5):
    """붓 자국 가림판 -> 물감(RGBA float). 마른 붓 줄무늬와 닳아 지워진 자리"""
    h, w = mask.size[1], mask.size[0]
    m = np.asarray(mask.filter(ImageFilter.GaussianBlur(1.3)), np.float32) / 255
    streak = noise_img(w, h, 3)[:, :]                       # 잔 얼룩
    hs = np.asarray(Image.fromarray((rng.random((h // 2, 6)) * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC), np.float32) / 255
    big = noise_img(w, h, 70, 6)
    mid = noise_img(w, h, 14, 2)
    wear = np.clip((big * 0.75 + mid * 0.45 + hs * 0.25 - (0.38 + wear_amt * 0.28)) * 5.0, 0, 1)
    a = m * (0.55 + 0.45 * wear) * (0.86 + 0.14 * streak)
    a = np.where(wear < 0.08, a * 0.35, a)
    col = np.zeros((h, w, 4), np.float32)
    shade = 0.82 + 0.3 * mid
    for i in range(3):
        col[..., i] = np.clip(color[i] * shade, 0, 255)
    col[..., 3] = np.clip(a, 0, 1) * 255
    return col


def over(dst, src):
    a = src[..., 3:4] / 255
    dst[..., :3] = dst[..., :3] * (1 - a) + src[..., :3] * a
    dst[..., 3:4] = np.maximum(dst[..., 3:4], src[..., 3:4])
    return dst


# ---------------------------------------------------------------- 배달통 옆면 (0.37 m x 0.23 m)
W, H = 1480, 920
canvas = np.zeros((H, W, 4), np.float32)
m1 = Image.new("L", (W, H), 0)
brush_text(m1, "새벽분식", 70, 70, 300, 46, 21)
canvas = over(canvas, paint_layer(m1, (150, 22, 14), 0.45))
m2 = Image.new("L", (W, H), 0)
x_end = brush_text(m2, "배달", 250, 520, 250, 50, 18)
d2 = ImageDraw.Draw(m2)
# 붓으로 그은 밑줄(오른쪽으로 갈수록 살짝 올라간다)
for k in range(600):
    t = k / 599
    px = 90 + t * (W - 190)
    py = 455 - 18 * t + 5 * math.sin(t * 7)
    r = 9 * (1.1 - 0.5 * t)
    d2.ellipse((px - r, py - r, px + r, py + r), fill=255)
canvas = over(canvas, paint_layer(m2, (22, 44, 120), 0.55))
# 전화번호 대신 손으로 쓴 동그라미 둘과 화살표 같은 붓 자국(배달 표시)
m3 = Image.new("L", (W, H), 0)
d3 = ImageDraw.Draw(m3)
cx, cy = 1010, 650
for k in range(260):
    a = k / 259 * 2 * math.pi * 1.04
    px, py = cx + 105 * math.cos(a - 1.2), cy + 92 * math.sin(a - 1.2)
    r = 8 * (1.15 - 0.4 * k / 259)
    d3.ellipse((px - r, py - r, px + r, py + r), fill=255)
f = ImageFont.truetype(BOLD, 0 + 118)
tmp = Image.new("L", (W, H), 0)
ImageDraw.Draw(tmp).text((cx - 60, cy - 84), "24", font=f, fill=255)
m3 = Image.fromarray(np.maximum(np.asarray(m3), np.asarray(tmp.rotate(4, center=(cx, cy), resample=Image.BICUBIC))))
canvas = over(canvas, paint_layer(m3, (150, 22, 14), 0.6))
Image.fromarray(np.clip(canvas, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(out, "_decal_box_side.png"))

# ---------------------------------------------------------------- 배달통 뒷면: 떼다 만 스티커 자국 (0.26 m x 0.25 m)
W, H = 1040, 1000
c = np.zeros((H, W, 4), np.float32)


def torn(mask_fn, color, keep=0.5, glue=True, seed_cell=22):
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    # 가장자리가 반듯하지 않게 좌표를 살짝 흔든다
    wob = (noise_img(W, H, 26, 3) - 0.5) * 16
    inside = mask_fn(xx + wob, yy + wob[::-1])
    soft = np.asarray(Image.fromarray((inside * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(7)), np.float32) / 255
    ring = np.clip(1 - np.abs(soft - 0.5) * 2.4, 0, 1) * (soft > 0.05)       # 스티커 둘레에 낀 때
    big = noise_img(W, H, seed_cell * 3, 8)
    fine = noise_img(W, H, 5, 1)
    paper = (inside > 0.5) & ((big + (fine - 0.5) * 0.12) > (1 - keep))
    lay = np.zeros((H, W, 4), np.float32)
    if glue:  # 끈끈이 자국: 옅게 누렇고, 둘레만 조금 진하다
        g = (inside > 0.5) * (0.16 + 0.12 * noise_img(W, H, 30, 4)) + ring * 0.3
        lay[..., 0], lay[..., 1], lay[..., 2] = 104, 92, 66
        lay[..., 3] = np.clip(g, 0, 1) * 255
    pc = np.zeros((H, W, 4), np.float32)
    sh = 0.86 + 0.2 * noise_img(W, H, 18, 3)
    for i in range(3):
        pc[..., i] = np.clip(color[i] * sh, 0, 255)
    pa = np.asarray(Image.fromarray((paper * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.4)), np.float32)
    pc[..., 3] = pa * 0.94
    return over(lay, pc)


def rrect(x0, y0, x1, y1, ang=0.0):
    ca, sa = math.cos(ang), math.sin(ang)
    mx, my = (x0 + x1) / 2, (y0 + y1) / 2

    def fn(xx, yy):
        u = (xx - mx) * ca + (yy - my) * sa
        v = -(xx - mx) * sa + (yy - my) * ca
        return ((np.abs(u) < (x1 - x0) / 2) & (np.abs(v) < (y1 - y0) / 2)).astype(np.float32)
    return fn


def disc(cx, cy, r):
    return lambda xx, yy: (((xx - cx) ** 2 + (yy - cy) ** 2) < r * r).astype(np.float32)


c = over(c, torn(rrect(90, 120, 560, 400, 0.05), (206, 198, 176), keep=0.42))        # 종이 스티커(대부분 뜯김)
c = over(c, torn(disc(760, 300, 150), (176, 150, 40), keep=0.62))                     # 바랜 노란 동그라미 스티커
c = over(c, torn(rrect(140, 560, 700, 700, -0.04), (60, 96, 150), keep=0.30))         # 파란 띠 스티커(거의 없음)
c = over(c, torn(rrect(620, 640, 960, 900, 0.1), (214, 210, 200), keep=0.72, seed_cell=40))  # 흰 딱지
# 흰 딱지 위에 매직으로 쓴 것 같은 줄(읽히지 않는 메모)
mm = Image.new("L", (W, H), 0)
dm = ImageDraw.Draw(mm)
for row in range(3):
    px, py = 660, 700 + row * 55
    pts = []
    for k in range(60):
        px += 4.2
        pts.append((px, py + 9 * math.sin(k * 0.9 + row) + rng.normal(0, 2.5) + k * 0.35))
    dm.line(pts, fill=255, width=6)
ink = paint_layer(mm, (26, 26, 34), 0.5)
ink[..., 3] *= (c[..., 3] > 150)  # 종이가 남은 데만
c = over(c, ink)
Image.fromarray(np.clip(c, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(out, "_decal_box_rear.png"))

# ---------------------------------------------------------------- 번호판 (0.21 m x 0.115 m)
W, H = 840, 460
im = Image.new("RGBA", (W, H), (224, 224, 212, 255))
d = ImageDraw.Draw(im)
d.rounded_rectangle((9, 9, W - 10, H - 10), radius=24, outline=(22, 22, 22, 255), width=10)
f = ImageFont.truetype(BOLD, 120)
t = "부산 남 가"
d.text(((W - d.textlength(t, font=f)) / 2, 24), t, font=f, fill=(22, 22, 22, 255))
f = ImageFont.truetype(BOLD, 222)
t = "7007"
d.text(((W - d.textlength(t, font=f)) / 2, 168), t, font=f, fill=(22, 22, 22, 255))
for bx in (60, W - 60):  # 봉인 나사 자리
    d.ellipse((bx - 16, 40, bx + 16, 72), fill=(120, 120, 118, 255), outline=(40, 40, 40, 255), width=3)
im.save(os.path.join(out, "_decal_plate.png"))

# ---------------------------------------------------------------- 속도계 눈금판 (지름 0.072 m)
S = 512
im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
d.ellipse((6, 6, S - 7, S - 7), fill=(214, 208, 186, 255))
d.ellipse((6, 6, S - 7, S - 7), outline=(30, 30, 30, 255), width=8)
f = ImageFont.truetype(BOLD, 40)
cx = cy = S / 2
for i in range(0, 13):
    a = math.radians(225 - i * 22.5)
    for j, (r0, r1, wd) in enumerate(((196, 228, 7),)):
        d.line((cx + r0 * math.cos(a), cy - r0 * math.sin(a), cx + r1 * math.cos(a), cy - r1 * math.sin(a)), fill=(25, 25, 25, 255), width=wd)
    if i < 12:
        a2 = math.radians(225 - (i + 0.5) * 22.5)
        d.line((cx + 210 * math.cos(a2), cy - 210 * math.sin(a2), cx + 228 * math.cos(a2), cy - 228 * math.sin(a2)), fill=(25, 25, 25, 255), width=3)
    if i % 2 == 0:
        s = str(i * 10)
        tw = d.textlength(s, font=f)
        d.text((cx + 158 * math.cos(a) - tw / 2, cy - 158 * math.sin(a) - 26), s, font=f, fill=(25, 25, 25, 255))
# 빨간 띠(고속 구간)
d.arc((34, 34, S - 35, S - 35), start=-(225 - 9 * 22.5) % 360, end=-(225 - 12 * 22.5) % 360, fill=(170, 30, 20, 255), width=9)
# 적산계 창
d.rectangle((cx - 78, cy + 62, cx + 78, cy + 104), fill=(20, 20, 20, 255))
f2 = ImageFont.truetype(BOLD, 34)
d.text((cx - 70, cy + 60), "4 8 2 1 7", font=f2, fill=(226, 226, 220, 255))
f3 = ImageFont.truetype(BOLD, 26)
d.text((cx - 34, cy - 78), "km/h", font=f3, fill=(25, 25, 25, 255))
# 바늘(0에 멈춤) + 축
a = math.radians(225)
d.line((cx - 30 * math.cos(a), cy + 30 * math.sin(a), cx + 190 * math.cos(a), cy - 190 * math.sin(a)), fill=(190, 40, 20, 255), width=9)
d.ellipse((cx - 26, cy - 26, cx + 26, cy + 26), fill=(20, 20, 20, 255))
im.save(os.path.join(out, "_decal_gauge.png"))
print("[decals v2] ok")
