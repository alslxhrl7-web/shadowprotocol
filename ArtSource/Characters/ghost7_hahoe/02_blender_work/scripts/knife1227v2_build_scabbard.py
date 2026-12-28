# Blender -b: hip scabbard for the v2 dagger. (1) old sheath piece inside ghost7_body is shrunk into the new scabbard (vertex count/order/UV/weights kept),
# (2) new skinned mesh ghost7_scabbard (Hips 100%, knife texture): black-lacquered ray skin, brass mouth band, two ring bands with lugs, brass chape,
# (3) ghost7_sheathHilt split into two material slots (so a stale CameraFadeable slot in the scene cannot put the body material back on it).
# args: -- <in.fbx> <out.fbx> <hilt.json> <report.json>
import bpy, sys, json, bmesh, numpy as np
HERE = r"D:/Temp/claude/s/295217321348/scratchpad/kr10/v2"; sys.path.insert(0, HERE)
import knife_design as D, knife_parts as KP
TAU = 2 * np.pi
A = sys.argv[sys.argv.index("--") + 1:]; SRC, DST, HJ, REP = A[:4]
FRM = json.load(open(HJ))["frame"]; O, a, wd, nd = (np.array(FRM[k]) for k in ("O", "a", "w", "n"))
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=SRC)
arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
me = body.data; nV = len(me.vertices)
Mw = np.array(body.matrix_world); Mi = np.linalg.inv(Mw)
co = np.empty(nV * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3); Wd = co @ Mw[:3, :3].T + Mw[:3, 3]
# ---- old sheath piece = connected components lying entirely in a tube around the knife axis, fully weighted to Hips
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
comp = np.full(nV, -1); cid = 0
for v in bm.verts:
    if comp[v.index] >= 0: continue
    st = [v]; comp[v.index] = cid
    while st:
        x = st.pop()
        for e in x.link_edges:
            y = e.other_vert(x)
            if comp[y.index] < 0: comp[y.index] = cid; st.append(y)
    cid += 1
bm.free()
gi = {g.index: g.name for g in body.vertex_groups}; hi = [i for i, nm in gi.items() if nm == "Hips"][0]
hw = np.array([max([g.weight for g in v.groups if g.group == hi] or [0]) for v in me.vertices])
s_ = (Wd - O) @ a; w_ = (Wd - O) @ wd; n_ = (Wd - O) @ nd; rad = np.hypot(w_, n_)
intube = (rad < 0.045) & (s_ > -0.05) & (s_ < 0.36) & (hw > 0.99)
sel = np.zeros(nV, bool); comps = []
for c in range(cid):
    idx = np.nonzero(comp == c)[0]
    if len(idx) >= 8 and intube[idx].all(): sel[idx] = True; comps.append((int(len(idx)), float(s_[idx].min()), float(s_[idx].max()), float(rad[idx].max())))
ids = np.nonzero(sel)[0]
smin, smax = float(s_[sel].min()), float(s_[sel].max())
# ---- scabbard profile
S0, SCH, SEND = 0.0012, 0.2380, 0.2726
CW = D.WMID
def AB(s):
    t = np.clip(np.asarray(s, float) / 0.24, 0, 1); return 0.0185 + (0.0150 - 0.0185) * t, 0.0085 + (0.0070 - 0.0085) * t
# shrink the old piece into the scabbard core
s2 = 0.02 + (s_[sel] - smin) / max(smax - smin, 1e-6) * 0.21
newW = O + np.outer(s2, a) + np.outer(CW + 0.14 * w_[sel], wd) + np.outer(0.14 * n_[sel], nd)
dloc = (newW - Wd[sel]) @ Mi[:3, :3].T
keys = me.shape_keys.key_blocks if me.shape_keys else []
for kb in keys:
    kc = np.empty(nV * 3); kb.data.foreach_get("co", kc); kc = kc.reshape(-1, 3); kc[ids] += dloc; kb.data.foreach_set("co", kc.ravel())
