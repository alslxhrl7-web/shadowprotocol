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
    plate_iters=40,                                             # 3차: 장갑판 안쪽 메시 Taubin 반복
    plate_nrm_keep=0.45,                                        # 3차: 장갑판 안쪽 노멀 맵에서 남길 저주파(볼륨) 비율
    drip_box=((-0.075, 0.02, 1.24), (0.075, 0.30, 1.47)),      # 4차: 등 가운데 흘러내린 자국(큰 닫힘) 상자
    panel_voxel=0.006, panel_sigma=2.5,                         # 4차: 판/슈트 3D 판정 복셀(m)·가우시안(복셀) - 5차 1.5 -> 2.0
    fix_spots=[("thigh_R_notch", (-0.13, -0.075, 1.02), 0.06, 60), ("hood_shoulder_L", (0.07, 0.04, 1.60), 0.07, 60),
               ("collar_L", (0.06, -0.04, 1.56), 0.05, 40), ("upper_back_L", (0.13, 0.10, 1.58), 0.09, 80),
               ("hip_R_rim", (-0.15, -0.075, 1.10), 0.08, 60), ("collar_L_crumple", (0.11, -0.03, 1.60), 0.05, 60, 0.95), ("waist_R_spike", (-0.117, -0.095, 1.175), 0.04, 40),
               ("chest_L_top", (0.10, -0.10, 1.47), 0.06, 40),   # 6차: 왼쪽 가슴판 윗가장자리 가는 주름
               ("belt_front_R", (-0.11, -0.10, 1.09), 0.075, 100), ("belt_front_L", (0.11, -0.10, 1.09), 0.075, 100),
               ("belt_fold_R", (-0.10, -0.10, 1.105), 0.05, 40, 0.7, "lap"), ("belt_fold_L", (0.10, -0.10, 1.105), 0.05, 40, 0.7, "lap"),
               ("back_fold", (-0.029, 0.155, 1.504), 0.035, 30, 0.7, "lap"), ("back_fold_m", (0.029, 0.155, 1.504), 0.035, 30, 0.7, "lap"),
               ("back_dent_lap", (-0.033, 0.136, 1.356), 0.035, 30, 0.7, "lap"), ("hip_side_R", (-0.183, -0.05, 0.997), 0.03, 30, 0.7, "lap"),
               ("groin_L", (0.111, -0.078, 1.068), 0.055, 50, 0.7, "lap"), ("groin_R", (-0.111, -0.078, 1.068), 0.055, 50, 0.7, "lap"),
               ("thigh_fL", (0.148, -0.098, 0.932), 0.05, 40, 0.7, "lap"), ("thigh_fR", (-0.148, -0.098, 0.932), 0.05, 40, 0.7, "lap"),
               ("thigh_fR2", (-0.146, -0.121, 0.842), 0.025, 30, 0.7, "lap"), ("pelvis_L", (0.074, -0.095, 1.086), 0.03, 30, 0.7, "lap"),
               ("calf_L2", (0.156, 0.099, 0.515), 0.03, 30, 0.7, "lap"), ("thigh_bR", (-0.132, 0.051, 0.789), 0.03, 30, 0.7, "lap"),
               ("thigh_R_diag", (-0.089, -0.107, 0.895), 0.035, 40, 0.7, "lap"),   # 7차: 오른쪽 허벅지 앞 사선 줄   # 6차: 옛 벨트 접힌 형상
               ("calf_R", (-0.162, 0.106, 0.516), 0.04, 40), ("calf_L", (0.162, 0.10, 0.515), 0.04, 40),   # 6차: 종아리 뒤 움푹한 점
               ("back_dent", (-0.035, 0.141, 1.369), 0.03, 30), ("back_dent2", (-0.122, 0.129, 1.471), 0.03, 30),
               ("shin_R", (-0.168, -0.05, 0.455), 0.03, 30), ("thigh_L_side", (0.162, -0.094, 0.953), 0.03, 30)],   # 5차: 형상 흠 펴기(이름, 중심, 반지름, 반복[, 후드 보호 Head 기준])
    suit_nrm_keep=0.55,   # 6차: 0.8 -> 0.55(옛 노멀의 큰 삼각 무늬 제거)
                                             # 5차: 슈트 노멀 저주파 유지 비율
    voxel_morph=3,                                              # 5차: 3D 열림·닫힘 반경(복셀) - 6차에는 아래 morph_open/close를 씀
    island_min_vox=40,                                          # 5차: 이보다 작은 판/슈트 섬(6mm 복셀 수)은 반대 재질로
    # 6차: 판 경계를 원본에서 이어받지 않고 새로 정함 - 좌우 대칭 평균, 큰 닫힘·열림, 가우시안 윤곽, 큰 섬 문턱
    plate_sym=True, morph_open=4, morph_close=5, contour_sigma=2.0, island_min_vox6=90,
    # 6차: 허리 띠 두 개를 3D 기하 띠로(몸 축 둘레 각도 a: 0 앞, ±180 뒤). 일정 폭(반폭 hw), 끝은 둥근 모서리(호 길이 반경 R 기준)
    waist_bands=dict(zlo=1.085, zhi=1.178, sector=58.0, R=0.13, hw=0.0125,
                     front=dict(zc=1.118, end=36.0), back=dict(zc=1.148, end=38.0)),
    ao_sigma=1.5,                                               # 6차: 칠한 범위의 구운 AO를 3D로 흐림(1cm 복셀 σ) - AO의 작은 어두운 점 제거
    micro=dict(cells=(0.0035, 0.0012), amp_suit=0.022, amp_plate=0.010, amp_rough=0.05, nrm=0.14),   # 6차: 3D 미세 결(값 노이즈 2옥타브) 밝기·거칠기·노멀
    graphite_th=0.185, repaint_voxel=0.010, repaint_sigma=5.0, repaint_noise=0.010, repaint_med=0.6,   # 5차: 다시 칠하기(흑연 경계 밝기, 복셀 1cm, σ 3cm, 노이즈)
    memb_dark_z=1.57,                                           # 4차: 이 높이 위 등 막(후드·어깨 만나는 곳)은 거울 무늬 대신 슈트 블록
    pack=dict(w=0.080, h=0.18, depth=0.040, tilt=6.0, cx=0.058, cz=1.45, embed=0.002),   # 등 팩(5차: 모든 프레임 겹침 0인 자리)
    memb_dens=600,                                              # 5차: 막 UV 섬 텍셀 밀도(px/m)
    pod=dict(w=0.072, h=0.088, depth=0.028, phi=100.0, z=1.24, embed=0.004),   # 허리 포드(5차: 허리 뒤, 피부 따라감, 겹침 0)
    waist_c=(-0.180, -0.076, 1.122), waist_r=0.085,             # 허리 장치 삭제 구(면 중심) - 3차: 녹은 받침 가장자리까지(7 -> 8.5cm)
    # 몸 삼각형 목표는 고정한다(7차 값). 부품 삼각형 수에 묶으면 손을 고칠 때마다 데시메이트 결과가 달라져 판 경계가 깨진다(8차).
    lod_body=(14972, 6873, 3155), lod0_budget=20000,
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
cap_faces = []; memb_faces = []; memb_faces_mir = []; MEMB = {}; MEMB_GROUPS = []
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
    MEMB_GROUPS.append((region, new_f))
    memb_faces += new_f
log("membranes", MEMB)
bm.normal_update()
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.normal_update()
log("cap_faces", len(cap_faces)); log("boundary_edges_after_cap", sum(1 for e in bm.edges if e.is_boundary))
bm.faces.index_update()
cap_idx = [f.index for f in cap_faces + memb_faces]
CAPSET = set(cap_idx)
MEMB_IDX = [f.index for f in memb_faces_mir]   # 거울 쪽(등·허리) 막
MEMB_GROUPS_IDX = [(r_, [f.index for f in fs_]) for r_, fs_ in MEMB_GROUPS]
MEMB_ALL = set(i for _, fs_ in MEMB_GROUPS_IDX for i in fs_)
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
dn_ = np.clip(np.einsum("ij,ij->i", X_ - P0_, VN_), -0.004, 0.004)
me.vertices.foreach_set("co", (P0_ + VN_ * dn_[:, None]).ravel()); me.update()
log("plate_mesh_smoothed", dict(verts=int(inner_p.sum()), plate_faces=int(plate_f.sum()), disp_mm_mean=round(float(np.abs(dn_[inner_p]).mean() * 1000), 2),
                                disp_mm_max=round(float(np.abs(dn_).max() * 1000), 2)))
