# 결말 장면 병원 복도 키트(2026-12-15): 중환자실 앞 복도 24 × 3.4 × 2.9 m 한 벌. Blender 5.2
#   blender -b --factory-startup --python build_hospital.py -- <out.fbx> <텍스처 폴더> <작업 폴더(atlas.json · .blend)> [<사진 폴더> [사진 이름,…]]
# 좌표는 복도 로컬(Unity: x 가로, y 위, z 복도 방향. 0 = 입구, 24 = 중환자실 문)로 짓고 마지막에 Blender로 바꾼다: (bx, by, bz) = (-x, -z, y)
# → Unity에서 FBX를 복도 뿌리 아래 원점 · 회전 0 · 크기 1로 놓으면 EndingCinematics.BuildHospital의 자리와 그대로 맞는다. AxisProbe(1,2,3)로 확인.
# 병실 문 · 대기 의자는 VARCO 3D로 뽑은 GLB(varco/door_ward.glb · bench3.glb)를 다듬어 넣는다(varco_clean.py). GLB나 그 텍스처가 없으면 직접 만든 모양으로 대신한다.
# 물체 이름 약속(코드가 찾는다): LampLens_0~4(형광등 관), IcuGlow_L/R(중환자실 문 창 불빛), Shell(그림자를 드리우는 뼈대)
import bpy, bmesh, sys, os, math, json
from mathutils import Vector, Matrix
a = sys.argv[sys.argv.index("--") + 1:]
FBX, TEX, WORK = a[0], a[1], a[2]
SHOTS = a[3] if len(a) > 3 else None
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import varco_clean as VC
import numpy as np
VDIR = os.path.join(WORK, "varco")
def has_varco(glb, tex): return os.path.exists(os.path.join(VDIR, glb)) and os.path.exists(f"{TEX}/Hosp_{tex}_BaseColor.png")
V_DOOR = has_varco("door_ward.glb", "WardDoor"); V_BENCH = has_varco("bench3.glb", "Bench"); V_ICU = has_varco("door_icu.glb", "IcuDoor")
ATLAS = json.load(open(os.path.join(WORK, "atlas.json"), encoding="utf-8"))
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
def U(p): return CONV @ Vector(p)
PRE = "Hosp_"
# 재질별 텍스처 1장이 덮는 길이(m)
UVS = {"WallPaint": 2.0, "Wainscot": 1.2, "Floor": 1.8, "FloorBorder": 0.9, "Ceiling": 1.2, "DoorHPL": 1.2, "Steel": 0.5, "DoorICU": 1.2, "FramePaint": 1.0,
       "White": 0.5, "Red": 0.5, "Dark": 0.5, "Rail": 0.5, "Vinyl": 0.4}
OBJS = {}
L, HW, HH = 24.0, 1.7, 2.9

def obj(name, origin=(0, 0, 0)):
    if name not in OBJS:
        b = bmesh.new(); b.loops.layers.uv.new("UVMap")
        OBJS[name] = dict(bm=b, mats=[], origin=Vector(origin))
    return OBJS[name]
def nb():
    b = bmesh.new(); b.loops.layers.uv.new("UVMap"); return b
def commit(o, b, m, M=None, uv=True):
    """b: 부품(닫힌 메시). 상자 투영 UV(부품 로컬) → M → 법선 정리 → 물체에 합침"""
    if m not in o["mats"]: o["mats"].append(m)
    idx = o["mats"].index(m); s = 1.0 / UVS.get(m, 1.0)
    uvl = b.loops.layers.uv["UVMap"]
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.normal_update()
    for f in b.faces:
        if uv:
            n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
            for l in f.loops:
                c = l.vert.co
                t = (c.z, c.y) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.x, c.y))
                l[uvl].uv = (t[0] * s, t[1] * s)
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
def cyl(o, m, p0, p1, r, seg=10, r2=None):
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0
    b = nb(); bmesh.ops.create_cone(b, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=d.length)
    M = Matrix.Translation((p0 + p1) / 2) @ Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    commit(o, b, m, M)
def plaque(o, key, c, n, w, h, t=0.004, atlas="Signs"):
    """글자판: 앞면 가운데 c, 바라보는 쪽 법선 n(축 방향), 두께 t는 뒤로. 앞면에만 표지 칸을 입히고 옆 · 뒤는 칸 귀퉁이 색"""
    c = Vector(c); n = Vector(n); up = Vector((0, 1, 0)); r = up.cross(-n)          # r: 보는 사람의 오른쪽(Unity 왼손 좌표)
    pts = [c + r * (sx * w / 2) + up * (sy * h / 2) - n * (sz * t) for sx in (-1, 1) for sy in (-1, 1) for sz in (0, 1)]
    lo = [min(p[i] for p in pts) for i in range(3)]; hi = [max(p[i] for p in pts) for i in range(3)]
    b = nb(); bmesh.ops.create_cube(b, size=1.0)
    bmesh.ops.scale(b, vec=[hi[i] - lo[i] for i in range(3)], verts=b.verts); bmesh.ops.translate(b, vec=[(hi[i] + lo[i]) / 2 for i in range(3)], verts=b.verts)
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.normal_update()
    u0, v0, u1, v1 = ATLAS[atlas][key]; uvl = b.loops.layers.uv["UVMap"]
    for f in b.faces:
        front = f.normal.dot(n) > 0.9
        for l in f.loops:
            if front:
                p = l.vert.co - c
                l[uvl].uv = (u0 + (u1 - u0) * (p.dot(r) / w + 0.5), v0 + (v1 - v0) * (p.dot(up) / h + 0.5))
            else: l[uvl].uv = (u0 + 0.0015, v0 + 0.0015)
    commit(o, b, atlas, uv=False)

class Wall:
    """벽 로컬: u = 벽을 따라, y = 위, d = 벽 속으로(복도 쪽으로 튀어나오면 −)"""
    def __init__(self, fn, n, sr): self.P = fn; self.n = Vector(n); self.sr = sr      # sr: 벽을 마주 본 사람의 오른쪽이 u +면 1, −면 −1
    def box(self, o, m, lo, hi, bev=0.004): box(o, m, self.P(*lo), self.P(*hi), bev)
    def cyl(self, o, m, p0, p1, r, seg=10, r2=None): cyl(o, m, self.P(*p0), self.P(*p1), r, seg, r2)
    def plaque(self, o, key, u, y, w, h, d=0.0, t=0.004, atlas="Signs"): plaque(o, key, self.P(u, y, d - t), self.n, w, h, t, atlas)
