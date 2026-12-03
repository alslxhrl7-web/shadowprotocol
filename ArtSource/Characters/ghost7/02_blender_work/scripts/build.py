# GHOST-7 refinement pipeline (headless Blender 5.2)
# usage: blender -b --factory-startup --python build.py -- [--no-anim]
import bpy, sys, bmesh, json, math, time, os
DBG = os.environ.get("GH_DBG", "")
import numpy as np
from mathutils import Matrix, Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *

ARGS = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
DO_ANIM = '--no-anim' not in ARGS
P = dict(
    weld=2e-5,            # m (after scale)
    smooth_iters=25, taubin_lam=0.5, taubin_mu=-0.53,
    feature_deg=50.0,     # dihedral angle treated as hard feature (kept)
    max_disp=0.006,       # m, clamp of normal-direction displacement
    sharp_deg=40.0,       # auto smooth angle
    lod0_max=20000, lod0_target=19400, lod1_frac=0.5, lod2_frac=0.2,
)
LOG = {}
def log(k, v):
    LOG[k] = v; print("##", k, v)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=SRC + "/ghost7_rigged.fbx")
arm = bpy.data.objects["Armature"]; src = bpy.data.objects["texture_mapping"]
assert [b.name for b in arm.data.bones] and set(b.name for b in arm.data.bones) == set(BONES)
def _mdiff(m): return max(abs(m[i][j] - (1.0 if i == j else 0.0)) for i in range(4) for j in range(4))
assert _mdiff(src.matrix_world) < 1e-5 and _mdiff(arm.matrix_world) < 1e-5
assert _mdiff(src.matrix_parent_inverse) < 1e-5
src.matrix_parent_inverse = Matrix.Identity(4); arm.matrix_world = Matrix.Identity(4)
REST0 = {b.name: (b.head_local.copy(), b.matrix_local.copy()) for b in arm.data.bones}
log("src_tris", sum(len(p.vertices) - 2 for p in src.data.polygons))
log("src_verts", len(src.data.vertices))

# ---------------------------------------------------------------- scale
zs = np.empty(len(src.data.vertices) * 3, np.float32); src.data.vertices.foreach_get("co", zs); zs = zs.reshape(-1, 3)
h0 = float(zs[:, 2].max()); zmin0 = float(zs[:, 2].min())
S = TARGET_H / h0
log("src_height_m", round(h0, 5)); log("scale_factor", round(S, 6)); log("src_min_z", zmin0)
src.data.transform(Matrix.Scale(S, 4))
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
for eb in arm.data.edit_bones:
    roll = eb.roll
    eb.head = eb.head * S; eb.tail = eb.tail * S; eb.roll = roll
bpy.ops.object.mode_set(mode='OBJECT')
rot_err = max(
              max(abs(x) for r in (REST0[b.name][1].to_3x3() - b.matrix_local.to_3x3()) for x in r) for b in arm.data.bones)
pos_err = max((REST0[b.name][0] * S - b.head_local).length for b in arm.data.bones)
log("rest_rot_max_abs_diff", rot_err); log("rest_pos_max_err_m", pos_err)
assert rot_err < 1e-4 and pos_err < 1e-5

# ---------------------------------------------------------------- mesh cleanup
o = src
o.name = "ghost7_LOD0"; o.data.name = "ghost7_LOD0"
bpy.context.view_layer.objects.active = o; o.select_set(True)
had_custom = o.data.has_custom_normals
bpy.ops.mesh.customdata_custom_splitnormals_clear()
log("removed_custom_normals", had_custom)
me = o.data
bm = bmesh.new(); bm.from_mesh(me)
nv0 = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=P["weld"])
log("weld_removed_verts", nv0 - len(bm.verts))
r = bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-6)
loose_v = [v for v in bm.verts if not v.link_faces]
loose_e = [e for e in bm.edges if not e.link_faces]
bmesh.ops.delete(bm, geom=loose_e, context='EDGES'); bmesh.ops.delete(bm, geom=[v for v in loose_v if v.is_valid], context='VERTS')
log("loose_removed", len(loose_v) + len(loose_e))
# tiny disconnected shells (AI debris)
bm.verts.ensure_lookup_table()
seen = set(); shells = []
for v in bm.verts:
    if v.index in seen: continue
    stack = [v]; comp = []; seen.add(v.index)
    while stack:
        x = stack.pop(); comp.append(x)
        for e in x.link_edges:
            y = e.other_vert(x)
            if y.index not in seen: seen.add(y.index); stack.append(y)
    shells.append(comp)
