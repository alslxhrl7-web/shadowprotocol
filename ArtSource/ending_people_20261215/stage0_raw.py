# Stage 0: raw look. import, weld, count islands, dump textures, render front / 3-4 / back / face
import bpy, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
rep = {}
for name in NAMES:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{SRC}/{name}_rig.fbx")
    ob = next(o for o in bpy.data.objects if o.type == "MESH")
    os.makedirs(f"{WORK}/raw_tex/{name}", exist_ok=True)
    for im in bpy.data.images:
        if im.size[0] == 0: continue
        im.filepath_raw = f"{WORK}/raw_tex/{name}/{im.name}.png"; im.file_format = "PNG"; im.save()
    bm = bmesh.new(); bm.from_mesh(ob.data)
    before = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    isl = islands(bm)
    info = []
    for g in sorted(isl, key=len, reverse=True):
        xs = [v.co for v in g]
        mn = [min(c[i] for c in xs) for i in range(3)]; mx = [max(c[i] for c in xs) for i in range(3)]
        info.append({"n": len(g), "min": [round(a, 3) for a in mn], "max": [round(a, 3) for a in mx]})
    nonman = sum(1 for e in bm.edges if not e.is_manifold)
    bound = sum(1 for e in bm.edges if e.is_boundary)
    rep[name] = {"verts_before": before, "verts_welded": len(bm.verts), "islands": len(isl), "isl": info[:40], "nonmanifold_edges": nonman, "boundary_edges": bound}
    bm.to_mesh(ob.data); bm.free()
    cam = setup_render()
    os.makedirs(CAP + "/raw", exist_ok=True)
    shoot(cam, (0, 0, 0.5), 2.6, 0, 5, f"{CAP}/raw/{name}_front.png")
    shoot(cam, (0, 0, 0.5), 2.6, 180, 5, f"{CAP}/raw/{name}_back.png")
    bpy.context.scene.render.resolution_x = 1000; bpy.context.scene.render.resolution_y = 1000
    shoot(cam, (0, 0, 0.9), 0.55, 0, 0, f"{CAP}/raw/{name}_face.png", lens=85)
    shoot(cam, (0.42, 0, 0.79), 0.35, 0, 60, f"{CAP}/raw/{name}_handL.png", lens=85)
json.dump(rep, open(f"{WORK}/stage0.json", "w"), indent=1)
