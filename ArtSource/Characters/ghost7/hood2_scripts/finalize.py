# 마무리(assemble.py 안에서 exec): 관절 이동 → 부품 속성 → UV → 셰이더 굽기 → 웨이트 → 몸에 합치기 → LOD → FBX
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector
from mathutils.kdtree import KDTree
from mathutils.bvhtree import BVHTree
TEXOUT = os.path.join(OUT, "tex"); os.makedirs(TEXOUT, exist_ok=True)
FBXOUT = os.path.join(OUT, "ghost7_final.fbx")
# ---- 1) 관절 이동(방향·회전은 그대로, 위치만): Neck → 목 아래(C7), Head → 두개골 바닥
def move_joints(ny, nz, hy, hz):
    bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT'); inv = arm.matrix_world.inverted(); eb = arm.data.edit_bones
    for nm, (yy, zz) in (("Neck", (ny, nz)), ("Head", (hy, hz))):
        e = eb[nm]; e.use_connect = False
        for c in e.children: c.use_connect = False
        off = e.tail - e.head; roll = e.roll; hw = arm.matrix_world @ e.head; nh = inv @ Vector((hw.x, yy, zz))
        e.head = nh; e.tail = nh + off; e.roll = roll
    bpy.ops.object.mode_set(mode='OBJECT')
move_joints(0.035, 1.505, 0.0, 1.625)
print("JOINTS", {n: tuple(round(x, 3) for x in (arm.matrix_world @ arm.data.bones[n].head_local)) for n in ("Neck", "Head")})
# ---- 2) 부품 속성
bmw = body.matrix_world; bme = body.data; bme.calc_loop_triangles()
bco = [bmw @ v.co for v in bme.vertices]
bvh = BVHTree.FromPolygons([tuple(c) for c in bco], [tuple(t.vertices) for t in bme.loop_triangles], all_triangles=True)
def smin_(a_, b_, k):
    h = max(0.0, min(1.0, 0.5 + 0.5 * (b_ - a_) / k)); return b_ * (1 - h) + a_ * h - k * h * (1 - h)
def openf(p):
    x, y, z = p; u = abs(x - X0) / 0.074; w = abs(z - 1.640) / 0.085
    up = ((u ** 2.2 + w ** 2.2) ** (1 / 2.2) - 1.0) * 0.074
    vx = abs(x - X0); vz = z - 1.515; tri = max(vx - 0.62 * vz, -vz) * 0.85
    o = smin_(up, max(tri, z - 1.66), 0.022); return -smin_(-o, -(y - 0.0), 0.03)
PID = dict(hood=0, headneck=1, plate=2, collar=3, rim=4)
for k, o in parts.items():
    me = o.data; n = len(me.vertices)
    for an in ("part", "openf", "dt", "outer"):
        if an not in me.attributes: me.attributes.new(an, 'FLOAT', 'POINT')
    if "lofts" not in me.attributes:
        me.attributes.new("lofts", 'FLOAT', 'POINT')
        for d_ in me.attributes["lofts"].data: d_.value = 1.0
    pa, oa, da, ua = (me.attributes[x].data for x in ("part", "openf", "dt", "outer"))
    for i, v in enumerate(me.vertices):
        p = o.matrix_world @ v.co; nrm = (o.matrix_world.to_3x3() @ v.normal).normalized()
        pa[i].value = PID[k]; oa[i].value = openf(p)
        loc, _, _, dist = bvh.find_nearest(p); da[i].value = dist if loc is not None else 1.0
        C = Vector((X0, -0.005, min(max(p.z, 1.56), 1.70))); ua[i].value = 1.0 if nrm.dot(p - C) > 0 else 0.0
