# Stage 2: skin refinement.
#  - smooth skin weights around shoulders / armpits / hips (numpy Laplacian, masked), max 4 influences, normalized
#  - re-bind in an A-pose (arms ~40 deg down, clavicle slightly down, relaxed fingers) with Corrective Smooth baked in,
#    so that the arms-down poses used by the ending scene deform half as much as from the T-pose
# in: <name>_base.blend  out: <name>_final.blend
import bpy, sys, os, json
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
names = args or NAMES
ARM_DOWN = 40.0; CLAV_DOWN = 5.0; FINGER = 16.0

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

for name in names:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_base.blend")
    ob = next(o for o in bpy.data.objects if o.type == "MESH"); arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    me = ob.data; s = HEIGHT[name] / 1.75
    nv = len(me.vertices)
    co = np.array([v.co[:] for v in me.vertices])
    gnames = [g.name for g in ob.vertex_groups]; gi = {n: i for i, n in enumerate(gnames)}
    W = np.zeros((nv, len(gnames)))
    for v in me.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    W /= np.maximum(W.sum(1, keepdims=True), 1e-9)
    edges = np.array([e.vertices[:] for e in me.edges])
    deg = np.zeros(nv); np.add.at(deg, edges[:, 0], 1); np.add.at(deg, edges[:, 1], 1)
    head = {b.name: np.array(b.head_local[:]) for b in arm.data.bones}

    def dist(bn): return np.linalg.norm(co - head[bn], axis=1)
    headw = W[:, gi["Head"]] + W[:, gi["Neck"]] * 0.5
    # masks
    sh = np.maximum(1 - smoothstep(0.13 * s, 0.24 * s, dist("LeftArm")), 1 - smoothstep(0.13 * s, 0.24 * s, dist("RightArm")))
    sh *= np.clip(1 - headw * 2, 0, 1)
    hip = np.maximum(1 - smoothstep(0.12 * s, 0.22 * s, dist("LeftUpLeg")), 1 - smoothstep(0.12 * s, 0.22 * s, dist("RightUpLeg"))) * 0.6
    mask = np.maximum(sh, hip)
    Ws = W.copy()
    for it in range(14):
        acc = np.zeros_like(Ws)
        np.add.at(acc, edges[:, 0], Ws[edges[:, 1]]); np.add.at(acc, edges[:, 1], Ws[edges[:, 0]])
        avg = acc / np.maximum(deg, 1)[:, None]
        Ws = Ws + (avg - Ws) * (0.5 * mask)[:, None]
    # max 4 influences + normalize
    idx = np.argsort(-Ws, axis=1)[:, 4:]
    np.put_along_axis(Ws, idx, 0, axis=1)
    Ws[Ws < 0.004] = 0
    Ws /= np.maximum(Ws.sum(1, keepdims=True), 1e-9)
    changed = float(np.abs(Ws - W).sum(1).mean())
    for g in ob.vertex_groups:
        g.remove(range(nv))
    for vi in range(nv):
        nz = np.nonzero(Ws[vi])[0]
        for j in nz: ob.vertex_groups[j].add([vi], float(Ws[vi, j]), "REPLACE")

    # corrective-smooth mask group
    cs = ob.vertex_groups.new(name="_csmooth")
    csw = np.maximum(1 - smoothstep(0.16 * s, 0.30 * s, dist("LeftArm")), 1 - smoothstep(0.16 * s, 0.30 * s, dist("RightArm"))) * np.clip(1 - headw * 3, 0, 1)
    for vi in np.nonzero(csw > 0.01)[0]: cs.add([int(vi)], float(csw[vi]), "REPLACE")

    # A-pose
    P = Poser(arm); P.reset()
    for side, sg in (("Left", 1), ("Right", -1)):
        # rotate about the front-back axis (world Y). Left arm points +X: down = rotation about +Y by +angle
        P._rot_world(side + "Shoulder", Quaternion(Vector((0, 1, 0)), math.radians(CLAV_DOWN * sg)))
        P._rot_world(side + "Arm", Quaternion(Vector((0, 1, 0)), math.radians((ARM_DOWN - CLAV_DOWN) * sg)))
        curl_fingers(arm, side, FINGER, thumb=0.15)
    mod = ob.modifiers.new("cs", "CORRECTIVE_SMOOTH")
    mod.factor = 0.55; mod.iterations = 14; mod.rest_source = "ORCO"; mod.vertex_group = "_csmooth"; mod.smooth_type = "LENGTH_WEIGHTED"
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg).data
    newco = np.array([v.co[:] for v in ev.vertices])
    assert len(newco) == nv
    ob.modifiers.remove(mod)
    ob.vertex_groups.remove(cs)
    me.vertices.foreach_set("co", newco.ravel()); me.update()
    bpy.ops.object.select_all(action="DESELECT"); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE"); bpy.ops.pose.select_all(action="SELECT"); bpy.ops.pose.armature_apply(selected=False); bpy.ops.object.mode_set(mode="OBJECT")
    P.reset()
    # feet on floor again, check height
    zs = newco[:, 2]
    print(f"[s2] {name} weight change mean {changed:.4f}  z {zs.min():.4f}..{zs.max():.4f}  groups {len(ob.vertex_groups)}")
    bpy.ops.wm.save_as_mainfile(filepath=f"{WORK}/{name}_final.blend")