WR = Wall(lambda u, y, d: (HW + d, y, u), (-1, 0, 0), -1)    # 오른쪽 벽(x +)
WL = Wall(lambda u, y, d: (-HW - d, y, u), (1, 0, 0), 1)     # 왼쪽 벽
WI = Wall(lambda u, y, d: (u, y, L + d), (0, 0, -1), 1)      # 중환자실 쪽 끝 벽
WE = Wall(lambda u, y, d: (u, y, -d), (0, 0, 1), -1)         # 입구 쪽 끝 벽

# =========================================================== 뼈대: 바닥 · 천장 · 벽(문 자리는 뚫는다)
SH = obj("Shell"); TR = obj("Trim")
def wall_run(W, u0, u1, openings):
    """openings: [(ua, ub, top)] — 그 구간은 top 위만 벽, 뒤는 막음판"""
    cur = u0
    def solid(p, q):
        if q - p < 0.01: return
        W.box(SH, "WallPaint", (p, 1.0, 0), (q, HH, 0.2), 0)
        W.box(SH, "Wainscot", (p, 0, -0.006), (q, 1.0, 0.2), 0)
        W.box(TR, "Dark", (p, 0, -0.013), (q, 0.10, -0.004), 0.003)
        W.box(TR, "Steel", (p, 0.995, -0.015), (q, 1.03, -0.002), 0.003)
    for (ua, ub, top) in sorted(openings):
        solid(cur, ua)
        W.box(SH, "WallPaint", (ua, top, 0), (ub, HH, 0.2), 0)
        W.box(SH, "Dark", (ua, -0.05, 0.14), (ub, top, 0.2), 0)
        cur = ub
    solid(cur, u1)
def pilaster(W, uc):
    """벽에서 12 cm 나온 기둥 + 스테인리스 코너가드"""
    W.box(SH, "WallPaint", (uc - 0.2, 1.0, -0.12), (uc + 0.2, HH, 0.05), 0)
    W.box(SH, "Wainscot", (uc - 0.206, 0, -0.126), (uc + 0.206, 1.0, 0.05), 0)
    W.box(TR, "Dark", (uc - 0.213, 0, -0.133), (uc + 0.213, 0.10, 0.0), 0.003)
    W.box(TR, "Steel", (uc - 0.215, 0.995, -0.135), (uc + 0.215, 1.03, 0.0), 0.003)
    for e in (-1, 1):
        W.box(TR, "Steel", (uc + e * 0.160, 0.10, -0.1285), (uc + e * 0.2085, 0.995, -0.126), 0.001)
        W.box(TR, "Steel", (uc + e * 0.206, 0.10, -0.1285), (uc + e * 0.2085, 0.995, -0.080), 0.001)
def door_frame(W, o, m, uc, half, H, front=-0.015):
    for e in (-1, 1):
        W.box(o, m, (uc + e * half, 0, front), (uc + e * (half + 0.07), H, 0.0), 0.004)      # 문선(벽 앞)
        W.box(o, m, (uc + e * half, 0, 0.0), (uc + e * (half + 0.05), H, 0.14), 0.002)               # 문설주
        W.box(o, m, (uc + e * (half - 0.012), 0, 0.097), (uc + e * half, H, 0.14), 0.002)            # 문 받이 턱
    W.box(o, m, (uc - half - 0.07, H, front), (uc + half + 0.07, H + 0.07, 0.0), 0.004)
    W.box(o, m, (uc - half, H, 0.0), (uc + half, H + 0.05, 0.14), 0.002)
    return (uc - half - 0.05, uc + half + 0.05, H + 0.05)

box(SH, "Floor", (-HW - 0.2, -0.1, -0.2), (HW + 0.2, 0, L + 0.2), 0)
for s in (-1, 1): box(SH, "FloorBorder", (s * 1.42, 0, 0), (s * HW, 0.002, L), 0)
LAMPS = [3.0, 7.8, 13.2, 18.0, 22.2]                                 # 천장 격자(0.6 m)에 맞춘 등 자리(빛은 코드의 3 · 8 · 13 · 18 · 22 그대로)
for s in (-1, 1): box(SH, "Ceiling", (s * 0.3, HH, -0.2), (s * (HW + 0.2), HH + 0.1, L + 0.2), 0)
zc = -0.2
for c in LAMPS:
    box(SH, "Ceiling", (-0.3, HH, zc), (0.3, HH + 0.1, c - 0.6), 0); zc = c + 0.6
    box(SH, "Dark", (-0.3, HH + 0.085, c - 0.6), (0.3, HH + 0.1, c + 0.6), 0)
box(SH, "Ceiling", (-0.3, HH, zc), (0.3, HH + 0.1, L + 0.2), 0)

