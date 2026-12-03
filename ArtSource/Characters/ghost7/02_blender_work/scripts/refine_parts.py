# 새 하드서피스 부품 생성(손·등 팩·허리 포드) - refine_ai_parts.py에서 쓴다.
# 모든 부품은 bmesh 하나에 쌓고, 면의 material_index를 "색 칸(swatch)" 번호로 쓴다(나중에 UV를 그 칸으로 보낸다).
# 단위 m, Blender 좌표(캐릭터는 -Y를 보고 왼쪽이 +X, 위가 +Z). detail: 0=LOD0, 1=LOD1, 2=LOD2
import bmesh, math
from mathutils import Matrix, Vector

ARMOR, DARK, GRAPHITE, CYAN = 0, 1, 2, 3      # 재질 칸 번호(텍스처의 질감 블록)
WEAR = 4                                      # +4 = 같은 재질의 모서리 마모 변형(깎인 면에 씀)

def T(x, y, z): return Matrix.Translation((x, y, z))
def Rx(d): return Matrix.Rotation(math.radians(d), 4, 'X')
def Ry(d): return Matrix.Rotation(math.radians(d), 4, 'Y')
def Rz(d): return Matrix.Rotation(math.radians(d), 4, 'Z')
def S(x, y, z): return Matrix.Diagonal((x, y, z, 1))

class Kit:
    def __init__(self):
        self.bm = bmesh.new()

    def box(self, M, x0, x1, w, t, tag, bevel=0.0, seg=1, taper=1.0, taper_t=None, zoff=0.0):
        """M 좌표계에서 x0..x1 길이, 폭 w(y), 두께 t(z)인 상자. x1 쪽 단면을 taper배로 좁힌다. bevel>0이면 모든 모서리를 깎는다."""
        bm = self.bm
        tt = taper if taper_t is None else taper_t
        vs = []
        for x, sw, st in ((x0, 1.0, 1.0), (x1, taper, tt)):
            for y, z in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                vs.append(bm.verts.new(M @ Vector((x, y * w / 2 * sw, z * t / 2 * st + zoff))))
        F = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        fs = [bm.faces.new([vs[i] for i in f]) for f in F]
        for f in fs: f.material_index = tag
        if bevel > 0:
            es = list({e for f in fs for e in f.edges})
            r = bmesh.ops.bevel(bm, geom=es + vs, offset=bevel, offset_type='OFFSET', segments=seg, profile=0.5,
                                affect='EDGES', clamp_overlap=True)
            wt = tag + WEAR if tag in (ARMOR, DARK, GRAPHITE) else tag   # 깎인 모서리 면 = 마모 칸
            for f in r['faces']: f.material_index = wt
        return fs

    def cyl(self, M, r1, r2, depth, sides, tag):
        """M 좌표계 원점 중심, 로컬 Z축 방향 원기둥(타원은 M에 배율을 넣는다)"""
        bm = self.bm
        r = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=sides, radius1=r1, radius2=r2, depth=depth, matrix=M)
        fs = {f for v in r['verts'] for f in v.link_faces}
        for f in fs: f.material_index = tag
        return fs

    def finish(self):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return bm

# ------------------------------------------------------------------ 손(왼손 기준, 오른손은 거울)
# 손목 기준점 W(팔뚝 자른 단면 중심)에서 +X가 손가락 방향, -Y가 엄지 쪽(손바닥이 아래, T자세)
FINGERS = [  # (y, 폭, 두께, 마디 길이 3개, 굽힘 3개(도), 벌림(도))
    (-0.0320, 0.0190, 0.0170, (0.040, 0.026, 0.021), (12, 20, 15), -6),
    (-0.0105, 0.0200, 0.0178, (0.044, 0.028, 0.022), (15, 23, 17), -1.5),
    (0.0110, 0.0190, 0.0170, (0.041, 0.026, 0.021), (19, 27, 19), 3),
    (0.0315, 0.0160, 0.0150, (0.032, 0.021, 0.018), (24, 31, 21), 7.5),
]

