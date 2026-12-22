# 2026-12-22 오후 GHOST-7 주인공 도포 자락 새로 짜기(직접 평가 3차: "도포 자락과 옆구리에 구멍 · 톱니 모양 찢김")
# 원인: 자락이 서로 떨어진 판 6장(생성 모델의 찢긴 덩어리)이라 판 사이가 벌어지면 다리·바닥이 비치고, 판 가장자리·아랫단이 톱니 모양이다.
# 방법: 판 6장을 걷어내고(뚫린 자리는 막음), 몸 둘레를 감싸는 깨끗한 자락 2장(앞·뒤, 옆에서 겹침 = 옆트임)을 격자로 새로 만든다.
#   - 아랫단·트임 가장자리는 곧은 선, 두께(안쪽 면 + 테두리) 있음, 뼈대·재질·UV 맵 이름 그대로, RobeSway 셰이프 다시 만듦
#   - 웨이트는 둘레 각도·높이에 대해 연속이라 자세가 바뀌어도 장 사이가 벌어지지 않는다
#   - 천 무늬는 옛 자락이 쓰던 텍스처 자리에 깨끗한 천 조각을 깔고 UV를 거울 접기로 되풀이
# 입력은 항상 05_final_export/_robe4_backup_20261222(고치기 전 게임 파일) → 다시 돌려도 같은 결과.
# 사용: blender -b --factory-startup --python robe_rebuild_1222b.py -- [noexport] [norender] [key=value ...]   (환경변수 LOOK_OUT, LOOK_TAG, LOOK_STAGE)
import bpy, bmesh, os, sys, json, math, shutil, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/"); sys.path.insert(0, HERE)
import robe_shape_fix as rs
rf = rs.rf; rc = rf.rc
PROJ, EXP, WORK = rc.PROJ, rc.EXP, rc.WORK
BK = EXP + "/_robe4_backup_20261222"
GAME = PROJ + "/Assets/ShadowProtocol/Models/Ghost7"
OUT = os.environ.get("LOOK_OUT", WORK + "/renders_1222b"); os.makedirs(OUT, exist_ok=True)
TAG = os.environ.get("LOOK_TAG", "after")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(
    z_top=1.085, z_hem=0.605,            # 자락 윗단(몸 안으로 숨김)·아랫단 높이(m)
    gap_top=0.004, gap_hem=0.030,        # 몸 겉면(위에서 늘어진 둘레)과 자락 안쪽 면 사이 틈: 윗단 / 아랫단
    thick=0.006,                         # 천 두께(m)
    col=0.016, row=0.02,                 # 격자 간격(m): 둘레 / 높이
    slit=95.0, lap=9.0, lap_out=0.007,   # 옆트임 자리(앞 0°에서 잰 각도), 앞장이 뒷장을 덮는 각도, 겹친 자리에서 앞장이 더 바깥으로 나오는 거리
    fold_amp=0.012, fold_n=11,           # 세로 주름 깊이(m)·둘레 한 바퀴 주름 수
    hip_front=0.0, hip_side=0.5, hip_back=0.45, hip_a0=35.0, hip_a1=115.0,   # 허벅지 대신 골반을 따르는 비율(앞/옆/뒤), 앞→옆으로 바뀌는 각도
    shin=0.4, shin_t0=0.5,               # 앞 아랫단이 정강이를 따르는 비율·시작 높이(0 위~1 아랫단)
    lr_w=0.05,                           # 왼·오른 다리 몫이 섞이는 폭(m)
    top_t0=0.05, top_t1=0.45,            # 윗단은 몸 겉면 웨이트 → 이 구간에서 식의 웨이트로
    sway_amp=0.03, sway_top=0.97,
    clean_z=0.99, clamp_gap=0.002, tuck=0.012, dens=694.0, mix_z0=0.99, mix_z1=0.84, w_smooth=12, tuck_it=3, tuck_add=0.006, tuck_max=0.05,   # tuck_*: 자세를 바꿨을 때 자락 밖으로 나오는 몸 정점(자락에 가려 안 보이는 곳)을 안으로 밀어 넣는 횟수·여유·최대(m)
      # clean_z 위는 몸 그대로 둘레에 넣음, 아래는 허벅지 겉면만. 삐져나온 조각은 둘레+clamp_gap 안으로. 윗단 숨김 깊이, 텍셀 밀도(px/m), 웨이트 섞는 높이
    open_h=0.11, env_smooth=8, fringe_del=0.008, cap_sides=40, thick_top=0.002, tile_gain=1.0, tile_contrast=0.55,   # open_h: 이 높이보다 좁게 튀어나온 턱은 둘레에서 뺌. fringe_del: 이만큼 넘게 삐져나온 조각 면은 걷어냄
    junk_z=0.99, junk_d=0.008,          # 허벅지에 남는 천 조각 걷어내기: 이 높이 아래, 허벅지 겉면에서 이만큼 넘게 뜬 천 면
    fit=1.0, fit_d=1.0, fit_mu=0.01, fit_z=0.97, drape_gap=0.014, drape_stiff=0.35, drape_relax=8, fit_smooth=3, fit_back_it=8, crouch_k=0.0, sleeve_s=1.25, sleeve_r=0.05, crouch_max=0.10, fit_clear=0.004,   # 웅크림 늘어뜨리기 맞춤: 웅크린 자세에서 천을 중력으로 늘어뜨린 모양에 웨이트를 맞춘다(선 자세·걷기·달리기는 지금 모양 유지)
    stage=9,
)
for a_ in ARGS:
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = float(v_)
LOG = {"params": P}
sstep = rc.smoothstep

rf.SRC = BK + "/ghost7.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=rf.SRC)
arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
TEXN = ("ghost7_base_color", "ghost7_normal", "ghost7_orm")
for img in bpy.data.images:
    bn = os.path.splitext(os.path.basename(img.filepath or img.name))[0]
    if bn in TEXN: img.filepath = f"{BK}/Textures/{bn}.png"; img.reload()
me = body.data
if me.shape_keys: body.shape_key_clear()
assert np.allclose(np.array(body.matrix_world), np.eye(4), atol=1e-5)
LOG["before"] = dict(verts=len(me.vertices), polys=len(me.polygons), mats=[s.material.name for s in body.material_slots], uv=[u.name for u in me.uv_layers], groups=len(body.vertex_groups))

def load_px(path):
    im = bpy.data.images.load(path, check_existing=False); im.alpha_mode = 'CHANNEL_PACKED'
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a)
    return im, a.reshape(h, w, 4).copy()
def save_px(im, a, paths):
    im.pixels.foreach_set(np.clip(a, 0, 1).astype(np.float32).ravel()); im.file_format = 'PNG'
    for p in paths:
        os.makedirs(os.path.dirname(p), exist_ok=True); im.filepath_raw = p; im.save()
imB, B = load_px(BK + "/Textures/ghost7_base_color.png"); TH_, TW_ = B.shape[:2]

