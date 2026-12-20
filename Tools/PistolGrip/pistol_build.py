# 경비 권총(콤팩트 9mm, 표기 없음) 만들기. 좌표 = mm, z: 슬라이드 뒤끝 0 → 총구 174, y: 슬라이드 밑 0, x: 오른쪽 +
# blender -b -P pistol_build.py -- 나갈.fbx 거리격자.npz 사진앞이름
import bpy,bmesh,sys,math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import flatnorm
OUT,SDF,PIC=sys.argv[sys.argv.index('--')+1:][:3]
SC=1.18          # 경비 손(장갑 폭 약 11cm)이 사람보다 커서 총도 그만큼 키운다: 실물 치수 × 1.18. grip.py · GuardPistol.cs의 수치와 같이 바꿀 것
OZ,OY=-50.,2.   # 총 로컬 원점(게임): 슬라이드 뒤끝이 z -5cm
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
def B(x,y,z): return Vector((-x,-(z+OZ),y+OY))*SC/1000   # Unity (x,y,z) → Blender
mats={}
for n,c,m,r in (('SteelSlide',(.045,.046,.05),1,.42),('Polymer',(.028,.028,.029),0,.62),('PolymerGrip',(.024,.024,.025),0,.8),('SteelBarrel',(.13,.13,.135),1,.36),('SightWhite',(.75,.75,.72),0,.5),('PolymerIn',(.01,.01,.01),0,.9),('SteelEdge',(.2,.2,.2),1,.5),('SlideTop',(.06,.06,.065),1,.42)):
    k=bpy.data.materials.new(n); k.use_nodes=True; b=k.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value=(*c,1); b.inputs['Metallic'].default_value=m; b.inputs['Roughness'].default_value=r; k.diffuse_color=(*c,1); mats[n]=k
parts=[]
def mk(name,V,F,mat,edge=None):
    me=bpy.data.meshes.new(name); me.from_pydata([B(*v) for v in V],[],F); o=bpy.data.objects.new(name,me); sc.collection.objects.link(o)
    me.materials.append(mats[mat]); 
    if edge: me.materials.append(mats[edge])
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free(); return o
def smooth(P,n=5,closed=True):
    P=[np.array(p,float) for p in P]; N=len(P); R=[]
    for i in range(N if closed else N-1):
        g=lambda k:P[k%N] if closed else P[min(max(k,0),N-1)]
        a,b,c,d=g(i-1),g(i),g(i+1),g(i+2)
        for t in np.arange(n)/n: R.append(.5*((2*b)+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3))
    if not closed: R.append(P[-1])
    return R
def ext(name,P,x0,x1,mat,edge=None):
    n=len(P); V=[(x0,p[1],p[0]) for p in P]+[(x1,p[1],p[0]) for p in P]
    return mk(name,V,[tuple(range(n)),tuple(range(2*n-1,n-1,-1))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)],mat,edge)
def box(name,x0,x1,y0,y1,z0,z1,mat,edge=None): return ext(name,[(z0,y0),(z1,y0),(z1,y1),(z0,y1)],x0,x1,mat,edge)
def cylz(name,cx,cy,r,z0,z1,mat,n=32):
    V=[(cx+r*math.cos(a),cy+r*math.sin(a),z) for z in (z0,z1) for a in np.linspace(0,2*math.pi,n,False)]
    return mk(name,V,[tuple(range(n)),tuple(range(2*n-1,n-1,-1))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)],mat)
def cylx(name,y,z,r,x0,x1,mat,n=20):
    return ext(name,[(z+r*math.cos(a),y+r*math.sin(a)) for a in np.linspace(0,2*math.pi,n,False)],x0,x1,mat)
def apply(o,m):
    bpy.context.view_layer.objects.active=o
    for q in bpy.data.objects: q.select_set(q==o)
    bpy.ops.object.modifier_apply(modifier=m.name)
def cut(o,c):
    m=o.modifiers.new('b','BOOLEAN'); m.operation='DIFFERENCE'; m.solver='EXACT'; m.object=c; apply(o,m); bpy.data.objects.remove(c)
def bev(o,w,seg=2,ang=35,mat=-1):
    m=o.modifiers.new('v','BEVEL'); m.width=w*SC/1000; m.segments=seg; m.limit_method='ANGLE'; m.angle_limit=math.radians(ang); m.material=mat; m.use_clamp_overlap=True; m.harden_normals=False; apply(o,m)
