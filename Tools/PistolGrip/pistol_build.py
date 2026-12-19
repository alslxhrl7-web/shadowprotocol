# 경비 권총(콤팩트 9mm, 표기 없음) 만들기. 좌표 = mm, z: 슬라이드 뒤끝 0 → 총구 174, y: 슬라이드 밑 0, x: 오른쪽 +
# blender -b -P pistol_build.py -- 나갈.fbx 거리격자.npz 사진앞이름
import bpy,bmesh,sys,math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
OUT,SDF,PIC=sys.argv[sys.argv.index('--')+1:][:3]
SC=1.18          # 경비 손(장갑 폭 약 11cm)이 사람보다 커서 총도 그만큼 키운다: 실물 치수 × 1.18. grip.py · GuardPistol.cs의 수치와 같이 바꿀 것
OZ,OY=-50.,2.   # 총 로컬 원점(게임): 슬라이드 뒤끝이 z -5cm
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
def B(x,y,z): return Vector((-x,-(z+OZ),y+OY))*SC/1000   # Unity (x,y,z) → Blender
mats={}
for n,c,m,r in (('SteelSlide',(.045,.046,.05),1,.42),('Polymer',(.028,.028,.029),0,.62),('PolymerGrip',(.024,.024,.025),0,.8),('SteelBarrel',(.13,.13,.135),1,.36),('SightWhite',(.75,.75,.72),0,.5)):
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
w=12.75; pf=[(-w,.4),(w,.4),(w,17.8),(w-3.1,21.2),(-w+3.1,21.2),(-w,17.8)]
V=[(x,y,z) for z in (0,174) for x,y in pf]
sl=mk('Slide',V,[(5,4,3,2,1,0),(6,7,8,9,10,11)]+[(i,(i+1)%6,6+(i+1)%6,6+i) for i in range(6)],'SteelSlide'); keep(sl)
cut(sl,box('c',2.2,20,9.6,30,76,104,'Polymer'))                       # 탄피 나오는 창(오른쪽 · 위)
cut(sl,box('c',-5,3,17,30,76,104,'Polymer'))
for i in range(6):                                                    # 뒤쪽 미끄럼 홈
    for s in (-1,1):
        z=9+i*4.6; cut(sl,box('c',min(s*(w-.75),s*20),max(s*(w-.75),s*20),2.4,18.8,z,z+2.1,'SteelSlide'))
