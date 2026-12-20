# 감독관형 몸을 회색(모양만)과 그림(색만)으로 앞·왼쪽·뒤·오른쪽에서. 인자: fbx obj또는- tex 출력앞이름
import bpy,sys,math
from mathutils import Vector
fbx,tex,out=sys.argv[sys.argv.index('--')+1:][:3]
bpy.ops.wm.read_factory_settings(use_empty=True)
(bpy.ops.wm.obj_import(filepath=fbx,forward_axis='Y',up_axis='Z') if fbx.endswith('.obj') else bpy.ops.import_scene.fbx(filepath=fbx)); sc=bpy.context.scene
m=bpy.data.materials.new('t'); m.use_nodes=True; n=m.node_tree.nodes.new('ShaderNodeTexImage'); n.image=bpy.data.images.load(tex); m.node_tree.nodes.active=n
for o in bpy.data.objects:
    if o.type=='MESH': o.data.materials.clear(); o.data.materials.append(m)
    elif o.type=='ARMATURE': o.hide_render=True
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); cam.data.type='ORTHO'; cam.data.ortho_scale=1.0; sc.collection.objects.link(cam); sc.camera=cam
sc.render.engine='BLENDER_WORKBENCH'; sc.render.resolution_x=sc.render.resolution_y=900; sh=sc.display.shading
for k in('clay','tex'):
    sh.light='STUDIO' if k=='clay' else 'FLAT'; sh.color_type='SINGLE' if k=='clay' else 'TEXTURE'; sh.single_color=(.6,.6,.6); sh.show_cavity=False
    for i,a in enumerate((0,50,180,-50)):
        d=Vector((math.sin(math.radians(a)),-math.cos(math.radians(a)),.1)); c=Vector((0,0.03,1.2)); cam.location=c+d*4; cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=f'{out}_{k}{i}.png'; bpy.ops.render.render(write_still=True)
