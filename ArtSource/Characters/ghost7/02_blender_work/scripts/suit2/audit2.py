import bpy, sys, os, json, math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
a = sys.argv[sys.argv.index('--')+1:]; FBX, OUT, TEX = a[0], a[1], a[2]; RENDER = "norender" not in a
sys.path.insert(0, os.path.dirname(OUT.rstrip('/')))
from poses import *
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
sc = bpy.context.scene
arm = next(o for o in sc.objects if o.type == 'ARMATURE'); r = Rig(arm)
show = [o for o in sc.objects if o.type == 'MESH' and o.name.endswith("LOD0")]
for o in sc.objects:
    if o.type == 'MESH' and o not in show: o.hide_render = True
body = next(o for o in show if "hand" not in o.name)
img = lambda n: bpy.data.images.load(os.path.join(TEX, n))
mat = bpy.data.materials.new("audit"); mat.use_nodes = True; nt = mat.node_tree; p = nt.nodes["Principled BSDF"]
tb = nt.nodes.new('ShaderNodeTexImage'); tb.image = img("ghost7_base_color.png"); nt.links.new(tb.outputs[0], p.inputs['Base Color'])
to = nt.nodes.new('ShaderNodeTexImage'); to.image = img("ghost7_orm.png"); to.image.colorspace_settings.name='Non-Color'
sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(to.outputs[0], sp.inputs[0]); nt.links.new(sp.outputs[1], p.inputs['Roughness']); nt.links.new(sp.outputs[2], p.inputs['Metallic'])
tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img("ghost7_normal.png"); tn.image.colorspace_settings.name='Non-Color'
nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs[0], nm.inputs[1]); nt.links.new(nm.outputs[0], p.inputs['Normal'])
for o in show: o.data.materials.clear(); o.data.materials.append(mat)

def coords(o):
    dg = bpy.context.evaluated_depsgraph_get(); e = o.evaluated_get(dg); me = e.to_mesh(); me.calc_loop_triangles()
    co = [o.matrix_world @ v.co for v in me.vertices]; tri = [tuple(t.vertices) for t in me.loop_triangles]; e.to_mesh_clear(); return co, tri
r.reset(); rest, TRIS = coords(body)
vg = {g.index: g.name for g in body.vertex_groups}
W = [{vg[g.group]: g.weight for g in v.groups if g.group in vg} for v in body.data.vertices]
def sd(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared)); return (p - (a + ab * t)).length
def rad(co, par, ch, idx):
    A, J, B = r.wpos(par), r.wpos(ch), r.end(ch); return {i: min(sd(co[i], A, J), sd(co[i], J, B)) for i in idx}
def selfx(co, idx):
    s = set(idx); tri = [t for t in TRIS if all(i in s for i in t)]
    if not tri: return 0
    bvh = BVHTree.FromPolygons([tuple(c) for c in co], tri, all_triangles=True)
    return sum(1 for i, k in bvh.overlap(bvh) if i < k and not (set(tri[i]) & set(tri[k])))
def setup_cam():
    c = bpy.data.cameras.new("cam"); c.lens = 50; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
    for nm_, loc, en in (("key",(2.5,-3,3.2),500),("fill",(-3,-2.5,1.8),200),("rim",(0.5,3.5,2.8),350)):
        L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 2.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
        lo.rotation_euler = (Vector((0,0,1)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.25,0.25,0.27,1)
    sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = sc.render.resolution_y = 640
    try: sc.view_settings.view_transform = 'AgX'
    except TypeError: pass
    return cam
cam = setup_cam() if RENDER else None
res = {}
for S in ("Left", "Right"):
    for name, (par, ch), fn, focus, off in TESTS:
        par_, ch_ = bn(par, S), bn(ch, S)
        r.reset(); J = r.wpos(ch_)
        idx = [i for i, c in enumerate(rest) if (c - J).length < 0.17 and (W[i].get(par_,0) + W[i].get(ch_,0)) > 0.15]
        r0 = rad(rest, par_, ch_, idx); x0 = selfx(rest, idx)
        fn(r, S); co, _ = coords(body); r1 = rad(co, par_, ch_, idx)
        rat = sorted(r1[i] / max(r0[i], 1e-4) for i in idx)
        key = f"{name}_{S[0]}"
        res[key] = dict(n=len(idx), p05=round(rat[len(rat)//20], 3), p01=round(rat[len(rat)//100], 3), selfx=selfx(co, idx) - x0)
        print("AUDIT", key, res[key])
        if RENDER and S == "Left":
            f = r.wpos(bn(focus, S)); cam.location = f + off; cam.rotation_euler = (f - cam.location).to_track_quat('-Z','Y').to_euler()
            sc.render.filepath = os.path.join(OUT, name + ".png"); bpy.ops.render.render(write_still=True)
r.reset()
if RENDER:
    for nm_, loc in (("full_front", (0.0,-4.2,1.0)), ("full_back", (0.0,4.2,1.0))):
        cam.location = Vector(loc); cam.rotation_euler = (Vector((0,0,0.92)) - cam.location).to_track_quat('-Z','Y').to_euler()
        sc.render.filepath = os.path.join(OUT, nm_ + ".png"); bpy.ops.render.render(write_still=True)
json.dump(res, open(os.path.join(OUT, "audit.json"), "w"), indent=1)
