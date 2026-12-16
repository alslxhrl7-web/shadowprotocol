# -*- coding: utf-8 -*-
"""항만 건물 키트 공용 도구(2026-12-16, skyline_20261215/sk_lib.py 를 바탕으로).
좌표는 Unity 좌표(+X 오른쪽, +Y 위, +Z 앞, 미터). Unity (x,y,z) -> Blender (-x,-z,y).
FBX(-Z forward, Y up, bake_space_transform)로 내보내면 Unity 에서 그대로 돌아온다.

재질은 하나(HB_Kit): 아틀라스 4096² (BaseColor / Mask / Normal / Emis).
  UV0 = 아틀라스 칸(면마다 고유 칸 또는 색 견본), UV1 = 미터 단위 반복(골함석 detail map, 2m 한 장).
  두 UV 는 면마다 같은 방향(u = 바깥에서 볼 때 오른쪽, v = 위/경사 위쪽)이라 detail 노멀이 맞게 붙는다."""
import bpy, bmesh, math
from mathutils import Vector

DETAIL_TILE = 2.0   # UV1 한 장 = 2m


def U2B(p):
    return (-p[0], -p[2], p[1])


# ---------------------------------------------------------------- 아틀라스
class Atlas:
    def __init__(self, name, W, H, ppm, pad=6):
        self.name = name; self.W = W; self.H = H; self.ppm = ppm; self.pad = pad
        self.req = {}; self.order = []; self.rects = {}

    def _add(self, key, d):
        if key in self.req: return key
        self.req[key] = d; self.order.append(key)
        return key

    def cell(self, key, w_m, h_m, style, **params):
        """면 칸(미터 크기, ppm 으로 픽셀 결정)"""
        return self._add(key, dict(kind="facade", w_m=float(w_m), h_m=float(h_m), style=style, params=params))

    def fixed(self, key, w_px, h_px, style, **params):
        return self._add(key, dict(kind="fixed", w_px=int(w_px), h_px=int(h_px), style=style, params=params))

    def swatch(self, key, rgb, emis=(0, 0, 0), smooth=0.3, metal=0.0, noise=0.04):
        return self._add("sw_" + key, dict(kind="fixed", w_px=12, h_px=12, style="swatch",
                                            params=dict(rgb=list(rgb), emis=list(emis), smooth=smooth, metal=metal, noise=noise)))

    def _sizes(self, ppm):
        out = []
        for k in self.order:
            d = self.req[k]
            if d["kind"] == "facade":
                w = max(8, int(math.ceil(d["w_m"] * ppm))); h = max(8, int(math.ceil(d["h_m"] * ppm)))
            else:
                w, h = d["w_px"], d["h_px"]
            out.append((k, w, h))
        return out

    def _try(self, ppm):
        items = self._sizes(ppm)
        items.sort(key=lambda t: (-t[2], -t[1]))
        P = self.pad
        x = 0; y = 0; row_h = 0; rects = {}
        for k, w, h in items:
            ww = w + 2 * P; hh = h + 2 * P
            if ww > self.W: return None
            if x + ww > self.W:
                x = 0; y += row_h; row_h = 0
            if y + hh > self.H: return None
            rects[k] = (x + P, y + P, w, h)
            x += ww; row_h = max(row_h, hh)
        return rects

    def pack(self):
        ppm = self.ppm
        while ppm > 0.3:
            r = self._try(ppm)
            if r is not None:
                self.rects = r; self.ppm_used = ppm
                return ppm
            ppm *= 0.97
        raise RuntimeError("atlas overflow " + self.name)

    def uv(self, key, fu, fv):
        x, y, w, h = self.rects[key]
        # 이미지 행 0 = 위. UV v=0 = 아래 → 칸의 아래쪽이 이미지에서 y+h
        return ((x + fu * w) / self.W, 1.0 - (y + (1.0 - fv) * h) / self.H)

    def dump(self):
        out = dict(name=self.name, W=self.W, H=self.H, pad=self.pad, ppm=getattr(self, "ppm_used", self.ppm), items=[])
        for k in self.order:
            d = dict(self.req[k]); d["key"] = k; d["rect"] = list(self.rects[k])
            out["items"].append(d)
        return out


A = Atlas("HB_Kit", 4096, 4096, 26.0)
MAT = "HB_Kit"


def SW(key):
    return ("sw_" + key, None)


