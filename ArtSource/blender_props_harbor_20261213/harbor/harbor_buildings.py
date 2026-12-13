# 항구 배경 건물 모델 (Blender 5.2): blender -b --factory-startup --python harbor_buildings.py -- <out.fbx> [preview.png]
# 객체마다 원점 = 바닥 가운데, 블렌더 +X = 유니티 +X, 블렌더 -Y = 유니티 +Z(앞).
# 재질은 이름만 둔다(HB_*) — 유니티가 이름으로 HDRP 재질을 붙인다.
# HB_Window 면의 UV = 가로 m / 51.2, 높이 m / 51.2 (먼 건물 창 질감 FarWindows: 한 장 16칸 × 3.2m), 건물마다 칸 단위로 밀어 둔다.
import bpy, bmesh, sys, math, random
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index("--") + 1:]
OUT = a[0]; PREVIEW = a[1] if len(a) > 1 else None
rnd = random.Random(20261213)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

class B:
    def __init__(self, name):
        self.name = name; self.bm = bmesh.new(); self.mats = []
    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def _tag(self, geom_faces, m):
        k = self.mi(m)
        for f in geom_faces: f.material_index = k
    def box(self, c, s, m, rz=0.0, rx=0.0, ry=0.0):
        r = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = r["verts"]
        bmesh.ops.scale(self.bm, vec=s, verts=vs)
        if rx: bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=Matrix.Rotation(rx, 3, "X"), verts=vs)
        if ry: bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=Matrix.Rotation(ry, 3, "Y"), verts=vs)
        if rz: bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=Matrix.Rotation(rz, 3, "Z"), verts=vs)
        bmesh.ops.translate(self.bm, vec=c, verts=vs)
        self._tag({f for v in vs for f in v.link_faces}, m)
    def boxlh(self, lo, hi, m):
        self.box([(lo[i] + hi[i]) / 2 for i in range(3)], [hi[i] - lo[i] for i in range(3)], m)
    def beam(self, p0, p1, w, m, h=None):
        """두 점을 잇는 각재(단면 w×h)"""
        p0, p1 = Vector(p0), Vector(p1); d = p1 - p0; L = d.length
        if L < 1e-4: return
        r = bmesh.ops.create_cube(self.bm, size=1.0); vs = r["verts"]
        bmesh.ops.scale(self.bm, vec=(w, h or w, L), verts=vs)
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        bmesh.ops.rotate(self.bm, cent=(0, 0, 0), matrix=q.to_matrix(), verts=vs)
        bmesh.ops.translate(self.bm, vec=(p0 + p1) / 2, verts=vs)
        self._tag({f for v in vs for f in v.link_faces}, m)
    def cyl(self, c, r1, h, m, seg=24, r2=None, cap=True):
        res = bmesh.ops.create_cone(self.bm, cap_ends=cap, cap_tris=False, segments=seg, radius1=r1, radius2=r1 if r2 is None else r2, depth=h)
        vs = res["verts"]
        bmesh.ops.translate(self.bm, vec=(c[0], c[1], c[2] + h / 2), verts=vs)
        self._tag({f for v in vs for f in v.link_faces}, m)
    def quad(self, pts, m):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs); f.material_index = self.mi(m); return f
    def window_band(self, x0, x1, y, z0, z1, facing):
        """facing: 'xp','xn','yp','yn' 바깥 방향. 벽 면에서 2cm 띄운 창 띠"""
        e = 0.03
        if facing == "yn": pts = [(x0, y - e, z0), (x1, y - e, z0), (x1, y - e, z1), (x0, y - e, z1)]
        elif facing == "yp": pts = [(x1, y + e, z0), (x0, y + e, z0), (x0, y + e, z1), (x1, y + e, z1)]
        elif facing == "xp": pts = [(y + e, x0, z0), (y + e, x1, z0), (y + e, x1, z1), (y + e, x0, z1)]
        else: pts = [(y - e, x1, z0), (y - e, x0, z0), (y - e, x0, z1), (y - e, x1, z1)]
        self.quad(pts, "HB_Window")
    def gable_roof(self, L, W, ze, zr, over, m_roof, m_wall, axis="x"):
        """L(x 방향) × W(y 방향) 박공 지붕, 처마 ze · 용마루 zr"""
        hl, hw = L / 2 + over, W / 2 + over
        t = 0.25
        for sgn in (-1, 1):
            p = [(-hl, sgn * hw, ze - over * (zr - ze) / (W / 2)), (hl, sgn * hw, ze - over * (zr - ze) / (W / 2)), (hl, 0, zr), (-hl, 0, zr)]
            f = self.quad(p if sgn < 0 else [p[1], p[0], p[3], p[2]], m_roof)
            # 두께(아래 면)
            q = [(x, y, z - t) for (x, y, z) in p]
            f2 = self.quad(q[::-1] if sgn < 0 else [q[0], q[1], q[2], q[3]], m_roof)
        for sx in (-L / 2, L / 2):
            pts = [(sx, -W / 2, ze), (sx, W / 2, ze), (sx, 0, zr)]
            vs = [self.bm.verts.new(p) for p in (pts if sx > 0 else pts[::-1])]
            f = self.bm.faces.new(vs); f.material_index = self.mi(m_wall)
    def done(self, win_off=None):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if self.mats[f.material_index] not in ("HB_Window",)])
        uvl = bm.loops.layers.uv.new("map1")
        off = win_off if win_off is not None else (rnd.randrange(16) / 16, rnd.randrange(16) / 16)
        for f in bm.faces:
            n = f.normal
            if abs(n.z) > 0.7: ax, ay = Vector((1, 0, 0)), Vector((0, 1, 0))
            else:
                ax = Vector((-n.y, n.x, 0)).normalized(); ay = Vector((0, 0, 1))
            for l in f.loops:
                p = l.vert.co
                l[uvl].uv = (p.dot(ax) / 51.2 + off[0], p.dot(ay) / 51.2 + off[1])
        me = bpy.data.meshes.new(self.name); bm.to_mesh(me); bm.free()
        for m in self.mats:
            mat = bpy.data.materials.get(m) or bpy.data.materials.new(m)
            me.materials.append(mat)
        o = bpy.data.objects.new(self.name, me); sc.collection.objects.link(o)
        me.set_sharp_from_angle(angle=math.radians(30))
        return o

