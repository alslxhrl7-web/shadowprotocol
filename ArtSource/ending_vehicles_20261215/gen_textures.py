# 결말 구급차 텍스처(2026-12-15): 글자 · 표지 아틀라스, 반사 바둑무늬, 환자 감시 장치 화면
#   python gen_textures.py <텍스처 폴더>
# 아틀라스 칸의 위치는 build_vehicles.py의 ATLAS와 같아야 한다(픽셀, 왼쪽 위 원점).
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
FB = "C:/Windows/Fonts/malgunbd.ttf"
FR = "C:/Windows/Fonts/malgun.ttf"
rnd = random.Random(119)

# 아틀라스 칸(x0, y0, x1, y1)
ATLAS = {
    "title":   (0, 0, 2048, 400),       # 「119 구급대」 빨강
    "station": (0, 420, 2048, 660),     # 「해령소방서」 남색
    "star":    (0, 680, 512, 1192),     # 생명의 별(파랑)
    "plate":   (560, 700, 1584, 916),   # 번호판(흰 바탕)
    "call":    (560, 940, 2048, 1100),  # 「긴급신고 119」 작은 글씨
    "chevron": (0, 1220, 1024, 1732),   # 뒷문 빨강 · 노랑 빗살(불투명)
    "front":   (1040, 1220, 2048, 1460),# 앞 지붕 「119 구급대」 흰 바탕 없이 빨강(작은 칸)
    "label":   (1040, 1480, 2048, 1640),# 실내 수납장 표지 「응급처치」 · 「산소」
    "fuel":    (1040, 1660, 1296, 1916),# 연료 주입구 뚜껑(동그라미)
}

def fit_text(draw, box, text, font_path, fill, pad=0.08, stroke=0, stroke_fill=None, spacing_ratio=0.0):
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    size = int(h * 0.95)
    while size > 8:
        f = ImageFont.truetype(font_path, size)
        bb = draw.textbbox((0, 0), text, font=f, stroke_width=stroke)
        tw, th = bb[2] - bb[0], bb[3] - bb[1]
        if tw <= w * (1 - 2 * pad) and th <= h * (1 - 2 * pad): break
        size -= 4
    cx = x0 + (w - tw) / 2 - bb[0]
    cy = y0 + (h - th) / 2 - bb[1]
    draw.text((cx, cy), text, font=f, fill=fill, stroke_width=stroke, stroke_fill=stroke_fill)

def star_of_life(img, box, blue=(22, 74, 160, 255)):
    x0, y0, x1, y1 = box
    s = x1 - x0; cx, cy = x0 + s / 2, y0 + s / 2
    d = ImageDraw.Draw(img)
    arm_w, arm_l = s * 0.17, s * 0.47
    for k in range(3):
        a = math.radians(90 + k * 60)
        dx, dy = math.cos(a), -math.sin(a)
        px, py = -dy, dx
        pts = [(cx + dx * arm_l + px * arm_w, cy + dy * arm_l + py * arm_w), (cx + dx * arm_l - px * arm_w, cy + dy * arm_l - py * arm_w),
               (cx - dx * arm_l - px * arm_w, cy - dy * arm_l - py * arm_w), (cx - dx * arm_l + px * arm_w, cy - dy * arm_l + py * arm_w)]
        d.polygon(pts, fill=blue)
    # 흰 테두리 대신 가운데 지팡이와 뱀(흰색)
    wst = s * 0.035
    d.rectangle([cx - wst, cy - s * 0.36, cx + wst, cy + s * 0.36], fill=(245, 245, 245, 255))
    pts = []
    for i in range(60):
        t = i / 59.0
        yy = cy + s * 0.30 - t * s * 0.58
        xx = cx + math.sin(t * math.pi * 3.2) * s * 0.07
        pts.append((xx, yy))
    d.line(pts, fill=(245, 245, 245, 255), width=int(s * 0.035))
    d.ellipse([cx - s * 0.05, cy - s * 0.34, cx + s * 0.05, cy - s * 0.27], fill=(245, 245, 245, 255))