# =========================================================== 병실 문
def ward_door(name, W, uc, latch, plate, glow=False):
    H = 2.1
    if V_DOOR:
        # 문짝 · 문틀 · 손잡이는 VARCO 모델(아래 varco_door). 여기서는 창 안쪽 유리판 · 번호판 · 호출등만 만든다. 손잡이는 마주 보아 왼쪽
        latch = -W.sr; o = obj(name.replace("WardDoor_", "WardDoorTrim_"))
        VDOORS.append((name, W, uc, glow))
        door_frame(W, o, "White", uc, 0.49, H - 0.01, front=-0.021)      # 생성 모델의 문틀은 선이 고르지 않아 곧은 문틀을 6 mm 앞에 덧씌운다
        pu = uc + latch * 0.75
        W.box(o, "Steel", (pu - 0.118, 1.342, -0.006), (pu + 0.118, 1.658, 0.0), 0.002)
        W.plaque(o, plate, pu, 1.5, 0.22, 0.30, d=-0.006, t=0.006)
        W.box(o, "White", (uc - 0.05, 2.26, -0.03), (uc + 0.05, 2.32, 0.0), 0.01)
        return (uc - 0.55, uc + 0.55, H + 0.05)
    o = obj(name)
    op = door_frame(W, o, "FramePaint", uc, 0.5, H)
    W.box(o, "DoorHPL", (uc - 0.497, 0.008, 0.05), (uc + 0.497, H - 0.003, 0.095), 0.003)
    W.box(o, "Steel", (uc - 0.485, 0.02, 0.0475), (uc + 0.485, 0.30, 0.05), 0.001)                     # 킥 플레이트
    W.box(o, "Steel", (uc - latch * 0.497, 0.35, 0.0485), (uc - latch * 0.46, H - 0.05, 0.05), 0.0005)  # 경첩 쪽 모서리 보호대
    wc = uc + latch * 0.27; y0, y1 = 1.08, 1.82                                                         # 좁은 세로 창
    W.box(o, "USE_WardGlow" if glow else "GlassDark", (wc - 0.07, y0, 0.0475), (wc + 0.07, y1, 0.05), 0)
    for e in (-1, 1):
        W.box(o, "Steel", (wc + e * 0.07, y0 - 0.022, 0.042), (wc + e * 0.092, y1 + 0.022, 0.05), 0.003)
        yb = y0 if e < 0 else y1
        W.box(o, "Steel", (wc - 0.07, yb, 0.042), (wc + 0.07, yb + e * 0.022, 0.05), 0.003)
    hu = uc + latch * 0.43                                                                              # 레버 손잡이
    W.box(o, "Steel", (hu - 0.024, 0.90, 0.044), (hu + 0.024, 1.09, 0.05), 0.004)
    W.cyl(o, "Steel", (hu, 1.03, 0.046), (hu, 1.03, -0.008), 0.011, 10)
    W.cyl(o, "Steel", (hu + latch * 0.012, 1.03, -0.006), (hu - latch * 0.135, 1.03, -0.006), 0.0095, 10)
    W.cyl(o, "Steel", (hu, 0.945, 0.046), (hu, 0.945, 0.036), 0.013, 12)
    W.cyl(o, "Dark", (hu, 0.945, 0.037), (hu, 0.945, 0.0345), 0.005, 8)
    for y in (0.22, 1.05, 1.86): W.cyl(o, "Steel", (uc - latch * 0.5, y, 0.038), (uc - latch * 0.5, y + 0.10, 0.038), 0.009, 8)   # 경첩
    ca = uc - latch * 0.46; cb = uc - latch * 0.20                                                      # 도어 클로저
    W.box(o, "Steel", (ca, 2.015, 0.008), (cb, 2.075, 0.05), 0.006)
    W.box(o, "Steel", (cb - latch * 0.02, 2.085, 0.012), (cb + latch * 0.22, 2.097, 0.03), 0.002)
    pu = uc + latch * 0.75                                                                              # 번호판 · 이름표 꽂이
    W.box(o, "Steel", (pu - 0.118, 1.342, -0.006), (pu + 0.118, 1.658, 0.0), 0.002)
    W.plaque(o, plate, pu, 1.5, 0.22, 0.30, d=-0.006, t=0.006)
    W.box(o, "White", (uc - 0.05, 2.26, -0.03), (uc + 0.05, 2.32, 0.0), 0.01)                           # 문 위 호출 표시등(꺼짐)
    return op
VDOORS = []
opR = [ward_door("WardDoor_712", WR, 5.5, 1, "plate_712"), ward_door("WardDoor_716", WR, 16.5, 1, "plate_716", glow=True)]
opL = [ward_door("WardDoor_713", WL, 7.5, 1, "plate_713")]
wall_run(WR, -0.2, L + 0.2, opR); wall_run(WL, -0.2, L + 0.2, opL)
for W in (WR, WL):
    for uc in (10.0, 19.0): pilaster(W, uc)

# =========================================================== 중환자실 자동 양문
o = obj("IcuDoor"); H = 2.1
opI = door_frame(WI, o, "Steel", 0.0, 1.10, H)
WI.box(o, "Dark", (-0.006, 0.008, 0.056), (0.006, H - 0.003, 0.094), 0)
if V_ICU:
    # 문짝은 VARCO 모델(한 짝을 다듬어 거울 복사, 아래 "VARCO 모델 다듬어 넣기"). 여기서는 가운데 밀기 판 띠에 붙는 딱지만 만든다
    for e in (-1, 1): WI.plaque(o, "stk_staff" if e < 0 else "stk_auto", e * 0.55, 1.12, 0.42, 0.14, d=0.05, t=0.0015)
else:
    for e in (-1, 1):
        WI.box(o, "DoorICU", (e * 0.006, 0.008, 0.05), (e * 1.097, H - 0.003, 0.10), 0.003)
        WI.box(o, "Steel", (e * 0.02, 0.02, 0.0475), (e * 1.08, 0.42, 0.05), 0.001)                         # 킥 플레이트(침대가 미는 높이)
        cx = e * 0.56; y0, y1 = 1.08, 1.84                                                                  # 스테인리스 테두리 큰 창
        WI.box(obj("IcuGlow_L" if e < 0 else "IcuGlow_R"), "USE_IcuGlow", (cx - 0.23, y0, 0.0465), (cx + 0.23, y1, 0.05), 0)
        for f in (-1, 1):
            WI.box(o, "Steel", (cx + f * 0.23, y0 - 0.03, 0.039), (cx + f * 0.26, y1 + 0.03, 0.05), 0.004)
            yb = y0 if f < 0 else y1
            WI.box(o, "Steel", (cx - 0.23, yb, 0.039), (cx + 0.23, yb + f * 0.03, 0.05), 0.004)
        WI.box(o, "Steel", (cx - 0.23, 1.455, 0.042), (cx + 0.23, 1.467, 0.0465), 0.001)                    # 창 가운데 살
        WI.box(o, "Steel", (e * 0.07, 0.95, 0.046), (e * 0.19, 1.35, 0.05), 0.002)                          # 푸시 플레이트
        WI.plaque(o, "stk_staff" if e < 0 else "stk_auto", cx, 0.80, 0.42, 0.14, d=0.05, t=0.0015)
