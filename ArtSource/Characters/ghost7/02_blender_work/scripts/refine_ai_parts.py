# GHOST-7 "AI 티" 정리 (2026-12-04)
#  1) 녹아 붙은 손 -> 마디가 나뉜 하드서피스 로봇 손(손 뼈에 rigid). 팔뚝은 손목에서 평면으로 잘라 막는다.
#  2) 팔뚝의 가짜 글자(왼팔 위·아래, 오른팔 아래) -> 지우고 가는 발광 선 / 세그먼트 게이지(텍셀의 3D 위치로 그린다)
#  3) 왼쪽 어깨 뒤 녹은 장비 -> 베벨 배터리 팩(Spine2 rigid)
#  4) 오른쪽 엉덩이(캡처 앞 화면의 왼쪽)의 녹은 장치 -> 베벨 허리 포드(Hips rigid)
#  5) 쓰이지 않는 텍셀(지운 부위 포함)에 남은 청록 글자도 지움
# 입력은 항상 다듬기 전 사본(02_blender_work/ghost7_work_pre_refine.blend + 05_final_export/_backup_20261204/textures)이라
# 몇 번을 다시 돌려도 결과가 같다. 애니메이션 FBX(ghost7@*.fbx)는 건드리지 않는다(모델 FBX만 내보냄).
# 출력: 02_blender_work/ghost7_work.blend, 05_final_export/ghost7_final.fbx, 05_final_export/textures/*.png, 02_blender_work/refine_log.json
# 사용: blender -b --factory-startup --python refine_ai_parts.py -- [--stage select|full] [--no-export]
import bpy, bmesh, sys, os, json, math, numpy as np
from mathutils import Matrix, Vector
SCR = "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts"
sys.path.insert(0, SCR)
from common import *
import texproc
import importlib, refine_parts as RP
importlib.reload(RP)

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
STAGE = ARGS[ARGS.index('--stage') + 1] if '--stage' in ARGS else 'full'
DO_EXPORT = '--no-export' not in ARGS
IN_BLEND = WORK + "/ghost7_work_pre_refine.blend"
IN_TEX = EXP + "/_backup_20261204/textures"
OUT_TEX = EXP + "/textures"
DBG_DIR = os.environ.get("GH_DBG_DIR", WORK + "/_refine_debug")
TS = 2048
LOG = {}
def log(k, v):
    LOG[k] = v; print("##", k, v)

P = dict(
    hand_cut_x=0.690,                                          # 왼손: x=0.690 평면으로 자름(오른손은 뼈 위치 차만큼 옮긴 거울)
    back_box=((0.040, 0.122, 1.34), (0.218, 0.30, 1.725)),     # 등 장비 삭제 상자(면 중심, min/max)
    waist_c=(-0.180, -0.076, 1.122), waist_r=0.070,             # 허리 장치 삭제 구(면 중심)
    lod0_max=19600, lod1_total=9545, lod2_total=3823,           # 기존 LOD 삼각형 수에 맞춤
    sharp_deg=40.0,
    glow_hw=0.0011,                                             # 팔뚝 발광 선 반폭(m)
)

bpy.ops.wm.open_mainfile(filepath=IN_BLEND)
sc = bpy.context.scene
arm = bpy.data.objects["Armature"]
if arm.animation_data: arm.animation_data.action = None
for i in (1, 2):
    ob = bpy.data.objects.get(f"ghost7_LOD{i}")
    if ob:
        me_ = ob.data; bpy.data.objects.remove(ob); bpy.data.meshes.remove(me_)
o = bpy.data.objects["ghost7_LOD0"]
mat = o.data.materials[0]
def tris(obj): return sum(len(p.vertices) - 2 for p in obj.data.polygons)
log("lod0_tris_before", tris(o))
log("lod0_has_custom_normals", o.data.has_custom_normals)
BH = {b.name: Vector(b.head_local) for b in arm.data.bones}
R_OFF = BH["RightHand"] - Vector((-BH["LeftHand"].x, BH["LeftHand"].y, BH["LeftHand"].z))   # 오른손 = 왼손 거울 + 이 차이
log("right_hand_mirror_offset", [round(x, 4) for x in R_OFF])