co2 = co.copy(); co2[ids] += dloc; me.vertices.foreach_set("co", co2.ravel()); me.update()
# ---- builder
V = []; UV = []; F = []; SM = []
def grid(pts, uvs, hint, smooth=True):
    pts = np.asarray(pts, float); uvs = np.asarray(uvs, float); R, C = pts.shape[:2]; base = len(V)
    V.extend(pts.reshape(-1, 3).tolist()); UV.extend(uvs.reshape(-1, 2).tolist())
    quads = [(base + r * C + c, base + r * C + c + 1, base + (r + 1) * C + c + 1, base + (r + 1) * C + c) for r in range(R - 1) for c in range(C - 1)]
    acc = 0.0
    for q in quads[:: max(1, len(quads) // 40)]:
        p = pts.reshape(-1, 3)[[i - base for i in q]]; nrm = np.cross(p[2] - p[0], p[3] - p[1]); cen = p.mean(0)
        acc += float(nrm @ (hint(cen) if callable(hint) else np.asarray(hint, float)))
    if acc < 0: quads = [q[::-1] for q in quads]
    F.extend(quads); SM.extend([smooth] * len(quads))
def fan(center, ring, uvc, uvr, hint, smooth=False):
    ring = np.asarray(ring, float); n = len(ring); base = len(V)
    V.append(list(center)); UV.append(list(uvc)); V.extend(ring.tolist()); UV.extend(np.asarray(uvr).tolist())
    tris = [(base, base + 1 + i, base + 1 + (i + 1) % n) for i in range(n)]
    p = np.array([center, ring[0], ring[1]]); nrm = np.cross(p[1] - p[0], p[2] - p[0])
    if nrm @ np.asarray(hint, float) < 0: tris = [t_[::-1] for t_ in tris]
    F.extend(tris); SM.extend([smooth] * n)
radial = lambda cen: np.array([0.0, cen[1] - CW, cen[2]])
NT = 36; th = np.linspace(0, TAU, NT + 1)
def ring(s, k=1.0, ab=None):
    A_, B_ = ab if ab is not None else AB(s)
    return np.stack([np.full(len(th), s), CW + A_ * k * np.cos(th), B_ * k * np.sin(th)], -1)
farc_total = float(sum(np.hypot(b[0] - a_[0], (b[1] - a_[1]) * 0.011) for a_, b in zip(D.FERRULE_PROFILE[:-1], D.FERRULE_PROFILE[1:])))
def band(rows):                                   # rows: (s, k, texture arc in the ferrule island)
    pts = np.stack([ring(s, k) for s, k, t in rows], 0)
    uvs = np.stack([np.stack([D.FE_U0 + (D.FE_U1 - D.FE_U0) * th / TAU, np.full(NT + 1, D.FE_V0 + min(t, farc_total) * D.FE_K)], -1) for s, k, t in rows], 0)
    grid(pts, uvs, radial, True)
def skin(sa, sb, u_at):                           # lacquered ray skin: handle island, v repeats twice around
    ss = np.linspace(sa, sb, 7)
    for h in (0, 1):
        tt = np.linspace(h * np.pi, (h + 1) * np.pi, NT // 2 + 1)
        pts = np.stack([np.stack([np.full(len(tt), s), CW + AB(s)[0] * np.cos(tt), AB(s)[1] * np.sin(tt)], -1) for s in ss], 0)
        uvs = np.stack([np.stack([np.full(len(tt), u_at(s)), D.H_V0 + D.H_VSPAN * (tt - h * np.pi) / np.pi], -1) for s in ss], 0)
        grid(pts, uvs, radial, True)
# mouth: dark opening + brass band with a bead
rm = ring(S0, 1.07)[:-1]
fan((S0, CW, 0.0), rm, D.EYE_C, np.tile(np.array(D.EYE_C), (NT, 1)) + 0.004 * np.stack([np.cos(th[:-1]), np.sin(th[:-1])], -1), (-1, 0, 0))
band([(S0, 1.07, 0.0), (S0 + 0.0020, 1.07, 0.0017), (S0 + 0.0026, 1.10, 0.0023), (S0 + 0.0040, 1.10, 0.0037), (S0 + 0.0046, 1.07, 0.0043), (0.0150, 1.07, 0.0086), (0.0160, 1.0, 0.0092)])
KU = 7.0; U_LO = 0.07
skin(0.0160, 0.0450, lambda s: U_LO + KU * (s - 0.0160))
lugs = []
for sa in (0.0450, 0.1050):
    sb = sa + 0.0070
    band([(sa, 1.0, 0.0046), (sa + 0.0008, 1.065, 0.0052), (sb - 0.0008, 1.065, 0.0084), (sb, 1.0, 0.0090)])
    lugs.append((sa + sb) / 2)
skin(0.0520, 0.1050, lambda s: U_LO + KU * (s - 0.0520))
u_mid = U_LO + KU * (0.1750 - 0.1120)
skin(0.1120, 0.1750, lambda s: U_LO + KU * (s - 0.1120))
skin(0.1750, SCH, lambda s: u_mid - KU * (s - 0.1750))
# ring lugs on the spine side (a cord from the belt passes through): small brass rings standing in the blade plane
NM, Nm = 16, 6; pm = np.linspace(0, TAU, NM + 1); qm = np.linspace(0, TAU, Nm + 1)
for sc_ in lugs:
    A_, B_ = AB(sc_); wc = CW - (A_ * 1.065 + 0.0030); Rr, rr_ = 0.0044, 0.0011
    PM, QM = np.meshgrid(pm, qm, indexing="ij")
    pts = np.stack([sc_ + (Rr + rr_ * np.cos(QM)) * np.cos(PM), wc + (Rr + rr_ * np.cos(QM)) * np.sin(PM), rr_ * np.sin(QM)], -1)
    uvs = np.stack([D.FE_U0 + (D.FE_U1 - D.FE_U0) * PM / TAU, D.FE_V0 + (0.0050 + 0.0032 * QM / TAU) * D.FE_K], -1)
    cen0 = np.array([sc_, wc, 0.0])
    def hint(cen, cen0=cen0, Rr=Rr):
        d = cen - cen0; d2 = np.array([d[0], d[1], 0.0]); L = max(np.linalg.norm(d2), 1e-9); return cen - (cen0 + Rr * d2 / L)
    grid(pts, uvs, hint, True)
# chape (end cap), brass: pommel polar island
ab0 = AB(SCH)
CH = [(0.2380, 1.00), (0.2387, 1.08), (0.2412, 1.08), (0.2418, 1.05), (0.2600, 1.00), (0.2670, 0.88), (0.2705, 0.66), (0.2720, 0.36)]
carc = np.concatenate([[0], np.cumsum([float(np.hypot(b[0] - a_[0], (b[1] - a_[1]) * 0.011)) for a_, b in zip(CH[:-1], CH[1:])])]); ctot = carc[-1] + 0.0028
rmax = D.pommel_arc()[0] * D.K_P
pts = np.stack([ring(s, k, ab0) for s, k in CH], 0)
uvs = np.stack([np.stack([D.P_C[0] + (ctot - c_) / ctot * rmax * np.cos(th), D.P_C[1] + (ctot - c_) / ctot * rmax * np.sin(th)], -1) for c_ in carc], 0)
grid(pts, uvs, radial, True)
fan((SEND, CW, 0.0), pts[-1][:-1], D.P_C, uvs[-1][:-1], (1, 0, 0), True)
Vd = np.array(V); P3 = O + Vd[:, 0:1] * a + Vd[:, 1:2] * wd + Vd[:, 2:3] * nd
sm_ = bpy.data.meshes.new("ghost7_scabbard"); sm_.from_pydata(P3.tolist(), [], [list(f) for f in F]); sm_.update()
grip = bpy.data.materials.get("ghost7_knife_grip") or bpy.data.materials.new("ghost7_knife_grip"); sm_.materials.append(grip)
sm_.polygons.foreach_set("use_smooth", SM)
uvl = sm_.uv_layers.new(name="map1"); uvl.data.foreach_set("uv", np.array([UV[l.vertex_index] for l in sm_.loops]).ravel()); sm_.update(); sm_.validate()
sc_ob = bpy.data.objects.new("ghost7_scabbard", sm_); bpy.context.scene.collection.objects.link(sc_ob)
sc_ob.parent = arm; sc_ob.matrix_parent_inverse = hilt.matrix_parent_inverse.copy(); sc_ob.matrix_world = hilt.matrix_world.copy()
md = sc_ob.modifiers.new("Armature", "ARMATURE"); md.object = arm
sc_ob.vertex_groups.new(name="Hips").add(list(range(len(sm_.vertices))), 1.0, 'REPLACE')
merged = KP.seam_normals(sm_, P3)
# ---- hilt: two material slots (handle skin / metal fittings), both mapped to the same Unity material
hm = hilt.data; fit = bpy.data.materials.get("ghost7_knife_fit") or bpy.data.materials.new("ghost7_knife_fit")
if len(hm.materials) < 2: hm.materials.append(fit)
uvd = np.empty(len(hm.loops) * 2); hm.uv_layers[0].data.foreach_get("uv", uvd); uvd = uvd.reshape(-1, 2); nfit = 0
hn = np.array([c_.vector[:] for c_ in hm.corner_normals])
for p in hm.polygons:
    c_ = uvd[p.loop_start:p.loop_start + p.loop_total].mean(0); isskin = (c_[0] < 0.635) and (0.285 < c_[1] < 0.70)
    p.material_index = 0 if isskin else 1; nfit += (not isskin)
hm.normals_split_custom_set(hn.tolist()); hm.update()
R = dict(old_piece=dict(verts=int(sel.sum()), comps=comps, s_range=[smin, smax]), scabbard=dict(verts=len(P3), tris=int(sum(len(f) - 2 for f in F)), length=SEND - S0, mouth_mm=[2 * 18.5 * 1.07, 2 * 8.5 * 1.07], end_mm=[2 * float(ab0[0]), 2 * float(ab0[1])], seam_merged=merged),
         hilt=dict(polys=len(hm.polygons), fit_polys=int(nfit), mats=[m.name for m in hm.materials]), sheath_ids=ids.tolist(), objs=sorted(o.name for o in bpy.data.objects))
json.dump(R, open(REP, "w"), default=float); print("##SCAB", json.dumps({k: v for k, v in R.items() if k != "sheath_ids"}, default=float))
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=DST, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
print("EXPORTED", DST)
