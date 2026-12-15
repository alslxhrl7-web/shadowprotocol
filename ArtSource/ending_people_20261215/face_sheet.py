# 2026-12-15 face pass: before/after sheets. usage: python -P face_sheet.py <before prefix> <after prefix> <out png>
import sys
from PIL import Image, ImageDraw
b, a, out = sys.argv[1:4]
ns = ["Supervisor", "FamilyA", "FamilyB", "Lawyer", "Paramedic"]
rows = []
for pre, tag in ((b, "before"), (a, "after")):
    row = Image.new("RGB", (520 * 5, 640))
    for i, n in enumerate(ns): row.paste(Image.open(f"{pre}_face_{n}.png"), (i * 520, 0))
    ImageDraw.Draw(row).text((10, 10), tag, fill=(255, 255, 0)); rows.append(row)
s = Image.new("RGB", (520 * 5, 1280)); s.paste(rows[0], (0, 0)); s.paste(rows[1], (0, 640)); s.save(out)
