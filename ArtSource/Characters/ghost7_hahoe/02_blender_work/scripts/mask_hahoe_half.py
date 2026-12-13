# 반쪽 탈(2026-12-13 밤, 사용자 선택). 부드러운 판 mask_hahoe.py · 날카로운 판 mask_hahoe_sharp.py는 비교용. 머리말은 부드러운 판에서 가져왔다.
# 2026-12-13 사용자 지시 "하회탈 특유의 느낌이살게 블랜더에서 만져": VARCO 마스크는 흰 판에 이목구비가 뭉개져 있다(마스크 면 ~200개뿐).
# → 마스크 면만 재질 "ghost7_head"로 떼어 정면 투영 UV를 주고, 하회 양반탈의 특징을 2048 텍스처(기본색·노멀·ORM)로 새긴다.
#   반달처럼 휜 웃는 눈(속에 하늘색 센서 빛), 먹으로 그린 굵은 아치 눈썹, 이마 주름 3줄, 눈꼬리 잔주름, 볼에서 입가로 흐르는 웃음 주름,
#   둥근 볼, 콧방울, 크게 웃는 입 = 따로 단 아래턱과 윗얼굴 사이 틈(양반탈의 분리된 턱) + 턱 이음 쇠못(로봇 경첩), 턱 주름 2줄,
#   오래된 오리나무 빛깔(누런 상아색, 결, 가장자리·홈 속 때), 닳은 곳은 밝게.
# 마스크 윤곽 밖(선택 면이지만 탈 밖)은 헬멧 금속색으로 칠한다 → 메시 선택과 무관하게 탈 윤곽이 깔끔한 타원.
# 사용(build_final.py 다음): blender -b --factory-startup --python mask_hahoe.py [-- --preview]
import bpy, os, sys, json, math, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
ROOT = os.path.dirname(os.path.dirname(HERE)); EXP = ROOT + "/05_final_export"; WORK = ROOT + "/02_blender_work"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
N = 2048
OUT = ARGS[ARGS.index("--out") + 1] if "--out" in ARGS else ROOT + "/03_renders_check"
NOSAVE = "--nosave" in ARGS            # 시험: blend·FBX·텍스처 원본을 건드리지 않고 OUT 폴더에만 쓴다
TEXDIR = OUT if NOSAVE else EXP + "/textures"
# 2026-12-13 밤 사용자 "하회탈 느낌더 살리고 거기서 오히려 색을 기존에 탈색깔에 맞추고 그거에 입색깔맞춰서 조화롭다는 걸로 신경써"
# 기존 탈 색 = 바르코 원래 모델의 탈 면 색(ghost7_base_color.png에서 잰 밝은 바탕: 평균 sRGB 0.764/0.686/0.593, 표준편차 약 0.07)
TAL_ORIG = (0.764, 0.686, 0.593)
# 2026-12-13 밤 사용자 "탈 색 조금 더 누렇게 나무 느낌 나게": 원래 색은 전신에서 흰 탈처럼 보여 동정과 겹친다 → 오래 쓴 오리나무 빛으로 조금 누렇고 어둡게
TAL = (0.72, 0.60, 0.43)
S0, S1, Z0, Z1 = -0.13, 0.13, 1.545, 1.785          # 투영 범위(m): u = (x - S0)/(S1 - S0), v = (z - Z0)/(Z1 - Z0)
LOG = {}

bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
body = bpy.data.objects["ghost7_body"]; me = body.data; arm = bpy.data.objects["Armature"]

# ---- 1) 마스크 면 고르기: 머리 뼈 면 중 얼굴 앞 타원 안
gi = body.vertex_groups["Head"].index
co = np.array([v.co[:] for v in me.vertices])
wh = np.array([next((g.weight for g in v.groups if g.group == gi), 0.0) for v in me.vertices])
sel = []
for p in me.polygons:
    vs = list(p.vertices); c = co[vs].mean(0)
    if wh[vs].mean() < 0.3 or c[1] > -0.03 or p.normal[1] > 0.25: continue
    if (c[0] / 0.100) ** 2 + ((c[2] - 1.660) / 0.122) ** 2 < 1.0: sel.append(p.index)   # 원래 밝은 면(z 1.549~1.762, x ±0.084)을 다 덮는다
LOG["mask_faces"] = len(sel)

# ---- 2) 재질 칸 "ghost7_head" + 정면 투영 UV
if "ghost7_head" not in [m.name for m in me.materials if m]:
    hm = bpy.data.materials.get("ghost7_head") or bpy.data.materials.new("ghost7_head")
    me.materials.append(hm)
hi = [m.name for m in me.materials].index("ghost7_head")
uvl = me.uv_layers.active.data
for i in sel:
    p = me.polygons[i]; p.material_index = hi
    for li in p.loop_indices:
        x, y, z = me.vertices[me.loops[li].vertex_index].co
        uvl[li].uv = ((x - S0) / (S1 - S0), (z - Z0) / (Z1 - Z0))

# ---- 3) 무늬(설계 좌표 s = x, z = 높이, m)
du = (S1 - S0) / N; dv = (Z1 - Z0) / N
s = S0 + (np.arange(N) + 0.5) * du; z = Z0 + (np.arange(N) + 0.5) * dv
Sg, Zg = np.meshgrid(s, z)          # [행 = v(아래→위), 열 = u]
A = np.abs(Sg)
rng = np.random.default_rng(7)
def smooth(x0, x1, x): t = np.clip((x - x0) / (x1 - x0), 0, 1); return t * t * (3 - 2 * t)
def band(dist, half, soft=0.0004):   # 1 안쪽 → 0 바깥
    return 1.0 - smooth(half - soft, half + soft, dist)
