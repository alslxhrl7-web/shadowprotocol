# -*- coding: utf-8 -*-
"""바깥 건물 공용 도구 (Blender 5.2, 창 없이).
좌표는 모두 Unity 좌표(+X 오른쪽, +Y 위, +Z 앞, 미터)로 적고 메시를 만들 때 Blender 좌표로 바꾼다.
Unity (x,y,z) -> Blender (-x,-z,y). FBX(-Z forward, Y up, bake_space_transform)로 내보내면 Unity에서 그대로 돌아온다
(어제 소품 작업 ArtSource/props_20261214/_common/sp_lib.py 와 같은 규칙).
UV: 면 법선의 큰 축으로 상자 투영, 재질마다 타일 크기(m). 창 질감(BX_Facade*)은 면마다 왼쪽 아래를 칸 경계에 맞춘다."""
import bpy, bmesh, math
from mathutils import Vector

# 재질 → 타일 크기(m). 없으면 1m
TILE = {"BX_SidingDark": 2.0, "BX_SidingPale": 2.0, "BX_Roof": 2.0, "BX_RoofGreen": 2.0, "BX_Concrete": 2.0, "BX_ConcreteDark": 2.0,
        "BX_Shutter": 1.0, "BX_Hazard": 0.5, "BX_FarBody": 4.0, "BX_FarRoof": 4.0}
FACADE = {"BX_FacadeA", "BX_FacadeB"}
FACADE_SPAN = 51.2  # 한 장 = 3.2m 칸 16×16


def U2B(p):
    return (-p[0], -p[2], p[1])