shells.sort(key=len, reverse=True)
small = [c for c in shells if len(c) < 12]
for c in small: bmesh.ops.delete(bm, geom=c, context='VERTS')
log("shells", [len(c) for c in shells[:8]] + (["..."] if len(shells) > 8 else []))
log("small_shells_removed", len(small))
before = {f.index: f.normal.copy() for f in bm.faces}
bm.faces.ensure_lookup_table()
nrm_before = [f.normal.copy() for f in bm.faces]
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
flipped = sum(1 for f, n in zip(bm.faces, nrm_before) if f.normal.dot(n) < 0)
log("faces_flipped_to_consistent", flipped)
log("boundary_edges_after_weld", sum(1 for e in bm.edges if e.is_boundary))
bm.to_mesh(me); bm.free(); me.update()

# ---------------------------------------------------------------- feature-preserving surface denoise
def vgroup_weights(obj, names):
    idx = {obj.vertex_groups[n].index for n in names if n in obj.vertex_groups}
    w = np.zeros(len(obj.data.vertices), np.float32)
    for v in obj.data.vertices:
        for g in v.groups:
            if g.group in idx: w[v.index] += g.weight
    return np.clip(w, 0, 1)

def visor_mask(obj, head, E):
    """vertices of the head whose texels are cyan (visor) + 2 neighbour rings -> protected from smoothing"""
    im = next(i for i in bpy.data.images if i.name == "base_color")
    w, h = im.size; px = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(px); px = px.reshape(h, w, 4)
    me = obj.data; nl = len(me.loops)
    uv = np.empty(nl * 2); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    lv = np.empty(nl, np.int64); me.loops.foreach_get("vertex_index", lv)
    xs = np.clip((uv[:, 0] % 1.0) * w, 0, w - 1).astype(int); ys = np.clip((uv[:, 1] % 1.0) * h, 0, h - 1).astype(int)
    c = px[ys, xs]
    cy = (c[:, 2] > 0.45) & (c[:, 0] < 0.4) & (c[:, 2] - c[:, 0] > 0.2)
    m = np.zeros(len(me.vertices), bool); m[lv[cy]] = True
    m &= head > 0.5
    for _ in range(2):
        nb = m.copy(); nb[E[:, 0][m[E[:, 1]]]] = True; nb[E[:, 1][m[E[:, 0]]]] = True; m = nb
    return m.astype(float)

