# 2026-12-16 경비 반장(supervisor_v2) 피부 이음새: 피부 UV 조각 가장자리에 옆 셔츠색이 스며들고 노멀 맵 가장자리가 턱처럼 솟아
# 게임에서 목·팔에 가는 검은 줄이 보였다(반장 목 사진). 피부 조각 가장자리 BAND px과 바깥 여백 GUT px만 안쪽 피부 값으로 채운다.
# 입력은 항상 orig/ → 다시 돌려도 같은 결과. 사용: python -I seam_fix.py
import numpy as np, os, sys
from PIL import Image, ImageDraw
from scipy import ndimage as nd
HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "..", "..", "Assets", "ShadowProtocol", "Models", "CharactersFinal", "Textures")
BAND, GUT = 3, 4
T = np.load(os.path.join(HERE, "tris.npy"))
base = np.array(Image.open(os.path.join(HERE, "orig", "supervisor_v2_BaseColor.png")).convert("RGBA")).astype(np.float32)
H, W = base.shape[:2]
fid = Image.new("I", (W, H), 0); d = ImageDraw.Draw(fid)
for t in T: d.polygon([(t[0] * W, (1 - t[1]) * H), (t[2] * W, (1 - t[3]) * H), (t[4] * W, (1 - t[5]) * H)], fill=int(t[6]) + 1)
F = np.array(fid)
nf = int(F.max()) + 1
cnt = np.bincount(F.ravel(), minlength=nf).astype(np.float32) + 1e-6
mean = np.stack([np.bincount(F.ravel(), base[..., c].ravel(), minlength=nf) / cnt for c in range(3)], 1)
r, g, b = mean.T
sq = np.bincount(F.ravel(), (base[..., 0] ** 2).ravel(), minlength=nf) / cnt
sd = np.sqrt(np.maximum(sq - r ** 2, 0))   # 면 안 빨강 흩어짐: 조끼 주황·흰 줄을 걸친 면은 크다
skinF = (r > b * 1.3) & (r >= g) & (g > b) & (g > r * 0.55) & (b > r * 0.33) & (r > 110) & (r < 250) & (cnt > 3) & (sd < 22)  # 조끼 주황(g/r 0.48·b/r 0.17) 빼기
skinF[0] = False
skin = skinF[F]
inner = nd.binary_erosion(skin, iterations=BAND)
band = skin & ~inner
gut = (F == 0) & nd.binary_dilation(skin, iterations=GUT)
edit = band | gut
dist, (iy, ix) = nd.distance_transform_edt(~inner, return_indices=True)
edit &= dist <= BAND + GUT + 1   # 안쪽 피부가 가까이 없는 외딴 면(조끼 안 주황·흰 줄 평균이 피부색처럼 나온 면)은 건드리지 않는다
print("피부 면", int(skinF.sum()), "피부 px", int(skin.sum()), "바꾼 px", int(edit.sum()))
for name in ("BaseColor", "Normal", "Occlusion", "HDRPMask"):
    src = os.path.join(HERE, "orig", f"supervisor_v2_{name}.png")
    im = Image.open(src); mode = im.mode
    a = np.array(im)
    out = a.copy()
    out[edit] = a[iy[edit], ix[edit]]
    Image.fromarray(out, mode).save(os.path.join(TEX, f"supervisor_v2_{name}.png"))
    print(name, mode, "저장")
# 2차: 목(턱 아래 ~ 깃) 피부 안쪽에 그려진 가는 검은 줄 지우기 — 주변(7px 중앙값)보다 밝기가 25 넘게 어두운 점을 중앙값으로
FZ = np.load(os.path.join(HERE, "face_z.npy"))
neckF = np.zeros(nf, bool); neckF[1:len(FZ) + 1] = (FZ[:, 0] > 1.43) & (FZ[:, 0] < 1.535)
neck = skin & neckF[F]
lum = base[..., :3].mean(2)
med = np.stack([nd.median_filter(np.where(skin, base[..., c], np.nan_to_num(base[..., c])), size=7) for c in range(3)], 2)
dark = neck & (lum < med.mean(2) - 25)
dark = nd.binary_dilation(dark, iterations=1) & neck
print("목 줄 px", int(dark.sum()))
for name in ("BaseColor", "Occlusion", "HDRPMask", "Normal"):
    p = os.path.join(TEX, f"supervisor_v2_{name}.png"); im = Image.open(p); mode = im.mode; a = np.array(im)
    if name == "Normal":
        m2 = np.stack([nd.median_filter(a[..., c], size=7) for c in range(a.shape[2])], 2); a[dark] = m2[dark]
    elif name == "BaseColor":
        a[dark, :3] = np.clip(med[dark], 0, 255).astype(np.uint8)
    else:
        m2 = np.stack([nd.median_filter(a[..., c], size=7) for c in range(a.shape[2])], 2); a[dark] = m2[dark]
    Image.fromarray(a, mode).save(p)