def hand(kit, W, half_y, half_z, detail):
    M0 = T(*W)
    bev = (0.0028, 0.0, 0.0)[detail]
    bev_big = 0.006 if detail == 0 else (0.005 if detail == 1 else 0.0)
    seg = 1
    jsides = (10, 6, 0)[detail]
    # 손목 베어링(팔뚝 커프 안으로 1.2cm 들어감): 납작한 타원 원기둥
    sides_w = (16, 10, 8)[detail]
    kit.cyl(M0 @ T(0.006, 0, 0) @ Ry(90) @ S(half_z * 0.78, half_y * 0.80, 1), 1, 1, 0.034, sides_w, DARK)
    # 손바닥 덩어리(손목 쪽이 좁고 손가락 쪽이 넓은 판)
    kit.box(M0 @ T(0, -0.001, -0.001), 0.020, 0.106, 0.074, 0.034, GRAPHITE, bevel=bev_big, seg=seg, taper=1.19, taper_t=0.88)
    # 손등 장갑판(밝은 얇은 판, 손바닥 덩어리 위에 얹힘)
    kit.box(M0 @ T(0, -0.001, 0.0158) @ Ry(-2.5), 0.032, 0.098, 0.058, 0.006, ARMOR, bevel=(0.002, 0.0015, 0)[detail], seg=1, taper=1.13)
    # 손가락
    for (y, w, t, Ls, curl, splay) in FINGERS:
        M = M0 @ T(0.106, y, 0.002) @ Rz(splay)
        for k in range(3):
            M = M @ Ry(curl[k])
            r = t * 0.44
            if jsides:   # 관절 원기둥(축 = 손가락 폭 방향)
                kit.cyl(M @ Rx(90), r, r, w * 0.84, jsides, DARK)
            L = Ls[k]
            tip = (k == 2)
            kit.box(M, r * 0.55 if jsides else 0.0, L - (0.0 if tip else r * 0.35), w * (1 - 0.06 * k), t * (1 - 0.06 * k), ARMOR,
                    bevel=(bev * (1.5 if tip else 1.0)), seg=seg, taper=(0.72 if tip else 0.92), taper_t=(0.62 if tip else 0.95))
            M = M @ T(L, 0, 0)
    # 엄지: 손바닥 앞쪽(-Y) 손목 가까이에서 앞·아래로
    # 앞(-Y)·손가락 쪽(+X)으로 뻗고 조금만 내려가며, 마디는 손바닥 아래(+Y·아래)로 감긴다
    M = M0 @ T(0.036, -0.034, -0.006) @ Rz(-48) @ Ry(10) @ Rx(50)
    tw, tt = 0.021, 0.019
    if jsides: kit.cyl(M @ Rx(90), tt * 0.5, tt * 0.5, tw * 0.9, jsides, DARK)
    kit.box(M, 0.004, 0.034, tw, tt, GRAPHITE, bevel=bev, seg=seg, taper=0.92)
    M = M @ T(0.034, 0, 0)
    for k, (L, c) in enumerate(((0.028, 14), (0.024, 18))):
        M = M @ Ry(c)
        r = tt * 0.42
        if jsides: kit.cyl(M @ Rx(90), r, r, tw * 0.82, jsides, DARK)
        tip = (k == 1)
        kit.box(M, r * 0.55 if jsides else 0.0, L, tw * (0.94 - 0.05 * k), tt * (0.92 - 0.05 * k), ARMOR,
                bevel=bev * (1.5 if tip else 1.0), seg=seg, taper=(0.72 if tip else 0.92), taper_t=(0.62 if tip else 0.95))
        M = M @ T(L, 0, 0)

