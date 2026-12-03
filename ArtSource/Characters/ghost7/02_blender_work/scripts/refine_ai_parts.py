# GHOST-7 "AI 티" 정리 (2026-12-04)
#  1) 녹아 붙은 손 -> 마디가 나뉜 하드서피스 로봇 손(손 뼈에 rigid). 팔뚝은 손목에서 평면으로 잘라 막는다.
#  2) 팔뚝의 가짜 글자(왼팔 위·아래, 오른팔 아래) -> 지우고 가는 발광 선 / 세그먼트 게이지(텍셀의 3D 위치로 그린다)
#  3) 왼쪽 어깨 뒤 녹은 장비 -> 베벨 배터리 팩(Spine2 rigid)
#  4) 오른쪽 엉덩이(캡처 앞 화면의 왼쪽)의 녹은 장치 -> 베벨 허리 포드(Hips rigid)
#  5) 쓰이지 않는 텍셀(지운 부위 포함)에 남은 청록 글자도 지움
# 2차(2026-12-04 오후):
#  6) 등·허리 구멍을 매끈한 막으로 메워(경계 고정, 이웃 평균) 팩·포드를 작게
#  7) 가슴·팔·다리 장갑판의 들쭉날쭉한 어두운 균열선·얼룩 제거, 판 경계를 매끈하게 다시 긋고 일정한 두께의 패널 선(base·normal·ORM)
#  8) 목 칼라 주름 펴기 + 칼라 마디 선 텍스처
#  9) 새 부품·막은 단색 칸 대신 몸통 장갑·슈트 텍스처를 복사한 질감 블록(+모서리 마모 변형)을 UV로 씀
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
    back_box=((0.040, 0.122, 1.34), (0.218, 0.30, 1.80)),      # 등 장비 삭제 상자(면 중심, min/max)
    back_upper=((0.035, -0.02, 1.575), (0.23, 0.30, 1.80)),     # 어깨 위 후드 옆 장비 윗부분(Head 무게 0.7 미만 면만 - 후드는 남김)
    collar_axis=(0.0, -0.02), collar_iters=120,                # 목 칼라 펴기(목 축 x,y / Taubin 반복)
    panel_th=0.285,                                             # 밝은 장갑판 / 어두운 슈트 경계 밝기
    plate_iters=20,                                             # 3차: 장갑판 안쪽 메시 Taubin 반복
    plate_nrm_keep=0.45,                                        # 3차: 장갑판 안쪽 노멀 맵에서 남길 저주파(볼륨) 비율
    pack=dict(w=0.105, h=0.20, depth=0.042, tilt=6.0, dx=0.0, cz=1.50),   # 등 팩(2차: 21x36cm -> 10.5x20cm)
    pod=dict(w=0.080, h=0.098, depth=0.030, yz=(-0.072, 1.12), fwd=-0.12),   # 허리 포드(2차: 8x9.8x3cm, 3차: 자리 고정)
    waist_c=(-0.180, -0.076, 1.122), waist_r=0.085,             # 허리 장치 삭제 구(면 중심) - 3차: 녹은 받침 가장자리까지(7 -> 8.5cm)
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
# 1b. 등 장비, 허리 장치: 영역 안 면 삭제(장비 밑에 원래 몸 표면이 없어 영역째 지운다)
(b0, b1) = P["back_box"]; wc = Vector(P["waist_c"])
SEL = {"back": [], "waist": []}
hi_ = o.vertex_groups["Head"].index
(u0, u1) = P["back_upper"]
for f in bm.faces:
    c = f.calc_center_median()
    if all(b0[k] < c[k] < b1[k] for k in range(3)): SEL["back"].append(f)
    elif all(u0[k] < c[k] < u1[k] for k in range(3)) and np.mean([v[dl].get(hi_, 0.0) for v in f.verts]) < 0.7:
        SEL["back"].append(f)     # 어깨 위 후드 옆: 장비의 후드 쪽 면(후드 자신은 Head 무게라 남김)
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
# 구멍 가장자리에 매달린 조각(경계 모서리 2개 이상인 면)을 정리 -> 구멍마다 깨끗한 고리 하나
nsl = 0
for _ in range(4):
    sl = [f for f in bm.faces if sum(1 for e in f.edges if e.is_boundary) >= 2]
    if not sl: break
    nsl += len(sl)
    bmesh.ops.delete(bm, geom=sl, context='FACES'); bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
log("rim_slivers_removed", nsl)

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

# ================================================================== 2. 구멍 막기
# 손목 절단면(평면)은 부채꼴(손목 베어링이 덮음). 등·허리의 큰 구멍은 고리 8겹으로 채우고 경계를 고정한 채 이웃 평균으로 400번 펴서
# 주변 몸을 잇는 매끈한 막(최소 곡면에 가까움)을 만든다 -> 몸 표면이 생기므로 새 팩·포드는 작게 얹기만 한다.
# 막 꼭짓점의 뼈 무게는 경계 꼭짓점 무게를 거리 제곱 역수로 보간(몸과 같이 자연스럽게 휨).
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
        loops.append((loop, cur is start))
    return loops
