# 결말 「창고 앞 구급차」 차 · 들것 · 시신 가방(2026-12-15). Blender 5.2, 직접 하드서피스 모델링
#   blender -b --factory-startup --python build_vehicles.py -- <Resources/Ending/Vehicles 폴더> <작업 폴더> [사진 폴더]
# 좌표는 Unity 로컬(x 오른쪽, y 위, z 차 앞)로 적고, 물체를 만들 때 Blender로 바꾼다: (bx, by, bz) = (-x, -z, y)
# → 내보내기(axis_forward -Z, up Y, bake_space_transform)를 거치면 Unity에서 같은 좌표가 된다(병원 키트와 같은 약속).
# 구급차 원점 = EndingCinematics.BuildAmbulance의 root(바닥, 차 가운데 근처). 뒷면 z = -2.62, 앞 범퍼 z ≈ 3.12.
# 들것 원점 = 들것 가운데 바닥. 머리 쪽이 +z(차 쪽).
# 물체 이름 약속(코드가 찾는다): AmbulanceBody, LensRoofRed, LensRoofBlue, LensRearRed, LensRearBlue / Stretcher, BodyBag
# 재질 이름 약속(편집기 메뉴가 같은 이름의 .mat을 만든다): Amb_*
import bpy, bmesh, sys, os, math, json, random
import numpy as np
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
OUT, WORK = a[0], a[1]
SHOTS = a[2] if len(a) > 2 else None
TEX = os.path.join(OUT, "Textures")
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
col = sc.collection
rad = math.radians
V = lambda x, y, z: Vector((x, y, z))
C = Matrix(((-1, 0, 0), (0, 0, -1), (0, 1, 0)))
CT = C.transposed()

# ------------------------------------------------------------------ 재질(미리보기용 Blender 재질; Unity 재질은 편집기 메뉴가 같은 값으로 만든다)
# 이름: (sRGB 색, 거칠기(1-매끈함), 금속, 빛(색, 세기) 또는 None, 텍스처 또는 None)
MATS = {
    "Amb_Body":        ((0.80, 0.80, 0.78), 0.45, 0.15, None, "Amb_Body_BaseColor.png"),
    "Amb_BodyPlain":   ((0.76, 0.76, 0.74), 0.45, 0.15, None, None),
    "Amb_Trim":        ((0.045, 0.045, 0.05), 0.70, 0.0, None, None),
    "Amb_Under":       ((0.02, 0.02, 0.022), 0.80, 0.0, None, None),
    "Amb_Rubber":      ((0.028, 0.028, 0.028), 0.82, 0.0, None, None),
    "Amb_Glass":       ((0.012, 0.016, 0.02), 0.05, 0.0, None, None),
    "Amb_GlassFrosted":((0.22, 0.24, 0.26), 0.30, 0.0, None, None),
    "Amb_Wheel":       ((0.52, 0.53, 0.54), 0.50, 0.0, None, None),
    "Amb_Steel":       ((0.50, 0.51, 0.53), 0.45, 0.0, None, None),
    "Amb_Checker":     ((1, 1, 1), 0.45, 0.0, None, "Amb_Checker.png"),
    "Amb_Decal":       ((1, 1, 1), 0.55, 0.0, None, "Amb_Decal.png"),
    "Amb_RedStripe":   ((0.70, 0.06, 0.08), 0.55, 0.0, None, None),
    "Amb_Headlight":   ((0.72, 0.74, 0.76), 0.08, 0.0, ((1.0, 0.92, 0.78), 2.0), None),
    "Amb_TailLight":   ((0.40, 0.03, 0.03), 0.12, 0.0, ((1.0, 0.05, 0.03), 1.5), None),
    "Amb_Amber":       ((0.70, 0.36, 0.05), 0.12, 0.0, None, None),
    "Amb_LensRoofRed": ((0.45, 0.05, 0.05), 0.10, 0.0, ((1.0, 0.06, 0.04), 6.0), None),
    "Amb_LensRoofBlue":((0.05, 0.10, 0.45), 0.10, 0.0, ((0.08, 0.22, 1.0), 6.0), None),
    "Amb_LensRearRed": ((0.45, 0.05, 0.05), 0.10, 0.0, ((1.0, 0.06, 0.04), 6.0), None),
    "Amb_LensRearBlue":((0.05, 0.10, 0.45), 0.10, 0.0, ((0.08, 0.22, 1.0), 6.0), None),
    "Amb_Interior":    ((0.70, 0.71, 0.70), 0.60, 0.0, None, None),
    "Amb_Floor":       ((0.20, 0.23, 0.25), 0.65, 0.0, None, None),
    "Amb_Cabinet":     ((0.80, 0.80, 0.78), 0.55, 0.0, None, None),
    "Amb_CabinetGlass":((0.30, 0.33, 0.36), 0.15, 0.0, None, None),
    "Amb_Seat":        ((0.07, 0.11, 0.20), 0.50, 0.0, None, None),
    "Amb_Orange":      ((0.80, 0.30, 0.06), 0.65, 0.0, None, None),
    "Amb_O2":          ((0.85, 0.86, 0.86), 0.50, 0.0, None, None),
    "Amb_O2Green":     ((0.10, 0.40, 0.18), 0.50, 0.0, None, None),
    "Amb_Screen":      ((0.02, 0.02, 0.02), 0.10, 0.0, ((1, 1, 1), 1.0), "Amb_Screen.png"),
    "Amb_LED":         ((0.90, 0.90, 0.86), 0.30, 0.0, ((1.0, 0.95, 0.85), 3.0), None),
    # 들것 · 가방
    "Amb_Alu":         ((0.62, 0.63, 0.64), 0.50, 0.0, None, None),
    "Amb_Mattress":    ((0.06, 0.08, 0.13), 0.55, 0.0, None, None),
    "Amb_Strap":       ((0.72, 0.26, 0.06), 0.75, 0.0, None, None),
    "Amb_BodyBag":     ((0.018, 0.018, 0.02), 0.38, 0.0, None, None),
    "Amb_Zipper":      ((0.10, 0.10, 0.11), 0.50, 0.0, None, None),
    "Amb_Webbing":     ((0.05, 0.05, 0.055), 0.80, 0.0, None, None),
    "Amb_Tag":         ((0.78, 0.76, 0.70), 0.85, 0.0, None, None),
}

def s2l(c): return tuple(((x / 12.92) if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4) for x in c)