# ---------------------------------------------------------------- 메시
def right_of(n):
    """바깥에서 면을 볼 때 오른쪽 방향(Unity 왼손 좌표). n 은 수평 성분만 본다."""
    h = Vector((n[0], 0.0, n[2]))
    if h.length < 1e-6: return Vector((1.0, 0.0, 0.0))
    h.normalize()
    return Vector((-h.z, 0.0, h.x))


def up_on(n):
    n = Vector(n)
    if abs(n.y) > 0.999: return Vector((0.0, 0.0, 1.0))
    u = Vector((0.0, 1.0, 0.0)) - n * n.y
    return u.normalized()


class M:
    """한 물체. parts = (verts, faces, specs, center). spec = (칸 key, 모서리별 칸 안 좌표 또는 None)"""

    def __init__(self, name):
        self.name = name
        self.parts = []

    def add(self, verts, faces, specs, center=None, smooth=False):
        if center is None:
            n = float(len(verts)); center = tuple(sum(v[i] for v in verts) / n for i in range(3))
        self.parts.append((list(verts), list(faces), list(specs), center, smooth))

    def build(self):
        bm = bmesh.new()
        uv0 = bm.loops.layers.uv.new("UVMap")
        uv1 = bm.loops.layers.uv.new("UVDetail")
        made = []
        for verts, faces, specs, center, smooth in self.parts:
            bv = [bm.verts.new(U2B(p)) for p in verts]
            pc = Vector(U2B(center))
            for f, spec in zip(faces, specs):
                vs = [bv[i] for i in f]
                try:
                    face = bm.faces.new(vs)
                except ValueError:
                    continue
                face.smooth = smooth
                made.append((face, spec, pc, vs, [verts[i] for i in f]))
        bm.normal_update()
        for face, spec, pc, vs, up in made:
            if (face.calc_center_median() - pc).dot(face.normal) < 0:
                face.normal_flip()
        bm.normal_update()
        for face, spec, pc, vs, upts in made:
            key, cuv = spec
            if cuv is None:
                u = A.uv(key, 0.5, 0.5)
                for l in face.loops: l[uv0].uv = u
            else:
                table = {v: c for v, c in zip(vs, cuv)}
                for l in face.loops:
                    fu, fv = table[l.vert]
                    l[uv0].uv = A.uv(key, min(max(fu, 0.0), 1.0), min(max(fv, 0.0), 1.0))
            # detail UV(미터): 면 법선(Unity) 기준 오른쪽·위
            bn = face.normal
            n = Vector((-bn.x, bn.z, -bn.y))
            r = right_of(n) if abs(n.y) < 0.999 else Vector((1, 0, 0))
            u_ = up_on(n)
            for l in face.loops:
                b = l.vert.co
                p = Vector((-b.x, b.z, -b.y))
                l[uv1].uv = (p.dot(r) / DETAIL_TILE, p.dot(u_) / DETAIL_TILE)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        me.materials.append(bpy.data.materials.get(MAT) or bpy.data.materials.new(MAT))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        me.calc_loop_triangles()
        ob["tris"] = len(me.loop_triangles)
        return ob


# ---------------------------------------------------------------- 면·도형
def poly(m, pts, n, key, origin, w, h, center=None):
    """평면 다각형 하나를 칸에 투영(origin=칸 왼쪽 아래 3D 점, w·h=칸 미터 크기). n=바깥 법선"""
    n = Vector(n).normalized()
    r = right_of(n) if abs(n.y) < 0.999 else Vector((1, 0, 0))
    u_ = up_on(n)
    o = Vector(origin)
    cuv = [((Vector(p) - o).dot(r) / w, (Vector(p) - o).dot(u_) / h) for p in pts]
    if center is None:
        c = sum((Vector(p) for p in pts), Vector()) / len(pts) - n * 0.05
        center = tuple(c)
    m.add(pts, [tuple(range(len(pts)))], [(key, cuv)], center=center)


def wall(m, key, c, n, w, y0, y1, style, **params):
    """세로 벽 한 장(가운데 c=(x,z), 바깥 법선 n, 너비 w) — 고유 칸"""
    n = Vector((n[0], 0, n[2])).normalized()
    r = right_of(n)
    p0 = Vector((c[0], y0, c[1])) - r * (w / 2)
    pts = [tuple(p0), tuple(p0 + r * w), tuple(p0 + r * w + Vector((0, y1 - y0, 0))), tuple(p0 + Vector((0, y1 - y0, 0)))]
    A.cell(key, w, y1 - y0, style, **params)
    poly(m, pts, n, key, p0, w, y1 - y0)


