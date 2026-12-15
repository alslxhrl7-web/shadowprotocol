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
    sc.render.engine='BLENDER_EEVEE'
    sc.render.resolution_x=900; sc.render.resolution_y=1100
    w=bpy.data.worlds.new("W"); sc.world=w; w.use_nodes=True
    w.node_tree.nodes["Background"].inputs[0].default_value=(0.6,0.6,0.6,1); w.node_tree.nodes["Background"].inputs[1].default_value=1.0
    sd=bpy.data.lights.new("S",'SUN'); so=bpy.data.objects.new("S",sd); sc.collection.objects.link(so); so.rotation_euler=(math.radians(60),0,math.radians(-30)); sd.energy=3
    for o in bpy.data.objects:
        if o.type=='MESH':
            mat=o.material_slots[0].material
            mat.use_nodes=True
            nt=mat.node_tree
            bs=[n for n in nt.nodes if n.type=='BSDF_PRINCIPLED'][0]
            t=nt.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(P+"Textures/"+tex+"_BaseColor.png")
            nt.links.new(t.outputs[0],bs.inputs['Base Color'])
            top=max((o.matrix_world@v.co).z for v in o.data.vertices)
    n=tex
    shot(n+"_front",(0,-5,0.9),(0,0,0.9),2.0)
    shot(n+"_back",(0,5,0.9),(0,0,0.9),2.0)
    shot(n+"_headF",(0,-5,top-0.17),(0,0,top-0.17),0.45)
    shot(n+"_headS",(5,0,top-0.17),(0,0,top-0.17),0.45)
    shot(n+"_headQ",(3,-4,top-0.17),(0,0,top-0.17),0.45)
    shot(n+"_torsoQ",(3,-4,1.2),(0,0,1.2),0.9)