# 합치기 → head_new
bpy.ops.object.select_all(action='DESELECT')
for o in parts.values(): o.select_set(True)
bpy.context.view_layer.objects.active = parts["hood"]; bpy.ops.object.join()
hn = parts["hood"]; hn.name = "head_new"; hn.data.name = "head_new"
for m in list(hn.data.materials): pass
hn.data.materials.clear()
# ---- 3) UV
uvname = body.data.uv_layers[0].name
while hn.data.uv_layers: hn.data.uv_layers.remove(hn.data.uv_layers[0])
hn.data.uv_layers.new(name=uvname)
bpy.ops.object.select_all(action='DESELECT'); hn.select_set(True); bpy.context.view_layer.objects.active = hn
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(72), island_margin=0.004, area_weight=0.0, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
bpy.ops.object.mode_set(mode='OBJECT')
# ---- 4) 셰이더 + 굽기
import importlib, nexpr; importlib.reload(nexpr); from nexpr import NE, sep, fabs, fmax, fmin, fpow, smooth, clamp01, vconst
mat = bpy.data.materials.new("ghost7_head"); mat.use_nodes = True; nt = mat.node_tree; N = nt.nodes; Lk = nt.links.new
for nn in list(N): N.remove(nn)
NE.setup(nt)
def node(t, **kw):
    n_ = N.new(t)
    for k_, v_ in kw.items(): setattr(n_, k_, v_)
    return n_
def at(name): return NE(node('ShaderNodeAttribute', attribute_name=name, attribute_type='GEOMETRY').outputs['Fac'])
def gt(a_, b_): return NE._f('GREATER_THAN', a_, b_)
def lt(a_, b_): return NE._f('LESS_THAN', a_, b_)
def mixc(fac, c0, c1):
    n_ = node('ShaderNodeMix', data_type='RGBA', clamp_factor=True)
    for sock, v_ in ((n_.inputs[0], fac), (n_.inputs[6], c0), (n_.inputs[7], c1)):
        if isinstance(v_, (tuple, list)): sock.default_value = (*v_, 1) if len(v_) == 3 else v_
        elif isinstance(v_, NE): Lk(v_.sock, sock)
        else: Lk(v_, sock)
    return n_.outputs[2]
def noise(scale, det=2.0, rough=0.5, vec=None):
    n_ = node('ShaderNodeTexNoise', noise_dimensions='3D'); n_.inputs['Scale'].default_value = scale; n_.inputs['Detail'].default_value = det; n_.inputs['Roughness'].default_value = rough
    if vec is not None: Lk(vec.sock, n_.inputs['Vector'])
    return NE(n_.outputs['Fac'])
