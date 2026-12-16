# 2026-12-16 GHOST-7: 허리 뒤에 가로로 누운 칼집(몸 메시 안 조각 + ghost7_sheathHilt)을 왼쪽 옆구리로 옮긴다.
# 사용자 지시 "도포 뒤에 일자로 검을 차는 게 아니라 옆구리 쪽으로 차는 게 맞다".
# 환도처럼 왼허리 띠에 걸고, 손잡이는 앞·위, 칼끝은 뒤·아래(약 30°). 오른손으로 뽑는다(찌를 때 StabProps가 손잡이를 숨긴다).
# 정점 수·순서·UV·재질은 그대로, 칼집 정점의 위치와 웨이트(Hips 100%)만 바꾼다.
# 입력은 항상 05_final_export/_robe3_backup_20261216/ghost7_final.fbx(도포 3차 결과) → 다시 돌려도 같은 결과.
# 사용: blender -b --factory-startup --python sheath_hip.py -- [noexport] [diag]
import bpy, os, sys, json, math, shutil, bmesh, numpy as np
from mathutils import Vector, Matrix
from mathutils.kdtree import KDTree
HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/"); sys.path.insert(0, HERE)
import robe_crouch_fix as rf
rc = rf.rc
EXP, WORK, REN = rc.EXP, rc.WORK, rc.REN
BK = EXP + "/_robe3_backup_20261216"
if not os.path.isfile(BK + "/ghost7_final.fbx"):
    os.makedirs(BK, exist_ok=True); shutil.copy2(EXP + "/ghost7_final.fbx", BK + "/ghost7_final.fbx")
rf.SRC = BK + "/ghost7_final.fbx"
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
LOG = {}
P = dict(guard=(0.0, -0.02, 1.10), down_deg=35.0, clear=0.012)   # 2026-12-16 시험 2회로 고른 값(0.035는 4cm 떠 보였다)
if os.environ.get("SHEATH_PARAMS"): P.update(json.load(open(os.environ["SHEATH_PARAMS"], encoding="utf-8")))

arm, body, hilt = rf.load_src()
Mw = body.matrix_world; Mi = Mw.inverted()
bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
W = np.array([tuple(Mw @ v.co) for v in bm.verts])
# 조각 나누기
comp = np.full(len(W), -1); cid = 0
for v in bm.verts:
    if comp[v.index] >= 0: continue
    st = [v]; comp[v.index] = cid
    while st:
        x = st.pop()
        for e in x.link_edges:
            y = e.other_vert(x)
            if comp[y.index] < 0: comp[y.index] = cid; st.append(y)
    cid += 1
box_lo, box_hi = np.array([-0.245, 0.07, 1.095]), np.array([0.075, 0.15, 1.20])
sel = np.zeros(len(W), bool)
for c in range(cid):
    idx = np.nonzero(comp == c)[0]; pts = W[idx]
    if (pts >= box_lo).all() and (pts <= box_hi).all(): sel[idx] = True
LOG["sheath_verts"] = int(sel.sum()); LOG["sheath_comps"] = int(len(set(comp[sel])))
S = W[sel]; LOG["sheath_box"] = [S.min(0).round(3).tolist(), S.max(0).round(3).tolist()]
HW = np.array([tuple(hilt.matrix_world @ v.co) for v in hilt.data.vertices])
# 옛 축: 칼끝(-X) → 손잡이 끝(+X). 코등이(guard) = 손잡이 조각의 -X 끝
yz = np.concatenate([S, HW])[:, 1:].mean(0)
g0 = Vector((HW[:, 0].min(), yz[0], yz[1]))
a0, up0 = Vector((-1, 0, 0)), Vector((0, 0, 1)); s0 = a0.cross(up0)
B0 = Matrix((a0, s0, up0)).transposed()
dn = math.radians(P["down_deg"])
a1 = Vector((0.0, math.cos(dn), -math.sin(dn))).normalized()     # 칼끝 방향: 뒤(+Y)·아래
up1 = (Vector((0, 0, 1)) - a1 * a1.dot(Vector((0, 0, 1)))).normalized(); s1 = a1.cross(up1)
R = Matrix((a1, s1, up1)).transposed() @ B0.inverted()
# 몸 밖으로: 칼 전체가 몸 정점(칼집 제외)에서 clear 이상 떨어지도록 x를 바깥(+X, 왼쪽)으로 민다
others = W[~sel]; kd = KDTree(len(others))
for i, p in enumerate(others): kd.insert(p, i)
kd.balance()
def place(gx):
    g1 = Vector((gx, P["guard"][1], P["guard"][2]))
    f = lambda p: tuple(R @ (Vector(p) - g0) + g1)
    return np.array([f(p) for p in S]), np.array([f(p) for p in HW])
gx = 0.15
for it in range(60):
    nS, nH = place(gx)
    dmin = min(kd.find(Vector(p))[2] for p in np.concatenate([nS, nH])[::3])
    if dmin >= P["clear"]: break
    gx += 0.005
LOG["guard_x"] = round(gx, 3); LOG["min_clear"] = round(dmin, 3)
nS, nH = place(gx)
LOG["new_box"] = [np.concatenate([nS, nH]).min(0).round(3).tolist(), np.concatenate([nS, nH]).max(0).round(3).tolist()]
if "diag" not in ARGS:
    ids = np.nonzero(sel)[0]
    for k, i in enumerate(ids): body.data.vertices[i].co = Mi @ Vector(nS[k])
    Hi = hilt.matrix_world.inverted()
    for k, v in enumerate(hilt.data.vertices): v.co = Hi @ Vector(nH[k])
    # 웨이트: 골반(Hips)만 100%
    for ob, vids in ((body, ids.tolist()), (hilt, list(range(len(hilt.data.vertices))))):
        hg = ob.vertex_groups.get("Hips") or ob.vertex_groups.new(name="Hips")
        for g in ob.vertex_groups:
            if g != hg: g.remove(vids)
        hg.add(vids, 1.0, 'REPLACE')
    body.data.update(); hilt.data.update()
# 렌더
co = rc.setup_scene((700, 900))
rf.clear_pose(arm)
tag = "diag_" if "diag" in ARGS else ""
rc.views(co, [body, hilt], f"{REN}/sheath_{tag}rest.png", [((0, 0, 1.0), az, 8, 1.6) for az in (0, 90, 180, 40)], False)
for pose in ("run", "walk", "crouch", "crouchgame", "sit"):
    rf.apply_pose(arm, pose)
    h = arm.matrix_world @ arm.pose.bones["Hips"].head
    rc.views(co, [body, hilt], f"{REN}/sheath_{tag}{pose}.png", [((h.x, h.y, h.z - 0.15), az, 6, 1.5) for az in (90, 0, 180, 40)], False)
rf.clear_pose(arm)
if "diag" not in ARGS and "noexport" not in ARGS:
    for im in bpy.data.images:
        for key in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
            if os.path.basename(im.filepath).startswith(key): im.filepath = f"{EXP}/textures/{key}.png"
    COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                  armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_sheath_work.blend")
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm, body, hilt): o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
    LOG["exported"] = EXP + "/ghost7_final.fbx"
json.dump(LOG, open(WORK + "/sheath_hip_log.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("##LOG", json.dumps(LOG, ensure_ascii=False))
