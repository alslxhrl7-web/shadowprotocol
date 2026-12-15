# 소품 3종 텍스처 계산(위치 기반 절차적). python compose_props.py <이름> <작업 폴더> <출력 폴더>
import numpy as np, sys, json, math
from PIL import Image, ImageDraw, ImageFont, ImageFilter
PROP, WK, OUT = sys.argv[1], sys.argv[2], sys.argv[3]; N = 2048
pos = np.load(WK + "/pos.npy")[::-1]; nrm = np.load(WK + "/nrm.npy")[::-1]; attr = np.load(WK + "/attr.npy")[::-1]; ao = np.clip(np.load(WK + "/ao.npy")[::-1], 0, 1)
info = json.load(open(WK + "/info.json", encoding="utf-8")); FR = info["_frames"]
hit = attr[..., 2] > 0.015; pid = np.where(hit, np.rint(attr[..., 0] * 32), -1).astype(int); bev = (attr[..., 1] * 32 > 0.5) & hit
Pb = (pos - 0.5) / 0.25; Nb = nrm * 2 - 1
X, Y, Z = -Pb[..., 0], Pb[..., 2], -Pb[..., 1]; NX, NY, NZ = -Nb[..., 0], Nb[..., 2], -Nb[..., 1]     # Unity 그룹 좌표
def sm(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def vnoise(scale, seed, st=(1, 1, 1)):
    p = np.stack([X * st[0], Y * st[1], Z * st[2]], -1) * scale; i = np.floor(p).astype(np.int64); f = p - i; f = f * f * (3 - 2 * f)
    def h(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761); n = (n ^ (n >> 13)) * 1274126177; n = n ^ (n >> 16); return (n & 0xFFFF) / 32767.5 - 1
    r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                r = r + (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2]) * h(i[..., 0] + dx, i[..., 1] + dy, i[..., 2] + dz)
    return r
def fbm(scale, seed, st=(1, 1, 1)): return 0.55 * vnoise(scale, seed, st) + 0.3 * vnoise(scale * 2.3, seed + 1, st) + 0.15 * vnoise(scale * 5.1, seed + 2, st)
def mix(col, c2, m): m = np.clip(m, 0, 1)[..., None]; return col * (1 - m) + np.array(c2, float) * m
def sample(img, fr):
    c, u, v = np.array(fr["c"]), np.array(fr["u"]), np.array(fr["v"]); D = np.stack([X, Y, Z], -1) - c
    s = D @ u / fr["w"] + 0.5; t = D @ v / fr["h"] + 0.5; ins = (s >= 0) & (s <= 1) & (t >= 0) & (t <= 1)
    a = np.asarray(img.convert("RGB"), float) / 255; H_, W_ = a.shape[:2]
    xi = np.clip(s * (W_ - 1), 0, W_ - 1); yi = np.clip((1 - t) * (H_ - 1), 0, H_ - 1); x0 = np.floor(xi).astype(int); y0 = np.floor(yi).astype(int); x1 = np.minimum(x0 + 1, W_ - 1); y1 = np.minimum(y0 + 1, H_ - 1)
    fx = (xi - x0)[..., None]; fy = (yi - y0)[..., None]
    return (a[y0, x0] * (1 - fx) + a[y0, x1] * fx) * (1 - fy) + (a[y1, x0] * (1 - fx) + a[y1, x1] * fx) * fy, ins, s, t
GUNG = ("C:/Windows/Fonts/batang.ttc", 2); MALG = ("C:/Windows/Fonts/malgunbd.ttf", 0)
def font(f, size): return ImageFont.truetype(f[0], size, index=f[1])
def hand(img, xy, text, size, fill, rng, jit=1.0, sp=0.0):
    """손글씨 느낌: 글자마다 조금씩 기울고 오르내린다"""
    x, y = xy; f = font(GUNG, size)
    for ch in text:
        w = f.getlength(ch)
        if ch != " ":
            L = Image.new("RGBA", (int(size * 1.6), int(size * 1.6)), (0, 0, 0, 0)); ImageDraw.Draw(L).text((size * 0.3, size * 0.2), ch, font=font(GUNG, int(size * (1 + 0.06 * rng.standard_normal() * jit))), fill=fill)
            L = L.rotate(rng.standard_normal() * 3.5 * jit, resample=Image.BICUBIC); img.alpha_composite(L, (int(x - size * 0.3), int(y - size * 0.2 + rng.standard_normal() * size * 0.035 * jit)))
        x += w * (1.0 + sp) + rng.standard_normal() * size * 0.02 * jit
    return x