def make_mat(name):
    if name in bpy.data.materials: return bpy.data.materials[name]
    col_, rough, metal, emis, tex = MATS[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; p = nt.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*s2l(col_), 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if tex and os.path.exists(os.path.join(TEX, tex)):
        img = bpy.data.images.load(os.path.join(TEX, tex), check_existing=True)
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = img
        if name == "Amb_Screen":
            nt.links.new(tn.outputs["Color"], p.inputs["Emission Color"]); p.inputs["Emission Strength"].default_value = 1.0
        else:
            nt.links.new(tn.outputs["Color"], p.inputs["Base Color"])
            if name == "Amb_Decal": nt.links.new(tn.outputs["Alpha"], p.inputs["Alpha"])
    elif emis:
        p.inputs["Emission Color"].default_value = (*s2l(emis[0]), 1); p.inputs["Emission Strength"].default_value = emis[1]
    return m

# ------------------------------------------------------------------ 부품 등록(Unity 좌표의 bmesh)
PARTS = []
class Part: pass

def nb():
    b = bmesh.new(); b.loops.layers.uv.new("UVMap"); return b

def part(group, mat, b, bevel=None, hint=None, smooth=False, name=None):
    p = Part(); p.group, p.mat, p.b, p.bevel, p.hint, p.smooth, p.name = group, mat, b, bevel, hint, smooth, name or mat
    PARTS.append(p); return p

def box(group, mat, c, s, bevel=None, R=None, smooth=False):
    b = nb()
    r = bmesh.ops.create_cube(b, size=1.0)
    M = Matrix.Translation(V(*c)) @ ((R.to_4x4()) if R is not None else Matrix.Identity(4)) @ Matrix.Diagonal((s[0], s[1], s[2], 1.0))
    bmesh.ops.transform(b, matrix=M, verts=r["verts"])
    return part(group, mat, b, bevel=bevel, smooth=smooth)

def axis_rot(axis):
    if axis == "x": return Matrix.Rotation(rad(90), 4, "Y")
    if axis == "y": return Matrix.Rotation(rad(-90), 4, "X")
    return Matrix.Identity(4)

def cyl(group, mat, c, r, depth, axis="y", seg=16, r2=None, bevel=None, smooth=True):
    b = nb()
    M = Matrix.Translation(V(*c)) @ axis_rot(axis)
    bmesh.ops.create_cone(b, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=(r if r2 is None else r2), depth=depth, matrix=M)
    return part(group, mat, b, bevel=bevel, smooth=smooth)

def lathe(group, mat, c, prof, seg, axis="x", closed=True, hint=None, sign=1.0, mod=None):
    """prof: [(반지름, 축 방향 거리)]. axis 축 둘레로 돌린다. sign = -1이면 축 방향 거리를 뒤집는다(왼쪽 바퀴)"""
    b = nb(); rings = []
    for i in range(seg):
        t = 2 * math.pi * i / seg; ring = []
        for j, (r, d) in enumerate(prof):
            if mod: r = mod(i, j, r)
            d *= sign
            if axis == "x": co = V(c[0] + d, c[1] + r * math.cos(t), c[2] + r * math.sin(t))
            else: co = V(c[0] + r * math.cos(t), c[1] + d, c[2] + r * math.sin(t))
            ring.append(b.verts.new(co))
        rings.append(ring)
    n = len(prof); jm = n if closed else n - 1
    for i in range(seg):
        r0, r1 = rings[i], rings[(i + 1) % seg]
        for j in range(jm):
            j1 = (j + 1) % n
            try: b.faces.new((r0[j], r1[j], r1[j1], r0[j1]))
            except ValueError: pass
    bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
    return part(group, mat, b, hint=hint, smooth=True)

def frames_along(pts, fixed=None):
    out = []; prev_n = None
    for i, p in enumerate(pts):
        if i == 0: t = (pts[1] - pts[0])
        elif i == len(pts) - 1: t = (pts[-1] - pts[-2])
        else: t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
        t.normalize()
        if fixed is not None:
            bn = V(*fixed); n = t.cross(bn).normalized(); bn = n.cross(t).normalized()
        else:
            if prev_n is None:
                ref = V(0, 1, 0) if abs(t.y) < 0.9 else V(1, 0, 0)
                n = (ref - t * ref.dot(t)).normalized()
            else:
                n = (prev_n - t * prev_n.dot(t)).normalized()
            bn = t.cross(n)
        prev_n = n; out.append((t, n, bn))
    return out

def tube(group, mat, pts, r=0.016, sides=8, prof=None, fixed=None, caps=True):
    """polyline 둘레를 원(또는 prof: [(n, b)] 단면)으로 훑는다. 끝은 막는다"""
    pts = [V(*p) for p in pts]
    if prof is None: prof = [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)]
    b = nb(); rings = []
    fr = frames_along(pts, fixed)
    for i, p in enumerate(pts):
        t, n, bn = fr[i]
        scale = 1.0
        if 0 < i < len(pts) - 1:
            d0 = (pts[i] - pts[i - 1]).normalized(); d1 = (pts[i + 1] - pts[i]).normalized()
            cosh = max(0.3, math.sqrt(max(0.0, (1 + d0.dot(d1)) / 2)))
            scale = 1.0 / cosh
        ring = []
        for (pn, pb) in prof:
            off = n * pn + bn * pb
            # 꺾인 곳은 단면을 꺾인 방향으로만 늘인다
            if scale != 1.0:
                along = off.dot(t)
                off = off + (scale - 1.0) * 0.0 * t
            ring.append(b.verts.new(p + off))
        rings.append(ring)
    k = len(prof)
    for i in range(len(pts) - 1):
        for j in range(k):
            j1 = (j + 1) % k
            b.faces.new((rings[i][j], rings[i][j1], rings[i + 1][j1], rings[i + 1][j]))
    if caps:
        b.faces.new(list(reversed(rings[0]))); b.faces.new(rings[-1])
    return part(group, mat, b, smooth=True)

def fillet(pts, r, n=4, closed=False):
    """꺾인 곳을 둥글게(2차 베지어)"""
    P = [V(*p) for p in pts]; out = []
    N = len(P)
    for i in range(N):
        if not closed and (i == 0 or i == N - 1): out.append(P[i]); continue
        p0, p1, p2 = P[i - 1], P[i], P[(i + 1) % N]
        d0 = (p0 - p1); d2 = (p2 - p1)
        rr = min(r, d0.length * 0.45, d2.length * 0.45)
        a_ = p1 + d0.normalized() * rr; c_ = p1 + d2.normalized() * rr
        for k in range(n + 1):
            t = k / n
            out.append((1 - t) ** 2 * a_ + 2 * (1 - t) * t * p1 + t * t * c_)
    return out

# ---------------- 평면 위의 부품(창 · 이음선 · 표지)
class Plane:
    def __init__(self, O, U, Vv, N): self.O, self.U, self.V, self.N = V(*O), V(*U).normalized(), V(*Vv).normalized(), V(*N).normalized()
    def P(self, u, v, h=0.0): return self.O + self.U * u + self.V * v + self.N * h

def side_plane(s):  # 옆면(x = s): u = z, v = y
    return Plane((s * 1.0, 0, 0), (0, 0, 1), (0, 1, 0), (s, 0, 0))

def poly_area(poly):
    return 0.5 * sum(poly[i][0] * poly[(i + 1) % len(poly)][1] - poly[(i + 1) % len(poly)][0] * poly[i][1] for i in range(len(poly)))

def offset_poly(poly, d):
    """2D 다각형을 바깥으로 d(음수면 안으로)"""
    ccw = poly_area(poly) > 0; n = len(poly); out = []
    for i in range(n):
        p0, p1, p2 = poly[i - 1], poly[i], poly[(i + 1) % n]
        def nrm(a_, b_):
            dx, dy = b_[0] - a_[0], b_[1] - a_[1]; L = math.hypot(dx, dy) or 1
            return ((dy / L, -dx / L) if ccw else (-dy / L, dx / L))
        n0, n1 = nrm(p0, p1), nrm(p1, p2)
        mx, my = n0[0] + n1[0], n0[1] + n1[1]; L = math.hypot(mx, my) or 1
        mx, my = mx / L, my / L
        cosh = max(0.35, mx * n0[0] + my * n0[1])
        out.append((p1[0] + mx * d / cosh, p1[1] + my * d / cosh))
    return out

def rrect(u0, v0, u1, v1, r, n=3):
    pts = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    return [(p.x, p.y) for p in fillet([(x, y, 0) for x, y in pts], r, n, closed=True)]

def round_poly(poly, r, n=3):
    return [(p.x, p.y) for p in fillet([(x, y, 0) for x, y in poly], r, n, closed=True)]

def plane_hint(pl):
    ref = pl.O - pl.N * 3.0
    return lambda cen: ref + (cen - ref) - pl.N * 0  # 아래 realize에서 ref만 쓴다

def flat_poly(group, mat, pl, poly, h, uvs=None):
    b = nb(); uvl = b.loops.layers.uv["UVMap"]
    vs = [b.verts.new(pl.P(u, v, h)) for (u, v) in poly]
    f = b.faces.new(vs)
    if uvs:
        for lp, uv in zip(f.loops, uvs): lp[uvl].uv = uv
    p = part(group, mat, b); p.hint = ("plane", pl); p.no_ao = True; return p

def ring_solid(group, mat, pl, inner, outer, h0, h1):
    b = nb(); n = len(inner)
    I0 = [b.verts.new(pl.P(u, v, h0)) for u, v in inner]; I1 = [b.verts.new(pl.P(u, v, h1)) for u, v in inner]
    O0 = [b.verts.new(pl.P(u, v, h0)) for u, v in outer]; O1 = [b.verts.new(pl.P(u, v, h1)) for u, v in outer]
    for i in range(n):
        j = (i + 1) % n
        b.faces.new((I1[i], I1[j], O1[j], O1[i])); b.faces.new((O0[i], O0[j], I0[j], I0[i]))
        b.faces.new((O1[i], O1[j], O0[j], O0[i])); b.faces.new((I0[i], I0[j], I1[j], I1[i]))
    return part(group, mat, b)

def window(group, pl, poly, glass="Amb_Glass", rub=0.024, lift=0.007, glass_h=0.003):
    flat_poly(group, glass, pl, poly, glass_h)
    ring_solid(group, "Amb_Rubber", pl, offset_poly(poly, 0.004), offset_poly(poly, rub), -0.002, lift)