# ---------------------------------------------------------------- 창고(긴 박공)
def lamp(b, c, facing="yn", warm=True):
    dy = -0.12 if facing == "yn" else 0.12
    b.box((c[0], c[1] + dy, c[2]), (0.7, 0.25, 0.16), "HB_LampWarm" if warm else "HB_LampCool")
    b.box((c[0], c[1] + dy * 0.5, c[2] + 0.12), (0.8, 0.4, 0.06), "HB_Steel")

def warehouse_long(name, L=60, W=24, ze=11.0, zr=13.6, siding="HB_SidingBlue", doors=4, annex=True):
    b = B(name)
    b.boxlh((-L / 2, -W / 2, 0), (L / 2, W / 2, ze), siding)
    b.boxlh((-L / 2 - 0.15, -W / 2 - 0.15, 0), (L / 2 + 0.15, W / 2 + 0.15, 1.3), "HB_Concrete")
    b.gable_roof(L, W, ze, zr, 0.6, "HB_Roof", siding)
    b.box((0, 0, zr + 0.35), (L * 0.8, 1.6, 0.7), "HB_Roof")  # 용마루 환기
    # 기둥 띠(6m 간격)
    for x in [(-L / 2) + 6 * i for i in range(int(L / 6) + 1)]:
        for y in (-W / 2 - 0.12, W / 2 + 0.12):
            b.box((x, y, ze / 2), (0.35, 0.25, ze), "HB_Steel")
    # 처마 띠
    for y in (-W / 2 - 0.2, W / 2 + 0.2):
        b.box((0, y, ze - 0.2), (L + 0.6, 0.3, 0.4), "HB_Steel")
    # 셔터·캐노피·등
    span = L / (doors + 1)
    for i in range(doors):
        x = -L / 2 + span * (i + 1)
        b.box((x, -W / 2 - 0.08, 3.0), (5.0, 0.2, 6.0), "HB_Door")
        b.box((x, -W / 2 - 0.9, 6.4), (6.0, 1.8, 0.18), "HB_Steel")
        lamp(b, (x, -W / 2 - 0.15, 7.2))
        b.box((x - 3.4, -W / 2 - 0.3, 0.5), (0.4, 0.4, 1.0), "HB_Hazard")
    # 뒷면 작은 문 + 등
    for x in (-L / 3, L / 3):
        b.box((x, W / 2 + 0.08, 1.2), (1.2, 0.2, 2.4), "HB_Door"); lamp(b, (x, W / 2 + 0.15, 3.0), facing="yp")
    # 리본 창(양쪽 긴 벽)
    b.window_band(-L / 2 + 1, L / 2 - 1, -W / 2 - 0.15, ze - 2.6, ze - 1.1, "yn")
    b.window_band(-L / 2 + 1, L / 2 - 1, W / 2 + 0.15, ze - 2.6, ze - 1.1, "yp")
    # 빗물 홈통
    for x in (-L / 2 + 0.3, L / 2 - 0.3):
        for y in (-W / 2 - 0.25, W / 2 + 0.25):
            b.box((x, y, ze / 2), (0.18, 0.18, ze), "HB_Steel")
    # 지붕 환풍기
    for i in range(5):
        b.cyl((-L / 2 + L * (i + 0.5) / 5, W / 4, zr - 1.1), 0.6, 1.4, "HB_Steel", seg=10)
    if annex:
        ax0 = L / 2
        b.boxlh((ax0, -W / 2, 0), (ax0 + 10, -W / 2 + 9, 7.2), "HB_Concrete")
        b.boxlh((ax0 - 0.2, -W / 2 - 0.2, 7.2), (ax0 + 10.2, -W / 2 + 9.2, 7.6), "HB_Roof")
        for z0 in (1.2, 4.4):
            b.window_band(ax0 + 0.8, ax0 + 9.2, -W / 2, z0, z0 + 1.6, "yn")
            b.window_band(-W / 2 + 0.8, -W / 2 + 8.2, ax0 + 10, z0, z0 + 1.6, "xp")
        b.box((ax0 + 8.5, -W / 2 + 4.5, 8.6), (2.0, 1.4, 1.8), "HB_Steel")  # 실외기
    return b.done()