def denoise(obj):
    me = obj.data; n = len(me.vertices)
    P0 = np.empty(n * 3); me.vertices.foreach_get("co", P0); P0 = P0.reshape(-1, 3)
    E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
    bm = bmesh.new(); bm.from_mesh(me); bm.edges.ensure_lookup_table()
    fixed = np.zeros(n, bool)
    feat = 0
    for e in bm.edges:
        if len(e.link_faces) != 2:
            fixed[e.verts[0].index] = fixed[e.verts[1].index] = True
        elif e.calc_face_angle(0) > math.radians(P["feature_deg"]):
            fixed[e.verts[0].index] = fixed[e.verts[1].index] = True; feat += 1
    bm.verts.ensure_lookup_table()
    VN = np.array([v.normal[:] for v in bm.verts]); bm.free()
    deg = np.bincount(E.ravel(), minlength=n).astype(float); deg[deg == 0] = 1
    # hands: keep (fingers are thin); face/visor area keep
    hands = vgroup_weights(obj, ["LeftHand", "RightHand"])
    head = vgroup_weights(obj, ["Head"])
    visor = visor_mask(obj, head, E)
    wgt = np.where(fixed, 0.0, 1.0) * (1 - hands) * (1 - visor)
    log("denoise_visor_protected_verts", int(visor.sum()))
    X = P0.copy()
    def lap(X):
        acc = np.zeros_like(X)
        np.add.at(acc, E[:, 0], X[E[:, 1]]); np.add.at(acc, E[:, 1], X[E[:, 0]])
        return acc / deg[:, None] - X
    for _ in range(P["smooth_iters"]):
        X = X + P["taubin_lam"] * wgt[:, None] * lap(X)
        X = X + P["taubin_mu"] * wgt[:, None] * lap(X)
    D = X - P0
    dn = np.einsum('ij,ij->i', D, VN)
    dn = np.clip(dn, -P["max_disp"], P["max_disp"])
    Pn = P0 + VN * dn[:, None]
    me.vertices.foreach_set("co", Pn.ravel()); me.update()
    log("denoise_feature_edges", feat)
    log("denoise_fixed_verts", int(fixed.sum()))
    log("denoise_disp_mm_mean/p99/max", [round(float(np.abs(dn).mean() * 1000), 3), round(float(np.percentile(np.abs(dn), 99) * 1000), 3), round(float(np.abs(dn).max() * 1000), 3)])
denoise(o)

# ---------------------------------------------------------------- weights
def fix_weights(obj):
    bpy.context.view_layer.objects.active = obj
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.ops.object.vertex_group_clean(group_select_mode='ALL', limit=0.001)
    bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL', limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL', lock_active=False)
    bad = 0; mx = 0; unw = 0
    deform = {obj.vertex_groups[b].index for b in BONES if b in obj.vertex_groups}
    for v in obj.data.vertices:
        gs = [g for g in v.groups if g.group in deform and g.weight > 0]
        mx = max(mx, len(gs)); s_ = sum(g.weight for g in gs)
        if not gs: unw += 1
        elif abs(s_ - 1) > 1e-3: bad += 1
    return dict(max_influences=mx, unnormalized=bad, unweighted=unw)

# ---------------------------------------------------------------- decimate LOD0 (protect head/visor + hands)
def tris(obj): return sum(len(p.vertices) - 2 for p in obj.data.polygons)
def decimate_to(obj, target, protect):
    g = obj.vertex_groups.get("_dec") or obj.vertex_groups.new(name="_dec")
    for i, w in enumerate(protect):
        g.add([i], float(1.0 - w), 'REPLACE')
    lo, hi = 0.05, 1.0; best = None
    dg = bpy.context.evaluated_depsgraph_get()
    for _ in range(14):
        mid = (lo + hi) / 2
        m = obj.modifiers.new("dec", 'DECIMATE'); m.ratio = mid; m.vertex_group = "_dec"; m.vertex_group_factor = 3.0
        m.use_collapse_triangulate = True
        while obj.modifiers.find("dec") > 0: obj.modifiers.move(obj.modifiers.find("dec"), obj.modifiers.find("dec") - 1)
        dg.update(); ev = obj.evaluated_get(dg); t = sum(len(p.vertices) - 2 for p in ev.data.polygons)
        obj.modifiers.remove(m)
        if t > target: hi = mid
        else:
            lo = mid; best = (mid, t)
        if best and target - best[1] < target * 0.01: break
    ratio = best[0]
    m = obj.modifiers.new("dec", 'DECIMATE'); m.ratio = ratio; m.vertex_group = "_dec"; m.vertex_group_factor = 3.0
    m.use_collapse_triangulate = True
    while obj.modifiers.find("dec") > 0: obj.modifiers.move(obj.modifiers.find("dec"), obj.modifiers.find("dec") - 1)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier="dec")
    obj.vertex_groups.remove(obj.vertex_groups["_dec"])
    return ratio

