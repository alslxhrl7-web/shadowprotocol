# GHOST-7 robe rebuild (2026-12-27): stray triangles, sleeve hems (new ring mesh), back-shoulder crease, chest fin + new goreum (ribbon bow).
# blender -b --factory-startup -P robe_rebuild.py -- in.fbx out.fbx workdir [STRAY=1 SLEEVE=1 SHOULDER=1 KNOT=1]
import bpy, sys, json, bmesh, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc
A = sys.argv[sys.argv.index("--") + 1:]; SRC, DST, WORK = A[:3]
OPT = dict(STRAY=0, SLEEVE=1, SHOULDER=0, KNOT=1)
for a in A[3:]:
    k, v = a.split("=", 1); OPT[k] = float(v)
BT = "C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/Ghost7/Textures"
TS = 2048.0
# atlas rectangles (2K pixels, y from the top)
CL_X0, CL_X1, CL_Y0, CL_Y1 = 1058, 1188, 1408, 1774          # cloth swatch: 0.16 m x 0.45 m at 814 px/m
CL_W, CL_H = 0.16, 0.45
GO_X0, GO_X1, GO_Y0, GO_Y1 = 1862, 1952, 284, 498            # goreum ribbon band: 0.042 m across, 0.10 m per pass
GO_P = 0.10
DARK_UV = (2000 / TS, 1 - 330 / TS)
SW_X, SW_Z = (0.03, 0.19), (0.47, 0.92)                      # where the cloth swatch is sampled (front skirt, character's left)
REP = {}; SNAPN = {}
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=SRC)
arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; me = body.data
assert np.allclose(np.array(body.matrix_world), np.eye(4), atol=1e-6), "body matrix is not identity"
R5 = lambda p: (round(p[0] * 1e5), round(p[1] * 1e5), round(p[2] * 1e5))
# ---- remember every corner normal by (vertex position, face centre)
cn0 = np.array([c.vector[:] for c in me.corner_normals]); NKEY = {}; VKEY = {}
for p in me.polygons:
    fk = R5(p.center)
    for li in p.loop_indices:
        vk = R5(me.vertices[me.loops[li].vertex_index].co); NKEY[(vk, fk)] = cn0[li]; VKEY[vk] = VKEY.get(vk, 0) + cn0[li]
nV0 = len(me.vertices); nF0 = len(me.polygons)
bm = bmesh.new(); bm.from_mesh(me)
uvl = bm.loops.layers.uv.active; dvl = bm.verts.layers.deform.active; SHL = [bm.verts.layers.shape[k] for k in bm.verts.layers.shape.keys()]
gname = {g.index: g.name for g in body.vertex_groups}
def move(v, co):
    d = Vector(co) - v.co
    for L in SHL: v[L] = v[L] + d
    v.co = Vector(co)
def newvert(co, weights):
    v = bm.verts.new(Vector(co))
    for L in SHL: v[L] = v.co.copy()
    for g, w in weights.items(): v[dvl][g] = w
    return v
def wof(v): return dict(v[dvl].items())
def top4(acc):
    it = sorted(acc.items(), key=lambda kv: -kv[1])[:4]; s = sum(w for g, w in it) or 1.0; return {g: w / s for g, w in it if w / s > 1e-4}
MATI = [0]
def face(vs, uvs, hint=None, smooth=True):
    try: f = bm.faces.new(vs)
    except ValueError: return None
    f.material_index = MATI[0]; f.smooth = smooth
    for l, uv in zip(f.loops, uvs): l[uvl].uv = uv
    if hint is not None:
        f.normal_update(); h = hint(np.array(f.calc_center_median())) if callable(hint) else np.asarray(hint, float)
        if float(np.dot(np.array(f.normal), h)) < 0:
            f.normal_flip()
            # normal_flip keeps loop data attached to loops; nothing else to do
    return f
bone = lambda n: np.array(arm.matrix_world @ arm.pose.bones[n].head)

# ================================================================ cloth swatch sampling (from the untouched mesh)
img = bpy.data.images.load(BT + "/ghost7_base_color.png"); TW, TH = img.size; PX = np.array(img.pixels[:], np.float32).reshape(TH, TW, 4)[:, :, :3]
def fcol(f):
    u = np.mean([l[uvl].uv[:] for l in f.loops], axis=0); return PX[int(u[1] % 1 * TH) % TH, int(u[0] % 1 * TW) % TW]