# ---------------------------------------------------------------- 톱날 지붕 창고
def warehouse_saw(name, L=42, W=30, ze=9.0, teeth=5, siding="HB_SidingGrey"):
    b = B(name)
    b.boxlh((-L / 2, -W / 2, 0), (L / 2, W / 2, ze), siding)
    b.boxlh((-L / 2 - 0.15, -W / 2 - 0.15, 0), (L / 2 + 0.15, W / 2 + 0.15, 1.2), "HB_Concrete")
    tw = W / teeth; th = 3.2
    for i in range(teeth):
        y0 = -W / 2 + i * tw; y1 = y0 + tw
        # 경사면(지붕재) y0(낮음)→y1(높음), 수직면(유리) y1
        b.quad([(-L / 2, y0, ze), (L / 2, y0, ze), (L / 2, y1, ze + th), (-L / 2, y1, ze + th)][::-1], "HB_Roof")
        b.quad([(-L / 2, y1, ze), (-L / 2, y1, ze + th), (L / 2, y1, ze + th), (L / 2, y1, ze)][::-1], "HB_GlassDim")
        for sx in (-L / 2, L / 2):
            pts = [(sx, y0, ze), (sx, y1, ze), (sx, y1, ze + th)]
            vs = [b.bm.verts.new(p) for p in (pts if sx > 0 else pts[::-1])]
            f = b.bm.faces.new(vs); f.material_index = b.mi(siding)
    for i in range(3):
        x = -L / 2 + L * (i + 1) / 4
        b.box((x, -W / 2 - 0.08, 2.8), (4.5, 0.2, 5.6), "HB_Door"); lamp(b, (x, -W / 2 - 0.15, 6.4))
    b.window_band(-L / 2 + 1, L / 2 - 1, -W / 2 - 0.1, ze - 1.9, ze - 0.7, "yn")
    for x in [(-L / 2) + 7 * i for i in range(int(L / 7) + 1)]:
        b.box((x, -W / 2 - 0.12, ze / 2), (0.35, 0.25, ze), "HB_Steel")
    return b.done()

# ---------------------------------------------------------------- 작은 창고·정비동(레벨 가까이)
def shed_small(name, L=20, W=9, ze=6.5, zr=8.0, siding="HB_SidingTeal"):
    b = B(name)
    b.boxlh((-L / 2, -W / 2, 0), (L / 2, W / 2, ze), siding)
    b.boxlh((-L / 2 - 0.12, -W / 2 - 0.12, 0), (L / 2 + 0.12, W / 2 + 0.12, 0.9), "HB_Concrete")
    b.gable_roof(L, W, ze, zr, 0.4, "HB_Roof", siding)
    for x in [(-L / 2) + 5 * i for i in range(int(L / 5) + 1)]:
        for y in (-W / 2 - 0.1, W / 2 + 0.1):
            b.box((x, y, ze / 2), (0.25, 0.2, ze), "HB_Steel")
    for y, fac in ((-W / 2, "yn"), (W / 2, "yp")):
        s = -1 if fac == "yn" else 1
        b.box((-L / 4, y + s * 0.08, 2.4), (4.2, 0.2, 4.8), "HB_Door")
        lamp(b, (-L / 4, y + s * 0.15, 5.4), facing=fac)
        b.box((L / 4, y + s * 0.08, 1.1), (1.0, 0.2, 2.2), "HB_Door")
        lamp(b, (L / 4, y + s * 0.15, 2.7), facing=fac)
        b.window_band(L / 4 + 1.5, L / 2 - 1, y, 1.2, 2.6, fac)
    for x in (-L / 2 + 0.25, L / 2 - 0.25):
        b.box((x, -W / 2 - 0.2, ze / 2), (0.15, 0.15, ze), "HB_Steel")
    # 옆에 쌓인 팔레트·드럼(실루엣)
    b.box((L / 2 + 1.4, -W / 4, 0.6), (1.2, 1.0, 1.2), "HB_Wood")
    b.cyl((L / 2 + 1.2, W / 4, 0), 0.3, 0.9, "HB_CtBlue", seg=10)
    b.cyl((L / 2 + 1.9, W / 4 + 0.3, 0), 0.3, 0.9, "HB_CtRed", seg=10)
    return b.done()

