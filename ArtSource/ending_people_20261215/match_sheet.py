# usage: python -P match_sheet.py <match dir> <tag>   -> <tag>_sheet.png (full + faces + torsos)
import sys
from PIL import Image
d, tag = sys.argv[1], sys.argv[2]
ns = ["Supervisor", "FamilyA", "FamilyB", "Lawyer", "Paramedic"]
full = Image.open(f"{d}/{tag}_full.png").convert("RGB"); full = full.resize((2000, int(full.size[1] * 2000 / full.size[0])))
W = Image.new("RGB", (2000, full.size[1] + 492 * 2))
W.paste(full, (0, 0))
for i, n in enumerate(ns):
    W.paste(Image.open(f"{d}/{tag}_face_{n}.png").convert("RGB").resize((400, 492)), (400 * i, full.size[1]))
    W.paste(Image.open(f"{d}/{tag}_torso_{n}.png").convert("RGB").resize((400, 492)), (400 * i, full.size[1] + 492))
W.save(f"{d}/{tag}_sheet.png")
