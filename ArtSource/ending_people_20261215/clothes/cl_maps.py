# per-texel 3D position / normal of the current final mesh (UV atlas shared with tex_face) -> clothes/<n>_maps.npz
import sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
from face_common import uvmaps
for n in (sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]):
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz")
    from cl_common import stretch_ok; g = stretch_ok(d)
    pos, nor, ok = uvmaps(d["co"], d["tri"][g], d["uv"][g], 2048)
    np.savez_compressed(f"{HERE}/{n}_maps.npz", pos=pos.astype(np.float32), nor=nor.astype(np.float16), ok=ok)
    print(n, ok.mean())
