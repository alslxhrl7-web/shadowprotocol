# 사람 손 모델(사람손_3D작업/hand_fixed/hand_fixed.glb, 194만 면)을 게임용으로 다시 뜬다
# blender -b -P human_low.py -- <hand_fixed.glb> <작업 폴더> <면 수>
import bpy,sys,math
from mathutils import Vector
a=sys.argv[sys.argv.index('--')+1:]; O=a[1]+'/'; NF=int(a[2])
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=a[0])
h=[o for o in bpy.data.objects if o.type=='MESH'][0]; h.name='high'
bpy.context.view_layer.objects.active=h; h.select_set(True); bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
bpy.ops.object.duplicate(); l=bpy.context.object; l.name='low'
def mod(t,**k):
    m=l.modifiers.new('m',t)
    for x,y in k.items(): setattr(m,x,y)
    bpy.ops.object.modifier_apply(modifier=m.name)
mod('REMESH',mode='VOXEL',voxel_size=.005); mod('SMOOTH',factor=.5,iterations=4); print('LOW 복셀',len(l.data.polygons))
r=bpy.ops.object.quadriflow_remesh(target_faces=NF,use_preserve_boundary=False,use_preserve_sharp=False,seed=1); print('LOW 사각',r,len(l.data.polygons))
mod('SHRINKWRAP',target=h,wrap_method='NEAREST_SURFACEPOINT'); mod('SMOOTH',factor=.3,iterations=1)
l.data.materials.clear(); bpy.ops.object.shade_smooth()
bpy.ops.wm.save_as_mainfile(filepath=O+'low.blend',copy=False)
# 마디 자리 재기용 사진: 손등 · 손바닥 · 엄지 쪽
sc=bpy.context.scene; sc.render.engine='BLENDER_WORKBENCH'; sc.display.shading.light='STUDIO'; sc.display.shading.color_type='SINGLE'; sc.display.shading.show_cavity=True; sc.render.resolution_x=sc.render.resolution_y=1400
c=bpy.data.cameras.new('c'); c.type='ORTHO'; c.ortho_scale=1.05; co=bpy.data.objects.new('c',c); sc.collection.objects.link(co); sc.camera=co; ct=Vector((0,0,.49))
for n,d in (('back',(0,-1,0)),('palm',(0,1,0)),('thumb',(-1,0,0))):
    co.location=ct+Vector(d)*3; co.rotation_euler=(-Vector(d)).to_track_quat('-Z','Y').to_euler()
    for who in ('high','low'):
        h.hide_render=who!='high'; l.hide_render=who!='low'; sc.display.shading.show_object_outline=False; sc.render.filepath=O+f'{who}_{n}.png'; bpy.ops.render.render(write_still=True)
