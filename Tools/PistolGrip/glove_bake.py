# 장갑 텍스처 굽기: blender -b low_uv.blend -P glove_bake.py -- <작업 폴더> <크기> <도구 폴더>
import bpy,sys,numpy as np,json
a=sys.argv[sys.argv.index('--')+1:]; O=a[0]+'/'; SZ=int(a[1]); sys.path.insert(0,a[2]); import glove
J={tuple([k.split('_')[0],int(k.split('_')[1])]):np.array(x) for k,x in json.load(open(a[2]+'/human/joints.json')).items()}; s=.288
bpy.data.objects.remove(bpy.data.objects['high']); l=bpy.data.objects['low']; bpy.ops.object.select_all(action='DESELECT'); bpy.context.view_layer.objects.active=l; l.select_set(True)
bpy.ops.object.duplicate(); h=bpy.context.object; m=h.modifiers.new('m','SUBSURF'); m.levels=4; bpy.ops.object.modifier_apply(modifier='m')
def get(o):
    me=o.data; v=np.empty(len(me.vertices)*3); me.vertices.foreach_get('co',v); n=np.empty(len(me.vertices)*3); me.vertices.foreach_get('normal',n); return v.reshape(-1,3),n.reshape(-1,3)
for o,fine in ((h,True),(l,False)):
    v,n=get(o); d,mk=glove.field(v,n,J,s,fine); o.data.vertices.foreach_set('co',(v+n*(d/s)[:,None]).ravel()); o.data.update()
    if not fine: continue
    print('GB 촘촘',len(v),'나옴 mm %.1f..%.1f'%(d.min()*1000,d.max()*1000)); fab=np.array([.031,.032,.034]); col=np.tile(fab,(len(v),1)); rough=np.full(len(v),.86)
    for k,c,r in (('leather',(.015,.015,.016),.62),('strap',(.020,.0205,.022),.80),('plate',(.011,.0112,.012),.48),('seam',(.007,.007,.0075),.9),('stitch',(.055,.056,.058),.8)):
        w=mk[k][:,None]; col=col*(1-w)+np.array(c)*w; rough=rough*(1-mk[k])+r*mk[k]
    for nm,x in (('col',np.c_[col,np.ones(len(v))]),('rgh',np.c_[np.repeat(rough[:,None],3,1),np.ones(len(v))]),('msk',np.c_[mk['leather'],mk['plate'],mk['strap'],np.ones(len(v))])):
        at=o.data.color_attributes.new(nm,'FLOAT_COLOR','POINT'); at.data.foreach_set('color',x.astype('f').ravel())