# ------------------------------------------------------------------ 등 배터리 팩(왼쪽 어깨뼈 뒤, 위가 바깥으로 기욺)
def back_pack(kit, C, w, h, y_in, depth, tilt, detail, taper=0.8, lean=0.0):
    """C=(x,z) 중심, w=아래 폭(x), h=높이(z), y_in=몸 쪽 면의 y, depth=두께(+Y로), tilt=Y축 기울기(도), taper=위 폭/아래 폭"""
    # 로컬 축: x->위(+Z), y->옆(+X), z->뒤(+Y)
    B = Matrix(((0, 1, 0, 0),   # world x = local y
                (0, 0, 1, 0),   # world y = local z
                (1, 0, 0, 0),   # world z = local x
                (0, 0, 0, 1)))
    M = T(C[0], y_in, C[1]) @ Ry(tilt) @ Rx(-lean) @ B      # lean: 등 기울기(도, +면 위쪽이 뒤로)
    bev = (0.012, 0.010, 0.0)[detail]; seg = (3, 1, 1)[detail]
    tt = 0.86
    def wd(x): t = (x + h / 2) / h; return w * (1 + (taper - 1) * t)            # 높이 x에서 본체 폭
    def dp(x): t = (x + h / 2) / h; return depth * (1 - (1 - tt) / 2 * t)       # 높이 x에서 바깥 면 높이
    # 본체(흑연색, 모서리가 둥근 사다리꼴 - 위로 갈수록 좁고 얇음)
    kit.box(M @ T(0, 0, depth / 2), -h / 2, h / 2, w, depth, GRAPHITE, bevel=bev, seg=seg, taper=taper, taper_t=tt)
    # 가운데 등뼈 판(밝은 장갑, 좁고 긴 칼집 덮개)
    a, b_ = -h / 2 + 0.022, h / 2 - 0.028
    kit.box(M @ T(0, 0, dp((a + b_) / 2) + 0.002), a, b_, wd(a) * 0.40, 0.009, ARMOR, bevel=(0.004, 0.003, 0)[detail], seg=1,
            taper=wd(b_) / wd(a) * 0.9, taper_t=1.0)
    # 셀 띠 3줄(본체를 가로지르는 어두운 띠 - 배터리 셀 구획)
    if detail < 2:
        for s in (-0.26, 0.02, 0.28):
            x = s * h
            kit.box(M @ T(0, 0, dp(x) / 2 + 0.001), x - 0.006, x + 0.006, wd(x) + 0.006, dp(x) + 0.006, DARK,
                    bevel=0.0015 if detail == 0 else 0, seg=1)
    # 발광 선 1줄(등뼈 판 옆, 아래쪽 두 칸에 걸쳐 세로)
    a, b_ = -0.26 * h + 0.012, 0.02 * h - 0.012
    kit.box(M @ T(0, wd((a + b_) / 2) * 0.29, dp((a + b_) / 2) + 0.0012), a, b_, 0.0045, 0.003, CYAN)
    # 위 끝 단자(작은 원기둥 2개)
    if detail < 2:
        for dy in (-wd(h / 2) * 0.22, wd(h / 2) * 0.22):
            kit.cyl(M @ T(h / 2 + 0.003, dy, dp(h / 2) * 0.5) @ Ry(90), 0.008, 0.008, 0.016, (10, 6)[detail], DARK)

# ------------------------------------------------------------------ 허리 포드(오른쪽 엉덩이 바깥, 바깥 법선 n)
def hip_pod(kit, C, n, w, h, depth, detail):
    n = Vector(n); n.z = 0; n.normalize()
    up = Vector((0, 0, 1)); side = n.cross(up).normalized()   # 오른손 좌표계(up x side = n)
    # 로컬 x=위, y=옆, z=바깥
    B = Matrix(((up.x, side.x, n.x, C[0]), (up.y, side.y, n.y, C[1]), (up.z, side.z, n.z, C[2]), (0, 0, 0, 1)))
    bev = (0.009, 0.007, 0.0)[detail]; seg = (2, 1, 1)[detail]
    # 몸에 붙는 받침판(어두움)
    kit.box(B @ T(0, 0, 0.006), -h / 2 - 0.006, h / 2 + 0.006, w + 0.012, 0.012, DARK, bevel=0.003 if detail < 2 else 0, seg=1)
    # 본체
    kit.box(B @ T(0, 0, 0.012 + depth / 2), -h / 2, h / 2, w, depth, GRAPHITE, bevel=bev, seg=seg, taper=0.94, taper_t=0.94)
    # 바깥 덮개(밝은 판)
    kit.box(B @ T(0, 0, 0.012 + depth + 0.002), -h / 2 + 0.016, h / 2 - 0.022, w * 0.74, 0.008, ARMOR, bevel=0.003 if detail < 2 else 0, seg=1)
    # 발광 선 1줄(가로)
    kit.box(B @ T(h * 0.30, 0, 0.012 + depth + 0.0065), -0.0022, 0.0022, w * 0.56, 0.003, CYAN)
    # 위쪽 벨트 고리
    if detail < 2:
        kit.box(B @ T(0, 0, 0.012), h / 2 - 0.004, h / 2 + 0.026, w * 0.36, 0.010, DARK, bevel=0.002 if detail == 0 else 0, seg=1)
