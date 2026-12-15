# 2026-12-15 clothes pass, step 2: remove the AI lumps from the clothes below the neck (Taubin low-pass, volume kept).
#  frozen: head / neck (everything from 2 cm under the neck bone up), hands (from the wrist), shoes. Weights untouched.
# in : <n>_final_cl_mesh.npz   out: <n>_cl_co.npy  (+ <n>_cl_free.npy: smoothing mask per vertex)
import sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}
ITERS = int(os.environ.get("CL_ITERS", "150"))


def ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def taubin(co, ed, mask, iters, lam=0.5, mu=-0.52):
    nv = len(co); deg = np.zeros(nv); np.add.at(deg, ed[:, 0], 1); np.add.at(deg, ed[:, 1], 1)
    c = co.astype(np.float64).copy()
    def step(c, f):
        acc = np.zeros_like(c); np.add.at(acc, ed[:, 0], c[ed[:, 1]]); np.add.at(acc, ed[:, 1], c[ed[:, 0]])
        return c + ((acc / np.maximum(deg, 1)[:, None]) - c) * (f * mask)[:, None]
    for i in range(iters):
        c = step(c, lam); c = step(c, mu)
    return c


for n in (sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]):
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz")
    co = d["co"].astype(np.float64); ed = d["edges"]; W = d["W"]; gn = [str(x) for x in d["gnames"]]
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    s = HEIGHT[n] / 1.75
    def w(pref): return sum((W[:, i] for i, g in enumerate(gn) if any(g.startswith(p) for p in pref)), np.zeros(len(co)))
    hand = w(["LeftHand", "RightHand"]); head = w(["Head"])
    ank = min(B["LeftFoot"][2], B["RightFoot"][2])
    shoe = 1 - ss(ank + 0.03 * s, ank + 0.07 * s, co[:, 2])
    neckz = B["Neck"][2]
    # neck and above frozen; fade in over 4 cm below
    nk = 1 - ss(neckz - 0.07 * s, neckz - 0.03 * s, co[:, 2])
    free = (1 - np.clip(np.maximum(ss(0.25, 0.7, hand), shoe), 0, 1)) * nk * (1 - ss(0.2, 0.5, head))
    c1 = taubin(co, ed, free * 0.9, ITERS)
    disp = np.linalg.norm(c1 - co, axis=1)
    fixed = free < 1e-4
    print(f"[clmesh] {n} iters {ITERS} moved mean {disp[~fixed].mean()*1000:.2f} mm p99 {np.percentile(disp, 99)*1000:.1f} max {disp.max()*1000:.1f} mm; "
          f"frozen verts {int(fixed.sum())} (moved {disp[fixed].max()*1000:.3f} mm)  z {co[:,2].min():.3f}..{co[:,2].max():.3f} -> {c1[:,2].min():.3f}..{c1[:,2].max():.3f}")
    np.save(f"{HERE}/{n}_cl_co.npy", c1.astype(np.float32)); np.save(f"{HERE}/{n}_cl_free.npy", free.astype(np.float32))
