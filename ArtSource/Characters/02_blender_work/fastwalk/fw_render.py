import bpy, sys, os, math
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
act_name, out, frames = argv[0], argv[1], [int(x) for x in argv[2].split(',')]
sc = bpy.context.scene
CHN = os.environ.get('CHAR', 'female_agent'); A = bpy.data.objects[CHN + '_final']; B = bpy.data.objects[CHN + '_body']
keep = {A, B}
for o in sc.objects:
    try: o.hide_render = o not in keep
    except Exception: pass
A.animation_data.action = bpy.data.actions[act_name]
loc0 = A.location.copy()
# floor
bpy.ops.mesh.primitive_plane_add(size=6, location=(A.location.x, A.location.y, A.location.z))
fl = bpy.context.active_object; fl.hide_render = False
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading; sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_shadows = True; sh.show_cavity = True
sc.render.resolution_x = 520; sc.render.resolution_y = 520; sc.render.resolution_percentage = 100
sc.render.image_settings.file_format = 'PNG'
cam_d = bpy.data.cameras.new('c7'); cam_d.type = 'ORTHO'; cam_d.ortho_scale = 2.2
cam = bpy.data.objects.new('c7', cam_d); sc.collection.objects.link(cam); sc.camera = cam
base = A.location
views = {'side': (Vector((3.5, 0, 0.95)), Vector((0, 0, 0.95))), 'front': (Vector((0, -3.5, 0.95)), Vector((0, 0, 0.95))),
         'q34': (Vector((2.5, 2.5, 1.6)), Vector((0, 0, 0.9)))}
os.makedirs(out, exist_ok=True)
for vn, (p, t) in views.items():
    cam.location = base + p
    d = (base + t) - cam.location
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    for f in frames:
        sc.frame_set(f)
        sc.render.filepath = os.path.join(out, f"{vn}_{f:03d}.png")
        bpy.ops.render.render(write_still=True)
print("RENDERED")
