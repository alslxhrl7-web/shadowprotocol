# 실내 구역 배경 모델(2026-12-15): 창고 홀 지붕 철골·천창, 사무동 조명 기구, 홀 배관·구역 표지 틀, 캣워크 발판·기둥·경사로,
# 보안문(문짝·문틀·경고등), 서버실 벽 패널, 홀 칸막이 마감. Blender 5.2
#   blender -b --factory-startup --python build_interior.py -- <out.fbx> <텍스처 폴더> <작업 폴더(.blend)> [<사진 폴더> <zone.json>]
# 좌표는 모두 Unity 월드(x, y 위, z)로 짓고 마지막에 Blender로 바꾼다: Blender (bx, by, bz) = (-x, -z, y)  (FBX bake_space_transform, -Z 앞, Y 위)
# → Unity에서 FBX를 원점·회전 0·크기 1로 놓으면 모든 부품이 씬의 제자리에 온다. AxisProbe(1,2,3)로 편집기 스크립트가 확인한다.
import bpy, bmesh, sys, os, math, json
from mathutils import Vector, Matrix, Quaternion
a = sys.argv[sys.argv.index("--") + 1:]
FBX, TEX, WORK = a[0], a[1], a[2]
SHOTS = a[3] if len(a) > 3 else None
ZONE = a[4] if len(a) > 4 else None
os.makedirs(WORK, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
def U(p): return CONV @ Vector(p)
# 재질별 텍스처 1장이 덮는 길이(m)
UVS = {"SteelDark": 1.0, "Galv": 0.8, "Yellow": 1.0, "Checker": 0.4, "Hazard": 0.4, "PanelLight": 1.2, "PanelDark": 1.2, "DoorBlue": 1.5, "White": 1.0, "Red": 0.5}
OBJS = {}

def obj(name, origin=(0, 0, 0)):
    if name not in OBJS:
        b = bmesh.new(); b.loops.layers.uv.new("UVMap")
        OBJS[name] = dict(bm=b, mats=[], origin=Vector(origin))
    return OBJS[name]
def nb():
    b = bmesh.new(); b.loops.layers.uv.new("UVMap"); return b
def commit(o, b, m, M=None):
    """b: 부품(닫힌 메시). 상자 투영 UV(부품 로컬) → M → 법선 정리 → 물체에 합침"""
    if m not in o["mats"]: o["mats"].append(m)
    idx = o["mats"].index(m); s = 1.0 / UVS.get(m, 1.0)
    uvl = b.loops.layers.uv["UVMap"]
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.normal_update()
    for f in b.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            c = l.vert.co
            uv = (c.z, c.y) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.x, c.y))
            l[uvl].uv = (uv[0] * s, uv[1] * s)
        f.material_index = idx; f.smooth = True
    if M is not None:
        bmesh.ops.transform(b, matrix=M, verts=b.verts)
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
    me = bpy.data.meshes.new("t"); b.to_mesh(me); b.free(); o["bm"].from_mesh(me); bpy.data.meshes.remove(me)
def box(o, m, lo, hi, bev=0.004, M=None):
    lo2 = [min(lo[i], hi[i]) for i in range(3)]; hi2 = [max(lo[i], hi[i]) for i in range(3)]
    sz = [hi2[i] - lo2[i] for i in range(3)]
    b = nb(); bmesh.ops.create_cube(b, size=1.0)
    bmesh.ops.scale(b, vec=sz, verts=b.verts); bmesh.ops.translate(b, vec=[(hi2[i] + lo2[i]) / 2 for i in range(3)], verts=b.verts)
    bev = min(bev, min(sz) * 0.3)
    if bev > 0.0005: bmesh.ops.bevel(b, geom=b.edges[:], offset=bev, segments=1, affect="EDGES", profile=0.5)
    commit(o, b, m, M)
def prism(o, m, pts, axis, t0, t1, M=None):
    """닫힌 윤곽을 축 방향으로 민다. axis x: 점=(y,z), y: (x,z), z: (x,y)"""
    P = {"x": lambda p, t: (t, p[0], p[1]), "y": lambda p, t: (p[0], t, p[1]), "z": lambda p, t: (p[0], p[1], t)}[axis]
    b = nb(); v0 = [b.verts.new(P(p, t0)) for p in pts]; v1 = [b.verts.new(P(p, t1)) for p in pts]; n = len(pts)
    b.faces.new(v0); b.faces.new(list(reversed(v1)))
    for i in range(n): b.faces.new((v0[i], v0[(i + 1) % n], v1[(i + 1) % n], v1[i]))
    commit(o, b, m, M)
def cyl(o, m, p0, p1, r, seg=10, r2=None):
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0
    b = nb(); bmesh.ops.create_cone(b, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=d.length)
    M = Matrix.Translation((p0 + p1) / 2) @ Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    commit(o, b, m, M)
def bar(o, m, p0, p1, w, h, bev=0.003, up=(0, 1, 0)):
    """두 점 사이 각재(단면 w×h)"""
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0; z = d.normalized(); x = Vector(up).cross(z).normalized(); y = z.cross(x)
    M = Matrix.Translation(p0) @ Matrix((x, y, z)).transposed().to_4x4()
    box(o, m, (-w / 2, -h / 2, 0), (w / 2, h / 2, d.length), bev, M)
def torus(o, m, c, axis, R, r, seg=14, sseg=6):
    b = nb(); rings = []
    for i in range(seg):
        a0 = 2 * math.pi * i / seg; ring = []
        for j in range(sseg):
            a1 = 2 * math.pi * j / sseg; rr = R + r * math.cos(a1)
            ring.append(b.verts.new((rr * math.cos(a0), rr * math.sin(a0), r * math.sin(a1))))
        rings.append(ring)
    for i in range(seg):
        A, B = rings[i], rings[(i + 1) % seg]
        for j in range(sseg): b.faces.new((A[j], B[j], B[(j + 1) % sseg], A[(j + 1) % sseg]))
    M = Matrix.Translation(c) @ Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized()).to_matrix().to_4x4()
    commit(o, b, m, M)
