# 2026-12-15 face pass helpers (system Python, numpy/scipy/Pillow): rasterizer, normals, concept-image alignment.
import numpy as np
from PIL import Image
from scipy import ndimage

W_ = __import__("os").path.dirname(__import__("os").path.abspath(__file__))
PROJ = W_.rsplit("/ArtSource", 1)[0] if "/ArtSource" in W_ else W_.rsplit("\\ArtSource", 1)[0]
IMG = {"FamilyA": "famA_0", "FamilyB": "famB_0", "Lawyer": "lawyer_0", "Paramedic": "medic_1"}
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}


def raster(P, A, Wd, Hd, depth=None, tris=None):
    """P (n,3,2) pixel coords (x right, y down), A (n,3,C) attributes. depth (n,3) -> keep smallest. returns img (H,W,C), ok"""
    C = A.shape[-1]
    out = np.zeros((Hd, Wd, C), np.float32); ok = np.zeros((Hd, Wd), bool)
    zb = np.full((Hd, Wd), np.inf, np.float32)
    idx = range(len(P)) if tris is None else tris
    for t in idx:
        a, b, c = P[t]
        x0 = max(int(np.floor(min(a[0], b[0], c[0]))) - 1, 0); x1 = min(int(np.ceil(max(a[0], b[0], c[0]))) + 1, Wd - 1)
        y0 = max(int(np.floor(min(a[1], b[1], c[1]))) - 1, 0); y1 = min(int(np.ceil(max(a[1], b[1], c[1]))) + 1, Hd - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(d) < 1e-9: continue
        w0 = ((b[1] - c[1]) * (xs - c[0]) + (c[0] - b[0]) * (ys - c[1])) / d
        w1 = ((c[1] - a[1]) * (xs - c[0]) + (a[0] - c[0]) * (ys - c[1])) / d
        w2 = 1 - w0 - w1
        e = -0.6 / max(np.sqrt(abs(d)), 1.0)
        m = (w0 >= e) & (w1 >= e) & (w2 >= e)
        if not m.any(): continue
        sub = out[y0:y1 + 1, x0:x1 + 1]
        if depth is not None:
            z = w0 * depth[t, 0] + w1 * depth[t, 1] + w2 * depth[t, 2]
            zs = zb[y0:y1 + 1, x0:x1 + 1]
            m = m & (z < zs)
            zs[m] = z[m]
        v = w0[..., None] * A[t, 0] + w1[..., None] * A[t, 1] + w2[..., None] * A[t, 2]
        sub[m] = v[m]
        ok[y0:y1 + 1, x0:x1 + 1] |= m
    return out, ok, zb


def vnormals(co, tri):
    fn = np.cross(co[tri[:, 1]] - co[tri[:, 0]], co[tri[:, 2]] - co[tri[:, 0]])
    vn = np.zeros_like(co)
    for k in range(3): np.add.at(vn, tri[:, k], fn)
    return vn / np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-9)


def uvmaps(co, tri, uv, S=2048):
    """position + normal per texel"""
    vn = vnormals(co, tri)
    P = uv * S; P[..., 1] = S - P[..., 1]
    A = np.concatenate([co[tri], vn[tri]], -1)
    m, ok, _ = raster(P, A, S, S)
    n = m[..., 3:]; n /= np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-9)
    return m[..., :3], n, ok


def img_mask(img):
    m = img.min(-1) < 0.90
    m = ndimage.binary_opening(m, iterations=2)
    m = ndimage.binary_fill_holes(m)
    lab, n = ndimage.label(m)
    if n > 1:
        sz = ndimage.sum(m, lab, range(1, n + 1)); m = lab == (1 + int(np.argmax(sz)))
    return m


def project(co, T):
    """mesh (x, z) -> image px. T = (k, cx, cy): u = x*k + cx, v = -z*k + cy"""
    k, cx, cy = T
    return np.stack([co[..., 0] * k + cx, -co[..., 2] * k + cy], -1)


def silhouette(co, tri, T, Wd, Hd, sel=None):
    P = project(co[tri], T)
    one = np.ones((len(tri), 3, 1), np.float32)
    _, ok, _ = raster(P, one, Wd, Hd, tris=sel)
    return ok


def align(co, tri, img, name, verbose=True):
    Hd, Wd = img.shape[:2]
    im = img_mask(img)
    rows = np.nonzero(im.any(1))[0]; top, bot = rows[0], rows[-1]
    h = HEIGHT[name]
    k = (bot - top) / h
    head_rows = slice(top, top + int(0.13 * h * k))
    cols = np.nonzero(im[head_rows].any(0))[0]; icx = (cols[0] + cols[-1]) / 2
    zt = co[:, 2].max(); hz = co[:, 2] > zt - 0.13 * h
    mcx = (co[hz, 0].min() + co[hz, 0].max()) / 2
    T = [k, icx - mcx * k, top + zt * k]
    # refine on the head crop (top .. shoulders) by IoU
    zcut = zt - 0.22 * h
    sel = np.nonzero(co[tri][:, :, 2].max(1) > zcut)[0]
    r0 = int(top - 10); r1 = int(top + 0.22 * h * k)
    best = None
    def iou(T):
        sm = silhouette(co, tri, T, Wd, Hd, sel)[r0:r1]
        a = im[r0:r1]
        return (sm & a).sum() / max((sm | a).sum(), 1)
    for it, step in enumerate([(0.03, 6, 6), (0.012, 2.5, 2.5), (0.005, 1, 1)]):
        cand = []
        for ds in (-1, 0, 1):
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    T2 = [T[0] * (1 + ds * step[0]), T[1] + dx * step[1], T[2] + dy * step[2]]
                    # keep scaling about the head top
                    cand.append((iou(T2), T2))
        sc, T = max(cand, key=lambda c: c[0])
        if verbose: print(f"  align {name} it{it} iou {sc:.4f} T {np.round(T, 2)}")
    return T, im


def front_render(co, tri, uv, T, Wd, Hd, tex, sel):
    vn = vnormals(co, tri)
    P = project(co[tri], T)
    A = np.concatenate([uv, vn[tri], co[tri]], -1)
    m, ok, _ = raster(P, A, Wd, Hd, depth=co[tri][..., 1], tris=sel)
    S = tex.shape[0]
    u = np.clip((m[..., 0] * S).astype(int), 0, S - 1); v = np.clip(((1 - m[..., 1]) * S).astype(int), 0, S - 1)
    col = tex[v, u]; col[~ok] = 1
    return col, ok, m[..., 2:5], m[..., 5:8]

