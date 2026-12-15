# -*- coding: utf-8 -*-
"""원경(도시·항만) 공용 도구 — Blender 5.2, 창 없이.
좌표는 Unity 좌표(+X 오른쪽, +Y 위, +Z 앞, 미터)로 적고 메시를 만들 때 Blender 좌표로 바꾼다.
Unity (x,y,z) -> Blender (-x,-z,y). FBX(-Z forward, Y up, bake_space_transform)로 내보내면 Unity 에서 그대로 돌아온다(bx_lib 와 같은 규칙).

텍스처는 아틀라스 3장:
  city : 4096² 외벽(면마다 고유 칸, 8px/m 안팎) + 색 견본 + 컨테이너·선체·탱크·굴뚝 무늬  → 재질 SK_City(창 발광)
  sign : 2048² 가상 간판(한국어) + LED 띠 견본                                        → 재질 SK_Sign
  lamp : 256²  등 견본(항공 장애등·투광등·나트륨등…)                                    → 재질 SK_Lamp
지오메트리가 칸을 요청하고(크기·무늬 종류), 다 만든 뒤 한꺼번에 채워 넣어(pack) UV 를 정한다.
배치표(layout_*.json)는 gen_atlas.py(시스템 Python, PIL)가 읽어 무늬를 그린다."""
import bpy, bmesh, math
from mathutils import Vector


def U2B(p):
    return (-p[0], -p[2], p[1])


# ---------------------------------------------------------------- 아틀라스
class Atlas:
    def __init__(self, name, size_w, size_h, ppm, pad=4):
        self.name = name; self.W = size_w; self.H = size_h; self.ppm = ppm; self.pad = pad
        self.req = {}; self.order = []; self.rects = {}

    def _add(self, key, d):
        if key in self.req: return key
        self.req[key] = d; self.order.append(key)
        return key

    def facade(self, key, w_m, h_m, style, **params):
        return self._add(key, dict(kind="facade", w_m=float(w_m), h_m=float(h_m), style=style, params=params))

    def fixed(self, key, w_px, h_px, style, **params):
        return self._add(key, dict(kind="fixed", w_px=int(w_px), h_px=int(h_px), style=style, params=params))

    def swatch(self, key, rgb, emis=(0, 0, 0), smooth=0.25, metal=0.0):
        return self._add("sw_" + key, dict(kind="fixed", w_px=4, h_px=4, style="swatch",
                                            params=dict(rgb=list(rgb), emis=list(emis), smooth=smooth, metal=metal)))

    def _sizes(self, ppm):
        out = []
        for k in self.order:
            d = self.req[k]
            if d["kind"] == "facade":
                w = max(4, int(math.ceil(d["w_m"] * ppm))); h = max(4, int(math.ceil(d["h_m"] * ppm)))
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
            ppm *= 0.95
        raise RuntimeError("atlas overflow " + self.name)

    def uv(self, key, fu, fv):
        x, y, w, h = self.rects[key]
        return ((x + fu * w) / self.W, (y + fv * h) / self.H)

    def dump(self):
        out = dict(name=self.name, W=self.W, H=self.H, pad=self.pad, ppm=getattr(self, "ppm_used", self.ppm), items=[])
        for k in self.order:
            d = dict(self.req[k]); d["key"] = k; d["rect"] = list(self.rects[k])
            out["items"].append(d)
        return out


ATL = {}
MATS = ["SK_City", "SK_Sign", "SK_Lamp"]
MAT_OF_ATLAS = {"city": "SK_City", "sign": "SK_Sign", "lamp": "SK_Lamp"}


