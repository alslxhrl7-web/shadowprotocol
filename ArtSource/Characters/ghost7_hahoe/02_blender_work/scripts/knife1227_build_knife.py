# Blender -b: build the new dagger mesh in the old knife's hand-bone-local frame (game scale) and export FBX.
# args: -- <old_fbx> <out_dir>
import bpy, sys, json, os, numpy as np
HERE = r"D:/Temp/claude/s/295217321348/scratchpad/kr10"
sys.path.insert(0, HERE)
import importlib, knife_design as D, knife_lib
importlib.reload(D)
from knife_lib import code_measure
argv = sys.argv[sys.argv.index("--") + 1:]
OLD, OUT = argv[0], argv[1]
TAU = 2 * np.pi

# ---------- frame from the old knife
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=OLD)
o = bpy.data.objects["ghost7_knife_LOD0"]; me = o.data
P = np.array([v.co[:] for v in me.vertices])
c0 = P.mean(0); _, _, vt = np.linalg.svd(P - c0, full_matrices=False)
cm = code_measure(P)
ax = vt[0] if vt[0] @ cm['ax'] > 0 else -vt[0]
t = (P - c0) @ ax; t0 = t.min()
hm = (t - t0 > 0.02) & (t - t0 < 0.115)                       # handle verts
hc = P[hm].mean(0); hc = hc - ax * ((hc - c0) @ ax)             # axis passes the handle centre line
butt = hc + ax * t0
grip_mat_max = max(max((P[i] - butt) @ ax for i in p.vertices) for p in me.polygons if p.material_index == 1)
k = float(np.clip(0.21 / (cm['L'] * 0.57), 1.0, 1.6))           # StabProps.SizeBlade (old settings)
g = cm['grip']
G = lambda x: g + k * (np.asarray(x) - g)
O = G(butt + ax * grip_mat_max)                                  # guard front face (blade start) in game scale
# edge side = away from the wrist (hand bone origin), inside the blade plane
pw = vt[1]; pn = vt[2]
near = butt - ax * (butt @ ax)
wdir = pw if near @ pw > 0 else -pw
wdir = wdir - ax * (wdir @ ax); wdir /= np.linalg.norm(wdir)
ndir = np.cross(ax, wdir)
FR = dict(O=O.tolist(), a=ax.tolist(), w=wdir.tolist(), n=ndir.tolist(), k=k, grip_old=g.tolist(), blade_start_old_m=float(grip_mat_max),
          old_len=float(t.max() - t0), wrist_to_axis=dict(w=float(near @ wdir), n=float(near @ ndir)),
          old_code=dict(tip=G(cm['tip']).tolist(), butt=G(cm['butt']).tolist(), ax=cm['ax'].tolist(), L=cm['L'] * k))
def to3(swn):
    swn = np.asarray(swn, float)
    return O + swn[..., 0:1] * ax + swn[..., 1:2] * wdir + swn[..., 2:3] * ndir

