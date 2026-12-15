# 2026-12-15 clothes pass, step 1 (v2): garment labels with straight hems / cuffs and clean vest bands.
#  head kept by skin weight (Head group) + old head classes: the chin / mouth must never become cloth (tex_style lesson).
import sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
from cl_label import *
from scipy.spatial import cKDTree


def ring(lab, pos, sel, o, dvec, up_set, lo_set, tlo, thi, nb=40, sig=1.2, ok=None, report="", shift=0.0):
    """straight border between up_set (+t side) and lo_set (-t side) around axis o + t*d: one threshold per angle bin, smoothed"""
    dvec = np.asarray(dvec, np.float64); dvec /= np.linalg.norm(dvec)
    e1 = np.cross(dvec, [0.3, 1.0, 0.1]); e1 /= np.linalg.norm(e1); e2 = np.cross(dvec, e1)
    r = pos - o; t = r @ dvec; ang = np.arctan2(r @ e2, r @ e1)
    allset = list(up_set) + list(lo_set)
    cand = sel & (t > tlo) & (t < thi) & np.isin(lab, allset)
    b = np.clip(((ang + np.pi) / (2 * np.pi) * nb).astype(int), 0, nb - 1)
    thr = np.full(nb, np.nan)
    isup = np.isin(lab, list(up_set))
    for k in range(nb):
        m = cand & (b == k)
        if m.sum() < 60: continue
        tt = t[m]; u = isup[m]; o_ = np.argsort(tt); tt = tt[o_]; u = u[o_]
        cu = np.concatenate([[0], np.cumsum(u)]); cl = np.concatenate([[0], np.cumsum(~u)])
        cost = cu + (cl[-1] - cl)            # up texels below the cut + lower texels above it
        i = int(np.argmin(cost)); thr[k] = tt[min(i, len(tt) - 1)]
    good = ~np.isnan(thr)
    if good.sum() < 3: print("   ring", report, "skipped"); return lab
    idx = np.arange(nb); thr = np.interp(idx, idx[good], thr[good], period=nb)
    thr = ndimage.median_filter(thr, size=3, mode="wrap"); thr = ndimage.gaussian_filter1d(thr, sig, mode="wrap")
    f = (ang + np.pi) / (2 * np.pi) * nb - 0.5; i0 = np.floor(f).astype(int); w = f - i0
    th = thr[i0 % nb] * (1 - w) + thr[(i0 + 1) % nb] * w - shift
    lab = lab.copy()
    wu = cand & isup & (t < th); wl = cand & ~isup & (t >= th)
    lab[wu] = 250; lab[wl] = 251
    lab = vote_smooth(lab, pos, ok, wu, list(lo_set), 0.006, 1.3)
    lab = vote_smooth(lab, pos, ok, wl, list(up_set), 0.006, 1.3)
    lab[lab == 250] = list(lo_set)[0]; lab[lab == 251] = list(up_set)[0]
    print(f"   ring {report}: thr {thr.min():.3f}..{thr.max():.3f}  moved {int(wu.sum())}+{int(wl.sum())}")
    return lab


def bdist(lab, pos, ok, A, Bset, maxd=0.05):
    """3D distance of every texel of label A to the border with labels Bset"""
    a = lab == A; b = np.isin(lab, Bset)
    nb_ = ndimage.binary_dilation(b, iterations=1) & a & ok
    pts = pos[nb_]
    out = np.full(lab.shape, 9.0, np.float32)
    if len(pts) < 10: return out
    if len(pts) > 200000: pts = pts[np.random.default_rng(0).choice(len(pts), 200000, replace=False)]
    tr = cKDTree(pts); q = ok & a
    dd, _ = tr.query(pos[q], distance_upper_bound=maxd); out[q] = np.minimum(dd, 9.0)
    return out


