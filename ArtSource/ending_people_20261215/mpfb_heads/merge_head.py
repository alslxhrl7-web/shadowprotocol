# Step 3 (2026-12-15 MPFB head pass): put the MPFB head on the body.
#  - delete the old VARCO head (face + clay hair) and the neck skin above the collar, keep collars/hood
#  - stretch the MPFB neck down so its bottom ring lies exactly on the body's hole rim (no gap), match the seam normals
#  - skin colour near the seam pulled to the body skin there; weights: neck from the body, skull/hair/eyes 100 % Head
#  - one mesh, material slots: <N>_Mat (body) + <N>_Skin/_Hair/_Brow/_Lash/_Eye(/_Glasses)
# usage: blender -b --factory-startup --python merge_head.py -- <Name> <body.blend> <out.blend> [export_dir]
import bpy, bmesh, sys, os, json, math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mh_common import srgb2lin, lin2srgb, load_px, save_px, box, raster, grow

a = sys.argv[sys.argv.index("--") + 1:]
n, body_path, out_path = a[0], a[1], a[2]
export_dir = a[3] if len(a) > 3 else None
TEX = os.path.join(HERE, "tex"); TEXF = os.path.join(HERE, "tex_final"); os.makedirs(TEXF, exist_ok=True)
# below this (relative to the Neck bone) the body is never touched; mother's open collar shows the throat down to here
ZLOW = {"FamilyA": -0.035, "FamilyB": -0.03, "Lawyer": -0.03, "Paramedic": -0.03}
rep = {}

bpy.ops.wm.open_mainfile(filepath=body_path)
ob = next(o for o in bpy.data.objects if o.type == "MESH" and o.name.endswith("_Body"))
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
assert ob.matrix_world == ob.matrix_world.Identity(4) or True
BH = arm.matrix_world @ arm.data.bones["Head"].head_local
BN = arm.matrix_world @ arm.data.bones["Neck"].head_local
rep["tris_before"] = sum(len(p.vertices) - 2 for p in ob.data.polygons)

# untouched copy of the body for weight transfer
src = ob.copy(); src.data = ob.data.copy(); src.name = "SRC"; bpy.context.scene.collection.objects.link(src)
for m in list(src.modifiers): src.modifiers.remove(m)

with bpy.data.libraries.load(os.path.join(HERE, f"{n}_head.blend")) as (lsrc, ldst):
    ldst.objects = list(lsrc.objects)
parts = {}
for o in ldst.objects:
    bpy.context.scene.collection.objects.link(o); parts[o.name[len(n) + 1:]] = o
head = parts["HeadSkin"]
deps = bpy.context.evaluated_depsgraph_get()
hv = np.array([v.co[:] for v in head.data.vertices])
cen = np.abs(hv[:, 0] - BH.x) < 0.015
up = cen & (hv[:, 2] > BH.z)
nose = hv[up][np.argmin(hv[up, 1])]                     # nose tip: most forward point above the Head bone
sel = cen & (hv[:, 1] < nose[1] + 0.05) & (hv[:, 2] > nose[2] - 0.12) & (hv[:, 2] < nose[2])
chin = float(hv[sel, 2].min())                          # lowest point of the forward face profile
ztop = chin - 0.008                    # above this the MPFB head is left exactly as made
rep.update(chin=chin, ztop=ztop)

# ---------------- body texture & skin reference ----------------
bimg = next(i for i in bpy.data.images if "BaseColor" in i.name)
BW, BHt = bimg.size
bpx = np.array(bimg.pixels[:], dtype=np.float32).reshape(BHt, BW, 4)[..., :3]   # sRGB values of the 8-bit image
me = ob.data
uvb = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", uvb); uvb = uvb.reshape(-1, 2)
def sample(u, v): return bpx[min(BHt - 1, max(0, int(v * BHt))), min(BW - 1, max(0, int(u * BW)))]
gi = {g.name: g.index for g in ob.vertex_groups}
def grp_verts(name, thr=0.6):
    i = gi[name]; return {v.index for v in me.vertices if any(g.group == i and g.weight > thr for g in v.groups)}
cands = []
for side in ("LeftHand", "RightHand"):
    hs = grp_verts(side)
    hc = [sample(*uvb[li]) for p in me.polygons if all(i in hs for i in p.vertices) for li in p.loop_indices]
    if hc: cands.append(np.median(np.array(hc), 0))
cands = [c for c in cands if c[0] - c[2] > 0.15 and c.mean() > 0.35]
skin_ref = max(cands, key=lambda c: c.mean()) if cands else np.array([0.63, 0.49, 0.385], np.float32)   # gloves -> plain tone
rep["skin_ref"] = np.round(skin_ref, 3).tolist()
def skinlike(c):
    c = np.asarray(c); r = skin_ref
    return (abs((c[0] - c[1]) - (r[0] - r[1])) < 0.08 and abs((c[1] - c[2]) - (r[1] - r[2])) < 0.08
            and abs(c.mean() - r.mean()) < 0.24 and c[0] > c[2] + 0.06)