# ---------------------------------------------------------------- 메시
class M:
    """한 물체. 덩어리마다 꼭짓점을 공유하고, 면마다 (아틀라스, 칸, 모서리별 칸 안 좌표 또는 None=칸 가운데)."""

    def __init__(self, name):
        self.name = name
        self.parts = []

    def add(self, verts, faces, uvspecs, smooth=False, center=None):
        if center is None:
            n = float(len(verts)); center = tuple(sum(v[i] for v in verts) / n for i in range(3))
        self.parts.append((list(verts), list(faces), list(uvspecs), smooth, center))

    def quad(self, p, spec, nrm):
        """한 장짜리 사각형(앞면 방향 nrm)"""
        c = tuple(sum(q[i] for q in p) / 4.0 - nrm[i] * 0.05 for i in range(3))
        self.add(p, [(0, 1, 2, 3)], [spec], center=c)

    def build(self, origin=(0, 0, 0)):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        ox, oy, oz = origin
        made = []
        for verts, faces, specs, smooth, center in self.parts:
            bv = [bm.verts.new(U2B((p[0] - ox, p[1] - oy, p[2] - oz))) for p in verts]
            pc = Vector(U2B((center[0] - ox, center[1] - oy, center[2] - oz)))
            for f, spec in zip(faces, specs):
                vs = [bv[i] for i in f]
                try:
                    face = bm.faces.new(vs)
                except ValueError:
                    continue
                face.smooth = smooth
                made.append((face, spec, pc, vs))
        bm.normal_update()
        for face, spec, pc, vs in made:
            if (face.calc_center_median() - pc).dot(face.normal) < 0:
                face.normal_flip()
        bm.normal_update()
        for face, spec, pc, vs in made:
            atl_name, key, cuv = spec
            atl = ATL[atl_name]
            face.material_index = MATS.index(MAT_OF_ATLAS[atl_name])
            if cuv is None:
                u = atl.uv(key, 0.5, 0.5)
                for l in face.loops: l[uvl].uv = u
            else:
                table = {v: c for v, c in zip(vs, cuv)}
                for l in face.loops:
                    fu, fv = table[l.vert]
                    l[uvl].uv = atl.uv(key, min(max(fu, 0.0), 1.0), min(max(fv, 0.0), 1.0))
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        for m in MATS:
            me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = U2B(origin)
        me.calc_loop_triangles()
        ob["tris"] = len(me.loop_triangles)
        return ob


# ---------------------------------------------------------------- 기본 도형
def SW(key):
    return ("city", "sw_" + key, None)


def LAMP(key):
    return ("lamp", "sw_" + key, None)


def SGN(key):
    return ("sign", "sw_" + key, None)