def workshop(name, L=16, W=12, H=11):
    b = B(name)
    b.boxlh((-L / 2, -W / 2, 0), (L / 2, W / 2, H), "HB_Concrete")
    b.boxlh((-L / 2 - 0.2, -W / 2 - 0.2, H), (L / 2 + 0.2, W / 2 + 0.2, H + 0.6), "HB_Steel")
    for z0 in (1.0, 4.6, 8.2):
        for fac, y in (("yn", -W / 2), ("yp", W / 2)):
            b.window_band(-L / 2 + 0.8, L / 2 - 0.8, y, z0, z0 + 1.8, fac)
        for fac, x in (("xp", L / 2), ("xn", -L / 2)):
            b.window_band(-W / 2 + 0.8, W / 2 - 0.8, x, z0, z0 + 1.8, fac)
    for z in (3.8, 7.4):
        b.boxlh((-L / 2 - 0.12, -W / 2 - 0.12, z - 0.15), (L / 2 + 0.12, W / 2 + 0.12, z + 0.15), "HB_Steel")
    b.box((L / 2 - 2, 0, H + 1.6), (2.4, 3.2, 2.0), "HB_Steel")
    b.cyl((-L / 2 + 2.5, W / 4, H + 0.6), 1.2, 2.6, "HB_Tank", seg=14)
    b.box((0, -W / 2 - 0.3, H + 1.2), (8.0, 0.25, 1.6), "HB_SignBlue")
    lamp(b, (-L / 2 + 2, -W / 2 - 0.15, 3.4)); lamp(b, (L / 2 - 2, -W / 2 - 0.15, 3.4))
    return b.done()

# ---------------------------------------------------------------- 컨테이너 크레인(STS)
CT = ["HB_CtRed", "HB_CtBlue", "HB_CtGreen", "HB_CtGrey", "HB_CtOchre", "HB_CtWhite", "HB_CtNavy"]

def sts_crane(name, boom_up=False):
    b = B(name)
    S, LS = 15.0, -15.0       # 바다 쪽 다리 x=+15, 육지 쪽 x=-15 (붐은 +X)
    Y = 9.0; H = 46.0
    red, white = "HB_Crane", "HB_CraneWhite"
    for x in (LS, S):
        for y in (-Y, Y):
            b.beam((x, y, 0.8), (x * 0.92, y * 0.92, H), 1.7, red)
            b.box((x, y, 0.6), (2.0, 5.0, 1.2), "HB_Steel")            # 바퀴 대차
        b.beam((x, -Y, 3.5), (x, Y, 3.5), 1.2, red)                        # 문턱보
        b.beam((x * 0.95, -Y * 0.95, 30), (x * 0.95, Y * 0.95, 30), 1.4, red)  # 문형보
        b.beam((x, -Y, 4), (x * 0.95, Y * 0.95, 29.5), 0.6, red)           # 가새
    for y in (-Y, Y):
        b.beam((LS * 0.95, y * 0.95, 30), (S * 0.95, y * 0.95, 30), 1.4, red)
        b.beam((LS * 0.92, y * 0.92, H), (S * 0.92, y * 0.92, H), 1.8, red)
    # 뒤쪽 거더(고정) + 기계실
    top = H + 1.0
    for y in (-3.2, 3.2):
        b.beam((-40, y, top), (S * 0.92, y, top), 1.5, white)
        b.beam((-40, y, top + 3.5), (S * 0.92, y, top + 3.5), 1.0, white)
        for x in range(-40, int(S), 5):
            b.beam((x, y, top), (x, y, top + 3.5), 0.35, white)
            b.beam((x, y, top), (x + 5, y, top + 3.5), 0.3, white)
    b.boxlh((-38, -5, top + 0.8), (-26, 5, top + 6.5), white)          # 기계실
    b.window_band(-5 + 0.5, 5 - 0.5, -38, top + 2.0, top + 3.2, "xn")
    # A 프레임(바다 쪽 다리 위)
    apex = (S * 0.92 - 2, 0, H + 26)
    for y in (-Y * 0.9, Y * 0.9):
        b.beam((S * 0.92, y, H), apex, 1.3, red)
        b.beam((LS * 0.4, y * 0.6, top + 3.5), apex, 0.9, red)
    b.box(apex, (2.6, 2.6, 2.4), red)
    # 붐(경첩 = 바다 쪽 다리 위 x=S*0.92)
    hinge = Vector((S * 0.92, 0, top))
    blen = 56.0
    ang = math.radians(78) if boom_up else 0.0
    R = Matrix.Rotation(-ang, 3, "Y")  # +X → 위로
    def bp(x, y, z):  # 붐 좌표(x: 경첩에서 거리) → 객체 좌표
        return hinge + R @ Vector((x, y, z))
    for y in (-3.2, 3.2):
        b.beam(bp(0, y, 0), bp(blen, y, 0), 1.4, white)
        b.beam(bp(0, y, 3.5), bp(blen - 3, y, 2.0), 0.9, white)
        for i in range(0, int(blen) - 3, 5):
            zt = 3.5 - 1.5 * i / blen
            b.beam(bp(i, y, 0), bp(i, y, zt), 0.3, white)
            b.beam(bp(i, y, 0), bp(i + 5, y, 3.5 - 1.5 * (i + 5) / blen), 0.28, white)
    for i in range(0, int(blen), 10):
        b.beam(bp(i, -3.2, 3.5), bp(i, 3.2, 3.5), 0.4, white)
    # 앞·뒤 버팀줄
    for y in (-2.8, 2.8):
        b.beam(apex, bp(blen * 0.55, y, 3.0), 0.22, "HB_Steel")
        b.beam(apex, bp(blen - 1, y, 2.0), 0.22, "HB_Steel")
        b.beam(apex, (-39, y, top + 3.5), 0.22, "HB_Steel")
    # 트롤리·운전실(붐 내림일 때만 바다 쪽, 올림이면 경첩 근처)
    tx = 30.0 if not boom_up else 4.0
    b.box(bp(tx, 0, -0.9), (5.0, 7.5, 1.8), "HB_Steel")
    b.box(bp(tx + 1, 0, -3.4), (3.0, 3.0, 2.6), "HB_GlassLit")
    # 투광등(붐 아래·문형보)
    for i in range(6, int(blen), 10):
        for y in (-3.2, 3.2):
            b.box(bp(i, y, -0.9), (0.9, 0.5, 0.25), "HB_LampWarm")
    for y in (-Y * 0.95, Y * 0.95):
        b.box((0, y, 29.0), (1.0, 0.6, 0.3), "HB_LampWarm")
        b.box((LS * 0.95, y, 29.0), (1.0, 0.6, 0.3), "HB_LampWarm")
    b.box((apex[0], 0, apex[2] + 1.6), (0.8, 0.8, 0.8), "HB_Red")
    b.box(bp(blen, 0, 1.5), (0.8, 0.8, 0.8), "HB_Red")
    b.box((-40, 0, top + 4.5), (0.7, 0.7, 0.7), "HB_Red")
    # 계단 탑(육지 쪽 다리 옆)
    b.boxlh((LS - 3.2, Y - 1.0, 0), (LS - 1.4, Y + 1.0, 30), "HB_Steel")
    return b.done()

