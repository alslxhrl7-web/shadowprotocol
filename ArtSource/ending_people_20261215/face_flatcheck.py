import sys, numpy as np
from PIL import Image
sys.path.insert(0, ".")
from face_common import *
OUTD, TEX = sys.argv[1], sys.argv[2]
rows = []
for n in ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]:
    d = np.load(f"{n}_sub_mesh.npz"); co, tri, uv = np.load(f"{n}_sculpt_co.npy"), d["tri"], d["uv"]
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    T = list(np.load(f"{n}_faceT2.npy")); tex = np.asarray(Image.open(f"{TEX}/{n}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    sel = np.nonzero(co[tri][:, :, 2].max(1) > B["Neck"][2] - 0.05)[0]
    col, ok, nrm, pos = front_render(co, tri, uv, T, 1152, 1536, tex, sel)
    top = int(-co[:, 2].max() * T[0] + T[2]) - 5
    cx = int(T[1])
    rows.append(col[top:top + 260, cx - 130:cx + 130])
Image.fromarray((np.clip(np.concatenate(rows, 1), 0, 1) * 255).astype(np.uint8)).resize((260 * 4 * 2, 520)).save(f"{OUTD}/flat_{TEX}.png")
