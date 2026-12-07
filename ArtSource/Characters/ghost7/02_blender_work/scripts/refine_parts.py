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

# ------------------------------------------------------------------ 손(왼손 기준, 오른손은 거울) - 7차 재설계
# 손목 기준점 W(팔뚝 자른 단면 중심)에서 +X가 손가락 방향, -Y가 엄지 쪽, +Z가 손등(손바닥이 아래, T자세). Ry(+)는 손바닥 쪽으로 굽힘.
# 해부학 비율: 가운데 손가락 기준 검지·약지 93%, 새끼 75%, 마디 길이 1 : 0.65 : 0.5, 관절 줄은 새끼 쪽으로 갈수록 낮게.
# 10차 이완 자세: 힘 뺀 반쯤 쥔 손. 손가락 뼈가 없어 이 모양이 모든 동작에 그대로 보인다.
# 손가락은 거의 붙이되 서로 0.5mm 이상 띄우고, 엄지는 숙이지 않고 검지 옆에 둔다(숙이면 집게로 읽힌다).
MID_LEN = 0.090
FINGERS = [  # (이름, y, 관절 줄 x, z, 폭, 두께, 길이 비, 굽힘 3개(도), 벌림(도), 비틀림(도))
    ("index",  -0.0270, 0.104, 0.0015, 0.0186, 0.0166, 0.93, (25, 25, 10), -2.5, -2.0),
    ("middle", -0.0075, 0.107, 0.0025, 0.0194, 0.0172, 1.00, (30, 30, 12), -0.8, 0.0),
    ("ring",    0.0118, 0.103, 0.0010, 0.0182, 0.0163, 0.93, (35, 35, 14), 0.8, 1.5),
    ("pinky",   0.0295, 0.095, -0.0025, 0.0157, 0.0140, 0.75, (35, 35, 15), 2.5, 3.5),
]
THUMB = dict(open=-20, drop=10, roll=55, curl=(10, 15))   # 벌림, 숙임, 돌림, 마디 굽힘(도)
THUMB_ROOT, THUMB_LEN, THUMB_W = (0.032, -0.028, -0.010), (0.040, 0.030, 0.025), (0.0215, 0.0190)   # 엄지 뿌리(W 기준), 손허리·두 마디 길이, 폭·두께
JCAP = 0.48   # 관절 캡 반지름 / 손가락 두께. 0.5를 넘으면 마디가 불거져 로봇 관절로 읽힌다.
SEG_RATIO = (1.0, 0.65, 0.5)
SEG_GAP = 0.0015            # 마디 통이 관절에서 떨어진 거리(관절 캡이 메운다)
SEG_TAPER = (0.90, 0.80)    # 마디 끝 폭 / 시작 폭(첫·둘째 마디, 끝마디)
SEG_STEP = 0.97             # 다음 마디 시작 폭 / 앞 마디 끝 폭

def finger_frames(fingers=None, thumb=None, M0=None):
    """손가락별 (굽힘 전 뿌리 좌표계, 마디 좌표계 3개, 마디 길이 3개). 마디 좌표계: 원점 = 관절, +X = 마디 방향, Y = 굽힘 축.
    키는 FINGERS의 이름과 "thumb"(엄지는 손허리 + 2마디). hand()의 모양과 손가락 뼈(fingers.py)가 함께 쓴다."""
    fingers = FINGERS if fingers is None else fingers; thumb = THUMB if thumb is None else thumb
    M0 = Matrix.Identity(4) if M0 is None else M0
    out = {}
    for (name, y, x0, z0, w, t, lr, curl, splay, twist) in fingers:
        Ls = [MID_LEN * lr * s / sum(SEG_RATIO) for s in SEG_RATIO]
        M = base = M0 @ T(x0, y, z0) @ Rz(splay) @ Rx(twist); fr = []
        for k in range(3):
            M = M @ Ry(curl[k]); fr.append(M); M = M @ T(Ls[k], 0, 0)
        out[name] = (base, fr, Ls)
    M = base = M0 @ T(*THUMB_ROOT) @ Rz(thumb["open"]) @ Ry(thumb["drop"]) @ Rx(thumb["roll"]); fr = [M]
    M = M @ T(THUMB_LEN[0], 0, 0)
    for L, c in zip(THUMB_LEN[1:], thumb["curl"]):
        M = M @ Ry(c); fr.append(M); M = M @ T(L, 0, 0)
    out["thumb"] = (base, fr, list(THUMB_LEN))
    return out

