# 날카로운 암살자 판(2026-12-13 밤). 부드러운 판은 mask_hahoe.py. 아래 머리말은 부드러운 판에서 그대로 가져왔다.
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
rx = 0.083 + 0.004 * smooth(1.60, 1.70, Zg) - 0.017 * smooth(1.63, 1.56, Zg)     # 턱 쪽은 좁게
e = np.sqrt((Sg / rx) ** 2 + ((Zg - zc) / rz) ** 2)
inside = 1.0 - smooth(0.985, 1.0, e)
H += 0.0025 * smooth(1.0, 0.80, e)                     # 가장자리로 갈수록 얇아지는 판
rim = smooth(0.90, 0.995, e) * inside                  # 가장자리 때

# 볼(둥글게 솟음)·이마·코
for sg in (-1, 1):
    H += 0.0022 * np.exp(-(((Sg - sg * 0.045) / 0.016) ** 2 + ((Zg - 1.652) / 0.016) ** 2))
H += 0.0012 * np.exp(-((Sg / 0.035) ** 2 + ((Zg - 1.745) / 0.02) ** 2))
nose = np.exp(-((Sg / 0.010) ** 2)) * smooth(1.70, 1.66, Zg) * smooth(1.628, 1.642, Zg)
H += 0.004 * nose * (1 + 0.5 * np.exp(-((Zg - 1.643) / 0.008) ** 2))
for sg in (-1, 1):  # 콧방울·콧구멍
    H += 0.0018 * np.exp(-(((Sg - sg * 0.011) / 0.006) ** 2 + ((Zg - 1.640) / 0.005) ** 2))
    nos = np.exp(-(((Sg - sg * 0.0085) / 0.0032) ** 2 + ((Zg - 1.6355) / 0.0019) ** 2))
    H -= 0.0018 * nos; black = np.maximum(black, smooth(0.35, 0.7, nos) * 0.85)

# ==== 2026-12-13 날카로운 암살자 판(사용자 "하회탈에서 암살자 특유의 느낌나게 좀더 날카로운 느낌") ====
# 양반탈의 뼈대(반달 웃는 눈·먹 눈썹·이마 주름·웃음 주름·따로 단 턱)는 지키되, 모든 선을 양끝이 뾰족한 칼금으로 바꾼다.
SOFT = 0.00035   # 가장자리 부드러움 0.35mm(텍스처 한 칸 0.13mm)
def lens(center, th, zv=Zg, soft=SOFT):
    """|z - center| < th/2 인 띠(th가 0으로 가면 끝이 뾰족해진다). 0~1"""
    return np.clip((th / 2 - np.abs(zv - center)) / soft + 0.5, 0, 1) * np.clip(th / soft, 0, 1)   # 두께 0인 곳에 선이 남지 않게
def taper(x0, z0, x1, z1, half, bulge=0.0, power=0.6, soft=SOFT):
    """(x0,z0)→(x1,z1) 칼금: 가운데가 가장 굵고 양끝이 뾰족하다. bulge = 가운데가 법선(-dz, dx) 쪽으로 휘는 양(m)"""
    dx, dz = x1 - x0, z1 - z0; L2 = dx * dx + dz * dz; L = math.sqrt(L2)
    t = ((Sg - x0) * dx + (Zg - z0) * dz) / L2
    perp = ((Sg - x0) * -dz + (Zg - z0) * dx) / L
    tc = np.clip(t, 0, 1); w = half * np.sin(np.pi * tc) ** power
    d = np.abs(perp - bulge * np.sin(np.pi * tc))
    return np.where((t > 0) & (t < 1), np.clip((w - d) / soft + 0.5, 0, 1), 0.0)
def engrave(m, depth, ink):
    """칼로 판 홈: 높이를 깎고 홈 속을 어둡게"""
    global H, dark
    H -= depth * m; dark = np.maximum(dark, m * ink)