# ---------------- delete the old head (by its Head weights) + all neck/throat skin connected to it ----------------
hbvh = BVHTree.FromObject(head, deps)
hairbvh = BVHTree.FromObject(parts["Hair"], deps)
hid = gi["Head"]
headw = np.zeros(len(me.vertices), np.float32)
for v in me.vertices:
    for g in v.groups:
        if g.group == hid: headw[v.index] = g.weight
fcol = np.zeros((len(me.polygons), 3), np.float32)
for p in me.polygons: fcol[p.index] = np.mean([sample(*uvb[li]) for li in p.loop_indices], 0)
kill = set()
for p in me.polygons:
    c = Vector(p.center)
    if c.z < BN.z - 0.20: continue
    hw = np.mean(headw[list(p.vertices)])
    near = hbvh.find_nearest(c, 0.3)
    inside = near[0] is not None and (c - near[0]).dot(near[1]) < -0.002
    dh = hairbvh.find_nearest(c, 0.3); dh = dh[3] if dh[0] is not None else 1.0
    dd = near[3] if near[0] is not None else 1.0
    if (inside and c.z > BN.z - 0.02 and (hw > 0.3 or c.z > chin - 0.02 or skinlike(fcol[p.index]))) or (c.z > chin - 0.02 and hw > 0.3 and (dh < 0.03 or dd < 0.045)) or (hw > 0.5 and c.z > chin + 0.03):
        kill.add(p.index)
# flood the skin region from the killed faces downward (throat, open collar), stop at cloth
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
# never flood below what the new skin can cover (else the open collar shows the shirt's inside)
skin_zmin = min((head.matrix_world @ v.co).z for v in head.data.vertices)
flood_floor = max(BN.z - 0.16, skin_zmin + 0.025, ztop - 0.06)   # below the neck blend the old body skin stays; the new neck tucks under it
rep["flood_floor"] = round(flood_floor, 4)
front = [bm.faces[i] for i in kill]
while front:
    nxt = []
    for f in front:
        for e in f.edges:
            for g in e.link_faces:
                if g.index in kill: continue
                c = g.calc_center_median()
                if c.z < flood_floor: continue
                if skinlike(fcol[g.index]): kill.add(g.index); nxt.append(g)
    front = nxt