# ---------------------------------------------------------------- 야드 크레인(RTG)
def rtg(name):
    b = B(name)
    X, Y, H = 12.5, 6.0, 21.0
    for x in (-X, X):
        for y in (-Y, Y):
            b.beam((x, y, 1.6), (x, y, H), 1.0, "HB_RtgYellow")
            b.cyl((x, y - 1.0, 0), 0.8, 1.6, "HB_Steel", seg=10); b.cyl((x, y + 1.0, 0), 0.8, 1.6, "HB_Steel", seg=10)
        b.beam((x, -Y, 2.4), (x, Y, 2.4), 1.0, "HB_RtgYellow")
        b.beam((x, -Y, 12), (x, Y, H - 1), 0.5, "HB_RtgYellow")
    for y in (-Y, Y):
        b.beam((-X - 1, y, H), (X + 1, y, H), 1.5, "HB_RtgYellow")
    b.box((3.0, 0, H + 0.9), (4.0, 2 * Y - 1.5, 1.6), "HB_Steel")
    b.box((3.0, -Y + 2, H - 2.2), (2.2, 2.0, 2.0), "HB_GlassLit")
    b.box((-X, 0, H + 1.3), (3.5, 4.0, 2.4), "HB_Steel")
    for y in (-Y, Y):
        b.box((0, y, H - 1.0), (1.0, 0.5, 0.3), "HB_LampWarm")
    b.box((X, Y, H + 1.2), (0.5, 0.5, 0.5), "HB_LampAmber")
    return b.done()

# ---------------------------------------------------------------- 컨테이너 야적 블록
def container_block(name, rows=8, bays=6, seed=1, maxh=4):
    b = B(name); r = random.Random(seed)
    Lc, Wc, Hc = 6.06, 2.44, 2.59
    for i in range(bays):
        for j in range(rows):
            h = r.choice([1, 2, 2, 3, 3, 3, 4, 4][:max(2, maxh * 2)])
            h = min(h, maxh)
            for k in range(h):
                x = (i - (bays - 1) / 2) * (Lc + 0.35); y = (j - (rows - 1) / 2) * (Wc + 0.28)
                m = r.choice(CT)
                b.box((x + r.uniform(-0.05, 0.05), y, Hc * (k + 0.5)), (Lc, Wc, Hc - 0.04), m)
                # 문짝 쪽 세로 막대(실루엣에 리듬)
                b.box((x + Lc / 2 + 0.02, y, Hc * (k + 0.5)), (0.05, Wc * 0.9, Hc * 0.86), "HB_Steel")
    return b.done()