def paper(w, h, base, rng, stain=1.0):
    a = np.ones((h, w, 3)) * np.array(base); yy, xx = np.mgrid[0:h, 0:w]
    g = Image.fromarray((rng.random((h // 8 + 2, w // 8 + 2)) * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC); g = np.asarray(g, float) / 255 - 0.5
    a *= (1 + 0.06 * g)[..., None]; a += rng.standard_normal((h, w, 1)) * 0.012
    ed = np.minimum(np.minimum(xx, w - 1 - xx) / w, np.minimum(yy, h - 1 - yy) / h * (h / w)); a *= (1 - 0.22 * stain * np.exp(-ed / 0.035))[..., None] * np.array([1, 0.985, 0.95])
    return a
def to_img(a): return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8), "RGB").convert("RGBA")

col = np.zeros((N, N, 3)); rough = np.full((N, N), 0.5); metal = np.zeros((N, N)); Hh = np.zeros((N, N)); aoo = ao.copy()
n1 = fbm(3, 1); n2 = fbm(18, 5); n3 = fbm(90, 9); n4 = vnoise(400, 13)
cav = sm(0.75, 0.35, ao)                                  # 오목한 곳
def chips(thr, seed=21, sc=70): return sm(thr, thr + 0.12, fbm(sc, seed) * 0.8 + 0.25 * bev + 0.2 * n2) * (bev | (fbm(sc * 0.5, seed + 3) > 0.55))

if PROP == "VaultCase":
    rng = np.random.default_rng(5)
    m = pid == 0   # 검은 받침: 무광에 가까운 검은 칠(석재 느낌의 잔 반점), 옆면에 얕은 홈 테두리
    c = np.array([0.034, 0.034, 0.038]) * (1 + 0.10 * n2 + 0.08 * n4)[..., None]; c = mix(c, (0.075, 0.073, 0.07), 0.5 * (n4 > 0.82)); c = mix(c, (0.10, 0.095, 0.09), 0.35 * bev * sm(0.0, 0.6, n2))
    dust = sm(0.8, 0.98, NY) * (0.5 + 0.3 * n2); c = mix(c, (0.16, 0.15, 0.14), 0.35 * dust)
    side = m & (np.abs(NY) < 0.2) & (Y > 0.27) & (Y < 1.0); a_ = np.where(np.abs(NX) > np.abs(NZ), Z, X)
    dx = np.abs(a_) - 0.315; dy = np.abs(Y - 0.635) - 0.305; dr = np.where((dx > 0) & (dy > 0), np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)), np.maximum(dx, dy)); gro = np.exp(-(dr / 0.0035) ** 2) * side
    Hh += -0.0022 * gro; c = c * (1 - 0.45 * gro[..., None])
    col[m] = c[m]; rough[m] = (0.46 + 0.05 * n2 + 0.20 * dust - 0.06 * bev + 0.15 * gro)[m]
    m = pid == 1   # 놋쇠: 오래 닦아 온 테, 오목한 곳은 검게 변색
    tar = np.clip(0.75 * cav + 0.45 * sm(0.1, 0.8, n1 + 0.4 * n2), 0, 1); c = mix(np.array([0.80, 0.60, 0.29]) * (1 + 0.05 * n3)[..., None] * np.ones((N, N, 1)), (0.36, 0.25, 0.11), 0.7 * tar); c = mix(c, (0.90, 0.72, 0.40), 0.5 * bev * (1 - tar))
    col[m] = c[m]; rough[m] = (0.30 + 0.25 * tar + 0.04 * n3)[m]; metal[m] = (1 - 0.25 * tar)[m]
    m = pid == 2   # 우단 방석: 짙은 남색, 결 방향에 따라 얼룩덜룩
    c = np.array([0.020, 0.030, 0.090]) * (1 + 0.22 * n2 + 0.10 * n3 + 0.18 * n4)[..., None]; c = mix(c, (0.05, 0.07, 0.17), 0.35 * sm(0.2, 0.9, n1 + n2))
    col[m] = c[m]; rough[m] = 0.93; Hh[m] += (0.00012 * n4)[m]
    m = pid == 3   # 유리 틀: 검은 아노다이징
    c = np.array([0.050, 0.050, 0.055]) * (1 + 0.08 * n2)[..., None]; c = mix(c, (0.18, 0.18, 0.19), 0.4 * bev)
    col[m] = c[m]; rough[m] = (0.36 + 0.05 * n2)[m]; metal[m] = 0.75
    # ---- 사고 원본 기록 보관물
    yl = Y - 1.115
    m = pid == 4   # 로그 저장 모듈: 흑연색 산업용 카트리지(너무 어둡지 않게), 옆면 손잡이 골
    rib = (np.abs(NX) > 0.8) & (yl > 0.036) & (yl < 0.112); rv = 0.5 + 0.5 * np.cos(2 * np.pi * yl / 0.007); Hh += 0.0007 * rv * rib * m
    c = np.array([0.135, 0.145, 0.160]) * (1 + 0.06 * n2 + 0.04 * n4)[..., None]; c = c * (1 - 0.35 * rib * (1 - rv))[..., None]; c = mix(c, (0.50, 0.51, 0.52), 0.6 * bev * sm(-0.3, 0.5, n2 + n3)); c = mix(c, (0.50, 0.51, 0.52), 0.5 * (vnoise(700, 31, (1, 0.12, 1)) > 0.95) * sm(0.2, 0.9, n2))
    col[m] = c[m]; rough[m] = (0.40 + 0.05 * n2 - 0.1 * bev)[m]; metal[m] = (0.25 + 0.6 * bev)[m]
    m = pid == 5; c = np.array([0.64, 0.64, 0.65]) * (1 + 0.05 * n3)[..., None] * (1 - 0.3 * cav[..., None]); col[m] = c[m]; rough[m] = 0.30; metal[m] = 1.0
    m = pid == 12; c = np.array([0.045, 0.047, 0.052]) * (1 + 0.08 * n2)[..., None]; c = mix(c, (0.30, 0.30, 0.31), 0.5 * bev); col[m] = c[m]; rough[m] = 0.38; metal[m] = 0.6
    m = pid == 15; c = np.array([0.88, 0.40, 0.05]) * (1 + 0.05 * n2)[..., None]; c = mix(c, (0.3, 0.3, 0.3), 0.3 * (n3 > 0.55)); col[m] = c[m]; rough[m] = 0.42
    m = pid == 11; pin = 0.5 + 0.5 * np.cos(2 * np.pi * yl / 0.0042); c = mix(np.array([0.88, 0.68, 0.26]) * np.ones((N, N, 1)), (0.03, 0.03, 0.03), 0.9 * (pin < 0.25)); col[m] = c[m]; rough[m] = (0.25 + 0.4 * (pin < 0.25))[m]; metal[m] = (pin >= 0.25)[m] * 1.0
    m = pid == 13; col[m] = (0.10, 0.85, 0.35); rough[m] = 0.15
    def plate_img(w, h, lines, seed):
        r_ = np.random.default_rng(seed); a = np.ones((h, w, 3)) * np.array([0.70, 0.71, 0.72]); a *= (1 + 0.035 * r_.standard_normal((h, 1, 1))); im = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)); d = ImageDraw.Draw(im)
        d.rectangle((6, 6, w - 7, h - 7), outline=(30, 30, 34), width=5)
        for (xy, t, sz, fill, anc) in lines: d.text(xy, t, font=font(MALG, sz), fill=fill, anchor=anc)
        return im, d
    L1, d = plate_img(1056, 384, [((40, 112), "ARGOS LOG", 100, (16, 16, 20), "lm"), ((1016, 114), "#0417", 124, (190, 60, 10), "rm"), ((40, 250), "아르고스 원본 로그 · 11월 20일 · 7번 야드", 52, (30, 30, 34), "lm"), ((40, 328), "WORM · 원본 · 복제 금지", 46, (60, 60, 64), "lm")], 3)
    L1.save(OUT + "/_record_label_front.png")
    L2, d = plate_img(1056, 384, [((40, 92), "VELOS ARCHIVE", 104, (16, 16, 20), "lm"), ((40, 198), "벨로스 기밀 보관 #0417", 64, (30, 30, 34), "lm"), ((40, 280), "아르고스 원본 로그 · 09:00 폐기", 44, (150, 30, 20), "lm")], 4)   # 6판(2026-12-15): 금고 카드 「벨로스 기밀 보관 #0417 — 아르고스 원본 로그」와 맞춤(바코드 x 720 앞에서 끝남)
    rb = np.random.default_rng(8); x = 720
    while x < 1010:
        w_ = int(rb.integers(3, 10)); d.rectangle((x, 250, x + w_, 350), fill=(16, 16, 20)); x += w_ + int(rb.integers(3, 9))
    for im, key, pp in ((L1, "lab_f", 6), (L2, "lab_b", 14)):
        s_, ins, _, _ = sample(im, FR[key]); m = pid == pp; col[m] = s_[m]; lum = s_.mean(-1); rough[m] = (0.36 + 0.25 * (lum < 0.3))[m]; metal[m] = (0.85 * (lum > 0.45))[m]
    # 출력된 로그 첫 장
    W_, H_ = 1680, 744; Pg = to_img(paper(W_, H_, (0.93, 0.92, 0.88), rng, 0.35)); d = ImageDraw.Draw(Pg)
    d.rectangle((0, 0, W_, 112), fill=(28, 40, 62, 255)); d.text((176, 56), "벨로스 기밀 보관 #0417", font=font(MALG, 70), fill=(240, 240, 235, 255), anchor="lm")
    d.text((176, 160), "아르고스 원본 로그 — 11월 20일, 7번 야드", font=font(MALG, 52), fill=(40, 40, 46, 255), anchor="lm"); d.line((176, 204, 1250, 204), fill=(60, 60, 66, 255), width=3)
    # 6판(2026-12-15): 02:31 충돌·중상, 02:43 119 호출(11분 지연)
    rows = [("02:14", "크레인7 안전 정지 해제 · 사유: 하역 마감", (170, 30, 20, 255)), ("02:31", "충돌 · 작업자 1명 중상", (30, 30, 36, 255)), ("02:43", "119 호출 — 11분 지연", (170, 30, 20, 255))]
    for k, (tm, tx, fc) in enumerate(rows):
        yy_ = 262 + 96 * k; d.text((176, yy_), tm, font=font(MALG, 66), fill=fc, anchor="lm"); d.text((378, yy_), tx, font=font(MALG, 56 if k else 46), fill=(30, 30, 36, 255), anchor="lm")
    d.line((176, 518, 1250, 518), fill=(120, 120, 126, 255), width=2)
    d.text((176, 566), "보고서 기재 「작업자 부주의」", font=font(MALG, 54), fill=(90, 90, 96, 255), anchor="lm"); d.line((170, 568, 940, 562), fill=(170, 30, 20, 255), width=6)
    d.text((176, 668), "삭제 요청 3회 — 거부", font=font(MALG, 76), fill=(170, 30, 20, 255), anchor="lm")
    St = Image.new("RGBA", (330, 190), (0, 0, 0, 0)); ds = ImageDraw.Draw(St); ds.rounded_rectangle((8, 8, 321, 181), 18, outline=(200, 28, 22, 235), width=12); ds.text((165, 92), "기밀", font=font(MALG, 124), fill=(200, 28, 22, 235), anchor="mm")
    St = St.rotate(-14, expand=True, resample=Image.BICUBIC); Pg.alpha_composite(St, (930, 520))
    Pg = Pg.filter(ImageFilter.GaussianBlur(0.5)); Pg.convert("RGB").save(OUT + "/_record_page.png")
    s_, ins, _, _ = sample(Pg, FR["page"]); m = pid == 7; col[m] = s_[m]; rough[m] = 0.8
    m = pid == 8; lines_ = 0.5 + 0.5 * np.cos(2 * np.pi * yl / 0.0011); c = np.array([0.86, 0.85, 0.80]) * (1 - 0.16 * lines_ * (np.abs(NY) < 0.5))[..., None] * (1 + 0.04 * n3)[..., None]; col[m] = c[m]; rough[m] = 0.85
    Bd = Image.new("RGBA", (1048, 320), (176, 22, 18, 255)); d = ImageDraw.Draw(Bd); d.rectangle((0, 22, 1048, 34), fill=(245, 240, 230, 255)); d.rectangle((0, 286, 1048, 298), fill=(245, 240, 230, 255))
    d.text((524, 160), "감사 보존 · 12-15 09:00 폐기", font=font(MALG, 76), fill=(250, 245, 235, 255), anchor="mm")
    s_, ins, _, _ = sample(Bd, FR["band"]); m = pid == 9; s_ = np.where(ins[..., None], s_, np.array([0.69, 0.086, 0.07])); s_ = s_ * (1 + 0.05 * n3)[..., None]; col[m] = s_[m]; rough[m] = 0.55
    Tg = to_img(paper(320, 576, (0.84, 0.70, 0.44), rng, 0.6)); d = ImageDraw.Draw(Tg); d.ellipse((136, 26, 184, 74), fill=(40, 34, 28, 255), outline=(150, 150, 150, 255), width=8)
    d.rectangle((16, 100, 303, 560), outline=(120, 30, 22, 255), width=6); d.text((160, 170), "증거", font=font(MALG, 96), fill=(30, 26, 24, 255), anchor="mm"); d.text((160, 290), "#0417", font=font(MALG, 92), fill=(170, 30, 20, 255), anchor="mm")
    d.line((40, 352, 280, 352), fill=(60, 50, 44, 255), width=4); d.text((160, 410), "봉인", font=font(MALG, 80), fill=(30, 26, 24, 255), anchor="mm"); hand(Tg, (60, 470), "감사 K.", 56, (30, 40, 110, 255), rng)
    s_, ins, _, _ = sample(Tg, FR["tag"]); m = pid == 10; s_ = np.where(ins[..., None], s_, np.array([0.80, 0.66, 0.42])); col[m] = s_[m]; rough[m] = 0.8
    aoo = np.where((pid == 6) | (pid == 7) | (pid == 14) | (pid == 9) | (pid == 10), np.maximum(ao, 0.8), ao)