def iprof(cx, cy, w, d, tf, tw):
    hw, hd = w / 2, d / 2
    return [(cx - hw, cy - hd), (cx + hw, cy - hd), (cx + hw, cy - hd + tf), (cx + tw / 2, cy - hd + tf), (cx + tw / 2, cy + hd - tf), (cx + hw, cy + hd - tf),
            (cx + hw, cy + hd), (cx - hw, cy + hd), (cx - hw, cy + hd - tf), (cx - tw / 2, cy + hd - tf), (cx - tw / 2, cy - hd + tf), (cx - hw, cy - hd + tf)]
def cprof(y0, y1, z0, fl, t, s=1):
    return [(y0, z0), (y0, z0 + s * fl), (y0 + t, z0 + s * fl), (y0 + t, z0 + s * t), (y1 - t, z0 + s * t), (y1 - t, z0 + s * fl), (y1, z0 + s * fl), (y1, z0)]

SKY = (-9.0, -0.4, 8.6)

# =========================================================== 1. 홀 지붕 철골 + 천창 (옛 Purlin 7 · SkylightRail 6 · SkylightMullion 63)
o = obj("HallRoof")
for x in range(-12, 13, 4):
    prism(o, "SteelDark", iprof(x, 5.8, 0.22, 0.36, 0.022, 0.012), "z", -11.0, 11.0)          # H형강 서까래(옛 보와 같은 자리·단면 크기)
    z = -10.4
    while z < 10.8:
        box(o, "SteelDark", (x - 0.104, 5.642, z - 0.005), (x + 0.104, 5.958, z + 0.005), 0)     # 웨브 보강판
        z += 2.2
    for z0 in (-11.0, 10.978):
        box(o, "SteelDark", (x - 0.16, 5.56, z0), (x + 0.16, 5.995, z0 + 0.022), 0.003)           # 벽 쪽 끝판
        for bx in (-0.12, 0.12):
            for by in (5.60, 5.95):
                zc = z0 + (0.022 if z0 < 0 else 0.0)
                cyl(o, "Galv", (x + bx, by, zc - 0.012), (x + bx, by, zc + 0.012), 0.014, 6)        # 볼트
z = -10.2
while z < 10.9:
    if all(abs(z - s) > 1.25 for s in SKY):
        prism(o, "Galv", cprof(5.80, 5.955, z - 0.03, 0.06, 0.005), "x", -15.0, 15.0)            # C형강 중도리(지붕 판을 받는 가로재)
    z += 1.7
gl = obj("HallSkylightGlass")
for s in SKY:
    for e in (-1, 1):
        zz = s + e * 0.84
        box(o, "SteelDark", (-13.08, 5.89, zz - 0.04), (13.08, 6.24, zz + 0.04), 0.006)          # 천창 턱(긴 변)
        box(o, "Galv", (-13.16, 5.974, s + e * 0.80), (13.16, 5.992, s + e * 0.95), 0)            # 천장 판 마감 후레싱
        xx = e * 13.04
        box(o, "SteelDark", (xx - 0.04, 5.89, s - 0.80), (xx + 0.04, 6.24, s + 0.80), 0.006)     # 턱(짧은 변)
        box(o, "Galv", (e * 13.0, 5.974, s - 0.95), (e * 13.16, 5.992, s + 0.95), 0)
    for k in range(1, 20):
        x = -13 + 1.3 * k
        box(o, "Galv", (x - 0.022, 6.165, s - 0.80), (x + 0.022, 6.235, s + 0.80), 0.004)        # 유리 누름대(T바)
        box(o, "Galv", (x - 0.04, 6.212, s - 0.80), (x + 0.04, 6.222, s + 0.80), 0)
    for k in range(20):
        x = -13 + 0.65 + 1.3 * k
        box(o, "SteelDark", (x - 0.008, 5.93, s - 0.80), (x + 0.008, 5.946, s + 0.80), 0)        # 방범 창살
    for k in range(1, 20):
        x = -13 + 1.3 * k
        box(o, "SteelDark", (x - 0.03, 5.93, s - 0.80), (x + 0.03, 6.0, s + 0.80), 0.004)        # 옛 창살 자리의 굵은 살
    for dz in (-0.4, 0.0, 0.4):
        box(o, "SteelDark", (-13.0, 5.946, s + dz - 0.015), (13.0, 5.953, s + dz + 0.015), 0)
    box(gl, "Glass", (-13.0, 6.198, s - 0.80), (13.0, 6.204, s + 0.80), 0)

# =========================================================== 2. 사무동 천장 등 6개 + 벽등 5개
o = obj("AnnexFixtures"); df = obj("AnnexTrofferDiffuser"); ln = obj("AnnexWallLampLens")
for (cx, cz) in ((-11, 17.1), (-3.3, 17.1), (3, 17.1), (-12, 12.9), (-5.5, 12.9), (0.5, 12.9)):
    for e in (-1, 1):
        box(o, "White", (cx - 0.63, 3.452, cz + e * 0.31 - 0.02), (cx + 0.63, 3.5, cz + e * 0.31 + 0.02), 0.004)
        box(o, "White", (cx + e * 0.61 - 0.02, 3.452, cz - 0.29), (cx + e * 0.61 + 0.02, 3.5, cz + 0.29), 0.004)
        for e2 in (-1, 1): cyl(o, "Galv", (cx + e * 0.61, 3.449, cz + e2 * 0.31), (cx + e * 0.61, 3.453, cz + e2 * 0.31), 0.006, 6)
    box(o, "White", (cx - 0.008, 3.456, cz - 0.29), (cx + 0.008, 3.47, cz + 0.29), 0.002)
    box(o, "White", (cx - 0.59, 3.49, cz - 0.29), (cx + 0.59, 3.5, cz + 0.29), 0)
    box(df, "USE_AnnexLightPanel", (cx - 0.59, 3.468, cz - 0.29), (cx + 0.59, 3.476, cz + 0.29), 0)
