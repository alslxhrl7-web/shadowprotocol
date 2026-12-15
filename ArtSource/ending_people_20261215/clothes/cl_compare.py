# before / after sheet: rows = people, columns = (before torso, after torso, before 3/4, after 3/4, before back, after back)
import sys, os
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__))
B, A, out = sys.argv[1], sys.argv[2], sys.argv[3]
names = ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
views = ["torso", "q", "torsob"]
W, H = 450, 600
try: font = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 26)
except Exception: font = ImageFont.load_default()
sheet = Image.new("RGB", (W * 2 * len(views), H * len(names)), (30, 30, 30))
d = ImageDraw.Draw(sheet)
for r, n in enumerate(names):
    for c, v in enumerate(views):
        for k, (src, tag) in enumerate(((B, "전"), (A, "후"))):
            p = f"{src}/{n}_{v}.png"
            if not os.path.exists(p): continue
            im = Image.open(p).convert("RGB").resize((W, H))
            x = (c * 2 + k) * W; y = r * H
            sheet.paste(im, (x, y))
            d.rectangle([x, y, x + 150, y + 36], fill=(0, 0, 0))
            d.text((x + 8, y + 3), f"{n} {tag}", fill=(255, 255, 255) if k == 0 else (120, 255, 120), font=font)
sheet.save(out)
print(out, sheet.size)
