# 조립: 몸 자르기 + 새 부품(후드·머리목·얼굴판·칼라) + 목 잇기 → (선택) 미리보기 렌더 / 저장
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector, Matrix
from mathutils.kdtree import KDTree
a = sys.argv[sys.argv.index('--')+1:]; FBX, PARTS, OUT = a[0], a[1], a[2]; OPTS = a[3:]
HERE = os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])); sys.path.insert(0, HERE)
from common import *; from cutlib import *
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX); sc = bpy.context.scene
arm = next(o for o in sc.objects if o.type == 'ARMATURE')
body = next(o for o in sc.objects if o.type == 'MESH' and o.name.endswith("LOD0") and "hand" not in o.name.lower())
cut_body(body); ring = boundary_loop(body)[0]
R = np.array(ring); rel = R[:, :2] - [X0, AXY]; RTH = np.arctan2(rel[:, 0], -rel[:, 1]); o_ = np.argsort(RTH); R = R[o_]; RTH = RTH[o_]
D = np.load(PARTS)
TARGET = dict(hood=8000, hoodblob=12000, headneck=3800, platesurf=5200, collar=1500)
def lscut(bm, f):
    """정점 함수 f의 0 등고선으로 면을 자르고 f>0 쪽을 지움"""
    F = {v: f(v.co) for v in bm.verts}; new = set()
    for e in list(bm.edges):
        a_, b_ = e.verts; fa, fb = F[a_], F[b_]
        if (fa < 0) != (fb < 0):
            t = fa / (fa - fb)
            if 0.03 < t < 0.97:
                ne, nv = bmesh.utils.edge_split(e, a_, t); F[nv] = 0.0; new.add(nv)
            else:
                v = a_ if t <= 0.03 else b_; F[v] = 0.0; new.add(v)
    for fc in list(bm.faces):
        vs = [v for v in fc.verts if v in new]
        if len(vs) >= 2:
            try: bmesh.ops.connect_verts(bm, verts=vs[:2])
            except Exception: pass
    dl = [fc for fc in bm.faces if any(F.get(v, 0) > 1e-9 for v in fc.verts)]
    bmesh.ops.delete(bm, geom=dl, context='FACES'); bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
def plate_f(co):
    u = abs(co.x - X0) / 0.061; w = abs(co.z - 1.637) / 0.069
    r_ = (u ** 3.2 + w ** 3.2) ** (1 / 3.2) - 1.0
    return max(r_ * 0.06, co.y + 0.030)
def keep_big(bm, frac=0.02):
    comps = []; seen = set()
    for f in bm.faces:
        if f in seen: continue
        st = [f]; comp = []; seen.add(f)
        while st:
            g = st.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st.append(h)
        comps.append(comp)
    n = sum(len(c) for c in comps); dl = [f for c in comps if len(c) < frac * n for f in c]
    bmesh.ops.delete(bm, geom=dl, context='FACES'); bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    return len(comps)
def tri_bad(bm):
    bad = 0
    for f in bm.faces:
        vs = [v.co for v in f.verts]
        if len(vs) != 3: continue
        a_ = (vs[1]-vs[0]).angle(vs[2]-vs[0], 0); b_ = (vs[0]-vs[1]).angle(vs[2]-vs[1], 0); c_ = math.pi - a_ - b_
        bad += min(a_, b_, c_) < math.radians(12)
    return bad, len(bm.faces)