low=[]   # 손 맞추기용 닫힌 덩어리
def keep(o): q=o.copy(); q.data=o.data.copy(); low.append(q); return o
def add(o): parts.append(o); return o
# ── 슬라이드: 윗모서리를 깎은 네모 단면
w=12.75; pf=[(-w,.15),(w,.15),(w,16.9),(w-4.2,21.2),(-w+4.2,21.2),(-w,16.9)]
V=[(x,y,z) for z in (0,174) for x,y in pf]
sl=mk('Slide',V,[(5,4,3,2,1,0),(6,7,8,9,10,11)]+[(i,(i+1)%6,6+(i+1)%6,6+i) for i in range(6)],'SteelSlide'); keep(sl)
cut(sl,box('c',2.2,20,9.6,30,76,104,'Polymer'))                       # 탄피 나오는 창(오른쪽 · 위)
cut(sl,box('c',-5,3,17,30,76,104,'Polymer'))
for i in range(6):                                                    # 뒤쪽 미끄럼 홈
    for s in (-1,1):
        z=9+i*4.6; cut(sl,box('c',min(s*(w-.75),s*20),max(s*(w-.75),s*20),2.4,16.6,z,z+2.1,'SteelSlide'))
for i in range(5):                                                    # 앞쪽 미끄럼 홈
    for s in (-1,1):
        z=136+i*4.6; cut(sl,box('c',min(s*(w-.75),s*20),max(s*(w-.75),s*20),2.4,15.5,z,z+2.1,'SteelSlide'))
cut(sl,cylz('c',0,9.8,7.2,170,180,'Polymer'))
bm=bmesh.new(); bm.from_mesh(sl.data); wl=bm.edges.layers.float.get('bevel_weight_edge') or bm.edges.layers.float.new('bevel_weight_edge')
for e in bm.edges:   # 몸통과 맞닿는 아랫모서리는 뺀다: 얇은 깎임 면이 빛을 받아 점선으로 깜빡인다
    if len(e.link_faces)==2 and e.calc_face_angle()>math.radians(30) and not all(v.co.z*1000/SC-OY<1 for v in e.verts): e[wl]=1
bm.to_mesh(sl.data); bm.free()
sl.data.materials.append(mats['SteelEdge']); m=sl.modifiers.new('v','BEVEL'); m.width=1.5*SC/1000; m.segments=3; m.limit_method='WEIGHT'; m.material=len(sl.data.materials)-1; apply(sl,m); add(sl)
for q in sl.data.polygons:   # 미끄럼 홈의 가는 모서리까지 밝으면 화소보다 얇아 점선으로 깨진다 → 홈 안은 슬라이드 색
    z,y=-q.center[1]*1000/SC-OZ,q.center[2]*1000/SC-OY
    if sl.data.materials[q.material_index].name=='SteelEdge' and 2.<y<17.2 and (8<z<35.4 or 135<z<157.6): q.material_index=0   # 모서리는 닳은 강철
