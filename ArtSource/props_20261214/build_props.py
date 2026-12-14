# 소품 3종(진열장·환풍기·아르고스 화면) 메시 짓기 + 위치/법선/속성/AO 굽기 (Blender 5.2)
# blender -b --factory-startup --python build_props.py -- <VaultCase|DuctFan|ArgosScreen> <작업 폴더>
# 좌표는 모두 Unity 그룹 로컬(x, y 위, z)로 쓰고 마지막에 Blender로 바꾼다: Unity (x, y, z) = Blender (-x, z, -y)
import bpy, bmesh, sys, os, math, json, random
import numpy as np
from mathutils import Vector, Matrix
a = sys.argv[sys.argv.index("--") + 1:]; PROP, OUT = a[0], a[1]; RES = 2048
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
rnd = random.Random(11)
CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
def U(p): return CONV @ Vector(p)
OBJ = []; PARTS = []; FRAMES = {}; ORIGIN = {}
def oid(n):
    if n not in OBJ: OBJ.append(n)
    return OBJ.index(n)
def finish(b, obj, pid, uvw=1.0, M=None, pidf=None):
    """b: Unity 좌표로 지은 bmesh. pidf(면 법선, 면 중심) → pid(면마다 다를 때)"""
    if M is not None: bmesh.ops.transform(b, matrix=M, verts=b.verts)
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.normal_update()
    bev = b.faces.layers.int.get("bev") or b.faces.layers.int.new("bev")
    pl = b.faces.layers.int.new("pid"); ol = b.faces.layers.int.new("oid"); wl = b.faces.layers.float.new("uvw")
    for f in b.faces:
        f[pl] = pid if pidf is None else pidf(f.normal.copy(), f.calc_center_median()); f[ol] = oid(obj); f[wl] = uvw; f.smooth = True
    bmesh.ops.transform(b, matrix=CONV, verts=b.verts)
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    me = bpy.data.meshes.new("p"); b.to_mesh(me); b.free()
    o = bpy.data.objects.new("p", me); sc.collection.objects.link(o); PARTS.append(o); return o
def nb():
    b = bmesh.new(); b.faces.layers.int.new("bev"); return b
def do_bevel(b, w, seg=1):
    if w <= 0: return
    r = bmesh.ops.bevel(b, geom=b.edges[:], offset=w, segments=seg, affect="EDGES", profile=0.5)
    l = b.faces.layers.int["bev"]
    for f in r["faces"]: f[l] = 1
def box(obj, pid, lo, hi, bevel=0.004, seg=1, M=None, uvw=1.0, pidf=None):
    b = nb(); bmesh.ops.create_cube(b, size=1.0)
    bmesh.ops.scale(b, vec=[hi[i] - lo[i] for i in range(3)], verts=b.verts); bmesh.ops.translate(b, vec=[(hi[i] + lo[i]) / 2 for i in range(3)], verts=b.verts)
    do_bevel(b, bevel, seg); return finish(b, obj, pid, uvw, M, pidf)
def axis_m(ax):   # +Z로 지은 것을 Unity 축 ax로
    return {"z": Matrix.Identity(4), "x": Matrix.Rotation(math.pi / 2, 4, "Y"), "y": Matrix.Rotation(-math.pi / 2, 4, "X")}[ax]
def cyl(obj, pid, c, ax, r, h, seg=12, bevel=0.0, r2=None, uvw=1.0, M=None):
    b = nb(); bmesh.ops.create_cone(b, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=h)
    do_bevel(b, bevel); bmesh.ops.transform(b, matrix=Matrix.Translation(c) @ axis_m(ax), verts=b.verts); return finish(b, obj, pid, uvw, M)
def lathe(obj, pid, prof, c, ax, seg=24, uvw=1.0, closed=False, M=None, pids=None):
    """prof = [(r, h)] 축 방향 h. r=0인 끝은 한 점으로 닫힌다. closed면 처음과 끝을 잇는다"""
    b = nb(); rings = []
    for (r, h) in prof:
        if r <= 1e-6: rings.append([b.verts.new((0, 0, h))])
        else: rings.append([b.verts.new((r * math.cos(2 * math.pi * k / seg), r * math.sin(2 * math.pi * k / seg), h)) for k in range(seg)])
    n = len(rings); fl = []
    for i in range(n if closed else n - 1):
        A, B = rings[i], rings[(i + 1) % n]
        for k in range(seg):
            k2 = (k + 1) % seg
            if len(A) == 1 and len(B) == 1: continue
            if len(A) == 1: f = b.faces.new((A[0], B[k2], B[k]))
            elif len(B) == 1: f = b.faces.new((A[k], A[k2], B[0]))
            else: f = b.faces.new((A[k], A[k2], B[k2], B[k]))
            fl.append((f, i))
    pmap = {f: (pids[i] if pids else pid) for f, i in fl}
    bmesh.ops.transform(b, matrix=Matrix.Translation(c) @ axis_m(ax), verts=b.verts)
    o = finish(b, obj, pid, uvw, M)
    if pids:
        at = o.data.attributes["pid"]; k = 0
        for f, i in fl: at.data[k].value = pids[i]; k += 1
    return o
