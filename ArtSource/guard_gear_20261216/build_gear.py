# 경비 장비 3종(진압봉 · 권총집+권총 · 가슴 손전등)을 실제 치수(m)로 짓고, 한 장의 아틀라스 텍스처(1024)를 만든다. 2026-12-16
# 좌표(모든 물건 공통, 인물과 같은 Blender 기준): 앞 = -Y, 위 = +Z, 인물 오른쪽 = -X.
#   진압봉: 긴 축 +Y(끝이 +Y), 원점 = 손이 쥐는 고무 손잡이 가운데.
#   권총집: 오른쪽 허리용, 원점 = 벨트 고리 안쪽 면(몸에 닿는 면) 가운데. 몸 바깥 = -X.
#   손전등: 왼쪽 가슴 끈에 단 꺾인 머리형, 원점 = 끈 뒷면(조끼에 닿는 면) 가운데, 렌즈는 -Y(앞)를 본다.
# 실행: blender -b --factory-startup --python build_gear.py -- <출력 폴더(Weapons)> <정보 json>
import bpy, bmesh, sys, json, math, random
import numpy as np
from mathutils import Vector, Matrix

a = sys.argv[sys.argv.index('--') + 1:]
OUT, INFO = a[0], a[1]
N = 1024; T = 256  # 아틀라스 1024, 타일 256 (4×4)
PAD = 10

# ---------------- 타일(재질) 정의 ----------------
# 이름: (타일 번호, 기본색 sRGB, 거칠기, 금속, 노멀 종류, 세기, 발광)
TILES = {
    'rubber':  (0, (0.045, 0.045, 0.047), 0.86, 0.0, 'bumps', 0.55, 0),
    'shaft':   (1, (0.040, 0.041, 0.043), 0.58, 0.0, 'fine', 0.15, 0),
    'cap':     (2, (0.110, 0.112, 0.118), 0.48, 0.45, 'fine', 0.10, 0),
    'leather': (3, (0.048, 0.044, 0.041), 0.64, 0.0, 'grain', 0.16, 0),   # 1차 0.45: 게임 사진에서 돌처럼 얼룩덜룩
    'frame':   (4, (0.050, 0.051, 0.054), 0.66, 0.0, 'fine', 0.12, 0),
    'slide':   (5, (0.085, 0.087, 0.092), 0.50, 0.45, 'fine', 0.08, 0),
    'body':    (6, (0.048, 0.050, 0.054), 0.52, 0.35, 'knurl', 0.35, 0),
    'lens':    (7, (0.82, 0.82, 0.76), 0.12, 0.0, 'flat', 0.0, 1),
    'web':     (8, (0.045, 0.048, 0.045), 0.92, 0.0, 'weave', 0.60, 0),
    'stipple': (9, (0.046, 0.047, 0.050), 0.82, 0.0, 'bumps', 0.45, 0),
    'stitch':  (10, (0.080, 0.075, 0.068), 0.80, 0.0, 'weave', 0.30, 0),
}

def tile_rect(name):
    i = TILES[name][0]; cx, cy = i % 4, i // 4
    x0 = cx * T + PAD; y0 = cy * T + PAD
    return x0, y0, x0 + T - 2 * PAD, y0 + T - 2 * PAD

def uv_in_tile(name, s, t):
    x0, y0, x1, y1 = tile_rect(name)
    s = min(max(s, 0.0), 1.0); t = min(max(t, 0.0), 1.0)
    return ((x0 + s * (x1 - x0)) / N, 1.0 - (y0 + t * (y1 - y0)) / N)

# ---------------- 텍스처 만들기(numpy) ----------------
rng = np.random.default_rng(7)