# ---------------------------------------------------------------- 곡물 사일로
def silo(name):
    b = B(name)
    R, H = 4.2, 32.0
    cs = [(-4.4, -4.4), (4.4, -4.4), (-4.4, 4.4), (4.4, 4.4), (13.2, -4.4), (13.2, 4.4)]
    for (x, y) in cs:
        b.cyl((x, y, 0), R, H, "HB_Silo", seg=28)
        b.cyl((x, y, H), R, 2.2, "HB_Silo", seg=28, r2=0.8)
        for z in (8, 16, 24):
            b.cyl((x, y, z), R + 0.08, 0.25, "HB_Steel", seg=28, cap=False)
    b.boxlh((-9, -6, H + 1.6), (18, 6, H + 7.5), "HB_Concrete")
    b.window_band(-6 + 0.8, 6 - 0.8, -9, H + 3.0, H + 4.6, "xn")
    b.boxlh((-15, -3, 0), (-10, 3, H + 14), "HB_Concrete")          # 엘리베이터 탑
    b.window_band(-3 + 0.6, 3 - 0.6, -15, 6, H + 12, "xn")
    b.box((-12.5, 0, H + 14.6), (6.0, 7.0, 1.2), "HB_Steel")
    b.box((-12.5, 0, H + 15.6), (0.6, 0.6, 0.6), "HB_Red")
    b.beam((-10, 0, H + 5), (-34, 0, 6), 2.4, "HB_Steel", h=2.8)     # 컨베이어 갤러리
    b.beam((-34, 0, 0), (-34, 0, 6), 1.2, "HB_Steel")
    b.beam((-22, 0, 0), (-22, 0, H * 0.5 + 3), 1.0, "HB_Steel")
    lamp(b, (-12.5, -3.1, 4.0))
    b.box((4.4, -8.75, 30), (8, 0.2, 2.2), "HB_SignBlue")
    return b.done()

# ---------------------------------------------------------------- 유류 탱크
def tanks(name):
    b = B(name)
    for (x, y, R, H) in ((-14, 0, 10.5, 14), (12, -4, 9.0, 13), (10, 18, 7.0, 11)):
        b.cyl((x, y, 0), R, H, "HB_Tank", seg=40)
        b.cyl((x, y, H), R, 1.6, "HB_Tank", seg=40, r2=R * 0.2)
        for z in (4.5, 9.0):
            b.cyl((x, y, z), R + 0.06, 0.2, "HB_Steel", seg=40, cap=False)
        b.cyl((x, y, H - 0.2), R + 0.12, 0.9, "HB_Steel", seg=40, cap=False)  # 난간
        # 계단(옆면을 감는 사선)
        for k in range(6):
            a0 = math.radians(200 + k * 12); a1 = math.radians(200 + (k + 1) * 12)
            b.beam((x + (R + 0.7) * math.cos(a0), y + (R + 0.7) * math.sin(a0), H * k / 6),
                   (x + (R + 0.7) * math.cos(a1), y + (R + 0.7) * math.sin(a1), H * (k + 1) / 6), 0.8, "HB_Steel", h=0.2)
        for k in range(4):
            t = math.radians(k * 90 + 30)
            b.box((x + R * math.cos(t), y + R * math.sin(t), H + 0.6), (0.4, 0.4, 0.3), "HB_LampAmber")
    # 방유제
    for (p0, p1) in (((-28, -16), (24, -16)), ((24, -16), (24, 28)), ((24, 28), (-28, 28)), ((-28, 28), (-28, -16))):
        b.beam((p0[0], p0[1], 0.6), (p1[0], p1[1], 0.6), 0.5, "HB_Concrete", h=1.2)
    b.beam((-28, 10, 5), (24, 10, 5), 0.8, "HB_Steel")      # 배관 다리
    for x in range(-26, 24, 6): b.beam((x, 10, 0), (x, 10, 5), 0.4, "HB_Steel")
    return b.done()

# ---------------------------------------------------------------- 항만 사무동 + 관제탑
def port_office(name):
    b = B(name)
    L, W, F = 36.0, 16.0, 6
    fh = 3.8; H = F * fh + 1.0
    b.boxlh((-L / 2, -W / 2, 0), (L / 2, W / 2, H), "HB_Concrete")
    for f in range(F):
        z0 = 1.0 + f * fh + 0.9
        b.window_band(-L / 2 + 0.6, L / 2 - 0.6, -W / 2, z0, z0 + 2.0, "yn")
        b.window_band(-L / 2 + 0.6, L / 2 - 0.6, W / 2, z0, z0 + 2.0, "yp")
        b.window_band(-W / 2 + 0.6, W / 2 - 0.6, L / 2, z0, z0 + 2.0, "xp")
        b.window_band(-W / 2 + 0.6, W / 2 - 0.6, -L / 2, z0, z0 + 2.0, "xn")
    b.boxlh((-L / 2 - 0.3, -W / 2 - 0.3, H), (L / 2 + 0.3, W / 2 + 0.3, H + 1.0), "HB_Steel")
    b.boxlh((-6, -4, H + 1), (2, 4, H + 4.5), "HB_Concrete")
    b.box((0, -W / 2 - 0.35, H + 2.2), (18, 0.3, 2.4), "HB_SignBlue")
    b.boxlh((-L / 2 + 2, -W / 2 - 4, 0), (-L / 2 + 12, -W / 2, 0.35), "HB_Concrete")
    b.box((-L / 2 + 7, -W / 2 - 3.6, 3.6), (10.5, 3.6, 0.3), "HB_Steel")
    lamp(b, (-L / 2 + 7, -W / 2 - 0.15, 3.2))
    # 관제탑
    tx = L / 2 + 10
    b.cyl((tx, 0, 0), 3.2, 40, "HB_Concrete", seg=24)
    b.cyl((tx, 0, 40), 5.6, 1.0, "HB_Steel", seg=24, r2=6.2)
    b.cyl((tx, 0, 41), 6.2, 4.2, "HB_GlassLit", seg=24, r2=6.6)
    b.cyl((tx, 0, 45.2), 6.9, 0.8, "HB_Steel", seg=24)
    b.cyl((tx, 0, 46), 1.2, 3, "HB_Steel", seg=10)
    b.beam((tx, 0, 49), (tx, 0, 58), 0.3, "HB_Steel")
    b.box((tx, 0, 58.4), (0.7, 0.7, 0.7), "HB_Red")
    b.beam((L / 2, 0, 18), (tx - 3.0, 0, 18), 3.0, "HB_Concrete", h=3.6)  # 연결 통로
    return b.done()