bm0 = bm.copy(); bm0.faces.ensure_lookup_table(); bvh0 = BVHTree.FromBMesh(bm0); uvl0 = bm0.loops.layers.uv.active
SREC = dict(Left=(1058, 1188, 1408, 1774), Right=(1972, 2042, 1176, 1776)); PAD = 6; REP["swatch"] = {}

# ================================================================ 1. stray loose pieces
if OPT["STRAY"] > 0:
    seen = set(); kill = []; sizes = {}
    for v in bm.verts:
        if v in seen: continue
        st = [v]; seen.add(v); cc = [v]
        while st:
            x = st.pop()
            for e in x.link_edges:
                y = e.other_vert(x)
                if y not in seen: seen.add(y); st.append(y); cc.append(y)
        if len(cc) <= 8:
            ext = np.ptp(np.array([c.co[:] for c in cc]), axis=0).max()
            kill.extend(cc); sizes[len(cc)] = sizes.get(len(cc), 0) + 1
    REP["stray"] = dict(pieces=sum(sizes.values()), verts=len(kill), by_size=sizes)
    bmesh.ops.delete(bm, geom=kill, context='VERTS'); print("##STRAY", REP["stray"])

# ================================================================ 1b. thorns at the waist: a sliver strip in front and tiny loose bits by the left hip
if OPT.get("THORN", 1) > 0:
    seeds = set(); thin = []
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(c.x + 0.041) < 0.010 and c.y < -0.185 and 1.0 < c.z < 1.125:
            L = max(e.calc_length() for e in f.edges)
            if f.calc_area() / L ** 2 < 0.2 or L < 0.006: seeds.update(f.verts); thin.append(f)
    done = set(); kill = []; pcs = []
    for v0 in seeds:
        if v0 in done: continue
        st = [v0]; done.add(v0); cc = [v0]
        while st:
            x = st.pop()
            for e in x.link_edges:
                y = e.other_vert(x)
                if y not in done: done.add(y); st.append(y); cc.append(y)
        q = np.array([c_.co[:] for c_ in cc]); ext = np.ptp(q, axis=0)
        if len(cc) <= 150 and ext[0] < 0.03 and ext[1] < 0.03: kill.extend(cc); pcs.append((len(cc), np.round(q.min(0), 3).tolist(), np.round(q.max(0), 3).tolist()))
    nsl = len(kill); bmesh.ops.delete(bm, geom=kill, context='VERTS'); thin = [f for f in thin if f.is_valid]; nth = len(thin); bmesh.ops.delete(bm, geom=thin, context='FACES'); print("##NEEDLE pieces", len(pcs), "thin faces", nth)
    seen = set(); killv = []; npc = 0
    for v in bm.verts:
        if v in seen: continue
        st = [v]; seen.add(v); cc = [v]
        while st:
            x = st.pop()
            for e in x.link_edges:
                y = e.other_vert(x)
                if y not in seen: seen.add(y); st.append(y); cc.append(y)
        if len(cc) <= 8:
            m_ = np.mean([c_.co[:] for c_ in cc], axis=0)
            if (0.14 < m_[0] < 0.27 and -0.13 < m_[1] < 0.02 and 1.04 < m_[2] < 1.17) or not any(c_.link_faces for c_ in cc): killv.extend(cc); npc += 1
    bmesh.ops.delete(bm, geom=killv, context='VERTS'); REP["thorn"] = dict(sliver_faces=nsl, loose_pieces=npc, loose_verts=len(killv)); print("##THORN", REP["thorn"])

# ================================================================ 2. sleeve hems
TC, T_DEL, T_END = -0.060, 0.0135, 0.0140
HEM = [(0.000, 0.0), (0.006, 0.0), (0.013, 0.0), (0.022, 0.0), (0.032, 0.0), (0.0388, 0.0), (0.0400, -0.0011), (0.0412, 0.0), (0.050, 0.0), (0.058, 0.0), (0.0625, -0.0002),
       (0.0644, -0.0010), (0.0650, -0.0020), (0.0644, -0.0030), (0.0620, -0.0036), (0.050, -0.0036), (0.035, -0.0036), (0.020, -0.0036)]
def loops_of(edges):
    adj = {}
    for e in edges:
        a_, b_ = e.verts; adj.setdefault(a_, []).append(b_); adj.setdefault(b_, []).append(a_)
    out = []; used = set()
    for s in adj:
        if s in used: continue
        chain = [s]; used.add(s); cur = s
        while True:
            nx = [y for y in adj[cur] if y not in used]
            if not nx: break
            cur = nx[0]; used.add(cur); chain.append(cur)
        out.append((chain, len(adj[chain[0]]) == 2 and chain[-1] in adj[chain[0]]))
    return out