def clean_tris(me):
    bm = bmesh.new(); bm.from_mesh(me); b0 = tri_bad(bm)
    for it in range(3):
        bmesh.ops.dissolve_degenerate(bm, dist=0.0002, edges=bm.edges[:])
        L = sorted(e.calc_length() for e in bm.edges); med = L[len(L) // 2]
        bm.normal_update()
        def flat_v(v, lim=0.9):
            return all(f.normal.dot(v.normal) > lim for f in v.link_faces)
        short = [e for e in bm.edges if e.calc_length() < 0.33 * med and not e.is_boundary and all(not v.is_boundary and flat_v(v) for v in e.verts)
                 and len(e.link_faces) == 2 and e.link_faces[0].normal.dot(e.link_faces[1].normal) > 0.9]
        seen = set(); pick = []
        for e in short:
            if e.verts[0] in seen or e.verts[1] in seen: continue
            pick.append(e); seen.update(e.verts); seen.update(n_ for v in e.verts for n_ in (l.other_vert(v) for l in v.link_edges))
        if pick: bmesh.ops.collapse(bm, edges=pick, uvs=False)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
        bm.normal_update()
        fe = [e for e in bm.edges if not e.is_boundary and len(e.link_faces) == 2 and e.link_faces[0].normal.dot(e.link_faces[1].normal) > 0.97
              and all(flat_v(v, 0.9) for v in e.verts)]
        bmesh.ops.beautify_fill(bm, faces=list({f for e in fe for f in e.link_faces}), edges=fe)
        # 정점 위치 고르기(접평면 안에서만)
        bm.normal_update()
        for v in bm.verts:
            if v.is_boundary or not v.link_edges or not flat_v(v, 0.93): continue
            c = sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges); d = c - v.co
            v.co += (d - v.normal * d.dot(v.normal)) * 0.3
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    b1 = tri_bad(bm); bm.to_mesh(me); bm.free(); return b0, b1
parts = {}
for name in [n_ for n_ in ("hood", "hoodblob", "headneck", "collar", "platesurf") if n_ in np.load(PARTS).files or n_ + "_v" in np.load(PARTS).files]:
    V = D[name + "_v"]; F = D[name + "_f"]
    me = bpy.data.meshes.new("new_" + name); me.from_pydata(V.tolist(), [], F.tolist()); me.update()
    ob = bpy.data.objects.new("new_" + name, me); sc.collection.objects.link(ob)
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00015); nc = keep_big(bm)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    # 줄이기
    bpy.context.view_layer.objects.active = ob
    md = ob.modifiers.new("dec", 'DECIMATE'); md.ratio = min(1.0, TARGET[name] / max(1, len(me.polygons))); md.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier="dec")
    print("CLEAN", name, *clean_tris(me))
    sm = ob.modifiers.new("sm", 'SMOOTH'); sm.factor = 0.5; sm.iterations = 2 if name != "platesurf" else 6
    bpy.ops.object.modifier_apply(modifier="sm")
    for p in me.polygons: p.use_smooth = True
    parts[name] = ob
    if name == "platesurf":   # 얼굴판: 바깥면 등위면에서 얼굴 영역을 오려 안쪽으로 두께
        bm = bmesh.new(); bm.from_mesh(me); lscut(bm, plate_f); bm.to_mesh(me); bm.free()
        so = ob.modifiers.new("sol", 'SOLIDIFY'); so.thickness = 0.0024; so.offset = -1.0; so.use_even_offset = True; so.use_rim = True
        bpy.ops.object.modifier_apply(modifier="sol")
        bv = ob.modifiers.new("bev", 'BEVEL'); bv.width = 0.0009; bv.segments = 2; bv.limit_method = 'ANGLE'; bv.angle_limit = math.radians(50)
        bpy.ops.object.modifier_apply(modifier="bev")
        for p in me.polygons: p.use_smooth = True
        ob.name = "new_plate"; parts["plate"] = parts.pop("platesurf"); print("PART plate tris", len(me.polygons))
    print("PART", name, "comps", nc, "tris", len(me.polygons))
# ---- 후드 한 겹: 트임 안·아랫단 아래·몸통 가까이를 오려 냄 → 경계 따라 말린 단(관)
def smin_(a_, b_, k):
    h = max(0.0, min(1.0, 0.5 + 0.5 * (b_ - a_) / k)); return b_ * (1 - h) + a_ * h - k * h * (1 - h)
def openf(p):
    x, y, z = p; u = abs(x - X0) / 0.074; w = abs(z - 1.640) / 0.085
    up = ((u ** 2.2 + w ** 2.2) ** (1 / 2.2) - 1.0) * 0.074
    vx = abs(x - X0); vz = z - 1.515; tri = max(vx - 0.62 * vz, -vz) * 0.85
    o = smin_(up, max(tri, z - 1.66), 0.022); return -smin_(-o, -(y - 0.0), 0.03)
from mathutils.bvhtree import BVHTree as _BVH
_bme = body.data; _bme.calc_loop_triangles(); _bmw = body.matrix_world; _bco = [_bmw @ v.co for v in _bme.vertices]
_bvh = _BVH.FromPolygons([tuple(c) for c in _bco], [tuple(t.vertices) for t in _bme.loop_triangles], all_triangles=True)
def dts(p):
    loc, nrm, idx, d = _bvh.find_nearest(p)
    if loc is None: return 1.0
    return d if (p - loc).dot(nrm) >= 0 else -d
def ringz(th): return float(np.interp(th, RTH, R[:, 2], period=2*np.pi))
def hood_f(co):   # >0 이면 지움
    p = Vector(co); th = math.atan2(p.x - X0, -(p.y - AXY))
    return max(-openf(p), (ringz(th) - 0.062) - p.z, 0.0045 - dts(p))