def sinw(v, period): return NE._f('SINE', v * (2 * math.pi / period))
geo = node('ShaderNodeNewGeometry'); POS = NE(geo.outputs['Position'], vec=True); px, py, pz = sep(POS)
part, opf, dtv, outer = at("part"), at("openf"), at("dt"), at("outer")
m0 = lt(part, 0.5) + gt(part, 3.5); m3 = gt(part, 2.5) * lt(part, 3.5); m2 = gt(part, 1.5) * lt(part, 2.5); m1 = gt(part, 0.5) * lt(part, 1.5)
ax = fabs(px - X0)
def line(d, w0, w1): return 1.0 - smooth(fabs(d), w0, w1)
dash = lt(NE._f('FRACT', (px + py + pz) * 380.0), 0.58)
# 후드: 직조 + 큰 주름 + 가운데 솔기(위·뒤) + 트임 단·아랫단 박음질
weave = (sinw(px + pz * 0.3, 0.0011) + sinw(pz - px * 0.3, 0.0011)) * 0.5
fold = noise(26.0, 3.0, 0.55) - 0.5
seam_zone = smooth(pz, 1.66, 1.69) + gt(py, 0.0) * smooth(pz, 1.53, 1.56)
seam = line(px - X0, 0.0005, 0.0018) * clamp01(seam_zone)
st_seam = line(ax - 0.0042, 0.00025, 0.0007) * dash * clamp01(seam_zone)
st_rim = line(opf - 0.0115, 0.00025, 0.0007) * dash * outer * lt(opf, 0.03)
st_hem = line(dtv - 0.013, 0.00025, 0.0007) * dash * outer * lt(pz, 1.60)
stitch = clamp01(st_seam + st_rim + st_hem)
h_hood = weave * 0.00006 + fold * 0.0009 - seam * 0.0005 + stitch * 0.00018
# 발라클라바: 세로 골
h_head = sinw(px * 1.0, 0.0024) * 0.00008 + (noise(900.0, 1.0) - 0.5) * 0.00006
# 얼굴판: 바이저 홈(청록), 아래 얼굴 가운데 패널 선
zv = 1.664 - fpow(clamp01(ax * (1 / 0.05)) * 1.0, 1.6) * 0.010
vin = 1.0 - smooth(ax, 0.045, 0.052)
band = line(pz - zv, 0.0010, 0.0015) * vin
groove = line(pz - zv, 0.0016, 0.0030) * vin
pline = line(px - X0, 0.00035, 0.0009) * lt(pz, zv - 0.007)
h_plate = -groove * 0.0007 - pline * 0.00025
# 칼라: 가로 골
h_col = sinw(pz, 0.0028) * 0.00012
H = m0 * h_hood + m1 * h_head + m2 * h_plate + m3 * h_col
bump = node('ShaderNodeBump'); bump.inputs['Strength'].default_value = 1.0; bump.inputs['Distance'].default_value = 1.0; Lk(H.sock, bump.inputs['Height'])
# 색·거칠기·금속
var = noise(140.0, 2.0) * 0.25 + 0.88
c_hood = (0.050, 0.051, 0.057)   # 2026-12-09 0.030 → 0.050: 게임 속 어두운 곳에서 슈트(0.05~0.09)보다 어두워 헬멧처럼 검게 읽혔다
c_hood = mixc(stitch, c_hood, (0.105, 0.106, 0.112))
c_head = (0.030, 0.030, 0.033)
c_plate = mixc(band, (0.011, 0.012, 0.014), (0.0, 0.62, 0.78))
c_col = (0.038, 0.038, 0.042)
col = mixc(m1, c_hood, c_head); col = mixc(m2, col, c_plate); col = mixc(m3, col, c_col)
cm = node('ShaderNodeMix', data_type='RGBA', blend_type='MULTIPLY', clamp_factor=True); cm.inputs[0].default_value = 1.0; Lk(col, cm.inputs[6]); Lk(var.sock, cm.inputs[7])
col_out = mixc(m2, cm.outputs[2], col)   # 얼굴판은 얼룩 없이
rough = m0 * (0.86 - stitch * 0.1) + m1 * 0.92 + m2 * (0.22 + band * 0.1) + m3 * 0.62
metal = m2 * (0.35 * (1.0 - band))
aon = node('ShaderNodeAmbientOcclusion'); aon.samples = 32; aon.inputs['Distance'].default_value = 0.035
bs = node('ShaderNodeBsdfPrincipled'); Lk(col_out, bs.inputs['Base Color']); Lk(rough.sock, bs.inputs['Roughness']); Lk(metal.sock, bs.inputs['Metallic']); Lk(bump.outputs['Normal'], bs.inputs['Normal'])
outn = node('ShaderNodeOutputMaterial'); Lk(bs.outputs[0], outn.inputs['Surface'])
hn.data.materials.append(mat)
if "nobake" not in OPTS:
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = False
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences; pr.compute_device_type = 'OPTIX'; pr.get_devices()
        for d_ in pr.devices: d_.use = d_.type == 'OPTIX'
        sc.cycles.device = 'GPU'
    except Exception: pass
    bk = sc.render.bake; bk.margin = 8; bk.margin_type = 'EXTEND'; bk.use_clear = True
    bpy.ops.object.select_all(action='DESELECT'); hn.select_set(True); bpy.context.view_layer.objects.active = hn
    def target(name, noncolor):
        im = bpy.data.images.new(name, 2048, 2048, alpha=False)
        if noncolor: im.colorspace_settings.name = 'Non-Color'
        tn_ = node('ShaderNodeTexImage'); tn_.image = im
        for n_ in N: n_.select = (n_ == tn_)
        N.active = tn_; return im, tn_
    def save(im, fn): im.filepath_raw = os.path.join(TEXOUT, fn); im.file_format = 'PNG'; im.save()
    im, tn_ = target("hb", False); bk.use_pass_direct = False; bk.use_pass_indirect = False; bk.use_pass_color = True
    bpy.ops.object.bake(type='DIFFUSE'); save(im, "ghost7_head_base_color.png"); N.remove(tn_)
    im, tn_ = target("hn", True); bk.normal_space = 'TANGENT'; bpy.ops.object.bake(type='NORMAL'); save(im, "ghost7_head_normal.png"); N.remove(tn_)
    em = node('ShaderNodeEmission')
    for ch, sock in (("ao", aon.outputs['AO']), ("rough", rough.sock), ("metal", metal.sock)):
        Lk(sock, em.inputs['Color']); Lk(em.outputs[0], outn.inputs['Surface'])
        im, tn_ = target("h_" + ch, True); bpy.ops.object.bake(type='EMIT'); save(im, f"_h_{ch}.png"); N.remove(tn_)
    Lk(bs.outputs[0], outn.inputs['Surface'])
    