def curve(f, fp, s_lo, s_hi, half, sv=A, zv=Zg, cap=True):
    """z = f(s) 곡선의 띠(두께 half(s)), s 범위 밖은 끝을 둥글게. 반환: (안쪽 0~1, 중심선까지 거리)"""
    sc = np.clip(sv, s_lo, s_hi)
    d = np.abs(zv - f(sc)) / np.sqrt(1 + fp(sc) ** 2)
    out = np.where(sv < s_lo, s_lo - sv, np.where(sv > s_hi, sv - s_hi, 0.0))
    d = np.sqrt(d ** 2 + out ** 2)
    h = half(sc) if callable(half) else half
    return band(d, h), d
def noise(shape, scale_px, seed):
    g = np.random.default_rng(seed).standard_normal((shape[0] // scale_px + 3, shape[1] // scale_px + 3))
    from numpy import kron
    up = kron(g, np.ones((scale_px, scale_px)))[:shape[0], :shape[1]]
    # 상자 흐림 2번(부드럽게)
    for _ in range(2):
        k = scale_px
        c = np.cumsum(np.pad(up, ((0, 0), (k, 0)), mode="edge"), 1); up = (c[:, k:] - c[:, :-k]) / k
        c = np.cumsum(np.pad(up, ((k, 0), (0, 0)), mode="edge"), 0); up = (c[k:, :] - c[:-k, :]) / k
    return (up - up.mean()) / (up.std() + 1e-6)

H = np.zeros((N, N)); dark = np.zeros((N, N)); black = np.zeros((N, N)); cyan = np.zeros((N, N)); steel = np.zeros((N, N))

# 탈 윤곽(넓은 이마, 볼, 둥근 턱): 위 반지름 0.105, 아래 0.099, 옆 0.083
zc = 1.660
rz = np.where(Zg > zc, 0.106, 0.108)
rx = 0.083 + 0.004 * smooth(1.60, 1.70, Zg) - 0.012 * smooth(1.62, 1.565, Zg)     # 턱 쪽은 좁게
e = np.sqrt((Sg / rx) ** 2 + ((Zg - zc) / rz) ** 2)
inside = 1.0 - smooth(0.985, 1.0, e)
H += 0.0025 * smooth(1.0, 0.80, e)                     # 가장자리로 갈수록 얇아지는 판
rim = smooth(0.90, 0.995, e) * inside                  # 가장자리 때

# 볼(둥글게 솟음)·이마·코
for sg in (-1, 1):
    H += 0.0022 * np.exp(-(((Sg - sg * 0.045) / 0.016) ** 2 + ((Zg - 1.652) / 0.016) ** 2))
H += 0.0012 * np.exp(-((Sg / 0.035) ** 2 + ((Zg - 1.745) / 0.02) ** 2))
nose = np.exp(-((Sg / 0.010) ** 2)) * smooth(1.70, 1.66, Zg) * smooth(1.628, 1.642, Zg)
H += 0.005 * nose * (1 + 0.5 * np.exp(-((Zg - 1.643) / 0.008) ** 2))
for sg in (-1, 1):  # 콧방울·콧구멍
    H += 0.0018 * np.exp(-(((Sg - sg * 0.011) / 0.006) ** 2 + ((Zg - 1.640) / 0.005) ** 2))
    nos = np.exp(-(((Sg - sg * 0.0085) / 0.0032) ** 2 + ((Zg - 1.6355) / 0.0019) ** 2))
    pass   # 2026-12-13 사용자 "콧구멍도 없애" → 콧구멍을 칠하지도 파지도 않는다

# ==== 2026-12-13 반쪽 탈(사용자 선택 "반쪽 탈": 위는 하회탈, 아래는 기계 턱 장갑) ====
# "촌티" 지적(그린 선이 만화 같음) → 그리는 선을 쓰지 않는다. 입체(노멀)·재질 차이·홈 속 그늘로만 이목구비를 드러낸다.
SOFT = 0.00035
def seg(x0, z0, x1, z1, w):
    """선분을 따라가는 부드러운 홈(양끝은 서서히 사라짐)"""
    dx, dz = x1 - x0, z1 - z0; t = np.clip(((Sg - x0) * dx + (Zg - z0) * dz) / (dx * dx + dz * dz), 0, 1)
    return np.exp(-(np.hypot(Sg - (x0 + t * dx), Zg - (z0 + t * dz)) / w) ** 2) * np.sin(np.pi * np.clip(t, 0.03, 0.97)) ** 0.6
def lens(center, th, zv=Zg, soft=SOFT):
    return np.clip((th / 2 - np.abs(zv - center)) / soft + 0.5, 0, 1) * np.clip(th / soft, 0, 1)
def gauss_curve(fz, s_lo, s_hi, width, sv=Sg):
    """z = fz(s) 곡선을 따라가는 부드러운 가우스 띠(양끝은 서서히 사라짐)"""
    sc = np.clip(sv, s_lo, s_hi); fade = np.exp(-(((sv - sc) / (width * 2.5)) ** 2))
    span = s_hi - s_lo; tt = (sc - s_lo) / span; endfade = np.sin(np.pi * np.clip(tt, 0, 1)) ** 0.5
    return np.exp(-((Zg - fz(sc)) / width) ** 2) * fade * endfade

# 경계선(2026-12-13 사용자 "볼은 탈로 가려서 안보이면 좋겠어"): 탈이 볼까지 덮고, 입·턱만 아래로 드러난다.
# 가운데는 윗입술 바로 위(코 밑), 입꼬리를 지나면 턱 옆으로 깊게 내려간다(뒤집힌 U).
zcut = 1.6135 - 0.060 * np.clip((A - 0.026) / 0.035, 0, 1) ** 1.6
upper = np.clip((Zg - zcut) / 0.0004 + 0.5, 0, 1)
lower = 1 - upper
dcut = (Zg - zcut) / np.sqrt(1 + (0.060 * 1.6 / 0.035 * np.clip((A - 0.026) / 0.035, 0, 1) ** 0.6) ** 2)   # 경계까지 대략 수직 거리(위 +)
# 탈 가장자리 두께(사용자 "탈 가장자리 두께"): 위 판이 두껍게 얹히고 가장자리가 둥글게 말린다, 아래 피부엔 닿는 그늘
H += 0.0016 * upper
H += 0.0010 * np.exp(-((dcut - 0.0016) / 0.0012) ** 2) * upper
H += 0.0008 * np.exp(-((e - 0.972) / 0.010) ** 2)                      # 바깥 둘레도 말린 테
gap = np.exp(-(np.clip(-dcut, 0, None) / 0.0022) ** 1.2) * lower        # 탈 밑 피부의 닿는 그늘
lipedge = np.exp(-((dcut - 0.0008) / 0.0007) ** 2) * upper              # 가장자리 닳아 밝은 테

# ---- 위: 하회 양반탈(입체로만) + 섬뜩한 웃음(신암행어사·샤코 탈의 분위기만: 깊고 검은 눈구멍, 크게 솟은 광대, 입을 감싸는 웃음 주름)
hollow = np.zeros((N, N))
for sg in (-1, 1):
    H += 0.0046 * np.exp(-(((Sg - sg * 0.046) / 0.019) ** 2 + ((Zg - 1.646) / 0.016) ** 2)) * upper   # 하회탈 둥근 광대
    H += 0.0018 * np.exp(-(((Sg - sg * 0.050) / 0.016) ** 2 + ((Zg - 1.615) / 0.020) ** 2)) * upper   # 아래 볼살(탈이 덮음)
    c0 = sg * 0.0345; hw = 0.0250; EYE_ARC = 0.0095
    t = (Sg - c0) / hw; q = np.clip(1 - t ** 2, 0, 1)
    ctr = 1.6820 + EYE_ARC * q
    hole = np.where(np.abs(t) < 1, lens(ctr, 0.0054 * q ** 0.9, soft=0.0005), 0)
    H -= 0.0075 * hole
    black = np.maximum(black, hole * 0.98)
    cyan = np.maximum(cyan, np.where(np.abs(t) < 0.75, lens(ctr + 0.0005 * q, 0.0013 * q ** 1.2, soft=0.0003), 0))
    # 눈구멍 둘레 깊은 그늘(칠이 아니라 오목하게 판 그늘)
    hl = np.where(np.abs(t) < 1.35, lens(ctr, 0.0054 * q ** 0.9 + 0.0085 * np.clip(1 - (t / 1.35) ** 2, 0, 1) ** 0.8, soft=0.0028), 0)
    H -= 0.0020 * hl; hollow = np.maximum(hollow, hl)
    # 하회탈 눈두덩 융기(눈 위로 둥글게 솟은 살)
    H += 0.0024 * np.exp(-((Zg - (ctr + 0.0072 + 0.0010 * q)) / 0.0032) ** 2) * np.clip(1 - (t / 1.25) ** 2, 0, 1) * upper
    # 눈 밑 웃음 살(두 겹)과 홈
    for k, dz in enumerate((-0.0100, -0.0170)):
        g = gauss_curve(lambda ss, c0=c0, dz=dz: 1.6820 + dz + 0.0080 * np.clip(1 - ((ss - c0) / 0.026) ** 2, 0, 1), c0 - 0.022, c0 + 0.023, 0.0013)
        H -= (0.0016, 0.0010)[k] * g * upper
        # 눈 밑 살: 웃어서 불룩하게 밀려 올라온 살(하회탈의 눈 밑 주머니)
        H += (0.0022, 0.0010)[k] * gauss_curve(lambda ss, c0=c0, dz=dz: 1.6820 + dz + 0.0042 + 0.0080 * np.clip(1 - ((ss - c0) / 0.026) ** 2, 0, 1), c0 - 0.020, c0 + 0.021, 0.0030) * upper
    # 입을 감싸는 웃음 주름(콧방울 옆 → 탈 가장자리, 입꼬리 바깥)
    tt = np.linspace(0, 1, 300); px_ = sg * (0.0175 + 0.0150 * tt + 0.004 * np.sin(np.pi * tt)); pz_ = 1.6440 - 0.0300 * tt
    m = (Sg * sg > 0.010) & (Sg * sg < 0.045) & (Zg > 1.600) & (Zg < 1.650)
    idx = np.where(m); pts = np.stack([Sg[idx], Zg[idx]], 1); dmin = np.full(len(pts), 1.0)
    for j in range(300): dmin = np.minimum(dmin, np.hypot(pts[:, 0] - px_[j], pts[:, 1] - pz_[j]))
    g = np.zeros((N, N)); g[idx] = np.exp(-(dmin / 0.0022) ** 2)
    H -= 0.0032 * g * upper
    g2 = np.zeros((N, N)); g2[idx] = np.exp(-((dmin - 0.0046) / 0.0030) ** 2) * (Sg[idx] * sg > np.interp(Zg[idx], pz_[::-1], (px_ * sg)[::-1]))
    H += 0.0012 * g2 * upper                                             # 주름 바깥으로 밀려 솟은 볼살
    # 눈썹: 융기 + 짙은 옻칠(부드러운 가장자리), 끝은 하회탈처럼 아래로
    tb = (A - 0.009) / 0.058
    side = (Sg * sg) > 0
    bc = 1.7090 + 0.0115 * np.sin(np.pi * np.clip(tb, 0, 1)) - 0.0035 * np.clip(tb, 0, 1)
    bth = 0.0108 * np.clip(np.sin(np.pi * np.clip(tb, 0, 1)), 0, 1) ** 0.45
    brow = np.where(side & (tb > 0) & (tb < 1), lens(bc, bth, soft=0.0016), 0)
    browh = np.where(side & (tb > -0.05) & (tb < 1.05), np.exp(-((Zg - bc) / 0.0045) ** 2) * np.clip(np.sin(np.pi * np.clip(tb, 0, 1)), 0, 1) ** 0.5, 0)
    H += 0.0026 * browh
    dark = np.maximum(dark, brow * 0.97 * smooth(0.0, 0.15, tb) * smooth(1.0, 0.90, tb))   # 양끝은 서서히 옅어진다(뚝 끊기지 않게)
    # 미간 주름(세로 두 줄, 위로 살짝 벌어짐)과 눈꼬리에서 퍼지는 웃음 주름 세 줄
    H -= 0.0013 * seg(sg * 0.0042, 1.6985, sg * 0.0060, 1.7165, 0.0012) * upper
    xc_ = c0 + sg * hw * 0.97; zc_ = 1.6825
    for ang, ln, dp in ((30, 0.016, 0.0011), (6, 0.018, 0.0013), (-20, 0.015, 0.0010)):
        ca, sa = math.cos(math.radians(ang)), math.sin(math.radians(ang))
        H -= dp * seg(xc_ + sg * 0.0030 * ca, zc_ + 0.0030 * sa, xc_ + sg * ln * ca, zc_ + ln * sa - 0.0015, 0.0011) * upper
for k, zk in enumerate((1.7320, 1.7430, 1.7540)):
    w_ = 0.050 - 0.007 * k
    H -= 0.0020 * gauss_curve(lambda ss, zk=zk, w_=w_: zk + 0.0060 * np.clip(1 - (ss / w_) ** 2, 0, 1), -w_, w_, 0.0019)
    H += 0.0008 * gauss_curve(lambda ss, zk=zk, w_=w_: zk - 0.0052 + 0.0060 * np.clip(1 - (ss / w_) ** 2, 0, 1), -w_, w_, 0.0030)   # 주름 사이 둥근 살
H += 0.0015 * np.exp(-((Sg / 0.008) ** 2)) * smooth(1.70, 1.665, Zg) * smooth(1.630, 1.645, Zg)   # 콧대(콧구멍 없음)

# ---- 아래: 로봇 피부의 입·턱(사람 입 모양, 탈과 이어지지 않음)
skin_m = lower * inside
xm = Sg / 0.0215
ul_top = 1.6088 + 0.0016 * np.exp(-((np.abs(Sg) - 0.0045) / 0.0040) ** 2) - 0.0030 * xm ** 2
ml = 1.6030 - 0.0010 * xm ** 2
ll_bot = 1.5975 + 0.0025 * xm ** 2
inl = np.clip(1 - xm ** 2, 0, 1) ** 0.35
upper_lip = np.clip((ul_top - Zg) / 0.0006 + 0.5, 0, 1) * np.clip((Zg - ml) / 0.0004 + 0.5, 0, 1) * inl
lower_lip = np.clip((ml - Zg) / 0.0004 + 0.5, 0, 1) * np.clip((Zg - ll_bot) / 0.0009 + 0.5, 0, 1) * inl
lips = np.clip(upper_lip + lower_lip, 0, 1) * skin_m
H += 0.0007 * lower_lip * np.clip(1 - ((Zg - (ml + ll_bot) / 2) / 0.003) ** 2, 0, 1) + 0.0004 * upper_lip
mline = np.exp(-((Zg - ml) / 0.00045) ** 2) * np.clip(1 - (np.abs(Sg) / 0.0235) ** 2, 0, 1) ** 0.5 * skin_m
H -= 0.0006 * mline
for sg in (-1, 1):
    H -= 0.0005 * np.exp(-(((Sg - sg * 0.023) / 0.0025) ** 2 + ((Zg - ml + 0.0005) / 0.0022) ** 2)) * skin_m
H -= 0.0006 * np.exp(-((Sg / 0.010) ** 2 + ((Zg - 1.5915) / 0.0022) ** 2)) * skin_m
H += 0.0010 * np.exp(-((Sg / 0.016) ** 2 + ((Zg - 1.5800) / 0.0090) ** 2)) * skin_m
# 로봇 피부 표시: 턱 밑 가로 이음 한 줄만(아주 얇게), 입술은 사람 모양 그대로
seamz = np.exp(-((Zg - 1.5665 - 0.010 * (Sg / 0.03) ** 2) / 0.00035) ** 2) * np.clip(1 - (Sg / 0.030) ** 2, 0, 1) * skin_m
seamz *= 0   # 턱 밑 이음선은 두 번째 입처럼 보여 뺐다(21:5x 사진)
# ---- 2026-12-13 사용자 "입과 턱을 기계지만 플라스틱같은 느낌을 지우고 무거운 느낌": 주조한 청동 턱판
castn = 0.55 * noise((N, N), 3, 51) + 0.45 * noise((N, N), 9, 52)
H += 0.00007 * castn * skin_m                                         # 주물 표면의 잔 요철
pit = smooth(1.9, 2.6, noise((N, N), 5, 53)) * skin_m; H -= 0.00030 * pit      # 주물 기포 자국
scr = np.zeros((N, N)); srng = np.random.default_rng(61)
for _ in range(16):                                                   # 쓰다 생긴 가는 긁힘
    x0 = srng.uniform(-0.040, 0.040); z0 = srng.uniform(1.560, 1.606); a_ = math.radians(srng.uniform(-35, 35) + (90 if srng.random() < 0.3 else 0)); ln = srng.uniform(0.004, 0.012)
    scr = np.maximum(scr, seg(x0, z0, x0 + ln * math.cos(a_), z0 + ln * math.sin(a_), 0.00016) * srng.uniform(0.4, 1.0))
scr *= skin_m; H -= 0.00010 * scr
rivet = np.zeros((N, N)); rivring = np.zeros((N, N)); jseam = np.zeros((N, N))
for sg in (-1, 1):
    for x0, z0 in ((0.0405, 1.5890), (0.0335, 1.5775)):               # 턱 양옆 경첩 자리 리벳
        r_ = np.hypot(Sg - sg * x0, Zg - z0)
        rivet = np.maximum(rivet, np.clip(1 - (r_ / 0.00225) ** 2, 0, 1) ** 0.5); rivring = np.maximum(rivring, np.exp(-((r_ - 0.0029) / 0.00055) ** 2))
    jseam = np.maximum(jseam, seg(sg * 0.0275, 1.5950, sg * 0.0215, 1.5600, 0.00050))      # 턱판 이음선(입꼬리 아래에서 시작해 턱 밑으로)
rivet *= skin_m; rivring *= skin_m; jseam *= 0   # 이음선은 금 간 자국처럼 보여 뺐다(5차)
H += 0.0013 * rivet - 0.00035 * rivring - 0.00065 * jseam
H -= 0.0009 * mline; H += 0.00045 * lips                                                   # 입 틈은 주조한 판의 홈처럼 조금 더 깊게

# ---- 3.5) 낡음(2026-12-13 밤 사용자 "더 낡게 해"): 나무가 마르며 생긴 잔금 — 짧고 가늘고 불규칙하게(그린 선처럼 보이지 않게)
crack = np.zeros((N, N)); crng = np.random.default_rng(23)
for x0, z0, ang0, ln in ((-0.031, 1.768, -96, 0.019), (0.047, 1.752, -84, 0.014), (-0.071, 1.672, -100, 0.016), (0.064, 1.636, -78, 0.012),
                         (-0.052, 1.612, -92, 0.010), (0.019, 1.729, -88, 0.008), (0.006, 1.779, -93, 0.011), (0.072, 1.700, -86, 0.009), (-0.012, 1.655, -95, 0.006)):
    n_ = int(ln / 0.0002); ang = math.radians(ang0) + np.cumsum(crng.standard_normal(n_) * 0.09)
    px_ = x0 + np.cumsum(np.cos(ang) * 0.0002); pz_ = z0 + np.cumsum(np.sin(ang) * 0.0002)
    wd = 0.00020 * np.sin(np.pi * np.linspace(0.02, 0.98, n_)) ** 0.7 * (0.6 + 0.4 * crng.random(n_))      # 가운데가 가장 넓고 끝은 사라진다
    i0, i1 = max(int((pz_.min() - Z0) / dv) - 12, 0), min(int((pz_.max() - Z0) / dv) + 12, N); j0, j1 = max(int((px_.min() - S0) / du) - 12, 0), min(int((px_.max() - S0) / du) + 12, N)
    sx = Sg[i0:i1, j0:j1]; sz = Zg[i0:i1, j0:j1]; best = np.zeros_like(sx)
    for k in range(n_): best = np.maximum(best, np.exp(-(((sx - px_[k]) ** 2 + (sz - pz_[k]) ** 2) / wd[k] ** 2)))
    crack[i0:i1, j0:j1] = np.maximum(crack[i0:i1, j0:j1], best)
crack *= upper * inside
H -= 0.00055 * crack

# ---- 4) 색: 위 = 누런 오리나무 하회탈(옻칠, 홈 속 짙은 때), 아래 = 서늘한 회색 인조 피부
grain = noise((N, N), 3, 11) * 0.5 + noise((N, N), 24, 12) * 0.5
streak = np.repeat(noise((1, N * 1), 2, 13)[:1], N, 0) * 0.6 + noise((N, N), 64, 14) * 0.4
blot = noise((N, N), 90, 15)
# 굵은 결(2026-12-13 사용자 "나무느낌을 더 살리고"): 판재의 나이테 흐름 — 아래에서 올라와 이마에서 아치로 닫힌다
wx = Sg + 0.0050 * noise((N, N), 260, 41) + 0.0005 * noise((N, N), 60, 42) + 0.008
wz = (Zg - 1.50) * 0.125 + 0.0030 * noise((N, N), 300, 43)
ph = np.hypot(wx, wz) / 0.0052 + 0.22 * noise((N, N), 200, 44)
fr = ph - np.floor(ph)
ring = smooth(0.30, 0.86, fr) * (1 - smooth(0.90, 1.0, fr))            # 0 봄결(밝고 무름) → 1 여름결(짙고 단단함), 끝에서 부드럽게 돌아옴
ring *= 0.75 + 0.25 * np.clip(noise((N, N), 120, 45), -1, 1)
fib = noise((N, N), 2, 46)                                             # 세로로 긴 잔 섬유
c_ = np.cumsum(np.pad(fib, ((30, 30), (0, 0)), mode="wrap"), 0); fib = c_[60:] - c_[:-60]; fib = fib / (fib.std() + 1e-6)
H -= (0.00011 * (1 - ring) + 0.000030 * fib) * upper * inside * (1 - np.clip(dark, 0, 1))
Hs = H.copy()
for _ in range(3):
    Hs = (np.roll(Hs, 6, 0) + np.roll(Hs, -6, 0) + np.roll(Hs, 6, 1) + np.roll(Hs, -6, 1) + Hs) / 5
cav = np.clip((Hs - H) / 0.0012, 0, 1)
wear = np.clip((H - Hs) / 0.0012, 0, 1)
def bx(a, k):                           # 상자 흐림 2번(넓은 흐림)
    for _ in range(2):
        c = np.cumsum(np.pad(a, ((0, 0), (k, k)), mode="edge"), 1); a = (c[:, 2 * k:] - c[:, :-2 * k]) / (2 * k)
        c = np.cumsum(np.pad(a, ((k, k), (0, 0)), mode="edge"), 0); a = (c[2 * k:, :] - c[:-2 * k, :]) / (2 * k)
    return a
Hw = bx(H, 34)                          # 약 4mm 넓이로 본 들어간 곳·솟은 곳 → 멀리서도 보이는 때와 닳음
cavB = np.clip((Hw - H) / 0.0014, 0, 1); wearB = np.clip((H - Hw) / 0.0016, 0, 1)
n40 = noise((N, N), 40, 31); n140 = noise((N, N), 140, 32); n12 = noise((N, N), 12, 33); n30 = noise((N, N), 30, 34)
grime = np.clip(0.80 * cavB + 0.55 * cav, 0, 1) * (0.85 + 0.15 * np.clip(n40, -1, 1))                    # 홈 속에 앉은 짙은 갈색 때·그을음
rimg = smooth(0.84, 0.99, e) * np.clip(0.80 + 0.20 * n140 + 0.08 * n40, 0.4, 1.1) * (1 - 0.35 * smooth(1.705, 1.745, Zg)) * (1 - 0.6 * np.clip(0.80 * cavB + 0.55 * cav, 0, 1))                        # 가장자리 테두리의 때(불규칙하게)
stain = np.zeros((N, N))                # 큰 얼룩(손때·물 자국), 좌우가 다르게
for x0, z0, r0, a0 in ((-0.040, 1.737, 0.019, 1.0), (0.051, 1.703, 0.014, 0.8), (0.031, 1.622, 0.016, 0.9), (-0.057, 1.640, 0.015, 0.7), (0.004, 1.762, 0.022, 0.5)):
    rr = np.hypot((Sg - x0) * (1 + 0.25 * np.clip(n140, -1, 1)), Zg - z0) / r0 + 0.25 * n40
    stain += a0 * (np.exp(-rr ** 2 * 1.3) * 0.75 + 0.5 * np.exp(-((rr - 1.0) / 0.10) ** 2))              # 속은 옅고 물 자국 테가 조금 진하다
stain = np.clip(stain, 0, 1.2)
chip = smooth(0.75, 1.25, n40 + 0.5 * n12) * smooth(0.82, 0.93, e) * (1 - smooth(0.985, 1.0, e))          # 가장자리 몇 곳: 칠이 벗겨져 결이 드러난 자국
chip = np.maximum(chip, smooth(1.0, 1.5, n30 + 0.4 * n12) * wearB * 0.8)
polc = np.clip(np.exp(-(((Sg - 0.047) / 0.019) ** 2) - ((Zg - 1.648) / 0.016) ** 2) + 0.75 * np.exp(-(((Sg + 0.045) / 0.016) ** 2) - ((Zg - 1.645) / 0.014) ** 2)
               + 0.7 * np.exp(-(((Sg + 0.006) / 0.034) ** 2) - ((Zg - 1.748) / 0.018) ** 2) + np.exp(-(Sg / 0.008) ** 2) * smooth(1.70, 1.675, Zg) * smooth(1.628, 1.640, Zg), 0, 1) * (1 - cavB) * (0.8 + 0.2 * np.clip(n40, -1, 1))   # 오래 만져 닳은 곳(좌우 다르게)
wood = np.array(TAL)[None, None, :] * (1 + 0.025 * grain[..., None] + 0.040 * streak[..., None] + 0.045 * blot[..., None] + 0.020 * n140[..., None])
rk = (0.115 + 0.11 * np.clip(polc + wearB, 0, 1)) * (1 - 0.5 * np.clip(0.80 * cavB + 0.55 * cav, 0, 1))      # 솟아 닳은 곳은 결이 더 드러나고 홈 속은 칠에 묻힌다
wood = wood * np.array([0.93, 0.875, 0.77]) * (1 - (rk * (ring - 0.35))[..., None] * np.array([0.85, 1.0, 1.25])) * (1 + 0.030 * np.clip(fib, -2, 2)[..., None])   # 기존 탈 색, 결은 은은하게
patina = np.array([0.30, 0.20, 0.12])
wood = wood * (1 - 0.6 * cav[..., None]) + patina * 0.6 * cav[..., None] * 0      # 홈 속은 어둡게
bare = np.array([0.80, 0.70, 0.53])[None, None, :] * (1 + 0.05 * grain[..., None] + 0.06 * streak[..., None] - 0.22 * (ring - 0.35)[..., None] * np.array([0.85, 1.0, 1.25]))   # 칠이 벗겨져 드러난 밝은 나무(결이 더 뚜렷)
wood = wood * (1 - 0.55 * polc[..., None]) + bare * 0.55 * polc[..., None]
wood = wood * (1 - 0.85 * np.clip(chip, 0, 1)[..., None]) + bare * 0.85 * np.clip(chip, 0, 1)[..., None]
wood = wood * (1 - stain[..., None] * np.array([0.13, 0.17, 0.23]) * 0.22)   # 큰 얼룩은 아주 은은하게만
gfore = 1 - 0.20 * smooth(1.715, 1.745, Zg)                             # 이마 위쪽은 때를 한 단계 덜어 얼룩덜룩하지 않게
wood = wood * (1 - (grime * gfore)[..., None] * np.array([0.54, 0.645, 0.77])) * (1 + 0.10 * wear[..., None])
wood = wood * (1 - np.clip(rimg, 0, 1)[..., None] * np.array([0.46, 0.56, 0.68]))
wood = wood * (1 - 0.62 * crack[..., None])
wood = wood * (1 - 0.55 * hollow[..., None])                       # 눈구멍 둘레 깊은 그늘
for sg in (-1, 1):                                                   # 광대 위 옅은 붉은 기(하회탈 볼 연지 흔적)
    wood = wood * (1 + 0.035 * np.exp(-(((Sg - sg * 0.047) / 0.016) ** 2 + ((Zg - 1.646) / 0.012) ** 2))[..., None] * np.array([1.0, -0.4, -0.8]))
wood = wood * (1 + 0.25 * lipedge[..., None])
lacq = np.array([0.045, 0.036, 0.034]); dark = dark * np.clip(1 - 0.24 * smooth(-0.2, 1.8, n30 + 0.35 * n12) - 0.12 * smooth(-1.0, 1.0, n140) - 0.20 * wear, 0.30, 1)   # 눈썹 옻칠도 군데군데 닳아 바탕이 비친다
wood = wood * (1 - dark[..., None]) + lacq * dark[..., None]
MET = np.array([0.365, 0.272, 0.185]); METW = np.array([0.68, 0.54, 0.36]); PAT = np.array([0.055, 0.047, 0.040]); RUST = np.array([0.215, 0.125, 0.075])   # 짙은 청동 / 닳아 드러난 밝은 청동 / 오목한 곳 검은 때 / 붉은 녹
LOG['metal_srgb'] = MET.tolist(); LOG['metal_worn_srgb'] = METW.tolist()
jedge = smooth(0.87, 0.96, e) * lower
bedge = np.exp(-((-dcut - 0.0048) / 0.0022) ** 2) * lower                # 탈 경계 바로 아래 테두리 띠(판 윤곽)
chinw = np.exp(-((Sg / 0.021) ** 2 + ((Zg - 1.577) / 0.010) ** 2)) * lower   # 턱 끝 둥근 면
mwear = np.clip(1.5 * wear + 0.8 * wearB + 0.9 * jedge + 0.65 * bedge + 0.45 * chinw, 0, 1) * (0.60 + 0.40 * smooth(-0.9, 0.7, n30 + 0.4 * n12)) * (1 - gap)
mwear = np.clip(mwear + 0.85 * rivet ** 1.5, 0, 1)                       # 리벳 머리는 밝게 닳았다
mcav = np.clip(0.9 * cav + 0.45 * cavB + 0.80 * gap + 0.9 * jseam + 0.8 * rivring + 0.8 * pit + 0.55 * mline, 0, 1)
rustm = smooth(0.5, 1.7, n140 + 0.5 * n40) * 0.45 * (1 - mwear) * np.clip(0.15 + 1.2 * cavB + cav, 0, 1)   # 녹은 오목한 곳에만
skin = MET[None, None, :] * (1 + 0.07 * np.clip(n40, -2, 2)[..., None] + 0.06 * blot[..., None] + 0.05 * np.clip(castn, -2, 2)[..., None])
skin = skin * (1 - rustm[..., None]) + RUST * rustm[..., None]
lipc = MET * np.array([0.74, 0.74, 0.76]); LOG['lip_srgb'] = lipc.round(3).tolist(); skin = skin * (1 - 0.7 * lips[..., None]) + lipc * 0.7 * lips[..., None]   # 입술: 주조된 입 모양, 금속보다 살짝 어둡게(붉은 기 없이)
skin = skin * (1 - 0.70 * mwear[..., None]) + METW * 0.70 * mwear[..., None]
skin = skin * (1 + 0.35 * scr[..., None])
skin = skin * (1 - 0.82 * mcav[..., None]) + PAT * 0.82 * mcav[..., None]
col = wood * upper[..., None] + skin * lower[..., None]
ink = np.array([0.015, 0.012, 0.012]); col = col * (1 - black[..., None]) + ink * black[..., None]
cy = np.array([0.20, 0.88, 1.0]); col = col * (1 - cyan[..., None]) + cy * cyan[..., None]
helmet = np.array([0.105, 0.11, 0.118]) * (1 + 0.03 * grain[..., None])
col = col * inside[..., None] + helmet * (1 - inside[..., None])
col = np.clip(col, 0, 1)
skinmask = lower * inside

# ORM: R 가림, G 거칠기(옻칠한 나무 0.55, 홈 0.8, 쇠 0.3, 헬멧 0.42), B 금속(쇠·헬멧)
ao = np.clip(1 - 0.5 * cav - 0.3 * cavB - 0.5 * black * (1 - cyan) - 0.45 * gap, 0.2, 1)
polish = np.clip(np.exp(-((np.abs(Sg) - 0.046) / 0.020) ** 2 - ((Zg - 1.646) / 0.017) ** 2) + 0.8 * np.exp(-(Sg / 0.036) ** 2 - ((Zg - 1.748) / 0.020) ** 2) + np.exp(-(Sg / 0.009) ** 2) * smooth(1.705, 1.68, Zg) * smooth(1.628, 1.642, Zg), 0, 1)   # 손때로 반들거리는 곳: 광대·이마·콧대
rough = (0.53 + 0.22 * cav + 0.08 * grain * 0.3 + 0.035 * (0.5 - ring) - 0.15 * polish * (1 - cav) - 0.08 * wear + 0.14 * grime + 0.10 * np.clip(rimg, 0, 1) + 0.10 * np.clip(chip, 0, 1) + 0.05 * stain) * (1 - steel) + (0.42 - 0.10 * wear) * steel   # 위 무광 옻칠
rough = rough * (1 - skinmask) + np.clip(0.44 + 0.04 * np.clip(n40, -1, 1) + 0.03 * np.clip(castn, -1, 1) - 0.07 * mwear + 0.24 * mcav + 0.14 * rustm - 0.06 * scr, 0.36, 0.88) * skinmask   # 아래: 주조 청동(반광, 닳은 모서리만 조금 더 반들)
rough = rough * inside + 0.42 * (1 - inside)
metal = np.clip(steel + 0.75 * (1 - inside) + np.clip(0.86 + 0.06 * mwear - 0.45 * mcav - 0.50 * rustm, 0.3, 0.92) * skinmask, 0, 1)   # 턱판은 금속(때·녹 앉은 곳은 덜)

# 노멀(접선 공간, +u = +x, +v = +z): n = normalize(-dH/ds, -dH/dz, 1)
Hb = H.copy()
Hb = (Hb + np.roll(Hb, 1, 0) + np.roll(Hb, -1, 0) + np.roll(Hb, 1, 1) + np.roll(Hb, -1, 1)) / 5
gz, gs = np.gradient(Hb, dv, du)
nx, ny = -gs * 1.0, -gz * 1.0
nn = np.sqrt(nx ** 2 + ny ** 2 + 1); nrm = np.stack([nx / nn, ny / nn, 1 / nn], -1)

def save(name, rgb, srgb):
    # 값은 파일에 들어갈 그대로(0~1) 넣는다. 생성 이미지는 값을 넣은 뒤 색 공간을 바꾸면 새로 만들어져 검게 된다 → 색 공간은 만들 때 정하고 그 뒤엔 건드리지 않는다
    old = bpy.data.images.get(name)
    if old: bpy.data.images.remove(old)
    img = bpy.data.images.new(name, N, N, alpha=False, float_buffer=False, is_data=not srgb)
    a = np.concatenate([np.clip(rgb, 0, 1), np.ones((N, N, 1))], -1).astype(np.float32)
    img.pixels.foreach_set(a.ravel())
    img.filepath_raw = f"{TEXDIR}/{name}.png"; img.file_format = 'PNG'
    img.save()
    img.source = 'FILE'; img.reload()
    return img
# col은 "보이는 색"(sRGB 감각)으로 설계했다 → 선형으로 바꿔 넘기면 save가 다시 sRGB로 저장
ib = save("ghost7_head_base_color", col, True)
inn = save("ghost7_head_normal", nrm * 0.5 + 0.5, False)
io = save("ghost7_head_orm", np.stack([ao, rough, metal], -1), False)
LOG["texture"] = N

# ---- 5) 미리보기·내보내기용 재질 노드
hm = me.materials[hi]; hm.use_nodes = True; nt = hm.node_tree; nt.nodes.clear()
out = nt.nodes.new("ShaderNodeOutputMaterial"); bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(bsdf.outputs[0], out.inputs[0])
tb = nt.nodes.new("ShaderNodeTexImage"); tb.image = ib; nt.links.new(tb.outputs[0], bsdf.inputs["Base Color"])
to = nt.nodes.new("ShaderNodeTexImage"); to.image = io; sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(to.outputs[0], sep.inputs[0])
nt.links.new(sep.outputs[1], bsdf.inputs["Roughness"]); nt.links.new(sep.outputs[2], bsdf.inputs["Metallic"])
tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = inn; nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], bsdf.inputs["Normal"])
bsdf.inputs["Emission Strength"].default_value = 0.0