if "hoodblob" in parts:
    hb = parts.pop("hoodblob"); bm = bmesh.new(); bm.from_mesh(hb.data); lscut(bm, hood_f); keep_big(bm, 0.05)
    # 경계 고리(트임+아랫단이 하나로 이어질 수 있음)
    bnd = [e for e in bm.edges if e.is_boundary]; adj = {}
    for e in bnd:
        p_, q_ = e.verts; adj.setdefault(p_, []).append(q_); adj.setdefault(q_, []).append(p_)
    loops_ = []; seen = set()
    for s0 in adj:
        if s0 in seen: continue
        lp = [s0]; seen.add(s0); prev = None; cur = s0
        while True:
            nx = [n_ for n_ in adj[cur] if n_ is not prev and n_ not in seen]
            if not nx: break
            prev, cur = cur, nx[0]; lp.append(cur); seen.add(cur)
        loops_.append([(v.co.copy(), v.normal.copy()) for v in lp])
    bm.to_mesh(hb.data); bm.free(); hb.data.update()
    for p in hb.data.polygons: p.use_smooth = True
    hb.name = "new_hood"; parts["hood"] = hb
    print("HOOD single-layer tris", len(hb.data.polygons), "boundary loops", [len(l) for l in loops_])
    # 말린 단: 고리를 3mm 간격으로 다시 뽑아 원 단면을 쓸어 만든 관
    tm = bpy.data.meshes.new("new_rim"); tb = bmesh.new()
    for lp in loops_:
        if len(lp) < 12: continue
        P = [c for c, n in lp]; NN = [n for c, n in lp]
        L = [0.0]
        for i in range(1, len(P) + 1): L.append(L[-1] + (P[i % len(P)] - P[i - 1]).length)
        tot = L[-1]; K = max(12, int(tot / 0.003)); pts = []; nrs = []; j = 0
        for k in range(K):
            sd = tot * k / K
            while L[j + 1] < sd: j += 1
            t = (sd - L[j]) / max(L[j + 1] - L[j], 1e-9); a0, a1 = P[j], P[(j + 1) % len(P)]
            pts.append(a0.lerp(a1, t)); nrs.append(NN[j].lerp(NN[(j + 1) % len(P)], t).normalized())
        # 위치 살짝 매끈하게
        for it in range(3):
            pts = [(pts[i - 1] + pts[i] * 2 + pts[(i + 1) % K]) / 4 for i in range(K)]
        S = 8; rings = []
        for k in range(K):
            T = (pts[(k + 1) % K] - pts[k - 1]).normalized(); N1 = (nrs[k] - T * nrs[k].dot(T)).normalized(); N2 = T.cross(N1)
            rad = 0.0034 if pts[k].z > 1.53 or openf(pts[k]) < 0.02 else 0.0024
            rings.append([tb.verts.new(pts[k] + (N1 * math.cos(2 * math.pi * a / S) + N2 * math.sin(2 * math.pi * a / S)) * rad) for a in range(S)])
        for k in range(K):
            r0, r1 = rings[k], rings[(k + 1) % K]
            for a in range(S):
                try: tb.faces.new((r0[a], r0[(a + 1) % S], r1[(a + 1) % S], r1[a]))
                except ValueError: pass
    bmesh.ops.recalc_face_normals(tb, faces=tb.faces); tb.to_mesh(tm); tb.free()
    for p in tm.polygons: p.use_smooth = True
    to_ = bpy.data.objects.new("new_rim", tm); sc.collection.objects.link(to_); parts["rim"] = to_
    print("RIM tris", len(tm.polygons))
# ---- 머리목 아래 뚜껑 지우고 목 고리 → 몸 고리까지 잇기
hn = parts["headneck"]; me = hn.data; bm = bmesh.new(); bm.from_mesh(me)
LS = bm.verts.layers.float.new('lofts')
for v in bm.verts: v[LS] = 1.0
cap_f = [f for f in bm.faces if f.calc_center_median().z < 1.5885 and f.normal.z < -0.7]
bmesh.ops.delete(bm, geom=cap_f, context='FACES'); bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bnd = [e for e in bm.edges if e.is_boundary]
adj = {}
for e in bnd:
    p_, q_ = e.verts; adj.setdefault(p_, []).append(q_); adj.setdefault(q_, []).append(p_)
start = min(adj, key=lambda v: v.co.z); loop = [start]; prev = None; cur = start
while True:
    nx = [n for n in adj[cur] if n is not prev and n not in loop]
    if not nx: break
    prev, cur = cur, nx[0]; loop.append(cur)
