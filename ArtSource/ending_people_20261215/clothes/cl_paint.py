# 2026-12-15 clothes pass, step 3: repaint the clothes like a hand-made game texture.
#  per garment: one clean base colour (concept colour toned for the dim game light) + 3D procedural cloth weave,
#  shading only from the smoothed geometry (crease AO) and a weak low-pass of the old fold shading,
#  crisp borders (labels from cl_label2.py) with a contact darkening line, rib bands on knit hems / cuffs, stitch lines,
#  buttons, zipper. Normal map: flat + weave + rib + stitches + weak large folds (old lumps dropped).
#  KEEP (head) / SKIN texels are copied from tex_face unchanged.
# in : <n>_lab.npy, <n>_maps.npz, <n>_cl_co.npy, tex_pre/*   out: <outdir>/<n>_{BaseColor,Normal,Mask}.png, _<n>_rough.png
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage
from scipy.spatial import cKDTree
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.dirname(HERE))
from face_common import raster, vnormals
from cl_common import stretch_ok
from cl_label import KEEP, SKIN, SHOE, SOLE, HEIGHT
from cl_label2 import bdist
S = 2048
OUT = sys.argv[1] if len(sys.argv) > 1 and not sys.argv[1] in ("FamilyA", "FamilyB", "Lawyer", "Paramedic") else f"{HERE}/tex_out"
NAMES = [a for a in sys.argv[1:] if a in ("FamilyA", "FamilyB", "Lawyer", "Paramedic")] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
os.makedirs(OUT, exist_ok=True)

#        label: (sRGB colour, cloth type, roughness)
MAT = {
 "FamilyA": {10: ((0.58, 0.51, 0.41), "knit", 0.90), 11: ((0.60, 0.69, 0.80), "cotton", 0.74), 12: ((0.21, 0.21, 0.225), "wool", 0.80),
             SHOE: ((0.075, 0.07, 0.075), "leather", 0.42), SOLE: ((0.05, 0.045, 0.04), "rubber", 0.75)},
 "FamilyB": {10: ((0.24, 0.24, 0.25), "fleece", 0.92), 11: ((0.82, 0.82, 0.80), "cotton", 0.84), 12: ((0.24, 0.33, 0.46), "denim", 0.84),
             13: ((0.52, 0.52, 0.54), "metal", 0.40), SHOE: ((0.84, 0.84, 0.82), "leather", 0.55), SOLE: ((0.90, 0.89, 0.86), "rubber", 0.80)},
 "Lawyer": {10: ((0.23, 0.23, 0.245), "wool", 0.78), 11: ((0.86, 0.87, 0.88), "cotton", 0.70), 12: ((0.08, 0.11, 0.26), "silk", 0.45),
            13: ((0.22, 0.22, 0.235), "wool", 0.78), SHOE: ((0.05, 0.045, 0.045), "leather", 0.35), SOLE: ((0.04, 0.035, 0.03), "rubber", 0.70)},
 "Paramedic": {10: ((0.10, 0.13, 0.25), "twill", 0.76), 11: ((0.76, 0.88, 0.12), "vest", 0.62), 12: ((0.64, 0.65, 0.66), "reflect", 0.34),
               13: ((0.06, 0.06, 0.065), "twill", 0.70), 14: ((0.30, 0.55, 0.88), "rubber", 0.42), 15: ((0.10, 0.13, 0.25), "twill", 0.76),
               SHOE: ((0.07, 0.07, 0.07), "leather", 0.45), SOLE: ((0.05, 0.05, 0.05), "rubber", 0.80)},
}
#            weave amp (albedo), normal amp
TYPE = {"knit": (0.07, 1.4), "fleece": (0.035, 0.6), "cotton": (0.025, 0.5), "denim": (0.09, 1.0), "wool": (0.035, 0.6),
        "twill": (0.035, 0.7), "vest": (0.03, 0.6), "reflect": (0.03, 0.35), "silk": (0.05, 0.3), "leather": (0.03, 0.35),
        "rubber": (0.02, 0.3), "metal": (0.10, 0.8)}