for (px, py, pz) in ((-11, 2.7, 19.43), (-3.3, 2.7, 19.43), (-8, 2.7, 12.07), (1, 2.7, 12.07), (10.5, 3.0, 19.43)):
    wz = 19.5 if pz > 15 else 12.0; s = -1 if pz > 15 else 1
    Z = lambda d: wz + s * d
    box(o, "Galv", (px - 0.33, py - 0.065, Z(0)), (px + 0.33, py + 0.065, Z(0.01)), 0.003)
    box(o, "SteelDark", (px - 0.30, py - 0.01, Z(0.01)), (px + 0.30, py + 0.05, Z(0.105)), 0.008)
    box(ln, "USE_WorkLight", (px - 0.285, py - 0.045, Z(0.02)), (px + 0.285, py - 0.008, Z(0.095)), 0.012)
    for e in (-1, 1):
        box(o, "SteelDark", (px + e * 0.30, py - 0.05, Z(0.01)), (px + e * 0.318, py + 0.055, Z(0.11)), 0.003)
    cyl(o, "Galv", (px + 0.18, py + 0.05, Z(0.03)), (px + 0.18, 3.5, Z(0.03)), 0.011, 8)
    box(o, "Galv", (px + 0.155, 3.12, Z(0)), (px + 0.205, 3.15, Z(0.045)), 0.002)

# =========================================================== 3. 홀 남·북 벽 배관 + 받침(옛 Pipe 4 · PipeBracket 26)
o = obj("HallPipes")
for s in (1, -1):
    wf = s * 11.0; zy = s * 10.84; zg = s * 10.87
    cyl(o, "Yellow", (-15, 5.25, zy), (15, 5.25, zy), 0.07, 12); cyl(o, "Galv", (-15, 5.52, zg), (15, 5.52, zg), 0.045, 10)
    for e in (-1, 1):
        cyl(o, "SteelDark", (e * 14.97, 5.25, zy), (e * 15.0, 5.25, zy), 0.12, 12); cyl(o, "SteelDark", (e * 14.97, 5.52, zg), (e * 15.0, 5.52, zg), 0.085, 10)
    for x in (-9.6, -3.1, 3.4, 9.9):                                                                    # 플랜지 이음
        cyl(o, "Yellow", (x - 0.024, 5.25, zy), (x + 0.024, 5.25, zy), 0.115, 12)
        for k in range(6):
            an = k * math.pi / 3 + 0.3
            cyl(o, "Galv", (x - 0.036, 5.25 + 0.092 * math.cos(an), zy + 0.092 * math.sin(an)), (x + 0.036, 5.25 + 0.092 * math.cos(an), zy + 0.092 * math.sin(an)), 0.009, 6)
    for x in (-12.2, -6.1, 0.2, 6.3, 12.4):
        cyl(o, "SteelDark", (x - 0.04, 5.52, zg), (x + 0.04, 5.52, zg), 0.056, 10)                     # 커플링
    vx = 5.2 if s > 0 else -7.3                                                                         # 게이트 밸브 + 붉은 손잡이
    cyl(o, "Yellow", (vx - 0.09, 5.25, zy), (vx + 0.09, 5.25, zy), 0.092, 12)
    cyl(o, "Yellow", (vx, 5.25, zy), (vx, 5.25, zy - s * 0.2), 0.03, 8)
    cyl(o, "Galv", (vx, 5.25, zy - s * 0.2), (vx, 5.25, zy - s * 0.275), 0.01, 6)
    zw = zy - s * 0.26
    torus(o, "Red", (vx, 5.25, zw), (0, 0, 1), 0.085, 0.011, 14, 6)
    box(o, "Red", (vx - 0.085, 5.244, zw - 0.006), (vx + 0.085, 5.256, zw + 0.006), 0)
    box(o, "Red", (vx - 0.006, 5.165, zw - 0.006), (vx + 0.006, 5.335, zw + 0.006), 0)
    for k in range(13):
        x = -14.6 + k * (29.2 / 12)
        box(o, "SteelDark", (x - 0.04, 5.08, wf), (x + 0.04, 5.68, wf - s * 0.012), 0.003)
        box(o, "SteelDark", (x - 0.025, 5.13, wf), (x + 0.025, 5.18, s * 10.72), 0.003)
        box(o, "SteelDark", (x - 0.025, 5.425, wf), (x + 0.025, 5.475, s * 10.79), 0.003)
        prism(o, "SteelDark", [(5.13, wf), (5.13, wf - s * 0.2), (4.96, wf)], "x", x - 0.004, x + 0.004)
        for (zc, hw, y0, y1) in ((zy, 0.077, 5.18, 5.332), (zg, 0.052, 5.475, 5.577)):
            box(o, "Galv", (x - 0.01, y0, zc - hw - 0.008), (x + 0.01, y1, zc - hw), 0)
            box(o, "Galv", (x - 0.01, y0, zc + hw), (x + 0.01, y1, zc + hw + 0.008), 0)
            box(o, "Galv", (x - 0.01, y1 - 0.008, zc - hw - 0.008), (x + 0.01, y1, zc + hw + 0.008), 0)

# =========================================================== 4. 구역 표지 틀·매다는 줄(옛 Frame 3 · Chain 6). 글자 면(Face)은 그대로 쓴다
o = obj("HallZoneSignFrames")
for (cx, cz) in ((-6.5, 3.2), (1.6, -2.6), (12.4, 3.6)):
    cy = 4.0
    box(o, "SteelDark", (cx - 0.93, cy - 0.48, cz - 0.016), (cx + 0.93, cy + 0.48, cz + 0.016), 0.003)
    for e in (-1, 1):
        box(o, "SteelDark", (cx - 0.955, cy + e * 0.475 - 0.025, cz - 0.032), (cx + 0.955, cy + e * 0.475 + 0.025, cz + 0.032), 0.006)
        box(o, "SteelDark", (cx + e * 0.93 - 0.025, cy - 0.45, cz - 0.032), (cx + e * 0.93 + 0.025, cy + 0.45, cz + 0.032), 0.006)
        hx = cx + e * 0.75
        box(o, "Galv", (hx - 0.03, cy + 0.50, cz - 0.02), (hx + 0.03, cy + 0.512, cz + 0.02), 0.002)       # 고리 받침
        cyl(o, "Galv", (hx, cy + 0.512, cz), (hx, cy + 0.56, cz), 0.007, 6)
        cyl(o, "Galv", (hx, cy + 0.56, cz), (hx, 5.985, cz), 0.004, 6)                                    # 와이어
        cyl(o, "Galv", (hx, cy + 0.70, cz), (hx, cy + 0.82, cz), 0.011, 8)                                # 턴버클
        box(o, "Galv", (hx - 0.04, 5.985, cz - 0.04), (hx + 0.04, 6.0, cz + 0.04), 0.003)                 # 천장 고정판