cap_faces = []; memb_faces = []; memb_faces_mir = []; MEMB = {}
from mathutils.bvhtree import BVHTree
bm.normal_update()
TREE_M = BVHTree.FromBMesh(bm)     # 막을 만들기 전 몸(거울 쪽 표면 찾기용)
def mirror_target(co, region):
    """막 꼭짓점 co의 좌우 대칭(x -> -x) 자리에 있는 반대편 몸 표면 좌표(등은 y, 허리는 x를 다시 거울로)"""
    if region == "back":
        h = TREE_M.ray_cast(Vector((-co.x, 0.6, co.z)), Vector((0, -1, 0)))
        return h[0].y if (h[0] and h[1].y > 0.3) else None      # 반대편 등을 바깥쪽에서 맞힌 경우만
    h = TREE_M.ray_cast(Vector((0.6, co.y, co.z)), Vector((-1, 0, 0)))
    return -h[0].x if (h[0] and h[1].x > 0.3) else None        # 반대편 엉덩이 옆면을 맞힌 경우만
for lp, closed in boundary_loops(bm):
    if len(lp) < 3: continue
    c = sum((v.co for v in lp), Vector()) / len(lp)
    planar = max(abs(v.co.x - lp[0].co.x) for v in lp) < 1e-5
    lw = [dict(v[dl].items()) for v in lp]; lco = np.array([v.co[:] for v in lp])
    def newv(co):
        nv = bm.verts.new(co)
        d2 = ((lco - np.array(co[:])) ** 2).sum(1) + 1e-8; wi = 1 / d2; wi /= wi.sum()
        acc = {}
        for wj, gw in zip(wi, lw):
            for g, w in gw.items(): acc[g] = acc.get(g, 0) + wj * w
        for g, w in acc.items():
            if w > 1e-4: nv[dl][g] = w
        return nv
    if planar or len(lp) < 10 or not closed:
        cv = newv(c)
        for i in range(len(lp)):
            try: cap_faces.append(bm.faces.new((lp[(i + 1) % len(lp)], lp[i], cv)))
            except ValueError: pass
        continue
    R = 8; prev = lp; inner = []; new_f = []
    for k in range(1, R):
        cur = [bm.verts.new(v.co.lerp(c, k / R)) for v in lp]; inner += cur
        for i in range(len(lp)):
            j = (i + 1) % len(lp)
            try: new_f.append(bm.faces.new((prev[j], prev[i], cur[i], cur[j])))
            except ValueError: pass
        prev = cur
    cv = bm.verts.new(c); inner.append(cv)
    for i in range(len(prev)):
        try: new_f.append(bm.faces.new((prev[(i + 1) % len(prev)], prev[i], cv)))
        except ValueError: pass
    for _ in range(400):
        nc = {v: sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in inner}
        for v, x in nc.items(): v.co = x
    # 무게(펴진 위치 기준으로 보간)
    for v in inner:
        d2 = ((lco - np.array(v.co[:])) ** 2).sum(1) + 1e-8; wi = 1 / d2; wi /= wi.sum()
        acc = {}
        for wj, gw in zip(wi, lw):
            for g, w in gw.items(): acc[g] = acc.get(g, 0) + wj * w
        for g, w in acc.items():
            if w > 1e-4: v[dl][g] = w
    # 지역: 허리 구멍 / 등 구멍(상자 근처) / 그 밖(후드 안감 등) - 그 밖은 펴기만 한다
    if (c - wc).length < P["waist_r"] + 0.05: region = "waist"
    elif c.y > 0.05 and b0[0] - 0.05 < c.x < b1[0] + 0.05 and b0[2] - 0.05 < c.z < 1.80: region = "back"
    else: region = "other"
    moved = []
    if region != "other":
        # 3차: 평평한 막 -> 반대편(좌우 대칭) 몸 표면을 거울로 가져와 볼륨을 살린다.
        # 경계에서의 어긋남(실제 경계 - 거울 표면)을 막 안쪽으로 조화 보간해 더하므로 경계는 그대로 이어진다.
        ax = 1 if region == "back" else 0
        Dm = {}
        for v in lp:
            t = mirror_target(v.co, region)
            Dm[v] = (v.co[ax] - t) if (t is not None and abs(v.co[ax] - t) < 0.04) else 0.0
        D = {v: 0.0 for v in inner}
        for _ in range(300):
            nd = {}
            for v in inner:
                vals = [(Dm[u] if u in Dm else D[u]) for u in (e.other_vert(v) for e in v.link_edges)]
                nd[v] = sum(vals) / len(vals)
            D = nd
        if region == "waist":
            # 허리 구멍 가장자리는 녹은 장치 받침 위(몸보다 튀어나옴)라 그 어긋남을 안쪽으로 옮기면 막이 불룩해진다
            # -> 어긋남은 쓰지 않고 순수 거울 표면을 쓰되, 가장자리에서 0.5~3cm 사이에서 서서히 섞는다
            for v in inner:
                t = mirror_target(v.co, region)
                if t is None or abs(t - v.co[ax]) > 0.08: continue      # 허리: 법선 검사가 있으니 꺼진 막 가운데도 8cm까지 올린다
                dr = float(np.sqrt(((lco - np.array(v.co[:])) ** 2).sum(1).min()))
                tt_ = min(max((dr - 0.005) / 0.025, 0.0), 1.0); wv = tt_ * tt_ * (3 - 2 * tt_)
                moved.append(abs(t - v.co[ax]) * wv); v.co[ax] = v.co[ax] * (1 - wv) + t * wv
        else:
            for v in inner:
                t = mirror_target(v.co, region)
                if t is not None and abs(t + D[v] - v.co[ax]) < 0.04:
                    moved.append(abs(t + D[v] - v.co[ax])); v.co[ax] = t + D[v]
        for _ in range(8):   # 거울 표면의 작은 튐·받아들인 점과 아닌 점 사이 계단 정리
            nc = {v: v.co * 0.5 + sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) * 0.5 for v in inner}
            for v, x in nc.items(): v.co = x
    MEMB[f"{region}_{len(MEMB)}"] = dict(loop=len(lp), faces=len(new_f), center=[round(x, 3) for x in c], mirrored_verts=len(moved), of=len(inner),
                                         mean_lift_mm=round(float(np.mean(moved)) * 1000, 1) if moved else 0, max_lift_mm=round(float(np.max(moved)) * 1000, 1) if moved else 0)
    if region != "other": memb_faces_mir.extend(new_f)
    memb_faces += new_f
