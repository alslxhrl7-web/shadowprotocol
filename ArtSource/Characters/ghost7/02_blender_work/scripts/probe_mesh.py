import bpy, sys, bmesh, mathutils
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC+"/ghost7_rigged.fbx")
me = bpy.data.objects["texture_mapping"].data
for d in (1e-6,1e-5,5e-5,1e-4,3e-4):
    bm=bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=d)
    nb=sum(1 for e in bm.edges if e.is_boundary); nm=sum(1 for e in bm.edges if not e.is_manifold)
    # count islands
    print("dist",d,"verts",len(bm.verts),"boundary",nb,"nonmanifold",nm, "tris", sum(len(f.verts)-2 for f in bm.faces), "wire", sum(1 for e in bm.edges if e.is_wire))
    bm.free()
# face sizes
bm=bmesh.new(); bm.from_mesh(me)
import statistics
el=[e.calc_length() for e in bm.edges]
print("edge len median", statistics.median(el), "min", min(el), "p01", sorted(el)[len(el)//100])
print("polys by sides", {k:sum(1 for f in bm.faces if len(f.verts)==k) for k in (3,4,5,6)})