def rrect(hx, hz, r, off=0.0, cseg=4, sub=(0, 0)):
    """둥근 모서리 사각형 윤곽(반시계), off만큼 바깥으로. sub: 긴 변·짧은 변 중간 점 수"""
    r = max(r, 1e-4); pts = []
    for q, (sx, sz) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        cx, cz = sx * (hx - r), sz * (hz - r)
        for j in range(cseg + 1):
            t = math.pi / 2 * (q + j / cseg); pts.append((cx + (r + off) * math.cos(t), cz + (r + off) * math.sin(t)))
        n_sub = sub[0] if q % 2 == 0 else sub[1]   # 다음 변: q 짝수면 x 방향 변
        nx_q = ((-1, 1), (-1, -1), (1, -1), (1, 1))[q]; ncx, ncz = nx_q[0] * (hx - r), nx_q[1] * (hz - r)
        t1 = math.pi / 2 * (q + 1); p0 = (cx + (r + off) * math.cos(t1), cz + (r + off) * math.sin(t1)); p1 = (ncx + (r + off) * math.cos(t1), ncz + (r + off) * math.sin(t1))
        for j in range(1, n_sub + 1):
            f_ = j / (n_sub + 1); pts.append((p0[0] + (p1[0] - p0[0]) * f_, p0[1] + (p1[1] - p0[1]) * f_))
    return pts
def loft(obj, pid, loops, pids=None, cap0=True, cap1=True, uvw=1.0, M=None, bevs=None):
    """loops: [[(x, y, z)…]…] 같은 점 수의 닫힌 고리들을 잇는다. pids: 고리 사이 띠마다 pid. cap pid는 첫·끝 띠와 같게"""
    b = nb(); L = [[b.verts.new(p) for p in lp] for lp in loops]; n = len(L[0]); fl = []
    for i in range(len(L) - 1):
        for k in range(n):
            k2 = (k + 1) % n; fl.append((b.faces.new((L[i][k], L[i][k2], L[i + 1][k2], L[i + 1][k])), i))
    if cap0: fl.append((b.faces.new(L[0][::-1]), 0))
    if cap1: fl.append((b.faces.new(L[-1]), len(L) - 2))
    bl = b.faces.layers.int["bev"]
    if bevs:
        for f, i in fl:
            if i in bevs: f[bl] = 1
    o = finish(b, obj, pid, uvw, M)
    if pids:
        at = o.data.attributes["pid"]
        for k, (f, i) in enumerate(fl): at.data[k].value = pids[i]
    return o
def frame(name, center, uvec, vvec, w, h):
    FRAMES[name] = dict(c=list(Vector(center)), u=list(Vector(uvec).normalized()), v=list(Vector(vvec).normalized()), w=w, h=h)   # Unity 좌표
def frameM(name, M, center, uvec, vvec, w, h):
    R3 = M.to_3x3(); FRAMES[name] = dict(c=list(M @ Vector(center)), u=list((R3 @ Vector(uvec)).normalized()), v=list((R3 @ Vector(vvec)).normalized()), w=w, h=h)
def RX(deg, pivot): return Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(deg), 4, "X") @ Matrix.Translation(-Vector(pivot))
def RY(deg): return Matrix.Rotation(math.radians(deg), 4, "Y")