def seam(group, pl, poly, w=0.007, h=0.0055, mat="Amb_Under", closed=True):
    if closed:
        ring_solid(group, mat, pl, offset_poly(poly, -w / 2), offset_poly(poly, w / 2), -0.001, h)
    else:
        for i in range(len(poly) - 1):
            (u0, v0), (u1, v1) = poly[i], poly[i + 1]
            du, dv = u1 - u0, v1 - v0; L = math.hypot(du, dv); nu, nv = -dv / L * w / 2, du / L * w / 2
            flat_poly(group, mat, pl, [(u0 - nu, v0 - nv), (u1 - nu, v1 - nv), (u1 + nu, v1 + nv), (u0 + nu, v0 + nv)], h)

ATLAS = {"title": (0, 0, 2048, 400), "station": (0, 420, 2048, 660), "star": (0, 680, 512, 1192), "plate": (560, 700, 1584, 916),
         "call": (560, 940, 2048, 1100), "chevron": (0, 1220, 1024, 1732), "front": (1040, 1220, 2048, 1460),
         "label": (1040, 1480, 2048, 1640), "fuel": (1040, 1660, 1296, 1916)}

def decal(group, region, center, n, up, w, h=None, mat="Amb_Decal", lift=0.004, full_uv=False):
    """center(Unity), n 바깥 법선, up 위 방향. 읽는 오른쪽 = n × up(Unity 왼손 좌표에서 밖에서 보아 오른쪽)"""
    n = V(*n).normalized(); up = V(*up).normalized(); up = (up - n * up.dot(n)).normalized()
    right = n.cross(up).normalized()
    if full_uv: u0, v0, u1, v1 = 0.0, 0.0, 1.0, 1.0
    else:
        x0, y0, x1, y1 = ATLAS[region]
        u0, u1 = x0 / 2048, x1 / 2048; v0, v1 = 1 - y1 / 2048, 1 - y0 / 2048
        if h is None: h = w * (y1 - y0) / (x1 - x0)
    c = V(*center) + n * lift
    b = nb(); uvl = b.loops.layers.uv["UVMap"]
    pts = [c - right * w / 2 - up * h / 2, c + right * w / 2 - up * h / 2, c + right * w / 2 + up * h / 2, c - right * w / 2 + up * h / 2]
    vs = [b.verts.new(p) for p in pts]; f = b.faces.new(vs)
    for lp, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]): lp[uvl].uv = uv
    p = part(group, mat, b); p.hint = ("dir", n); p.no_ao = True; return p

def strip_uv(group, mat, pl, u0, u1, v0, v1, h, tile_u, tile_v):
    """평면 위 띠(바둑무늬): UV를 길이 / 반복 크기로"""
    b = nb(); uvl = b.loops.layers.uv["UVMap"]
    vs = [b.verts.new(pl.P(u, v, h)) for (u, v) in [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]]
    f = b.faces.new(vs)
    # 읽는 방향과 무관한 반복 무늬 — 왼쪽 면에서도 같은 무늬가 이어지게 z 기준
    for lp, (u, v) in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]): lp[uvl].uv = (u / tile_u, (v - v0) / tile_v)
    p = part(group, mat, b); p.hint = ("plane", pl); p.no_ao = True; return p

# ================================================================== 구급차
G = "amb"
W = 1.0
FA, RA, WR = 2.05, -1.15, 0.345   # 앞 · 뒤 바퀴 z, 바퀴 반지름
AR, AY = 0.43, 0.35               # 바퀴집 반지름 · 중심 높이
SILL = 0.42

def arch(zc, front_to_back=True):
    t0 = math.asin((SILL - AY) / AR); pts = []
    for k in range(13):
        t = t0 + (math.pi - 2 * t0) * k / 12
        pts.append((zc + AR * math.cos(t), AY + AR * math.sin(t)))
    return pts

prof = [(-2.62, SILL), (-2.62, 2.58), (1.10, 2.58), (1.30, 2.555), (1.45, 2.43), (1.55, 2.23), (1.62, 2.02), (2.30, 1.33), (2.40, 1.29),
        (2.80, 1.16), (2.96, 1.07), (3.03, 0.86), (3.02, 0.62), (2.98, 0.45)]
prof += arch(FA) + arch(RA)

def body_shell():
    b = nb(); L, R_ = [], []
    for (z, y) in prof:
        L.append(b.verts.new(V(-W, y, z))); R_.append(b.verts.new(V(W, y, z)))
    n = len(prof)
    b.faces.new(L); b.faces.new(list(reversed(R_)))
    for i in range(n):
        j = (i + 1) % n; b.faces.new((L[i], L[j], R_[j], R_[i]))
    # 앞쪽은 위에서 보아 둥글게 좁힌다
    for v in b.verts:
        z = v.co.z
        if z > 2.45:
            t = (z - 2.45) / 0.6; v.co.x *= 1 - 0.13 * t * t
        if v.co.y > 2.3:  # 지붕 쪽 아주 살짝 안으로(텀블홈)
            v.co.x *= 1 - 0.02 * (v.co.y - 2.3) / 0.28
    return part(G, "Amb_Body", b, bevel=(0.085, 4), name="BodyShell")

body_p = body_shell()

# ---- 옆면: 창 · 문틈 · 띠 · 글자
for s in (-1, 1):
    pl = side_plane(s)
    # 운전석 · 조수석 문 창
    window(G, pl, round_poly([(1.06, 1.42), (2.10, 1.42), (1.66, 1.93), (1.06, 1.93)], 0.05))
    # 환자실 앞 옆 창(젖빛) — 오른쪽은 미닫이문 창
    window(G, pl, rrect(0.10, 1.52, 0.84, 1.97, 0.05), glass="Amb_GlassFrosted")
    # 앞문 틈
    seam(G, pl, round_poly([(1.0, 0.46), (1.55, 0.46), (1.63, 0.83), (2.27, 0.84), (2.33, 1.30), (1.64, 1.99), (1.0, 1.99)], 0.03))
    if s == 1:
        seam(G, pl, rrect(-0.03, 0.46, 0.93, 2.24, 0.05))                          # 미닫이문
        box(G, "Amb_Trim", (1.004, 1.468, -0.62), (0.02, 0.022, 1.14), bevel=(0.006, 2))  # 미닫이문 레일 덮개
        box(G, "Amb_Trim", (1.012, 1.37, 0.78), (0.026, 0.045, 0.17), bevel=(0.01, 2))   # 미닫이문 손잡이
        box(G, "Amb_Trim", (0.97, 0.40, 0.45), (0.14, 0.05, 0.96), bevel=(0.012, 2))    # 발판
    else:
        decal(G, "fuel", (-1.0, 0.80, -0.30), (-1, 0, 0), (0, 1, 0), 0.13)               # 연료 주입구
    box(G, "Amb_Trim", (s * 1.012, 1.37, 1.13), (0.026, 0.045, 0.17), bevel=(0.01, 2))  # 앞문 손잡이
    # 반사 바둑무늬 띠(노랑 · 초록 두 줄), 아래 빨간 가는 줄
    strip_uv(G, "Amb_Checker", pl, -2.57, 2.42, 0.98, 1.28, 0.004, 0.30, 0.30)
    flat_poly(G, "Amb_RedStripe", pl, [(-2.57, 0.935), (2.42, 0.935), (2.42, 0.955), (-2.57, 0.955)], 0.004)
    # 글자: 「119 구급대」(뒤쪽 창 없는 판), 「해령소방서」, 아래 「화재·구조·구급 신고는 119」
    decal(G, "title", (s * 1.0, 1.70, -1.30), (s, 0, 0), (0, 1, 0), 1.95)
    decal(G, "station", (s * 1.0, 2.13, -1.30), (s, 0, 0), (0, 1, 0), 1.25)
    decal(G, "call", (s * 1.0, 0.86, -2.07), (s, 0, 0), (0, 1, 0), 0.80)
    # 옆 표시등(앞 펜더 주황)
    box(G, "Amb_Amber", (s * 0.992, 0.93, 2.62), (0.02, 0.05, 0.11), bevel=(0.008, 2))
    # 거울: 팔 + 머리 + 거울 유리
    tube(G, "Amb_Trim", [(s * 0.97, 1.33, 2.17), (s * 1.10, 1.36, 2.15), (s * 1.17, 1.46, 2.12)], r=0.016)
    box(G, "Amb_Trim", (s * 1.19, 1.62, 2.11), (0.06, 0.36, 0.17), bevel=(0.025, 3))
    decal(G, None, (s * 1.19, 1.62, 2.023), (0, 0, -1), (0, 1, 0), 0.13, 0.31, mat="Amb_Glass", lift=0.0, full_uv=True)
    # 바퀴집 안감(검정 반원통) + 안쪽 막음 판
    for zc in (FA, RA):
        prof_l = [(AR + 0.005, 0.62), (AR + 0.035, 0.62), (AR + 0.035, 0.985), (AR + 0.005, 0.985)]
        b = nb(); seg = 14; rings = []
        t0 = math.asin((SILL - AY) / AR) - 0.05
        for i in range(seg + 1):
            t = t0 + (math.pi - 2 * t0) * i / seg
            rings.append([b.verts.new(V(s * d, AY + r * math.sin(t), zc + r * math.cos(t))) for (r, d) in prof_l])
        for i in range(seg):
            for j in range(4):
                j1 = (j + 1) % 4
                b.faces.new((rings[i][j], rings[i + 1][j], rings[i + 1][j1], rings[i][j1]))
        b.faces.new(rings[0]); b.faces.new(list(reversed(rings[-1])))
        part(G, "Amb_Under", b)
        # 안쪽 막음(반원판)
        b = nb(); cen = b.verts.new(V(s * 0.62, AY, zc)); ring = []
        for i in range(seg + 1):
            t = t0 + (math.pi - 2 * t0) * i / seg
            ring.append(b.verts.new(V(s * 0.62, AY + (AR + 0.03) * math.sin(t), zc + (AR + 0.03) * math.cos(t))))
        ring.append(b.verts.new(V(s * 0.62, 0.15, zc - AR)));
        ring.insert(0, b.verts.new(V(s * 0.62, 0.15, zc + AR)))
        for i in range(len(ring) - 1): b.faces.new((cen, ring[i], ring[i + 1]))
        p = part(G, "Amb_Under", b); p.hint = ("dir", V(-s, 0, 0) * -1)
        # 흙받이(바퀴 뒤)
        box(G, "Amb_Rubber", (s * 0.86, 0.27, zc - 0.50), (0.24, 0.30, 0.012))

