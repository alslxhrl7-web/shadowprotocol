# 실내 다듬기 텍스처 생성 (2026-12-11, 사용자 "실내 소품 다듬기")
# 사용: python Tools/gen_interior_textures.py
# 출력: Assets/ShadowProtocol/Textures/Interior/*.png (첫 인자로 다른 폴더를 주면 그곳에 쓴다 — 비교용)
# 글꼴: Noto Sans KR (SIL Open Font License) — C:/Windows/Fonts/NotoSansKR-VF.ttf
# 이야기(STORY.md 6판 「7번 창고」, 2026-12-15에 6판으로 맞춤: 02:31 충돌·중상, 02:43 119 호출 11분 지연, 경비조 특별 수당)와 이어지는 소품 글: 게시판의 7번 야드 사고 기사·근무 수칙,
# 화이트보드의 「#0417 사고 원본 기록 → 09:00 폐기」, 아르고스 화면의 분류(미확인 → 내부 구조를 아는 자 → 전문 침입자 → GHOST-7)와
# 사고 당일 로그, 금고의 기록 카드(아르고스 원본 로그 출력지)·봉인 보관함 라벨.
import os, math, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "Assets", "ShadowProtocol", "Textures", "Interior")
os.makedirs(OUT, exist_ok=True)
FONT = "C:/Windows/Fonts/NotoSansKR-VF.ttf"
rng = np.random.default_rng(1211)


def font(size, weight=500):
    f = ImageFont.truetype(FONT, size)
    try:
        f.set_variation_by_axes([weight])
    except Exception:
        pass
    return f


def tile_noise(n, freq, seed):
    """이음매 없는 잡음(주파수 영역에서 걸러 낸 백색 잡음), 평균 0 표준편차 1"""
    r = np.random.default_rng(seed)
    w = r.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None]
    fx = np.fft.fftfreq(n)[None, :]
    f = np.hypot(fx, fy) * n
    filt = np.exp(-(f / freq) ** 2)
    out = np.real(np.fft.ifft2(np.fft.fft2(w) * filt))
    return (out - out.mean()) / (out.std() + 1e-8)


def save_rgb(name, rgb):
    Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8), "RGB").save(os.path.join(OUT, name))
    print("saved", name)


def save_img(name, im):
    im.save(os.path.join(OUT, name))
    print("saved", name)


def normal_from_height(h, strength):
    gy, gx = np.gradient(h)
    nx, ny, nz = -gx * strength, gy * strength, np.ones_like(h)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.dstack([nx / l * 0.5 + 0.5, ny / l * 0.5 + 0.5, nz / l * 0.5 + 0.5])


# ---------------------------------------------------------------- 벽 도장(위쪽): 2 m = 1 타일, 얼룩·오렌지 껍질 질감
N = 1024
mott = tile_noise(N, 6, 1) * 0.5 + tile_noise(N, 22, 2) * 0.3 + tile_noise(N, 160, 3) * 0.2
base = np.array([0.56, 0.555, 0.52])
rgb = base[None, None, :] * (1 + 0.035 * mott[..., None])
save_rgb("wall_plaster.png", rgb)
peel = tile_noise(N, 220, 4)
save_rgb("wall_plaster_n.png", normal_from_height(peel, 0.12))

# ---------------------------------------------------------------- 벽 아랫단(도장 강판): 가로 2 m, 세로 = 아랫단 높이 전체(아래쪽 긁힘·때)
H2, W2 = 512, 1024
x = np.arange(W2)[None, :] / W2
y = np.arange(H2)[:, None] / H2  # 0 = 위
panel = np.array([0.19, 0.235, 0.245])
n1 = tile_noise(W2, 10, 5)[:H2, :]
n2 = tile_noise(W2, 90, 6)[:H2, :]
rgb = panel[None, None, :] * (1 + 0.05 * n1[..., None] + 0.03 * n2[..., None])
# 1 m마다 세로 이음(짙은 선 + 옆의 밝은 모서리)
for sx in (0.0, 0.5):
    d = np.abs(((x - sx + 0.5) % 1.0) - 0.5) * W2
    rgb *= (1 - 0.55 * np.exp(-(d / 1.6) ** 2))[..., None]
    rgb *= (1 + 0.10 * np.exp(-((d - 3.5) / 1.5) ** 2))[..., None]
