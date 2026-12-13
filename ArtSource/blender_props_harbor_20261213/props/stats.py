import bpy, sys, os, json, bmesh, math
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out = args[0]
files = args[1:]
res = {}
for f in files:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f)
    info = {"objects": []}
    for o in bpy.context.scene.objects:
        d = {"name": o.name, "type": o.type, "parent": o.parent.name if o.parent else None,
             "loc": [round(x, 3) for x in o.location], "rot": [round(math.degrees(x), 1) for x in o.rotation_euler],
             "scale": [round(x, 4) for x in o.scale]}
        if o.type == "MESH":
            me = o.data
            bm = bmesh.new(); bm.from_mesh(me)
            tris = sum(len(f.verts) - 2 for f in bm.faces)
            nonman = sum(1 for e in bm.edges if not e.is_manifold)
            bnd = sum(1 for e in bm.edges if e.is_boundary)
            parts = 0
            seen = set()
            for v in bm.verts:
                if v.index in seen: continue
                parts += 1
                st = [v]
                seen.add(v.index)
                while st:
                    x = st.pop()
                    for e in x.link_edges:
                        y = e.other_vert(x)
                        if y.index not in seen:
                            seen.add(y.index); st.append(y)
            ws = [o.matrix_world @ Vector(c) for c in o.bound_box]
            mn = [min(p[i] for p in ws) for i in range(3)]; mx = [max(p[i] for p in ws) for i in range(3)]
            d.update({"verts": len(me.vertices), "tris": tris, "nonmanifold": nonman, "boundary": bnd, "parts": parts,
                      "uv": [u.name for u in me.uv_layers], "mats": [m.name if m else None for m in me.materials],
                      "size": [round(mx[i] - mn[i], 3) for i in range(3)], "min": [round(x, 3) for x in mn]})
            texs = []
            for m in me.materials:
                if m and m.use_nodes:
                    for n in m.node_tree.nodes:
                        if n.type == "TEX_IMAGE" and n.image:
                            texs.append(os.path.basename(n.image.filepath) + f" {n.image.size[0]}x{n.image.size[1]}")
            d["tex"] = texs
            bm.free()
        info["objects"].append(d)
    res[os.path.basename(f)] = info
json.dump(res, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
