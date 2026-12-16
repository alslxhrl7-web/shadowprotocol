import bpy,sys,math
from mathutils import Vector
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
ms=[o for o in bpy.context.scene.objects if o.type=='MESH']
for o in ms: print('OBJ',o.name,len(o.data.vertices),len(o.data.polygons),[m.name for m in o.data.materials], o.matrix_world.to_euler(), o.scale)
for m in bpy.data.materials:
    if m.use_nodes:
        for n in m.node_tree.nodes:
            if n.type=='TEX_IMAGE': print('TEX',m.name,n.image.name,n.image.size[:], [l.to_socket.name for l in n.outputs[0].links])
            if n.type=='BSDF_PRINCIPLED': print('BSDF metal',n.inputs['Metallic'].default_value,'rough',n.inputs['Roughness'].default_value, [ (i.name) for i in n.inputs if i.is_linked])
dg=bpy.context.evaluated_depsgraph_get()
V=[o.matrix_world@v.co for o in ms for v in o.data.vertices]
mn=Vector([min(v[i] for v in V) for i in range(3)]); mx=Vector([max(v[i] for v in V) for i in range(3)])
print('BOUNDS',mn,mx)
# 띠별 단면: z 10단계마다 x,y 범위
for k in range(10):
    z0=mn.z+(mx.z-mn.z)*k/10; z1=z0+(mx.z-mn.z)/10
    s=[v for v in V if z0<=v.z<z1]
    if s: print('Z %.2f-%.2f x[%.3f,%.3f] y[%.3f,%.3f] n%d'%(z0,z1,min(v.x for v in s),max(v.x for v in s),min(v.y for v in s),max(v.y for v in s),len(s)))
# 연결 조각
import bmesh
for o in ms:
    bm=bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen=set(); parts=[]
    for v in bm.verts:
        if v.index in seen: continue
        st=[v]; seen.add(v.index); cnt=0
        while st:
            x=st.pop(); cnt+=1
            for e in x.link_edges:
                y=e.other_vert(x)
                if y.index not in seen: seen.add(y.index); st.append(y)
        parts.append(cnt)
    print('PARTS',sorted(parts,reverse=True)[:10],len(parts))
c=(mn+mx)/2; r=(mx-mn).length
sc=bpy.context.scene; sc.render.engine='BLENDER_EEVEE'; sc.render.resolution_x=sc.render.resolution_y=600
w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(0.6,0.6,0.6,1)
cd=bpy.data.cameras.new('c'); cd.type='ORTHO'; cd.ortho_scale=r*1.05
cam=bpy.data.objects.new('c',cd); sc.collection.objects.link(cam); sc.camera=cam
l=bpy.data.objects.new('l',bpy.data.lights.new('l','SUN')); sc.collection.objects.link(l); l.data.energy=3
# (이름, 카메라 방향, 화면 위)
for name,d,up in (('fromMinusY',Vector((0,1,0)),'Z'),('fromPlusX',Vector((-1,0,0)),'Z'),('fromPlusZ',Vector((0,0,-1)),'Y')):
    cam.location=c-d*r*2; cam.rotation_euler=d.to_track_quat('-Z',up).to_euler(); l.rotation_euler=cam.rotation_euler
    sc.render.filepath=a[1]+'_'+name+'.png'; bpy.ops.render.render(write_still=True)
