import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from cl_label import *
# Paramedic vest band profile (front / back)
n = "Paramedic"; s = 1.0
lab = np.load(f"{HERE}/{n}_lab.npy"); mp = np.load(f"{HERE}/{n}_maps.npz"); pos, ok = mp["pos"], mp["ok"]
d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
cy = B["Spine1"][1] if "Spine1" in B else B["Hips"][1]
print("bones", {k: np.round(v, 3) for k, v in B.items() if k in ("Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftArm", "LeftShoulder", "LeftUpLeg", "LeftLeg", "LeftFoot")})
vest = ok & np.isin(lab, [11, 12, 13])
for side, m in (("front", y < cy), ("back", y >= cy)):
    print(side)
    for zz in np.arange(0.95, 1.50, 0.01):
        r = vest & m & (z >= zz) & (z < zz + 0.01) & (np.abs(x) < 0.12)
        t = r.sum()
        if t < 50: continue
        print(f"  z {zz:.2f} n {t:6d} vest {np.mean(lab[r]==11):.2f} refl {np.mean(lab[r]==12):.2f} black {np.mean(lab[r]==13):.2f}")