# 바닥 쪽 때(신발·밀대 자국)와 긁힘
grime = np.clip((y - 0.55) / 0.45, 0, 1) ** 1.6 * (0.6 + 0.4 * (tile_noise(W2, 18, 7)[:H2, :] * 0.5 + 0.5))
rgb *= (1 - 0.35 * grime)[..., None]
im = Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8), "RGB")
d = ImageDraw.Draw(im)
for _ in range(70):
    sx_, sy_ = rng.uniform(0, W2), rng.uniform(H2 * 0.35, H2 * 0.95)
    L = rng.uniform(10, 60)
    a = rng.uniform(-0.3, 0.3)
    c = int(rng.uniform(70, 110))
    d.line([(sx_, sy_), (sx_ + L * math.cos(a), sy_ + L * math.sin(a))], fill=(c, c + 6, c + 8), width=1)
save_img("wall_panel.png", im)

# ---------------------------------------------------------------- 게시판(코르크 1.6 x 1.0 m) + 붙은 종이들
CW, CH = 1600, 1000
cork = tile_noise(2048, 300, 8)[:CH, :CW] * 0.5 + tile_noise(2048, 60, 9)[:CH, :CW] * 0.5
dots = (rng.random((CH, CW)) < 0.03) * rng.uniform(-0.5, 0.5, (CH, CW))
c = np.array([0.55, 0.40, 0.25])
rgb = c[None, None, :] * (1 + 0.16 * cork[..., None] + 0.25 * dots[..., None])
board = Image.fromarray((np.clip(rgb, 0, 1) * 255).astype(np.uint8), "RGB").convert("RGBA")


def paper(w, h, tint=(242, 240, 232), shadow=True):
    p = Image.new("RGBA", (w, h), tint + (255,))
    return p


def pin(img, x, y, col):
    d = ImageDraw.Draw(img)
    d.ellipse((x - 9, y - 9, x + 9, y + 9), fill=col + (255,))
    d.ellipse((x - 4, y - 6, x + 1, y - 1), fill=(255, 255, 255, 150))


def place(dst, src, x, y, angle):
    s = src.rotate(angle, resample=Image.BICUBIC, expand=True)
    sh = Image.new("RGBA", s.size, (0, 0, 0, 0))
    sh.paste((0, 0, 0, 110), mask=s.split()[3])
    sh = sh.filter(ImageFilter.GaussianBlur(6))
    dst.alpha_composite(sh, (x + 6, y + 8))
    dst.alpha_composite(s, (x, y))


# (1) 근무 교대표
p = paper(520, 380)
d = ImageDraw.Draw(p)
d.text((24, 16), "7번 창고 근무 교대표", font=font(34, 800), fill=(20, 20, 24))
d.text((24, 60), "12월 둘째 주 · 야간조", font=font(20, 500), fill=(80, 80, 85))
cols = ["구역", "월", "화", "수", "목", "금"]
names = [["야드", "박", "박", "최", "최", "박"], ["홀", "김", "정", "김", "정", "김"], ["사무동", "이", "이", "윤", "윤", "이"], ["서버실", "AI", "AI", "AI", "AI", "AI"]]
for i, t in enumerate(cols):
    d.text((24 + i * 80, 104), t, font=font(22, 700), fill=(30, 30, 35))
for r_, row in enumerate(names):
    yy = 146 + r_ * 50
    d.line([(20, yy - 8), (500, yy - 8)], fill=(150, 150, 150), width=1)
    for i, t in enumerate(row):
        d.text((24 + i * 80, yy), t, font=font(22, 500), fill=(40, 40, 60) if t != "AI" else (30, 90, 170))
d.text((24, 352), "※ 서버실은 아르고스 단독 감시. 출입 금지.", font=font(17, 600), fill=(170, 30, 30))
place(board, p, 60, 70, 1.5); pin(board, 320, 84, (200, 40, 40))