# ---------------------------------------------------------------- 등대(방파제 끝)
def lighthouse(name):
    b = B(name)
    b.boxlh((-14, -3, -3), (3, 3, 1.4), "HB_Concrete")        # 방파제 끝(물 아래까지)
    b.cyl((0, 0, 1.4), 2.4, 1.2, "HB_Concrete", seg=20)
    for k in range(5):
        z0 = 2.6 + k * 2.8
        rr = 1.7 - 0.06 * k
        b.cyl((0, 0, z0), rr, 2.8, "HB_LhRed" if k % 2 == 0 else "HB_LhWhite", seg=20, r2=rr - 0.06)
    b.cyl((0, 0, 16.6), 1.8, 0.4, "HB_Steel", seg=20)
    b.cyl((0, 0, 17.0), 0.9, 1.6, "HB_LampBeacon", seg=16)
    b.cyl((0, 0, 18.6), 1.2, 1.0, "HB_LhRed", seg=16, r2=0.15)
    return b.done()

# ---------------------------------------------------------------- 조명탑
def light_mast(name, H=30.0):
    b = B(name)
    b.cyl((0, 0, 0), 0.55, H, "HB_Steel", seg=10, r2=0.28)
    b.cyl((0, 0, 0), 0.9, 0.6, "HB_Concrete", seg=10)
    b.cyl((0, 0, H), 1.6, 0.5, "HB_Steel", seg=12, cap=True)
    for k in range(6):
        t = k * math.pi / 3
        b.box((1.3 * math.cos(t), 1.3 * math.sin(t), H - 0.5), (0.9, 0.9, 0.35), "HB_LampWarm", rz=t)
    b.box((0, 0, H + 0.7), (0.4, 0.4, 0.4), "HB_Red")
    return b.done()

# ---------------------------------------------------------------- 도시 고층(먼 배경)
def tower(name, F=18, w=18.0, d=16.0, setback=True, crown=False, seed=0):
    b = B(name); r = random.Random(seed)
    fh = 3.2
    H0 = (F if not setback else int(F * 0.62)) * fh
    def block(x0, x1, y0, y1, z0, z1):
        b.boxlh((x0, y0, z0), (x1, y1, z1), "HB_TowerBody")
        b.window_band(x0 + 0.4, x1 - 0.4, y0, z0 + 1.0, z1 - 0.6, "yn")
        b.window_band(x0 + 0.4, x1 - 0.4, y1, z0 + 1.0, z1 - 0.6, "yp")
        b.window_band(y0 + 0.4, y1 - 0.4, x1, z0 + 1.0, z1 - 0.6, "xp")
        b.window_band(y0 + 0.4, y1 - 0.4, x0, z0 + 1.0, z1 - 0.6, "xn")
        b.boxlh((x0 - 0.2, y0 - 0.2, z1), (x1 + 0.2, y1 + 0.2, z1 + 0.8), "HB_Steel")
    block(-w / 2, w / 2, -d / 2, d / 2, 0, H0)
    top = H0
    if setback:
        w2, d2 = w * 0.66, d * 0.66
        H1 = H0 + (F - int(F * 0.62)) * fh
        block(-w2 / 2, w2 / 2, -d2 / 2, d2 / 2, H0 + 0.8, H1)
        top = H1; w, d = w2, d2
    for k in range(r.randint(1, 3)):
        b.box((r.uniform(-w / 4, w / 4), r.uniform(-d / 4, d / 4), top + 2.0), (r.uniform(2, 4), r.uniform(2, 4), 2.6), "HB_Steel")
    b.beam((0, 0, top + 0.8), (0, 0, top + 9), 0.3, "HB_Steel")
    b.box((0, 0, top + 9.3), (0.7, 0.7, 0.7), "HB_Red")
    if crown:
        for (c, s) in (((0, -d / 2 - 0.1, top - 0.6), (w, 0.15, 0.35)), ((0, d / 2 + 0.1, top - 0.6), (w, 0.15, 0.35)),
                       ((w / 2 + 0.1, 0, top - 0.6), (0.15, d, 0.35)), ((-w / 2 - 0.1, 0, top - 0.6), (0.15, d, 0.35))):
            b.box(c, s, "HB_LampCool")
    return b.done()