elif PROP == "DuctFan":
    rng = np.random.default_rng(6); R = np.hypot(Y, Z)
    m = pid == 0   # 하우징: 청회색 분체 도장, 먼지·흘러내린 때·모서리 벗겨짐
    c = np.array([0.20, 0.245, 0.275]) * (1 + 0.05 * n1 + 0.03 * n2)[..., None]
    drip = sm(0.35, 0.95, vnoise(26, 91, (1, 0.07, 1)) * 0.7 + 0.5 * n2) * (np.abs(NY) < 0.5); c = mix(c, (0.07, 0.07, 0.065), 0.40 * drip)
    front = m & (NX < -0.9) & (X < -0.52); ringd = front * np.exp(-((R - 0.53) / 0.05) ** 2); c = mix(c, (0.05, 0.05, 0.05), 0.55 * ringd * (0.7 + 0.3 * n2))
    dust = sm(0.7, 0.98, NY) * (0.55 + 0.35 * n2); c = mix(c, (0.30, 0.28, 0.25), 0.5 * dust)
    ch = sm(0.42, 0.56, fbm(110, 95) * 0.7 + 0.5 * bev + 0.2 * fbm(20, 97)) * (bev | (fbm(45, 99) > 0.6)); rust = np.clip(sm(0.45, 0.8, fbm(30, 101) + 0.5 * sm(-0.5, -0.67, Y) + 0.4 * ch - 0.15), 0, 1)
    c = mix(c, (0.42, 0.41, 0.39), ch); c = mix(c, (0.25, 0.11, 0.05), 0.75 * rust * (0.4 + 0.6 * ch)); c *= (1 - 0.3 * cav)[..., None]
    col[m] = c[m]; rough[m] = (0.52 + 0.05 * n2 + 0.2 * dust + 0.12 * drip - 0.12 * ch + 0.3 * rust)[m]; metal[m] = np.clip(0.9 * ch - rust, 0, 1)[m]
    m = (pid == 1) | (pid == 6)   # 아연도금: 결정 무늬(스팽글)
    cell = np.floor(vnoise(55, 111) * 3) / 3 + 0.5 * np.floor(vnoise(90, 113) * 2) / 2; c = np.array([0.56, 0.58, 0.59]) * (1 + 0.10 * cell + 0.04 * n3)[..., None]
    dz = sm(0.1, 0.9, n1 + 0.6 * n2 + 0.8 * cav); c = mix(c, (0.20, 0.19, 0.17), 0.55 * dz); wr = sm(0.5, 0.85, fbm(35, 115)) * (pid == 6); c = mix(c, (0.30, 0.14, 0.06), 0.6 * wr)
    col[m] = c[m]; rough[m] = (0.40 + 0.3 * dz + 0.05 * cell)[m]; metal[m] = (0.92 - 0.45 * dz - 0.5 * wr)[m]
    m = pid == 2   # 날개: 알루미늄, 앞전과 뿌리에 먼지 떡
    c = np.array([0.40, 0.41, 0.42]) * (1 + 0.04 * n3)[..., None]; streak = sm(-0.2, 0.8, vnoise(700, 121) * 0.3 + fbm(22, 123)); grime = np.clip(0.75 * sm(0.30, 0.09, R) + 0.55 * bev + 0.60 * streak + 0.5 * cav + 0.15, 0, 1)
    c = mix(c, (0.09, 0.085, 0.08), 0.8 * grime); col[m] = c[m]; rough[m] = (0.36 + 0.45 * grime)[m]; metal[m] = (0.95 - 0.8 * grime)[m]
    m = pid == 3   # 모터·허브: 짙은 도장, 냉각 핀
    th = np.arctan2(Y, Z); fin = (pid == 3) & (R > 0.124) & (np.abs(NX) < 0.5); ridge = 0.5 + 0.5 * np.cos(th * 28); Hh += 0.004 * (ridge ** 2) * fin
    c = np.array([0.060, 0.075, 0.095]) * (1 + 0.08 * n2)[..., None]; c = c * (1 - 0.5 * fin * (1 - ridge) ** 2)[..., None]; d3 = sm(0.0, 0.9, n1 + n2 + 0.8 * NY); c = mix(c, (0.20, 0.19, 0.17), 0.45 * d3); c = mix(c, (0.35, 0.35, 0.34), 0.5 * bev * sm(0.1, 0.7, n3))
    col[m] = c[m]; rough[m] = (0.45 + 0.3 * d3)[m]; metal[m] = (0.3 * bev)[m]
    m = pid == 4   # 격자: 검은 칠 철사, 앞쪽이 닳아 쇠가 비친다
    wr = sm(0.25, 0.7, fbm(160, 131) + 0.4 * (NX < -0.3)); rs = sm(0.5, 0.85, fbm(60, 133)); c = mix(np.array([0.045, 0.047, 0.05]) * np.ones((N, N, 1)), (0.40, 0.40, 0.39), 0.6 * wr); c = mix(c, (0.26, 0.12, 0.05), 0.6 * rs)
    col[m] = c[m]; rough[m] = (0.45 - 0.1 * wr + 0.35 * rs)[m]; metal[m] = np.clip(0.8 * wr - rs, 0, 1)[m]
    W_, H_ = 1300, 480; Lb = Image.new("RGBA", (W_, H_), (236, 184, 18, 255)); d = ImageDraw.Draw(Lb); d.rectangle((10, 10, W_ - 11, H_ - 11), outline=(20, 20, 20, 255), width=12)
    d.polygon(((50, 420), (330, 420), (190, 60)), fill=(20, 20, 20, 255)); d.polygon(((98, 392), (282, 392), (190, 136)), fill=(236, 184, 18, 255)); d.text((190, 372), "!", font=font(MALG, 230), fill=(20, 20, 20, 255), anchor="ms")
    d.text((380, 150), "회전 날개 주의", font=font(MALG, 136), fill=(20, 20, 20, 255), anchor="lm"); d.text((384, 300), "정비 시 전원 차단", font=font(MALG, 92), fill=(20, 20, 20, 255), anchor="lm"); d.text((384, 404), "FAN-03 · 배전반에서 정지 확인", font=font(MALG, 54), fill=(70, 55, 20, 255), anchor="lm")
    s_, ins, _, _ = sample(Lb, FR["warn"]); m = pid == 5; s_ = mix(s_, (0.25, 0.2, 0.12), 0.22 * sm(0.0, 0.9, fbm(40, 141))); col[m] = s_[m]; rough[m] = 0.6