WI.box(o, "Steel", (-1.22, 2.17, -0.11), (1.22, 2.33, 0.0), 0.006)                                      # 자동문 구동부 덮개
WI.box(o, "Dark", (-0.09, 2.145, -0.095), (0.09, 2.17, -0.035), 0.004)                                  # 감지기
WI.plaque(o, "reader", 1.43, 1.25, 0.08, 0.12, t=0.02)                                                  # 카드 리더
WI.plaque(o, "intercom", 1.43, 1.50, 0.10, 0.16, t=0.025)
WI.plaque(o, "exit_btn", -1.43, 1.20, 0.09, 0.09, t=0.012)
WI.box(o, "Steel", (-1.61, 1.435, -0.006), (-1.25, 1.855, 0.0), 0.002)
WI.plaque(o, "icu_visit", -1.43, 1.645, 0.34, 0.40, d=-0.006, t=0.004)
o = obj("IcuSign")                                                                                      # 「중환자실 ICU」 표지등
WI.box(o, "White", (-0.72, 2.38, -0.05), (0.72, 2.66, 0.0), 0.004)
WI.plaque(o, "icu_sign", 0.0, 2.52, 1.40, 0.26, d=-0.05, t=0.003, atlas="SignsLit")
wall_run(WI, -HW, HW, [opI])

# =========================================================== 입구 쪽 방화문(닫힘) + 비상구 유도등
o = obj("EntryDoor")
opE = door_frame(WE, o, "FramePaint", 0.0, 0.92, H)
for e in (-1, 1):
    WE.box(o, "DoorICU", (e * 0.004, 0.008, 0.05), (e * 0.917, H - 0.003, 0.095), 0.003)
    WE.box(o, "Steel", (e * 0.02, 0.02, 0.0475), (e * 0.90, 0.26, 0.05), 0.001)
    cx = e * 0.30
    WE.box(o, "GlassDark", (cx - 0.09, 1.25, 0.0475), (cx + 0.09, 1.80, 0.05), 0)
    for f in (-1, 1):
        WE.box(o, "FramePaint", (cx + f * 0.09, 1.23, 0.043), (cx + f * 0.11, 1.82, 0.05), 0.003)
        yb = 1.25 if f < 0 else 1.80
        WE.box(o, "FramePaint", (cx - 0.09, yb, 0.043), (cx + 0.09, yb + f * 0.02, 0.05), 0.003)
    WE.cyl(o, "Steel", (e * 0.10, 1.02, 0.005), (e * 0.80, 1.02, 0.005), 0.016, 10)                      # 패닉 바
    for u in (0.10, 0.80): WE.box(o, "Steel", (e * u - 0.03, 0.98, 0.0), (e * u + 0.03, 1.06, 0.05), 0.006)
o = obj("ExitSign")
WE.box(o, "White", (-0.2, 2.27, -0.04), (0.2, 2.46, 0.0), 0.004)
WE.plaque(o, "exit_sign", 0.0, 2.365, 0.36, 0.15, d=-0.04, t=0.003, atlas="SignsLit")
wall_run(WE, -HW, HW, [opE])

# =========================================================== 천장: 매입 형광등(2등용, 루버) · 스프링클러 · 환기구 · 감지기 · 걸이 안내판
CL = obj("CeilingLamps")
for i, c in enumerate(LAMPS):
    box(CL, "White", (-0.3, HH + 0.078, c - 0.6), (0.3, HH + 0.086, c + 0.6), 0)                         # 반사판 윗면
    for s in (-1, 1):
        box(CL, "White", (s * 0.292, HH, c - 0.6), (s * 0.3, HH + 0.08, c + 0.6), 0)
        box(CL, "White", (-0.3, HH, c + s * 0.592), (0.3, HH + 0.08, c + s * 0.6), 0)
        box(CL, "White", (s * 0.27, HH - 0.006, c - 0.615), (s * 0.315, HH + 0.002, c + 0.615), 0.002)   # 테두리
        box(CL, "White", (-0.315, HH - 0.006, c + s * 0.585), (0.315, HH + 0.002, c + s * 0.615), 0.002)
        for e in (-1, 1): cyl(CL, "Dark", (s * 0.14, HH + 0.04, c + e * 0.575), (s * 0.14, HH + 0.04, c + e * 0.592), 0.02, 8)   # 소켓
    box(CL, "White", (-0.004, HH + 0.004, c - 0.592), (0.004, HH + 0.06, c + 0.592), 0)                  # 가운데 칸막이
    for k in range(-3, 4): box(CL, "White", (-0.292, HH + 0.004, c + k * 0.148 - 0.002), (0.292, HH + 0.05, c + k * 0.148 + 0.002), 0)   # 루버 날
    lo_ = obj(f"LampLens_{i}")
    for s in (-1, 1): cyl(lo_, "USE_LampDead" if i == 3 else "USE_Lamp", (s * 0.14, HH + 0.04, c - 0.575), (s * 0.14, HH + 0.04, c + 0.575), 0.016, 10)
CB = obj("CeilingBits")
for z in (5.7, 10.5, 15.9, 20.1):                                                                        # 스프링클러
    cyl(CB, "Steel", (0, HH, z), (0, HH - 0.012, z), 0.032, 12, 0.026); cyl(CB, "Steel", (0, HH - 0.012, z), (0, HH - 0.04, z), 0.008, 6)
    cyl(CB, "Steel", (0, HH - 0.04, z), (0, HH - 0.043, z), 0.018, 10)
for (x, z) in ((0.6, 5.1), (-0.6, 17.1)):                                                                # 환기구(600 각)
    box(CB, "White", (x - 0.285, HH - 0.008, z - 0.285), (x + 0.285, HH + 0.002, z + 0.285), 0.003)
    for k, r in enumerate((0.23, 0.17, 0.11, 0.05)):
        box(CB, "Dark", (x - r, HH - 0.0085, z - r), (x + r, HH - 0.008, z + r), 0)
        box(CB, "White", (x - r + 0.022, HH - 0.012 - k * 0.002, z - r + 0.022), (x + r - 0.022, HH - 0.0085, z + r - 0.022), 0.003)
