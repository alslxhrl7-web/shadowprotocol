# 깨끗한 형상으로 다시 짓고 VARCO 원본 질감을 옮겨 굽기 (Blender 5.2)
# blender -b --factory-startup --python rebuild.py -- <prop> <src.fbx> <src_tex_dir> <out_dir>
#  out_dir/<SP2_prop>.fbx, out_dir/bake_*.png(후처리 전), out_dir/uv.npz
import bpy, bmesh, sys, os, math, json, random
import numpy as np
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
PROP, SRC, TEX, OUT = a[0], a[1], a[2], a[3]
RES = int(os.environ.get("RB_RES", "2048"))
os.makedirs(OUT, exist_ok=True)
rnd = random.Random(7)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=SRC)
src = [o for o in bpy.data.objects if o.type == "MESH"][0]
NAMES = dict(obj=src.name, mesh=src.data.name, mat=src.data.materials[0].name)
src.name = "SRC_" + NAMES["obj"]; src.data.name = "SRC_" + NAMES["mesh"]
src.data.materials[0].name = "SRC_" + NAMES["mat"]
bpy.context.view_layer.update()

parts = []  # 만든 부품 객체(합치기 전)

def add_box(name, lo, hi, bevel=0.003, seg=2, rot=None, pivot=None, attrs=None):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    c = [(lo[i] + hi[i]) / 2 for i in range(3)]; s = [hi[i] - lo[i] for i in range(3)]
    bmesh.ops.scale(bm, vec=s, verts=bm.verts)
    if rot is not None:
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=rot, verts=bm.verts)
    bmesh.ops.translate(bm, vec=c, verts=bm.verts)
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    if bevel > 0:
        m = o.modifiers.new("bv", "BEVEL"); m.width = bevel; m.segments = seg; m.limit_method = "ANGLE"; m.harden_normals = False
    if attrs: o["attrs"] = attrs
    parts.append(o); return o

def add_mesh(name, verts, faces, bevel=0.0):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.update()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    if bevel > 0:
        m = o.modifiers.new("bv", "BEVEL"); m.width = bevel; m.segments = 2; m.limit_method = "ANGLE"
    parts.append(o); return o

def revolve(name, prof, cx, cy, seg=48, cap_top=None, cap_bot=None):
    """prof = [(r, z), ...] 아래→위. 마지막·처음 반지름 0이면 닫힘"""
    verts, faces = [], []
    n = len(prof)
    for k in range(seg):
        t = 2 * math.pi * k / seg
        for (r, z) in prof:
            verts.append((cx + r * math.cos(t), cy + r * math.sin(t), z))
    for k in range(seg):
        k2 = (k + 1) % seg
        for i in range(n - 1):
            a0, a1 = k * n + i, k * n + i + 1
            b0, b1 = k2 * n + i, k2 * n + i + 1
            faces.append((a0, b0, b1, a1))
    for cap, idx in ((cap_bot, 0), (cap_top, n - 1)):
        if cap is None: continue
        ci = len(verts); verts.append((cx, cy, cap))
        for k in range(seg):
            k2 = (k + 1) % seg
            f = (k * n + idx, k2 * n + idx, ci)
            faces.append(f if idx == n - 1 else f[::-1])
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.update()
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    parts.append(o); return o