print("BAKED", TEXOUT)
# ---- 5) 웨이트
CHAIN = ("Spine1", "Spine2", "Neck", "Head", "LeftShoulder", "RightShoulder"); TORSO = ("Spine1", "Spine2", "LeftShoulder", "RightShoulder")
SW = {"LeftShoulder": "RightShoulder", "RightShoulder": "LeftShoulder"}
bvg = {g.index: g.name for g in body.vertex_groups}
BW = [{bvg[g.group]: g.weight for g in v.groups if g.group in bvg} for v in bme.vertices]
# 남긴 몸통: 목선 근처의 옛 Neck·Head 웨이트를 몸통으로(어깨는 좌우 대칭) → 머리를 돌려도 몸통은 그대로
bkd0 = KDTree(len(bco))
for i, c in enumerate(bco): bkd0.insert(c, i)
bkd0.balance()
BW0 = [dict(w) for w in BW]; nfix = 0
for i, c in enumerate(bco):
    w = BW0[i]; T = sum(w.get(k, 0) for k in CHAIN)
    if c.z < 1.36 or T < 1e-4 or abs(c.x - X0) > 0.22: continue
    _, j, dm = bkd0.find(Vector((2 * X0 - c.x, c.y, c.z)))
    acc = {k: w.get(k, 0) for k in TORSO}
    if dm < 0.012:
        for k in TORSO: acc[k] = 0.5 * (acc[k] + BW0[j].get(SW.get(k, k) if k in SW else k, 0))
    ts = sum(acc.values())
    if ts < 1e-6: acc = {"Spine2": 1.0}; ts = 1.0
    nw = {k: x for k, x in w.items() if k not in CHAIN}
    for k, x in acc.items():
        if x > 0: nw[k] = T * x / ts
    BW[i] = nw; nfix += 1
    for g in body.vertex_groups:
        if g.name in CHAIN: g.remove([i])
    for k, x in nw.items():
        if k in CHAIN and x > 1e-4: (body.vertex_groups.get(k) or body.vertex_groups.new(name=k)).add([i], x, 'REPLACE')
print("BODYFIX", nfix)
bkd = KDTree(len(bco))
for i, c in enumerate(bco): bkd.insert(c, i)
bkd.balance()
HC = (0.003, -0.069, 1.722); HP = dict(ax=0.15, ayf=0.15, ayb=0.17, az=0.13, b=0.9)
def sm(a_, b_, x):
    t = min(1.0, max(0.0, (x - a_) / (b_ - a_))); return t * t * (3 - 2 * t)
