# paints the new atlas areas (cloth swatch for the sleeve hems, goreum band, dark lining) and cleans the old painted knot on the chest
# python bake_tex.py workdir srcdir outdir [CLEAN=1]
import sys, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, distance_transform_edt, binary_dilation
W, SRC, OUT = sys.argv[1:4]; OPT = dict(CLEAN=1.0)
for a in sys.argv[4:]:
    k, v = a.split("="); OPT[k] = float(v)
import json
GO = (1862, 1952, 284, 498); DK = (1962, 2042, 286, 506); PAD = 6
R = json.load(open(W + "/rebuild.json")); SWS = []
for side, d in R["swatch"].items():
    uv = np.load(W + "/swatch_%s.npy" % side); bad = np.isnan(uv[:, :, 0])
    if bad.any():
        idx = distance_transform_edt(bad, return_distances=False, return_indices=True); uv = uv[idx[0], idx[1]]
    SWS.append((d["rect"], uv))
def sample(a, uvm):
    H, Wd = a.shape[:2]; x = uvm[..., 0] * Wd - 0.5; y = (1 - uvm[..., 1]) * H - 0.5
    x0 = np.floor(x).astype(int); y0 = np.floor(y).astype(int); fx = (x - x0)[..., None]; fy = (y - y0)[..., None]
    g = lambda yy, xx: a[np.clip(yy, 0, H - 1), np.clip(xx, 0, Wd - 1)].astype(np.float32)
    return (g(y0, x0) * (1 - fx) + g(y0, x0 + 1) * fx) * (1 - fy) + (g(y0 + 1, x0) * (1 - fx) + g(y0 + 1, x0 + 1) * fx) * fy