# ================================================================= 진열장
def build_vault():
    # pid: 0 검은 받침 1 놋쇠 2 우단 3 틀(검은 금속) 4 양철 빨강 5 양철 맨쇠 6 통 라벨 7 카드 앞 8 종이 9 고추 10 꼭지 11 통 안
    P = "Plinth"
    box(P, 0, (-0.40, 0.20, -0.40), (0.40, 0.265, 0.40), 0.006, 2, uvw=0.7)
    box(P, 0, (-0.385, 0.265, -0.385), (0.385, 1.0, 0.385), 0.005, 2, uvw=0.7)
    box(P, 1, (-0.389, 0.285, -0.389), (0.389, 0.297, 0.389), 0.002, uvw=0.7)
    box(P, 0, (-0.40, 1.0, -0.40), (0.40, 1.045, 0.40), 0.005, 2, uvw=0.7)
    box(P, 1, (-0.42, 1.045, -0.42), (0.42, 1.075, 0.42), 0.006, 2, uvw=0.9)                  # PlinthTrim: 놋쇠 테
    box(P, 1, (-0.235, 0.735, -0.4008), (0.235, 0.905, -0.385), 0.004, uvw=0.9)               # 명판 받침(코드의 CaseLabel 쿼드가 이 앞 1 mm에 놓인다)
    ORIGIN[P] = (0, 0, 0)
    # 쿠션: 가운데가 살짝 솟은 우단 방석 + 가장자리 파이핑
    b = nb(); n = 12; g = [[None] * (n + 1) for _ in range(n + 1)]
    for i in range(n + 1):
        for j in range(n + 1):
            x = -0.21 + 0.42 * i / n; z = -0.21 + 0.42 * j / n; m = max(abs(x), abs(z)) / 0.21
            ed = 1 - m ** 6; y = 1.094 + 0.0215 * ed ** 0.6 - 0.004 * math.exp(-((x * x + z * z) / 0.004))
            rr = 1 - 0.035 * (1 - ed) * ((abs(x) / 0.21) * (abs(z) / 0.21)) ** 2
            g[i][j] = b.verts.new((x * rr, y, z * rr))
    for i in range(n):
        for j in range(n): b.faces.new((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]))
    ring = [g[i][0] for i in range(n)] + [g[n][j] for j in range(n)] + [g[n - i][n] for i in range(n)] + [g[0][n - j] for j in range(n)]
    low = [b.verts.new((v.co.x * 1.012, 1.086, v.co.z * 1.012)) for v in ring]; low2 = [b.verts.new((v.co.x * 0.99, 1.075, v.co.z * 0.99)) for v in ring]
    m_ = len(ring)
    for k in range(m_):
        k2 = (k + 1) % m_; b.faces.new((ring[k], ring[k2], low[k2], low[k])); b.faces.new((low[k], low[k2], low2[k2], low2[k]))
    finish(b, "Cushion", 2, 1.2); ORIGIN["Cushion"] = (0, 0, 0)
    F = "GlassFrame"
    for sx in (-0.32, 0.32):
        for sz in (-0.32, 0.32): box(F, 3, (sx - 0.01, 1.075, sz - 0.01), (sx + 0.01, 1.58, sz + 0.01), 0.002)
    for s in (-0.32, 0.32):
        box(F, 3, (-0.31, 1.075, s - 0.007), (0.31, 1.087, s + 0.007), 0.002); box(F, 3, (s - 0.007, 1.075, -0.31), (s + 0.007, 1.087, 0.31), 0.002)
        box(F, 3, (-0.31, 1.568, s - 0.007), (0.31, 1.579, s + 0.007), 0.002); box(F, 3, (s - 0.007, 1.568, -0.31), (s + 0.007, 1.579, 0.31), 0.002)
    box(F, 3, (-0.33, 1.579, -0.33), (0.33, 1.591, 0.33), 0.003, 2)                              # GlassTop
    box(F, 1, (-0.335, 1.5815, -0.335), (0.335, 1.5865, 0.335), 0.0015)                          # 윗판 둘레 놋쇠 줄
    box(F, 3, (-0.16, 1.566, -0.30), (0.16, 1.579, -0.245), 0.003)                               # 천장 조명 갓(코드의 glow 자리)
    ORIGIN[F] = (0, 0, 0)
    # 유리: 판 4장(바깥 면만, 재질은 Unity에서 양면 투명)
    b = nb()
    for (x0, z0, x1, z1) in ((-0.31, -0.32, 0.31, -0.32), (0.32, -0.31, 0.32, 0.31), (0.31, 0.32, -0.31, 0.32), (-0.32, 0.31, -0.32, -0.31)):
        b.faces.new([b.verts.new(p) for p in ((x0, 1.087, z0), (x1, 1.087, z1), (x1, 1.568, z1), (x0, 1.568, z0))])
    o = finish(b, "Glass", 20, 0.3); ORIGIN["Glass"] = (0, 0, 0)
    for p in o.data.polygons:                    # 법선을 바깥으로
        pass
    # ---- 사고 원본 기록 보관물(객체 이름은 코드 호환으로 Recipe_Mother, 원점 = 그룹 (0, 1.115, 0))
    # pid: 4 카트리지 몸통 5 강철 6 앞 명판 7 로그 첫 장 8 종이 옆 9 봉인띠 10 증거 태그 11 금 단자 12 검은 부품 13 상태등 14 뒤 명판 15 주황 띠
    R = "Recipe_Mother"; O = Vector((0, 1.115, 0)); ORIGIN[R] = tuple(O); ORIGIN["RecordLed"] = tuple(O); T = Matrix.Translation(O)
    Ms = T @ Matrix.Translation((-0.012, 0, -0.050)) @ RY(4)
    box(R, 8, (-0.143, 0.0, -0.064), (0.143, 0.005, 0.064), 0.0, uvw=2.5, M=T @ Matrix.Translation((-0.014, 0, -0.047)) @ RY(-3))       # 아래 삐져나온 장들
    box(R, 8, (-0.14, 0.005, -0.062), (0.14, 0.017, 0.062), 0.0, uvw=4.5, M=Ms, pidf=lambda n, c: 7 if n.y > 0.9 else 8)                 # 출력된 로그 묶음
    frameM("page", Ms, (0, 0.017, 0), (1, 0, 0), (0, 0, 1), 0.28, 0.124)
    box(R, 9, (0.075, -0.0005, -0.0655), (0.115, 0.0185, 0.0655), 0.0, uvw=4.5, M=Ms)                                                     # 봉인띠
    frameM("band", Ms, (0.095, 0.0185, 0), (0, 0, 1), (-1, 0, 0), 0.131, 0.04)
    box(R, 12, (-0.148, -0.001, -0.022), (-0.122, 0.021, 0.022), 0.003, uvw=3.0, M=Ms)                                                    # 집게
    for sz in (-1, 1): box(R, 5, (-0.122, 0.0172, sz * 0.016 - 0.0015), (-0.086, 0.0188, sz * 0.016 + 0.0015), 0.0, uvw=3.0, M=Ms)
    box(R, 5, (-0.089, 0.0172, -0.0175), (-0.086, 0.0188, 0.0175), 0.0, uvw=3.0, M=Ms)
    Mc = T @ Matrix.Translation((0.0, 0, 0.070)) @ RY(-3)
    box(R, 12, (-0.098, 0.0, -0.034), (0.098, 0.012, 0.034), 0.003, 2, uvw=3.0, M=Mc)                                                     # 받침대
    box(R, 4, (-0.085, 0.010, -0.020), (0.085, 0.118, 0.020), 0.005, 2, uvw=3.5, M=Mc)                                                    # 로그 저장 모듈(카트리지)
    box(R, 15, (-0.0858, 0.024, -0.0208), (0.0858, 0.032, 0.0208), 0.001, uvw=3.0, M=Mc)
    box(R, 6, (-0.066, 0.052, -0.0212), (0.066, 0.100, -0.0198), 0.0, uvw=5.0, M=Mc); frameM("lab_f", Mc, (0, 0.076, -0.0212), (1, 0, 0), (0, 1, 0), 0.132, 0.048)
    box(R, 14, (-0.066, 0.052, 0.0198), (0.066, 0.100, 0.0212), 0.0, uvw=5.0, M=Mc); frameM("lab_b", Mc, (0, 0.076, 0.0212), (-1, 0, 0), (0, 1, 0), 0.132, 0.048)
    for sx in (-0.05, 0.05): box(R, 5, (sx - 0.005, 0.116, -0.006), (sx + 0.005, 0.141, 0.006), 0.002, uvw=3.0, M=Mc)
    box(R, 5, (-0.058, 0.138, -0.007), (0.058, 0.148, 0.007), 0.003, 2, uvw=3.0, M=Mc)                                                    # 손잡이
    box(R, 11, (0.085, 0.045, -0.013), (0.094, 0.095, 0.013), 0.001, uvw=4.0, M=Mc)                                                       # 커넥터 단자
    for (x, z) in ((-0.074, -0.0205), (0.074, 0.0205)): cyl("RecordLed", 13, (x, 0.108, z), "z", 0.0042, 0.003, 10, uvw=3.0, M=Mc)        # 상태등(앞·뒤)
    for (x, y) in ((-0.076, 0.045), (0.076, 0.045), (-0.076, 0.108), (0.076, 0.108)):
        if (x, y) != (-0.076, 0.108): cyl(R, 5, (x, y, -0.0203), "z", 0.0028, 0.0016, 6, uvw=3.0, M=Mc)
    Mt = T @ Matrix.Translation((0.160, 0.0, 0.004)) @ RY(-24)
    box(R, 10, (-0.02, 0.0005, -0.036), (0.02, 0.0018, 0.036), 0.0, uvw=4.5, M=Mt); frameM("tag", Mt, (0, 0.0018, 0), (1, 0, 0), (0, 0, 1), 0.04, 0.072)   # 증거 봉인 태그
    box(R, 8, (-0.0006, 0.0008, 0.030), (0.0006, 0.0020, 0.075), 0.0, uvw=2.0, M=Mt @ RY(28))                                              # 태그 끈

