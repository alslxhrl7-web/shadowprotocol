import bpy, sys
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
args = sys.argv[sys.argv.index('--')+1:]
out = args[0]; mode = args[1] if len(args)>1 else "34"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC+"/ghost7_rigged.fbx")
arm = bpy.data.objects["Armature"]; mesh = bpy.data.objects["texture_mapping"]
h = max((mesh.matrix_world @ v.co).z for v in mesh.data.vertices)
s = TARGET_H / h
arm.scale = (s,s,s)
m = mesh.data.materials[0]; imgs = {i.name:i for i in bpy.data.images}; wire_material(m, imgs["base_color"], imgs["normal"], imgs["orm"])
sc = bpy.context.scene
setup_render(sc)
if mode == "34": add_camera(sc, **CAM34)
elif mode == "head": add_camera(sc, (0.55,-1.1,1.72), (0,0,1.62), lens=60); sc.render.resolution_x=sc.render.resolution_y=1000
elif mode == "torso": add_camera(sc, (0.8,-1.9,1.35), (0,0,1.2), lens=50); sc.render.resolution_x=sc.render.resolution_y=1000
elif mode == "back": add_camera(sc, (-2.4,4.4,1.45), (0,0,0.92))
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