def uv_seam_mask(obj):
    """1 for vertices on a UV island border (loops of the vertex carry different UVs)"""
    me = obj.data; nl = len(me.loops)
    uv = np.empty(nl * 2); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
    lv = np.empty(nl, np.int64); me.loops.foreach_get("vertex_index", lv)
    n = len(me.vertices)
    mn = np.full((n, 2), np.inf); mx = np.full((n, 2), -np.inf)
    np.minimum.at(mn, lv, uv); np.maximum.at(mx, lv, uv)
    return ((mx - mn).max(axis=1) > 1e-5).astype(float)

def protect_mask(obj, strength=1.0, seam=1.0):
    hd = vgroup_weights(obj, ["Head", "Neck"]); hn = vgroup_weights(obj, ["LeftHand", "RightHand"])
    sm = uv_seam_mask(obj); LOG.setdefault("uv_seam_vertex_fraction", round(float(sm.mean()), 3))
    return np.clip(np.maximum(np.maximum(hd, hn) * strength, sm * seam), 0, 1)

t_clean = tris(o)
log("lod0_tris_before_decimate", t_clean)
if t_clean > P["lod0_max"] and "nodec" not in DBG:
    r0 = decimate_to(o, P["lod0_target"], protect_mask(o, 0.9))
    log("lod0_decimate_ratio", round(r0, 4))
log("lod0_tris", tris(o))

def finish_shading(obj):
    bpy.context.view_layer.objects.active = obj
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.ops.object.shade_smooth()
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.normals_make_consistent(inside=False)
    if "nosharp" not in DBG: bpy.ops.mesh.set_sharpness_by_angle(angle=math.radians(P["sharp_deg"]), extend=False)
    bpy.ops.mesh.select_all(action='DESELECT')
    bpy.ops.object.mode_set(mode='OBJECT')
    return sum(1 for e in obj.data.edges if e.use_edge_sharp)

log("lod0_weights", fix_weights(o))
log("lod0_sharp_edges", finish_shading(o))
import texproc
AO_IMG = texproc.bake_ao(o)
log("ao_baked", list(AO_IMG.size))

# ---------------------------------------------------------------- LOD1 / LOD2
lods = [o]
for i, frac in ((1, P["lod1_frac"]), (2, P["lod2_frac"])):
    c = o.copy(); c.data = o.data.copy(); c.name = f"ghost7_LOD{i}"; c.data.name = f"ghost7_LOD{i}"
    sc.collection.objects.link(c)
    for m in c.modifiers:
        if m.type == 'ARMATURE': m.object = arm
    decimate_to(c, int(tris(o) * frac), protect_mask(c, 0.6 if i == 1 else 0.3, seam=0.9 if i == 1 else 0.7))
    log(f"lod{i}_weights", fix_weights(c))
    finish_shading(c)
    log(f"lod{i}_tris", tris(c))
    lods.append(c)
for c in lods:
    c.parent = arm; c.matrix_parent_inverse = Matrix.Identity(4)
    assert any(m.type == 'ARMATURE' and m.object == arm for m in c.modifiers)

