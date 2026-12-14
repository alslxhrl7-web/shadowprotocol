# 사물함 새 텍스처: 위치 기반 절차적 계산(옛 VARCO 그림 미사용)
import numpy as np, sys
from PIL import Image
WK, OUT = sys.argv[1], sys.argv[2]; N = 2048
pos = np.load(WK + "/pos.npy")[::-1]; nrm = np.load(WK + "/nrm.npy")[::-1]; ao = np.load(WK + "/ao.npy")[::-1, :, 0]   # 위가 v=1인 그림 방향으로
hit = pos[..., :3].sum(-1) > 0.05
P = (pos[..., :3] - 0.5) / 0.25; Nn = nrm[..., :3] * 2 - 1
X, Y, Z = P[..., 0], P[..., 1], P[..., 2]; nx, ny, nz = Nn[..., 0], Nn[..., 1], Nn[..., 2]
def sm(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def vnoise(scale, seed):                       # 3차원 값 잡음(-1~1)
    p = np.stack([X, Y, Z], -1) * scale; i = np.floor(p).astype(np.int64); f = p - i; f = f * f * (3 - 2 * f)
    def h(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761); n = (n ^ (n >> 13)) * 1274126177; n = n ^ (n >> 16)
        return (n & 0xFFFF) / 32767.5 - 1
    r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[..., 0] if dx else 1 - f[..., 0]) * (f[..., 1] if dy else 1 - f[..., 1]) * (f[..., 2] if dz else 1 - f[..., 2])
                r = r + w * h(i[..., 0] + dx, i[..., 1] + dy, i[..., 2] + dz)
    return r
YF = -0.246; X0 = -0.795; stile = 0.022; dw = 0.37
front = (ny < -0.9)
bevel = np.maximum(np.maximum(np.abs(nx), np.abs(ny)), np.abs(nz)) < 0.97
steel = np.zeros((N, N), bool); brass = np.zeros((N, N), bool); slot = np.zeros((N, N)); hand = np.zeros((N, N)); doorf = np.zeros((N, N), bool)
e = 0.0006
for k in range(4):
    x0 = X0 + stile + k * (dw + stile) + 0.004; x1 = x0 + dw - 0.008; cx = (x0 + x1) / 2; hx = x0 + 0.03
    doorf |= front & (X > x0) & (X < x1) & (np.abs(Y - (YF - 0.026)) < 0.001)
    brass |= (np.abs(X - hx) < 0.022 + e) & (Z > 0.875 - e) & (Z < 0.925 + e) & (Y < YF - 0.040 + e)
    hasp = (np.abs(X - hx) < 0.012 + e) & (Z > 0.93 - e) & (Z < 1.03 + e) & (Y < YF - 0.026 - 0.0004)
    shack = (np.abs(X - hx) < 0.0042) & (np.abs(np.hypot(Y - (YF - 0.045), Z - 0.935) - 0.014) < 0.0042)
    steel |= hasp | shack
    for zz in (0.35, 1.0, 1.65):
        steel |= (X > x1 - 0.008 - e) & (X < x1 + 0.006 + e) & (Z > zz - e) & (Z < zz + 0.07 + e) & (Y < YF - 0.012 + e) & (Y > YF - 0.03 - e)
    for zg in (1.60, 0.26):                      # 루버 아래 환기 틈(어두운 구멍)
        for i in range(5):
            zz = zg + i * 0.026
            s_ = sm(zz - 0.0155, zz - 0.0135, Z) * (1 - sm(zz - 0.0068, zz - 0.0058, Z)) * (1 - sm(0.086, 0.089, np.abs(X - cx)))
            slot = np.maximum(slot, s_ * (np.abs(Y - (YF - 0.026)) < 0.001))
            slot = np.maximum(slot, 0.85 * ((nz < -0.5) & (np.abs(X - cx) < 0.096) & (np.abs(Z - (zz - 0.006)) < 0.002) & (Y < YF - 0.0265)))   # 루버 밑면
    hand = np.maximum(hand, np.exp(-(((X - hx - 0.012) / 0.060) ** 2 + ((Z - 0.975) / 0.085) ** 2)))