kohl = np.zeros((N, N)); red = np.zeros((N, N)); scar = np.zeros((N, N))
for sg in (-1, 1):
    c0 = sg * 0.0355; hw = 0.0235
    t = (Sg - c0) * sg / hw                      # 눈 안쪽 -1 → 바깥 +1
    inr = np.abs(t) < 1.15
    base = 1.6835 + 0.0042 * np.clip(t, 0, None)  # 바깥 끝을 올린다(비웃는 눈매)
    q = np.clip(1 - t ** 2, 0, 1)
    # 눈 둘레 먹 번짐: 바깥으로 길게 뻗어 칼끝처럼 뾰족하게
    tt = np.where(t < 0, t / 1.25, t / 1.9); qq = np.clip(1 - tt ** 2, 0, 1)
    kc = 1.6855 + 0.0070 * np.clip(t, 0, None) + 0.0018 * qq
    kohl = np.maximum(kohl, lens(kc, 0.0175 * qq ** 0.9, soft=0.0016))
    # 칼날 반달: 위 테두리는 크게 휘고 아래 테두리는 얕게 → 양끝이 뾰족한 초승달
    ctr = base + 0.0066 * q
    eye_ink = np.where(inr, lens(ctr, 0.0068 * q ** 1.05), 0)
    eye_hole = np.where(inr, lens(ctr + 0.0003 * q, 0.0042 * q ** 1.1), 0)
    H -= 0.0032 * eye_ink; black = np.maximum(black, eye_ink)
    cyan = np.maximum(cyan, eye_hole)
    # 눈 밑 칼금 1줄(눈 모양 따라 처짐), 눈꼬리 칼금 2줄(바깥 위로 치켜듦)
    engrave(taper(sg * 0.014, 1.6800, sg * 0.058, 1.6855, 0.0009, bulge=-0.0032 * sg), 0.0009, 0.85)
    engrave(taper(sg * 0.061, 1.6915, sg * 0.079, 1.6985, 0.0007), 0.0007, 0.8)
    engrave(taper(sg * 0.060, 1.6865, sg * 0.076, 1.6815, 0.0006), 0.0006, 0.75)
    # 눈썹: 안쪽은 굵고 비스듬히 잘린 붓머리, 바깥은 위로 치켜든 칼끝
    tb = (A - 0.010) / 0.060
    side = (Sg * sg) > 0
    bc = 1.7065 + 0.0085 * np.sin(np.pi * np.clip(tb, 0, 1) * 0.82) + 0.0095 * np.clip(tb, 0, 1) ** 2
    bth = 0.0066 * np.clip(1 - tb, 0, 1) ** 0.85 * np.clip(tb / 0.07, 0, 1) ** 0.35
    brow = np.where(side & (tb > 0) & (tb < 1), lens(bc - 0.0012 * np.clip(1 - tb / 0.12, 0, 1), bth), 0)
    H += 0.0010 * brow; black = np.maximum(black, brow * 0.96)
    # 미간 세로 칼금
    engrave(taper(sg * 0.0052, 1.6960, sg * 0.0030, 1.7150, 0.0008), 0.0007, 0.8)
    # 팔자 웃음 칼금(볼에서 입꼬리로, 바깥으로 휨)
    engrave(taper(sg * 0.0150, 1.6545, sg * 0.0505, 1.6080, 0.0017, bulge=0.0045 * sg, power=0.5), 0.0017, 0.9)
# 이마 칼금 2줄(아치, 양끝 뾰족)
engrave(taper(-0.047, 1.7385, 0.047, 1.7385, 0.0012, bulge=0.0075), 0.0011, 0.85)
engrave(taper(-0.035, 1.7525, 0.035, 1.7525, 0.0010, bulge=0.0060), 0.0010, 0.8)
# 입: 끝이 뾰족하게 치켜 올라간 얇은 웃음(속은 뚫린 듯 검게) + 입술 테두리 붉은 옻칠
tm = Sg / 0.049; qm = np.clip(1 - tm ** 2, 0, 1)
mc = 1.6050 + 0.0125 * tm ** 2 - 0.0012 * qm
mouth = np.where(np.abs(tm) < 1, lens(mc, 0.0058 * qm ** 1.15), 0)
lip = np.where(np.abs(tm) < 1.04, lens(mc, 0.0058 * qm ** 1.15 + 0.0022 * qm ** 0.5), 0)
red = np.maximum(red, np.clip(lip - mouth, 0, 1))
H -= 0.0038 * mouth; black = np.maximum(black, mouth)
mfz = 1.6050 + 0.0125
for sg in (-1, 1):  # 턱 이음선(입꼬리 → 윤곽), 경첩 쇠못
    x0, z0 = sg * 0.049, mfz
    t = np.clip(((Sg - x0) * sg * 0.55 + (Zg - z0) * -0.835), 0, 0.06)
    d = np.hypot(Sg - (x0 + sg * 0.55 * t), Zg - (z0 - 0.835 * t))
    g = band(d, 0.0007) * inside; H -= 0.0012 * g; black = np.maximum(black, g * 0.9)
    r = np.hypot(Sg - sg * 0.0555, Zg - (z0 + 0.0010))
    st = band(r, 0.0026, 0.0003); steel = np.maximum(steel, st); H += 0.0012 * st * np.sqrt(np.clip(1 - (r / 0.0026) ** 2, 0, 1))
    cyan = np.maximum(cyan, band(r, 0.0007, 0.0002))
# 턱 칼금 1줄(⌣)
engrave(taper(-0.021, 1.5845, 0.021, 1.5845, 0.0009, bulge=-0.0045), 0.0008, 0.8)
# 칼자국: 왼 눈썹 위에서 눈을 가로질러 볼까지(생나무가 드러난 홈, 눈빛이 끊긴다)
scar = taper(0.019, 1.7560, 0.067, 1.6180, 0.0016, bulge=0.0025, power=0.45)
scar_edge = np.clip(taper(0.019, 1.7560, 0.067, 1.6180, 0.0030, bulge=0.0025, power=0.45) - scar, 0, 1)
H -= 0.0020 * scar
cyan *= (1 - scar); black *= (1 - scar)

