# Texture cleanup for the ending people (system Python: numpy, scipy, Pillow).
#  - position map: 3D position of every texel (rasterized from the UV layout of <name>_mesh.npz, T-pose, meters)
#  - region + colour based repairs of the base colour (smears of skin colour on clothes around the neck, skin streaks on
#    the top of the hair, grey blotch on the nose bridge), filled from the nearest good texels in 3D
#  - mask map for Unity HDRP/Lit: R metallic 0, G AO, B 0, A smoothness (VARCO metallic on skin/cloth removed)
# out: tex_out/<name>_BaseColor.png, _Normal.png, _Mask.png
import sys, os, colorsys
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree
from scipy import ndimage

WORK = os.path.dirname(os.path.abspath(__file__))
NAMES = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}
S = 2048


def posmap(co, tri, uv):
    pm = np.zeros((S, S, 3), np.float32); ok = np.zeros((S, S), bool)
    P = uv * S  # x = u*S, y = (1-v)*S
    P[..., 1] = S - P[..., 1]
    for t in range(len(tri)):
        a, b, c = P[t]
        x0 = max(int(np.floor(min(a[0], b[0], c[0]))) - 1, 0); x1 = min(int(np.ceil(max(a[0], b[0], c[0]))) + 1, S - 1)
        y0 = max(int(np.floor(min(a[1], b[1], c[1]))) - 1, 0); y1 = min(int(np.ceil(max(a[1], b[1], c[1]))) + 1, S - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(d) < 1e-9: continue
        w0 = ((b[1] - c[1]) * (xs - c[0]) + (c[0] - b[0]) * (ys - c[1])) / d
        w1 = ((c[1] - a[1]) * (xs - c[0]) + (a[0] - c[0]) * (ys - c[1])) / d
        w2 = 1 - w0 - w1
        e = -0.6 / max(np.sqrt(abs(d)), 1.0)  # small dilation so seams are covered
        m = (w0 >= e) & (w1 >= e) & (w2 >= e)
        if not m.any(): continue
        A, B, C = co[tri[t]]
        p = w0[..., None] * A + w1[..., None] * B + w2[..., None] * C
        sub = pm[y0:y1 + 1, x0:x1 + 1]; sub[m] = p[m]
        ok[y0:y1 + 1, x0:x1 + 1] |= m
    return pm, ok


def hsv(img):
    r, g, b = img[..., 0], img[..., 1], img[..., 2]
    mx = img.max(-1); mn = img.min(-1); d = mx - mn
    h = np.zeros_like(mx)
    m = d > 1e-6
    rc = (mx == r) & m; gc = (mx == g) & m & ~rc; bc = m & ~rc & ~gc
    h[rc] = ((g - b)[rc] / d[rc]) % 6; h[gc] = (b - r)[gc] / d[gc] + 2; h[bc] = (r - g)[bc] / d[bc] + 4
    return h * 60, np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0), mx


def fill(img, pm, bad, good, k=12, feather=2.0, label=""):
    """replace 'bad' texels by the average of the k nearest 'good' texels in 3D; feather the mask edge in UV space"""
    nb = int(bad.sum()); ng = int(good.sum())
    if nb == 0 or ng < 50:
        print(f"   {label}: bad {nb} good {ng} -> skipped"); return img
    gi = np.argwhere(good)
    if len(gi) > 400000: gi = gi[np.random.default_rng(1).choice(len(gi), 400000, replace=False)]
    tree = cKDTree(pm[gi[:, 0], gi[:, 1]])
    bi = np.argwhere(bad)
    dist, idx = tree.query(pm[bi[:, 0], bi[:, 1]], k=k)
    w = 1.0 / (dist + 0.004); w /= w.sum(1, keepdims=True)
    col = (img[gi[idx, 0], gi[idx, 1]] * w[..., None]).sum(1)
    rep = img.copy(); rep[bi[:, 0], bi[:, 1]] = col
    a = ndimage.gaussian_filter(bad.astype(np.float32), feather)
    a = np.clip(a * 2.0, 0, 1)[..., None]
    a[bad] = 1
    print(f"   {label}: repaired {nb} texels ({nb / (S * S) * 100:.2f}%)")
    # only blend inside texels we could compute; soft edge just dims the transition
    out = img * (1 - a) + rep * a
    return out