def smooth_noise(h, w, scale):
    g = rng.random((h // scale + 2, w // scale + 2))
    ys = np.linspace(0, h / scale, h, endpoint=False); xs = np.linspace(0, w / scale, w, endpoint=False)
    y0 = ys.astype(int); x0 = xs.astype(int); fy = (ys - y0)[:, None]; fx = (xs - x0)[None, :]
    fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
    a_ = g[y0][:, x0]; b_ = g[y0][:, x0 + 1]; c_ = g[y0 + 1][:, x0]; d_ = g[y0 + 1][:, x0 + 1]
    return (a_ * (1 - fx) + b_ * fx) * (1 - fy) + (c_ * (1 - fx) + d_ * fx) * fy

def height_for(kind):
    yy, xx = np.mgrid[0:T, 0:T].astype(float)
    if kind == 'bumps':
        return smooth_noise(T, T, 3) * 0.7 + smooth_noise(T, T, 9) * 0.3
    if kind == 'fine':
        return smooth_noise(T, T, 2) * 0.5 + smooth_noise(T, T, 24) * 0.5
    if kind == 'grain':
        return smooth_noise(T, T, 3) * 0.6 + smooth_noise(T, T, 40) * 0.4
    if kind == 'knurl':
        return (np.sin(xx * 0.9) * np.sin(yy * 0.9)) * 0.5 + 0.5
    if kind == 'weave':
        return 0.5 + 0.25 * np.sin(xx * 1.6) + 0.25 * np.sin(yy * 0.8 + np.sin(xx * 1.6) * 0.8) + smooth_noise(T, T, 2) * 0.2
    return np.zeros((T, T))

base = np.zeros((N, N, 4)); base[..., 3] = 1
nrm = np.zeros((N, N, 4)); nrm[..., 0] = 0.5; nrm[..., 1] = 0.5; nrm[..., 2] = 1; nrm[..., 3] = 1
orm = np.zeros((N, N, 4)); orm[..., 0] = 1; orm[..., 1] = 0.6; orm[..., 3] = 1
mask = np.zeros((N, N, 4)); mask[..., 1] = 1; mask[..., 3] = 0.4   # HDRP 마스크: R 금속, G AO, B 세부, A 매끈함
emis = np.zeros((N, N, 4)); emis[..., 3] = 1

def srgb_to_lin(c):
    c = np.asarray(c, float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)

for name, (i, col, rough, metal, kind, strength, em) in TILES.items():
    cx, cy = i % 4, i // 4
    sl = (slice(cy * T, cy * T + T), slice(cx * T, cx * T + T))
    h = height_for(kind)
    var = smooth_noise(T, T, 16) - 0.5   # 얼룩(평평한 CG 색 방지, 작게)
    c = np.array(col)[None, None, :] * (1 + var[..., None] * 0.18 + (h[..., None] - 0.5) * 0.10)
    base[sl[0], sl[1], :3] = np.clip(c, 0, 1)
    gy, gx = np.gradient(h)
    nx = -gx * strength * 3; ny = gy * strength * 3   # OpenGL(+Y 위) 노멀
    nz = np.ones_like(nx); ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nrm[sl[0], sl[1], 0] = nx / ln * 0.5 + 0.5; nrm[sl[0], sl[1], 1] = ny / ln * 0.5 + 0.5; nrm[sl[0], sl[1], 2] = nz / ln * 0.5 + 0.5
    r = np.clip(rough + var * 0.10 + (h - 0.5) * 0.06, 0.05, 1)
    ao = np.clip(1 - (1 - h) * 0.12 * (strength > 0.2), 0, 1)
    orm[sl[0], sl[1], 0] = ao; orm[sl[0], sl[1], 1] = r; orm[sl[0], sl[1], 2] = metal
    mask[sl[0], sl[1], 0] = metal; mask[sl[0], sl[1], 1] = ao; mask[sl[0], sl[1], 2] = 0; mask[sl[0], sl[1], 3] = 1 - r
    if em: emis[sl[0], sl[1], :3] = np.array([1.0, 0.96, 0.86])

def save_png(arr, path, srgb):
    img = bpy.data.images.new('tmp', N, N, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    img.pixels.foreach_set(np.flipud(arr).astype(np.float32).ravel())   # Blender 픽셀은 아래→위
    img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)

# ---------------- 메시 도우미 ----------------
def new_bm():
    bm = bmesh.new(); bm.loops.layers.uv.new('map1'); return bm

def lathe(bm, axis_pts, tile, sides=16, cap0=True, cap1=True, M=Matrix.Identity(4), vrange=(0, 1)):
    """axis_pts: [(t, r)] t = 축(+Y) 위치(m), r = 반지름. 옆면은 부드럽게, 끝면은 따로(각진 모서리)."""
    uvl = bm.loops.layers.uv['map1']
    rings = []
    tmin, tmax = axis_pts[0][0], axis_pts[-1][0]
    for t, r in axis_pts:
        ring = []
        for k in range(sides + 1):
            ang = 2 * math.pi * k / sides
            ring.append(M @ Vector((r * math.cos(ang), t, r * math.sin(ang))))
        rings.append(ring)
    verts = [[bm.verts.new(p) for p in ring] for ring in rings]
    faces = []
    for j in range(len(rings) - 1):
        for k in range(sides):
            f = bm.faces.new((verts[j][k], verts[j + 1][k], verts[j + 1][k + 1], verts[j][k + 1]))
            f.smooth = True
            for l, (jj, kk) in zip(f.loops, ((j, k), (j + 1, k), (j + 1, k + 1), (j, k + 1))):
                tt = (axis_pts[jj][0] - tmin) / max(tmax - tmin, 1e-6)
                l[uvl].uv = uv_in_tile(tile, kk / sides, vrange[0] + tt * (vrange[1] - vrange[0]))
            faces.append(f)
    for capi, use in ((0, cap0), (len(rings) - 1, cap1)):
        if not use or axis_pts[capi][1] < 1e-5: continue
        cv = [bm.verts.new(p) for p in rings[capi][:-1]]
        if capi != 0: cv = cv[::-1]   # 시작 끝면은 -축, 끝 끝면은 +축을 본다
        f = bm.faces.new(cv); f.smooth = False
        for l in f.loops:
            p = M.inverted() @ l.vert.co
            l[uvl].uv = uv_in_tile(tile, 0.5 + p.x / (2.2 * axis_pts[capi][1]), 0.5 + p.z / (2.2 * axis_pts[capi][1]))
    return faces

def box(bm, c, size, tile, M=Matrix.Identity(4), bevel=0.0):
    uvl = bm.loops.layers.uv['map1']
    t = bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts: v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    if bevel > 0:
        bmesh.ops.bevel(t, geom=list(t.edges), offset=min(bevel, min(size) * 0.3), segments=2, affect='EDGES', profile=0.5)
    vmap = {}
    for v in t.verts: vmap[v] = bm.verts.new(M @ (Vector(c) + v.co))
    for f in t.faces:
        nf = bm.faces.new([vmap[v] for v in f.verts]); nf.smooth = bevel > 0
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i])); o = [i for i in range(3) if i != ax]
        for l, ol in zip(nf.loops, f.loops):
            p = ol.vert.co
            l[uvl].uv = uv_in_tile(tile, p[o[0]] / max(size[o[0]], 1e-6) + 0.5, p[o[1]] / max(size[o[1]], 1e-6) + 0.5)
    t.free()

