# 부품 쌍별 겹침: 0 몸통, 10 후드, 11 머리·목, 12 얼굴판, 13 칼라
import bpy, sys, os, math, json
import numpy as np
from collections import Counter
from mathutils import Vector
from mathutils.bvhtree import BVHTree
a = sys.argv[sys.argv.index('--')+1:]; FBX, INFO = a[0], a[1]
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])), ".."))
from poses import *
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX); sc = bpy.context.scene
arm = next(o for o in sc.objects if o.type == 'ARMATURE'); r = Rig(arm)
body = next(o for o in sc.objects if o.type == 'MESH' and o.name.endswith("LOD0") and "hand" not in o.name.lower())
I = np.load(INFO); nb = int(I["nbody"]); part = I["part"]; NB = len(body.data.vertices)
print("verts", NB, "expected", nb + len(part))
def pof(i): return 0 if i < nb else 10 + int(round(part[i - nb]))
mw = body.matrix_world
def coords():
    dg = bpy.context.evaluated_depsgraph_get(); e = body.evaluated_get(dg); m = e.to_mesh(); m.calc_loop_triangles()
    co = [mw @ v.co for v in m.vertices]; tri = [tuple(t.vertices) for t in m.loop_triangles]; e.to_mesh_clear(); return co, tri
r.reset(); co0, TRI = coords(); HJ = r.wpos("Head")
zone = set(i for i, c in enumerate(co0) if (c - HJ).length < 0.32)
def okt(t):
    a_, b_, c_ = (co0[i] for i in t); return min((a_-b_).length, (b_-c_).length, (c_-a_).length) > 0.0006 and (b_-a_).cross(c_-a_).length > 2e-7
tri = [t for t in TRI if all(i in zone for i in t) and okt(t)]
tp = [Counter(pof(i) for i in t).most_common(1)[0][0] for t in tri]
def pairs(co):
    bvh = BVHTree.FromPolygons([tuple(c) for c in co], tri, all_triangles=True)
    return set((i, k) for i, k in bvh.overlap(bvh) if i < k and not (set(tri[i]) & set(tri[k])))
p0 = pairs(co0); print("REST pairs", len(p0), Counter(tuple(sorted((tp[i], tp[k]))) for i, k in p0).most_common(6))
def yaw(S, t=1): s = 1 if S=="L" else -1; r.rot("Neck", UP, 26*s*t); r.rot("Head", UP, 39*s*t)
def nod(t=1): r.rot("Neck", OUT_L, -16*t); r.rot("Head", OUT_L, -26*t)
for name, fn in (("yawL", lambda: yaw("L")), ("yawL70", lambda: yaw("L", 0.7)), ("yawL_half", lambda: yaw("L", 0.5)), ("nod", nod), ("nod70", lambda: nod(0.7)), ("up", lambda: (r.rot("Neck", OUT_L, 12), r.rot("Head", OUT_L, 20))), ("tiltL", lambda: (r.rot("Neck", FWD, -12), r.rot("Head", FWD, -18)))):
    r.reset(); fn(); co, _ = coords(); p1 = pairs(co) - p0
    C = Counter(tuple(sorted((tp[i], tp[k]))) for i, k in p1)
    print("POSE", name, len(p1), C.most_common(8))
