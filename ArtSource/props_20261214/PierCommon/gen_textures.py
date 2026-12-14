# 화물선·크레인 텍스처 생성 (파이썬 3.11 + numpy + PIL)
#   python -I gen_textures.py <Textures/Ship 폴더> <Textures/Crane 폴더> [ship|crane|hull|trim|cont ...]
# 결과: <이름>_BaseColor.png, <이름>_Normal.png(OpenGL), <이름>_Mask.png (R 금속성, G AO, B 0, A 매끈함)
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw, ImageFont
import pier_layout as PL

F32 = np.float32


def col(c):
    return np.asarray(c, F32) / 255.0


def fbm(h, w, beta=2.0, seed=0, sx=1.0, sy=1.0):
    """되풀이되는 잡음 0~1. sy > 1 이면 세로로 길게 늘어진 줄무늬, sx > 1 이면 가로 줄무늬."""
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(h)[:, None] * sy
    fx = np.fft.rfftfreq(w)[None, :] * sx
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    spec = (rng.normal(size=f.shape) + 1j * rng.normal(size=f.shape)) * f ** (-beta / 2)
    spec[0, 0] = 0
    img = np.fft.irfft2(spec, s=(h, w)).astype(F32)
    lo, hi = np.percentile(img, [1, 99])
    return np.clip((img - lo) / (hi - lo), 0, 1)


def gblur(img, sx, sy):
    h, w = img.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None, :]
    k = np.exp(-2 * np.pi ** 2 * ((sx * fx) ** 2 + (sy * fy) ** 2))
    return np.fft.irfft2(np.fft.rfft2(img) * k, s=(h, w)).astype(F32)


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return (t * t * (3 - 2 * t)).astype(F32)


def mix(rgb, c, m):
    c = col(c) if not isinstance(c, np.ndarray) or c.ndim == 1 and c.max() > 1.5 else c
    return rgb + (c - rgb) * m[..., None]


def drips(h, w, items, rng, wrap_y=False):
    """items: (x0, y0, 길이px, 폭px). 아래(+행)로 흘러내린 자국 0~1."""
    m = np.zeros((h, w), F32)
    for (x0, y0, L, wd) in items:
        L = max(3, int(L)); r = int(wd * 3.5) + 2
        ys = np.arange(int(y0), int(y0) + L)
        if wrap_y: ys = ys % h
        else: ys = ys[(ys >= 0) & (ys < h)]
        if len(ys) < 2: continue
        t = np.linspace(0, 1, len(ys)).astype(F32)
        xs = np.arange(-r, r + 1)
        wob = np.cumsum(rng.normal(0, 0.12, len(ys))).astype(F32)
        prof = np.exp(-0.5 * ((xs[None, :] - wob[:, None]) / (wd * (0.55 + 0.9 * t[:, None]))) ** 2)
        fall = (1 - t) ** 1.25 * np.minimum(1, t * len(ys) / 3.0)
        fall *= 0.75 + 0.25 * np.sin(t * rng.uniform(8, 25) + rng.uniform(0, 6)) ** 2
        a = (prof * fall[:, None]).astype(F32)
        cols = (int(x0) + xs) % w
        ix = np.ix_(ys, cols)
        m[ix] = np.maximum(m[ix], a)
    return m


def stamp(hm, pts, radius, height, shape="dome"):
    """작은 볼록(리벳·볼트 머리)을 높이맵에 더한다. 가로는 되풀이."""
    H, W = hm.shape
    r = int(np.ceil(radius)) + 1
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1]
    d = np.sqrt(xx * xx + yy * yy) / radius
    k = np.where(d < 1, np.sqrt(np.clip(1 - d * d, 0, 1)) if shape == "dome" else 1.0, 0).astype(F32) * height
    for (x, y) in pts:
        x = int(round(x)); y = int(round(y))
        y0, y1 = y - r, y + r + 1
        if y0 < 0 or y1 > H: continue
        cols = (x + np.arange(-r, r + 1)) % W
        hm[y0:y1, cols] = np.maximum(hm[y0:y1, cols], k) if height > 0 else np.minimum(hm[y0:y1, cols], k)


def normal_map(hmm, px_x, px_y, strength=1.0, wrap_y=False):
    """높이(mm) → OpenGL 노멀(0~1 RGB). 행 0 = 위."""
    dx = (np.roll(hmm, -1, 1) - np.roll(hmm, 1, 1)) / (2 * px_x)
    if wrap_y:
        dy = (np.roll(hmm, -1, 0) - np.roll(hmm, 1, 0)) / (2 * px_y)
    else:
        dy = np.gradient(hmm, axis=0) / px_y
    nx = -dx * strength; ny = dy * strength
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + 1.0)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, inv * 0.5 + 0.5]).astype(F32)


def to8(a):
    return (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)


def save_set(outdir, name, L, px_x, px_y, nstrength=1.5, normal=None):
    os.makedirs(outdir, exist_ok=True)
    Image.fromarray(to8(L["rgb"])).save(os.path.join(outdir, name + "_BaseColor.png"))
    n = normal if normal is not None else normal_map(L["h"], px_x, px_y, nstrength)
    Image.fromarray(to8(n)).save(os.path.join(outdir, name + "_Normal.png"))
    mask = np.dstack([L["metal"], L["ao"], np.zeros_like(L["ao"]), L["smooth"]])
    Image.fromarray(to8(mask), "RGBA").save(os.path.join(outdir, name + "_Mask.png"))
    print("[tex]", name, L["rgb"].shape[1], "x", L["rgb"].shape[0])


RUST_D, RUST_L = (72, 38, 22), (126, 68, 32)