def box(m, lo, hi, spec, top=None, sides=None, bottom=False):
    """상자(색 견본). sides: {'+x': spec ...}, spec False = 그 면 없음"""
    x0, y0, z0 = [min(lo[i], hi[i]) for i in range(3)]
    x1, y1, z1 = [max(lo[i], hi[i]) for i in range(3)]
    if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4: return
    v = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]
    names = ["-y", "+y", "-z", "+x", "+z", "-x"]
    f = [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    specs = []; faces = []
    for nm, ff in zip(names, f):
        if nm == "-y" and not bottom: continue
        s = spec
        if nm == "+y" and top is not None: s = top
        if sides and nm in sides: s = sides[nm]
        if s is False: continue
        faces.append(ff); specs.append(s)
    m.add(v, faces, specs)


def cbox(m, c, s, spec, **kw):
    box(m, (c[0] - s[0] / 2, c[1], c[2] - s[2] / 2), (c[0] + s[0] / 2, c[1] + s[1], c[2] + s[2] / 2), spec, **kw)


def cyl(m, a, b, r, spec, seg=10, r2=None, caps=True, cell=None, urep=1.0, top_spec=None, smooth=True):
    """원기둥(두 점 사이). cell=key 이면 옆면 u=둘레, v=길이 로 칸에 편다"""
    a = Vector(a); b = Vector(b); d = b - a
    if d.length < 1e-6: return
    t = d.normalized()
    ref = Vector((0, 1, 0)) if abs(t.y) < 0.9 else Vector((1, 0, 0))
    e1 = t.cross(ref).normalized(); e2 = t.cross(e1)
    r2 = r if r2 is None else r2
    n = seg + 1 if cell else seg
    ra = [tuple(a + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r) for k in range(n)]
    rb = [tuple(b + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r2) for k in range(n)]
    verts = ra + rb
    faces = []; specs = []
    for k in range(seg):
        k1 = k + 1 if cell else (k + 1) % seg
        faces.append((k, k1, n + k1, n + k))
        if cell:
            specs.append((cell, [((1 - k / seg) * urep, 0), ((1 - k1 / seg) * urep, 0), ((1 - k1 / seg) * urep, 1), ((1 - k / seg) * urep, 1)]))
        else:
            specs.append(spec)
    mid = tuple((a + b) / 2)
    m.add(verts, faces, specs, center=mid, smooth=smooth)
    if caps:
        cs = spec if spec else SW("steel_dark")
        m.add(ra[:seg], [list(range(seg))], [cs], center=mid)
        m.add(rb[:seg], [list(range(seg))], [top_spec or cs], center=mid)


def beam(m, a, b, w, spec, h=None, ends=True):
    """두 점 사이 네모 보(단면 w×h)"""
    a = Vector(a); b = Vector(b); d = b - a
    if d.length < 1e-6: return
    t = d.normalized()
    ref = Vector((0, 1, 0)) if abs(t.y) < 0.95 else Vector((1, 0, 0))
    e1 = t.cross(ref).normalized(); e2 = t.cross(e1).normalized()
    h = w if h is None else h
    c = [e1 * (w / 2) + e2 * (h / 2), -e1 * (w / 2) + e2 * (h / 2), -e1 * (w / 2) - e2 * (h / 2), e1 * (w / 2) - e2 * (h / 2)]
    v = [tuple(a + q) for q in c] + [tuple(b + q) for q in c]
    f = [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    if ends: f += [(0, 3, 2, 1), (4, 5, 6, 7)]
    m.add(v, f, [spec] * len(f), center=tuple((a + b) / 2))


def rail(m, pts, h=1.1, spec=None, post=1.8, closed=False, w=0.06):
    """난간: 위 손잡이·중간대·기둥(점 목록을 따라)"""
    spec = spec or SW("rail_yellow")
    P = [Vector(p) for p in pts] + ([Vector(pts[0])] if closed else [])
    for i in range(len(P) - 1):
        a, b = P[i], P[i + 1]
        up = Vector((0, h, 0)); mid = Vector((0, h * 0.5, 0))
        beam(m, a + up, b + up, w, spec, ends=False)
        beam(m, a + mid, b + mid, w * 0.8, spec, ends=False)
        L = (b - a).length; k = max(1, int(round(L / post)))
        for j in range(k + (1 if (i == len(P) - 2 and not closed) else 0)):
            q = a + (b - a) * (j / k)
            beam(m, q, q + up, w, spec, ends=False)


def ladder(m, base, top_y, n, cage=True, spec=None, w=0.5):
    """벽 사다리(바깥 법선 n 쪽으로 0.2m 떨어짐): 기둥 2 + 등받이 울(2.4m 위부터)"""
    spec = spec or SW("steel_galv")
    n = Vector((n[0], 0, n[2])).normalized(); r = right_of(n)
    b = Vector(base) + n * 0.2
    for s in (-1, 1):
        beam(m, b + r * (s * w / 2), b + r * (s * w / 2) + Vector((0, top_y - base[1] + 1.0, 0)), 0.06, spec, ends=False)
    # 발판(1m 마다 하나만 — 먼 거리 리듬)
    y = 0.3
    while y < top_y - base[1]:
        beam(m, b - r * (w / 2) + Vector((0, y, 0)), b + r * (w / 2) + Vector((0, y, 0)), 0.04, spec, ends=False)
        y += 0.6
    if cage:
        y = 2.4
        while y < top_y - base[1] + 1.0:
            c = b + n * 0.4 + Vector((0, y, 0))
            beam(m, b - r * 0.4 + Vector((0, y, 0)), c - r * 0.4, 0.05, spec, ends=False)
            beam(m, c - r * 0.4, c + r * 0.4, 0.05, spec, ends=False)
            beam(m, c + r * 0.4, b + r * 0.4 + Vector((0, y, 0)), 0.05, spec, ends=False)
            y += 1.2
        for s in (-1, 0, 1):
            beam(m, b + n * (0.4 if s == 0 else 0.25) + r * (s * 0.4) + Vector((0, 2.4, 0)),
                 b + n * (0.4 if s == 0 else 0.25) + r * (s * 0.4) + Vector((0, top_y - base[1] + 1.0, 0)), 0.05, spec, ends=False)


def stair(m, a, b, width, spec=None, rails=True):
    """곧은 계단(a 아래 → b 위, 가운데 선). 계단판은 칸 'stair_tread'(줄무늬), 옆판·난간은 견본"""
    spec = spec or SW("steel_galv")
    a = Vector(a); b = Vector(b); d = b - a
    hz = Vector((d.x, 0, d.z)).normalized()
    side = Vector((hz.z, 0, -hz.x))
    for s in (-1, 1):
        beam(m, a + side * (s * width / 2), b + side * (s * width / 2), 0.08, spec, h=0.25)
    # 계단판 한 장(경사 사각형, 줄무늬 칸)
    A.fixed("stair_tread", 32, 64, "stair_tread")
    p = [a - side * (width / 2), a + side * (width / 2), b + side * (width / 2), b - side * (width / 2)]
    p = [tuple(q + Vector((0, 0.05, 0))) for q in p]
    m.add(p, [(0, 1, 2, 3)], [("stair_tread", [(0, 0), (1, 0), (1, 1), (0, 1)])], center=tuple((a + b) / 2 - Vector((0, 1, 0))))
    if rails:
        for s in (-1, 1):
            q0 = a + side * (s * width / 2); q1 = b + side * (s * width / 2)
            up = Vector((0, 1.0, 0))
            beam(m, q0 + up, q1 + up, 0.05, spec, ends=False)
            L = d.length; k = max(1, int(L / 1.5))
            for j in range(k + 1):
                q = q0 + (q1 - q0) * (j / k)
                beam(m, q, q + up, 0.05, spec, ends=False)


def lamp(m, p, n, key="lamp_warm", s=(0.45, 0.22, 0.25)):
    """벽등: 벽 면 점 p, 바깥 법선 n — 몸통(어두운) + 아래 발광면"""
    n = Vector((n[0], 0, n[2])).normalized(); r = right_of(n)
    c = Vector(p) + n * (s[2] / 2)
    lo = c - r * (s[0] / 2) - n * (s[2] / 2); hi = c + r * (s[0] / 2) + n * (s[2] / 2)
    x0, x1 = min(lo.x, hi.x), max(lo.x, hi.x); z0, z1 = min(lo.z, hi.z), max(lo.z, hi.z)
    box(m, (x0, p[1], z0), (x1, p[1] + s[1], z1), SW("steel_dark"), sides={"-y": SW(key)}, bottom=True)


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             embed_textures=False, use_custom_props=False, use_tspace=False)
