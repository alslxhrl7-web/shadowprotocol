import bpy, bmesh, numpy as np
bpy.ops.wm.open_mainfile(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/FamilyB_mpfb_full.blend")
h=bpy.data.objects["FamilyB_MPFB"]
bi=h.vertex_groups["body"].index
JN=None
bm=bmesh.new(); bm.from_mesh(h.data); dl=bm.verts.layers.deform.active; uv=bm.loops.layers.uv.active
bmesh.ops.delete(bm, geom=[v for v in bm.verts if bi not in v[dl]], context="VERTS")
bmesh.ops.delete(bm, geom=[f for f in bm.faces if min(v.co.z for v in f.verts) < 1.43], context="FACES")
# islands by uv connectivity (shared verts with same uv)
bm.faces.ensure_lookup_table()
import collections
par=list(range(len(bm.faces)))
def f(i):
    while par[i]!=i: par[i]=par[par[i]]; i=par[i]
    return i
for e in bm.edges:
    lf=e.link_faces
    if len(lf)==2:
        a,b=lf
        la=[l for l in a.loops if l.vert in e.verts]; lb=[l for l in b.loops if l.vert in e.verts]
        ok=all(any((x[uv].uv-y[uv].uv).length<1e-5 for y in lb if y.vert==x.vert) for x in la)
        if ok: par[f(a.index)]=f(b.index)
g=collections.defaultdict(list)
for fc in bm.faces: g[f(fc.index)].append(fc)
for k,fs in sorted(g.items(), key=lambda x:-len(x[1])):
    us=np.array([l[uv].uv[:] for fc in fs for l in fc.loops]); cs=np.array([fc.calc_center_median()[:] for fc in fs])
    print(len(fs), us.min(0).round(3), us.max(0).round(3), cs.mean(0).round(3))