# =========================================================== 5. 캣워크 끝 발판 2 · 기둥 5 · 경사로 2(옛 Deck_W/E, Support 5, Ramp_W/E + Stringer 4 + Cleat 32)
o = obj("CatwalkParts")
for cx in (-13.0, 14.0):
    box(o, "Checker", (cx - 1.0, 3.19, -11.0), (cx + 1.0, 3.2, -9.2), 0.002)
    box(o, "Yellow", (cx - 1.0, 3.05, -9.26), (cx + 1.0, 3.19, -9.2), 0.006)                              # 경사로 쪽 앞턱
    box(o, "SteelDark", (cx - 1.0, 3.05, -11.0), (cx - 0.94, 3.19, -9.26), 0.005)
    box(o, "SteelDark", (cx + 0.94, 3.05, -11.0), (cx + 1.0, 3.19, -9.26), 0.005)
    for dx in (-0.5, 0.0, 0.5):
        box(o, "SteelDark", (cx + dx - 0.025, 3.07, -11.0), (cx + dx + 0.025, 3.19, -9.26), 0.003)
    for dx in (-0.8, 0.8):                                                                                 # 벽 까치발
        prism(o, "SteelDark", [(3.05, -11.0), (3.05, -9.9), (2.3, -11.0)], "x", cx + dx - 0.006, cx + dx + 0.006)
        bar(o, "SteelDark", (cx + dx, 2.3, -10.99), (cx + dx, 3.05, -9.9), 0.05, 0.012, 0.002, up=(1, 0, 0))
        box(o, "SteelDark", (cx + dx - 0.05, 2.2, -11.0), (cx + dx + 0.05, 3.05, -10.988), 0.002)
for x in (-11.0, -5.0, 1.0, 7.0, 13.0):
    zc = -9.925
    prism(o, "Hazard", iprof(x, zc, 0.15, 0.15, 0.012, 0.008), "y", 0.016, 1.0)                           # H형강 기둥(아래 1 m 경고 빗금)
    prism(o, "SteelDark", iprof(x, zc, 0.15, 0.15, 0.012, 0.008), "y", 1.0, 3.03)
    box(o, "SteelDark", (x - 0.16, 0.0, zc - 0.16), (x + 0.16, 0.016, zc + 0.16), 0.003)
    box(o, "SteelDark", (x - 0.13, 3.03, zc - 0.13), (x + 0.13, 3.05, zc + 0.13), 0.003)
    for ex in (-1, 1):
        for ez in (-1, 1):
            cyl(o, "Galv", (x + ex * 0.12, 0.016, zc + ez * 0.12), (x + ex * 0.12, 0.045, zc + ez * 0.12), 0.014, 6)
        bar(o, "SteelDark", (x + ex * 0.07, 2.35, zc), (x + ex * 0.72, 3.03, zc), 0.05, 0.05, 0.004, up=(0, 0, 1))   # 가새
        box(o, "SteelDark", (x + ex * 0.075, 2.26, zc - 0.045), (x + ex * 0.087, 2.44, zc + 0.045), 0.002)
RQ = Quaternion((0.0, 0.0, 0.97529, 0.22095))    # (w, x, y, z) — 씬의 Ramp_W/E 회전
for cx in (-13.0, 14.0):
    M = Matrix.Translation((cx, 1.5323, -5.8823)) @ RQ.to_matrix().to_4x4()
    Lh = 3.7125
    box(o, "Checker", (-0.99, 0.063, -Lh), (0.99, 0.075, Lh), 0.002, M)                                   # 무늬 강판(윗면 = 옛 충돌 상자 윗면)
    for e in (-1, 1):
        box(o, "Yellow", (e * 0.99, -0.175, -Lh), (e * 1.06, 0.105, Lh), 0.006, M)                        # 옆 보(안전 노랑)
        box(o, "Yellow", (e * 0.94, -0.175, -Lh), (e * 0.99, -0.160, Lh), 0.002, M)
    zk = -3.4
    while zk < 3.45:
        box(o, "SteelDark", (-0.99, -0.03, zk - 0.025), (0.99, 0.063, zk + 0.025), 0.003, M)             # 가로 받침
        zk += 0.85
    for i in range(16):
        zl = -3.451 + 0.45 * i
        box(o, "Galv", (-0.92, 0.075, zl - 0.016), (0.92, 0.088, zl + 0.016), 0.003, M)                   # 미끄럼 막이
    box(o, "Checker", (cx - 0.99, 0.0, -2.62), (cx + 0.99, 0.012, -2.36), 0.003)                          # 바닥 이음판
    box(o, "Galv", (cx - 0.99, 3.2, -9.34), (cx + 0.99, 3.207, -9.14), 0.002)                             # 위 이음판