def painted(h, w, base, seed, chips=0.3, rust=1.0, dirt=0.3, grain="v", smooth0=0.42, tone=0.10, chip_bias=None):
    """칠한 강판: 색 얼룩, 때 줄무늬, 칠 벗겨짐 + 녹. 층(dict) 반환."""
    n1 = fbm(h, w, 2.4, seed); n2 = fbm(h, w, 1.0, seed + 1)
    st = fbm(h, w, 2.0, seed + 2, sx=(1 if grain == "v" else 14), sy=(14 if grain == "v" else 1))
    rgb = np.ones((h, w, 3), F32) * col(base)
    rgb *= (1 - tone + 2 * tone * n1)[..., None]
    rgb *= (0.97 + 0.06 * n2)[..., None]
    rgb = mix(rgb, (58, 50, 42), dirt * 0.5 * sstep(0.45, 0.95, st))
    lowf = fbm(h, w, 2.2, seed + 3); hif = fbm(h, w, 1.35, seed + 4)
    thr = 0.80 - 0.22 * chips
    val = lowf * 0.62 + hif * 0.38
    if chip_bias is not None: val = val + chip_bias
    cm = sstep(0.0, 0.04, val - thr)
    rn = fbm(h, w, 1.3, seed + 5)
    rustcol = col(RUST_D)[None, None, :] + (col(RUST_L) - col(RUST_D))[None, None, :] * rn[..., None]
    edge = np.clip(gblur(cm, 1.6, 1.6) * 1.8 - cm * 1.8, 0, 1)
    rgb = mix(rgb, np.clip(col(base) * 1.25 + 0.08, 0, 1), edge * 0.55)
    a = (cm * rust)[..., None]
    rgb = rgb * (1 - a) + rustcol * a
    hgt = -0.35 * cm + 0.3 * (hif - 0.5) * cm + 0.05 * (n2 - 0.5)
    smooth = smooth0 * (1 - 0.3 * st * dirt)
    smooth = smooth + (0.12 - smooth) * cm * rust
    return dict(rgb=rgb.astype(F32), h=hgt.astype(F32), smooth=smooth.astype(F32), ao=(1 - 0.22 * cm).astype(F32),
                metal=np.zeros((h, w), F32), chips=cm, st=st)


def add_rust_drips(L, m, strength=0.75, core=(84, 42, 22), halo=(132, 70, 32)):
    L["rgb"] = mix(L["rgb"], halo, np.clip(m * 1.4, 0, 1) * strength * 0.7)
    L["rgb"] = mix(L["rgb"], core, sstep(0.45, 1.0, m) * strength)
    L["smooth"] = L["smooth"] + (0.16 - L["smooth"]) * np.clip(m, 0, 1) * strength


def vline(w, x, sigma):
    xs = np.arange(w)
    d = np.minimum(np.abs(xs - x % w), w - np.abs(xs - x % w))
    return np.exp(-0.5 * (d / sigma) ** 2).astype(F32)[None, :]


def hline(h, y, sigma):
    ys = np.arange(h)
    return np.exp(-0.5 * ((ys - y) / sigma) ** 2).astype(F32)[:, None]


def weld(L, line, hmm=0.7, dark=0.12, rng=None):
    """용접선(볼록한 비드 + 살짝 어두운 줄)."""
    L["h"] = L["h"] + hmm * line
    L["rgb"] = L["rgb"] * (1 - dark * line)[..., None]
    L["ao"] = L["ao"] * (1 - 0.15 * line)


def rot_cw(L):
    """세로로 만든 띠를 가로 띠로(아래 → 왼쪽)."""
    out = {}
    for k, v in L.items():
        out[k] = np.rot90(v, -1).copy() if isinstance(v, np.ndarray) else v
    return out


def font(px):
    for p in ("C:/Windows/Fonts/arialbd.ttf", "C:/Windows/Fonts/arial.ttf"):
        if os.path.exists(p): return ImageFont.truetype(p, int(px))
    return ImageFont.load_default()


def text_mask(h, w, items, squash=1.0):
    """items: (x, y, 글자높이px, 문자열, 정렬 'l'|'r'|'c'). squash < 1 이면 세로로 눌러 그린다(세로 해상도가 낮은 띠)."""
    big = Image.new("L", (w, int(round(h / squash))), 0)
    d = ImageDraw.Draw(big)
    for (x, y, px, s, al) in items:
        f = font(px)
        bb = d.textbbox((0, 0), s, font=f)
        tw = bb[2] - bb[0]
        xx = x - (tw if al == "r" else tw / 2 if al == "c" else 0)
        d.text((xx - bb[0], y - bb[1]), s, font=f, fill=255)
    if squash != 1.0: big = big.resize((w, h), Image.LANCZOS)
    return np.asarray(big, F32) / 255.0


def empty_atlas():
    A = PL.ATLAS
    return dict(rgb=np.zeros((A, A, 3), F32), h=np.zeros((A, A), F32), smooth=np.zeros((A, A), F32),
                ao=np.ones((A, A), F32), metal=np.zeros((A, A), F32))


def put(atlas, nrm, S, L, px_y, nstrength=1.5):
    r0, r1 = S["r0"], S["r1"]
    for k in ("rgb", "h", "smooth", "ao", "metal"):
        atlas[k][r0:r1] = L[k]
    nrm[r0:r1] = normal_map(L["h"], PL.ULEN * 1000 / PL.ATLAS, px_y, nstrength)