def finish(bm, name, mat):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob

def export(ob, path):
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='Y', axis_up='Z', apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False, mesh_smooth_type='FACE',
                             add_leaf_bones=False, path_mode='STRIP', object_types={'MESH'})

def bounds(ob):
    vs = [v.co for v in ob.data.vertices]
    return [min(v[i] for v in vs) for i in range(3)], [max(v[i] for v in vs) for i in range(3)]

# ---------------- 장면 ----------------
bpy.ops.wm.read_factory_settings(use_empty=True)
mat = bpy.data.materials.new('SP_GuardGear')
info = {}

# ===== 1. 진압봉(곧은 검은 봉, 길이 0.60m) =====
bm = new_bm()
# 손잡이 끝 둥근 머리(버트 캡): -0.090 ~ -0.074
lathe(bm, [(-0.090, 0.0), (-0.0895, 0.010), (-0.088, 0.0165), (-0.085, 0.0195), (-0.080, 0.0200), (-0.076, 0.0185), (-0.074, 0.0168)], 'cap', cap0=False, cap1=False)
# 고무 손잡이: -0.074 ~ +0.115, 1cm마다 홈
pts = []
t = -0.074; k = 0
while t < 0.115 - 1e-6:
    pts += [(t, 0.0168), (t + 0.0035, 0.0172), (t + 0.0065, 0.0172), (t + 0.010, 0.0162)]
    t += 0.010; k += 1