# ================================================================= 덕트 환풍기
def plate_hole(obj, pid, xa, xb, hy, hz, R, seg=32, uvw=1.0):
    b = nb(); rows = []
    for x in (xa, xb):
        cin = [b.verts.new((x, R * math.sin(2 * math.pi * k / seg), R * math.cos(2 * math.pi * k / seg))) for k in range(seg)]
        outp = []
        for k in range(seg):
            t = 2 * math.pi * k / seg; sy, sz = math.sin(t), math.cos(t); s = min(hy / abs(sy) if abs(sy) > 1e-9 else 1e9, hz / abs(sz) if abs(sz) > 1e-9 else 1e9)
            outp.append(b.verts.new((x, sy * s, sz * s)))
        cor = {}
        for k in range(seg):
            k2 = (k + 1) % seg; b.faces.new((cin[k], cin[k2], outp[k2], outp[k]))
            y0, z0, y1, z1 = outp[k].co.y, outp[k].co.z, outp[k2].co.y, outp[k2].co.z
            if abs(abs(y0) - hy) < 1e-6 and abs(abs(z1) - hz) < 1e-6 and abs(abs(z0) - hz) > 1e-6 or abs(abs(z0) - hz) < 1e-6 and abs(abs(y1) - hy) < 1e-6 and abs(abs(y0) - hy) > 1e-6:
                c = b.verts.new((x, math.copysign(hy, y0 + y1), math.copysign(hz, z0 + z1))); b.faces.new((outp[k], outp[k2], c)); cor[k] = c
        rows.append((cin, outp, cor))
    (c0, o0, k0), (c1, o1, k1) = rows
    for k in range(seg):
        k2 = (k + 1) % seg; b.faces.new((c0[k], c0[k2], c1[k2], c1[k]))
        if k in k0:
            b.faces.new((o0[k], k0[k], k1[k], o1[k])); b.faces.new((k0[k], o0[k2], o1[k2], k1[k]))
        else: b.faces.new((o0[k], o0[k2], o1[k2], o1[k]))
    return finish(b, obj, pid, uvw)
