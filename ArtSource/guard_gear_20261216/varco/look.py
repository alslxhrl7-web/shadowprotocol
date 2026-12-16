import bpy,sys,math
from mathutils import Vector
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
ms=[o for o in bpy.context.scene.objects if o.type=='MESH']
pts=[o.matrix_world@Vector(c) for o in ms for c in o.bound_box]
mn=Vector((min(p.x for p in pts),min(p.y for p in pts),min(p.z for p in pts)));mx=Vector((max(p.x for p in pts),max(p.y for p in pts),max(p.z for p in pts)))
print('BOUNDS',mn,mx,'verts',sum(len(o.data.vertices) for o in ms))
c=(mn+mx)/2; r=(mx-mn).length
sc=bpy.context.scene; sc.render.engine='BLENDER_EEVEE'; sc.render.resolution_x=sc.render.resolution_y=700
w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(0.55,0.55,0.55,1)
for i,ang in enumerate([0,90,200]):
    cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera=cam
    t=math.radians(ang); cam.location=c+Vector((math.sin(t)*r*1.3,-math.cos(t)*r*1.3,r*0.3))
    d=c-cam.location; cam.rotation_euler=d.to_track_quat('-Z','Y').to_euler()
    l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN')); sc.collection.objects.link(l); l.rotation_euler=cam.rotation_euler; l.data.energy=3
    sc.render.filepath=a[1]+f'_{i}.png'; bpy.ops.render.render(write_still=True)