# ------------------------------------------------------------------ 사물함
def build_lockers():
    X0, X1, YB, YF, H = -0.795, 0.795, 0.286, -0.246, 1.847
    add_box("body", (X0, YF, 0.07), (X1, YB, H - 0.02), bevel=0.004)
    add_box("top", (X0 - 0.011, YF - 0.026, H - 0.022), (X1 + 0.011, YB + 0.003, H), bevel=0.004)
    add_box("plinth", (X0 + 0.01, YF + 0.02, 0.045), (X1 - 0.01, YB - 0.02, 0.075), bevel=0.003)
    nd = 4; stile = 0.022
    dw = (X1 - X0 - stile * (nd + 1)) / nd
    for k in range(nd + 1):
        x = X0 + k * (dw + stile)
        add_box(f"stile{k}", (x, YF - 0.012, 0.075), (x + stile, YF + 0.002, H - 0.022), bevel=0.003)
        for (yy0, yy1) in ((YF - 0.004, YF + 0.03), (YB - 0.03, YB)):
            add_box(f"leg{k}_{yy0:.2f}", (x - 0.012 + stile / 2, yy0, 0.0), (x + 0.012 + stile / 2 + 0.012, yy1, 0.07), bevel=0.003)
    for k in range(nd):
        x0 = X0 + stile + k * (dw + stile) + 0.004; x1 = x0 + dw - 0.008
        z0, z1 = 0.09, H - 0.04
        add_box(f"door{k}", (x0, YF - 0.026, z0), (x1, YF - 0.008, z1), bevel=0.004)
        # 문 테두리 접힘(가장자리 두께 표현)
        for zc in (z0 + 0.03, z1 - 0.03):
            pass
        cx = (x0 + x1) / 2
        # 환기구 날개(위 5줄, 아래 5줄): 앞으로 기울어진 얇은 덮개
        for zg in (1.60, 0.26):
            for i in range(5):
                zz = zg + i * 0.026
                rot = Matrix.Rotation(math.radians(-35), 3, "X")
                add_box(f"louver{k}_{zg}_{i}", (cx - 0.095, YF - 0.036, zz - 0.006), (cx + 0.095, YF - 0.022, zz + 0.006), bevel=0.0015, seg=1, rot=None)
        # 손잡이 고리 + 자물쇠(왼쪽 가장자리, 허리 높이)
        hx = x0 + 0.03
        add_box(f"hasp{k}", (hx - 0.012, YF - 0.040, 0.93), (hx + 0.012, YF - 0.026, 1.03), bevel=0.003)
        add_box(f"lock{k}", (hx - 0.022, YF - 0.050, 0.875), (hx + 0.022, YF - 0.040, 0.925), bevel=0.003)
        add_mesh_torus(f"shackle{k}", (hx, YF - 0.045, 0.935), 0.014, 0.0035)
        for zz in (0.35, 1.0, 1.65):
            add_box(f"hinge{k}_{zz}", (x1 - 0.008, YF - 0.03, zz), (x1 + 0.006, YF - 0.012, zz + 0.07), bevel=0.003)

def add_mesh_torus(name, c, R, r):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=16, minor_segments=6, location=c, rotation=(0, math.pi / 2, 0))
    o = bpy.context.active_object; o.name = name
    # 아래 절반을 자물쇠 몸통에 묻는다(그대로 두어도 겉면만 보임)
    parts.append(o); return o

# ------------------------------------------------------------------ 드럼통
def build_drums():
    C = [(-0.310, -0.286), (0.300, -0.278), (-0.306, 0.287), (0.311, 0.277)]
    R = 0.251
    for i, (cx, cy) in enumerate(C):
        rb = 0.258  # 굴림 띠
        prof = [(0.0, 0.010), (R - 0.012, 0.010), (R - 0.012, 0.004), (R - 0.006, 0.0), (R + 0.004, 0.004), (R + 0.005, 0.022),
                (R, 0.030), (R, 0.285), (rb, 0.296), (rb, 0.304), (R, 0.315), (R, 0.585), (rb, 0.596), (rb, 0.604), (R, 0.615),
                (R, 0.870), (R + 0.005, 0.878), (R + 0.004, 0.896), (R - 0.006, 0.900), (R - 0.012, 0.894), (R - 0.012, 0.884), (0.0, 0.884)]
        revolve(f"drum{i}", prof, cx, cy, seg=56)
        # 마개 2개(큰 것·작은 것)
        ang = rnd.uniform(0, 2 * math.pi)
        for (rr, off) in ((0.030, 0.17), (0.020, 0.17)):
            ang += math.pi * 0.85
            bx, by = cx + off * math.cos(ang), cy + off * math.sin(ang)
            revolve(f"bung{i}_{rr}", [(0.0, 0.884), (rr, 0.884), (rr, 0.892), (rr - 0.004, 0.896), (0.0, 0.896)], bx, by, seg=20)