for (x, z) in ((-0.6, 9.3), (0.6, 20.7)):                                                                # 연기 감지기
    cyl(CB, "White", (x, HH, z), (x, HH - 0.02, z), 0.055, 14); cyl(CB, "White", (x, HH - 0.02, z), (x, HH - 0.045, z), 0.042, 14, 0.03)
ZS = 15.3                                                                                                # 걸이 안내판(앞: 중환자실, 뒤: 엘리베이터)
for s in (-1, 1): cyl(CB, "Steel", (s * 0.5, HH, ZS), (s * 0.5, 2.63, ZS), 0.006, 6)
box(CB, "Dark", (-0.665, 2.345, ZS - 0.02), (0.665, 2.635, ZS + 0.02), 0.004)
plaque(CB, "hang_front", (0, 2.49, ZS - 0.023), (0, 0, -1), 1.30, 0.26, 0.003)
plaque(CB, "hang_back", (0, 2.49, ZS + 0.023), (0, 0, 1), 1.30, 0.26, 0.003)

# =========================================================== 벽 손잡이 난간(둥근 봉 + 받침, 문 · 기둥 · 의자 자리에서 끊긴다)
HR = obj("Handrails")
def rail(W, p, q):
    y, d = 0.90, -0.075
    W.cyl(HR, "Rail", (p + 0.04, y, d), (q - 0.04, y, d), 0.022, 12)
    for u in (p + 0.04, q - 0.04):
        W.cyl(HR, "Rail", (u, y, d), (u, y, -0.004), 0.022, 12)                                           # 벽으로 꺾인 끝
        W.cyl(HR, "Rail", (u - 0.022, y, d), (u + 0.022, y, d), 0.0225, 12)
    n = max(2, int(round((q - p - 0.5) / 1.1)) + 1)
    for k in range(n):
        u = p + 0.25 + (q - p - 0.5) * k / (n - 1)
        W.cyl(HR, "Steel", (u, y - 0.05, -0.004), (u, y - 0.05, -0.012), 0.022, 10)
        W.cyl(HR, "Steel", (u, y - 0.05, -0.01), (u, y - 0.018, d), 0.007, 6)
for (p, q) in ((0.5, 4.8), (6.2, 9.7), (10.3, 15.8), (17.2, 18.7), (19.3, 23.5)): rail(WR, p, q)
for (p, q) in ((0.5, 6.8), (8.2, 9.7), (13.95, 15.9), (17.15, 18.7), (19.3, 22.9)): rail(WL, p, q)

# =========================================================== 대기용 연결 의자(3인, 왼쪽 벽 z 11.28~13.28). 앉는 면 높이 0.475
if not V_BENCH:
    BN = obj("Bench")
    box(BN, "Steel", (-1.42, 0.33, 11.27), (-1.34, 0.39, 13.29), 0.006)                                      # 가로 보
    for z in (11.45, 13.11):
        box(BN, "Steel", (-1.41, 0.03, z - 0.025), (-1.35, 0.335, z + 0.025), 0.004)
        box(BN, "Steel", (-1.63, 0.0, z - 0.03), (-1.12, 0.035, z + 0.03), 0.01)
        for x in (-1.61, -1.14): cyl(BN, "Dark", (x, 0, z), (x, 0.012, z), 0.034, 10)
    for zc in (11.61, 12.28, 12.95):
        box(BN, "Steel", (-1.60, 0.385, zc - 0.27), (-1.15, 0.415, zc + 0.27), 0.006)
        box(BN, "Vinyl", (-1.625, 0.41, zc - 0.29), (-1.13, 0.475, zc + 0.29), 0.018)
        M = Matrix.Translation((-1.636, 0.555, zc)) @ Matrix.Rotation(math.radians(6), 4, "Z")
        box(BN, "Vinyl", (0, 0, -0.29), (0.048, 0.45, 0.29), 0.016, M)
        box(BN, "Steel", (-0.012, -0.03, -0.26), (0.004, 0.42, 0.26), 0.004, M)                               # 등받이 판
        box(BN, "Steel", (-1.655, 0.35, zc - 0.03), (-1.62, 0.60, zc + 0.03), 0.004)
        box(BN, "Steel", (-1.64, 0.335, zc - 0.03), (-1.40, 0.37, zc + 0.03), 0.004)
    for z in (11.285, 13.275):                                                                               # 팔걸이
        box(BN, "Steel", (-1.63, 0.64, z - 0.02), (-1.15, 0.668, z + 0.02), 0.008)
        box(BN, "Dark", (-1.56, 0.668, z - 0.024), (-1.20, 0.682, z + 0.024), 0.005)
        box(BN, "Steel", (-1.185, 0.36, z - 0.02), (-1.155, 0.645, z + 0.02), 0.006)
        box(BN, "Steel", (-1.63, 0.36, z - 0.02), (-1.60, 0.645, z + 0.02), 0.006)
        box(BN, "Steel", (-1.63, 0.34, z - 0.02), (-1.155, 0.368, z + 0.02), 0.006)

