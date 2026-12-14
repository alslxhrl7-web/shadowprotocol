# -*- coding: utf-8 -*-
"""구운 버퍼(npy) -> BaseColor(sRGB) / Normal(OpenGL) / Mask(R 금속성, G AO, B 0, A 매끈함) PNG"""
import sys, os
import numpy as np
from PIL import Image

tmp, out, name = sys.argv[1], sys.argv[2], sys.argv[3]


def load(tag):
    return np.load(os.path.join(tmp, tag + ".npy")).astype(np.float32)


def srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


base = load("base")[..., :3]
metal = np.clip(load("metal")[..., 0], 0, 1)
rough = np.clip(load("rough")[..., 0], 0, 1)
normal = np.clip(load("normal")[..., :3], 0, 1)
ao = np.clip(load("ao")[..., 0], 0, 1)
# AO는 너무 검지 않게
ao = 0.25 + 0.75 * np.power(ao, 0.9)
# 굽지 않은 빈 칸의 노멀은 평평하게
empty = (normal.sum(axis=2) < 0.05)
normal[empty] = (0.5, 0.5, 1.0)
ao[empty] = 1.0

to8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
Image.fromarray(to8(srgb(base)), "RGB").save(os.path.join(out, name + "_BaseColor.png"))
Image.fromarray(to8(normal), "RGB").save(os.path.join(out, name + "_Normal.png"))
mask = np.dstack([metal, ao, np.zeros_like(metal), 1.0 - rough])
Image.fromarray(to8(mask), "RGBA").save(os.path.join(out, name + "_Mask.png"))
print("[compose]", name, base.shape, "metal avg %.2f rough avg %.2f ao avg %.2f" % (metal.mean(), rough.mean(), ao.mean()))
