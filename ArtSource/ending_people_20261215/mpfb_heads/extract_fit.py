# Step 2 (2026-12-15 MPFB head pass): cut the head + neck out of <Name>_mpfb_full.blend, move/scale it onto the body rig
# (MPFB joint-head -> body Head bone, joint-neck -> body Neck bone, neck stretched in between), make game textures.
# Output: mpfb_heads/<Name>_head.blend (objects <Name>_HeadSkin/_Eyes/_Brows/_Lashes/_Hair in body space, no rig)
#         mpfb_heads/tex/<Name>_{Skin,Hair,Brow,Lash,Eye}_{BaseColor,Normal,Mask}.png
# usage: blender -b --factory-startup --python extract_fit.py -- [names...]
import bpy, bmesh, sys, os, json, math
import numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mh_common import raster, grow

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.dirname(HERE)
USR = "C:/Users/나민재/AppData/Roaming/Blender Foundation/Blender/5.2/extensions/.user/blender_org/mpfb/data"
TEX = os.path.join(HERE, "tex"); os.makedirs(TEX, exist_ok=True)
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}
# head height (chin -> crown) as a fraction of body height: adult men ~1/7.5, a short woman ~1/7.1
HEADFRAC = {"FamilyA": 1 / 7.3, "FamilyB": 1 / 7.6, "Lawyer": 1 / 7.45, "Paramedic": 1 / 7.5}
# skin target (sRGB, sampled from each body's hand skin; paramedic wears gloves -> same tone as the lawyer)
SKIN = {"FamilyA": (0.68, 0.47, 0.37), "FamilyB": (0.67, 0.45, 0.34), "Lawyer": (0.67, 0.455, 0.35), "Paramedic": (0.64, 0.42, 0.31)}  # warm Korean skin; the cyan corridor light takes a lot of the red out
# hair base colour (sRGB) and grey mix
HAIR_PUFF = {"FamilyA": 0.14}
HAIR_SHELL = {}
CURL = {"FamilyA"}   # perm curls: swirl strand texture + lumpy volume
SCALP_D = 0.022   # skin closer than this to the hair cards is scalp
HAIR = {"FamilyA": ((0.10, 0.085, 0.075), 0.0), "FamilyB": ((0.085, 0.075, 0.068), 0.0),
        "Lawyer": ((0.09, 0.08, 0.074), 0.0), "Paramedic": ((0.085, 0.075, 0.068), 0.0)}   # black-brown, light enough for strands to read
SRC = {"FamilyA": {"hair": "short01", "eyebrows": "eyebrow010", "eyelashes": "eyelashes02"},
       "FamilyB": {"hair": "short02", "eyebrows": "eyebrow008", "eyelashes": "eyelashes01"},
       "Lawyer": {"hair": "short04", "eyebrows": "eyebrow004", "eyelashes": "eyelashes01"},
       "Paramedic": {"hair": "short01", "eyebrows": "eyebrow009", "eyelashes": "eyelashes01"}}
ADJ = {"FamilyA": (0, -0.011, 0.047), "FamilyB": (0, -0.023, 0.05), "Lawyer": (0, -0.04, 0.062), "Paramedic": (0, -0.022, 0.05)}  # measured: nose tip/chin of the old VARCO face; per-person (dx, dy, dz) nudge of the head placement, metres
BODY = os.environ.get("EP_BODY_DIR") or HERE   # where <Name>_body_copy.blend (or _final.blend via EP_BODY_SUFFIX) lives
BSUF = os.environ.get("EP_BODY_SUFFIX") or "_body_copy"


def srgb2lin(c):
    c = np.asarray(c, dtype=np.float32); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin2srgb(c):
    c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def mhmat(path):
    d = {}
    for l in open(path, encoding="utf-8", errors="ignore"):
        p = l.split(None, 1)
        if len(p) == 2: d[p[0]] = p[1].strip()
    return d


def load_px(path):
    im = bpy.data.images.load(path); im.colorspace_settings.name = "Non-Color"
    W, H = im.size; a = np.array(im.pixels[:], dtype=np.float32).reshape(H, W, 4)
    bpy.data.images.remove(im); return a


def save_px(a, path):
    H, W = a.shape[:2]
    im = bpy.data.images.new("o", W, H, alpha=True); im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.ascontiguousarray(a, dtype=np.float32).ravel())
    im.filepath_raw = path; im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)


def resize(a, W, H):
    im = bpy.data.images.new("r", a.shape[1], a.shape[0], alpha=True, float_buffer=True)
    im.pixels.foreach_set(np.ascontiguousarray(a, dtype=np.float32).ravel()); im.scale(W, H)
    out = np.array(im.pixels[:], dtype=np.float32).reshape(H, W, 4); bpy.data.images.remove(im); return out