def hval(p):
    dx = (p.x - HC[0]) / HP["ax"]; dy = (p.y - HC[1]) / (HP["ayf"] if p.y < HC[1] else HP["ayb"]); dz = min(0.0, p.z - HC[2]) / HP["az"]
    return 1.0 - sm(1.0, 1.0 + HP["b"], (dx*dx + dy*dy + dz*dz) ** 0.5)
def torso_w(p):
    acc = {k: 0.0 for k in TORSO}; tot = 0.0
    for q, sgn in ((p, 1), (Vector((2 * X0 - p.x, p.y, p.z)), -1)):
        for (c, j, d) in bkd.find_n(q, 4):
            w_ = 1.0 / (d + 0.002); tot += w_
            for k in TORSO:
                kk = k if sgn == 1 else SW.get(k, k); acc[k] += w_ * BW[j].get(kk, 0.0)
    s_ = sum(acc.values())
    return {k: x / s_ for k, x in acc.items() if x > 1e-5} if s_ > 1e-6 else {"Spine2": 1.0}
hme = hn.data; hmw = hn.matrix_world; pid = hme.attributes["part"].data; dtd = hme.attributes["dt"].data
for g in list(hn.vertex_groups): hn.vertex_groups.remove(g)
G = {}
def grp(n_):
    if n_ not in G: G[n_] = hn.vertex_groups.new(name=n_)
    return G[n_]
NV = len(hme.vertices); PW = [hmw @ v.co for v in hme.vertices]
isplate = [1.5 < pid[i].value < 2.5 for i in range(NV)]
lsd = hme.attributes["lofts"].data
# 후드 아랫단 높이(방향별 최저점)
import collections
zmin = collections.defaultdict(lambda: 9.0)
for i in range(NV):
    if pid[i].value < 0.5:
        b_ = int(((math.atan2(PW[i].x - X0, -(PW[i].y - AXY)) + math.pi) / (2 * math.pi)) * 72) % 72; zmin[b_] = min(zmin[b_], PW[i].z)
def zhem(th):
    f = ((th + math.pi) / (2 * math.pi)) * 72 - 0.5; b0 = int(math.floor(f)) % 72; b1 = (b0 + 1) % 72; t = f - math.floor(f)
    return zmin[b0] * (1 - t) + zmin[b1] * t
# 높이(방향별) 하나로 정하는 웨이트: 같은 높이·방향의 겹친 층(목, 칼라, 후드 안팎 면)은 똑같이 돈다
_TH = np.linspace(-math.pi, math.pi, 73)[:-1]
_ZB = np.array([np.mean([ringz(t + math.radians(d)) for d in range(-20, 21, 4)]) for t in _TH])
def zb_(th): return float(np.interp(th, _TH, _ZB, period=2*np.pi))
def hz(p):
    th = math.atan2(p.x - X0, -(p.y - AXY)); c = max(0.0, math.cos(th))
    z0 = zb_(th) + 0.006
    z1 = (1.556 if c > 0 else 1.60) * c * c + 1.62 * (1 - c * c)        # 앞: 턱 아래, 옆·뒤: 귀·뒤통수 아래
    z1 = max(z1, z0 + 0.045)
    return sm(z0, z1, p.z)
HH = [1.0 if isplate[i] else hz(PW[i]) for i in range(NV)]
for i, v in enumerate(hme.vertices):
    p = PW[i]; h = HH[i]
    head = h * sm(0.2, 1.0, h); neck = h - head; tw = torso_w(p) if h < 0.999 else {}
    W = {k: (1 - h) * x for k, x in tw.items()}; W["Neck"] = W.get("Neck", 0) + neck; W["Head"] = W.get("Head", 0) + head
    s_ = sum(W.values())
    for k, x in W.items():
        if x / s_ > 1e-4: grp(k).add([i], x / s_, 'REPLACE')