# =========================================================== 6. 보안문 2개: 문짝(움직임) · 문틀 · 경고등
def leaf(name, center, W, H, R):
    o = obj(name, origin=center); M = Matrix.Translation(center) @ R
    hw, hh = W / 2, H / 2; top = hh - 0.02
    B = lambda m, lo, hi, bev=0.004: box(o, m, lo, hi, bev, M)
    B("DoorBlue", (-hw + 0.004, -hh + 0.004, -0.04), (hw - 0.004, top - 0.002, 0.04))
    for e in (-1, 1): B("DoorBlue", (e * (hw - 0.11), -hh + 0.002, -0.058), (e * (hw - 0.002), top, 0.058), 0.006)
    B("DoorBlue", (-hw + 0.11, top - 0.12, -0.056), (hw - 0.11, top, 0.056), 0.006)
    B("Hazard", (-hw + 0.11, -hh + 0.002, -0.056), (hw - 0.11, -hh + 0.30, 0.056), 0.006)
    B("DoorBlue", (-hw + 0.11, 0.10, -0.054), (hw - 0.11, 0.20, 0.054), 0.006)
    for yk in (-hh + 0.52, -hh + 0.80, -hh + 1.08, 0.42, 0.68, 0.94):
        if yk < top - 0.2 and not (0.02 < yk < 0.28): B("DoorBlue", (-hw + 0.28, yk - 0.02, -0.05), (hw - 0.2, yk + 0.02, 0.05), 0.008)
    B("Galv", (-hw + 0.15, -0.28, -0.0595), (-hw + 0.23, 0.06, 0.0595), 0.003)                          # 손잡이 판
    B("SteelDark", (-hw + 0.165, -0.22, -0.0598), (-hw + 0.215, 0.0, 0.0598), 0.01)
    B("SteelDark", (-hw + 0.13, -0.50, -0.0595), (-hw + 0.25, -0.36, 0.0595), 0.004)                     # 잠금 상자
    B("Yellow", (-0.22, top - 0.36, -0.047), (0.22, top - 0.22, 0.047), 0.003)                            # 경고 명판(글자 없음)
    for e in (-1, 1):
        for yb in (-hh + 0.06, 0.0, top - 0.06):
            cyl(o, "Galv", M @ Vector((e * (hw - 0.055), yb, -0.0598)), M @ Vector((e * (hw - 0.055), yb, 0.0598)), 0.012, 6)
def frame(o, lens, F, hw, H, lamp_y):
    """문틀 로컬 (u 문 너비, y, t 벽 두께 방향: -t = 경고등이 달린 쪽)"""
    B = lambda m, lo, hi, bev=0.004: box(o, m, lo, hi, bev, F)
    for (t0, t1, tp) in ((-0.528, -0.5, -0.533), (0.5, 0.528, 0.533)):
        B("SteelDark", (-hw - 0.12, 0, t0), (-hw, H + 0.12, t1), 0.006); B("SteelDark", (hw, 0, t0), (hw + 0.12, H + 0.12, t1), 0.006)
        B("SteelDark", (-hw, H, t0), (hw, H + 0.12, t1), 0.006)
        B("Hazard", (-hw - 0.112, 0.0, t0), (-hw - 0.008, 1.0, tp), 0.002); B("Hazard", (hw + 0.008, 0.0, t0), (hw + 0.112, 1.0, tp), 0.002)
    B("SteelDark", (-hw, 0, -0.5), (-hw + 0.016, H, 0.5), 0.003)                                          # 닫히는 쪽 문설주
    for (t0, t1) in ((-0.09, -0.072), (0.072, 0.09)): B("Galv", (-hw + 0.016, 0, t0), (-hw + 0.036, H - 0.016, t1), 0.003)
    for (t0, t1) in ((-0.5, -0.075), (0.075, 0.5)):
        B("SteelDark", (hw - 0.016, 0, t0), (hw, H, t1), 0.003)                                           # 문이 들어가는 쪽(가운데 틈)
        B("SteelDark", (-hw, H - 0.016, t0), (hw, H, t1), 0.003)                                          # 위틀
    B("Galv", (-hw, 0, -0.5), (hw, 0.005, 0.5), 0.002)                                                    # 문지방
    B("SteelDark", (-hw, 0.005, -0.02), (hw, 0.012, 0.02), 0.002)                                         # 바닥 길잡이
    B("SteelDark", (-0.13, lamp_y - 0.06, -0.537), (0.13, lamp_y + 0.06, -0.5), 0.006)                    # 경고등 받침
    for k in (-1, 1): B("Galv", (k * 0.095 - 0.005, lamp_y - 0.046, -0.607), (k * 0.095 + 0.005, lamp_y + 0.046, -0.537), 0.002)
    B("Galv", (-0.1, lamp_y - 0.005, -0.611), (0.1, lamp_y + 0.005, -0.603), 0.002)
    box(lens, "USE_DoorLamp", (-0.08, lamp_y - 0.035, -0.60), (0.08, lamp_y + 0.035, -0.537), 0.012, F)
R0 = Matrix.Identity(4)
# 옆문(벽이 z 방향): (u, y, t) → (t, y, u). +u(문이 들어가는 쪽) = +z = 서버실 서쪽 벽 속. 옛 설정(-z)은 열린 문짝이 홀 벽을 뚫고 0.75 m 나왔다 → 편집기 스크립트가 openOffset도 +z로 바꾼다
RS = Matrix(((0, 0, 1, 0), (0, 1, 0, 0), (1, 0, 0, 0), (0, 0, 0, 1)))
leaf("SecDoorLeaf_Front", (10.0, 1.3, 11.5), 2.0, 2.6, R0)
leaf("SecDoorLeaf_Side", (5.5, 1.2, 12.9), 1.8, 2.4, RS)
fo = obj("SecDoorFrames")
frame(fo, obj("SecDoorLampLens_Front"), Matrix.Translation((10.0, 0, 11.5)) @ R0, 1.0, 2.6, 2.75)
frame(fo, obj("SecDoorLampLens_Side"), Matrix.Translation((5.5, 0, 12.9)) @ RS, 0.9, 2.4, 2.55)