HEM = [(a_ * 1.12, b_) for a_, b_ in HEM]
def sleeve(side):
    sh, el = bone(side + "Arm"), bone(side + "ForeArm"); ax = (el - sh) / np.linalg.norm(el - sh)
    up = np.array([0, 0, 1.0]); up = up - ax * (up @ ax); up /= np.linalg.norm(up); fw = np.cross(ax, up)
    tr = lambda p: (float((np.array(p) - el) @ ax), float(np.linalg.norm((np.array(p) - el) - ax * ((np.array(p) - el) @ ax))))
    info = {}
    TB = 0.020
    def cut(tc, rmax):
        geom = set()
        for f in bm.faces:
            ts = [tr(v.co) for v in f.verts]
            if all(r < rmax for t, r in ts) and min(t for t, r in ts) < tc < max(t for t, r in ts) and f.calc_center_median().z > 1.15: geom.add(f)
        g2 = list(geom) + list({e for f in geom for e in f.edges}) + list({v for f in geom for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=g2, dist=1e-7, plane_co=Vector(el + ax * tc), plane_no=Vector(ax), clear_inner=False, clear_outer=False)
        return len(geom)
    info["bisected_faces"] = [cut(TC, 0.22)]
    # cache the original sleeve surface for weight transfer, then delete everything between the two cuts
    src = []; dele = []
    for f in bm.faces:
        c = np.array(f.calc_center_median()); t, r = tr(c)
        if r > 0.22 or t < TC - 0.09 or t > 0.05 or c[2] < 1.15: continue
        cap = abs(float(np.array(f.normal) @ ax)) > 0.7
        if t < T_DEL and not cap: src.append(([v.co.copy() for v in f.verts], [wof(v) for v in f.verts]))
        if t > TC + 1e-6:
            c3 = fcol(f); blue = c3[2] > 1.15 * c3[0] and c3[2] > 0.12; dark = float(c3.max()) < 0.13
            if all(TC - 1e-5 < tr(v.co)[0] < T_END for v in f.verts) or (t < 0.035 and blue and r > 0.045) or (t < 0.0135 and (dark or cap)): dele.append(f)
    offs = np.cumsum([0] + [len(cs) for cs, ws in src]).tolist()
    sbvh = BVHTree.FromPolygons([c for cs, ws in src for c in cs], [list(range(offs[i], offs[i + 1])) for i in range(len(src))])
    def wnear(p):
        loc, nrm, fi, dist = sbvh.find_nearest(Vector(p))
        cs, ws = src[fi]; bw = poly_3d_calc(cs, loc); acc = {}
        for w_, wd in zip(bw, ws):
            for g, x in wd.items(): acc[g] = acc.get(g, 0) + w_ * x
        return top4(acc)
    bmesh.ops.delete(bm, geom=dele, context='FACES'); info["deleted_faces"] = len(dele)
    loose = [v for v in bm.verts if not v.link_faces]; info["loose_removed"] = len(loose); bmesh.ops.delete(bm, geom=loose, context='VERTS')
    def ring(tc, rmax):
        vs = [v for v in bm.verts if abs(tr(v.co)[0] - tc) < 2e-4 and tr(v.co)[1] < rmax and v.co.z > 1.15]
        bmesh.ops.remove_doubles(bm, verts=vs, dist=4e-4)
        ee = [e for e in bm.edges if e.is_boundary and e.is_valid and all(abs(tr(v.co)[0] - tc) < 2e-4 and tr(v.co)[1] < rmax for v in e.verts)]
        return sorted(loops_of(ee), key=lambda L: -len(L[0]))
    LA = ring(TC, 0.22); info["loopsA"] = [(len(c), cl) for c, cl in LA]
    A_ = LA[0][0]; MATI[0] = A_[0].link_faces[0].material_index
    PA = np.array([v.co[:] for v in A_]); CA = PA.mean(0); q = PA - CA; rA = np.linalg.norm(q, axis=1); thA = np.arctan2(q @ up, q @ fw)
    if (np.unwrap(thA)[-1] - np.unwrap(thA)[0]) < 0: A_ = A_[::-1]; PA = PA[::-1]; q = q[::-1]; rA = rA[::-1]; thA = thA[::-1]
    k0 = int(np.argmin(np.abs(((thA - np.radians(-135) + np.pi) % (2 * np.pi)) - np.pi))); A_ = A_[k0:] + A_[:k0]      # UV seam at the lower back
    PA = np.array([v.co[:] for v in A_]); q = PA - CA; rA = np.linalg.norm(q, axis=1); thA = np.arctan2(q @ up, q @ fw)
    K = 3; Mx = np.stack([np.ones_like(thA)] + [f_(k * thA) for k in range(1, K + 1) for f_ in (np.cos, np.sin)], 1)
    # arc-length weighted fit (bisect vertices are unevenly spaced)
    seg = np.linalg.norm(np.roll(PA, -1, 0) - PA, axis=1); wA = 0.5 * (seg + np.roll(seg, 1)); coef = np.linalg.lstsq(Mx * wA[:, None], rA * wA, rcond=None)[0]; rS = Mx @ coef
    dirA = np.stack([np.cos(thA), np.sin(thA)], 1) @ np.stack([fw, up], 0)
    info["A"] = dict(n=len(A_), r_mean=float(rA.mean()), r_min=float(rA.min()), r_max=float(rA.max()), smooth_dev_max_mm=float(np.abs(rA - rS).max() * 1000), perimeter=float(seg.sum()))
    # hem rings
    arcc = np.concatenate([[0], np.cumsum(seg)])            # along the circumference (closed: arcc[-1] = perimeter)
    varc = np.concatenate([[0], np.cumsum([float(np.hypot(b[0] - a_[0], b[1] - a_[1])) for a_, b in zip(HEM[:-1], HEM[1:])])])
    X0, X1, Y0, Y1 = SREC[side]; VT = varc[-1]; per = arcc[-1]; W_ = X1 - X0; H_ = Y1 - Y0
    def huv(k, i): return ((X0 + varc[k] / VT * W_) / TS, 1 - (Y0 + arcc[i] / per * H_) / TS)
    # texture for the hem: the sleeve just before the cut, mirrored about the cut (so the pattern runs on without a jump)
    thU = np.unwrap(thA); thE = np.concatenate([thU, [thU[0] + 2 * np.pi]]); SU = np.full((H_ + 2 * PAD, W_ + 2 * PAD, 2), np.nan, np.float32); miss = 0
    for j in range(-PAD, H_ + PAD):
        th = np.interp(((j + 0.5) / H_ % 1.0) * per, arcc, thE); d = np.cos(th) * fw + np.sin(th) * up
        for i in range(-PAD, W_ + PAD):
            o = CA - ax * ((i + 0.5) / W_ * VT) + d * 0.16
            loc, nrm, fi, dist = bvh0.ray_cast(Vector(o), Vector(-d), 0.16)
            if fi is None: miss += 1; continue
            f = bm0.faces[fi]; w = poly_3d_calc([v.co for v in f.verts], loc); uv = sum((l[uvl0].uv * w_ for l, w_ in zip(f.loops, w)), Vector((0, 0))); SU[j + PAD, i + PAD] = (uv.x, uv.y)
    np.save(WORK + "/swatch_%s.npy" % side, SU); REP["swatch"][side] = dict(rect=[X0, X1, Y0, Y1], miss=miss)
    rings = []
    for k, (dt, dr) in enumerate(HEM):
        s = float(np.clip(dt / 0.020, 0, 1)); s = s * s * (3 - 2 * s) if k < 12 else 1.0
        rr = (1 - s) * rA + s * rS + dr
        pos = CA + ax * dt + dirA * rr[:, None]
        qp = CA + ax * min(dt, 0.070) + dirA * ((1 - s) * rA + s * rS)[:, None]
        rings.append([newvert(pos[i], wof(A_[i]) if k == 0 else wnear(qp[i])) for i in range(len(A_))])
    n = len(A_); radial = lambda c: (c - CA) - ax * ((c - CA) @ ax)
    nf = 0
    for k in range(len(HEM) - 1):
        inner = k >= 13
        for i in range(n):
            j = (i + 1) % n; jj = i + 1                      # UV uses i+1 (not wrapped) so the seam closes without a jump back
            uvs = [huv(k, i), huv(k, jj), huv(k + 1, jj), huv(k + 1, i)]
            hint = (lambda c: -radial(c)) if inner else (lambda c: radial(c) + (ax * 0.02 if 10 <= k <= 13 else 0))
            if face([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]], uvs, hint): nf += 1
    # dark disc closing the sleeve behind the lining
    endA = rings[-1]; w1 = [newvert(v.co, wof(v)) for v in endA]; cc = np.mean([np.array(v.co) for v in w1], axis=0); cv = newvert(cc, wnear(cc))
    for i in range(n):
        if face([w1[i], w1[(i + 1) % n], cv], [DARK_UV] * 3, ax): nf += 1
    info.update(new_faces=nf, new_verts=len(HEM) * n + n + 1, hem_len=HEM[12][0],
                weld=[R5(v.co) for v in A_])
    return info