rng = np.random.default_rng(7); rep = {}
for name in ("ghost7_base_color", "ghost7_orm", "ghost7_HDRPMask", "ghost7_normal", "ghost7_emissive"):
    im = Image.open(f"{SRC}/{name}.png"); mode = im.mode; a = np.array(im).astype(np.float32)
    if a.ndim == 2: a = a[:, :, None]
    pad = PAD; C = a.shape[2]; sws = [(r, sample(a, uv)) for r, uv in SWS]; mean = sws[0][1].reshape(-1, C).mean(0); gx0, gx1, gy0, gy1 = GO; dx0, dx1, dy0, dy1 = DK
    def put_sw(ch=None):
        for (x0, x1, y0, y1), sw in sws: a[y0 - pad:y1 + pad, x0 - pad:x1 + pad, :(ch or C)] = sw[:, :, :(ch or C)]
    boxes = [(r[0] - pad, r[1] + pad, r[2] - pad, r[3] + pad) for r, _ in SWS] + [(gx0 - pad, gx1 + pad, gy0 - pad, gy1 + pad), (dx0, dx1, dy0, dy1)]
    gh, gw = gy1 - gy0 + 2 * pad, gx1 - gx0 + 2 * pad; u = (np.arange(gw) - pad + 0.5) / (gx1 - gx0); v = (np.arange(gh) - pad + 0.5) / (gy1 - gy0)
    if name == "ghost7_base_color":
        put_sw(3)
        # ---- clean the old painted knot/strip on the chest: dark texels inside chest faces -> local cloth colour
        if OPT["CLEAN"] > 0:
            try: tris = np.load(W + "/chest_tris.npy")
            except Exception: tris = np.zeros((0, 8))
            from PIL import ImageDraw
            mk = Image.new("L", (a.shape[1], a.shape[0]), 0); d = ImageDraw.Draw(mk); H = a.shape[0]
            for t in tris: d.polygon([(t[0] * H, (1 - t[1]) * H), (t[2] * H, (1 - t[3]) * H), (t[4] * H, (1 - t[5]) * H)], fill=255)
            m = np.asarray(mk) > 0; lum = a[:, :, :3] @ np.array([0.3, 0.5, 0.2], np.float32); cl = lum[m]; med = np.median(cl) if m.any() else 0
            hue_ok = (a[:, :, 2] > a[:, :, 0] * 1.15)            # bluish = cloth
            darkm = m & ((lum < med * OPT.get("DARK", 0.62)) | ~hue_ok); darkm = binary_dilation(darkm, iterations=2) & m
            good = m & ~binary_dilation(darkm, iterations=2)
            if good.any() and darkm.any():
                idx = distance_transform_edt(~good, return_distances=False, return_indices=True); fill = a[idx[0], idx[1], :3]
                fill = np.stack([gaussian_filter(fill[:, :, c], 3) for c in range(3)], 2)
                wgt = gaussian_filter(darkm.astype(np.float32), 1.2)[:, :, None]; a[:, :, :3] = a[:, :, :3] * (1 - wgt) + fill * wgt
            cloth = np.median(a[good][:, :3], axis=0) if good.any() else mean[:3]
        else: cloth = mean[:3]
        if OPT.get("SHCLEAN", 1) > 0:
            from PIL import ImageDraw
            tr2 = np.load(W + "/shoulder_tris.npy"); mk2 = Image.new("L", (a.shape[1], a.shape[0]), 0); d2 = ImageDraw.Draw(mk2); H2 = a.shape[0]
            for t in tr2: d2.polygon([(t[0] * H2, (1 - t[1]) * H2), (t[2] * H2, (1 - t[3]) * H2), (t[4] * H2, (1 - t[5]) * H2)], fill=255)
            m2 = np.asarray(mk2) > 0; lum2 = a[:, :, :3] @ np.array([0.3, 0.5, 0.2], np.float32); blue2 = a[:, :, 2] > a[:, :, 0] * 1.2
            base2 = gaussian_filter(np.where(m2 & blue2, lum2, 0), 14) / np.maximum(gaussian_filter((m2 & blue2).astype(np.float32), 14), 1e-3)     # local cloth brightness
            dk2 = m2 & blue2 & (lum2 < base2 * OPT.get("SHDARK", 0.72)); dk2 = binary_dilation(dk2, iterations=1) & m2; good2 = m2 & blue2 & ~binary_dilation(dk2, iterations=2)
            if dk2.any() and good2.any():
                idx2 = distance_transform_edt(~good2, return_distances=False, return_indices=True); fill2 = a[idx2[0], idx2[1], :3]; fill2 = np.stack([gaussian_filter(fill2[:, :, c], 2) for c in range(3)], 2)
                w2 = gaussian_filter(dk2.astype(np.float32), 1.0)[:, :, None]; a[:, :, :3] = a[:, :, :3] * (1 - w2) + fill2 * w2
            rep["shoulder_clean"] = dict(px=int(m2.sum()), dark_px=int(dk2.sum()))
        # goreum: the same cloth as the robe, a touch deeper, fine weave and a stitched edge on both sides
        base = cloth * np.array([0.84, 0.86, 0.93]); n = gaussian_filter(rng.standard_normal((gh, gw)), (0.6, 5.0)); n /= np.abs(n).max(); n2 = gaussian_filter(rng.standard_normal((gh, gw)), 8.0); n2 /= np.abs(n2).max()
        g = base[None, None, :] * (1 + 0.02 * n[:, :, None] + 0.035 * n2[:, :, None])
        edge = np.exp(-((u - 0.07) / 0.014) ** 2) + np.exp(-((u - 0.93) / 0.014) ** 2); rim = np.clip(1 - np.minimum(u, 1 - u) / 0.03, 0, 1)
        g *= (1 - 0.16 * edge - 0.08 * rim)[None, :, None]; g *= (1 + 0.04 * np.cos((u - 0.5) * np.pi))[None, :, None]
        a[gy0 - pad:gy1 + pad, gx0 - pad:gx1 + pad, :3] = g
        a[dy0:dy1, dx0:dx1, :3] = np.array([7, 8, 11], np.float32)
        rep["cloth"] = np.round(cloth, 1).tolist(); rep["goreum_base"] = base.round(1).tolist()
        if OPT["CLEAN"] > 0:
            rep["clean"] = dict(chest_px=int(m.sum()), dark_px=int(darkm.sum()), cloth_lum_median=float(med))
            Image.fromarray((darkm * 255).astype(np.uint8)).save(W + "/clean_mask.png")
    elif name == "ghost7_normal":
        flat = np.array([128, 128, 255] + [255] * (C - 3), np.float32)[:C]
        for (ax0, ax1, ay0, ay1) in boxes: a[ay0:ay1, ax0:ax1, :] = flat
    elif name == "ghost7_emissive":
        for (ax0, ax1, ay0, ay1) in boxes: a[ay0:ay1, ax0:ax1, :3] = 0
    else:
        put_sw()
        for (ax0, ax1, ay0, ay1) in boxes[-2:]: a[ay0:ay1, ax0:ax1, :] = mean
        rep[name + "_cloth_mean"] = mean.round(1).tolist()
    Image.fromarray(a.clip(0, 255).astype(np.uint8).squeeze(), mode).save(f"{OUT}/{name}.png"); rep[name] = [list(a.shape), mode]
print("##TEX", rep)
