# -*- coding: utf-8 -*-
"""확인 사진 묶음. python -I contact_sheet.py <출력 jpg>"""
import sys, os
from PIL import Image, ImageDraw, ImageFont
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.dirname(here)
rows = [("오토바이 MotherBike", "MotherBike", ["front", "three", "side", "rear"]),
        ("부두 사다리 PierLadder", "PierLadder", ["front", "three", "side"]),
        ("철문 Gate", "Gate", ["front", "three", "side"])]
cw, ch, pad, head = 640, 480, 8, 40
cols = 4
font = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 24)
sheet = Image.new("RGB", (cols * (cw + pad) + pad, len(rows) * (ch + pad + head) + pad), (24, 24, 26))
d = ImageDraw.Draw(sheet)
names = {"front": "앞", "three": "¾", "side": "옆", "rear": "뒤 ¾"}
for r, (title, name, views) in enumerate(rows):
    y = pad + r * (ch + pad + head)
    d.text((pad + 4, y + 4), title, font=font, fill=(235, 235, 235))
    for c, v in enumerate(views):
        p = os.path.join(root, name, "renders", f"{name}_{v}.png")
        if not os.path.exists(p):
            continue
        im = Image.open(p).convert("RGB")
        s = min(cw / im.width, ch / im.height)
        im = im.resize((int(im.width * s), int(im.height * s)), Image.LANCZOS)
        x = pad + c * (cw + pad)
        sheet.paste(im, (x + (cw - im.width) // 2, y + head + (ch - im.height) // 2))
        d.text((x + 8, y + head + 6), names[v], font=font, fill=(255, 220, 120))
sheet.save(sys.argv[1], quality=90)
print("[sheet]", sheet.size)