# ---- 앞
ws_b, ws_t = V(0, 1.33, 2.30), V(0, 2.02, 1.62)
wsV = (ws_t - ws_b); wsL = wsV.length; wsV.normalize(); wsN = V(0, -wsV.z, wsV.y) if V(0, -wsV.z, wsV.y).z > 0 else V(0, wsV.z, -wsV.y)
ws = Plane(ws_b, (1, 0, 0), wsV, wsN)
window(G, ws, rrect(-0.86, 0.035, 0.86, wsL - 0.035, 0.07, 3))
for xw in (-0.62, 0.05):
    tube(G, "Amb_Trim", [ws.P(xw, 0.06, 0.02), ws.P(xw + 0.55, 0.13, 0.02)], r=0.008)
cap = Plane((0, 2.23, 1.55), (1, 0, 0), (0, 0.92, -0.38), (0, 0.38, 0.92))
decal(G, "front", tuple(cap.P(0, 0, 0)), tuple(cap.N), tuple(cap.V), 0.95, lift=0.006)
for s in (-1, 1):
    box(G, "Amb_Headlight", (s * 0.60, 0.98, 2.995), (0.36, 0.14, 0.09), bevel=(0.03, 3))
    box(G, "Amb_Trim", (s * 0.60, 0.98, 2.985), (0.39, 0.17, 0.08), bevel=(0.035, 3))
    box(G, "Amb_Amber", (s * 0.85, 0.98, 2.94), (0.08, 0.10, 0.09), bevel=(0.02, 2))
    cyl(G, "Amb_Headlight", (s * 0.68, 0.50, 3.105), 0.042, 0.03, axis="z", seg=14)
box(G, "Amb_Under", (0, 0.86, 3.005), (0.70, 0.22, 0.06), bevel=(0.02, 2))     # 그릴 바탕
for k in range(3):
    box(G, "Amb_Trim", (0, 0.79 + k * 0.07, 3.03), (0.68, 0.022, 0.03), bevel=(0.006, 1))
box(G, "Amb_Trim", (0, 0.55, 2.985), (1.90, 0.30, 0.27), bevel=(0.09, 4))        # 앞 범퍼
box(G, "Amb_Under", (0, 0.44, 3.10), (1.1, 0.06, 0.04), bevel=(0.01, 1))        # 아래 공기 구멍
decal(G, "plate", (0, 0.58, 3.12), (0, 0, 1), (0, 1, 0), 0.52, lift=0.003)
# 경광등 막대(지붕 앞)
box(G, "Amb_Trim", (0, 2.615, 0.95), (1.58, 0.07, 0.34), bevel=(0.02, 2))
for s in (-0.55, 0.55):
    box(G, "Amb_Trim", (s, 2.585, 0.95), (0.08, 0.03, 0.30))
box(G, "Amb_LensRoofRed", (-0.40, 2.70, 0.95), (0.74, 0.105, 0.30), bevel=(0.035, 3), smooth=True).name = "LensRoofRed"
box(G, "Amb_LensRoofBlue", (0.40, 2.70, 0.95), (0.74, 0.105, 0.30), bevel=(0.035, 3), smooth=True).name = "LensRoofBlue"
box(G, "Amb_Trim", (0, 2.70, 0.95), (0.06, 0.10, 0.28), bevel=(0.01, 1))
box(G, "Amb_Trim", (0, 2.63, 1.13), (0.30, 0.09, 0.07), bevel=(0.02, 2))     # 확성기
# 지붕 위 환기구
box(G, "Amb_BodyPlain", (0, 2.60, -1.2), (0.42, 0.05, 0.42), bevel=(0.02, 2)).name = "RoofVent"

# ---- 뒤
rear = Plane((0, 0, -2.62), (-1, 0, 0), (0, 1, 0), (0, 0, -1))   # u = -x(뒤에서 보아 오른쪽이 +x… 여기선 쓰지 않음)
seam(G, rear, rrect(-0.94, 0.77, 0.94, 2.42, 0.04), w=0.03, h=0.006, mat="Amb_Rubber")
box(G, "Amb_LensRearRed", (-0.80, 2.475, -2.635), (0.22, 0.07, 0.04), bevel=(0.012, 2), smooth=True).name = "LensRearRed"
box(G, "Amb_LensRearBlue", (0.80, 2.475, -2.635), (0.22, 0.07, 0.04), bevel=(0.012, 2), smooth=True).name = "LensRearBlue"
box(G, "Amb_Headlight", (0, 2.475, -2.635), (0.34, 0.06, 0.035), bevel=(0.01, 2))     # 작업등
for s in (-1, 1):
    box(G, "Amb_TailLight", (s * 0.95, 1.25, -2.64), (0.06, 0.55, 0.04), bevel=(0.012, 2), smooth=True)
    box(G, "Amb_Amber", (s * 0.95, 0.92, -2.64), (0.06, 0.10, 0.04), bevel=(0.01, 2))
    box(G, "Amb_TailLight", (s * 0.72, 0.52, -2.865), (0.16, 0.04, 0.012))           # 범퍼 반사판
box(G, "Amb_Trim", (0, 0.50, -2.73), (1.98, 0.22, 0.24), bevel=(0.05, 3))            # 뒤 범퍼
box(G, "Amb_Steel", (0, 0.615, -2.74), (1.30, 0.012, 0.22), bevel=(0.004, 1))        # 발판 철판
for k in range(9):
    box(G, "Amb_Trim", (0, 0.623, -2.65 - k * 0.022), (1.26, 0.004, 0.006))
decal(G, "plate", (0, 0.47, -2.85), (0, 0, -1), (0, 1, 0), 0.52, lift=0.002)

# ---- 활짝 연 뒷문 두 짝(밖으로 90도)
for s in (-1, 1):
    zc, zl = -3.115, 0.91
    box(G, "Amb_BodyPlain", (s * 1.027, 1.60, zc), (0.05, 1.64, zl), bevel=(0.018, 3)).name = "RearDoor"
    out = Plane((s * 1.052, 0, 0), (0, 0, 1), (0, 1, 0), (s, 0, 0))
    inn = Plane((s * 1.002, 0, 0), (0, 0, 1), (0, 1, 0), (-s, 0, 0))
    wpoly = rrect(-3.50, 1.80, -2.76, 2.28, 0.05)
    box(G, "Amb_Glass", (s * 1.027, 2.04, -3.13), (0.056, 0.47, 0.73))
    ring_solid(G, "Amb_Rubber", out, offset_poly(wpoly, 0.004), offset_poly(wpoly, 0.024), -0.002, 0.006)
    ring_solid(G, "Amb_Rubber", inn, offset_poly(wpoly, 0.004), offset_poly(wpoly, 0.024), -0.002, 0.006)
    decal(G, "chevron", (s * 1.052, 1.08, zc), (s, 0, 0), (0, 1, 0), 0.80, 0.40)
    decal(G, "star", (s * 1.052, 1.52, zc), (s, 0, 0), (0, 1, 0), 0.34)
    # 안쪽 내장판 · 손잡이
    box(G, "Amb_Interior", (s * 0.997, 1.25, zc), (0.012, 0.85, 0.80), bevel=(0.004, 1))
    box(G, "Amb_Trim", (s * 0.985, 1.35, zc - 0.33), (0.03, 0.16, 0.04), bevel=(0.008, 2))
    # 경첩 셋(바깥 모서리)
    for hy in (0.95, 1.6, 2.25):
        box(G, "Amb_Trim", (s * 1.03, hy, -2.645), (0.075, 0.10, 0.05), bevel=(0.008, 1))

