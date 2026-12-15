import sys, numpy as np
from PIL import Image
sys.path.insert(0, ".")
from face_common import *
OUTD = sys.argv[1]
for n in ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]:
    d = np.load(f"{n}_final_mesh.npz")
    img = np.asarray(Image.open(f"{PROJ}/ArtSource/varco_20261215/img/{IMG[n]}.png").convert("RGB")).astype(np.float32) / 255
    T, im = align(d["co"], d["tri"], img, n)
    np.save(f"{n}_faceT.npy", np.array(T))
    sm = silhouette(d["co"], d["tri"], T, img.shape[1], img.shape[0])
    ov = img.copy(); ov[sm & ~im] = [1, 0, 0]; ov[im & ~sm] = [0, 0, 1]
    Image.fromarray((ov * 255).astype(np.uint8)).save(f"{OUTD}/align_{n}.png")
