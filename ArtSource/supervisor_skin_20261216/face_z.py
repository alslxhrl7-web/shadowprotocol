import bpy, numpy as np
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/supervisor_v2_final.fbx")
o=next(o for o in bpy.data.objects if o.type=='MESH'); M=o.matrix_world
z=np.array([(M@p.center).z for p in o.data.polygons]); y=np.array([(M@p.center).y for p in o.data.polygons])
np.save(r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/supervisor_skin_20261216/face_z.npy",np.stack([z,y],1))