print("WEIGHTS groups", list(G))
# ---- 5b) 후드 흔들림 블렌드셰이프: 머리 움직임에 늦게 따라오는 천(실행 중 HoodSway.cs가 머리 각속도로 무게를 정함)
#  머리·얼굴판과 틈이 있는 곳(챙·뒷자락)만, 몸통에 붙은 아랫단은 움직이지 않는다(어깨를 뚫지 않게)
from mathutils.bvhtree import BVHTree as _B2
hi = [i for i in range(NV) if 0.5 < pid[i].value < 2.5]
hset = set(hi)
htri = [tuple(pp.vertices) for pp in hme.polygons if all(v in hset for v in pp.vertices) and len(pp.vertices) == 3]
hbvh = _B2.FromPolygons([tuple(c) for c in PW], htri, all_triangles=True)
SW_AMP = 0.014
sway = [0.0] * NV
for i in range(NV):
    if not (pid[i].value < 0.5 or pid[i].value > 3.5): continue
    loc, _, _, gap = hbvh.find_nearest(PW[i])
    if loc is None: continue
    sway[i] = sm(0.010, 0.035, gap) * sm(0.35, 0.95, HH[i])
if not hn.data.shape_keys: hn.shape_key_add(name="Basis", from_mix=False)
inv3 = hmw.inverted().to_3x3()
for nm_, d_ in (("HoodSwayL", Vector((1, 0, 0))), ("HoodSwayR", Vector((-1, 0, 0))), ("HoodSwayF", Vector((0, -1, -0.25))), ("HoodSwayB", Vector((0, 1, 0.15)))):
    kb = hn.shape_key_add(name=nm_, from_mix=False); dl = inv3 @ (d_.normalized() * SW_AMP)
    for i in range(NV):
        if sway[i] > 1e-4: kb.data[i].co = hme.vertices[i].co + dl * sway[i]
print("SWAY verts", sum(1 for x in sway if x > 0.05), "max", round(max(sway), 3))
if not body.data.shape_keys: body.shape_key_add(name="Basis", from_mix=False)
# ---- 6) 몸에 합치기
np.savez(os.path.join(OUT, "partinfo.npz"), nbody=len(body.data.vertices), part=np.array([pid[i].value for i in range(len(hme.vertices))], np.float32), lofts=np.array([hme.attributes["lofts"].data[i].value for i in range(len(hme.vertices))], np.float32), h=np.array(HH, np.float32))
for an in ("part", "openf", "dt", "outer"):
    at_ = hme.attributes.get(an)
    if at_: hme.attributes.remove(at_)
mat_keep = [m for m in body.data.materials]
for nn in list(N): N.remove(nn)
outn = node('ShaderNodeOutputMaterial'); bs = node('ShaderNodeBsdfPrincipled'); Lk(bs.outputs[0], outn.inputs['Surface'])
bpy.ops.object.select_all(action='DESELECT'); hn.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
print("JOINED body polys", len(body.data.polygons), "materials", [m.name for m in body.data.materials], "uv", [u.name for u in body.data.uv_layers])
for o in list(sc.objects):
    if o.type == 'MESH' and o.name.startswith("new_"): bpy.data.objects.remove(o)
for lodn in ("ghost7_LOD1", "ghost7_LOD2"):
    old = bpy.data.objects[lodn]; oldme = old.data
    n_ = body.copy(); n_.data = body.data.copy(); sc.collection.objects.link(n_)
    n_.parent = old.parent; n_.matrix_parent_inverse = old.matrix_parent_inverse.copy(); n_.matrix_world = old.matrix_world.copy()
    bpy.data.objects.remove(old); bpy.data.meshes.remove(oldme); n_.name = lodn; n_.data.name = lodn
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
bpy.ops.object.select_all(action='DESELECT')
for o in sc.objects:
    if o.type in ('ARMATURE', 'MESH'): o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=FBXOUT, bake_anim=False, **COMMON)
print("EXPORTED", FBXOUT)
