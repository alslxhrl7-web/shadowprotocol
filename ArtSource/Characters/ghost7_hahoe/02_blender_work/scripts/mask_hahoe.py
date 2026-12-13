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
H += 0.004 * nose * (1 + 0.5 * np.exp(-((Zg - 1.643) / 0.008) ** 2))
for sg in (-1, 1):  # 콧방울·콧구멍
    H += 0.0018 * np.exp(-(((Sg - sg * 0.011) / 0.006) ** 2 + ((Zg - 1.640) / 0.005) ** 2))
    nos = np.exp(-(((Sg - sg * 0.0085) / 0.0032) ** 2 + ((Zg - 1.6355) / 0.0019) ** 2))
    H -= 0.0018 * nos; black = np.maximum(black, smooth(0.35, 0.7, nos) * 0.85)

# 눈: 반달 웃는 눈(가운데가 위로 솟은 ⌒), 속은 하늘색 센서 빛
for sg in (-1, 1):
    c0 = sg * 0.035; hw = 0.0215
    ds = (Sg - c0) / hw
    f = lambda ss, c0=c0, hw=hw: 1.6845 + 0.0065 * (1 - ((ss - c0) / hw) ** 2)
    fp = lambda ss, c0=c0, hw=hw: -0.013 * (ss - c0) / hw ** 2
    th = lambda ss, c0=c0, hw=hw: 0.0004 + 0.0034 * np.clip(1 - ((ss - c0) / hw) ** 2, 0, 1) ** 0.6
    m_, d_ = curve(f, fp, c0 - hw, c0 + hw, th, sv=Sg)
    H -= 0.003 * m_; black = np.maximum(black, m_)
    core, _ = curve(f, fp, c0 - hw * 0.75, c0 + hw * 0.75, lambda ss: 0.0011 * np.clip(1 - ((ss - c0) / (hw * 0.75)) ** 2, 0, 1) ** 0.5, sv=Sg)
    cyan = np.maximum(cyan, core)
    # 눈두덩 아래 웃음 주름 2줄(눈 모양 따라)
    for k, dz in enumerate((-0.0105, -0.0175)):
        g, _ = curve(lambda ss, c0=c0, dz=dz: 1.6845 + dz + 0.0055 * (1 - ((ss - c0) / 0.023) ** 2), lambda ss, c0=c0: -0.011 * (ss - c0) / 0.023 ** 2,
                     c0 - 0.019 + 0.004 * k, c0 + 0.021 - 0.003 * k, 0.0008, sv=Sg)
        H -= 0.0008 * g; dark = np.maximum(dark, g * 0.7)
    # 눈꼬리 잔주름 3줄(바깥 아래로 퍼짐)
    for ang in (-8, -28, -48):
        a = math.radians(ang); x0, z0 = sg * 0.056, 1.6855
        dx, dz = sg * math.cos(a), math.sin(a)
        t = np.clip((Sg - x0) * dx + (Zg - z0) * dz, 0, 0.013)
        d = np.hypot(Sg - (x0 + dx * t), Zg - (z0 + dz * t))
        g = band(d, 0.0007 * (1 - t / 0.016)); H -= 0.0006 * g; dark = np.maximum(dark, g * 0.65)
    # 눈썹: 굵은 먹 아치(바깥 끝이 아래로), 살짝 솟음
    bf = lambda ss: 1.7105 + 0.0105 * (1 - ((np.abs(ss) - 0.037) / 0.029) ** 2)
    bfp = lambda ss: -0.021 * (np.abs(ss) - 0.037) / 0.029 ** 2 * np.sign(ss)
    bth = lambda ss: 0.0008 + 0.0036 * np.clip(1 - ((np.abs(ss) - 0.032) / 0.03) ** 2, 0, 1) ** 0.7
m_b, _ = curve(bf, bfp, 0.009, 0.066, bth)
H += 0.0009 * m_b; black = np.maximum(black, m_b * 0.92)
# 미간 세로 주름 2줄
for sg in (-1, 1):
    t = np.clip((Zg - 1.700) / 0.012, 0, 1); d = np.hypot(Sg - sg * (0.0045 + 0.0015 * t), np.where((Zg > 1.700) & (Zg < 1.712), 0, np.minimum(np.abs(Zg - 1.700), np.abs(Zg - 1.712))))
    g = band(d, 0.0007); H -= 0.0005 * g; dark = np.maximum(dark, g * 0.6)
# 이마 주름 3줄(가운데가 위로 휜 ⌒)
for k, zk in enumerate((1.733, 1.7445, 1.756)):
    w_ = 0.052 - 0.007 * k
    g, _ = curve(lambda ss, zk=zk, w_=w_: zk + 0.0065 * (1 - (ss / w_) ** 2), lambda ss, w_=w_: -0.013 * ss / w_ ** 2, -w_, w_, 0.0011, sv=Sg)
    H -= 0.0010 * g; dark = np.maximum(dark, g * 0.8)