LOG["tal_srgb"] = list(TAL); LOG["tal_orig_srgb"] = list(TAL_ORIG)
if not NOSAVE: bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
# ---- 6) 내보내기(build_final.py와 같은 설정)
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0)
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='DESELECT')
exp_objs = [arm, body, bpy.data.objects["ghost7_sheathHilt"]] + ([bpy.data.objects["ghost7_bokgeon"]] if bpy.data.objects.get("ghost7_bokgeon") else [])   # 복건도 함께
for o in exp_objs: o.select_set(True)
bpy.context.view_layer.objects.active = arm
LOG["materials"] = [m.name for m in me.materials]; LOG["exported"] = [o.name for o in exp_objs]
if not NOSAVE:
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    json.dump(LOG, open(WORK + "/mask_hahoe_half_log.json", "w"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))

if "--preview" in ARGS:                   # 복건 미리보기(fit_bokgeon.py)와 같은 조명·노출
    from mathutils import Vector
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 64; sc.cycles.use_denoising = True
    sc.render.resolution_x = 700; sc.render.resolution_y = 800
    try: sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception as ex: print("##look", ex)
    sc.view_settings.exposure = -1.2
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.5, 0.52, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.5
    def light(name, loc, energy):
        l = bpy.data.lights.new(name, 'AREA'); l.energy = energy; l.size = 1.0
        o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
        o.rotation_euler = (Vector((0, 0, 1.6)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    light("k", (-0.9, -1.3, 2.2), 150); light("f", (1.0, -1.0, 1.7), 60); light("r", (0.4, 1.3, 2.1), 50)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 60
    VIEWS = ARGS[ARGS.index("--views") + 1].split(",") if "--views" in ARGS else None
    def shot(tag, az, el=0.05, dist=1.3, tz=1.58):
        if VIEWS and tag not in VIEWS: return
        t = Vector((0, 0.0, tz)); a = math.radians(az)
        cam.location = t + Vector((math.sin(a) * dist, -math.cos(a) * dist, el))
        cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{OUT}/mask_half_{tag}.png"; bpy.ops.render.render(write_still=True)
    for tag, az in (("front", 0), ("34", 40), ("side", 90)): shot(tag, az)
    shot("faceclose", 20, el=0.0, dist=0.75, tz=1.66)
    shot("jawclose", 22, el=-0.02, dist=0.42, tz=1.598); shot("frontclose", 0, el=0.0, dist=0.62, tz=1.665); shot("sideclose", 62, el=0.0, dist=0.62, tz=1.665)
