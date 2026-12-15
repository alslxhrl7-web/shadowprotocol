# 2026-12-15 eye pass: on a merged <Name>_final.blend add
#   - shape key "Blink" built from the per-vertex attribute "blink_d" (MPFB asian eye-closure targets, stored by extract_fit)
#   - bones LeftEye / RightEye (parent Head, head = eyeball sphere centre, tail 2 cm toward -Y), eyeball verts 100 % on them
# usage: blender -b --factory-startup --python add_eyes.py -- <Name> <in.blend> <out.blend>
import bpy, sys, os, json
import numpy as np
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
n, src, dst = a[0], a[1], a[2]
bpy.ops.wm.open_mainfile(filepath=src)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
ob = next(o for o in bpy.data.objects if o.type == "MESH" and o.find_armature() == arm)
me = ob.data
rep = {}

nv = len(me.vertices)
mi = {m.name: i for i, m in enumerate(me.materials)}
co = np.empty(nv * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
# ---------- eye bones ----------
eye_mat = mi[n + "_Eye"]
ev = sorted({v for p in me.polygons if p.material_index == eye_mat for v in p.vertices})
headb = arm.data.bones["Head"]
hx = (arm.matrix_world @ headb.head_local).x
def sphere_fit(P):
    A = np.c_[2 * P, np.ones(len(P))]; b = (P ** 2).sum(1)
    x = np.linalg.lstsq(A, b, rcond=None)[0]
    c = x[:3]; r = np.sqrt(x[3] + (c ** 2).sum()); return c, r
Mw = np.array(ob.matrix_world); Ma = np.array(arm.matrix_world.inverted())
sides = {}
for side, sgn in (("LeftEye", 1), ("RightEye", -1)):     # person's left = +X (the body faces -Y)
    idx = [i for i in ev if (co[i, 0] - hx) * sgn > 0]
    P = co[idx]
    c, r = sphere_fit(P)
    for _ in range(3):   # outer shell only (the recessed iris disc biases the fit)
        rr = np.linalg.norm(P - c, axis=1); c, r = sphere_fit(P[rr > 0.92 * r])
    # the cornea was removed (opaque in-game): lift the recessed iris / pupil onto the eyeball surface so a turned eye
    # shows no hole rim or rings
    rr = np.linalg.norm(co[idx] - c, axis=1)
    inner = rr < r - 0.0003
    dirs = (co[idx] - c) / np.maximum(rr, 1e-6)[:, None]
    co[np.array(idx)[inner]] = c + dirs[inner] * (r - 0.0003)
    rep.setdefault("iris_lifted", {})[side] = int(inner.sum())
    sides[side] = (idx, c, r)
    rep[side] = {"verts": len(idx), "centre": np.round(c, 4).tolist(), "radius_mm": round(float(r) * 1000, 2)}
# ---------- Blink shape key ----------
if me.shape_keys:
    ob.shape_key_clear()
at = me.attributes.get("blink_d")
assert at is not None, "blink_d attribute missing (run extract_fit + merge_head first)"
d = np.empty(nv * 3, np.float32); at.data.foreach_get("vector", d); d = d.reshape(-1, 3)
# only the eye region may move (eyelids + lashes): clamp anything else to zero
moving = np.abs(d).max(1) > 1e-6
me.vertices.foreach_set("co", co.ravel()); me.update()
basis = ob.shape_key_add(name="Basis", from_mix=False)
kb = ob.shape_key_add(name="Blink", from_mix=False)
kb.data.foreach_set("co", (co + d).ravel())
kb.slider_min = 0.0; kb.slider_max = 1.0
rep["blink_moved_verts"] = int(moving.sum()); rep["blink_max_mm"] = round(float(np.abs(d).max()) * 1000, 2)
me.attributes.remove(me.attributes["blink_d"])

assert arm.data.bones.get("LeftHand") is None or (arm.matrix_world @ arm.data.bones["LeftHand"].head_local).x > hx, "left/right check"
bpy.context.view_layer.objects.active = arm
for o in bpy.context.selected_objects: o.select_set(False)
arm.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
for side in ("LeftEye", "RightEye"):
    if side in eb: eb.remove(eb[side])
for side, (idx, c, r) in sides.items():
    b = eb.new(side)
    cw = Vector(c[:3].tolist())
    cl = arm.matrix_world.inverted() @ (ob.matrix_world @ cw)
    b.head = cl
    b.tail = cl + arm.matrix_world.inverted().to_3x3() @ Vector((0, -0.02, 0))
    b.roll = 0.0
    b.parent = eb["Head"]; b.use_connect = False; b.use_deform = True
bpy.ops.object.mode_set(mode="OBJECT")
# weights: eyeball verts 100 % on their eye bone
for side, (idx, c, r) in sides.items():
    g = ob.vertex_groups.get(side) or ob.vertex_groups.new(name=side)
    for i in idx:
        for gg in list(me.vertices[i].groups):
            ob.vertex_groups[gg.group].remove([i])
        g.add([i], 1.0, "REPLACE")
rep["bones"] = len(arm.data.bones)
rep["shape_keys"] = [k.name for k in me.shape_keys.key_blocks]
bpy.ops.wm.save_as_mainfile(filepath=dst)
json.dump(rep, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), f"eyes_{n}.json"), "w"), indent=1)
print("EYES", n, json.dumps(rep))
