# 새 옷을 입힌 모습 확인: 다듬은 몸(회색) + 부품 FBX 색. blender -b -P wear_look.py -- 부품.fbx super_wear.npz 사진앞이름
import bpy,sys,math,numpy as np
from mathutils import Vector
K,W,out=sys.argv[sys.argv.index('--')+1:][:3]; bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=K); sc=bpy.context.scene; z=np.load(W)
col=dict(VestOrange=(.8,.2,.02),VestSilver=(.6,.62,.65),VestTrim=(.02,.02,.025),CuffNavy=(.03,.055,.135),Strap=(.03,.03,.03),Nylon=(.05,.05,.055),Holster=(.02,.02,.02),Polymer=(.04,.04,.04),PolymerIn=(0,0,0))
for m in bpy.data.materials: m.diffuse_color=(*col.get(m.name.split('.')[0],(1,0,1)),1)
me=bpy.data.meshes.new('b'); me.from_pydata(z['BQ'].tolist(),[],z['BT'].tolist()); o=bpy.data.objects.new('b',me); sc.collection.objects.link(o); m=bpy.data.materials.new('body'); m.diffuse_color=(.06,.1,.22,1); me.materials.append(m); me.polygons.foreach_set('use_smooth',[True]*len(me.polygons))
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); cam.data.type='ORTHO'; cam.data.ortho_scale=.85; sc.collection.objects.link(cam); sc.camera=cam; sc.render.engine='BLENDER_WORKBENCH'; sc.render.resolution_x=sc.render.resolution_y=800; sh=sc.display.shading; sh.light='STUDIO'; sh.color_type='MATERIAL'; sh.show_specular_highlight=False
for i,a in enumerate((0,50,180,-50,100,-130)):
    d=Vector((math.sin(math.radians(a)),-math.cos(math.radians(a)),.12)); c=Vector((0,.03,1.22)); cam.location=c+d*4; cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=f'{out}{i}.png'; bpy.ops.render.render(write_still=True)