def _seg(kit, M, L, w0, w1, flat, sides, tag, tip, detail):
    """M의 +X 방향으로 길이 L인 둥근 단면 마디(시작 폭 w0 -> 끝 폭 w1, 두께 = 폭 x flat). tip이면 둥근 끝 캡."""
    R = M @ T(L / 2, 0, 0) @ Ry(90) @ S(flat, 1, 1)
    kit.cyl(R, w0 / 2, w1 / 2, L, sides, tag)
    if tip:
        bm = kit.bm
        if detail < 2:
            r = bmesh.ops.create_uvsphere(bm, u_segments=sides, v_segments=max(4, sides // 2 + 1), radius=w1 / 2,
                                          matrix=M @ T(L, 0, 0) @ Ry(90) @ S(flat, 1, 1))
            for f in {f for v in r['verts'] for f in v.link_faces}: f.material_index = tag + WEAR if tag in (ARMOR, DARK, GRAPHITE) else tag

def rounded_slab(kit, M, x0, x1, w0, w1, r, nx, ny, ztop, zbot, tag, side_tag=None):
    """8차: 둥근 사다리꼴 판(위에서 본 모양: 길이 x0..x1, 폭 w0 -> w1, 네 모서리 반지름 r).
    격자(nx 줄 x ny 칸, 가장자리로 갈수록 촘촘)로 윗면·아랫면을 만들고 둘레를 옆면으로 잇는다.
    ztop(u, y, e), zbot(u, y, e): 윗면·아랫면 높이(u = 길이 비율 0..1, y = 가로 위치, e = 둘레까지 거리)."""
    bm = kit.bm
    us = [0.5 - 0.5 * math.cos(math.pi * i / (nx - 1)) for i in range(nx)]
    vs = [-math.cos(math.pi * j / (ny - 1)) for j in range(ny)]
    top, bot = [], []
    for u in us:
        x = x0 + (x1 - x0) * u
        hw = (w0 + (w1 - w0) * u) / 2
        d = min(x - x0, x1 - x)
        hwe = hw - r + math.sqrt(max(r * r - (r - d) ** 2, 0.0)) if d < r else hw
        rt, rb = [], []
        for v in vs:
            y = v * hwe
            e = min(hwe - abs(y), d)
            rt.append(bm.verts.new(M @ Vector((x, y, ztop(u, y, e)))))
            rb.append(bm.verts.new(M @ Vector((x, y, zbot(u, y, e)))))
        top.append(rt); bot.append(rb)
    fs = []
    for i in range(nx - 1):
        for j in range(ny - 1):
            fs.append(bm.faces.new((top[i][j], top[i + 1][j], top[i + 1][j + 1], top[i][j + 1])))
            fs.append(bm.faces.new((bot[i][j], bot[i][j + 1], bot[i + 1][j + 1], bot[i + 1][j])))
    for f in fs: f.material_index = tag
    ring = [(0, j) for j in range(ny)] + [(i, ny - 1) for i in range(1, nx)] + [(nx - 1, j) for j in range(ny - 2, -1, -1)] + [(i, 0) for i in range(nx - 2, 0, -1)]
    st = side_tag if side_tag is not None else (tag + WEAR if tag in (ARMOR, DARK, GRAPHITE) else tag)
    for k in range(len(ring)):
        a, b = ring[k], ring[(k + 1) % len(ring)]
        try:
            f = bm.faces.new((top[a[0]][a[1]], top[b[0]][b[1]], bot[b[0]][b[1]], bot[a[0]][a[1]])); f.material_index = st
        except ValueError:
            pass

def hand(kit, W, half_y, half_z, detail, fingers=None, thumb=None):
    """fingers·thumb: 손가락 표·엄지 값(기본 = 이완 손 FINGERS·THUMB). 주먹 손(make_stab_props.py)이 굽힘만 바꿔 넣는다."""
    fingers = FINGERS if fingers is None else fingers; THUMB_ = THUMB if thumb is None else thumb
    M0 = T(*W)
    bev_big = 0.006 if detail == 0 else (0.005 if detail == 1 else 0.0)
    sides = (10, 7, 5)[detail]
    jsides = (8, 6, 0)[detail]
    # 손목 베어링(팔뚝 커프 안으로 들어감)
    sides_w = (16, 10, 8)[detail]
    kit.cyl(M0 @ T(0.006, 0, 0) @ Ry(90) @ S(half_z * 0.78, half_y * 0.80, 1), 1, 1, 0.034, sides_w, DARK)
    # 8차: 손바닥 덩어리 = 모서리를 크게 둥글린 손바닥 모양(위에서 본 둥근 사다리꼴, 둘레는 베개처럼 둥글게).
    # 손등 쪽 윗면은 가로로 살짝 볼록(손등 곡률), 손바닥 쪽 아랫면은 가운데가 살짝 오목(아치).
    PN = ((10, 8), (6, 5), (3, 3))[detail]
    CURV = 3.2                                    # 손등 가로 곡률(높이 = -CURV * y^2)
    def th_(u): return 0.0160 - 0.0020 * u          # 반두께(손목 0.032 -> 손가락 쪽 0.028)
    def prof_(e, er=0.009): t_ = min(max(e / er, 0.0), 1.0); return 0.35 + 0.65 * math.sqrt(1 - (1 - t_) ** 2)
    def pal_top(u, y, e): return th_(u) * prof_(e) - CURV * y * y
    def pal_bot(u, y, e): return -th_(u) * prof_(e) + 0.0050 * max(0.0, 1 - (y / 0.036) ** 2) * prof_(e)
    MP = M0 @ T(0, -0.002, -0.001) @ Rz(-2.0)
    rounded_slab(kit, MP, 0.018, 0.105, 0.070, 0.084, 0.014, PN[0], PN[1], pal_top, pal_bot, GRAPHITE)
    # 손바닥 아치: 가운데가 살짝 오목하게 보이도록 손바닥 양 가장자리 두덩(엄지 두덩·새끼 두덩)
    if detail < 2:
        bm = kit.bm
        for (cx, cy, cz, sx, sy, sz) in ((0.050, -0.030, -0.012, 0.034, 0.022, 0.014), (0.066, 0.027, -0.012, 0.032, 0.013, 0.010)):
            r = bmesh.ops.create_uvsphere(bm, u_segments=sides, v_segments=max(4, sides // 2), radius=1.0, matrix=M0 @ T(cx, cy, cz) @ S(sx, sy, sz))
            for f in {f for v in r['verts'] for f in v.link_faces}: f.material_index = GRAPHITE
    # 8차: 손등 장갑판 = 손등 곡률을 따르는 얇은 판(두께 3mm, 이전의 절반), 손가락 쪽으로 좁아지는 둥근 사다리꼴,
    # 손목 쪽이 1.5mm 높은 경사. 손바닥 윗면(같은 곡률)에 0.5mm 묻혀 얹힘.
    QN = ((8, 6), (3, 3), (2, 2))[detail]
    xa, xb = 0.034, 0.097
    def pl_bot(u, y, e):
        x = xa + (xb - xa) * u; uu = (x - 0.018) / (0.105 - 0.018)
        return th_(uu) - 0.0005 - CURV * y * y + 0.0015 * (1 - u)
    def pl_top(u, y, e): return pl_bot(u, y, e) + 0.0030 * (0.55 + 0.45 * min(e / 0.003, 1.0))
    rounded_slab(kit, MP @ Rz(-1.5), xa, xb, 0.054, 0.046, 0.009, QN[0], QN[1], pl_top, pl_bot, ARMOR)
    # 손가락·엄지: 마디 좌표계는 finger_frames()가 정한다(손가락 뼈도 같은 좌표계를 쓴다. fingers.py)
    FR = finger_frames(fingers, THUMB_, M0)
    for (name, y, x0, z0, w, t, lr, curl, splay, twist) in fingers:
        base, fr, Ls = FR[name]
        # 손허리 관절(너클) 캡
        if jsides: kit.cyl(base @ Rx(90), t * JCAP, t * JCAP, w * 0.98, jsides, DARK)
        ww = w
        for k in range(3):
            M = fr[k]; L = Ls[k]
            w0 = ww; w1 = ww * SEG_TAPER[k == 2]
            tip = (k == 2)
            _seg(kit, M @ T(SEG_GAP, 0, 0), L - (0.0 if tip else 2 * SEG_GAP), w0, w1, t / w, sides, ARMOR, tip, detail)
            ww = w1 * SEG_STEP
            if jsides and not tip:   # 손가락 관절 캡(조금 굵고 어두운 마디)
                kit.cyl(M @ T(L, 0, 0) @ Rx(90), ww * t / w * JCAP, ww * t / w * JCAP, ww * 0.98, jsides, DARK)
    # 엄지: 손바닥 엄지 쪽 손목 가까이에서 시작, 손바닥 쪽으로 돌아 검지와 마주 봄. 손허리 + 2마디.
    _, fr, Ls = FR["thumb"]
    tw, tt = THUMB_W
    _seg(kit, fr[0], Ls[0], tw * 1.15, tw, tt / tw, sides, GRAPHITE, False, detail)   # 손허리(두덩 속으로 이어짐)
    if jsides: kit.cyl(fr[0] @ T(Ls[0], 0, 0) @ Rx(90), tt * JCAP, tt * JCAP, tw * 0.98, jsides, DARK)
    ww = tw
    for k in (1, 2):
        M = fr[k]; L = Ls[k]
        tip = (k == 2)
        _seg(kit, M @ T(0.0015, 0, 0), L - (0.0 if tip else 0.003), ww, ww * (0.9 if not tip else 0.8), tt / tw, sides, ARMOR, tip, detail)
        ww *= 0.88
        if jsides and not tip: kit.cyl(M @ T(L, 0, 0) @ Rx(90), ww * tt / tw * JCAP, ww * tt / tw * JCAP, ww * 0.98, jsides, DARK)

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