def line_straighten(lab, pos, ok, sel, xc, inner, outer, z0, z1, dz=0.008, sig=2.0, report="", shift=0.0):
    """front opening edges: per height bin and side, the |x - xc| cut between 'inner' (centre) and 'outer' labels,
    smoothed along z -> straight, clean edge lines"""
    x, z = pos[..., 0], pos[..., 2]
    lab = lab.copy()
    for sg in (1, -1):
        side = sel & ((x - xc) * sg > 0) & (z > z0) & (z < z1) & np.isin(lab, inner + outer)
        r = np.abs(x - xc)
        nb = int(np.ceil((z1 - z0) / dz)); b = np.clip(((z - z0) / dz).astype(int), 0, nb - 1)
        cut = np.full(nb, np.nan)
        isin_ = np.isin(lab, inner)
        for k in range(nb):
            m = side & (b == k)
            if m.sum() < 30 or isin_[m].mean() < 0.03 or isin_[m].mean() > 0.97: continue
            rr = r[m]; u = isin_[m]; o_ = np.argsort(rr); rr = rr[o_]; u = u[o_]
            # inner below the cut: cost = outer texels below + inner texels above
            co_ = np.concatenate([[0], np.cumsum(~u)]); ci = np.concatenate([[0], np.cumsum(u)])
            cost = co_ + (ci[-1] - ci)
            i = int(np.argmin(cost)); cut[k] = rr[min(i, len(rr) - 1)]
        g = ~np.isnan(cut)
        if g.sum() < 3: print("   line", report, sg, "skipped"); continue
        idx = np.arange(nb); k0, k1 = idx[g].min(), idx[g].max()
        cut = np.interp(idx, idx[g], cut[g])
        cut = ndimage.median_filter(cut, size=5, mode="nearest"); cut = ndimage.gaussian_filter1d(cut, sig, mode="nearest")
        f = np.clip((z - z0) / dz - 0.5, 0, nb - 1); i0 = np.floor(f).astype(int); w = f - i0
        th = cut[i0] * (1 - w) + cut[np.minimum(i0 + 1, nb - 1)] * w - shift
        act = side & (b >= k0) & (b <= k1)
        wi = act & ~isin_ & (r < th); wo = act & isin_ & (r >= th)
        lab[wi] = 250; lab[wo] = 251
        lab = vote_smooth(lab, pos, ok, wi, inner, 0.006, 1.3)
        lab = vote_smooth(lab, pos, ok, wo, outer, 0.006, 1.3)
        lab[lab == 250] = inner[0]; lab[lab == 251] = outer[0]
        print(f"   line {report} side {sg}: bins {int(g.sum())}/{nb} moved {int(wi.sum())}+{int(wo.sum())}")
    return lab


def lawyer_pants(lab, pos, ok, hips, s):
    """jacket hem from the geometry: going down, the radius steps in where the jacket ends (same colour as the trousers)"""
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
    r = np.sqrt((x - hips[0]) ** 2 + (y - hips[1]) ** 2); ang = np.arctan2(y - hips[1], x - hips[0])
    nb = 36; b = np.clip(((ang + np.pi) / (2 * np.pi) * nb).astype(int), 0, nb - 1)
    zs = np.arange(hips[2] - 0.26 * s, hips[2] + 0.02 * s, 0.006)
    thr = np.full(nb, np.nan)
    sel = ok & (np.abs(x) < 0.24 * s) & (lab == 10)
    for k in range(nb):
        m = sel & (b == k)
        if m.sum() < 200: continue
        zz = z[m]; rr = r[m]
        prof = []
        for a in zs:
            q = (zz >= a) & (zz < a + 0.006)
            prof.append(np.percentile(rr[q], 90) if q.sum() > 8 else np.nan)
        prof = np.array(prof)
        if np.isnan(prof).sum() > len(prof) / 2: continue
        idx = np.arange(len(prof)); g = ~np.isnan(prof); prof = np.interp(idx, idx[g], prof[g])
        jump = prof[2:] - prof[:-2]
        j = int(np.argmax(jump))
        if jump[j] > 0.006: thr[k] = zs[j + 1]
    g = ~np.isnan(thr); print("   lawyer hem bins found", int(g.sum()), np.round(thr[g], 3))
    idx = np.arange(nb); thr = np.interp(idx, idx[g], thr[g], period=nb)
    thr = ndimage.median_filter(thr, size=5, mode="wrap")
    lab = lab.copy(); lab[ok & (lab == 10) & (np.abs(x) < 0.24 * s) & (z < thr[b])] = 13
    return lab


