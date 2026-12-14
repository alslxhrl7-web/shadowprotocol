# -*- coding: utf-8 -*-
"""GHOST-7 소품 공용 라이브러리 (Blender 5.2, 창 없이 실행).
모든 좌표는 Unity 좌표(+X 오른쪽, +Y 위, +Z 앞, 미터)로 적고, 여기서 Blender 좌표로 바꾼다.
Unity (x,y,z) -> Blender (-x,-z,y). FBX(-Z forward, Y up, bake_space_transform)로 내보내면 Unity에서 그대로 돌아온다.
"""
import bpy, bmesh, math, os, sys, json, subprocess
import numpy as np
from mathutils import Vector, Matrix

PY = "C:/Users/나민재/AppData/Local/Programs/Python/Python311/python.exe"
HERE = os.path.dirname(os.path.abspath(__file__))


def U2B(p):
    return Vector((-p[0], -p[2], p[1]))


def B2U(p):
    return Vector((-p[0], p[2], -p[1]))


CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def unity_matrix_to_blender(pos, yaw_deg):
    """Unity 위치 + Y축 회전(도) -> Blender 객체 행렬"""
    t = math.radians(yaw_deg)
    c, s = math.cos(t), math.sin(t)
    mu = Matrix(((c, 0, s, pos[0]), (0, 1, 0, pos[1]), (-s, 0, c, pos[2]), (0, 0, 0, 1)))
    return CONV @ mu @ CONV.inverted()


