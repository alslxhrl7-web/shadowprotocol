# 2026-12-15 face pass: refine concept->mesh alignment on the face features.
# front ortho "render" of the mesh with the current base colour (uv raster + depth), then similarity search of the concept
# image (scale, tx, ty) maximising correlation of high-passed luminance inside the front-facing face area.
import sys, numpy as np
from PIL import Image
from scipy import ndimage
sys.path.insert(0, ".")
from face_common import *
OUTD = sys.argv[1]; TEX = sys.argv[2] if len(sys.argv) > 2 else "tex_merged"
names = sys.argv[3:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]

def hp(g, s1=1.0, s2=6.0):
    return ndimage.gaussian_filter(g, s1) - ndimage.gaussian_filter(g, s2)

for n in names:
    d = np.load(f"{n}_final_mesh.npz"); co, tri, uv = d["co"], d["tri"], d["uv"]
    img = np.asarray(Image.open(f"{PROJ}/ArtSource/varco_20261215/img/{IMG[n]}.png").convert("RGB")).astype(np.float32) / 255
    tex = np.asarray(Image.open(f"{TEX}/{n}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    T = list(np.load(f"{n}_faceT.npy"))
    Hd, Wd = img.shape[:2]
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    sel = np.nonzero(co[tri][:, :, 2].max(1) > B["Neck"][2] - 0.05)[0]
    col, ok, nrm, pos = front_render(co, tri, uv, T, Wd, Hd, tex, sel)
    s = HEIGHT[n] / 1.75
    face = ok & (-nrm[..., 1] > 0.55) & (pos[..., 2] > B["Neck"][2] + 0.06 * s) & (pos[..., 2] < B["Head"][2] + 0.13 * s)
    face = ndimage.binary_erosion(face, iterations=4)
    ys, xs = np.nonzero(face); y0, y1, x0, x1 = ys.min(), ys.max(), xs.min(), xs.max()
    L = lambda c: c @ np.array([0.299, 0.587, 0.114], np.float32)
    r = hp(L(col)); r = r[y0:y1 + 1, x0:x1 + 1]; fm = face[y0:y1 + 1, x0:x1 + 1]
    gi = hp(L(img))
    cy, cx = (y0 + y1) / 2, (x0 + x1) / 2
    yy, xx = np.mgrid[y0:y1 + 1, x0:x1 + 1].astype(np.float32)
    def score(sc, tx, ty):
        # sample concept at (cx + (x-cx)*sc + tx, ...)
        sx = cx + (xx - cx) * sc + tx; sy = cy + (yy - cy) * sc + ty
        g = ndimage.map_coordinates(gi, [sy, sx], order=1)
        a = r[fm]; b = g[fm]; a = a - a.mean(); b = b - b.mean()
        return (a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum() + 1e-9)
    best = (score(1, 0, 0), 1.0, 0.0, 0.0); print(f"[reg] {n} face box {x1-x0}x{y1-y0}px start ncc {best[0]:.3f}")
    for rng, st in [(0.12, 0.02), (0.03, 0.006)]:
        for sc in np.arange(best[1] - rng, best[1] + rng + 1e-9, st):
            pass
        b0 = best
        for sc in np.arange(b0[1] - rng, b0[1] + rng + 1e-9, st):
            for tx in np.arange(b0[2] - (14 if st > 0.01 else 3), b0[2] + (14 if st > 0.01 else 3) + 1e-9, 2 if st > 0.01 else 0.5):
                for ty in np.arange(b0[3] - (14 if st > 0.01 else 3), b0[3] + (14 if st > 0.01 else 3) + 1e-9, 2 if st > 0.01 else 0.5):
                    v = score(sc, tx, ty)
                    if v > best[0]: best = (v, sc, tx, ty)
    print(f"[reg] {n} best ncc {best[0]:.3f} scale {best[1]:.3f} t ({best[2]:.1f},{best[3]:.1f})")
    sc, tx, ty = best[1:]
    # mesh->image map composed: image px = c + (P - c)*sc + t, P = project(T)
    k, ox, oy = T
    T2 = [k * sc, cx + (ox - cx) * sc + tx, cy + (oy - cy) * sc + ty]
    np.save(f"{n}_faceT2.npy", np.array(T2))
    # check sheet: render | concept warped onto render frame | 50% blend, face crop with margin
    m = 40; Y0, Y1, X0, X1 = max(y0 - m, 0), min(y1 + m, Hd), max(x0 - m, 0), min(x1 + m, Wd)
    yy2, xx2 = np.mgrid[Y0:Y1, X0:X1].astype(np.float32)
    warped = np.stack([ndimage.map_coordinates(img[..., c], [cy + (yy2 - cy) * sc + ty, cx + (xx2 - cx) * sc + tx], order=1) for c in range(3)], -1)
    rc = col[Y0:Y1, X0:X1]
    sheet = np.concatenate([rc, warped, rc * 0.5 + warped * 0.5], 1)
    Image.fromarray((np.clip(sheet, 0, 1) * 255).astype(np.uint8)).resize((sheet.shape[1] * 2, sheet.shape[0] * 2)).save(f"{OUTD}/reg_{n}.png")
