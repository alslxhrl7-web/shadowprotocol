# per-texel skin weights of Head / Neck groups -> <n>_wmap.npz
import sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
from face_common import raster
for n in (sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]):
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); gn = [str(g) for g in d["gnames"]]; W = d["W"]
    A = np.stack([W[:, gn.index("Head")] if "Head" in gn else 0 * W[:, 0], W[:, gn.index("Neck")] if "Neck" in gn else 0 * W[:, 0]], -1)
    P = d["uv"] * 2048; P[..., 1] = 2048 - P[..., 1]
    from cl_common import stretch_ok; g = stretch_ok(d)
    m, ok, _ = raster(P[g], A[d["tri"][g]].astype(np.float32), 2048, 2048)
    np.savez_compressed(f"{HERE}/{n}_wmap.npz", head=m[..., 0].astype(np.float16), neck=m[..., 1].astype(np.float16))
    print(n, "head>0.5", int((m[..., 0] > 0.5).sum()))
