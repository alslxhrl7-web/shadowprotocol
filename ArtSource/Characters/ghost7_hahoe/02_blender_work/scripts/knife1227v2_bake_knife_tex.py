# Procedural textures for the GHOST-7 dagger (system python: numpy, scipy, PIL). args: <out_dir>
import sys, numpy as np
from scipy.ndimage import gaussian_filter
from PIL import Image, ImageDraw
sys.path.insert(0, r"D:/Temp/claude/s/295217321348/scratchpad/kr10/v2")
import knife_design as D
OUT = sys.argv[1]; N = 1024; TAU = 2 * np.pi
rng = np.random.default_rng(1227)
base = np.zeros((N, N, 3)) + 0.2
metal = np.ones((N, N)); ao = np.ones((N, N)); smooth = np.zeros((N, N)) + 0.4
nrm = np.zeros((N, N, 3)); nrm[..., 2] = 1
emis = np.zeros((N, N))
def nz(shape, sig):
    g = gaussian_filter(rng.standard_normal(shape), sig, mode="wrap"); return g / (g.std() + 1e-9)
def sstep(e0, e1, x): t = np.clip((x - e0) / (e1 - e0 + 1e-12), 0, 1); return t * t * (3 - 2 * t)
def rect(u0, u1, v0, v1):
    c0, c1 = int(np.floor(u0 * N)), int(np.ceil(u1 * N)); r0, r1 = int(np.floor(v0 * N)), int(np.ceil(v1 * N))
    c0, r0 = max(c0, 0), max(r0, 0); c1, r1 = min(c1, N), min(r1, N)
    uu, vv = np.meshgrid((np.arange(c0, c1) + 0.5) / N, (np.arange(r0, r1) + 0.5) / N)
    return (slice(r0, r1), slice(c0, c1)), uu, vv