add(box('Chamber',-4.2,10.9,3,19.5,77.6,102.4,'SteelBarrel')); bev(parts[-1],1.3,3)   # 슬라이드보다 1.8mm 낮고 둘레에 틈: 같은 높이면 납작한 네모로 보인다
add(box('PortDark',-5.2,9.6,2.5,18.,75.8,104.2,'PolymerIn'))
ex=add(box('Extractor',12.3,13.2,12,15.6,59,75.6,'SteelSlide')); bev(ex,.35,1,30)
ba=cylz('Barrel',0,9.8,6.7,120,177.5,'SteelBarrel'); cut(ba,cylz('c',0,9.8,5.1,160,190,'Polymer')); bev(ba,.5); add(ba)
add(cylz('BoreDark',0,9.8,5.2,170.5,171.5,'PolymerIn'))
bp=add(box('BackPlate',-8.6,8.6,1.6,18.6,-.5,1,'Polymer')); bev(bp,.8)
# ── 각인(가상의 구경 · 일련번호, 상표 없음): 슬라이드 옆면에 0.12mm 도드라진 글자
def mark(txt,size,side,z0,y0):
    cu=bpy.data.curves.new('m','FONT'); cu.body=txt; cu.size=size*.86; cu.extrude=.06; cu.font=bpy.data.fonts.load('C:/Windows/Fonts/arialbd.ttf',check_existing=True); cu.resolution_u=2; cu.space_character=1.12; q=bpy.data.objects.new('m',cu); sc.collection.objects.link(q); bpy.context.view_layer.update()
    me=bpy.data.meshes.new_from_object(q.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(q)
    V=[(side*(w+.02+v.co.z),y0+v.co.y,z0+side*v.co.x) for v in me.vertices]; add(mk('Mark',V,[tuple(p.vertices) for p in me.polygons],'SightWhite'))   # 레이저 각인: 어두운 슬라이드 위 은은한 회색
mark('CAL 9x19',6.6,-1,122,8.6); mark('C7-40912',4.6,-1,122,2.7); mark('C7-40912',4.6,1,106,5.)
# ── 가늠자 · 가늠쇠(뒤 흰 테, 앞 흰 점)
rs=box('SightRear',-8.2,8.2,20.8,27.2,4.0,13.5,'Polymer'); cut(rs,box('c',-1.75,1.75,22.4,30,0,20,'Polymer')); bev(rs,.35,1); add(rs)
for s in (-1,1): add(box('W',min(s*1.95,s*2.65),max(s*1.95,s*2.65),21.9,26.,4.43,4.7,'SightWhite'))
add(box('W',-2.65,2.65,21.1,21.9,4.43,4.7,'SightWhite'))
fs=add(box('SightFront',-2.1,2.1,20.8,26.2,161.5,169,'Polymer')); bev(fs,.35,1); add(cylz('W',0,24.2,1.2,161.4,161.8,'SightWhite',16))
# ── 몸통 위쪽(더스트 커버 포함)
fu=ext('FrameUpper',[(-1.5,.3)]+smooth([(-3.2,-2.6),(-3,-6),(-.4,-8),(6,-9),(30,-11),(58,-20.5),(80,-19.5),(100,-18),(112,-17.6),(124,-17.4),(140,-17.2),(166,-16.8),(172,-14.4),(173.2,-10)],4,False)+[(173.2,.3)],-12.4,12.4,'Polymer'); keep(fu)   # 슬라이드(12.75)보다 조금 좁게: 넓거나 같으면 윗면이 실처럼 보이며 빛을 받아 흰 점선이 된다
for s in (-1,1):   # 레일 홈: 아랫면을 비스듬히(평평한 턱은 위 조명을 받아 흰 실선이 된다)
    q=[(9.9,-7.0),(20,-7.0),(20,-26.),(9.9,-9.2)]; cut(fu,mk('c',[(s*x,y,z) for z in (130,190) for x,y in q],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],'Polymer'))
cut(fu,box('c',-20,20,-30,-14.6,148,153.5,'Polymer'))
# 슬라이드와 맞닿는 윗모서리는 각지게 둔다: 둥글리면 그 면이 위를 봐서 빛을 받아 흰 점선으로 보인다(14차 검사)
bm=bmesh.new(); bm.from_mesh(fu.data); wl=bm.edges.layers.float.get('bevel_weight_edge') or bm.edges.layers.float.new('bevel_weight_edge')
for e in bm.edges:
    if len(e.link_faces)==2 and e.calc_face_angle()>math.radians(50) and not all(v.co.z*1000/SC-OY>-.2 for v in e.verts): e[wl]=1
bm.to_mesh(fu.data); bm.free()
m=fu.modifiers.new('v','BEVEL'); m.width=2.2*SC/1000; m.segments=4; m.limit_method='WEIGHT'; m.use_clamp_overlap=True; apply(fu,m); add(fu); fu.data.materials.append(mats['PolymerIn'])
for q_ in fu.data.polygons:   # 레일 홈 안쪽은 반사 없는 검정: 얇은 턱이 흰 실선으로 뜨지 않으면서 홈이 또렷하다
    x_,y_,z_=abs(q_.center[0])*1000/SC,q_.center[2]*1000/SC-OY,-q_.center[1]*1000/SC-OZ
    if z_>129 and -9.6<y_<-6.6 and x_<12.1 and x_>9: q_.material_index=len(fu.data.materials)-1