brass &= ~steel
paintm = ~(steel | brass)
# ---- 색(sRGB 감각 값)
n_lo = vnoise(2.2, 1); n_md = vnoise(14, 2); n_hi = vnoise(160, 3); n_ch = vnoise(55, 4) * 0.65 + vnoise(210, 5) * 0.35
PAINT = np.array([0.185, 0.235, 0.215])
col = PAINT[None, None] * (1 + 0.020 * n_lo + 0.008 * n_md)[..., None]
dark_parts = (Z < 0.076) | (Z > 1.825)             # 받침·다리·윗판은 같은 칠, 살짝 어둡게
col *= np.where(dark_parts, 0.90, 1.0)[..., None]
# 사용감(아주 약하게): 손잡이 둘레 손때, 아래쪽 발길 긁힘·먼지, 모서리 칠 벗겨짐
handm = hand * doorf * (0.75 + 0.25 * n_md); col *= (1 - 0.085 * handm)[..., None]
low = sm(0.34, 0.10, Z) * (front & (Z > 0.076))
p2 = np.stack([X * 9.0, Z * 420.0], -1); i2 = np.floor(p2).astype(np.int64); h2 = ((i2[..., 0] * 374761393 + i2[..., 1] * 668265263) ^ 0x5bd1e995); h2 = ((h2 ^ (h2 >> 13)) * 1274126177 >> 8 & 0xFFFF) / 65535.0
f2 = p2 - i2; scuff = (h2 > 0.965) * np.sin(np.pi * f2[..., 0]) ** 0.5 * np.sin(np.pi * f2[..., 1]) ** 2 * low * sm(-0.3, 0.5, n_md)
col = col * (1 - 0.5 * scuff[..., None]) + np.array([0.33, 0.37, 0.35]) * 0.5 * scuff[..., None]
dust = sm(0.22, 0.076, Z) * (Z > 0.076) * (0.6 + 0.4 * n_md); col = col * (1 - 0.10 * dust[..., None]) + np.array([0.30, 0.30, 0.27]) * 0.10 * dust[..., None]
chipw = 0.55 + 0.9 * sm(0.5, 0.08, Z) + 0.5 * hand                       # 아래쪽·손 닿는 쪽 모서리가 더 벗겨진다
chip = sm(0.56, 0.68, n_ch * chipw + 0.12 * chipw) * bevel * paintm * (ao > 0.25)
BARE = np.array([0.42, 0.41, 0.39])
col = col * (1 - chip[..., None]) + BARE * chip[..., None]
edgel = bevel * paintm * (1 - chip); col *= (1 + 0.06 * edgel)[..., None]   # 모서리는 칠이 얇아 살짝 밝다
col = col * (1 - 0.93 * slot[..., None])
STEEL = np.array([0.50, 0.50, 0.49]); BRASS = np.array([0.66, 0.52, 0.27])
col = np.where(steel[..., None], STEEL * (1 + 0.04 * n_md + 0.03 * n_hi)[..., None], col)
col = np.where(brass[..., None], BRASS * (1 + 0.04 * n_md + 0.03 * n_hi)[..., None], col)
# ---- 거칠기·금속성
rough = 0.52 + 0.015 * n_lo + 0.012 * n_hi - 0.05 * handm + 0.07 * dust + 0.10 * scuff
rough = rough * (1 - chip) + 0.40 * chip
rough = np.where(slot > 0.3, 0.85, rough)
rough = np.where(steel, 0.38 + 0.04 * n_md, rough); rough = np.where(brass, 0.34 + 0.04 * n_md, rough)
metal = np.clip(0.9 * chip, 0, 1) * (slot < 0.3); metal = np.where(steel | brass, 0.95, metal)
aoo = np.clip(0.35 + 0.65 * np.clip(ao, 0, 1) ** 0.8, 0, 1) * (1 - 0.6 * slot)
# ---- 노멀: 넓은 면은 평평, 분체 도장의 아주 잔 결만(UV 공간 등방 잡음)
rng = np.random.default_rng(3); g = rng.standard_normal((N, N)).astype(np.float32)
def blur(a, k):
    for ax in (0, 1):
        c = np.cumsum(np.concatenate([a.take(range(-k, 0), ax), a, a.take(range(0, k), ax)], ax), ax); a = (c.take(range(2 * k, 2 * k + N), ax) - c.take(range(0, N), ax)) / (2 * k)
    return a