# ---------- builder (design frame swn)
V = []; UV = []; F = []; M = []; SM = []
def grid(pts, uvs, mat, hint, smooth=True):
    pts = np.asarray(pts, float); uvs = np.asarray(uvs, float); R, C = pts.shape[:2]
    base = len(V)
    V.extend(pts.reshape(-1, 3).tolist()); UV.extend(uvs.reshape(-1, 2).tolist())
    quads = [(base + r * C + c, base + r * C + c + 1, base + (r + 1) * C + c + 1, base + (r + 1) * C + c) for r in range(R - 1) for c in range(C - 1)]
    acc = 0.0
    for q in quads[:: max(1, len(quads) // 40)]:
        p = pts.reshape(-1, 3)[[i - base for i in q]]
        nrm = np.cross(p[2] - p[0], p[3] - p[1]); cen = p.mean(0)
        h = hint(cen) if callable(hint) else np.asarray(hint, float)
        acc += float(nrm @ h)
    if acc < 0: quads = [q[::-1] for q in quads]
    F.extend(quads); M.extend([mat] * len(quads)); SM.extend([smooth] * len(quads))
def fan(center, ring, uvc, uvr, mat, hint):
    ring = np.asarray(ring, float); n = len(ring); base = len(V)
    V.append(list(center)); UV.append(list(uvc)); V.extend(ring.tolist()); UV.extend(np.asarray(uvr).tolist())
    tris = [(base, base + 1 + i, base + 1 + (i + 1) % n) for i in range(n)]
    p = np.array([center, ring[0], ring[1]]); nrm = np.cross(p[1] - p[0], p[2] - p[0])
    if nrm @ np.asarray(hint, float) < 0: tris = [t_[::-1] for t_ in tris]
    F.extend(tris); M.extend([mat] * n); SM.extend([False] * n)
radial = lambda cw=0.0: (lambda cen: np.array([0.0, cen[1] - cw, cen[2]]))

# ---------- blade (material 0, first in polygon order)
u = np.linspace(0, 1, 41)[1:]
S = np.concatenate([np.linspace(D.S_BLADE0, D.LB - D.TIP_E, 22), D.LB - D.TIP_E + (D.TIP_E - 0.0002) * (1 - (1 - u) ** 1.5)])
pr = D.blade_profile(S)
w_sp, w_rg, w_ed, T, c, m, tm = (pr[x] for x in ("w_sp", "w_rg", "w_ed", "T", "c", "m", "tm"))
ub = D.U0_BLADE + (S - D.S_BLADE0) * D.KU_BLADE
def strip(cols_w, cols_n, vfun, hint, smooth=True):
    pts = np.stack([np.stack([S, cw, cn], -1) for cw, cn in zip(cols_w, cols_n)], 1)
    uvs = np.stack([np.stack([ub, vfun(cw, cn, j)], -1) for j, (cw, cn) in enumerate(zip(cols_w, cols_n))], 1)
    grid(pts, uvs, 0, hint, smooth)
vsp = lambda q: D.VC_SPINE + q * D.KU_BLADE
strip([w_sp, w_sp], [-(T / 2 - c), (T / 2 - c)], lambda cw, cn, j: vsp(cn), (0, -1, 0), False)
for sg in (1, -1):
    vc = D.VC_SIDE_P if sg > 0 else D.VC_SIDE_N
    vside = lambda cw, cn, j, vc=vc: vc + (cw - D.WMID) * D.KU_BLADE
    strip([w_sp, w_sp + c], [sg * (T / 2 - c), sg * T / 2], lambda cw, cn, j, sg=sg: vsp(sg * ((T / 2 - c) + (0 if j == 0 else c * 1.4142))), (0, -0.7, sg * 0.7), False)
    strip([w_sp + c, w_rg], [sg * T / 2, sg * T / 2], vside, (0, 0, sg), False)
    fs = np.linspace(0, 1, 6); bw = []; bn = []
    for f in fs:
        bw.append(w_rg + (w_ed - m - w_rg) * f)
        bn.append(sg * (T / 2 + (tm / 2 - T / 2) * f + 0.00012 * np.sin(np.pi * f) * np.clip(T / 0.003, 0, 1)))
    strip(bw, bn, vside, (0, 0.15, sg), True)
    strip([w_ed - m, w_ed], [sg * tm / 2, 0 * T], vside, (0, 0.5, sg), False)
n_blade_faces = len(F)

# ---------- collar (material 0)
cs = np.array([D.COL_S0, 0.0005, 0.0125, D.COL_S1 - 0.0004, D.COL_S1])
cd = np.array([D.COL_D * 0.6, D.COL_D, D.COL_D, D.COL_D, 0.00008])
def collar_ring(s, d):
    q = D.blade_profile(s); T_, c_, m_, tm_ = q["T"], q["c"], q["m"], q["tm"]
    return [(q["w_ed"] + d * 1.6, 0.0), (q["w_ed"] - m_, tm_ / 2 + d), (q["w_rg"], T_ / 2 + d), (q["w_sp"] + c_, T_ / 2 + d), (q["w_sp"] - d, T_ / 2 - c_ + d * 0.4),
            (q["w_sp"] - d, -(T_ / 2 - c_ + d * 0.4)), (q["w_sp"] + c_, -(T_ / 2 + d)), (q["w_rg"], -(T_ / 2 + d)), (q["w_ed"] - m_, -(tm_ / 2 + d)), (q["w_ed"] + d * 1.6, 0.0)]
rings = np.array([[(s_, w_, n_) for (w_, n_) in collar_ring(s_, d_)] for s_, d_ in zip(cs, cd)])   # [R][10][3]
arc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(rings[1][:, 1:], axis=0), axis=1))])
for j in range(rings.shape[1] - 1):                               # one hard-edged facet per side
    pts = rings[:, j:j + 2, :]
    uvs = np.stack([np.stack([D.COL_U0 + arc[j + i] * D.K_COL * np.ones(len(cs)), D.COL_V0 + (cs - D.COL_S0) * D.K_COL], -1) for i in range(2)], 1)
    grid(pts, uvs, 0, radial(D.WMID), False)
n_slot0 = len(F)

