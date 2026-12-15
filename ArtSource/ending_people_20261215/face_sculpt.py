# 2026-12-15 face pass, step A (mesh): rebuild the face surface of <n>_sub (face region subdivided).
#  1. bilaplacian fairing inside the face region (boundary fixed): removes the puckered mouth, lumps, melted glasses strip
#  2. restore the original nose (detail = original - faired, nose mask)
#  3. sculpt from the concept landmarks: eye sockets + eyeballs, brow ridge, cheekbones, lips with lip line, chin crease
# in : <n>_sub_mesh.npz  out: <n>_sculpt_co.npy
import sys, numpy as np
import scipy.sparse as sp
from scipy.sparse.linalg import spsolve
sys.path.insert(0, ".")
from face_landmarks import landmarks, region_w
from face_common import vnormals

def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

names = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
for n in names:
    d = np.load(f"{n}_sub_mesh.npz"); co = d["co"].astype(np.float64); tri = d["tri"]; ed = d["edges"]
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    E1, E2, N, M, D = landmarks(n)
    nv = len(co)
    vn = vnormals(co, tri)
    r = region_w(n, co[:, 0], co[:, 2])
    front = (co[:, 1] < B["Head"][1]) & (vn[:, 1] < 0.1)
    F = front & (r < 1.0)
    # everything in front inside the region regardless of normal (hair-fringe undersides, folded flaps would otherwise stay
    # pinned and fold); Lawyer also takes the band of the melted glasses arms
    F = (co[:, 1] < B["Head"][1] - 0.025) & (r < 1.0)
    if n == "Lawyer":   # melted glasses flange faces up/down: take it regardless of normal, plus the temple arms in front of the ears
        E1_, E2_, _, _, D_ = landmarks(n); ze_ = (E1_[1] + E2_[1]) / 2; cx_ = (E1_[0] + E2_[0]) / 2
        band = (np.abs(co[:, 2] - ze_ - 0.05 * D_) < 0.22 * D_) & (np.abs(co[:, 0] - cx_) < 1.6 * D_)
        F = (co[:, 1] < B["Head"][1] - 0.025) & ((r < 1.0) | band)
    # keep F connected to the front: drop stray verts (e.g. inside ears)
    A = sp.coo_matrix((np.ones(len(ed) * 2), (np.r_[ed[:, 0], ed[:, 1]], np.r_[ed[:, 1], ed[:, 0]])), shape=(nv, nv)).tocsr()
    deg = np.asarray(A.sum(1)).ravel()
    L = sp.diags(deg) - A
    L = sp.diags(1 / np.maximum(deg, 1)) @ L
    M2 = (L @ L).tocsr()
    fi = np.nonzero(F)[0]; oi = np.nonzero(~F)[0]
    # (x, z): harmonic (Tutte-like) placement inside the region -> no fold-overs, flaps / fins unfold into the surface
    # y (depth): bilaplacian fairing -> smooth face, boundary slope kept
    L1 = L.tocsr()
    fair = co.copy()
    for k in (0, 2):
        fair[fi, k] = spsolve(L1[fi][:, fi].tocsc(), -L1[fi][:, oi] @ co[oi, k])
    fair[fi, 1] = spsolve(M2[fi][:, fi].tocsc(), -M2[fi][:, oi] @ co[oi, 1])
    base = fair
    cx = (E1[0] + E2[0]) / 2; ze = (E1[1] + E2[1]) / 2; zm = M[1]; zn = N[1]
    x = base[:, 0]; z = base[:, 2]
    def g(x0, z0, sx, sz, p=2): return np.exp(-(np.abs(x - x0) / sx) ** p - (np.abs(z - z0) / sz) ** 2)
    # procedural nose from the landmarks (bridge -> tip -> base, alar wings)
    ztip = zn + 0.12 * D
    t = np.clip((ze - z) / max(ze - ztip, 1e-4), 0, 1)
    hp = (0.05 + 0.15 * t ** 1.4) * D
    hp = hp * (1 - ss(ze - 0.02 * D, ze + 0.30 * D, z))                       # fade over the glabella
    hp = np.where(z < ztip, 0.20 * D * (1 - ss(ztip, zn - 0.20 * D, z)) ** 1.5, hp)
    sxn = (0.10 + 0.10 * t) * D
    hnose = hp * np.exp(-(np.abs(x - cx) / sxn) ** 2)
    hnose += 0.035 * D * (g(cx - 0.24 * D, zn + 0.08 * D, 0.11 * D, 0.10 * D) + g(cx + 0.24 * D, zn + 0.08 * D, 0.11 * D, 0.10 * D))
    out = base.copy()
    nb = vnormals(out, tri)
    h = hnose.copy()
    for E in (E1, E2):
        h += -0.15 * D * g(E[0], E[1] + 0.06 * D, 0.33 * D, 0.22 * D)        # socket
        h += 0.065 * D * g(E[0], E[1], 0.17 * D, 0.11 * D)                     # eyeball / lids
        h += 0.045 * D * g(E[0] * 1.05 + cx * -0.05, ze + 0.40 * D, 0.33 * D, 0.10 * D)  # brow ridge
        sx = np.sign(E[0] - cx)
        h += 0.030 * D * g(cx + sx * 0.66 * D, ze - 0.38 * D, 0.24 * D, 0.20 * D)       # cheekbone
        h += -0.025 * D * g(cx + sx * 0.46 * D, zm, 0.08 * D, 0.08 * D)                  # mouth corner
    h += 0.042 * D * g(cx, zm - 0.02 * D, 0.33 * D, 0.17 * D, p=3)               # lips volume
    h += -0.030 * D * g(cx, zm, 0.36 * D, 0.045 * D, p=3)                         # lip line
    h += -0.030 * D * g(cx, zm - 0.36 * D, 0.32 * D, 0.09 * D, p=3)               # chin crease
    h += 0.025 * D * g(cx, zm - 0.62 * D, 0.30 * D, 0.16 * D)                     # chin
    h *= (1 - ss(0.85, 1.0, r)) * F
    out = out + nb * h[:, None]
    # light relax of the result inside the region
    for it in range(3):
        for f in (0.4, -0.42):
            out = out + ((A @ out) / np.maximum(deg, 1)[:, None] - out) * (f * F * (1 - ss(0.85, 1.0, r)))[:, None]
    mv = np.linalg.norm(out - co, axis=1)
    print(f"[sculpt] {n} D {D*1000:.1f} mm  region verts {int(F.sum())}  moved mean(region) {mv[F].mean()*1000:.2f} mm max {mv.max()*1000:.1f} mm")
    np.save(f"{n}_sculpt_co.npy", out.astype(np.float32)); np.save(f"{n}_faceF.npy", F)
