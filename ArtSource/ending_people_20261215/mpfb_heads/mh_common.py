# shared helpers for the MPFB head pass (image IO in numpy, colour space, UV rasteriser)
import bpy, math
import numpy as np


def srgb2lin(c):
    c = np.asarray(c, dtype=np.float32); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin2srgb(c):
    c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def load_px(path):
    im = bpy.data.images.load(path); im.colorspace_settings.name = "Non-Color"
    W, H = im.size; a = np.array(im.pixels[:], dtype=np.float32).reshape(H, W, 4)
    bpy.data.images.remove(im); return a


def save_px(a, path):
    H, W = a.shape[:2]
    im = bpy.data.images.new("o", W, H, alpha=True); im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.ascontiguousarray(a, dtype=np.float32).ravel())
    im.filepath_raw = path; im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)


def box(a, r):
    for ax in (0, 1):
        p = np.concatenate([np.repeat(np.take(a, [0], ax), r + 1, ax), a, np.repeat(np.take(a, [-1], ax), r, ax)], ax)
        c = np.cumsum(p, ax)
        a = (np.take(c, range(2 * r + 1, c.shape[ax]), ax) - np.take(c, range(0, c.shape[ax] - 2 * r - 1), ax)) / (2 * r + 1)
    return a


def raster(me, W, H, vals, eps=0.03):
    """Rasterise per-vertex values (N, C) over the mesh UVs into an (H, W, C) image; returns (img, coverage).
    Triangles whose vertices are all zero are skipped (coverage stays 0 there)."""
    me.calc_loop_triangles()
    uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    C = vals.shape[1]
    img = np.zeros((H, W, C), np.float32); cov = np.zeros((H, W), np.float32)
    for lt in me.loop_triangles:
        vv = vals[list(lt.vertices)]
        if not np.any(vv): continue
        p = uv[list(lt.loops)] * (W, H)
        x0, y0 = np.floor(p.min(0)).astype(int); x1, y1 = np.ceil(p.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0); x1, y1 = min(x1, W - 1), min(y1, H - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        a, b, c = p
        d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if abs(d) < 1e-9: continue
        l1 = ((xs - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (ys - a[1])) / d
        l2 = ((b[0] - a[0]) * (ys - a[1]) - (xs - a[0]) * (b[1] - a[1])) / d
        l0 = 1 - l1 - l2
        ins = (l0 >= -eps) & (l1 >= -eps) & (l2 >= -eps)
        if not ins.any(): continue
        val = l0[..., None] * vv[0] + l1[..., None] * vv[1] + l2[..., None] * vv[2]
        sub = img[y0:y1 + 1, x0:x1 + 1]; sub[ins] = val[ins]
        cov[y0:y1 + 1, x0:x1 + 1][ins] = 1
    return img, cov


def grow(img, cov, n=3):
    """dilate covered texels into uncovered neighbours (n steps) so mip levels do not bleed"""
    img = img.copy(); cov = cov.copy()
    for _ in range(n):
        acc = np.zeros_like(img); cnt = np.zeros_like(cov)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            acc += np.roll(np.roll(img * cov[..., None], dy, 0), dx, 1); cnt += np.roll(np.roll(cov, dy, 0), dx, 1)
        new = (cov == 0) & (cnt > 0)
        img[new] = acc[new] / cnt[new][:, None]; cov = np.maximum(cov, new.astype(np.float32))
    return img, cov
