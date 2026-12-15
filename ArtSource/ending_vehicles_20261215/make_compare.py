# 결말 구급차 전후 비교 한 장(2026-12-15)
#   python make_compare.py <이전 사진 폴더> <결말 사진 폴더> <출력 png> [Blender 사진 폴더]
import sys, os, glob
from PIL import Image, ImageDraw, ImageFont
before_dir, after_dir, out = sys.argv[1], sys.argv[2], sys.argv[3]
shots_dir = sys.argv[4] if len(sys.argv) > 4 else None
F = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 26)
def pick(d, pat):
    fs = sorted(f for f in glob.glob(os.path.join(d, pat)) if not f.endswith("_ui.jpg"))
    return fs
rows = []
for pat in ["3_blood_mother_0[4-7]_*.jpg", "4_blood_public_0[4-7]_*.jpg"]:
    b, a = pick(before_dir, pat), pick(after_dir, pat)
    for i in range(max(len(b), len(a))):
        rows.append((b[i] if i < len(b) else None, a[i] if i < len(a) else None))
W, H = 960, 540
sheet = Image.new("RGB", (W * 2, (H + 40) * len(rows) + 50), (18, 18, 20))
d = ImageDraw.Draw(sheet)
d.text((20, 10), "이전(상자 구급차)", font=F, fill=(230, 230, 230)); d.text((W + 20, 10), "이후(모델 구급차 · 들것 · 시신 가방)", font=F, fill=(230, 230, 230))
for r, (b, a) in enumerate(rows):
    y = 50 + r * (H + 40)
    for c, f in enumerate((b, a)):
        if f is None: continue
        im = Image.open(f).convert("RGB").resize((W, H))
        sheet.paste(im, (c * W, y + 30))
        d.text((c * W + 10, y + 2), os.path.basename(f), font=F, fill=(200, 200, 200))
sheet.save(out, quality=90)
print("ok", out, len(rows))
