import bpy, sys
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
a = sys.argv[sys.argv.index('--')+1:]; out, mode = a[0], (a[1] if len(a) > 1 else "34"); lod = a[2] if len(a) > 2 else "0"
import os; bpy.ops.wm.open_mainfile(filepath=os.environ.get("GH_BLEND", WORK + "/ghost7_work.blend"))
sc = bpy.context.scene
for i in range(3): bpy.data.objects[f"ghost7_LOD{i}"].hide_render = (str(i) != lod)
setup_render(sc)
if mode == "34": add_camera(sc, **CAM34)
elif mode == "head": add_camera(sc, (0.55,-1.1,1.72), (0,0,1.62), lens=60); sc.render.resolution_x=sc.render.resolution_y=1000
elif mode == "torso": add_camera(sc, (0.8,-1.9,1.35), (0,0,1.2), lens=50); sc.render.resolution_x=sc.render.resolution_y=1000
elif mode == "back": add_camera(sc, (-2.4,4.4,1.45), (0,0,0.92))
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
