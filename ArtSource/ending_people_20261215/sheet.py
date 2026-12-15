import sys
from PIL import Image
d, name, out = sys.argv[1], sys.argv[2], sys.argv[3]
tags = sys.argv[4:]
n = len(tags); cols = min(n, 5); rows = (n + cols - 1) // cols
W = Image.new("RGB", (cols * 400, rows * 500))
for i, t in enumerate(tags):
    im = Image.open(f"{d}/{name}_{t}.png").convert("RGB")
    w, h = im.size
    im = im.crop((int(w * 0.1), int(h * 0.08), int(w * 0.9), int(h * 0.88))).resize((400, 500))
    W.paste(im, ((i % cols) * 400, (i // cols) * 500))
W.save(out)