th = [math.atan2(v.co.x - X0, -(v.co.y - AXY)) for v in loop]
if (th[1] - th[0] + math.pi) % (2*math.pi) - math.pi < 0: loop.reverse(); th.reverse()
print("NECKLOOP", len(loop), "z", round(min(v.co.z for v in loop), 4), round(max(v.co.z for v in loop), 4))
def ringpt(t):
    x = np.interp(t, RTH, R[:, 0], period=2*np.pi); y = np.interp(t, RTH, R[:, 1], period=2*np.pi); z = np.interp(t, RTH, R[:, 2], period=2*np.pi)
    return Vector((x, y, z))
# 몸 표면 법선(고리 근처) — 목 쪽(안쪽)으로 표면을 따라 들어가는 접선
bkd = KDTree(len(body.data.vertices)); bmw = body.matrix_world
for i, v in enumerate(body.data.vertices): bkd.insert(bmw @ v.co, i)
bkd.balance()
M = 9; rows = [loop]
A_ = [ringpt(t) for t in th]
for k in range(M - 1, 0, -1):
    s = k / M; row = []
    for j, v in enumerate(loop):
        B = v.co.copy(); A = A_[j]
        _, idx, _ = bkd.find(A); nA = (bmw.to_3x3() @ body.data.vertices[idx].normal).normalized()
        d = B - A; TA = (d - nA * d.dot(nA)); TA = TA.normalized() * d.length * 1.1
        TB = Vector((0, 0, 1)) * d.length * 0.9
        h00 = 2*s**3 - 3*s**2 + 1; h10 = s**3 - 2*s**2 + s; h01 = -2*s**3 + 3*s**2; h11 = s**3 - s**2
        P = A * h00 + TA * h10 + B * h01 + TB * h11
        nv_ = bm.verts.new(P); nv_[LS] = s; row.append(nv_)
    rows.append(row)
rr_ = [bm.verts.new(A + Vector((0, 0, 0.0006))) for A in A_]
for v in rr_: v[LS] = 0.0
rows.append(rr_)
n = len(loop)
for r in range(len(rows) - 1):
    for j in range(n):
        a_, b_, c_, d_ = rows[r][j], rows[r][(j+1) % n], rows[r+1][(j+1) % n], rows[r+1][j]
        try: bm.faces.new((a_, d_, c_, b_))
        except ValueError: pass
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth = True
print("LOFT rows", len(rows), "tris now", len(me.polygons))
if "preview" in OPTS:
    cols = dict(hood=(0.30,0.32,0.36), headneck=(0.55,0.42,0.36), plate=(0.10,0.10,0.12), collar=(0.6,0.55,0.2))
    for o in sc.objects:
        if o.type == 'MESH':
            o.hide_render = not ("LOD0" in o.name or o.name.startswith("new_"))
    base = bpy.data.materials.new("b"); base.use_nodes = True; base.node_tree.nodes["Principled BSDF"].inputs['Base Color'].default_value = (0.5,0.5,0.52,1)
    for o in sc.objects:
        if o.type == 'MESH' and not o.name.startswith("new_"): o.data.materials.clear(); o.data.materials.append(base)
    for k, o in parts.items():
        m = bpy.data.materials.new(k); m.use_nodes = True; p = m.node_tree.nodes["Principled BSDF"]; p.inputs['Base Color'].default_value = cols[k] + (1,)
        p.inputs['Roughness'].default_value = 0.25 if k == "plate" else 0.7
        o.data.materials.clear(); o.data.materials.append(m)
    c = bpy.data.cameras.new("cam"); c.lens = 70; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
    for nm_, loc, en in (("key",(1.6,-2.2,2.4),260),("fill",(-2.0,-1.6,1.7),110),("rim",(-0.6,2.2,2.2),300)):
        L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 1.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
        lo.rotation_euler = (Vector((0,0,1.6)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
    wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.2,0.2,0.22,1)
    sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = sc.render.resolution_y = 600
    try: sc.view_settings.view_transform = 'AgX'
    except TypeError: pass
    os.makedirs(OUT, exist_ok=True)
    for nm_, loc, tgt in (("front",(0,-1.0,1.66),(0,0,1.64)),("q_left",(0.7,-0.75,1.68),(0,-0.02,1.64)),("side",(1.0,0.0,1.66),(0,0,1.64)),("back",(0.3,1.0,1.7),(0,0,1.6)),("below",(0.0,-0.75,1.40),(0,-0.03,1.62)),("full",(0.6,-2.2,1.3),(0,0,1.25))):
        cam.location = Vector(loc); cam.rotation_euler = (Vector(tgt) - cam.location).to_track_quat('-Z','Y').to_euler()
        sc.render.filepath = os.path.join(OUT, nm_ + ".png"); bpy.ops.render.render(write_still=True)
if "save" in OPTS:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "assembled.blend"))
if "final" in OPTS:
    exec(open(os.path.join(HERE, "finalize.py"), encoding="utf-8").read())