def frac_fill(lab, pos, ok, sel, A, Bl, vox, sig, thr=0.5):
    """inside sel: texels of A or Bl become A where the 3D-smoothed share of A is above thr (fills holes / slits)"""
    P = pos[ok]; lo = P.min(0) - 3 * vox
    idx3 = np.floor((pos - lo) / vox).astype(np.int64); dims = idx3[ok].max(0) + 4
    flat = (idx3[..., 0] * dims[1] + idx3[..., 1]) * dims[2] + idx3[..., 2]
    cand = sel & ok & np.isin(lab, [A, Bl])
    ca = ndimage.gaussian_filter(np.bincount(flat[cand & (lab == A)], minlength=int(np.prod(dims))).astype(np.float32).reshape(dims), sig)
    cb = ndimage.gaussian_filter(np.bincount(flat[cand & (lab == Bl)], minlength=int(np.prod(dims))).astype(np.float32).reshape(dims), sig)
    fa = ca.ravel()[flat[cand]] / np.maximum(ca.ravel()[flat[cand]] + cb.ravel()[flat[cand]], 1e-6)
    lab = lab.copy(); v = lab[cand]; v[fa > thr] = A; v[fa <= thr] = Bl; lab[cand] = v
    return lab


def vest_bands(lab, pos, ok, B, s):
    """clean hi-vis layout: two horizontal reflective bands all round, reflective shoulder straps front + back,
    black binding on every vest edge (armholes, neckline, hem, front opening)"""
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]; ax = np.abs(x)
    lab = frac_fill(lab, pos, ok, ok & (ax < 0.17 * s) & (z > 1.0 * s) & (z < 1.30 * s), 11, 10, 0.006 * s, 4.0, 0.30)
    lab = frac_fill(lab, pos, ok, ok & (ax < 0.17 * s) & (z > 1.0 * s) & (z < 1.44 * s), 11, 10, 0.006 * s, 2.5, 0.45)
    lab = frac_fill(lab, pos, ok, ok & (ax < 0.24 * s) & (z > 0.95 * s) & (z < 1.50 * s), 11, 10, 0.004 * s, 1.5, 0.5)
    # small islands of uniform inside the vest (pocket slits, AI specks) -> vest
    zone = ok & (ax < 0.20 * s) & (z > 1.0 * s) & (z < 1.44 * s)
    cc, nc = ndimage.label(zone & (lab == 10))
    if nc:
        sz = ndimage.sum(np.ones_like(cc), cc, index=np.arange(1, nc + 1))
        ring_ = ndimage.binary_dilation(cc > 0, iterations=2) & ~(cc > 0)
        lbl = ok & np.isin(lab, [10, 11, 12])
        li = np.argwhere(lbl); li = li[np.random.default_rng(2).choice(len(li), min(len(li), 300000), replace=False)]
        tr = cKDTree(pos[li[:, 0], li[:, 1]]); lv = np.isin(lab[li[:, 0], li[:, 1]], [11, 12])
        nfill = 0
        for i in np.nonzero(sz < 8000)[0]:
            m = cc == (i + 1); pm_ = pos[m]
            if np.linalg.norm(pm_.max(0) - pm_.min(0)) > 0.06 * s: continue
            q = tr.query_ball_point(pm_.mean(0), 0.025 * s)
            q = [j for j in q if cc[li[j, 0], li[j, 1]] != i + 1]
            if len(q) > 20 and lv[q].mean() > 0.55: lab[m] = 11; nfill += 1
        print("   vest islands filled", nfill, "of", int((sz < 8000).sum()))
    lab = frac_fill(lab, pos, ok, ok & (ax < 0.24 * s) & (z > 0.95 * s) & (z < 1.50 * s), 11, 10, 0.006 * s, 3.5, 0.5)
    # front V neckline as straight lines
    nor_y = np.load(f"{HERE}/Paramedic_maps.npz")["nor"][..., 1].astype(np.float32)
    front = (nor_y < 0.1) & (y < B["Neck"][1] - 0.03 * s)
    vz = 0.018 * s + np.clip((z - 1.27 * s) / (0.19 * s), 0, 1) * 0.057 * s
    cv_ = ok & np.isin(lab, [10, 11]) & front & (ax < 0.15 * s) & (z > 1.27 * s) & (z < 1.43 * s)
    lab[cv_ & (ax > vz)] = 11; lab[cv_ & (ax <= vz)] = 10
    vest = ok & (lab == 11)
    old = np.load(f"{HERE}/Paramedic_oldcls.npy")
    up = vest & (old == O_REFLECT) & (z > 1.39 * s)
    xc = float(np.median(ax[up])) if up.sum() > 100 else 0.10 * s
    print(f"   vest strap centre |x| {xc:.3f}")
    band = ((z > 1.075 * s) & (z < 1.125 * s)) | ((z > 1.215 * s) & (z < 1.265 * s))
    strap = (np.abs(ax - xc) < 0.024 * s) & (z > 1.265 * s)
    lab[vest & (band | strap)] = 12
    # holes: uniform texels where the vest dominates a 3 cm neighbourhood -> vest (binding only on the real outline)
    vox = 0.006 * s; P = pos[ok]; lo = P.min(0) - 3 * vox
    idx3 = np.floor((pos - lo) / vox).astype(np.int64); dims = idx3[ok].max(0) + 4
    flat = (idx3[..., 0] * dims[1] + idx3[..., 1]) * dims[2] + idx3[..., 2]
    vv = ok & np.isin(lab, [11, 12, 13]); uu = ok & np.isin(lab, [10, SKIN, 14])
    cv = ndimage.gaussian_filter(np.bincount(flat[vv], minlength=int(np.prod(dims))).astype(np.float32).reshape(dims), 2.5)
    cu = ndimage.gaussian_filter(np.bincount(flat[uu], minlength=int(np.prod(dims))).astype(np.float32).reshape(dims), 2.5)
    fa = np.zeros(lab.shape, np.float32); fa[ok] = cv.ravel()[flat[ok]] / np.maximum(cv.ravel()[flat[ok]] + cu.ravel()[flat[ok]], 1e-6)
    hole = ok & (lab == 10) & (fa > 0.55) & (ax < 0.22 * s) & (z > 0.98 * s) & (z < 1.47 * s)
    lab[hole] = 11; print("   vest hole texels", int(hole.sum()))
    v2 = ok & np.isin(lab, [11, 12])
    tmp = lab.copy(); tmp[v2] = 11
    dist = bdist(tmp, pos, ok, 11, [10, SKIN, 14], maxd=0.03)
    outline = (fa < 0.80) | (z < 1.035 * s) | (z > 1.43 * s)
    lab[v2 & (dist < 0.009 * s) & outline] = 13
    lab[v2 & (ax < 0.006 * s) & (y < B["Spine1"][1])] = 13
    return lab