if OPT["SLEEVE"] > 0:
    REP["sleeve"] = {}
    for side in ("Left", "Right"):
        REP["sleeve"][side] = sleeve(side); print("##SLEEVE", side, {k: v for k, v in REP["sleeve"][side].items() if k != "weld"})

# ================================================================ 3. back-shoulder creases: harmonic relaxation of the creased band
def relax(sel, iters):
    sel = {v for v in sel if v.is_valid and len(v.link_edges) > 0}; P = {v: np.array(v.co) for v in sel}
    nbrs = {v: [e.other_vert(v) for e in v.link_edges] for v in sel}
    for _ in range(iters):
        Q = {}
        for v in sel:
            Q[v] = np.mean([P[y] if y in P else np.array(y.co) for y in nbrs[v]], axis=0)
        P = Q
    return P
if OPT["SHOULDER"] > 0:
    shbox = lambda c: 0.10 < abs(c.x) < 0.36 and 1.39 < c.z < 1.53 and c.y > -0.01
    bv = [v for v in bm.verts if shbox(v.co) and any(e.is_boundary for e in v.link_edges)]; nb0 = len(bv); nv0 = len(bm.verts)
    if OPT.get("SH_WELD", 0.003) > 0: bmesh.ops.remove_doubles(bm, verts=bv, dist=OPT.get("SH_WELD", 0.003))
    # stitch the slit that is left: free edge vertices onto the nearest free edge vertex of the other side
    bl = [v for v in bm.verts if shbox(v.co) and any(e.is_boundary for e in v.link_edges)]; tm = {}; used = set()
    for v in bl:
        if v in used: continue
        nb = {e.other_vert(v) for e in v.link_edges}; best = None
        for w_ in bl:
            if w_ is v or w_ in nb or w_ in used: continue
            d = (w_.co - v.co).length
            if d < OPT.get("SH_STITCH", 0.009) and (best is None or d < best[0]): best = (d, w_)
        if best: tm[v] = best[1]; used.add(v); used.add(best[1])
    for v, w_ in tm.items(): move(w_, (v.co + w_.co) / 2)
    nst = len(tm)
    if tm: bmesh.ops.weld_verts(bm, targetmap=tm)
    print("##STITCH", nst)
    SNAPN = {}
    REP["shoulder_weld"] = dict(boundary_verts=nb0, merged=nv0 - len(bm.verts), boundary_left=sum(1 for v in bm.verts if shbox(v.co) and any(e.is_boundary for e in v.link_edges))); print("##SHWELD", REP["shoulder_weld"])
    bm.normal_update(); bm.faces.ensure_lookup_table()
    seed = set()
    for e in bm.edges:
        if len(e.link_faces) != 2: continue
        c = (e.verts[0].co + e.verts[1].co) / 2
        if shbox(c) and e.calc_face_angle(0.0) > np.radians(OPT.get("SH_ANG", 10.0)) and all(f.normal.y > OPT.get("SH_NY", 0.3) and f.normal.z < 0.8 for f in e.link_faces): seed.update(e.verts)
    band = set(seed)
    for _ in range(int(OPT.get("SH_GROW", 1))): band |= {e.other_vert(v) for v in list(band) for e in v.link_edges}
    band = {v for v in band if not any(e.is_boundary for e in v.link_edges)}
    Pn = relax(band, int(OPT.get("SH_IT", 12))); mx = 0.0
    for v, p_ in Pn.items(): mx = max(mx, float(np.linalg.norm(p_ - np.array(v.co)))); move(v, p_)
    REP["shoulder"] = dict(seed=len(seed), band=len(band), max_move_mm=mx * 1000, touched=[R5(v.co) for v in band]); print("##SHOULDER", {k: v for k, v in REP["shoulder"].items() if k != "touched"})

