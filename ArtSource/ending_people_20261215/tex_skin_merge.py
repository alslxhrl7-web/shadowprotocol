# 2026-12-15 tex_style.py result fix: the style pass broke faces (dark band on mouth/jaw, seam between FACE and SKIN classes).
# Keep tex_final for clothes / hair, but take skin + face texels from tex_out (pre-style), with a mild tone match
# (a little less pink, a little more yellow, slightly desaturated, de-glossed) and a soft blend at the class border.
# in : tex_out/<n>_{BaseColor,Normal}.png, tex_final/<n>_{BaseColor,Normal,Mask}.png, tex_final/_<n>_class.png
# out: tex_merged/<n>_{BaseColor,Normal,Mask}.png
# run: python -P tex_skin_merge.py
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage

W = os.path.dirname(os.path.abspath(__file__))
OUT = W + "/tex_merged"; os.makedirs(OUT, exist_ok=True)
NAMES = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
SKIN_RGB = (240, 180, 150); FACE_RGB = (255, 0, 255)

_src = open(W + "/tex_fix.py", encoding="utf-8").read().split("for name in NAMES:")[0]
_keep = NAMES
exec(_src.replace("NAMES = sys.argv[1:]", "NAMES = []"))   # posmap(), HEIGHT (same as tex_style.py)
NAMES = _keep

def load(p, mode="RGB"): return np.asarray(Image.open(p).convert(mode)).astype(np.float32) / 255.0

for n in NAMES:
    cls = np.asarray(Image.open(f"{W}/tex_final/_{n}_class.png").convert("RGB"))
    bo = load(f"{W}/tex_out/{n}_BaseColor.png"); bf = load(f"{W}/tex_final/{n}_BaseColor.png")
    skin = np.all(cls == SKIN_RGB, -1) | np.all(cls == FACE_RGB, -1)
    # tex_style put the lower face (mouth / jaw, outside its face box) into HAIR -> darkened band.
    # HAIR texels whose original colour is skin-like (warm, not dark) are skin.
    HAIR_RGB = (60, 40, 30)
    r, g, b = bo[..., 0], bo[..., 1], bo[..., 2]
    mx = bo.max(-1); mn = bo.min(-1)
    skinlike = (r >= g) & (g >= b * 0.9) & (mx > 0.38) & ((mx - mn) / np.maximum(mx, 1e-4) > 0.12) & ((r - b) > 0.08)
    # also clothing classes (lawyer: wool, paramedic: nylon got the jaw). Only classes that are mostly NOT skin-coloured
    # (so a beige cardigan stays knit): there the skin-coloured texels are misclassified skin.
    fixed = np.zeros(skinlike.shape, bool)
    keys, inv = np.unique(cls.reshape(-1, 3), axis=0, return_inverse=True)
    inv = inv.reshape(skinlike.shape)
    for k, c in enumerate(keys):
        if tuple(c) in ((0, 0, 0), SKIN_RGB, FACE_RGB): continue
        m = inv == k
        frac = (m & skinlike).sum() / max(m.sum(), 1)
        if frac < 0.2: fixed |= m & skinlike
    # root cause: tex_style's head test was z > Head bone + 3.5 cm, so mouth / jaw fell into the body (clothing) classes.
    # Use 3D position too: skin-coloured texels above the neck bone and near the neck axis are skin (catches beige knit case).
    d = np.load(f"{W}/{n}_mesh.npz", allow_pickle=True)
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    pm, ok = posmap(d["co"], d["tri"], d["uv"].copy())
    s = HEIGHT[n] / 1.75
    neck = B["Neck"]
    rad = np.sqrt((pm[..., 0] - neck[0]) ** 2 + (pm[..., 1] - neck[1]) ** 2)
    jaw = ok & (pm[..., 2] > neck[2] + 0.01 * s) & (rad < 0.13 * s) & skinlike
    fixed |= jaw
    fixed = ndimage.binary_opening(fixed, iterations=1)
    skin |= fixed
    skin = ndimage.binary_dilation(skin, iterations=3)                 # cover the class border texels
    a = ndimage.gaussian_filter(skin.astype(np.float32), 2.0)[..., None]
    # tone: less pink, a bit yellow, slightly desaturated (game skin is muted under dim light)
    t = bo.copy()
    t[..., 0] *= 0.97; t[..., 1] *= 1.0; t[..., 2] *= 0.92
    lum = (t * [0.2126, 0.7152, 0.0722]).sum(-1, keepdims=True)
    t = lum + (t - lum) * 0.88
    base = np.clip(bf * (1 - a) + t * a, 0, 1)

    no = load(f"{W}/tex_out/{n}_Normal.png"); nf = load(f"{W}/tex_final/{n}_Normal.png")
    nrm = nf * (1 - a) + no * a
    # renormalise tangent normal
    v = nrm * 2 - 1; v /= np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6); nrm = v * 0.5 + 0.5

    mk = load(f"{W}/tex_final/{n}_Mask.png", "RGBA")
    # HDRP mask: R metal, G AO, B detail, A smoothness. skin: smoothness 0.42 flat (no blotchy gloss)
    mk[..., 0] = mk[..., 0] * (1 - a[..., 0])
    mk[..., 3] = mk[..., 3] * (1 - a[..., 0]) + 0.42 * a[..., 0]

    Image.fromarray((base * 255 + 0.5).astype(np.uint8)).save(f"{OUT}/{n}_BaseColor.png")
    Image.fromarray((nrm * 255 + 0.5).astype(np.uint8)).save(f"{OUT}/{n}_Normal.png")
    Image.fromarray((mk * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/{n}_Mask.png")
    # roughness png for match_render (1 - smoothness)
    Image.fromarray(((1 - mk[..., 3]) * 255 + 0.5).astype(np.uint8), "L").save(f"{OUT}/_{n}_rough.png")
    print(n, "skin texels", int(skin.sum()), "hair->skin", int(fixed.sum()))