cut(sl,cylz('c',0,9.8,7.2,170,180,'Polymer'))
bev(sl,.7,2,30); add(sl)
add(box('Chamber',-4.8,11.9,3,20.5,76.3,103.6,'SteelBarrel')); bev(parts[-1],.8)
ex=add(box('Extractor',12.3,13.2,12,15.6,59,75.6,'SteelSlide')); bev(ex,.35,1,30)
ba=cylz('Barrel',0,9.8,6.7,120,176,'SteelBarrel'); cut(ba,cylz('c',0,9.8,4.5,160,190,'Polymer')); bev(ba,.5); add(ba)
add(cylz('BoreDark',0,9.8,4.6,160.5,161.5,'Polymer'))
bp=add(box('BackPlate',-8.6,8.6,1.6,18.6,-.5,1,'Polymer')); bev(bp,.8)
# ── 가늠자 · 가늠쇠(뒤 흰 테, 앞 흰 점)
rs=box('SightRear',-7.6,7.6,20.8,25.2,5,12,'Polymer'); cut(rs,box('c',-1.75,1.75,22,30,0,20,'Polymer')); bev(rs,.35,1); add(rs)
for s in (-1,1): add(box('W',min(s*1.95,s*2.65),max(s*1.95,s*2.65),21.7,24.9,4.93,5.2,'SightWhite'))
add(box('W',-2.65,2.65,21,21.7,4.93,5.2,'SightWhite'))
fs=add(box('SightFront',-1.9,1.9,20.8,24.8,163,169,'Polymer')); bev(fs,.35,1); add(cylz('W',0,23.2,1.05,162.9,163.3,'SightWhite',16))
# ── 몸통 위쪽(더스트 커버 포함)
fu=ext('FrameUpper',[(-1.5,.3)]+smooth([(-3.2,-2.6),(-3,-6),(-.4,-8),(6,-9),(30,-11),(58,-20.5),(80,-19.5),(100,-18),(112,-17.6),(124,-17.4),(140,-17.2),(166,-16.8),(172,-14.4),(173.2,-10)],4,False)+[(173.2,.3)],-12.8,12.8,'Polymer'); keep(fu)   # 슬라이드(12.75)와 거의 같은 폭: 넓으면 생기는 턱이 빛을 받아 흰 점선으로 보인다
for s in (-1,1): cut(fu,box('c',min(s*12.2,s*20),max(s*12.2,s*20),-10.6,-7.6,130,190,'Polymer'))
cut(fu,box('c',-20,20,-30,-14.6,148,153.5,'Polymer'))
bev(fu,2.2,4,50); add(fu)
add(box('Rail',-11.4,11.4,-3,3,2,171,'Polymer'))   # 슬라이드와 몸통 사이 틈으로 뒤쪽 빛이 새지 않게
add(cylz('GuideRod',0,-5.6,3.3,160,174.2,'SteelSlide',20))
# ── 손잡이: 앞 · 뒤 곡선 사이를 둥근 네모 단면으로 잇는다
F=[(61,-12),(61,-22),(60,-33),(57.5,-43),(53,-53),(47.8,-63),(43.2,-73.5),(38,-87),(33.6,-99),(30.8,-109.2)]   # 손잡이 길이는 긴 손잡이형(약지 · 새끼 자리)
K=[(-2.6,-4.5),(-.5,-11),(5.2,-17.5),(8.2,-25),(5.4,-34),(-2.6,-44.5),(-11.5,-56.5),(-20.4,-71),(-26.4,-84),(-29.4,-95.2)]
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
go=smooth([(112,-19),(112.6,-32),(114.4,-45),(114.2,-49.6),(110.5,-51.4),(96,-51.8),(80,-51.4),(66,-49.4),(57,-46),(52,-40),(52,-22),(80,-17)],4)
gd=ext('Guard',go,-6.8,6.8,'Polymer'); cut(gd,ext('c',smooth([(104.6,-19),(106.2,-33),(104,-40),(98,-42.4),(84,-42.6),(71,-42),(64,-38.6),(61,-32),(61.6,-25),(67,-20.5),(84,-16)],4),-20,20,'Polymer')); keep(gd); bev(gd,1.7,3,50); add(gd)
tr=ext('Trigger',smooth([(68,-16),(67,-24),(69.5,-31),(75,-37),(81.5,-40.6),(84.6,-40.2),(81.4,-35.5),(78.4,-29.5),(78,-23),(80,-16)],4),-3.5,3.5,'Polymer'); keep(tr); bev(tr,.8,2,50); add(tr)
add(ext('TriggerBlade',smooth([(74,-20),(74,-28),(78,-34),(82.2,-38),(82.8,-36.6),(79.8,-31),(79.1,-26),(79.4,-21)],3),-1.2,1.2,'Polymer'))
# ── 조작부
ss=add(ext('SlideStop',[(43,-.6),(54,-.6),(60,-2.4),(60,-4.2),(47,-4.6),(43,-3.4)],-14.2,-12.2,'SteelSlide')); bev(ss,.35,1,30)
for s in (-1,1):
    t=add(box('Takedown',min(s*12.4,s*13.7),max(s*12.4,s*13.7),-8.6,-2.8,88,92.6,'SteelSlide')); bev(t,.4,1,30)
    for y,z,r in ((-8.4,78,1.9),(-13.2,71.5,1.5),(-10.4,14,1.5)): add(cylx('Pin',y,z,r,min(s*12.4,s*13.1),max(s*12.4,s*13.1),'SteelSlide'))
mr=add(box('MagRelease',-14.5,-9,-33.5,-27,43.5,50,'Polymer')); bev(mr,.7,2)
# ── 탄창 바닥판: 손잡이 밑면을 따라 기울어짐
f,k=np.array(F[-1],float),np.array(K[-1],float); d=(f-k)/np.linalg.norm(f-k); nn=np.array([d[1],-d[0]]); nn=nn if nn[1]<0 else -nn
a,b=k+d*3-nn*1,f+d*2.6-nn*1
mg=add(ext('MagBase',[a,b,b+nn*6.6-d*.6,a+nn*8.6+d*1.2],-14.6,14.6,'Polymer')); keep(mg); bev(mg,1.6,3,40)
# 합치기 · UV(상자 투영, 2cm = 1)
for o in parts:
    me=o.data; uv=me.uv_layers.new(name='UVMap'); 
    for p in me.polygons:
        nrm=p.normal; ax=max(range(3),key=lambda i:abs(nrm[i]))
        for li in p.loop_indices:
            c=me.vertices[me.loops[li].vertex_index].co; uv.data[li].uv=[(c[1]*50,c[2]*50),(c[0]*50,c[2]*50),(c[0]*50,c[1]*50)][ax]
for q in bpy.data.objects: q.select_set(q in parts)
bpy.context.view_layer.objects.active=sl; bpy.ops.object.join(); sl.name='SP_GuardPistol'; sl.data.name='SP_GuardPistol'
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38))
m=sl.modifiers.new('w','WEIGHTED_NORMAL'); m.keep_sharp=True; apply(sl,m)
m=sl.modifiers.new('t','TRIANGULATE'); apply(sl,m)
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