# =========================================================== 소화전함 + 소화기(왼쪽 벽 z 16.0~17.0)
HY = obj("Hydrant")
WL.box(HY, "Steel", (16.0, 0.30, -0.05), (16.70, 1.50, 0.1), 0.004)
WL.box(HY, "Steel", (16.03, 0.33, -0.057), (16.67, 1.47, -0.05), 0.003)
WL.box(HY, "Dark", (16.55, 0.84, -0.0585), (16.61, 0.98, -0.057), 0.002)
WL.plaque(HY, "hydrant", 16.35, 1.30, 0.42, 0.13, d=-0.057, t=0.002)
WL.box(HY, "Red", (16.0, 1.52, -0.05), (16.70, 1.88, 0.1), 0.004)
WL.cyl(HY, "Red", (16.36, 1.70, -0.05), (16.36, 1.70, -0.085), 0.065, 16, 0.058)                          # 경종
WL.cyl(HY, "Dark", (16.36, 1.70, -0.085), (16.36, 1.70, -0.09), 0.014, 8)
WL.plaque(HY, "alarm_box", 16.55, 1.70, 0.11, 0.1375, d=-0.05, t=0.012)
WL.cyl(obj("HydrantLamp"), "USE_RedLamp", (16.16, 1.70, -0.05), (16.16, 1.70, -0.082), 0.036, 14, 0.024)  # 위치 표시등(늘 켜진 붉은 등)
ex, ez = -1.555, 16.95
cyl(HY, "Dark", (ex, 0, ez), (ex, 0.03, ez), 0.075, 14)
cyl(HY, "Red", (ex, 0.03, ez), (ex, 0.40, ez), 0.065, 16); cyl(HY, "Red", (ex, 0.40, ez), (ex, 0.44, ez), 0.065, 16, 0.03)
cyl(HY, "Steel", (ex, 0.44, ez), (ex, 0.49, ez), 0.02, 10)
box(HY, "Dark", (ex - 0.015, 0.49, ez - 0.07), (ex + 0.015, 0.505, ez + 0.05), 0.004); box(HY, "Dark", (ex - 0.013, 0.515, ez - 0.02), (ex + 0.013, 0.53, ez + 0.07), 0.004)
cyl(HY, "Dark", (ex + 0.02, 0.47, ez - 0.03), (ex + 0.07, 0.20, ez - 0.05), 0.009, 6)

# =========================================================== 작은 것들: 손 소독기 · 게시판 · 휴지통
PR = obj("Props")
def sanitizer(W, u, y):
    W.box(PR, "White", (u - 0.06, y - 0.02, -0.012), (u + 0.06, y + 0.24, 0.0), 0.004)
    W.box(PR, "White", (u - 0.05, y, -0.09), (u + 0.05, y + 0.20, -0.012), 0.012)
    W.box(PR, "Dark", (u - 0.014, y - 0.03, -0.075), (u + 0.014, y, -0.045), 0.003)
    W.box(PR, "White", (u - 0.05, y - 0.115, -0.085), (u + 0.05, y - 0.105, 0.0), 0.003)
    W.plaque(PR, "sanitizer", u, y + 0.11, 0.08, 0.08, d=-0.09, t=0.001)
    W.plaque(PR, "sanitizer_sign", u, y + 0.44, 0.20, 0.139, d=0.0, t=0.003)
sanitizer(WL, 23.25, 1.12); sanitizer(WR, 15.45, 1.12)
WL.box(PR, "Steel", (14.17, 1.17, -0.022), (15.23, 1.98, 0.0), 0.004)                                    # 게시판(알루미늄 틀)
WL.plaque(PR, "board", 14.7, 1.575, 1.0, 0.75, d=-0.022, t=0.002)
cyl(PR, "Steel", (-1.52, 0, 13.72), (-1.52, 0.56, 13.72), 0.13, 16); cyl(PR, "Dark", (-1.52, 0.56, 13.72), (-1.52, 0.575, 13.72), 0.135, 16, 0.09)   # 휴지통

# 축 확인 상자: 원점 (1,2,3), 메시 (1,2,3)~(1.1,2.2,3.3). 편집기 스크립트가 확인하고 프리팹에서는 뺀다
box(obj("AxisProbe", origin=(1, 2, 3)), "Dark", (1, 2, 3), (1.1, 2.2, 3.3), 0)

# =========================================================== 물체 만들기
FLAT = {"GlassDark": ((0.012, 0.016, 0.02, 1), 0.06, 0.0), "USE_Lamp": ((0.9, 0.97, 1, 1), 0.5, 9.0), "USE_LampDead": ((0.9, 0.97, 1, 1), 0.5, 0.05),
        "USE_IcuGlow": ((0.8, 1, 0.9, 1), 0.5, 4.5), "USE_IcuGlowLow": ((0.8, 1, 0.9, 1), 0.5, 1.2), "USE_WardGlow": ((1, 0.8, 0.5, 1), 0.3, 0.04), "USE_RedLamp": ((1, 0.08, 0.05, 1), 0.3, 2.0)}
def get_mat(name):
    m = bpy.data.materials.get(PRE + name)
    if m: return m
    m = bpy.data.materials.new(PRE + name); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b.outputs[0], out.inputs[0])
    def img(fn, nc):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{TEX}/{PRE}{name}_{fn}.png")
        if nc: n.image.colorspace_settings.name = "Non-Color"; n.image.alpha_mode = "CHANNEL_PACKED"
        return n
    if name == "SignsLit":
        tb = img("BaseColor", False); nt.links.new(tb.outputs[0], b.inputs["Base Color"]); nt.links.new(tb.outputs[0], b.inputs["Emission Color"]); b.inputs["Emission Strength"].default_value = 1.6
    elif os.path.exists(f"{TEX}/{PRE}{name}_BaseColor.png"):
        tb = img("BaseColor", False); tm = img("Mask", True); tn = img("Normal", True)
        sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(tm.outputs[0], sep.inputs[0])
        nt.links.new(tb.outputs[0], b.inputs["Base Color"]); nt.links.new(sep.outputs[0], b.inputs["Metallic"])
        inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
        nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
        nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
    else:
        c, rough, em = FLAT[name]
        b.inputs["Base Color"].default_value = c; b.inputs["Roughness"].default_value = rough
        if em > 0: b.inputs["Emission Color"].default_value = c; b.inputs["Emission Strength"].default_value = em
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
    tri = ob.modifiers.new("tri", "TRIANGULATE"); tri.quad_method = "BEAUTY"; tri.ngon_method = "BEAUTY"
    wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL"); wn.keep_sharp = True; wn.weight = 100; wn.mode = "FACE_AREA"
    dg = bpy.context.evaluated_depsgraph_get(); ev = ob.evaluated_get(dg); em = ev.to_mesh()
    n = len(em.polygons); ev.to_mesh_clear()
    report[name] = dict(tris=n, mats=[PRE + m for m in d["mats"]])
    if name != "AxisProbe": total += n