# 1e. 5차: 형상 흠 펴기 - 구 영역(가장자리로 갈수록 약하게) Taubin. 후드 껍데기(Head 무게 0.7 넘는 꼭짓점)는 보호.
#   오른쪽 허벅지 위 V자 홈(옛 장치 받침이 남긴 노치), 후드 안감·왼쪽 어깨 만나는 곳, 왼쪽 칼라의 작은 구멍 같은 주름
P1_ = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", P1_); P1_ = P1_.reshape(-1, 3)
hix = o.vertex_groups["Head"].index
headw = np.array([sum(g.weight for g in v.groups if g.group == hix) for v in me.vertices])
X_ = P1_.copy(); FIXLOG = {}
for spot_ in P["fix_spots"]:
    name_, cen_, r_, it_ = spot_[:4]; hp_ = spot_[4] if len(spot_) > 4 else 0.7; mode_ = spot_[5] if len(spot_) > 5 else "taubin"   # 6차: "lap" = 접힘을 펴는 단순 라플라시안
    d_ = np.linalg.norm(P1_ - np.array(cen_), axis=1)
    w_ = (1 - ss_(r_ * 0.5, r_, d_)) * (1 - ss_(hp_ - 0.1, hp_ + 0.04, headw))
    for _ in range(it_):
        X_ = X_ + 0.5 * w_[:, None] * lap_(X_)
        if mode_ != "lap": X_ = X_ - 0.53 * w_[:, None] * lap_(X_)
    FIXLOG[name_] = dict(verts=int((w_ > 0.5).sum()), max_disp_mm=round(float((np.linalg.norm(X_ - P1_, axis=1) * (w_ > 0)).max() * 1000), 1))
me.vertices.foreach_set("co", X_.ravel()); me.update()
log("shape_fix_spots", FIXLOG)
# 1f. 5차: 몸 전체의 접힌 작은 면(플랩, 종이가 벗겨진 듯한 조각) 찾아 펴기 - 면 법선이 주변 2겹 평균 법선과 크게 어긋나는
# 면(내적 < 0.25)의 꼭짓점만 이웃 평균으로 편다. 후드 껍데기(Head 0.5 이상)·발·손목 마개는 보호. 3회 되풀이.
ftoe = {o.vertex_groups[n].index for n in ("LeftFoot", "LeftToeBase", "RightFoot", "RightToeBase") if n in o.vertex_groups}
footw = np.array([sum(g.weight for g in v.groups if g.group in ftoe) for v in me.vertices])
protect_v = (headw > 0.5) | (footw > 0.5)
cap_v = np.zeros(len(me.vertices), bool)
for i in cap_idx:
    if i not in set(MEMB_IDX): cap_v[list(me.polygons[i].vertices)] = True
protect_v |= cap_v
nflap = []
for rnd in range(8):   # 6차: 3 -> 8회
    me.update()
    nP = len(me.polygons)
    fn = np.empty(nP * 3); me.polygons.foreach_get("normal", fn); fn = fn.reshape(-1, 3)
    fa = np.empty(nP); me.polygons.foreach_get("area", fa)
    ls2 = np.empty(nP, np.int64); me.polygons.foreach_get("loop_start", ls2); lt2 = np.empty(nP, np.int64); me.polygons.foreach_get("loop_total", lt2)
    lv2 = np.empty(len(me.loops), np.int64); me.loops.foreach_get("vertex_index", lv2)
    fidx = np.repeat(np.arange(nP), lt2)
    vn = np.zeros((len(me.vertices), 3)); np.add.at(vn, lv2, fn[fidx] * fa[fidx, None])
    for _ in range(2):   # 2겹 평균
        vn = vn + 0.0; acc = vn.copy(); np.add.at(acc, Ev[:, 0], vn[Ev[:, 1]]); np.add.at(acc, Ev[:, 1], vn[Ev[:, 0]]); vn = acc
    vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-9)
    favg = np.zeros((nP, 3)); np.add.at(favg, fidx, vn[lv2]); favg /= np.maximum(np.linalg.norm(favg, axis=1, keepdims=True), 1e-9)
    flap_f = (np.einsum('ij,ij->i', fn, favg) < 0.4)   # 6차: 0.25 -> 0.4
    fv = np.zeros(len(me.vertices), bool); fv[lv2[flap_f[fidx]]] = True
    for _g in range(1): fv[Ev[fv[Ev[:, 0]], 1]] = True; fv[Ev[fv[Ev[:, 1]], 0]] = True   # 6차: 이웃 한 겹까지
    fv &= ~protect_v
    nflap.append(int(flap_f.sum()))
    if not fv.any(): break
    Pc = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", Pc); Pc = Pc.reshape(-1, 3)
    wv_ = fv.astype(float)
    for _ in range(10):
        Pc = Pc + 0.7 * wv_[:, None] * lap_(Pc)
    me.vertices.foreach_set("co", Pc.ravel())
me.update()
log("flap_faces_per_round", nflap)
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
            # 5차: 원본 아틀라스의 UV 겹침 - 이미 다른 3D 위치(1cm 넘게 떨어진 곳)가 쓴 텍셀에 겹치는 면은 쓰지 않고 표시만(나중에 자기 UV를 따로 줌)
            strict = (l1 > 0.02) & (l2 > 0.02) & (l3 > 0.02)   # 경계 1px 번짐은 빼고 안쪽만
            sub = COV[sl]; clash = strict & sub & (((POS[sl] - pos) ** 2).sum(-1) > 0.01 ** 2)
            if clash.sum() > max(3, 0.2 * strict.sum()):
                OVERLAP_F.add(p.index); continue
            POS[sl][ins] = pos[ins]; NRM[sl][ins] = nrm; COV[sl][ins] = True; BON[sl][ins] = bone[lv[ia]]
    return POS, NRM, COV, BON

def dilate(m, r):
    m = m.copy()
    for _ in range(r):
        n = m.copy()
        n[1:] |= m[:-1]; n[:-1] |= m[1:]; n[:, 1:] |= m[:, :-1]; n[:, :-1] |= m[:, 1:]
        m = n
    return m

OVERLAP_F = set()
POS, NRM, COV, BON = raster(o, TS, CAPSET)
log("uv_overlap_faces", len(OVERLAP_F))
# 5차: 막을 정식 몸 표면으로 - 막마다 아틀라스 빈 곳에 자기 UV 섬(주성분 평면 투영, MEMB_DENS px/m)을 주고 그 텍셀을 래스터에 넣는다.
# 초기 색은 등·허리 막은 반대편(x 거울) 몸 텍셀에서, 그 밖 막(후드 안감 쪽)은 슈트색. 이후 3D 재질 판정·다시 칠하기·패널 선을 몸과 똑같이 받는다
# (다른 곳 텍셀을 빌려 쓰던 거울 UV의 이음매 조각·가장자리 어긋남 제거).
from mathutils.bvhtree import BVHTree
uvd = me.uv_layers.active.data
free_ = ~dilate(COV, 6)
Ifree = np.pad(free_.astype(np.int32), ((1, 0), (1, 0))).cumsum(0).cumsum(1)
taken_ = np.zeros((TS, TS), bool)
def find_rect(w, h):
    for y in range(4, TS - h - 4, 4):
        for x in range(4, TS - w - 4, 4):
            if Ifree[y + h, x + w] - Ifree[y, x + w] - Ifree[y + h, x] + Ifree[y, x] == w * h and not taken_[y:y + h, x:x + w].any():
                return x, y
    return None
# UV 겹침 면도 같은 방식으로: 서로 이어진 겹침 면 묶음마다 자기 UV 섬을 주고 래스터에 넣는다(초기 색은 3D로 가장 가까운 몸 텍셀)
ovl_groups = []; seen_o = set()
vf_ = {}
for i in OVERLAP_F:
    for v_ in me.polygons[i].vertices: vf_.setdefault(v_, []).append(i)
for i in sorted(OVERLAP_F):
    if i in seen_o: continue
    comp = [i]; seen_o.add(i); k_ = 0
    while k_ < len(comp):
        for v_ in me.polygons[comp[k_]].vertices:
            for j in vf_[v_]:
                if j not in seen_o: seen_o.add(j); comp.append(j)
        k_ += 1
    ovl_groups.append(("overlap", comp))
ISL_GROUPS = MEMB_GROUPS_IDX + ovl_groups
ISL_ALL = MEMB_ALL | set(OVERLAP_F)
MEMB_ISL = {}
for gi_n, (region_, fidx_) in enumerate(ISL_GROUPS):
    vids = sorted({v for i in fidx_ for v in me.polygons[i].vertices})
    Pv_ = np.array([me.vertices[v].co[:] for v in vids]); cen_ = Pv_.mean(0)
    if len(vids) >= 3:
        _, _, Vt = np.linalg.svd(Pv_ - cen_, full_matrices=False); ax1, ax2 = Vt[0], Vt[1]
    else:
        ax1, ax2 = np.array([1.0, 0, 0]), np.array([0, 0, 1.0])
    q = np.stack([(Pv_ - cen_) @ ax1, (Pv_ - cen_) @ ax2], 1); qmin = q.min(0); ext = np.maximum(q.max(0) - qmin, 0.004)
    dens = P["memb_dens"]
    while True:
        w_, h_ = int(ext[0] * dens) + 8, int(ext[1] * dens) + 8
        r_ = find_rect(w_, h_)
        if r_ or dens < 150: break
        dens *= 0.8
    assert r_, "no free atlas space for island"
    x0_, y0_ = r_; taken_[y0_ - 2:y0_ + h_ + 2, x0_ - 2:x0_ + w_ + 2] = True
    uvmap = {v: ((x0_ + 4 + (qq[0] - qmin[0]) * dens) / TS, (y0_ + 4 + (qq[1] - qmin[1]) * dens) / TS) for v, qq in zip(vids, q)}
    for i in fidx_:
        for li in me.polygons[i].loop_indices: uvd[li].uv = uvmap[me.loops[li].vertex_index]
    MEMB_ISL[f"{region_}_{gi_n}"] = dict(rect=[x0_, y0_, w_, h_], px_per_m=round(dens), faces=len(fidx_))