# 볼에서 입가로 흐르는 웃음 주름(팔자 주름, 깊게)
for sg in (-1, 1):
    tt = np.linspace(0, 1, 400)
    px_ = sg * (0.0165 + 0.033 * tt ** 0.85 + 0.006 * np.sin(np.pi * tt)); pz_ = 1.651 - 0.046 * tt
    # 점들과의 최단 거리(격자 일부만)
    m = (np.abs(Sg) < 0.065) & (Zg > 1.598) & (Zg < 1.656) & (Sg * sg > 0)
    idx = np.where(m)
    pts = np.stack([Sg[idx], Zg[idx]], 1)
    dmin = np.full(len(pts), 1.0)
    for j in range(0, 400, 1):
        dmin = np.minimum(dmin, np.hypot(pts[:, 0] - px_[j], pts[:, 1] - pz_[j]))
    g = np.zeros((N, N)); g[idx] = band(dmin, 0.0016, 0.0006)
    H -= 0.0016 * g; dark = np.maximum(dark, g * 0.85)
# 입: 크게 웃는 입 = 윗얼굴과 따로 단 아래턱 사이 틈(가장자리까지 이어진 이음선)
mf = lambda ss: 1.6035 + 0.0105 * (ss / 0.046) ** 2
mfp = lambda ss: 0.021 * ss / 0.046 ** 2
mouth, _ = curve(mf, mfp, -0.046, 0.046, lambda ss: 0.0008 + 0.0040 * np.clip(1 - (ss / 0.046) ** 2, 0, 1) ** 0.5, sv=Sg)
H -= 0.0035 * mouth; black = np.maximum(black, mouth)
for sg in (-1, 1):  # 턱 이음선: 입꼬리에서 바깥 아래로 윤곽까지
    x0, z0 = sg * 0.046, mf(0.046)
    t = np.clip(((Sg - x0) * sg * 0.55 + (Zg - z0) * -0.835), 0, 0.06)
    d = np.hypot(Sg - (x0 + sg * 0.55 * t), Zg - (z0 - 0.835 * t))
    g = band(d, 0.0008) * inside; H -= 0.0012 * g; black = np.maximum(black, g * 0.9)
    # 경첩 쇠못(로봇)
    r = np.hypot(Sg - sg * 0.0525, Zg - (z0 + 0.0015))
    st = band(r, 0.0027, 0.0003); steel = np.maximum(steel, st); H += 0.0012 * st * np.sqrt(np.clip(1 - (r / 0.0027) ** 2, 0, 1))
    cyan = np.maximum(cyan, band(r, 0.0007, 0.0002))
# 윗입술 선(입 위 얇은 주름), 턱 주름 2줄(⌣)
g, _ = curve(lambda ss: mf(ss) + 0.006, mfp, -0.03, 0.03, 0.0004, sv=Sg); H -= 0.0004 * g; dark = np.maximum(dark, g * 0.35)
for zk in (1.5855, 1.5785):
    g, _ = curve(lambda ss, zk=zk: zk - 0.004 * (1 - (ss / 0.022) ** 2), lambda ss: 0.008 * ss / 0.022 ** 2, -0.022, 0.022, 0.0008, sv=Sg)
    H -= 0.0007 * g; dark = np.maximum(dark, g * 0.7)

# ---- 4) 색: 오래된 오리나무(누런 상아색) + 결 + 때 + 닳음
grain = noise((N, N), 3, 11) * 0.5 + noise((N, N), 24, 12) * 0.5
streak = np.repeat(noise((1, N * 1), 2, 13)[:1], N, 0) * 0.6 + noise((N, N), 64, 14) * 0.4   # 세로 결
blot = noise((N, N), 90, 15)
wood = np.stack([0.84, 0.70, 0.48])   # 게임 정면이 어두운 조명에서 가라앉아(21:13 사진) 밝은 황토빛으로[None, None, :] * (1 + 0.035 * grain[..., None] + 0.05 * streak[..., None] + 0.06 * blot[..., None])
# 볼은 살짝 붉게, 이마·코·볼 꼭대기는 닳아 밝게
for sg in (-1, 1):
    wood = wood * (1 + np.exp(-(((Sg - sg * 0.047) / 0.017) ** 2 + ((Zg - 1.650) / 0.015) ** 2))[..., None] * np.array([0.05, -0.02, -0.05]))
Hs = H.copy()
for _ in range(3):  # 흐린 높이 → 홈 속 때(가림)
    Hs = (np.roll(Hs, 6, 0) + np.roll(Hs, -6, 0) + np.roll(Hs, 6, 1) + np.roll(Hs, -6, 1) + Hs) / 5
cav = np.clip((Hs - H) / 0.0012, 0, 1)
wear = np.clip((H - Hs) / 0.0015, 0, 1)
col = wood * (1 - 0.55 * cav[..., None]) * (1 - 0.35 * rim[..., None]) * (1 + 0.12 * wear[..., None])
col = col * (1 - 0.55 * dark[..., None])
ink = np.array([0.045, 0.036, 0.030]); col = col * (1 - black[..., None]) + ink * black[..., None]
cy = np.array([0.20, 0.86, 1.0]); col = col * (1 - cyan[..., None]) + cy * cyan[..., None]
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
json.dump(LOG, open(WORK + "/mask_hahoe_log.json", "w"), indent=1, ensure_ascii=False)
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
        sc.render.filepath = f"{ROOT}/03_renders_check/mask_{tag}.png"; bpy.ops.render.render(write_still=True)