# =========================================================== 7. 서버실 벽 패널(골판 벽 위에 덧댐: 10 mm)
o = obj("ServerRoomWalls")
def lining(p0, u, n, L, openings=()):
    F = Matrix(((u[0], 0, n[0], p0[0]), (0, 1, 0, 0), (u[2], 0, n[2], p0[2]), (0, 0, 0, 1)))
    B = lambda m, lo, hi, bev=0.003: box(o, m, lo, hi, bev, F)
    cuts = sorted({0.0, L, *[v for op in openings for v in op[:2]]})
    for a0, a1 in zip(cuts, cuts[1:]):
        op = next((q for q in openings if q[0] <= a0 + 1e-6 and a1 <= q[1] + 1e-6), None)
        if op:
            h = op[2]
            B("SteelDark", (a0, h, 0), (a1, 3.5, 0.004), 0)
            B("PanelLight", (a0 + 0.004, h + 0.07, 0.004), (a1 - 0.004, 3.36, 0.010))
            B("SteelDark", (a0 - (0.07 if a0 > 0.01 else 0), h, 0), (a1 + (0.07 if a1 < L - 0.01 else 0), h + 0.07, 0.02), 0.004)
            if a0 > 0.01: B("SteelDark", (a0 - 0.07, 0, 0), (a0, h, 0.02), 0.004)
            if a1 < L - 0.01: B("SteelDark", (a1, 0, 0), (a1 + 0.07, h, 0.02), 0.004)
        else:
            B("SteelDark", (a0, 0, 0), (a1, 3.5, 0.004), 0)
            nm = max(1, round((a1 - a0) / 0.9)); w = (a1 - a0) / nm
            for k in range(nm):
                b0 = a0 + k * w + 0.004; b1 = a0 + (k + 1) * w - 0.004
                B("PanelDark", (b0, 0.10, 0.004), (b1, 0.90, 0.010))
                B("PanelLight", (b0, 0.94, 0.004), (b1, 2.196, 0.010)); B("PanelLight", (b0, 2.204, 0.004), (b1, 3.36, 0.010))
            B("Galv", (a0, 0, 0), (a1, 0.10, 0.016), 0.004); B("Galv", (a0, 0.90, 0), (a1, 0.94, 0.014), 0.004)
        B("SteelDark", (a0, 3.36, 0), (a1, 3.5, 0.03), 0.005)                                             # 천장 쪽 케이블 덕트 띠
lining((6, 0, 12), (1, 0, 0), (0, 0, 1), 9.0, [(3.0, 5.0, 2.6)])               # 남쪽 벽(홀 쪽 보안문)
lining((15, 0, 12), (0, 0, 1), (-1, 0, 0), 7.5)                                # 동쪽 벽
lining((6, 0, 19.5), (1, 0, 0), (0, 0, -1), 9.0)                               # 북쪽 벽
lining((6, 0, 12), (0, 0, 1), (1, 0, 0), 7.5, [(0.0, 1.8, 2.4), (6.0, 7.2, 1.35)])   # 서쪽 벽(옆문 · 덕트 환풍기)

def wallF(p0, u, n): return Matrix(((u[0], 0, n[0], p0[0]), (0, 1, 0, 0), (u[2], 0, n[2], p0[2]), (0, 0, 0, 1)))
def vent(F, ac):
    """아랫단 환기 그릴(틀 + 미늘 6장)"""
    box(o, "Galv", (ac - 0.27, 0.22, 0.010), (ac + 0.27, 0.68, 0.016), 0.003, F)
    box(o, "SteelDark", (ac - 0.24, 0.25, 0.010), (ac + 0.24, 0.65, 0.0175), 0, F)
    for k in range(6):
        y0 = 0.262 + k * 0.064
        bar(o, "Galv", F @ Vector((ac - 0.24, y0, 0.016)), F @ Vector((ac + 0.24, y0, 0.016)), 0.006, 0.05, 0.001, up=(F @ Vector((0, 0.5, 1, 0))).xyz)
FS = wallF((6, 0, 12), (1, 0, 0), (0, 0, 1)); FE = wallF((15, 0, 12), (0, 0, 1), (-1, 0, 0)); FN = wallF((6, 0, 19.5), (1, 0, 0), (0, 0, -1))
vent(FS, 1.5); vent(FS, 7.5); vent(FE, 6.09); vent(FN, 7.5)
for (x0, x1, z0, z1) in ((14.972, 15.0, 12.0, 12.028), (14.972, 15.0, 19.472, 19.5), (6.0, 6.028, 19.472, 19.5)):
    box(o, "Galv", (x0, 0.0, z0), (x1, 3.36, z1), 0.004)                                                  # 모서리 몰딩
box(o, "SteelDark", (4.55, 0.94, 0.010), (4.67, 3.36, 0.055), 0.006, FN)                                # 북쪽 벽 케이블 세로 덕트
for yk in (1.3, 2.1, 2.9): box(o, "Galv", (4.53, yk - 0.02, 0.010), (4.69, yk + 0.02, 0.058), 0.003, FN)

# =========================================================== 8. 홀 칸막이 3개: 윗덮개 + 끝 모서리 보호대
o = obj("HallPartitionTrim")
for (cz, ln_, free) in ((-8.5, 5.0, (1,)), (-2.0, 4.0, (-1, 1)), (8.0, 6.0, (-1,))):
    z0, z1 = cz - ln_ / 2, cz + ln_ / 2
    box(o, "Galv", (0.47, 3.0, z0 - 0.03), (1.53, 3.032, z1 + 0.03), 0.006)
    for (xa, xb) in ((0.47, 0.482), (1.518, 1.53)): box(o, "Galv", (xa, 2.95, z0 - 0.03), (xb, 3.0, z1 + 0.03), 0.002)
    for e in free:
        ze = z1 if e > 0 else z0
        box(o, "Galv", (0.47, 2.95, ze + e * 0.018), (1.53, 3.0, ze + e * 0.03), 0.002)
        for (xc, dx) in ((0.5, -1), (1.5, 1)):
            box(o, "Hazard", (xc, 0.0, ze - e * 0.10), (xc + dx * 0.008, 1.2, ze + e * 0.008), 0.002)
            box(o, "Hazard", (xc - dx * 0.10, 0.0, ze), (xc + dx * 0.008, 1.2, ze + e * 0.008), 0.002)

# 축 확인 상자: 원점 Unity (1,2,3), 메시 (1,2,3)~(1.1,2.2,3.3)
box(obj("AxisProbe", origin=(1, 2, 3)), "SteelDark", (1, 2, 3), (1.1, 2.2, 3.3), 0)