# ---------- guard (material 1)
NT = 72; th = np.linspace(0, TAU, NT + 1)
gw, gn = D.guard_r(th); gw0 = gw - D.G_CW
garc = [0.0]
for (k0, s0), (k1, s1) in zip(D.GUARD_PROFILE[:-1], D.GUARD_PROFILE[1:]): garc.append(garc[-1] + float(np.hypot(s1 - s0, (k1 - k0) * 0.019)))
pts = np.stack([np.stack([np.full(NT + 1, s_), D.G_CW + gw0 * k_, gn * k_], -1) for k_, s_ in D.GUARD_PROFILE], 0)
uvs = np.stack([np.stack([D.GR_U0 + (D.GR_U1 - D.GR_U0) * th / TAU, np.full(NT + 1, D.GR_V0 + a_ * D.GR_K)], -1) for a_ in garc], 0)
grid(pts, uvs, 1, radial(D.G_CW), True)
for s_, cen, hint in ((D.G_S1, D.GF_FRONT, (1, 0, 0)), (D.G_S0, D.GF_BACK, (-1, 0, 0))):
    ring = np.stack([np.full(NT, s_), D.G_CW + gw0[:-1] * 0.93, gn[:-1] * 0.93], -1)
    uvr = np.stack([cen[0] + (ring[:, 1] - D.G_CW) * D.K_GF, cen[1] + ring[:, 2] * D.K_GF], -1)
    fan((s_, D.G_CW, 0.0), ring, cen, uvr, 1, hint)

# ---------- ferrule (material 1)
NF = 56; thf = np.linspace(0, TAU, NF + 1)
farc = np.concatenate([[0], np.cumsum([float(np.hypot(b[0] - a_[0], (b[1] - a_[1]) * 0.011)) for a_, b in zip(D.FERRULE_PROFILE[:-1], D.FERRULE_PROFILE[1:])])])
pts = np.stack([np.stack([np.full(NF + 1, s_), D.F_A * k_ * np.cos(thf), D.F_B * k_ * np.sin(thf)], -1) for s_, k_ in D.FERRULE_PROFILE], 0)
uvs = np.stack([np.stack([D.FE_U0 + (D.FE_U1 - D.FE_U0) * thf / TAU, np.full(NF + 1, D.FE_V0 + a_ * D.FE_K)], -1) for a_ in farc], 0)
grid(pts, uvs, 1, radial(), True)

# ---------- handle wrap (material 1)
NH = 64; thh = np.linspace(0, TAU, NH + 1)
sh = np.linspace(D.H_S0 + 0.0008, D.H_S1 - 0.0008, 128)
SS, TT = np.meshgrid(sh, thh, indexing="ij")
hgt = D.cord(SS, TT)["h"]; sc = D.handle_scale(SS)
ra = D.H_A * sc + hgt; rb = D.H_B * sc + hgt
pts = np.stack([SS, ra * np.cos(TT), rb * np.sin(TT)], -1)
uvs = np.stack([D.H_U0 + (D.H_S0 - SS) * D.K_H, D.H_V0 + D.H_VSPAN * TT / TAU], -1)
grid(pts, uvs, 1, radial(), True)

# ---------- pommel (material 1)
parc = D.pommel_arc()
prof = D.POMMEL_PROFILE[:-1]
pts = np.stack([np.stack([np.full(NF + 1, s_), D.P_A * k_ * np.cos(thf), D.P_B * k_ * np.sin(thf)], -1) for s_, k_ in prof], 0)
uvs = np.stack([np.stack([D.P_C[0] + a_ * D.K_P * np.cos(thf), D.P_C[1] + a_ * D.K_P * np.sin(thf)], -1) for a_ in parc[:-1]], 0)
grid(pts, uvs, 1, radial(), True)
s_, k_ = D.POMMEL_PROFILE[-2]
ring = np.stack([np.full(NF, s_), D.P_A * k_ * np.cos(thf[:-1]), D.P_B * k_ * np.sin(thf[:-1])], -1)
uvr = np.stack([D.P_C[0] + parc[-2] * D.K_P * np.cos(thf[:-1]), D.P_C[1] + parc[-2] * D.K_P * np.sin(thf[:-1])], -1)
fan((D.POMMEL_PROFILE[-1][0], 0, 0), ring, D.P_C, uvr, 1, (-1, 0, 0))

# ---------- to mesh
bpy.ops.wm.read_factory_settings(use_empty=True)
Vd = np.array(V); P3 = to3(Vd)
def make(name, verts, faces, mats, smooth, uvs):
    me = bpy.data.meshes.new(name); me.from_pydata(verts.tolist(), [], [list(f) for f in faces]); me.update()
    for nm in ("knife_blade", "knife_grip"):
        me.materials.append(bpy.data.materials.get(nm) or bpy.data.materials.new(nm))
    me.polygons.foreach_set("material_index", mats); me.polygons.foreach_set("use_smooth", smooth)
    uvl = me.uv_layers.new(name="map1")
    lu = np.array([uvs[l.vertex_index] for l in me.loops]).ravel(); uvl.data.foreach_set("uv", lu)
    me.update(); me.validate()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
