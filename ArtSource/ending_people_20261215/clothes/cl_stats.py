import numpy as np, sys
from PIL import Image
pal = np.array([[0, 0, 0], [240, 180, 150], [255, 0, 255], [60, 40, 30], [200, 180, 120], [90, 90, 90], [230, 230, 255], [60, 90, 200], [120, 120, 130],
                [30, 40, 110], [200, 255, 0], [200, 200, 200], [20, 20, 20], [0, 150, 255], [0, 0, 160], [255, 120, 0]], np.int32)
NM = "NONE SKIN FACE HAIR KNIT FLEECE COTTON DENIM WOOL NYLON VEST REFLECT SHOE GLOVE SILK STRAP".split()
for n in ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]:
    c = np.asarray(Image.open(f"../tex_final/_{n}_class.png").convert("RGB")).astype(np.int32)
    lab = np.argmin(((c[..., None, :] - pal[None, None]) ** 2).sum(-1), -1)
    b = np.asarray(Image.open(f"tex_pre/{n}_BaseColor.png").convert("RGB")).astype(np.float32) / 255
    print(n)
    for k in np.unique(lab):
        m = lab == k
        if m.sum() < 500: continue
        print(f"  {NM[k]:8s} {m.sum():8d}  med {np.round(np.median(b[m],0),3)}  p10 {np.round(np.percentile(b[m].mean(-1),10),3)} p90 {np.round(np.percentile(b[m].mean(-1),90),3)}")
    np.save(f"{n}_oldcls.npy", lab.astype(np.uint8))