# =========================================================== VARCO 모델 다듬어 넣기(Blender 좌표에서 손본 뒤 벽 자리에 놓는다)
def place(ob, W, uc, y0=0.0):
    """모델 로컬(가로 x, 앞 −y, 위 z) → 벽 로컬(u = uc + sr·x, 높이 = z, 깊이 d = y)"""
    f = lambda x, y, z: U(W.P(uc + W.sr * x, y0 + z, y))
    o0 = f(0, 0, 0); M = Matrix.Identity(4)
    for i, e in enumerate(((1, 0, 0), (0, 1, 0), (0, 0, 1))):
        c = f(*e) - o0
        for r in range(3): M[r][i] = c[r]
    for r in range(3): M[r][3] = o0[r]
    assert M.to_3x3().determinant() > 0.99, "거울 변환이 되면 안 된다"
    ob.matrix_world = M
def varco_note(tag, **kw): report.setdefault("_varco", {})[tag] = kw; print("[hospital] VARCO", tag, kw)
if V_DOOR:
    src = VC.load_glb(os.path.join(VDIR, "door_ward.glb"), "WardDoorMesh"); n0 = VC.tris(src)
    isl, cut = VC.drop_outliers(src, 0)                                        # 옆에 떠 있던 빈 번호판 조각을 뗀다(번호판은 글자 텍스처로 벽에 따로 단다)
    lo, hi = VC.bounds(src); co = np.array([v.co[:] for v in src.data.vertices]); cx = (lo[0] + hi[0]) / 2
    jamb = co[np.abs(co[:, 0] - cx) > 0.46 * (hi[0] - lo[0])]; y0, y1 = np.percentile(jamb[:, 1], [1, 99])
    # 실제 치수: 문틀 바깥 1.14 × 2.17 m(문짝 1.0 × 2.1). 깊이는 높이와 같은 배율(손잡이 · 경첩이 찌그러지지 않게), 문틀 앞면이 벽 앞 15 mm
    k = 2.17 / (hi[2] - lo[2])
    VC.fit(src, (lo[0], y0, lo[2]), (hi[0], y0 + 1.0, hi[2]), (-0.57, -0.015, 0.0), (0.57, -0.015 + k, 2.17))
    planes = VC.snap_planes(src, tol=0.014, cos=0.8); planes = VC.snap_planes(src, tol=0.006, cos=0.9); VC.floor(src)
    co = np.array([v.co[:] for v in src.data.vertices]); mid = co[(np.abs(co[:, 0]) < 0.3) & (co[:, 2] > 0.5) & (co[:, 2] < 1.0)]      # 문짝 가운데(두께 한가운데에 유리판을 넣으려고)
    ym = float((np.percentile(mid[:, 1], 5) + np.percentile(mid[:, 1], 95)) / 2); fd = float((y1 - y0) * k)
    nd = VC.dissolve_planar(src, 2.0)
    n1 = VC.decimate(src, 6000); VC.finish(src)
    src.data.materials.clear(); src.data.materials.append(get_mat("WardDoor"))
    lo2, hi2 = VC.bounds(src)
    varco_note("door_ward", tris_in=n0, tris_out=n1, islands=isl, removed=cut, size=[round(float(hi2[i] - lo2[i]), 3) for i in range(3)], planes={a_: len(v) for a_, v in planes.items()}, after_dissolve=nd, frame_depth=round(fd, 3), leaf_mid=round(ym, 3))
    for i, (name, W, uc, glow) in enumerate(VDOORS):
        # 창 구멍 안쪽 유리판(문짝 두께 속에 숨는다): 불 꺼진 병실은 어두운 유리, 716호만 희미한 취침등
        g = VC.box_object(name.replace("WardDoor_", "WardGlass_"), (-0.46, ym - 0.003, 0.4), (0.46, ym + 0.003, 2.0), get_mat("USE_WardGlow" if glow else "GlassDark"))
        place(g, W, uc); report[g.name] = dict(tris=12, mats=[]); total += 12
        ob = src if i == 0 else bpy.data.objects.new(name, src.data)
        if i: sc.collection.objects.link(ob)
        ob.name = name; place(ob, W, uc); report[name] = dict(tris=n1, mats=[PRE + "WardDoor"]); total += n1
if V_ICU:
    src = VC.load_glb(os.path.join(VDIR, "door_icu.glb"), "IcuLeaf_R"); n0 = VC.tris(src)
    lo, hi = VC.bounds(src)
    # 실제 치수: 한 짝 1.091 × 2.089 m, 두께 50 mm(벽 속 50~100 mm). 원본은 두께가 20 cm쯤이라 얇게 누른다
    X0, X1, Z0, Z1 = 0.006, 1.097, 0.008, 2.097
    VC.fit(src, lo, hi, (X0, 0.05, Z0), (X1, 0.10, Z1))
    planes = VC.snap_planes(src, tol=0.012, cos=0.8); planes = VC.snap_planes(src, tol=0.005, cos=0.9)
    nd = VC.dissolve_planar(src, 2.0); n1 = VC.decimate(src, 5000); VC.finish(src)
    src.data.materials.clear(); src.data.materials.append(get_mat("IcuDoor"))
    left = VC.mirrored_copy(src, "IcuLeaf_L")
    lo2, hi2 = VC.bounds(src)
    varco_note("door_icu", tris_in=n0, tris_out=n1, after_dissolve=nd, size=[round(float(hi2[i] - lo2[i]), 3) for i in range(3)], planes={a_: len(v) for a_, v in planes.items()})
    # 젖빛 유리 두 칸(원본 정면 사진에서 잰 비율): 위 칸은 코드가 불빛 재질을 입히는 IcuGlow, 아래 칸은 조금 어두운 불빛
    def gx(t): return X0 + (X1 - X0) * t
    def gz(t): return Z0 + (Z1 - Z0) * t
    for nm, zt0, zt1, mat in (("IcuGlow", 0.606, 0.950, "USE_IcuGlow"), ("IcuGlowLow", 0.167, 0.459, "USE_IcuGlowLow")):
        for side, sg in (("R", 1), ("L", -1)):
            xa, xb = sg * gx(0.105), sg * gx(0.895)
            g = VC.box_object(f"{nm}_{side}", (min(xa, xb), 0.0485, gz(zt0)), (max(xa, xb), 0.0505, gz(zt1)), get_mat(mat))
            place(g, WI, 0.0); report[g.name] = dict(tris=12, mats=[PRE + mat]); total += 12
    for ob in (src, left): place(ob, WI, 0.0); report[ob.name] = dict(tris=n1, mats=[PRE + "IcuDoor"]); total += n1
