# 결말 병원 복도 키트 재질 텍스처(코드 생성): BaseColor / Normal(OpenGL, +Y) / Mask(HDRP: R 금속, G AO, B 0, A 매끈함)
#   python -I gen_textures.py <텍스처 출력 폴더> <작업 폴더(atlas.json)>
# 글자는 모두 여기서 굽는다(맑은 고딕). 표지 모음(Signs · SignsLit)의 칸 자리는 atlas.json에 적어 build_hospital.py가 읽는다.
import sys, os, json, numpy as np
from PIL import Image, ImageDraw, ImageFont
OUT, WORK = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True); os.makedirs(WORK, exist_ok=True)
P = "Hosp_"

def fbm(n, beta=2.0, seed=0, aniso=(1.0, 1.0)):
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
    l = np.sqrt(dx * dx + dy * dy + 1)
    return np.stack([(-dx / l) * 0.5 + 0.5, (-dy / l) * 0.5 + 0.5, (1 / l) * 0.5 + 0.5], -1)
def lerp(a, b, t): return a + (b - a) * t
def col(c): return np.array(c, dtype=np.float64) / 255.0
def save(name, base, h, nstr, metal, smooth_, ao=None):
    n = base.shape[0]
    Image.fromarray((np.clip(base, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/{P}{name}_BaseColor.png")
    Image.fromarray((np.clip(normal_map(h, nstr), 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/{P}{name}_Normal.png")
    if ao is None: ao = np.ones((n, n))
    m = np.stack([np.broadcast_to(metal, (n, n)), np.broadcast_to(ao, (n, n)), np.zeros((n, n)), np.broadcast_to(smooth_, (n, n))], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/{P}{name}_Mask.png")
    print("  ", name, n)
def grid(n): return np.mgrid[0:n, 0:n] / n      # yy, xx

def plain(name, c, n=512, seed=1, sm=0.4, var=0.10, grain=0.25, scuff=0.0, dust=0.1, nstr=1.2, metal=0.0):
    """고르게 칠한 면: 큰 얼룩 + 잔 결 + 옆으로 긁힌 자국 + 먼지"""
    big = fbm(n, 2.6, seed); fine = fbm(n, 0.8, seed + 2); mid = fbm(n, 1.7, seed + 1)
    base = col(c)[None, None, :] * (1 - var / 2 + var * big[..., None]) * (0.98 + 0.04 * fine[..., None])
    d = smooth(fbm(n, 2.2, seed + 3), 0.55, 0.9) * dust
    base = lerp(base, base * 0.8 + 0.03, d[..., None])
    h = fine * grain + mid * grain * 0.4
    smo = sm * (0.9 + 0.2 * big) - d * 0.2
    if scuff > 0:
        s = smooth(fbm(n, 1.2, seed + 4, aniso=(16.0, 0.4)), 0.72, 0.8) * smooth(fbm(n, 2.0, seed + 5), 0.4, 0.7) * scuff
        base = lerp(base, base * 0.72, s[..., None]); smo = smo - s * 0.15
    save(name, base, h, nstr, metal, smo)

print("텍스처 생성 →", OUT)
# ---- 벽 윗부분: 따뜻한 흰 칠(롤러 결) + 손때
n = 1024
big = fbm(n, 2.7, 11); fine = fbm(n, 0.6, 12); mid = fbm(n, 1.6, 13)
base = col((188, 191, 180))[None, None, :] * (0.95 + 0.10 * big[..., None]) * (0.985 + 0.03 * fine[..., None])
st = smooth(fbm(n, 2.4, 14, aniso=(5.0, 0.5)), 0.62, 0.92) * 0.05                      # 아래로 흐른 얼룩
base = base * (1 - st[..., None])
save("WallPaint", base, fine * 0.35 + mid * 0.1, 1.0, 0.0, 0.22 + 0.06 * big)

# ---- 벽 아래 보호판(HPL): 1장 = 1.2 m, 세로 이음 1줄 + 침대 · 휠체어가 긁은 가로 자국
n = 1024; yy, xx = grid(n)
big = fbm(n, 2.6, 21); fine = fbm(n, 0.7, 22)
base = col((104, 136, 130))[None, None, :] * (0.94 + 0.12 * big[..., None]) * (0.98 + 0.04 * fine[..., None])
dj = np.minimum(xx, 1 - xx) * 1.2                                                      # 이음까지 거리(m)
joint = 1 - smooth(dj, 0.0015, 0.004)
base = base * (1 - 0.75 * joint[..., None])
sc = smooth(fbm(n, 1.2, 23, aniso=(18.0, 0.35)), 0.70, 0.78) * smooth(fbm(n, 2.2, 24), 0.35, 0.7)
band = np.exp(-((yy - 0.42) / 0.16) ** 2) + 0.6 * np.exp(-((yy - 0.8) / 0.1) ** 2)    # 그림 아래쪽 = 벽 아래쪽
sc = sc * np.clip(band, 0, 1) * 0.7
base = lerp(base, base * 1.35 + 0.04, sc[..., None])
save("Wainscot", base, fine * 0.12 - joint * 1.2 - sc * 0.3, 1.6, 0.0, np.clip(0.5 + 0.08 * (big - 0.5) - sc * 0.25, 0, 1), 1 - joint * 0.4)

# ---- 바닥: 얼룩무늬 비닐 장판(1장 = 1.8 m, 이음 용접선 1줄) + 광택, 끌린 자국
def vinyl_floor(name, c, seed, n=1024, seam=True):
    yy, xx = grid(n)
    big = fbm(n, 2.6, seed); fine = fbm(n, 0.4, seed + 1); mid = fbm(n, 1.4, seed + 2)
    r = np.random.default_rng(seed + 3)
    spk = blur((r.random((n, n)) > 0.985).astype(float), 0.9) * 9; spk2 = blur((r.random((n, n)) > 0.99).astype(float), 1.3) * 12
    base = col(c)[None, None, :] * (0.93 + 0.14 * big[..., None]) * (0.97 + 0.06 * mid[..., None])
    base = lerp(base, base * 0.62, np.clip(spk, 0, 1)[..., None]); base = lerp(base, base * 1.22 + 0.03, np.clip(spk2, 0, 1)[..., None])
    wear = smooth(fbm(n, 2.3, seed + 4), 0.45, 0.8)
    drag = smooth(fbm(n, 1.1, seed + 5, aniso=(0.3, 20.0)), 0.74, 0.8) * 0.5
    base = lerp(base, base * 0.8, drag[..., None])
    h = fine * 0.05
    smo = 0.62 - wear * 0.2 - drag * 0.15
    ao = np.ones((n, n))
    if seam:
        d = np.minimum(xx, 1 - xx) * 1.8; s = 1 - smooth(d, 0.002, 0.005)
        base = base * (1 - 0.35 * s[..., None]); h = h - s * 0.6; ao = ao - s * 0.3
    save(name, base, h, 1.2, 0.0, np.clip(smo, 0, 1), ao)
vinyl_floor("Floor", (150, 152, 142), 31)
vinyl_floor("FloorBorder", (84, 104, 102), 41, n=512, seam=False)

# ---- 천장 텍스(광물 섬유판 600 × 600, 1장 = 1.2 m = 2 × 2칸). 격자 띠: u 0.25 · 0.75, v 0 · 0.5
n = 1024; yy, xx = grid(n)
r = np.random.default_rng(51)
fine = fbm(n, 0.5, 52); big = fbm(n, 2.5, 53)
pin = blur((r.random((n, n)) > 0.992).astype(float), 0.8) * 10
fis = smooth(fbm(n, 1.0, 54, aniso=(1.0, 7.0)), 0.80, 0.86) * smooth(fbm(n, 1.8, 55), 0.5, 0.7)   # 길쭉한 벌레 먹은 무늬
hole = np.clip(pin + fis, 0, 1)
base = col((186, 186, 178))[None, None, :] * (0.96 + 0.08 * big[..., None]) * (0.98 + 0.04 * fine[..., None])
base = base * (1 - 0.45 * hole[..., None])
stain = smooth(fbm(n, 2.6, 56), 0.72, 0.95) * 0.22                                               # 물 얼룩
base = lerp(base, base * np.array([0.86, 0.78, 0.62])[None, None, :], stain[..., None])
du = np.minimum(np.abs(xx - 0.25), np.abs(xx - 0.75)) * 1.2
dv = np.minimum(np.minimum(yy, 1 - yy), np.abs(yy - 0.5)) * 1.2
d = np.minimum(du, dv)
tbar = 1 - smooth(d, 0.011, 0.0125); edge = (1 - smooth(d, 0.0125, 0.017)) * (1 - tbar)
base = lerp(base, col((204, 205, 200))[None, None, :] * (0.97 + 0.06 * big[..., None]), tbar[..., None])
base = base * (1 - 0.5 * edge[..., None])
h = fine * 0.2 - hole * 0.8 + tbar * 0.3 - edge * 0.9
save("Ceiling", base, h, 2.0, 0.0, 0.10 + tbar * 0.25, 1 - edge * 0.5 - hole * 0.3)

# ---- 병실 문짝: 밝은 나뭇결 HPL(결은 세로). 1장 = 1.2 m
n = 1024; yy, xx = grid(n)
warp = fbm(n, 2.6, 61, aniso=(0.2, 1.0)) * 0.05
ring = np.sin((xx + warp) * 2 * np.pi * 9) * 0.5 + 0.5
grain = fbm(n, 1.0, 63, aniso=(0.15, 14.0))
pore = smooth(fbm(n, 0.6, 64, aniso=(0.1, 22.0)), 0.66, 0.74)
t = np.clip(0.3 * ring + 0.7 * grain, 0, 1)
base = lerp(col((150, 118, 84)), col((184, 154, 116)), t[..., None]) * (0.96 + 0.08 * fbm(n, 2.6, 65)[..., None])
base = base * (1 - 0.22 * pore[..., None])
save("DoorHPL", base, grain * 0.15 - pore * 0.3, 1.0, 0.0, 0.42 + 0.06 * (t - 0.5) - pore * 0.08)

# ---- 헤어라인 스테인리스(결은 가로) · 칠한 문 · 문틀 · 그 밖
n = 512
hl = fbm(n, 0.9, 71, aniso=(40.0, 0.15)); big = fbm(n, 2.5, 72); fp = smooth(fbm(n, 2.0, 73), 0.6, 0.85)
g = 0.62 + 0.10 * (hl - 0.5) + 0.05 * (big - 0.5)
base = np.stack([g * 0.99, g, g * 1.01], -1) * (1 - 0.12 * fp[..., None])
save("Steel", base, hl * 0.5, 1.4, 0.95, np.clip(0.60 + 0.10 * (hl - 0.5) - fp * 0.18, 0, 1))
plain("DoorICU", (150, 163, 166), seed=80, sm=0.46, scuff=0.5, grain=0.12, dust=0.12)
plain("FramePaint", (92, 98, 102), seed=90, sm=0.42, scuff=0.4, grain=0.15)
plain("White", (198, 198, 192), n=256, seed=100, sm=0.5, grain=0.08, dust=0.2)
plain("Red", (150, 26, 22), n=256, seed=110, sm=0.55, grain=0.1, scuff=0.2)
plain("Dark", (30, 31, 33), n=256, seed=120, sm=0.3, grain=0.3, dust=0.3)
plain("Rail", (122, 86, 56), n=256, seed=130, sm=0.5, grain=0.1, scuff=0.3, var=0.14)
# 대기 의자 방석: 남색 인조 가죽(잔 주름)
n = 512
peb = blur(np.random.default_rng(141).random((n, n)), 1.1); peb = (peb - peb.min()) / (peb.max() - peb.min())
big = fbm(n, 2.5, 142)
base = col((34, 58, 90))[None, None, :] * (0.9 + 0.2 * big[..., None]) * (0.92 + 0.16 * peb[..., None])
save("Vinyl", base, peb * 0.6, 2.2, 0.0, 0.42 + 0.12 * (peb - 0.5))

# ============================================================ 글자 표지 모음
FR = "C:/Windows/Fonts/malgun.ttf"; FB = "C:/Windows/Fonts/malgunbd.ttf"
def F(size, bold=True): return ImageFont.truetype(FB if bold else FR, size)
class Atlas:
    def __init__(self, w, h, bg):
        self.im = Image.new("RGB", (w, h), bg); self.d = ImageDraw.Draw(self.im); self.w, self.h = w, h; self.rects = {}
        self.x = 8; self.y = 8; self.rowh = 0
    def cell(self, name, w, h, bg, at=None):
        if at is not None: self.x, self.y = at
        elif self.x + w + 8 > self.w: self.x = 8; self.y += self.rowh + 16; self.rowh = 0
        x0, y0 = self.x, self.y
        assert y0 + h + 4 <= self.h and x0 + w + 4 <= self.w, name
        self.d.rectangle((x0 - 4, y0 - 4, x0 + w + 3, y0 + h + 3), fill=bg)     # 번짐 막는 테두리
        self.rects[name] = [x0 / self.w, 1 - (y0 + h) / self.h, (x0 + w) / self.w, 1 - y0 / self.h]   # u0, v0(아래), u1, v1(위)
        self.x += w + 16; self.rowh = max(self.rowh, h)
        return x0, y0
    def text(self, xy, s, font, fill, anchor="mm"): self.d.text(xy, s, font=font, fill=fill, anchor=anchor)
    def arrow_up(self, cx, cy, s, fill):
        self.d.polygon([(cx, cy - s), (cx + s * 0.8, cy - s * 0.1), (cx + s * 0.3, cy - s * 0.1), (cx + s * 0.3, cy + s), (cx - s * 0.3, cy + s), (cx - s * 0.3, cy - s * 0.1), (cx - s * 0.8, cy - s * 0.1)], fill=fill)

A = Atlas(2048, 2048, (120, 120, 120)); d = A.d
TEAL = (38, 104, 110); NAVY = (24, 44, 78); WHITE = (236, 236, 230); INK = (28, 30, 34); PAPER = (226, 224, 214)

# 병실 번호판(0.22 × 0.30 m): 위 색 띠에 호수, 아래 이름표 꽂이 둘
def room_plate(key, num, ward, names):
    w, h = 440, 600; x, y = A.cell(key, w, h, (200, 202, 200))
    d.rectangle((x, y, x + w, y + h), fill=(206, 208, 206))
    d.rectangle((x, y, x + w, y + 210), fill=TEAL)
    A.text((x + w / 2, y + 92), num, F(124), WHITE); A.text((x + w / 2, y + 178), ward, F(34, False), (200, 226, 226))
    for i in range(2):
        yy0 = y + 236 + i * 176
        d.rectangle((x + 28, yy0, x + w - 28, yy0 + 152), fill=(150, 154, 154)); d.rectangle((x + 34, yy0 + 6, x + w - 34, yy0 + 146), fill=(176, 180, 180))
        if i < len(names) and names[i]:
            d.rectangle((x + 44, yy0 + 14, x + w - 44, yy0 + 138), fill=PAPER)
            nm, doc = names[i]
            A.text((x + 62, yy0 + 56), nm, F(50), INK, "lm"); A.text((x + 62, yy0 + 110), doc, F(26, False), (70, 74, 80), "lm")
            d.ellipse((x + w - 96, yy0 + 34, x + w - 62, yy0 + 68), fill=(60, 140, 90) if i == 0 else (200, 150, 40))
room_plate("plate_712", "712호", "7병동 · 내과", [("박*순", "담당의 내과 정*훈"), ("이*자", "담당의 내과 정*훈")])
room_plate("plate_713", "713호", "7병동 · 내과", [("김*태", "담당의 내과 오*영"), None])
room_plate("plate_716", "716호", "7병동 · 내과", [("최*임", "담당의 내과 오*영"), ("한*옥", "담당의 내과 정*훈")])

# 중환자실 면회 안내판(0.34 × 0.46 m)
w, h = 510, 600; x, y = A.cell("icu_visit", w, h, WHITE)
d.rectangle((x, y, x + w, y + h), fill=(232, 233, 228)); d.rectangle((x, y, x + w, y + 110), fill=NAVY)
A.text((x + w / 2, y + 55), "중환자실 면회 안내", F(46), WHITE)
A.text((x + 36, y + 170), "면회 시간", F(38), NAVY, "lm")
A.text((x + 36, y + 236), "오전  10:30 ~ 11:00", F(42), INK, "lm"); A.text((x + 36, y + 296), "오후   7:30 ~  8:00", F(42), INK, "lm")
d.line((x + 30, y + 340, x + w - 30, y + 340), fill=(150, 154, 160), width=3)
for i, s in enumerate(("· 한 번에 보호자 2명까지", "· 들어가기 전 손 소독 · 마스크", "· 12세 아래 어린이는 면회 불가", "· 급한 일은 인터폰으로")):
    A.text((x + 36, y + 384 + i * 50), s, F(30, False), INK, "lm")

# 게시판(1.0 × 0.75 m): 초록 펠트에 종이 안내문
w, h = 1000, 750; A.x = 8; A.y += A.rowh + 16; A.rowh = 0
x, y = A.cell("board", w, h, (60, 90, 70), at=(8, 624))
d.rectangle((x, y, x + w, y + h), fill=(54, 92, 70))
rr = np.random.default_rng(7)
for _ in range(5000):
    px, py = x + rr.integers(0, w), y + rr.integers(0, h); d.point((px, py), fill=(46 + int(rr.integers(0, 20)), 84 + int(rr.integers(0, 20)), 62 + int(rr.integers(0, 16))))
d.rectangle((x + 20, y + 14, x + w - 20, y + 84), fill=NAVY); A.text((x + w / 2, y + 49), "해령의료원  7병동 알림", F(44), WHITE)
def paper(px, py, pw, ph, title, lines, tint=PAPER, head=NAVY, pin=(190, 40, 40)):
    d.rectangle((px + 5, py + 6, px + pw + 5, py + ph + 6), fill=(36, 62, 48)); d.rectangle((px, py, px + pw, py + ph), fill=tint)
    A.text((px + pw / 2, py + 40), title, F(34), head)
    d.line((px + 18, py + 70, px + pw - 18, py + 70), fill=head, width=3)
    for i, s in enumerate(lines): A.text((px + 22, py + 104 + i * 38), s, F(23, False), INK, "lm")
    d.ellipse((px + pw / 2 - 9, py + 4, px + pw / 2 + 9, py + 22), fill=pin)
paper(x + 36, y + 110, 300, 300, "낙상 주의", ["침대 난간을 올려 주세요", "밤에는 호출 벨을 누르고", "간호사와 함께 움직이세요", "바닥 물기는 바로 알리기", "슬리퍼보다 운동화"], (232, 222, 170), (150, 60, 20))
paper(x + 356, y + 110, 300, 300, "손 위생 6단계", ["1. 손바닥   2. 손등", "3. 손가락 사이", "4. 두 손 모아", "5. 엄지   6. 손톱 밑", "30초 이상 문지르기"], (214, 228, 232), TEAL, (40, 90, 170))
paper(x + 676, y + 110, 290, 300, "보호자 안내", ["상주 보호자는 1명", "출입증을 꼭 달아 주세요", "밤 10시 뒤 병동 문 잠금", "야간 출입: 1층 응급실 쪽", "주차 정산은 1층 원무과"])
paper(x + 36, y + 434, 440, 290, "야간 당직 안내", ["7병동 간호사실   내선 7100", "중환자실           내선 7200", "원무과(야간)       내선 1119", "보안실              내선 1112"], (236, 236, 232))
paper(x + 500, y + 434, 466, 290, "소등 시간", ["병실 소등   밤 10:00", "복도 조명은 밤새 켜 둡니다", "TV는 밤 10시에 꺼 주세요", "면회는 정해진 시간에만"], (226, 216, 226), (90, 50, 110), (60, 150, 80))

# 천장 걸이 안내판 앞뒤(1.3 × 0.26 m)
A.x = 8; A.y += A.rowh + 16; A.rowh = 0
w, h = 1300, 260; x, y = A.cell("hang_front", w, h, NAVY, at=(8, 1456))
d.rectangle((x, y, x + w, y + h), fill=(22, 40, 72)); d.rectangle((x, y + h - 14, x + w, y + h), fill=(60, 170, 120))
A.arrow_up(x + 110, y + 122, 62, WHITE)
A.text((x + 220, y + 96), "중환자실", F(108), WHITE, "lm"); A.text((x + 700, y + 104), "ICU", F(100), (150, 230, 190), "lm")
A.text((x + 224, y + 200), "Intensive Care Unit", F(40, False), (190, 200, 216), "lm"); A.text((x + w - 40, y + 200), "7F", F(56), (190, 200, 216), "rm")
A.x = 8; A.y += A.rowh + 16; A.rowh = 0
x, y = A.cell("hang_back", w, h, NAVY, at=(8, 1732))
d.rectangle((x, y, x + w, y + h), fill=(22, 40, 72)); d.rectangle((x, y + h - 14, x + w, y + h), fill=(210, 160, 50))
A.arrow_up(x + 110, y + 122, 62, WHITE)
A.text((x + 220, y + 96), "엘리베이터", F(100), WHITE, "lm"); A.text((x + 780, y + 104), "7병동 간호사실", F(62), (236, 214, 150), "lm")
A.text((x + 224, y + 200), "Elevator  ·  Ward 7 Nurse Station", F(40, False), (190, 200, 216), "lm")

# 작은 것들
A.x = 8; A.y += A.rowh + 16; A.rowh = 0
w, h = 720, 240; x, y = A.cell("stk_staff", w, h, (176, 26, 26), at=(1032, 624))
d.rectangle((x, y, x + w, y + h), fill=(176, 26, 26)); d.rectangle((x + 10, y + 10, x + w - 10, y + h - 10), outline=WHITE, width=5)
A.text((x + w / 2, y + 92), "관계자 외 출입 금지", F(68), WHITE); A.text((x + w / 2, y + 180), "STAFF ONLY  ·  허가 없이 들어올 수 없습니다", F(27, False), (250, 220, 214))
x, y = A.cell("stk_auto", w, h, (22, 70, 140), at=(1032, 880))
d.rectangle((x, y, x + w, y + h), fill=(22, 70, 140)); d.rectangle((x + 10, y + 10, x + w - 10, y + h - 10), outline=WHITE, width=5)
A.text((x + w / 2, y + 92), "자 동 문", F(84), WHITE); A.text((x + w / 2, y + 180), "면회객은 오른쪽 인터폰을 눌러 주세요", F(32, False), (214, 226, 250))
w, h = 480, 150; x, y = A.cell("hydrant", w, h, WHITE, at=(1032, 1136))
d.rectangle((x, y, x + w, y + h), fill=(226, 226, 220)); A.text((x + w / 2, y + h / 2 - 4), "소 화 전", F(100), (176, 26, 26))
A.x = 8; A.y += A.rowh + 16; A.rowh = 0
w, h = 200, 300; x, y = A.cell("reader", w, h, INK, at=(1332, 1456))                       # 카드 리더(0.08 × 0.12 m)
d.rectangle((x, y, x + w, y + h), fill=(26, 28, 32)); d.rounded_rectangle((x + 40, y + 96, x + w - 40, y + 220), 14, outline=(110, 116, 124), width=5)
A.text((x + w / 2, y + 158), "카드", F(40), (130, 136, 144)); d.ellipse((x + 84, y + 34, x + 116, y + 66), fill=(210, 40, 30)); A.text((x + w / 2, y + 262), "출입 통제", F(26, False), (120, 124, 130))
w, h = 250, 400; x, y = A.cell("intercom", w, h, WHITE, at=(1548, 1456))                    # 인터폰(0.10 × 0.16 m)
d.rectangle((x, y, x + w, y + h), fill=(214, 214, 208))
for i in range(6): d.line((x + 60, y + 50 + i * 16, x + w - 60, y + 50 + i * 16), fill=(120, 122, 120), width=5)
d.ellipse((x + 85, y + 190, x + 165, y + 270), fill=(60, 120, 180), outline=(90, 94, 98), width=5); A.text((x + w / 2, y + 330), "호출", F(44), INK)
w, h = 240, 240; x, y = A.cell("exit_btn", w, h, WHITE, at=(1800, 1456))                    # 문 열림 단추(0.09 m)
d.rectangle((x, y, x + w, y + h), fill=(196, 198, 198)); d.ellipse((x + 50, y + 30, x + 190, y + 170), fill=(40, 150, 90), outline=(90, 94, 98), width=6); A.text((x + w / 2, y + 204), "문 열림", F(36), INK)
w, h = 220, 220; x, y = A.cell("sanitizer", w, h, WHITE, at=(1332, 1772))                   # 손 소독제 딱지
d.rectangle((x, y, x + w, y + h), fill=(224, 230, 232)); d.rectangle((x, y, x + w, y + 60), fill=TEAL); A.text((x + w / 2, y + 30), "손 소독제", F(36), WHITE)
A.text((x + w / 2, y + 112), "면회 전 · 후", F(30), INK); A.text((x + w / 2, y + 164), "꼭 손을 닦아 주세요", F(21, False), INK)
w, h = 230, 160; x, y = A.cell("sanitizer_sign", w, h, WHITE, at=(1808, 1712))              # 소독기 위 벽 딱지
d.rectangle((x, y, x + w, y + h), fill=(232, 232, 226)); d.rectangle((x, y, x + w, y + h), outline=TEAL, width=8)
A.text((x + w / 2, y + 56), "손 위생", F(50), TEAL); A.text((x + w / 2, y + 118), "들어가기 전 손 소독", F(21, False), INK)
w, h = 240, 300; x, y = A.cell("alarm_box", w, h, (176, 26, 26), at=(1780, 1140))           # 발신기(누름 단추)
d.rectangle((x, y, x + w, y + h), fill=(170, 28, 24)); d.ellipse((x + 60, y + 40, x + 180, y + 160), fill=(214, 210, 200), outline=(60, 20, 20), width=6)
A.text((x + w / 2, y + 100), "누름", F(34), (150, 26, 22)); A.text((x + w / 2, y + 228), "화재 발신기", F(34), WHITE)
w, h = 200, 500; x, y = A.cell("ext_label", w, h, (176, 26, 26), at=(1780, 624))           # 소화기 몸통 딱지
d.rectangle((x, y, x + w, y + h), fill=(150, 26, 22)); d.rectangle((x + 20, y + 120, x + w - 20, y + 380), fill=(228, 226, 216))
A.text((x + w / 2, y + 170), "소화기", F(46), (150, 26, 22));
for i, s in enumerate(("1. 안전핀을 뽑는다", "2. 불 쪽을 향한다", "3. 손잡이를 쥔다")): A.text((x + 30, y + 236 + i * 42), s, F(17, False), INK, "lm")
w, h = 64, 64; A.x, A.y = 1570, 1900
for key, c in (("sw_steel", (150, 152, 154)), ("sw_white", (214, 214, 208)), ("sw_dark", (30, 31, 33)), ("sw_navy", (22, 40, 72))):
    x, y = A.cell(key, w, h, c); d.rectangle((x, y, x + w, y + h), fill=c)
# 살짝 낡게: 잔 얼룩
arr = np.asarray(A.im).astype(np.float64) / 255.0
g = fbm(2048, 2.4, 901); f2 = fbm(2048, 0.8, 902)
arr = arr * (0.93 + 0.10 * g[..., None]) * (0.98 + 0.04 * f2[..., None])
save("Signs", arr, f2 * 0.08, 0.8, 0.0, 0.34 + 0.08 * g)

# 불 들어오는 표지: 「중환자실 ICU」(1.4 × 0.26 m), 비상구 유도등(0.36 × 0.15 m)
L = Atlas(2048, 1024, (10, 40, 22)); d = L.d
w, h = 1960, 364; x, y = L.cell("icu_sign", w, h, (16, 110, 60))
d.rectangle((x, y, x + w, y + h), fill=(18, 122, 66)); d.rectangle((x + 14, y + 14, x + w - 14, y + h - 14), outline=(180, 240, 206), width=6)
d.rectangle((x + 60, y + 160, x + 180, y + 204), fill=WHITE); d.rectangle((x + 98, y + 122, x + 142, y + 242), fill=WHITE)       # 십자
L.text((x + 250, y + 170), "중환자실", F(240), (250, 255, 250), "lm"); L.text((x + 1290, y + 150), "ICU", F(210), (250, 255, 250), "lm")
L.text((x + 1296, y + 298), "Intensive Care Unit", F(58, False), (214, 250, 228), "lm")
w, h = 720, 300; x, y = L.cell("exit_sign", w, h, (18, 122, 66))
d.rectangle((x, y, x + w, y + h), fill=(236, 244, 236)); d.rectangle((x, y, x + 300, y + h), fill=(18, 132, 70))
d.ellipse((x + 150, y + 40, x + 196, y + 86), fill=WHITE)                                                                       # 달리는 사람(간단히)
d.line((x + 170, y + 92, x + 140, y + 170), fill=WHITE, width=26); d.line((x + 140, y + 170, x + 190, y + 250), fill=WHITE, width=22); d.line((x + 140, y + 170, x + 80, y + 236), fill=WHITE, width=22)
d.line((x + 160, y + 112, x + 230, y + 150), fill=WHITE, width=18); d.line((x + 160, y + 112, x + 96, y + 128), fill=WHITE, width=18)
L.text((x + 510, y + 110), "비상구", F(120), (18, 122, 66)); L.text((x + 510, y + 220), "EXIT", F(80), (18, 122, 66))
L.im.save(f"{OUT}/{P}SignsLit_BaseColor.png"); print("   SignsLit")
json.dump({"Signs": A.rects, "SignsLit": L.rects}, open(os.path.join(WORK, "atlas.json"), "w", encoding="utf-8"), indent=1)
print("끝")
