# Blender: 기존 몸 메시를 매끈한 곡면(목선 위 원기둥)으로 자르고 안쪽을 지움 → 경계 고리 반환
import bmesh, math
from mathutils import Vector
from common import X0, AXY, zneck, theta
def cutf(p):
    x, y, z = p; th = theta(x, y); zn = zneck(th); rho = math.hypot(x - X0, y - AXY)
    if abs(x - X0) > 0.24: return 1.0
    rc = 0.105 + 1.2 * max(0.0, z - zn - 0.02) + 6.0 * max(0.0, z - 1.575)
    a_ = zn - z; b_ = rho - rc                    # 둘 다 음수면 안쪽(지움)
    k = 0.006; h = max(0.0, min(1.0, 0.5 + 0.5 * (b_ - a_) / k))   # 부드러운 max
    return b_ * h + a_ * (1 - h) + k * h * (1 - h)
def cut_body(obj):
    mw = obj.matrix_world; inv = mw.inverted(); me = obj.data
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
    F = {v: cutf(tuple(mw @ v.co)) for v in bm.verts}
    new = []
    for e in list(bm.edges):
        a_, b_ = e.verts; fa, fb = F[a_], F[b_]
        if (fa < 0) != (fb < 0) and abs(fa - fb) > 1e-9:
            t = fa / (fa - fb)
            if 0.02 < t < 0.98:
                ne, nv = bmesh.utils.edge_split(e, a_, t); F[nv] = 0.0; new.append(nv)
            else:
                v = a_ if t <= 0.02 else b_; F[v] = 0.0; new.append(v)
    newset = set(new)
    for f in list(bm.faces):
        vs = [v for v in f.verts if v in newset]
        if len(vs) >= 2:
            try: bmesh.ops.connect_verts(bm, verts=vs[:2])
            except Exception: pass
    dl = [f for f in bm.faces if sum(F.get(v, cutf(tuple(mw @ v.co))) for v in f.verts) / len(f.verts) < -1e-6 and all(F.get(v, 1) <= 1e-6 for v in f.verts)]
    bmesh.ops.delete(bm, geom=dl, context='FACES')
    loose = [v for v in bm.verts if not v.link_faces]; bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bm.to_mesh(me); bm.free(); me.update()
    return len(dl)
def boundary_loop(obj, near=0.25):
    """목 둘레 경계 고리(가장 긴 것)를 순서대로"""
    mw = obj.matrix_world; me = obj.data
    bm = bmesh.new(); bm.from_mesh(me)
    be = [e for e in bm.edges if e.is_boundary and all(abs((mw @ v.co).x - X0) < near and (mw @ v.co).z > 1.40 for v in e.verts)]
    adj = {}
    for e in be:
        a_, b_ = e.verts; adj.setdefault(a_, []).append(b_); adj.setdefault(b_, []).append(a_)
    seen = set(); loops = []
    for s in adj:
        if s in seen: continue
        loop = [s]; seen.add(s); prev = None; cur = s
        while True:
            nx = [n for n in adj[cur] if n is not prev and n not in seen]
            if not nx: break
            prev, cur = cur, nx[0]; loop.append(cur); seen.add(cur)
        loops.append([tuple(mw @ v.co) for v in loop])
    bm.free()
    loops.sort(key=len, reverse=True)
    return loops
