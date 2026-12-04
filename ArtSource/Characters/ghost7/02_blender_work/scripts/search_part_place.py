# 5차: 등 팩·허리 포드를 놓을 자리를 모든 애니메이션 클립의 모든 프레임에서 시험해 고른다(겹침 0인 자리 중 원래 자리에 가까운 것).
# 사용: blender -b --factory-startup --python search_part_place.py -- [<blend>] [<out.json>]
# 각 후보는 뼈(포드=Hips, 팩=Spine2)에 붙은 상자로 근사하고, 휴지 자세에서 몸 밖인 겉면 표본점이 프레임마다 몸 안(홀짝 검사)으로 들어간 최대 깊이를 잰다.
import bpy, bmesh, sys, os, json, math, numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
blend = a[0] if a else WORK + "/ghost7_work.blend"
out = a[1] if len(a) > 1 else WORK + "/part_place_search.json"
CLIPS_ALL = ["Run", "CrouchWalk", "Roll", "JumpStab", "StandStab", "Walk", "Idle1", "Idle2", "CrouchKneelIdle"]
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene; arm = bpy.data.objects["Armature"]; o = bpy.data.objects["ghost7_LOD0"]; me = o.data
# 몸 면(부품 덩어리 제외)
gi = {g.index: g.name for g in o.vertex_groups}
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table(); dl = bm.verts.layers.deform.active
part = np.zeros(len(bm.verts), bool); seen = set()
for v0 in bm.verts:
    if v0.index in seen: continue
    comp = [v0]; seen.add(v0.index); st = [v0]
    while st:
        x = st.pop()
        for e in x.link_edges:
            y = e.other_vert(x)
            if y.index not in seen: seen.add(y.index); comp.append(y); st.append(y)
    if len(comp) < 4000 and all(len(v[dl]) == 1 and abs(list(v[dl].values())[0] - 1) < 1e-4 for v in comp):
        for v in comp: part[v.index] = True
bm.free()
body_polys = [list(p.vertices) for p in me.polygons if not part[p.vertices[0]]]
dg = bpy.context.evaluated_depsgraph_get()
def reset():
    if arm.animation_data: arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
def coords():
    ev = o.evaluated_get(dg); m = ev.to_mesh()
    c = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", c); ev.to_mesh_clear()
    return c.reshape(-1, 3)
DIRS = (Vector((0.0, 0.0, 1.0)), Vector((0.577, 0.577, 0.577)))
def inside(tree, p):
    for d in DIRS:
        n = 0; q = p.copy()
        for _ in range(40):
            hit = tree.ray_cast(q, d)
            if hit[0] is None: break
            n += 1; q = hit[0] + d * 1e-5
        if n % 2 == 0: return False
    return True
def depth(tree, p):
    loc, nrm, fi, dist = tree.find_nearest(p, 0.08)
    if loc is None: return 0.0
    if (p - loc).dot(nrm) < -0.0005 and inside(tree, p): return dist
    return 0.0
def box_points(M, x0, x1, hy, hz, n=4):
    """M 좌표계 상자(x: 바깥 방향 x0..x1, y: ±hy, z: ±hz)의 겉면 표본점(안쪽 면 x0 제외)"""
    pts = []
    g = np.linspace(-1, 1, n)
    for u in g:
        for v in g:
            pts.append((x1, u * hy, v * hz))
    for t in np.linspace(x0, x1, n):
        for u in g:
            pts += [(t, u * hy, hz), (t, u * hy, -hz), (t, hy, u * hz), (t, -hy, u * hz)]
    return [M @ Vector(p) for p in pts]
reset(); sc.frame_set(1); dg.update()
rest_tree = BVHTree.FromPolygons([tuple(x) for x in coords()], body_polys)
CANDS = []
# 포드 후보: 허리 둘레 방향 phi(0 = 몸 오른쪽 -X, +는 뒤쪽, -는 앞쪽) x 높이 z x 크기
for phi in (-20, 0, 20, 40, 60, 80):
    for z in (1.10, 1.14, 1.18, 1.22, 1.26):
        for sz in (1.0, 0.8):
            n = Vector((-math.cos(math.radians(phi)), math.sin(math.radians(phi)), 0))
            hit = rest_tree.ray_cast(Vector((0, -0.01, z)) + n * 0.6, -n)
            if hit[0] is None: continue
            up = Vector((0, 0, 1)); side = n.cross(up)
            base = hit[0] - n * 0.004
            M = Matrix(((n.x, side.x, 0, base.x), (n.y, side.y, 0, base.y), (n.z, side.z, 1, base.z), (0, 0, 0, 1)))
            w, h, d = 0.080 * sz, 0.098 * sz, 0.030
            CANDS.append(dict(kind="pod", bone="Hips", phi=phi, z=z, size=sz, base=list(base), n=list(n),
                              pts=box_points(M, 0.0, 0.012 + d + 0.006, w / 2 + 0.006, h / 2 + 0.006)))