log("membranes", MEMB)
bm.normal_update()
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.normal_update()
log("cap_faces", len(cap_faces)); log("boundary_edges_after_cap", sum(1 for e in bm.edges if e.is_boundary))
bm.faces.index_update()
cap_idx = [f.index for f in cap_faces + memb_faces]
CAPSET = set(cap_idx)
MEMB_IDX = [f.index for f in memb_faces_mir]   # 거울 UV를 줄 막(등·허리). 그 밖 막은 슈트 블록
bm.to_mesh(me); bm.free(); me.update()

# 1c. 목 칼라: 후드 안 녹은 주름을 편다(목 축 둘레 원기둥 영역, 가장자리는 서서히 줄임, Taubin이라 부피는 유지)
def ss_(e0, e1, x): t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)
def collar_weight(Pt):
    r = np.hypot(Pt[..., 0] - P["collar_axis"][0], Pt[..., 1] - P["collar_axis"][1])
    z = Pt[..., 2]
    return (1 - ss_(0.09, 0.12, r)) * ss_(1.46, 1.50, z) * (1 - ss_(1.60, 1.635, z)) * (Pt[..., 1] < 0.06)
nv_ = len(me.vertices)
Pv = np.empty(nv_ * 3); me.vertices.foreach_get("co", Pv); Pv = Pv.reshape(-1, 3)
Ev = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", Ev); Ev = Ev.reshape(-1, 2)
degv = np.maximum(np.bincount(Ev.ravel(), minlength=nv_), 1).astype(float)
def lap_(X):
    acc = np.zeros_like(X); np.add.at(acc, Ev[:, 0], X[Ev[:, 1]]); np.add.at(acc, Ev[:, 1], X[Ev[:, 0]]); return acc / degv[:, None] - X
cwv = collar_weight(Pv)
cwv[list({me.loops[l].vertex_index for i in cap_idx for l in me.polygons[i].loop_indices})] = 0
X_ = Pv.copy()
for _ in range(P["collar_iters"]):
    X_ = X_ + 0.5 * cwv[:, None] * lap_(X_)
    X_ = X_ - 0.52 * cwv[:, None] * lap_(X_)
log("collar_smoothed_verts", int((cwv > 0.5).sum()))
log("collar_disp_mm_max", round(float(np.linalg.norm(X_ - Pv, axis=1).max() * 1000), 1))
me.vertices.foreach_set("co", X_.ravel()); me.update()

# 1d. 장갑판 안쪽 메시 펴기(3차): 밝은 판 면(UV 중심 텍셀이 판 색)에만 둘러싸인 꼭짓점을 Taubin으로 살짝 편다.
# 판 경계(슈트와 맞닿은 꼭짓점)·45도 넘는 각진 모서리·구멍 막은 면은 고정, 법선 방향 이동 3mm 제한 -> 판 형태·근육 볼륨은 유지.
im_ = bpy.data.images.load(IN_TEX + "/ghost7_base_color.png"); im_.colorspace_settings.name = 'Non-Color'
Bimg = texproc.arr(im_)[..., :3].copy(); bpy.data.images.remove(im_)
nlp = len(me.loops)
uvs_ = np.empty(nlp * 2); me.uv_layers.active.data.foreach_get("uv", uvs_); uvs_ = uvs_.reshape(-1, 2)
ls_ = np.empty(len(me.polygons), np.int64); me.polygons.foreach_get("loop_start", ls_)
lt_ = np.empty(len(me.polygons), np.int64); me.polygons.foreach_get("loop_total", lt_)
uc = np.add.reduceat(uvs_, ls_, axis=0) / lt_[:, None]
px_ = np.clip((uc % 1.0) * TS, 0, TS - 1).astype(int)
plate_f = Bimg[px_[:, 1], px_[:, 0]].mean(-1) > P["panel_th"]
plate_f[list(CAPSET)] = False
gi_ = {g.index: g.name for g in o.vertex_groups}
skip_b = {"Head", "Neck", "LeftFoot", "LeftToeBase", "RightFoot", "RightToeBase", "LeftHand", "RightHand"}
bmp = bmesh.new(); bmp.from_mesh(me); bmp.verts.ensure_lookup_table(); bmp.faces.ensure_lookup_table()
dlp = bmp.verts.layers.deform.active
inner_p = np.zeros(len(bmp.verts), bool)
for v in bmp.verts:
    if v.is_boundary or not v.link_faces: continue
    if not all(plate_f[f.index] for f in v.link_faces): continue
    if any(e.calc_face_angle(0) > math.radians(45) for e in v.link_edges if len(e.link_faces) == 2): continue
    w_ = v[dlp]
    if w_ and gi_[max(w_.items(), key=lambda t: t[1])[0]] in skip_b: continue
    inner_p[v.index] = True