# ---- 차대 · 아래
for s in (-1, 1):
    box(G, "Amb_Under", (s * 0.42, 0.33, 0.0), (0.08, 0.14, 5.0))
box(G, "Amb_Under", (0, 0.36, 2.35), (1.16, 0.12, 1.0))                     # 엔진 아래
box(G, "Amb_Under", (-0.33, 0.30, -0.35), (0.50, 0.22, 0.6), bevel=(0.03, 2))  # 연료통
cyl(G, "Amb_Under", (0.0, AY, RA), 0.05, 1.6, axis="x", seg=10)              # 뒤 차축
cyl(G, "Amb_Under", (0.0, AY + 0.03, FA), 0.04, 1.6, axis="x", seg=10)
tube(G, "Amb_Trim", [(0.55, 0.28, 1.2), (0.55, 0.26, -1.9), (0.62, 0.24, -2.55)], r=0.03)  # 배기관
box(G, "Amb_Under", (0, 0.40, -0.2), (1.16, 0.04, 4.6))                     # 바닥 밑판(맞은편이 비쳐 보이지 않게)

# ---- 바퀴
def tire_prof():
    p = [(0.205, -0.095), (0.24, -0.107), (0.29, -0.110), (0.322, -0.103), (0.338, -0.094)]
    tread = [-0.09, -0.068, -0.068, -0.056, -0.056, -0.022, -0.022, -0.010, -0.010, 0.010, 0.010, 0.022, 0.022, 0.056, 0.056, 0.068, 0.068, 0.09]
    for k, d in enumerate(tread):
        groove = (k % 4) in (1, 2) and 0 < k < len(tread) - 1
        p.append((WR - (0.009 if groove else 0.0), d))
    p += [(0.338, 0.094), (0.322, 0.103), (0.29, 0.110), (0.24, 0.107), (0.205, 0.095)]
    return p
TP = tire_prof()
SHOULDER = {5, 6, len(TP) - 7, len(TP) - 6}
def tire_mod(i, j, r):
    return r - (0.006 if (j in SHOULDER and i % 2 == 0) else 0.0)
rim_prof = [(0.0, 0.080), (0.045, 0.078), (0.06, 0.062), (0.095, 0.072), (0.14, 0.070), (0.17, 0.056), (0.195, 0.060), (0.205, 0.090),
            (0.216, 0.100), (0.205, 0.100), (0.193, 0.066), (0.193, -0.09), (0.214, -0.10)]
for s in (-1, 1):
    for zc in (FA, RA):
        cx = s * 0.85
        lathe(G, "Amb_Rubber", (cx, WR, zc), TP, 48, axis="x", closed=True, mod=tire_mod)
        lathe(G, "Amb_Wheel", (cx, WR, zc), rim_prof, 36, axis="x", closed=False, sign=s, hint=("pt", V(cx - s * 0.5, WR, zc)))
        for k in range(8):
            t = 2 * math.pi * (k + 0.5) / 8
            cyl(G, "Amb_Under", (cx + s * 0.0655, WR + 0.153 * math.cos(t), zc + 0.153 * math.sin(t)), 0.022, 0.004, axis="x", seg=10)
        for k in range(6):
            t = 2 * math.pi * k / 6
            cyl(G, "Amb_Steel", (cx + s * 0.082, WR + 0.075 * math.cos(t), zc + 0.075 * math.sin(t)), 0.012, 0.02, axis="x", seg=6)
        cyl(G, "Amb_Steel", (cx + s * 0.085, WR, zc), 0.045, 0.012, axis="x", seg=16, bevel=(0.004, 1))

# ---- 실내(뒷문 안)
CAV = dict(x=0.92, y0=0.78, y1=2.40, z0=-2.75, z1=0.93)
box(G, "Amb_Floor", (0, 0.77, -0.85), (1.84, 0.02, 3.56))
box(G, "Amb_Steel", (0, 0.786, -2.58), (1.84, 0.012, 0.08))
box(G, "Amb_Interior", (-0.905, 1.59, -0.85), (0.02, 1.62, 3.56))
box(G, "Amb_Interior", (0.905, 1.59, -0.85), (0.02, 1.62, 3.56))
box(G, "Amb_Interior", (0, 2.39, -0.85), (1.84, 0.02, 3.56))
box(G, "Amb_Interior", (0, 1.59, 0.92), (1.84, 1.62, 0.02))
box(G, "Amb_Glass", (0, 1.80, 0.905), (0.60, 0.30, 0.01))
box(G, "Amb_Trim", (0, 1.80, 0.907), (0.66, 0.36, 0.006))
# 왼쪽: 긴 의자 + 위 수납장(반투명 미닫이)
box(G, "Amb_Cabinet", (-0.69, 0.99, -1.45), (0.42, 0.40, 1.50), bevel=(0.01, 1))
box(G, "Amb_Seat", (-0.69, 1.235, -1.45), (0.44, 0.09, 1.50), bevel=(0.03, 3))
box(G, "Amb_Seat", (-0.865, 1.55, -1.45), (0.07, 0.52, 1.50), bevel=(0.025, 3))
box(G, "Amb_Cabinet", (-0.75, 2.08, -0.85), (0.32, 0.58, 3.40), bevel=(0.01, 1))
for k, zc in enumerate((-2.13, -1.29, -0.45, 0.39)):
    box(G, "Amb_CabinetGlass", (-0.587, 2.08, zc), (0.012, 0.48, 0.80))
    box(G, "Amb_Trim", (-0.578, 2.08, zc + 0.34), (0.012, 0.10, 0.025))
decal(G, "label", (-0.581, 2.36, -1.29), (1, 0, 0), (0, 1, 0), 0.40, lift=0.003)
box(G, "Amb_Orange", (-0.68, 1.40, -2.02), (0.36, 0.24, 0.50), bevel=(0.05, 3))   # 응급 가방
box(G, "Amb_Trim", (-0.68, 1.525, -2.02), (0.05, 0.015, 0.42))
box(G, "Amb_Orange", (-0.70, 1.36, -1.05), (0.30, 0.16, 0.36), bevel=(0.04, 2))    # 기도 확보 가방
# 오른쪽: 뒤 구석 키 큰 수납장 · 산소통 · 감시 장치
box(G, "Amb_Cabinet", (0.73, 1.58, -2.22), (0.34, 1.60, 0.60), bevel=(0.01, 1))
for yy in (1.02, 1.27, 1.52):
    box(G, "Amb_Under", (0.559, yy, -2.22), (0.004, 0.006, 0.56))
    box(G, "Amb_Steel", (0.553, yy - 0.10, -2.22), (0.015, 0.02, 0.16))
box(G, "Amb_CabinetGlass", (0.559, 2.03, -2.22), (0.006, 0.55, 0.54))
cyl(G, "Amb_O2", (0.78, 1.40, -1.55), 0.085, 1.10, axis="y", seg=20)
cyl(G, "Amb_O2Green", (0.78, 1.995, -1.55), 0.085, 0.09, axis="y", seg=20, r2=0.03)
cyl(G, "Amb_Steel", (0.78, 2.07, -1.55), 0.022, 0.07, axis="y", seg=10)
cyl(G, "Amb_Steel", (0.73, 2.08, -1.55), 0.035, 0.03, axis="x", seg=14)
for yy in (1.15, 1.70):
    cyl(G, "Amb_Trim", (0.78, yy, -1.55), 0.092, 0.035, axis="y", seg=20)
