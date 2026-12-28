# 2026-12-27 도포 노멀 맵의 지저분한 고주파를 약하게(Fable 9차 평가). 쪽빛 천 텍셀만, 흐린 노멀 쪽으로 K만큼 섞고 다시 정규화한다.
# 큰 주름(저주파)은 남고 자잘한 얼룩 같은 요철만 줄어든다. 갑옷 · 탈 · 발광 줄무늬는 그대로.
# 사용: python robe_normal_soften_1227.py 바탕색.png 노멀_입력.png 노멀_출력.png [K=0.6] [SIGMA=3]
import sys, numpy as np
from PIL import Image
from scipy import ndimage as nd
base, src, dst = sys.argv[1:4]; P = dict(K=0.6, SIGMA=3.0)
for a in sys.argv[4:]:
    k, v = a.split("="); P[k] = float(v)
c = np.asarray(Image.open(base).convert("RGB"), np.float32) / 255; c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
r, g, b = c[..., 0], c[..., 1], c[..., 2]
blue = (b > r * 1.25) & (b > g * 1.05) & (b > 0.04) & (b < 0.6)
glow = (g > 0.35) & (b > 0.35)                                   # 발광 줄무늬(청록) 둘레는 건드리지 않는다
m = nd.binary_opening(blue, iterations=2) & ~nd.binary_dilation(glow, iterations=6)
w = nd.gaussian_filter(m.astype(np.float32), 2.0)[..., None] * P["K"]
im = Image.open(src); n = np.asarray(im.convert("RGB"), np.float32) / 127.5 - 1
def hf(a): return float(np.abs(a - nd.gaussian_filter(a, (P["SIGMA"], P["SIGMA"], 0)))[m].mean())
bl = nd.gaussian_filter(n, (P["SIGMA"], P["SIGMA"], 0))
o = n * (1 - w) + bl * w; xy = o[..., :2]; z = np.sqrt(np.clip(1 - (xy ** 2).sum(-1), 0.01, 1)); o = np.dstack([xy, z])
o /= np.linalg.norm(o, axis=-1, keepdims=True)
print("도포 텍셀 %.1f%% | 고주파(평균 절대값) %.4f → %.4f" % (m.mean() * 100, hf(n), hf(o)))
Image.fromarray(np.clip((o + 1) * 127.5 + 0.5, 0, 255).astype(np.uint8), "RGB").save(dst)