g = blur(g, 1) - blur(g, 3); g /= g.std()
amp = 0.0   # 텍셀 밀도가 낮아(약 4mm/픽셀) 잔결이 울렁이는 반사로 보인다 → 완전히 평평하게
tx = np.gradient(g, axis=1) * amp; ty = -np.gradient(g, axis=0) * amp
nl = np.sqrt(tx ** 2 + ty ** 2 + 1); nm = np.stack([-tx / nl, -ty / nl, 1 / nl], -1) * 0.5 + 0.5
# ---- 섬 바깥으로 번지게(밉맵 번짐 방지)
def dilate(img, m, it=24):
    img = img.copy(); m = m.copy()
    for _ in range(it):
        acc = np.zeros_like(img); cnt = np.zeros(m.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            sh = np.roll(m, (dy, dx), (0, 1)); acc += np.roll(img, (dy, dx), (0, 1)) * sh[..., None]; cnt += sh
        new = (~m) & (cnt > 0); img[new] = acc[new] / cnt[new][:, None]; m = m | new
    return img
col = dilate(np.clip(col, 0, 1).astype(np.float32), hit); col[~hit & (col.sum(-1) == 0)] = PAINT
aux = dilate(np.stack([rough, metal, aoo], -1).astype(np.float32), hit); far = ~hit & (aux.sum(-1) == 0); aux[far] = (0.52, 0, 1)
rough, metal, aoo = aux[..., 0], aux[..., 1], aux[..., 2]
nm[~hit] = (0.5, 0.5, 1.0)
u8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
smooth = 1 - rough; A = np.clip(smooth / 0.55, 0, 1)        # 재질의 _SmoothnessRemapMax 0.55에 맞춰 담는다
one = np.ones((N, N))
Image.fromarray(u8(col), "RGB").save(OUT + "/base_color.png")
Image.fromarray(u8(nm), "RGB").save(OUT + "/lockers_normal.png")
mask = Image.fromarray(u8(np.stack([metal, aoo, one, A], -1)), "RGBA"); mask.save(OUT + "/SP2_lockers_HDRPMask.png"); mask.save(OUT + "/SP2_lockers_Fade_HDRPMask.png")
Image.fromarray(u8(np.stack([metal, metal, metal, smooth], -1)), "RGBA").save(OUT + "/metallic_gloss.png")
Image.fromarray(u8(np.stack([aoo, aoo, aoo, one], -1)), "RGBA").save(OUT + "/occlusion.png")
Image.fromarray(u8(np.stack([aoo, rough, metal], -1)), "RGB").save(OUT + "/orm.png")
Image.fromarray(u8(np.stack([rough, rough, rough], -1)), "RGB").save(OUT + "/_preview_rough.png")
d = hit & paintm & doorf
print("hit", hit.mean().round(3), "door rough", rough[d].mean().round(3), rough[d].std().round(3), "chip% of bevel", (chip[bevel & hit].mean() * 100).round(1), "steel px", steel[hit].sum(), "brass px", (brass & hit).sum(), "slot px", (slot > .3).sum(), "metal mean", metal[hit].mean().round(3))
