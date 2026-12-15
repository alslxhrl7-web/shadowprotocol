# 2026-12-15 clothes pass, step 1: garment label per texel.
#  initial labels = old class map (tex_style) + colour rules, then 3D voxel majority vote (clean, smooth borders across UV seams),
#  then straight-line rules (vest bands, hems). Head / skin texels are marked KEEP / SKIN and never repainted.
# out: <n>_lab.npy (uint8, 2048x2048), _lab_<n>.png (colour coded for checking)
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage
HERE = os.path.dirname(os.path.abspath(__file__))
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}
S = 2048
# old classes (tex_style.py)
O_SKIN, O_FACE, O_HAIR, O_KNIT, O_FLEECE, O_COTTON, O_DENIM, O_WOOL, O_NYLON, O_VEST, O_REFLECT, O_SHOE, O_GLOVE, O_SILK, O_STRAP = range(1, 16)
# new labels
KEEP, SKIN, SHOE, SOLE = 1, 2, 3, 4
G = {  # per character garments: id -> (name, check colour)
 "FamilyA": {10: ("cardigan", (205, 185, 150)), 11: ("blouse", (150, 190, 235)), 12: ("pants", (70, 70, 80))},
 "FamilyB": {10: ("hoodie", (90, 90, 95)), 11: ("tshirt", (240, 240, 240)), 12: ("jeans", (60, 90, 150)), 13: ("zipper", (255, 200, 0))},
 "Lawyer": {10: ("jacket", (85, 85, 95)), 11: ("shirt", (240, 240, 240)), 12: ("tie", (30, 40, 120)), 13: ("pants", (60, 60, 70))},
 "Paramedic": {10: ("uniform", (30, 40, 90)), 11: ("vest", (200, 240, 0)), 12: ("reflect", (190, 190, 190)), 13: ("vblack", (15, 15, 15)),
               14: ("glove", (80, 140, 230)), 15: ("pants", (40, 50, 100))},
}
BASEPAL = {0: (255, 0, 255), KEEP: (255, 120, 120), SKIN: (240, 180, 150), SHOE: (30, 30, 30), SOLE: (120, 60, 20)}

def hsv(img):
    r, g, b = img[..., 0], img[..., 1], img[..., 2]
    mx = img.max(-1); mn = img.min(-1); d = mx - mn
    h = np.zeros_like(mx); m = d > 1e-6
    rc = (mx == r) & m; gc = (mx == g) & m & ~rc; bc = m & ~rc & ~gc
    h[rc] = ((g - b)[rc] / d[rc]) % 6; h[gc] = (b - r)[gc] / d[gc] + 2; h[bc] = (r - g)[bc] / d[bc] + 4
    return h * 60, np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0), mx

def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def vote_smooth(lab, pos, ok, free, labels, vox, sig):
    """3D majority vote: texels in 'free' take the label with the highest gaussian-weighted count around them (labels list only)"""
    P = pos[ok]; lo = P.min(0) - 3 * vox
    idx3 = np.floor((pos - lo) / vox).astype(np.int64)
    dims = idx3[ok].max(0) + 4
    flat = (idx3[..., 0] * dims[1] + idx3[..., 1]) * dims[2] + idx3[..., 2]
    best = np.full(lab.shape, -1.0, np.float32); out = lab.copy()
    src = ok & np.isin(lab, labels)
    for L in labels:
        m = src & (lab == L)
        if not m.any(): continue
        cnt = np.bincount(flat[m], minlength=int(np.prod(dims))).astype(np.float32).reshape(dims)
        cnt = ndimage.gaussian_filter(cnt, sig)
        sc = np.zeros(lab.shape, np.float32); sc[ok] = cnt.ravel()[flat[ok]]
        u = free & (sc > best); out[u] = L; best[u] = sc[u]
    return out