log("own_uv_islands", dict(membranes=len(MEMB_GROUPS_IDX), overlap_groups=len(ovl_groups), islands=MEMB_ISL))
# 막·겹침 면 텍셀만 래스터(기존 몸 텍셀은 그대로)
COV0 = COV.copy()
POSm, NRMm, COVm, BONm = raster(o, TS, set(range(len(me.polygons))) - ISL_ALL)
newm = COVm & ~COV0
POS[newm] = POSm[newm]; NRM[newm] = NRMm[newm]; COV[newm] = True; BON[newm] = BONm[newm]
# 초기 색: 등·허리 막은 거울 쪽 몸 텍셀, 겹침 면은 3D로 가장 가까운 몸 텍셀, 그 밖(후드 안감 쪽 막)은 슈트색
src_polys0 = [p for p in me.polygons if p.index not in CAPSET and p.index not in OVERLAP_F]
TREE_S = BVHTree.FromPolygons([v.co[:] for v in me.vertices], [list(p.vertices) for p in src_polys0])
def poly_uv_at(p, q):
    Pk = np.array([me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]); Uk = np.array([uvd[li].uv[:] for li in p.loop_indices])
    n_ = np.array(p.normal); e1 = Pk[1] - Pk[0]; e1 /= np.linalg.norm(e1) + 1e-12; e2 = np.cross(n_, e1)
    A = np.stack([(Pk - Pk[0]) @ e1, (Pk - Pk[0]) @ e2, np.ones(len(Pk))], 1); M_, *_ = np.linalg.lstsq(A, Uk, rcond=None)
    return np.array([(q - Pk[0]) @ e1, (q - Pk[0]) @ e2, 1.0]) @ M_
suit_init = np.median(B[COV0 & (B.mean(-1) < 0.17)], axis=0)
_, _, OTHM, _ = raster(o, TS, set(range(len(me.polygons))) - {i for r_, fs_ in MEMB_GROUPS_IDX if r_ == "other" for i in fs_})
_, _, OVLM, _ = raster(o, TS, set(range(len(me.polygons))) - set(OVERLAP_F))
ys_, xs_ = np.nonzero(newm)
ninit = 0; novl = 0
def sample_from(idx_, loc_):
    uv_ = poly_uv_at(src_polys0[idx_], np.array(loc_))
    ty, tx = int(np.clip(uv_[1] * TS, 0, TS - 1)), int(np.clip(uv_[0] * TS, 0, TS - 1))
    return (ty, tx) if COV0[ty, tx] else None
for y, x in zip(ys_, xs_):
    p3 = POS[y, x]
    if OVLM[y, x]:
        loc_, nrm_, idx_, d_ = TREE_S.find_nearest(Vector(p3))
        s_ = sample_from(idx_, loc_) if idx_ is not None else None
        if s_: B[y, x] = B[s_]; O[y, x] = O[s_]; N[y, x] = (0.5, 0.5, 1.0); novl += 1; continue
    q = np.array([-p3[0], p3[1], p3[2]])
    loc_, nrm_, idx_, d_ = TREE_S.find_nearest(Vector(q), 0.05)
    use_mirror = idx_ is not None and not OTHM[y, x] and (abs(p3[2] - 1.12) < 0.1 if p3[0] < 0 else p3[1] > 0.05) and not (p3[2] > P["memb_dark_z"] and p3[0] > 0)
    if use_mirror:
        s_ = sample_from(idx_, loc_)
        if s_: B[y, x] = B[s_]; O[y, x] = O[s_]; N[y, x] = N[s_]; ninit += 1; continue
    B[y, x] = suit_init; O[y, x, 1] = 0.69; O[y, x, 2] = 0.0; N[y, x] = (0.5, 0.5, 1.0)
log("island_texels", dict(texels=int(newm.sum()), membrane_from_mirror=ninit, overlap_from_neighbour=novl))
UNK = OVLM & newm   # 겹침 면 텍셀: 원래 색을 알 수 없으므로 3D 재질 판정·색 계산에 표를 던지지 않음(둘레가 정함)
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
GLOW[np.linalg.norm(POS - np.array((0.612, -0.018, 1.507)), axis=-1) < 0.010] = 0   # 6차: 선 밖으로 떨어진 작은 발광 조각 제거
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
# 5차: 다시 칠하기에서 빼는 청록은 진한 발광 선만(옅은 청록 번짐은 슈트·판으로 다시 칠함)
TEXT_KEEP = ((B[..., 2] - B[..., 0]) > 0.15) & (B[..., 2] > 0.35) & COV
# 보존할 청록은 얼굴 앞 바이저와 팔뚝·손 줄무늬뿐(그 밖 진한 청록 번짐도 다시 칠함)
TEXT_KEEP &= ((BON == BONES.index("Head")) & (POS[..., 1] < -0.05) & (POS[..., 2] > 1.6)) | (GLOW > 0.3)   # 6차: 팔뚝은 새로 그린 발광 선만(그 밖 청록 조각·점은 다시 칠함)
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
iNk, iHd = BONES.index("Neck"), BONES.index("Head")
RG = COV & (np.isin(BON, BODYB) | (BON == iNk) | ((BON == iHd) & (Z_ < 1.585))) & ~dilate((GLOW > 0.3) | TEXT_KEEP, 1)   # 6차(번짐은 칠한 뒤 다시 얹음): 지운 글자 상자(ERASED)도 칠하는 범위에(둘레 어두운 점 제거). 5차: 목·후드 아랫단·칼라 영역 포함(칼라 마디 선은 뒤에서 다시 그림)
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
# 4차: 찢긴 결·흩어진 밝은 조각·판 위 점·흘러내린 자국 정리.
# 찢긴 결의 근본 원인은 아틀라스가 잘게 쪼개져 UV 섬마다 판 경계가 따로 놀던 것 -> 판/슈트 판정을 3D 공간에서 한다:
# 몸 텍셀을 6mm 복셀에 모아 판 비율을 구하고 3D 가우시안(σ 1.5복셀 ≈ 9mm)으로 흐린 뒤 각 텍셀이 자기 3D 위치의 값을 읽는다
# (섬 경계와 상관없이 같은 판 모양, 1cm 이하 조각·이빨·점 제거). 등 가운데 자국 상자 안은 σ 3복셀(≈18mm)로.
# 바뀐 텍셀은 같은 재질 쪽 이웃에서 바깥부터 한 겹씩 채운다.
VX = P["panel_voxel"]
RGi = np.nonzero(RG)
pts_ = POS[RGi]; vals_ = m0[RGi]
vmin = pts_.min(0) - 6 * VX
if P["plate_sym"]:   # 6차: x 축 격자를 x=0 둘레 대칭으로 -> axis 0 뒤집기 = 좌우 거울
    xm_ = VX * math.ceil(float(np.abs(pts_[:, 0]).max()) / VX + 6); vmin[0] = -xm_
vid = np.floor((pts_ - vmin) / VX).astype(np.int64)
vshape = list(vid.max(0) + 7)
if P["plate_sym"]: vshape[0] = int(round(2 * xm_ / VX))
vshape = tuple(vshape)
S3 = np.zeros(vshape, np.float32); C3 = np.zeros(vshape, np.float32)
wk_ = (~UNK[RGi]).astype(np.float32)
np.add.at(S3, (vid[:, 0], vid[:, 1], vid[:, 2]), vals_ * wk_); np.add.at(C3, (vid[:, 0], vid[:, 1], vid[:, 2]), wk_)
def gblur3(A, sig):
    r = int(math.ceil(3 * sig)); k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * sig * sig)); k /= k.sum()
    for ax in range(3):
        out = np.zeros_like(A)
        for i, kv in enumerate(k):
            out += kv * np.roll(A, i - r, axis=ax)
        A = out
    return A