VN_ = np.array([v.normal[:] for v in bmp.verts]); bmp.free()
P0_ = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", P0_); P0_ = P0_.reshape(-1, 3)
X_ = P0_.copy(); wpl = inner_p.astype(float)
for _ in range(P["plate_iters"]):
    X_ = X_ + 0.5 * wpl[:, None] * lap_(X_)
    X_ = X_ - 0.53 * wpl[:, None] * lap_(X_)
dn_ = np.clip(np.einsum('ij,ij->i', X_ - P0_, VN_), -0.003, 0.003)
me.vertices.foreach_set("co", (P0_ + VN_ * dn_[:, None]).ravel()); me.update()
log("plate_mesh_smoothed", dict(verts=int(inner_p.sum()), plate_faces=int(plate_f.sum()), disp_mm_mean=round(float(np.abs(dn_[inner_p]).mean() * 1000), 2),
                                disp_mm_max=round(float(np.abs(dn_).max() * 1000), 2)))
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

# ------------------------------------------------------------------ 3b. 장갑판 선 정리(2차)
# UV 공간 필터지만 이웃 텍셀은 "덮인 텍셀 + 3D 위치가 가까움"일 때만 쓴다 -> 아틀라스에서 붙어 있는 다른 섬과 섞이지 않는다.
def shifted(a, dy, dx, fill):
    """out[y, x] = a[y+dy, x+dx] (밖은 fill)"""
    out = np.empty_like(a); out[...] = fill
    H, W_ = a.shape[0], a.shape[1]
    out[max(0, -dy):H - max(0, dy), max(0, -dx):W_ - max(0, dx)] = a[max(0, dy):H - max(0, -dy), max(0, dx):W_ - max(0, -dx)]
    return out
def offsets(r): return [(dy, dx) for dy in range(-r, r + 1) for dx in range(-r, r + 1) if (dy or dx)]
def near(dy, dx, tol):
    return shifted(COV, dy, dx, False) & (((POS - shifted(POS, dy, dx, 0.0)) ** 2).sum(-1) < tol * tol)
NEAR3 = {o_: near(*o_, 0.014) for o_ in offsets(4)}   # 반경 4px(약 4mm) 닫힘/열림
def morph(a, op):
    out = a.copy()
    for o_, v in NEAR3.items():
        out = np.where(v, op(out, shifted(a, *o_, 0.0)), out)
    return out
BODYB = [BONES.index(n) for n in ("Root", "Hips", "Spine", "Spine1", "Spine2", "LeftShoulder", "LeftArm", "LeftForeArm", "RightShoulder", "RightArm",
                                  "RightForeArm", "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg")]
