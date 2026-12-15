import bpy, bmesh, sys
from mathutils import Vector
n = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.open_mainfile(filepath=f"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/{n}_final.blend")
ob = next(o for o in bpy.data.objects if o.type == "MESH")
me = ob.data
mi = {m.name: i for i, m in enumerate(me.materials)}
print("PROBE mats", mi, "shape_keys", me.shape_keys, "mods", [m.type for m in ob.modifiers])
eyev = {v for p in me.polygons if p.material_index == mi[n + "_Eye"] for v in p.vertices}
L = [me.vertices[i].co for i in eyev if me.vertices[i].co.x > 0]; R = [me.vertices[i].co for i in eyev if me.vertices[i].co.x < 0]
for nm, P in (("L", L), ("R", R)):
    mn = Vector((min(p.x for p in P), min(p.y for p in P), min(p.z for p in P))); mx = Vector((max(p.x for p in P), max(p.y for p in P), max(p.z for p in P)))
    print("PROBE eye", nm, len(P), "c", tuple(round(x, 4) for x in (mn + mx) / 2), "size", tuple(round(x, 4) for x in mx - mn))
bm = bmesh.new(); bm.from_mesh(me)
sk = mi[n + "_Skin"]
be = [e for e in bm.edges if len(e.link_faces) == 1 and e.link_faces[0].material_index == sk]
zs = sorted(((e.verts[0].co + e.verts[1].co) / 2).z for e in be)
c = (sum(L, Vector()) / len(L))
near = [e for e in be if (((e.verts[0].co + e.verts[1].co) / 2) - c).length < 0.03]
print("PROBE skin boundary edges", len(be), "near left eye", len(near))
