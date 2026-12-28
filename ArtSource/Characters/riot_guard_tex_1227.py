# 2026-12-27 진압 경비(heavyguard_v2) 재질 나누기 — Fable 9차 「회색 한 덩어리로 질감이 없어 장난감 같다」(본판 밤1 4_2, 밤1_다시 13_1, 완주판 203_2)
# 실측: 바탕색이 천(푸른 회색, 텍셀 40%, 밝기 0.31)과 장비(무채색, 밝기 0.19)뿐이고 매끄러움이 0.19 / 0.35로 비슷해 부두 조명 아래 전부 같은 밝은 회색이 됐다.
# 새 생성 없이 텍스처만 손질한다(VARCO 포인트 0):
#   바탕색  천 = 짙은 남색 제복, 장비(조끼 · 헬멧 · 보호대) = 검정에 가까운 무광 전술 장비, 가장 어두운 곳(얼굴 가리개) = 검은 유리
#   마스크  매끄러움: 천 0.10~0.20(무광) / 조끼 천 · 끈 0.22~0.34 / 단단한 플라스틱(헬멧 · 보호대) 0.50~0.62 / 가리개 0.80. 금속성은 0 그대로. AO는 틈을 더 어둡게(지수 1.6)
#   노멀    AO의 틈(끈 · 주머니 · 판 경계)에서 높이를 만들어 모서리에 2~3mm 모따기 같은 경사를 더한다(장비 100%, 천 40%)
# 사용: python riot_guard_tex_1227.py 원본_Textures_폴더 출력_Textures_폴더
import sys, os, numpy as np
from PIL import Image
from scipy import ndimage as nd
src, dst = sys.argv[1:3]; N = "heavyguard_v2_"
def load(n, mode): return np.asarray(Image.open(os.path.join(src, N + n + ".png")).convert(mode), np.float32) / 255
base = load("BaseColor", "RGB"); mask = load("HDRPMask", "RGBA"); nrm = load("Normal", "RGB")
r, g, b = base[..., 0], base[..., 1], base[..., 2]; lum = base.mean(-1)
sm = lambda x, s: nd.gaussian_filter(x, s)
cloth = sm(np.clip((b / np.maximum(r, 1e-3) - 1.06) / 0.10, 0, 1), 1.2)          # 1 = 천(푸른 회색)
gear = 1 - cloth
visor = sm(((lum < 0.085) & (cloth < 0.3)).astype(np.float32), 1.5)               # 가장 어두운 무채색 = 가리개 · 깊은 틈
s0 = mask[..., 3]
hard = sm(np.clip((s0 - 0.36) / 0.12, 0, 1), 2.0) * gear                          # 원래 매끄러움이 높던 장비 = 단단한 플라스틱
# ---- 바탕색(sRGB에서 손질): 밝기 구조(주름 · 박음질)는 남기고 색과 명도만 옮긴다
def tone(l, lo, hi): return lo + (hi - lo) * np.clip((l - 0.10) / 0.28, 0, 1)
navy = np.dstack([tone(lum, 0.060, 0.150), tone(lum, 0.075, 0.180), tone(lum, 0.115, 0.265)])     # 짙은 남색 제복
black = np.dstack([tone(lum, 0.045, 0.125), tone(lum, 0.048, 0.130), tone(lum, 0.052, 0.140)])    # 무광 검정 장비(살짝 찬 빛)
shell = np.dstack([tone(lum, 0.070, 0.165), tone(lum, 0.074, 0.170), tone(lum, 0.078, 0.180)])    # 단단한 판은 조금 밝은 숯빛 → 조끼 천과 구분
out = navy * cloth[..., None] + (black * (1 - hard[..., None]) + shell * hard[..., None]) * gear[..., None]
out = out * (1 - visor[..., None]) + np.array([0.02, 0.022, 0.026]) * visor[..., None]
# ---- 마스크
ao = np.clip(mask[..., 1], 0, 1) ** 1.6
smooth_cloth = 0.10 + 0.10 * np.clip((s0 - 0.12) / 0.2, 0, 1)
smooth_vest = 0.22 + 0.12 * np.clip((s0 - 0.2) / 0.2, 0, 1)
smooth_hard = 0.50 + 0.12 * np.clip((s0 - 0.36) / 0.2, 0, 1)
smo = smooth_cloth * cloth + (smooth_vest * (1 - hard) + smooth_hard * hard) * gear
smo = smo * (1 - visor) + 0.80 * visor
m2 = np.dstack([np.zeros_like(ao), ao, mask[..., 2], np.clip(smo, 0, 1)])
# ---- 노멀: AO 틈에서 만든 높이의 기울기를 더한다
h = sm(mask[..., 1], 1.2); gy, gx = np.gradient(h)
k = 9.0 * (gear + 0.4 * cloth)
n0 = nrm * 2 - 1
o = np.dstack([n0[..., 0] - gx * k, n0[..., 1] + gy * k, n0[..., 2]]); o /= np.linalg.norm(o, axis=-1, keepdims=True)   # 텍스처 y는 아래로 → 초록 채널(위가 +)은 부호 반대
tilt = np.degrees(np.arccos(np.clip(o[..., 2], -1, 1))); t0 = np.degrees(np.arccos(np.clip(n0[..., 2] / np.linalg.norm(n0, axis=-1), -1, 1)))
print("천 %.1f%% 장비 %.1f%% (단단한 판 %.1f%%, 가리개 %.1f%%)" % (cloth.mean() * 100, gear.mean() * 100, hard.mean() * 100, visor.mean() * 100))
print("밝기: 천 %.3f → %.3f, 장비 %.3f → %.3f" % (lum[cloth > 0.5].mean(), out.mean(-1)[cloth > 0.5].mean(), lum[cloth < 0.5].mean(), out.mean(-1)[cloth < 0.5].mean()))
print("매끄러움: 천 %.2f, 조끼 %.2f, 단단한 판 %.2f | 노멀 기울기 95%%: %.1f° → %.1f°" % (smo[cloth > 0.7].mean(), smo[(gear > 0.7) & (hard < 0.3)].mean(), smo[hard > 0.7].mean() if (hard > 0.7).any() else -1, np.percentile(t0, 95), np.percentile(tilt, 95)))
u8 = lambda a: np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)
os.makedirs(dst, exist_ok=True)
Image.fromarray(u8(out), "RGB").convert("RGBA").save(os.path.join(dst, N + "BaseColor.png"))
Image.fromarray(u8(m2), "RGBA").save(os.path.join(dst, N + "HDRPMask.png"))
Image.fromarray(u8(o * 0.5 + 0.5), "RGB").convert("RGBA").save(os.path.join(dst, N + "Normal.png"))