pts.append((0.115, 0.0166))
lathe(bm, pts, 'rubber', cap0=False, cap1=False, vrange=(0, 3))
# 손잡이 → 봉 이음 고리
lathe(bm, [(0.115, 0.0166), (0.118, 0.0168), (0.124, 0.0152), (0.126, 0.0146)], 'cap', cap0=False, cap1=False)
# 봉몸: 0.126 ~ 0.498, 끝으로 살짝 가늘게, 끝 둥글게(0.510)
lathe(bm, [(0.126, 0.0146), (0.30, 0.0142), (0.498, 0.0138), (0.504, 0.0128), (0.508, 0.0100), (0.5098, 0.0055), (0.510, 0.0)], 'shaft', cap0=False, cap1=False, vrange=(0, 4))
ob = finish(bm, 'SP_GuardBaton', mat)
info['baton'] = {'bounds': bounds(ob), 'grip_radius': 0.0170, 'length': 0.600}
export(ob, OUT + '/SP_GuardBaton.fbx')

# ===== 2. 권총집 + 권총(오른쪽 허리) =====
bm = new_bm()
X0 = -0.030   # 총(총구가 아래, 슬라이드 위면이 앞 -Y, 손잡이는 뒤 +Y)의 가운데 x
# 벨트 고리 판(몸에 닿는 면 x=0, 두께 6mm), 벨트(높이 5cm)를 감싸는 고리 모양
box(bm, (-0.003, 0.0, 0.010), (0.006, 0.070, 0.075), 'leather', bevel=0.002)
box(bm, (-0.022, 0.0, 0.040), (0.006, 0.070, 0.018), 'leather', bevel=0.002)   # 고리 바깥 덮개(벨트 위)
box(bm, (-0.012, 0.0, 0.049), (0.026, 0.070, 0.006), 'leather', bevel=0.002)
# 드롭 판(고리 → 총집 몸통)
box(bm, (-0.010, 0.006, -0.050), (0.008, 0.060, 0.090), 'leather', bevel=0.002)
# 총집 몸통(슬라이드 덮개): 총구 쪽 아래 -0.175 ~ 윗입구 -0.005
box(bm, (X0, -0.004, -0.092), (0.044, 0.052, 0.166), 'leather', bevel=0.007)
# 방아쇠울 덮개(뒤쪽 불룩): 위 -0.005 ~ -0.080
box(bm, (X0, 0.030, -0.043), (0.042, 0.036, 0.076), 'leather', bevel=0.008)
# 총구 끝 아래 마감
box(bm, (X0, -0.004, -0.178), (0.038, 0.044, 0.010), 'leather', bevel=0.004)
# 바느질 테두리 띠(몸통 앞 가장자리)
box(bm, (X0, -0.0305, -0.092), (0.046, 0.002, 0.150), 'stitch')
# 고정 덮개(후드): 슬라이드 뒤끝 위를 넘어가는 띠, 앞쪽에서 돌림 버튼
box(bm, (X0, -0.006, 0.020), (0.047, 0.050, 0.012), 'leather', bevel=0.004)
box(bm, (X0 - 0.020, -0.006, 0.004), (0.006, 0.050, 0.034), 'leather', bevel=0.002)
box(bm, (X0 + 0.020, -0.006, 0.004), (0.006, 0.050, 0.034), 'leather', bevel=0.002)
lathe(bm, [(0.0, 0.0), (0.0005, 0.007), (0.004, 0.0075), (0.0045, 0.0)], 'cap', sides=12, M=Matrix.Translation((X0 - 0.024, 0.006, 0.004)) @ Matrix.Rotation(math.radians(90), 4, 'Z'))
# 권총: 슬라이드 뒤끝이 덮개 위로 살짝(0.0~0.030), 손잡이는 뒤(+Y)로 18° 위로 기울어 나옴
box(bm, (X0, -0.016, 0.018), (0.024, 0.030, 0.026), 'slide', bevel=0.002)     # 슬라이드 뒤끝(드러난 부분)
for k in range(5):  # 슬라이드 톱니(뒤끝 옆면)
    box(bm, (X0 - 0.0125, -0.022 + k * 0.0, 0.010 + k * 0.004), (0.0012, 0.022, 0.0018), 'frame')
    box(bm, (X0 + 0.0125, -0.022, 0.010 + k * 0.004), (0.0012, 0.022, 0.0018), 'frame')