def run(n):
    s = HEIGHT[n] / 1.75
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    mp = np.load(f"{HERE}/{n}_maps.npz"); pos, nor, ok = mp["pos"], mp["nor"].astype(np.float32), mp["ok"]
    old = np.load(f"{HERE}/{n}_oldcls.npy")
    base = np.asarray(Image.open(f"{HERE}/tex_pre/{n}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    Hh, Sa, V = hsv(base)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]; ax = np.abs(x)
    neckz, headz = B["Neck"][2], B["Head"][2]; hips = B["Hips"]
    hand_x = abs(B["LeftHand"][0]); arm_x = abs(B["LeftArm"][0]); ankz = B["LeftFoot"][2]
    radn = np.sqrt((x - B["Neck"][0]) ** 2 + (y - B["Neck"][1]) ** 2)
    lab = np.zeros((S, S), np.uint8)
    # ---- head / skin (kept as they are) ----
    headold = np.isin(old, [O_SKIN, O_FACE, O_HAIR])
    keep = ok & ((headold & (z > neckz - 0.035 * s)) | ((z > headz + 0.03 * s) & (radn < 0.10 * s)))
    if n == "FamilyA": keep |= ok & (old == O_HAIR) & (z > neckz - 0.12 * s)
    skin = ok & ~keep & (old == O_SKIN)
    # ---- garments: initial ----
    g = np.zeros((S, S), np.uint8)
    if n == "FamilyA":
        g[np.isin(old, [O_KNIT])] = 10; g[old == O_COTTON] = 11; g[old == O_WOOL] = 12
        g[(g == 0) & ok] = 10
        g[(g == 10) & (V < 0.36) & (z < hips[2])] = 12
        g[(z < hips[2] - 0.10 * s) & (ax < arm_x)] = 12
    elif n == "FamilyB":
        g[old == O_FLEECE] = 10; g[old == O_COTTON] = 11; g[old == O_DENIM] = 12
        g[(g == 0) & ok] = 10
        white = (Sa < 0.18) & (V > 0.55)
        g[white & (z > hips[2] - 0.12 * s) & (z < neckz + 0.05 * s) & (g == 10)] = 11
        g[(z < hips[2] - 0.12 * s) & (ax < arm_x)] = 12
    elif n == "Lawyer":
        g[old == O_WOOL] = 10; g[old == O_COTTON] = 11; g[old == O_SILK] = 12
        g[(g == 0) & ok] = 10
        g[(Hh > 200) & (Hh < 250) & (Sa > 0.25) & (ax < 0.06 * s) & (z > hips[2]) & (y < B["Spine2"][1] if "Spine2" in B else True)] = 12
    else:
        g[old == O_NYLON] = 10; g[old == O_VEST] = 11; g[old == O_REFLECT] = 12; g[old == O_STRAP] = 13; g[old == O_GLOVE] = 14
        g[(g == 0) & ok] = 10
        g[(g == 10) & (Hh > 50) & (Hh < 95) & (Sa > 0.35) & (V > 0.35)] = 11
    shoe = ok & ~keep & ((old == O_SHOE) | (z < ankz - 0.01 * s))
    lab[ok] = 0
    lab[ok & ~keep & ~skin] = g[ok & ~keep & ~skin]
    lab[shoe & (lab != SKIN)] = SHOE
    lab[skin] = SKIN
    lab[keep] = KEEP
    # ---- 3D vote: everything except KEEP ----
    free = ok & (lab != KEEP)
    labels = [SKIN, SHOE] + sorted(G[n])
    vox = 0.006 * s
    lab = vote_smooth(lab, pos, ok, free, labels, vox, 1.3)
    # second, finer pass to round the borders
    lab = vote_smooth(lab, pos, ok, free, labels, 0.004 * s, 1.0)
    # sole: bottom band of the shoe
    lab[(lab == SHOE) & (z < 0.022 * s)] = SOLE
    np.save(f"{HERE}/{n}_lab.npy", lab)
    pal = dict(BASEPAL); pal.update({k: v[1] for k, v in G[n].items()})
    img = np.zeros((S, S, 3), np.uint8)
    for k, c in pal.items(): img[lab == k] = c
    img[~ok] = 0
    # UV padding so the check render has no seams
    _, (iy, ix) = ndimage.distance_transform_edt(~ok, return_indices=True)
    img[~ok] = img[iy[~ok], ix[~ok]]
    os.makedirs(f"{HERE}/labview", exist_ok=True)
    Image.fromarray(img).save(f"{HERE}/labview/{n}_BaseColor.png")
    print(n, {int(k): int((lab == k).sum()) for k in np.unique(lab)})

if __name__ == "__main__":
    for n in (sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]): run(n)