def box(m, lo, hi, spec, top=None, sides=None, bottom=True):
    """상자. spec: 모든 면, top: 윗면, sides: {'+x':spec,...} 면별 덮어쓰기"""
    x0, y0, z0 = [min(lo[i], hi[i]) for i in range(3)]
    x1, y1, z1 = [max(lo[i], hi[i]) for i in range(3)]
    if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4: return
    v = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]
    names = ["-y", "+y", "-z", "+x", "+z", "-x"]
    f = [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    specs = []; faces = []
    for n, ff in zip(names, f):
        if n == "-y" and not bottom: continue
        s = spec
        if n == "+y" and top is not None: s = top
        if sides and n in sides: s = sides[n]
        if s is False: continue
        faces.append(ff); specs.append(s)
    m.add(v, faces, specs)


def right_of(n):
    """바깥에서 면을 볼 때 오른쪽 방향(Unity 왼손 좌표)"""
    return (-n[2], 0.0, n[0])


def facade_quad(m, c, n, w, y0, y1, spec_key, atl="city"):
    """세로 면 하나: 가운데 c(x,z), 바깥 법선 n(x,0,z), 너비 w, 높이 y0..y1. uv 는 바깥에서 볼 때 왼쪽 아래 (0,0)"""
    r = right_of(n)
    hx, hz = r[0] * w / 2, r[2] * w / 2
    p = [(c[0] - hx, y0, c[1] - hz), (c[0] + hx, y0, c[1] + hz), (c[0] + hx, y1, c[1] + hz), (c[0] - hx, y1, c[1] - hz)]
    m.quad(p, (atl, spec_key, [(0, 0), (1, 0), (1, 1), (0, 1)]), n)


def facade_box(m, A, key, x0, x1, z0, z1, y0, y1, style, roof="roof_gravel", faces=("+z", "-z", "+x", "-x"), per_face=None, **params):
    """외벽 덩어리: 네 옆면은 면마다 고유 칸(style 무늬), 윗면은 roof 견본. per_face: {'+z': dict(style=..., extra params)}"""
    W = x1 - x0; D = z1 - z0; H = y1 - y0
    spec_faces = {
        "+z": ((x0 + x1) / 2, z1, (0, 0, 1), W), "-z": ((x0 + x1) / 2, z0, (0, 0, -1), W),
        "+x": (x1, (z0 + z1) / 2, (1, 0, 0), D), "-x": (x0, (z0 + z1) / 2, (-1, 0, 0), D),
    }
    for fn in faces:
        cx, cz, n, w = spec_faces[fn]
        pr = dict(params)
        st = style
        if per_face and fn in per_face:
            pf = dict(per_face[fn]); st = pf.pop("style", style); pr.update(pf)
        k = A.facade(f"{key}{fn}", w, H, st, **pr)
        facade_quad(m, (cx, cz), n, w, y0, y1, k)
    # 지붕
    if roof:
        m.quad([(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)], SW(roof), (0, 1, 0))


def cyl(m, a, b, r, spec, seg=10, r2=None, smooth=True, caps=True, uvrect=None, urep=1.0):
    """원기둥(두 점 사이). uvrect=(atlas,key) 이면 옆면 u=둘레, v=길이 로 칸에 편다"""
    a = Vector(a); b = Vector(b); d = b - a
    if d.length < 1e-6: return
    t = d.normalized()
    ref = Vector((0, 1, 0)) if abs(t.y) < 0.9 else Vector((1, 0, 0))
    e1 = t.cross(ref).normalized(); e2 = t.cross(e1)
    r2 = r if r2 is None else r2
    n = seg + 1 if uvrect else seg
    ra = [tuple(a + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r) for k in range(n)]
    rb = [tuple(b + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r2) for k in range(n)]
    verts = ra + rb
    faces = []; specs = []
    for k in range(seg):
        k1 = k + 1 if uvrect else (k + 1) % seg
        faces.append((k, k1, n + k1, n + k))
        if uvrect:
            specs.append((uvrect[0], uvrect[1], [(k / seg * urep, 0), (k1 / seg * urep, 0), (k1 / seg * urep, 1), (k / seg * urep, 1)]))
        else:
            specs.append(spec)
    mid = tuple((a + b) / 2)
    m.add(verts, faces, specs, smooth=smooth, center=mid)
    if caps:
        capspec = spec if spec else SW("steel_dark")
        m.add(ra[:seg], [list(range(seg))], [capspec], center=mid)
        m.add(rb[:seg], [list(range(seg))], [capspec], center=mid)


def beam(m, a, b, w, spec, h=None):
    """두 점 사이 네모 보(단면 w×h)"""
    a = Vector(a); b = Vector(b); d = b - a
    if d.length < 1e-6: return
    t = d.normalized()
    ref = Vector((0, 1, 0)) if abs(t.y) < 0.95 else Vector((1, 0, 0))
    e1 = t.cross(ref).normalized(); e2 = t.cross(e1).normalized()
    h = w if h is None else h
    c = [e1 * (w / 2) + e2 * (h / 2), -e1 * (w / 2) + e2 * (h / 2), -e1 * (w / 2) - e2 * (h / 2), e1 * (w / 2) - e2 * (h / 2)]
    v = [tuple(a + q) for q in c] + [tuple(b + q) for q in c]
    f = [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (0, 3, 2, 1), (4, 5, 6, 7)]
    m.add(v, f, [spec] * 6, center=tuple((a + b) / 2))


def lamp(m, p, s, key):
    """작은 등(정육면체, 발광 견본)"""
    box(m, (p[0] - s, p[1] - s, p[2] - s), (p[0] + s, p[1] + s, p[2] + s), LAMP(key))


def export(objs, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             embed_textures=False, use_custom_props=False, use_tspace=False)
