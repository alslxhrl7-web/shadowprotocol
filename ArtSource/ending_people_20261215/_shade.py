# quick numpy clay preview of the head: front + 30 deg, per-pixel interpolated normals, lambert + rim
import sys, numpy as np
from PIL import Image
sys.path.insert(0, ".")
from face_common import raster, vnormals
def shade(co, tri, center, yaw, size=1.0, px=300, half=0.13):
    a = np.radians(yaw); R = np.array([[np.cos(a), -np.sin(a), 0], [np.sin(a), np.cos(a), 0], [0, 0, 1]])
    c = (co - center) @ R.T
    vn = vnormals(co, tri) @ R.T
    sel = np.nonzero((np.abs(c[tri][:, :, 0]).min(1) < half) & (np.abs(c[tri][:, :, 2]).min(1) < half * 1.1))[0]
    P = np.stack([(c[tri][..., 0] / half * 0.5 + 0.5) * px, (-c[tri][..., 2] / (half * 1.1) * 0.5 + 0.5) * px * 1.1], -1)
    img, ok, _ = raster(P, vn[tri], px, int(px * 1.1), depth=c[tri][..., 1], tris=sel)
    n = img / np.maximum(np.linalg.norm(img, axis=-1, keepdims=True), 1e-6)
    L = np.array([-0.4, -0.75, 0.55]); L /= np.linalg.norm(L)
    v = np.clip((n @ L), 0, 1) * 0.8 + 0.15
    v[~ok] = 0.55
    return v
if __name__ == "__main__":
    out = sys.argv[1]; rows = []
    for n in ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]:
        d = np.load(f"{n}_sub_mesh.npz"); tri = d["tri"]
        B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
        ctr = np.array([B["Head"][0], B["Head"][1], B["Head"][2] + 0.07])
        cols = []
        for f in sys.argv[2:]:
            co = d["co"] if f == "orig" else np.load(f)  if f.endswith(".npy") else np.load(f"{n}_{f}.npy")
            cols += [shade(co, tri, ctr, 0), shade(co, tri, ctr, 30)]
        rows.append(np.concatenate(cols, 1))
    Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(out)