# ---------------------------------------------------------------- 옛 자락 6장 찾기(앞 단계와 같은 방법)
mesh = rc.Mesh(body); PW = mesh.PW
cols = rc.face_colors(mesh, B); cr, cg, cb_ = cols.T
fblue = (cb_ > cr * 1.25) & (cb_ > cg * 1.05) & (cb_ > 0.04) & (cb_ < 0.6)
cnt = np.zeros(mesh.nW); cbl = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): cnt[p] += 1; cbl[p] += fblue[fi]
robe = cbl / np.maximum(cnt, 1)
vp, kinds, legs, names = rf.panels_of(mesh, robe); in_panel = vp >= 0
LOG["panels"] = {names[i]: int((vp == i).sum()) for i in range(len(names))}
old_face = np.array([in_panel[p].all() for p in mesh.wpolys])
G, W0 = rc.read_weights(body); gi = {n: i for i, n in enumerate(G)}
# 옛 자락이 쓰던 텍스처 자리(다른 면과 겹치지 않는 텍셀)
uvl = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uvl); uvl = uvl.reshape(-1, 2)
USED = np.zeros((TH_, TW_), np.uint8)
def fill_uv(p, val, grow):
    t = uvl[p.loop_start:p.loop_start + p.loop_total] * (TW_, TH_)
    for k in range(1, len(t) - 1):
        tri = t[[0, k, k + 1]]
        x0 = max(int(tri[:, 0].min()) - 3, 0); x1 = min(int(tri[:, 0].max()) + 4, TW_); y0 = max(int(tri[:, 1].min()) - 3, 0); y1 = min(int(tri[:, 1].max()) + 4, TH_)
        if x1 <= x0 or y1 <= y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        d = (tri[1, 1] - tri[2, 1]) * (tri[0, 0] - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (tri[0, 1] - tri[2, 1])
        if abs(d) < 1e-9: continue
        a_ = ((tri[1, 1] - tri[2, 1]) * (xs - tri[2, 0]) + (tri[2, 0] - tri[1, 0]) * (ys - tri[2, 1])) / d
        b_ = ((tri[2, 1] - tri[0, 1]) * (xs - tri[2, 0]) + (tri[0, 0] - tri[2, 0]) * (ys - tri[2, 1])) / d
        e = grow / max(abs(d) ** 0.5, 1)
        m = (a_ >= -e) & (b_ >= -e) & (1 - a_ - b_ >= -e)
        USED[y0:y1, x0:x1][m] = val
for p in me.polygons:
    if old_face[p.index]: fill_uv(p, 2, 0.0)
for p in me.polygons:
    if not old_face[p.index]: fill_uv(p, 1, 4.0)      # 남는 면은 4텍셀 여유를 두고 지킨다

# ---------------------------------------------------------------- 옛 자락 걷어내기 + 허벅지에 남는 천 조각(자락 뿌리) 걷어내기
keep_tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if not old_face[fi]]
bvh_keep = BVHTree.FromPolygons([Vector(p) for p in PW], keep_tris)
def bone_head(n): return np.array(arm.matrix_world @ arm.data.bones[n].head_local)
CX, CY = float(bone_head("Hips")[0]), float(bone_head("Hips")[1])
AX = {}
for sg, side in ((1, "Left"), (-1, "Right")): AX[sg] = (bone_head(side + "UpLeg"), bone_head(side + "Leg"))
def leg_axis(sg, z):
    up, kn = AX[sg]; t = (up[2] - z) / (up[2] - kn[2]); return up[0] + (kn[0] - up[0]) * t, up[1] + (kn[1] - up[1]) * t
out_d = np.zeros(mesh.nW)            # 허벅지 겉면(다리 축에서 처음 만나는 면)보다 얼마나 바깥에 떠 있나(m)
zone = (PW[:, 2] > P["z_hem"] - 0.03) & (PW[:, 2] < P["junk_z"]) & ~in_panel
for v in np.nonzero(zone)[0]:
    x, y, z = PW[v]; sg = 1 if x > CX else -1; ax, ay = leg_axis(sg, z); dx, dy = x - ax, y - ay; r = math.hypot(dx, dy)
    if r < 0.02 or sg * dx < -0.5 * r: continue
    d = Vector((dx / r, dy / r, 0)); h = bvh_keep.ray_cast(Vector((ax, ay, z)), d, r + 0.01)
    if h[0] is not None: out_d[v] = r - h[3]
del_face = old_face
# 몸 덩어리(칼집은 따로 떨어진 덩어리라 뺀다)
comps = mesh.face_components(~old_face)
mainv = np.zeros(mesh.nW, bool)
for f in comps[0]: mainv[mesh.wpolys[f]] = True
del_face = del_face.copy(); nsmall = 0
for c in comps[1:]:                        # 옛 자락을 걷어내면 외톨이가 되는 작은 조각(자락 뿌리 부스러기)도 걷어낸다. 칼집(큰 덩어리)은 둔다
    zc = PW[np.concatenate([mesh.wpolys[f] for f in c])][:, 2]
    if len(c) < 100 and zc.min() > P["z_hem"] - 0.05 and zc.max() < P["z_top"]: del_face[c] = True; nsmall += len(c)
LOG["small_bits_deleted"] = nsmall
LOG["comps"] = [len(c) for c in comps[:5]]
WW = W0[mesh.first].copy()

