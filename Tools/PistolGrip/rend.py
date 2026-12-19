import bpy,sys,math
from mathutils import Vector
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.obj_import(filepath=a[0],forward_axis='Z',up_axis='Y')
for o in bpy.data.objects:
    m=bpy.data.materials.new(o.name); m.diffuse_color=(.75,.75,.75,1) if o.name=='hand' else (.25,.4,.6,1); o.data.materials.clear(); o.data.materials.append(m)
    if o.name=='hand':
        for p in o.data.polygons:p.use_smooth=True
s=bpy.context.scene; s.render.engine='BLENDER_WORKBENCH'; s.display.shading.light='STUDIO'; s.display.shading.color_type='MATERIAL'; s.display.shading.show_cavity=True; s.display.shading.show_backface_culling=False
s.render.resolution_x=s.render.resolution_y=620
g=bpy.data.objects['gun']; P=[g.matrix_world@v.co for v in g.data.vertices]
f=max(P,key=lambda p:p.z); lo=min(P,key=lambda p:p.z); fr=max(P,key=lambda p:(Vector((p.x-lo.x,p.y-lo.y))).length); fwd=Vector((fr.x-lo.x,fr.y-lo.y,0)).normalized(); ax=0 if abs(fwd.x)>abs(fwd.y) else 1
fwd=Vector((math.copysign(1,fwd.x),0,0)) if ax==0 else Vector((0,math.copysign(1,fwd.y),0)); sd=Vector((-fwd.y,fwd.x,0)); c=Vector((0,0,-.035))+fwd*.01
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c'));s.collection.objects.link(cam);s.camera=cam;cam.data.lens=50;cam.data.clip_start=.01
for i,d in enumerate((sd+fwd*.15+Vector((0,0,.15)),-sd+fwd*.15+Vector((0,0,.15)),-fwd*.8+sd*-.5+Vector((0,0,.6)),fwd+sd*-.35+Vector((0,0,.1)))):
    cam.location=c+d.normalized()*.4; cam.rotation_euler=(c-cam.location).to_track_quat('-Z','Y').to_euler(); s.render.filepath=a[1]+'_%d.png'%i; bpy.ops.render.render(write_still=True)