CW_T = collar_weight(POS) * COV
RG = COV & np.isin(BON, BODYB) & ~dilate(ERASED | (GLOW > 0.05) | TEXT2, 3) & (CW_T < 0.2)
Lb = B.mean(-1)
Lc = morph(morph(Lb, np.maximum), np.minimum)       # 닫힘: 밝은 판 안의 가는 어두운 균열 메움
Lo = morph(morph(Lb, np.minimum), np.maximum)       # 열림: 어두운 슈트 위 밝은 얼룩 지움
crack = RG & (Lc - Lb > 0.045) & (Lc > 0.27)
speck = RG & (Lb - Lo > 0.05) & (Lo < 0.22)
Mc = morph(morph(O[..., 2], np.maximum), np.minimum); Rc = morph(morph(O[..., 1], np.minimum), np.maximum)
B[crack] += (Lc - Lb)[crack][:, None]; O[crack, 2] = Mc[crack]; O[crack, 1] = Rc[crack]
B[speck] += (Lo - Lb)[speck][:, None]
suit_ro = (float(np.median(O[RG & (Lb < 0.2), 1])), float(np.median(O[RG & (Lb < 0.2), 2])))
O[speck, 1], O[speck, 2] = suit_ro
fix = crack | speck
N[fix] = N[fix] * 0.3 + np.array([0.5, 0.5, 1.0]) * 0.7
log("panel_cracks_specks_fixed", dict(crack=int(crack.sum()), speck=int(speck.sum()), region=int(RG.sum())))
# 판 경계: 밝은 판 마스크를 3D 인접 가우시안(σ=2px)으로 흐려 0.5에서 다시 자름 -> 계단·톱니가 없어진 매끈한 경계.
# 경계 띠 안은 양쪽(판/슈트)의 주변 평균색으로 다시 칠하고(ORM 같이), 경계를 따라 일정한 두께(~2px)의 어두운 패널 선 + 노멀 홈.
Lb = B.mean(-1)
m0 = (Lb > P["panel_th"]).astype(np.float32)
X5 = np.concatenate([B, O[..., 1:3]], -1).astype(np.float32)
ws = COV.astype(np.float32); msum = m0 * ws
pl = X5 * (m0 * ws)[..., None]; pw = m0 * ws; su = X5 * ((1 - m0) * ws)[..., None]; sw = (1 - m0) * ws
for o_ in offsets(5):
    g = math.exp(-(o_[0] ** 2 + o_[1] ** 2) / (2 * 2.0 ** 2))
    v = near(*o_, 0.018).astype(np.float32) * g
    ms_ = shifted(m0, *o_, 0.0); Xs = shifted(X5, *o_, 0.0)
    ws += v; msum += v * ms_
    pl += Xs * (v * ms_)[..., None]; pw += v * ms_
    su += Xs * (v * (1 - ms_))[..., None]; sw += v * (1 - ms_)
mb = msum / np.maximum(ws, 1e-6)
band = RG & (mb > 0.02) & (mb < 0.98)
alpha = sstep(0.4, 0.6, mb)
plateF = np.where((pw > 1e-3)[..., None], pl / np.maximum(pw, 1e-6)[..., None], X5)
suitF = np.where((sw > 1e-3)[..., None], su / np.maximum(sw, 1e-6)[..., None], X5)
Xn = alpha[..., None] * plateF + (1 - alpha[..., None]) * suitF
X5 = np.where(band[..., None], Xn, X5)
B = X5[..., :3].copy(); O[..., 1] = X5[..., 3]; O[..., 2] = X5[..., 4]
def grad(a):
    vx = near(0, 1, 0.006) & near(0, -1, 0.006); vy = near(1, 0, 0.006) & near(-1, 0, 0.006)
    gx = np.where(vx, (shifted(a, 0, 1, 0.0) - shifted(a, 0, -1, 0.0)) / 2, 0); gy = np.where(vy, (shifted(a, 1, 0, 0.0) - shifted(a, -1, 0, 0.0)) / 2, 0)
    return gx, gy, vx & vy
gx, gy, gv = grad(mb)
gm = np.hypot(gx, gy)
dpx = (mb - 0.5) / np.maximum(gm, 0.05)
GROOVE = np.where(band & gv & (gm > 0.06), 1 - sstep(0.55, 1.35, np.abs(dpx)), 0).astype(np.float32)
log("panel_boundary", dict(band_texels=int(band.sum()), line_texels=int((GROOVE > 0.5).sum())))
# 3차: 장갑판 안쪽 노멀 맵의 녹은 주름(대각선 줄) 제거 - 3D 인접 가우시안 3번(약 σ 4px) 저주파만 남기고 그것도 plate_nrm_keep 비율로 줄인다.
# (무늬 없는 형상에는 주름이 거의 없고 노멀 맵을 빼면 사라짐을 확인함 -> 주름 대부분이 노멀 맵)
Nt = (N * 2 - 1).astype(np.float32)
low = Nt.copy()
gk = {o_: math.exp(-(o_[0] ** 2 + o_[1] ** 2) / (2 * 2.5 ** 2)) for o_ in NEAR3}
for _ in range(3):
    acc = low * COV[..., None]; wsum = COV.astype(np.float32).copy()
    for o_, v in NEAR3.items():
        w_ = v.astype(np.float32) * gk[o_]
        acc += shifted(low, *o_, 0.0) * w_[..., None]; wsum += w_
    low = acc / np.maximum(wsum, 1e-6)[..., None]
flatv = np.array([0, 0, 1.0], np.float32)
Nnew = flatv + P["plate_nrm_keep"] * (low - flatv)
Nnew /= np.linalg.norm(Nnew, axis=-1, keepdims=True)
pa = (sstep(0.5, 0.7, mb) * RG)[..., None]
Nt = Nt * (1 - pa) + Nnew * pa
Nt /= np.maximum(np.linalg.norm(Nt, axis=-1, keepdims=True), 1e-6)
N = Nt * 0.5 + 0.5
log("plate_normal_creases_removed_texels", int((pa[..., 0] > 0.5).sum()))