# ---------------------------------------------------------------- 자락 둘레(위에서 늘어지는 볼록 둘레)
def hull2(pts):
    pts = sorted(set(map(tuple, np.round(pts, 5))))
    if len(pts) < 3: return np.array(pts)
    def half(ps):
        h = []
        for q in ps:
            while len(h) >= 2 and (h[-1][0] - h[-2][0]) * (q[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (q[0] - h[-2][0]) <= 0: h.pop()
            h.append(q)
        return h
    lo = half(pts); up = half(pts[::-1]); return np.array(lo[:-1] + up[:-1])
def dirs(phi_deg):
    a = np.radians(phi_deg); return np.stack([np.sin(a), -np.cos(a)], 1)       # 0 = 앞(-Y), 90 = 왼쪽(+X), 180 = 뒤
def radial(H, D):
    """볼록 다각형 H를 (CX,CY)에서 방향 D로 쏜 반지름"""
    A = H - (CX, CY); Bq = np.roll(A, -1, 0); E = Bq - A; out = np.zeros(len(D))
    for k, d in enumerate(D):
        den = d[0] * E[:, 1] - d[1] * E[:, 0]
        with np.errstate(divide='ignore', invalid='ignore'):
            t = (A[:, 0] * E[:, 1] - A[:, 1] * E[:, 0]) / den; u = (A[:, 0] * d[1] - A[:, 1] * d[0]) / den
        ok = (np.abs(den) > 1e-12) & (t > 0) & (u >= -1e-9) & (u <= 1 + 1e-9)
        out[k] = t[ok].max() if ok.any() else np.nan
    return out
ZT, ZH = P["z_top"], P["z_hem"]
NR = int(round((ZT - ZH) / P["row"])); ZR = np.linspace(ZT, ZH, NR + 1)
PHI = np.arange(0, 360, 2.0); DPHI = dirs(PHI)
skin = mainv & ~in_panel & (PW[:, 2] <= ZT + 0.013) & (PW[:, 2] > ZH - 0.02) & (np.abs(PW[:, 0] - CX) < 0.33)
ENV = np.zeros((NR + 1, len(PHI)))
for k, z in enumerate(ZR):
    m = skin & (np.abs(PW[:, 2] - z) <= 0.013)
    ENV[k] = radial(hull2(PW[m][:, :2]), DPHI)
for k in range(NR + 1):
    ok = np.isfinite(ENV[k]); ENV[k] = np.interp(PHI, PHI[ok], ENV[k, ok], period=360)
ENV_RAW = ENV.copy()
# 높이 방향 열기: 옛 자락 뿌리처럼 좁은 높이(open_h 아래)로만 튀어나온 턱은 둘레에서 뺀다(그 조각은 아래에서 눌러 붙이거나 걷어낸다)
kk = max(1, int(round(P["open_h"] / 2 / P["row"])))
def zfilt(A_, fn):
    Ap = np.concatenate([np.repeat(A_[:1], kk, 0), A_, np.repeat(A_[-1:], kk, 0)], 0); out_ = A_.copy()
    for d_ in range(2 * kk + 1): out_ = fn(out_, Ap[d_:d_ + len(A_)])
    return out_
kc = int(np.searchsorted(-ZR, -P["clean_z"]))                  # clean_z 위(깨끗한 몸판)는 그대로
OPEN = zfilt(zfilt(ENV, np.minimum), np.maximum); OPEN = np.minimum(OPEN, ENV); OPEN[:kc] = ENV[:kc]
LOG["open_cut_cm"] = round(float((ENV - OPEN).max()) * 100, 1)
ENV = OPEN
for _ in range(2): ENV = np.maximum(ENV, (np.roll(ENV, 1, 1) + 2 * ENV + np.roll(ENV, -1, 1)) / 4)
ENV = np.maximum.accumulate(ENV, axis=0)
for _ in range(int(P["env_smooth"])):                           # 계단을 비탈로(위쪽으로만 넓어진다). 윗단 두 줄은 그대로
    Es = ENV.copy(); Es[1:-1] = (ENV[:-2] + 2 * ENV[1:-1] + ENV[2:]) / 4; Es = np.maximum(ENV, Es); Es[:1] = ENV[:1]; ENV = Es
LOG["env_cm"] = {"top": [round(float(ENV[0].min()) * 100, 1), round(float(ENV[0].max()) * 100, 1)], "hem": [round(float(ENV[-1].min()) * 100, 1), round(float(ENV[-1].max()) * 100, 1)]}
def env_at(phi, z):
    fz = np.clip((ZT - np.asarray(z, float)) / (ZT - ZH) * NR, 0, NR - 1e-6); j = np.floor(fz).astype(int); b = fz - j
    fp = (np.asarray(phi, float) % 360) / 2.0; i0 = np.floor(fp).astype(int) % len(PHI); i1 = (i0 + 1) % len(PHI); a = fp - np.floor(fp)
    return (ENV[j, i0] * (1 - a) + ENV[j, i1] * a) * (1 - b) + (ENV[j + 1, i0] * (1 - a) + ENV[j + 1, i1] * a) * b

# ---------------------------------------------------------------- 옛 자락 걷어내고 뚫린 자리 막기, 삐져나온 천 조각은 몸 둘레 안으로 누르기
bm = bmesh.new(); bm.from_mesh(me)
cap_tag = bm.faces.layers.int.new("cap"); bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table()
uvlay = bm.loops.layers.uv.active
dfaces = [bm.faces[i] for i in range(len(del_face)) if del_face[i]]
touched = {v for f in dfaces for v in f.verts}
bmesh.ops.delete(bm, geom=dfaces, context='FACES')
touched = [v for v in touched if v.is_valid]
zone_v = [v for v in bm.verts if ZH - 0.05 < v.co.z < ZT + 0.03]
bmesh.ops.remove_doubles(bm, verts=zone_v, dist=2e-5)
tk = set()
for v in touched:
    if v.is_valid: tk.add(tuple(np.round(np.array(v.co) * 1e4).astype(np.int64)))
bedges = [e for e in bm.edges if e.is_boundary and any(tuple(np.round(np.array(v.co) * 1e4).astype(np.int64)) in tk for v in e.verts)]
LOG["hole_edges"] = len(bedges)
caps = bmesh.ops.holes_fill(bm, edges=bedges, sides=int(P["cap_sides"]))["faces"]
caps = bmesh.ops.triangulate(bm, faces=caps)["faces"]
for f in caps: f.smooth = True; f[cap_tag] = 1
LOG["cap_faces"] = len(caps)
sheath_key = set(tuple(k) for k in np.round(PW[~mainv & ~in_panel] * 1e4).astype(np.int64))
nclamp = 0; clamp_mm = 0.0; far_v = set()
for v in bm.verts:
    z = v.co.z
    if not (ZH - 0.02 < z < ZT - 0.03): continue
    if tuple(np.round(np.array(v.co) * 1e4).astype(np.int64)) in sheath_key: continue
    dx, dy = v.co.x - CX, v.co.y - CY; r = math.hypot(dx, dy)
    if r < 1e-4 or r > 0.45: continue
    lim = float(env_at(math.degrees(math.atan2(dx, -dy)), z)) + P["clamp_gap"]
    if r > lim:
        v.co.x = CX + dx / r * lim; v.co.y = CY + dy / r * lim; nclamp += 1; clamp_mm = max(clamp_mm, (r - lim) * 1000)
        if r - lim > P["fringe_del"]: far_v.add(v)
frf = [f for f in bm.faces if all(v in far_v for v in f.verts)]
LOG["fringe_faces_deleted"] = len(frf)
bmesh.ops.delete(bm, geom=frf, context='FACES')
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context='VERTS')
LOG["clamped_verts"] = nclamp; LOG["clamp_max_mm"] = round(clamp_mm, 1)
bm.to_mesh(me); bm.free(); me.update()
LOG["custom_normals"] = bool(me.has_custom_normals)
print("##STAGE1", json.dumps({k: v for k, v in LOG.items() if k != "params"}, ensure_ascii=False))

# ---------------------------------------------------------------- 천 무늬 자리: 옛 자락만 쓰던 텍스처 자리에서 가장 큰 네모
free = (USED == 2)
def best_rect(mask, min_h, min_w):
    Hh, Ww = mask.shape; hgt = np.zeros(Ww, int); best = (0, 0, 0, 0, 0)
    for y in range(Hh):
        hgt = np.where(mask[y], hgt + 1, 0); st = []
        for x in range(Ww + 1):
            cur = hgt[x] if x < Ww else 0; start = x
            while st and st[-1][1] >= cur:
                sx, sh = st.pop(); w_ = x - sx
                if sh >= min_h and w_ >= min_w and sh * w_ > best[0]: best = (sh * w_, sx, y - sh + 1, w_, sh)
                start = sx
            st.append((start, cur))
    return best[1:]
NEEDH = int((ZT - ZH) * P["dens"]) + 8
rx, ry, rw, rh = best_rect(free, NEEDH, 60)
if rw == 0:
    rx, ry, rw, rh = best_rect(free, 60, 60)
LOG["tile_rect"] = [int(rx), int(ry), int(rw), int(rh)]
r_, g_, b_ = B[..., 0], B[..., 1], B[..., 2]
clothpx = (b_ > r_ * 1.15) & (b_ > g_ * 1.03) & (b_ > 0.04) & (b_ < 0.6)
srcmask = clothpx & (USED == 1)
sx, sy, sw, sh_ = best_rect(srcmask, min(rh, NEEDH + 8), min(rw, 118))      # 거울 접기 없이 한 장으로 덮을 수 있는 천 자리부터 찾는다
if sw == 0: sx, sy, sw, sh_ = best_rect(srcmask, 40, 40)
LOG["cloth_src"] = [int(sx), int(sy), int(sw), int(sh_)]
sx += 3; sy += 3; sw -= 6; sh_ -= 6
CH = {}
def tile_from(A, nrm=False):
    s_ = A[sy:sy + sh_, sx:sx + sw].copy(); fx = s_[:, ::-1].copy(); fy = s_[::-1].copy(); fxy = s_[::-1, ::-1].copy()
    if nrm: fx[..., 0] = 1 - fx[..., 0]; fy[..., 1] = 1 - fy[..., 1]; fxy[..., 0] = 1 - fxy[..., 0]; fxy[..., 1] = 1 - fxy[..., 1]
    if sw >= rw:
        # 가로는 한 장으로 덮이고(둘레 방향 되풀이는 UV 거울 접기), 세로는 조각을 ov 텍셀씩 겹쳐 섞어 잇는다(거울 접기 이음선이 가로줄로 보였다)
        ov = 28; per = sh_ - ov; out_ = np.zeros((rh, rw, s_.shape[2]), s_.dtype); c_ = s_[:, :rw]
        for y in range(rh):
            k_, r_ = divmod(y, per)
            if r_ < ov and k_ > 0:
                a_ = r_ / ov; out_[y] = c_[r_] * a_ + c_[per + r_] * (1 - a_)
            else: out_[y] = c_[r_]
        return out_
    T = np.concatenate([np.concatenate([s_, fx], 1), np.concatenate([fy, fxy], 1)], 0)
    yy, xx = np.meshgrid(np.arange(rh) % T.shape[0], np.arange(rw) % T.shape[1], indexing='ij')
    return T[yy, xx]
def flatten(A, rad=20):
    """조각의 큰 음영(구워진 주름 그늘)을 빼고 잔무늬만 남긴다 → 거울 접기 이음선이 안 보이게"""
    s_ = A[sy:sy + sh_, sx:sx + sw, :3].astype(np.float64); pad = np.pad(s_, ((rad, rad), (rad, rad), (0, 0)), mode='reflect')
    c = np.cumsum(np.cumsum(np.pad(pad, ((1, 0), (1, 0), (0, 0))), 0), 1); n = 2 * rad + 1
    lo = (c[n:, n:] - c[:-n, n:] - c[n:, :-n] + c[:-n, :-n]) / (n * n)
    A[sy:sy + sh_, sx:sx + sw, :3] = np.clip(((s_ / np.maximum(lo, 1e-4) - 1) * P["tile_contrast"] + 1) * s_.mean((0, 1)) * P["tile_gain"], 0, 1)
Bsrc = B.copy(); flatten(Bsrc)
_keep = B[sy:sy + sh_, sx:sx + sw].copy(); B[sy:sy + sh_, sx:sx + sw] = Bsrc[sy:sy + sh_, sx:sx + sw]
_t = tile_from(B); B[sy:sy + sh_, sx:sx + sw] = _keep
B[ry:ry + rh, rx:rx + rw] = _t; B[ry:ry + rh, rx:rx + rw, 3] = 1.0
for f_, nrm in (("ghost7_normal.png", True), ("ghost7_orm.png", False), ("ghost7_HDRPMask.png", False), ("ghost7_emissive.png", False)):
    im_, A_ = load_px(BK + "/Textures/" + f_); assert A_.shape[:2] == (TH_, TW_)
    if "emissive" in f_: A_[ry:ry + rh, rx:rx + rw, :3] = 0
    else: A_[ry:ry + rh, rx:rx + rw] = tile_from(A_, nrm)
    CH[f_] = (im_, A_)
TMP = OUT + "/_tex_tmp"
save_px(imB, B, [TMP + "/ghost7_base_color.png"])
for f_, (im_, a_) in CH.items(): save_px(im_, a_, [TMP + "/" + f_])
for im in bpy.data.images:
    bn = os.path.splitext(os.path.basename(im.filepath or ""))[0]
    if bn in TEXN and im is not imB and not any(im is v[0] for v in CH.values()): im.filepath = f"{TMP}/{bn}.png"; im.reload()

# ---------------------------------------------------------------- 새 자락 2장(앞·뒤) 격자
S_, L_ = P["slit"], P["lap"]
def piece(name, phis, front):
    nc = len(phis); D2 = dirs(phis)
    a_fold = np.abs(((phis + 180) % 360) - 180)                    # 앞에서 잰 각도 0~180
    V = np.zeros((2, NR + 1, nc, 3)); T = np.zeros((NR + 1, nc))
    for k, z in enumerate(ZR):
        t = k / NR; T[k] = t
        r = env_at(phis, z) + P["gap_top"] + (P["gap_hem"] - P["gap_top"]) * sstep(0.1, 1.0, t)
        r += P["fold_amp"] * sstep(0.2, 0.95, t) * (0.5 + 0.5 * np.sin(np.radians(phis * P["fold_n"] + 40)))
        if front: r += P["lap_out"] * sstep(S_ - L_ - 30, S_ - L_ - 4, a_fold) * sstep(0.0, 0.12, t)
        if k == 0: r = env_at(phis, z) - P["tuck"]                # 윗단은 몸 안으로 숨긴다
        V[0, k, :, 0] = CX + D2[:, 0] * r; V[0, k, :, 1] = CY + D2[:, 1] * r; V[0, k, :, 2] = z
        ro = r + (P["thick_top"] + (P["thick"] - P["thick_top"]) * sstep(0.0, 0.2, t)) * (1 if k else 0.0)
        V[1, k, :, 0] = CX + D2[:, 0] * ro; V[1, k, :, 1] = CY + D2[:, 1] * ro; V[1, k, :, 2] = z
    return dict(name=name, V=V, phis=phis, T=T, front=front, a=a_fold)
dphi = math.degrees(P["col"] / 0.27)
nF = int(math.ceil(2 * S_ / dphi)); nB = int(math.ceil((360 - 2 * S_ + 2 * L_) / dphi))
PCS = [piece("front", np.linspace(-S_, S_, nF + 1), True), piece("back", np.linspace(S_ - L_, 360 - S_ + L_, nB + 1), False)]
verts = []; faces = []; uvs = []; sharp = set(); vinfo = []      # vinfo: (조각, 행, 열, 겹)
PXU = 1.0 / TW_; PXV = 1.0 / TH_
kt = max(2, int(round((rw - 8) / (P["dens"] * P["col"]))))        # 무늬 한 장이 차지하는 열 수(거울 접기 주기)
dv = min(P["dens"], (rh - 8) / (ZT - ZH))
colbase = 0
for pc in PCS:
    V = pc["V"]; nc = V.shape[2]; base = len(verts)
    def vid(layer, k, c): return base + (layer * (NR + 1) + k) * nc + c
    for layer in (0, 1):
        for k in range(NR + 1):
            for c in range(nc):
                verts.append(tuple(V[layer, k, c])); vinfo.append((pc["name"], k, c, layer))
                q = (colbase + c) % (2 * kt); q = q if q <= kt else 2 * kt - q
                uvs.append(((rx + 4 + q / kt * (rw - 8)) * PXU, (ry + 4 + (ZR[k] - ZH) * dv) * PXV))
    for k in range(NR):
        for c in range(nc - 1):
            faces.append((vid(1, k, c), vid(1, k + 1, c), vid(1, k + 1, c + 1), vid(1, k, c + 1)))        # 겉(바깥 보는 면)
            faces.append((vid(0, k, c), vid(0, k, c + 1), vid(0, k + 1, c + 1), vid(0, k + 1, c)))        # 안
    for c in range(nc - 1):                                                                               # 아랫단 테두리
        faces.append((vid(1, NR, c), vid(0, NR, c), vid(0, NR, c + 1), vid(1, NR, c + 1)))
        sharp.add(frozenset((vid(1, NR, c), vid(1, NR, c + 1)))); sharp.add(frozenset((vid(0, NR, c), vid(0, NR, c + 1))))
    for k in range(NR):                                                                                   # 양옆 테두리(트임 가장자리)
        faces.append((vid(1, k, 0), vid(0, k, 0), vid(0, k + 1, 0), vid(1, k + 1, 0)))
        faces.append((vid(1, k, nc - 1), vid(1, k + 1, nc - 1), vid(0, k + 1, nc - 1), vid(0, k, nc - 1)))
        for c in (0, nc - 1):
            sharp.add(frozenset((vid(1, k, c), vid(1, k + 1, c)))); sharp.add(frozenset((vid(0, k, c), vid(0, k + 1, c))))
    colbase += nc - 1
sk_me = bpy.data.meshes.new("skirt"); sk_me.from_pydata(verts, [], faces); sk_me.update()
for p in sk_me.polygons: p.use_smooth = True
uvn = sk_me.uv_layers.new(name=me.uv_layers.active.name)
for l in sk_me.loops: uvn.data[l.index].uv = uvs[l.vertex_index]
for e in sk_me.edges:
    if frozenset(e.vertices) in sharp: e.use_edge_sharp = True
sk_me.materials.append(me.materials[0])
# 바깥 면이 정말 바깥을 보는지 확인(첫 면)
sk_me.update()
n0 = sk_me.polygons[0].normal; c0 = sk_me.polygons[0].center
LOG["skirt"] = dict(verts=len(verts), faces=len(faces), tile_cols=kt, dens_v=round(dv, 1), outer_ok=bool(n0.x * (c0.x - CX) + n0.y * (c0.y - CY) > 0))
sk = bpy.data.objects.new("skirt", sk_me); bpy.context.scene.collection.objects.link(sk)

clip_poses = []
for clip, fr in (("Idle", (0.0,)), ("Walk", (0.0, 0.25, 0.5, 0.75)), ("Run", (0.0, 0.25, 0.5, 0.75)), ("CrouchWalk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)),
                 ("CrouchKneelIdle", (0.0, 0.5)), ("StandStab", (0.2, 0.4, 0.6, 0.8)), ("Roll", (0.3, 0.6))):
    if rf.load_clip(arm, clip): clip_poses += [f"clip:{clip}:{f}" for f in fr]
# ---------------------------------------------------------------- 웨이트: 윗단은 몸 겉면을 따르고, 아래로 갈수록 식(둘레 각도·높이에 연속)
from mathutils.kdtree import KDTree
bidx = np.nonzero(mainv & ~in_panel)[0]
kd = KDTree(len(bidx))
for i_, v in enumerate(bidx): kd.insert(Vector(PW[v]), i_)
kd.balance()
NV = len(verts); VA = np.array(verts); Wn = np.zeros((NV, len(G)))
for i_ in range(NV):
    near = kd.find_n(Vector(VA[i_]), 6); ws = np.array([1.0 / (d_ + 0.004) for _, _, d_ in near]); ws /= ws.sum()
    for (co_, j_, d_), w_ in zip(near, ws): Wn[i_] += w_ * WW[bidx[j_]]
# 격자 이웃으로 고르게(왼·오른 다리 사이에서 갑자기 바뀌지 않게)
nb = [[] for _ in range(NV)]
for f in faces:
    for a_, b__ in zip(f, f[1:] + f[:1]): nb[a_].append(b__); nb[b__].append(a_)
for _ in range(int(P["w_smooth"])):
    Wn = np.array([0.5 * Wn[i_] + 0.5 * np.mean(Wn[nb[i_]], 0) for i_ in range(NV)])
Wf = np.zeros((NV, len(G)))
ph_v = np.degrees(np.arctan2(VA[:, 0] - CX, -(VA[:, 1] - CY))); a_v = np.abs(ph_v)
hipz = float(bone_head("LeftUpLeg")[2])
hip = P["hip_front"] + (P["hip_side"] - P["hip_front"]) * sstep(P["hip_a0"], P["hip_a1"], a_v)
hip = hip + (P["hip_back"] - P["hip_side"]) * sstep(P["hip_a1"], 180.0, a_v)
tl = np.clip((hipz - VA[:, 2]) / (hipz - ZH), 0, 1)
shin = P["shin"] * sstep(P["shin_t0"], 1.0, tl) * (1 - sstep(50.0, 75.0, a_v))
sL = sstep(-P["lr_w"], P["lr_w"], VA[:, 0] - CX)
Wf[:, gi["Hips"]] = hip
for side, sh in (("Left", sL), ("Right", 1 - sL)):
    Wf[:, gi[side + "UpLeg"]] = (1 - hip) * sh * (1 - shin); Wf[:, gi[side + "Leg"]] = (1 - hip) * sh * shin
mix = 1 - sstep(P["mix_z1"], P["mix_z0"], VA[:, 2])
Wk = rc.limit4(Wn * (1 - mix[:, None]) + Wf * mix[:, None])

# ---------------------------------------------------------------- 웅크림 늘어뜨리기 맞춤
# 웅크린 자세마다 자락을 위에서부터 중력으로 늘어뜨리고(몸에 닿으면 겉면을 타고 넘는다) 그 모양에 가장 가깝게 따라가도록
# 마디마다 뼈 몫(골반·허벅지·정강이)을 다시 푼다. 선 자세·걷기·달리기·찌르기는 지금 웨이트의 모양을 목표로 둬서 그대로 유지한다.
if P["fit"] > 0:
    KEEPP = ["rest"] + [p_ for p_ in clip_poses if p_.split(":")[1] in ("Idle", "Walk", "Run", "StandStab")]
    DRAPEP = ["crouchgame", "crouchwalk"] + [p_ for p_ in clip_poses if p_.split(":")[1] in ("CrouchWalk", "CrouchKneelIdle")]
    CB = ["Hips", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg"]; cbi = [gi[b_] for b_ in CB]
    VH = np.concatenate([VA, np.ones((NV, 1))], 1)
    def skin_mats():
        bpy.context.view_layer.update()
        AW = arm.matrix_world; AWi = AW.inverted(); out = np.zeros((len(G), 4, 4))
        for gx, g in enumerate(G):
            pb = arm.pose.bones.get(g)
            out[gx] = np.array(AW @ pb.matrix @ arm.data.bones[g].matrix_local.inverted() @ AWi) if pb else np.eye(4)
        return out
    bw_ = np.zeros(len(me.vertices)); gname = {vg.index: vg.name for vg in body.vertex_groups}
    for v in me.vertices:
        for g_ in v.groups:
            n_ = gname[g_.group]
            if any(t_ in n_ for t_ in ("Hips", "Spine", "Leg", "Foot", "Toe")): bw_[v.index] += g_.weight
    co0 = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", co0); co0 = co0.reshape(-1, 3)
    okv = np.array([tuple(k) not in sheath_key for k in np.round(co0 * 1e4).astype(np.int64)]) & (bw_ > 0.5)
    ctris = []
    for p_ in me.polygons:
        vs = list(p_.vertices)
        if all(okv[v] for v in vs):
            for k in range(1, len(vs) - 1): ctris.append((vs[0], vs[k], vs[k + 1]))
    # 조각별 안쪽 겹 정점 번호 (행, 열)
    GRID = []; b0 = 0
    for pc in PCS:
        nc = pc["V"].shape[2]; GRID.append(b0 + np.arange((NR + 1) * nc).reshape(NR + 1, nc)); b0 += 2 * (NR + 1) * nc
    ka = int(np.nonzero(ZR >= P["fit_z"])[0].max())
    def drape(S, bv):
        out = []
        gap = P["drape_gap"]; st = P["drape_stiff"]
        def coll(q):
            r_ = bv.find_nearest(Vector(q), 0.15)
            if r_[0] is None: return q
            sd = (Vector(q) - r_[0]).dot(r_[1])
            if sd < gap: q = q + np.array(r_[1]) * (gap - sd)
            return q
        for gidx_ in GRID:
            T = S[gidx_].copy(); R = VA[gidx_]; Lv = np.linalg.norm(R[1:] - R[:-1], axis=2); nc = T.shape[1]
            for c in range(nc):
                for k in range(ka + 1, NR + 1):
                    prev = T[k - 1, c]; dn = np.array((0.0, 0.0, -1.0))
                    dp = T[k - 1, c] - T[k - 2, c]; dp = dp / max(np.linalg.norm(dp), 1e-9); dn = dn * (1 - st) + dp * st; dn /= np.linalg.norm(dn)
                    q = prev + dn * Lv[k - 1, c]
                    for _ in range(5):
                        q = coll(q); d_ = q - prev; q = prev + d_ / max(np.linalg.norm(d_), 1e-9) * Lv[k - 1, c]
                    q[2] = max(q[2], 0.03); T[k, c] = q
            for _ in range(int(P["drape_relax"])):          # 옆 열끼리 당김(천이 옆으로 이어져 있다)
                T[ka + 1:, 1:-1] = 0.5 * T[ka + 1:, 1:-1] + 0.25 * (T[ka + 1:, :-2] + T[ka + 1:, 2:])
                for c in range(nc):
                    for k in range(ka + 1, NR + 1):
                        d_ = T[k, c] - T[k - 1, c]; q = T[k - 1, c] + d_ / max(np.linalg.norm(d_), 1e-9) * Lv[k - 1, c]
                        q = coll(q); q[2] = max(q[2], 0.03); T[k, c] = q
            out.append(T)
        return out
    allg = np.concatenate([g_.ravel() for g_ in GRID]); NB_ = len(CB)
    H = np.zeros((len(allg), NB_, NB_)); F = np.zeros((len(allg), NB_)); XD = {}; TD = {}; BV = {}; SO = {}; XA = {}; MBS = {}
    for pose in KEEPP + DRAPEP:
        rf.apply_pose(arm, pose); MB = skin_mats()
        X = np.einsum('gij,nj->ngi', MB, VH)[:, :, :3]; S = np.einsum('ng,ngi->ni', Wk, X)
        dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m_ = ev.to_mesh()
        Pd = np.empty(len(m_.vertices) * 3); m_.vertices.foreach_get("co", Pd); Pd = Pd.reshape(-1, 3).copy(); ev.to_mesh_clear()
        bv = BVHTree.FromPolygons([Vector(p_) for p_ in Pd], ctris)
        BV[pose] = bv; SO[pose] = S[allg]; XA[pose] = X[allg][:, cbi]
        MBS[pose] = MB
        if pose in DRAPEP:
            Tg = S.copy()
            for gidx_, T in zip(GRID, drape(S, bv)): Tg[gidx_] = T
            lam = P["fit_d"]; XD[pose] = X[allg][:, cbi]; TD[pose] = Tg[allg]
        else: Tg = S; lam = 1.0
        Xc = X[allg][:, cbi]                                # 마디 × 뼈 × 3
        H += lam * np.einsum('nbi,nci->nbc', Xc, Xc); F += lam * np.einsum('nbi,ni->nb', Xc, Tg[allg])
    rf.clear_pose(arm)
    w0 = Wk[allg][:, cbi]; w0 = w0 / np.maximum(w0.sum(1, keepdims=True), 1e-6)
    npose = len(KEEPP) + len(DRAPEP); mu = P["fit_mu"] * npose
    H += mu * np.eye(NB_)[None]; F += mu * w0
    def simplex(Wm):
        u = -np.sort(-Wm, axis=1); css = np.cumsum(u, 1) - 1; ind = np.arange(1, Wm.shape[1] + 1)
        cond = u - css / ind > 0; rho = cond.sum(1); th = css[np.arange(len(Wm)), rho - 1] / rho
        return np.maximum(Wm - th[:, None], 0)
    Wx = w0.copy(); eta = 1.0 / np.maximum(np.trace(H, axis1=1, axis2=2), 1e-9)
    for _ in range(600): Wx = simplex(Wx - eta[:, None] * (np.einsum('nbc,nc->nb', H, Wx) - F))
    def rms(Wm): return {p_.replace("clip:", ""): round(float(np.sqrt(((np.einsum('nb,nbi->ni', Wm, XD[p_]) - TD[p_]) ** 2).sum(1).mean())) * 100, 1) for p_ in DRAPEP}
    LOG["drape_rms_cm_before"] = rms(w0); LOG["drape_rms_cm_fit"] = rms(Wx)
    # 좌우 맞추기(웅크린 자세가 한쪽 무릎만 든 것이라 한쪽으로 치우친다), 격자에서 고르기, 윗단과 잇기
    sw_ = [0, 2, 1, 4, 3]; o = 0; ALP = np.zeros(len(allg))
    for gidx_ in GRID:
        n_ = gidx_.size; Wg = Wx[o:o + n_].reshape(NR + 1, gidx_.shape[1], NB_)
        Wg = 0.5 * (Wg + Wg[:, ::-1][:, :, sw_])
        for _ in range(int(P["fit_smooth"])):
            Wp = np.pad(Wg, ((1, 1), (1, 1), (0, 0)), mode='edge'); Wg = 0.4 * Wg + 0.15 * (Wp[:-2, 1:-1] + Wp[2:, 1:-1] + Wp[1:-1, :-2] + Wp[1:-1, 2:])
        Wx[o:o + n_] = Wg.reshape(n_, NB_)
        ALP[o:o + n_] = (sstep(ka, ka + 5, np.arange(NR + 1))[:, None] * P["fit"] * np.ones((1, gidx_.shape[1]))).ravel(); o += n_
    LOG["drape_rms_cm_after"] = rms(Wx)
    # 맞춘 웨이트로 천 마디가 몸 안으로 들어가는 자리(허벅지 위 등)는 앞 웨이트 쪽으로 되돌린다: 모든 자세에서 몸 밖에 있을 때까지
    XF = {p_: np.einsum('nb,nbi->ni', Wx, XA[p_]) for p_ in BV}
    def sdist(bv, q):
        r_ = bv.find_nearest(Vector(q), 0.06)
        return 1.0 if r_[0] is None else (Vector(q) - r_[0]).dot(r_[1])
    SD0 = {p_: np.array([sdist(bv, q) for q in SO[p_]]) for p_, bv in BV.items()}      # 앞 웨이트일 때의 거리(기준)
    for it_ in range(int(P["fit_back_it"])):
        bad = np.zeros(len(allg), bool)
        for p_, bv in BV.items():
            Pn = SO[p_] * (1 - ALP[:, None]) + XF[p_] * ALP[:, None]
            for i_ in np.nonzero(ALP > 0.02)[0]:
                d_ = sdist(bv, Pn[i_])
                if d_ < P["fit_clear"] and d_ < SD0[p_][i_] - 0.002: bad[i_] = True
        LOG["fit_inside_%d" % it_] = int(bad.sum())
        if not bad.any(): break
        ALP[bad] *= 0.45; o = 0
        for gidx_ in GRID:
            n_ = gidx_.size; A2 = ALP[o:o + n_].reshape(gidx_.shape); A2 = np.minimum(A2, A2[:, ::-1])
            Ap = np.pad(A2, 1, mode='edge'); A2 = np.minimum(A2, 0.4 * A2 + 0.15 * (Ap[:-2, 1:-1] + Ap[2:, 1:-1] + Ap[1:-1, :-2] + Ap[1:-1, 2:]))
            ALP[o:o + n_] = A2.ravel(); o += n_
    o = 0
    for gidx_ in GRID:
        n_ = gidx_.size; m_ = ALP[o:o + n_].reshape(gidx_.shape)[:, :, None]
        full = np.zeros(gidx_.shape + (len(G),)); full[:, :, cbi] = Wx[o:o + n_].reshape(gidx_.shape + (NB_,))
        new = Wk[gidx_] * (1 - m_) + full * m_
        Wk[gidx_] = new; Wk[gidx_ + n_] = new               # 바깥 겹도 같은 몫
        o += n_
    LOG["fit_alpha_mean"] = round(float(ALP.mean()), 3)
    Wk = rc.limit4(Wk)
    # 웅크림 보정 셰이프(RobeCrouch): 웨이트만으로 못 따라가는 나머지(늘어뜨린 목표 − 웨이트 결과)를 쉬는 자세 좌표로 되돌려 평균
    acc = np.zeros((len(allg), 3))
    for p_ in DRAPEP:
        Mb = np.einsum('ng,gij->nij', Wk[allg], MBS[p_]); Sf = np.einsum('nij,nj->ni', Mb, VH[allg])[:, :3]
        acc += np.linalg.solve(Mb[:, :3, :3], (TD[p_] - Sf)[:, :, None])[:, :, 0]
    acc /= len(DRAPEP); CRD = np.zeros((NV, 3)); o = 0
    for gidx_ in GRID:
        n_ = gidx_.size; Dg = acc[o:o + n_].reshape(gidx_.shape + (3,)); Dm = Dg[:, ::-1].copy(); Dm[..., 0] *= -1; Dg = 0.5 * (Dg + Dm)
        for _ in range(3):
            Dp = np.pad(Dg, ((1, 1), (1, 1), (0, 0)), mode='edge'); Dg = 0.4 * Dg + 0.15 * (Dp[:-2, 1:-1] + Dp[2:, 1:-1] + Dp[1:-1, :-2] + Dp[1:-1, 2:])
        ln = np.linalg.norm(Dg, axis=2, keepdims=True); Dg = Dg * np.minimum(1.0, P["crouch_max"] / np.maximum(ln, 1e-9)) * P["crouch_k"]
        Dg[:ka + 1] = 0; CRD[gidx_] = Dg; CRD[gidx_ + n_] = Dg; o += n_
    LOG["crouch_shape_cm"] = [round(float(np.linalg.norm(CRD, axis=1).mean()) * 100, 1), round(float(np.linalg.norm(CRD, axis=1).max()) * 100, 1)]
    print("##FIT", json.dumps({k_: LOG[k_] for k_ in LOG if k_.startswith(("drape_rms", "fit_"))}))
for g in G: sk.vertex_groups.new(name=g)
for gidx, g in enumerate(G):
    vg = sk.vertex_groups[g]
    for i_ in np.nonzero(Wk[:, gidx] > 1e-4)[0]: vg.add([int(i_)], float(Wk[i_, gidx]), 'REPLACE')
# 합치기
n_body = len(me.vertices)
bpy.ops.object.select_all(action='DESELECT'); sk.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
me = body.data
is_new = np.zeros(len(me.vertices), bool); is_new[n_body:] = True
LOG["after"] = dict(verts=len(me.vertices), polys=len(me.polygons), mats=[s.material.name for s in body.material_slots], uv=[u.name for u in me.uv_layers], groups=len(body.vertex_groups), mods=[m.type for m in body.modifiers])
# 막은 면의 UV는 천 무늬 자리 한 점으로
if "cap" in me.attributes:
    capa = me.attributes["cap"].data; uvd = me.uv_layers.active.data
    for p in me.polygons:
        if capa[p.index].value:
            for li in p.loop_indices: uvd[li].uv = ((rx + rw / 2) * PXU, (ry + rh / 2) * PXV)
    me.attributes.remove(me.attributes["cap"])

# ---------------------------------------------------------------- 뚫림 재기: 자세마다 새 자락 겉면 밖으로 나온 몸 정점 수
W1 = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", W1); W1 = W1.reshape(-1, 3).copy()
ALLP = ["rest", "crouchgame", "crouchwalk"] + clip_poses
outer_tris = []
for p in me.polygons:
    vs = list(p.vertices)
    if all(is_new[v] and vinfo[v - n_body][3] == 1 for v in vs):
        for k in range(1, len(vs) - 1): outer_tris.append((vs[0], vs[k], vs[k + 1]))
legw = np.zeros(len(me.vertices))
for v in me.vertices:
    for g in v.groups:
        if any(t_ in body.vertex_groups[g.group].name for t_ in ("UpLeg", "Leg", "Hips", "Spine")): legw[v.index] += g.weight
not_sheath = np.array([tuple(k) not in sheath_key for k in np.round(W1 * 1e4).astype(np.int64)])
probe = np.nonzero(~is_new & not_sheath & (legw > 0.5) & (W1[:, 2] > ZH + 0.02) & (W1[:, 2] < ZT - 0.03))[0]
POKEV = np.zeros(len(me.vertices), int); POKED = np.zeros(len(me.vertices))
def poke(pose):
    rf.apply_pose(arm, pose)
    dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
    Pd = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", Pd); Pd = Pd.reshape(-1, 3).copy(); ev.to_mesh_clear()
    bv = BVHTree.FromPolygons([Vector(p) for p in Pd], outer_tris); n = 0; worst = 0.0
    for v in probe:
        loc, nor, idx, dist = bv.find_nearest(Vector(Pd[v]), 0.08)
        if loc is None: continue
        d = (Vector(Pd[v]) - loc).dot(nor)
        if d > 0.004 and d > 0.9 * dist:
            # 겉면의 바깥쪽에 있고, 바로 안쪽으로 겉면이 있다 = 천을 뚫고 나옴
            n += 1; worst = max(worst, d)
        if d > 0.004 and d > 0.9 * dist: POKEV[v] += 1; POKED[v] = max(POKED[v], d)
    return [n, round(worst * 100, 1)]
if "nomeasure" not in ARGS:
    vnb = [[] for _ in range(len(me.vertices))]; probe_set = set(probe.tolist())
    for e in me.edges: vnb[e.vertices[0]].append(e.vertices[1]); vnb[e.vertices[1]].append(e.vertices[0])
    for it_ in range(int(P["tuck_it"])):
        POKED[:] = 0
        tot = sum(poke(p_)[0] for p_ in ALLP); rf.clear_pose(arm)
        off = np.nonzero((POKED > 0.004) & ~is_new)[0]
        LOG["tuck_%d" % it_] = [int(tot), int(len(off))]
        if not len(off): break
        mv = np.zeros(len(me.vertices)); mv[off] = np.minimum(POKED[off] + P["tuck_add"], P["tuck_max"])
        for v in off:                                   # 이웃도 절반쯤 같이(뾰족하게 꺼지지 않게)
            for u in vnb[v]:
                if not is_new[u] and u in probe_set: mv[u] = max(mv[u], 0.5 * mv[v])
        dx_, dy_ = W1[:, 0] - CX, W1[:, 1] - CY; r_ = np.maximum(np.hypot(dx_, dy_), 1e-6); mv = np.minimum(mv, 0.6 * r_)
        W1[:, 0] -= dx_ / r_ * mv; W1[:, 1] -= dy_ / r_ * mv
        me.vertices.foreach_set("co", W1.ravel()); me.update()
    # 그래도 남는 것(다리 사이에 늘어진 천 조각처럼 골반만 따르는 숨은 조각)은 가장 가까운 자락 정점의 웨이트를 받아 자락과 함께 움직이게 한다
    POKED[:] = 0
    for p_ in ALLP: poke(p_)
    rf.clear_pose(arm)
    off = np.nonzero((POKED > 0.004) & ~is_new)[0]; LOG["reweight_verts"] = int(len(off))
    if len(off):
        ring = set(off.tolist())
        for v in off: ring.update(u for u in vnb[v] if not is_new[u] and u in probe_set)
        kd2 = KDTree(NV)
        for i_ in range(NV): kd2.insert(Vector(VA[i_]), i_)
        kd2.balance()
        for v in ring:
            j_ = kd2.find(Vector(W1[v]))[1]
            for g in body.vertex_groups: g.remove([int(v)])
            for gidx in np.nonzero(Wk[j_] > 1e-4)[0]: body.vertex_groups[G[gidx]].add([int(v)], float(Wk[j_, gidx]), 'REPLACE')
    # 마지막: 그래도 나오는 몇 개(다리 사이에 늘어진 천 조각 등)는 골반 안쪽 한 점으로 접어 넣는다(골반 뼈만 따름, 자락 안이라 안 보인다)
    POKED[:] = 0
    for p_ in ALLP: poke(p_)
    rf.clear_pose(arm)
    off = np.nonzero((POKED > 0.004) & ~is_new)[0]; LOG["collapsed_verts"] = int(len(off))
    for v in off:
        W1[v] = (CX, CY, max(W1[v, 2], 0.95))
        for g in body.vertex_groups: g.remove([int(v)])
        body.vertex_groups["Hips"].add([int(v)], 1.0, 'REPLACE')
    if len(off): me.vertices.foreach_set("co", W1.ravel()); me.update()
    POKEV[:] = 0
    LOG["poke"] = {}
    for p_ in ALLP:
        before_ = POKEV.copy(); LOG["poke"][p_.replace("clip:", "")] = poke(p_); new_ = np.nonzero(POKEV - before_)[0]
        if len(new_) >= 5:
            a_ = np.degrees(np.arctan2(W1[new_, 0] - CX, -(W1[new_, 1] - CY)))
            print("##POKED", p_, len(new_), "phi", np.percentile(a_, [5, 50, 95]).round(0).tolist(), "z", np.percentile(W1[new_, 2], [5, 50, 95]).round(2).tolist())
    rf.clear_pose(arm)
    print("##POKE", json.dumps(LOG["poke"]))
    pk = np.nonzero(POKEV)[0]
    if len(pk): print("##POKEV", len(pk), "z", W1[pk, 2].min().round(3), W1[pk, 2].max().round(3), "top", [(int(v), W1[v].round(3).tolist(), int(POKEV[v])) for v in pk[np.argsort(-POKEV[pk])[:12]]])

# ---------------------------------------------------------------- 손가락·소매 웨이트 손질
if "LeftHandRing3" not in body.vertex_groups: body.vertex_groups.new(name="LeftHandRing3")
Gn, Wb = rc.read_weights(body); gix = {n: i for i, n in enumerate(Gn)}; Wb = np.array(Wb, dtype=np.float64); Wb0 = Wb.copy()
def bone_seg(n):
    b_ = arm.data.bones[n]; return np.array(arm.matrix_world @ b_.head_local), np.array(arm.matrix_world @ b_.tail_local)
# 왼손 약지 끝마디: 끝마디 뼈 머리보다 손끝 쪽에 있는 약지 정점의 몫을 끝마디 뼈로 옮긴다(쉬는 자세 모양은 그대로)
h3, t3 = bone_seg("LeftHandRing3"); ax3 = (t3 - h3) / np.linalg.norm(t3 - h3); rel = W1 - h3; s3 = rel @ ax3; r3 = np.linalg.norm(rel - np.outer(s3, ax3), axis=1)
wr = Wb[:, gix["LeftHandRing1"]] + Wb[:, gix["LeftHandRing2"]]
f3 = sstep(-0.004, 0.004, s3) * (wr > 0.01) * (r3 < 0.02)
Wb[:, gix["LeftHandRing3"]] += wr * f3; Wb[:, gix["LeftHandRing1"]] *= 1 - f3; Wb[:, gix["LeftHandRing2"]] *= 1 - f3
LOG["ring3_verts"] = int((Wb[:, gix["LeftHandRing3"]] > 0.01).sum())
# 소매 천: 아래팔을 따르던 소매 끝 정점을 위팔만 따르게(팔꿈치를 굽히면 소매 끝이 찢겨 삐죽해졌다). 팔 축에서 먼 넓은 소매 천만 고른다
uvv = np.zeros((len(me.vertices), 2)); uvd_ = me.uv_layers.active.data
for l_ in me.loops: uvv[l_.vertex_index] = uvd_[l_.index].uv
colv = B[np.clip((uvv[:, 1] * TH_).astype(int), 0, TH_ - 1), np.clip((uvv[:, 0] * TW_).astype(int), 0, TW_ - 1), :3]
cloth = (colv[:, 2] > colv[:, 0] * 1.7) & (colv[:, 2] > colv[:, 1] * 1.5) & (colv[:, 2] > 0.1)   # 도포의 파란 천만(어두운 팔 갑옷·청록 발광은 뺀다)
LOG["sleeve_verts"] = {}
for side in ("Left", "Right"):
    ha, ta = bone_seg(side + "Arm"); hf, tf = bone_seg(side + "ForeArm"); A_, F_ = gix[side + "Arm"], gix[side + "ForeArm"]
    def seg_d(Pp, a_, b_):
        ab = b_ - a_; t_ = np.clip(((Pp - a_) @ ab) / (ab @ ab), 0, 1); return np.linalg.norm(Pp - (a_ + np.outer(t_, ab)), axis=1)
    dax = np.minimum(seg_d(W1, ha, ta), seg_d(W1, hf, tf)); sa = ((W1 - ha) @ (ta - ha)) / ((ta - ha) @ (ta - ha))
    sel = cloth & ~is_new & (Wb[:, F_] > 0.01) & (Wb[:, A_] + Wb[:, F_] > 0.3) & (sa < P["sleeve_s"]) & (dax > P["sleeve_r"])
    Wb[sel, A_] += Wb[sel, F_]; Wb[sel, F_] = 0
    LOG["sleeve_verts"][side] = [int(sel.sum()), int((cloth & (Wb0[:, F_] > 0.01)).sum())]
chg = np.nonzero(np.abs(Wb - Wb0).sum(1) > 1e-6)[0]
for v in chg:
    for gidx in np.nonzero((Wb[v] > 1e-4) | (Wb0[v] > 1e-4))[0]:
        if Wb[v, gidx] > 1e-4: body.vertex_groups[Gn[gidx]].add([int(v)], float(Wb[v, gidx]), 'REPLACE')
        else: body.vertex_groups[Gn[gidx]].remove([int(v)])
print("##WFIX", json.dumps({"ring3": LOG["ring3_verts"], "sleeve": LOG["sleeve_verts"]}))

# ---------------------------------------------------------------- 자락 흔들림 셰이프(앞 단계와 같은 식, 새 자락 위에)
z = W1[:, 2]; t = np.clip((P["sway_top"] - z) / (P["sway_top"] - ZH), 0, 1) ** 2 * is_new
A = P["sway_amp"]; xs, ys = W1[:, 0], W1[:, 1]
shapes = {
    "RobeSwayL": (np.stack([A * t * np.where(xs < -0.08, 0.45, 1.0), 0 * t, 0 * t], 1)),
    "RobeSwayR": (np.stack([-A * t * np.where(xs > 0.08, 0.45, 1.0), 0 * t, 0 * t], 1)),
    "RobeSwayF": (np.stack([0 * t, -A * t * np.where(ys > 0.03, 0.4, 1.0), 0 * t], 1)),
    "RobeSwayB": (np.stack([0 * t, A * t * np.where(ys < -0.03, 0.4, 1.0), 0 * t], 1)),
}
body.shape_key_add(name="Basis", from_mix=False)
for nm, D in shapes.items():
    skk = body.shape_key_add(name=nm, from_mix=False); skk.value = 0.0
    skk.data.foreach_set("co", (W1 + D).ravel())
if P["fit"] > 0 and P["crouch_k"] > 0:   # 기본은 끔: 평균 보정은 허벅지가 천을 뚫고 나와 쓰지 않는다(Blender 확인)
    Dc = np.zeros_like(W1); Dc[n_body:] = CRD
    skk = body.shape_key_add(name="RobeCrouch", from_mix=False); skk.value = 0.0; skk.data.foreach_set("co", (W1 + Dc).ravel())
LOG["shape_keys"] = [k.name for k in me.shape_keys.key_blocks]

# ---------------------------------------------------------------- 사진
if "norender" not in ARGS:
    co = rc.setup_scene((560, 640)); M = [body, hilt]
    for m_ in bpy.data.materials: m_.use_backface_culling = False
    rc.views(co, M, f"{OUT}/{TAG}_rest_tex.png", [((0, 0, 0.9), az, 8, 1.1) for az in (0, 45, 90, 135, 180, 225, 270, 315)])
    rc.views(co, M, f"{OUT}/{TAG}_rest_clay.png", [((0, 0, 0.9), az, el, 1.1) for az, el in ((0, 8), (90, 8), (180, 8), (270, 8), (45, -35), (135, -35), (225, 35), (315, 35))], True)
    rc.views(co, M, f"{OUT}/{TAG}_full_tex.png", rc.FULL)
    rc.POSES["drag"] = [("Spine", 'X', 30), ("Spine2", 'X', 20), ("LeftUpLeg", 'X', -70), ("LeftLeg", 'X', 110), ("RightUpLeg", 'X', -70), ("RightLeg", 'X', 110), ("LeftArm", 'Z', -60), ("RightArm", 'Z', 60), ("LeftForeArm", 'Z', -40), ("RightForeArm", 'Z', 40)]
    rc.POSES["armsfwd"] = [("LeftArm", 'Z', -75), ("RightArm", 'Z', 75), ("LeftForeArm", 'Z', -60), ("RightForeArm", 'Z', 60)]
    ps = []
    PL = (("walk", "clip:Walk:0.25"), ("run", "clip:Run:0.0"), ("run2", "clip:Run:0.5"), ("crouchgame", "crouchgame"), ("crouchwalk", "clip:CrouchWalk:0.17"), ("cw2", "clip:CrouchWalk:0.67"), ("kneel", "clip:CrouchKneelIdle:0.0"), ("stab", "clip:StandStab:0.5"), ("stab2", "clip:StandStab:0.8"))
    if "fewposes" in ARGS: PL = (("run2", "clip:Run:0.5"), ("crouchgame", "crouchgame"), ("cw1", "clip:CrouchWalk:0.17"), ("cw4", "clip:CrouchWalk:0.67"), ("kneel", "clip:CrouchKneelIdle:0.0"), ("stab", "clip:StandStab:0.5"), ("drag", "drag"))
    for label, pose in PL:
        if pose.startswith("clip:") and pose.split(":")[1] not in rf.CLIP_ACTIONS: continue
        rf.apply_pose(arm, pose)
        h = arm.matrix_world @ arm.pose.bones["Hips"].head; tg = (h.x, h.y - 0.05, h.z - 0.15); o = f"{OUT}/_p_{label}.png"
        rc.views(co, M, o, [(tg, az, el, 1.3) for az, el in ((90, 10), (180, 15), (0, 10), (270, 10), (135, 25), (25, -8))], "clayposes" in ARGS, cols=6); ps.append(o)
    if len(ps) > 5: rc.sheet(ps[:5], f"{OUT}/{TAG}_poses1.png", 1); rc.sheet(ps[5:], f"{OUT}/{TAG}_poses2.png", 1)
    else: rc.sheet(ps, f"{OUT}/{TAG}_poses1.png", 1)
    kc = me.shape_keys.key_blocks.get("RobeCrouch") if me.shape_keys else None
    if kc:
        kc.value = 1.0; ps = []
        for label, pose in (("crouchgame", "crouchgame"), ("cw1", "clip:CrouchWalk:0.17"), ("kneel", "clip:CrouchKneelIdle:0.0"), ("drag", "drag")):
            rf.apply_pose(arm, pose)
            h = arm.matrix_world @ arm.pose.bones["Hips"].head; tg = (h.x, h.y - 0.05, h.z - 0.15); o = f"{OUT}/_pc_{label}.png"
            rc.views(co, M, o, [(tg, az, el, 1.3) for az, el in ((90, 10), (180, 15), (0, 10), (270, 10), (135, 25), (25, -8))], False, cols=6); ps.append(o)
        rc.sheet(ps, f"{OUT}/{TAG}_crouchshape.png", 1); kc.value = 0.0
    rf.apply_pose(arm, "armsfwd"); h = arm.matrix_world @ arm.pose.bones["Spine2"].head
    rc.views(co, M, f"{OUT}/{TAG}_armsfwd.png", [((h.x, h.y - 0.1, h.z), az, el, 0.8) for az, el in ((0, 10), (90, 10), (270, 10), (45, 30), (315, 30), (180, 10))], False, cols=6)
    rf.clear_pose(arm)

# ---------------------------------------------------------------- 내보내기
STAGE = os.environ.get("LOOK_STAGE", "")   # 주면 게임 폴더를 건드리지 않고 이 폴더에만 FBX·텍스처를 쓴다
if "noexport" not in ARGS:
    if STAGE: os.makedirs(STAGE, exist_ok=True)
    for f_ in os.listdir(TMP):
        if STAGE: shutil.copyfile(f"{TMP}/{f_}", f"{STAGE}/{f_}"); continue
        shutil.copyfile(f"{TMP}/{f_}", f"{GAME}/Textures/{f_}")
        if f_ in ("ghost7_base_color.png", "ghost7_normal.png", "ghost7_orm.png"): shutil.copyfile(f"{TMP}/{f_}", f"{EXP}/textures/{f_}")
    for im in bpy.data.images:
        for key_ in TEXN:
            if os.path.splitext(os.path.basename(im.filepath))[0] == key_: im.filepath = f"{EXP}/textures/{key_}.png"
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    if arm.animation_data: arm.animation_data.action = None
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    if STAGE:
        bpy.ops.export_scene.fbx(filepath=STAGE + "/ghost7.fbx", bake_anim=False, **COMMON); LOG["exported"] = [STAGE + "/ghost7.fbx"]
    else:
        bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
        shutil.copyfile(EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx")
        LOG["exported"] = [EXP + "/ghost7_final.fbx", GAME + "/ghost7.fbx"]
json.dump(LOG, open(WORK + f"/robe_rebuild_1222b_{TAG}_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps({k: v for k, v in LOG.items() if k not in ("poke", "params")}, ensure_ascii=False))