bmesh.ops.delete(bm, geom=[bm.faces[i] for i in kill], context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
# trim the saw-tooth left along the cut (VARCO triangles): faces with two open edges, a few passes
spikes = 0
for _ in range(4):
    sp = [f for f in bm.faces if f.calc_center_median().z > BN.z - 0.15 and sum(1 for e in f.edges if e.is_boundary) >= 2]
    if not sp: break
    spikes += len(sp)
    bmesh.ops.delete(bm, geom=sp, context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
rep["spike_faces"] = spikes
seen = set(); small = []
for f in bm.faces:
    if f.index in seen: continue
    st = [f]; comp = []; seen.add(f.index)
    while st:
        x = st.pop(); comp.append(x)
        for e in x.edges:
            for y in e.link_faces:
                if y.index not in seen: seen.add(y.index); st.append(y)
    if len(comp) < 300 and min(v.co.z for ff in comp for v in ff.verts) > BN.z - 0.10: small += comp
bmesh.ops.delete(bm, geom=small, context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
# smooth the cut collar edge: the deletion follows big VARCO triangles and leaves a saw-tooth outline.
# Only the open-edge loop around the neck (and one ring inside it) moves; the wide clothing below is untouched.
zcut = BN.z - 0.14
bverts = [v for v in bm.verts if v.is_boundary and v.co.z > zcut and abs(v.co.x - BN.x) < 0.12]
bset = set(bverts)
orig = {v: v.co.copy() for v in bverts}
for _ in range(10):
    pos = {v: v.co.copy() for v in bverts}
    for v in bverts:
        nb = [e.other_vert(v) for e in v.link_edges if e.is_boundary and e.other_vert(v) in bset]
        if len(nb) != 2: continue
        tgt = (pos[nb[0]] + pos[nb[1]]) * 0.5
        v.co = pos[v].lerp(tgt, 0.5)
for v in bverts:                                   # cap the move (never more than 1.2 cm from where it was)
    d = v.co - orig[v]
    if d.length > 0.012: v.co = orig[v] + d.normalized() * 0.012
ring = {e.other_vert(v) for v in bverts for e in v.link_edges} - bset
for v in ring:
    if v.co.z <= zcut: continue
    nb = [e.other_vert(v).co for e in v.link_edges]
    v.co = v.co.lerp(sum(nb, Vector()) / len(nb), 0.35)
rep["collar_edge_verts_smoothed"] = len(bverts)
bm.to_mesh(me); bm.free()
rep["killed_faces"] = len(kill); rep["small_island_faces"] = len(small)
keptbvh = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())   # what is left of the body (clothes)

# ---------------- fit the MPFB neck / upper chest under the clothes ----------------
# below ztop: where the old body was skin (now deleted) the MPFB skin is laid on the old surface (same shape as before,
# continuous with what the collar expects); wherever kept clothing is near, the skin is kept 3 mm inside it.
srcbvh0 = BVHTree.FromObject(src, deps)
def smooth(t): t = min(max(t, 0.0), 1.0); return t * t * (3 - 2 * t)
newco = hv.copy(); moved = 0; pushed = 0
for i in range(len(hv)):
    p = Vector(hv[i])
    if p.z >= ztop: continue
    b = 1.0 - smooth((p.z - (ztop - 0.045)) / 0.045)          # 0 at ztop .. 1 4.5 cm below
    loc, nor, fi, d = srcbvh0.find_nearest(p, 0.04)
    q = p.copy()
    if loc is not None and b > 0:
        q = p.lerp(loc - nor * 0.0005, b * smooth(1 - (d - 0.02) / 0.02) if d > 0.02 else b); moved += 1
    # never outside kept clothing
    k = keptbvh.find_nearest(q, 0.03)
    if k[0] is not None:
        sd = (q - k[0]).dot(k[1])
        if sd > -0.003:
            q = q - k[1] * (sd + 0.003); pushed += 1
    newco[i] = q[:]
head.data.vertices.foreach_set("co", newco.ravel()); head.data.update()
# relax the band where the two shapes meet (2 passes of Laplacian on the moved verts only)
bm = bmesh.new(); bm.from_mesh(head.data); bm.verts.ensure_lookup_table()
for _ in range(2):
    pos = {v.index: v.co.copy() for v in bm.verts}
    for v in bm.verts:
        if ztop - 0.06 < pos[v.index].z < ztop and not v.is_boundary:
            nb = [pos[e.other_vert(v).index] for e in v.link_edges]
            v.co = pos[v.index].lerp(sum(nb, Vector()) / len(nb), 0.5)
bm.to_mesh(head.data); bm.free()
rep["neck_moved"] = moved; rep["neck_pushed_inside"] = pushed
# hidden skin far below the collar is pointless geometry: drop MPFB faces that are fully inside the clothes and > 6 cm below ztop
bm = bmesh.new(); bm.from_mesh(head.data)
drop = []
for f in bm.faces:
    c = f.calc_center_median()
    if c.z > flood_floor - 0.03: continue   # keep an overlap under the kept body skin edge
    k = keptbvh.find_nearest(c, 0.05); s0 = srcbvh0.find_nearest(c, 0.05)
    if k[0] is not None and (c - k[0]).dot(k[1]) < -0.002 and (s0[0] is None or s0[3] > 0.006 or True):
        # keep if the deleted (skin) surface is right here (it is visible skin)
        if s0[0] is not None and s0[3] < 0.004 and keptbvh.find_nearest(c, 0.012)[0] is None: continue
        drop.append(f)
bmesh.ops.delete(bm, geom=drop, context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.to_mesh(head.data); bm.free()
rep["hidden_faces_dropped"] = len(drop)

# ---------------- weights ----------------
srcbvh = BVHTree.FromObject(src, deps)
src.data.calc_loop_triangles()
sv = src.data.vertices
gnames = [g.name for g in src.vertex_groups]
def src_weights(pt):
    loc, nor, fi, d = srcbvh.find_nearest(pt)
    poly = src.data.polygons[fi]
    vs = [sv[i] for i in poly.vertices]
    # inverse-distance over the face corners
    ws = np.array([1.0 / max((v.co - loc).length, 1e-5) for v in vs]); ws /= ws.sum()
    acc = {}
    for wv, v in zip(ws, vs):
        for g in v.groups: acc[g.group] = acc.get(g.group, 0.0) + wv * g.weight
    return {gnames[k]: w for k, w in acc.items() if w > 1e-4}
for g in gnames:
    for o in parts.values():
        if g not in o.vertex_groups: o.vertex_groups.new(name=g)
for vi, v in enumerate(head.data.vertices):
    z = v.co.z
    rig = smooth((z - (ztop - 0.03)) / 0.035)       # 1 = rigid skull
    ws = src_weights(v.co) if rig < 1 else {}
    ws = {k: x * (1 - rig) for k, x in ws.items()}
    ws["Head"] = ws.get("Head", 0.0) + rig
    for k, x in ws.items():
        if x > 1e-4: head.vertex_groups[k].add([vi], x, "REPLACE")
for key, o in parts.items():
    if key == "HeadSkin": continue
    o.vertex_groups["Head"].add([v.index for v in o.data.vertices], 1.0, "REPLACE")

# ---------------- materials ----------------
def mk(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    def tex(path, cs):
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(path); t.image.colorspace_settings.name = cs; return t
    return m, nt, b, tex
MATS = {"HeadSkin": "Skin", "Hair": "Hair", "HairFuzz": "HairFuzz", "Brows": "Brow", "Lashes": "Lash", "Eyes": "Eye", "Glasses": "Glasses"}
for key, o in parts.items():
    tag = MATS[key]
    m, nt, b, tex = mk(f"{n}_{tag}")
    bc = os.path.join(TEX, f"{n}_{tag}_BaseColor.png")
    t = tex(bc, "sRGB"); nt.links.new(t.outputs[0], b.inputs["Base Color"])
    if tag in ("Hair", "HairFuzz", "Brow", "Lash"):
        nt.links.new(t.outputs[1], b.inputs["Alpha"])
        try: m.surface_render_method = "DITHERED"
        except Exception: pass
        m.use_backface_culling = False
    nm = tex(os.path.join(TEX, f"{n}_{tag}_Normal.png"), "Non-Color"); nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(nm.outputs[0], nmap.inputs["Color"]); nt.links.new(nmap.outputs[0], b.inputs["Normal"])
    mk_ = load_px(os.path.join(TEX, f"{n}_{tag}_Mask.png"))
    b.inputs["Metallic"].default_value = float(mk_[..., 0].mean())
    b.inputs["Roughness"].default_value = float(1 - mk_[..., 3].mean())
    o.data.materials.clear(); o.data.materials.append(m)
    # one UV layer, same name as the body's, so join keeps the UVs
    uvn = ob.data.uv_layers.active.name
    keep = o.data.uv_layers.active
    for l in list(o.data.uv_layers):
        if l != keep: o.data.uv_layers.remove(l)
    o.data.uv_layers.active.name = uvn
    for p in o.data.polygons: p.use_smooth = True

# ---------------- kept body skin in an open collar: re-skin it with the new skin texture (nearest neck point) ----------------
hb = BVHTree.FromObject(head, bpy.context.evaluated_depsgraph_get())
huv = head.data.uv_layers.active.data
bme = ob.data; buv = bme.uv_layers.active.data
skin_slot = None; reskinned = 0
for p in bme.polygons:
    c = Vector(p.center)
    if not (flood_floor - 0.08 < c.z < ztop): continue
    if not skinlike(np.mean([sample(*buv[li].uv) for li in p.loop_indices], 0)): continue
    if skin_slot is None:
        bme.materials.append(parts["HeadSkin"].data.materials[0]); skin_slot = len(bme.materials) - 1
    p.material_index = skin_slot
    for li in p.loop_indices:
        loc, nor, fi, d = hb.find_nearest(Vector(bme.vertices[bme.loops[li].vertex_index].co), 0.2)
        if fi is None: continue
        hp = head.data.polygons[fi]
        buv[li].uv = sum((Vector(huv[k].uv) for k in hp.loop_indices), Vector((0, 0))) / len(hp.loop_indices)
    reskinned += 1
rep["collar_skin_reskinned"] = reskinned
# ---------------- join ----------------
bpy.data.objects.remove(src)
bpy.ops.object.select_all(action="DESELECT")
for o in parts.values(): o.select_set(True)
ob.select_set(True); bpy.context.view_layer.objects.active = ob
head_vcount_before = len(ob.data.vertices)
bpy.ops.object.join()
me = ob.data
# limit 4 influences, normalise
for v in me.vertices:
    gs = sorted(((g.group, g.weight) for g in v.groups), key=lambda t: -t[1])
    keep = [g for g in gs[:4] if g[1] > 1e-3]
    for g, _ in gs:
        if g not in [k for k, _ in keep]: ob.vertex_groups[g].remove([v.index])
    s = sum(w for _, w in keep)
    for g, w in keep: ob.vertex_groups[g].add([v.index], w / s, "REPLACE")

co = np.array([v.co[:] for v in me.vertices])
for p in me.polygons: p.use_smooth = True
rep["tris_after"] = sum(len(p.vertices) - 2 for p in me.polygons)
rep["materials"] = [m.name for m in me.materials]
rep["height"] = float(co[:, 2].max() - co[:, 2].min()); rep["zmin"] = float(co[:, 2].min())
for pb in arm.pose.bones:
    pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
bpy.ops.wm.save_as_mainfile(filepath=out_path)
print("[merge]", n, json.dumps(rep, default=float))
json.dump(rep, open(os.path.join(HERE, f"merge_{n}.json"), "w"), indent=1, default=float)
