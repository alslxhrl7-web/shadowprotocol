"""홀 캣워크 경사로용 미끄럼 방지 철판(다이아몬드 무늬) 텍스처.

2026-12-11 플레이 점검: 경사로 두 개(Ramp_W/Ramp_E)가 무늬 없는 회색 상자 그대로라 눈에 띄었다.
ShadowProtocolScenePolishRamps가 이 텍스처를 반복(약 0.6 m 한 칸)해 입힌다.

출력: Assets/ShadowProtocol/Textures/Interior/ramp_plate.png(색), ramp_plate_n.png(노멀, OpenGL 방식 +Y)
실행: python Tools/gen_ramp_texture.py
"""
import os

import numpy as np
from PIL import Image

N = 512
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "ShadowProtocol", "Textures", "Interior")
rng = np.random.default_rng(1211)

y, x = np.mgrid[0:N, 0:N].astype(np.float32) / N

# 다이아몬드 판: 엇갈린 격자(가로 8칸, 세로 16칸)에 마름모꼴 돌기, 칸마다 ±45° 번갈아 기운다.
cols, rows = 8, 16
h = np.zeros((N, N), np.float32)
for oy in (0.0, 0.5):
    gx = x * cols + (0.5 if oy else 0.0)
    gy = y * rows / 2 + oy
    cx = gx - np.floor(gx) - 0.5
    cy = gy - np.floor(gy) - 0.5
    tilt = np.where(np.floor(gx) % 2 == 0, 1.0, -1.0) * (1.0 if oy == 0.0 else -1.0)  # 이웃 돌기끼리 번갈아 기운다
    a = np.radians(35.0) * tilt
    u = cx * np.cos(a) + cy * np.sin(a)
    v = -cx * np.sin(a) + cy * np.cos(a)
    # 길쭉한 콩 모양(길이 0.6, 폭 0.11), 가장자리는 둥글게
    d = np.sqrt((u / 0.30) ** 2 + (v / 0.055) ** 2)
    h = np.maximum(h, np.clip(1.0 - d, 0.0, 1.0) ** 0.6)

# 표면 거칠기(잔긁힘)와 넓은 얼룩
noise = rng.normal(0, 1, (N // 8, N // 8)).astype(np.float32)
blot = np.array(Image.fromarray(((noise - noise.min()) / np.ptp(noise) * 255).astype(np.uint8)).resize((N, N), Image.BICUBIC), np.float32) / 255.0
fine = rng.normal(0, 1, (N, N)).astype(np.float32)
scratch = np.zeros((N, N), np.float32)
for _ in range(35):
    r0, c0 = rng.integers(0, N, 2)
    ang = rng.uniform(0, np.pi)
    ln = rng.integers(20, 90)
    t = np.arange(ln)
    rr = (r0 + t * np.sin(ang)).astype(int) % N
    cc = (c0 + t * np.cos(ang)).astype(int) % N
    scratch[rr, cc] = 1.0

# 색: 어두운 아연 도금 강판, 돌기 윗면은 닳아 밝다, 얼룩과 긁힘
base = 0.30 + 0.07 * (blot - 0.5) + 0.012 * fine
top = h > 0.25
col = base + 0.12 * h * top + 0.035 * scratch
col = np.clip(col, 0.0, 1.0)
rgb = np.stack([col * 0.97, col * 0.99, col * 1.03], -1)
Image.fromarray((rgb * 255).astype(np.uint8)).save(os.path.join(OUT, "ramp_plate.png"))

# 노멀: 높이(돌기 + 아주 약한 잔결)에서 기울기
height = h * 1.0 + 0.02 * fine + 0.05 * scratch
dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 2.2
dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 2.2
nx, ny, nz = -dx, dy, np.ones_like(dx)
ln = np.sqrt(nx * nx + ny * ny + nz * nz)
nrm = np.stack([nx / ln, ny / ln, nz / ln], -1) * 0.5 + 0.5
Image.fromarray((nrm * 255).astype(np.uint8)).save(os.path.join(OUT, "ramp_plate_n.png"))
print("ramp_plate.png, ramp_plate_n.png ->", OUT)