# ------------------------------------------------------------------ 팔레트 더미(절차적 나무, 색은 VARCO 원본에서 뽑음)
def build_pallets():
    W, L = 0.93, 1.17  # x, y
    y = 0.0
    n = 7
    th, blk = 0.022, 0.092
    for p in range(n):
        ox, oy = rnd.uniform(-0.006, 0.006), rnd.uniform(-0.008, 0.008)
        yaw = math.radians(rnd.uniform(-0.7, 0.7))
        Rz = Matrix.Rotation(yaw, 3, "Z")
        def board(name, lo, hi, grain):
            o = add_box(f"p{p}_{name}", lo, hi, bevel=0.0035, seg=2, attrs={"grain": grain, "tone": rnd.uniform(0, 1)})
            o.rotation_euler = (0, 0, yaw); o.location = (ox, oy, 0)
            return o
        z = y
        # 아래 판 3개(길이 방향 y)
        for xs in (-W / 2, -0.06, W / 2 - 0.12):
            board(f"bot{xs:.2f}", (xs, -L / 2, z), (xs + 0.12, L / 2, z + th), 1)
        z += th
        # 받침 블록 3x3
        for xs in (-W / 2, -0.06, W / 2 - 0.12):
            for ys in (-L / 2, -0.0725, L / 2 - 0.145):
                board(f"blk{xs:.2f}{ys:.2f}", (xs + 0.002, ys, z), (xs + 0.118, ys + 0.145, z + blk), 2)
        z += blk
        # 가로 띠 3개(x 방향)
        for ys in (-L / 2, -0.0725, L / 2 - 0.145):
            board(f"str{ys:.2f}", (-W / 2, ys, z), (W / 2, ys + 0.145, z + th), 0)
        z += th
        # 윗판 5개(y 방향)
        xs_list = [-W / 2, -W / 2 + 0.205, -0.05, W / 2 - 0.3, W / 2 - 0.145]
        ws = [0.145, 0.1, 0.1, 0.1, 0.145]
        for xs, wd in zip(xs_list, ws):
            board(f"top{xs:.2f}", (xs, -L / 2, z), (xs + wd, L / 2, z + th), 1)
        z += th
        y = z + 0.001

BUILD = dict(lockers=build_lockers, drums=build_drums, pallets=build_pallets)[PROP]
BUILD()

# 부품마다 베벨 적용 → 하나로
for o in parts:
    bpy.context.view_layer.objects.active = o
    for m in list(o.modifiers):
        with bpy.context.temp_override(object=o, active_object=o):
            bpy.ops.object.modifier_apply(modifier=m.name)
# 부품별 속성(나무 결 방향·색조)을 면 속성으로
for o in parts:
    at = o.get("attrs")
    me = o.data
    g = me.attributes.new("grain", "FLOAT", "FACE"); t = me.attributes.new("tone", "FLOAT", "FACE")
    for i in range(len(me.polygons)):
        g.data[i].value = at["grain"] if at else 0.0
        t.data[i].value = at["tone"] if at else 0.5
    o.data.transform(o.matrix_basis); o.matrix_basis = Matrix.Identity(4)