# ------------------------------------------------------------------ 3c. 목 칼라 텍스처(2차): 녹은 주름 무늬를 슈트 색으로 덮고 칼라 마디 선 4줄
cwt = sstep(0.3, 0.7, CW_T)
cref = COV & (CW_T > 0.3) & (Lb < 0.25)
collarC = np.median(B[cref], axis=0) if cref.sum() > 50 else DARKC
B = B * (1 - cwt[..., None]) + collarC * cwt[..., None]
N = N * (1 - cwt[..., None]) + np.array([0.5, 0.5, 1.0]) * cwt[..., None]
O[..., 1] = O[..., 1] * (1 - cwt) + suit_ro[0] * cwt; O[..., 2] = O[..., 2] * (1 - cwt)
RING = cwt * (1 - sstep(0.07, 0.085, np.hypot(X_ - P["collar_axis"][0], Y_ - P["collar_axis"][1])))   # 마디 선은 목 둘레(반지름 8.5cm 안)만
for zr in (1.515, 1.545, 1.575):
    GROOVE = np.maximum(GROOVE, (1 - sstep(0.0007, 0.0015, np.abs(Z_ - zr))) * RING)
log("collar_texels", int((cwt > 0.5).sum()))
# 홈(패널 선 + 칼라 마디): 어둡게, 거칠게, 노멀에 홈
B = B * (1 - 0.5 * GROOVE[..., None])
O[..., 1] = O[..., 1] * (1 - GROOVE) + 0.75 * GROOVE; O[..., 2] = O[..., 2] * (1 - GROOVE)
hx, hy, hv = grad(-GROOVE)
nt = N * 2 - 1
nt[..., 0] -= 0.6 * hx; nt[..., 1] -= 0.6 * hy
nt[..., 2] = np.maximum(nt[..., 2], 0.05); nt /= np.linalg.norm(nt, axis=-1, keepdims=True)
N = nt * 0.5 + 0.5

# ------------------------------------------------------------------ 3d. 새 부품·막용 질감 블록(2차)
# 몸통의 깨끗한 밝은 장갑판 / 어두운 슈트 창(64px, 한 섬 안, 선 없는 곳)을 찾아 빈 곳에 복사하고, 흑연색·모서리 마모(밝고 덜 거칠고 더 금속) 변형을 만든다.
BW = 64
Lb = B.mean(-1); met = O[..., 2]
jump = np.zeros((TS, TS), bool)
jump[:, :-1] |= ((POS[:, 1:] - POS[:, :-1]) ** 2).sum(-1) > 0.006 ** 2
jump[:-1, :] |= ((POS[1:, :] - POS[:-1, :]) ** 2).sum(-1) > 0.006 ** 2
gxL, gyL, _ = grad(Lb); gL = np.hypot(gxL, gyL)
def integ(a): return np.pad(a.astype(np.float64), ((1, 0), (1, 0))).cumsum(0).cumsum(1)
def boxsum(I, x, y, w): return I[y + w, x + w] - I[y, x + w] - I[y + w, x] + I[y, x]
def find_window(cls):
    bad = integ(~cls | jump | ~COV | dilate(ERASED | (GLOW > 0.05) | TEXT2 | (GROOVE > 0.05), 2) | (cwt > 0.05))
    eg = integ(gL)
    best = None
    for y in range(0, TS - BW, 8):
        for x in range(0, TS - BW, 8):
            if boxsum(bad, x, y, BW) == 0:
                s = boxsum(eg, x, y, BW)
                if best is None or s < best[0]: best = (s, x, y)
    return best
winA = find_window((Lb > 0.33) & (met > 0.45))
winD = find_window((Lb > 0.08) & (Lb < 0.17))
assert winA and winD, "no clean armor / suit window"
log("texture_windows", dict(armor=winA[1:], suit=winD[1:]))
used = dilate(COV, 8)
fb = integ(used)
BLK = {}
order = [RP.ARMOR, RP.DARK, RP.GRAPHITE, RP.CYAN, RP.ARMOR + RP.WEAR, RP.DARK + RP.WEAR, RP.GRAPHITE + RP.WEAR]
taken = np.zeros((TS, TS), bool)
for y in range(8, TS - BW - 8, 16):
    for x in range(8, TS - BW - 8, 16):
        if len(BLK) == len(order): break
        if boxsum(fb, x, y, BW) == 0 and not taken[y:y + BW, x:x + BW].any():
            BLK[order[len(BLK)]] = (x, y); taken[y - 4:y + BW + 4, x - 4:x + BW + 4] = True
assert len(BLK) == len(order), "not enough free texture space for part blocks"
def crop(arr, win): return arr[win[2]:win[2] + BW, win[1]:win[1] + BW].copy()
dmed = np.median(crop(B, winD).reshape(-1, 3), axis=0)
gcol = np.median(B[RG & (Lb > 0.18) & (Lb < 0.26)], axis=0)
SRC = {
    RP.ARMOR: (crop(B, winA), crop(O, winA)),
    RP.DARK: (crop(B, winD), crop(O, winD)),
    RP.GRAPHITE: (np.clip(crop(B, winD) * (gcol / np.maximum(dmed, 1e-3)), 0, 1), crop(O, winD)),
}
SRC[RP.GRAPHITE][1][..., 2] = 0.35
for t_ in (RP.ARMOR, RP.DARK, RP.GRAPHITE):
    b_, o_ = SRC[t_]
    SRC[t_ + RP.WEAR] = (np.clip(b_ * 1.30 + 0.03, 0, 1), np.dstack([o_[..., 0], np.clip(o_[..., 1] - 0.14, 0.2, 1), np.clip(o_[..., 2] + 0.22, 0, 0.95)]))