for name in NAMES:
    s = HEIGHT[name] / 1.75
    d = np.load(f"{WORK}/{name}_mesh.npz", allow_pickle=True)
    co, tri, uv = d["co"], d["tri"], d["uv"].copy()
    bones = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    print(name)
    pm, ok = posmap(co, tri, uv)
    base = np.asarray(Image.open(f"{WORK}/raw_tex/{name}/base_color.png").convert("RGB").resize((S, S))).astype(np.float32) / 255
    H, Sa, V = hsv(base)
    x, y, z = pm[..., 0], pm[..., 1], pm[..., 2]   # character faces -Y, left = +X, up = +Z
    neck, head = bones["Neck"], bones["Head"]
    skin = (H > 4) & (H < 40) & (Sa > 0.18) & (Sa < 0.68) & (V > 0.42)
    img = base.copy()
    ztop = co[:, 2].max()
    rad_neck = np.sqrt((x - neck[0]) ** 2 + (y - neck[1]) ** 2)

    if name in ("Paramedic", "FamilyB"):
        # skin-coloured smears on the collar / hood around the neck
        # front/side: only below the base of the neck (the chin and jaw sit above and in front of it); back: up to the hood
        back = y > neck[1] + 0.03 * s
        ztop_reg = np.where(back, head[2] + 0.02 * s, neck[2] + 0.012 * s)
        region = ok & (z > neck[2] - 0.14 * s) & (z < ztop_reg) & (rad_neck > 0.072 * s) & (np.abs(x) < 0.26 * s)
        if name == "FamilyB":
            region &= ~((np.abs(x) < 0.06 * s) & (y < neck[1]))   # bare throat above the T-shirt is real skin
        bad = region & skin
        bad = ndimage.binary_dilation(bad, iterations=2) & region
        good = region & ~ndimage.binary_dilation(bad, iterations=3) & ~skin
        if name == "FamilyB":
            good &= (V < 0.55)       # hood cloth (dark), not the white T-shirt
        img = fill(img, pm, bad, good, label="collar skin smear")
    if name == "FamilyB":
        # white smear on the inside of the hood beside the neck (T-shirt colour bled onto the hood)
        region = ok & (z > neck[2] - 0.03 * s) & (z < head[2] + 0.03 * s) & (rad_neck > 0.085 * s) & (np.abs(x) < 0.24 * s) & (y > neck[1] - 0.01 * s)
        bad = region & (V > 0.6) & (Sa < 0.2)
        bad = ndimage.binary_dilation(bad, iterations=2) & region
        good = region & (V < 0.45) & ~ndimage.binary_dilation(bad, iterations=3)
        img = fill(img, pm, bad, good, label="hood white smear")
    if name in ("Lawyer", "Paramedic", "FamilyB"):
        # skin streaks on the top of the hair (parting): top 5.5 cm of the head
        region = ok & (z > ztop - 0.055 * s)
        hair = region & (V < 0.22)
        bad = region & (V > 0.30) & (H < 45) & (Sa > 0.15)
        bad = ndimage.binary_dilation(bad, iterations=2) & region
        good = hair & ~ndimage.binary_dilation(bad, iterations=3)
        img = fill(img, pm, bad, good, label="hair parting streak")
    if name in ("FamilyB",):
        # grey blotch on the nose bridge: desaturated texels on the front of the nose between the eyes and the tip
        hm = ok & (z > head[2] + 0.02 * s) & (np.abs(x) < 0.05 * s)
        tip_y = y[hm].min()
        tipm = hm & (y < tip_y + 0.004)
        tz = float(np.median(z[tipm])); tx = float(np.median(x[tipm]))
        halfw = np.where(z > tz + 0.03 * s, 0.014 * s, 0.024 * s)   # narrower between the eyes
        region = ok & (np.abs(x - tx) < halfw) & (z > tz - 0.004 * s) & (z < tz + 0.058 * s) & (y < tip_y + 0.045 * s)
        face = ok & (np.abs(x - tx) < 0.06 * s) & (z > tz - 0.02 * s) & (z < tz + 0.07 * s) & (y < tip_y + 0.06 * s) & skin
        sat_ref = np.median(Sa[face]) if face.any() else 0.3
        vref = np.median(V[face])
        bad = region & ((Sa < sat_ref * 0.80) | (V < vref * 0.90))
        bad = ndimage.binary_dilation(bad, iterations=3) & region
        good = face & ~ndimage.binary_dilation(bad, iterations=4) & (Sa > sat_ref * 0.8) & (V > vref * 0.95)
        print(f"   nose tip z {tz:.3f} x {tx:.3f} sat_ref {sat_ref:.2f}")
        img = fill(img, pm, bad, good, k=24, feather=3.0, label="nose bridge blotch")

    os.makedirs(f"{WORK}/tex_out", exist_ok=True)
    Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)).save(f"{WORK}/tex_out/{name}_BaseColor.png")
    # debug: changed texels
    diff = (np.abs(img - base).max(-1) > 0.02)
    Image.fromarray((diff * 255).astype(np.uint8)).save(f"{WORK}/tex_out/_{name}_changed.png")

    # mask map
    orm = np.asarray(Image.open(f"{WORK}/raw_tex/{name}/orm.png").convert("RGB").resize((S, S))).astype(np.float32) / 255
    rough = orm[..., 1]
    H2, S2, V2 = hsv(img)
    skin2 = (H2 > 4) & (H2 < 40) & (S2 > 0.18) & (S2 < 0.68) & (V2 > 0.42)
    skin_soft = ndimage.gaussian_filter(skin2.astype(np.float32), 3)
    rough2 = np.clip(0.70 + (rough - 0.6) * 0.5, 0.58, 0.92)      # cloth: matte
    rough2 = rough2 * (1 - skin_soft) + np.clip(0.56 + (rough - 0.6) * 0.3, 0.5, 0.65) * skin_soft
    ao = np.clip(0.5 + orm[..., 0] * 0.5, 0, 1)
    mask = np.zeros((S, S, 4), np.float32)
    mask[..., 1] = ao; mask[..., 3] = 1 - rough2
    Image.fromarray((mask * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{WORK}/tex_out/{name}_Mask.png")
    rgh = Image.fromarray((rough2 * 255 + 0.5).astype(np.uint8)); rgh.save(f"{WORK}/tex_out/_{name}_rough.png")
    Image.open(f"{WORK}/raw_tex/{name}/normal.png").convert("RGB").save(f"{WORK}/tex_out/{name}_Normal.png")
