import bpy, sys, math, mathutils
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=a[0])
ob=[o for o in bpy.context.scene.objects if o.type=='MESH'][0]
S=[float(x) for x in a[3].split(',')]; ob.scale=S
mat=ob.data.materials[0]; mat.use_nodes=True; nt=mat.node_tree; bs=nt.nodes['Principled BSDF']
im=nt.nodes.new('ShaderNodeTexImage'); im.image=bpy.data.images.load(a[2]+'/base_color.png'); nt.links.new(im.outputs[0],bs.inputs['Base Color'])
nm=nt.nodes.new('ShaderNodeTexImage'); nm.image=bpy.data.images.load(a[2]+'/normal.png'); nm.image.colorspace_settings.name='Non-Color'
nn=nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(nm.outputs[0],nn.inputs[1]); nt.links.new(nn.outputs[0],bs.inputs['Normal'])
bs.inputs['Roughness'].default_value=0.75
bpy.context.view_layer.update()
pts=[ob.matrix_world@mathutils.Vector(c) for c in ob.bound_box]
mn=mathutils.Vector([min(p[i] for p in pts) for i in range(3)]); mx=mathutils.Vector([max(p[i] for p in pts) for i in range(3)])
c=(mn+mx)/2; r=(mx-mn).length
sc=bpy.context.scene; sc.render.engine='BLENDER_EEVEE'; sc.render.resolution_x=sc.render.resolution_y=900
w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[1].default_value=0.5
l=bpy.data.objects.new('sun',bpy.data.lights.new('sun','SUN')); l.data.energy=3.5; l.rotation_euler=(math.radians(50),0,math.radians(-30)); sc.collection.objects.link(l)
cam=bpy.data.objects.new('cam',bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera=cam
for i,(d,zoom) in enumerate([((0.5,-1.2,0.5),1.0),((0.25,-1,0.15),0.5)]):
    dv=mathutils.Vector(d).normalized(); cam.location=c+dv*r*1.15*zoom
    cam.rotation_euler=(c-cam.location).to_track_quat('-Z','Y').to_euler()
    sc.render.filepath=a[1]+f'_{i}.png'; bpy.ops.render.render(write_still=True)