class M:
    """한 물체. 모든 도형은 닫힌 덩어리로 넣는다(법선은 마지막에 바깥으로 다시 계산)."""

    def __init__(self, name):
        self.name = name
        self.V = []; self.F = []; self.FM = []; self.FS = []; self.FUV = []; self.FC = []
        self.mats = []
        self.fac = (0, 0)  # 창 질감 칸 밀기(가로, 세로)

    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)

    def add(self, verts, faces, mat, smooth=False, uv=None, fn=None, face_mats=None, center=None):
        """볼록한 덩어리 하나. center(없으면 점 평균)에서 바깥을 보도록 면 방향을 맞춘다"""
        if fn is not None:
            verts = [fn(v) for v in verts]
            if center is not None: center = fn(center)
        if center is None:
            n = float(len(verts)); center = (sum(v[0] for v in verts) / n, sum(v[1] for v in verts) / n, sum(v[2] for v in verts) / n)
        b = len(self.V)
        self.V += [tuple(v) for v in verts]
        for i, f in enumerate(faces):
            self.F.append([b + k for k in f])
            self.FM.append(self.mi(face_mats[i] if face_mats else mat))
            self.FS.append(smooth); self.FUV.append(uv); self.FC.append(tuple(center))

    # ---- 상자
    def box(self, lo, hi, mat, top=None, uv=None, fn=None):
        x0, y0, z0 = [min(lo[i], hi[i]) for i in range(3)]
        x1, y1, z1 = [max(lo[i], hi[i]) for i in range(3)]
        v = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)]
        f = [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
        fm = [top or mat, top or mat, mat, mat, mat, mat] if top else None
        self.add(v, f, mat, uv=uv, fn=fn, face_mats=fm)

    def cbox(self, lo, hi, mat, c=0.02, uv=None, fn=None):
        """모서리를 깎은 상자(면 6 + 모서리 12 + 꼭짓점 8)"""
        x0, y0, z0 = [min(lo[i], hi[i]) for i in range(3)]
        x1, y1, z1 = [max(lo[i], hi[i]) for i in range(3)]
        c = min(c, (x1 - x0) * 0.45, (y1 - y0) * 0.45, (z1 - z0) * 0.45)
        if c < 1e-4: return self.box(lo, hi, mat, uv=uv, fn=fn)
        X = (x0, x1); Y = (y0, y1); Z = (z0, z1)
        sg = (1, -1)
        idx = {}; v = []
        for i in (0, 1):
            for j in (0, 1):
                for k in (0, 1):
                    px, py, pz = X[i], Y[j], Z[k]
                    cx, cy, cz = c * sg[i], c * sg[j], c * sg[k]
                    idx[(i, j, k, 0)] = len(v); v.append((px, py + cy, pz + cz))   # x 면 위
                    idx[(i, j, k, 1)] = len(v); v.append((px + cx, py, pz + cz))   # y 면 위
                    idx[(i, j, k, 2)] = len(v); v.append((px + cx, py + cy, pz))   # z 면 위
        f = []
        for i in (0, 1): f.append([idx[(i, 0, 0, 0)], idx[(i, 1, 0, 0)], idx[(i, 1, 1, 0)], idx[(i, 0, 1, 0)]])
        for j in (0, 1): f.append([idx[(0, j, 0, 1)], idx[(1, j, 0, 1)], idx[(1, j, 1, 1)], idx[(0, j, 1, 1)]])
        for k in (0, 1): f.append([idx[(0, 0, k, 2)], idx[(1, 0, k, 2)], idx[(1, 1, k, 2)], idx[(0, 1, k, 2)]])
        for j in (0, 1):
            for k in (0, 1): f.append([idx[(0, j, k, 1)], idx[(1, j, k, 1)], idx[(1, j, k, 2)], idx[(0, j, k, 2)]])   # x 방향 모서리
        for i in (0, 1):
            for k in (0, 1): f.append([idx[(i, 0, k, 0)], idx[(i, 1, k, 0)], idx[(i, 1, k, 2)], idx[(i, 0, k, 2)]])   # y 방향
        for i in (0, 1):
            for j in (0, 1): f.append([idx[(i, j, 0, 0)], idx[(i, j, 1, 0)], idx[(i, j, 1, 1)], idx[(i, j, 0, 1)]])   # z 방향
        for i in (0, 1):
            for j in (0, 1):
                for k in (0, 1): f.append([idx[(i, j, k, 0)], idx[(i, j, k, 1)], idx[(i, j, k, 2)]])
        self.add(v, f, mat, uv=uv, fn=fn)

    # ---- 원기둥(두 점 사이). r2 를 주면 원뿔대
    def cyl(self, a, b, r, mat, seg=10, r2=None, smooth=True, fn=None):
        a = Vector(a); b = Vector(b); d = b - a
        if d.length < 1e-6: return
        t = d.normalized()
        ref = Vector((0, 1, 0)) if abs(t.y) < 0.9 else Vector((1, 0, 0))
        e1 = t.cross(ref).normalized(); e2 = t.cross(e1)
        r2 = r if r2 is None else r2
        ra = [a + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r for k in range(seg)]
        rb = [b + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r2 for k in range(seg)]
        self.add(ra + rb, [(k, (k + 1) % seg, seg + (k + 1) % seg, seg + k) for k in range(seg)], mat, smooth=smooth, fn=fn)
        mid = tuple((a + b) / 2)
        self.add(ra, [list(range(seg))], mat, fn=fn, center=mid)
        self.add(rb, [list(range(seg))], mat, fn=fn, center=mid)

    def pipe(self, pts, r, mat, seg=8):
        for i in range(len(pts) - 1): self.cyl(pts[i], pts[i + 1], r, mat, seg=seg)

    # ---- Blender 메시로
    def build(self, origin=(0, 0, 0)):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        ox, oy, oz = origin
        bv = [bm.verts.new(U2B((p[0] - ox, p[1] - oy, p[2] - oz))) for p in self.V]
        made = []
        for fi, f in enumerate(self.F):
            try:
                face = bm.faces.new([bv[i] for i in f])
            except ValueError:
                continue
            face.material_index = self.FM[fi]; face.smooth = self.FS[fi]
            made.append((face, fi))
        bm.verts.index_update()
        bm.normal_update()
        for face, fi in made:
            pc = self.FC[fi]
            pc = Vector(U2B((pc[0] - ox, pc[1] - oy, pc[2] - oz)))
            if (face.calc_center_median() - pc).dot(face.normal) < 0: face.normal_flip()
        bm.normal_update()
        for face, fi in made:
            mat = self.mats[self.FM[fi]]
            pts = [self.V[l.vert.index] for l in face.loops]   # 면을 뒤집으면 꼭짓점 순서가 바뀌므로 고리에서 읽는다
            n = face.normal; nu = (-n.x, n.z, -n.y)   # Unity 법선
            ax = max(range(3), key=lambda k: abs(nu[k]))
            mode = self.FUV[fi]
            if ax == 1: hs = [p[0] for p in pts]; vs = [p[2] for p in pts]
            elif ax == 0: hs = [p[2] for p in pts]; vs = [p[1] for p in pts]
            else: hs = [p[0] for p in pts]; vs = [p[1] for p in pts]
            if mode == "fit":
                h0, h1, v0, v1 = min(hs), max(hs), min(vs), max(vs)
                uv = [((h - h0) / max(h1 - h0, 1e-6), (v - v0) / max(v1 - v0, 1e-6)) for h, v in zip(hs, vs)]
            elif mat in FACADE:
                h0, v0 = min(hs), min(vs)
                cu, cv = self.fac
                uv = [((h - h0) / FACADE_SPAN + cu * 3.2 / FACADE_SPAN, (v - v0) / FACADE_SPAN + cv * 3.2 / FACADE_SPAN) for h, v in zip(hs, vs)]
            else:
                t = TILE.get(mat, 1.0)
                uv = [(h / t, v / t) for h, v in zip(hs, vs)]
            for l, c in zip(face.loops, uv): l[uvl].uv = c
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        for m in self.mats:
            me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = U2B(origin)
        me.calc_loop_triangles()
        ob["tris"] = len(me.loop_triangles)
        return ob


# ---- 벽면 좌표: (벽 따라 a, 높이 y, 바깥으로 d) → Unity
class Face:
    def __init__(self, kind, base):
        self.kind = kind; self.base = base

    def p(self, a, y, d):
        k, b = self.kind, self.base
        if k == "W": return (b - d, y, a)
        if k == "E": return (b + d, y, a)
        if k == "S": return (a, y, b - d)
        return (a, y, b + d)   # N


def wbox(m, F, a0, a1, y0, y1, d0, d1, mat, c=0.0, uv=None, fn=None):
    lo = F.p(a0, y0, d0); hi = F.p(a1, y1, d1)
    if c > 0: m.cbox(lo, hi, mat, c=c, uv=uv, fn=fn)
    else: m.box(lo, hi, mat, uv=uv, fn=fn)
