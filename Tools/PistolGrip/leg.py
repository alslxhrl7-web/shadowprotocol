# 중무장 권총집을 몸에 매는 끈: 벨트에서 내려오는 걸이 + 허벅지 띠 두 줄. 몸 메시의 허벅지 단면에서 만든다(권총집 원점 기준 좌표, GuardGear.cs Heavy.holster)
# blender -b -P leg.py -- 몸.fbx 나갈.fbx
import bpy,bmesh,sys,math
import numpy as np
from mathutils import Vector
from mathutils.geometry import convex_hull_2d
BODY,OUT=sys.argv[sys.argv.index('--')+1:][:2]; O=Vector((.210,.082,.965))
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=BODY)
P=np.array([o.matrix_world@v.co for o in bpy.data.objects if o.type=='MESH' for v in o.data.vertices])
from mathutils.bvhtree import BVHTree
_v=[];_f=[]
for o in bpy.data.objects:
    if o.type=='MESH': k=len(_v); _v+=[o.matrix_world@v.co for v in o.data.vertices]; _f+=[tuple(i+k for i in q.vertices) for q in o.data.polygons]
BV=BVHTree.FromPolygons(_v,_f)
bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene; parts=[]
mats={n:bpy.data.materials.new(n) for n in ('Polymer','PolymerGrip')}
def solid(name,G,nu,nv,th,mat):   # G[u][v] = 점(바깥 면), 안쪽으로 th
    me=bpy.data.meshes.new(name); me.from_pydata([tuple(Vector(p)-O) for u in G for p in u],[],[(i*nv+j,((i+1)%nu)*nv+j,((i+1)%nu)*nv+j+1,i*nv+j+1) for i in range(nu if name=='Band' else nu-1) for j in range(nv-1)])
    o=bpy.data.objects.new(name,me); sc.collection.objects.link(o); me.materials.append(mats[mat]); bpy.context.view_layer.objects.active=o
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free()
    m=o.modifiers.new('s','SOLIDIFY'); m.thickness=th; m.offset=0; bpy.ops.object.modifier_apply(modifier=m.name)
    m=o.modifiers.new('b','BEVEL'); m.width=th*.35; m.segments=2; m.limit_method='ANGLE'; m.angle_limit=math.radians(50); bpy.ops.object.modifier_apply(modifier=m.name); parts.append(o); return o
def ring(z,c,n=72,off=.0035):   # 허벅지 축에서 밖으로 쏜 광선이 닿는 가장 바깥 표면(다른 다리는 넘지 않는다)
    R=[]
    for a in np.linspace(0,2*math.pi,n,False):
        d=Vector((math.cos(a),math.sin(a),0)); lim=.24 if d.x>=-.05 else min(.24,(c[0]-.004)/-d.x); r=0; s=0
        while s<lim:
            h=BV.ray_cast(Vector((c[0],c[1],z))+d*s,d,lim-s)
            if h[0] is None: break
            s+=h[3]+1e-4; r=s
        R.append(r)
    R=np.array(R); bad=R<.03; R[bad]=np.median(R[~bad]); med=np.array([np.median(R.take(range(k-4,k+5),mode='wrap')) for k in range(n)]); R=np.minimum(R,med+.012)
    for _ in range(3): R=np.maximum(R,(np.roll(R,1)+np.roll(R,-1))/2)
    print('LEG 높이 %.3f 가운데 %s 반지름 %.3f~%.3f'%(z,np.round(c,3),R.min(),R.max())); return np.array(c),R+off
C0=lambda z:(lambda q:((q[:,0].min()+q[:,0].max())/2,(q[:,1].min()+q[:,1].max())/2))(P[(abs(P[:,2]-.84)<.015)&(P[:,0]>.015)&(P[:,0]<.33)])
n=72
for z0 in (.885,.818):
    c,r0=ring(z0-.013,C0(z0)); c1,r1=ring(z0+.013,C0(z0)); G=[]
    for i,a in enumerate(np.linspace(0,2*math.pi,n,False)):
        d=(math.cos(a),math.sin(a)); G.append([(c[0]*(1-k)+c1[0]*k+d[0]*(r0[i]*(1-k)+r1[i]*k),c[1]*(1-k)+c1[1]*k+d[1]*(r0[i]*(1-k)+r1[i]*k),z0-.013+.026*k) for k in np.linspace(0,1,4)])
    solid('Band',G,n,4,.003,'PolymerGrip')
    # 앞쪽 조임쇠
    a=math.radians(-62); i=int((a%(2*math.pi))/(2*math.pi)*n); d=np.array([math.cos(a),math.sin(a)]); t=np.array([-d[1],d[0]]); p=c+d*(r0[i]+.004)
    solid('Buckle',[[(*(p+t*s+d*(.002 if abs(s)<.014 else 0)),z0+k) for k in (-.018,0,.018)] for s in (-.019,-.012,0,.012,.019)],5,3,.006,'Polymer')
# 벨트 걸이: 벨트를 감아 넘어 권총집 판까지
prof=[(.186,1.118),(.200,1.098),(.2125,1.078),(.2165,1.050),(.2150,1.010),(.2130,.935)]   # 벨트 주머니 밑에서 나온다(윗끝이 주머니 앞에 떠 보이지 않게)
solid('Hang',[[(x,.082+s,z) for s in np.linspace(-.024,.024,4)] for x,z in prof],len(prof),4,.004,'PolymerGrip')
solid('HangClip',[[(x+.0035,.082+s,z) for s in (-.029,0,.029)] for x,z in ((.2160,1.006),(.2150,.995),(.2145,.984))],3,3,.005,'Polymer')
for o in parts:
    me=o.data; uv=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        ax=max(range(3),key=lambda i:abs(p.normal[i]))
        for li in p.loop_indices: c=me.vertices[me.loops[li].vertex_index].co; uv.data[li].uv=[(c[1]*50,c[2]*50),(c[0]*50,c[2]*50),(c[0]*50,c[1]*50)][ax]
    o.select_set(True)
bpy.context.view_layer.objects.active=parts[0]; bpy.ops.object.join(); o=parts[0]; o.name='SP_HolsterLeg'; bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38)); m=o.modifiers.new('t','TRIANGULATE'); bpy.ops.object.modifier_apply(modifier=m.name)
print('LEG 삼각형',len(o.data.polygons)); bpy.ops.export_scene.fbx(filepath=OUT,use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',use_tspace=True)
