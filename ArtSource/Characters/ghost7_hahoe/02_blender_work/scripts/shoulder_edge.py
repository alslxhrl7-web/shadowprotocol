# 2026-12-16 GHOST-7: 어깨·위팔 한복 자락 끝이 찢긴 듯 들쭉날쭉한 것(AI 생성 모델 흔적)을 다듬는다.
# 사용자 지시 "한 번에 고쳐라" — 점검 보고서 '남은 한계' 1번.
# 방법: 어깨 범위의 열린 가장자리(자락 끝) 정점을 가장자리 선을 따라서만 매끈하게(1차원 라플라시안) 하고,
#       바로 안쪽 한 줄은 그 이동을 절반만 따라가게 해서 접힘을 막는다. 정점 수·순서·UV·웨이트는 그대로.
# 입력은 항상 05_final_export/_sheath_backup_20261216/ghost7_final.fbx(칼집 옆구리 결과) → 다시 돌려도 같은 결과.
# 사용: blender -b --factory-startup --python shoulder_edge.py -- [noexport]
import bpy, os, sys, json, shutil, bmesh, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/"); sys.path.insert(0, HERE)
import robe_crouch_fix as rf
rc = rf.rc
EXP, WORK, REN = rc.EXP, rc.WORK, rc.REN
BK = EXP + "/_sheath_backup_20261216"
if not os.path.isfile(BK + "/ghost7_final.fbx"):
    os.makedirs(BK, exist_ok=True); shutil.copy2(EXP + "/ghost7_final.fbx", BK + "/ghost7_final.fbx")
rf.SRC = BK + "/ghost7_final.fbx"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
P = dict(xlo=0.13, xhi=0.42, zlo=1.28, zhi=1.60, it=20, k=0.5, mu=-0.53, maxmove=0.006, inner=0.5, band=0.0, bandw=0.02, bandit=80, bandmove=0.02)
for a_ in ARGS:  # 2026-12-16 2차: key=value로 덮어쓰기(예: it=60 maxmove=0.015 xlo=0.08)
    if "=" in a_: k_, v_ = a_.split("=", 1); P[k_] = type(P[k_])(float(v_)) if k_ in P else float(v_)
LOG = {"params": P}
arm, body, hilt = rf.load_src()
co = rc.setup_scene((700, 900)); rf.clear_pose(arm)
SPECS = [((0.22, 0, 1.47), 90, 10, 0.55), ((0.22, 0, 1.47), 30, 30, 0.55), ((-0.22, 0, 1.47), 270, 10, 0.55), ((0, 0, 1.45), 180, 20, 0.9)]
rc.views(co, [body, hilt], f"{REN}/shoulder_before.png", SPECS, False)
Mw = body.matrix_world; Mi = Mw.inverted()
bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
W = np.array([tuple(Mw @ v.co) for v in bm.verts])
inreg = (np.abs(W[:, 0]) > P["xlo"]) & (np.abs(W[:, 0]) < P["xhi"]) & (W[:, 2] > P["zlo"]) & (W[:, 2] < P["zhi"])
# 같은 자리(0.5mm) 정점 묶기: 이 모델은 UV 조각마다 정점이 갈라져 있어, 짝을 따로 움직이면 틈(구멍)이 생긴다(시험 3)
from mathutils.kdtree import KDTree
kd = KDTree(len(W))
for i_, p_ in enumerate(W): kd.insert(p_, i_)
kd.balance()
rep = np.arange(len(W))
for i_ in range(len(W)):
    if rep[i_] != i_: continue
    for (_, j_, _) in kd.find_range(W[i_], 0.0005):
        if j_ > i_ and rep[j_] == j_: rep[j_] = i_
# 묶은 뒤 모서리마다 붙은 면 수를 세어, 1장뿐인 모서리 = 진짜 자락 끝
from collections import defaultdict
ecount = defaultdict(int)
for f in bm.faces:
    vs = [rep[v.index] for v in f.verts]
    for a_, b_ in zip(vs, vs[1:] + vs[:1]):
        if a_ != b_: ecount[(min(a_, b_), max(a_, b_))] += 1
# 시험 6: 봉합하면 어깨 범위에 열린 끝이 없다(0개) → 찢긴 듯한 모양은 겉면의 잔 구김이다.
# 묶은 정점 그래프 위에서 겉면 전체를 타우빈 다듬기, 범위 가장자리 3cm는 서서히 약하게.
nb = defaultdict(set)
for (a_, b_) in ecount: nb[a_].add(b_); nb[b_].add(a_)
reps = np.array(sorted(set(int(r) for r in rep[inreg])))
ax = np.abs(W[:, 0])
edge = np.minimum.reduce([ax - P["xlo"], P["xhi"] - ax, W[:, 2] - P["zlo"], P["zhi"] - W[:, 2]])
wgt = np.clip(edge / 0.03, 0, 1)
LOG["surface_verts"] = int(len(reps))
nbl = {int(i): np.array(sorted(nb[i])) for i in reps if len(nb[i]) >= 3}
def rough(X):
    return float(np.mean([np.linalg.norm(X[i] - X[n_].mean(0)) for i, n_ in nbl.items()]))