sock = bpy.data.objects.new("socket_hand_R_knife", None); bpy.context.scene.collection.objects.link(sock)
lod0 = make("ghost7_knife_LOD0", P3, F, M, SM, UV); lod0.parent = sock
# weld the closed tube seams only inside smooth grids is not needed (duplicate seam column shares position and normal is recomputed per grid);
# make seam normals continuous by merging custom normals: average normals of coincident verts within smooth faces
import bmesh
def lod(name, ratio):
    ob = lod0.copy(); ob.data = lod0.data.copy(); ob.name = name; ob.data.name = name
    bpy.context.scene.collection.objects.link(ob); ob.parent = sock
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(ob.data); bm.free()
    md = ob.modifiers.new("d", "DECIMATE"); md.ratio = ratio
    bpy.context.view_layer.objects.active = ob
    for x in bpy.context.scene.objects: x.select_set(x == ob)
    bpy.ops.object.modifier_apply(modifier="d"); return ob
lod1 = lod("ghost7_knife_LOD1", 0.35); lod2 = lod("ghost7_knife_LOD2", 0.08)

# seam-continuous normals for LOD0: custom split normals averaged over coincident positions among smooth faces
me = lod0.data
co = np.round(P3 / 2e-6).astype(np.int64)
key = {}
cn = np.array([c_.vector[:] for c_ in me.corner_normals])
lv = np.array([l.vertex_index for l in me.loops])
lsm = np.zeros(len(me.loops), bool)
for p in me.polygons:
    lsm[p.loop_start:p.loop_start + p.loop_total] = p.use_smooth
acc = {}
for li in np.nonzero(lsm)[0]:
    kk = tuple(co[lv[li]]); acc.setdefault(kk, []).append(li)
newn = cn.copy(); merged = 0
for kk, lis in acc.items():
    vs = set(lv[lis].tolist())
    if len(vs) > 1:
        nn = cn[lis].sum(0); L_ = np.linalg.norm(nn)
        if L_ > 1e-9: newn[lis] = nn / L_; merged += 1
me.normals_split_custom_set(newn.tolist())

# ---------- emulate StabProps on the new mesh (bbox code measurement)
cmn = code_measure(P3)
Ln = cmn['L']; share_new = 0.66
blade_idx = sorted({i for f_, m_ in zip(F, M) if m_ == 0 for i in f_})
frac = float(min((P3[i] - cmn['butt']) @ cmn['ax'] for i in blade_idx) / Ln)
a0 = frac * Ln + 0.008; now = Ln - a0; fstretch = float(np.clip((0.25 - 0.008) / now, 1, 1.5))
FR.update(new_code=dict(tip=cmn['tip'].tolist(), butt=cmn['butt'].tolist(), ax=cmn['ax'].tolist(), L=Ln, grip=cmn['grip'].tolist(), flat=None if cmn['flat'] is None else cmn['flat'].tolist(), ext=cmn['ext'].tolist()),
          size_k_old_share=float(np.clip(0.21 / (Ln * 0.57), 1, 1.6)), size_k_new_share=float(np.clip(0.21 / (Ln * share_new), 1, 1.6)),
          blade_start_frac=frac, stretch_f=fstretch, stretch_applies=bool(fstretch >= 1.02 and 0.25 <= frac <= 0.7),
          ang_code_axis_old_vs_new=float(np.degrees(np.arccos(np.clip(np.dot(cmn['ax'], cm['ax']), -1, 1)))),
          ang_code_axis_new_vs_true=float(np.degrees(np.arccos(np.clip(np.dot(cmn['ax'], ax), -1, 1)))),
          grip_shift_mm=(1000 * (cmn['grip'] - g)).tolist(), tip_shift_mm=(1000 * (cmn['tip'] - G(cm['tip']))).tolist(),
          verts=len(V), faces=len(F), tris=int(sum(len(f_) - 2 for f_ in F)), blade_faces=n_blade_faces, slot0_faces=n_slot0, seam_merged=merged,
          lod1_tris=sum(len(p.vertices) - 2 for p in lod1.data.polygons), lod2_tris=sum(len(p.vertices) - 2 for p in lod2.data.polygons),
          true_len=float(D.LB - D.POMMEL_PROFILE[-1][0]), blade_len=D.LB, handle_len=float(-D.POMMEL_PROFILE[-1][0]))
json.dump(FR, open(OUT + "/frame.json", "w"), indent=1)
bpy.ops.object.select_all(action='SELECT')
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='OFF', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='STRIP', embed_textures=False, use_triangles=False)
bpy.ops.export_scene.fbx(filepath=OUT + "/ghost7_prop_knife.fbx", bake_anim=False, **COMMON)
bpy.ops.wm.save_as_mainfile(filepath=OUT + "/knife_new.blend")
print("##FRAME", json.dumps(FR))
