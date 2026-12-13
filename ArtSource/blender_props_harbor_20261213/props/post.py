# 구운 텍스처 후처리 → 유니티 텍스처 이름으로 저장
# python post.py <prop> <rb_dir> <orig_tex_dir> <out_tex_dir>
import sys, os, json
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd

PROP, RB, ORIG, OUT = sys.argv[1:5]
os.makedirs(OUT, exist_ok=True)
def load(n, mode="RGB"):
    p = os.path.join(RB, f"bake_{n}.png")
    return np.asarray(Image.open(p).convert(mode)).astype(np.float32) / 255.0 if os.path.exists(p) else None

base = load("base"); RES = base.shape[0]
uv = np.load(os.path.join(RB, "uv.npz")); T = uv["tri_uv"]; I = uv["tri_isl"]
# 섬 번호 지도
_, inv = np.unique(I, return_inverse=True)
isl = Image.new("I", (RES, RES), -1); dr = ImageDraw.Draw(isl)
for t, k in zip(T, inv):
    pts = [(u * RES, (1 - v) * RES) for u, v in t]
    dr.polygon(pts, fill=int(k))
isl = np.asarray(isl)
cov = isl >= 0
cov_d = nd.binary_dilation(cov, iterations=2)

def fill_from(valid, arr):
    """valid=False 칸을 가장 가까운 valid 칸 값으로"""
    if valid.all(): return arr
    idx = nd.distance_transform_edt(~valid, return_distances=False, return_indices=True)
    return arr[idx[0], idx[1]]

def soft_fill(valid, arr):
    """valid=False 칸을 여러 크기 흐림으로 부드럽게 메운다(최근접 복사의 줄무늬 방지)"""
    out = arr.copy(); done = valid.copy()
    m = valid.astype(np.float32)
    for sig in (1.5, 3, 6, 12, 24, 48, 96):
        w = nd.gaussian_filter(m, sig)
        ok = (~done) & (w > 0.02)
        if not ok.any(): continue
        for c in range(arr.shape[2]):
            b = nd.gaussian_filter(arr[..., c] * m, sig) / np.maximum(w, 1e-6)
            out[..., c][ok] = b[ok]
        done |= ok
    return fill_from(done, out)

def island_fill(valid, arr):
    """섬마다 그 섬의 맞은 칸만으로 메운다. 맞은 칸이 거의 없는 섬은 전체 기준"""
    out = arr.copy()
    objs = nd.find_objects(isl + 1)
    for k, sl in enumerate(objs):
        if sl is None: continue
        sl = (slice(max(sl[0].start - 4, 0), sl[0].stop + 4), slice(max(sl[1].start - 4, 0), sl[1].stop + 4))
        ink = isl[sl] == k
        v = valid[sl] & ink
        need = ink & ~v
        if not need.any(): continue
        if v.sum() < 0.15 * ink.sum(): continue
        sub = soft_fill(v, arr[sl])
        o = out[sl]; o[need] = sub[need]
    still = cov & ~valid
    # 섬 안에서 못 메운 칸(맞은 칸이 거의 없는 섬)
    filled = valid | (cov & ~still)
    return out, valid

def masked_blur(arr, m, sig):
    w = nd.gaussian_filter(m.astype(np.float32), sig)
    if arr.ndim == 2: return nd.gaussian_filter(arr * m, sig) / np.maximum(w, 1e-4)
    return np.stack([nd.gaussian_filter(arr[..., c] * m, sig) / np.maximum(w, 1e-4) for c in range(arr.shape[2])], -1)

ao = load("ao", "L")
rep = dict(prop=PROP, res=RES, coverage=float(cov.mean()))
hit = load("hit", "L")
if hit is not None:
    good = (hit > 0.5) & cov
    rep["miss_frac_in_cov"] = float(1 - good.sum() / max(cov.sum(), 1))
    def fillall(arr):
        out, _ = island_fill(good, arr)
        # 맞은 칸이 15% 미만인 섬은 전체 기준 부드러운 메우기
        weak = np.zeros_like(good)
        for k, sl in enumerate(nd.find_objects(isl + 1)):
            if sl is None: continue
            ink = isl[sl] == k
            if (good[sl] & ink).sum() < 0.15 * ink.sum(): weak[sl] |= ink
        if weak.any():
            g2 = soft_fill(good, arr); out[weak & ~good] = g2[weak & ~good]
        return out
    base = fillall(base)
    mask = fillall(load("mask", "RGBA"))
    nrm = fillall(load("normal"))
    # 기본색: 넓은 얼룩(구운 조명·찌그러짐 그늘)을 30% 펴기
    lum = base @ np.array([0.3, 0.59, 0.11], np.float32)
    low = masked_blur(lum, cov, RES / 48); glob = masked_blur(lum, cov, RES / 10)
    ratio = np.clip((glob + 1e-3) / (low + 1e-3), 0.75, 1.35) ** 0.3
    base = np.clip(base * ratio[..., None], 0, 1)
    # 노멀: 저주파(물결·찌그러짐) 제거, 고주파(녹·긁힘) 유지
    n = nrm * 2 - 1
    lowxy = masked_blur(n[..., :2], cov, RES / 64)
    xy = n[..., :2] - 0.9 * lowxy
    xy *= 0.85
    z = np.sqrt(np.clip(1 - (xy ** 2).sum(-1), 0.05, 1))
    nrm = np.concatenate([xy, z[..., None]], -1) * 0.5 + 0.5
    # 마스크: G = 새 AO, B = 1, R·A 원본
    mask[..., 1] = np.clip(ao ** 0.9 * 0.85 + 0.15, 0, 1)
    mask[..., 2] = 1.0
else:
    nrm = load("normal")
    lum = base @ np.array([0.3, 0.59, 0.11], np.float32)
    base = np.clip(base * (0.55 + 0.45 * ao[..., None]), 0, 1)  # 판 사이 그늘
    sm = np.clip(0.30 - (lum - lum[cov].mean()) * 0.4, 0.15, 0.4)
    mask = np.stack([np.zeros_like(lum), np.clip(ao * 0.85 + 0.15, 0, 1), np.ones_like(lum), sm], -1)

# 빈 칸(섬 밖)은 가까운 섬 값으로 채워 밉맵 번짐 방지
for arr_name in ("base", "nrm", "mask"):
    arr = locals()[arr_name]
    locals()[arr_name][:] = fill_from(cov_d, arr)

def save(arr, fn, mode):
    Image.fromarray(np.clip(arr * 255 + 0.5, 0, 255).astype(np.uint8), mode).save(os.path.join(OUT, fn))

nfn = [f for f in os.listdir(ORIG) if f.endswith("_normal.png")][0]
save(base, "base_color.png", "RGB")
save(nrm, nfn, "RGB")
for f in os.listdir(ORIG):
    if f.endswith("_HDRPMask.png"): save(mask, f, "RGBA")
# 옛 형식 파일도 같은 내용으로(다른 재질이 쓸 수 있음)
save(np.concatenate([mask[..., 1:2].repeat(3, -1), np.ones_like(mask[..., :1])], -1), "occlusion.png", "RGBA")
save(np.concatenate([mask[..., 0:1].repeat(3, -1), mask[..., 3:4]], -1), "metallic_gloss.png", "RGBA")
save(np.stack([mask[..., 1], 1 - mask[..., 3], mask[..., 0]], -1), "orm.png", "RGB")
print("[post] " + json.dumps(rep))
