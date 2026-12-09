# GHOST-7 슈트 재설계: 해부학 기준 장갑판(뼈 좌표) 부호거리장 → 절차 셰이더 → (preview) 렌더 / (bake) 기존 UV에 굽기
import bpy, bmesh, sys, os, math, json
import numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--')+1:]
FBX, TEX, OUT, MODE = a[0], a[1], a[2], a[3]
HERE = os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1]))
sys.path.insert(0, HERE)
from poses import *
os.makedirs(OUT if MODE != "bake" else os.path.dirname(OUT), exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
sc = bpy.context.scene; arm = next(o for o in sc.objects if o.type == 'ARMATURE'); rig = Rig(arm); rig.reset()
BLOCK = open(os.path.join(HERE, "field_block.py"), encoding="utf-8").read()
body = bpy.data.objects["ghost7_LOD0"]
exec(BLOCK, globals())
# ---- 셰이더
img = lambda n, lin=False: (lambda im: (setattr(im.colorspace_settings, "name", "Non-Color") if lin else None, im)[1])(bpy.data.images.load(os.path.join(TEX, n)))
IB, IN, IO = img("ghost7_base_color.png"), img("ghost7_normal.png", True), img("ghost7_orm.png", True)
mat = bpy.data.materials.new("suit2"); mat.use_nodes = True; nt = mat.node_tree; N = nt.nodes; Lk = nt.links.new
for n in list(N): N.remove(n)
def node(t, **kw):
    n = N.new(t)
    for k, v in kw.items(): setattr(n, k, v)
    return n
def attr(name):
    n = node('ShaderNodeAttribute', attribute_name=name, attribute_type='GEOMETRY'); return n.outputs['Fac']
def math_(op, a_, b_=None, clamp=False):
    n = node('ShaderNodeMath', operation=op, use_clamp=clamp)
    for i, v in enumerate((a_, b_)):
        if v is None: continue
        if isinstance(v, (int, float)): n.inputs[i].default_value = v
        else: Lk(v, n.inputs[i])
    return n.outputs[0]
def mapr(v, a0, a1, b0, b1, interp='SMOOTHSTEP'):
    n = node('ShaderNodeMapRange', interpolation_type=interp, clamp=True); Lk(v, n.inputs['Value'])
    n.inputs['From Min'].default_value, n.inputs['From Max'].default_value, n.inputs['To Min'].default_value, n.inputs['To Max'].default_value = a0, a1, b0, b1
    return n.outputs['Result']
def mixc(fac, c0, c1):
    n = node('ShaderNodeMix', data_type='RGBA', clamp_factor=True)
    for sock, v in ((n.inputs[0], fac), (n.inputs[6], c0), (n.inputs[7], c1)):
        if isinstance(v, (tuple, list)): sock.default_value = (*v, 1) if len(v) == 3 else v
        elif isinstance(v, (int, float)): sock.default_value = v
        else: Lk(v, sock)
    return n.outputs[2]
def mixf(fac, f0, f1):
    n = node('ShaderNodeMix', data_type='FLOAT', clamp_factor=True)
    for sock, v in ((n.inputs[0], fac), (n.inputs[2], f0), (n.inputs[3], f1)):
        if isinstance(v, (int, float)): sock.default_value = v
        else: Lk(v, sock)
    return n.outputs[0]
from nexpr import *
NE.setup(nt)
geo = node('ShaderNodeNewGeometry'); POS = NE(geo.outputs['Position'], vec=True)
px, py, pz = sep(POS)
def sbox(u, v, hu, hv, n):
    q = fpow(fpow(fabs(u) * (1.0 / hu), n) + fpow(fabs(v) * (1.0 / hv), n), 1.0 / n)
    return (1.0 - q) * min(hu, hv)
F = None; STR = None
for (H, ax_, f0_, w0_, L_, tc_, hl_, phic_, harc_, n_, strip_) in LIMB:
    d = POS - vconst(tuple(H)); t = dot(d, vconst(tuple(ax_))); rv = d - vconst(tuple(ax_)) * t
    rho = length(rv); phi = atan2(dot(rv, vconst(tuple(w0_))), dot(rv, vconst(tuple(f0_))))
    u = t - tc_ * L_; v = wrap_pi(phi - phic_) * rho
    g = smooth(rho, 0.15, 0.11) * smooth(t, -0.09, -0.02) * smooth(t, L_ + 0.06, L_ - 0.02)
    sp = sbox(u, v, hl_, harc_, n_) - (1.0 - g) * 0.04
    F = sp if F is None else fmax(F, sp)
    if strip_:
        sv = fabs(v) + fmax(fabs(u) - hl_ * 0.62, 0.0) * 4.0 + (1.0 - g) * 0.05
        STR = sv if STR is None else fmin(STR, sv)
for (cx, cz, hu, hv, n_, side) in TORSO:
    gy = smooth(py * -1.0, -0.01, 0.04) if side < 0 else smooth(py, 0.03, 0.08)
    gx = smooth(fabs(px), 0.19, 0.16)
    sp = sbox(px - cx, pz - cz, hu, hv, n_) - (1.0 - gy * gx) * 0.04
    F = fmax(F, sp)
SM = None
for (H, ax_, f0_, w0_, L_, phic_) in SEAMS:
    d = POS - vconst(tuple(H)); t = dot(d, vconst(tuple(ax_))); rv = d - vconst(tuple(ax_)) * t
    rho = length(rv); phi = atan2(dot(rv, vconst(tuple(w0_))), dot(rv, vconst(tuple(f0_))))
    g = smooth(rho, 0.13, 0.10) * smooth(t, 0.0, 0.04) * smooth(t, L_, L_ - 0.04)
    sv = fabs(wrap_pi(phi - phic_) * rho) + (1.0 - g) * 0.05
    SM = sv if SM is None else fmin(SM, sv)
cyl = atan2(px, (py - 0.02) * -1.0); rr = length(POS - vconst((0, 0.02, 0)) * 1.0)
for side_ in (1, -1):
    vv = fabs(wrap_pi(cyl - side_ * math.radians(92)) * rr)
    g = smooth(pz, 1.05, 1.12) * smooth(pz, 1.54, 1.50) * smooth(fabs(px), 0.20, 0.17)
    SM = fmin(SM, vv + (1.0 - g) * 0.05)
hard_a = NE(attr("sph"))
F = fmax(F, hard_a * 0.06 - 0.03)
s = F.sock; e = STR.sock; sm = SM.sock; k = attr("spk")
tc = node('ShaderNodeTexCoord')
def noise(scale, detail=4, rough=0.55, dist=0.0):
    n = node('ShaderNodeTexNoise', noise_dimensions='3D'); Lk(tc.outputs['Object'], n.inputs['Vector'])
    n.inputs['Scale'].default_value = scale; n.inputs['Detail'].default_value = detail; n.inputs['Roughness'].default_value = rough; n.inputs['Distortion'].default_value = dist
    return n.outputs['Fac']
plate = mapr(s, -0.0006, 0.0006, 0, 1)                         # 판 안쪽 1
groove = mapr(math_('ABSOLUTE', s), 0.0004, 0.0016, 1, 0)       # 경계 홈
wear_n = mapr(noise(38, 6, 0.65), 0.45, 0.62, 0, 1)
edge = math_('MULTIPLY', mapr(s, 0.0016, 0.0024, 0, 1), mapr(s, 0.0045, 0.0110, 1, 0))
wear = math_('MULTIPLY', edge, wear_n)
g_lo = noise(3.5, 3, 0.5)                                        # 큰 얼룩 없이 은은한 값 변화
fab = mixc(mapr(g_lo, 0.3, 0.7, 0, 1), (0.052, 0.054, 0.060), (0.066, 0.068, 0.075))
pl = mixc(mapr(noise(9, 4), 0.35, 0.65, 0, 1), (0.074, 0.077, 0.083), (0.088, 0.091, 0.098))
pl = mixc(wear, pl, (0.19, 0.192, 0.195))
base = mixc(plate, fab, pl)
seamg = math_('MULTIPLY', mapr(sm, 0.0003, 0.0010, 1, 0), math_('SUBTRACT', 1.0, plate))
groove = math_('MAXIMUM', groove, math_('MULTIPLY', seamg, 0.8))
base = mixc(groove, base, (0.008, 0.008, 0.009))
strip = math_('MULTIPLY', mapr(e, 0.0010, 0.0020, 1, 0), plate)
base = mixc(strip, base, (0.0, 0.62, 0.78))
fab_r = math_('ADD', 0.88, math_('MULTIPLY', math_('SUBTRACT', noise(60, 3), 0.5), 0.12))
scr = mapr(noise(140, 2, 0.4, 2.0), 0.55, 0.7, 0, 1)
pl_r = math_('SUBTRACT', math_('ADD', 0.54, math_('MULTIPLY', math_('SUBTRACT', noise(14, 4), 0.5), 0.14)), math_('MULTIPLY', scr, 0.05))
pl_r = mixf(wear, pl_r, 0.30)
rough = mixf(plate, fab_r, pl_r); rough = mixf(groove, rough, 0.85)
metal = mixf(plate, 0.0, 0.30); metal = mixf(groove, metal, 0.2); metal = mixf(strip, metal, 0.0)
ao = math_('SUBTRACT', 1.0, math_('MULTIPLY', groove, 0.55))
# 높이: 판 1.4mm 솟음(가장자리 둥글림), 천 미세 결
height = math_('ADD', math_('MULTIPLY', mapr(s, -0.0004, 0.0030, 0, 1), 0.0014), math_('MULTIPLY', math_('MULTIPLY', math_('ADD', noise(900, 2, 0.5), math_('MULTIPLY', noise(260, 3, 0.6), 0.6)), math_('SUBTRACT', 1.0, plate)), 0.00035))
height = math_('SUBTRACT', height, math_('MULTIPLY', seamg, 0.0005))
bump = node('ShaderNodeBump', invert=False); bump.inputs['Strength'].default_value = 1.0; bump.inputs['Distance'].default_value = 1.0; Lk(height, bump.inputs['Height'])
# 원본(유지 구역)
uvn = node('ShaderNodeUVMap', uv_map=me.uv_layers[0].name)
tb = node('ShaderNodeTexImage', image=IB); Lk(uvn.outputs[0], tb.inputs[0])
tn = node('ShaderNodeTexImage', image=IN); Lk(uvn.outputs[0], tn.inputs[0])
to = node('ShaderNodeTexImage', image=IO); Lk(uvn.outputs[0], to.inputs[0])
sep = node('ShaderNodeSeparateColor'); Lk(to.outputs[0], sep.inputs[0])
nmap = node('ShaderNodeNormalMap', uv_map=me.uv_layers[0].name); Lk(tn.outputs[0], nmap.inputs['Color'])
base_f = mixc(k, base, tb.outputs[0]); rough_f = mixf(k, rough, sep.outputs[1]); metal_f = mixf(k, metal, sep.outputs[2]); ao_f = mixf(k, ao, sep.outputs[0])
nrm = node('ShaderNodeMix', data_type='VECTOR', clamp_factor=True); Lk(k, nrm.inputs[0]); Lk(bump.outputs[0], nrm.inputs[4]); Lk(nmap.outputs[0], nrm.inputs[5])
nrm_n = node('ShaderNodeVectorMath', operation='NORMALIZE'); Lk(nrm.outputs[1], nrm_n.inputs[0])
bsdf = node('ShaderNodeBsdfPrincipled'); outn = node('ShaderNodeOutputMaterial')
Lk(base_f, bsdf.inputs['Base Color']); Lk(rough_f, bsdf.inputs['Roughness']); Lk(metal_f, bsdf.inputs['Metallic']); Lk(nrm_n.outputs[0], bsdf.inputs['Normal'])
em = node('ShaderNodeEmission'); Lk(base_f, em.inputs['Color'])
Lk(math_('MULTIPLY', strip, 6.0), em.inputs['Strength'])
addsh = node('ShaderNodeAddShader'); Lk(bsdf.outputs[0], addsh.inputs[0]); Lk(em.outputs[0], addsh.inputs[1]); Lk(addsh.outputs[0], outn.inputs['Surface'])
ORIG_MAT = body.data.materials[0]
body.data.materials.clear(); body.data.materials.append(mat)
OUTS = dict(base=base_f, rough=rough_f, metal=metal_f, ao=ao_f, bsdf=bsdf, emis_out=em, add=addsh, outn=outn)

if MODE == "preview":
    for o in sc.objects:
        if o.type == 'MESH' and o.name not in ("ghost7_LOD0", "ghost7_handR_LOD0"): o.hide_render = True
    hand = bpy.data.objects.get("ghost7_handR_LOD0")
    if hand:
        hm = bpy.data.materials.new("hand"); hm.use_nodes = True; hp = hm.node_tree.nodes["Principled BSDF"]
        t2 = hm.node_tree.nodes.new('ShaderNodeTexImage'); t2.image = IB; hm.node_tree.links.new(t2.outputs[0], hp.inputs['Base Color'])
        hand.data.materials.clear(); hand.data.materials.append(hm)
    pose = a[4] if len(a) > 4 else "rest"
    if pose == "relaxed":
        rig.bend("LeftArm", DOWN, 68); rig.bend("RightArm", DOWN, 68); rig.bend("LeftForeArm", FWD, 20); rig.bend("RightForeArm", FWD, 20)
    c = bpy.data.cameras.new("cam"); c.lens = 50; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
    for nm_, loc, en, sz in (("key",(2.6,-3.0,3.0),260,2.0),("fill",(-3.0,-2.2,1.6),60,3.0),("rim",(-1.2,3.2,2.6),380,1.5),("rim2",(2.0,2.8,1.4),180,1.5)):
        Lt = bpy.data.lights.new(nm_, 'AREA'); Lt.energy = en; Lt.size = sz; lo = bpy.data.objects.new(nm_, Lt); sc.collection.objects.link(lo); lo.location = loc
        lo.rotation_euler = (Vector((0,0,1.1)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
    wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.18,0.19,0.21,1)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 48; sc.cycles.use_denoising = True
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences; pr.compute_device_type = 'OPTIX'; pr.get_devices()
        for d_ in pr.devices: d_.use = d_.type == 'OPTIX'
        sc.cycles.device = 'GPU'
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = 900, 1200
    try: sc.view_settings.view_transform = 'AgX'
    except TypeError: pass
    shots = [("front", (0.0, -3.6, 1.05), (0, 0, 0.95), 50), ("q34", (2.0, -3.0, 1.25), (0.05, 0, 1.0), 50), ("back", (-0.9, 3.5, 1.15), (0, 0, 0.98), 50),
             ("torso", (0.55, -1.5, 1.42), (0.03, 0, 1.30), 50), ("leg", (0.9, -1.6, 0.6), (0.12, 0, 0.55), 50), ("arm", (0.6, -1.2, 1.7), (0.42, 0, 1.47), 50)]
    for nm_, loc, tgt, lens in shots:
        cam.location = Vector(loc); cam.rotation_euler = (Vector(tgt) - cam.location).to_track_quat('-Z','Y').to_euler(); c.lens = lens
        sc.render.filepath = os.path.join(OUT, nm_ + ".png"); bpy.ops.render.render(write_still=True)

if MODE == "bake":
    import shutil
    TEXOUT = os.path.join(os.path.dirname(OUT), "tex"); os.makedirs(TEXOUT, exist_ok=True)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = False
    try:
        pr = bpy.context.preferences.addons['cycles'].preferences; pr.compute_device_type = 'OPTIX'; pr.get_devices()
        for d_ in pr.devices: d_.use = d_.type == 'OPTIX'
        sc.cycles.device = 'GPU'
    except Exception: pass
    bk = sc.render.bake; bk.margin = 4; bk.margin_type = 'EXTEND'; bk.use_clear = False
    def target(name, src, noncolor):
        im = bpy.data.images.load(os.path.join(TEX, src)); im.name = name
        if noncolor: im.colorspace_settings.name = 'Non-Color'
        tn_ = N.new('ShaderNodeTexImage'); tn_.image = im; N.active = tn_; tn_.select = True
        for n_ in N: n_.select = (n_ == tn_)
        return im, tn_
    bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); bpy.context.view_layer.objects.active = body
    def save(im, fn):
        im.filepath_raw = os.path.join(TEXOUT, fn); im.file_format = 'PNG'; im.save()
    surf = outn.inputs['Surface']
    # 기본색
    im, tn_ = target("bake_base", "ghost7_base_color.png", False)
    bk.use_pass_direct = False; bk.use_pass_indirect = False; bk.use_pass_color = True
    bpy.ops.object.bake(type='DIFFUSE'); save(im, "ghost7_base_color.png"); N.remove(tn_)
    # 노멀(탄젠트, OpenGL)
    im, tn_ = target("bake_nrm", "ghost7_normal.png", True)
    bk.normal_space = 'TANGENT'; bpy.ops.object.bake(type='NORMAL'); save(im, "ghost7_normal.png"); N.remove(tn_)
    # ORM = AO, 거칠기, 금속도 → 방출로 하나씩 굽고 합친다
    em2 = N.new('ShaderNodeEmission'); chans = {}
    for ch, sock in (("ao", ao_f), ("rough", rough_f), ("metal", metal_f)):
        Lk(sock, em2.inputs['Color']); Lk(em2.outputs[0], surf)
        im, tn_ = target("bake_" + ch, "ghost7_orm.png", True)
        bpy.ops.object.bake(type='EMIT'); save(im, f"_ch_{ch}.png"); N.remove(tn_)
    def uvtris(obj):
        uvl = obj.data.uv_layers[0].data; out_ = []
        for poly in obj.data.polygons:
            li = list(poly.loop_indices)
            for q in range(1, len(li) - 1):
                out_.append([uvl[li[0]].uv[:], uvl[li[q]].uv[:], uvl[li[q + 1]].uv[:]])
        return np.array(out_, np.float32)
    hand = bpy.data.objects.get("ghost7_handR_LOD0")
    np.savez(os.path.join(TEXOUT, "_uv.npz"), body=uvtris(body), hand=uvtris(hand) if hand else np.zeros((0, 3, 2), np.float32))
    print("DESIGN baked ->", TEXOUT)
    # 모델 내보내기(작업 재질은 떼고 원래 재질 이름 유지)
    for o in sc.objects:
        if o.type == 'MESH':
            for nm_ in ("spf", "spk", "spe", "sps", "sph", "spt"):
                at = o.data.attributes.get(nm_)
                if at: o.data.attributes.remove(at)
    body.data.materials.clear(); body.data.materials.append(ORIG_MAT)
    rig.reset()
    # LOD1/2: 줄인 메시의 UV가 섬 경계를 가로질러 새 텍스처가 찢어진다 → 플레이어 한 명이라 LOD0 복사본으로 둔다
    for lodn in ("ghost7_LOD1", "ghost7_LOD2"):
        old = bpy.data.objects[lodn]; oldme = old.data
        n_ = body.copy(); n_.data = body.data.copy(); sc.collection.objects.link(n_)
        n_.parent = old.parent; n_.matrix_parent_inverse = old.matrix_parent_inverse.copy(); n_.matrix_world = old.matrix_world.copy()
        bpy.data.objects.remove(old); bpy.data.meshes.remove(oldme)
        n_.name = lodn; n_.data.name = lodn
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    bpy.ops.object.select_all(action='DESELECT')
    for o in sc.objects:
        if o.type in ('ARMATURE', 'MESH'): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=OUT, bake_anim=False, **COMMON)
    print("DESIGN exported", OUT)