# ================================================================== 1. 지우기
me = o.data
bm = bmesh.new(); bm.from_mesh(me)
dl = bm.verts.layers.deform.active
uvl = bm.loops.layers.uv.active
cutL = P["hand_cut_x"]; cutR = -P["hand_cut_x"] + R_OFF.x
# 1a. 손: 평면으로 자르고 바깥 버림
HANDCUT = {}
for side, cut, sg in (("L", cutL, 1.0), ("R", cutR, -1.0)):
    n0 = sum(len(f.verts) - 2 for f in bm.faces)
    geom = [f for f in bm.faces if f.calc_center_median().z > 1.3 and any(sg * v.co.x > sg * cut - 0.03 for v in f.verts)]
    gv = list({v for f in geom for v in f.verts}); ge = list({e for f in geom for e in f.edges})
    bmesh.ops.bisect_plane(bm, geom=gv + ge + geom, dist=1e-6, plane_co=(cut, 0, 0), plane_no=(sg, 0, 0), clear_outer=True)
    loose = [v for v in bm.verts if not v.link_faces]; bmesh.ops.delete(bm, geom=loose, context='VERTS')
    cv = np.array([v.co[:] for v in bm.verts if abs(v.co.x - cut) < 1e-5 and v.is_boundary])
    HANDCUT[side] = dict(center=((cv.min(0) + cv.max(0)) / 2), half=((cv.max(0) - cv.min(0)) / 2), n=len(cv))
    log(f"hand{side}_removed_tris", n0 - sum(len(f.verts) - 2 for f in bm.faces))
    log(f"hand{side}_cut", dict(center=HANDCUT[side]["center"].round(4).tolist(), half=HANDCUT[side]["half"].round(4).tolist(), verts=len(cv)))
# 1b. 등 장비, 허리 장치: 영역 안 면 삭제(장비 밑에 원래 몸 표면이 없어 영역째 지운다 -> 막은 뒤 새 부품이 그 자리를 덮는다)
(b0, b1) = P["back_box"]; wc = Vector(P["waist_c"])
SEL = {"back": [], "waist": []}
for f in bm.faces:
    c = f.calc_center_median()
    if all(b0[k] < c[k] < b1[k] for k in range(3)): SEL["back"].append(f)
    elif (c - wc).length < P["waist_r"]: SEL["waist"].append(f)
INFO = {}
for k, fs in SEL.items():
    vs = {v for f in fs for v in f.verts}
    co = np.array([v.co[:] for v in vs]); nr = np.array([np.array(f.normal) * f.calc_area() for f in fs]).sum(0)
    INFO[k] = dict(min=co.min(0), max=co.max(0), normal=nr / (np.linalg.norm(nr) + 1e-12))
    log(f"{k}_removed_tris", sum(len(f.verts) - 2 for f in fs))
    log(f"{k}_region", dict(min=INFO[k]["min"].round(3).tolist(), max=INFO[k]["max"].round(3).tolist(), normal=INFO[k]["normal"].round(2).tolist()))