def build_fan():
    # pid: 0 도장 1 아연도금 2 날개 3 모터·허브 4 격자 철사 5 경고 딱지 6 볼트·경첩·손잡이
    # Housing = 바깥 사각 통(안 1.14×1.25 뚫림), Cassette = 정비용 문짝(원점 = 경첩 축 (-0.5, 0, +0.6), Unity Y +90°로 -X 쪽으로 열림), Blades = 날개
    Hn = "Housing"; ORIGIN[Hn] = (0, 0, 0)
    box(Hn, 0, (-0.50, 0.645, -0.60), (0.525, 0.675, 0.60), 0.004); box(Hn, 0, (-0.50, -0.675, -0.60), (0.525, -0.645, 0.60), 0.004)
    box(Hn, 0, (-0.50, -0.645, 0.57), (0.525, 0.645, 0.60), 0.004); box(Hn, 0, (-0.50, -0.645, -0.60), (0.525, 0.645, -0.57), 0.004)
    for sy in (-1, 1): box(Hn, 0, (0.50, sy * 0.635 - 0.01, -0.57), (0.525, sy * 0.635 + 0.01, 0.57), 0.002)          # 뒤쪽 보강 테
    for sy in (-0.42, 0.42): box(Hn, 6, (-0.497, sy - 0.06, 0.600), (-0.435, sy + 0.06, 0.606), 0.001)                # 경첩 고정 날개
    C = "Cassette"; ORIGIN[C] = (-0.5, 0, 0.6)
    plate_hole(C, 0, -0.525, -0.50, 0.675, 0.60, 0.53)
    plate_hole(C, 0, -0.305, -0.295, 0.640, 0.565, 0.52)
    lathe(C, 1, [(0.52, -0.50), (0.52, -0.30), (0.533, -0.30), (0.533, -0.50)], (0, 0, 0), "x", 32, closed=True)
    lathe(C, 3, [(0.0, -0.372), (0.085, -0.372), (0.118, -0.357), (0.118, -0.16), (0.10, -0.13), (0.0, -0.13)], (0, 0, 0), "x", 16)
    lathe(C, 3, [(0.118, -0.32), (0.128, -0.315), (0.128, -0.19), (0.118, -0.185)], (0, 0, 0), "x", 16)
    for k in range(4): box(C, 1, (-0.275, 0.10, -0.022), (-0.262, 0.525, 0.022), 0.002, M=Matrix.Rotation(math.radians(45 + 90 * k), 4, "X"))
    for sy in (-1, 1):
        for sz in (-1, 1):
            cyl(C, 6, (-0.529, sy * 0.635, sz * 0.555), "x", 0.014, 0.009, 6); cyl(C, 6, (-0.529, sy * 0.635, sz * 0.27), "x", 0.012, 0.008, 6); cyl(C, 6, (-0.529, sy * 0.25, sz * 0.572), "x", 0.011, 0.008, 6)
    for sy in (-0.42, 0.42):
        cyl(C, 6, (-0.5, sy, 0.6), "y", 0.014, 0.125, 10); box(C, 6, (-0.531, sy - 0.06, 0.53), (-0.525, sy + 0.06, 0.598), 0.001)   # 경첩 통 + 문짝 쪽 날개
    for sy in (-0.09, 0.09): box(C, 6, (-0.572, sy - 0.008, -0.580), (-0.525, sy + 0.008, -0.564), 0.002)
    box(C, 6, (-0.580, -0.105, -0.581), (-0.564, 0.105, -0.563), 0.004, 2)                                           # 정비 손잡이
    box(C, 6, (-0.533, -0.035, -0.599), (-0.525, 0.035, -0.552), 0.002)                                              # 걸쇠
    box(C, 5, (-0.5262, 0.566, -0.13), (-0.525, 0.662, 0.13), 0.0, uvw=2.5); frame("warn", (-0.5262, 0.614, 0.0), (0, 0, -1), (0, 1, 0), 0.26, 0.096)
    for R_ in (0.10, 0.185, 0.27, 0.355, 0.44, 0.527):
        lathe(C, 4, [(R_ - 0.004, -0.483), (R_ + 0.004, -0.483), (R_, -0.491)], (0, 0, 0), "x", 28, closed=True)
    for k in range(8):
        b = nb(); vs = [b.verts.new(p) for p in ((-0.491, 0.05, -0.004), (-0.491, 0.05, 0.004), (-0.499, 0.05, 0.0), (-0.491, 0.531, -0.004), (-0.491, 0.531, 0.004), (-0.499, 0.531, 0.0))]
        for f in ((0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5), (0, 2, 1), (3, 4, 5)): b.faces.new([vs[i] for i in f])
        finish(b, C, 4, 1.0, Matrix.Rotation(math.radians(22.5 + 45 * k), 4, "X"))
    lathe(C, 4, [(0.0, -0.503), (0.05, -0.501), (0.062, -0.494), (0.062, -0.487), (0.0, -0.487)], (0, 0, 0), "x", 16)
    B = "Blades"; ORIGIN[B] = (-0.42, 0, 0)
    lathe(B, 3, [(0.0, -0.468), (0.05, -0.462), (0.085, -0.445), (0.095, -0.425), (0.095, -0.378), (0.0, -0.378)], (0, 0, 0), "x", 16)
    NB, nr, ncd = 5, 10, 5
    for q in range(NB):                           # 축류 팬 날개: 뿌리는 좁고 세게 비틀리고, 끝으로 갈수록 넓고 눕는다. 앞전은 낫처럼 휜다
        b = nb(); fr = [[None] * (ncd + 1) for _ in range(nr + 1)]; bk = [[None] * (ncd + 1) for _ in range(nr + 1)]
        for i in range(nr + 1):
            t = i / nr; r = 0.088 + (0.50 - 0.088) * t; chord = (0.10 + 0.17 * t ** 0.8) * (1.0 if i < nr - 1 else (0.96 if i == nr - 1 else 0.78)); pitch = math.radians(46 - 28 * t ** 0.7)
            for j in range(ncd + 1):
                u_ = 2 * j / ncd - 1; cpos = u_ * chord / 2; camber = 0.010 * (1 - u_ * u_) * chord / 0.27
                ang = cpos * math.cos(pitch) / r + 0.30 * t ** 1.6; ax = cpos * math.sin(pitch) - camber; ht = 0.0006 + 0.0016 * (1 - u_ * u_)
                y = r * math.cos(ang); z = r * math.sin(ang)
                fr[i][j] = b.verts.new((-0.42 + ax - ht, y, z)); bk[i][j] = b.verts.new((-0.42 + ax + ht, y, z))
        for i in range(nr):
            for j in range(ncd):
                b.faces.new((fr[i][j], fr[i + 1][j], fr[i + 1][j + 1], fr[i][j + 1])); b.faces.new((bk[i][j], bk[i][j + 1], bk[i + 1][j + 1], bk[i + 1][j]))
        edge = [(i, 0) for i in range(nr)] + [(nr, j) for j in range(ncd)] + [(nr - i, ncd) for i in range(nr)] + [(0, ncd - j) for j in range(ncd)]
        for k in range(len(edge)):
            (i0, j0), (i1, j1) = edge[k], edge[(k + 1) % len(edge)]; b.faces.new((fr[i0][j0], fr[i1][j1], bk[i1][j1], bk[i0][j0]))
        finish(b, B, 2, 1.3, Matrix.Rotation(2 * math.pi * q / NB, 4, "X"))