def hood_uv_mask(obj, size=2048):
    """UV-space mask of the hood / face-mask faces (Head weight > 0.5) minus the cyan visor, 2 px dilated"""
    head = vgroup_weights(obj, ["Head"])
    me = obj.data; nl = len(me.loops)
    uv = np.empty(nl * 2); me.uv_layers.active.data.foreach_get("uv", uv); uv = uv.reshape(-1, 2) * size
    E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
    visor = visor_mask(obj, head, E) > 0
    mask = np.zeros((size, size), np.float32)
    for p in me.polygons:
        vs = list(p.vertices)
        if min(head[vs]) < 0.5 or visor[vs].any(): continue
        ls = list(p.loop_indices)
        for k in range(1, len(ls) - 1):
            a, b, c = uv[ls[0]], uv[ls[k]], uv[ls[k + 1]]
            x0, x1 = int(max(0, np.floor(min(a[0], b[0], c[0])))), int(min(size - 1, np.ceil(max(a[0], b[0], c[0]))))
            y0, y1 = int(max(0, np.floor(min(a[1], b[1], c[1])))), int(min(size - 1, np.ceil(max(a[1], b[1], c[1]))))
            if x1 < x0 or y1 < y0: continue
            X, Y = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(d) < 1e-12: continue
            l1 = ((b[1] - c[1]) * (X - c[0]) + (c[0] - b[0]) * (Y - c[1])) / d
            l2 = ((c[1] - a[1]) * (X - c[0]) + (a[0] - c[0]) * (Y - c[1])) / d
            inside = (l1 >= -0.02) & (l2 >= -0.02) & (1 - l1 - l2 >= -0.02)
            mask[y0:y1 + 1, x0:x1 + 1][inside] = 1.0
    for _ in range(2):
        m = mask.copy()
        m[1:] = np.maximum(m[1:], mask[:-1]); m[:-1] = np.maximum(m[:-1], mask[1:])
        m[:, 1:] = np.maximum(m[:, 1:], mask[:, :-1]); m[:, :-1] = np.maximum(m[:, :-1], mask[:, 1:])
        mask = m
    LOG["hood_uv_mask_fraction"] = round(float(mask.mean()), 4)
    return mask

# ---------------------------------------------------------------- textures
import texproc
texdir = EXP + "/textures"
imgs = {i.name: i for i in bpy.data.images}
HOOD = hood_uv_mask(o)
tex_info = texproc.process(imgs["base_color"], imgs["normal"], imgs["orm"], texdir, LOG, ao_img=AO_IMG, flatten_mask=HOOD)
bpy.data.images.remove(AO_IMG)
mat = o.data.materials[0]; mat.name = "ghost7_mat"
nb = bpy.data.images.load(texdir + "/ghost7_base_color.png"); nb.name = "ghost7_base_color"
nn = bpy.data.images.load(texdir + "/ghost7_normal.png"); nn.name = "ghost7_normal"
no = bpy.data.images.load(texdir + "/ghost7_orm.png"); no.name = "ghost7_orm"
wire_material(mat, nb, nn, no) if "notex" not in DBG else wire_material(mat, imgs["base_color"], imgs["normal"], imgs["orm"])
for c in lods:
    c.data.materials.clear(); c.data.materials.append(mat)
for name in (("base_color", "normal", "orm") if "notex" not in DBG else ()):
    bpy.data.images.remove(imgs[name])

# ---------------------------------------------------------------- final checks on rest
dg = bpy.context.evaluated_depsgraph_get()
def eval_coords(obj):
    ev = obj.evaluated_get(dg); m = ev.to_mesh()
    a = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", a); ev.to_mesh_clear()
    return (np.array(obj.matrix_world) [:3, :3] @ a.reshape(-1, 3).T).T + np.array(obj.matrix_world)[:3, 3]
c0 = eval_coords(o)
log("final_height_m", round(float(c0[:, 2].max() - 0), 4)); log("final_min_z_m", round(float(c0[:, 2].min()), 5))
log("hips_height_rest_m", round(arm.data.bones["Hips"].head_local.z, 4))
log("bbox_xy", [round(float(c0[:, 0].min()), 3), round(float(c0[:, 0].max()), 3), round(float(c0[:, 1].min()), 3), round(float(c0[:, 1].max()), 3)])

# ---------------------------------------------------------------- animations
CLIPINFO = {}
if DO_ANIM:
    import animproc
    CLIPINFO = animproc.load_all(arm, o, REST0, S, LOG)

for a in bpy.data.actions: a.use_fake_user = True
arm.animation_data_create(); arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)
sc.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=(WORK + "/ghost7_work.blend") if not DBG else os.environ["GH_DBG_OUT"], compress=True)
json.dump(dict(params=P, log=LOG, clips=CLIPINFO, scale=S), open(WORK + "/build_log.json", "w"), indent=1, default=str)
print("BUILD DONE")