def box(a, r):
    # separable box blur (edge clamp)
    for ax in (0, 1):
        p = np.concatenate([np.repeat(np.take(a, [0], ax), r + 1, ax), a, np.repeat(np.take(a, [-1], ax), r, ax)], ax)
        c = np.cumsum(p, ax)
        a = (np.take(c, range(2 * r + 1, c.shape[ax]), ax) - np.take(c, range(0, c.shape[ax] - 2 * r - 1), ax)) / (2 * r + 1)
    return a


def normal_from_height(h, strength):
    gy, gx = np.gradient(h)
    n = np.dstack([-gx * strength, -gy * strength, np.ones_like(h)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    out = np.ones(h.shape + (4,), np.float32); out[..., :3] = n * 0.5 + 0.5; return out


def flat_normal(W, H):
    a = np.ones((H, W, 4), np.float32); a[..., 0] = 0.5; a[..., 1] = 0.5; return a


def mask(W, H, smooth, ao=None):
    a = np.zeros((H, W, 4), np.float32); a[..., 1] = 1.0 if ao is None else ao; a[..., 3] = smooth; return a


def build_glasses(n, head, eyes):
    """thin metal frame (rims + bridge + temples) as tube curves converted to mesh, fitted to the eyes and head width"""
    ev = [v.co.copy() for v in eyes.data.vertices]
    cx = sum(v.x for v in ev) / len(ev)
    L = [v for v in ev if v.x > cx]; R = [v for v in ev if v.x <= cx]
    def eye(vs):
        c = sum(vs, Vector()) / len(vs); return c, min(v.y for v in vs)
    (cl, fl), (cr, fr) = eye(L), eye(R)
    yf = min(fl, fr) - 0.012          # frame plane in front of the corneas
    hv = [v.co for v in head.data.vertices]
    ez = (cl.z + cr.z) / 2 + 0.002
    band = [v for v in hv if abs(v.z - ez) < 0.012]
    hw_front = lambda y: max(abs(v.x - cx) for v in band if abs(v.y - y) < 0.01)
    curves = []
    def add_curve(pts, closed, r):
        cu = bpy.data.curves.new("g", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = r; cu.bevel_resolution = 1
        sp = cu.splines.new("POLY"); sp.points.add(len(pts) - 1)
        for i, p in enumerate(pts): sp.points[i].co = (p[0], p[1], p[2], 1)
        sp.use_cyclic_u = closed
        o = bpy.data.objects.new("g", cu); bpy.context.scene.collection.objects.link(o); curves.append(o)
    HWD, HHT, RAD = 0.0255, 0.0165, 0.009
    rims = {}
    for side, c in (("L", cl), ("R", cr)):
        sx = 1 if side == "L" else -1
        mx = c.x + sx * 0.002
        pts = []
        for k in range(4):
            qx = (1, -1, -1, 1)[k]; qz = (1, 1, -1, -1)[k]
            ccx = mx + qx * (HWD - RAD); ccz = ez + qz * (HHT - RAD) - (0.002 if qz < 0 else 0)
            a0 = (0, 90, 180, 270)[k]
            for j in range(7):
                a = math.radians(a0 + j * 15)
                # slight wrap: outer side sits a little further back
                px = ccx + RAD * math.cos(a); pz = ccz + RAD * math.sin(a)
                py = yf + 0.004 * ((px - cx) * sx > HWD) + 0.0035 * max(0.0, ((px - cx) * sx - 0.02) / 0.03)
                pts.append((px, py, pz))
        add_curve(pts, True, 0.0009)
        rims[side] = (mx + sx * HWD, mx - sx * HWD)
    # bridge
    bx0 = rims["R"][1]; bx1 = rims["L"][1]
    add_curve([(bx0, yf, ez + 0.006), (cx, yf - 0.001, ez + 0.009), (bx1, yf, ez + 0.006)], False, 0.0008)
    # temples to just above the ears
    for side in ("L", "R"):
        sx = 1 if side == "L" else -1
        x0 = rims[side][0]
        y1 = yf + 0.025; w1 = hw_front(y1) + 0.004
        y2 = yf + 0.095; w2 = hw_front(min(y2, max(v.y for v in band) - 0.02)) + 0.003
        add_curve([(x0, yf + 0.004, ez + 0.006), (cx + sx * max(w1, abs(x0 - cx) + 0.002), y1, ez + 0.006),
                   (cx + sx * w2, y2, ez + 0.002), (cx + sx * (w2 - 0.002), y2 + 0.014, ez - 0.016)], False, 0.0009)
    bpy.ops.object.select_all(action="DESELECT")
    for o in curves: o.select_set(True)
    bpy.context.view_layer.objects.active = curves[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.join()
    g = bpy.context.view_layer.objects.active; g.name = n + "_Glasses"
    # UVs: everything on one texel of a tiny metal texture
    if not g.data.uv_layers: g.data.uv_layers.new(name="UVMap")
    for d in g.data.uv_layers.active.data: d.uv = (0.5, 0.5)
    for p in g.data.polygons: p.use_smooth = True
    return g


SYS_T = "C:/Users/나민재/AppData/Roaming/Blender Foundation/Blender/5.2/extensions/blender_org/mpfb/data/targets"
BLINK_T = [("expression/units/asian/eye-left-closure", 1.0), ("expression/units/asian/eye-right-closure", 1.0),
           ("eyes/l-eye-height2-incr", -0.3), ("eyes/r-eye-height2-incr", -0.3)]   # undo the 0.3 eye opening of build_head


def blink_store(h, parts):
    import addon_utils
    addon_utils.enable("bl_ext.blender_org.mpfb", default_set=True, persistent=False)
    from bl_ext.blender_org.mpfb.services.targetservice import TargetService
    me = h.data; nv = len(me.vertices)
    base = np.empty(nv * 3, np.float32); me.vertices.foreach_get("co", base); base = base.reshape(-1, 3)
    d = np.zeros((nv, 3), np.float32)
    for t, w in BLINK_T:
        TargetService.load_target(h, os.path.join(SYS_T, t + ".target.gz"), weight=1.0)
        kb = me.shape_keys.key_blocks[-1]
        c = np.empty(nv * 3, np.float32); kb.data.foreach_get("co", c)
        d += (c.reshape(-1, 3) - base) * w
        h.shape_key_remove(kb)
    h.shape_key_clear()
    M3 = np.array(h.matrix_world.to_3x3())
    dw = d @ M3.T
    a = me.attributes.new("blink_d", "FLOAT_VECTOR", "POINT"); a.data.foreach_set("vector", dw.ravel())
    # eyelashes follow through their mhclo binding (3 base verts + weights)
    lash = parts.get("eyelashes")
    if lash is not None:
        src = os.path.join(USR, "eyelashes", SRC[h.name.replace("_MPFB", "")]["eyelashes"], SRC[h.name.replace("_MPFB", "")]["eyelashes"] + ".mhclo")
        rows = []; on = False
        for line in open(src, encoding="utf-8", errors="ignore"):
            t_ = line.split()
            if not t_: continue
            if t_[0] == "verts": on = True; continue
            if on:
                if len(t_) >= 6 and t_[0].lstrip("-").isdigit():
                    rows.append((int(t_[0]), int(t_[1]), int(t_[2]), float(t_[3]), float(t_[4]), float(t_[5])))
                elif len(t_) >= 1 and t_[0].lstrip("-").isdigit() and len(t_) < 6:
                    rows.append((int(t_[0]), int(t_[0]), int(t_[0]), 1.0, 0.0, 0.0))
                else:
                    on = False
        nl = len(lash.data.vertices)
        ld = np.zeros((nl, 3), np.float32)
        for i, r in enumerate(rows[:nl]):
            ld[i] = dw[r[0]] * r[3] + dw[r[1]] * r[4] + dw[r[2]] * r[5]
        a2 = lash.data.attributes.new("blink_d", "FLOAT_VECTOR", "POINT"); a2.data.foreach_set("vector", ld.ravel())
        print("BLINK lash rows", len(rows), "verts", nl, "max", float(np.abs(ld).max()))
    print("BLINK base max", float(np.abs(dw).max()), "moved", int((np.abs(dw).max(1) > 1e-5).sum()))


def blink_scale(objs, s):
    for o in objs:
        a = o.data.attributes.get("blink_d")
        if a is None: continue
        v = np.empty(len(a.data) * 3, np.float32); a.data.foreach_get("vector", v); a.data.foreach_set("vector", v * s)


names = (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []) or list(HEIGHT)
report = {}
for n in names:
    # ---------- body reference (bones only) ----------
    bpy.ops.wm.open_mainfile(filepath=f"{BODY}/{n}{BSUF}.blend")
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    BH = arm.matrix_world @ arm.data.bones["Head"].head_local
    BN = arm.matrix_world @ arm.data.bones["Neck"].head_local
    # ---------- MPFB ----------
    bpy.ops.wm.open_mainfile(filepath=f"{HERE}/{n}_mpfb_full.blend")
    h = bpy.data.objects[n + "_MPFB"]; info = json.loads(h["ep_info"])
    for m in list(h.modifiers): h.modifiers.remove(m)
    parts = {k: bpy.data.objects[v] for k, v in info["parts"].items()}
    for o in parts.values():
        for m in list(o.modifiers): o.modifiers.remove(m)
        mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
    bpy.context.view_layer.update()

    # ---------- blink: MPFB expression targets (asian eye closure), minus the eye-opening tweak, stored as a vertex attribute ----------
    blink_store(h, parts)

    def gcenter(name):
        gi = h.vertex_groups[name].index
        ps = [h.matrix_world @ v.co for v in h.data.vertices if any(g.group == gi for g in v.groups)]
        return sum(ps, Vector()) / len(ps)
    JH, JN = gcenter("joint-head"), gcenter("joint-neck")
    # delete helper geometry
    bi = h.vertex_groups["body"].index
    bm = bmesh.new(); bm.from_mesh(h.data)
    dl = bm.verts.layers.deform.active
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if bi not in v[dl]], context="VERTS")
    co = np.array([(h.matrix_world @ v.co)[:] for v in bm.verts])
    top = co[:, 2].max()
    front = (np.abs(co[:, 0]) < 0.012) & (co[:, 1] < JH.y - 0.07) & (co[:, 2] > JN.z)
    chin = co[front, 2].min()
    Hm = top - chin
    s = HEIGHT[n] * HEADFRAC[n] / Hm
    # keep the neck from a little below joint-neck (the body cut decides the final seam later)
    zc = JN.z - 0.12   # neck + upper chest: below the collar it is pushed inside the clothes in the merge step
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if min(v.co.z for v in f.verts) < zc], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(h.data); bm.free()
    # remove all MPFB vertex groups (weights come from the body later)
    h.vertex_groups.clear()

    # rigid placement: MPFB joint-head -> body Head bone (+ per-person nudge). The neck keeps its natural length and runs
    # down into the collar; the seam is made against the body in the merge step.
    offH = Vector(BH) - JH * s + Vector(ADJ.get(n, (0, 0, 0)))
    for o in [h] + list(parts.values()):
        M = o.matrix_world.copy()
        for v in o.data.vertices: v.co = (M @ v.co) * s + offH
        o.matrix_world = Matrix.Identity(4)
    bpy.context.view_layer.update()
    blink_scale([h] + list(parts.values()), s)
    hair = parts["hair"]
    # perm volume for the mother: puff the hair cards out from the skull centre
    if HAIR_PUFF.get(n):
        hc0 = sum((v.co for v in h.data.vertices), Vector()) / len(h.data.vertices)
        hc0.z = max(v.co.z for v in h.data.vertices) - 0.11
        for v in hair.data.vertices:
            d = v.co - hc0; v.co = hc0 + d * (1 + HAIR_PUFF[n] * max(0.0, min(1.0, (v.co.z - hc0.z + 0.06) / 0.1)))
    # hair shape: optional squash toward the scalp (mother's perm), relax lumps, never closer than 4 mm to the skin
    from mathutils.bvhtree import BVHTree as _BVH
    sb = _BVH.FromObject(h, bpy.context.evaluated_depsgraph_get())
    hv_ = [v.co.copy() for v in hair.data.vertices]
    if n in HAIR_SHELL:
        # uniform shrink about the skull centre keeps the card layers in order (a per-vertex squash makes them coincide -> grid)
        sxy, sz = HAIR_SHELL[n]
        hcz = sum((v.co for v in h.data.vertices if v.co.z > BH.z + 0.04), Vector()); cntz = sum(1 for v in h.data.vertices if v.co.z > BH.z + 0.04)
        cc = hcz / cntz; top = max(v.co.z for v in h.data.vertices)
        cc.z = top - 0.10
        for i, p in enumerate(hv_):
            d = p - cc; hv_[i] = cc + Vector((d.x * sxy, d.y * sxy, d.z * sz))
    bm_ = bmesh.new(); bm_.from_mesh(hair.data); bm_.verts.ensure_lookup_table()
    for i, v in enumerate(bm_.verts): v.co = hv_[i]
    for _ in range(0 if n in HAIR_SHELL else 3):   # curls keep their shape
        pos = [v.co.copy() for v in bm_.verts]
        for v in bm_.verts:
            if v.is_boundary or not v.link_edges: continue
            nb = sum((pos[e.other_vert(v).index] for e in v.link_edges), Vector()) / len(v.link_edges)
            v.co = pos[v.index].lerp(nb, 0.45)
    if n in CURL:   # the puffed front edge stands off the forehead and casts a band of shadow: taper it down onto the skin
        fr = [v for v in bm_.verts if v.co.y < BH.y - 0.03]
        edge = [v.co.copy() for v in fr if v.is_boundary and v.co.z < BH.z + 0.16]
        rep_edge = len(edge)
        if fr and edge:
            from mathutils.kdtree import KDTree
            kd = KDTree(len(edge))
            for i, e in enumerate(edge): kd.insert(e, i)
            kd.balance()
            for v in fr:
                loc, nor, fi, d = sb.find_nearest(v.co, 0.08)
                if loc is None: continue
                t = min(1.0, max(0.0, kd.find(v.co)[2] / 0.035))
                sd = (v.co - loc).dot(nor)
                want = 0.002 + max(0.0, sd - 0.002) * (t * t * (3 - 2 * t))
                v.co = loc + nor * want + (v.co - loc - nor * sd)
            print("CURLFRONT edge verts", rep_edge, "front verts", len(fr))
    for v in bm_.verts:
        loc, nor, fi, d = sb.find_nearest(v.co, 0.05)
        if loc is None: continue
        sd = (v.co - loc).dot(nor)
        if sd < 0.004 if n not in CURL else sd < 0.0015: v.co = v.co + nor * ((0.004 if n not in CURL else 0.0015) - sd)
    from mathutils import noise as _nz   # clumps: curls for the perm, fine strand-bunch relief for the men
    amp, fq = (0.006, 38.0) if n in CURL else (0.002, 60.0)
    for v in bm_.verts:
        loc, nor, fi, d = sb.find_nearest(v.co, 0.08)
        if loc is None: continue
        v.co = v.co + nor * (amp * (1.0 + _nz.noise(v.co * fq)))
    bm_.to_mesh(hair.data); bm_.free(); hair.data.update()
    # never taller than the body: hair top <= body height
    top_all = max(max(v.co.z for v in o.data.vertices) for o in [h] + list(parts.values()))
    dz = min(0.0, HEIGHT[n] - 0.003 - top_all)
    if dz < 0:
        for o in [h] + list(parts.values()):
            for v in o.data.vertices: v.co.z += dz

    # ---------- skin texture: atlas of the head UV islands (main island at source resolution) ----------
    me = h.data
    skin_mat = mhmat(f"{USR}/skins/{info['skin']}/{info['skin']}.mhmat")
    src = load_px(f"{USR}/skins/{info['skin']}/{skin_mat['diffuseTexture']}")
    SH, SW = src.shape[:2]
    bm = bmesh.new(); bm.from_mesh(me); uvL = bm.loops.layers.uv.active; bm.faces.ensure_lookup_table()
    par = list(range(len(bm.faces)))
    def root(i):
        while par[i] != i: par[i] = par[par[i]]; i = par[i]
        return i
    for e in bm.edges:
        if len(e.link_faces) != 2: continue
        fa, fb = e.link_faces
        same = True
        for vv in e.verts:
            ua = next(l[uvL].uv for l in fa.loops if l.vert == vv); ub = next(l[uvL].uv for l in fb.loops if l.vert == vv)
            if (ua - ub).length > 1e-5: same = False
        if same: par[root(fa.index)] = root(fb.index)
    isl = {}
    for f in bm.faces: isl.setdefault(root(f.index), []).append(f)
    isl = sorted(isl.values(), key=len, reverse=True)
    CW, CH, PADP = 1024, 2048, 4
    canvas_rects = []
    cx, cy = None, 4
    for k, fs in enumerate(isl):
        us = np.array([l[uvL].uv[:] for f in fs for l in f.loops])
        x0 = max(0, int(us[:, 0].min() * SW) - PADP); x1 = min(SW, int(math.ceil(us[:, 0].max() * SW)) + PADP)
        y0 = max(0, int(us[:, 1].min() * SH) - PADP); y1 = min(SH, int(math.ceil(us[:, 1].max() * SH)) + PADP)
        w, hh = x1 - x0, y1 - y0
        if k == 0:
            sc = min(1.0, (CW - 8) / w * 0.74, (CH - 8) / hh); px, py = 4, 4
            cx = int(4 + w * sc + 10)
        else:
            sc = min(1.0, (CW - cx - 4) / w); px, py = cx, cy; cy += int(hh * sc) + 10
        canvas_rects.append((fs, x0, y0, w, hh, sc, px, py))
    assert cy < CH, "atlas overflow"
    canvas = np.zeros((CH, CW, 4), np.float32)
    for fs, x0, y0, w, hh, sc, px, py in canvas_rects:
        tw, th = max(1, int(round(w * sc))), max(1, int(round(hh * sc)))
        piece = src[y0:y0 + hh, x0:x0 + w]
        if (tw, th) != (w, hh): piece = resize(piece, tw, th)
        canvas[py:py + th, px:px + tw] = piece
        for f in fs:
            for l in f.loops:
                u, v = l[uvL].uv
                l[uvL].uv = ((px + (u * SW - x0) * (tw / w)) / CW, (py + (v * SH - y0) * (th / hh)) / CH)
    bm.to_mesh(me); bm.free()
    filled = np.zeros((CH, CW), bool)
    for fs, x0, y0, w, hh, sc, px, py in canvas_rects:
        filled[py:py + max(1, int(round(hh * sc))), px:px + max(1, int(round(w * sc)))] = True
    uvl = me.uv_layers.active.data
    # colour: median of the front-of-face skin
    lin = srgb2lin(canvas[..., :3])
    hvv = np.array([v.co[:] for v in me.vertices])
    cen_ = np.abs(hvv[:, 0] - BH.x) < 0.015
    up_ = cen_ & (hvv[:, 2] > BH.z)
    nose_ = hvv[up_][np.argmin(hvv[up_, 1])]
    fm = ((hvv[:, 1] < nose_[1] + 0.035) & (np.abs(hvv[:, 0] - BH.x) > 0.012) &
          (hvv[:, 2] > nose_[2] - 0.05) & (hvv[:, 2] < nose_[2] + 0.07)).astype(np.float32)[:, None]
    fimg, fcov = raster(me, CW, CH, fm)
    samp = lin[(fcov > 0) & (fimg[..., 0] > 0.99)]
    med = np.median(np.array(samp), 0)
    tgt = srgb2lin(SKIN[n])
    gain = tgt / np.maximum(med, 1e-4)
    L = lin.mean(2)
    Lf = np.where(filled, L, float(np.median(L[filled])))
    Lb = box(box(Lf, 24), 24)
    flat = lin * (np.clip((Lb[filled].mean() / np.maximum(Lb, 1e-4)), 0.8, 1.25) ** 0.5)[..., None]
    # mid band (3..24 px) carries the baked shading streaks: keep 30 % of it; colour ratios stay
    Lm = box(Lf, 2); Lmid = box(box(Lf, 10), 10)
    mid = np.clip(Lm / np.maximum(Lmid, 1e-4), 0.6, 1.6)
    flat = flat * np.where(filled, mid ** -0.7, 1.0)[..., None]
    col = np.clip(flat * gain, 0, 1)
    fmask = (fcov > 0) & (fimg[..., 0] > 0.99)
    med2 = np.median(col[fmask], 0); col = np.clip(col * (tgt / np.maximum(med2, 1e-4)), 0, 1)
    face_after = lin2srgb(np.median(col[fmask], 0)).round(3).tolist()
    col[~filled] = tgt
    # scalp under the hair cards: paint it towards the hair colour so the skin does not shine through the alpha cards
    from mathutils.bvhtree import BVHTree
    hb = BVHTree.FromObject(hair, bpy.context.evaluated_depsgraph_get())
    nv = len(me.vertices); sw = np.zeros((nv, 1), np.float32); fw = np.zeros((nv, 1), np.float32)
    zchin = min(v.co.z for v in me.vertices if abs(v.co.x - BH.x) < 0.012 and v.co.y < BH.y - 0.05) if True else 0
    for v in me.vertices:
        # only where the hair lies right above the skin along its normal (keeps the hairline edge sharp, no grey band)
        hit = hb.ray_cast(v.co + v.normal * 0.0005, v.normal, 0.03)
        if hit[0] is None: continue
        d = hit[3]
        w = min(1.0, max(0.0, (SCALP_D - d) / 0.008))
        # keep the face, ears and the neck skin (only the cranium above the ears gets painted)
        if v.co.z < BH.z + 0.07 + ADJ.get(n, (0, 0, 0))[2] * 0.0: w = 0.0
        if n in CURL and v.co.y < BH.y - 0.03:   # perm stands off the scalp: the stock texture's brown hairline shows -> skin
            w = 0.0
            if v.co.z > BH.z + 0.06: fw[v.index, 0] = 1.0
        if v.co.y < BH.y - 0.05 and v.co.z < BH.z + 0.17: w *= (0.0 if n in CURL else 0.45)   # forehead hairline: thin roots (perm: none, it read as a band)
        sw[v.index, 0] = w
    if fw.any():
        fimg2, fcov2 = raster(me, CW, CH, fw); fimg2, fcov2 = grow(fimg2, fcov2, 6)
        f2 = np.clip(box(box(fimg2[..., 0], 6), 6) * 1.3, 0, 1)[..., None]
        col = col * (1 - f2) + tgt * f2
    wimg, wcov = raster(me, CW, CH, sw)
    wimg, wcov = grow(wimg, wcov, 4)
    w2 = box(box(wimg[..., 0], 3), 3) * 0.9
    hcl = srgb2lin(HAIR[n][0]) * 1.4
    rng = np.random.default_rng(3); nz = box(rng.random((CH, CW)).astype(np.float32), 1)
    dots = np.clip((box(rng.random((CH, CW)).astype(np.float32), 0) - 0.35) * 3, 0, 1)   # root speckle near the hairline
    w2 = w2 * np.where(w2 < 0.6, 0.55 + 0.45 * dots, 1.0)
    col = col * (1 - w2[..., None]) + (hcl * (0.7 + 0.6 * nz[..., None])) * w2[..., None]
    base = np.ones((CH, CW, 4), np.float32); base[..., :3] = lin2srgb(col)
    save_px(base, f"{TEX}/{n}_Skin_BaseColor.png")
    hp = (Lf - box(Lf, 3)) * filled
    save_px(normal_from_height(np.clip(hp, -0.02, 0.02) * 1.2, 1.0), f"{TEX}/{n}_Skin_Normal.png")   # faint pores only
    save_px(mask(CW, CH, 0.30), f"{TEX}/{n}_Skin_Mask.png")
    rep = {"scale": s, "Hm": Hm, "face_texels": int(len(samp)), "face_after_srgb": face_after, "islands": [(len(r[0]), r[3], r[4], round(r[5], 3)) for r in canvas_rects],
           "skin_med_srgb": lin2srgb(med).round(3).tolist(), "gain": gain.round(3).tolist()}

    # ---------- proxies ----------
    def mhmat_of(kind, name):
        if kind == "eyes": return f"{USR}/eyes/materials/{info['eye']}.mhmat"
        return f"{USR}/{kind}/{name}/{name}.mhmat"
    srcs = SRC[n]
    # hair: the stock MH shell textures are almost black with faint strands -> paint strands procedurally (line-integral
    # convolution of noise along a flow field): radial from the crown for the men, small swirls (perm curls) for the mother.
    hm = mhmat_of("hair", srcs["hair"]); hd = mhmat(hm); hdir = os.path.dirname(hm)
    a = load_px(os.path.join(hdir, hd["diffuseTexture"]))
    if a.shape[0] > 2048: a = resize(a, 2048, 2048)
    AH, AW = a.shape[:2]
    al = a[..., 3]
    lum = srgb2lin(a[..., :3]).mean(2)
    ref = np.percentile(lum[al > 0.5], 60) if (al > 0.5).any() else 0.2
    rng = np.random.default_rng(11)
    if n in CURL:
        sm = box(box(rng.random((AH // 40, AW // 40)).astype(np.float32), 1), 1)
        sm = (sm - sm.mean()) / (sm.std() + 1e-6)
        ang = resize(np.dstack([sm] * 3 + [np.ones_like(sm)]), AW, AH)[..., 0] * 3.2
        dx, dy = np.cos(ang), np.sin(ang)
    else:
        # strands run from the parting / crown edge of each shell island down to the hairline fringe:
        # along the gradient of the heavily blurred alpha
        ab = box(box(np.clip(al, 0, 1), 40), 40)
        gy, gx = np.gradient(ab)
        L = np.sqrt(gx * gx + gy * gy) + 1e-6
        dx, dy = gx / L, gy / L
    nsm = rng.random((AH // (4 if n in CURL else 8), AW // (4 if n in CURL else 8))).astype(np.float32)
    noise = resize(np.dstack([nsm] * 3 + [np.ones_like(nsm)]), AW, AH)[..., 0] * 0.75 + rng.random((AH, AW)).astype(np.float32) * 0.25
    acc = np.zeros((AH, AW), np.float32)
    gyy, gxx = np.mgrid[0:AH, 0:AW].astype(np.float32)
    for sgn in (1.0, -1.0):
        px, py = gxx.copy(), gyy.copy()
        for _ in range(16 if n not in CURL else 9):
            ix = np.clip(px.astype(np.int32), 0, AW - 1); iy = np.clip(py.astype(np.int32), 0, AH - 1)
            acc += noise[iy, ix]
            px += sgn * dx[iy, ix] * 2.5; py += sgn * dy[iy, ix] * 2.5
    strand = acc - box(acc, 10); strand /= (strand[al > 0.5].std() + 1e-6)
    shade = np.clip(box(np.clip(lum / max(ref, 1e-4), 0.2, 3.0), 8), 0.5, 1.5) ** 0.5
    k = np.clip((0.9 + (0.6 if n in CURL else 0.8) * strand) * shade, 0.2, 2.8)[..., None]
    hc, grey = HAIR[n]
    c = srgb2lin(hc) * k
    out = a.copy(); out[..., :3] = lin2srgb(c)
    # transparent texels carry the hair colour too (no light halo from filtering / mips)
    out[..., :3] = np.where((al < 0.5)[..., None], lin2srgb(srgb2lin(hc) * np.ones_like(c)), out[..., :3])
    save_px(out, f"{TEX}/{n}_Hair_BaseColor.png")
    hgt = box(strand, 0) * 0.5
    nm = normal_from_height(np.clip(hgt, -2, 2) * 0.03, 1.0)
    save_px(nm, f"{TEX}/{n}_Hair_Normal.png")
    # fuzz shell: only the bright strand lines, well inside the opaque area (no rim)
    core = box((al > 0.9).astype(np.float32), 3) > 0.99
    fz = out.copy(); fz[..., 3] = np.clip((strand - 0.5) / 0.7, 0, 1) * core
    fz[..., :3] = lin2srgb(srgb2lin(out[..., :3]) * 1.05)
    save_px(fz, f"{TEX}/{n}_HairFuzz_BaseColor.png")
    save_px(nm, f"{TEX}/{n}_HairFuzz_Normal.png")
    save_px(mask(AW, AH, 0.28), f"{TEX}/{n}_HairFuzz_Mask.png")
    save_px(mask(AW, AH, 0.22, ao=np.clip(0.55 + 0.45 * k[..., 0] / 1.6, 0.55, 1)), f"{TEX}/{n}_Hair_Mask.png")
    # eyebrows / eyelashes: alpha cards, recolour to the hair colour
    for kind, tag in (("eyebrows", "Brow"), ("eyelashes", "Lash")):
        pm = mhmat_of(kind, srcs[kind]); pd = mhmat(pm)
        a = load_px(os.path.join(os.path.dirname(pm), pd["diffuseTexture"]))
        lum = srgb2lin(a[..., :3]).mean(2)
        cc = srgb2lin(hc if kind == "eyebrows" else (0.02, 0.018, 0.017)) * np.clip(lum / max(np.median(lum[a[..., 3] > 0.3]) if (a[..., 3] > 0.3).any() else 0.1, 1e-4), 0.5, 1.6)[..., None]
        o2 = a.copy(); o2[..., :3] = lin2srgb(cc)
        if kind == "eyebrows": o2[..., 3] = np.clip(a[..., 3] * 1.15, 0, 1)
        save_px(o2, f"{TEX}/{n}_{tag}_BaseColor.png")
        save_px(flat_normal(o2.shape[1], o2.shape[0]), f"{TEX}/{n}_{tag}_Normal.png")
        save_px(mask(o2.shape[1], o2.shape[0], 0.25), f"{TEX}/{n}_{tag}_Mask.png")
    # eyes
    em = mhmat_of("eyes", None); ed = mhmat(em)
    a = load_px(os.path.join(os.path.dirname(em), ed["diffuseTexture"]))
    # the high-poly eye carries a cornea shell mapped to the transparent corner of the texture: drop it (opaque = white film)
    eo = parts["eyes"]; euv = eo.data.uv_layers.active.data; AH, AW = a.shape[:2]
    bm = bmesh.new(); bm.from_mesh(eo.data); ul = bm.loops.layers.uv.active
    corn = [f for f in bm.faces if a[min(AH - 1, int(sum(l[ul].uv.y for l in f.loops) / len(f.loops) * AH)),
                                     min(AW - 1, int(sum(l[ul].uv.x for l in f.loops) / len(f.loops) * AW)), 3] < 0.5]
    bmesh.ops.delete(bm, geom=corn, context="FACES"); bm.to_mesh(eo.data); bm.free()
    rep["cornea_faces_removed"] = len(corn)
    a[..., 3] = 1
    a = resize(a, 512, 512)
    # Korean eyes: very dark brown iris (the stock one is a bright red-brown), sclera not paper white
    rgb = a[..., :3]; mx = rgb.max(2); mn = rgb.min(2); sat = (mx - mn) / np.maximum(mx, 1e-3)
    iris = box(box((sat > 0.35).astype(np.float32), 2), 2)[..., None]
    l = srgb2lin(rgb); il = l.mean(2, keepdims=True)
    dark = srgb2lin((0.20, 0.12, 0.075)) * np.clip(il / max(float(il[iris[..., 0] > 0.5].mean()) if (iris > 0.5).any() else 0.1, 1e-3), 0.2, 1.6)
    l = l * (1 - iris) * 0.86 + dark * iris
    a[..., :3] = lin2srgb(l)
    save_px(a, f"{TEX}/{n}_Eye_BaseColor.png")
    save_px(flat_normal(512, 512), f"{TEX}/{n}_Eye_Normal.png")
    save_px(mask(512, 512, 0.88), f"{TEX}/{n}_Eye_Mask.png")
    rep["parts"] = {k: len(o.data.polygons) for k, o in parts.items()}
    keep_extra = []
    # fuzz shell object: copy of the hair pushed 3 mm outward
    fz_o = hair.copy(); fz_o.data = hair.data.copy(); fz_o.name = n + "_HairFuzz"; bpy.context.scene.collection.objects.link(fz_o)
    hcen = sum((v.co for v in h.data.vertices), Vector()) / len(h.data.vertices); hcen.z = max(v.co.z for v in h.data.vertices) - 0.1
    fz_o.data.update()
    for v in fz_o.data.vertices:
        nn = v.normal.copy()
        if nn.dot(v.co - hcen) < 0: nn = -nn
        v.co += nn * 0.0045
    keep_extra.append(fz_o.name)
    if n == "Lawyer":
        g = build_glasses(n, h, parts["eyes"]); keep_extra.append(g.name)
        save_px(np.dstack([np.full((64, 64), v, np.float32) for v in (0.14, 0.135, 0.13, 1.0)]), f"{TEX}/{n}_Glasses_BaseColor.png")
        save_px(flat_normal(64, 64), f"{TEX}/{n}_Glasses_Normal.png")
        gm = np.zeros((64, 64, 4), np.float32); gm[..., 0] = 1.0; gm[..., 1] = 1.0; gm[..., 3] = 0.72
        save_px(gm, f"{TEX}/{n}_Glasses_Mask.png")
        rep["glasses_tris"] = sum(len(p.vertices) - 2 for p in g.data.polygons)
    bpy.ops.object.select_all(action="DESELECT")
    h.name = n + "_HeadSkin"
    ren = {"eyes": "_Eyes", "eyebrows": "_Brows", "eyelashes": "_Lashes", "hair": "_Hair"}
    for k, o in parts.items(): o.name = n + ren[k]
    # drop everything else (materials are rebuilt in the merge step)
    for o in list(bpy.data.objects):
        if o.name not in [h.name] + [n + r for r in ren.values()] + keep_extra: bpy.data.objects.remove(o)
    rep["head_tris"] = sum(len(p.vertices) - 2 for p in h.data.polygons)
    rep["JH"] = list(JH); rep["JN"] = list(JN); rep["BH"] = list(BH); rep["BN"] = list(BN)
    bpy.ops.wm.save_as_mainfile(filepath=f"{HERE}/{n}_head.blend")
    report[n] = rep
    print("[fit]", n, rep)
json.dump(report, open(f"{HERE}/fit_report.json", "w"), indent=1, default=float)
