# Style pass for the ending people: make the VARCO (AI-generated, photo-like) textures sit with the in-game models.
# in : tex_out/<name>_BaseColor.png (cleaned by tex_fix.py), raw_tex/<name>/{normal,orm}.png, <name>_mesh.npz
# out: tex_final/<name>_{BaseColor,Normal,Mask}.png (+ _<name>_rough.png, _<name>_class.png for checking)
#  1 material classes per texel (3D position + colour): skin, hair, knit, cotton, denim, wool, nylon, vest, reflective, shoe, glove, silk
#  2 de-light: compress the low-frequency brightness inside each class (baked light / soft shadows / highlights), keep fine detail
#  3 palette: saturation / value per class toward the game look (dark, desaturated rooms; flat base colours on the game models)
#  4 detail: procedural fabric / pore / hair-strand height from 3D position -> detail normal + roughness + slight albedo variation
#  5 face: iris to dark brown, skin tone a little warmer-yellow, less pink
# run: python -P tex_style.py [names...]
import sys, os
import numpy as np
from PIL import Image
from scipy import ndimage

WORK = os.path.dirname(os.path.abspath(__file__))
src = open(WORK + "/tex_fix.py", encoding="utf-8").read().split("for name in NAMES:")[0]
exec(src.replace("NAMES = sys.argv[1:]", "NAMES = []"))   # posmap(), hsv(), S, HEIGHT
NAMES = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
OUT = WORK + "/tex_final"; os.makedirs(OUT, exist_ok=True)

SKIN, FACE, HAIR, KNIT, FLEECE, COTTON, DENIM, WOOL, NYLON, VEST, REFLECT, SHOE, GLOVE, SILK, STRAP = range(1, 16)
#             rough  rough_var  delight  flatten  detail_amp  albedo_var
PROP = {
    SKIN:    (0.60, 0.05, 0.45, 0.00, 0.55, 0.025),
    FACE:    (0.50, 0.00, 0.80, 0.00, 0.00, 0.000),
    HAIR:    (0.52, 0.14, 0.50, 0.10, 1.60, 0.160),
    KNIT:    (0.88, 0.05, 0.30, 0.25, 1.50, 0.070),
    FLEECE:  (0.90, 0.04, 0.35, 0.25, 0.90, 0.060),
    COTTON:  (0.80, 0.04, 0.30, 0.25, 0.60, 0.030),
    DENIM:   (0.82, 0.05, 0.35, 0.20, 1.10, 0.080),
    WOOL:    (0.78, 0.04, 0.35, 0.25, 0.80, 0.050),
    NYLON:   (0.66, 0.05, 0.35, 0.25, 0.90, 0.040),
    VEST:    (0.62, 0.04, 0.30, 0.25, 0.90, 0.030),
    REFLECT: (0.38, 0.03, 0.30, 0.25, 0.50, 0.020),
    SHOE:    (0.48, 0.06, 0.45, 0.15, 0.40, 0.030),
    GLOVE:   (0.42, 0.04, 0.35, 0.25, 0.35, 0.020),
    SILK:    (0.45, 0.03, 0.35, 0.20, 0.50, 0.020),
    STRAP:   (0.60, 0.04, 0.40, 0.20, 0.80, 0.030),
}


def rgb2hsv(img): return hsv(img)

def hsv2rgb(h, s, v):
    h = (h % 360) / 60.0; i = np.floor(h).astype(int) % 6; f = h - np.floor(h)
    p = v * (1 - s); q = v * (1 - f * s); t = v * (1 - (1 - f) * s)
    out = np.zeros(h.shape + (3,), np.float32)
    for k, (r, g, b) in enumerate(((v, t, p), (q, v, p), (p, v, t), (p, q, v), (t, p, v), (v, p, q))):
        m = i == k; out[m, 0] = r[m]; out[m, 1] = g[m]; out[m, 2] = b[m]
    return out