# =========================================================== 물체 만들기
def get_mat(name):
    m = bpy.data.materials.get("BgInt_" + name)
    if m: return m
    m = bpy.data.materials.new("BgInt_" + name); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b.outputs[0], out.inputs[0])
    bc = f"{TEX}/BgInt_{name}_BaseColor.png"
    if os.path.exists(bc):
        def img(fn, nc):
            n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{TEX}/BgInt_{name}_{fn}.png")
            if nc: n.image.colorspace_settings.name = "Non-Color"; n.image.alpha_mode = "CHANNEL_PACKED"
            return n
        tb = img("BaseColor", False); tm = img("Mask", True); tn = img("Normal", True)
        sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(tm.outputs[0], sep.inputs[0])
        nt.links.new(tb.outputs[0], b.inputs["Base Color"]); nt.links.new(sep.outputs[0], b.inputs["Metallic"])
        inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
        nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
        nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
    elif name == "Glass":
        b.inputs["Base Color"].default_value = (0.6, 0.75, 0.8, 1); b.inputs["Transmission Weight"].default_value = 1.0; b.inputs["Roughness"].default_value = 0.08
    elif name.startswith("USE_"):
        c = {"USE_AnnexLightPanel": ((0.92, 0.96, 1, 1), 6.0), "USE_WorkLight": ((1, 0.86, 0.62, 1), 8.0), "USE_DoorLamp": ((1, 0.12, 0.08, 1), 10.0)}[name]
        b.inputs["Base Color"].default_value = c[0]; b.inputs["Emission Color"].default_value = c[0]; b.inputs["Emission Strength"].default_value = c[1]
    return m
report = {}; total = 0
for name, d in OBJS.items():
    b = d["bm"]
    bmesh.ops.transform(b, matrix=CONV, verts=b.verts)
    bmesh.ops.reverse_faces(b, faces=b.faces)                    # CONV는 거울 변환
    og = U(d["origin"])
    bmesh.ops.translate(b, vec=-og, verts=b.verts)
    me = bpy.data.meshes.new(name); b.to_mesh(me); b.free()
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob); ob.location = og
    for m in d["mats"]: me.materials.append(get_mat(m))
    me.set_sharp_from_angle(angle=math.radians(50))
    tri = ob.modifiers.new("tri", "TRIANGULATE"); tri.quad_method = "BEAUTY"; tri.ngon_method = "BEAUTY"; tri.keep_custom_normals = False
    wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL"); wn.keep_sharp = True; wn.weight = 100; wn.mode = "FACE_AREA"
    dg = bpy.context.evaluated_depsgraph_get(); ev = ob.evaluated_get(dg); em = ev.to_mesh()
    n = len(em.polygons); ev.to_mesh_clear()
    report[name] = dict(tris=n, mats=["BgInt_" + m for m in d["mats"]], origin=[round(v, 4) for v in d["origin"]])
    if name != "AxisProbe": total += n