m=bpy.data.materials.new('glove'); m.use_nodes=True; nt=m.node_tree; bs=[n for n in nt.nodes if n.type=='BSDF_PRINCIPLED'][0]; h.data.materials.clear(); h.data.materials.append(m)
N=lambda t,**k:(lambda n:[setattr(n,x,y) for x,y in k.items()] and n or n)(nt.nodes.new(t)); L=nt.links.new
co=N('ShaderNodeTexCoord'); ac=N('ShaderNodeAttribute',attribute_name='col'); ar=N('ShaderNodeAttribute',attribute_name='rgh'); am=N('ShaderNodeAttribute',attribute_name='msk'); sep=N('ShaderNodeSeparateColor'); L(am.outputs['Color'],sep.inputs[0])
leaf=N('ShaderNodeTexVoronoi',feature='DISTANCE_TO_EDGE'); leaf.inputs['Scale'].default_value=330; L(co.outputs['Object'],leaf.inputs['Vector'])   # 가죽 결
w1=N('ShaderNodeTexWave',bands_direction='X'); w2=N('ShaderNodeTexWave',bands_direction='Z')   # 천 짜임
for w in (w1,w2): w.inputs['Scale'].default_value=62; w.inputs['Distortion'].default_value=.6; L(co.outputs['Object'],w.inputs['Vector'])
mx=N('ShaderNodeMath',operation='MULTIPLY'); L(w1.outputs['Fac'],mx.inputs[0]); L(w2.outputs['Fac'],mx.inputs[1])
nz=N('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value=26; nz.inputs['Detail'].default_value=8; L(co.outputs['Object'],nz.inputs['Vector'])
la=N('ShaderNodeMath',operation='MULTIPLY'); L(leaf.outputs['Distance'],la.inputs[0]); la.inputs[1].default_value=6
mixf=N('ShaderNodeMix',data_type='FLOAT'); mf=lambda n:[x for x in n.inputs if x.type=='VALUE']; L(sep.outputs['Red'],mixf.inputs[0]); L(mx.outputs[0],mf(mixf)[1]); L(la.outputs[0],mf(mixf)[2])
bu=N('ShaderNodeBump'); bu.inputs['Strength'].default_value=.55; bu.inputs['Distance'].default_value=.0011; inv=N('ShaderNodeMath',operation='SUBTRACT'); inv.inputs[0].default_value=1; L(sep.outputs['Green'],inv.inputs[1]); mp=N('ShaderNodeMath',operation='MULTIPLY'); L(mixf.outputs[0],mp.inputs[0]); L(inv.outputs[0],mp.inputs[1]); L(mp.outputs[0],bu.inputs['Height']); b2=N('ShaderNodeBump'); b2.inputs['Strength'].default_value=.5; b2.inputs['Distance'].default_value=.008; L(nz.outputs['Fac'],b2.inputs['Height']); L(bu.outputs[0],b2.inputs['Normal']); L(b2.outputs[0],bs.inputs['Normal'])
ramp=N('ShaderNodeMapRange'); ramp.inputs[1].default_value=.3; ramp.inputs[2].default_value=.7; ramp.inputs[3].default_value=.72; ramp.inputs[4].default_value=1.3; L(nz.outputs['Fac'],ramp.inputs[0]); mc=N('ShaderNodeVectorMath',operation='SCALE'); L(ac.outputs['Color'],mc.inputs[0]); L(ramp.outputs[0],mc.inputs['Scale']); L(mc.outputs[0],bs.inputs['Base Color']); L(ar.outputs['Fac'],bs.inputs['Roughness']); bs.inputs['Metallic'].default_value=0
sc=bpy.context.scene; sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.render.threads_mode='FIXED'; sc.render.threads=8
lm=l.data.materials[0]; nd=lm.node_tree.nodes.active; bpy.ops.object.select_all(action='DESELECT'); h.select_set(True); l.select_set(True); bpy.context.view_layer.objects.active=l; b=sc.render.bake; b.use_selected_to_active=True; b.cage_extrusion=.012; b.max_ray_distance=.03; b.margin=12
for n,t,kw in (('color','DIFFUSE',dict(pass_filter={'COLOR'})),('normal','NORMAL',{}),('rough','ROUGHNESS',{}),('ao','AO',{})):
    im=bpy.data.images.new('g_'+n,SZ,SZ); im.colorspace_settings.name='sRGB' if n=='color' else 'Non-Color'; nd.image=im; sc.cycles.samples=32 if n=='ao' else 4; bpy.ops.object.bake(type=t,**kw); im.filepath_raw=O+f'glove_{n}.png'; im.file_format='PNG'; im.save(); print('GB 구움',n)
# 미리보기
from mathutils import Vector
l.hide_render=True; sc.cycles.samples=24; sc.render.resolution_x=sc.render.resolution_y=800; w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; [setattr(q.inputs[0],'default_value',(.25,.27,.3,1)) for q in w.node_tree.nodes if q.type=='BACKGROUND']
for e,loc in ((60,(-1.5,-2,2.2)),(40,(2,2,1.5)),(30,(1.5,-2,.2))): q=bpy.data.lights.new('l','AREA'); q.energy=e; q.size=1; o=bpy.data.objects.new('l',q); o.location=loc; o.rotation_euler=(Vector((0,0,.5))-Vector(loc)).to_track_quat('-Z','Y').to_euler(); sc.collection.objects.link(o)
c=bpy.data.cameras.new('c'); c.type='ORTHO'; c.ortho_scale=1.03; co=bpy.data.objects.new('c',c); sc.collection.objects.link(co); sc.camera=co
for k,dv in enumerate(((0,-1,.05),(0,1,.05),(-1,-.35,.1))): co.location=Vector((0,0,.49))+Vector(dv)*3; co.rotation_euler=(-Vector(dv)).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=O+f'gl_{k}.png'; bpy.ops.render.render(write_still=True)