# ================================================================= 아르고스 벽 화면
def build_screen():
    # Bezel 로컬: x 가로, y 위, +z 벽 바깥(보는 사람 쪽). 보는 사람의 오른쪽 = -x. 화면(Screen)은 1.6×0.9, z 0.029 그대로
    # pid: 0 하우징 1 나사 2 브래킷(아연도금) 3 명판 4 상태등 5 화면 뒤 바닥 6 카메라 돔
    Bz = "Bezel"; ORIGIN[Bz] = (0, 0, 0); CY = -0.0125
    def lp(hx, hy, r, z, cy=0.0): return [(x, y + cy, z) for (x, y) in rrect(hx, hy, r, 0, 4)]
    loft(Bz, 0, [lp(0.865, 0.5275, 0.018, -0.005, CY), lp(0.865, 0.5275, 0.018, 0.036, CY), lp(0.855, 0.5175, 0.012, 0.046, CY), lp(0.812, 0.462, 0.003, 0.046),
                 lp(0.800, 0.450, 0.0005, 0.0405), lp(0.800, 0.450, 0.0005, 0.027)], pids=[0, 0, 0, 0, 5], bevs={1, 3})
    box(Bz, 0, (-0.70, -0.40, -0.037), (0.70, 0.40, -0.005), 0.004)                                # 뒤쪽 몸통(크게 한 단 들어감 → 옆에서 브래킷이 보인다)
    for sx in (-0.45, 0.45):
        box(Bz, 2, (sx - 0.035, -0.585, -0.037), (sx + 0.035, 0.560, -0.024), 0.003)               # 벽 브래킷 레일(위아래로 3 cm 나옴)
        for sy in (-0.563, 0.538): cyl(Bz, 1, (sx, sy, -0.021), "z", 0.011, 0.007, 6)
        box(Bz, 2, (sx - 0.02, -0.38, -0.024), (sx + 0.02, 0.38, -0.005), 0.002)
    for sy in (-0.30, 0.30): box(Bz, 2, (-0.78, sy - 0.025, -0.037), (0.78, sy + 0.025, -0.028), 0.002)   # 가로 지지대(옆에서 보임)
    SC = [(sx * 0.836, 0.4885) for sx in (-1, 1)] + [(sx * 0.836, -0.512) for sx in (-1, 1)] + [(sx * 0.40, 0.4885) for sx in (-1, 1)] + [(sx * 0.836, -0.012) for sx in (-1, 1)]
    for (x, y) in SC:
        cyl(Bz, 0, (x, y, 0.0468), "z", 0.0135, 0.0018, 12); cyl(Bz, 1, (x, y, 0.0488), "z", 0.0098, 0.0036, 10, bevel=0.001); FRAMES.setdefault("screws", []).append([x, y])
    box(Bz, 3, (-0.24, -0.5135, 0.0455), (0.24, -0.4765, 0.0474), 0.0, uvw=3.0); frame("plate", (0, -0.495, 0.0474), (-1, 0, 0), (0, 1, 0), 0.48, 0.037)
    for k in range(3): cyl("StatusLeds", 4, (-0.62 - 0.05 * k, -0.495, 0.0478), "z", 0.0065, 0.0036, 10, uvw=2.0)
    ORIGIN["StatusLeds"] = (0, 0, 0)
    box(Bz, 0, (-0.60, -0.5005, 0.0455), (-0.74, -0.4895, 0.0462), 0.0) if False else None
    box(Bz, 0, (-0.055, 0.468, 0.044), (0.055, 0.512, 0.052), 0.003, 2)                             # 카메라 받침
    lathe(Bz, 6, [(0.021, 0.052), (0.0195, 0.060), (0.0145, 0.067), (0.0075, 0.0715), (0.0, 0.073)], (0, 0.490, 0), "z", 14)   # 카메라 돔(아르고스의 눈)
    lathe(Bz, 1, [(0.0255, 0.052), (0.0255, 0.0555), (0.021, 0.0555)], (0, 0.490, 0), "z", 14)
    box(Bz, 0, (0.50, -0.455, -0.036), (0.60, -0.405, -0.008), 0.003)                               # 케이블 단자함
    cyl(Bz, 2, (0.55, -0.50, -0.024), "y", 0.010, 0.17, 8)                                          # 아래로 내려가는 전선관
    b = nb(); vs = [b.verts.new(p) for p in ((0.8, -0.45, 0.029), (-0.8, -0.45, 0.029), (-0.8, 0.45, 0.029), (0.8, 0.45, 0.029))]; b.faces.new(vs)
    finish(b, "Screen", 21, 0.3); ORIGIN["Screen"] = (0, 0, 0)