# 팩 후보: 가운데 x, 높이 z, 폭 w (등 표면은 뒤에서 쏜 광선으로)
for cx in (0.07, 0.085, 0.10, 0.119):
    for cz in (1.42, 1.46, 1.50):
        for w in (0.105, 0.09):
            hit = rest_tree.ray_cast(Vector((cx, 0.6, cz)), Vector((0, -1, 0)))
            if hit[0] is None: continue
            y_in = hit[0].y - 0.006
            M = Matrix(((0, 1, 0, cx), (1, 0, 0, y_in), (0, 0, 1, cz), (0, 0, 0, 1))) @ Matrix.Rotation(math.radians(-6), 4, 'X')
            CANDS.append(dict(kind="pack", bone="Spine2", cx=cx, cz=cz, w=w, y_in=y_in,
                              pts=box_points(M, 0.0, 0.042 + 0.012, w / 2 + 0.004, 0.10 + 0.012)))
# 각 후보를 두 방식으로 시험: rigid(한 뼈) / skin(바닥 아래 몸 표면의 뼈 혼합 가중치를 부품 전체에 같은 값으로 - 거의 강체로 피부를 따라감)
restco = coords()
def surf_weights(p):
    loc, nrm, fi, dist = rest_tree.find_nearest(p)
    acc = {}
    for vi in body_polys[fi]:
        for g in me.vertices[vi].groups:
            nm = gi[g.group]
            if nm in BONES: acc[nm] = acc.get(nm, 0) + g.weight
    top = sorted(acc.items(), key=lambda t: -t[1])[:4]; s = sum(w for _, w in top)
    return {b: w / s for b, w in top}
for c in list(CANDS):
    c2 = dict(c); c2["mode"] = "skin"
    anchor = Vector(c["base"]) if c["kind"] == "pod" else Vector((c["cx"], c["y_in"] + 0.006, c["cz"]))
    c2["weights"] = surf_weights(anchor)
    c["mode"] = "rigid"; c["weights"] = {c["bone"]: 1.0}
    CANDS.append(c2)
# 휴지 자세에서 이미 몸 안인 점(받침이 묻힌 부분)은 뺀다
for c in CANDS:
    c["pts"] = [p for p in c["pts"] if depth(rest_tree, p) == 0.0]
print("candidates", len(CANDS), "pod", sum(c["kind"] == "pod" for c in CANDS), "pack", sum(c["kind"] == "pack" for c in CANDS))
worst = [0.0] * len(CANDS); where = [None] * len(CANDS)
for clip in CLIPS_ALL:
    path = f"{EXP}/ghost7@{clip}.fbx"
    if not os.path.exists(path): continue
    before = set(bpy.data.objects); acts0 = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=path)
    for ob in [x for x in bpy.data.objects if x not in before]: bpy.data.objects.remove(ob)
    act = [x for x in bpy.data.actions if x not in acts0][0]
    reset(); arm.animation_data_create(); arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    for f in range(f0, f1 + 1):
        sc.frame_set(f); dg.update()
        tree = BVHTree.FromPolygons([tuple(x) for x in coords()], body_polys)
        BM = {b: arm.matrix_world @ arm.pose.bones[b].matrix @ arm.data.bones[b].matrix_local.inverted() for b in BONES}
        for i, c in enumerate(CANDS):
            Mb = Matrix.Diagonal((0, 0, 0, 0))
            for b, w in c["weights"].items(): Mb = Mb + BM[b] * w
            for p in c["pts"]:
                dd = depth(tree, Mb @ p)
                if dd > worst[i]: worst[i] = dd; where[i] = (clip, f)
    print("CLIP", clip, f1 - f0 + 1)
    reset(); bpy.data.actions.remove(act)
res = []
for c, wv, wh in zip(CANDS, worst, where):
    r = {k: v for k, v in c.items() if k != "pts"}; r["max_mm"] = round(wv * 1000, 1); r["at"] = wh; res.append(r)
json.dump(res, open(out, "w"), indent=1, default=str)
for kind in ("pod", "pack"):
    for mode in ("rigid", "skin"):
        rs = sorted([r for r in res if r["kind"] == kind and r["mode"] == mode], key=lambda r: r["max_mm"])
        print("BEST", kind, mode, [(r.get("phi", r.get("cx")), r.get("z", r.get("cz")), r.get("size", r.get("w")), r["max_mm"], r["at"]) for r in rs[:8]])
print("SEARCH DONE")