# (2) 신문 조각 — 7번 야드 사고(3주 전)
p = paper(430, 520, (226, 220, 204))
d = ImageDraw.Draw(p)
d.text((20, 14), "해령일보 · 사회", font=font(22, 800), fill=(40, 40, 40))
d.line([(18, 48), (412, 48)], fill=(60, 60, 60), width=2)
d.text((20, 60), "해령항 야간 하역 사고", font=font(36, 800), fill=(15, 15, 15))
d.text((20, 112), "벨로스 \"작업자 부주의\"", font=font(28, 700), fill=(30, 30, 30))
ph = Image.new("RGBA", (180, 130), (120, 125, 128, 255))
pd = ImageDraw.Draw(ph)
pd.rectangle((0, 0, 180, 130), fill=(70, 74, 80, 255))           # 밤 야드 사진
pd.rectangle((0, 96, 180, 130), fill=(48, 50, 54, 255))
pd.line([(40, 96), (40, 14), (150, 14)], fill=(150, 120, 60, 255), width=6)   # 크레인
pd.line([(150, 14), (150, 52)], fill=(120, 120, 120, 255), width=2)
pd.rectangle((128, 52, 172, 80), fill=(140, 52, 40, 255))        # 매달린 컨테이너
pd.ellipse((36, 8, 46, 18), fill=(230, 60, 50, 255))             # 경고등
for k in range(5):
    pd.line([(6 + k * 36, 106), (24 + k * 36, 106)], fill=(200, 180, 60, 255), width=3)  # 통제선
p.alpha_composite(ph, (20, 160))
for i in range(11):
    yy = 160 + i * 26
    x0 = 214 if yy < 300 else 20
    w_ = 200 if yy < 300 else 390
    d.line([(x0, yy + 10), (x0 + w_ * rng.uniform(0.7, 1.0), yy + 10)], fill=(110, 110, 110), width=7)
d.text((20, 470), "…동료들 \"그날 크레인 안전장치가…\"", font=font(18, 500), fill=(50, 50, 50))
p = p.filter(ImageFilter.GaussianBlur(0.4))
place(board, p, 640, 60, -2.5); pin(board, 850, 74, (40, 90, 190))

# (3) 보안 수칙
p = paper(380, 420, (250, 246, 210))
d = ImageDraw.Draw(p)
d.text((20, 16), "보안 수칙 (개정)", font=font(36, 800), fill=(150, 20, 20))
rules = ["1. 순찰 경로는 아르고스가 정한다", "2. 이상 징후는 즉시 무전", "3. 금고 구역 단독 진입 금지", "4. 7번 야드 사고 언급 금지", "5. 위반 시 특별 수당 회수"]  # 6판: 경비조 입막음 수당
for i, t in enumerate(rules):
    d.text((20, 84 + i * 62), t, font=font(21, 500), fill=(30, 30, 30))
place(board, p, 1130, 90, 2); pin(board, 1320, 104, (230, 190, 30))

# (4) 포스트잇 몇 장
for (x_, y_, a_, col, txt) in [(120, 520, -4, (250, 230, 90), "열쇠 반납!"), (330, 560, 3, (140, 220, 160), "도윤 형\n쾌유 기원"), (1150, 600, -6, (250, 160, 170), "커피 X")]:
    p = paper(170, 160, col)
    d = ImageDraw.Draw(p)
    d.multiline_text((14, 22), txt, font=font(26, 600), fill=(40, 40, 60), spacing=8)
    place(board, p, x_, y_, a_)
# (5) 시설 배치도 축소본
p = paper(420, 300)
d = ImageDraw.Draw(p)
d.text((16, 10), "출입 통제 구역", font=font(24, 800), fill=(20, 20, 20))
d.rectangle((30, 60, 390, 280), outline=(40, 40, 40), width=3)
d.rectangle((30, 60, 390, 130), outline=(40, 40, 40), width=2)
d.rectangle((280, 60, 390, 130), fill=(220, 60, 60), outline=(40, 40, 40), width=2)
d.text((292, 80), "금고", font=font(22, 800), fill=(255, 255, 255))
place(board, p, 640, 620, 1); pin(board, 850, 632, (200, 40, 40))
save_img("corkboard.png", board.convert("RGB"))

# ---------------------------------------------------------------- 포스터 3장(0.6 x 0.85 m)
PW, PH = 600, 850


def poster_base(bg):
    return Image.new("RGB", (PW, PH), bg)


