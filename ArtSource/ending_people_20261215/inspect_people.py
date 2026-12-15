# Inspect VARCO rigged FBX files: bones, meshes, materials, size, loose parts
import bpy, sys, os, json, bmesh
from mathutils import Vector
SRC = sys.argv[sys.argv.index("--") + 1]
OUT = sys.argv[sys.argv.index("--") + 2]
res = {}
for name in ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(SRC, name + "_rig.fbx"))
    info = {"objects": [], "bones": [], "images": []}
    for o in bpy.data.objects:
        d = {"name": o.name, "type": o.type, "parent": o.parent.name if o.parent else None,
             "loc": list(o.location), "rot": list(o.rotation_euler), "scale": list(o.scale)}
        if o.type == "MESH":
            me = o.data
            me.calc_loop_triangles()
            ws = [o.matrix_world @ v.co for v in me.vertices]
            mn = Vector((min(v.x for v in ws), min(v.y for v in ws), min(v.z for v in ws)))
            mx = Vector((max(v.x for v in ws), max(v.y for v in ws), max(v.z for v in ws)))
            d.update(verts=len(me.vertices), tris=len(me.loop_triangles), min=list(mn), max=list(mx),
                     mats=[m.name if m else None for m in me.materials], vgroups=len(o.vertex_groups),
                     uv=[u.name for u in me.uv_layers], mods=[(m.type, m.object.name if getattr(m, "object", None) else None) for m in o.modifiers])
            # loose islands
            bm = bmesh.new(); bm.from_mesh(me)
            seen = set(); isl = []
            for v in bm.verts:
                if v.index in seen: continue
                st = [v]; seen.add(v.index); n = 0
                while st:
                    c = st.pop(); n += 1
                    for e in c.link_edges:
                        w = e.other_vert(c)
                        if w.index not in seen: seen.add(w.index); st.append(w)
                isl.append(n)
            isl.sort(reverse=True)
            d["islands"] = len(isl); d["island_sizes"] = isl[:15]
            bm.free()
            # weights
            unw = 0; maxinf = 0; nonnorm = 0
            for v in me.vertices:
                s = sum(g.weight for g in v.groups); k = sum(1 for g in v.groups if g.weight > 0)
                if k == 0: unw += 1
                maxinf = max(maxinf, k)
                if abs(s - 1) > 0.02: nonnorm += 1
            d.update(unweighted=unw, max_influences=maxinf, non_normalized=nonnorm)
        if o.type == "ARMATURE":
            for b in o.data.bones:
                info["bones"].append({"name": b.name, "parent": b.parent.name if b.parent else None,
                                      "head": [round(x, 4) for x in (o.matrix_world @ b.head_local)],
                                      "tail": [round(x, 4) for x in (o.matrix_world @ b.tail_local)]})
        info["objects"].append(d)
    for m in bpy.data.materials:
        nodes = []
        if m.node_tree:
            for n in m.node_tree.nodes:
                if n.type == "TEX_IMAGE" and n.image:
                    to = [l.to_socket.name for out in n.outputs for l in out.links]
                    nodes.append({"image": n.image.name, "to": to})
        info.setdefault("materials", []).append({"name": m.name, "tex": nodes})
    for im in bpy.data.images:
        info["images"].append({"name": im.name, "size": list(im.size), "packed": im.packed_file is not None, "path": im.filepath})
    info["actions"] = [a.name for a in bpy.data.actions]
    res[name] = info
json.dump(res, open(OUT, "w"), indent=1)