add(box('Rail',-11.4,11.4,-3,3,2,171,'Polymer'))   # 슬라이드와 몸통 사이 틈으로 뒤쪽 빛이 새지 않게
add(cylz('GuideRod',0,-5.6,3.3,160,174.2,'SteelSlide',20))
# ── 손잡이: 앞 · 뒤 곡선 사이를 둥근 네모 단면으로 잇는다
F=[(61,-12),(61,-22),(60,-33),(57.5,-43),(53,-53),(47.8,-63),(43.2,-73.5),(38,-87),(33.6,-99),(30.8,-109.2)]   # 손잡이 길이는 긴 손잡이형(약지 · 새끼 자리)
K=[(-2.6,-4.5),(-.3,-11),(5.6,-17.5),(8.8,-25),(7.2,-34),(1.8,-44.5),(-4.6,-56.5),(-11.6,-71),(-16.6,-84),(-19.6,-96.6)]   # 앞뒤 두께는 실물 53mm 안팎
W=[25.8,25.8,26.2,27.4,28.6,29.4,30,30.2,30.6,30.6]
FF,KK=smooth(F,4,False),smooth(K,4,False); WW=[float(v[0]) for v in smooth([(a,0) for a in W],4,False)]
M=40; V=[]; 
for (fz,fy),(kz,ky),ww in zip(FF,KK,WW):
    cz,cy=(fz+kz)/2,(fy+ky)/2
    for a in np.linspace(0,2*math.pi,M,False):
        c,s=math.cos(a),math.sin(a); sq=min(1,max(0,(cy+32)/16)); e=2/(3.4+14*sq); p=abs(c)**(2/(2.7+3*sq))*math.copysign(1,c); q=abs(s)**e*math.copysign(1,s)
        V.append((q*ww/2,cy+(fy-ky)/2*p,cz+(fz-kz)/2*p))
n=len(FF); G=[tuple(range(M)),tuple(range(n*M-1,(n-1)*M-1,-1))]+[(r*M+i,r*M+(i+1)%M,(r+1)*M+(i+1)%M,(r+1)*M+i) for r in range(n-1) for i in range(M)]
gr=mk('Grip',V,G,'Polymer'); gr.data.materials.append(mats['PolymerGrip']); keep(gr)
for p in gr.data.polygons:                                            # 옆면 · 앞 · 뒤 까끌한 판
    k=p.index-2
    if k>=0:
        r,i=divmod(k,M); d=i/M*360
        if 15<=r<=33 and (d<=14 or d>=337 or 38<=d<=142 or 160<=d<=200 or 218<=d<=322): p.material_index=1
add(gr)
# ── 방아쇠울 · 방아쇠
go=smooth([(110.6,-19),(110.8,-32),(111.2,-43),(110.6,-47.2),(107,-48.8),(96,-49),(80,-48.6),(66,-47.4),(57,-46),(52,-40),(52,-22),(80,-13),(111,-13)],4)
gd=ext('Guard',go,-5.8,5.8,'Polymer'); cut(gd,ext('c',smooth([(104.6,-19),(106.2,-33),(104,-40),(98,-42.4),(84,-42.6),(71,-42),(64,-38.6),(61,-32),(61.6,-25),(67,-20.5),(84,-16)],4),-20,20,'Polymer')); keep(gd); bev(gd,1.7,3,50); add(gd)
tr=ext('Trigger',smooth([(64,-16),(62.5,-24),(64.5,-31),(69,-36.5),(75.5,-40),(78.6,-39.6),(75.4,-35),(72.6,-29.5),(72.4,-23),(76,-16)],4),-4.2,4.2,'Polymer'); keep(tr); bev(tr,.8,2,50); add(tr)
add(ext('TriggerBlade',smooth([(69,-20),(68.5,-28),(72,-34),(76.2,-37.6),(76.9,-36),(74,-31),(73.4,-26),(73.9,-21)],3),-1.2,1.2,'Polymer'))
# ── 조작부
ss=add(ext('SlideStop',[(43,-.6),(54,-.6),(60,-2.4),(60,-5.0),(47,-5.4),(43,-3.8)],-17,-12.2,'SteelSlide')); bev(ss,.7,2,30)
for s in (-1,1):
    t=add(box('Takedown',min(s*12.4,s*15.6),max(s*12.4,s*15.6),-9.2,-2.8,87.4,92.8,'SteelSlide')); bev(t,.4,1,30)
    for y,z,r in ((-8.4,78,1.9),(-13.2,71.5,1.5),(-10.4,14,1.5)): add(cylx('Pin',y,z,r,min(s*12.4,s*13.4),max(s*12.4,s*13.4),'SteelSlide'))