def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def vnoise(p, cell, seed=0):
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


def srgb2lin(c): c = np.asarray(c, np.float32); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin2srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)
def load(p, mode="RGB"): return np.asarray(Image.open(p).convert(mode)).astype(np.float32) / 255
def mblur(a, m, sig):
    w = ndimage.gaussian_filter(m.astype(np.float32), sig)
    return ndimage.gaussian_filter(a * m, sig) / np.maximum(w, 1e-4)


def concavity(co, tri, ed):
    """per-vertex crease measure on the smoothed mesh: (smoothed neighbourhood centre - p) . n, at a ~3 cm scale"""
    vn = vnormals(co, tri)
    nv = len(co); deg = np.zeros(nv); np.add.at(deg, ed[:, 0], 1); np.add.at(deg, ed[:, 1], 1)
    c = co.astype(np.float64).copy()
    for i in range(6):
        acc = np.zeros_like(c); np.add.at(acc, ed[:, 0], c[ed[:, 1]]); np.add.at(acc, ed[:, 1], c[ed[:, 0]])
        c = 0.5 * c + 0.5 * acc / np.maximum(deg, 1)[:, None]
    return ((c - co) * vn).sum(1)


def run(n):
    s = HEIGHT[n] / 1.75
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    good = stretch_ok(d)
    co = np.load(f"{HERE}/{n}_cl_co.npy").astype(np.float64)
    lab = np.load(f"{HERE}/{n}_lab.npy"); mp = np.load(f"{HERE}/{n}_maps.npz")
    pos, nor, ok = mp["pos"].astype(np.float64), mp["nor"].astype(np.float32), mp["ok"]
    pre = load(f"{HERE}/tex_pre/{n}_BaseColor.png"); preN = load(f"{HERE}/tex_pre/{n}_Normal.png")
    preM = load(f"{HERE}/tex_pre/{n}_Mask.png", "RGBA"); preR = load(f"{HERE}/tex_pre/_{n}_rough.png", "L")
    M = MAT[n]
    cloth = ok & np.isin(lab, list(M.keys()))
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]; ax = np.abs(x)
    hips, neckz = B["Hips"], B["Neck"][2]
    # ---------- crease AO from the smoothed geometry ----------
    cv = concavity(co, d["tri"], d["edges"])
    P = d["uv"][good] * S; P[..., 1] = S - P[..., 1]
    cvm, _, _ = raster(P, cv[d["tri"][good]][..., None].astype(np.float32), S, S)
    cvm = cvm[..., 0]
    q = np.percentile(np.abs(cvm[cloth]), 97) + 1e-6
    ao = np.clip(1.0 - 0.30 * np.clip(cvm / q, 0, 1.3) + 0.04 * np.clip(-cvm / q, 0, 1), 0.62, 1.04)
    ao = ndimage.gaussian_filter(ao, 1.0)
    # ---------- limb frames for the weave direction ----------
    along = z.copy(); around = np.arctan2(y - hips[1], x - hips[0]) * 0.15 * s
    for side, sg in (("Left", 1), ("Right", -1)):
        a0, h0 = B[side + "Arm"], B[side + "Hand"]
        dv = (h0 - a0) / np.linalg.norm(h0 - a0)
        arm = (sg * x > abs(a0[0]) + 0.02 * s) & (z > hips[2] - 0.05 * s)
        r = pos - a0; t = r @ dv; pr = r - t[..., None] * dv
        e1 = np.cross(dv, [0, 0, 1.0]); e1 /= np.linalg.norm(e1); e2 = np.cross(dv, e1)
        along[arm] = t[arm]; around[arm] = (np.arctan2(pr @ e2, pr @ e1) * 0.045 * s)[arm]
        k0 = B[side + "UpLeg"]
        leg = (sg * x > 0.005) & (z < k0[2] - 0.06 * s)
        around[leg] = (np.arctan2(y - k0[1], x - k0[0]) * 0.07 * s)[leg]
    idx = np.argwhere(cloth); Pp = pos[idx[:, 0], idx[:, 1]]
    A_ = around[idx[:, 0], idx[:, 1]]; L_ = along[idx[:, 0], idx[:, 1]]
    fine = vnoise(Pp, 0.0025 * s, 1); mid = vnoise(Pp, 0.008 * s, 2); coarse = vnoise(Pp, 0.035 * s, 3)
    hgt = np.zeros(len(Pp), np.float32); alb = np.zeros(len(Pp), np.float32)
    labs = lab[idx[:, 0], idx[:, 1]]
    tau = 2 * np.pi
    for L, (col, typ, rg) in M.items():
        m = labs == L
        if not m.any(): continue
        if typ == "knit":      # jersey wales: vertical columns of V stitches
            wal = np.sin(tau * A_ / (0.0045 * s)); row = np.sin(tau * L_ / (0.0032 * s))
            h = 0.75 * np.abs(wal) ** 0.6 * np.sign(wal) + 0.25 * row * np.sign(wal) + 0.2 * fine
            a = 0.55 * h + 0.35 * coarse
        elif typ == "fleece": h = 0.5 * fine + 0.5 * mid; a = 0.4 * mid + 0.4 * coarse
        elif typ == "cotton": h = 0.5 * fine + 0.3 * np.sin(tau * L_ / (0.0022 * s)); a = 0.5 * coarse + 0.3 * fine
        elif typ == "denim":
            tw = np.sin(tau * (L_ + A_) / (0.0035 * s)); h = 0.7 * tw + 0.3 * fine
            a = 0.35 * tw + 0.45 * vnoise(Pp * np.array([1, 1, 0.25]), 0.01 * s, 5) + 0.3 * coarse   # vertical slub streaks
        elif typ in ("wool", "twill"):
            tw = np.sin(tau * (L_ - A_) / (0.0028 * s)); h = 0.55 * tw + 0.35 * fine; a = 0.25 * tw + 0.4 * coarse + 0.2 * fine
        elif typ == "vest":
            g = np.maximum(np.cos(tau * L_ / (0.003 * s)), np.cos(tau * A_ / (0.003 * s))); h = np.clip((g - 0.6) * 2.5, 0, 1) - 0.5; a = 0.3 * coarse + 0.2 * h
        elif typ == "reflect": h = 0.6 * fine + 0.2 * mid; a = 0.5 * fine + 0.3 * coarse
        elif typ == "silk":
            st = np.sin(tau * (L_ * 0.7 + A_ * 0.7) / (0.012 * s)); h = 0.3 * fine; a = 0.8 * np.clip(st * 3, -1, 1) * 0.5 + 0.2 * fine
        elif typ == "leather": h = 0.6 * mid + 0.4 * fine; a = 0.4 * mid + 0.3 * coarse
        elif typ == "metal":
            teeth = np.sin(tau * L_ / (0.003 * s)); h = teeth; a = 0.6 * teeth
        else: h = 0.5 * fine + 0.3 * mid; a = 0.3 * coarse
        hgt[m] = (h * TYPE[typ][1])[m]; alb[m] = (a * TYPE[typ][0])[m]
    Hm = np.zeros((S, S), np.float32); Hm[idx[:, 0], idx[:, 1]] = hgt
    Am = np.zeros((S, S), np.float32); Am[idx[:, 0], idx[:, 1]] = alb
    # ---------- base colour ----------
    col = np.zeros((S, S, 3), np.float32); rough = np.zeros((S, S), np.float32); metal = np.zeros((S, S), np.float32)
    lum_pre = pre @ np.array([0.2126, 0.7152, 0.0722], np.float32)
    shade = np.ones((S, S), np.float32)
    for L, (c, typ, rg) in M.items():
        m = cloth & (lab == L)
        if m.sum() < 20: continue
        col[m] = srgb2lin(c); rough[m] = rg
        if typ == "metal": metal[m] = 0.5
        # weak large-scale fold shading from the old texture (low-pass inside the garment only)
        lo = mblur(lum_pre, m, 7.0); med = np.median(lum_pre[m])
        shade[m] = np.clip(lo[m] / max(med, 1e-3), 0.72, 1.10) ** 0.30
    # ---------- borders: contact line + hems / cuffs / stitches ----------
    others = {L: [k for k in list(M.keys()) + [SKIN, KEEP] if k != L] for L in M}
    border = {}
    for L in M:
        if (cloth & (lab == L)).sum() < 50: continue
        border[L] = bdist(lab, pos, ok, L, others[L], maxd=0.08)
    contact = np.ones((S, S), np.float32)
    for L, dd in border.items():
        m = cloth & (lab == L)
        contact[m] = (1 - 0.30 * (1 - ss(0.0, 0.0045 * s, dd)))[m]
    def bd(L, Bset): return bdist(lab, pos, ok, L, Bset, maxd=0.09)
    armr = np.zeros(ok.shape, bool)
    for side, sg in (("Left", 1), ("Right", -1)):
        armr |= (sg * x > abs(B[side + "ForeArm"][0]) - 0.03 * s)
    lowr = z < hips[2] + {"FamilyA": 0.0, "FamilyB": 0.02, "Lawyer": 0.1, "Paramedic": 0.1}[n] * s
    def rib(m, dd, width, period=0.0035, depth=1.0):
        """knit rib band of 'width' from the border; returns mask"""
        band = m & (dd < width * s)
        r = np.sin(tau * around / (period * s))
        Hm[band] = (np.sign(r) * np.abs(r) ** 0.5 * 1.3 * depth)[band]
        Am[band] = (0.06 * np.sign(r))[band]
        shade[band] *= 0.95
        edge = m & (np.abs(dd - width * s) < 0.0012 * s)          # line where the band is sewn on
        Hm[edge] = -1.2; contact[edge] *= 0.80
        return band
    def stitch(m, dd, off, colmul=0.72, dash=0.004, colr=None):
        """dashed top-stitch line at distance 'off' from the border"""
        ln = m & (np.abs(dd - off * s) < 0.0008 * s)
        on = np.sin(tau * along / (dash * s)) > -0.3 if True else 1
        on = on | (np.abs(along - along) > 1)
        ln2 = ln & (np.sin(tau * (along + around) / (dash * s)) > -0.2)
        if colr is not None: col[ln2] = srgb2lin(colr)
        else: col[ln2] *= colmul
        Hm[ln] = 0.9 * (ln2[ln] * 1.0 - 0.3)
        return ln
    buttons = []          # (centre, radius, colour, normal facing)
    if n == "FamilyA":
        m = cloth & (lab == 10)
        rib(m & lowr, bd(10, [12]), 0.035); rib(m & armr, bd(10, [SKIN]), 0.045)
        dpl = bd(10, [11]); rib(m & (z > hips[2] - 0.1 * s), dpl, 0.022, depth=0.7)
        stitch(cloth & (lab == 12), bd(12, [SHOE, SKIN, SOLE]), 0.022)
        # cardigan buttons on the wearer's left front edge (+X), blouse buttons on the centre line
        front = nor[..., 1] < -0.4
        cand = m & front & (x > 0) & (np.abs(dpl - 0.011 * s) < 0.002 * s)
        zt = np.linspace(neckz - 0.20 * s, hips[2] - 0.04 * s, 5)
        for zz in zt:
            q_ = cand & (np.abs(z - zz) < 0.004 * s)
            if q_.sum() > 3: buttons.append((np.median(pos[q_], 0), 0.0075 * s, (0.42, 0.36, 0.28)))
        mb = cloth & (lab == 11) & front
        for zz in np.arange(neckz - 0.09 * s, hips[2] - 0.02 * s, -0.075 * s):
            q_ = mb & (np.abs(z - zz) < 0.003 * s)
            if q_.sum() > 10:
                xc = np.median(x[q_]); q2 = q_ & (np.abs(x - xc) < 0.004 * s)
                if q2.any(): buttons.append((np.median(pos[q2], 0), 0.0045 * s, (0.80, 0.82, 0.84)))
    elif n == "FamilyB":
        m = cloth & (lab == 10)
        rib(m & lowr, bd(10, [11, 12]), 0.055, period=0.004); rib(m & armr, bd(10, [SKIN]), 0.06, period=0.004)
        rib(cloth & (lab == 11), bd(11, [KEEP]), 0.010, period=0.0025, depth=0.6)
        stitch(cloth & (lab == 11), bd(11, [12]), 0.012)
        dj = bd(12, [SHOE, SOLE]); stitch(cloth & (lab == 12) & (z < 0.2 * s), dj, 0.012, colr=(0.60, 0.45, 0.25)); stitch(cloth & (lab == 12) & (z < 0.2 * s), dj, 0.016, colr=(0.60, 0.45, 0.25))
        dw = bd(12, [11, 10]); wb = cloth & (lab == 12) & (dw < 0.035 * s) & (z > hips[2] - 0.07 * s)
        stitch(wb, dw, 0.004, colr=(0.60, 0.45, 0.25)); stitch(cloth & (lab == 12) & (z > hips[2] - 0.07 * s), dw, 0.036, colr=(0.60, 0.45, 0.25))
        # zipper down the centre front of the hoodie
        front = nor[..., 1] < -0.3
        zx = hips[0]
        zl = m & front & (np.abs(x - zx) < 0.0042 * s) & (z < neckz - 0.02 * s)
        tape = m & front & (np.abs(x - zx) < 0.0075 * s) & ~zl & (z < neckz - 0.02 * s)
        lab_z = zl
        col[zl] = srgb2lin((0.50, 0.50, 0.52)); rough[zl] = 0.4; metal[zl] = 0.5
        Hm[zl] = np.sin(tau * z / (0.003 * s))[zl] * 1.2
        col[tape] = srgb2lin((0.13, 0.13, 0.14)); Hm[tape] = -0.4
    elif n == "Lawyer":
        m = cloth & (lab == 10)
        dl = bd(10, [11, 12]); stitch(m & (z > hips[2]), dl, 0.006, colmul=0.85, dash=0.006)
        stitch(m, bd(10, [13]), 0.008, colmul=0.85)
        stitch(cloth & (lab == 13), bd(13, [SHOE, SOLE]), 0.02, colmul=0.85)
        # trouser front crease: thin light line straight down the front of each leg
        for side, sg in (("Left", 1), ("Right", -1)):
            kx = B[side + "Leg"][0]; ky = B[side + "Leg"][1]
            mm = cloth & (lab == 13) & (sg * x > 0.01) & (nor[..., 1] < -0.6)
            if mm.any():
                xl = B[side + "UpLeg"][0] + (B[side + "Foot"][0] - B[side + "UpLeg"][0]) * ss(B[side + "UpLeg"][2], B[side + "Foot"][2], z)
                cr = mm & (np.abs(x - xl) < 0.0012 * s)
                col[cr] *= 1.12; Hm[cr] = 1.2
        # jacket buttons under the V of the shirt
        vt = ok & np.isin(lab, [11, 12]) & (nor[..., 1] < -0.3) & (ax < 0.10 * s) & (z > hips[2])
        if vt.any():
            zv = np.percentile(z[vt], 0.5); xv = np.median(x[vt & (z < zv + 0.01)])
            fr = m & (nor[..., 1] < -0.5)
            for zz in (zv - 0.035 * s, zv - 0.145 * s):
                q_ = fr & (np.abs(z - zz) < 0.004 * s) & (np.abs(x - xv) < 0.012 * s)
                if q_.sum() > 3:
                    i = np.argmin(np.where(q_, y, 9)); p_ = pos.reshape(-1, 3)[i]
                    buttons.append((p_, 0.009 * s, (0.06, 0.055, 0.055)))
    else:
        m = cloth & (lab == 10)
        dc = bd(10, [14]); rib(m & armr, dc, 0.035, period=0.006, depth=0.5)
        stitch(m, bd(10, [SHOE, SOLE]), 0.02)
        # reflective tape: sewn edges
        dr = bd(12, [11, 13]); stitch(cloth & (lab == 12), dr, 0.0025, colmul=0.75, dash=0.003)
        db = bd(13, [11, 12]); stitch(cloth & (lab == 13), db, 0.003, colmul=1.8, dash=0.003)
    # buttons: disc with a darker rim, two holes, domed normal
    bmask = np.zeros((S, S), bool)
    for c0, r0, bc in buttons:
        dd = np.linalg.norm(pos - c0, axis=-1)
        mm = cloth & (dd < r0)
        col[mm] = srgb2lin(bc) * (0.75 + 0.25 * ss(r0, 0.6 * r0, dd[mm]))[..., None]
        hole = mm & (dd > 0.15 * r0) & (dd < 0.45 * r0) & (np.abs(z - c0[2]) < 0.12 * r0)
        col[hole] *= 0.4
        Hm[mm] = (1 - (dd[mm] / r0) ** 2) * 2.0; rough[mm] = 0.35; bmask |= mm
        ring_ = cloth & (dd >= r0) & (dd < r0 * 1.25); contact[ring_] *= 0.8
    print(f"[paint] {n} buttons {len(buttons)}")
    # ---------- compose ----------
    base = col * (1 + Am)[..., None] * shade[..., None] * ao[..., None] * contact[..., None]
    out = lin2srgb(base)
    # ---------- normal ----------
    Hs = ndimage.gaussian_filter(Hm, 0.5)
    gx = ndimage.sobel(Hs, axis=1) / 8.0; gy = ndimage.sobel(Hs, axis=0) / 8.0
    inner = ndimage.binary_erosion(cloth, iterations=1); gx[~inner] = 0; gy[~inner] = 0
    K = 0.45
    n0 = preN * 2 - 1
    big = np.stack([mblur(n0[..., c], cloth, 4.0) for c in range(3)], -1)    # large folds only
    nx = big[..., 0] * 0.45 - gx * K; ny = big[..., 1] * 0.45 + gy * K; nz = np.ones_like(nx)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nrm = np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
    # ---------- roughness / mask ----------
    rgh = np.clip(rough + 0.04 * Hm * -1 + 0.03 * np.clip(Am * 10, -1, 1), 0.25, 0.97)
    # ---------- merge with the kept texels ----------
    fin = pre.copy(); finN = preN.copy(); finR = preR.copy(); finM = preM.copy()
    fin[cloth] = out[cloth]; finN[cloth] = nrm[cloth]; finR[cloth] = rgh[cloth]
    finM[cloth, 0] = metal[cloth]; finM[cloth, 1] = np.clip(0.55 + 0.45 * ao[cloth], 0, 1); finM[cloth, 2] = 0; finM[cloth, 3] = 1 - rgh[cloth]
    # padding: 8 px around the cloth islands (mip seams), everything else as before
    _, (iy, ix) = ndimage.distance_transform_edt(~cloth, return_indices=True)
    near = ndimage.binary_dilation(cloth, iterations=8) & ~ok
    for arr in (fin, finN, finM):
        arr[near] = arr[iy[near], ix[near]]
    finR[near] = finR[iy[near], ix[near]]
    sv = lambda a, p, mode=None: Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(p)
    sv(fin, f"{OUT}/{n}_BaseColor.png"); sv(finN, f"{OUT}/{n}_Normal.png"); sv(finM, f"{OUT}/{n}_Mask.png", "RGBA"); sv(finR, f"{OUT}/_{n}_rough.png")
    # check: head texels must be bit-identical
    keep = ok & (lab == KEEP)
    print(f"[paint] {n} cloth texels {int(cloth.sum())}  head texels changed: {int((np.abs(fin - pre).max(-1) > 1e-6)[keep].sum())}")


for n in NAMES: run(n)