LOG["rough_before_mm"] = rough(W) * 1000
X = W.copy()
for it in range(P["it"]):
    f = P["k"] if it % 2 == 0 else P["mu"]
    Y = X.copy()
    for i, n_ in nbl.items():
        Y[i] = X[i] + f * wgt[i] * (X[n_].mean(0) - X[i])
    X = Y
# 2026-12-16 3차(band=1): 보호대(어두운 회색)와 도포(파랑)가 만나는 띠만 강하게 다듬는다.
# 2차(범위 전체 약하게)로는 게임 근접 사진에서 보호대 윗선이 구겨진 띠로 남았다. 띠는 텍스처 색으로 고른다
# (재질이 하나라 색으로만 나뉨: 도포 파랑−빨강 ≥ 0.07, 보호대 < 0.04 — 어깨 범위 색 분포로 확인).
if P["band"] > 0:
    im = None
    for m_ in body.data.materials:
        if m_ and m_.use_nodes:
            for nd in m_.node_tree.nodes:
                if nd.type == 'TEX_IMAGE' and nd.image and "base_color" in os.path.basename(nd.image.filepath): im = nd.image
    if im is None:
        im = bpy.data.images.load(EXP + "/textures/ghost7_base_color.png")
    tw, th = im.size; px = np.array(im.pixels[:]).reshape(th, tw, 4)
    uvv = np.zeros((len(W), 2)); cn = np.zeros(len(W)); uvl = body.data.uv_layers.active.data
    for l in body.data.loops: uvv[l.vertex_index] += uvl[l.index].uv; cn[l.vertex_index] += 1
    uvv /= np.maximum(cn, 1)[:, None]
    Cc = px[np.clip((uvv[:, 1] * th).astype(int), 0, th - 1), np.clip((uvv[:, 0] * tw).astype(int), 0, tw - 1), :3]
    bl = Cc[:, 2] - Cc[:, 0]
    pad = np.where(inreg & (bl < 0.04))[0]; coat = np.where(inreg & (bl >= 0.07))[0]
    kp = KDTree(len(pad)); [kp.insert(W[i], j) for j, i in enumerate(pad)]; kp.balance()
    kc = KDTree(len(coat)); [kc.insert(W[i], j) for j, i in enumerate(coat)]; kc.balance()
    bw_ = np.zeros(len(W))
    for i in reps:
        dp = kp.find(X[i])[2]; dc = kc.find(X[i])[2]
        dd = max(dp, dc)  # 두 쪽 모두에 가까울수록 띠 한가운데
        bw_[i] = np.clip(1.0 - (dd - P["bandw"]) / 0.015, 0, 1) * wgt[i]
    LOG["band_verts"] = int((bw_ > 0.5).sum())
    # 텍스처 손질용: 띠 면(세 꼭짓점 모두 띠)의 UV 삼각형을 저장 → shoulder_band_tex.py
    tri_uv = []
    for poly in body.data.polygons:
        if all(bw_[rep[vi]] > 0.5 for vi in poly.vertices):
            L = [uvl[li].uv[:] for li in poly.loop_indices]
            for t_ in range(1, len(L) - 1): tri_uv.append([L[0], L[t_], L[t_ + 1]])
    np.save(WORK + "/shoulder_band_uv.npy", np.array(tri_uv, dtype=np.float32))
    LOG["band_tris"] = len(tri_uv)
    Xb = X.copy()
    for it in range(int(P["bandit"])):
        f = P["k"] if it % 2 == 0 else P["mu"]
        Y = Xb.copy()
        for i, n_ in nbl.items():
            if bw_[i] > 0: Y[i] = Xb[i] + f * bw_[i] * (Xb[n_].mean(0) - Xb[i])
        Xb = Y
    db = Xb - X; nb_ = np.linalg.norm(db, axis=1, keepdims=True)
    db = np.where(nb_ > P["bandmove"], db * P["bandmove"] / np.maximum(nb_, 1e-9), db)
    X = X + db
    P["maxmove"] = max(P["maxmove"], P["bandmove"] + 0.006)
d = X - W; n = np.linalg.norm(d, axis=1, keepdims=True)
d = np.where(n > P["maxmove"], d * P["maxmove"] / np.maximum(n, 1e-9), d)
LOG["rough_after_mm"] = rough(W + d) * 1000; LOG["max_move_mm"] = float(np.linalg.norm(d, axis=1).max() * 1000)
X = W + d[rep]                                         # 짝 정점은 대표 정점과 똑같이 움직인다
for v in bm.verts: v.co = Mi @ __import__("mathutils").Vector(X[v.index])
bm.to_mesh(body.data); body.data.update()
rc.views(co, [body, hilt], f"{REN}/shoulder_after.png", SPECS, False)
for pose in ("arms", "armsdown"):
    rc.set_pose(arm, pose) if hasattr(rc, "set_pose") else None
    rc.views(co, [body, hilt], f"{REN}/shoulder_{pose}.png", SPECS[:2] + SPECS[2:3], False)
rf.clear_pose(arm)
if "noexport" not in ARGS:
    for im in bpy.data.images:
        for key in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
            if os.path.basename(im.filepath).startswith(key): im.filepath = f"{EXP}/textures/{key}.png"
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    LOG["exported"] = EXP + "/ghost7_final.fbx"
json.dump(LOG, open(WORK + "/shoulder_edge_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))
