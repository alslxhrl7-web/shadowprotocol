# 경비 권총집(성형 수지, 새 총 치수에 맞춤). 좌표 m: x = 벨트 쪽 0 → 바깥 -, y = 앞 -, z = 위 +. 총은 총구 아래 · 슬라이드 앞으로 꽂힌다(GUNPOS)
# 왼쪽 허리용: 위 좌표(오른쪽 허리 기준)로 짠 뒤 mk에서 x를 뒤집는다. 총도 x만 뒤집힌 자리에 꽂힌다
# blender -b -P holster.py -- 나갈.fbx 총.fbx 사진앞이름
import bpy,bmesh,sys,math
import numpy as np
from mathutils import Vector,Matrix
import os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import flatnorm
OUT,GUN,PIC=sys.argv[sys.argv.index('--')+1:][:3]; GUNPOS=(-.041,-.027,.001)   # GuardPistol.cs HolsterGunPos = (x, z, -y)
bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene
mats={n:bpy.data.materials.new(n) for n in ('Polymer','SteelSlide','Holster')}; parts=[]
def mk(name,V,F,mat='Holster'):
    me=bpy.data.meshes.new(name); me.from_pydata([(-v[0],v[1],v[2]) for v in V],[],F); o=bpy.data.objects.new(name,me); sc.collection.objects.link(o); me.materials.append(mats[mat])
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free(); return o
def ext(name,P,x0,x1,mat='Holster'):
    n=len(P); return mk(name,[(x0,a,b) for a,b in P]+[(x1,a,b) for a,b in P],[tuple(range(n)),tuple(range(2*n-1,n-1,-1))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)],mat)
def rnd(P,r,n=5):   # 모서리 둥글리기: (y,z,반지름 배율)
    R=[]
    for i,p in enumerate(P):
        a,b,c=[np.array(q[:2],float) for q in (P[i-1],p,P[(i+1)%len(P)])]; k=min(r*p[2],.45*np.linalg.norm(a-b),.45*np.linalg.norm(c-b)); u=b+(a-b)/np.linalg.norm(a-b)*k; v=b+(c-b)/np.linalg.norm(c-b)*k
        R+=[(1-t)**2*u+2*t*(1-t)*b+t*t*v for t in np.linspace(0,1,n)] if k>1e-5 else [b]
    return [tuple(q) for q in R]
def apply(o,m):
    bpy.context.view_layer.objects.active=o; bpy.ops.object.modifier_apply(modifier=m.name)
def cut(o,c):
    m=o.modifiers.new('b','BOOLEAN'); m.operation='DIFFERENCE'; m.solver='EXACT'; m.object=c; apply(o,m); bpy.data.objects.remove(c)
def bev(o,w,seg,ang=40):
    m=o.modifiers.new('v','BEVEL'); m.width=w; m.segments=seg; m.limit_method='ANGLE'; m.angle_limit=math.radians(ang); apply(o,m)
def add(o): parts.append(o); return o
X=GUNPOS[0]
out=[(-.0635,.012,.6),(-.0635,-.156,1),(.004,-.156,1),(.005,-.088,1.2),(.040,-.072,1.2),(.041,-.014,1),(.018,-.008,1.2),(-.018,.014,1)]
shell=ext('Shell',rnd(out,.012),X-.0205,X+.0205); bev(shell,.0045,3,60)
inn=[(-.0608,.09,0),(-.0608,-.153,.5),(.0015,-.153,.5),(.0025,-.086,1),(.0372,-.070,1),(.0382,.09,0)]
cut(shell,ext('c',rnd(inn,.010),X-.0178,X+.0178)); bev(shell,.0006,1,50); add(shell)
# 눌러 붙인 뒤쪽 테두리 · 못
for y,z in ((.0125,-.088),(.033,-.0835)):pass
for y,z in ((-.0555,-.147),(-.0555,-.088),(-.0555,-.026),(-.004,-.147),(-.004,-.104),(.0335,-.062),(.0335,-.022)):   # 십자 홈 나사
    a=np.linspace(0,2*math.pi,20,False); r=add(ext('Rivet',[(y+.0041*math.cos(t),z+.0041*math.sin(t)) for t in a],X-.0224,X-.019,'SteelSlide')); bev(r,.0007,2)
    for hy,hz in ((.0026,.0006),(.0006,.0026)): cut(r,ext('c',[(y-hy,z-hz),(y+hy,z-hz),(y+hy,z+hz),(y-hy,z+hz)],X-.03,X-.0214))