def atlas():
    img = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    red = (196, 22, 32, 255); navy = (20, 38, 86, 255)
    fit_text(d, ATLAS["title"], "119 구급대", FB, red, pad=0.03)
    fit_text(d, ATLAS["station"], "해령소방서", FB, navy, pad=0.04)
    star_of_life(img, ATLAS["star"])
    # 번호판: 흰 바탕, 검은 테, 가상 번호
    x0, y0, x1, y1 = ATLAS["plate"]
    d.rounded_rectangle([x0, y0, x1, y1], radius=18, fill=(236, 236, 232, 255), outline=(20, 20, 20, 255), width=8)
    fit_text(d, (x0 + 20, y0 + 6, x1 - 20, y1 - 6), "38다 7119", FB, (16, 16, 16, 255), pad=0.06)
    fit_text(d, ATLAS["call"], "화재 · 구조 · 구급 신고는 119", FB, navy, pad=0.05)
    # 빗살: 45도 빨강 · 노랑(반사지) — 불투명
    x0, y0, x1, y1 = ATLAS["chevron"]
    w, h = x1 - x0, y1 - y0
    yy, xx = np.mgrid[0:h, 0:w]
    band = ((xx + yy) // 128) % 2
    arr = np.zeros((h, w, 4), np.uint8)
    arr[band == 0] = (200, 24, 28, 255)
    arr[band == 1] = (236, 196, 20, 255)
    img.paste(Image.fromarray(arr, "RGBA"), (x0, y0))
    fit_text(d, ATLAS["front"], "119 구급대", FB, red, pad=0.04)
    x0, y0, x1, y1 = ATLAS["label"]
    d.rounded_rectangle([x0, y0, x1, y1], radius=12, fill=(250, 250, 250, 255), outline=red, width=6)
    fit_text(d, (x0, y0, x1, y1), "응급처치 · 산소 · 기도확보", FB, red, pad=0.06)
    x0, y0, x1, y1 = ATLAS["fuel"]
    d.ellipse([x0 + 6, y0 + 6, x1 - 6, y1 - 6], fill=(214, 214, 210, 255), outline=(40, 40, 40, 255), width=10)
    img.save(os.path.join(OUT, "Amb_Decal.png"))

def checker():
    # 2 × 2 칸(노랑 · 초록) 한 장을 반복한다. 반사지 특유의 잔 마름모 결을 아주 약하게 넣는다
    n = 256; h = 128
    yy, xx = np.mgrid[0:n, 0:n]
    cell = ((xx // h) + (yy // h)) % 2
    yel = np.array([214, 222, 30], np.float32); grn = np.array([18, 112, 58], np.float32)
    rgb = np.where(cell[..., None] == 0, yel, grn)
    prism = ((np.sin(xx * 0.9 + yy * 0.9) * np.sin(xx * 0.9 - yy * 0.9)) * 4.0)[..., None]
    rgb = np.clip(rgb + prism, 0, 255)
    # 칸 경계에 아주 가는 이음선
    edge = ((xx % h) < 2) | ((yy % h) < 2)
    rgb[edge] *= 0.85
    Image.fromarray(rgb.astype(np.uint8), "RGB").save(os.path.join(OUT, "Amb_Checker.png"))

def screen():
    # 환자 감시 장치 화면: 검은 바탕에 심전도(초록) · 산소포화도(하늘) · 혈압(빨강) 줄과 숫자
    w, h = 512, 256
    img = Image.new("RGB", (w, h), (2, 4, 6))
    d = ImageDraw.Draw(img)
    def trace(y, col, kind):
        pts = []
        for x in range(8, 360):
            t = x / 360.0
            if kind == 0:
                v = 1.5 * math.sin(x * 0.7) * math.sin(x * 0.13)  # 평탄선(환자 없음)
            elif kind == 1:
                v = 0.0
            else:
                v = 0.0
            pts.append((x, y - v))
        d.line(pts, fill=col, width=3)
    trace(62, (60, 230, 90), 0); trace(140, (80, 200, 240), 1); trace(212, (240, 200, 60), 2)
    f = ImageFont.truetype(FB, 44); fs = ImageFont.truetype(FB, 20)
    d.text((380, 30), "HR", font=fs, fill=(60, 230, 90)); d.text((410, 22), "0", font=f, fill=(60, 230, 90))
    d.text((380, 110), "SpO", font=fs, fill=(80, 200, 240)); d.text((430, 102), "--", font=f, fill=(80, 200, 240))
    d.text((380, 186), "NIBP", font=fs, fill=(240, 200, 60)); d.text((440, 180), "--", font=f, fill=(240, 200, 60))
    d.line([(368, 0), (368, h)], fill=(30, 40, 50), width=2)
    img.save(os.path.join(OUT, "Amb_Screen.png"))

atlas(); checker(); screen()
print("textures ok", OUT)