tube(G, "Amb_Trim", [(0.74, 2.06, -1.55), (0.66, 2.0, -1.45), (0.62, 1.7, -1.3)], r=0.007)
box(G, "Amb_Trim", (0.865, 1.86, -0.75), (0.08, 0.06, 0.10))
box(G, "Amb_Trim", (0.76, 1.86, -0.75), (0.14, 0.24, 0.33), bevel=(0.015, 2))
decal(G, None, (0.689, 1.87, -0.75), (-1, 0, 0), (0, 1, 0), 0.27, 0.16, mat="Amb_Screen", lift=0.0, full_uv=True)
# 천장: 조명 패널 둘 · 손잡이 봉
for zc in (-1.9, -0.4):
    box(G, "Amb_Trim", (0, 2.375, zc), (0.54, 0.012, 0.74))
    box(G, "Amb_LED", (0, 2.368, zc), (0.50, 0.012, 0.70))
tube(G, "Amb_Steel", fillet([(0.35, 2.385, -2.4), (0.35, 2.28, -2.3), (0.35, 2.28, 0.6), (0.35, 2.385, 0.7)], 0.06, 3), r=0.016)
tube(G, "Amb_Steel", [(0.35, 2.28, -0.85), (0.35, 2.385, -0.85)], r=0.014)
# 들것 고정 레일 · 고정쇠
for xr in (-0.10, 0.40):
    box(G, "Amb_Steel", (xr, 0.795, -0.95), (0.045, 0.03, 3.0), bevel=(0.006, 1))
box(G, "Amb_Trim", (0.15, 0.84, 0.55), (0.55, 0.10, 0.14), bevel=(0.02, 2))
# 앞 칸막이 아래 보조 의자(뒤를 본다)
box(G, "Amb_Seat", (-0.30, 1.22, 0.70), (0.45, 0.09, 0.42), bevel=(0.03, 2))
box(G, "Amb_Seat", (-0.30, 1.58, 0.885), (0.45, 0.58, 0.06), bevel=(0.02, 2))
box(G, "Amb_Cabinet", (-0.30, 0.99, 0.70), (0.40, 0.40, 0.36))
# 뒷문 기둥 손잡이(노란 감김)
for s in (-1, 1):
    tube(G, "Amb_Steel", fillet([(s * 0.89, 1.15, -2.61), (s * 0.85, 1.18, -2.57), (s * 0.85, 2.05, -2.57), (s * 0.89, 2.08, -2.61)], 0.03, 2), r=0.014)

# ================================================================== 들것 · 시신 가방(들것 원점 기준)
S = "str"
TOP = 0.80   # 매트리스 윗면
box(S, "Amb_Mattress", (0, 0.765, 0), (0.54, 0.07, 1.86), bevel=(0.03, 3))
box(S, "Amb_Alu", (0, 0.722, 0), (0.50, 0.012, 1.80))
tube(S, "Amb_Alu", fillet([(-0.285, 0.715, -0.95), (0.285, 0.715, -0.95), (0.285, 0.715, 0.95), (-0.285, 0.715, 0.95)], 0.05, 3) + [V(-0.285, 0.715, -0.90)], r=0.016)
# 발쪽 U 손잡이(구급대원이 쥔다) + 검은 손잡이 덮개
tube(S, "Amb_Alu", fillet([(-0.27, 0.715, -0.93), (-0.27, 0.76, -1.04), (-0.22, 0.80, -1.09), (0.22, 0.80, -1.09), (0.27, 0.76, -1.04), (0.27, 0.715, -0.93)], 0.04, 3), r=0.016)
tube(S, "Amb_Trim", [(-0.17, 0.80, -1.09), (0.17, 0.80, -1.09)], r=0.021)
for s in (-1, 1):
    tube(S, "Amb_Alu", [(s * 0.20, 0.715, 0.93), (s * 0.20, 0.725, 1.08)], r=0.014)
    tube(S, "Amb_Trim", [(s * 0.20, 0.723, 1.00), (s * 0.20, 0.727, 1.08)], r=0.019)
    # 접힌 옆 난간
    tube(S, "Amb_Alu", fillet([(s * 0.29, 0.712, -0.52), (s * 0.31, 0.66, -0.52), (s * 0.31, 0.66, 0.52), (s * 0.29, 0.712, 0.52)], 0.03, 2), r=0.012)
    # 아래 받침 틀 위 레일 · X자 다리
    tube(S, "Amb_Alu", [(s * 0.25, 0.69, -0.72), (s * 0.25, 0.69, 0.72)], r=0.015)
    tube(S, "Amb_Alu", [(s * 0.24, 0.17, -0.68), (s * 0.25, 0.69, 0.66)], r=0.017)
    tube(S, "Amb_Alu", [(s * 0.24, 0.17, 0.68), (s * 0.25, 0.69, -0.66)], r=0.017)
    cyl(S, "Amb_Trim", (s * 0.245, 0.43, 0.0), 0.028, 0.04, axis="x", seg=12)
tube(S, "Amb_Alu", [(-0.25, 0.43, 0.0), (0.25, 0.43, 0.0)], r=0.014)
tube(S, "Amb_Alu", fillet([(-0.22, 0.17, -0.70), (0.22, 0.17, -0.70), (0.22, 0.17, 0.70), (-0.22, 0.17, 0.70)], 0.04, 2) + [V(-0.22, 0.17, -0.66)], r=0.018)
for sx in (-1, 1):
    for sz in (-1, 1):
        x, z = sx * 0.22, sz * 0.70
        cyl(S, "Amb_Trim", (x, 0.15, z), 0.022, 0.05, axis="y", seg=10)
        for fx in (-1, 1):
            box(S, "Amb_Trim", (x + fx * 0.026, 0.10, z - 0.02), (0.006, 0.09, 0.05))
        cyl(S, "Amb_Rubber", (x, 0.062, z - 0.03), 0.062, 0.036, axis="x", seg=14)
        cyl(S, "Amb_Alu", (x, 0.062, z - 0.03), 0.025, 0.04, axis="x", seg=10)

# ---- 시신 가방: 사람 모양이 은근히 드러나는 덮개(위 판 하나, 가장자리는 매트리스 밖으로 처진다)
NX, NZ = 22, 56
BX, BZ0, BZ1 = 0.315, -0.97, 0.97
xs = np.linspace(-BX, BX, NX); zs = np.linspace(BZ0, BZ1, NZ)
X, Z = np.meshgrid(xs, zs, indexing="ij")
def bump(cx, cz, rx, rz, hh, pw=0.55):
    q = 1 - ((X - cx) / rx) ** 2 - ((Z - cz) / rz) ** 2
    return hh * np.clip(q, 0, None) ** pw
H = np.zeros_like(X)
for args in [(0, 0.78, 0.10, 0.12, 0.165), (0, 0.63, 0.06, 0.07, 0.10), (0, 0.38, 0.23, 0.27, 0.195), (0, 0.06, 0.19, 0.18, 0.15),
             (0, -0.12, 0.20, 0.15, 0.15), (0.10, -0.42, 0.085, 0.26, 0.12), (-0.10, -0.42, 0.085, 0.26, 0.12),
             (0.10, -0.70, 0.065, 0.17, 0.095), (-0.10, -0.70, 0.065, 0.17, 0.095), (0.11, -0.82, 0.075, 0.07, 0.13), (-0.09, -0.825, 0.075, 0.07, 0.125),
             (0.21, 0.08, 0.045, 0.30, 0.085), (-0.21, 0.08, 0.045, 0.30, 0.085)]:
    H = np.maximum(H, bump(*args))
# 천이 걸쳐 덮이게 흐린다(다리 사이 · 목 · 팔 옆을 메운다)
def blur(A, k=2):
    out = A.copy()
    for _ in range(k):
        P = np.pad(out, 1, mode="edge")
        out = (P[1:-1, 1:-1] * 4 + P[:-2, 1:-1] + P[2:, 1:-1] + P[1:-1, :-2] + P[1:-1, 2:]) / 8
    return out
H = np.maximum(blur(H, 9) * 0.95, blur(H, 3) * 0.72)  # 천이 몸 위에 걸쳐 은근히 드러나게
rng = np.random.RandomState(7)
wr = np.zeros_like(H)
for _ in range(10):  # 잔 주름(천이 접힌 결)
    kx, kz, ph, am = rng.uniform(8, 30), rng.uniform(4, 22), rng.uniform(0, 6.28), rng.uniform(0.0004, 0.0011)
    wr += am * np.sin(kx * X * rng.choice([-1, 1]) + kz * Z + ph)