# ---------------------------------------------------------------- 도형 (Unity 좌표)
def vadd(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def vsub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def vmul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def vlen(a): return math.sqrt(a[0] ** 2 + a[1] ** 2 + a[2] ** 2)
def vnorm(a):
    l = vlen(a)
    return (a[0] / l, a[1] / l, a[2] / l) if l > 1e-9 else (0, 1, 0)
def vcross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def vdot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def lerp(a, b, t): return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def loft(rings, caps=True, closed=False):
    """rings: 점 개수가 같은 닫힌 고리들. 고리 사이를 사각형으로 잇는다."""
    n = len(rings[0])
    verts = [p for r in rings for p in r]
    faces = []
    m = len(rings)
    rng = range(m) if closed else range(m - 1)
    for i in rng:
        j = (i + 1) % m
        for k in range(n):
            k2 = (k + 1) % n
            faces.append((i * n + k, i * n + k2, j * n + k2, j * n + k))
    if caps and not closed:
        faces.append(tuple(range(n)))
        faces.append(tuple((m - 1) * n + k for k in range(n)))
    return verts, faces


def frames(points, up=None):
    out = []
    n = len(points)
    for i in range(n):
        a = points[max(i - 1, 0)]
        b = points[min(i + 1, n - 1)]
        t = vnorm(vsub(b, a))
        u = up
        if u is None:
            u = (0, 1, 0) if abs(t[1]) < 0.9 else (0, 0, 1)
        side = vcross(t, u)
        if vlen(side) < 1e-5:
            side = vcross(t, (1, 0, 0))
        side = vnorm(side)
        upv = vnorm(vcross(side, t))
        out.append((t, side, upv))
    return out


def sweep(points, section, scale=None, up=None, caps=True):
    """section: [(가로, 세로)] 닫힌 단면. scale: 점마다 배율(숫자 또는 (sx,sy))."""
    fr = frames(points, up)
    rings = []
    for i, p in enumerate(points):
        s = 1.0 if scale is None else (scale[i] if isinstance(scale, (list, tuple)) else scale)
        sx, sy = (s, s) if not isinstance(s, (list, tuple)) else s
        _, side, upv = fr[i]
        rings.append([vadd(p, vadd(vmul(side, a * sx), vmul(upv, b * sy))) for a, b in section])
    return loft(rings, caps)


def circle(r, sides, phase=0.0):
    return [(r * math.cos(phase + 2 * math.pi * k / sides), r * math.sin(phase + 2 * math.pi * k / sides)) for k in range(sides)]


def tube(points, r, sides=8, up=None, caps=True):
    if isinstance(r, (list, tuple)):
        return sweep(points, circle(1.0, sides), scale=list(r), up=up, caps=caps)
    return sweep(points, circle(r, sides), up=up, caps=caps)


def rect(w, h):
    return [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]


def beam(a, b, w, h, up=None):
    """a에서 b까지 각재(가로 w, 세로 h)"""
    return sweep([a, b], rect(w, h), up=up)


def box(c, size):
    x, y, z = size[0] / 2, size[1] / 2, size[2] / 2
    v = [(c[0] + sx * x, c[1] + sy * y, c[2] + sz * z) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return v, f


def lathe(center, axis, prof, sides=16, closed=False, ref=None, phase=0.0):
    """center에서 axis 방향 축 둘레로 prof[(축 거리, 반지름)]를 돌린다."""
    ax = vnorm(axis)
    r0 = ref if ref is not None else ((0, 1, 0) if abs(ax[1]) < 0.9 else (0, 0, 1))
    e1 = vnorm(vcross(ax, r0))
    e2 = vcross(ax, e1)
    rings = []
    for t, r in prof:
        c = vadd(center, vmul(ax, t))
        ring = []
        for k in range(sides):
            a = phase + 2 * math.pi * k / sides
            ring.append(vadd(c, vadd(vmul(e1, r * math.cos(a)), vmul(e2, r * math.sin(a)))))
        rings.append(ring)
    return loft(rings, caps=not closed, closed=closed)


def sell(cx, cy, z, w, h, n=12, p=2.5, top=1.0, bot=1.0):
    """XY 평면 초타원 단면(z 고정). top/bot: 위·아래 반쪽 높이 배율"""
    pts = []
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        c, s = math.cos(a), math.sin(a)
        x = math.copysign(abs(c) ** (2 / p), c) * w
        y = math.copysign(abs(s) ** (2 / p), s) * h * (top if s > 0 else bot)
        pts.append((cx + x, cy + y, z))
    return pts


def sell_x(x, cy, cz, hy, hz, n=12, p=2.5):
    """YZ 평면 초타원 단면(x 고정)"""
    pts = []
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        c, s = math.cos(a), math.sin(a)
        pts.append((x, cy + math.copysign(abs(s) ** (2 / p), s) * hy, cz + math.copysign(abs(c) ** (2 / p), c) * hz))
    return pts


def smooth(points, sub=4):
    """Catmull-Rom으로 꺾인 선을 부드럽게"""
    P = [points[0]] + list(points) + [points[-1]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for s in range(sub):
            t = s / sub
            t2, t3 = t * t, t * t * t
            out.append(tuple(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2 +
                                    (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3) for k in range(3)))
    out.append(points[-1])
    return out


def arc(center, e1, e2, r, a0, a1, n):
    """center + r(cos a·e1 + sin a·e2), a0~a1(도)"""
    return [vadd(center, vadd(vmul(e1, r * math.cos(math.radians(a0 + (a1 - a0) * i / n))),
                              vmul(e2, r * math.sin(math.radians(a0 + (a1 - a0) * i / n))))) for i in range(n + 1)]


class Model:
    def __init__(self):
        self.pieces = []
        self.mat_names = []
        self.part_names = ["main"]

    def add(self, geo, mat, part="main", bevel=0.0, mirror=False, flat=False):
        verts, faces = geo
        if mat not in self.mat_names:
            self.mat_names.append(mat)
        if part not in self.part_names:
            self.part_names.append(part)
        self.pieces.append(dict(v=list(verts), f=list(faces), mat=mat, part=part, bevel=bevel, flat=flat))
        if mirror:
            self.pieces.append(dict(v=[(-p[0], p[1], p[2]) for p in verts], f=list(faces), mat=mat, part=part, bevel=bevel, flat=flat))

    def build(self, name, sharp_deg=38.0):
        bm = bmesh.new()
        lay = bm.faces.layers.int.new("part")
        for pc in self.pieces:
            t = bmesh.new()  # 조각마다 따로 지은 뒤 옮긴다(베벨이 면을 새로 만들어도 꼬리표가 안 섞이게)
            vs = [t.verts.new(U2B(p)) for p in pc["v"]]
            for f in pc["f"]:
                try:
                    t.faces.new([vs[i] for i in f])
                except ValueError:
                    pass
            bmesh.ops.remove_doubles(t, verts=t.verts[:], dist=1e-5)
            bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
            if pc["bevel"] > 0:
                edges = [e for e in t.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(30)]
                bmesh.ops.bevel(t, geom=edges, offset=pc["bevel"], segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
            mi = self.mat_names.index(pc["mat"])
            pi = self.part_names.index(pc["part"])
            t.verts.index_update()
            nv = [bm.verts.new(v.co) for v in t.verts]
            for f in t.faces:
                try:
                    nf = bm.faces.new([nv[v.index] for v in f.verts])
                except ValueError:
                    continue
                nf.material_index = mi
                nf[lay] = pi
                nf.smooth = not pc["flat"]
            t.free()
        bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
        for e in bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle(0) < math.radians(sharp_deg)
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob


# ---------------------------------------------------------------- 재질 노드 도우미
NT = None


def N(t, **kw):
    n = NT.nodes.new(t)
    for k, v in kw.items():
        setattr(n, k, v)
    return n


def setin(sock, v):
    if isinstance(v, bpy.types.NodeSocket):
        NT.links.new(v, sock)
    elif isinstance(v, (tuple, list)) and len(v) == 3 and sock.type == "RGBA":
        sock.default_value = (v[0], v[1], v[2], 1.0)
    else:
        sock.default_value = v


def M(op, a, b=None, c=None, clamp=False):
    n = N("ShaderNodeMath", operation=op)
    n.use_clamp = clamp
    setin(n.inputs[0], a)
    if b is not None: setin(n.inputs[1], b)
    if c is not None: setin(n.inputs[2], c)
    return n.outputs[0]


def mixc(f, a, b):
    n = N("ShaderNodeMix", data_type="RGBA")
    setin(n.inputs[0], f); setin(n.inputs[6], a); setin(n.inputs[7], b)
    return n.outputs[2]


def mixf(f, a, b):
    n = N("ShaderNodeMix", data_type="FLOAT")
    setin(n.inputs[0], f); setin(n.inputs[2], a); setin(n.inputs[3], b)
    return n.outputs[0]


def sstep(v, lo, hi):
    n = N("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
    setin(n.inputs[0], v); setin(n.inputs[1], lo); setin(n.inputs[2], hi)
    return n.outputs[0]


def noise(vec, scale, detail=4.0, rough=0.55, offset=0.0):
    v = vec
    if offset:
        mp = N("ShaderNodeVectorMath", operation="ADD")
        setin(mp.inputs[0], vec); mp.inputs[1].default_value = (offset, offset * 1.7, offset * 0.3)
        v = mp.outputs[0]
    n = N("ShaderNodeTexNoise")
    NT.links.new(v, n.inputs["Vector"])
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    n.inputs["Roughness"].default_value = rough
    return n.outputs[0]


def sepxyz(vec):
    n = N("ShaderNodeSeparateXYZ")
    NT.links.new(vec, n.inputs[0])
    return n.outputs[0], n.outputs[1], n.outputs[2]


def col(c):
    n = N("ShaderNodeRGB")
    n.outputs[0].default_value = (c[0], c[1], c[2], 1.0)
    return n.outputs[0]


def val(v):
    n = N("ShaderNodeValue")
    n.outputs[0].default_value = v
    return n.outputs[0]


def scalec(c, f):
    """색 × 숫자"""
    n = N("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
    n.inputs[0].default_value = 1.0
    setin(n.inputs[6], c)
    g = N("ShaderNodeCombineColor")
    setin(g.inputs[0], f); setin(g.inputs[1], f); setin(g.inputs[2], f)
    NT.links.new(g.outputs[0], n.inputs[7])
    return n.outputs[2]


MATS = {}


def worn(name, base, metal, rough, rust=0.4, chip=0.0, dirt=0.4, bump=0.4, under=(0.32, 0.32, 0.33), under_rough=0.4,
         bevel=0.005, grain=90.0, hook=None, rust_bias=None, dirt_col=(0.035, 0.03, 0.025)):
    """낡은 표면 재질. 좌표는 객체 좌표(=Blender 미터).
    hook(ctx) -> ctx['base'], ctx['rough'], ctx['metal'], ctx['height'], ctx['rustadd'], ctx['nochip'] 를 바꿀 수 있다."""
    global NT
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    NT = mat.node_tree
    NT.nodes.clear()
    tc = N("ShaderNodeTexCoord").outputs["Object"]
    geo = N("ShaderNodeNewGeometry")
    bev = N("ShaderNodeBevel", samples=4)
    bev.inputs["Radius"].default_value = bevel
    dotn = N("ShaderNodeVectorMath", operation="DOT_PRODUCT")
    NT.links.new(bev.outputs[0], dotn.inputs[0]); NT.links.new(geo.outputs["Normal"], dotn.inputs[1])
    edge = M("MULTIPLY", M("SUBTRACT", 1.0, dotn.outputs["Value"]), 5.0, clamp=True)
    aon = N("ShaderNodeAmbientOcclusion", samples=6)
    aon.inputs["Distance"].default_value = 0.12
    cav = sstep(M("SUBTRACT", 1.0, aon.outputs["AO"]), 0.05, 0.7)
    n1 = sstep(noise(tc, 5.0, 5.0, 0.6, 3.1), 0.3, 0.7)
    n2 = sstep(noise(tc, 28.0, 4.0, 0.6, 7.7), 0.3, 0.7)
    n3 = sstep(noise(tc, grain, 3.0, 0.5, 1.3), 0.3, 0.7)
    n4 = sstep(noise(tc, 11.0, 5.0, 0.65, 12.9), 0.3, 0.7)
    ctx = dict(tc=tc, edge=edge, cav=cav, n1=n1, n2=n2, n3=n3, n4=n4, geo=geo,
               base=scalec(col(base), M("ADD", 0.8, M("MULTIPLY", n2, 0.3))), metal=val(metal),
               rough=M("ADD", rough, M("MULTIPLY", M("SUBTRACT", n4, 0.5), 0.25), clamp=True), height=val(0.0), rustadd=val(0.0), nochip=val(0.0))
    if hook:
        hook(ctx)
    b, mt, rg, hgt = ctx["base"], ctx["metal"], ctx["rough"], ctx["height"]
    # 칠 벗겨짐
    chipmask = val(0.0)
    if chip > 0:
        g = M("ADD", M("ADD", M("MULTIPLY", n3, 0.35), M("MULTIPLY", n4, 0.45)), M("MULTIPLY", edge, 0.75))
        th = 0.90 - chip * 0.42
        chipmask = M("MULTIPLY", sstep(g, th, th + 0.03), M("SUBTRACT", 1.0, ctx["nochip"]), clamp=True)
        b = mixc(chipmask, b, scalec(col(under), M("ADD", 0.7, M("MULTIPLY", n3, 0.6))))
        mt = mixf(chipmask, mt, 1.0)
        rg = mixf(chipmask, rg, under_rough)
        hgt = M("SUBTRACT", hgt, M("MULTIPLY", chipmask, 0.25))
    # 녹
    rustmask = val(0.0)
    if rust > 0:
        f = M("ADD", M("ADD", M("MULTIPLY", n1, 0.5), M("MULTIPLY", n2, 0.3)), M("ADD", M("MULTIPLY", cav, 0.3), M("MULTIPLY", edge, 0.2)))
        f = M("ADD", f, M("ADD", M("MULTIPLY", chipmask, 0.18), ctx["rustadd"]))
        if rust_bias:
            f = M("ADD", f, rust_bias(ctx))
        th = 0.86 - rust * 0.5
        rustmask = sstep(f, th, th + 0.12)
        rc = mixc(n3, col((0.11, 0.035, 0.012)), col((0.36, 0.13, 0.035)))
        rc = mixc(sstep(n2, 0.35, 0.7), rc, col((0.06, 0.028, 0.016)))
        b = mixc(rustmask, b, rc)
        mt = mixf(rustmask, mt, 0.0)
        rg = mixf(rustmask, rg, 0.88)
        hgt = M("ADD", hgt, M("MULTIPLY", rustmask, M("ADD", 0.15, M("MULTIPLY", n3, 0.5))))
    # 때
    if dirt > 0:
        d = M("MULTIPLY", M("ADD", M("MULTIPLY", cav, 0.9), M("MULTIPLY", sstep(n1, 0.45, 0.8), 0.35)), dirt, clamp=True)
        b = mixc(d, b, col(dirt_col))
        rg = mixf(d, rg, 0.85)
        mt = mixf(d, mt, M("MULTIPLY", mt, 0.3))
    hgt = M("ADD", hgt, M("MULTIPLY", n3, 0.12))
    bmp = N("ShaderNodeBump")
    bmp.inputs["Strength"].default_value = bump
    bmp.inputs["Distance"].default_value = 0.002
    NT.links.new(hgt, bmp.inputs["Height"])
    NT.links.new(bev.outputs[0], bmp.inputs["Normal"])
    bsdf = N("ShaderNodeBsdfPrincipled")
    setin(bsdf.inputs["Base Color"], b); setin(bsdf.inputs["Metallic"], mt); setin(bsdf.inputs["Roughness"], rg)
    NT.links.new(bmp.outputs[0], bsdf.inputs["Normal"])
    em = N("ShaderNodeEmission")
    out = N("ShaderNodeOutputMaterial")
    NT.links.new(bsdf.outputs[0], out.inputs[0])
    img = N("ShaderNodeTexImage")
    MATS[name] = dict(mat=mat, base=b, metal=mt, rough=rg, bsdf=bsdf, em=em, out=out, img=img)
    return mat


def image_decal(ctx, path, u, v, mask=None):
    """그림(알파 포함)을 u,v(0~1 소켓)로 입힌다. 알파 소켓과 색 소켓을 돌려준다."""
    im = bpy.data.images.load(path)
    n = N("ShaderNodeTexImage", extension="CLIP")
    n.image = im
    cmb = N("ShaderNodeCombineXYZ")
    setin(cmb.inputs[0], u); setin(cmb.inputs[1], v)
    NT.links.new(cmb.outputs[0], n.inputs[0])
    a = n.outputs["Alpha"]
    if mask is not None:
        a = M("MULTIPLY", a, mask)
    return n.outputs["Color"], a


# ---------------------------------------------------------------- UV·굽기
def select_only(ob):
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob


def unwrap(ob, angle=66.0, margin=0.004, skip_mats=()):
    select_only(ob)
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    skip = [i for i, s in enumerate(ob.material_slots) if s.material and s.material.name in skip_mats]
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(me)
    for f in bm.faces:
        f.select = f.material_index not in skip
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=margin)
    except Exception as e:
        print("[pack]", e)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake_all(ob, size, tmpdir, samples=12, ao_samples=48):
    os.makedirs(tmpdir, exist_ok=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.use_denoising = False
    select_only(ob)
    names = [s.material.name for s in ob.material_slots if s.material and s.material.name in MATS]

    def run(tag, btype, spp, wire):
        img = bpy.data.images.new("bake_" + tag, size, size, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Non-Color"
        for nm in names:
            d = MATS[nm]
            nt = d["mat"].node_tree
            d["img"].image = img
            for n in nt.nodes:
                n.select = False
            d["img"].select = True
            nt.nodes.active = d["img"]
            for l in list(d["out"].inputs[0].links):
                nt.links.remove(l)
            if wire is None:
                nt.links.new(d["bsdf"].outputs[0], d["out"].inputs[0])
            else:
                for l in list(d["em"].inputs[0].links):
                    nt.links.remove(l)
                nt.links.new(d[wire], d["em"].inputs[0])
                nt.links.new(d["em"].outputs[0], d["out"].inputs[0])
        sc.cycles.samples = spp
        sc.render.bake.margin = 8
        sc.render.bake.use_clear = True
        if btype == "NORMAL":
            sc.render.bake.normal_space = "TANGENT"
        bpy.ops.object.bake(type=btype)
        arr = np.empty(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(arr)
        np.save(os.path.join(tmpdir, tag + ".npy"), arr.reshape(size, size, 4)[::-1])
        bpy.data.images.remove(img)
        print("[bake]", tag, "ok", flush=True)

    run("base", "EMIT", samples, "base")
    run("metal", "EMIT", 4, "metal")
    run("rough", "EMIT", samples, "rough")
    run("normal", "NORMAL", max(samples, 16), None)
    run("ao", "AO", ao_samples, None)


def compose(tmpdir, texdir, name):
    os.makedirs(texdir, exist_ok=True)
    subprocess.check_call([PY, "-I", os.path.join(HERE, "compose.py"), tmpdir, texdir, name])


def final_material(name, texdir, texname=None):
    """구운 텍스처로 만든 미리보기 재질(Unity에서 쓸 구성과 같다)"""
    global NT
    texname = texname or name
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    NT = mat.node_tree
    NT.nodes.clear()
    bsdf = N("ShaderNodeBsdfPrincipled")
    out = N("ShaderNodeOutputMaterial")
    NT.links.new(bsdf.outputs[0], out.inputs[0])

    def tex(suffix, cs):
        n = N("ShaderNodeTexImage")
        n.image = bpy.data.images.load(os.path.join(texdir, f"{texname}_{suffix}.png"))
        n.image.colorspace_settings.name = cs
        return n
    tb, tn, tm = tex("BaseColor", "sRGB"), tex("Normal", "Non-Color"), tex("Mask", "Non-Color")
    sep = N("ShaderNodeSeparateColor")
    NT.links.new(tm.outputs["Color"], sep.inputs[0])
    NT.links.new(scalec(tb.outputs["Color"], M("ADD", 0.35, M("MULTIPLY", sep.outputs[1], 0.65))), bsdf.inputs["Base Color"])
    NT.links.new(sep.outputs[0], bsdf.inputs["Metallic"])
    NT.links.new(M("SUBTRACT", 1.0, tm.outputs["Alpha"]), bsdf.inputs["Roughness"])
    nm = N("ShaderNodeNormalMap")
    NT.links.new(tn.outputs["Color"], nm.inputs["Color"])
    NT.links.new(nm.outputs[0], bsdf.inputs["Normal"])
    return mat


def split_part(ob, model, part, newname, keep_mat=None):
    """part 면만 떼어 새 객체로. 원본에서는 지운다."""
    pi = model.part_names.index(part)
    new = ob.copy()
    new.data = ob.data.copy()
    new.name = newname
    new.data.name = newname
    bpy.context.scene.collection.objects.link(new)
    for o, keep in ((new, True), (ob, False)):
        bm = bmesh.new()
        bm.from_mesh(o.data)
        lay = bm.faces.layers.int["part"]
        dele = [f for f in bm.faces if (f[lay] == pi) != keep]
        bmesh.ops.delete(bm, geom=dele, context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
    return new


def set_origin(ob, matrix_b):
    """객체 행렬을 matrix_b로 두고 모양은 제자리에 둔다."""
    inv = matrix_b.inverted() @ ob.matrix_world
    ob.data.transform(inv)
    ob.matrix_world = matrix_b


def tri_count(ob):
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)


def bounds_unity(ob, local=False):
    pts = [B2U((ob.matrix_world @ v.co) if not local else v.co) for v in ob.data.vertices]
    lo = [round(min(p[i] for p in pts), 3) for i in range(3)]
    hi = [round(max(p[i] for p in pts), 3) for i in range(3)]
    return lo, hi


def export_fbx(path, objs):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "EMPTY"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             embed_textures=False, use_custom_props=False, use_tspace=False)


# ---------------------------------------------------------------- 확인 렌더
def render_views(objs, outdir, name, views, res=(960, 720), ground_y=0.0, lens=55, emis=None):
    """views: [(꼬리표, Unity 방향 벡터(물체에서 카메라 쪽))]"""
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 48
    sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "Filmic" if "Filmic" in [i.identifier for i in bpy.types.ColorManagedViewSettings.bl_rna.properties["view_transform"].enum_items] else sc.view_settings.view_transform
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.47, 0.55, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.55
    pts = []
    for o in objs:
        pts += [o.matrix_world @ v.co for v in o.data.vertices]
    lo = Vector([min(p[i] for p in pts) for i in range(3)])
    hi = Vector([max(p[i] for p in pts) for i in range(3)])
    cen = (lo + hi) / 2
    rad = (hi - lo).length / 2
    # 바닥
    gm = bpy.data.meshes.new("ground")
    s = rad * 12
    gz = ground_y
    gm.from_pydata([(cen.x - s, cen.y - s, gz), (cen.x + s, cen.y - s, gz), (cen.x + s, cen.y + s, gz), (cen.x - s, cen.y + s, gz)], [], [(0, 1, 2, 3)])
    go = bpy.data.objects.new("ground", gm)
    sc.collection.objects.link(go)
    gmat = bpy.data.materials.new("ground")
    gmat.use_nodes = True
    gb = gmat.node_tree.nodes["Principled BSDF"]
    gb.inputs["Base Color"].default_value = (0.16, 0.16, 0.155, 1)
    gb.inputs["Roughness"].default_value = 0.8
    gm.materials.append(gmat)
    extra = [go]
    made = []
    for i, (tag, d) in enumerate(views):
        db = U2B(d).normalized()
        cam_d = bpy.data.cameras.new("cam")
        cam_d.lens = lens
        cam = bpy.data.objects.new("cam", cam_d)
        sc.collection.objects.link(cam)
        dist = rad / math.tan(math.atan(min(cam_d.sensor_width, cam_d.sensor_width * res[1] / res[0]) / 2 / lens)) * 1.08
        cam.location = cen + db * dist
        cam.rotation_euler = (cen - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.camera = cam
        lights = []
        right = db.cross(Vector((0, 0, 1))).normalized()
        for (off, energy, colr, size) in ((db * 0.6 + right * 0.9 + Vector((0, 0, 1.1)), 900, (1, 0.93, 0.82), 2.0),
                                          (db * 0.5 - right * 1.2 + Vector((0, 0, 0.5)), 350, (0.75, 0.85, 1), 3.0),
                                          (-db * 1.0 + Vector((0, 0, 1.3)), 600, (0.8, 0.9, 1), 2.0)):
            ld = bpy.data.lights.new("l", "AREA")
            ld.energy = energy * rad * rad * 0.2
            ld.color = colr
            ld.size = size * rad
            lo_ = bpy.data.objects.new("l", ld)
            lo_.location = cen + off.normalized() * rad * 3.2
            lo_.rotation_euler = (cen - lo_.location).to_track_quat("-Z", "Y").to_euler()
            sc.collection.objects.link(lo_)
            lights.append(lo_)
        p = os.path.join(outdir, f"{name}_{tag}.png")
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        made.append(p)
        for l in lights + [cam]:
            bpy.data.objects.remove(l)
    bpy.data.objects.remove(go)
    return made


# ---------------------------------------------------------------- 공통 마무리
def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    return a


def clay(ob):
    m = bpy.data.materials.new("clay")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (0.5, 0.5, 0.5, 1)
    b.inputs["Roughness"].default_value = 0.6
    ob.data.materials.clear()
    ob.data.materials.append(m)
    for p in ob.data.polygons:
        p.material_index = 0


def assign_materials(ob, model, mats):
    """mats: {재질 이름: bpy 재질}"""
    idx = [p.material_index for p in ob.data.polygons]  # clear()가 면 번호를 0으로 되돌리므로 따로 둔다
    ob.data.materials.clear()
    for nm in model.mat_names:
        ob.data.materials.append(mats[nm])
    ob.data.polygons.foreach_set("material_index", idx)
    ob.data.update()


def single_material(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.material_index = 0