report["_total_tris"] = total
print("[interior] " + " | ".join(f"{k} {v['tris']}" for k, v in report.items() if k[0] != "_") + f" | 합계 {total}")
json.dump(report, open(os.path.join(WORK, "interior_kit_info.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
os.makedirs(os.path.dirname(FBX), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "interior_kit.blend"))
print("[interior] FBX", FBX)

# =========================================================== 확인 사진(밤 조명 흉내). 씬의 벽·엄폐물 상자를 회색 덩어리로 세워 자리를 본다
if SHOTS:
    os.makedirs(SHOTS, exist_ok=True)
    def flat(name, c, rough=0.7, metal=0.0, emis=0.0):
        m = bpy.data.materials.new(name); m.use_nodes = True; bs = m.node_tree.nodes["Principled BSDF"]
        bs.inputs["Base Color"].default_value = (*c, 1); bs.inputs["Roughness"].default_value = rough; bs.inputs["Metallic"].default_value = metal
        if emis > 0: bs.inputs["Emission Color"].default_value = (*c, 1); bs.inputs["Emission Strength"].default_value = emis
        return m
    CM = {"wall": flat("c_wall", (0.07, 0.085, 0.11), 0.55, 0.4), "floor": flat("c_floor", (0.23, 0.23, 0.22), 0.8), "ceil": flat("c_ceil", (0.035, 0.04, 0.05), 0.6, 0.3),
          "tile": flat("c_tile", (0.5, 0.5, 0.49), 0.9), "crate": flat("c_crate", (0.25, 0.17, 0.09), 0.8), "shelf": flat("c_shelf", (0.4, 0.1, 0.05), 0.6),
          "deck": flat("c_deck", (0.1, 0.1, 0.11), 0.5, 0.7), "sign": flat("c_sign", (0.8, 0.6, 0.05), 0.6, 0, 0.6), "plaster": flat("c_plaster", (0.45, 0.46, 0.45), 0.85)}
    def cbox(lo, hi, mat):
        bpy.ops.mesh.primitive_cube_add(size=1.0); ob = bpy.context.active_object
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]; s = [abs(hi[i] - lo[i]) for i in range(3)]
        ob.location = U(c); ob.scale = (s[0], s[2], s[1]); ob.data.materials.append(CM[mat]); ob.name = "_ctx"; return ob
    cbox((-16, -0.3, -12), (16, 0, 20.5), "floor")
    zs = -12.0
    for s in SKY:
        cbox((-16, 6.0, zs), (16, 6.1, s - 0.8), "ceil"); cbox((-16, 6.0, s - 0.8), (-13, 6.1, s + 0.8), "ceil"); cbox((13, 6.0, s - 0.8), (16, 6.1, s + 0.8), "ceil"); zs = s + 0.8
    cbox((-16, 6.0, zs), (16, 6.1, 11.5), "ceil")
    cbox((-16, 3.5, 11.5), (16, 3.6, 20.5), "tile")
    if ZONE and os.path.exists(ZONE):
        for d in json.load(open(ZONE, encoding="utf-8")):
            if not d.get("active") or d.get("mesh") != "Cube" or abs(d["yaw"]) > 0.5: continue
            p, s_ = d["pos"], d["scale"]; nm = d["path"]
            if nm.startswith("Level/Walls/") and "Bound" not in nm:
                annex = p[2] > 12.2 and p[0] < 5.2
                cbox([p[i] - s_[i] / 2 for i in range(3)], [p[i] + s_[i] / 2 for i in range(3)], "plaster" if annex else "wall")
            elif nm.startswith("Level/Cover/") and d["depth"] == 1:
                cbox([p[i] - s_[i] / 2 for i in range(3)], [p[i] + s_[i] / 2 for i in range(3)], "shelf" if "Shelf" in nm else "crate")
            elif nm in ("Level/Catwalk/Deck",):
                cbox([p[i] - s_[i] / 2 for i in range(3)], [p[i] + s_[i] / 2 for i in range(3)], "deck")
            elif nm.startswith("Level/Catwalk/RailPost") or nm in ("Level/Catwalk/Rail_Top", "Level/Catwalk/Rail_Mid"):
                cbox([p[i] - s_[i] / 2 for i in range(3)], [p[i] + s_[i] / 2 for i in range(3)], "deck")
    for (cx, cz) in ((-6.5, 3.2), (1.6, -2.6), (12.4, 3.6)): cbox((cx - 0.9, 3.55, cz - 0.022), (cx + 0.9, 4.45, cz + 0.022), "sign")
    sc.render.engine = "CYCLES"; sc.cycles.samples = 72; sc.cycles.use_denoising = True; sc.render.resolution_x = 1280; sc.render.resolution_y = 720
    try:
        pr = bpy.context.preferences.addons["cycles"].preferences
        for t in ("OPTIX", "CUDA"):
            try:
                pr.compute_device_type = t; pr.get_devices()
                if any(d.type == t for d in pr.devices):
                    for d in pr.devices: d.use = True
                    sc.cycles.device = "GPU"; print("[interior] GPU", t); break
            except Exception: pass
    except Exception as e: print("[interior] CPU 렌더", e)
    try: sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception: pass
    sc.view_settings.exposure = 0.6
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.012, 0.018, 0.035, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    def lamp(kind, pos, energy, colr, tgt=None, size=0.3, spot=None):
        l = bpy.data.lights.new("l", kind); l.energy = energy; l.color = colr
        if kind == "AREA": l.size = size
        if kind == "SPOT": l.spot_size = math.radians(spot or 110); l.spot_blend = 0.5; l.shadow_soft_size = 0.15
        if kind == "POINT": l.shadow_soft_size = 0.1
        if kind == "SUN": l.angle = math.radians(1.5)
        ob = bpy.data.objects.new("l", l); sc.collection.objects.link(ob); ob.location = U(pos)
        if tgt is not None: ob.rotation_euler = (U(tgt) - U(pos)).to_track_quat("-Z", "Y").to_euler()
        return ob
    lamp("SUN", (0, 30, 0), 1.6, (0.55, 0.68, 1.0), tgt=(-6, 0, 9))                                   # 달빛(천창으로 든다)
    for (x, z) in ((-10, -4), (-2, -4), (6, -4), (13, -4), (-10, 5), (-2, 5), (6, 5), (13, 5)):
        lamp("SPOT", (x, 5.4, z), 900, (1.0, 0.84, 0.62), tgt=(x, 0, z), spot=120)                    # 홀 작업등
    for (cx, cz) in ((-11, 17.1), (-3.3, 17.1), (3, 17.1), (-12, 12.9), (-5.5, 12.9), (0.5, 12.9)):
        lamp("AREA", (cx, 3.44, cz), 55, (0.92, 0.96, 1.0), tgt=(cx, 0, cz), size=0.6)
    for (x, z) in ((-10.5, -6.0), (12.0, -6.0), (-13.0, -9.5), (1.0, -8.0)): lamp("POINT", (x, 2.6, z), 60, (1.0, 0.86, 0.66))   # 캣워크 아래 보조등(사진용)
    lamp("POINT", (10.5, 4.6, 8.6), 90, (1.0, 0.86, 0.66))                                             # 배관·표지 보조등(사진용)
    lamp("POINT", (10.5, 2.8, 19.0), 30, (0.7, 0.85, 1.0)); lamp("POINT", (9.5, 2.9, 14.0), 22, (0.6, 0.75, 1.0)); lamp("POINT", (12.5, 1.6, 16.5), 10, (1.0, 0.2, 0.12))
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.clip_start = 0.05
    def shot(tag, pos, tgt, lens=22, exp=0.6):
        sc.view_settings.exposure = exp
        cam.data.lens = lens; cam.location = U(pos); cam.rotation_euler = (U(tgt) - U(pos)).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = f"{SHOTS}/interior_{tag}.png"; bpy.ops.render.render(write_still=True); print("[interior] 사진", tag)
    only = a[5].split(",") if len(a) > 5 else None
    S = [("01_hall_roof", (-6.3, 1.7, 5.4), (4, 5.7, -5), 18, 1.2), ("02_catwalk_ramp", (-11.2, 1.6, -0.3), (-13.0, 2.1, -8.0), 20, 1.6),
         ("03_server_room", (13.8, 1.75, 18.6), (7.6, 1.35, 12.6), 18, 1.4), ("04_secdoor_hall", (8.4, 1.6, 7.6), (10.0, 1.45, 11.5), 24, 0.9),
         ("05_annex_corridor", (-8.5, 1.6, 13.0), (4.5, 2.2, 13.0), 20, 0.4), ("06_pipes_sign", (8.6, 4.3, 5.6), (11.6, 4.7, 10.9), 24, 2.2),
         ("07_partition", (-3.2, 1.6, -3.8), (1.0, 1.3, -0.6), 24, 0.8), ("08_skylight_up", (-2.6, 1.7, 0.6), (-1.0, 6.0, -0.5), 20, 1.8),
         ("09_ramp_side", (-11.3, 1.2, -10.4), (-13.3, 2.3, -6.5), 18, 1.8), ("10_server_door_in", (11.5, 1.6, 15.5), (8.0, 1.3, 12.0), 22, 1.5)]
    for t in S:
        if only is None or any(t[0].startswith(k) for k in only): shot(*t)