elif PROP == "ArgosScreen":
    m = pid == 0   # 하우징: 짙은 회색 분체 도장, 위·옆면 통풍 홈
    c = np.array([0.052, 0.055, 0.060]) * (1 + 0.06 * n2 + 0.05 * n4)[..., None]
    tb = m & (np.abs(NY) > 0.9) & ((Y > 0.51) | (Y < -0.535)) & (np.abs(X) < 0.60) & (Z > 0.002) & (Z < 0.032); sd = m & (np.abs(NX) > 0.9) & (np.abs(X) > 0.86) & (np.abs(Y) < 0.32) & (Z > 0.002) & (Z < 0.032)
    def slots(a): f = (a / 0.016) % 1.0; return sm(0.18, 0.26, f) * (1 - sm(0.64, 0.72, f))
    vz = sm(0.005, 0.008, Z) * (1 - sm(0.027, 0.030, Z)); vent = (slots(X) * tb + slots(Y) * sd) * vz
    Hh += -0.0025 * vent; c = c * (1 - 0.9 * vent)[..., None]
    dust = sm(0.8, 0.98, NY) * (0.5 + 0.4 * n2) * (1 - vent); c = mix(c, (0.20, 0.19, 0.18), 0.45 * dust); c = mix(c, (0.16, 0.16, 0.17), 0.45 * bev * sm(-0.2, 0.6, n2)); c *= (1 - 0.3 * cav)[..., None]
    col[m] = c[m]; rough[m] = (0.50 + 0.04 * n2 + 0.25 * dust + 0.3 * vent - 0.08 * bev)[m]; metal[m] = 0.0
    m = pid == 1   # 나사: 십자 홈
    c = np.array([0.36, 0.36, 0.37]) * (1 + 0.05 * n3)[..., None]; cross = np.zeros((N, N))
    for (sx, sy) in FR["screws"]:
        dx, dy = X - sx, Y - sy; r_ = np.hypot(dx, dy); cross = np.maximum(cross, ((np.abs(dx) < 0.0014) | (np.abs(dy) < 0.0014)) * (r_ < 0.0068) * (NZ > 0.8))
    c = c * (1 - 0.85 * cross)[..., None]; Hh += -0.0008 * cross * m; col[m] = c[m]; rough[m] = (0.34 + 0.4 * cross)[m]; metal[m] = 1.0
    m = pid == 2
    cell = np.floor(vnoise(70, 111) * 3) / 3; c = np.array([0.52, 0.54, 0.55]) * (1 + 0.10 * cell)[..., None]; dz = sm(0.1, 0.9, n1 + n2 + cav); c = mix(c, (0.2, 0.19, 0.17), 0.5 * dz); col[m] = c[m]; rough[m] = (0.42 + 0.3 * dz)[m]; metal[m] = (0.9 - 0.4 * dz)[m]
    W_, H_ = 1920, 148; Pl = Image.new("RGB", (W_, H_), (168, 170, 173)); a = np.asarray(Pl, float) / 255; a *= (1 + 0.05 * np.random.default_rng(2).standard_normal((H_, 1, 1)))
    Pl = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)); d = ImageDraw.Draw(Pl); d.rectangle((3, 3, W_ - 4, H_ - 4), outline=(40, 40, 42), width=5)
    d.text((40, 72), "ARGOS-7", font=font(MALG, 104), fill=(14, 14, 16), anchor="lm"); d.text((520, 72), "SECURITY ANALYTICS", font=font(MALG, 84), fill=(24, 24, 28), anchor="lm"); d.text((W_ - 40, 72), "VELOS · MON-07", font=font(MALG, 50), fill=(40, 40, 44), anchor="rm")
    s_, ins, _, _ = sample(Pl, FR["plate"]); m = pid == 3; col[m] = s_[m]; lum = s_.mean(-1); rough[m] = (0.34 + 0.3 * (lum < 0.3))[m]; metal[m] = (lum > 0.3)[m] * 0.9
    m = pid == 4; lc = np.where((X > -0.645)[..., None], np.array([0.08, 0.80, 0.30]), np.where((X > -0.695)[..., None], np.array([0.95, 0.60, 0.08]), np.array([0.20, 0.55, 1.0]))); col[m] = lc[m]; rough[m] = 0.15
    m = pid == 6; dr = np.hypot(X, Y - 0.490); c = mix(np.array([0.012, 0.013, 0.016]) * np.ones((N, N, 1)), (0.03, 0.10, 0.22), np.exp(-(dr / 0.007) ** 2)); col[m] = c[m]; rough[m] = 0.06
    m = pid == 5; col[m] = (0.008, 0.009, 0.011); rough[m] = 0.55