def vnoise(p, cell, seed=0):
    """value noise from 3D positions (N,3), trilinear, range -1..1"""
    q = p / cell; i0 = np.floor(q).astype(np.int64); f = q - i0; f = f * f * (3 - 2 * f)
    def hsh(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761)
        n = (n ^ (n >> 13)) * 1274126177; n = n ^ (n >> 16)
        return ((n & 0xFFFF) / 32767.5 - 1.0).astype(np.float32)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * hsh(i0[:, 0] + dx, i0[:, 1] + dy, i0[:, 2] + dz)
    return out

def mblur(a, m, sig):
    """gaussian blur of a restricted to mask m (normalized)"""
    w = ndimage.gaussian_filter(m.astype(np.float32), sig)
    return ndimage.gaussian_filter(a * m, sig) / np.maximum(w, 1e-4)


for name in NAMES:
    s = HEIGHT[name] / 1.75
    d = np.load(f"{WORK}/{name}_mesh.npz", allow_pickle=True)
    co, tri, uv = d["co"], d["tri"], d["uv"].copy()
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    print(name)
    pm, ok = posmap(co, tri, uv)
    base = np.asarray(Image.open(f"{WORK}/tex_out/{name}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    nrm0 = np.asarray(Image.open(f"{WORK}/raw_tex/{name}/normal.png").convert("RGB")).astype(np.float32) / 255
    orm = np.asarray(Image.open(f"{WORK}/raw_tex/{name}/orm.png").convert("RGB")).astype(np.float32) / 255
    Hh, Sa, V = rgb2hsv(base)
    x, y, z = pm[..., 0], pm[..., 1], pm[..., 2]
    ax = np.abs(x)
    neck, head, hips = B["Neck"], B["Head"], B["Hips"]
    hand_x = abs(B["LeftHand"][0]); foot_z = B["LeftFoot"][2]; arm_x = abs(B["LeftArm"][0])
    ztop = co[:, 2].max()
    rad_neck = np.sqrt((x - neck[0]) ** 2 + (y - neck[1]) ** 2)
    skinc = (Hh > 4) & (Hh < 40) & (Sa > 0.18) & (Sa < 0.68) & (V > 0.40)

    # ---------- 1 classes ----------
    cls = np.zeros((S, S), np.uint8)
    headz = (z > head[2] + 0.035 * s) | ((rad_neck < 0.068 * s) & (z > neck[2] - 0.03 * s))
    hands = ax > hand_x - 0.012 * s
    feet = z < foot_z * 0.92
    body = ok & ~headz & ~hands & ~feet
    white = (Sa < 0.16) & (V > 0.58)
    if name == "FamilyA":
        hairc = (V < 0.42) & (Sa < 0.5)
        beige = (Hh > 22) & (Hh < 55) & (Sa > 0.10) & (Sa < 0.5) & (V > 0.42)
        blue = (Hh > 185) & (Hh < 235) & (Sa > 0.10)
        cls[body & (V < 0.45)] = WOOL
        cls[body & beige] = KNIT
        cls[body & blue] = COTTON
        cls[body & (cls == 0)] = KNIT
        cls[body & (z < hips[2] - 0.08 * s)] = WOOL
        cls[body & (z > neck[2] - 0.02 * s) & hairc & (Hh < 60)] = HAIR          # bob hanging beside the neck
        cls[body & (rad_neck < 0.10 * s) & (z > neck[2] - 0.09 * s) & (y < neck[1]) & skinc & (Sa > 0.27)] = SKIN  # V of the blouse
    elif name == "FamilyB":
        hairc = V < 0.30
        blue = (Hh > 190) & (Hh < 240) & (Sa > 0.22)
        cls[body] = FLEECE
        cls[body & white & (z > hips[2] - 0.05 * s)] = COTTON
        cls[body & (z < hips[2] + 0.06 * s) & blue] = DENIM
        cls[body & (z < hips[2] - 0.10 * s)] = DENIM
        cls[body & (ax < 0.06 * s) & (y < neck[1]) & (z > neck[2] - 0.06 * s) & skinc] = SKIN
    elif name == "Lawyer":
        hairc = V < 0.30
        cls[body] = WOOL
        cls[body & white & (z > hips[2])] = COTTON
        cls[body & (Hh > 205) & (Hh < 250) & (Sa > 0.35) & (z > hips[2]) & (ax < 0.07 * s)] = SILK
    else:
        hairc = V < 0.30
        cls[body] = NYLON
        cls[body & (Hh > 50) & (Hh < 95) & (Sa > 0.35) & (V > 0.4)] = VEST
        cls[body & (Sa < 0.2) & (V > 0.45) & (z > hips[2] - 0.02 * s)] = REFLECT
        cls[body & (V < 0.16) & (z > hips[2] - 0.02 * s) & (ax < arm_x + 0.03 * s)] = STRAP
    hd = ok & headz
    cls[hd] = FACE
    cls[hd & skinc] = SKIN
    cls[hd & hairc & ~skinc] = HAIR
    # facial features stay FACE: only in the front face box; other non-skin head texels are hair (or collar handled below)
    hm = ok & (z > head[2] + 0.02 * s) & (ax < 0.05 * s)
    tip_y = y[hm].min(); tz = float(np.median(z[hm & (y < tip_y + 0.004)]))
    facebox = (ax < 0.075 * s) & (z > tz - 0.075 * s) & (z < tz + 0.085 * s) & (y < tip_y + 0.085 * s)
    cls[hd & (cls == FACE) & ~facebox & (V < 0.5)] = HAIR
    # collar / hood pieces that rise above the neck base
    collar = ok & headz & (rad_neck > 0.060 * s) & (z < head[2] + 0.07 * s) & ~skinc & ~facebox
    if name == "FamilyA": cls[collar & (Hh > 185) & (Hh < 235) & (Sa > 0.10)] = COTTON
    if name == "FamilyB": cls[collar & (V >= 0.13) & (y > neck[1] - 0.02 * s)] = FLEECE
    if name == "Lawyer": cls[collar & white] = COTTON
    if name == "Paramedic": cls[collar & (Hh > 200) & (Hh < 250) & (Sa > 0.3)] = NYLON
    hn = ok & hands
    cls[hn] = GLOVE if name == "Paramedic" else SKIN
    if name != "Paramedic":
        cls[hn & ~skinc & (V < 0.5) & (ax < hand_x + 0.03 * s)] = cls[body].max() if False else (KNIT if name == "FamilyA" else FLEECE if name == "FamilyB" else WOOL)
        if name == "Lawyer": cls[hn & white & (ax < hand_x + 0.03 * s)] = COTTON
        if name == "FamilyA": cls[hn & (Hh > 22) & (Hh < 55) & (Sa < 0.3) & (ax < hand_x + 0.02 * s)] = KNIT
    ft = ok & feet
    cls[ft] = SHOE
    if name == "FamilyA": cls[ft & skinc & (z > 0.03 * s)] = SKIN       # instep above the flats
    cls[~ok] = 0
    cnt = {k: int((cls == k).sum()) for k in PROP}
    print("   classes:", {k: v for k, v in cnt.items() if v})

    # ---------- 2 de-light + flatten ----------
    img = base.copy()
    lum = np.maximum(base.max(-1), 1e-3)
    newlum = lum.copy()
    for k, (rg, rv, dl, fl, da, av) in PROP.items():
        m = cls == k
        if m.sum() < 200: continue
        low = np.maximum(mblur(lum, m, 14.0), 1e-3)
        med = float(np.median(lum[m]))
        tgt = med * (low / med) ** dl * (lum / low) ** 0.9
        newlum[m] = tgt[m]
        if fl > 0:
            for c in range(3):
                bl = mblur(img[..., c], m, 2.2)
                img[..., c][m] = (img[..., c] * (1 - fl) + bl * fl)[m]
    img *= (newlum / lum)[..., None]
    img = np.clip(img, 0, 1)

    # ---------- 3 palette ----------
    Hh2, S2, V2 = rgb2hsv(img)
    def adj(m, sm=1.0, vm=1.0, vcap=None, hue_to=None, hue_w=0.0):
        S2[m] = np.clip(S2[m] * sm, 0, 1); V2[m] = np.clip(V2[m] * vm, 0, 1)
        if vcap is not None: V2[m] = np.where(V2[m] > vcap, vcap + (V2[m] - vcap) * 0.3, V2[m])
        if hue_to is not None: Hh2[m] = Hh2[m] + (hue_to - Hh2[m]) * hue_w
    adj(cls == SKIN, 1.10, 0.90, hue_to=25.0, hue_w=0.55)      # warmer-yellow, less pink, a little darker
    adj(cls == KNIT, 0.82, 0.78)
    adj(cls == COTTON, 0.75, 0.84, vcap=0.74)
    adj(cls == DENIM, 0.78, 0.86)
    adj(cls == VEST, 0.90, 0.86)
    adj(cls == REFLECT, 0.8, 0.82, vcap=0.70)
    adj(cls == GLOVE, 0.78, 0.84)
    adj(cls == SILK, 0.85, 0.9)
    adj(cls == NYLON, 0.9, 0.95)
    adj(cls == SHOE, 0.8, 0.9, vcap=0.70)
    adj(cls == FLEECE, 0.8, 1.0)
    adj(cls == WOOL, 0.8, 0.95)
    img = hsv2rgb(Hh2, S2, V2)

    # ---------- 5 face: iris dark brown ----------
    if name != "Lawyer":
        eye = ok & (ax > 0.016 * s) & (ax < 0.052 * s) & (z > tz + 0.026 * s) & (z < tz + 0.056 * s) & (y < tip_y + 0.05 * s)
        h3, s3, v3 = rgb2hsv(img)
        skin3 = (h3 > 4) & (h3 < 42) & (s3 > 0.2) & (v3 > 0.4)
        iris = eye & ~skin3 & ~((s3 < 0.16) & (v3 > 0.55)) & (v3 > 0.12) & (v3 < 0.7)
        w = ndimage.gaussian_filter(iris.astype(np.float32), 1.0)[..., None] * 0.8
        tgt = np.array([0.15, 0.09, 0.06], np.float32) * (0.6 + 0.8 * v3[..., None])
        img = img * (1 - w) + tgt * w
        print("   iris texels:", int(iris.sum()))

    # ---------- 4 detail height from 3D position ----------
    idx = np.argwhere(ok); P = pm[idx[:, 0], idx[:, 1]].astype(np.float64); C = cls[idx[:, 0], idx[:, 1]]
    hgt = np.zeros(len(P), np.float32)
    fine = vnoise(P, 0.0035 * s, 1); mid = vnoise(P, 0.009 * s, 2); coarse = vnoise(P, 0.03 * s, 3)
    along = np.where(np.abs(P[:, 0]) > arm_x + 0.02 * s, P[:, 0], P[:, 2])          # along the sleeve on arms, vertical on body
    around = np.where(np.abs(P[:, 0]) > arm_x + 0.02 * s, np.arctan2(P[:, 2] - B["LeftArm"][2], P[:, 1]) * 0.05 * s,
                      np.arctan2(P[:, 1], P[:, 0]) * 0.15 * s)                        # arc length around limb / torso (approx)
    m = C == SKIN; hgt[m] = 0.7 * fine[m] + 0.3 * mid[m]
    m = C == HAIR
    hc = np.array([0.0, head[1] + 0.02 * s, 0.0])
    az = np.arctan2(P[:, 1] - hc[1], P[:, 0] - hc[0])
    hgt[m] = (np.sin(az * 95 + 2.5 * mid + 1.5 * coarse) * 0.7 + 0.3 * np.sin(az * 211 + 3.0 * mid))[m]
    m = C == KNIT; hgt[m] = (np.sin(2 * np.pi * around / (0.0065 * s)) * 0.75 + 0.25 * np.sin(2 * np.pi * along / (0.005 * s)) + 0.25 * fine)[m]
    m = C == FLEECE; hgt[m] = (0.6 * fine + 0.4 * mid)[m]
    m = C == COTTON; hgt[m] = (0.5 * fine + 0.3 * np.sin(2 * np.pi * along / (0.004 * s)))[m]
    m = C == DENIM; hgt[m] = (0.6 * np.sin(2 * np.pi * (along + around) / (0.0055 * s)) + 0.5 * fine)[m]
    m = C == WOOL; hgt[m] = (0.5 * fine + 0.35 * np.sin(2 * np.pi * (along - around) / (0.005 * s)))[m]
    m = (C == NYLON) | (C == VEST) | (C == STRAP)
    grid = np.maximum(np.cos(2 * np.pi * along / (0.008 * s)), np.cos(2 * np.pi * around / (0.008 * s)))
    hgt[m] = (0.45 * np.clip((grid - 0.8) * 5, 0, 1) + 0.45 * fine)[m]
    m = (C == SHOE) | (C == GLOVE) | (C == SILK) | (C == REFLECT); hgt[m] = (0.6 * mid + 0.4 * fine)[m]
    Hm = np.zeros((S, S), np.float32); Hm[idx[:, 0], idx[:, 1]] = hgt
    amp = np.zeros((S, S), np.float32); rvar = np.zeros((S, S), np.float32); avar = np.zeros((S, S), np.float32); rbase = np.full((S, S), 0.7, np.float32)
    for k, (rg, rv, dl, fl, da, av) in PROP.items():
        m = cls == k; amp[m] = da; rvar[m] = rv; avar[m] = av; rbase[m] = rg
    Hm = ndimage.gaussian_filter(Hm, 0.6)
    inner = ndimage.binary_erosion(ok, iterations=1)
    gx = ndimage.sobel(Hm, axis=1) / 8.0; gy = ndimage.sobel(Hm, axis=0) / 8.0
    gx[~inner] = 0; gy[~inner] = 0
    K = 0.55
    dnx = -gx * amp * K; dny = gy * amp * K                      # green up (OpenGL / Unity)
    # existing normal: soften noise a bit, sharpen folds (unsharp on mid frequencies) on cloth
    n0 = nrm0 * 2 - 1
    cloth = np.isin(cls, [KNIT, FLEECE, COTTON, DENIM, WOOL, NYLON, VEST, STRAP])
    for c in (0, 1):
        a = n0[..., c]
        blur_s = ndimage.gaussian_filter(a, 1.0); blur_l = ndimage.gaussian_filter(a, 5.0)
        sharp = blur_s + (blur_s - blur_l) * 0.6
        n0[..., c] = np.where(cloth, sharp, blur_s * 0.8)
    nx = n0[..., 0] + dnx; ny = n0[..., 1] + dny; nz = np.maximum(n0[..., 2], 0.2)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nrm = np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
    nrm[~ok] = nrm0[~ok]

    img = np.clip(img * (1 + Hm * avar)[..., None], 0, 1)
    rough = np.clip(rbase + (orm[..., 1] - 0.62) * 0.25 - Hm * rvar, 0.3, 0.95)
    # lips / eyes a little glossier than skin
    rough[cls == FACE] = 0.45
    rough = ndimage.gaussian_filter(rough, 0.7)

    # ---------- padding: spread texels outward so mips do not pick up stale colours ----------
    _, ind = ndimage.distance_transform_edt(~ok, return_indices=True)
    near = ndimage.binary_dilation(ok, iterations=10) & ~ok
    def pad(a):
        b = a.copy(); b[near] = a[ind[0][near], ind[1][near]]; return b
    img = pad(img); nrm = pad(nrm); rough = pad(rough)
    ao = np.clip(0.5 + orm[..., 0] * 0.5, 0, 1)
    mask = np.zeros((S, S, 4), np.float32); mask[..., 1] = ao; mask[..., 3] = 1 - rough
    sv = lambda a, p, mode=None: Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(p)
    sv(img, f"{OUT}/{name}_BaseColor.png"); sv(nrm, f"{OUT}/{name}_Normal.png"); sv(mask, f"{OUT}/{name}_Mask.png", "RGBA")
    sv(rough, f"{OUT}/_{name}_rough.png")
    pal = np.array([[0, 0, 0], [240, 180, 150], [255, 0, 255], [60, 40, 30], [200, 180, 120], [90, 90, 90], [230, 230, 255], [60, 90, 200], [120, 120, 130],
                    [30, 40, 110], [200, 255, 0], [200, 200, 200], [20, 20, 20], [0, 150, 255], [0, 0, 160], [255, 120, 0]], np.uint8)
    Image.fromarray(pal[cls]).save(f"{OUT}/_{name}_class.png")