SRC[RP.CYAN] = (np.ones((BW, BW, 3)) * CYANC, np.dstack([np.full((BW, BW), 0.95), np.full((BW, BW), 0.3), np.zeros((BW, BW))]))
for t_, (x, y) in BLK.items():
    b_, o_ = SRC[t_]
    B[y:y + BW, x:x + BW] = b_; O[y:y + BW, x:x + BW] = o_; O[y:y + BW, x:x + BW, 0] = 0.95
    N[y:y + BW, x:x + BW] = (0.5, 0.5, 1.0)
log("part_blocks", {int(k): v for k, v in BLK.items()})
# 텍스처 밀도(픽셀/m): 몸통이 덮는 텍셀 수 / 몸통 겉넓이
body_area = sum(p.area for p in me.polygons if p.index not in CAPSET)
DENS = math.sqrt(COV.sum() / body_area)
log("texel_density_px_per_m", round(DENS, 1))
def face_uv(points, tag, seed):
    """면 하나의 꼭짓점들 -> 블록 안 UV. 법선 주축 평면에 투영, 몸통과 같은 밀도(블록에 안 들어가면 줄임), 면마다 위치를 조금씩 흩뜨림"""
    pts = np.array(points); nrm = np.cross(pts[1] - pts[0], pts[-1] - pts[0])
    ax = int(np.argmax(np.abs(nrm))); u_, v_ = [i for i in range(3) if i != ax]
    q = pts[:, [u_, v_]]; c = q.mean(0); ext = (q.max(0) - q.min(0)).max()
    s = min(DENS, (BW - 12) / max(ext, 1e-5))
    room = max(0.0, (BW - 12 - ext * s) / 2)
    rng = np.random.default_rng(seed)
    jx, jy = rng.uniform(-room, room, 2) if room > 0 else (0, 0)
    x, y = BLK[tag]
    return [((x + BW / 2 + jx + (p[0] - c[0]) * s) / TS, (y + BW / 2 + jy + (p[1] - c[1]) * s) / TS) for p in q]
# 손목 마개: 어두운 슈트 블록. 등·허리 막(3차): 반대편(x 거울) 몸의 UV를 그대로 가져와 대칭 무늬가 이어지게 한다.
# 막 면마다 중심의 거울 점에서 가장 가까운 몸 면을 찾고, 그 면의 3D->UV 아핀 사상으로 거울 꼭짓점들의 UV를 구한다(UV 섬 경계에서도 면 하나는 한 섬 안).
uvd = me.uv_layers.active.data
MSET = set(MEMB_IDX)
for i in cap_idx:
    if i in MSET: continue
    p = me.polygons[i]
    pts = [me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]
    for li, uv_ in zip(p.loop_indices, face_uv(pts, RP.DARK, i)): uvd[li].uv = uv_
src_polys = [p for p in me.polygons if p.index not in CAPSET]
TREE_U = BVHTree.FromPolygons([v.co[:] for v in me.vertices], [list(p.vertices) for p in src_polys])
def poly_affine(p):
    Pk = np.array([me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]); Uk = np.array([uvd[li].uv[:] for li in p.loop_indices])
    n = np.array(p.normal); e1 = Pk[1] - Pk[0]; e1 /= np.linalg.norm(e1) + 1e-12; e2 = np.cross(n, e1)
    A = np.stack([(Pk - Pk[0]) @ e1, (Pk - Pk[0]) @ e2, np.ones(len(Pk))], 1)
    M, *_ = np.linalg.lstsq(A, Uk, rcond=None)
    return Pk[0], e1, e2, M
nmir = 0
for i in MEMB_IDX:
    p = me.polygons[i]
    pts = np.array([me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]); pts[:, 0] *= -1
    loc, nrm_, idx, dist = TREE_U.find_nearest(Vector(pts.mean(0)))
    if idx is None or dist > 0.05:
        for li, uv_ in zip(p.loop_indices, face_uv(pts.tolist(), RP.DARK, i)): uvd[li].uv = uv_
        continue
    p0, e1, e2, M = poly_affine(src_polys[idx])
    for li, q in zip(p.loop_indices, pts):
        a = np.array([(q - p0) @ e1, (q - p0) @ e2, 1.0]); uvd[li].uv = tuple(a @ M)
    nmir += 1
log("membrane_faces_mirrored_uv", dict(mirrored=nmir, of=len(MEMB_IDX)))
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
    # UV: 면마다 재질 블록(몸통 장갑·슈트 질감, 깎인 모서리는 마모 블록) 안으로 몸통과 같은 밀도로 투영
    uvl = bm.loops.layers.uv.new("map1")
    bm.faces.index_update()
    for f in bm.faces:
        uvs = face_uv([l.vert.co[:] for l in f.loops], f.material_index, hash((name, f.index)) & 0xffffffff)
        for l, uv_ in zip(f.loops, uvs): l[uvl].uv = uv_
        f.material_index = 0; f.smooth = True
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    ob = bpy.data.objects.new(name, m); sc.collection.objects.link(ob)
    m.materials.append(mat)
    g = ob.vertex_groups.new(name=bone); g.add(list(range(len(m.vertices))), 1.0, 'REPLACE')
    # 렌더 확인용 표시(부품 숨기기). 일반 정수 속성이라 FBX에는 안 나간다.
    at = m.attributes.new("ghost7_part", 'INT', 'POINT'); at.data.foreach_set("value", [1] * len(m.vertices))
    return ob