vc_ = (pts_ - vmin) / VX - 0.5          # 복셀 중심 기준 연속 좌표 -> 삼선형 보간(계단 없는 경계)
vi0 = np.floor(vc_).astype(np.int64); vt = (vc_ - vi0).astype(np.float32)
ISLAND = {}
def drop_small_islands(F, occ, nmin):
    """5차: 복셀 격자에서 판(F>0.5)·슈트(F<=0.5) 각각의 연결 성분(6이웃)을 세어 nmin개 미만인 작은 섬을 반대 재질로 뒤집는다
    (작은 섬 둘레에 패널 선이 그어져 'ㅅ'자 자국처럼 보이던 것 제거)"""
    lab = np.where(occ, (F > 0.5).astype(np.int8), -1)
    seen = np.zeros(F.shape, bool); seen[~occ] = True
    idx = np.argwhere(occ); flipped = {0: 0, 1: 0}
    for s in idx:
        s = tuple(s)
        if seen[s]: continue
        cl = lab[s]; comp = [s]; seen[s] = True; k = 0
        while k < len(comp):
            x, y, z = comp[k]; k += 1
            for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
                q = (x + dx, y + dy, z + dz)
                if 0 <= q[0] < F.shape[0] and 0 <= q[1] < F.shape[1] and 0 <= q[2] < F.shape[2] and not seen[q] and lab[q] == cl:
                    seen[q] = True; comp.append(q)
        if len(comp) < nmin:
            c_ = np.array(comp); F[c_[:, 0], c_[:, 1], c_[:, 2]] = 0.0 if cl == 1 else 1.0; flipped[int(cl)] += 1
    return F, flipped