p = poster_base((246, 244, 236))
d = ImageDraw.Draw(p)
d.rectangle((0, 0, PW, 230), fill=(24, 130, 70))
d.rectangle((PW // 2 - 45, 40, PW // 2 + 45, 190), fill=(255, 255, 255))
d.rectangle((PW // 2 - 115, 70, PW // 2 + 115, 160), fill=(255, 255, 255))
d.text((PW // 2, 330), "안전 제일", font=font(96, 900), fill=(24, 110, 60), anchor="mm")
d.text((PW // 2, 440), "작업 전 보호구 착용", font=font(38, 700), fill=(30, 30, 30), anchor="mm")
d.text((PW // 2, 500), "지게차 통로 진입 주의", font=font(38, 700), fill=(30, 30, 30), anchor="mm")
d.rectangle((40, 600, PW - 40, 760), outline=(24, 110, 60), width=4)
d.text((PW // 2, 655), "무재해 312일", font=font(48, 800), fill=(24, 110, 60), anchor="mm")
d.text((PW // 2, 720), "벨로스 시큐리티 안전관리팀", font=font(24, 500), fill=(80, 80, 80), anchor="mm")
save_img("poster_safety.png", p)

p = poster_base((16, 22, 34))
d = ImageDraw.Draw(p)
cx, cy = PW // 2, 260
for r_ in (150, 110, 70):
    d.ellipse((cx - r_ * 1.6, cy - r_, cx + r_ * 1.6, cy + r_), outline=(90, 170, 230), width=3)
d.ellipse((cx - 50, cy - 50, cx + 50, cy + 50), fill=(90, 170, 230))
d.ellipse((cx - 20, cy - 20, cx + 20, cy + 20), fill=(16, 22, 34))
d.text((PW // 2, 470), "ARGOS", font=font(80, 900), fill=(140, 200, 240), anchor="mm")
d.text((PW // 2, 545), "아르고스가 지켜봅니다", font=font(40, 700), fill=(230, 235, 240), anchor="mm")
d.text((PW // 2, 610), "모든 움직임은 기록되고 학습됩니다.", font=font(26, 500), fill=(160, 175, 190), anchor="mm")
d.text((PW // 2, 780), "VELOS SECURITY · 적응형 경비 시스템", font=font(22, 500), fill=(110, 130, 150), anchor="mm")
save_img("poster_argos.png", p)

# 비상 대피도(레벨 평면을 줄여 그림: x -40..16, z -20..20)
p = poster_base((250, 250, 248))
d = ImageDraw.Draw(p)
d.rectangle((0, 0, PW, 110), fill=(30, 140, 70))
d.text((PW // 2, 55), "비상 대피도", font=font(56, 900), fill=(255, 255, 255), anchor="mm")


def M(xw, zw):
    return (40 + (xw + 40) / 56 * 520, 790 - (zw + 20) / 40 * 640)


def R(x0, z0, x1, z1, **kw):
    a, b = M(x0, z1), M(x1, z0)
    d.rectangle((a[0], a[1], b[0], b[1]), **kw)


R(-40, -20, -16, 20, outline=(150, 150, 150), width=2)
R(-16, -12, 16, 11.5, outline=(30, 30, 30), width=4)
R(-16, 11.5, 5.5, 20, outline=(30, 30, 30), width=4)
R(5.5, 11.5, 16, 20, outline=(30, 30, 30), width=4)
for xx in (-7, 0.5):
    a, b = M(xx, 14.5), M(xx, 20)
    d.line([a, b], fill=(30, 30, 30), width=3)
a, b = M(-16, 14.25), M(5.5, 14.25)
d.line([a, b], fill=(30, 30, 30), width=3)
for (x_, z_, t) in [(-28, 0, "야드"), (0, 0, "메인 홀"), (-11, 17.2, "경비실"), (-3.3, 17.2, "사무실"), (3, 17.2, "창고"), (10.8, 16, "서버실")]:
    d.text(M(x_, z_), t, font=font(22, 700), fill=(40, 40, 40), anchor="mm")
# 대피 화살표(녹색)
for path in [[(-3.3, 13.1), (-14, 13.1), (-16.5, 13.1)], [(0, 0), (-15, -1), (-18, -1)]]:
    pts = [M(*q) for q in path]
    d.line(pts, fill=(30, 160, 80), width=8)
    ex, ey = pts[-1]
    d.polygon([(ex - 4, ey - 16), (ex - 4, ey + 16), (ex - 26, ey)], fill=(30, 160, 80))
here = M(-5.5, 12.6)
d.ellipse((here[0] - 13, here[1] - 13, here[0] + 13, here[1] + 13), fill=(220, 40, 40))
d.text((here[0] + 18, here[1] + 10), "현 위치", font=font(22, 800), fill=(220, 40, 40))
d.text((PW // 2, 820), "소화기 ● · 비상구 ▶", font=font(22, 600), fill=(80, 80, 80), anchor="mm")
save_img("poster_evac.png", p)

# ---------------------------------------------------------------- 화이트보드(1.8 x 0.9 m)
WW, WH = 1440, 720
wb = Image.new("RGB", (WW, WH), (236, 238, 240))
arr = np.asarray(wb, np.float32) / 255
ghost = tile_noise(2048, 40, 11)[:WH, :WW]
arr = arr * (1 - 0.025 * np.clip(ghost, 0, 3)[..., None])  # 지운 마커 자국
wb = Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))
d = ImageDraw.Draw(wb)
blue, red, black = (30, 60, 160), (190, 30, 30), (30, 30, 35)
d.text((60, 40), "12월 처리 일정", font=font(64, 800), fill=black)
d.line([(60, 128), (560, 128)], fill=black, width=4)
items = [("#0409", "하역 일지 보관", "사무동"), ("#0412", "CCTV 백업", "덮어쓰기"), ("#0417", "사고 원본 기록", "금고 → 폐기 ★")]
for i, (a_, b_, c_) in enumerate(items):
    yy = 170 + i * 90
    col = red if a_ == "#0417" else blue
    d.text((70, yy), a_, font=font(46, 800), fill=col)
    d.text((260, yy), b_, font=font(46, 600), fill=col)
    d.text((640, yy), "→ " + c_, font=font(46, 600), fill=col)
d.ellipse((50, 330, 1080, 420), outline=red, width=5)
d.text((80, 470), "* #0417 열람 금지 — 본사 법무팀 지시", font=font(40, 700), fill=red)
d.text((80, 545), "* 감사 보존 종료 내일 09:00 → 물리 폐기", font=font(40, 600), fill=blue)
# 오른쪽: 순찰 도식
d.rectangle((1110, 80, 1380, 400), outline=black, width=4)
d.line([(1150, 360), (1150, 130), (1340, 130), (1340, 300)], fill=blue, width=5)
d.polygon([(1340, 320), (1326, 296), (1354, 296)], fill=blue)
d.text((1120, 420), "순찰 B안", font=font(40, 700), fill=black)
save_img("whiteboard.png", wb)

# ---------------------------------------------------------------- 벽시계 판(512)
C = 512
cl = Image.new("RGB", (C, C), (244, 244, 240))
d = ImageDraw.Draw(cl)
for i in range(60):
    a = i / 60 * 2 * math.pi
    r0 = 228 if i % 5 else 210
    d.line([(C / 2 + math.sin(a) * r0, C / 2 - math.cos(a) * r0), (C / 2 + math.sin(a) * 244, C / 2 - math.cos(a) * 244)], fill=(20, 20, 20), width=3 if i % 5 else 8)
for h in range(1, 13):
    a = h / 12 * 2 * math.pi
    d.text((C / 2 + math.sin(a) * 175, C / 2 - math.cos(a) * 175), str(h), font=font(48, 700), fill=(20, 20, 20), anchor="mm")
d.text((C / 2, C / 2 + 80), "VELOS", font=font(24, 600), fill=(120, 120, 120), anchor="mm")
# 바늘: 새벽 2시 47분
for frac, L, w in [((2 + 47 / 60) / 12, 120, 12), (47 / 60, 190, 8)]:
    a = frac * 2 * math.pi
    d.line([(C / 2, C / 2), (C / 2 + math.sin(a) * L, C / 2 - math.cos(a) * L)], fill=(15, 15, 15), width=w)
d.ellipse((C / 2 - 12, C / 2 - 12, C / 2 + 12, C / 2 + 12), fill=(180, 30, 30))
save_img("clock_face.png", cl)

# ---------------------------------------------------------------- 작은 표지(소화기 · 고압 위험 · CCTV)
p = Image.new("RGB", (300, 600), (200, 30, 30))
d = ImageDraw.Draw(p)
d.text((150, 150), "소", font=font(150, 900), fill=(255, 255, 255), anchor="mm")
d.text((150, 300), "화", font=font(150, 900), fill=(255, 255, 255), anchor="mm")
d.text((150, 450), "기", font=font(150, 900), fill=(255, 255, 255), anchor="mm")
save_img("sign_extinguisher.png", p)

p = Image.new("RGB", (512, 512), (250, 205, 30))
d = ImageDraw.Draw(p)
d.polygon([(256, 40), (470, 400), (42, 400)], outline=(20, 20, 20), width=22)
d.polygon([(270, 120), (215, 270), (262, 270), (235, 370), (310, 225), (262, 225), (290, 120)], fill=(20, 20, 20))
d.text((256, 455), "고압 위험", font=font(62, 900), fill=(20, 20, 20), anchor="mm")
save_img("sign_highvoltage.png", p)

p = Image.new("RGB", (640, 360), (250, 205, 30))
d = ImageDraw.Draw(p)
d.rectangle((10, 10, 630, 350), outline=(20, 20, 20), width=10)
d.rounded_rectangle((50, 110, 210, 190), 14, fill=(20, 20, 20))
d.polygon([(210, 130), (260, 105), (260, 195), (210, 170)], fill=(20, 20, 20))
d.text((440, 130), "CCTV", font=font(80, 900), fill=(20, 20, 20), anchor="mm")
d.text((440, 235), "24시간 녹화 중", font=font(46, 800), fill=(20, 20, 20), anchor="mm")
save_img("sign_cctv.png", p)
print("done")

# ---------------------------------------------------------------- 사무실 비닐 타일(1.2 m = 1 타일 묶음, 0.3 m 타일 4 x 4)
V = 1024
t = V // 4
vin = np.zeros((V, V, 3), np.float32)
r2 = np.random.default_rng(77)
fine = tile_noise(V, 260, 12)
chips = tile_noise(V, 120, 13)
for i in range(4):
    for j in range(4):
        base_ = np.array([0.50, 0.49, 0.45]) * r2.uniform(0.93, 1.05)
        vin[i * t:(i + 1) * t, j * t:(j + 1) * t] = base_
vin *= (1 + 0.03 * fine[..., None])
vin += (np.clip(chips - 1.6, 0, 1) * 0.12)[..., None] * np.array([-0.4, -0.4, -0.35])
yy, xx = np.mgrid[0:V, 0:V]
seam = (np.minimum(yy % t, t - 1 - yy % t) < 1.5) | (np.minimum(xx % t, t - 1 - xx % t) < 1.5)
vin[seam] *= 0.72
save_rgb("vinyl_tile.png", vin)

# ================================================================ 홀·서버실 2판(2026-12-11, 사용자 "더 다듬고")
# ---- 아르고스 벽 화면 배경(1.6 x 0.9 m → 1600 x 900). 숫자·막대·상태 문구는 실행 중에 바뀌는 별도 판(ArgosScreen.cs)
SW, SH = 1600, 900
bg = Image.new("RGB", (SW, SH), (6, 12, 22))
d = ImageDraw.Draw(bg)
for x in range(0, SW, 40):
    d.line([(x, 0), (x, SH)], fill=(10, 20, 34))
for y in range(0, SH, 40):
    d.line([(0, y), (SW, y)], fill=(10, 20, 34))
cx, cy = 190, 200
for r_ in (120, 86, 52):
    d.ellipse((cx - r_ * 1.5, cy - r_, cx + r_ * 1.5, cy + r_), outline=(70, 160, 220), width=4)
d.ellipse((cx - 36, cy - 36, cx + 36, cy + 36), fill=(90, 180, 235))
d.ellipse((cx - 14, cy - 14, cx + 14, cy + 14), fill=(6, 12, 22))
d.text((390, 120), "ARGOS", font=font(96, 900), fill=(140, 205, 245))
d.text((392, 235), "적응형 경비 분석 · 제7창고", font=font(40, 600), fill=(120, 150, 175))
d.line([(60, 350), (SW - 60, 350)], fill=(40, 90, 130), width=3)
d.text((70, 380), "침입체", font=font(40, 600), fill=(120, 150, 175))
d.text((230, 372), "미확인 #7", font=font(56, 900), fill=(230, 235, 240))
d.text((70, 470), "정체 확신도", font=font(52, 800), fill=(200, 215, 230))
d.rectangle((70, 690, 1080, 740), outline=(70, 140, 190), width=4)   # 막대 틀(막대 판은 x 74~1076)
for i in range(11):
    x = 74 + i * 100.2
    d.line([(x, 742), (x, 758)], fill=(70, 140, 190), width=2)
d.text((70, 770), "분류", font=font(40, 600), fill=(120, 150, 175))
log = ["11-20 02:14 안전 정지 해제", "11-20 02:31 크레인 7 충돌", "11-20 02:43 119 호출(지연)", "11-21 삭제 요청 — 거부", "11-27 삭제 요청 — 거부", "12-04 삭제 요청 — 거부"]
for i, t in enumerate(log):
    d.text((1180, 400 + i * 62), t, font=font(28, 500), fill=(90, 130, 160))
d.rectangle((1150, 380, 1560, 790), outline=(30, 70, 100), width=2)
save_img("argos_screen_bg.png", bg)

# ---- 숫자 묶음: 0~9, % (11칸, 칸 120 x 180)
DW_, DH_ = 120, 180
dg = Image.new("RGB", (DW_ * 11, DH_), (0, 0, 0))
d = ImageDraw.Draw(dg)
for i, ch in enumerate("0123456789%"):
    d.text((i * DW_ + DW_ // 2, DH_ // 2 + 4), ch, font=font(170 if ch != "%" else 120, 800), fill=(255, 255, 255), anchor="mm")
save_img("argos_digits.png", dg)

# ---- 상태 문구 4줄(각 900 x 90)
lines = ["분류: 미확인 침입체", "분류: 내부 구조를 아는 자", "분류: 전문 침입자", "분류: GHOST-7"]
st = Image.new("RGB", (900, 90 * 4), (0, 0, 0))
d = ImageDraw.Draw(st)
for i, t in enumerate(lines):
    d.text((10, i * 90 + 45), t, font=font(54, 800), fill=(255, 255, 255), anchor="lm")
save_img("argos_status.png", st)

# ---- 랙 상태 불빛 띠(64 x 2048, 검은 바탕 가산). 실행 중에 보이는 창을 위아래로 건너뛰며 깜빡이게 한다(LedPanel.cs)
LW, LH = 64, 2048
led = Image.new("RGB", (LW, LH), (0, 0, 0))
d = ImageDraw.Draw(led)
r3 = np.random.default_rng(5)
palette = [(40, 255, 90), (40, 255, 90), (40, 255, 90), (60, 160, 255), (255, 170, 30)]
for row in range(0, LH, 16):
    for colx in (12, 32, 52):
        if r3.random() < 0.55:
            c = palette[r3.integers(0, len(palette))]
            d.ellipse((colx - 4, row + 4, colx + 4, row + 12), fill=c)
led = led.filter(ImageFilter.GaussianBlur(0.8))
save_img("rack_leds.png", led)

# ---- 홀 매다는 구역 표지(1.2 x 0.6 m → 960 x 480)
for k, (letter, sub) in enumerate([("A", "수입 잡화"), ("B", "기계 부품"), ("C", "출고 대기")]):
    zs = Image.new("RGB", (960, 480), (236, 190, 30))
    d = ImageDraw.Draw(zs)
    d.rectangle((14, 14, 946, 466), outline=(20, 20, 20), width=14)
    d.rectangle((40, 40, 330, 440), fill=(20, 20, 20))
    d.text((185, 238), letter, font=font(330, 900), fill=(236, 190, 30), anchor="mm")
    d.text((640, 170), f"{letter} 구역", font=font(110, 900), fill=(20, 20, 20), anchor="mm")
    d.text((640, 320), sub, font=font(70, 700), fill=(40, 35, 20), anchor="mm")
    arr = np.asarray(zs, np.float32) / 255 * (1 - 0.035 * np.clip(tile_noise(1024, 90, 20 + k)[:480, :960, None], 0, 2))  # 약한 때(1판은 위장 무늬처럼 셌다)
    save_rgb(f"sign_zone_{letter}.png", arr)

# ---- 서버실 통풍 바닥판(0.6 m 한 장, 알파 = 칠한 부분)
P = 512
tile_ = np.full((P, P, 3), 0.62, np.float32)
a = np.ones((P, P), np.float32)
yy, xx = np.mgrid[0:P, 0:P]
holes = (((xx % 16) - 8) ** 2 + ((yy % 16) - 8) ** 2 < 14) & (xx > 40) & (xx < P - 40) & (yy > 40) & (yy < P - 40)
tile_[holes] = 0.05
edge = (np.minimum(np.minimum(xx, P - 1 - xx), np.minimum(yy, P - 1 - yy)) < 4)
tile_[edge] = 0.2
im = Image.fromarray((np.clip(tile_, 0, 1) * 255).astype(np.uint8)).convert("RGBA")
save_img("vent_tile.png", im)


# ================================================================ 이야기 6판(2026-12-15): 금고의 기록 카드 = 아르고스 원본 로그 출력지
MONO = "C:/Windows/Fonts/consola.ttf"


def mono(size):
    try:
        return ImageFont.truetype(MONO, size)
    except OSError:
        return font(size, 500)


CW, CH = 768, 512
card = Image.new("RGB", (CW, CH), (226, 224, 214))
arr = np.asarray(card, np.float32) / 255
stain = tile_noise(1024, 6, 41)[:CH, :CW]
arr = arr * (1 - 0.04 * np.clip(stain, 0, 2)[..., None])                  # 손때
yy, xx = np.mgrid[0:CH, 0:CW]
edge = np.minimum(np.minimum(xx, CW - 1 - xx), np.minimum(yy, CH - 1 - yy)) / 40.0
arr = arr * (0.88 + 0.12 * np.clip(edge, 0, 1))[..., None]
card = Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))
d = ImageDraw.Draw(card)
ink = (28, 30, 34)
d.rectangle((0, 0, CW, 70), fill=(36, 52, 70))
d.text((30, 35), "ARGOS · 원본 로그", font=font(36, 800), fill=(200, 225, 245), anchor="lm")
d.text((CW - 30, 35), "#0417", font=mono(34), fill=(200, 225, 245), anchor="rm")
rows = [("02:14", "크레인7 안전 정지 해제 · 사유: 하역 마감"), ("02:31", "크레인7 충돌 — 작업자 1명 중상"), ("02:43", "119 호출 — 11분 지연 · 사유: 현장 정리")]
for k, (tm, tx) in enumerate(rows):
    y_ = 110 + k * 62
    d.text((40, y_), tm, font=mono(32), fill=(150, 30, 20) if tm in ("02:14", "02:43") else ink)
    d.text((150, y_ - 2), tx, font=font(28, 600), fill=ink)
d.line([(40, 316), (CW - 40, 316)], fill=(140, 140, 140), width=2)
d.text((40, 334), "보고서 기재: 작업자 부주의", font=font(28, 500), fill=(90, 90, 90))
d.line([(40, 352), (390, 352)], fill=(150, 30, 20), width=3)                       # 줄 그음
d.text((40, 392), "삭제 요청 3회 — 거부", font=font(32, 800), fill=(150, 30, 20))
d.text((40, 440), "사실 기록은 삭제하지 않는다.", font=font(28, 600), fill=ink)
st_ = Image.new("RGBA", (170, 170), (0, 0, 0, 0))
sd = ImageDraw.Draw(st_)
sd.ellipse((6, 6, 164, 164), outline=(190, 35, 25, 220), width=8)
sd.text((85, 70), "폐기", font=font(46, 900), fill=(190, 35, 25, 220), anchor="mm")
sd.text((85, 118), "09:00", font=mono(30), fill=(190, 35, 25, 220), anchor="mm")
st_ = st_.rotate(-14, resample=Image.BICUBIC)
card = card.convert("RGBA")
card.alpha_composite(st_, (CW - 200, CH - 196))
card = card.filter(ImageFilter.GaussianBlur(0.45))
save_img("recipe_card.png", card)   # 파일 이름은 씬 재질이 참조하므로 그대로 둔다

# ---- 봉인 보관함 라벨(512 x 192): 빨간 바탕 + 흰 글씨
tl_ = Image.new("RGB", (512, 192), (150, 24, 18))
d = ImageDraw.Draw(tl_)
d.rectangle((8, 8, 503, 183), outline=(235, 220, 200), width=6)
d.text((256, 76), "봉인 · #0417", font=font(70, 900), fill=(252, 240, 225), anchor="mm")
d.text((256, 148), "아르고스 원본 로그 · 09:00 폐기", font=font(30, 700), fill=(235, 220, 200), anchor="mm")
save_img("recipe_tin_label.png", tl_)