bmesh.ops.delete(bm, geom=[f for fs in SEL.values() for f in fs], context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')

# 구멍 가장자리(= 몸 표면 위)에 2차 곡면을 맞춘다: 등은 y=f(x,z), 허리는 x=f(y,z). 새 부품 배치(몸에 붙이기)에 쓴다.
def fit_quad(pts, ax, ua, va):
    u, v, h = pts[:, ua], pts[:, va], pts[:, ax]
    A = np.stack([np.ones_like(u), u, v, u * u, u * v, v * v], 1)
    coef, *_ = np.linalg.lstsq(A, h, rcond=None)
    return coef, float(np.abs(h - A @ coef).mean())
def quad(coef, u, v): return float(coef @ np.array([1, u, v, u * u, u * v, v * v]))
bv = [v for v in bm.verts if v.is_boundary]
rim_b = np.array([v.co[:] for v in bv if b0[0] - 0.01 < v.co.x < b1[0] + 0.01 and b0[2] - 0.01 < v.co.z < b1[2] + 0.01 and v.co.y > 0.05])
rim_w = np.array([v.co[:] for v in bv if (v.co - wc).length < P["waist_r"] + 0.015 and v.co.x < -0.05])
cb, eb = fit_quad(rim_b, 1, 0, 2); cw, ew = fit_quad(rim_w, 0, 1, 2)
log("rim_fit", dict(back_pts=len(rim_b), back_res_mm=round(eb * 1000, 2), waist_pts=len(rim_w), waist_res_mm=round(ew * 1000, 2)))

# ================================================================== 2. 구멍 막기(경계 고리마다 중심점 부채꼴, 무게는 고리 평균, 안쪽으로 4mm)
# 손목 절단면은 평평한 부채꼴(손목 베어링이 덮음), 등·허리 구멍은 새 팩·포드가 덮는다. UV는 뒤에서 어두운 색 칸으로 보낸다.
def boundary_loops(bm):
    bnd = {e for e in bm.edges if e.is_boundary}
    loops = []
    while bnd:
        e = bnd.pop(); start = e.verts[0]; cur = e.verts[1]; loop = [start]
        while cur is not start:
            loop.append(cur)
            nxt = [x for x in cur.link_edges if x in bnd]
            if not nxt: break
            bnd.discard(nxt[0]); cur = nxt[0].other_vert(cur)
        loops.append(loop)
    return loops
cap_faces = []
for lp in boundary_loops(bm):
    if len(lp) < 3: continue
    c = sum((v.co for v in lp), Vector()) / len(lp)
    planar = max(abs(v.co.x - lp[0].co.x) for v in lp) < 1e-5
    nsum = Vector()
    for v in lp:
        for f in v.link_faces: nsum += f.normal
    cv = bm.verts.new(c if planar or nsum.length == 0 else c - nsum.normalized() * 0.004)
    acc = {}
    for v in lp:
        for g, w in v[dl].items(): acc[g] = acc.get(g, 0) + w / len(lp)
    for g, w in acc.items(): cv[dl][g] = w
    for i in range(len(lp)):
        try: cap_faces.append(bm.faces.new((lp[(i + 1) % len(lp)], lp[i], cv)))
        except ValueError: pass
bm.normal_update()
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.normal_update()
log("cap_faces", len(cap_faces)); log("boundary_edges_after_cap", sum(1 for e in bm.edges if e.is_boundary))
bm.faces.index_update()
cap_idx = [f.index for f in cap_faces]
CAPSET = set(cap_idx)
bm.to_mesh(me); bm.free(); me.update()
log("body_tris_after_remove", tris(o))

if STAGE == 'select':
    os.makedirs(DBG_DIR, exist_ok=True)
    red = bpy.data.materials.new("dbg_red"); red.use_nodes = True
    next(n for n in red.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (1, 0, 0, 1)
    me.materials.append(red)
    for i in cap_idx: me.polygons[i].material_index = 1
    bpy.ops.wm.save_as_mainfile(filepath=DBG_DIR + "/select.blend")
    print("STAGE select saved"); sys.exit(0)

# ================================================================== 3. 텍스처
def load_arr(path):
    im = bpy.data.images.load(path); im.colorspace_settings.name = 'Non-Color'
    a = texproc.arr(im)[..., :3].copy(); bpy.data.images.remove(im); return a
B = load_arr(IN_TEX + "/ghost7_base_color.png")
O = load_arr(IN_TEX + "/ghost7_orm.png")
N = load_arr(IN_TEX + "/ghost7_normal.png")
assert B.shape[:2] == (TS, TS)

def raster(obj, size, skip=()):
    """UV 공간에 면을 찍어 텍셀마다 3D 위치(휴지 자세)·면 법선·주 뼈를 얻는다(skip: 막은 면은 뺌)"""
    me = obj.data; nl = len(me.loops)
    uv = np.empty(nl * 2); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2) * size
    lv = np.empty(nl, np.int64); me.loops.foreach_get("vertex_index", lv)
    co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    gi = {g.index: g.name for g in obj.vertex_groups}
    bone = np.array([BONES.index(gi[max(v.groups, key=lambda g: g.weight).group]) if v.groups else -1 for v in me.vertices])
    POS = np.zeros((size, size, 3), np.float32); NRM = np.zeros((size, size, 3), np.float32)
    COV = np.zeros((size, size), bool); BON = np.full((size, size), -1, np.int16)
    for p in me.polygons:
        if p.index in skip: continue
        ls = list(p.loop_indices); nrm = np.array(p.normal)
        for k in range(1, len(ls) - 1):
            ia, ib, ic = ls[0], ls[k], ls[k + 1]
            a, b, c = uv[ia], uv[ib], uv[ic]
            x0, x1 = int(max(0, np.floor(min(a[0], b[0], c[0])))), int(min(size - 1, np.ceil(max(a[0], b[0], c[0]))))
            y0, y1 = int(max(0, np.floor(min(a[1], b[1], c[1])))), int(min(size - 1, np.ceil(max(a[1], b[1], c[1]))))
            if x1 < x0 or y1 < y0: continue
            X, Y = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(d) < 1e-12: continue
            l1 = ((b[1] - c[1]) * (X - c[0]) + (c[0] - b[0]) * (Y - c[1])) / d
            l2 = ((c[1] - a[1]) * (X - c[0]) + (a[0] - c[0]) * (Y - c[1])) / d
            l3 = 1 - l1 - l2
            ins = (l1 >= -0.03) & (l2 >= -0.03) & (l3 >= -0.03)
            if not ins.any(): continue
            pa, pb, pc = co[lv[ia]], co[lv[ib]], co[lv[ic]]
            pos = l1[..., None] * pa + l2[..., None] * pb + l3[..., None] * pc
            sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
            POS[sl][ins] = pos[ins]; NRM[sl][ins] = nrm; COV[sl][ins] = True; BON[sl][ins] = bone[lv[ia]]
    return POS, NRM, COV, BON

def dilate(m, r):
    m = m.copy()
    for _ in range(r):
        n = m.copy()
        n[1:] |= m[:-1]; n[:-1] |= m[1:]; n[:, 1:] |= m[:, :-1]; n[:, :-1] |= m[:, 1:]
        m = n
    return m

POS, NRM, COV, BON = raster(o, TS, CAPSET)
log("tex_covered_fraction", round(float(COV.mean()), 4))
L = B.mean(-1)
sat = B[..., 2] - B[..., 0]
TEXT = (sat > 0.06) & (B[..., 2] > 0.20)          # 청록 계열(글자·발광 선·바이저)
VISOR = TEXT & (BON == BONES.index("Head"))
CYANC = np.median(B[VISOR & (B[..., 2] > 0.45)], axis=0)
log("glow_color_from_visor", CYANC.round(3).tolist())
DARKC = np.median(B[COV & (L < 0.16) & ~TEXT], axis=0)
X_, Y_, Z_ = POS[..., 0], POS[..., 1], POS[..., 2]
iLF, iLH, iRF, iRH = (BONES.index(n) for n in ("LeftForeArm", "LeftHand", "RightForeArm", "RightHand"))
# 글자 판 3곳: (이름, 영역 마스크, 디자인)
REG = [
    ("L_forearm_top", COV & ((BON == iLF) | (BON == iLH)) & (X_ > 0.47) & (NRM[..., 2] > 0.2), "lines3"),
    ("L_forearm_bottom", COV & ((BON == iLF) | (BON == iLH)) & (X_ > 0.47) & (NRM[..., 2] < -0.2), "gauge5"),
    ("R_forearm_bottom", COV & ((BON == iRF) | (BON == iRH)) & (X_ < -0.47) & (NRM[..., 2] < -0.2), "lines2"),
]
def sstep(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
TEXLOG = {}
ERASED = np.zeros((TS, TS), bool); GLOW = np.zeros((TS, TS), np.float32)
for name, R, design in REG:
    t = TEXT & R
    if t.sum() < 30:
        TEXLOG[name] = "no text"; continue
    pts = POS[t]
    lo, hi = np.percentile(pts, 1, axis=0), np.percentile(pts, 99, axis=0)
    # 글자 + 번진 테두리(3D로 2.5mm 안) 지우기
    inbox = R & np.all((POS >= lo - 0.004) & (POS <= hi + 0.004), axis=-1)
    er = dilate(t, 3) & inbox
    panel = inbox & ~er & (L < 0.30)
    pc = np.median(B[panel], axis=0) if panel.sum() > 50 else DARKC
    B[er] = pc
    O[er, 1] = np.median(O[panel, 1]) if panel.sum() > 50 else O[er, 1]
    O[er, 2] = np.median(O[panel, 2]) if panel.sum() > 50 else O[er, 2]
    N[er] = (0.5, 0.5, 1.0)
    ERASED |= er
    # 디자인: 팔뚝 축(x)을 따라 가는 선. 가로 좌표는 y
    x0, x1 = lo[0] + 0.006, hi[0] - 0.006
    yc = (lo[1] + hi[1]) / 2
    hw = P["glow_hw"]; px = 0.0005
    a = np.zeros((TS, TS), np.float32)
    def bar(ya, xa, xb, hwid, val=1.0):
        d = np.abs(Y_ - ya)
        along = np.minimum(X_ - min(xa, xb), max(xa, xb) - X_)
        core = sstep(-px, px, hwid - d) * sstep(-px, px, along)
        halo = 0.30 * np.exp(-np.maximum(d - hwid, 0) / 0.0016) * sstep(-px, px, along + 0.002)
        return np.maximum(core, halo) * val
    box = R & np.all((POS >= lo - 0.002) & (POS <= hi + 0.002), axis=-1)
    if design == "lines3":
        for k in (-1, 0, 1):
            xa, xb = (x0, x1) if k else (x0 + 0.012, x1 - 0.012)
            a = np.maximum(a, bar(yc + k * 0.0075, xa, xb, hw))
    elif design == "lines2":
        for k in (-1, 1):
            a = np.maximum(a, bar(yc + k * 0.0045, x0, x1, hw))
    elif design == "gauge5":
        gap = 0.0035; segl = (x1 - x0 - 4 * gap) / 5
        for s in range(5):
            xa = x0 + s * (segl + gap)
            a = np.maximum(a, bar(yc, xa, xa + segl, 0.0024, 1.0 if s < 4 else 0.35))
    a = np.where(box, a, 0)
    GLOW = np.maximum(GLOW, a)
    TEXLOG[name] = dict(text_texels=int(t.sum()), erased=int(er.sum()), panel_color=pc.round(3).tolist(),
                        bbox_min=lo.round(3).tolist(), bbox_max=hi.round(3).tolist(), design=design, glow_texels=int((a > 0.5).sum()))
B = B * (1 - GLOW[..., None]) + CYANC * GLOW[..., None]
O[..., 1] = np.where(GLOW > 0.5, 0.3, O[..., 1]); O[..., 2] = np.where(GLOW > 0.5, 0.0, O[..., 2])
log("forearm_text", TEXLOG)
# 쓰이지 않는 텍셀(지운 부위 포함)의 청록 글자·줄무늬: 어두운 색으로(섬 가장자리 6px 여유는 둠)
COVD = dilate(COV, 6)
stray = TEXT & ~COVD
B[stray] = DARKC; O[stray, 1] = 0.6; O[stray, 2] = 0.0
log("unused_cyan_texels_cleared", int(stray.sum()))
# 지운 장비 둘레 몸 표면에 번져 남은 청록 줄무늬: 같은 둘레의 청록 아닌 어두운 색(중앙값)으로
NEAR = {"back": np.all((POS > np.array(b0) - 0.03) & (POS < np.array(b1) + 0.03), axis=-1) & (Y_ > 0.06),
        "waist": np.linalg.norm(POS - np.array(P["waist_c"]), axis=-1) < P["waist_r"] + 0.04}
for k, m in NEAR.items():
    m = m & COV
    sm = dilate(TEXT & m, 2) & m
    ref = m & ~dilate(TEXT, 3) & (L < 0.30)
    if sm.any() and ref.sum() > 50:
        B[sm] = np.median(B[ref], axis=0); O[sm, 1] = np.median(O[ref, 1]); O[sm, 2] = np.median(O[ref, 2]); N[sm] = (0.5, 0.5, 1.0)
    log(f"{k}_smear_texels_cleared", int(sm.sum()))
# 남은 청록(바이저 등)을 뼈별로 기록
TEXT2 = ((B[..., 2] - B[..., 0]) > 0.06) & (B[..., 2] > 0.20) & COV & ~(GLOW > 0.3)
log("remaining_cyan_texels_by_bone", {BONES[b]: int((TEXT2 & (BON == b)).sum()) for b in range(len(BONES)) if (TEXT2 & (BON == b)).sum() > 0})

# 3b. 새 부품용 색 칸(32px 정사각형 4개, 쓰이지 않는 곳)
L2 = B.mean(-1)
met = O[..., 2]
SW = {
    RP.ARMOR: (np.median(B[COV & (met > 0.45) & ~TEXT], axis=0), float(np.median(O[COV & (met > 0.45), 1])), float(np.median(met[COV & (met > 0.45)]))),
    RP.DARK: (DARKC, float(np.median(O[COV & (L2 < 0.16) & ~TEXT, 1])), 0.0),
    RP.GRAPHITE: (np.median(B[COV & (L2 > 0.18) & (L2 < 0.26) & ~TEXT], axis=0), float(np.median(O[COV & (L2 > 0.18) & (L2 < 0.26), 1])), 0.35),
    RP.CYAN: (CYANC, 0.3, 0.0),
}
free = ~dilate(COV, 8)
blocks = []
for by in range(8, TS - 40, 32):
    for bx in range(8, TS - 40, 32):
        if free[by:by + 32, bx:bx + 32].all(): blocks.append((bx, by))
assert len(blocks) >= 4, "no free texture space for swatches"
step = max(1, len(blocks) // 4)
SWPOS = {}
for i, tag in enumerate(sorted(SW)):
    bx, by = blocks[i * step]
    col, rough, metal = SW[tag]
    B[by:by + 32, bx:bx + 32] = col
    O[by:by + 32, bx:bx + 32] = (0.95, rough, metal)
    N[by:by + 32, bx:bx + 32] = (0.5, 0.5, 1.0)
    SWPOS[tag] = ((bx + 16) / TS, (by + 16) / TS)
log("swatches", {k: dict(uv=[round(x, 4) for x in SWPOS[k]], color=SW[k][0].round(3).tolist(), rough=round(SW[k][1], 3), metal=round(SW[k][2], 3)) for k in SW})
log("free_blocks", len(blocks))
# 막은 면: 어두운 칸(몸 안쪽 고무색)으로
uvd = me.uv_layers.active.data
cu, cv_ = SWPOS[RP.DARK]
for i in cap_idx:
    p = me.polygons[i]
    for li in p.loop_indices:
        co_ = me.vertices[me.loops[li].vertex_index].co
        uvd[li].uv = (cu + max(-0.006, min(0.006, (co_.x + co_.z) * 0.01 % 0.012 - 0.006)), cv_ + max(-0.006, min(0.006, (co_.y + co_.z) * 0.01 % 0.012 - 0.006)))
os.makedirs(OUT_TEX, exist_ok=True)
texproc.save_png(B, OUT_TEX + "/ghost7_base_color.png", "base", 'sRGB')
texproc.save_png(N, OUT_TEX + "/ghost7_normal.png", "nrm", 'Non-Color')
texproc.save_png(O, OUT_TEX + "/ghost7_orm.png", "orm", 'Non-Color')
for im in bpy.data.images:
    if im.filepath: im.reload()

# ================================================================== 4. 새 부품
MIRROR = Matrix.Translation(R_OFF) @ Matrix.Diagonal((-1, 1, 1, 1))
def part_object(name, bone, build, mirror=False):
    kit = RP.Kit(); build(kit); bm = kit.finish()
    if mirror:
        bmesh.ops.transform(bm, matrix=MIRROR, verts=bm.verts)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    # UV: 면마다 색 칸 중심 + 아주 작은 투영(0이 아닌 넓이)
    uvl = bm.loops.layers.uv.new("map1")
    cen = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
    k = 0.012
    for f in bm.faces:
        cu, cv = SWPOS[f.material_index]
        ax = max(range(3), key=lambda i: abs(f.normal[i])); u_, v_ = [i for i in range(3) if i != ax]
        for l in f.loops:
            d = l.vert.co - cen
            l[uvl].uv = (cu + max(-0.006, min(0.006, d[u_] * k)), cv + max(-0.006, min(0.006, d[v_] * k)))
        f.material_index = 0; f.smooth = True
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    ob = bpy.data.objects.new(name, m); sc.collection.objects.link(ob)
    m.materials.append(mat)
    g = ob.vertex_groups.new(name=bone); g.add(list(range(len(m.vertices))), 1.0, 'REPLACE')
    return ob

PACK_TAPER = 0.80   # 등 팩 위쪽 폭 / 아래쪽 폭
def build_parts(detail):
    WL = Vector(HANDCUT["L"]["center"]); hl = HANDCUT["L"]["half"]
    WR = Vector(HANDCUT["R"]["center"]); WRm = MIRROR.inverted() @ WR       # 오른손 단면 중심을 왼손 좌표로
    WR_half = HANDCUT["R"]["half"]
    bi, bx = INFO["back"]["min"], INFO["back"]["max"]
    wi, wx = INFO["waist"]["min"], INFO["waist"]["max"]
    # 팩: 구멍 가장자리(rim_b)를 모두 덮는 크기. 위가 좁은 사다리꼴(PACK_TAPER), 몸 쪽 면은 덮는 범위의 가장 낮은 등 표면에서 4mm 묻힘
    m = 0.010
    pcz = (rim_b[:, 2].min() + rim_b[:, 2].max()) / 2; ph = (rim_b[:, 2].max() - rim_b[:, 2].min()) + 2 * m
    pcx = (rim_b[:, 0].min() + rim_b[:, 0].max()) / 2
    tpos = np.clip((rim_b[:, 2] - (pcz - ph / 2)) / ph, 0, 1)
    pw = float(np.max(2 * (np.abs(rim_b[:, 0] - pcx) + m) / (1 + (PACK_TAPER - 1) * tpos)))
    py = min(quad(cb, pcx + dx * pw / 2, pcz + dz * ph / 2) for dx in (-1, 0, 1) for dz in (-1, 0, 1)) - 0.004
    pdepth = max(0.045, float(rim_b[:, 1].max()) - py + 0.022)
    # 포드: 엉덩이 구멍 가장자리(rim_w)를 덮는 크기, 바깥 법선은 맞춘 곡면 기울기에서
    wy, wz = (rim_w[:, 1].min() + rim_w[:, 1].max()) / 2, (rim_w[:, 2].min() + rim_w[:, 2].max()) / 2
    e = 1e-3
    fy = (quad(cw, wy + e, wz) - quad(cw, wy - e, wz)) / (2 * e); fz = (quad(cw, wy, wz + e) - quad(cw, wy, wz - e)) / (2 * e)
    wn = Vector((-1, fy, fz)).normalized(); wnh = Vector((wn.x, wn.y, 0)).normalized()
    wcen = Vector((quad(cw, wy, wz), wy, wz)) - wnh * 0.006
    side = wnh.cross(Vector((0, 0, 1))).normalized()
    rel = rim_w - np.array(wcen)
    s_ = rel @ np.array(side); u_ = rel[:, 2]; hn = rel @ np.array(wnh)
    wcen = wcen + side * float((s_.max() + s_.min()) / 2) + Vector((0, 0, float((u_.max() + u_.min()) / 2)))
    ww = float(s_.max() - s_.min()) + 2 * m; wh = float(u_.max() - u_.min()) + 2 * m
    wdepth = max(0.034, float(hn.max()) + 0.02)
    parts = [
        part_object(f"handL_{detail}", "LeftHand", lambda k: RP.hand(k, WL, hl[1], hl[2], detail)),
        part_object(f"handR_{detail}", "RightHand", lambda k: RP.hand(k, WRm, WR_half[1], WR_half[2], detail), mirror=True),
        part_object(f"pack_{detail}", "Spine2", lambda k: RP.back_pack(k, (pcx, pcz), pw, ph, py, pdepth, 0.0, detail, taper=PACK_TAPER)),
        part_object(f"pod_{detail}", "Hips", lambda k: RP.hip_pod(k, wcen, wnh, ww, wh, wdepth, detail)),
    ]
    if detail == 0:
        log("pack_place", dict(center_xz=[round(pcx, 3), round(pcz, 3)], w=round(pw, 3), h=round(ph, 3), y_in=round(py, 3), depth=round(pdepth, 3)))
        log("pod_place", dict(center=[round(x, 3) for x in wcen], normal=[round(x, 2) for x in wnh], w=round(ww, 3), h=round(wh, 3), depth=round(wdepth, 3)))
    return parts

# ================================================================== 5. LOD (몸 줄이기 + 부품 붙이기)
def vgroup_weights(obj, names):
    idx = {obj.vertex_groups[n].index for n in names if n in obj.vertex_groups}
    w = np.zeros(len(obj.data.vertices), np.float32)
    for v in obj.data.vertices:
        for g in v.groups:
            if g.group in idx: w[v.index] += g.weight
    return np.clip(w, 0, 1)
def uv_seam_mask(obj):
    me = obj.data; nl = len(me.loops)
    uv = np.empty(nl * 2); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    lv = np.empty(nl, np.int64); me.loops.foreach_get("vertex_index", lv)
    n = len(me.vertices); mn = np.full((n, 2), np.inf); mx = np.full((n, 2), -np.inf)
    np.minimum.at(mn, lv, uv); np.maximum.at(mx, lv, uv)
    return ((mx - mn).max(axis=1) > 1e-5).astype(float)
def protect_mask(obj, strength, seam):
    hd = vgroup_weights(obj, ["Head", "Neck"])
    return np.clip(np.maximum(hd * strength, uv_seam_mask(obj) * seam), 0, 1)
def decimate_to(obj, target, protect):   # build.py와 같은 방식(보호 그룹 + 이분 탐색)
    g = obj.vertex_groups.get("_dec") or obj.vertex_groups.new(name="_dec")
    for i, w in enumerate(protect): g.add([i], float(1.0 - w), 'REPLACE')
    lo, hi = 0.05, 1.0; best = None
    dg = bpy.context.evaluated_depsgraph_get()
    def add(r):
        m = obj.modifiers.new("dec", 'DECIMATE'); m.ratio = r; m.vertex_group = "_dec"; m.vertex_group_factor = 3.0
        m.use_collapse_triangulate = True
        while obj.modifiers.find("dec") > 0: obj.modifiers.move(obj.modifiers.find("dec"), obj.modifiers.find("dec") - 1)
        return m
    for _ in range(16):
        mid = (lo + hi) / 2; m = add(mid)
        dg.update(); t = sum(len(p.vertices) - 2 for p in obj.evaluated_get(dg).data.polygons)
        obj.modifiers.remove(m)
        if t > target: hi = mid
        else: lo = mid; best = (mid, t)
        if best and target - best[1] < target * 0.005: break
    add(best[0])
    bpy.context.view_layer.objects.active = obj
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.ops.object.modifier_apply(modifier="dec")
    obj.vertex_groups.remove(obj.vertex_groups["_dec"])
    return best[0]
def fix_weights(obj):
    bpy.context.view_layer.objects.active = obj
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.ops.object.vertex_group_clean(group_select_mode='ALL', limit=0.001)
    bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL', limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL', lock_active=False)
    bad = mx = unw = 0
    deform = {obj.vertex_groups[b].index for b in BONES if b in obj.vertex_groups}
    for v in obj.data.vertices:
        gs = [g for g in v.groups if g.group in deform and g.weight > 0]
        mx = max(mx, len(gs)); s_ = sum(g.weight for g in gs)
        if not gs: unw += 1
        elif abs(s_ - 1) > 1e-3: bad += 1
    return dict(max_influences=mx, unnormalized=bad, unweighted=unw)
def finish_shading(obj):
    bpy.context.view_layer.objects.active = obj
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.ops.object.shade_smooth()
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.mesh.set_sharpness_by_angle(angle=math.radians(P["sharp_deg"]), extend=False)
    bpy.ops.mesh.select_all(action='DESELECT')
    bpy.ops.object.mode_set(mode='OBJECT')
def join(body, parts):
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts: p.select_set(True)
    body.select_set(True); bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()

body0 = o
if body0.data.has_custom_normals:
    bpy.context.view_layer.objects.active = body0
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == body0)
    bpy.ops.mesh.customdata_custom_splitnormals_clear()
bodies = {0: body0}
for i in (1, 2):
    c = body0.copy(); c.data = body0.data.copy(); c.name = f"ghost7_LOD{i}"; c.data.name = f"ghost7_LOD{i}"
    sc.collection.objects.link(c)
    bodies[i] = c
PT = {}
for i in (0, 1, 2):
    parts = build_parts(i)
    pt = sum(tris(p) for p in parts)
    PT[i] = {p.name: tris(p) for p in parts}
    target = {0: P["lod0_max"], 1: P["lod1_total"], 2: P["lod2_total"]}[i] - pt
    if tris(bodies[i]) > target:
        prot = protect_mask(bodies[i], (0.9, 0.6, 0.3)[i], (1.0, 0.9, 0.7)[i])
        decimate_to(bodies[i], target, prot)
    log(f"lod{i}_body_tris", tris(bodies[i]))
    join(bodies[i], parts)
    log(f"lod{i}_weights", fix_weights(bodies[i]))
    finish_shading(bodies[i])
    log(f"lod{i}_tris", tris(bodies[i]))
log("parts_tris", PT)
for c in bodies.values():
    c.parent = arm; c.matrix_parent_inverse = Matrix.Identity(4)
    if not any(m.type == 'ARMATURE' for m in c.modifiers):
        md = c.modifiers.new("Armature", 'ARMATURE'); md.object = arm
    for m in c.modifiers:
        if m.type == 'ARMATURE': m.object = arm
    c.data.materials.clear(); c.data.materials.append(mat)

# 휴지 자세 검사
dg = bpy.context.evaluated_depsgraph_get()
ev = o.evaluated_get(dg); mm = ev.to_mesh()
a = np.empty(len(mm.vertices) * 3); mm.vertices.foreach_get("co", a); ev.to_mesh_clear(); a = a.reshape(-1, 3)
log("final_height_m", round(float(a[:, 2].max()), 4)); log("final_min_z_m", round(float(a[:, 2].min()), 5))
log("hand_x_extent_L/R", [round(float(a[:, 0].max()), 3), round(float(a[:, 0].min()), 3)])

bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_work.blend", compress=True)
json.dump(dict(params=P, log=LOG), open(WORK + "/refine_log.json", "w", encoding="utf-8"), indent=1, default=str, ensure_ascii=False)
print("REFINE SAVED")

# ================================================================== 6. 모델 FBX만 내보내기(export.py와 같은 설정, 애니메이션 FBX는 그대로)
if DO_EXPORT:
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
    sc.frame_set(1)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in [arm] + [bodies[i] for i in (0, 1, 2)]: ob.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    print("EXPORTED ghost7_final.fbx")