bpy.ops.object.select_all(action="DESELECT")
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
tgt = bpy.context.active_object
tgt.name = NAMES["obj"]; tgt.data.name = NAMES["mesh"]
bm = bmesh.new(); bm.from_mesh(tgt.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(tgt.data); bm.free()
tgt.data.set_sharp_from_angle(angle=math.radians(40))

# UV
bpy.ops.object.select_all(action="DESELECT"); tgt.select_set(True); bpy.context.view_layer.objects.active = tgt
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
bpy.ops.object.mode_set(mode="OBJECT")
tgt.data.uv_layers[0].name = "map1"

# 크기 비교
bpy.context.view_layer.update()
def bb(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    return [round(min(p[i] for p in pts), 3) for i in range(3)], [round(max(p[i] for p in pts), 3) for i in range(3)]
info = dict(prop=PROP, src_bounds=bb(src), new_bounds=bb(tgt), tris=sum(len(p.vertices) - 2 for p in tgt.data.polygons), names=NAMES)

# ------------------------------------------------------------------ 굽기
sc.render.engine = "CYCLES"; sc.cycles.samples = 8; sc.cycles.device = "CPU"
bk = sc.render.bake
bk.margin = 8; bk.margin_type = "EXTEND"

def new_img(name, noncolor):
    im = bpy.data.images.new(name, RES, RES, alpha=False, float_buffer=False)
    if noncolor: im.colorspace_settings.name = "Non-Color"
    return im

tmat = bpy.data.materials.new(NAMES["mat"]); tmat.use_nodes = True
tgt.data.materials.clear(); tgt.data.materials.append(tmat)
tnode = tmat.node_tree.nodes.new("ShaderNodeTexImage"); tmat.node_tree.nodes.active = tnode

def bake(kind, img, selected):
    tnode.image = img; tmat.node_tree.nodes.active = tnode
    bpy.ops.object.select_all(action="DESELECT")
    if selected: src.select_set(True)
    tgt.select_set(True); bpy.context.view_layer.objects.active = tgt
    bk.use_selected_to_active = selected
    bk.cage_extrusion = 0.045; bk.max_ray_distance = 0.12
    if kind == "NORMAL":
        bk.normal_space = "TANGENT"
        bpy.ops.object.bake(type="NORMAL", use_selected_to_active=selected, margin=8)
    elif kind == "AO":
        sc.cycles.samples = 64
        bpy.ops.object.bake(type="AO", use_selected_to_active=False, margin=8)
        sc.cycles.samples = 8
    else:
        bpy.ops.object.bake(type="EMIT", use_selected_to_active=selected, margin=8)
    img.filepath_raw = os.path.join(OUT, f"bake_{img.name}.png"); img.file_format = "PNG"; img.save()

smat = src.data.materials[0]; snt = smat.node_tree
def src_emit(img_path, noncolor, const=None):
    snt.nodes.clear()
    out = snt.nodes.new("ShaderNodeOutputMaterial"); em = snt.nodes.new("ShaderNodeEmission")
    snt.links.new(em.outputs[0], out.inputs[0])
    if const is not None:
        # 맞은 곳 = 1, 뒷면(구멍 너머 반대편 벽 안쪽)에 맞으면 0
        geo = snt.nodes.new("ShaderNodeNewGeometry"); inv = snt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"
        inv.inputs[0].default_value = 1.0; snt.links.new(geo.outputs["Backfacing"], inv.inputs[1]); snt.links.new(inv.outputs[0], em.inputs[0])
    else:
        n = snt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(img_path)
        if noncolor: n.image.colorspace_settings.name = "Non-Color"
        snt.links.new(n.outputs[0], em.inputs[0])
        return n

def src_normal(img_path):
    snt.nodes.clear()
    out = snt.nodes.new("ShaderNodeOutputMaterial"); bs = snt.nodes.new("ShaderNodeBsdfPrincipled")
    n = snt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(img_path); n.image.colorspace_settings.name = "Non-Color"
    nm = snt.nodes.new("ShaderNodeNormalMap"); nm.uv_map = src.data.uv_layers[0].name
    snt.links.new(n.outputs[0], nm.inputs[1]); snt.links.new(nm.outputs[0], bs.inputs["Normal"])
    snt.links.new(bs.outputs[0], out.inputs[0])

def tex(fn):
    for f in os.listdir(TEX):
        if f == fn: return os.path.join(TEX, f)
    return None
normal_fn = [f for f in os.listdir(TEX) if f.endswith("_normal.png")][0]
mask_fn = [f for f in os.listdir(TEX) if f.endswith("_HDRPMask.png") and "Fade" not in f][0]

if PROP in ("lockers", "drums"):
    src_emit(None, False, const=(1, 1, 1, 1)); bake("EMIT", new_img("hit", True), True)
    src_emit(tex("base_color.png"), False); bake("EMIT", new_img("base", False), True)
    src_emit(tex(mask_fn), True); bake("EMIT", new_img("mask", True), True)
    src_normal(tex(normal_fn)); bake("NORMAL", new_img("normal", True), True)
else:
    # 절차적 나무: 결 방향(면 속성 grain 0=x 1=y 2=z), 판마다 색조(tone). 색은 VARCO 팔레트
    base_img = bpy.data.images.load(tex("base_color.png")); px = np.array(base_img.pixels[:]).reshape(-1, 4)[:, :3]
    lum = px @ [0.3, 0.59, 0.11]; sel = px[(lum > np.percentile(lum, 35)) & (lum < np.percentile(lum, 90))]
    light = sel.mean(0) ** 2.2; dark = px[(lum > np.percentile(lum, 8)) & (lum < np.percentile(lum, 30))].mean(0) ** 2.2
    info["palette"] = dict(light=[round(x, 3) for x in light], dark=[round(x, 3) for x in dark])
    nt = tmat.node_tree
    for n in list(nt.nodes):
        if n != tnode: nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial"); bs = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(bs.outputs[0], out.inputs[0])
    tc = nt.nodes.new("ShaderNodeTexCoord"); sep = nt.nodes.new("ShaderNodeSeparateXYZ"); nt.links.new(tc.outputs["Object"], sep.inputs[0])
    ga = nt.nodes.new("ShaderNodeAttribute"); ga.attribute_type = "GEOMETRY"; ga.attribute_name = "grain"
    ta = nt.nodes.new("ShaderNodeAttribute"); ta.attribute_type = "GEOMETRY"; ta.attribute_name = "tone"
    # 결 좌표: grain==1 → (x,z,y*?) 길이축 y, grain==0 → 길이축 x, grain==2(블록) → 길이축 z
    def comb(xn, yn, zn):
        c = nt.nodes.new("ShaderNodeCombineXYZ")
        nt.links.new(sep.outputs[xn], c.inputs[0]); nt.links.new(sep.outputs[yn], c.inputs[1]); nt.links.new(sep.outputs[zn], c.inputs[2]); return c
    cy = comb("X", "Z", "Y"); cx = comb("Y", "Z", "X"); cz = comb("X", "Y", "Z")
    is1 = nt.nodes.new("ShaderNodeMath"); is1.operation = "COMPARE"; is1.inputs[1].default_value = 1.0; is1.inputs[2].default_value = 0.1; nt.links.new(ga.outputs["Fac"], is1.inputs[0])
    is2 = nt.nodes.new("ShaderNodeMath"); is2.operation = "COMPARE"; is2.inputs[1].default_value = 2.0; is2.inputs[2].default_value = 0.1; nt.links.new(ga.outputs["Fac"], is2.inputs[0])
    m1 = nt.nodes.new("ShaderNodeMix"); m1.data_type = "VECTOR"; nt.links.new(is1.outputs[0], m1.inputs[0]); nt.links.new(cx.outputs[0], m1.inputs[4]); nt.links.new(cy.outputs[0], m1.inputs[5])
    m2 = nt.nodes.new("ShaderNodeMix"); m2.data_type = "VECTOR"; nt.links.new(is2.outputs[0], m2.inputs[0]); nt.links.new(m1.outputs[1], m2.inputs[4]); nt.links.new(cz.outputs[0], m2.inputs[5])
    # 판마다 무늬 위치를 밀어 같은 결이 반복되지 않게
    off = nt.nodes.new("ShaderNodeVectorMath"); off.operation = "ADD"; nt.links.new(m2.outputs[1], off.inputs[0])
    toff = nt.nodes.new("ShaderNodeCombineXYZ"); nt.links.new(ta.outputs["Fac"], toff.inputs[0]); nt.links.new(ta.outputs["Fac"], toff.inputs[1])
    tsc = nt.nodes.new("ShaderNodeVectorMath"); tsc.operation = "SCALE"; tsc.inputs[3].default_value = 37.0; nt.links.new(toff.outputs[0], tsc.inputs[0]); nt.links.new(tsc.outputs[0], off.inputs[1])
    mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (70.0, 70.0, 2.2); nt.links.new(off.outputs[0], mp.inputs[0])
    nz = nt.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = 1.0; nz.inputs["Detail"].default_value = 6.0; nz.inputs["Distortion"].default_value = 0.6
    nt.links.new(mp.outputs[0], nz.inputs["Vector"])
    wv = nt.nodes.new("ShaderNodeTexWave"); wv.wave_type = "BANDS"; wv.bands_direction = "X"; wv.inputs["Scale"].default_value = 1.6
    wv.inputs["Distortion"].default_value = 6.0; wv.inputs["Detail"].default_value = 3.0
    mp2 = nt.nodes.new("ShaderNodeMapping"); mp2.inputs["Scale"].default_value = (4.0, 4.0, 1.0); nt.links.new(off.outputs[0], mp2.inputs[0]); nt.links.new(mp2.outputs[0], wv.inputs["Vector"])
    knot = nt.nodes.new("ShaderNodeTexVoronoi"); knot.inputs["Scale"].default_value = 9.0
    mpk = nt.nodes.new("ShaderNodeMapping"); mpk.inputs["Scale"].default_value = (2.5, 2.5, 0.5); nt.links.new(off.outputs[0], mpk.inputs[0]); nt.links.new(mpk.outputs[0], knot.inputs["Vector"])
    kr = nt.nodes.new("ShaderNodeMapRange"); kr.inputs[1].default_value = 0.0; kr.inputs[2].default_value = 0.05; kr.inputs[3].default_value = 1.0; kr.inputs[4].default_value = 0.0
    nt.links.new(knot.outputs["Distance"], kr.inputs[0])
    # 결 섞기
    g1 = nt.nodes.new("ShaderNodeMath"); g1.operation = "MULTIPLY"; nt.links.new(nz.outputs["Fac"], g1.inputs[0]); g1.inputs[1].default_value = 0.6
    g2 = nt.nodes.new("ShaderNodeMath"); g2.operation = "MULTIPLY_ADD"; nt.links.new(wv.outputs["Fac"], g2.inputs[0]); g2.inputs[1].default_value = 0.4; nt.links.new(g1.outputs[0], g2.inputs[2])
    wf = nt.nodes.new("ShaderNodeTexWave"); wf.wave_type = "BANDS"; wf.bands_direction = "X"; wf.wave_profile = "SAW"; wf.inputs["Scale"].default_value = 11.0
    wf.inputs["Distortion"].default_value = 2.5; wf.inputs["Detail"].default_value = 2.0; nt.links.new(mp2.outputs[0], wf.inputs["Vector"])
    g2b = nt.nodes.new("ShaderNodeMath"); g2b.operation = "MULTIPLY_ADD"; nt.links.new(wf.outputs["Fac"], g2b.inputs[0]); g2b.inputs[1].default_value = 0.22; nt.links.new(g2.outputs[0], g2b.inputs[2])
    g3 = nt.nodes.new("ShaderNodeMath"); g3.operation = "MAXIMUM"; nt.links.new(g2b.outputs[0], g3.inputs[0]); kk = nt.nodes.new("ShaderNodeMath"); kk.operation = "MULTIPLY"; nt.links.new(kr.outputs[0], kk.inputs[0]); kk.inputs[1].default_value = 0.9; nt.links.new(kk.outputs[0], g3.inputs[1])
    ramp = nt.nodes.new("ShaderNodeValToRGB"); nt.links.new(g3.outputs[0], ramp.inputs[0])
    ramp.color_ramp.elements[0].position = 0.3; ramp.color_ramp.elements[0].color = (*(light * 1.35), 1)
    ramp.color_ramp.elements[1].position = 0.78; ramp.color_ramp.elements[1].color = (*(dark * 1.05), 1)
    # 판마다 밝기 ±
    hsv = nt.nodes.new("ShaderNodeHueSaturation"); nt.links.new(ramp.outputs[0], hsv.inputs["Color"])
    tv = nt.nodes.new("ShaderNodeMapRange"); tv.inputs[3].default_value = 0.88; tv.inputs[4].default_value = 1.08; nt.links.new(ta.outputs["Fac"], tv.inputs[0]); nt.links.new(tv.outputs[0], hsv.inputs["Value"])
    th_ = nt.nodes.new("ShaderNodeMapRange"); th_.inputs[3].default_value = 0.493; th_.inputs[4].default_value = 0.507; nt.links.new(ta.outputs["Fac"], th_.inputs[0]); nt.links.new(th_.outputs[0], hsv.inputs["Hue"])
    nt.links.new(hsv.outputs[0], bs.inputs["Base Color"])
    bump = nt.nodes.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.35; bump.inputs["Distance"].default_value = 0.002
    nt.links.new(g3.outputs[0], bump.inputs["Height"]); nt.links.new(bump.outputs[0], bs.inputs["Normal"])
    bs.inputs["Roughness"].default_value = 0.85
    # 기본색 = 디퓨즈 색만
    bk.use_pass_direct = False; bk.use_pass_indirect = False; bk.use_pass_color = True
    tnode.image = new_img("base", False); nt.nodes.active = tnode
    bpy.ops.object.select_all(action="DESELECT"); tgt.select_set(True); bpy.context.view_layer.objects.active = tgt
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, use_selected_to_active=False, margin=8)
    tnode.image.filepath_raw = os.path.join(OUT, "bake_base.png"); tnode.image.file_format = "PNG"; tnode.image.save()
    tnode.image = new_img("normal", True); nt.nodes.active = tnode
    bk.normal_space = "TANGENT"; bpy.ops.object.bake(type="NORMAL", use_selected_to_active=False, margin=8)
    tnode.image.filepath_raw = os.path.join(OUT, "bake_normal.png"); tnode.image.save()
bake("AO", new_img("ao", True), False)

# UV 섬·삼각형(후처리용)
bm = bmesh.new(); bm.from_mesh(tgt.data); uvl = bm.loops.layers.uv.active
bm.faces.ensure_lookup_table()
# 섬: UV가 같은 정점을 공유하는 면끼리
par = list(range(len(bm.faces)))
def f_(i):
    while par[i] != i: par[i] = par[par[i]]; i = par[i]
    return i
for e in bm.edges:
    lf = e.link_faces
    if len(lf) != 2: continue
    a_, b_ = lf
    ua = {l.vert.index: tuple(round(x, 5) for x in l[uvl].uv) for l in a_.loops if l.vert in e.verts}
    ub = {l.vert.index: tuple(round(x, 5) for x in l[uvl].uv) for l in b_.loops if l.vert in e.verts}
    if ua == ub: par[f_(a_.index)] = f_(b_.index)
tri_uv, tri_isl = [], []
for f in bm.faces:
    ls = f.loops
    for i in range(1, len(ls) - 1):
        tri_uv.append([ls[0][uvl].uv[:], ls[i][uvl].uv[:], ls[i + 1][uvl].uv[:]]); tri_isl.append(f_(f.index))
bm.free()
np.savez_compressed(os.path.join(OUT, "uv.npz"), tri_uv=np.array(tri_uv, np.float32), tri_isl=np.array(tri_isl, np.int32))

# 내보내기: 원래 이름 · 재질 이름 그대로
bpy.data.objects.remove(src)
tmat.name = NAMES["mat"]
wn = tgt.modifiers.new("WN", "WEIGHTED_NORMAL"); wn.mode = "FACE_AREA"; wn.keep_sharp = True
bpy.ops.object.select_all(action="DESELECT"); tgt.select_set(True); bpy.context.view_layer.objects.active = tgt
bpy.ops.object.modifier_apply(modifier="WN")
fbx = os.path.join(OUT, f"SP2_{PROP}.fbx")
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"{PROP}_rebuild.blend"))
print("[rebuild] " + json.dumps(info, ensure_ascii=False))