def run2(n):
    s = HEIGHT[n] / 1.75
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    mp = np.load(f"{HERE}/{n}_maps.npz"); pos, ok = mp["pos"].astype(np.float64), mp["ok"]
    hw = np.load(f"{HERE}/{n}_wmap.npz")["head"].astype(np.float32)
    old = np.load(f"{HERE}/{n}_oldcls.npy")
    base = np.asarray(Image.open(f"{HERE}/tex_pre/{n}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    Hh, Sa, V = hsv(base)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]; ax = np.abs(x)
    neck, hips = B["Neck"], B["Hips"]; neckz = neck[2]
    radn = np.sqrt((x - neck[0]) ** 2 + (y - neck[1]) ** 2)
    # ---------- head (kept as it is) ----------
    headold = np.isin(old, [O_SKIN, O_FACE, O_HAIR])
    keep = ok & (((hw > 0.5) & (y < neck[1] + 0.01 * s) & (z > neckz - 0.01 * s)) | (headold & (z > neckz - 0.035 * s))
                 | ((z > B["Head"][2] + 0.03 * s) & (radn < 0.10 * s)))
    if n == "FamilyA": keep |= ok & (old == O_HAIR) & (z > neckz - 0.12 * s)
    keep = ndimage.binary_closing(keep, iterations=2) & ok
    collar_fix = np.zeros_like(keep)
    if n in ("Paramedic", "Lawyer"):
        collar_fix = keep & (hw < 0.3) & (radn > 0.066 * s) & (z < neckz + 0.03 * s) & (z > neckz - 0.08 * s)
        keep &= ~collar_fix
        print("   collar smear texels released", int(collar_fix.sum()))
    skin = ok & ~keep & (old == O_SKIN) & ~collar_fix
    g = np.zeros(ok.shape, np.uint8)
    white = (Sa < 0.18) & (V > 0.55)
    if n == "FamilyA":
        g[old == O_KNIT] = 10; g[old == O_COTTON] = 11; g[old == O_WOOL] = 12; g[(g == 0) & ok] = 10
        g[(g == 10) & (V < 0.36) & (z < hips[2])] = 12
        g[(z < hips[2] - 0.10 * s) & (ax < 0.2 * s)] = 12
    elif n == "FamilyB":
        g[old == O_FLEECE] = 10; g[old == O_COTTON] = 11; g[old == O_DENIM] = 12; g[(g == 0) & ok] = 10
        g[white & (z > hips[2] - 0.12 * s) & (z < neckz + 0.05 * s) & (g == 10)] = 11
        g[(z < hips[2] - 0.12 * s) & (ax < 0.24 * s)] = 12
    elif n == "Lawyer":
        g[old == O_WOOL] = 10; g[old == O_COTTON] = 11; g[old == O_SILK] = 12; g[(g == 0) & ok] = 10
    else:
        g[old == O_NYLON] = 10; g[old == O_VEST] = 11; g[old == O_REFLECT] = 11; g[old == O_STRAP] = 11; g[old == O_GLOVE] = 14
        g[(g == 0) & ok] = 10
        g[(g == 10) & (Hh > 50) & (Hh < 95) & (Sa > 0.35) & (V > 0.35)] = 11
    shoe = ok & ~keep & (old == O_SHOE) & (z < B["LeftLeg"][2] * 0.5)
    lab = np.zeros(ok.shape, np.uint8)
    rest = ok & ~keep & ~skin
    lab[rest] = g[rest]; lab[shoe] = SHOE; lab[skin] = SKIN; lab[keep] = KEEP
    free = ok & (lab != KEEP)
    labels = [SKIN, SHOE] + [k for k in sorted(G[n]) if (g == k).any()]
    lab = vote_smooth(lab, pos, ok, free, labels, 0.006 * s, 1.3)
    lab = vote_smooth(lab, pos, ok, free, labels, 0.004 * s, 1.0)
    # ---------- straight borders ----------
    tor = ok & (ax < 0.24 * s)
    o_h = np.array([hips[0], hips[1], 0.0])
    state = {"lab": lab}

    def arms(up, lo, tlo, thi, tag):
        for side in ("Left", "Right"):
            fa, hd = B[side + "ForeArm"], B[side + "Hand"]
            dv = hd - fa; L = np.linalg.norm(dv); dv = dv / L
            r = pos - fa; t = r @ dv; perp = np.linalg.norm(r - t[..., None] * dv, axis=-1)
            sel = ok & (perp < 0.08 * s) & (t > 0) & (t < L + 0.12 * s)
            state["lab"] = ring(state["lab"], pos, sel, hd, dv, up, lo, tlo * s, thi * s, nb=24, sig=1.0, ok=ok, report=f"{tag} {side}")

    def legs(up, lo, tlo, thi, tag):
        for side in ("Left", "Right"):
            kn, ft = B[side + "Leg"], B[side + "Foot"]
            dv = ft - kn; dv = dv / np.linalg.norm(dv)
            sel = ok & (np.sign(x) == (1 if side == "Left" else -1)) & (z < kn[2])
            state["lab"] = ring(state["lab"], pos, sel, ft, dv, up, lo, tlo * s, thi * s, nb=24, sig=1.0, ok=ok, report=f"{tag} {side}")

    def torso(up, lo, zlo, zhi, tag, shift=0.0):
        state["lab"] = ring(state["lab"], pos, tor, o_h, (0, 0, 1), up, lo, zlo, zhi, ok=ok, report=tag, shift=shift)

    if n == "FamilyA":
        torso([10, 11], [12], hips[2] - 0.16 * s, hips[2] + 0.08 * s, "cardigan hem")
        arms([SKIN], [10], -0.07, 0.03, "cuff")
        legs([SHOE, SKIN], [12], -0.09, 0.04, "pant hem")
    elif n == "FamilyB":
        torso([10], [11, 12], 0.35 * s, hips[2] + 0.10 * s, "hoodie hem", shift=0.007 * s)
        torso([11], [12], hips[2] - 0.12 * s, hips[2] + 0.06 * s, "tshirt hem")
        arms([SKIN], [10], -0.07, 0.03, "cuff")
        legs([SHOE], [12], -0.09, 0.05, "jeans hem")
    elif n == "Lawyer":
        state["lab"] = lawyer_pants(state["lab"], pos, ok, hips, s)
        torso([10, 11, 12], [13], hips[2] - 0.22 * s, hips[2] + 0.02 * s, "jacket hem")
        arms([11, SKIN], [10], -0.08, 0.03, "jacket cuff")
        arms([SKIN], [11], -0.05, 0.04, "shirt cuff")
        legs([SHOE], [13], -0.09, 0.05, "trouser hem")
    else:
        torso([11], [10], 0.93 * s, 1.08 * s, "vest hem")
        arms([14], [10], -0.08, 0.04, "glove")
        legs([SHOE], [10], -0.10, 0.06, "boot")
    lab = state["lab"]
    chest = ok & (z > hips[2]) & (ax < 0.2 * s)
    if n == "Lawyer":
        lab = frac_fill(lab, pos, ok, chest, 11, 10, 0.004 * s, 3.0, 0.5)
        lab = frac_fill(lab, pos, ok, chest, 12, 11, 0.004 * s, 2.0, 0.5)
    if n == "FamilyB":
        lab = frac_fill(lab, pos, ok, chest & (z > neckz - 0.25 * s), 11, 10, 0.004 * s, 1.6, 0.5)
    if n == "FamilyA":
        lab = frac_fill(lab, pos, ok, ok & (z > hips[2] - 0.15 * s) & (ax < 0.2 * s), 11, 10, 0.004 * s, 3.5, 0.5)
        cuff = ok & (lab == SHOE) & (z > B["LeftFoot"][2] - 0.025 * s)
        lab[cuff] = 250
        lab = vote_smooth(lab, pos, ok, cuff, [12, SKIN], 0.006 * s, 1.3)
        print("   pant cuff texels relabelled", int(cuff.sum()))
    nor_y = np.load(f"{HERE}/{n}_maps.npz")["nor"][..., 1].astype(np.float32)
    frontm = ok & (nor_y < -0.15) & (y < hips[1] + 0.02 * s) & (ax < 0.17 * s)
    xc = float(hips[0])
    if n == "FamilyA":
        lab = line_straighten(lab, pos, ok, frontm, xc, [11], [10], hips[2] - 0.12 * s, neckz - 0.05 * s, report="cardigan front", shift=0.004 * s)
    elif n == "Lawyer":
        lab = line_straighten(lab, pos, ok, frontm, xc, [11, 12], [10], hips[2], neckz - 0.03 * s, report="lapels", shift=0.004 * s)
        lab = line_straighten(lab, pos, ok, frontm & (ax < 0.06 * s), xc, [12], [11], hips[2] + 0.12 * s, neckz - 0.05 * s, dz=0.006, report="tie")
    elif n == "FamilyB":
        lab = line_straighten(lab, pos, ok, frontm, xc, [11], [10], neckz - 0.25 * s, neckz - 0.02 * s, report="hoodie V")
    # specks: final light 3D vote (UV components are useless here: the atlas has many one-triangle islands)
    prot = [12, 13] if n == "Paramedic" else []
    free2 = ok & (lab != KEEP) & ~np.isin(lab, prot)
    lab = vote_smooth(lab, pos, ok, free2, [L for L in [SKIN, SHOE] + sorted(G[n]) if L not in prot], 0.004 * s, 1.0)
    if n == "Paramedic":
        lab[keep] = KEEP
        lab = vest_bands(lab, pos, ok, B, s)
    lab[(lab == SHOE) & (z < 0.022 * s)] = SOLE
    lab[keep] = KEEP
    return lab


def save_view(n, lab):
    ok = np.load(f"{HERE}/{n}_maps.npz")["ok"]
    pal = dict(BASEPAL); pal.update({k: v[1] for k, v in G[n].items()})
    if n == "Lawyer": pal[13] = (110, 60, 60)
    img = np.zeros(lab.shape + (3,), np.uint8)
    for k, c in pal.items(): img[lab == k] = c
    _, (iy, ix) = ndimage.distance_transform_edt(~ok, return_indices=True)
    img[~ok] = img[iy[~ok], ix[~ok]]
    os.makedirs(f"{HERE}/labview", exist_ok=True)
    Image.fromarray(img).save(f"{HERE}/labview/{n}_BaseColor.png")


if __name__ == "__main__":
    for n in (sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]):
        print(n)
        lab = run2(n)
        np.save(f"{HERE}/{n}_lab.npy", lab)
        save_view(n, lab)
        print(n, {int(k): int((lab == k).sum()) for k in np.unique(lab)})
