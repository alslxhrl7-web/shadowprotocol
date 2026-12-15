# 게임 안 문 모델(2026-12-15). Blender 5.2
#   blender -b --factory-startup --python build_doors.py -- <out.fbx> <텍스처 폴더> <작업 폴더> [<사진 폴더>]
# 좌표는 모두 Unity 월드(x, y 위, z)로 짓고 마지막에 Blender로 바꾼다: Blender = (-x, -z, y) (실내·바깥 작업과 같은 규칙, FBX bake_space_transform, -Z 앞, Y 위)
# → Unity에서 FBX를 원점·회전 0·크기 1로 놓으면 제자리에 온다. AxisProbe(1,2,3)로 편집기 스크립트가 확인한다.
# 문짝 본체: <작업 폴더>/varco/door_steel.glb · door_office.glb 가 있으면 그것을 다듬어 쓰고(varco_prep.py), 없으면 같은 치수의 임시 문짝(코드 생성)을 쓴다.
import bpy, bmesh, sys, os, math, json
from mathutils import Vector, Matrix
a = sys.argv[sys.argv.index("--") + 1:]
FBX, TEX, WORK = a[0], a[1], a[2]
SHOTS = a[3] if len(a) > 3 else None
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
CONV = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
def U(p): return CONV @ Vector(p)
ATLAS = json.load(open(os.path.join(WORK, "sign_atlas.json"), encoding="utf-8"))
UVS = {"Frame": 1.0, "Metal": 0.5, "Dark": 0.5, "Hazard": 0.4, "Glass": 0.25}
OBJS = {}
I4 = Matrix.Identity(4)

def obj(name, origin=(0, 0, 0)):
    if name not in OBJS:
        b = bmesh.new(); b.loops.layers.uv.new("UVMap")
        OBJS[name] = dict(bm=b, mats=[], origin=Vector(origin))
    return OBJS[name]
def nb():
    b = bmesh.new(); b.loops.layers.uv.new("UVMap"); return b
def commit(o, b, m, M=None, uvf=None, smooth=True):
    """b: 닫힌 부품. UV(uvf가 없으면 상자 투영, 부품 로컬 좌표) → M → 법선 정리 → 물체에 합침"""
    if m not in o["mats"]: o["mats"].append(m)
    idx = o["mats"].index(m); s = 1.0 / UVS.get(m, 1.0)
    uvl = b.loops.layers.uv["UVMap"]
    bmesh.ops.recalc_face_normals(b, faces=b.faces); b.normal_update()
    for f in b.faces:
        n = f.normal.copy(); ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            c = l.vert.co
            if uvf is not None: l[uvl].uv = uvf(c, n)
            else:
                uv = (c.z, c.y) if ax == 0 else ((c.x, c.z) if ax == 1 else (c.x, c.y))
                l[uvl].uv = (uv[0] * s, uv[1] * s)
        f.material_index = idx; f.smooth = smooth
    if M is not None:
        bmesh.ops.transform(b, matrix=M, verts=b.verts)
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
    me = bpy.data.meshes.new("t"); b.to_mesh(me); b.free(); o["bm"].from_mesh(me); bpy.data.meshes.remove(me)
def box(o, m, lo, hi, bev=0.003, M=None, uvf=None):
    lo2 = [min(lo[i], hi[i]) for i in range(3)]; hi2 = [max(lo[i], hi[i]) for i in range(3)]
    sz = [hi2[i] - lo2[i] for i in range(3)]
    b = nb(); bmesh.ops.create_cube(b, size=1.0)
    bmesh.ops.scale(b, vec=sz, verts=b.verts); bmesh.ops.translate(b, vec=[(hi2[i] + lo2[i]) / 2 for i in range(3)], verts=b.verts)
    bev = min(bev, min(sz) * 0.3)
    if bev > 0.0004: bmesh.ops.bevel(b, geom=b.edges[:], offset=bev, segments=1, affect="EDGES", profile=0.5)
    commit(o, b, m, M, uvf)
def cyl(o, m, p0, p1, r, seg=10, r2=None, M=None):
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0
    b = nb(); bmesh.ops.create_cone(b, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=d.length)
    L = Matrix.Translation((p0 + p1) / 2) @ Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    commit(o, b, m, L if M is None else M @ L)
def bar(o, m, p0, p1, w, h, bev=0.002, up=(0, 1, 0), M=None):
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0; z = d.normalized(); x = Vector(up).cross(z).normalized(); y = z.cross(x)
    L = Matrix.Translation(p0) @ Matrix((x, y, z)).transposed().to_4x4()
    b = nb(); bmesh.ops.create_cube(b, size=1.0)
    bmesh.ops.scale(b, vec=(w, h, d.length), verts=b.verts); bmesh.ops.translate(b, vec=(0, 0, d.length / 2), verts=b.verts)
    if bev > 0.0004: bmesh.ops.bevel(b, geom=b.edges[:], offset=min(bev, min(w, h) * 0.3), segments=1, affect="EDGES", profile=0.5)
    commit(o, b, m, L if M is None else M @ L)
def pipe(o, m, pts, r, seg=6):
    pts = [Vector(p) for p in pts]
    for p0, p1 in zip(pts, pts[1:]): cyl(o, m, p0, p1, r, seg)
    for p in pts[1:-1]:
        b = nb(); bmesh.ops.create_uvsphere(b, u_segments=seg, v_segments=4, radius=r * 1.02); commit(o, b, m, Matrix.Translation(p))