mr=add(box('MagRelease',-17,-9,-33.5,-27,43.5,50,'Polymer')); bev(mr,.7,2)
# ── 탄창 바닥판: 손잡이 밑면을 따라 기울어짐
f,k=np.array(F[-1],float),np.array(K[-1],float); d=(f-k)/np.linalg.norm(f-k); nn=np.array([d[1],-d[0]]); nn=nn if nn[1]<0 else -nn
a,b=k+d*3-nn*1,f+d*2.6-nn*1
mg=add(ext('MagBase',[a,b,b+nn*6.6-d*.6,a+nn*8.6+d*1.2],-14.6,14.6,'Polymer')); keep(mg); bev(mg,1.6,3,40)
# 긴 탄창: 두 손으로 감싸면 바닥판까지 손에 묻혀 총이 손 위에 얹힌 것처럼 보인다 → 강철 몸통 + 늘인 바닥판이 손 밑으로 나온다(손 맞추기 덩어리에는 넣지 않는다)
a2,b2=a+nn*8.+d*2.2,b+nn*6.-d*1.6; add(ext('MagBody',[a2,b2,b2+nn*6.5,a2+nn*6.5],-11.8,11.8,'Polymer')); bev(parts[-1],1.4,2,40)
a3,b3=a2+nn*5.5-d*1.8,b2+nn*5.5+d*1.8; m3=add(ext('MagPad',[a3,b3,b3+nn*6-d*.8,a3+nn*7.2+d*1.],-13.6,13.6,'Polymer')); bev(m3,1.8,3,40)
# 방아쇠울 안쪽 면: 맞은편 조명이 그림자 없이 스쳐 비춰 흰 띠로 뜬다 → 반사 없는 재질
gd.data.materials.append(mats['PolymerIn']); _c=SC/1000
for q in gd.data.polygons:
    y,z=q.center[2]/_c-OY,-q.center[1]/_c-OZ; d=Vector((-31-y,82-z)); n=Vector((q.normal[2],-q.normal[1]))
    if abs(q.normal[0])<.8 and d.length<27 and d.normalized().dot(n)>.25: q.material_index=len(gd.data.materials)-1
print('안쪽 면',sum(q.material_index==len(gd.data.materials)-1 for q in gd.data.polygons))
# 합치기 · UV(상자 투영, 2cm = 1)
for o in parts:
    me=o.data; uv=me.uv_layers.new(name='UVMap'); 
    for p in me.polygons:
        nrm=p.normal; ax=max(range(3),key=lambda i:abs(nrm[i]))
        for li in p.loop_indices:
            c=me.vertices[me.loops[li].vertex_index].co
            if o is sl:   # 슬라이드: 닳음 그림(textures.py Slide)용 펼침. 가로 = 길이 180mm, 세로 = 밑에서 옆면 · 깎임 · 윗면 가운데까지 40mm씩, 위 절반이 오른쪽 면
                X_,Y_,Z_=-c[0]*1000/SC,c[2]*1000/SC-OY,-c[1]*1000/SC-OZ; end=abs(nrm[1])>.7; mx=-p.center[0]; uv.data[li].uv=[((112+X_*.8 if end else Z_)+2)/180,min(.999,max(.001,(Y_+(0 if end else max(0,12.75-abs(X_))))/40))*.5+(.5 if mx>0 else 0)]; continue
            uv.data[li].uv=[(c[1]*50,c[2]*50),(c[0]*50,c[2]*50),(c[0]*50,c[1]*50)][ax]
sl.data.materials.append(mats['SlideTop']); sl.data.polygons.foreach_set('material_index',[len(sl.data.materials)-1]*len(sl.data.polygons))
sl.data.materials.append(mats['PolymerIn'])
for q in sl.data.polygons:   # 배출구 앞뒤 벽은 조명을 정면으로 받아 흰 조각으로 뜬다 → 어둡게
    if abs(q.normal[1])>.7 and 70<-q.center[1]*1000/SC-OZ<110: q.material_index=len(sl.data.materials)-1