def vote(sig, clean=False):
    Sb = gblur3(S3, sig); Cb = gblur3(C3, sig)
    if P["plate_sym"]:   # 6차: 왼쪽·오른쪽 평균(거울 복셀과 합산) -> 판 모양 좌우 대칭
        Sb = Sb + Sb[::-1]; Cb = Cb + Cb[::-1]
    F = Sb / np.maximum(Cb, 1e-6)
    if clean and P["plate_sym"]:
        # 6차: 큰 닫힘(틈·홈 메움) 다음 열림(이빨·가는 조각 제거), 작은 섬 흡수, 가우시안 윤곽(곡률 일정) 순
        occ = Cb > 0.05; pm = (F > 0.5) & occ
        def nb6(a, op):
            out = a.copy()
            for ax in range(3):
                for s in (1, -1):
                    sh = np.roll(a, s, axis=ax); so = np.roll(occ, s, axis=ax)
                    out = op(out, np.where(so, sh, a))
            return out
        pc = pm.copy()
        for _ in range(P["morph_close"]): pc = nb6(pc, np.logical_or) & occ
        for _ in range(P["morph_close"]): pc = nb6(pc, np.logical_and)
        po = pc.copy()
        for _ in range(P["morph_open"]): po = nb6(po, np.logical_and)
        for _ in range(P["morph_open"]): po = nb6(po, np.logical_or) & occ
        po = po & pc
        ISLAND.update(morph_plate_off=int((pm & ~po).sum()), morph_plate_on=int((~pm & po).sum()))
        F = po.astype(np.float32)
        F, fl = drop_small_islands(F, occ, P["island_min_vox6"])
        ISLAND.update(plate_islands_removed=fl[1], suit_islands_removed=fl[0])
        occf = occ.astype(np.float32); cs = P["contour_sigma"]
        F = gblur3((F > 0.5) * occf, cs) / np.maximum(gblur3(occf, cs), 1e-6)
    elif clean:
        # 5차: 3D 형태학 열림(판 이빨·가는 조각 제거) + 닫힘(좁은 틈 메움), 반경 voxel_morph 복셀
        occ = Cb > 0.05; pm = (F > 0.5) & occ
        def nb6(a, op):
            out = a.copy()
            for ax in range(3):
                for s in (1, -1):
                    sh = np.roll(a, s, axis=ax); so = np.roll(occ, s, axis=ax)
                    out = op(out, np.where(so, sh, a))      # 비어 있는 이웃은 무시
            return out
        k = P["voxel_morph"]
        po = pm.copy()
        for _ in range(k): po = nb6(po, np.logical_and)
        for _ in range(k): po = nb6(po, np.logical_or) & occ
        pc = po.copy()
        for _ in range(k): pc = nb6(pc, np.logical_or) & occ
        for _ in range(k): pc = nb6(pc, np.logical_and)
        flip_off = pm & ~pc; flip_on = ~pm & pc & occ
        F = np.where(flip_off, np.minimum(F, 0.3), np.where(flip_on, np.maximum(F, 0.7), F))
        ISLAND.update(morph_plate_off=int(flip_off.sum()), morph_plate_on=int(flip_on.sum()))
        F, fl = drop_small_islands(F, Cb > 0.05, P["island_min_vox"])
        ISLAND.update(plate_islands_removed=fl[1], suit_islands_removed=fl[0])
    out = np.zeros(len(vi0), np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (vt[:, 0] if dx else 1 - vt[:, 0]) * (vt[:, 1] if dy else 1 - vt[:, 1]) * (vt[:, 2] if dz else 1 - vt[:, 2])
                out += w * F[vi0[:, 0] + dx, vi0[:, 1] + dy, vi0[:, 2] + dz]
    return out
frac = vote(P["panel_sigma"], clean=True)
(d0, d1) = P["drip_box"]
DRIP = COV & np.all((POS > np.array(d0)) & (POS < np.array(d1)), axis=-1)
indrip = DRIP[RGi]
if indrip.any() and not P["plate_sym"]:   # 6차에서는 끔(대칭·큰 닫힘이 대신함)
    frac_big = vote(P["panel_sigma"] * 2)
    frac = np.where(indrip, np.maximum(frac, frac_big * 1.4), frac)   # 자국(좁은 어두운 줄)은 판 쪽으로
# 6차: 허리 띠 두 개를 원래 모양 대신 3D 기하 띠로. 앞·뒤 부채꼴 안(옆 엉덩이 판은 그대로)의 판 판정을 띠 함수로 바꾼다:
#   a = 몸 축 둘레 각도(0 앞, ±180 뒤), u = 띠 가운데로부터의 호 길이, d = 끝이 둥근 선분까지의 거리 -> d < hw 이면 판
WB = P["waist_bands"]
zone_ = (pts_[:, 2] > WB["zlo"]) & (pts_[:, 2] < WB["zhi"]) & (np.abs(pts_[:, 0]) < 0.2)
ycen_ = float(np.median(pts_[zone_, 1])) if zone_.any() else 0.0
ang_ = np.degrees(np.arctan2(pts_[:, 0], -(pts_[:, 1] - ycen_)))
WBLOG = {}
for key, a_ in (("front", ang_), ("back", (ang_ + 360.0) % 360.0 - 180.0)):
    sec = zone_ & (np.abs(a_) < WB["sector"])
    b_ = WB[key]
    u_ = np.radians(np.abs(a_)) * WB["R"]; L_ = math.radians(b_["end"]) * WB["R"]
    d_ = np.hypot(np.maximum(u_ - L_, 0.0), pts_[:, 2] - b_["zc"])
    band_ = 1.0 - sstep(WB["hw"] - 0.0015, WB["hw"] + 0.0015, d_)
    frac = np.where(sec, band_, frac)
    WBLOG[key] = dict(sector_texels=int(sec.sum()), band_texels=int((sec & (band_ > 0.5)).sum()))
log("waist_bands", WBLOG)
m_new = m0.copy(); m_new[RGi] = (frac > 0.5).astype(np.float32)
log("panel_voxel_grid", dict(shape=list(vshape), texels=int(len(vid)), **ISLAND))
changed = RG & (m_new != m0)
NEAR1 = {o_: near(*o_, 0.006) for o_ in offsets(1)}
def peel(X, todo, src, iters=60):
    known = src.copy(); X = X.copy()
    for _ in range(iters):
        acc = np.zeros_like(X); cnt = np.zeros(X.shape[:2], np.float32)
        for o_, v in NEAR1.items():
            vv = v & shifted(known, *o_, False)
            acc += np.where(vv[..., None], shifted(X, *o_, 0.0), 0); cnt += vv
        newk = todo & ~known & (cnt > 0)
        if not newk.any(): break
        X[newk] = acc[newk] / cnt[newk][:, None]; known |= newk
    return X, int((todo & ~known).sum())
to_suit = changed & (m_new < 0.5); to_plate = changed & (m_new > 0.5)
X5, left_s = peel(X5, to_suit, COV & ~changed & (m_new < 0.5))
X5, left_p = peel(X5, to_plate, COV & ~changed & (m_new > 0.5))
N[changed] = N[changed] * 0.4 + np.array([0.5, 0.5, 1.0]) * 0.6
log("plate_mask_cleanup", dict(light_chips_removed=int(to_suit.sum()), dark_holes_filled=int(to_plate.sum()), drip_box_texels=int(DRIP.sum()),
                               unfilled=left_s + left_p))
m0 = m_new
# 5차: 다시 칠하기 - 메우기·평균으로 남던 얼룩·자국·조각을 원천 제거. 3D 판정 재질(판 / 흑연 / 슈트)마다
# "같은 재질 텍셀만 모아 3D로 넓게(σ 3cm) 흐린 색·거칠기·금속 + 약한 3D 노이즈"로 다시 칠한다(AO는 구운 값 유지).
# 판 경계의 매끈한 띠·일정 두께 패널 선, 판 노멀 정리는 이 뒤에 그대로 다시 적용된다.
Lr = X5[..., :3].mean(-1)
gvals = (Lr[RGi] > P["graphite_th"]).astype(np.float32)
S3[...] = 0; np.add.at(S3, (vid[:, 0], vid[:, 1], vid[:, 2]), gvals * (1 - m_new[RGi]) * wk_)
C3[...] = 0; np.add.at(C3, (vid[:, 0], vid[:, 1], vid[:, 2]), (1 - m_new[RGi]) * wk_)
gfrac = vote(P["panel_sigma"])
cls = np.where(m_new[RGi] > 0.5, 2, np.where(gfrac > 0.5, 1, 0))          # 0 슈트, 1 흑연, 2 판
CV = P["repaint_voxel"]
cmin = pts_.min(0) - 8 * CV
cvc = (pts_ - cmin) / CV - 0.5; ci0 = np.floor(cvc).astype(np.int64); ct = (cvc - ci0).astype(np.float32)
cshape = tuple(ci0.max(0) + 10)
Xr = X5[RGi]                                    # (n, 5): base rgb, rough, metal
newX = np.empty_like(Xr)
def tri_read(F):
    out = np.zeros((len(ci0),) + F.shape[3:], np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (ct[:, 0] if dx else 1 - ct[:, 0]) * (ct[:, 1] if dy else 1 - ct[:, 1]) * (ct[:, 2] if dz else 1 - ct[:, 2])
                out += (w[:, None] if F.ndim == 4 else w) * F[ci0[:, 0] + dx, ci0[:, 1] + dy, ci0[:, 2] + dz]
    return out
cbin = np.floor((pts_ - cmin) / CV).astype(np.int64)
REPLOG = {}
for c in (0, 1, 2):
    sel = cls == c
    if not sel.any(): continue
    Sx = np.zeros(cshape + (5,), np.float32); Cx = np.zeros(cshape, np.float32)
    selk = sel & (wk_ > 0) & ((Xr[:, 2] - Xr[:, 0]) < 0.03)   # 6차: 청록 섞인 텍셀은 색 표본에서 뺌
    np.add.at(Sx, (cbin[selk, 0], cbin[selk, 1], cbin[selk, 2]), Xr[selk]); np.add.at(Cx, (cbin[selk, 0], cbin[selk, 1], cbin[selk, 2]), 1.0)
    Cb = gblur3(Cx, P["repaint_sigma"])
    Sb = np.stack([gblur3(Sx[..., k], P["repaint_sigma"]) for k in range(5)], -1)
    F = Sb / np.maximum(Cb, 1e-3)[..., None]
    med = np.median(Xr[sel], axis=0)
    F = np.where((Cb > 0.05)[..., None], F, med)      # 근처에 같은 재질이 거의 없으면 그 재질 전체 중앙값
    newX[sel] = (1 - P["repaint_med"]) * tri_read(F)[sel] + P["repaint_med"] * med   # 재질 대표색 쪽으로 당겨 넓은 얼룩도 없앰
    REPLOG[("suit", "graphite", "plate")[c]] = dict(texels=int(sel.sum()), median=[round(float(x), 3) for x in med])
# 약한 3D 노이즈(8mm 값 노이즈를 한 번 흐림): 밝기 ±1%, 거칠기 ±3%
rng_ = np.random.default_rng(7)
Nz = gblur3(rng_.standard_normal(cshape).astype(np.float32), 0.8); Nz /= max(float(Nz.std()), 1e-6)
nz = tri_read(Nz)
newX[:, :3] += (P["repaint_noise"] * nz)[:, None]
newX[:, 3] += 3 * P["repaint_noise"] * nz
# 6차: 미세 결 - 3D 값 노이즈 2옥타브(3.5mm, 1.2mm)를 텍셀 3D 위치에서 직접 계산(UV 섬 경계와 무관하게 이어짐).
def vnoise(Pp, cell, seed):
    q = Pp / cell; i0 = np.floor(q).astype(np.int64); f = q - i0; f = f * f * (3 - 2 * f)
    def h(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ seed
        n = (n ^ (n >> 13)) * 1274126177
        return ((n ^ (n >> 16)) & 0xFFFF).astype(np.float32) / 32767.5 - 1.0
    out = np.zeros(len(Pp), np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out += w.astype(np.float32) * h(i0[:, 0] + dx, i0[:, 1] + dy, i0[:, 2] + dz)
    return out
MC = P["micro"]
with np.errstate(over="ignore"):
    mn_ = 0.65 * vnoise(pts_, MC["cells"][0], 11) + 0.35 * vnoise(pts_, MC["cells"][1], 23)
amp_ = np.where(cls == 2, MC["amp_plate"], MC["amp_suit"]).astype(np.float32)
newX[:, :3] += (amp_ * mn_)[:, None]
newX[:, 3] += MC["amp_rough"] * mn_
X5[RGi] = np.clip(newX, 0, 1)
MICRO = np.zeros((TS, TS), np.float32); MICRO[RGi] = mn_ * np.where(cls == 2, 0.5, 1.0)
# 6차: 칠한 범위의 구운 AO를 3D로 흐림(작은 어두운 점 제거, 큰 그늘은 유지)
AOc = O[..., 0]
Sa = np.zeros(cshape, np.float32); Ca = np.zeros(cshape, np.float32)
np.add.at(Sa, (cbin[:, 0], cbin[:, 1], cbin[:, 2]), AOc[RGi] * wk_); np.add.at(Ca, (cbin[:, 0], cbin[:, 1], cbin[:, 2]), wk_)
Sa = gblur3(Sa, P["ao_sigma"]); Ca = gblur3(Ca, P["ao_sigma"])
aov = tri_read(Sa) / np.maximum(tri_read(Ca), 1e-4)
AOc[RGi] = np.clip(np.where(tri_read(Ca) > 0.02, aov, AOc[RGi]), 0, 1)
log("repaint", REPLOG)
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
if os.environ.get("GH_DUMP"):   # 디버그: 중간 배열 저장
    FR = np.full((TS, TS), -1.0, np.float32); FR[RGi] = frac
    np.savez_compressed(os.environ["GH_DUMP"], POS=POS, GROOVE=GROOVE, m0=m0, mraw=(Lb > 0).astype(np.int8), FR=FR, RG=RG, BON=BON, mb=mb, GLOW=GLOW, TK=TEXT_KEEP, COV=COV, UNK=UNK, B=B.astype(np.float16))
    if os.environ.get("GH_DUMP_EXIT"): print("DUMP EXIT"); import sys as _s; _s.exit(0)
# 3차: 장갑판 안쪽 노멀 맵의 녹은 주름(대각선 줄) 제거 - 3D 인접 가우시안 3번(약 σ 4px) 저주파만 남기고 그것도 plate_nrm_keep 비율로 줄인다.
# (무늬 없는 형상에는 주름이 거의 없고 노멀 맵을 빼면 사라짐을 확인함 -> 주름 대부분이 노멀 맵)
Nt = (N * 2 - 1).astype(np.float32)
low = Nt.copy()
gk = {o_: math.exp(-(o_[0] ** 2 + o_[1] ** 2) / (2 * 2.5 ** 2)) for o_ in NEAR3}
for _ in range(5):   # 6차: 3 -> 5번(작은 홈·점 같은 노멀 잔무늬까지 제거)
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
# 5차: 슈트(판 아닌 칠한 범위)도 고주파 주름 제거 - 저주파의 suit_nrm_keep 비율(근육 볼륨 같은 큰 모양은 남김)
Nsuit = flatv + P["suit_nrm_keep"] * (low - flatv); Nsuit /= np.linalg.norm(Nsuit, axis=-1, keepdims=True)
ps = ((1 - sstep(0.3, 0.5, mb)) * RG)[..., None]
Nt = Nt * (1 - ps) + Nsuit * ps
Nt /= np.maximum(np.linalg.norm(Nt, axis=-1, keepdims=True), 1e-6)
N = Nt * 0.5 + 0.5
# 6차: 미세 결 노멀(높이 = MICRO, 칠한 범위만)
mhx, mhy, mhv = grad(MICRO)
ntm = N * 2 - 1
ntm[..., 0] -= P["micro"]["nrm"] * mhx * RG; ntm[..., 1] -= P["micro"]["nrm"] * mhy * RG
ntm /= np.maximum(np.linalg.norm(ntm, axis=-1, keepdims=True), 1e-6)
N = ntm * 0.5 + 0.5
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
# 6차: 팔뚝 발광 번짐(halo)을 다시 칠한 바탕 위에 다시 얹는다(바탕은 판·슈트 대표 질감)
gre_ = (RG & (GLOW > 0.0))[..., None]
B = np.where(gre_, B * (1 - GLOW[..., None]) + CYANC * GLOW[..., None], B)
# 홈(패널 선 + 칼라 마디): 어둡게, 거칠게, 노멀에 홈
B = B * (1 - 0.5 * GROOVE[..., None])
O[..., 1] = O[..., 1] * (1 - GROOVE) + 0.75 * GROOVE; O[..., 2] = O[..., 2] * (1 - GROOVE)
hx, hy, hv = grad(-GROOVE)
nt = N * 2 - 1
nt[..., 0] -= 0.6 * hx; nt[..., 1] -= 0.6 * hy
nt[..., 2] = np.maximum(nt[..., 2], 0.05); nt /= np.linalg.norm(nt, axis=-1, keepdims=True)
N = nt * 0.5 + 0.5

# 7차: 가장자리 패딩 - 덮인 텍셀 둘레 4px의 덮이지 않은 텍셀을 이웃 덮인 텍셀 평균으로 채운다(base·노멀·ORM).
# 섬 가장자리의 작은 면이 필터링·밉맵으로 둘레의 옛 색(청록 글자 찌꺼기 등)을 끌어오던 것 방지. 부품 질감 블록은 이 뒤에 붙인다.
_known = COV.copy(); PADN = 0
for _ in range(4):
    accB = np.zeros_like(B); accO = np.zeros_like(O); accN = np.zeros_like(N); cnt_ = np.zeros(COV.shape, np.float32)
    for dy_, dx_ in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        k_ = np.roll(np.roll(_known, dy_, 0), dx_, 1)
        accB += np.where(k_[..., None], np.roll(np.roll(B, dy_, 0), dx_, 1), 0); accO += np.where(k_[..., None], np.roll(np.roll(O, dy_, 0), dx_, 1), 0)
        accN += np.where(k_[..., None], np.roll(np.roll(N, dy_, 0), dx_, 1), 0); cnt_ += k_
    new_ = ~_known & (cnt_ > 0)
    B[new_] = accB[new_] / cnt_[new_][:, None]; O[new_] = accO[new_] / cnt_[new_][:, None]; N[new_] = accN[new_] / cnt_[new_][:, None]
    _known |= new_; PADN += int(new_.sum())
log("edge_padding_texels", PADN)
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
MSET = set(MEMB_ALL) | set(OVERLAP_F)   # 5차: 막·겹침 면은 자기 UV 섬을 이미 가짐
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
nmir = 0; NCOLL = [0]
for i in []:   # 5차: 막 거울 UV 대신 자기 UV 섬(위 3a 참고) - 옛 방식은 쓰지 않음
    p = me.polygons[i]
    pts = np.array([me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]); pts[:, 0] *= -1
    loc, nrm_, idx, dist = TREE_U.find_nearest(Vector(pts.mean(0)))
    # 4차: 후드 안감·왼쪽 어깨가 만나는 높이 위는 거울 쪽 밝은 어깨판 무늬가 조각처럼 튀므로 주변 슈트 질감으로
    if idx is None or dist > 0.05 or pts[:, 2].mean() > P["memb_dark_z"]:
        for li, uv_ in zip(p.loop_indices, face_uv(pts.tolist(), RP.DARK, i)): uvd[li].uv = uv_
        continue
    p0, e1, e2, M = poly_affine(src_polys[idx])
    uvs_m = [np.array([(q - p0) @ e1, (q - p0) @ e2, 1.0]) @ M for q in pts]
    # 5차: 모서리 UV가 가리키는 텍셀의 3D 위치가 거울 꼭짓점과 6mm 넘게 다르면(UV 섬 밖으로 나감) 늘려 쓰지 않고
    # 면 중심의 올바른 텍셀 한 곳(1px 안의 아주 작은 UV 삼각형)만 가리키게 한다
    ok_ = True
    for uv_, q in zip(uvs_m, pts):
        tx, ty = int(np.clip(uv_[0] * TS, 0, TS - 1)), int(np.clip(uv_[1] * TS, 0, TS - 1))
        nq = np.array(src_polys[idx].normal); qp = q - ((q - p0) @ nq) * nq      # 원본 면 평면에 내린 거울 꼭짓점
        if not COV[ty, tx] or np.linalg.norm(POS[ty, tx] - qp) > 0.006: ok_ = False; break
    if ok_:
        for li, uv_ in zip(p.loop_indices, uvs_m): uvd[li].uv = tuple(uv_)
        nmir += 1
    else:
        # 섬 밖으로 나간 모서리만 면 중심 쪽으로 당긴다(이분 탐색: 당긴 UV의 텍셀이 당긴 3D 점과 6mm 안이 되는 가장 먼 곳)
        locv = np.array(loc); cen_uv = np.array([(locv - p0) @ e1, (locv - p0) @ e2, 1.0]) @ M
        nq = np.array(src_polys[idx].normal)
        def valid_at(t, uv_, qp):
            u = cen_uv + t * (uv_ - cen_uv); q3 = locv + t * (qp - locv)
            tx, ty = int(np.clip(u[0] * TS, 0, TS - 1)), int(np.clip(u[1] * TS, 0, TS - 1))
            return COV[ty, tx] and np.linalg.norm(POS[ty, tx] - q3) <= 0.006, u
        for k_, (li, uv_, q) in enumerate(zip(p.loop_indices, uvs_m, pts)):
            qp = q - ((q - p0) @ nq) * nq
            ok1, u1 = valid_at(1.0, uv_, qp)
            if ok1: uvd[li].uv = tuple(u1); continue
            lo, hi, best = 0.0, 1.0, None
            for _ in range(8):
                mid = (lo + hi) / 2; okm, um = valid_at(mid, uv_, qp)
                if okm: lo = mid; best = um
                else: hi = mid
            if best is None:
                ang = 2 * math.pi * k_ / p.loop_total; best = cen_uv + np.array([0.25 / TS * math.cos(ang), 0.25 / TS * math.sin(ang)])
            uvd[li].uv = tuple(best)
        NCOLL[0] += 1
log("membrane_faces_mirrored_uv", dict(mirrored=nmir, collapsed_at_seams=NCOLL[0], of=len(MEMB_IDX)))
# 5차: 원본 UV 겹침 면 - 다른 곳과 같은 텍셀을 쓰던 면에 자기 UV를 준다. 3D로 가장 가까운 겹치지 않은 몸 면의 최종 색으로
# 재질을 정하고(판 > 0.285 / 흑연 > 0.185 / 슈트) 그 재질의 깨끗한 질감 블록으로 투영(겹침 때문에 남의 색이 비치던 다각형 조각 제거)
ov_src = [p for p in me.polygons if p.index not in CAPSET and p.index not in OVERLAP_F]
TREE_O = BVHTree.FromPolygons([v.co[:] for v in me.vertices], [list(p.vertices) for p in ov_src])
OVC = {RP.ARMOR: 0, RP.GRAPHITE: 0, RP.DARK: 0}
vert_faces = {}
for p_ in me.polygons:
    for v_ in p_.vertices: vert_faces.setdefault(v_, []).append(p_.index)
def face_L(q):
    uc_ = sum((uvd[li].uv for li in q.loop_indices), Vector((0, 0))) / q.loop_total
    return float(B[int(np.clip(uc_[1] * TS, 0, TS - 1)), int(np.clip(uc_[0] * TS, 0, TS - 1))].mean())
for i in []:   # 5차: 겹침 면은 위에서 자기 UV 섬을 받음(옛 블록 재지정은 쓰지 않음)
    p = me.polygons[i]
    # 이웃 면(꼭짓점을 공유하고 겹치지 않은 몸 면)들의 최종 밝기 평균(넓이 가중)으로 재질을 정한다 - 한 면만 보면 띠 가장자리에서 잘못 고름
    nb_ = {j for v_ in p.vertices for j in vert_faces[v_]} - OVERLAP_F - CAPSET - {i}
    if nb_:
        Lq = sum(face_L(me.polygons[j]) * me.polygons[j].area for j in nb_) / max(sum(me.polygons[j].area for j in nb_), 1e-12)
    else:
        loc, nrm_, idx, dist = TREE_O.find_nearest(p.center); Lq = face_L(ov_src[idx])
    tag = RP.ARMOR if Lq > P['panel_th'] else (RP.GRAPHITE if Lq > P['graphite_th'] else RP.DARK); OVC[tag] += 1
    pts = [me.vertices[me.loops[li].vertex_index].co[:] for li in p.loop_indices]
    for li, uv_ in zip(p.loop_indices, face_uv(pts, tag, i)): uvd[li].uv = uv_
log('uv_overlap_faces_reassigned', dict(armor=OVC[RP.ARMOR], graphite=OVC[RP.GRAPHITE], suit=OVC[RP.DARK]))
# 7차: 팔뚝·손 영역에서 발광 선(번짐 포함) 둘레가 아닌 청록 텍셀(옛 겹침 면 섬의 초기 색 등) -> 판/슈트 대표색
iARMS = [BONES.index(n) for n in ("LeftForeArm", "RightForeArm", "LeftHand", "RightHand", "LeftArm", "RightArm")]
stray7 = ((B[..., 2] - B[..., 0]) > 0.05) & COV & np.isin(BON, iARMS) & ~dilate(GLOW > 0.02, 2)
B[stray7] = np.where((m0[stray7] > 0.5)[:, None], np.array(REPLOG["plate"]["median"][:3]), np.array(REPLOG["suit"]["median"][:3]))
log("arm_stray_cyan_texels_cleared", int(stray7.sum()))
os.makedirs(OUT_TEX, exist_ok=True)
texproc.save_png(B, OUT_TEX + "/ghost7_base_color.png", "base", 'sRGB')
texproc.save_png(N, OUT_TEX + "/ghost7_normal.png", "nrm", 'Non-Color')
texproc.save_png(O, OUT_TEX + "/ghost7_orm.png", "orm", 'Non-Color')
for im in bpy.data.images:
    if im.filepath: im.reload()

# ================================================================== 4. 새 부품
MIRROR = Matrix.Translation(R_OFF) @ Matrix.Diagonal((-1, 1, 1, 1))
def part_object(name, bone, build, mirror=False, weights=None, pid=1):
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
    if callable(weights):   # 5차: 꼭짓점마다 바로 아래 몸 표면의 뼈 가중치(피부를 그대로 따라감)
        for vi, v in enumerate(m.vertices):
            for b_, w_ in weights(v.co).items():
                g = ob.vertex_groups.get(b_) or ob.vertex_groups.new(name=b_); g.add([vi], w_, "REPLACE")
    else:
        for b_, w_ in (weights or {bone: 1.0}).items():
            g = ob.vertex_groups.new(name=b_); g.add(list(range(len(m.vertices))), w_, "REPLACE")
    # 렌더 확인용 표시(부품 숨기기). 일반 정수 속성이라 FBX에는 안 나간다.
    at = m.attributes.new("ghost7_part", 'INT', 'POINT'); at.data.foreach_set("value", [pid] * len(m.vertices))   # 1 팩, 2 포드, 3 손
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
        part_object(f"handL_{detail}", "LeftHand", lambda k: RP.hand(k, WL, hl[1], hl[2], detail), pid=3),
        part_object(f"handR_{detail}", "RightHand", lambda k: RP.hand(k, WRm, WR_half[1], WR_half[2], detail), mirror=True, pid=3),
        part_object(f"pack_{detail}", "Spine2", lambda k: RP.back_pack(k, (pcx, pcz), pw, ph, py, pdepth, P["pack"]["tilt"], detail,
                                                                          taper=PACK_TAPER, lean=plean), weights=PLACE["pack"]["wfun"], pid=1),
        part_object(f"pod_{detail}", "Hips", lambda k: RP.hip_pod(k, wcen, wnh, ww, wh, wdepth, detail), weights=PLACE["pod"]["wfun"], pid=2),
    ]
    return parts

# 팩·포드 자리(5차): search_part_place.py로 모든 클립·모든 프레임을 시험해 몸에 파고들지 않는 자리를 골랐다.
#  팩: rigid(Spine2), 가운데 x 0.07, z 1.46, 9 x 20cm, 몸 쪽 면은 등 표면에서 2mm만 묻힘.
#  포드: 허리 뒤 가운데에서 살짝 왼쪽(φ 110도 = 바깥 법선 (0.34, 0.94)), z 1.24, 바닥 아래 몸 표면의 뼈 혼합 가중치를
#        부품 전체에 같은 값으로 줌(거의 강체로 피부를 따라감). 엉덩이 옆은 허벅지·팔이 닿아 0이 되는 자리가 없었다.
PLACE = {}
def place_parts():
    from mathutils.bvhtree import BVHTree
    bmb = bmesh.new(); bmb.from_mesh(o.data); bmb.verts.ensure_lookup_table(); bmb.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bmb)
    pk = P["pack"]; cx, cz = pk["cx"], pk["cz"]
    h = tree.ray_cast(Vector((cx, 0.6, cz)), Vector((0, -1, 0)))
    yc = h[0].y
    PLACE["pack"] = dict(cx=cx, cz=cz, w=pk["w"], h=pk["h"], y_in=yc - pk["embed"], depth=pk["depth"], lean=0.0)
    log("pack_place", dict(center_xz=[cx, cz], w=pk["w"], h=pk["h"], y_in=round(yc - pk["embed"], 4), bone="Spine2 (rigid)"))
    pd = P["pod"]
    n = Vector((-math.cos(math.radians(pd["phi"])), math.sin(math.radians(pd["phi"])), 0))
    hit = tree.ray_cast(Vector((0, -0.01, pd["z"])) + n * 0.6, -n)
    base = hit[0] - n * pd["embed"]
    # 바닥 아래 몸 표면의 뼈 무게(맞은 면 꼭짓점 평균, 상위 4개, 정규화)
    dlb = bmb.verts.layers.deform.active; gi_ = {g.index: g.name for g in o.vertex_groups}
    acc = {}
    for v in bmb.faces[hit[2]].verts:
        for g, w in v[dlb].items():
            nm = gi_[g]
            if nm in BONES: acc[nm] = acc.get(nm, 0) + w
    top = sorted(acc.items(), key=lambda t: -t[1])[:4]; s_ = sum(w for _, w in top)
    PLACE["pod"] = dict(base=base, n=n, w=pd["w"], h=pd["h"], depth=pd["depth"], weights={b: w / s_ for b, w in top})
    # 꼭짓점별 가중치 함수: LOD0 몸(부품 붙이기 전)에서 가장 가까운 면 꼭짓점들의 무게 평균, 상위 4개 정규화
    tree_w = BVHTree.FromBMesh(bmb)
    faces_w = [[(gi_[g], w) for v in f.verts for g, w in v[dlb].items() if gi_[g] in BONES] for f in bmb.faces]
    def wfun(co):
        loc_, nrm_, fi_, d_ = tree_w.find_nearest(co)
        acc_ = {}
        for b_, w_ in faces_w[fi_]: acc_[b_] = acc_.get(b_, 0) + w_
        top_ = sorted(acc_.items(), key=lambda t: -t[1])[:4]; s2 = sum(w for _, w in top_)
        return {b_: w_ / s2 for b_, w_ in top_}
    PLACE['pod']['wfun'] = wfun
    # 팩(5차): 바닥 쪽은 피부 가중치, 바깥쪽으로 갈수록 Spine2 rigid로(18cm라 통째로 피부를 따르면 휘어 보임)
    y_base = PLACE["pack"]["y_in"]; dep = PLACE["pack"]["depth"]
    def wfun_pack(co):
        t_ = min(max((co.y - y_base) / (dep * 0.6), 0.0), 1.0)
        sw = wfun(co); out_ = {b_: w_ * (1 - t_) for b_, w_ in sw.items()}
        out_["Spine2"] = out_.get("Spine2", 0) + t_
        top_ = sorted(out_.items(), key=lambda t: -t[1])[:4]; s3 = sum(w for _, w in top_)
        return {b_: w_ / s3 for b_, w_ in top_}
    PLACE['pack']['wfun'] = wfun_pack
    bmb.free()
    log("pod_place", dict(base=[round(x, 3) for x in base], normal=[round(x, 2) for x in n], weights={b: round(w / s_, 3) for b, w in top}, **pd))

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
# 7차: UV가 퇴화했거나(넓이 0) 3D 위치와 어긋난 몸 면 고치기 - UV 중심 텍셀이 덮이지 않았거나 그 텍셀의 3D 위치가 면 중심에서
# 2cm 넘게 떨어졌거나 UV 밀도가 정상의 절반 미만이면, 면 중심에서 3D로 가장 가까운 덮인 텍셀 한 곳으로 모든 UV를 옮긴다
# (작은 면이라 한 색이면 충분, 둘레와 같은 3D 위치의 색). 후드(Head 무게 0.5 이상)는 원래 디자인이라 제외.
from mathutils.kdtree import KDTree
COVE = COV.copy()   # 둘레 2px까지 모두 덮인 안쪽 텍셀만(필터링·밉맵 번짐 없음)
for _dy in (-2, -1, 0, 1, 2):
    for _dx in (-2, -1, 0, 1, 2):
        COVE &= np.roll(np.roll(COV, _dy, 0), _dx, 1)
_ci = np.argwhere(COVE)[::2]
KD_T = KDTree(len(_ci))
for k_, (yy, xx) in enumerate(_ci): KD_T.insert(POS[yy, xx], k_)
KD_T.balance()
def fix_bad_uv(obj, strict=True):
    me_ = obj.data; uv_ = me_.uv_layers.active.data
    hi_ = obj.vertex_groups["Head"].index
    headv = np.array([sum(g.weight for g in v.groups if g.group == hi_) for v in me_.vertices])
    n_ = 0; where_ = []
    for p in me_.polygons:
        if headv[list(p.vertices)].mean() > 0.5: continue
        uvs = [uv_[li].uv.copy() for li in p.loop_indices]
        uc = sum(uvs, Vector((0, 0))) / len(uvs)
        y_ = int(np.clip(uc[1] * TS, 0, TS - 1)); x_ = int(np.clip(uc[0] * TS, 0, TS - 1))
        a_ = sum(abs((uvs[k] - uvs[0]).x * (uvs[k + 1] - uvs[0]).y - (uvs[k] - uvs[0]).y * (uvs[k + 1] - uvs[0]).x) / 2 for k in range(1, len(uvs) - 1)) * TS * TS
        a3 = p.area * 1e4
        _us = np.array([[u.x, u.y] for u in uvs]) * TS
        thin_ = a3 > 0.02 and a_ < 8 and not COV[max(y_ - 1, 0):y_ + 2, max(x_ - 1, 0):x_ + 2].all()   # 작은 UV 면이 섬 가장자리에 걸림(둘레 덮이지 않은 텍셀이 번짐)
        bad = thin_ or (not COV[y_, x_]) or (a3 > 0.02 and a_ < 0.5) or strict and np.linalg.norm(POS[y_, x_] - np.array(p.center)) > max(0.03, 0.8 * math.sqrt(p.area))   # 덮이지 않음 / UV 넓이 0 / 3D 위치 어긋남(면 크기 비례)
        if not bad: continue
        co_, k_, dd_ = KD_T.find(p.center)
        yy, xx = _ci[k_]
        for li in p.loop_indices: uv_[li].uv = ((xx + 0.5) / TS, (yy + 0.5) / TS)
        n_ += 1; where_.append([round(c, 3) for c in p.center])
    return dict(fixed=n_, sample=where_[:12])
# 7차: 데시메이트가 만든 뒤집힌·크게 꺾인 면(면 법선 · 주변 2겹 평균 법선 < 0.2) 펴기 - 후드·발·손목(손 무게)·팔 끝 마개는 보호
def relax_flips(obj, rounds=8, flip_only=False):
    me_ = obj.data
    def gw_(names):
        ids = {obj.vertex_groups[n].index for n in names if n in obj.vertex_groups}
        return np.array([sum(g.weight for g in v.groups if g.group in ids) for v in me_.vertices])
    prot_ = (gw_(["Head"]) > 0.5) | (gw_(["LeftFoot", "LeftToeBase", "RightFoot", "RightToeBase"]) > 0.5) | (gw_(["LeftHand", "RightHand"]) > 0.3)
    Pc = np.empty(len(me_.vertices) * 3); me_.vertices.foreach_get("co", Pc); Pc = Pc.reshape(-1, 3)
    prot_ |= np.abs(Pc[:, 0]) > 0.66
    if "ghost7_part" in me_.attributes:   # 부품(합친 뒤)은 손대지 않음
        _pa = [0] * len(me_.vertices); me_.attributes["ghost7_part"].data.foreach_get("value", _pa); prot_ |= np.array(_pa) > 0
    E_ = np.empty(len(me_.edges) * 2, np.int64); me_.edges.foreach_get("vertices", E_); E_ = E_.reshape(-1, 2)
    deg_ = np.bincount(E_.ravel(), minlength=len(me_.vertices)).astype(float)
    hist = []
    for _ in range(rounds):
        me_.vertices.foreach_set("co", Pc.ravel()); me_.update()
        nP = len(me_.polygons)
        fn_ = np.empty(nP * 3); me_.polygons.foreach_get("normal", fn_); fn_ = fn_.reshape(-1, 3)
        fa_ = np.empty(nP); me_.polygons.foreach_get("area", fa_)
        lt_ = np.empty(nP, np.int64); me_.polygons.foreach_get("loop_total", lt_)
        lv_ = np.empty(len(me_.loops), np.int64); me_.loops.foreach_get("vertex_index", lv_)
        fi_ = np.repeat(np.arange(nP), lt_)
        vn_ = np.zeros((len(me_.vertices), 3)); np.add.at(vn_, lv_, fn_[fi_] * fa_[fi_, None])
        for _k in range(2):
            acc = vn_.copy(); np.add.at(acc, E_[:, 0], vn_[E_[:, 1]]); np.add.at(acc, E_[:, 1], vn_[E_[:, 0]]); vn_ = acc
        vn_ /= np.maximum(np.linalg.norm(vn_, axis=1, keepdims=True), 1e-9)
        fav = np.zeros((nP, 3)); np.add.at(fav, fi_, vn_[lv_]); fav /= np.maximum(np.linalg.norm(fav, axis=1, keepdims=True), 1e-9)
        dots_ = np.einsum('ij,ij->i', fn_, fav)
        # 감김이 뒤집힌 면(형상은 평평한데 법선만 둘레와 반대) -> 감김을 뒤집는다(라플라시안으로는 안 바뀜)
        fprot = np.zeros(nP, bool); np.logical_or.at(fprot, fi_, prot_[lv_])
        inv_ = np.nonzero((dots_ < -0.3) & ~fprot)[0]
        if len(inv_):
            bmi = bmesh.new(); bmi.from_mesh(me_); bmi.faces.ensure_lookup_table()
            bmesh.ops.reverse_faces(bmi, faces=[bmi.faces[int(f)] for f in inv_])
            bmi.to_mesh(me_); bmi.free(); me_.update()
            hist.append(("flipped", int(len(inv_)))); continue
        if flip_only: break
        badf = dots_ < 0.2
        fv_ = np.zeros(len(me_.vertices), bool); fv_[lv_[badf[fi_]]] = True
        fv_[E_[fv_[E_[:, 0]], 1]] = True; fv_[E_[fv_[E_[:, 1]], 0]] = True     # 이웃 한 겹
        fv_ &= ~prot_
        hist.append(int(badf.sum()))
        if not fv_.any(): break
        w_ = fv_.astype(float)
        for _k in range(8):
            nb = np.zeros_like(Pc); np.add.at(nb, E_[:, 0], Pc[E_[:, 1]]); np.add.at(nb, E_[:, 1], Pc[E_[:, 0]])
            Pc = Pc + 0.6 * w_[:, None] * (nb / np.maximum(deg_, 1)[:, None] - Pc)
    me_.vertices.foreach_set("co", Pc.ravel()); me_.update()
    return hist
# 6차: 몸에서 떨어진 작은 메시 섬(꼭짓점 50개 미만, 예: 허리 가시가 펴져 남은 1mm 미만 점) 삭제 - 부품은 아직 붙기 전
bm_ = bmesh.new(); bm_.from_mesh(body0.data); bm_.verts.ensure_lookup_table()
seen_ = set(); kill_ = []
for v0 in bm_.verts:
    if v0.index in seen_: continue
    comp = [v0]; seen_.add(v0.index); k_ = 0
    while k_ < len(comp):
        x_ = comp[k_]; k_ += 1
        for e in x_.link_edges:
            y_ = e.other_vert(x_)
            if y_.index not in seen_: seen_.add(y_.index); comp.append(y_)
    if len(comp) < 50: kill_ += comp
log("small_mesh_islands_removed_verts", len(kill_))
if kill_:
    bmesh.ops.delete(bm_, geom=kill_, context='VERTS'); bm_.to_mesh(body0.data); body0.data.update()
bm_.free()
bodies = {0: body0}
for i in (1, 2):
    c = body0.copy(); c.data = body0.data.copy(); c.name = f"ghost7_LOD{i}"; c.data.name = f"ghost7_LOD{i}"
    sc.collection.objects.link(c)
    bodies[i] = c
PT = {}
for i in (0, 1, 2):
    parts = build_parts(i)
    PT[i] = {p.name: tris(p) for p in parts}
    target = P["lod_body"][i]
    if tris(bodies[i]) > target:
        prot = protect_mask(bodies[i], (0.9, 0.6, 0.3)[i], (1.0, 0.9, 0.7)[i])
        decimate_to(bodies[i], target, prot)
    log(f"lod{i}_body_tris", tris(bodies[i]))
    log(f"lod{i}_flip_faces_per_round", relax_flips(bodies[i]))   # 7차
    log(f"lod{i}_bad_uv_faces_fixed", fix_bad_uv(bodies[i], strict=(i == 0)))   # 7차(LOD1/2는 덮이지 않음·넓이 0만)
    join(bodies[i], parts)
    log(f"lod{i}_weights", fix_weights(bodies[i]))
    finish_shading(bodies[i])
    log(f"lod{i}_inverted_after_shading", relax_flips(bodies[i], rounds=3, flip_only=True))   # 7차: normals_make_consistent가 되돌린 감김을 다시 바로잡음
    log(f"lod{i}_tris", tris(bodies[i]))
log("parts_tris", PT)
assert tris(bodies[0]) <= P["lod0_budget"], "LOD0 삼각형 예산 초과"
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
    for ob in [arm] + [bodies[i] for i in (0, 1, 2)] + [split_hand_r(bodies[i]) for i in (0, 1, 2)]: ob.select_set(True)   # 오른손은 따로(저장한 작업본은 합쳐진 채)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    print("EXPORTED ghost7_final.fbx")