def sign(o, C, N, w, name, th=0.003):
    """표지판(얇은 판). C: 뒷면 가운데(Unity 월드), N: 보는 쪽 법선. w: 너비(m). 글자가 바로 읽히게 u = cross(N, Y)"""
    x0, y0, x1, y1 = ATLAS["cells"][name]; AW, AH = ATLAS["size"]
    h = w * (y1 - y0) / (x1 - x0)
    N = Vector(N).normalized(); Y = Vector((0, 1, 0)); R = N.cross(Y).normalized(); C = Vector(C)
    Mx = Matrix(((R.x * w, 0, N.x * th, C.x + N.x * th / 2), (R.y * w, h, N.y * th, C.y + N.y * th / 2), (R.z * w, 0, N.z * th, C.z + N.z * th / 2), (0, 0, 0, 1)))
    bx0, by0, bx1, by1 = ATLAS["cells"]["blank"]; eu, ev = (bx0 + bx1) / 2 / AW, 1 - (by0 + by1) / 2 / AH
    def uvf(c, n):
        if n.z > 0.5: return ((x0 + (c.x + 0.5) * (x1 - x0)) / AW, 1 - (y1 - (c.y + 0.5) * (y1 - y0)) / AH)
        return (eu, ev)
    b = nb(); bmesh.ops.create_cube(b, size=1.0); commit(o, b, "Signs", Mx, uvf, smooth=False)
def FMx(P0, u, n):
    """문틀 로컬 (u 문 너비 방향, y 위, t 경첩 쪽 벽면에서 바깥) → Unity 월드"""
    return Matrix(((u[0], 0, n[0], P0[0]), (0, 1, 0, P0[1]), (u[2], 0, n[2], P0[2]), (0, 0, 0, 1)))

# =========================================================== VARCO 문짝(있으면)
VARCO = {}
try:
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import varco_prep
    VARCO.update(varco_prep.load_all(os.path.join(WORK, "varco"), TEX, WORK))
except ImportError:
    pass
for k, v in VARCO.items(): print("[doors] VARCO 문짝", k, v["tris"], "삼각형")

# =========================================================== 문틀
T = 0.045; RK = 0.008
def door_frame(o, FM, W, H, D, Fp=0.026, liner=0.016, cas=0.05, cas_back=0.05, back=0.026, embed=0.0):
    """강철 문틀: 벽 두께를 다 감싸는 속판 + 양쪽 면 문선 + 문받이 턱 + 고무 패킹 + 문지방. 경첩 면 = t 0(벽 충돌면), 문선 앞면 t = Fp"""
    B = lambda m, lo, hi, bev=0.003: box(o, m, lo, hi, bev, FM)
    for (u0, u1) in ((0, liner), (W - liner, W)): B("Frame", (u0, 0, -D - back + 0.002), (u1, H, Fp - 0.002), 0.002)
    B("Frame", (liner, H - liner, -D - back + 0.002), (W - liner, H, Fp - 0.002), 0.002)
    for (t0, t1, cw) in ((-embed, Fp, cas), (-D - back, -D + embed, cas_back)):
        B("Frame", (-cw, 0, t0), (liner, H + cw, t1), 0.004); B("Frame", (W - liner, 0, t0), (W + cw, H + cw, t1), 0.004)
        B("Frame", (liner, H - liner, t0), (W - liner, H + cw, t1), 0.004)
    s0, s1 = Fp - T - 0.004 - 0.028, Fp - T - 0.004                                                   # 문받이 턱(닫힌 문짝 바로 뒤)
    for (u0, u1) in ((liner, liner + 0.014), (W - liner - 0.014, W - liner)):
        B("Frame", (u0, 0, s0), (u1, H - liner, s1), 0.002); B("Dark", (u0 + 0.003, 0.004, s1), (u1 - 0.003, H - liner - 0.004, s1 + 0.004), 0.001)
    B("Frame", (liner + 0.014, H - liner - 0.014, s0), (W - liner - 0.014, H - liner, s1), 0.002)
    B("Dark", (liner + 0.014, H - liner - 0.011, s1), (W - liner - 0.014, H - liner - 0.003, s1 + 0.004), 0.001)
    B("Metal", (liner, 0, Fp - 0.085), (W - liner, 0.004, Fp - 0.005), 0.0015)                        # 문지방
    for k in range(1, 6): cyl(o, "Dark", (W * k / 6, 0.0035, Fp - 0.045), (W * k / 6, 0.0048, Fp - 0.045), 0.006, 6, M=FM)