objs = [
    warehouse_long("HB_WarehouseLong"),
    warehouse_long("HB_WarehouseLongB", L=48, W=20, ze=10, zr=12.2, siding="HB_SidingGrey", doors=3, annex=False),
    warehouse_saw("HB_WarehouseSaw"),
    shed_small("HB_ShedSmall"),
    shed_small("HB_ShedSmallB", L=16, W=10, ze=7.5, zr=9.2, siding="HB_SidingRust"),
    workshop("HB_Workshop"),
    sts_crane("HB_STSCrane", boom_up=False),
    sts_crane("HB_STSCraneUp", boom_up=True),
    rtg("HB_RTG"),
    container_block("HB_ContainerBlockA", seed=3),
    container_block("HB_ContainerBlockB", rows=6, bays=5, seed=9),
    silo("HB_Silo"),
    tanks("HB_TankFarm"),
    port_office("HB_PortOffice"),
    lighthouse("HB_Lighthouse"),
    light_mast("HB_LightMast"),
    tower("HB_TowerA", F=22, seed=1, crown=True),
    tower("HB_TowerB", F=14, w=22, d=14, setback=False, seed=2),
    tower("HB_TowerC", F=28, w=16, d=16, seed=3),
]
info = []
for o in objs:
    info.append((o.name, len(o.data.polygons), [round(x, 1) for x in o.dimensions]))
print("[harbor] " + " | ".join(f"{n} 면{p} 크기{d}" for n, p, d in info))
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")

if PREVIEW:
    # 늘어놓고 밤 느낌 미리보기(발광 재질은 빛나게)
    cols = {"HB_LampWarm": (1, .75, .45), "HB_LampCool": (.7, .85, 1), "HB_Red": (1, .1, .05), "HB_LampAmber": (1, .55, .1),
            "HB_GlassLit": (.5, .8, 1), "HB_LampBeacon": (1, .95, .8), "HB_SignBlue": (.2, .5, 1), "HB_Window": (.9, .7, .4)}
    base = {"HB_Crane": (.35, .06, .04), "HB_CraneWhite": (.6, .6, .6), "HB_RtgYellow": (.55, .42, .08), "HB_Concrete": (.35, .35, .34),
            "HB_SidingBlue": (.18, .26, .36), "HB_SidingGrey": (.32, .33, .34), "HB_SidingTeal": (.16, .3, .3), "HB_SidingRust": (.35, .2, .12),
            "HB_Roof": (.12, .12, .13), "HB_Steel": (.15, .15, .16), "HB_Door": (.25, .26, .27), "HB_Silo": (.55, .55, .52), "HB_Tank": (.6, .6, .6),
            "HB_TowerBody": (.08, .09, .1), "HB_LhRed": (.6, .05, .04), "HB_LhWhite": (.8, .8, .8), "HB_GlassDim": (.1, .15, .2), "HB_Wood": (.4, .28, .15),
            "HB_Hazard": (.6, .5, .05), "HB_CtRed": (.45, .08, .05), "HB_CtBlue": (.08, .15, .4), "HB_CtGreen": (.1, .3, .15), "HB_CtGrey": (.4, .4, .4),
            "HB_CtOchre": (.55, .38, .1), "HB_CtWhite": (.7, .7, .7), "HB_CtNavy": (.06, .08, .2)}
    for m in bpy.data.materials:
        m.use_nodes = True; bs = m.node_tree.nodes["Principled BSDF"]
        if m.name in cols:
            bs.inputs["Emission Color"].default_value = (*cols[m.name], 1); bs.inputs["Emission Strength"].default_value = 3.0
            bs.inputs["Base Color"].default_value = (0.05, 0.05, 0.05, 1)
        else:
            bs.inputs["Base Color"].default_value = (*base.get(m.name, (.3, .3, .3)), 1)
    x = 0.0
    for o in objs:
        o.location = (x + o.dimensions.x / 2, 0, 0); x += o.dimensions.x + 8
    sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 2400; sc.render.resolution_y = 700
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.07, 0.12, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 1.0
    sun = bpy.data.lights.new("s", "SUN"); sun.energy = 1.2; so = bpy.data.objects.new("s", sun); sc.collection.objects.link(so); so.rotation_euler = (math.radians(55), 0, math.radians(30))
    cam = bpy.data.cameras.new("c"); cam.type = "ORTHO"; cam.ortho_scale = x * 1.02
    co = bpy.data.objects.new("c", cam); sc.collection.objects.link(co); sc.camera = co
    co.location = (x / 2, -300, 120); co.rotation_euler = (Vector((x / 2, 0, 25)) - co.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = PREVIEW; bpy.ops.render.render(write_still=True)
