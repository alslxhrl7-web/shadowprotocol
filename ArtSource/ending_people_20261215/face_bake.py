# 2026-12-15 face pass, step A (texture): bake the concept image face onto the UV (front ortho projection, depth tested),
# soft blend into the surrounding skin, unify body skin tone with the face (warm, not waxy), hair strand normal + colour
# variation (line-integral-convolved noise along the hair flow), weaker high-frequency normal on clothes.
# in : tex_merged/*, tex_final/_<n>_class.png, <n>_final_mesh.npz, <n>_faceT2.npy, concept image
# out: tex_face/<n>_{BaseColor,Normal,Mask}.png, tex_face/_<n>_rough.png
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage
sys.path.insert(0, ".")
from face_common import *
SRC = "tex_merged"; OUT = "tex_face"; os.makedirs(OUT, exist_ok=True)
names = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
S = 2048
SKIN_RGB = (240, 180, 150); FACE_RGB = (255, 0, 255); HAIR_RGB = (60, 40, 30)

def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def load(p, mode="RGB"): return np.asarray(Image.open(p).convert(mode)).astype(np.float32) / 255.0
def mblur(img, m, s):
    """blur only inside mask m (normalised)"""
    m = m.astype(np.float32)
    if img.ndim == 3: num = np.stack([ndimage.gaussian_filter(img[..., c] * m, s) for c in range(img.shape[-1])], -1); den = ndimage.gaussian_filter(m, s)[..., None]
    else: num = ndimage.gaussian_filter(img * m, s); den = ndimage.gaussian_filter(m, s)
    return num / np.maximum(den, 1e-4)
LUM = np.array([0.2126, 0.7152, 0.0722], np.float32)