# =========================================================== 문짝(경첩 축 기준 열림 각)
def leaf(o, FM, W, H, spec, Fp=0.026, liner=0.016):
    """spec: side a|b, w 너비, style glass|vent|fire, mat LeafA|LeafB, hw lever|panic, active, angle, signs[(name, s 비율, y, 너비)], closer, wedge
    문짝 로컬: x = 경첩 축에서 문 너비 방향, y 위, z = 두께(0: 닫혔을 때 경첩 쪽 면 = 활짝 열면 벽 쪽, T: 반대 면 = 활짝 열면 보이는 면)"""
    Ms = I4 if spec["side"] == "a" else Matrix(((-1, 0, 0, W), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
    FMs = FM @ Ms
    th = math.radians(spec.get("angle", 180)); c, sn = math.cos(th), math.sin(th); up = liner
    ML = Matrix(((c, 0, sn, up + RK * sn), (0, 1, 0, 0), (sn, 0, -c, Fp + RK - RK * c), (0, 0, 0, 1)))
    M = FMs @ ML
    s0 = 0.003; Wl = spec["w"]; y0 = 0.008; yt = H - liner - 0.003; Hl = yt - y0; s1 = s0 + Wl
    mat = spec["mat"]; style = spec["style"]
    def luv(cc, n):
        if abs(n.z) > 0.5: return (min(max((cc.x - s0) / Wl, 0), 1), min(max((cc.y - y0) / Hl, 0), 1))
        return (0.5, min(max((cc.y - y0) / Hl, 0), 1) * 0.5 + 0.3)
    LB = lambda m, lo, hi, bev=0.003, uvf=None: box(o, m, lo, hi, bev, M, uvf)
    holes = []
    if style == "glass": holes.append(("glass", s0 + Wl * 0.5 - 0.22, s0 + Wl * 0.5 + 0.22, 1.18, 1.93))
    if style == "fire": holes.append(("glass", s1 - 0.33, s1 - 0.17, 1.16, 1.86))
    if style == "vent": holes.append(("vent", s0 + 0.20, s1 - 0.20, 0.30, 0.60))
    vk = VARCO.get("office" if mat == "LeafA" else "steel")
    if vk is not None:
        # VARCO에서 뽑아 다듬은 문짝 본체(단위 상자) → 이 문짝 치수로. 창은 생성 모델의 것을 그대로 쓴다
        b = nb(); b.from_mesh(vk["mesh"])
        MV = M @ Matrix.Translation((s0, y0, 0)) @ Matrix.Diagonal((Wl, Hl, T, 1))
        bmesh.ops.transform(b, matrix=MV, verts=b.verts)
        if MV.to_3x3().determinant() < 0: bmesh.ops.reverse_faces(b, faces=b.faces)                     # 거울 변환이면 감는 방향을 되돌린다(법선은 손질 단계에서 바깥으로 맞춰 둠)
        if vk["mat"] not in o["mats"]: o["mats"].append(vk["mat"])
        for f in b.faces: f.material_index = o["mats"].index(vk["mat"])
        me = bpy.data.meshes.new("t"); b.to_mesh(me); b.free(); o["bm"].from_mesh(me); bpy.data.meshes.remove(me)
        holes = []
    else:
        xs = sorted({s0, s1} | {h[1] for h in holes} | {h[2] for h in holes}); ys = sorted({y0, yt} | {h[3] for h in holes} | {h[4] for h in holes})
        for i in range(len(xs) - 1):
            for j in range(len(ys) - 1):
                cx, cy = (xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2
                if any(h[1] < cx < h[2] and h[3] < cy < h[4] for h in holes): continue
                LB(mat, (xs[i], ys[j], 0), (xs[i + 1], ys[j + 1], T), 0, luv)
    for (kind, hx0, hx1, hy0, hy1) in holes:
        bw = 0.022
        for (z0, z1) in ((T, T + 0.006), (-0.006, 0)):                                                 # 유리 누름대(양면)
            LB(mat, (hx0 - bw, hy0 - bw, z0), (hx1 + bw, hy0 + 0.004, z1), 0.003, luv); LB(mat, (hx0 - bw, hy1 - 0.004, z0), (hx1 + bw, hy1 + bw, z1), 0.003, luv)
            LB(mat, (hx0 - bw, hy0 + 0.004, z0), (hx0 + 0.004, hy1 - 0.004, z1), 0.003, luv); LB(mat, (hx1 - 0.004, hy0 + 0.004, z0), (hx1 + bw, hy1 - 0.004, z1), 0.003, luv)
        if kind == "glass":
            LB("Glass", (hx0, hy0, T / 2 - 0.003), (hx1, hy1, T / 2 + 0.003), 0)
            LB("Dark", (hx0, hy0, T / 2 - 0.006), (hx1, hy0 + 0.006, T / 2 + 0.006), 0.001); LB("Dark", (hx0, hy1 - 0.006, T / 2 - 0.006), (hx1, hy1, T / 2 + 0.006), 0.001)
        else:
            n = 7
            for k in range(n):                                                                         # 환기 갤러리 살
                yk = hy0 + (hy1 - hy0) * (k + 0.5) / n
                Lm = Matrix.Translation(((hx0 + hx1) / 2, yk, T / 2)) @ Matrix.Rotation(math.radians(-38), 4, "X")
                box(o, "Frame", (-(hx1 - hx0) / 2, -0.0012, -0.026), ((hx1 - hx0) / 2, 0.0012, 0.026), 0, M @ Lm)
    # ---- 보이는 면(z = T) 철물
    kp = 0.26; hy = 1.0; hx = s1 - 0.065; act = spec.get("active", True)
    if vk is None:
        LB("Metal", (s0 + 0.018, y0 + 0.012, T), (s1 - 0.018, y0 + kp, T + 0.0016), 0.0006)            # 킥 플레이트(VARCO 문짝은 제 것이 있다)
        for (sx, sy) in ((s0 + 0.035, y0 + 0.03), (s1 - 0.035, y0 + 0.03), (s0 + 0.035, y0 + kp - 0.018), (s1 - 0.035, y0 + kp - 0.018), ((s0 + s1) / 2, y0 + 0.03), ((s0 + s1) / 2, y0 + kp - 0.018)):
            cyl(o, "Metal", (sx, sy, T + 0.0014), (sx, sy, T + 0.0028), 0.005, 6, M=M)
    elif vk.get("handle"):
        # 원본 손잡이를 떼어 낸 자리에 새 손잡이를 단다(메운 자국은 손잡이 받침판이 덮는다)
        ha = vk["handle"]; hy = y0 + Hl * (ha[2] + ha[3]) / 2; hx = min(s0 + Wl * ha[1] - 0.035, s1 - 0.055)
        if spec["hw"] == "lever":
            LB("Metal", (s0 + Wl * ha[0] - 0.012, hy - 0.125, T + 0.0002), (min(s0 + Wl * ha[1] + 0.012, s1 - 0.012), hy + 0.05, T + 0.0026), 0.001)
    if spec["hw"] == "lever" and (act or vk is not None):
        cyl(o, "Metal", (hx, hy, T), (hx, hy, T + 0.009), 0.027, 14, M=M); cyl(o, "Metal", (hx, hy, T + 0.009), (hx, hy, T + 0.052), 0.0105, 8, M=M)
        cyl(o, "Metal", (hx + 0.012, hy, T + 0.052), (hx - 0.118, hy, T + 0.052), 0.0098, 8, M=M)
        cyl(o, "Metal", (hx - 0.118, hy, T + 0.056), (hx - 0.118, hy, T + 0.028), 0.0098, 8, M=M)
        if act:
            cyl(o, "Metal", (hx, hy - 0.085, T), (hx, hy - 0.085, T + 0.006), 0.023, 14, M=M); cyl(o, "Metal", (hx, hy - 0.085, T + 0.006), (hx, hy - 0.085, T + 0.013), 0.0125, 10, M=M)
            LB("Dark", (hx - 0.0015, hy - 0.093, T + 0.0125), (hx + 0.0015, hy - 0.077, T + 0.0137), 0)    # 열쇠 구멍
            LB("Metal", (s1 - 0.0005, hy - 0.11, T / 2 - 0.012), (s1 + 0.0015, hy + 0.06, T / 2 + 0.012), 0.0005)   # 래치 면판
    elif spec["hw"] == "panic":
        LB("Metal", (s0 + 0.05, hy - 0.045, T), (s0 + 0.12, hy + 0.045, T + 0.05), 0.008)
        LB("Metal", (s1 - 0.20, hy - 0.055, T), (s1 - 0.02, hy + 0.055, T + 0.062), 0.008)
        LB("Dark", (s0 + 0.12, hy - 0.03, T + 0.002), (s1 - 0.20, hy + 0.03, T + 0.03), 0.004)
        LB("Metal", (s0 + 0.125, hy - 0.024, T + 0.03), (s1 - 0.205, hy + 0.024, T + 0.072), 0.012)        # 누름 막대
        LB("Dark", (s1 - 0.0005, hy - 0.05, T / 2 - 0.014), (s1 + 0.004, hy + 0.05, T / 2 + 0.014), 0.001)  # 래치
        if act:
            cyl(o, "Metal", (s1 - 0.11, hy + 0.14, T), (s1 - 0.11, hy + 0.14, T + 0.006), 0.022, 12, M=M)
    if not act:
        LB("Frame", (s1 - 0.022, y0 + 0.002, T), (s1 + 0.014, yt - 0.002, T + 0.003), 0.001)               # 맞닿는 띠(고정 쪽 문짝)
        for yb in (y0 + 0.16, yt - 0.16):
            LB("Metal", (s1 - 0.0005, yb - 0.09, T / 2 - 0.011), (s1 + 0.002, yb + 0.09, T / 2 + 0.011), 0.0005)   # 꽂이쇠 면판
            LB("Dark", (s1 + 0.0018, yb - 0.02, T / 2 - 0.005), (s1 + 0.0028, yb + 0.02, T / 2 + 0.005), 0)
    for (nm, fs, sy, sw) in spec.get("signs", ()):
        Cw = M @ Vector((s0 + Wl * fs, sy, T + 0.0003)); Nw = (M.to_3x3() @ Vector((0, 0, 1))).normalized()
        sign(o, Cw, Nw, sw, nm, th=0.0012)
    # ---- 경첩 3개(축 = 문틀 로컬 u = up, t = Fp + RK). 활짝 열면 양 날개가 나란히 보인다
    for yh in (0.24, y0 + Hl * 0.5, yt - 0.22):
        for (ya, yb) in ((yh - 0.051, yh - 0.018), (yh - 0.016, yh + 0.016), (yh + 0.018, yh + 0.051)):
            cyl(o, "Metal", (up, ya, Fp + RK), (up, yb, Fp + RK), RK, 10, M=FMs)
        for ye in (yh - 0.055, yh + 0.051): cyl(o, "Metal", (up, ye, Fp + RK), (up, ye + 0.004, Fp + RK), RK * 1.25, 10, M=FMs)
        box(o, "Metal", (up, yh - 0.051, Fp - 0.040), (up + 0.0022, yh + 0.051, Fp + 0.002), 0.0006, FMs)   # 문틀 쪽 날개
        LB("Metal", (s0 - 0.0022, yh - 0.051, 0.003), (s0, yh + 0.051, 0.041), 0.0006)                       # 문짝 쪽 날개
        for (dy, dz) in ((-0.035, 0.012), (0.0, 0.03), (0.035, 0.012)):
            cyl(o, "Dark", (s0 - 0.0032, yh + dy, dz + 0.002), (s0 - 0.002, yh + dy, dz + 0.002), 0.0035, 6, M=M)
            cyl(o, "Dark", (up + 0.002, yh + dy, Fp - 0.009 - dz), (up + 0.0032, yh + dy, Fp - 0.009 - dz), 0.0035, 6, M=FMs)
    # ---- 도어 클로저(미는 면): 몸통은 문짝, 팔은 위틀 아랫면 받침쇠로
    if spec.get("closer", True):
        LB("Metal", (s0 + 0.05, yt - 0.092, T), (s0 + 0.30, yt - 0.030, T + 0.046), 0.005)
        LB("Dark", (s0 + 0.044, yt - 0.088, T + 0.003), (s0 + 0.05, yt - 0.034, T + 0.043), 0.002); LB("Dark", (s0 + 0.30, yt - 0.088, T + 0.003), (s0 + 0.306, yt - 0.034, T + 0.043), 0.002)
        S = ML @ Vector((s0 + 0.105, yt - 0.018, T + 0.026)); cyl(o, "Metal", ML @ Vector((s0 + 0.105, yt - 0.034, T + 0.026)), S + Vector((0, 0.004, 0)), 0.011, 8, M=FMs)
        P = Vector((liner + 0.30, yt - 0.018, Fp - T - 0.075))
        box(o, "Metal", (liner + 0.25, H - liner - 0.014, Fp - T - 0.10), (liner + 0.35, H - liner - 0.0005, Fp - T - 0.05), 0.002, FMs)
        cyl(o, "Metal", (P.x, yt - 0.03, P.z), (P.x, H - liner - 0.012, P.z), 0.008, 8, M=FMs)
        d = P - S; dist = d.length; L1 = max(0.21, dist * 0.53); mid = (S + P) / 2
        perp = Vector((-d.z, 0, d.x)).normalized()
        if perp.z < 0: perp = -perp
        E = mid + perp * math.sqrt(max(L1 * L1 - (dist / 2) ** 2, 0.0001))
        bar(o, "Metal", S, E, 0.022, 0.006, 0.002, M=FMs); bar(o, "Metal", E + Vector((0, -0.007, 0)), P + Vector((0, -0.007, 0)), 0.018, 0.006, 0.002, M=FMs)
        cyl(o, "Dark", E + Vector((0, -0.012, 0)), E + Vector((0, 0.005, 0)), 0.008, 8, M=FMs)
    if spec.get("wedge", False):
        b = nb(); xa, xb = s1 - 0.20, s1 - 0.08                                                              # 문 괴는 고무 쐐기
        pts = [(xa, 0, T - 0.012), (xb, 0, T - 0.012), (xb, 0, T + 0.10), (xa, 0, T + 0.10), (xa, 0.034, T - 0.012), (xb, 0.034, T - 0.012), (xb, 0.004, T + 0.10), (xa, 0.004, T + 0.10)]
        v = [b.verts.new(p) for p in pts]
        for f in ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)): b.faces.new([v[i] for i in f])
        commit(o, b, "Dark", M, smooth=False)

# =========================================================== 1~3. 홀 칸막이 양문(경비실·사무실·자재 보관실): 방 쪽으로 활짝 열어 벽에 붙임(옛 문짝과 같은 자리)
for (nm, a0, style, plate_nm) in (("Door_Guard", -12.2, "glass", "room_guard"), ("Door_Office", -4.2, "glass", "room_office"), ("Door_Storage", 1.8, "vent", "room_storage")):
    o = obj(nm, origin=(a0 + 0.9, 0, 14.25)); W, H, D = 1.8, 2.3, 0.5
    FM = FMx((a0, 0, 14.5), (1, 0, 0), (0, 0, 1))
    door_frame(o, FM, W, H, D)
    lw = (W - 2 * 0.016 - 0.009) / 2
    leaf(o, FM, W, H, dict(side="a", w=lw, style=style, mat="LeafA", hw="lever", active=True, signs=[("push", 0.80, 1.22, 0.10)]))
    leaf(o, FM, W, H, dict(side="b", w=lw, style=style, mat="LeafA", hw="lever", active=False, signs=[("closeplease", 0.5, 1.05, 0.30)] if style == "vent" else []))
    sign(o, (a0 + 0.9, 2.47, 13.974), (0, 0, -1), 0.44, plate_nm, th=0.004)                              # 복도 쪽 문 위 방 이름판
    for e in (-1, 1): cyl(o, "Metal", (a0 + 0.9 + e * 0.19, 2.47, 13.969), (a0 + 0.9 + e * 0.19, 2.47, 13.9735), 0.006, 6)
    for xw in (a0 - 0.80, a0 + W + 0.80):                                                                # 벽 문 받침(고무 끝)
        cyl(o, "Metal", (xw, 0.10, 14.51), (xw, 0.10, 14.538), 0.007, 8); cyl(o, "Dark", (xw, 0.10, 14.538), (xw, 0.10, 14.548), 0.014, 10)

# =========================================================== 4. 홀 → 사무동 복도 방화문(벽 두께 1 m): 홀 쪽으로 활짝 열어 벽에 붙임
o = obj("Door_HallCorridor", origin=(-5.3, 0, 11.5)); W, H, D = 1.8, 2.4, 1.0
FM = FMx((-6.2, 0, 11.0), (1, 0, 0), (0, 0, -1))
door_frame(o, FM, W, H, D, embed=0.03)
lw = (W - 2 * 0.016 - 0.009) / 2
leaf(o, FM, W, H, dict(side="a", w=lw, style="fire", mat="LeafB", hw="panic", active=True, wedge=True, signs=[("fire", 0.40, 1.52, 0.26)]))
leaf(o, FM, W, H, dict(side="b", w=lw, style="fire", mat="LeafB", hw="panic", active=False, wedge=True, signs=[("closeplease", 0.42, 1.50, 0.28)]))
box(o, "Frame", (-5.58, 2.535, 10.972), (-5.02, 2.705, 11.03), 0.003)
sign(o, (-5.3, 2.62, 10.972), (0, 0, -1), 0.50, "room_annex", th=0.004)                                 # 홀 쪽 문 위
box(o, "Frame", (-5.58, 2.50, 11.98), (-5.02, 2.70, 12.026), 0.003)
sign(o, (-5.3, 2.60, 12.026), (0, 0, 1), 0.52, "exit", th=0.004)                                        # 복도 쪽 문 위 비상구

# =========================================================== 5. 사무동 서문(바깥문, 벽 두께 1 m): 바깥으로 활짝 열어 외벽에 붙임. 큰 문짝 + 작은 문짝(홈통·실외기 받침을 피한 너비)
o = obj("Door_AnnexWest", origin=(-15.5, 0, 12.9)); W, H, D = 1.8, 2.4, 1.0
FM = FMx((-16.0, 0, 12.0), (0, 0, 1), (-1, 0, 0))
door_frame(o, FM, W, H, D, Fp=0.052, liner=0.03, cas=0.09)
leaf(o, FM, W, H, dict(side="a", w=0.945, style="fire", mat="LeafB", hw="panic", active=True, wedge=True, signs=[("closeplease", 0.42, 1.50, 0.28)]), Fp=0.052, liner=0.03)
leaf(o, FM, W, H, dict(side="b", w=0.786, style="fire", mat="LeafB", hw="panic", active=False, wedge=True, signs=[]), Fp=0.052, liner=0.03)
box(o, "Frame", (-15.02, 2.50, 12.62), (-14.974, 2.70, 13.18), 0.003)
sign(o, (-14.974, 2.60, 12.9), (1, 0, 0), 0.52, "exit", th=0.004)                                       # 복도 안쪽 문 위 비상구

# =========================================================== 6. 보안문 2개 덧붙임(문짝·문틀은 실내 작업의 SecDoorLeaf·SecDoorFrames 그대로)
R0 = Matrix.Identity(4); RS = Matrix(((0, 0, 1, 0), (0, 1, 0, 0), (1, 0, 0, 0), (0, 0, 0, 1)))
def sec_leaf_addon(name, center, Wd, Hd, R, sign_nm):
    """문짝에 붙어 같이 움직이는 것. 문틀 가운데 틈(±7.5 cm)에 들어가야 하므로 ±6.8 cm 안쪽으로만"""
    o = obj(name, origin=center); M = Matrix.Translation(center) @ R; hw, hh = Wd / 2, Hd / 2; top = hh - 0.02
    for e in (-1, 1):
        Nw = (M.to_3x3() @ Vector((0, 0, e))).normalized()
        box(o, "Dark", (-0.325, top - 0.425, e * 0.046), (0.325, top - 0.175, e * 0.0605), 0.003, M)                 # 표지 받침판
        sign(o, M @ Vector((0, top - 0.30, e * 0.0606)), Nw, 0.62, sign_nm, th=0.0016)
        sign(o, M @ Vector((-hw + 0.056, 0.52, e * 0.0582)), Nw, 0.085, "pinch", th=0.0012)                           # 닫히는 쪽 손 끼임 주의
        box(o, "Metal", (-hw + 0.118, -0.31, e * 0.0596), (-hw + 0.262, 0.09, e * 0.0612), 0.0008, M)                 # 오목 손잡이 둘레판
        box(o, "Dark", (-hw + 0.150, -0.28, e * 0.0610), (-hw + 0.230, 0.06, e * 0.0618), 0.0006, M)
        box(o, "Metal", (-hw + 0.165, -0.26, e * 0.0616), (-hw + 0.180, 0.04, e * 0.0672), 0.003, M)                  # 손가락 거는 턱
        box(o, "Metal", (-hw + 0.012, -hh + 0.31, e * 0.0582), (hw - 0.012, -hh + 0.335, e * 0.0596), 0.0006, M)      # 경고 빗금 위 마감 띠
    box(o, "Dark", (-hw - 0.004, -hh + 0.01, -0.030), (-hw + 0.006, top - 0.01, 0.030), 0.003, M)                     # 닫히는 모서리 고무
    for xk in (-hw * 0.55, hw * 0.55):                                                                                 # 위 매달림 쇠(롤러 행거)
        box(o, "Metal", (xk - 0.07, top - 0.05, -0.064), (xk + 0.07, top + 0.004, 0.064), 0.003, M)
        box(o, "Metal", (xk - 0.012, top, -0.008), (xk + 0.012, hh - 0.004, 0.008), 0.002, M)
        for e in (-1, 1): cyl(o, "Dark", M @ Vector((xk + e * 0.045, top - 0.025, -0.066)), M @ Vector((xk + e * 0.045, top - 0.025, 0.066)), 0.008, 6)
def sec_fixed(o, F, hw, H, wall_pos, wall_n):
    """문틀 로컬(u, y, t). 위 레일 덮개, 바닥 길잡이 롤러, 안쪽 벽의 퇴실 단추·비상 열림 상자"""
    B = lambda m, lo, hi, bev=0.003: box(o, m, lo, hi, bev, F)
    B("Dark", (-hw + 0.02, H - 0.017, -0.072), (hw - 0.02, H - 0.004, 0.072), 0.002)                                   # 위 레일(가운데 틈을 막는 덮개)
    B("Metal", (-hw + 0.02, H - 0.030, -0.074), (hw - 0.02, H - 0.017, -0.066), 0.001); B("Metal", (-hw + 0.02, H - 0.030, 0.066), (hw - 0.02, H - 0.017, 0.074), 0.001)
    for t in (-0.071, 0.071): cyl(o, "Dark", (hw - 0.06, 0.012, t), (hw - 0.06, 0.05, t), 0.012, 8, M=F)               # 바닥 길잡이 롤러(문짝 양옆)
    Nw = Vector(wall_n); Rw = Nw.cross(Vector((0, 1, 0))).normalized(); C = Vector(wall_pos)
    def wb(m, a0, a1, y0, y1, d0, d1, bev=0.004):
        p = C + Rw * a0 + Nw * d0; q = C + Rw * a1 + Nw * d1
        box(o, m, (p.x, y0, p.z), (q.x, y1, q.z), bev)
    wb("Metal", -0.06, 0.06, 1.12, 1.30, 0.0, 0.042); sign(o, C + Vector((0, 1.21, 0)) + Nw * 0.0422, Nw, 0.11, "exitbtn", th=0.001)
    cyl(o, "Dark", C + Vector((0, 1.243, 0)) + Nw * 0.043, C + Vector((0, 1.243, 0)) + Nw * 0.052, 0.022, 12)
    wb("Frame", 0.12, 0.26, 1.12, 1.30, 0.0, 0.055); sign(o, C + Rw * 0.19 + Vector((0, 1.21, 0)) + Nw * 0.0552, Nw, 0.13, "emerg", th=0.001)
    pipe(o, "Metal", [C + Vector((0, 1.30, 0)) + Nw * 0.02, C + Vector((0, 2.9, 0)) + Nw * 0.02], 0.009)
    pipe(o, "Metal", [C + Rw * 0.19 + Vector((0, 1.30, 0)) + Nw * 0.02, C + Rw * 0.19 + Vector((0, 2.9, 0)) + Nw * 0.02], 0.009)
    for yc in (1.7, 2.4):
        wb("Dark", -0.02, 0.02, yc - 0.012, yc + 0.012, 0.0, 0.034, 0.002); wb("Dark", 0.17, 0.21, yc - 0.012, yc + 0.012, 0.0, 0.034, 0.002)
sec_leaf_addon("SecLeafAddon_Front", (10.0, 1.3, 11.5), 2.0, 2.6, R0, "secure_front")
sec_leaf_addon("SecLeafAddon_Side", (5.5, 1.2, 12.9), 1.8, 2.4, RS, "secure_side")
so = obj("SecDoorExtras", origin=(8.0, 0, 12.0))
sec_fixed(so, Matrix.Translation((10.0, 0, 11.5)) @ R0, 1.0, 2.6, (8.45, 0, 12.012), (0, 0, 1))        # 정문: 서버실 안 남벽(z 12)
sec_fixed(so, Matrix.Translation((5.5, 0, 12.9)) @ RS, 0.9, 2.4, (6.55, 0, 12.012), (0, 0, 1))         # 옆문: 서버실 안 남벽

# =========================================================== 7. 하역문 안쪽(홀 쪽) 문틀: 모서리 보호 앵글 · 위 앵글 · 셔터 조작함 · 표지. 셔터·길잡이 홈·덮개 상자는 바깥 작업 것 그대로
o = obj("LoadingDoorKit", origin=(-15.0, 0, -1.0))
Z0, Z1, HT, XI = -3.0, 1.0, 3.5, -15.0
for (zc, e) in ((Z0, -1), (Z1, 1)):
    for (ya, yb, m) in ((0.0, 1.2, "Hazard"), (1.2, HT + 0.10, "Frame")):
        box(o, m, (XI - 0.03, ya, zc), (XI + 0.008, yb, zc + e * 0.10), 0.002)                           # 벽면 쪽 날개
        box(o, m, (XI - 0.14, ya, zc - e * 0.008), (XI + 0.008, yb, zc + e * 0.0005), 0.002)             # 문틈 쪽 날개
    for yb in (0.25, 0.95, 1.9, 2.9):
        cyl(o, "Metal", (XI + 0.008, yb, zc + e * 0.05), (XI + 0.013, yb, zc + e * 0.05), 0.011, 6)
    box(o, "Metal", (XI - 0.14, 0.0, zc - e * 0.012), (XI + 0.012, 0.012, zc + e * 0.11), 0.002)        # 바닥 고정판
box(o, "Frame", (XI - 0.03, HT, Z0 - 0.10), (XI + 0.008, HT + 0.10, Z1 + 0.10), 0.002)
box(o, "Frame", (XI - 0.14, HT - 0.0005, Z0), (XI + 0.008, HT + 0.008, Z1), 0.002)
box(o, "Metal", (XI - 0.84, 0.0, Z0 + 0.008), (XI - 0.01, 0.006, Z1 - 0.008), 0.002)                    # 문턱 철판(벽 두께 안쪽, 셔터 길잡이 앞까지)
for k in range(9): box(o, "Dark", (XI - 0.80, 0.006, Z0 + 0.25 + k * 0.44), (XI - 0.05, 0.0085, Z0 + 0.27 + k * 0.44), 0.0006)   # 미끄럼 막이 줄
zc = 1.50                                                                                                 # 조작함(홀 안 벽, 문 북쪽)
box(o, "Frame", (XI - 0.03, 1.18, zc - 0.10), (XI + 0.085, 1.56, zc + 0.10), 0.006)
sign(o, (XI + 0.0852, 1.37, zc), (1, 0, 0), 0.16, "shutter_ctrl", th=0.0012)
for yb in (1.455, 1.37, 1.285): cyl(o, "Dark", (XI + 0.086, yb, zc + 0.036), (XI + 0.098, yb, zc + 0.036), 0.019, 10)
box(o, "Metal", (XI + 0.085, 1.20, zc + 0.086), (XI + 0.092, 1.30, zc + 0.098), 0.001)                    # 자물쇠 고리
pipe(o, "Metal", [(XI + 0.02, 1.56, zc), (XI + 0.02, 3.86, zc), (XI + 0.02, 3.86, Z1 - 0.30)], 0.012)
for yb in (2.1, 2.9, 3.6): box(o, "Dark", (XI - 0.03, yb - 0.015, zc - 0.022), (XI + 0.036, yb + 0.015, zc + 0.022), 0.002)
box(o, "Frame", (XI - 0.03, 3.78, Z1 - 0.42), (XI + 0.06, 3.94, Z1 - 0.26), 0.004)                        # 전선 연결함
box(o, "Frame", (XI - 0.03, 1.79, zc - 0.19), (XI + 0.006, 1.93, zc + 0.23), 0.002)
sign(o, (XI + 0.006, 1.86, zc + 0.02), (1, 0, 0), 0.40, "nostand", th=0.003)
box(o, "Frame", (XI - 0.03, 3.75, -1.48), (XI + 0.012, 4.15, -0.52), 0.004)
sign(o, (XI + 0.012, 3.95, -1.0), (1, 0, 0), 0.90, "loading", th=0.004)                                   # 문 위 '하역문 1'

# 축 확인 상자: 원점 Unity (1,2,3), 메시 (1,2,3)~(1.1,2.2,3.3)
box(obj("AxisProbe", origin=(1, 2, 3)), "Frame", (1, 2, 3), (1.1, 2.2, 3.3), 0)

# =========================================================== 물체 만들기
def get_mat(name):
    full = name if name.startswith("BgDoor_") else "BgDoor_" + name
    m = bpy.data.materials.get(full)
    if m: return m
    m = bpy.data.materials.new(full); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(b.outputs[0], out.inputs[0])
    bc = f"{TEX}/{full}_BaseColor.png"
    if os.path.exists(bc):
        def img(fn, nc):
            n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{TEX}/{full}_{fn}.png")
            if nc: n.image.colorspace_settings.name = "Non-Color"; n.image.alpha_mode = "CHANNEL_PACKED"
            return n
        tb = img("BaseColor", False); nt.links.new(tb.outputs[0], b.inputs["Base Color"])
        if os.path.exists(f"{TEX}/{full}_Mask.png"):
            tm = img("Mask", True); sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(tm.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], b.inputs["Metallic"])
            inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
            nt.links.new(tm.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
        if os.path.exists(f"{TEX}/{full}_Normal.png"):
            tn = img("Normal", True); nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
        if name == "Glass":
            nt.links.new(tb.outputs["Alpha"], b.inputs["Alpha"])
            try: m.surface_render_method = "BLENDED"
            except Exception: pass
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
    me.set_sharp_from_angle(angle=math.radians(40))
    tri = ob.modifiers.new("tri", "TRIANGULATE"); tri.quad_method = "BEAUTY"; tri.ngon_method = "BEAUTY"; tri.keep_custom_normals = False
    wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL"); wn.keep_sharp = True; wn.weight = 100; wn.mode = "FACE_AREA"
    dg = bpy.context.evaluated_depsgraph_get(); ev = ob.evaluated_get(dg); em = ev.to_mesh()
    n = len(em.polygons); ev.to_mesh_clear()
    report[name] = dict(tris=n, mats=[x if x.startswith("BgDoor_") else "BgDoor_" + x for x in d["mats"]], origin=[round(v, 4) for v in d["origin"]])
    if name != "AxisProbe": total += n
report["_total_tris"] = total; report["_varco"] = sorted(VARCO.keys())
print("[doors] " + " | ".join(f"{k} {v['tris']}" for k, v in report.items() if k[0] != "_") + f" | 합계 {total}")
json.dump(report, open(os.path.join(WORK, "doors_info.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
os.makedirs(os.path.dirname(FBX), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH"}, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                         bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORK, "doors.blend"))
print("[doors] FBX", FBX)
if SHOTS:
    import render_doors
    render_doors.run(SHOTS, WORK, U)