# ================================================================ 4. chest fin + goreum
if OPT["KNOT"] > 0:
    def spikes(region, ratio, dmin, rounds=40):
        moved = {}
        for rnd in range(rounds):
            n = 0
            for v in bm.verts:
                if not region(v.co) or len(v.link_edges) < 3 or any(e.is_boundary for e in v.link_edges): continue
                nb = np.array([e.other_vert(v).co[:] for e in v.link_edges]); c = nb.mean(0); rad = np.linalg.norm(nb - c, axis=1).mean(); d = np.linalg.norm(np.array(v.co) - c)
                if d > dmin and d > ratio * rad:
                    moved.setdefault(v, np.array(v.co)); move(v, c); n += 1
                    for l in v.link_loops:
                        o = [x[uvl].uv for x in l.face.loops if x.vert is not v]; l[uvl].uv = sum(o, Vector((0, 0))) / len(o)
            if n == 0: break
        return moved
    mv = spikes(lambda c: abs(c.x) < 0.17 and 1.12 < c.z < 1.41 and c.y < -0.03, OPT.get("FIN_RATIO", 1.5), 0.015) if OPT.get("FINSP", 1) > 0 else {}
    fbox = lambda c: -0.16 < c.x < -0.02 and 1.15 < c.z < 1.345 and c.y < -0.05
    fb = [v for v in bm.verts if fbox(v.co) and any(e.is_boundary for e in v.link_edges)]; nvb = len(bm.verts); pass
    mv = {v: p_ for v, p_ in mv.items() if v.is_valid}
    reg = [v for v in bm.verts if -0.19 < v.co.x < 0.02 and 1.12 < v.co.z < 1.38 and v.co.y < -0.05 and v.normal.y < -0.2]
    X = np.array([v.co[:] for v in reg]); x_, z_ = (X[:, 0] + 0.085) / 0.1, (X[:, 2] - 1.25) / 0.1
    Bm = np.stack([x_ ** i * z_ ** j for i in range(4) for j in range(4 - i)], 1); wts = np.ones(len(X))
    for it in range(12):
        cf = np.linalg.lstsq(Bm * wts[:, None], X[:, 1] * wts, rcond=None)[0]; res = X[:, 1] - Bm @ cf; wts = ((res > -0.004) & (res < 0.006)).astype(float)
    flat = {}; lim = OPT.get("FLAT_MM", 4.0) / 1000
    cand = [v for v in bm.verts if fbox(v.co)]; Xc = np.array([v.co[:] for v in cand]); xc, zc = (Xc[:, 0] + 0.085) / 0.1, (Xc[:, 2] - 1.25) / 0.1
    resc = Xc[:, 1] - np.stack([xc ** i * zc ** j for i in range(4) for j in range(4 - i)], 1) @ cf
    for v, r_ in zip(cand, resc):
        if r_ < -lim:
            flat[v] = np.array(v.co); move(v, (v.co.x, v.co.y - r_ - 0.0012 + 0.03 * r_, v.co.z))
    REP["fin_fit"] = dict(region=len(reg), inliers=int(wts.sum()), clamped=len(flat), max_protrude_mm=float(-resc.min() * 1000))
    mv.update({v: p_ for v, p_ in flat.items() if v not in mv}); print("##FLAT", len(flat), "welded", nvb - len(bm.verts))
    mv2 = spikes(lambda c: abs(c.x) < 0.36 and 0.78 < c.z <= 1.12, OPT.get("FIN_RATIO", 1.5) * 1.3, 0.020) if OPT.get("WAIST", 0) > 0 else {}
    REP["fin"] = dict(moved=len(mv), waist=len(mv2), max_mm=float(max([np.linalg.norm(np.array(v.co) - p) for v, p in list(mv.items()) + list(mv2.items())] or [0]) * 1000),
                      where=[np.round(p, 3).tolist() for v, p in list(mv.items())[:12]], where_waist=[np.round(p, 3).tolist() for v, p in list(mv2.items())[:20]], touched=[R5(v.co) for v in list(mv) + list(mv2)])
    print("##FIN", {k: v for k, v in REP["fin"].items() if k != "touched"})
    bm.faces.ensure_lookup_table(); bm.normal_update(); gb = BVHTree.FromBMesh(bm); GF = list(bm.faces)
    def surf(x, z):
        loc, nrm, fi, dist = gb.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
        f = GF[fi]; bw = poly_3d_calc([v.co for v in f.verts], loc); acc = {}
        for w_, v in zip(bw, f.verts):
            for g, x_ in v[dvl].items(): acc[g] = acc.get(g, 0) + w_ * x_
        return float(loc.y), top4(acc)
    Wd = 0.042; TH_ = 0.0026
    def guv(across, along):                       # across 0..1, along metres (ping-pong every GO_P)
        m = (along / GO_P) % 2.0; m = m if m <= 1 else 2 - m
        return ((GO_X0 + across * (GO_X1 - GO_X0)) / TS, 1 - (GO_Y0 + m * (GO_Y1 - GO_Y0)) / TS)
    gstat = dict(verts=0, faces=0)
    def ribbon(path, width, lift, wdir=None, along0=0.0, taper=None):
        """path: list of (x, z, extra_lift); a ribbon lying on the chest. Front + back faces and two edge strips."""
        pts = np.array([(p[0], p[1]) for p in path]); ex = np.array([p[2] for p in path]); n = len(pts)
        tan = np.gradient(pts, axis=0); tan /= np.linalg.norm(tan, axis=1, keepdims=True); nor = np.stack([tan[:, 1], -tan[:, 0]], 1) if wdir is None else np.tile(np.array(wdir, float), (n, 1))
        al = along0 + np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
        ac = [0.0, 0.5, 1.0]; crown = [0.0, 0.0009, 0.0]
        front = []; back = []
        for i in range(n):
            wi = width * (taper[i] if taper is not None else 1.0); rf = []; rb = []
            for a_, cr in zip(ac, crown):
                x, z = pts[i] + nor[i] * (a_ - 0.5) * wi; y, wts = surf(x, z)
                rf.append(newvert((x, y - lift - ex[i] - TH_ - cr, z), wts)); rb.append(newvert((x, y - lift - ex[i], z), wts))
            front.append(rf); back.append(rb)
        gstat["verts"] += n * 6
        for i in range(n - 1):
            for c in range(2):
                uvs = [guv(ac[c], al[i]), guv(ac[c + 1], al[i]), guv(ac[c + 1], al[i + 1]), guv(ac[c], al[i + 1])]
                if face([front[i][c], front[i][c + 1], front[i + 1][c + 1], front[i + 1][c]], uvs, (0, -1, 0)): gstat["faces"] += 1
                if face([back[i][c], back[i][c + 1], back[i + 1][c + 1], back[i + 1][c]], uvs, (0, 1, 0)): gstat["faces"] += 1
            for c, e0, e1 in ((0, 0.0, 0.06), (2, 1.0, 0.94)):
                uvs = [guv(e0, al[i]), guv(e1, al[i]), guv(e1, al[i + 1]), guv(e0, al[i + 1])]
                cc = (pts[i] + pts[i + 1]) / 2; od = nor[i] * (1 if c == 2 else -1)
                if face([front[i][c], back[i][c], back[i + 1][c], front[i + 1][c]], uvs, (od[0], 0, od[1])): gstat["faces"] += 1
        for i, sgn in ((0, -1), (n - 1, 1)):       # end caps
            for c in range(2):
                uvs = [guv(ac[c], al[i]), guv(ac[c + 1], al[i]), guv(ac[c + 1], al[i]), guv(ac[c], al[i])]
                if face([front[i][c], front[i][c + 1], back[i][c + 1], back[i][c]], uvs, (tan[i][0] * sgn, 0, tan[i][1] * sgn)): gstat["faces"] += 1
    MATI[0] = 0
    KX, KZ = -0.036, 1.338
    def tail(x0, dx, z1, lift, w, ph):
        zs = np.arange(KZ - 0.004, z1, -0.0125)
        path = [(x0 + dx * ((KZ - z) / (KZ - z1)) + 0.0018 * np.sin((KZ - z) * 40 + ph), z, lift + 0.0012 * np.sin((KZ - z) * 26 + ph) ** 2) for z in zs]
        ribbon(path, w, 0.0015, wdir=(1, 0), taper=[0.55 + 0.45 * min(1.0, (KZ - z) / 0.035) ** 0.7 for z in zs])
    tail(-0.040, -0.012, 1.150, 0.0006, 0.046, 0.0)          # 긴고름
    tail(-0.030, 0.014, 1.200, 0.0048, 0.044, 1.0)           # 짧은고름 (on top)
    # 고: one flattened loop toward the wearer's left, drooping a little; out along the chest, folded, back over itself into the knot
    Lg = 0.076; d0 = np.array([np.cos(np.radians(-8)), np.sin(np.radians(-8))]); wv = (-d0[1], d0[0]); ss = np.linspace(0, Lg, 8)
    lp = lambda s_, l_: (KX + 0.004 + d0[0] * s_, KZ + 0.002 + d0[1] * s_ - 0.010 * (min(s_, Lg) / Lg) ** 2, l_)
    path = [lp(s_, 0.0075 + 0.001 * np.sin(np.pi * s_ / Lg)) for s_ in ss] + [lp(Lg + e, l_) for e, l_ in ((0.003, 0.0090), (0.0042, 0.0105), (0.003, 0.0120))] + [lp(s_, 0.0125 + 0.0035 * abs(np.sin(np.pi * s_ / Lg)) ** 0.8) for s_ in ss[::-1]]
    tpl = [0.5 + 0.5 * min(1.0, s_ / 0.03) ** 0.7 for s_ in ss]; ribbon(path, 0.044, 0.0, wdir=wv, taper=tpl + [1, 1, 1] + tpl[::-1])
    # 매듭: the short band wrapped over the crossing
    kz = np.linspace(KZ + 0.019, KZ - 0.019, 6)
    ribbon([(KX + 0.004 * ((z - KZ) / 0.019), z, 0.0165 + 0.0040 * np.cos((z - KZ) / 0.019 * np.pi / 2)) for z in kz], 0.027, 0.0, wdir=(1, 0))
    REP["goreum"] = dict(gstat, knot=[KX, KZ], width=Wd, tail_long=float(KZ - 1.150), tail_short=float(KZ - 1.200), loop=Lg)
    print("##GOREUM", REP["goreum"])
    # body faces in the chest region (for the texture clean-up outside Blender)
    tris = []
    for f in bm.faces:
        c = f.calc_center_median()
        if abs(c.x) < 0.15 and 1.10 < c.z < 1.40 and c.y < -0.02 and f.normal.y < 0.2:
            u = [l[uvl].uv for l in f.loops]
            if all(not (q.x * TS > GO_X0 - 8 and GO_Y0 - 8 < (1 - q.y) * TS < GO_Y1 + 8) for q in u):
                xs = [v.co.x for v in f.verts]; zs_ = [v.co.z for v in f.verts]
                for k in range(1, len(u) - 1): tris.append([u[0].x, u[0].y, u[k].x, u[k].y, u[k + 1].x, u[k + 1].y, c.x, c.z])
    np.save(WORK + "/chest_tris.npy", np.array(tris))

