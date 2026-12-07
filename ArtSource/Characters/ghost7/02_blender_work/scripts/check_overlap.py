# 5차: 새 부품(등 팩·허리 포드·손)이 애니메이션 중 몸 메시 안으로 파고드는지 모든 클립·모든 프레임에서 수치로 검사한다.
# 사용: blender -b --factory-startup --python check_overlap.py -- [<blend>] [<out.json>] [<clip_dir>] [Clip,Clip,..]
# 방법: 클립(05_final_export/ghost7@*.fbx)의 동작을 작업본 뼈대에 걸고 프레임마다 LOD0을 변형해
#   몸(부품 아닌 면)으로 BVH를 만들고, 부품 꼭짓점의 부호 거리(가장 가까운 몸 면의 법선 쪽이 +)를 잰다.
#   휴지 자세에서 이미 몸 안에 있는 꼭짓점(팩·포드 받침, 손목 베어링 - 일부러 묻음)은 빼고,
#   휴지 자세에서 바깥(+1mm 이상)이던 꼭짓점이 몸 안으로 들어간 깊이만 "파고듦"으로 센다(5cm 넘게 떨어진 면은 무시).
import bpy, bmesh, sys, os, json, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
blend = a[0] if a else WORK + "/ghost7_work.blend"
out = a[1] if len(a) > 1 else WORK + "/overlap_log.json"
clip_dir = a[2] if len(a) > 2 else EXP   # 덮어쓰기 전 클립을 잴 때
CLIPS_ALL = ["Run", "CrouchWalk", "Roll", "JumpStab", "StandStab", "Walk", "Idle1", "Idle2", "CrouchKneelIdle"]
if len(a) > 3: CLIPS_ALL = a[3].split(",")   # 4번째 인자: 잴 클립 목록(쉼표)
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
arm = bpy.data.objects["Armature"]; o = bpy.data.objects["ghost7_LOD0"]; me = o.data
# 부품 꼭짓점: 몸과 떨어진 작은 덩어리 중 한 뼈에 100% 붙은 것(뼈 이름으로 부품 종류)
gi = {g.index: g.name for g in o.vertex_groups}
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table(); dl = bm.verts.layers.deform.active
part = np.zeros(len(bm.verts), np.int8)   # 0 몸, 1 팩, 2 포드, 3 손
seen = set()
for v0 in bm.verts:
    if v0.index in seen: continue
    comp = [v0]; seen.add(v0.index); st = [v0]
    while st:
        x = st.pop()
        for e in x.link_edges:
            y = e.other_vert(x)
            if y.index not in seen: seen.add(y.index); comp.append(y); st.append(y)
    if len(comp) >= 4000: continue
    names = {gi[list(v[dl].keys())[0]] for v in comp if len(v[dl]) == 1 and abs(list(v[dl].values())[0] - 1) < 1e-4}
    if len(names) == 1 and all(len(v[dl]) == 1 for v in comp):
        nm = names.pop(); k = {"Spine2": 1, "Hips": 2, "LeftHand": 3, "RightHand": 3}.get(nm, 0)
        for v in comp: part[v.index] = k
bm.free()
if "ghost7_part" in me.attributes:   # 5차 작업본: 부품 종류 속성(1 팩, 2 포드, 3 손)이 있으면 그걸 쓴다
    vals = [0] * len(me.vertices); me.attributes["ghost7_part"].data.foreach_get("value", vals)
    part = np.array(vals, np.int8)
body_faces = [p for p in me.polygons if not part[p.vertices[0]]]
body_poly_idx = [list(p.vertices) for p in body_faces]
PIDX = {k: np.nonzero(part == k)[0] for k in (1, 2, 3)}
print("parts verts", {k: len(v) for k, v in PIDX.items()})
dg = bpy.context.evaluated_depsgraph_get()
def coords():
    ev = o.evaluated_get(dg); m = ev.to_mesh()
    c = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", c); ev.to_mesh_clear()
    return c.reshape(-1, 3)
DIRS = (Vector((0.0, 0.0, 1.0)), Vector((0.577, 0.577, 0.577)))
def inside(tree, p):
    """광선 두 방향의 교차 횟수가 모두 홀수면 닫힌 몸 메시 안"""
    for d in DIRS:
        n = 0; q = p.copy()
        for _ in range(40):
            hit = tree.ray_cast(q, d)
            if hit[0] is None: break
            n += 1; q = hit[0] + d * 1e-5
        if n % 2 == 0: return False
    return True
def signed(cs):
    """부품 꼭짓점의 깊이: 몸 안이면 -(가장 가까운 면까지 거리), 아니면 +거리. 최근접 면 법선으로 후보만 고르고 홀짝 검사로 확정"""
    tree = BVHTree.FromPolygons([tuple(x) for x in cs], body_poly_idx)
    res = {}
    for k, idx in PIDX.items():
        d = np.full(len(idx), np.inf)
        for j, vi in enumerate(idx):
            p = Vector(cs[vi]); loc, nrm, fi, dist = tree.find_nearest(p, 0.05)
            if loc is None: continue
            s = (p - loc).dot(nrm)
            d[j] = -dist if (s < -0.0005 and inside(tree, p)) else dist
        res[k] = d
    return res
def reset():
    if arm.animation_data: arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
reset(); sc.frame_set(1); dg.update()
rest = signed(coords())
outside = {k: rest[k] > 0.001 for k in rest}
R = {}
for clip in CLIPS_ALL:
    path = f"{clip_dir}/ghost7@{clip}.fbx"
    if not os.path.exists(path): continue
    before = set(bpy.data.objects); acts0 = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=path)
    for ob in [x for x in bpy.data.objects if x not in before]:
        d = ob.data; bpy.data.objects.remove(ob)
    act = [x for x in bpy.data.actions if x not in acts0][0]
    reset(); arm.animation_data_create(); arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    worst = {k: (0.0, None) for k in PIDX}
    for f in range(f0, f1 + 1):
        sc.frame_set(f); dg.update()
        s = signed(coords())
        for k in PIDX:
            pen = np.where(outside[k] & np.isfinite(s[k]), -s[k], 0.0)
            m = float(pen.max()) if len(pen) else 0.0
            if m > worst[k][0]: worst[k] = (m, f)
    R[clip] = {("pack", "pod", "hands")[k - 1]: dict(max_mm=round(worst[k][0] * 1000, 1), frame=worst[k][1]) for k in PIDX}
    R[clip]["frames"] = f1 - f0 + 1
    print("CLIP", clip, R[clip])
    reset(); bpy.data.actions.remove(act)
json.dump(R, open(out, "w"), indent=1)
print("OVERLAP DONE", out)