def sstep(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)
ex = sstep((BX - np.abs(X)) / 0.06); ez = sstep((np.minimum(Z - BZ0, BZ1 - Z)) / 0.10)
drop = (1 - ex) * 0.05 + (1 - ez) * 0.012
YB = TOP + 0.006 + (H + 0.02 + wr * (H > 0.02)) * np.minimum(ex, ez) ** 0.5 - drop
def bag_y(x, z):
    i = np.clip((x + BX) / (2 * BX) * (NX - 1), 0, NX - 1.001); j = np.clip((z - BZ0) / (BZ1 - BZ0) * (NZ - 1), 0, NZ - 1.001)
    i0, j0 = int(i), int(j); fi, fj = i - i0, j - j0
    return float(YB[i0, j0] * (1 - fi) * (1 - fj) + YB[i0 + 1, j0] * fi * (1 - fj) + YB[i0, j0 + 1] * (1 - fi) * fj + YB[i0 + 1, j0 + 1] * fi * fj)
b = nb(); grid = [[b.verts.new(V(float(X[i, j]), float(YB[i, j]), float(Z[i, j]))) for j in range(NZ)] for i in range(NX)]
for i in range(NX - 1):
    for j in range(NZ - 1):
        b.faces.new((grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]))
bag = part("bag", "Amb_BodyBag", b, smooth=True, name="BodyBag"); bag.hint = ("below", None)
# 가장자리 박음 테두리
edge = [(x, BZ0 + 0.02) for x in np.linspace(-BX + 0.02, BX - 0.02, 8)] + [(BX - 0.02, z) for z in np.linspace(BZ0 + 0.02, BZ1 - 0.02, 20)] + \
       [(x, BZ1 - 0.02) for x in np.linspace(BX - 0.02, -BX + 0.02, 8)] + [(-BX + 0.02, z) for z in np.linspace(BZ1 - 0.02, BZ0 + 0.02, 20)]
def on_bag(pts, lift=0.004):
    return [V(x, bag_y(x, z) + lift, z) for x, z in pts]
tube("bag", "Amb_Webbing", on_bag(edge, 0.002), prof=[(-0.008, -0.0025), (0.008, -0.0025), (0.008, 0.0025), (-0.008, 0.0025)], fixed=(0, 1, 0))
# 지퍼: 발끝에서 가운데를 따라 올라와 머리 둘레를 반원으로 돈다(J자)
zp = [(0.0, z) for z in np.linspace(-0.86, 0.60, 16)]
for k in range(13):
    t = math.pi * k / 12
    zp.append((0.14 * math.sin(t) * 1.0, 0.75 - 0.15 * math.cos(t)))
zp_pts = on_bag(zp, 0.005)
tube("bag", "Amb_Zipper", zp_pts, prof=[(-0.009, -0.002), (0.009, -0.002), (0.009, 0.003), (-0.009, 0.003)], fixed=(0, 1, 0))
tp = zp_pts[-1]
box("bag", "Amb_Zipper", (tp.x - 0.01, tp.y + 0.004, tp.z - 0.035), (0.016, 0.008, 0.05), bevel=(0.003, 1))
box("bag", "Amb_Tag", (tp.x - 0.03, tp.y + 0.006, tp.z - 0.09), (0.06, 0.003, 0.09))     # 신원 꼬리표
# 손잡이 끈(양옆 셋씩)
for s in (-1, 1):
    for zc in (-0.62, 0.0, 0.62):
        y0 = bag_y(s * (BX - 0.01), zc)
        tube("bag", "Amb_Webbing", fillet([(s * 0.30, y0, zc - 0.07), (s * 0.35, y0 - 0.01, zc - 0.05), (s * 0.35, y0 - 0.01, zc + 0.05), (s * 0.30, y0, zc + 0.07)], 0.03, 2),
             prof=[(0.003, -0.014), (0.003, 0.014), (-0.003, 0.014), (-0.003, -0.014)], fixed=(0, 1, 0))
# 고정 벨트 두 줄(가슴 · 허벅지): 들것 틀에서 가방 위를 넘어 반대쪽 틀로, 가운데 버클
for zc in (0.32, -0.42):
    xs_b = np.linspace(-BX + 0.005, BX - 0.005, 20)
    pts = [V(-0.29, 0.70, zc)] + [V(float(x), bag_y(float(x), zc) + 0.006, zc) for x in xs_b] + [V(0.29, 0.70, zc)]
    tube(S, "Amb_Strap", pts, prof=[(0.0025, -0.025), (0.0025, 0.025), (-0.0015, 0.025), (-0.0015, -0.025)], fixed=(0, 0, 1))
    yb = bag_y(0.0, zc) + 0.012
    box(S, "Amb_Steel", (0.0, yb, zc), (0.07, 0.012, 0.055), bevel=(0.004, 1))
    box(S, "Amb_Trim", (0.0, yb + 0.005, zc), (0.04, 0.006, 0.035), bevel=(0.002, 1))

# ================================================================== 만들기: Blender 좌표로 바꾸고 묶는다
def realize(p):
    b = p.b
    for v in b.verts: v.co = C @ v.co
    b.normal_update()
    if p.hint is None:
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
    else:
        kind = p.hint[0]
        for f in b.faces:
            nU = CT @ f.normal; cU = CT @ f.calc_center_median()
            if kind == "plane": want = p.hint[1].N
            elif kind == "dir": want = V(*p.hint[1])
            elif kind == "pt": want = cU - p.hint[1]
            elif kind == "below": want = cU - V(0, 0.5, cU.z)
            else: want = nU
            if nU.dot(want) < 0: f.normal_flip()
    me = bpy.data.meshes.new(p.name); b.to_mesh(me); b.free()
    for poly in me.polygons: poly.use_smooth = p.smooth or bool(p.bevel)
    o = bpy.data.objects.new(p.name, me); col.objects.link(o)
    me.materials.append(make_mat(p.mat))
    if p.bevel:
        m = o.modifiers.new("bv", "BEVEL"); m.width = p.bevel[0]; m.segments = p.bevel[1]
        m.limit_method = "ANGLE"; m.angle_limit = rad(30); m.use_clamp_overlap = True
    o["group"] = p.group
    o["no_ao"] = bool(getattr(p, "no_ao", False))  # 표면에 붙은 얇은 판(글자 · 띠 · 유리): 몸통 그늘 굽기에서 뺀다
    return o

def bake_mods(o):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear(); old = o.data; o.data = me; bpy.data.meshes.remove(old)

objs = []
for p in PARTS:
    o = realize(p); objs.append(o)
    if p is body_p: body = o
for o in objs: bake_mods(o)

# 뒷문 안(환자실) 비우기: 몸통 - 상자
bpy.ops.object.select_all(action="DESELECT")
cut = bpy.data.objects.new("Cut", bpy.data.meshes.new("Cut")); col.objects.link(cut)
bc = bmesh.new(); r = bmesh.ops.create_cube(bc, size=1.0)
cx, cy, cz = 0, (CAV["y0"] + CAV["y1"]) / 2, (CAV["z0"] + CAV["z1"]) / 2
bmesh.ops.transform(bc, matrix=Matrix.Translation(C @ V(cx, cy, cz)) @ Matrix.Diagonal((CAV["x"] * 2, CAV["z1"] - CAV["z0"], CAV["y1"] - CAV["y0"], 1)), verts=r["verts"])
bc.to_mesh(cut.data); bc.free()
m = body.modifiers.new("cav", "BOOLEAN"); m.object = cut; m.operation = "DIFFERENCE"; m.solver = "EXACT"
bake_mods(body); bpy.data.objects.remove(cut)
body.name = "BodyShell"