PACK_TAPER = 0.80   # 등 팩 위쪽 폭 / 아래쪽 폭
def build_parts(detail):
    WL = Vector(HANDCUT["L"]["center"]); hl = HANDCUT["L"]["half"]
    WR = Vector(HANDCUT["R"]["center"]); WRm = MIRROR.inverted() @ WR       # 오른손 단면 중심을 왼손 좌표로
    WR_half = HANDCUT["R"]["half"]
    if not PLACE: place_parts()
    pcx, pcz, pw, ph, py, pdepth, plean = (PLACE["pack"][k] for k in ("cx", "cz", "w", "h", "y_in", "depth", "lean"))
    wcen, wnh, ww, wh, wdepth = (PLACE["pod"][k] for k in ("base", "n", "w", "h", "depth"))
    parts = [
        part_object(f"handL_{detail}", "LeftHand", lambda k: RP.hand(k, WL, hl[1], hl[2], detail)),
        part_object(f"handR_{detail}", "RightHand", lambda k: RP.hand(k, WRm, WR_half[1], WR_half[2], detail), mirror=True),
        part_object(f"pack_{detail}", "Spine2", lambda k: RP.back_pack(k, (pcx, pcz), pw, ph, py, pdepth, P["pack"]["tilt"], detail,
                                                                          taper=PACK_TAPER, lean=plean)),
        part_object(f"pod_{detail}", "Hips", lambda k: RP.hip_pod(k, wcen, wnh, ww, wh, wdepth, detail)),
    ]
    return parts

# 팩·포드 자리(2차): 구멍을 메운 막 위에 작게. 실제 몸 표면(막 포함)을 광선으로 재서 붙인다(LOD0 몸, 부품 붙이기 전 1회).
PLACE = {}
def place_parts():
    from mathutils.bvhtree import BVHTree
    bmb = bmesh.new(); bmb.from_mesh(o.data); tree = BVHTree.FromBMesh(bmb); bmb.free()
    pk = P["pack"]; bi, bx = INFO["back"]["min"], INFO["back"]["max"]
    cx = (bi[0] + bx[0]) / 2 + pk["dx"]; cz = pk["cz"]
    def back_y(x, z):
        h = tree.ray_cast(Vector((x, 0.6, z)), Vector((0, -1, 0)))
        return h[0].y if (h[0] and h[1].y > 0.3) else None      # 반대편 등을 바깥쪽에서 맞힌 경우만
    ys = {(dx, dz): back_y(cx + dx * pk["w"] * 0.4, cz + dz * pk["h"] * 0.4) for dx in (-1, 0, 1) for dz in (-1, 0, 1)}
    yv = np.array([v for v in ys.values() if v is not None])
    tl = [ys[(d, 1)] for d in (-1, 0, 1) if ys[(d, 1)] is not None]; bl = [ys[(d, -1)] for d in (-1, 0, 1) if ys[(d, -1)] is not None]
    lean = float(np.clip(math.degrees(math.atan2(np.mean(tl) - np.mean(bl), pk["h"] * 0.8)), -12, 12)) if (tl and bl) else 0.0   # 등 기울기를 따라(±12도, 위·아래 표면을 못 찾으면 0)
    yc = ys[(0, 0)]
    PLACE["pack"] = dict(cx=cx, cz=cz, w=pk["w"], h=pk["h"], y_in=yc - 0.006, depth=pk["depth"], lean=lean)
    log("pack_place", dict(center_xz=[round(cx, 3), round(cz, 3)], w=pk["w"], h=pk["h"], y_in=round(yc - 0.006, 3), lean_deg=round(lean, 1),
                           surface_y_range_mm=round(float(yv.max() - yv.min()) * 1000, 1)))
    # 포드(3차): 정해 둔 자리(y, z)에서 몸 오른쪽 바깥(-X)에서 쏜 광선이 처음 맞는 엉덩이 표면(거울로 살린 막)에 붙인다
    pd = P["pod"]; wy, wz = pd["yz"]
    wnh = Vector((-1, pd["fwd"], 0)).normalized()
    hit = tree.ray_cast(Vector((-0.6, wy, wz)), Vector((1, 0, 0)))
    base = (hit[0] if hit[0] else Vector((-0.17, wy, wz))) - wnh * 0.004
    pd = P["pod"]
    PLACE["pod"] = dict(base=base, n=wnh, w=pd["w"], h=pd["h"], depth=pd["depth"])
    log("pod_place", dict(base=[round(x, 3) for x in base], normal=[round(x, 2) for x in wnh], **pd))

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
