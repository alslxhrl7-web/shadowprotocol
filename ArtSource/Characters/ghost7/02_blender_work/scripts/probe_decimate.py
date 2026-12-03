import bpy, sys, bmesh
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC+"/ghost7_rigged.fbx")
o = bpy.data.objects["texture_mapping"]
hg = o.vertex_groups["Head"].index
g = o.vertex_groups.new(name="protect")
for v in o.data.vertices:
    w = sum(x.weight for x in v.groups if x.group == hg)
    g.add([v.index], 1.0 if w > 0.5 else 0.0, 'REPLACE')
def headtris(me):
    return sum(1 for p in me.polygons if p.center.z > 0.88)
print("orig head-area tris(approx polys)", headtris(o.data))
dg = bpy.context.evaluated_depsgraph_get()
for inv in (False, True):
    m = o.modifiers.new("dec", 'DECIMATE'); m.ratio = 0.5; m.vertex_group = "protect"; m.vertex_group_factor = 5.0; m.invert_vertex_group = inv
    o.modifiers.move(len(o.modifiers)-1, 0)
    dg.update(); me = o.evaluated_get(dg).to_mesh()
    print("invert", inv, "total polys", len(me.polygons), "head-area polys", headtris(me))
    o.evaluated_get(dg).to_mesh_clear(); o.modifiers.remove(m)