# 몸통 UV + 때 · 그늘 굽기(아래쪽 흙탕물, 세로 물때, 틈새 그늘)
bpy.context.view_layer.objects.active = body; body.select_set(True)
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=rad(60), island_margin=0.004)
bpy.ops.object.mode_set(mode="OBJECT")
BAKE_PATH = os.path.join(TEX, "Amb_Body_BaseColor.png")
if os.environ.get("AMB_SKIP_BAKE") != "1":
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 8
    bm_ = bpy.data.materials.new("BakeBody"); bm_.use_nodes = True; nt = bm_.node_tree; nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); em = nt.nodes.new("ShaderNodeEmission")
    ao = nt.nodes.new("ShaderNodeAmbientOcclusion"); ao.samples = 16; ao.inputs["Distance"].default_value = 0.35
    geo = nt.nodes.new("ShaderNodeNewGeometry"); sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    mr = nt.nodes.new("ShaderNodeMapRange"); mr.inputs["From Min"].default_value = 0.95; mr.inputs["From Max"].default_value = 0.40
    noi = nt.nodes.new("ShaderNodeTexNoise"); noi.inputs["Scale"].default_value = 7.0; noi.inputs["Detail"].default_value = 6.0
    streak_map = nt.nodes.new("ShaderNodeMapping"); streak_map.inputs["Scale"].default_value = (25.0, 25.0, 1.2)
    streak = nt.nodes.new("ShaderNodeTexNoise"); streak.inputs["Scale"].default_value = 3.0; streak.inputs["Detail"].default_value = 3.0
    nt.links.new(geo.outputs["Position"], sep.inputs[0]); nt.links.new(sep.outputs["Z"], mr.inputs["Value"])
    nt.links.new(geo.outputs["Position"], streak_map.inputs["Vector"]); nt.links.new(streak_map.outputs["Vector"], streak.inputs["Vector"])
    def math_(op, a_, b_):
        n = nt.nodes.new("ShaderNodeMath"); n.operation = op
        for k, v in enumerate((a_, b_)):
            if isinstance(v, (int, float)): n.inputs[k].default_value = v
            else: nt.links.new(v, n.inputs[k])
        return n.outputs[0]
    g_low = math_("MULTIPLY", mr.outputs["Result"], math_("ADD", math_("MULTIPLY", noi.outputs["Fac"], 0.9), 0.35))
    g_streak = math_("MULTIPLY", math_("POWER", streak.outputs["Fac"], 3.0), 0.35)
    grime = math_("MINIMUM", math_("ADD", g_low, g_streak), 0.85)
    aof = math_("ADD", math_("MULTIPLY", ao.outputs["AO"], 0.45), 0.55)
    mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"
    mix.inputs[6].default_value = (*s2l((0.80, 0.80, 0.78)), 1); mix.inputs[7].default_value = (*s2l((0.42, 0.39, 0.34)), 1)
    nt.links.new(grime, mix.inputs[0])
    mul = nt.nodes.new("ShaderNodeVectorMath"); mul.operation = "SCALE"
    nt.links.new(mix.outputs[2], mul.inputs[0]); nt.links.new(aof, mul.inputs["Scale"])
    nt.links.new(mul.outputs[0], em.inputs["Color"]); nt.links.new(em.outputs[0], out.inputs["Surface"])
    img = bpy.data.images.new("Amb_Body_BaseColor", 2048, 2048, alpha=False)
    tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = img; nt.nodes.active = tn
    body.data.materials.clear(); body.data.materials.append(bm_)
    bpy.ops.object.select_all(action="DESELECT"); body.select_set(True); bpy.context.view_layer.objects.active = body
    hidden = [o for o in bpy.data.objects if o.get("no_ao")]
    for o in hidden: o.hide_render = True
    bpy.ops.object.bake(type="EMIT", margin=8)
    for o in hidden: o.hide_render = False
    img.filepath_raw = BAKE_PATH; img.file_format = "PNG"; img.save()
    for im in bpy.data.images:
        if im != img and os.path.normcase(bpy.path.abspath(im.filepath)) == os.path.normcase(BAKE_PATH): im.reload()
    body.data.materials.clear()
    if "Amb_Body" in bpy.data.materials: bpy.data.materials.remove(bpy.data.materials["Amb_Body"])
body.data.materials.clear(); body.data.materials.append(make_mat("Amb_Body"))
# 다른 「Amb_Body」 부품(뒷문 · 환기구)도 같은 재질
for o in objs:
    if o.name and o != body and o.data.materials and o.data.materials[0] is None: pass
for o in bpy.data.objects:
    if o.type == "MESH":
        for i, sl in enumerate(o.data.materials):
            if sl is not None and sl.name.startswith("Amb_Body") and sl.name != "Amb_Body": o.data.materials[i] = bpy.data.materials["Amb_Body"]

# ---- 묶기
def join(objs_, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs_: o.select_set(True)
    bpy.context.view_layer.objects.active = objs_[0]
    if len(objs_) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = name; o.data.name = name
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True)
    bpy.ops.object.shade_smooth_by_angle(angle=rad(40), keep_sharp_edges=True)
    # 넓은 평면(옆면 등)의 법선이 둥근 모서리 쪽으로 끌려 대각선 음영이 생기지 않게 면적 가중 법선
    wn = o.modifiers.new("wn", "WEIGHTED_NORMAL"); wn.mode = "FACE_AREA"; wn.weight = 100; wn.keep_sharp = True
    bake_mods(o)
    return o

LENS = ("LensRoofRed", "LensRoofBlue", "LensRearRed", "LensRearBlue")
all_objs = [o for o in bpy.data.objects if o.type == "MESH"]
amb_parts = [o for o in all_objs if o.get("group") == "amb" and not any(o.name.startswith(l) for l in LENS)]
lens_objs = {l: [o for o in all_objs if o.name.startswith(l)] for l in LENS}
str_parts = [o for o in all_objs if o.get("group") == "str"]
bag_parts = [o for o in all_objs if o.get("group") == "bag"]
amb = join([body] + [o for o in amb_parts if o != body], "AmbulanceBody")
lenses = [join(lens_objs[l], l) for l in LENS]
strt = join(str_parts, "Stretcher")
bago = join(bag_parts, "BodyBag")

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
stats = {o.name: tris(o) for o in [amb] + lenses + [strt, bago]}
stats["ambulance_total"] = tris(amb) + sum(tris(l) for l in lenses)
stats["stretcher_total"] = tris(strt) + tris(bago)
for o in [amb] + lenses + [strt, bago]:
    o.data.uv_layers.active_index = 0
print("[vehicles] tris", json.dumps(stats, ensure_ascii=False))
json.dump(stats, open(os.path.join(WORK, "stats.json"), "w"), ensure_ascii=False, indent=1)

def export(objs_, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs_: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y",
                             path_mode="STRIP", embed_textures=False)
export([amb] + lenses, os.path.join(OUT, "Ambulance.fbx"))
export([strt, bago], os.path.join(OUT, "Stretcher.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "vehicles.blend"))
print("[vehicles] FBX ok")

# ================================================================== 확인 사진(Cycles)
if SHOTS:
    os.makedirs(SHOTS, exist_ok=True)
    # 들것 셋 놓기(결말 코드와 같은 자리)
    for i in range(2):
        for src in (strt, bago):
            d = src.copy(); col.objects.link(d)
            x, z = (i - 0.5) * 1.3, -4.9 - (i % 2) * 0.35
            d.location = C @ V(x, 0, z); d.rotation_euler = (0, 0, rad(-(i - 1) * 4))
    src_hide = [strt, bago]
    for o in src_hide: o.hide_render = True
    gp = bpy.data.meshes.new("Ground"); bg = bmesh.new(); bmesh.ops.create_grid(bg, x_segments=1, y_segments=1, size=30); bg.to_mesh(gp); bg.free()
    g = bpy.data.objects.new("Ground", gp); col.objects.link(g)
    gm = bpy.data.materials.new("GroundM"); gm.use_nodes = True; gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.05, 0.05, 0.055, 1)
    gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.8; gp.materials.append(gm)
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.38, 0.42, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); col.objects.link(sun); sun.data.energy = 2.5
    sun.rotation_euler = (rad(50), rad(10), rad(140))
    il = bpy.data.objects.new("In", bpy.data.lights.new("In", "POINT")); col.objects.link(il); il.data.energy = 40; il.location = C @ V(0, 2.2, -2.2)
    sc.render.engine = "CYCLES"; sc.cycles.samples = 48; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = 1280, 720
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); col.objects.link(cam); sc.camera = cam
    def shot(name, posU, lookU, fov=50):
        cam.location = C @ V(*posU); d = (C @ V(*lookU)) - cam.location
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); cam.data.angle = rad(fov)
        sc.render.filepath = os.path.join(SHOTS, name + ".png"); bpy.ops.render.render(write_still=True)
    only = os.environ.get("AMB_SHOTS", "")
    for nm, pos, look, fov in [("rear34", (4.2, 1.7, -7.8), (0.0, 1.2, -2.5), 45), ("side_r", (7.5, 1.4, 0.0), (0.0, 1.2, 0.0), 50),
                               ("front34", (-4.5, 1.6, 6.5), (0.0, 1.2, 1.2), 45), ("interior", (0.3, 1.5, -5.6), (0.0, 1.4, -1.0), 50),
                               ("stretcher", (1.6, 1.4, -6.9), (0.0, 0.8, -5.1), 45), ("side_l", (-7.5, 1.4, -0.5), (0.0, 1.2, -0.5), 50)]:
        if only and nm not in only.split(","): continue
        shot(nm, pos, look, fov)
    print("[vehicles] shots", SHOTS)
