# 굽기 후처리: ORM 채널 합치기, 몸 UV 밖·오른손 UV는 원본으로 되돌림
import sys, os, numpy as np
from PIL import Image, ImageDraw, ImageFilter
TEXOUT, TEX = sys.argv[1], sys.argv[2]; Hs = 2048
uv = np.load(os.path.join(TEXOUT, "_uv.npz"))
def raster(tris, grow):
    m = Image.new("L", (Hs, Hs), 0); d = ImageDraw.Draw(m)
    for t in tris: d.polygon([(u * Hs, (1 - v) * Hs) for u, v in t], fill=255)
    return np.array(m.filter(ImageFilter.MaxFilter(grow))) > 0
hand = raster(uv["hand"], 7); body = raster(uv["body"], 9)
restore = hand | ~body
ld = lambda p: np.array(Image.open(p).convert("RGB"))
orm_o = ld(os.path.join(TEX, "ghost7_orm.png"))
orm = np.stack([ld(os.path.join(TEXOUT, f"_ch_{c}.png"))[..., 0] for c in ("ao", "rough", "metal")], -1)
orm[restore] = orm_o[restore]; Image.fromarray(orm).save(os.path.join(TEXOUT, "ghost7_orm.png"))
for fn in ("ghost7_base_color.png", "ghost7_normal.png"):
    a = ld(os.path.join(TEXOUT, fn)); o = ld(os.path.join(TEX, fn)); a[restore] = o[restore]; Image.fromarray(a).save(os.path.join(TEXOUT, fn))
for c in ("ao", "rough", "metal"): os.remove(os.path.join(TEXOUT, f"_ch_{c}.png"))
print("POST hand texels", int(hand.sum()), "body texels", int(body.sum()), "restored", int(restore.sum()))