# 손잡이(폴리머, 돌기 무늬): 시작점(y 0.000, z 0.012)에서 방향 d로 0.105
ang = math.radians(18)
d = Vector((0, math.cos(ang), math.sin(ang)))
Mg = Matrix.Translation((X0, 0.0, 0.004)) @ Matrix.Rotation(ang, 4, 'X')
box(bm, (0, 0.058, 0.0), (0.029, 0.108, 0.046), 'stipple', M=Mg, bevel=0.006)
box(bm, (0, 0.113, 0.0), (0.031, 0.006, 0.048), 'frame', M=Mg, bevel=0.002)   # 탄창 바닥
box(bm, (0, 0.040, 0.025), (0.026, 0.060, 0.006), 'frame', M=Mg, bevel=0.002)  # 뒤 손잡이 등(비버테일)
box(bm, (0, 0.006, 0.010), (0.026, 0.020, 0.030), 'frame', M=Mg, bevel=0.002)   # 손잡이 뿌리
ob = finish(bm, 'SP_GuardHolster', mat)
info['holster'] = {'bounds': bounds(ob)}
export(ob, OUT + '/SP_GuardHolster.fbx')

# ===== 3. 가슴 손전등(꺾인 머리형) + 끈 조각 =====
bm = new_bm()
# 어깨끈 조각(나일론 웨빙): 폭 4cm, 두께 3mm, 길이 16cm, 몸에 닿는 면 y=0
box(bm, (0.0, -0.0015, 0.0), (0.040, 0.003, 0.160), 'web')
box(bm, (0.0, -0.0032, 0.074), (0.042, 0.0006, 0.004), 'stitch')
box(bm, (0.0, -0.0032, -0.074), (0.042, 0.0006, 0.004), 'stitch')
# 끈 고리 집게(손전등 뒤 판)
box(bm, (0.0, -0.006, 0.0), (0.034, 0.004, 0.070), 'body', bevel=0.0015)
box(bm, (0.0, -0.0095, 0.012), (0.012, 0.004, 0.050), 'body', bevel=0.001)
# 몸통(세로 원통, 지름 2.6cm): z -0.055 ~ +0.035, 가운데 y = -0.026
LY = -0.026
Mb = Matrix.Translation((0, LY, 0)) @ Matrix.Rotation(math.radians(90), 4, 'X')   # 원통 축 +Y → +Z
lathe(bm, [(-0.058, 0.0), (-0.0578, 0.008), (-0.057, 0.0125), (-0.054, 0.0135), (-0.050, 0.0135)], 'cap', M=Mb, cap0=False, cap1=False)
lathe(bm, [(-0.050, 0.0135), (-0.020, 0.0130), (0.010, 0.0130), (0.030, 0.0135)], 'body', M=Mb, cap0=False, cap1=False, vrange=(0, 2))
lathe(bm, [(-0.0615, 0.0), (-0.0612, 0.0055), (-0.058, 0.0062)], 'frame', M=Mb, sides=12, cap0=False, cap1=False)  # 꼬리 버튼(고무)
# 꺾인 머리: 몸통 위(+z 0.030~0.062) 상자, 앞(-Y)으로 렌즈
HZ = 0.047
box(bm, (0.0, LY - 0.004, HZ), (0.032, 0.036, 0.034), 'body', bevel=0.006)
# 렌즈 테(앞으로 짧은 원통) + 렌즈 유리
Mh = Matrix.Translation((0, LY - 0.022, HZ)) @ Matrix.Rotation(math.radians(180), 4, 'Z')   # 축 +Y → -Y(앞)
lathe(bm, [(0.0, 0.0150), (0.008, 0.0155), (0.010, 0.0150), (0.0102, 0.0128)], 'cap', M=Mh, cap0=False, cap1=False)
lathe(bm, [(0.0085, 0.0), (0.0086, 0.0128)], 'lens', M=Mh, sides=16, cap0=False, cap1=False)
ob = finish(bm, 'SP_GuardFlashlight', mat)
lens = Vector((0, LY - 0.022 - 0.0086, HZ))
info['flashlight'] = {'bounds': bounds(ob), 'lens': list(lens)}
export(ob, OUT + '/SP_GuardFlashlight.fbx')

