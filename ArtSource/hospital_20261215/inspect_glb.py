# VARCO GLB 살펴보기: 크기 · 삼각형 수 · 재질 · 텍스처, 앞 · 옆 · 위 사진
#   blender -b --factory-startup --python inspect_glb.py -- <glb> <사진 폴더>
import bpy, sys, os, math
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
GLB, OUT = a[0], a[1]; tag = os.path.splitext(os.path.basename(GLB))[0]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=GLB)
lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3); tris = 0
for o in sc.objects:
    if o.type != "MESH": continue
    o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles)
    for v in o.data.vertices:
        p = o.matrix_world @ v.co
        for i in range(3): lo[i] = min(lo[i], p[i]); hi[i] = max(hi[i], p[i])
    print("[glb] 물체", o.name, len(o.data.vertices), [m.name for m in o.data.materials])
print("[glb]", tag, "삼각형", tris, "최소", [round(v, 3) for v in lo], "최대", [round(v, 3) for v in hi], "크기", [round(hi[i] - lo[i], 3) for i in range(3)])
for im in bpy.data.images: print("[glb] 그림", im.name, tuple(im.size))
c = (lo + hi) / 2; r = (hi - lo).length
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.8, 0.8, 0.8, 1)
sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 900; sc.render.resolution_y = 900
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"; cam.data.ortho_scale = r * 1.05
sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN")); sc.collection.objects.link(sun); sun.data.energy = 2.0
for name, d in (("front", (0, -1, 0)), ("back", (0, 1, 0)), ("side", (1, 0, 0)), ("top", (0, 0, 1)), ("q", (0.6, -1, 0.5))):
    d = Vector(d).normalized(); cam.location = c + d * r * 2; cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler(); sun.rotation_euler = cam.rotation_euler
    sc.render.filepath = f"{OUT}/{tag}_{name}.png"; bpy.ops.render.render(write_still=True)