def put(sl, col, me, a, sm, H, texel_m, em=None, nstr=1.0):
    base[sl] = np.clip(col, 0, 1); metal[sl] = me; ao[sl] = np.clip(a, 0, 1); smooth[sl] = np.clip(sm, 0, 1)
    gy, gx = np.gradient(H); gx = gx / texel_m * nstr; gy = gy / texel_m * nstr
    n = np.stack([-gx, -gy, np.ones_like(gx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True); nrm[sl] = n
    if em is not None: emis[sl] = np.clip(em, 0, 1)
def scratches(shape, count, seed, maxlen=0.5, ang=0.12):
    im = Image.new("L", (shape[1], shape[0]), 0); d = ImageDraw.Draw(im); r = np.random.default_rng(seed)
    for _ in range(count):
        x = r.uniform(0, shape[1]); y = r.uniform(0, shape[0]); L = r.uniform(0.05, maxlen) * shape[1]; a = r.normal(0, ang)
        d.line([x, y, x + L * np.cos(a), y + L * np.sin(a)], fill=int(r.uniform(90, 255)), width=2)
    return gaussian_filter(np.asarray(im, float) / 255.0, 1.1)
STEEL_D = np.array([0.200, 0.210, 0.235]); STEEL_B0 = np.array([0.50, 0.51, 0.535]); STEEL_B1 = np.array([0.66, 0.67, 0.69]); STEEL_E = np.array([0.86, 0.87, 0.88])
BRASS = np.array([0.50, 0.35, 0.15]); BRASS_D = np.array([0.16, 0.11, 0.055])
IRON = np.array([0.085, 0.080, 0.078]); IRON_W = np.array([0.31, 0.30, 0.29])
CORD = np.array([0.020, 0.022, 0.032]); SKIN = np.array([0.052, 0.044, 0.037])

# ---------------- blade (two sides + spine)
TXB = 1.0 / (N * D.KU_BLADE)
def blade_island(vc, half, seed, spine=False):
    sl, uu, vv = rect(D.U0_BLADE - 0.012, 0.99, vc - half, vc + half)
    sh = uu.shape; s = D.S_BLADE0 + (uu - D.U0_BLADE) / D.KU_BLADE
    blotch = gaussian_filter(rng.standard_normal(sh), (5, 46)); blotch /= blotch.std(); blotch2 = gaussian_filter(rng.standard_normal(sh), (2.2, 16)); blotch2 /= blotch2.std(); streak = gaussian_filter(rng.standard_normal(sh), (0.7, 40)); streak /= streak.std()
    grind = gaussian_filter(rng.standard_normal(sh), (16, 0.75)); grind /= grind.std(); grind = np.clip(grind, -2, 2)   # v2: finer, even grind lines
    pits = np.clip((nz(sh, 1.0) - 2.7) / 1.2, 0, 1)
    scr = scratches(sh, 12, seed)
    pat = 0.72 + 0.28 * sstep(0.012, 0.05, s)                    # oil-dark patina near the guard
    flat_c = STEEL_D[None, None] * (1 + 0.10 * blotch + 0.06 * streak + 0.05 * blotch2)[..., None] * (1 - 0.35 * pits)[..., None]
    flat_s = 0.45 + 0.06 * blotch2 + 0.04 * streak - 0.25 * pits
    Hflat = 1.1e-5 * streak - 3.0e-5 * pits
    if spine:
        col = flat_c * pat[..., None]; sm = flat_s; H = Hflat; em = np.zeros(sh)
    else:
        w = D.WMID + (vv - vc) / D.KU_BLADE; pr = D.blade_profile(s)
        fb = np.clip((w - pr["w_rg"]) / np.maximum(pr["w_ed"] - pr["m"] - pr["w_rg"], 1e-5), 0, 1)
        aa = TXB * 1.2
        kb = sstep(-aa, aa, w - pr["w_rg"]); km = sstep(-aa, aa, w - (pr["w_ed"] - pr["m"]))
        haze = np.exp(-(np.clip(w - pr["w_rg"], 0, 1) / 0.0012) ** 2) * (0.8 + 0.2 * np.sin(s * 900 + 3 * blotch))   # frosted line under the ridge
        bev_c = (STEEL_B0[None, None] + (STEEL_B1 - STEEL_B0)[None, None] * fb[..., None]) * (1 + 0.014 * grind + 0.02 * blotch2)[..., None]
        bev_c = bev_c * (1 + 0.10 * haze)[..., None]
        bev_s = 0.66 + 0.05 * fb + 0.010 * grind - 0.14 * haze
        col = flat_c * (1 - kb[..., None]) + bev_c * kb[..., None]
        col = col * (1 - km[..., None]) + STEEL_E[None, None] * km[..., None]
        col = col * pat[..., None] + 0.10 * scr[..., None] * (1 - km[..., None])
        sm = flat_s * (1 - kb) + bev_s * kb; sm = sm * (1 - km) + 0.80 * km + 0.10 * scr
        H = Hflat * (1 - kb) + 0.22e-5 * grind * kb * (1 - km) - 0.8e-5 * scr
        fade = sstep(0.015, 0.034, s)
        em = ((0.26 + 0.30 * fb) * kb * (1 - km) + 1.0 * km) * fade * (1 + 0.02 * grind)
    a = 0.68 + 0.32 * sstep(0.0135, 0.0200, s)
    put(sl, col, 1.0, a, sm, H, TXB, em)
blade_island(D.VC_SIDE_P, 0.0600, 11); blade_island(D.VC_SIDE_N, 0.0600, 12); blade_island(D.VC_SPINE, 0.0185, 13, spine=True)

# ---------------- brass parts
def brass(sh, wear, dark):
    b = nz(sh, 9); f = nz(sh, 2.0)
    pat = np.clip(0.45 + 0.35 * b + dark - wear, 0, 1)
    col = BRASS[None, None] * (1 - pat[..., None]) + BRASS_D[None, None] * pat[..., None]
    col = col * (1 + 0.06 * f)[..., None]
    return col, 0.60 - 0.26 * pat + 0.03 * f, pat
# collar: diagonal file lines
sl, uu, vv = rect(D.COL_U0 - 0.008, 0.955, D.COL_V0 - 0.008, D.COL_V0 + 0.068)
px = uu * N; py = vv * N; sc_ = D.COL_S0 + (vv - D.COL_V0) / D.K_COL
lines = np.sin((px + py * 1.0) * TAU / 4.5)
col, sm, pat = brass(uu.shape, 0.10, 0.30 * (1 - sstep(0.0, 0.003, sc_)))
col = col * (1 + 0.07 * lines)[..., None]
put(sl, col, 1.0, 0.70 + 0.30 * sstep(-0.0005, 0.0025, sc_), sm + 0.03 * lines, 0.7e-5 * lines, 1.0 / (N * D.K_COL))
# ferrule: bead worn bright, dark seams beside the bead
sl, uu, vv = rect(D.FE_U0 - 0.008, D.FE_U1 + 0.008, D.FE_V0 - 0.008, D.FE_V0 + 0.050)
arcf = (vv - D.FE_V0) / D.FE_K
bead = np.exp(-((arcf - 0.0030) / 0.0007) ** 2); seam = np.exp(-((arcf - 0.0021) / 0.00035) ** 2) + np.exp(-((arcf - 0.0039) / 0.00035) ** 2)
col, sm, pat = brass(uu.shape, 0.45 * bead, 0.45 * seam)
ring = gaussian_filter(rng.standard_normal(uu.shape), (0.6, 30)); ring /= ring.std()
put(sl, col * (1 + 0.04 * ring)[..., None], 1.0, 1 - 0.45 * np.clip(seam, 0, 1), sm + 0.08 * bead, 0.6e-5 * ring, 1.0 / (N * D.FE_K))
# pommel (polar): groove, worn dome
parc = D.pommel_arc(); rmax = parc[0]
sl, uu, vv = rect(D.P_C[0] - rmax * D.K_P - 0.012, D.P_C[0] + rmax * D.K_P + 0.012, D.P_C[1] - rmax * D.K_P - 0.012, D.P_C[1] + rmax * D.K_P + 0.012)
rr = np.hypot(uu - D.P_C[0], vv - D.P_C[1]) / D.K_P
gro = np.exp(-((rr - 0.5 * (parc[3] + parc[4])) / 0.0006) ** 2)
dome = 1 - sstep(0.002, 0.008, rr)
dim = nz(uu.shape, 3.0)
col, sm, pat = brass(uu.shape, 0.35 * dome, 0.6 * gro + 0.25 * sstep(parc[1] - 0.001, parc[0], rr))
put(sl, col, 1.0, 1 - 0.5 * gro, sm + 0.06 * dome, 1.6e-5 * dim * (1 - gro) - 4e-5 * gro, 1.0 / (N * D.K_P))

# ---------------- guard (iron): faces + rim
TXG = 1.0 / (N * D.K_GF)
for cen, seed in ((D.GF_FRONT, 0), (D.GF_BACK, 1)):
    sl, uu, vv = rect(cen[0] - 0.088, cen[0] + 0.088, cen[1] - 0.070, cen[1] + 0.070)
    w = (uu - cen[0]) / D.K_GF; n = (vv - cen[1]) / D.K_GF; th = np.arctan2(n / D.G_B, w / D.G_A)
    k = 1 + 0.03 * np.cos(4 * th); rho = np.hypot(w / (D.G_A * k), n / (D.G_B * k))
    b = nz(uu.shape, 8); f = nz(uu.shape, 1.3); pit = np.clip((f - 1.2) / 1.5, 0, 1)
    wear = sstep(0.80, 0.93, rho) * (0.7 + 0.3 * np.clip(b, -1, 1))
    eng = np.exp(-((rho - 0.74) / 0.016) ** 2) + 0.8 * np.exp(-((rho - 0.52) / 0.012) ** 2) * (np.cos(8 * th) > -0.2)
    col = IRON[None, None] * (1 + 0.22 * b)[..., None] * (1 - 0.5 * pit)[..., None]
    col = col * (1 - wear[..., None]) + IRON_W[None, None] * wear[..., None]
    col = col * (1 - 0.65 * np.clip(eng, 0, 1))[..., None]
    sm = 0.34 + 0.05 * b - 0.18 * pit + 0.18 * wear - 0.12 * np.clip(eng, 0, 1)
    a = (0.62 + 0.38 * sstep(0.30, 0.55, rho)) * (1 - 0.45 * np.clip(eng, 0, 1))
    put(sl, col, 1.0, a, sm, -3.5e-5 * pit - 6e-5 * np.clip(eng, 0, 1) + 0.8e-5 * f, TXG)
sl, uu, vv = rect(D.GR_U0 - 0.008, D.GR_U1 + 0.008, D.GR_V0 - 0.008, D.GR_V0 + 0.045)
b = nz(uu.shape, 6); stv = gaussian_filter(rng.standard_normal(uu.shape), (0.6, 25)); stv /= stv.std()
col = (IRON_W * 0.9)[None, None] * (1 + 0.15 * b + 0.05 * stv)[..., None]
put(sl, col, 1.0, 1.0, 0.50 + 0.05 * b + 0.04 * stv, 0.7e-5 * stv, 1.0 / (N * D.GR_K))

# ---------------- handle: black-lacquered ray skin over wood (Joseon hwando), no cord wrap
TXH = 1.0 / (N * D.K_H)
sl, uu, vv = rect(0.0, D.H_U0 + (D.H_S0 - D.H_S1) * D.K_H + 0.012, D.H_V0 - 0.010, D.H_V0 + D.H_VSPAN + 0.010)
sh_ = uu.shape
s = D.H_S0 - (uu - D.H_U0) / D.K_H; th = (vv - D.H_V0) / D.H_VSPAN * TAU
x = np.clip((D.H_S0 - s) / (D.H_S0 - D.H_S1), 0, 1)
# ray-skin nodules: rounded grains, larger along the two flat faces' centre line (th = +-90 deg), wrapping in v
def beads(pitch, seed):
    # ray-skin grains: one rounded bead per jittered grid cell (tightly packed), wrapping in v
    r = np.random.default_rng(seed); Hh = int(D.H_VSPAN * N); Wd = sh_[1]
    ny, nx = int(Hh / (pitch * 0.866)), int(Wd / pitch); im = np.zeros((Hh, Wd))
    jy, jx = np.meshgrid(np.arange(ny), np.arange(nx), indexing="ij")
    py = (jy + 0.5) * Hh / ny + r.normal(0, pitch * 0.13, jy.shape); px = (jx + 0.5 * (jy % 2) + 0.25) * Wd / nx + r.normal(0, pitch * 0.13, jy.shape)
    amp = r.uniform(0.75, 1.0, jy.shape)
    np.add.at(im, (py.astype(int) % Hh, np.clip(px.astype(int), 0, Wd - 1)), amp)
    im = gaussian_filter(im, pitch * 0.27, mode="wrap"); im /= np.percentile(im, 99.5)
    rows = (np.arange(sh_[0]) + int(np.floor((D.H_V0 - 0.010) * N)) - int(D.H_V0 * N)) % Hh; return np.clip(im[rows], 0, 1)
big = np.exp(-((np.abs(np.sin(th)) - 1.0) / 0.20) ** 2)                       # 1 at the face centre lines: larger grains there
nod = beads(5.2, 5) * (1 - big) + beads(8.5, 6) * big
nod = sstep(0.12, 0.80, nod)
wear = np.clip(0.35 + 0.45 * big + 0.20 * nz(sh_, 30), 0, 1) * (0.5 + 0.5 * np.sin(np.pi * x))   # palm-worn middle of the faces
LAC = np.array([0.015, 0.013, 0.013]); TOP = np.array([0.075, 0.058, 0.045])
col = LAC[None, None] * (1 + 0.20 * nz(sh_, 9))[..., None]
kt = (sstep(0.55, 0.95, nod) * wear)[..., None]
col = col * (1 - kt) + TOP[None, None] * kt
endd = 1 - sstep(0.0, 0.004, np.minimum(D.H_S0 - s, s - D.H_S1))                # grime next to the fittings
col = col * (1 - 0.45 * endd)[..., None]
sm = 0.56 - 0.10 * nod * wear + 0.04 * nz(sh_, 14) - 0.20 * endd
a = (0.62 + 0.38 * nod) * (1 - 0.35 * endd)
H = 4.5e-5 * nod
put(sl, col, 0.0, a, sm, H, TXH)
# ---------------- pin head (mokjeong) and tassel-hole tube (yusohyeol): brass, polar islands
TXP = 1.0 / (N * D.K_PIN)
sl, uu, vv = rect(D.PIN_C[0] - 0.035, D.PIN_C[0] + 0.035, D.PIN_C[1] - 0.035, D.PIN_C[1] + 0.035)
rr = np.hypot(uu - D.PIN_C[0], vv - D.PIN_C[1]) / D.K_PIN
dome = 1 - sstep(0.0005, D.PIN_R, rr); rim = sstep(D.PIN_R * 0.80, D.PIN_R, rr)
col, sm, pat = brass(uu.shape, 0.40 * dome, 0.55 * rim)
put(sl, col, 1.0, 1 - 0.5 * rim, sm + 0.05 * dome, 0.8e-5 * nz(uu.shape, 2.0), TXP)
sl, uu, vv = rect(D.EYE_C[0] - 0.045, D.EYE_C[0] + 0.045, D.EYE_C[1] - 0.045, D.EYE_C[1] + 0.045)
rr = np.hypot(uu - D.EYE_C[0], vv - D.EYE_C[1]) / D.K_PIN
hole = 1 - sstep(D.EYE_RI * 0.90, D.EYE_RI * 1.04, rr); rim = sstep(D.EYE_RO - 0.0005, D.EYE_RO, rr)
flat = sstep(D.EYE_RI + 0.0003, D.EYE_RI + 0.0006, rr) * (1 - sstep(D.EYE_RO - 0.0007, D.EYE_RO - 0.0004, rr))
col, sm, pat = brass(uu.shape, 0.40 * flat, 0.5 * rim + 0.2 * (1 - flat))
col = col * (1 - hole[..., None]) + np.array([0.006, 0.005, 0.005])[None, None] * hole[..., None]
put(sl, col, 1.0 - hole, (1 - 0.45 * rim) * (1 - 0.9 * hole), (sm + 0.05 * flat) * (1 - hole) + 0.15 * hole, 0.8e-5 * nz(uu.shape, 2.0) * (1 - hole), TXP)

# ---------------- save (arrays are v-up; flip for image rows)
def srgb(x): x = np.clip(x, 0, 1); return np.where(x <= 0.0031308, 12.92 * x, 1.055 * x ** (1 / 2.4) - 0.055)
f8 = lambda x: (np.clip(x, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]
Image.fromarray(f8(srgb(base)), "RGB").save(OUT + "/ghost7_knife_BaseColor.png")
Image.fromarray(f8(np.stack([metal, ao, np.ones_like(ao), smooth], -1)), "RGBA").save(OUT + "/ghost7_knife_Mask.png")
Image.fromarray(f8(nrm * 0.5 + 0.5), "RGB").save(OUT + "/ghost7_knife_Normal.png")
Image.fromarray(f8(np.stack([emis] * 3, -1)), "RGB").save(OUT + "/ghost7_knife_Emissive.png")
Image.fromarray(f8(1 - smooth), "L").save(OUT + "/_preview_roughness.png")
Image.fromarray(f8(metal), "L").save(OUT + "/_preview_metal.png")
print("saved", OUT)