if V_BENCH:
    src = VC.load_glb(os.path.join(VDIR, "bench3.glb"), "Bench"); n0 = VC.tris(src)
    lo, hi = VC.bounds(src); h = hi[2] - lo[2]
    seat = VC.top_plane(src, lo[2] + 0.35 * h, lo[2] + 0.65 * h)
    # 실제 치수: 폭 2.08 m(자리 간격 0.67 m = 앉는 사람 간격), 깊이 0.62 m, 앉는 면 0.47 m(사람 엉덩이 높이에 맞춤). 벽에서 1 cm 띄운다
    VC.fit(src, (lo[0], lo[1], lo[2]), (hi[0], hi[1], seat), (-1.04, -0.63, 0.0), (1.04, -0.01, 0.47))
    VC.floor(src, 0.008); n1 = VC.decimate(src, 7000); VC.finish(src, 45)
    src.data.materials.clear(); src.data.materials.append(get_mat("Bench"))
    lo2, hi2 = VC.bounds(src)
    varco_note("bench3", tris_in=n0, tris_out=n1, seat_src=round(seat, 3), size=[round(float(hi2[i] - lo2[i]), 3) for i in range(3)])
    place(src, WL, 12.28); report["Bench"] = dict(tris=n1, mats=[PRE + "Bench"]); total += n1
report["_total_tris"] = total
print("[hospital] " + " | ".join(f"{k} {v['tris']}" for k, v in report.items() if k[0] != "_") + f" | 합계 {total}")
json.dump(report, open(os.path.join(WORK, "hospital_kit_info.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
os.makedirs(os.path.dirname(FBX), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "hospital_kit.blend"))
print("[hospital] FBX", FBX)

# =========================================================== 확인 사진: 결말의 두 카메라 컷과 같은 자리 · 화각, 형광등 조명
if SHOTS:
    os.makedirs(SHOTS, exist_ok=True)
    bpy.data.objects["AxisProbe"].hide_render = True
    sc.render.engine = "CYCLES"; sc.cycles.samples = 96; sc.cycles.use_denoising = True; sc.render.resolution_x = 1280; sc.render.resolution_y = 720
    try:
        pr = bpy.context.preferences.addons["cycles"].preferences
        for t in ("OPTIX", "CUDA"):
            try:
                pr.compute_device_type = t; pr.get_devices()
                if any(d.type == t for d in pr.devices):
                    for d in pr.devices: d.use = True
                    sc.cycles.device = "GPU"; print("[hospital] GPU", t); break
            except Exception: pass
    except Exception as e: print("[hospital] CPU 렌더", e)
    try: sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception: pass
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.01, 0.012, 0.02, 1)
    def lamp(pos, energy, colr, soft=0.12):
        l = bpy.data.lights.new("l", "POINT"); l.energy = energy; l.color = colr; l.shadow_soft_size = soft
        ob = bpy.data.objects.new("l", l); sc.collection.objects.link(ob); ob.location = U(pos); return ob
    for i, z in enumerate((3.0, 8.0, 13.0, 18.0, 22.0)):                # 코드의 빛 자리(18은 꺼짐)
        if i != 3: lamp((0, HH - 0.4, z), 260 if i == 2 else 200, (0.9, 0.97, 1.0))
    lamp((0, 1.6, L - 1.1), 60, (0.8, 1.0, 0.9))
    # 앉은 사람 자리 가늠용 회색 덩어리 둘(사진에만)
    gm = bpy.data.materials.new("c_person"); gm.use_nodes = True; gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.08, 0.09, 0.11, 1)
    def blob(lo, hi):
        bpy.ops.mesh.primitive_cube_add(size=1.0); ob = bpy.context.active_object
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]; s = [abs(hi[i] - lo[i]) for i in range(3)]
        ob.location = U(c); ob.scale = (s[0], s[2], s[1]); ob.data.materials.append(gm)
    for z in (12.95, 12.28):
        blob((-1.60, 0.475, z - 0.2), (-1.38, 1.05, z + 0.2)); blob((-1.50, 0.475, z - 0.19), (-1.08, 0.62, z + 0.19)); blob((-1.16, 0.0, z - 0.17), (-1.04, 0.5, z + 0.17))
        blob((-1.56, 1.08, z - 0.1), (-1.36, 1.32, z + 0.1))
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.clip_start = 0.05; cam.data.sensor_fit = "VERTICAL"
    def shot(tag, pos, tgt, fov, exp=0.0):
        sc.view_settings.exposure = exp
        cam.data.angle_y = math.radians(fov); cam.location = U(pos); cam.rotation_euler = (U(tgt) - U(pos)).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = f"{SHOTS}/hospital_{tag}.png"; bpy.ops.render.render(write_still=True); print("[hospital] 사진", tag)
    only = a[4].split(",") if len(a) > 4 else None
    S = [("01_cut1_start", (0.95, 1.25, 2.2), (-0.7, 1.0, 12.6), 38), ("02_cut1_end", (0.7, 1.3, 5.0), (-0.7, 1.0, 12.6), 36),
         ("03_cut2_start", (0.85, 1.55, 20.6), (-0.8, 0.95, 12.4), 40), ("04_cut2_end", (0.55, 1.5, 19.4), (-0.8, 0.95, 12.4), 38),
         ("05_icu_door", (0.15, 1.45, 20.2), (0.0, 1.4, 24.0), 44), ("06_ward_door_716", (-0.9, 1.5, 15.2), (1.7, 1.25, 16.7), 50),
         ("07_bench", (0.9, 1.3, 10.6), (-1.5, 0.7, 12.4), 50), ("08_ward_door_713", (0.9, 1.5, 6.2), (-1.7, 1.2, 7.8), 50),
         ("09_hydrant_board", (0.9, 1.4, 17.6), (-1.7, 1.2, 15.6), 55), ("10_entry", (0.2, 1.5, 4.6), (0.0, 1.3, 0.0), 50)]
    for t in S:
        if only is None or any(t[0].startswith(k) for k in only): shot(*t)
