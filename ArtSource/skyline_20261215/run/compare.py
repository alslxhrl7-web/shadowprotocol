# 전·후 비교 한 장: compare.py <전 폴더> <후 폴더> <출력>
import sys, os
from PIL import Image, ImageDraw, ImageFont
a, b, out = sys.argv[1:4]
names = ["skyline_north", "skyline_south", "overview_high", "yard_from_pier", "yard_north", "pier_south", "extraction", "ship_cranes", "west_industry"]
W, H = 640, 360
f = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 20)
rows = [n for n in names if os.path.exists(os.path.join(b, n + ".jpg"))]
img = Image.new("RGB", (W * 2 + 10, (H + 6) * len(rows)), (20, 20, 20))
d = ImageDraw.Draw(img)
for i, n in enumerate(rows):
    for j, folder in enumerate((a, b)):
        p = os.path.join(folder, n + ".jpg")
        if os.path.exists(p):
            img.paste(Image.open(p).convert("RGB").resize((W, H)), (j * (W + 10), i * (H + 6)))
        d.text((j * (W + 10) + 8, i * (H + 6) + 6), ("전 " if j == 0 else "후 ") + n, fill=(255, 255, 0), font=f)
img.save(out, quality=90)
print(out, len(rows))