for n in names:
    d = np.load(f"{n}_sub_mesh.npz"); co, tri, uv = np.load(f"{n}_sculpt_co.npy"), d["tri"], d["uv"]   # face-subdivided + sculpted mesh
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    s = HEIGHT[n] / 1.75
    T = list(np.load(f"{n}_faceT2.npy"))
    img = load(f"{PROJ}/ArtSource/varco_20261215/img/{IMG[n]}.png"); Hd, Wd = img.shape[:2]
    imask = ndimage.binary_erosion(img_mask(img), iterations=3)
    base = load(f"{SRC}/{n}_BaseColor.png"); nrm = load(f"{SRC}/{n}_Normal.png"); mk = load(f"{SRC}/{n}_Mask.png", "RGBA")
    cls = np.asarray(Image.open(f"tex_final/_{n}_class.png").convert("RGB"))
    pos, nor, ok = uvmaps(co, tri, uv, S)

    # ---------- visibility from the front (image space depth buffer, head + upper chest only) ----------
    sel = np.nonzero(co[tri][:, :, 2].max(1) > B["Neck"][2] - 0.12 * s)[0]
    P = project(co[tri], T)
    _, okI, zb = raster(P, np.zeros((len(tri), 3, 1), np.float32), Wd, Hd, depth=co[tri][..., 1], tris=sel)
    pp = project(pos, T)
    px = np.clip(pp[..., 0], 0, Wd - 1.001); py = np.clip(pp[..., 1], 0, Hd - 1.001)
    zfront = ndimage.map_coordinates(np.where(okI, zb, 9), [py.ravel(), px.ravel()], order=0).reshape(S, S)
    vis = ok & (pos[..., 1] <= zfront + 0.006 * s)
    inimg = ndimage.map_coordinates(imask.astype(np.float32), [py.ravel(), px.ravel()], order=1).reshape(S, S) > 0.99
    facing = -nor[..., 1]
    neckz, headz = B["Neck"][2], B["Head"][2]
    rad = np.sqrt((pos[..., 0] - B["Neck"][0]) ** 2 + (pos[..., 1] - B["Neck"][1]) ** 2)
    hc = np.array([B["Head"][0], B["Head"][1], headz + 0.06 * s])
    dh = np.linalg.norm(pos - hc, axis=-1)
    region = ss(neckz - 0.06 * s, neckz - 0.02 * s, pos[..., 2]) * (1 - ss(0.17 * s, 0.21 * s, dh))
    vis = ok & (pos[..., 1] <= zfront + 0.010 * s)
    w = ss(0.20, 0.50, facing) * region * vis * inimg * ok
    # ---------- concept colour at each texel, light flattening ----------
    lum = img @ LUM
    face_px = imask & (np.arange(Hd)[:, None] < (-(neckz - 0.02 * s) * T[0] + T[2]))
    low = mblur(lum, face_px, 18)
    flat = np.where(face_px, np.clip((low.mean() if False else np.median(low[face_px])) / np.maximum(low, 1e-3), 0.6, 1.6), 1.0) ** 0.45
    imgf = np.clip(img * flat[..., None], 0, 1)
    blur = np.stack([ndimage.gaussian_filter(imgf[..., c], 1.2) for c in range(3)], -1)
    imgf = np.clip(imgf + 0.6 * (imgf - blur), 0, 1)                 # keep eyes / brows / lip line crisp after resampling
    cimg = np.stack([ndimage.map_coordinates(imgf[..., c], [py.ravel(), px.ravel()], order=1).reshape(S, S) for c in range(3)], -1)

    # ---------- skin masks ----------
    r_, g_, b_ = base[..., 0], base[..., 1], base[..., 2]
    mx = base.max(-1); mn = base.min(-1)
    skinlike = (r_ >= g_) & (g_ >= b_ * 0.9) & (mx > 0.30) & ((mx - mn) / np.maximum(mx, 1e-4) > 0.10) & ((r_ - b_) > 0.06)
    clsskin = np.all(cls == SKIN_RGB, -1) | np.all(cls == FACE_RGB, -1)
    headskin = (pos[..., 2] > neckz - 0.02 * s) & (rad < 0.13 * s) & skinlike
    skin = ok & (clsskin | headskin) & ~np.all(cls == HAIR_RGB, -1) | (ok & headskin)
    skin = ndimage.binary_opening(skin, iterations=1)
    # concept: skin pixels of the projected region (warm, not hair)
    cr, cg, cb = cimg[..., 0], cimg[..., 1], cimg[..., 2]
    cmx = cimg.max(-1); cmn = cimg.min(-1)
    cskin = (cr > cg) & (cg > cb * 0.95) & (cmx > 0.45) & ((cmx - cmn) / np.maximum(cmx, 1e-4) > 0.10)
    core = (w > 0.8) & cskin & skin
    # target skin tone: concept face skin, a bit muted for the dim game light (keeps warm yellow, removes studio white)
    tgt = np.median(cimg[core], 0)
    tg = tgt * np.array([1.0, 0.985, 0.95]); tl = tg @ LUM
    tg = tl + (tg - tl) * 1.05
    tg = tg * min(1.0, 0.54 / max(tl, 1e-3))          # cap luminance (supervisor skin is ~0.5-0.6 lum)
    k_face = tg / np.maximum(tgt, 1e-3)
    # body skin: gain to the same median
    bmed = np.median(base[skin & (w < 0.05)], 0) if (skin & (w < 0.05)).sum() > 500 else np.median(base[skin], 0)
    k_body = tg / np.maximum(bmed, 1e-3)
    print(f"[bake] {n} concept skin {np.round(tgt,3)} -> {np.round(tg,3)}  body skin {np.round(bmed,3)} gain {np.round(k_body,2)}  core texels {int(core.sum())}  w>0.5 {int((w>0.5).sum())}")
    sa = ndimage.gaussian_filter(skin.astype(np.float32), 1.5)[..., None]
    out = base * (1 - sa) + np.clip(base * k_body, 0, 1) * sa
    fc = np.clip(cimg * k_face, 0, 1)
    # nose underside faces down: the concept's nostril shadow would be smeared over it -> skin tone (slightly darker)
    from face_landmarks import landmarks
    E1, E2, Nl, Ml, Dl = landmarks(n)
    ncx = (E1[0] + E2[0]) / 2
    under = (np.abs(pos[..., 0] - ncx) < 0.42 * Dl) & (pos[..., 2] > Nl[1] - 0.10 * Dl) & (pos[..., 2] < Nl[1] + 0.22 * Dl)
    under = under * ss(-0.15, -0.45, nor[..., 2])
    under = ndimage.gaussian_filter(under.astype(np.float32), 1.5) * ok
    out = out * (1 - w[..., None]) + fc * w[..., None]
    # (texels under the nose are not seen from the front: w ~ 0 there, so set the final colour, not the projected one)
    out = out * (1 - 0.9 * under[..., None]) + (tg * 1.05)[None, None, :] * 0.9 * under[..., None]

    # ---------- normals: face flat-ish (projected colour carries the features), clothes softer ----------
    flatn = np.array([0.5, 0.5, 1.0], np.float32)
    hair = ok & np.all(cls == HAIR_RGB, -1) & ~skin & (pos[..., 2] > neckz)
    hairf = ndimage.gaussian_filter(hair.astype(np.float32), 1.0)
    nb = np.stack([ndimage.gaussian_filter(nrm[..., c], 2.0) for c in range(3)], -1)
    cloth = ok & ~skin & ~hair
    nn = nrm.copy()
    nn[cloth] = nrm[cloth] * 0.4 + nb[cloth] * 0.6
    from face_landmarks import region_w as _rw
    rr = _rw(n, pos[..., 0], pos[..., 2])
    newgeo = ok & (pos[..., 1] < B["Head"][1] - 0.025) & (rr < 1.0)
    fz = np.maximum(ndimage.gaussian_filter(newgeo.astype(np.float32), 2.0), w)
    nn = nn * (1 - 0.95 * fz[..., None]) + flatn * 0.95 * fz[..., None]
    sk = sa[..., 0] * (1 - w)
    nn = nn * (1 - 0.35 * sk[..., None]) + nb * 0.35 * sk[..., None]

    # ---------- dark garments: light specks / torn-looking light edges -> local masked median ----------
    lumo = out @ LUM
    medl = ndimage.median_filter(np.where(cloth, lumo, np.nan_to_num(lumo)), size=9)
    dark = cloth & (medl < 0.33)
    speck = dark & (lumo - medl > 0.14)
    speck = ndimage.binary_dilation(speck, iterations=1) & cloth
    medc = np.stack([ndimage.median_filter(out[..., c], size=9) for c in range(3)], -1)
    out[speck] = medc[speck]
    print(f"[bake] {n} garment specks fixed {int(speck.sum())}")
    # ---------- hair: strand flow field -> LIC noise -> height -> tangent normal ----------
    if hair.sum() > 1000:
        # 3D flow: from the crown outward and downward
        crown = np.array([B["Head"][0], B["Head"][1] + 0.01 * s, headz + 0.17 * s])
        dv = pos - crown; dv[..., 2] -= 0.05 * s * 0          # radial
        down = np.array([0, 0, -1.0])
        flow = dv / np.maximum(np.linalg.norm(dv, axis=-1, keepdims=True), 1e-6) * 0.6 + down * 0.4
        flow = flow - (flow * nor).sum(-1, keepdims=True) * nor
        flow /= np.maximum(np.linalg.norm(flow, axis=-1, keepdims=True), 1e-6)
        # per-triangle Jacobian dP/du, dP/dv
        P0 = co[tri]; U = uv
        e1 = P0[:, 1] - P0[:, 0]; e2 = P0[:, 2] - P0[:, 0]
        du1 = U[:, 1] - U[:, 0]; du2 = U[:, 2] - U[:, 0]
        det = du1[:, 0] * du2[:, 1] - du1[:, 1] * du2[:, 0]; det = np.where(np.abs(det) < 1e-12, 1e-12, det)
        dPu = (e1 * du2[:, 1:2] - e2 * du1[:, 1:2]) / det[:, None]
        dPv = (e2 * du1[:, 0:1] - e1 * du2[:, 0:1]) / det[:, None]
        PP = uv * S; PP[..., 1] = S - PP[..., 1]
        J, okj, _ = raster(PP, np.repeat(np.concatenate([dPu, dPv], -1)[:, None], 3, 1), S, S,
                           tris=np.nonzero(co[tri][:, :, 2].max(1) > neckz)[0])
        Ju, Jv = J[..., :3], J[..., 3:]
        # solve flow = a*Ju + b*Jv (least squares)
        a11 = (Ju * Ju).sum(-1); a12 = (Ju * Jv).sum(-1); a22 = (Jv * Jv).sum(-1)
        b1 = (Ju * flow).sum(-1); b2 = (Jv * flow).sum(-1)
        dd = a11 * a22 - a12 * a12; dd = np.where(np.abs(dd) < 1e-12, 1e-12, dd)
        fu = (a22 * b1 - a12 * b2) / dd; fv = (a11 * b2 - a12 * b1) / dd
        fx = fu; fy = -fv                                    # image columns / rows
        L = np.sqrt(fx * fx + fy * fy) + 1e-9; fx /= L; fy /= L
        fx[~hair] = 0; fy[~hair] = 0
        rng = np.random.default_rng(7)
        noise = ndimage.gaussian_filter(rng.random((S, S)).astype(np.float32), 0.7)
        yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
        acc = noise.copy(); cnt = 1.0
        for sgn in (1, -1):
            x, y = xx.copy(), yy.copy()
            for i in range(14):
                ix = np.clip(x.astype(int), 0, S - 1); iy = np.clip(y.astype(int), 0, S - 1)
                x = x + sgn * fx[iy, ix] * 1.2; y = y + sgn * fy[iy, ix] * 1.2
                acc += ndimage.map_coordinates(noise, [y, x], order=1, mode="nearest"); cnt += 1
        lic = acc / cnt; lic = (lic - lic[hair].mean()) / (lic[hair].std() + 1e-6)
        lic = np.clip(lic, -2.5, 2.5)
        hgt = ndimage.gaussian_filter(lic, 0.6)
        gx = ndimage.sobel(hgt, 1) / 8; gy = ndimage.sobel(hgt, 0) / 8
        st = 0.55
        hn = np.stack([-gx * st, gy * st, np.ones_like(gx)], -1)        # dh/dv = -dh/drow
        hn /= np.linalg.norm(hn, axis=-1, keepdims=True); hn = hn * 0.5 + 0.5
        # remove the clay lumps: hair base colour low-pass + strand variation, old hair normal mostly flattened
        hb = mblur(out, hair, 5.0)
        hcol = (out * 0.35 + hb * 0.65) * (1 + 0.16 * lic[..., None])
        hw = hairf[..., None] * (1 - w[..., None] * 0.6)   # projected front hair keeps more of the painting
        out = out * (1 - hw) + np.clip(hcol, 0, 1) * hw
        nh = nrm * 0.25 + flatn * 0.75
        nh = (nh * 2 - 1) + (hn * 2 - 1) * np.array([1, 1, 0]); nh /= np.linalg.norm(nh, axis=-1, keepdims=True); nh = nh * 0.5 + 0.5
        nn = nn * (1 - hairf[..., None]) + nh * hairf[..., None]
        # smoothness: hair a bit of sheen, varied along strands
        mk[..., 3] = mk[..., 3] * (1 - hairf) + np.clip(0.40 + 0.08 * lic, 0.25, 0.55) * hairf
    # skin smoothness: face slightly more matte than before but the eyes/lips get a little sheen from the concept darkness
    mk[..., 3] = mk[..., 3] * (1 - w) + 0.40 * w
    mk[..., 0] = mk[..., 0] * (1 - sa[..., 0])
    v = nn * 2 - 1; v /= np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6); nn = v * 0.5 + 0.5
    # UV padding: texels outside the islands take the nearest island texel (bilinear / mip sampling at seams)
    okc = ndimage.binary_erosion(ok, iterations=1)
    _, (iy, ix) = ndimage.distance_transform_edt(~okc, return_indices=True)
    far = ~okc
    out[far] = out[iy[far], ix[far]]; nn[far] = nn[iy[far], ix[far]]; mk[far] = mk[iy[far], ix[far]]
    Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)).save(f"{OUT}/{n}_BaseColor.png")
    Image.fromarray((np.clip(nn, 0, 1) * 255 + 0.5).astype(np.uint8)).save(f"{OUT}/{n}_Normal.png")
    Image.fromarray((np.clip(mk, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/{n}_Mask.png")
    Image.fromarray(((1 - mk[..., 3]) * 255 + 0.5).astype(np.uint8), "L").save(f"{OUT}/_{n}_rough.png")
    Image.fromarray((w * 255).astype(np.uint8)).save(f"{OUT}/_{n}_facew.png")
