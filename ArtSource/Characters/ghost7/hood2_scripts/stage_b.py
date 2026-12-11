import bpy, sys, os, math, random
import numpy as np
a = sys.argv[sys.argv.index('--')+1:]; FBX, OUT = a
sys.path.insert(0, os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])))
from common import *; from cutlib import *
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX); sc = bpy.context.scene
body = next(o for o in sc.objects if o.type == 'MESH' and o.name.endswith("LOD0") and "hand" not in o.name.lower())
nd = cut_body(body); loops = boundary_loop(body)
print("CUT deleted", nd, "loops", [len(l) for l in loops[:5]])
ring = np.array(loops[0], np.float32)
rel = ring[:, :2] - np.array([X0, AXY]); th = np.arctan2(rel[:, 0], -rel[:, 1]); o = np.argsort(th); ring = ring[o]
print("RING z", ring[:, 2].min().round(3), ring[:, 2].max().round(3), "rho", np.hypot(*(ring[:, :2] - [X0, AXY]).T).min().round(3), np.hypot(*(ring[:, :2] - [X0, AXY]).T).max().round(3))
mw = body.matrix_world; me = body.data; me.calc_loop_triangles(); co = [mw @ v.co for v in me.vertices]; nm3 = mw.to_3x3()
P = []; N = []
for t in me.loop_triangles:
    a_, b_, c_ = (co[i] for i in t.vertices); cen = (a_ + b_ + c_) / 3
    if cen.z < 1.36 or cen.z > 1.72 or abs(cen.x - X0) > 0.26: continue
    n = (nm3 @ t.normal).normalized(); k = max(1, int(t.area * mw.median_scale**2 / 1.5e-6))
    for _ in range(k):
        u, v = random.random(), random.random()
        if u + v > 1: u, v = 1 - u, 1 - v
        q = a_ + (b_ - a_) * u + (c_ - a_) * v; P.append(tuple(q)); N.append(tuple(n))
np.savez(OUT, P=np.array(P, np.float32), N=np.array(N, np.float32), ring=ring)
# 미리보기 렌더
from mathutils import Vector
for ob in sc.objects:
    if ob.type == 'MESH': ob.hide_render = "LOD0" not in ob.name
mat = bpy.data.materials.new("c"); mat.use_nodes = True; mat.node_tree.nodes["Principled BSDF"].inputs['Base Color'].default_value = (0.55,0.55,0.57,1)
for ob in sc.objects:
    if ob.type == 'MESH': ob.data.materials.clear(); ob.data.materials.append(mat)
c = bpy.data.cameras.new("cam"); c.lens = 60; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
for nm_, loc, en in (("key",(1.6,-2.2,2.4),260),("fill",(-2.0,-1.6,1.7),110),("rim",(-0.6,2.2,2.2),260)):
    L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 1.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
    lo.rotation_euler = (Vector((0,0,1.5)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.2,0.2,0.22,1)
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = sc.render.resolution_y = 520
D = os.path.dirname(OUT)
for nm_, loc in (("cut_front",(0.3,-0.9,1.75)),("cut_back",(-0.3,0.9,1.75)),("cut_top",(0.05,-0.15,2.3))):
    cam.location = Vector(loc); cam.rotation_euler = (Vector((0.004,0.02,1.50)) - cam.location).to_track_quat('-Z','Y').to_euler()
    sc.render.filepath = os.path.join(D, nm_ + ".png"); bpy.ops.render.render(write_still=True)