# ---------------- 텍스처 저장 ----------------
save_png(base, OUT + '/SP_GuardGear_base_color.png', True)
save_png(nrm, OUT + '/SP_GuardGear_normal.png', False)
save_png(orm, OUT + '/SP_GuardGear_orm.png', False)
save_png(mask, OUT + '/SP_GuardGear_HDRPMask.png', False)
save_png(emis, OUT + '/SP_GuardGear_emissive.png', True)

# ---------------- 확인용 렌더(Blender, 참고용) ----------------
for ob_ in bpy.data.objects: ob_.data.materials.clear()
m2 = bpy.data.materials.new('preview'); m2.use_nodes = True
nt = m2.node_tree; bsdf = nt.nodes['Principled BSDF']
def tex(path, cs):
    n = nt.nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(path); n.image.colorspace_settings.name = cs; return n
tb = tex(OUT + '/SP_GuardGear_base_color.png', 'sRGB'); nt.links.new(tb.outputs[0], bsdf.inputs['Base Color'])
to = tex(OUT + '/SP_GuardGear_orm.png', 'Non-Color'); sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(to.outputs[0], sep.inputs[0])
nt.links.new(sep.outputs[1], bsdf.inputs['Roughness']); nt.links.new(sep.outputs[2], bsdf.inputs['Metallic'])
tn = tex(OUT + '/SP_GuardGear_normal.png', 'Non-Color'); nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], bsdf.inputs['Normal'])
for ob_ in bpy.data.objects: ob_.data.materials.append(m2)
bpy.data.objects['SP_GuardBaton'].location = (0.12, 0, 0.05); bpy.data.objects['SP_GuardBaton'].rotation_euler = (math.radians(90), 0, 0)
bpy.data.objects['SP_GuardHolster'].location = (-0.05, 0, 0.0)
bpy.data.objects['SP_GuardFlashlight'].location = (-0.17, 0, 0.0)
sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = 1400; sc.render.resolution_y = 1000
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.57, 0.6, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 0.6
for loc, e in (((-1.2, -2.0, 1.6), 300), ((1.5, -1.0, 0.5), 120)):
    ld = bpy.data.lights.new('L', 'AREA'); ld.energy = e; ld.size = 1.0
    lo = bpy.data.objects.new('L', ld); lo.location = loc; sc.collection.objects.link(lo)
    lo.rotation_euler = (Vector((0, 0, 0.2)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
cd = bpy.data.cameras.new('C'); cd.lens = 50; co = bpy.data.objects.new('C', cd); sc.collection.objects.link(co); sc.camera = co
for tag, loc in (('front', (-0.05, -1.25, 0.25)), ('side', (-1.1, -0.55, 0.3)), ('back', (0.5, 1.1, 0.35))):
    co.location = loc; co.rotation_euler = (Vector((-0.02, 0, 0.12)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = INFO.replace('.json', f'_{tag}.png'); bpy.ops.render.render(write_still=True)
bpy.ops.wm.save_as_mainfile(filepath=INFO.replace('.json', '.blend'))
json.dump(info, open(INFO, 'w'), indent=1)
print('GEAR_DONE', json.dumps(info))