dict(VaultCase=build_vault, DuctFan=build_fan, ArgosScreen=build_screen)[PROP]()

# ---- 합치기, 법선, UV
bpy.ops.object.select_all(action="DESELECT")
for o in PARTS: o.select_set(True)
bpy.context.view_layer.objects.active = PARTS[0]; bpy.ops.object.join(); tgt = bpy.context.active_object; me = tgt.data
NOTEX = {"Glass", "Screen"}
def face_attr(n): return np.array([d.value for d in me.attributes[n].data])
oidA = face_attr("oid"); cen = np.array([p.center[:] for p in me.polygons]); nor = np.array([p.normal[:] for p in me.polygons])
# 열린 판(유리·화면)은 법선을 바깥/앞으로 맞춘다
flip = []
for i, p in enumerate(me.polygons):
    n = OBJ[oidA[i]]
    if n == "Glass":
        c = Vector(cen[i]); d = Vector((c.x, c.y, 0))
        if d.dot(Vector(nor[i])) < 0: flip.append(i)
    if n == "Screen" and nor[i][1] > 0: flip.append(i)      # Unity +z = Blender -y
if flip:
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); bmesh.ops.reverse_faces(bm, faces=[bm.faces[i] for i in flip]); bm.to_mesh(me); bm.free()
me.set_sharp_from_angle(angle=math.radians(38))
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.object.mode_set(mode="OBJECT")
uvl = me.uv_layers.active; uvl.name = "UVMap"; uvw = face_attr("uvw")
uv = np.zeros(len(uvl.data) * 2, np.float32); uvl.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
for p in me.polygons:                            # 중요한 부품은 섬을 키운다(같은 섬의 면은 같은 배율)
    for li in p.loop_indices: uv[li] *= uvw[p.index]
    if OBJ[oidA[p.index]] in NOTEX:
        for li in p.loop_indices: uv[li] = uv[li] * 0.02 + 50.0   # 아틀라스 밖으로(나중에 따로 놓는다)
uvl.data.foreach_set("uv", uv.ravel())
# 텍스처 쓰는 면만 골라 포장
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="DESELECT"); bpy.ops.object.mode_set(mode="OBJECT")
for p in me.polygons: p.select = OBJ[oidA[p.index]] not in NOTEX
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.uv.select_all(action="SELECT")
bpy.ops.uv.pack_islands(rotate=True, margin=0.0035, scale=True)
bpy.ops.object.mode_set(mode="OBJECT")
wn = tgt.modifiers.new("WN", "WEIGHTED_NORMAL"); wn.mode = "FACE_AREA"; wn.keep_sharp = True
bpy.ops.object.modifier_apply(modifier="WN")

