# combine renders into a sheet: python -P cl_sheet.py <out.png> <cols> <img...>
import sys
from PIL import Image
out, cols = sys.argv[1], int(sys.argv[2]); ims = [Image.open(p).convert("RGB") for p in sys.argv[3:]]
w, h = ims[0].size; rows = (len(ims) + cols - 1) // cols
o = Image.new("RGB", (w * cols, h * rows), (40, 40, 40))
for i, im in enumerate(ims): o.paste(im.resize((w, h)), ((i % cols) * w, (i // cols) * h))
o.save(out)
