import bpy, sys, bmesh, mathutils
from collections import Counter
path = sys.argv[sys.argv.index('--')+1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=path)
sc = bpy.context.scene
print("FPS", sc.render.fps, sc.render.fps_base, "frame", sc.frame_start, sc.frame_end)
for o in bpy.data.objects:
    print("OBJ", o.name, o.type, "parent", o.parent.name if o.parent else None, "loc", tuple(round(v,4) for v in o.location), "rot", tuple(round(v,4) for v in o.rotation_euler), o.rotation_mode, "scale", tuple(round(v,4) for v in o.scale))
    if o.type=='MESH':
        me=o.data
        bb=[o.matrix_world@mathutils.Vector(c) for c in o.bound_box]
        print(" bbox min", [round(min(v[i] for v in bb),4) for i in range(3)], "max", [round(max(v[i] for v in bb),4) for i in range(3)])
        tris=sum(len(p.vertices)-2 for p in me.polygons)
        print(" verts", len(me.vertices), "polys", len(me.polygons), "tris", tris, "uvs", [u.name for u in me.uv_layers], "mats", [m.name if m else None for m in me.materials])
        print(" mods", [(m.type, getattr(m,'object',None) and m.object.name) for m in o.modifiers])
        print(" vgroups", len(o.vertex_groups), [g.name for g in o.vertex_groups])
        cnt=Counter(len([g for g in v.groups if g.weight>0]) for v in me.vertices)
        print(" influences hist", sorted(cnt.items()))
        sums=[sum(g.weight for g in v.groups) for v in me.vertices]
        print(" weight sum min/max", min(sums), max(sums))
        bm=bmesh.new(); bm.from_mesh(me)
        print(" loose verts", sum(1 for v in bm.verts if not v.link_edges), "nonmanifold edges", sum(1 for e in bm.edges if not e.is_manifold), "boundary", sum(1 for e in bm.edges if e.is_boundary))
        print(" degenerate faces", sum(1 for f in bm.faces if f.calc_area()<1e-10))
        r=bmesh.ops.find_doubles(bm, verts=bm.verts, dist=1e-5)
        print(" doubles@1e-5", len(r['targetmap']))
        bm.free()
        print(" has custom normals", me.has_custom_normals)
    if o.type=='ARMATURE':
        for b in o.data.bones:
            print(" BONE", b.name, "parent", b.parent.name if b.parent else None, "head", tuple(round(v,4) for v in b.head_local), "tail", tuple(round(v,4) for v in b.tail_local), "roll-ish y", tuple(round(v,3) for v in b.matrix_local.to_3x3().col[2]))
        ad=o.animation_data
        print(" action", ad.action.name if ad and ad.action else None)
for a in bpy.data.actions:
    print("ACTION", a.name, a.frame_range[:], "users", a.users)
    try:
        fcs = a.fcurves
    except AttributeError:
        fcs = [fc for l in a.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
    print("  fcurves", len(fcs))
    for fc in fcs:
        if 'Hips' in fc.data_path and 'location' in fc.data_path or ('Root' in fc.data_path and 'location' in fc.data_path):
            ks=[k.co[1] for k in fc.keyframe_points]
            print("  ", fc.data_path, fc.array_index, "n", len(ks), "min/max", round(min(ks),4), round(max(ks),4), "first", round(ks[0],4), "last", round(ks[-1],4))
for m in bpy.data.materials:
    print("MAT", m.name)
    if m.node_tree:
        for n in m.node_tree.nodes:
            print("  node", n.type, n.name, getattr(n,'image',None) and (n.image.name, tuple(n.image.size)))
for im in bpy.data.images:
    print("IMG", im.name, tuple(im.size), im.filepath, im.packed_file is not None, im.colorspace_settings.name)