# ---- 높이 → 접선 공간 노멀(OpenGL)
Pu = np.roll(Pb, -1, 1) - np.roll(Pb, 1, 1); Pv = np.roll(Pb, 1, 0) - np.roll(Pb, -1, 0); lu = np.linalg.norm(Pu, axis=-1); lv = np.linalg.norm(Pv, axis=-1)
hu = np.roll(Hh, -1, 1) - np.roll(Hh, 1, 1); hv = np.roll(Hh, 1, 0) - np.roll(Hh, -1, 0)
ok = hit & np.roll(hit, 1, 0) & np.roll(hit, -1, 0) & np.roll(hit, 1, 1) & np.roll(hit, -1, 1); med = np.median(lu[ok]); ok &= (lu < 4 * med) & (lv < 4 * med) & (lu > 1e-7) & (lv > 1e-7)
su = np.where(ok, hu / np.maximum(lu, 1e-7), 0); sv = np.where(ok, hv / np.maximum(lv, 1e-7), 0); nl = np.sqrt(su ** 2 + sv ** 2 + 1); nm = np.stack([-su / nl, -sv / nl, 1 / nl], -1) * 0.5 + 0.5
def dilate(img, m, it=20):
    img = img.copy(); m = m.copy()
    for _ in range(it):
        acc = np.zeros_like(img); cnt = np.zeros(m.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            sh = np.roll(m, (dy, dx), (0, 1)); acc += np.roll(img, (dy, dx), (0, 1)) * sh[..., None]; cnt += sh
        new = (~m) & (cnt > 0); img[new] = acc[new] / cnt[new][:, None]; m = m | new
    return img
aof = np.clip(0.30 + 0.70 * aoo ** 0.8, 0, 1)
allc = dilate(np.concatenate([np.clip(col, 0, 1), np.clip(rough, 0.04, 1)[..., None], np.clip(metal, 0, 1)[..., None], aof[..., None], nm], -1).astype(np.float32), hit)
far = ~hit & (allc[..., :3].sum(-1) == 0); allc[far] = (0.05, 0.05, 0.05, 0.5, 0, 1, 0.5, 0.5, 1)
u8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
Image.fromarray(u8(allc[..., :3]), "RGB").save(f"{OUT}/{PROP}_BaseColor.png"); Image.fromarray(u8(allc[..., 6:9]), "RGB").save(f"{OUT}/{PROP}_Normal.png")
Image.fromarray(u8(np.stack([allc[..., 4], allc[..., 5], np.zeros((N, N)), 1 - allc[..., 3]], -1)), "RGBA").save(f"{OUT}/{PROP}_HDRPMask.png")
Image.fromarray(u8(np.stack([allc[..., 5], allc[..., 3], allc[..., 4]], -1)), "RGB").save(f"{WK}/_orm_preview.png")
print(PROP, "hit", round(float(hit.mean()), 3), "pids", sorted(set(pid[hit].tolist())), "texel mm", round(float(med) * 500, 2))