for q in bpy.data.objects: q.select_set(q in parts)
bpy.context.view_layer.objects.active=sl; bpy.ops.object.join(); sl.name='SP_GuardPistol'; sl.data.name='SP_GuardPistol'
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38))
m=sl.modifiers.new('w','WEIGHTED_NORMAL'); m.keep_sharp=True; apply(sl,m)
m=sl.modifiers.new('t','TRIANGULATE'); apply(sl,m); flatnorm.fix(sl)
l1=sl.copy(); l1.data=sl.data.copy(); sc.collection.objects.link(l1); l1.name='SP_GuardPistol_LOD1'; m=l1.modifiers.new('d','DECIMATE'); m.ratio=2200/len(sl.data.polygons); apply(l1,m); sl.name='SP_GuardPistol_LOD0'
for q in bpy.data.objects: q.select_set(q in (sl,l1))
print('GUN 삼각형',len(l1.data.polygons),len(sl.data.polygons),'재질',[x.name for x in sl.data.materials])
bpy.ops.export_scene.fbx(filepath=OUT,use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',use_tspace=True)
# 부호 거리 격자(총 로컬 m, 안쪽 음수)
if SDF!='-':
    T=[]
    for q in low:
        bm=bmesh.new(); bm.from_mesh(q.data); bmesh.ops.triangulate(bm,faces=bm.faces); T.append(BVHTree.FromBMesh(bm)); bm.free()
    h=.002; X=np.arange(-.044,.0441,h); Y=np.arange(-.152,.0461,h); Z=np.arange(-.110,.1701,h); D=np.full((len(X),len(Y),len(Z)),9.,'f4')
    for i,x in enumerate(X):
        for j,y in enumerate(Y):
            for l,z in enumerate(Z):
                p=Vector((-x,-z,y)); best=9.
                for t in T:
                    c,nr,_,ds=t.find_nearest(p)
                    s=0
                    for dr in (Vector((.31,.52,.79)),Vector((-.67,.23,-.70)),Vector((.1,-.93,.35))):
                        if ds>.03: break
                        o=p; cnt=0
                        while True:
                            r=t.ray_cast(o,dr)
                            if r[0] is None: break
                            cnt+=1; o=r[0]+dr*1e-6
                        s+=cnt&1
                    v=-ds if s>=2 else ds
                    if v<best: best=v
                D[i,j,l]=best
    gv=np.array([(-v.co.x,v.co.z,-v.co.y) for v in sl.data.vertices]); gf=np.array([tuple(q.vertices) for q in sl.data.polygons])
    np.savez_compressed(SDF,X=X,Y=Y,Z=Z,D=D,gv=gv,gf=gf); print('격자',D.shape,D.min())
# 확인 사진
sc.render.engine='CYCLES'; sc.cycles.samples=48; sc.cycles.device='CPU'
wd=bpy.data.worlds.new('w'); sc.world=wd; wd.use_nodes=True; wd.node_tree.nodes['Background'].inputs[0].default_value=(.55,.57,.6,1); wd.node_tree.nodes['Background'].inputs[1].default_value=.7
c=B(0,-34,78)
for loc,e in (((.4,.3,.6),18),((-.5,-.1,.5),14),((.0,.6,.1),8)):
    l=bpy.data.lights.new('a','AREA'); l.energy=e; l.size=.3; lo=bpy.data.objects.new('a',l); sc.collection.objects.link(lo); lo.location=c+Vector(loc); lo.rotation_euler=(-Vector(loc)).to_track_quat('-Z','Y').to_euler()
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); l1.hide_render=True; sc.camera=cam; cam.data.lens=85; cam.data.clip_start=.01; sc.render.resolution_x=900; sc.render.resolution_y=680; sc.view_settings.view_transform='Standard'
for i,d in enumerate(((1,0,.03),(-1,0,.03),(.8,.75,.5),(-.75,-.8,.45))):
    d=Vector(d).normalized(); cam.location=c+d*.66; cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=PIC+'_%d.png'%i; bpy.ops.render.render(write_still=True)
