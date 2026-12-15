import bpy, sys, math
from mathutils import Vector
P="C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/"
OUT="D:/Nexon/AzurPromiliaTemp/claude/s/295217321348/scratchpad/look/"
def shot(name, loc, target, ortho):
    cam=bpy.data.objects.get("Cam")
    if not cam:
        cd=bpy.data.cameras.new("Cam"); cam=bpy.data.objects.new("Cam",cd); bpy.context.scene.collection.objects.link(cam)
    cam.data.type='ORTHO'; cam.data.ortho_scale=ortho
    cam.location=loc
    d=Vector(target)-Vector(loc); cam.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
    bpy.context.scene.camera=cam
    bpy.context.scene.render.filepath=OUT+name+".png"
    bpy.ops.render.render(write_still=True)
for f,tex in [("supervisor_v2_final.fbx","supervisor_v2"),("female_agent_final.fbx","female_agent")]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=P+f)
    sc=bpy.context.scene
    sc.render.engine='BLENDER_WORKBENCH'
    sc.display.shading.light='MATCAP'; sc.display.shading.color_type='SINGLE'; sc.display.shading.show_cavity=True
    sc.render.resolution_x=800; sc.render.resolution_y=800
    for o in bpy.data.objects:
        if o.type=='MESH':
            top=max((o.matrix_world@v.co).z for v in o.data.vertices)
            # print slices
            import numpy as np
            co=np.array([list(o.matrix_world@v.co) for v in o.data.vertices])
            print("SLICES",tex)
            for z in np.arange(top,top-0.42,-0.02):
                s=co[(abs(co[:,2]-z)<0.01)&(abs(co[:,0])<0.2)]
                if len(s): print("  z=%.2f x[%.3f %.3f] y[%.3f %.3f] n=%d"%(z,s[:,0].min(),s[:,0].max(),s[:,1].min(),s[:,1].max(),len(s)))
    n=tex+"_clay"
    c=top-0.15
    shot(n+"_F",(0,-5,c),(0,0,c),0.42)
    shot(n+"_S",(5,0,c),(0,0,c),0.42)
    shot(n+"_Q",(3,-4,c),(0,0,c),0.42)
    shot(n+"_B",(0,5,c),(0,0,c),0.42)