# ====================================================================== 선체 옆면
def make_hull(outdir):
    W, H = PL.HULL_W, PL.HULL_H
    pxx = PL.HULL_ULEN * 1000 / W; pxy = (PL.HULL_Y1 - PL.HULL_Y0) * 1000 / H
    X = lambda m: m * W / PL.HULL_ULEN
    Y = lambda y: (PL.HULL_Y1 - y) / (PL.HULL_Y1 - PL.HULL_Y0) * H
    rng = np.random.default_rng(1214)
    yy = (PL.HULL_Y1 - (np.arange(H) + 0.5) / H * (PL.HULL_Y1 - PL.HULL_Y0)).astype(F32)[:, None]  # 행마다 높이(m)
    n_big = fbm(H, W, 2.6, 1); n_mid = fbm(H, W, 1.8, 2); n_fine = fbm(H, W, 0.9, 3)
    vst = fbm(H, W, 2.0, 4, sy=16)          # 세로 때 줄
    hst = fbm(H, W, 1.6, 5, sx=40)          # 가로 긁힘

    navy, red, white = col((30, 42, 62)), col((108, 34, 27)), col((196, 196, 188))
    rgb = np.ones((H, W, 3), F32) * navy
    chalk = sstep(0.45, 0.9, n_big * 0.6 + n_mid * 0.4)
    rgb = mix(rgb, (52, 66, 88), chalk * 0.5)                    # 바랜 자리(희끄무레한 청색)
    rgb *= (0.86 + 0.28 * n_mid)[..., None]
    # 흘수선 아래 방오도장(붉은색) + 흰 경계선
    below = sstep(0.01, -0.01, yy) * np.ones((1, W), F32)
    redc = np.ones((H, W, 3), F32) * red
    redc = mix(redc, (140, 70, 60), sstep(0.5, 0.95, n_big * 0.5 + n_fine * 0.5) * 0.6)   # 분필처럼 바랜 붉은색
    redc *= (0.82 + 0.3 * n_mid)[..., None]
    rgb = rgb * (1 - below[..., None]) + redc * below[..., None]
    boot = (sstep(-0.005, 0.005, yy) * sstep(0.085, 0.075, yy)) * np.ones((1, W), F32)
    rgb = mix(rgb, white * (0.8 + 0.2 * n_mid)[..., None], boot * (0.55 + 0.4 * sstep(0.3, 0.6, n_fine)))
    sheer = (sstep(7.125, 7.135, yy) * sstep(7.315, 7.305, yy)) * np.ones((1, W), F32)
    rgb = mix(rgb, white * (0.8 + 0.2 * n_mid)[..., None], sheer * (0.7 + 0.3 * sstep(0.25, 0.5, n_fine)))

    hgt = 0.06 * (n_fine - 0.5)
    ao = np.ones((H, W), F32)
    smooth = np.where(below > 0.5, 0.24, 0.44).astype(F32) * (1 - 0.25 * chalk)

    L = dict(rgb=rgb, h=hgt.astype(F32), ao=ao, smooth=smooth, metal=np.zeros((H, W), F32))

    # 늑골 자국(철판이 늑골 사이로 살짝 꺼짐) + 가로 종통재 자국
    xs = (np.arange(W) + 0.5) / W
    frames = (0.5 - 0.5 * np.cos(2 * np.pi * 32 * xs)).astype(F32)[None, :]      # 0.75m 간격
    L["h"] = L["h"] - 5.0 * frames * sstep(-2.2, -1.2, yy) * (0.6 + 0.8 * n_big)
    # 철판 이음(가로 4줄, 세로 맞대기는 판 단마다 엇갈림)
    seam_y = [-0.8, 1.5, 3.8, 6.1]
    bands = [PL.HULL_Y0] + seam_y + [PL.HULL_Y1]
    seams = np.zeros((H, W), F32)
    for sy_ in seam_y:
        seams = np.maximum(seams, hline(H, Y(sy_), 1.3) * np.ones((1, W), F32))
    for k in range(len(bands) - 1):
        r0, r1 = int(Y(bands[k + 1])), int(Y(bands[k]))
        for i in range(3):
            xm = (k * 2.7 + 8.0 * i + 1.1) % 24.0
            seams[r0:r1] = np.maximum(seams[r0:r1], vline(W, X(xm), 1.3))
    weld(L, seams, 0.9, 0.16)
    seam_rust = seams * sstep(0.55, 0.8, n_fine * 0.6 + n_mid * 0.4)
    L["rgb"] = mix(L["rgb"], RUST_L, seam_rust * 0.8)

    # 덧댄 철판(수리 자국) + 둘레 리벳
    rivets = []
    plate = np.zeros((H, W), F32)
    for (px_, py_, pw, ph) in [(3.2, 4.6, 1.3, 0.8), (9.6, 1.0, 0.9, 1.0), (14.4, 4.9, 1.1, 0.6), (19.3, 3.0, 1.4, 0.9), (21.6, -0.5, 0.8, 0.7), (6.3, 2.0, 0.7, 0.5)]:
        x0, x1, y0, y1 = int(X(px_)), int(X(px_ + pw)), int(Y(py_ + ph)), int(Y(py_))
        plate[y0:y1, x0:x1] = 1
        step = 0.11
        for t in np.arange(0.06, pw - 0.03, step):
            rivets += [(X(px_ + t), Y(py_ + 0.05)), (X(px_ + t), Y(py_ + ph - 0.05))]
        for t in np.arange(0.06 + step, ph - 0.06, step):
            rivets += [(X(px_ + 0.05), Y(py_ + t)), (X(px_ + pw - 0.05), Y(py_ + t))]
    pe = gblur(plate, 1.2, 1.2)
    L["h"] = L["h"] + 4.0 * pe
    edge = np.clip(1 - np.abs(pe - 0.5) * 4, 0, 1)
    L["rgb"] = L["rgb"] * (1 + 0.10 * plate - 0.2 * edge)[..., None]
    L["rgb"] = mix(L["rgb"], RUST_L, edge * sstep(0.4, 0.7, n_fine) * 0.7)
    L["ao"] *= 1 - 0.25 * edge
    # 리벳 줄: 갑판선 두 줄(엇갈림), 뱃전 꼭대기 한 줄, 뱃전 판 세로 이음마다 두 줄
    for i in range(160):
        rivets += [(X(i * 0.15), Y(6.40)), (X(i * 0.15 + 0.075), Y(6.31)), (X(i * 0.15), Y(7.42))]
    for i in range(3):
        xm = (4 * 2.7 + 8.0 * i + 1.1) % 24.0
        for y_ in np.arange(6.5, 7.4, 0.11):
            rivets += [(X(xm - 0.06), Y(y_)), (X(xm + 0.06), Y(y_))]
    rh = np.zeros((H, W), F32)
    stamp(rh, rivets, 3.4, 1.0)
    L["h"] = L["h"] + 5.0 * rh
    L["rgb"] = L["rgb"] * (1 + 0.12 * rh - 0.18 * np.clip(gblur(rh, 2.5, 2.5) * 3 - rh, 0, 1))[..., None]
    L["rgb"] = mix(L["rgb"], RUST_L, rh * sstep(0.5, 0.75, n_mid) * 0.6)

    # 방수구(뱃전 아래 구멍): 3m마다
    ports = np.zeros((H, W), F32)
    port_x = [1.5 + 3.0 * i for i in range(8)]
    for px_ in port_x:
        x0, x1, y0, y1 = int(X(px_ - 0.28)), int(X(px_ + 0.28)), int(Y(6.80)), int(Y(6.58))
        ports[y0:y1, x0:x1] = 1
        ports[(y0 + y1) // 2 - 1:(y0 + y1) // 2 + 2, x0:x1] = 0.35   # 가로 막대
    pb = gblur(ports, 1.0, 1.0)
    L["rgb"] = L["rgb"] * (1 - 0.93 * pb)[..., None]
    L["h"] = L["h"] - 14.0 * pb
    L["ao"] *= 1 - 0.75 * pb
    ring = np.clip(gblur(ports, 3, 3) * 2.2 - pb * 2.2, 0, 1)
    L["h"] = L["h"] + 2.5 * ring
    L["rgb"] = mix(L["rgb"], RUST_D, ring * 0.5)

    # 칠 벗겨짐·녹 반점: 흘수선 부근과 위 가장자리, 이음 근처에 몰림
    zone = (np.exp(-0.5 * ((yy - 0.2) / 0.9) ** 2) * 0.10 + np.exp(-0.5 * ((yy - 7.4) / 0.3) ** 2) * 0.06
            + sstep(-0.9, -1.7, yy) * 0.05).astype(F32)
    lowf = fbm(H, W, 2.1, 11); hif = fbm(H, W, 1.5, 12)
    cm = sstep(0.0, 0.05, lowf * 0.6 + hif * 0.4 + zone + 0.05 * gblur(seams, 4, 4) - 0.80)
    rn = fbm(H, W, 1.3, 13)
    rustcol = col(RUST_D)[None, None, :] + (col(RUST_L) - col(RUST_D))[None, None, :] * rn[..., None]
    ce = np.clip(gblur(cm, 1.6, 1.6) * 1.8 - cm * 1.8, 0, 1)
    L["rgb"] = mix(L["rgb"], (150, 150, 146), ce * 0.35)        # 벗겨진 가장자리 밑칠
    L["rgb"] = L["rgb"] * (1 - cm[..., None]) + rustcol * cm[..., None]
    L["h"] = L["h"] - 0.4 * cm + 0.35 * (hif - 0.5) * cm
    L["smooth"] = L["smooth"] + (0.1 - L["smooth"]) * cm
    L["ao"] *= 1 - 0.2 * cm

    # 녹물 줄: 방수구, 방현대 아래(y 2.49 / 0.41 — 형상은 모델), 뱃전 꼭대기, 덧판·임의
    items = []
    for px_ in port_x:
        for k in range(rng.integers(1, 4)):
            items.append((X(px_ + rng.uniform(-0.25, 0.25)), Y(6.58), rng.uniform(1.2, 5.0) * H / 11.2, rng.uniform(4, 11)))
    for i in range(34):
        items.append((rng.uniform(0, W), Y(2.49), rng.uniform(0.25, 1.6) * H / 11.2, rng.uniform(2.5, 7)))
        items.append((rng.uniform(0, W), Y(0.41), rng.uniform(0.2, 1.1) * H / 11.2, rng.uniform(2.5, 6)))
    for i in range(16):
        items.append((rng.uniform(0, W), Y(7.5), rng.uniform(0.3, 1.5) * H / 11.2, rng.uniform(2, 6)))
    for i in range(22):
        items.append((rng.uniform(0, W), Y(rng.uniform(0.5, 6.0)), rng.uniform(0.3, 1.4) * H / 11.2, rng.uniform(2, 5)))
    dm = drips(H, W, items, rng)
    add_rust_drips(L, dm, 0.8)
    # 흰 소금·물때 줄(방수구에서)
    items = [(X(px_ + rng.uniform(-0.3, 0.3)), Y(6.58), rng.uniform(0.8, 3.0) * H / 11.2, rng.uniform(5, 14)) for px_ in port_x for _ in range(2)]
    L["rgb"] = mix(L["rgb"], (120, 124, 126), drips(H, W, items, rng) * 0.28)

    # 긁힘(안벽·방충재에 쓸린 가로 자국)과 고무 자국: y -1 ~ 3.2
    rubz = (sstep(-1.4, -0.4, yy) * sstep(3.4, 2.2, yy)).astype(F32)
    scr = sstep(0.72, 0.8, hst * 0.7 + n_fine * 0.3) * rubz
    L["rgb"] = mix(L["rgb"], (128, 126, 120), scr * 0.45)
    L["h"] = L["h"] - 0.25 * scr
    smudge = sstep(0.62, 0.85, fbm(H, W, 2.6, 21) * 0.7 + hst * 0.3) * rubz
    L["rgb"] = L["rgb"] * (1 - 0.55 * smudge)[..., None]
    L["smooth"] = L["smooth"] * (1 - 0.3 * smudge)

    # 세로 때 줄
    grime = sstep(0.5, 0.95, vst) * sstep(-1.6, -0.6, yy)
    L["rgb"] = mix(L["rgb"], (40, 36, 30), grime * 0.3)
    # 물때·해조·따개비: 수면(-1.7) 바로 위
    edge_n = (fbm(1, W, 3.0, 31)[0] - 0.5) * 0.22 + (n_mid[int(Y(-1.2))] - 0.5) * 0.08
    al = sstep(-0.95 + edge_n[None, :], -1.35 + edge_n[None, :], yy)
    L["rgb"] = mix(L["rgb"], (44, 52, 30), al * (0.6 + 0.3 * n_mid))
    L["rgb"] = mix(L["rgb"], (22, 30, 20), sstep(-1.35, -1.75, yy) * np.ones((1, W), F32) * 0.6)
    scum = np.exp(-0.5 * ((yy - (-0.93 + edge_n[None, :])) / 0.035) ** 2)
    L["rgb"] = mix(L["rgb"], (170, 168, 150), scum.astype(F32) * 0.4 * (0.4 + 0.6 * n_fine))
    barn = sstep(0.83, 0.88, fbm(H, W, 0.4, 33)) * sstep(-1.05, -1.3, yy)
    L["rgb"] = mix(L["rgb"], (165, 160, 140), barn * 0.7)
    L["h"] = L["h"] + 1.5 * barn + 0.4 * al * (n_fine - 0.5)
    L["smooth"] = L["smooth"] + (0.62 - L["smooth"]) * sstep(-1.1, -1.6, yy) * np.ones((1, W), F32)

    # 틈새 그늘
    cav = np.clip((gblur(L["h"], 3, 3) - L["h"]) * 0.25, 0, 0.5)
    L["ao"] = np.clip(L["ao"] * (1 - cav), 0, 1)
    L["rgb"] = L["rgb"] * (1 - 0.5 * cav)[..., None]
    save_set(outdir, "Ship_Hull", L, pxx, pxy, 1.6)


# ====================================================================== 화물선 트림
def white_wall(h, w, seed, base=(205, 204, 196)):
    rng = np.random.default_rng(seed)
    yy = (np.arange(h)[:, None] / h).astype(F32)
    bias = (sstep(0.9, 1.0, yy) * 0.10 + sstep(0.05, 0.0, yy) * 0.05) * np.ones((1, w), F32)
    L = painted(h, w, base, seed, chips=0.22, dirt=0.55, tone=0.05, chip_bias=bias)
    seams = np.zeros((h, w), F32)
    for i in range(4): seams = np.maximum(seams, vline(w, i * w / 4 + 90, 1.2) * np.ones((h, 1), F32))
    weld(L, seams, 0.7, 0.10)
    xs = (np.arange(w) + 0.5) / w
    L["h"] = L["h"] - 2.5 * (0.5 - 0.5 * np.cos(2 * np.pi * 16 * xs)).astype(F32)[None, :]
    items = [(rng.uniform(0, w), rng.uniform(0, 5), rng.uniform(40, h * 0.9), rng.uniform(1.5, 5.5)) for _ in range(46)]
    add_rust_drips(L, drips(h, w, items, rng), 0.7)
    items = [(rng.uniform(0, w), 0, rng.uniform(80, h), rng.uniform(4, 12)) for _ in range(30)]
    L["rgb"] = mix(L["rgb"], (96, 92, 84), drips(h, w, items, rng) * 0.3)       # 검은 물때
    bot = sstep(0.86, 1.0, yy) * np.ones((1, w), F32)
    L["rgb"] = mix(L["rgb"], (84, 70, 56), bot * (0.35 + 0.4 * L["st"]))
    top = sstep(0.025, 0.0, yy) * np.ones((1, w), F32)
    L["rgb"] = L["rgb"] * (1 - 0.45 * top)[..., None]; L["ao"] *= 1 - 0.4 * top
    return L


def make_ship_trim(outdir):
    S = PL.strips(PL.SHIP_TRIM)
    A = empty_atlas(); N = np.zeros((PL.ATLAS, PL.ATLAS, 3), F32); N[..., 2] = 1; N[..., :2] = 0.5
    W = PL.ATLAS
    pxm = PL.ULEN * 1000 / W

    def py(name): return S[name]["vlen"] * 1000 / (S[name]["r1"] - S[name]["r0"])
    put(A, N, S["wall"], white_wall(448, W, 100), py("wall"))
    # 갑판: 두 배 높이로 만들어 줄인다(세로로 눌린 띠)
    L = painted(640, W, (92, 42, 35), 110, chips=0.75, dirt=0.35, grain="h", smooth0=0.25, tone=0.14)
    grit = gblur(np.random.default_rng(111).normal(size=(640, W)).astype(F32), 0.8, 0.8)
    L["h"] = L["h"] + 0.9 * grit
    wear = sstep(0.55, 0.9, fbm(640, W, 2.4, 112, sx=6))
    L["rgb"] = mix(L["rgb"], (120, 96, 88), wear * 0.4)
    pud = fbm(640, W, 2.8, 113)
    ringm = np.exp(-0.5 * ((pud - 0.72) / 0.012) ** 2)
    L["rgb"] = mix(L["rgb"], (60, 44, 36), sstep(0.72, 0.8, pud) * 0.4); L["rgb"] = mix(L["rgb"], (150, 120, 100), ringm.astype(F32) * 0.25)
    L["smooth"] = L["smooth"] + 0.25 * sstep(0.72, 0.8, pud)
    seams = np.maximum(vline(W, 300, 1.2) * np.ones((640, 1), F32), vline(W, 1324, 1.2) * np.ones((640, 1), F32))
    seams = np.maximum(seams, hline(640, 320, 2.0) * np.ones((1, W), F32))
    weld(L, seams, 0.8, 0.15)
    Ld = {}
    for k, v in L.items():
        if isinstance(v, np.ndarray):
            Ld[k] = v.reshape(320, 2, *v.shape[1:]).mean(axis=1)
    put(A, N, S["deck"], Ld, py("deck"))
    put(A, N, S["white"], painted(128, W, (208, 207, 200), 120, chips=0.3, dirt=0.2, tone=0.05), py("white"))
    L = painted(128, W, (30, 30, 32), 130, chips=0.35, dirt=0.1, tone=0.15, smooth0=0.35)
    L["rgb"] = mix(L["rgb"], (70, 66, 60), sstep(0.6, 0.95, fbm(128, W, 2.4, 131)) * 0.35)
    put(A, N, S["black"], L, py("black"))
    put(A, N, S["red"], painted(128, W, (152, 34, 26), 140, chips=0.3, dirt=0.3, tone=0.10), py("red"))
    put(A, N, S["yellow"], painted(128, W, (198, 150, 24), 150, chips=0.6, dirt=0.3, tone=0.08), py("yellow"))
    put(A, N, S["navy"], painted(128, W, (30, 42, 62), 160, chips=0.5, dirt=0.2, tone=0.14), py("navy"))
    put(A, N, S["grey"], painted(128, W, (96, 99, 100), 170, chips=0.5, dirt=0.3, tone=0.10), py("grey"))
    # 타이어 고무: 가로 방향(둘레)으로 되풀이되는 홈
    L = painted(128, W, (22, 22, 23), 180, chips=0.0, rust=0, dirt=0.0, tone=0.2, smooth0=0.3)
    xs = np.arange(W)[None, :]; ys = np.arange(128)[:, None]
    tread = ((((xs + np.abs(ys - 64) * 0.6) % 32) < 9) & (np.abs(ys - 64) < 44)).astype(F32)
    groove = (np.abs(np.abs(ys - 64) - 14) < 2.5).astype(F32) * np.ones((1, W), F32)
    tr = gblur(np.maximum(tread, groove), 1.0, 1.0)
    L["h"] = L["h"] - 5.0 * tr; L["rgb"] = L["rgb"] * (1 - 0.5 * tr)[..., None]; L["ao"] *= 1 - 0.5 * tr
    L["rgb"] = mix(L["rgb"], (78, 74, 66), sstep(0.55, 0.9, fbm(128, W, 2.0, 181)) * 0.45)     # 먼지
    put(A, N, S["rubber"], L, py("rubber"), 1.0)
    # 밧줄: 비스듬한 꼬임
    L = painted(64, W, (124, 104, 74), 190, chips=0.0, rust=0, dirt=0.6, tone=0.2, smooth0=0.15)
    xs = np.arange(W)[None, :]; ys = np.arange(64)[:, None]
    tw = (0.5 + 0.5 * np.cos(2 * np.pi * (xs / 16.0 + ys / 32.0))).astype(F32)
    L["h"] = L["h"] + 3.0 * tw; L["rgb"] = L["rgb"] * (0.6 + 0.5 * tw)[..., None]; L["ao"] *= 0.6 + 0.4 * tw
    put(A, N, S["rope"], L, py("rope"), 1.0)
    # 알루미늄 무늬판
    L = painted(64, W, (150, 152, 150), 200, chips=0.0, rust=0, dirt=0.5, tone=0.1, smooth0=0.5)
    cell = 16
    u = (xs % cell) - cell / 2; v = (ys % cell) - cell / 2
    odd = (((xs // cell) + (ys // cell)) % 2).astype(bool)
    bar = np.where(odd, (np.abs(u) < 5.5) & (np.abs(v) < 1.6), (np.abs(v) < 5.5) & (np.abs(u) < 1.6)).astype(F32)
    bar = gblur(bar, 0.8, 0.8)
    L["h"] = L["h"] + 1.6 * bar; L["rgb"] = L["rgb"] * (0.9 + 0.2 * bar)[..., None]
    L["metal"] = np.full((64, W), 0.85, F32)
    put(A, N, S["alu"], L, py("alu"), 1.5)
    put(A, N, S["orange"], painted(128, W, (214, 86, 22), 210, chips=0.12, dirt=0.35, tone=0.06, smooth0=0.5), py("orange"))
    L = painted(128, W, (104, 54, 30), 220, chips=0.9, dirt=0.4, tone=0.25, smooth0=0.14)
    L["h"] = L["h"] + 1.2 * (fbm(128, W, 1.0, 221) - 0.5)
    L["rgb"] = mix(L["rgb"], (40, 26, 20), sstep(0.6, 0.9, fbm(128, W, 1.6, 222)) * 0.5)
    put(A, N, S["rust"], L, py("rust"), 2.0)
    save_set(outdir, "Ship_Trim", A, pxm, pxm, normal=N)


# ====================================================================== 컨테이너
def make_containers(outdir):
    A = empty_atlas(); N = np.zeros((PL.ATLAS, PL.ATLAS, 3), F32); N[..., 2] = 1; N[..., :2] = 0.5
    W = PL.ATLAS; SH = PL.CONT_SIDE_H
    pxx = 6060.0 / W; pxy = 2590.0 / SH
    labels = [("HRS", "HAERYEONG LINE", "HRSU 482913 7"), ("K-PORT", "KOREA FEEDER", "KPFU 307751 2"), ("DAEHAN", "DAEHAN SHIPPING", "DHSU 115820 4"),
              ("HRS", "HAERYEONG LINE", "HRSU 771046 0"), ("SEOHAE", "SEOHAE CONTAINER", "SHCU 550913 9"), ("NAMDO", "NAMDO MARINE", "NMDU 264108 5")]
    for ci, (cname, base) in enumerate(PL.CONT_COLORS):
        seed = 300 + ci * 20
        rng = np.random.default_rng(seed)
        yy = (np.arange(SH)[:, None] / SH).astype(F32)
        bias = sstep(0.72, 1.0, yy) * 0.14 * np.ones((1, W), F32)
        # 세로 해상도가 낮으니 잡음을 두 배 높이로 만들어 줄인다
        L2 = painted(SH * 2, W, base, seed, chips=0.4, dirt=0.5, tone=0.10, smooth0=0.4, chip_bias=np.repeat(bias, 2, axis=0))
        L = {k: v.reshape(SH, 2, *v.shape[1:]).mean(axis=1) for k, v in L2.items() if isinstance(v, np.ndarray)}
        xs = np.arange(W)[None, :].astype(F32); ys = np.arange(SH)[:, None].astype(F32)
        post = 50; top = 8; bot = 10
        inside = ((xs > post) & (xs < W - post) & (ys > top) & (ys < SH - bot)).astype(F32)
        ph = ((xs - post) / ((W - 2 * post) / 36.0)) % 1.0
        wave = np.clip((np.abs(ph - 0.5) - 0.12) / 0.16, 0, 1)       # 사다리꼴 골
        L["h"] = L["h"] + inside * (-34.0 * wave) + (1 - inside) * 0.0
        shade = inside * wave
        L["rgb"] = L["rgb"] * (1 - 0.16 * shade)[..., None]
        L["ao"] *= 1 - 0.25 * shade
        fr = 1 - inside
        L["rgb"] = L["rgb"] * (1 - 0.12 * fr)[..., None]
        # 모서리 주물(네 귀퉁이 구멍)
        for (cx, cy) in [(22, 8), (W - 22, 8), (22, SH - 9), (W - 22, SH - 9)]:
            hole = ((np.abs(xs - cx) < 10) & (np.abs(ys - cy) < 3.5)).astype(F32)
            L["rgb"] = L["rgb"] * (1 - 0.85 * hole)[..., None]; L["h"] = L["h"] - 20 * hole; L["ao"] *= 1 - 0.6 * hole
        # 글자: 회사 이름(크게)·컨테이너 번호
        big, sub, num = labels[ci]
        tm = text_mask(SH, W, [(W * 0.30, 60, 250, big, "c"), (W * 0.30, 480, 70, sub, "c"), (W - 110, 70, 62, num, "r"), (W - 110, 150, 50, "22G1", "r"),
                               (W - 110, 560, 34, "MAX GR 30,480 KG", "r"), (W - 110, 606, 34, "TARE   2,180 KG", "r")], squash=pxx / pxy)
        tm = tm * inside * (1 - 0.6 * L["chips"]) * (0.75 + 0.25 * fbm(SH, W, 1.0, seed + 9))
        lettercol = (215, 214, 205) if sum(base) < 380 else (24, 26, 30)
        L["rgb"] = mix(L["rgb"], lettercol, tm * 0.92)
        # 녹물(윗테두리에서), 아래쪽 때
        items = [(rng.uniform(0, W), top, rng.uniform(30, SH * 0.9), rng.uniform(3, 9)) for _ in range(26)]
        add_rust_drips(L, drips(SH, W, items, rng), 0.7)
        L["rgb"] = mix(L["rgb"], (70, 60, 50), sstep(0.8, 1.0, yy) * np.ones((1, W), F32) * 0.4)
        # 긁힌 가로 자국
        scr = sstep(0.8, 0.86, fbm(SH, W, 1.6, seed + 7, sx=30)) * inside
        L["rgb"] = mix(L["rgb"], (150, 146, 138), scr * 0.4)
        r0 = ci * SH
        for k in ("rgb", "h", "smooth", "ao", "metal"): A[k][r0:r0 + SH] = L[k]
        N[r0:r0 + SH] = normal_map(L["h"], pxx, pxy, 0.6)

        # 문짝
        DW, DH = PL.CONT_DOOR_W, 512
        dpx, dpy = 2440.0 / DW, 2590.0 / DH
        D = painted(DH, DW, base, seed + 11, chips=0.45, dirt=0.5, tone=0.10, smooth0=0.4)
        dx = np.arange(DW)[None, :].astype(F32); dy = np.arange(DH)[:, None].astype(F32)
        fw = 12
        leaf = ((dx > fw) & (dx < DW - fw) & (dy > 14) & (dy < DH - 22)).astype(F32)
        gap = (np.abs(dx - DW / 2) < 1.5).astype(F32) * leaf
        # 문판의 가로 주름 5단
        rib = np.clip((np.abs(((dy - 14) / ((DH - 36) / 5.0)) % 1.0 - 0.5) - 0.30) / 0.08, 0, 1) * leaf
        D["h"] = D["h"] + 10.0 * rib - 12.0 * gap
        D["rgb"] = D["rgb"] * (1 - 0.10 * (1 - rib) * leaf - 0.7 * gap - 0.12 * (1 - leaf))[..., None]
        # 잠금 막대 4줄 + 손잡이·고정쇠
        bars = np.zeros((DH, DW), F32)
        for bx in (DW * 0.14, DW * 0.36, DW * 0.64, DW * 0.86):
            bars = np.maximum(bars, np.exp(-0.5 * ((dx - bx) / 2.2) ** 2) * ((dy > 8) & (dy < DH - 12)))
            for hy in (16, DH - 26):
                bars = np.maximum(bars, ((np.abs(dx - bx) < 7) & (np.abs(dy - hy) < 6)).astype(F32))
            hx = bx + (16 if bx < DW / 2 else -16)
            bars = np.maximum(bars, ((np.abs(dx - (bx + hx) / 2) < 17) & (np.abs(dy - DH * 0.56) < 3)).astype(F32) * 0.8)
        bars = np.clip(bars, 0, 1).astype(F32)
        D["h"] = D["h"] + 22.0 * bars
        D["rgb"] = mix(D["rgb"], (150, 152, 150), bars * 0.75)
        D["metal"] = bars * 0.6
        D["smooth"] = D["smooth"] + (0.5 - D["smooth"]) * bars
        D["ao"] *= 1 - 0.3 * np.clip(gblur(bars, 4, 4) * 2 - bars * 2, 0, 1)
        dm = text_mask(DH, DW, [(DW * 0.75, 48, 20, num, "c"), (DW * 0.75, 74, 18, "22G1", "c"), (DW * 0.75, 130, 11, "MAX GROSS  30,480 KG", "c"),
                                (DW * 0.75, 146, 11, "TARE        2,180 KG", "c"), (DW * 0.75, 162, 11, "NET        28,300 KG", "c"),
                                (DW * 0.75, 178, 11, "CU.CAP.     33.2 CU.M", "c")])
        D["rgb"] = mix(D["rgb"], lettercol, dm * leaf * (1 - bars) * 0.9)
        items = [(rng.uniform(0, DW), 12, rng.uniform(30, DH * 0.8), rng.uniform(1.5, 5)) for _ in range(9)]
        add_rust_drips(D, drips(DH, DW, items, rng), 0.7)
        c0 = ci * DW; r0 = 6 * SH
        for k in ("rgb", "h", "smooth", "ao", "metal"): A[k][r0:r0 + DH, c0:c0 + DW] = D[k]
        N[r0:r0 + DH, c0:c0 + DW] = normal_map(D["h"], dpx, dpy, 0.8)
    save_set(outdir, "Ship_Container", A, 1, 1, normal=N)


# ====================================================================== 크레인 트림
def make_crane_trim(outdir):
    S = PL.strips(PL.CRANE_TRIM)
    A = empty_atlas(); N = np.zeros((PL.ATLAS, PL.ATLAS, 3), F32); N[..., 2] = 1; N[..., :2] = 0.5
    W = PL.ATLAS; pxm = PL.ULEN * 1000 / W
    white = (214, 212, 202)

    def py(name): return S[name]["vlen"] * 1000 / (S[name]["r1"] - S[name]["r0"])

    # 기둥: 세로(2048 × 320)로 만들어 눕힌다. 6m마다 볼트 이음 테, 그 아래로 녹물
    h, w = W, 320
    rng = np.random.default_rng(400)
    L = painted(h, w, white, 400, chips=0.3, dirt=0.5, tone=0.05, smooth0=0.45)
    fl = np.zeros((h, w), F32); bolts = []
    for fy in (300, 1324):
        fl = np.maximum(fl, ((np.abs(np.arange(h)[:, None] - fy) < 11)).astype(F32) * np.ones((1, w), F32))
        bolts += [(x, fy) for x in np.arange(10, w, 20)]
    L["h"] = L["h"] + 9.0 * gblur(fl, 1, 1)
    bh = np.zeros((h, w), F32); stamp(bh, bolts, 4.2, 1.0)
    L["h"] = L["h"] + 7.0 * bh
    L["rgb"] = L["rgb"] * (1 - 0.25 * np.clip(gblur(fl, 1, 4) * 1.6 - fl, 0, 1) + 0.0)[..., None]
    L["rgb"] = mix(L["rgb"], (120, 124, 124), bh * 0.8); L["metal"] = np.maximum(L["metal"], bh * 0.7)
    items = []
    for fy in (300, 1324):
        items += [(rng.uniform(0, w), fy + 10, rng.uniform(80, 700), rng.uniform(2, 7)) for _ in range(14)]
    items += [(rng.uniform(0, w), rng.uniform(0, h), rng.uniform(60, 500), rng.uniform(2, 5)) for _ in range(14)]
    add_rust_drips(L, drips(h, w, items, rng, wrap_y=True), 0.75)
    L["rgb"] = mix(L["rgb"], RUST_L, gblur(fl, 1, 2) * sstep(0.45, 0.7, fbm(h, w, 1.2, 401)) * 0.6)
    put(A, N, S["col"], rot_cw(L), py("col"))

    # 가로 보: 위에서 녹물, 3m마다 용접선, 6m마다 볼트 덧판, 아랫단 녹
    h, w = 320, W
    rng = np.random.default_rng(410)
    yy = (np.arange(h)[:, None] / h).astype(F32)
    bias = (sstep(0.88, 1.0, yy) * 0.12 + sstep(0.06, 0.0, yy) * 0.06) * np.ones((1, w), F32)
    L = painted(h, w, white, 410, chips=0.3, dirt=0.55, tone=0.05, smooth0=0.45, chip_bias=bias)
    seams = np.zeros((h, w), F32)
    for i in range(4): seams = np.maximum(seams, vline(w, i * 512 + 60, 1.2) * np.ones((h, 1), F32))
    weld(L, seams, 0.8, 0.10)
    plate = np.zeros((h, w), F32); bolts = []
    for px_ in (700, 1724):
        plate[40:h - 40, px_:px_ + 90] = 1
        bolts += [(px_ + bx, by) for bx in (16, 45, 74) for by in np.arange(58, h - 50, 22)]
    pe = gblur(plate, 1, 1)
    L["h"] = L["h"] + 8.0 * pe
    bh = np.zeros((h, w), F32); stamp(bh, bolts, 4.2, 1.0)
    L["h"] = L["h"] + 7.0 * bh
    L["rgb"] = L["rgb"] * (1 - 0.3 * np.clip(1 - np.abs(pe - 0.5) * 4, 0, 1))[..., None]
    L["rgb"] = mix(L["rgb"], (120, 124, 124), bh * 0.8); L["metal"] = np.maximum(L["metal"], bh * 0.7)
    items = [(rng.uniform(0, w), rng.uniform(0, 6), rng.uniform(40, h * 0.95), rng.uniform(1.5, 6)) for _ in range(60)]
    items += [(px_ + rng.uniform(0, 90), h - 42, rng.uniform(20, 40), rng.uniform(2, 5)) for px_ in (700, 1724) for _ in range(5)]
    add_rust_drips(L, drips(h, w, items, rng), 0.75)
    items = [(rng.uniform(0, w), 0, rng.uniform(60, h), rng.uniform(4, 12)) for _ in range(34)]
    L["rgb"] = mix(L["rgb"], (96, 92, 84), drips(h, w, items, rng) * 0.3)
    put(A, N, S["beam"], L, py("beam"))

    # 기계실 골판 벽 + 파란 띠
    h = 384
    rng = np.random.default_rng(420)
    yy = (np.arange(h)[:, None] / h).astype(F32)
    L = painted(h, W, (206, 206, 198), 420, chips=0.2, dirt=0.6, tone=0.05, smooth0=0.4, chip_bias=sstep(0.9, 1.0, yy) * 0.1 * np.ones((1, W), F32))
    stripe = (sstep(0.30, 0.305, yy) * sstep(0.46, 0.455, yy)) * np.ones((1, W), F32)
    L["rgb"] = mix(L["rgb"], col((34, 72, 128))[None, None, :] * (0.85 + 0.3 * fbm(h, W, 2.0, 421))[..., None], stripe * (1 - L["chips"]) * 0.95)
    xs = (np.arange(W) + 0.5) / W
    ph = (xs * 48) % 1.0
    ribs = np.clip((np.abs(ph - 0.5) - 0.15) / 0.12, 0, 1).astype(F32)[None, :]
    L["h"] = L["h"] - 14.0 * ribs
    L["rgb"] = L["rgb"] * (1 - 0.12 * ribs)[..., None]; L["ao"] *= 1 - 0.2 * ribs
    items = [(rng.uniform(0, W), rng.uniform(0, 5), rng.uniform(40, h * 0.9), rng.uniform(2, 6)) for _ in range(50)]
    add_rust_drips(L, drips(h, W, items, rng), 0.7)
    L["rgb"] = mix(L["rgb"], (84, 70, 56), sstep(0.9, 1.0, yy) * np.ones((1, W), F32) * 0.5)
    put(A, N, S["house"], L, py("house"), 0.8)

    put(A, N, S["yellow"], painted(160, W, (208, 160, 22), 430, chips=0.45, dirt=0.45, tone=0.07), py("yellow"))
    # 노랑/검정 빗금
    h = 128
    L = painted(h, W, (208, 164, 22), 440, chips=0.5, dirt=0.4, tone=0.07)
    xs_ = np.arange(W)[None, :]; ys_ = np.arange(h)[:, None]
    stp = (((xs_ / W * 30.0 + ys_ / (W / 30.0)) % 1.0) < 0.5).astype(F32)
    stp = gblur(stp, 0.7, 0.7)
    L["rgb"] = mix(L["rgb"], (24, 24, 26), stp * (1 - L["chips"]) * 0.95)
    put(A, N, S["hazard"], L, py("hazard"))
    # 어두운 기름 묻은 강철
    L = painted(h, W, (40, 40, 42), 450, chips=0.4, dirt=0.3, tone=0.2, smooth0=0.45)
    gre = sstep(0.5, 0.85, fbm(h, W, 2.2, 451))
    L["rgb"] = L["rgb"] * (1 - 0.4 * gre)[..., None]; L["smooth"] = L["smooth"] + 0.25 * gre
    L["metal"] = np.full((h, W), 0.55, F32) * (1 - L["chips"])
    put(A, N, S["dark"], L, py("dark"))
    put(A, N, S["red"], painted(h, W, (178, 38, 28), 460, chips=0.3, dirt=0.4, tone=0.08), py("red"))
    # 발판 격자(아연도금): 8px 간격 막대
    h = 160
    L = painted(h, W, (128, 132, 132), 470, chips=0.25, dirt=0.5, tone=0.1, smooth0=0.4)
    xs_ = np.arange(W)[None, :]; ys_ = np.arange(h)[:, None]
    bars = np.maximum(((ys_ % 8) < 2).astype(F32) * np.ones((1, W), F32), ((xs_ % 16) < 2).astype(F32) * np.ones((h, 1), F32) * 0.8)
    hole = 1 - gblur(bars, 0.6, 0.6)
    L["rgb"] = L["rgb"] * (1 - 0.82 * np.clip(hole, 0, 1))[..., None]
    L["h"] = L["h"] - 6.0 * hole; L["ao"] *= 1 - 0.6 * np.clip(hole, 0, 1)
    L["metal"] = np.full((h, W), 0.6, F32) * (1 - np.clip(hole, 0, 1))
    put(A, N, S["grating"], L, py("grating"), 0.8)
    put(A, N, S["white"], painted(128, W, white, 480, chips=0.3, dirt=0.25, tone=0.05), py("white"))
    # 지붕: 0.5m마다 이음, 고인 녹
    h = 192
    L = painted(h, W, (84, 86, 88), 490, chips=0.55, dirt=0.4, tone=0.12, smooth0=0.3)
    seams = np.zeros((h, W), F32)
    for i in range(24): seams = np.maximum(seams, vline(W, i * W / 24, 1.5) * np.ones((h, 1), F32))
    weld(L, seams, 6.0, 0.2)
    put(A, N, S["roof"], L, py("roof"))
    save_set(outdir, "Crane_Trim", A, pxm, pxm, normal=N)


if __name__ == "__main__":
    ship_dir, crane_dir = sys.argv[1], sys.argv[2]
    what = sys.argv[3:] or ["hull", "trim", "cont", "crane"]
    if "hull" in what: make_hull(ship_dir)
    if "trim" in what: make_ship_trim(ship_dir)
    if "cont" in what: make_containers(ship_dir)
    if "crane" in what: make_crane_trim(crane_dir)