# ---- 4) 색: 그을린 오리나무(어두운 호박색) + 결 + 그을음 + 닳아 밝은 곳
grain = noise((N, N), 3, 11) * 0.5 + noise((N, N), 24, 12) * 0.5
streak = np.repeat(noise((1, N * 1), 2, 13)[:1], N, 0) * 0.6 + noise((N, N), 64, 14) * 0.4
blot = noise((N, N), 90, 15)
wood = np.stack([0.66, 0.50, 0.32])[None, None, :] * (1 + 0.04 * grain[..., None] + 0.06 * streak[..., None] + 0.035 * blot[..., None])
Hs = H.copy()
for _ in range(3):
    Hs = (np.roll(Hs, 6, 0) + np.roll(Hs, -6, 0) + np.roll(Hs, 6, 1) + np.roll(Hs, -6, 1) + Hs) / 5
cav = np.clip((Hs - H) / 0.0012, 0, 1)
wear = np.clip((H - Hs) / 0.0012, 0, 1)
soot = np.clip(smooth(0.55, 1.0, e) * 0.7 + 0.08 * np.clip(-blot, 0, 1), 0, 1)     # 가장자리로 그을음
col = wood * (1 - 0.6 * cav[..., None]) * (1 - 0.45 * soot[..., None]) * (1 + 0.22 * wear[..., None])
col = col * (1 - 0.6 * dark[..., None])
kd = np.array([0.055, 0.045, 0.045]); col = col * (1 - 0.82 * kohl[..., None]) + kd * 0.82 * kohl[..., None]
rawwood = np.array([0.86, 0.72, 0.52]); col = col * (1 - scar[..., None]) + rawwood * scar[..., None]
col = col * (1 - 0.5 * scar_edge[..., None])
lac = np.array([0.42, 0.035, 0.03]); col = col * (1 - red[..., None]) + lac * red[..., None]
ink = np.array([0.03, 0.025, 0.025]); col = col * (1 - black[..., None]) + ink * black[..., None]
cy = np.array([0.20, 0.88, 1.0]); col = col * (1 - cyan[..., None]) + cy * cyan[..., None]
stc = np.array([0.42, 0.43, 0.45]); col = col * (1 - steel[..., None]) + stc * steel[..., None]
helmet = np.array([0.105, 0.11, 0.118]) * (1 + 0.03 * grain[..., None])
col = col * inside[..., None] + helmet * (1 - inside[..., None])
col = np.clip(col, 0, 1)

# ORM: R 가림, G 거칠기(옻칠한 나무 0.55, 홈 0.8, 쇠 0.3, 헬멧 0.42), B 금속(쇠·헬멧)
ao = np.clip(1 - 0.6 * cav - 0.5 * black * (1 - cyan), 0.2, 1)
rough = (0.55 + 0.25 * cav + 0.08 * grain * 0.3) * (1 - steel) + 0.30 * steel
rough = rough * inside + 0.42 * (1 - inside)
metal = np.clip(steel + 0.75 * (1 - inside), 0, 1)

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
    img.filepath_raw = f"{EXP}/textures/{name}.png"; img.file_format = 'PNG'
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

bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_hahoe_work.blend")
# ---- 6) 내보내기(build_final.py와 같은 설정)
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
for pb in arm.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0)
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='DESELECT')
for o in (arm, body, bpy.data.objects["ghost7_sheathHilt"]): o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
LOG["materials"] = [m.name for m in me.materials]
json.dump(LOG, open(WORK + "/mask_hahoe_sharp_log.json", "w"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))

if "--preview" in ARGS:
    from mathutils import Vector
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 64; sc.cycles.use_denoising = True
    sc.render.resolution_x = 700; sc.render.resolution_y = 800
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.5, 0.52, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.5
    def light(name, loc, energy):
        l = bpy.data.lights.new(name, 'AREA'); l.energy = energy; l.size = 1.0
        o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.location = loc
        o.rotation_euler = (Vector((0, -0.1, 1.66)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    light("k", (-0.8, -1.2, 2.1), 120); light("f", (0.9, -1.0, 1.7), 45); light("r", (0.3, 1.0, 2.0), 80)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 85
    t = Vector((0, -0.08, 1.665))
    for tag, az in (("front", 0), ("34", 35), ("side", 80)):
        a = math.radians(az); cam.location = t + Vector((math.sin(a) * 0.75, -math.cos(a) * 0.75, 0.03))
        cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = f"{ROOT}/03_renders_check/mask_sharp_{tag}.png"; bpy.ops.render.render(write_still=True)