# back-shoulder faces (for cleaning the dark crease line that is painted in the texture)
bm.normal_update(); tris = []
for f in bm.faces:
    c = f.calc_center_median()
    if 0.08 < abs(c.x) < 0.40 and 1.36 < c.z < 1.475 and c.y > 0.02 and f.normal.y > 0.2 and f.material_index == 0:
        u = [l[uvl].uv for l in f.loops]
        for k in range(1, len(u) - 1): tris.append([u[0].x, u[0].y, u[k].x, u[k].y, u[k + 1].x, u[k + 1].y, c.x, c.z])
np.save(WORK + "/shoulder_tris.npy", np.array(tris))

# ================================================================ write back, normals, export
bm.normal_update(); bm.to_mesh(me); bm.free(); me.update()
auto = np.array([c.vector[:] for c in me.corner_normals]); newn = auto.copy(); hit = 0
# auto normals here still include the stale custom-normal layer; recompute plain smooth normals for corners that are not found
vn = np.array([v.normal[:] for v in me.vertices]); lvi = np.array([l.vertex_index for l in me.loops])
weld = set()
for sd in REP.get("sleeve", {}).values(): weld.update(tuple(k) for k in sd["weld"])
touched = set(tuple(k) for k in REP.get("shoulder", {}).get("touched", [])) | set(tuple(k) for k in REP.get("fin", {}).get("touched", []))
acc = {}
for p in me.polygons:
    fk = R5(p.center)
    for li in p.loop_indices:
        vk = R5(me.vertices[lvi[li]].co); n0 = NKEY.get((vk, fk))
        if vk in SNAPN: newn[li] = SNAPN[vk]
        elif n0 is not None and vk not in touched: newn[li] = n0; hit += 1
        elif vk in VKEY and vk not in touched and np.linalg.norm(VKEY[vk]) > 1e-6: newn[li] = VKEY[vk] / np.linalg.norm(VKEY[vk])
        else: newn[li] = vn[lvi[li]]
        if vk in weld: acc.setdefault(vk, []).append(li)
for vk, lis in acc.items():
    s = newn[lis].sum(0); L = np.linalg.norm(s)
    if L > 1e-9: newn[lis] = s / L
me.normals_split_custom_set(newn.tolist()); me.update()
REP["mesh"] = dict(verts0=nV0, faces0=nF0, verts=len(me.vertices), faces=len(me.polygons), normals_kept=int(hit), loops=len(me.loops), keys=[k.name for k in me.shape_keys.key_blocks] if me.shape_keys else None)
for k in ("sleeve",):
    for sd in REP.get(k, {}).values(): sd.pop("weld", None)
REP.get("shoulder", {}).pop("touched", None); REP.get("fin", {}).pop("touched", None)
json.dump(REP, open(WORK + "/rebuild.json", "w"), indent=1, default=float); print("##MESH", REP["mesh"])
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=DST, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
print("EXPORTED", DST)