edit |= dark
# 3차: 피부 안에 박힌 작은 주황·빨강 얼룩(원본 3천여 점, 손바닥·손가락 안쪽에 보였다) → 가까운 피부 점 값으로. 조끼처럼 큰 덩어리(400px 이상)는 둔다
cur = np.array(Image.open(os.path.join(TEX, "supervisor_v2_BaseColor.png")).convert("RGB")).astype(np.float32)
R_, G_, B_ = cur[..., 0], cur[..., 1], cur[..., 2]
trueskin = (R_ > B_ * 1.3) & (G_ > R_ * 0.55) & (B_ > R_ * 0.33) & (R_ > 90)
orng = (R_ > 100) & (G_ < R_ * 0.55) & nd.binary_closing(trueskin, iterations=3) & ~trueskin
lab, nl = nd.label(orng); sz = nd.sum(orng, lab, range(1, nl + 1))
small = np.zeros(nl + 1, bool); small[1:] = sz < 400
spot = nd.binary_dilation(small[lab], iterations=1) & ~trueskin | small[lab]
_, (sy, sx) = nd.distance_transform_edt(~trueskin, return_indices=True)
print("얼룩 px", int(spot.sum()))
for name in ("BaseColor", "Occlusion", "HDRPMask", "Normal"):
    p = os.path.join(TEX, f"supervisor_v2_{name}.png"); im = Image.open(p); mode = im.mode; a = np.array(im)
    a[spot] = a[sy[spot], sx[spot]]
    Image.fromarray(a, mode).save(p)
edit |= spot
# 4차: 수염 아래 목 피부의 갈색 점·줄(게임에서 긁힌 검은 줄로 보였다). neck_rays.py가 목 앞·옆에 광선을 쏴 맞힌 면만 대상.
# 수염(밝기 < 75)에서 3px 넘게 떨어진 중간 밝기 점 → 둘레 피부 중앙값. 수염 가장자리 2px은 살짝 흐려 딱딱한 경계를 누그러뜨린다.
NR = np.load(os.path.join(HERE, "neck_rays.npy"))
hitF = np.zeros(nf, bool); hitF[NR[:, 4].astype(int) + 1] = True
nmask = nd.binary_dilation(hitF[F], iterations=2)
cur = np.array(Image.open(os.path.join(TEX, "supervisor_v2_BaseColor.png")).convert("RGBA"))
rgb = cur[..., :3].astype(np.float32); L = rgb.mean(2)
dark0 = nmask & (L < 75)
lab_b, nb = nd.label(dark0); szb = nd.sum(dark0, lab_b, range(1, nb + 1))
bigb = np.zeros(nb + 1, bool); bigb[1:] = szb >= 400
beard = bigb[lab_b]                       # 수염 = 큰 덩어리만
thin = dark0 & ~beard                     # 떨어져 있는 작은 검은 조각 = 긁힌 줄
skinC = nmask & (rgb[..., 0] > rgb[..., 2] * 1.3) & (L > 150)
_, (ky, kx) = nd.distance_transform_edt(~skinC, return_indices=True)
near_beard = nd.binary_dilation(beard, iterations=3)
G_, B_ = rgb[..., 1], rgb[..., 2]
skin_hue = (G_ > rgb[..., 0] * 0.5) & (B_ > rgb[..., 0] * 0.28) & (rgb[..., 0] > B_ * 1.15)   # 조끼 주황(g/r≈0.48, b/r≈0.17)·흰 줄·남색 셔츠 제외
close_skin = nd.distance_transform_edt(~skinC) <= 12
mid = nmask & ~beard & ~skinC & ~near_beard & skin_hue & close_skin & (L < 150)
mid = nd.binary_dilation(mid, iterations=1) & nmask & ~beard & skin_hue
thin_near_skin = thin & close_skin
mid |= nd.binary_dilation(thin_near_skin, iterations=1) & nmask & ~beard & (close_skin)
print("목 작은 검은 조각 px", int(thin_near_skin.sum()))
print("목 갈색 점 px", int(mid.sum()))
edge = nd.binary_dilation(beard, iterations=2) & ~nd.binary_erosion(beard, iterations=2) & nmask
blur = np.stack([nd.gaussian_filter(rgb[..., c], 1.2) for c in range(3)], 2)
for name in ("BaseColor", "Normal", "Occlusion", "HDRPMask"):
    p = os.path.join(TEX, f"supervisor_v2_{name}.png"); im = Image.open(p); mode = im.mode; a = np.array(im)
    a[mid] = a[ky[mid], kx[mid]]
    if name == "BaseColor": a[edge, :3] = np.clip(blur[edge], 0, 255).astype(np.uint8)
    Image.fromarray(a, mode).save(p)
edit |= mid | edge
# 5차: 같은 목 면의 피부 자리(수염 제외) 노멀 맵에 새겨진 가는 홈(게임에서 긁힌 줄로 보였다)을 9px 중앙값으로 걸러 매끈하게
neck_skin = nmask & ~beard & skin_hue
nrm_p = os.path.join(TEX, "supervisor_v2_Normal.png"); nim = Image.open(nrm_p); nmode = nim.mode; na = np.array(nim)
nmed = np.stack([nd.median_filter(na[..., c], size=9) for c in range(na.shape[2])], 2)
na[neck_skin] = nmed[neck_skin]
Image.fromarray(na, nmode).save(nrm_p)
print("목 노멀 매끈 px", int(neck_skin.sum()))
edit |= neck_skin
# 확인용: 바뀐 곳 표시
v = base[..., :3].copy(); v[edit] = [0, 255, 0]
Image.fromarray(v.astype(np.uint8)).resize((1024, 1024)).save(os.path.join(HERE, "edit_map.jpg"))