# 방아쇠울 돋을새김(바깥 면)
g=add(ext('Press',rnd([(-.004,-.020,1),(-.004,-.066,1),(.030,-.062,1),(.031,-.022,1)],.010),X-.0219,X-.020)); bev(g,.0012,2)
# 슬라이드를 따라 눌러 낸 세로 골 두 줄 · 총을 무는 잠금 단추
for y in (-.0425,-.0235): q=add(ext('Rib',rnd([(y-.0035,-.138,1),(y+.0035,-.138,1),(y+.0035,-.040,1),(y-.0035,-.040,1)],.0034),X-.0217,X-.020)); bev(q,.0010,2)
q=add(ext('Lock',rnd([(.004,-.010,1),(.004,-.030,1),(.024,-.030,1),(.024,-.018,1)],.004),X-.0243,X-.020,'Polymer')); bev(q,.0012,2)
for k in range(4): q=add(ext('LockRib',[(.008+k*.0038,-.028),(.0095+k*.0038,-.028),(.0095+k*.0038,-.0205),(.008+k*.0038,-.0205)],X-.0249,X-.0238,'Polymer')); bev(q,.0003,1)
# 벨트 고리: 받침 기둥 + 판 + 벨트를 감는 판
for (y0,y1,z0,z1,x0,x1,w) in ((-.022,.022,-.075,-.030,-.0215,-.011,.001),(-.030,.030,-.095,.030,-.0125,-.0065,.0022),(-.048,.048,.004,.022,-.0110,-.0040,.0022),(-.048,-.034,-.010,.034,-.0125,.0035,.002),(.034,.048,-.010,.034,-.0125,.0035,.002),(-.026,.026,.020,.034,-.0125,.0015,.002),(-.026,.026,-.045,.034,-.0035,.0015,.0018)):
    b=add(ext('Belt',rnd([(y0,z0,1),(y1,z0,1),(y1,z1,1),(y0,z1,1)],.006),x0,x1)); bev(b,w,2)
for o in parts:
    me=o.data; uv=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        ax=max(range(3),key=lambda i:abs(p.normal[i]))
        for li in p.loop_indices: c=me.vertices[me.loops[li].vertex_index].co; uv.data[li].uv=[(c[1]*50,c[2]*50),(c[0]*50,c[2]*50),(c[0]*50,c[1]*50)][ax]
for q in bpy.data.objects: q.select_set(q in parts)
bpy.context.view_layer.objects.active=shell; bpy.ops.object.join(); shell.name='SP_PistolHolster'
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38)); m=shell.modifiers.new('w','WEIGHTED_NORMAL'); m.keep_sharp=True; apply(shell,m); m=shell.modifiers.new('t','TRIANGULATE'); apply(shell,m); flatnorm.fix(shell)
print('HOL 삼각형',len(shell.data.polygons),[tuple(round(v,3) for v in c) for c in (shell.bound_box[0],shell.bound_box[6])])
bpy.ops.export_scene.fbx(filepath=OUT,use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',use_tspace=True)
shell.color=(.5,.5,.5,1)
bpy.ops.import_scene.fbx(filepath=GUN); G=Matrix(((1,0,0),(0,0,-1),(0,1,0))).to_4x4(); G.translation=Vector((-GUNPOS[0],*GUNPOS[1:]))
gun=None
for q in list(bpy.data.objects):
    if q.name.startswith('SP_GuardPistol'):
        if q.name.endswith('LOD1'): q.hide_render=True; continue
        q.matrix_world=G@q.matrix_world; q.color=(.25,.45,.8,1); gun=q
s=sc;s.render.engine='BLENDER_WORKBENCH';s.display.shading.color_type='OBJECT';s.display.shading.show_cavity=True;s.render.resolution_x=s.render.resolution_y=560
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c'));s.collection.objects.link(cam);s.camera=cam;cam.data.clip_start=.001;c=Vector((.035,.02,-.045))
for i,(d,h) in enumerate((((-1,.1,.2),0),((1,0,.1),0),((.5,-.9,.5),0),((.8,.5,.9),0),((.8,-.5,.9),1),((.5,.9,.4),1))):
    gun.hide_render=bool(h); d=Vector(d).normalized();cam.location=c+d*.62;cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler();s.render.filepath=PIC+'_%d.png'%i;bpy.ops.render.render(write_still=True)