# ---- 굽기: 위치, 면 법선, 속성(pid, bev), AO
mat = bpy.data.materials.new("bk"); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear(); me.materials.clear(); me.materials.append(mat)
out = nt.nodes.new("ShaderNodeOutputMaterial"); em = nt.nodes.new("ShaderNodeEmission"); nt.links.new(em.outputs[0], out.inputs[0])
geo = nt.nodes.new("ShaderNodeNewGeometry"); vm = nt.nodes.new("ShaderNodeVectorMath"); vm.operation = "MULTIPLY_ADD"
ap = nt.nodes.new("ShaderNodeAttribute"); ap.attribute_name = "pid"; ab = nt.nodes.new("ShaderNodeAttribute"); ab.attribute_name = "bev"; cmb = nt.nodes.new("ShaderNodeCombineXYZ")
nt.links.new(ap.outputs["Fac"], cmb.inputs[0]); nt.links.new(ab.outputs["Fac"], cmb.inputs[1]); cmb.inputs[2].default_value = 1.0
tn = nt.nodes.new("ShaderNodeTexImage"); nt.nodes.active = tn
sc.render.engine = "CYCLES"; sc.cycles.samples = 1; sc.render.bake.margin = 0
# 굽기는 유리·화면 면을 뺀 사본으로 한다(그 면들의 UV가 아틀라스에 감겨 들어오지 않게)
aom = tgt.copy(); aom.data = me.copy(); sc.collection.objects.link(aom)
bm = bmesh.new(); bm.from_mesh(aom.data); ol = bm.faces.layers.int["oid"]; bmesh.ops.delete(bm, geom=[f for f in bm.faces if OBJ[f[ol]] in NOTEX], context="FACES"); bm.to_mesh(aom.data); bm.free()
tgt.hide_render = True; bpy.ops.object.select_all(action="DESELECT"); aom.select_set(True); bpy.context.view_layer.objects.active = aom
def bake(name, sock, mul, add, kind="EMIT"):
    img = bpy.data.images.new(name, RES, RES, alpha=True, float_buffer=True); img.colorspace_settings.name = "Non-Color"; tn.image = img
    for l in list(vm.inputs[0].links): nt.links.remove(l)
    nt.links.new(sock, vm.inputs[0]); vm.inputs[1].default_value = (mul,) * 3; vm.inputs[2].default_value = (add,) * 3; nt.links.new(vm.outputs[0], em.inputs[0])
    bpy.ops.object.bake(type="EMIT", margin=0, use_clear=True)
    px = np.zeros((RES, RES, 4), np.float32); img.pixels.foreach_get(px.ravel()); np.save(f"{OUT}/{name}.npy", px[..., :3]); bpy.data.images.remove(img)
bake("pos", geo.outputs["Position"], 0.25, 0.5); bake("nrm", geo.outputs["True Normal"], 0.5, 0.5); bake("attr", cmb.outputs[0], 1 / 32.0, 0.0)
nt.nodes.remove(em); bs = nt.nodes.new("ShaderNodeBsdfDiffuse"); nt.links.new(bs.outputs[0], out.inputs[0]); sc.cycles.samples = 96
# AO는 유리·화면 면을 빼고(가리지 않게) 굽는다
img = bpy.data.images.new("ao", RES, RES, alpha=True, float_buffer=True); img.colorspace_settings.name = "Non-Color"; tn.image = img
bpy.ops.object.bake(type="AO", margin=0, use_clear=True)
px = np.zeros((RES, RES, 4), np.float32); img.pixels.foreach_get(px.ravel()); np.save(f"{OUT}/ao.npy", px[..., 0])
bpy.data.objects.remove(aom); tgt.hide_render = False

# ---- 이름별 객체로 나누고 원점 맞춤, 내보내기
uvl = me.uv_layers.active; uv = np.zeros(len(uvl.data) * 2, np.float32)
uvl.data.foreach_get("uv", uv.ravel()); uv = uv.reshape(-1, 2)
for p in me.polygons:
    n = OBJ[oidA[p.index]]
    if n == "Glass":
        for li in p.loop_indices: uv[li] = (0.5, 0.5)
    if n == "Screen":                            # UV 0~1: u는 보는 사람의 오른쪽(= Unity -x = Blender +x)으로, v는 위로
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co; uv[li] = ((co.x + 0.8) / 1.6, (co.z + 0.45) / 0.9)
uvl.data.foreach_set("uv", uv.ravel())
me.materials.clear(); fm = bpy.data.materials.new(PROP); fm.use_nodes = True; gm = bpy.data.materials.new(PROP + "_Glass" if PROP == "VaultCase" else PROP + "_Screen"); gm.use_nodes = True
objs = []; info = {}
for n in OBJ:
    o = tgt.copy(); o.data = me.copy(); o.name = n; o.data.name = n; sc.collection.objects.link(o)
    bm = bmesh.new(); bm.from_mesh(o.data); ol = bm.faces.layers.int["oid"]; bmesh.ops.delete(bm, geom=[f for f in bm.faces if OBJ[f[ol]] != n], context="FACES"); bm.to_mesh(o.data); bm.free()
    o.data.materials.append(gm if n in NOTEX else fm)
    og = U(ORIGIN[n]); o.data.transform(Matrix.Translation(-og)); o.location = og
    for an in ("pid", "oid", "bev", "uvw"):
        if an in o.data.attributes: o.data.attributes.remove(o.data.attributes[an])
    co = np.array([v.co[:] for v in o.data.vertices]) + np.array(og); un = np.stack([-co[:, 0], co[:, 2], -co[:, 1]], 1)
    info[n] = dict(tris=sum(len(p.vertices) - 2 for p in o.data.polygons), origin_unity=[round(v, 4) for v in ORIGIN[n]], min_unity=un.min(0).round(4).tolist(), max_unity=un.max(0).round(4).tolist())
    objs.append(o)
bpy.data.objects.remove(tgt)
info["_total_tris"] = sum(v["tris"] for v in info.values()); info["_frames"] = FRAMES
json.dump(info, open(f"{OUT}/info.json", "w"), indent=1, ensure_ascii=False)
bpy.ops.object.select_all(action="DESELECT")
for o in objs: o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.export_scene.fbx(filepath=f"{OUT}/{PROP}.fbx", use_selection=True, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP")
bpy.ops.wm.save_as_mainfile(filepath=f"{OUT}/{PROP}.blend")
print("##INFO", json.dumps(info, ensure_ascii=False))
