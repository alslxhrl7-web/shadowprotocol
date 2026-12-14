# -*- coding: utf-8 -*-
"""배달 상자 옆면 글씨와 번호판 그림. 글씨를 바꾸려면 여기만 고치고 build_bike.py를 다시 돌린다.
python -I make_decals.py <출력 폴더>"""
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
out = sys.argv[1]
bold = "C:/Windows/Fonts/malgunbd.ttf"
rng = np.random.default_rng(3)
# 상자 옆면: 0.28 m x 0.23 m, 붉은 페인트 손글씨풍(투명 바탕)
W, H = 1024, 840
im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
red = (135, 10, 8, 255)
f = ImageFont.truetype(bold, 235)
t = "새벽분식"
d.text(((W - d.textlength(t, font=f)) / 2, 60), t, font=f, fill=red)
d.rectangle((70, 400, W - 70, 418), fill=red)
f2 = ImageFont.truetype(bold, 150)
t2 = "배달 전문"
d.text(((W - d.textlength(t2, font=f2)) / 2, 440), t2, font=f2, fill=red)
f3 = ImageFont.truetype(bold, 92)
t3 = "부두 앞 · 새벽 4시부터"
d.text(((W - d.textlength(t3, font=f3)) / 2, 665), t3, font=f3, fill=(30, 30, 30, 255))
a = np.asarray(im).astype(np.float32)
# 닳아서 군데군데 지워짐
n = rng.random((H // 6, W // 6)).astype(np.float32)
n = np.asarray(Image.fromarray((n * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC).filter(ImageFilter.GaussianBlur(2)), np.float32) / 255
n2 = rng.random((H // 40, W // 40)).astype(np.float32)
n2 = np.asarray(Image.fromarray((n2 * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC), np.float32) / 255
wear = np.clip((n * 0.6 + n2 * 0.7 - 0.52) * 6, 0, 1)
a[..., 3] *= (0.62 + 0.38 * wear)
Image.fromarray(a.astype(np.uint8), "RGBA").save(os.path.join(out, "_decal_box.png"))
# 번호판: 0.19 m x 0.11 m
W, H = 760, 440
im = Image.new("RGBA", (W, H), (226, 226, 216, 255))
d = ImageDraw.Draw(im)
d.rounded_rectangle((8, 8, W - 9, H - 9), radius=22, outline=(20, 20, 20, 255), width=9)
f = ImageFont.truetype(bold, 118)
t = "부산 남 가"
d.text(((W - d.textlength(t, font=f)) / 2, 22), t, font=f, fill=(20, 20, 20, 255))
f = ImageFont.truetype(bold, 215)
t = "7007"
d.text(((W - d.textlength(t, font=f)) / 2, 160), t, font=f, fill=(20, 20, 20, 255))
im.save(os.path.join(out, "_decal_plate.png"))
print("[decals] ok")
