# 몸에 덧대는 깨끗한 부품(모델 좌표 그대로, GuardGear.SkinStrap이 몸과 같은 뼈로 움직이게 한다)
#  heavy: 왼쪽 허리 주머니 둘(본디 녹은 듯한 주머니와 뿔을 대신한다. 옛 삼각형은 ShadowProtocolGuardHands가 지운다)
#  super: 반소매 접단 둘(찢긴 듯한 소매 끝을 덮는다)
# blender -b -P kit.py -- heavy|super 몸.fbx 나갈.fbx 사진앞이름
import bpy,bmesh,sys,math,os
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import flatnorm
KIND,BODY,OUT,PIC=sys.argv[sys.argv.index('--')+1:][:4]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=BODY); V=[];F=[]
for o in bpy.data.objects:
    if o.type=='MESH': k=len(V); V+=[o.matrix_world@v.co for v in o.data.vertices]; F+=[tuple(i+k for i in q.vertices) for q in o.data.polygons]
BV=BVHTree.FromPolygons(V,F); bpy.ops.wm.read_factory_settings(use_empty=True); sc=bpy.context.scene
mats={}
def mat(n):
    if n not in mats: mats[n]=bpy.data.materials.new(n)
    return mats[n]
def mk(name,V,F,m):
    me=bpy.data.meshes.new(name); me.from_pydata([tuple(v) for v in V],[],F); o=bpy.data.objects.new(name,me); sc.collection.objects.link(o); me.materials.append(mat(m))
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free(); return o
def apply(o,m):
    bpy.context.view_layer.objects.active=o
    for q in bpy.data.objects: q.select_set(q==o)
    bpy.ops.object.modifier_apply(modifier=m.name)
def bev(o,w,s,a=40): m=o.modifiers.new('v','BEVEL'); m.width=w; m.segments=s; m.limit_method='ANGLE'; m.angle_limit=math.radians(a); m.use_clamp_overlap=True; apply(o,m)
TAG={}   # 주머니 전용 그림(textures.py Pouch): 앞면은 몸통/덮개 칸, 나머지 면은 아래쪽 민천 칸
def pouchuv(me,uv,tg):
    kd,c,n,t,u0,u1,a,b=tg
    for p in me.polygons:
        nr=np.array(p.normal)
        for li in p.loop_indices:
            q=np.array(me.vertices[me.loops[li].vertex_index].co)-c; u,d,z=float(q@t),float(q@n),float(q[2])
            if nr@n>.6: uv.data[li].uv=((0 if kd=='body' else .5)+.004+.492*(u-u0)/(u1-u0),.504+.492*(z-a)/(b-a))
            elif abs(nr[2])>.7: uv.data[li].uv=(.02+(u-u0)/.19*.5,.02+(d+.09)/.19*.5)
            else: uv.data[li].uv=(.02+(d+.09)/.19*.5,.02+(z-a)/.19*.49)
def finish(parts,name):
    for o in parts:
        me=o.data; uv=me.uv_layers.new(name='UVMap')
        if o.name in TAG: pouchuv(me,uv,TAG[o.name]); continue
        for p in me.polygons:
            ax=max(range(3),key=lambda i:abs(p.normal[i]))
            for li in p.loop_indices: c=me.vertices[me.loops[li].vertex_index].co; uv.data[li].uv=[(c[1]*50,c[2]*50),(c[0]*50,c[2]*50),(c[0]*50,c[1]*50)][ax]
    for q in bpy.data.objects: q.select_set(q in parts)
    o=parts[0]; bpy.context.view_layer.objects.active=o; bpy.ops.object.join(); o.name=o.data.name=name; bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
    m=o.modifiers.new('w','WEIGHTED_NORMAL'); m.keep_sharp=True; apply(o,m); m=o.modifiers.new('t','TRIANGULATE'); apply(o,m); print('KIT',name,len(o.data.polygons)); return o
done=[]
def ring(cx,cy,z,bx):   # 봉 고리: 벨트에 건 띠 + 수지 고리(GuardGear의 봉 꽂는 자리와 같은 x · y)
    n,k=40,10; R,r=.0235,.0042; V=[(cx+(R+r*math.cos(b))*math.cos(a),cy+(R+r*math.cos(b))*math.sin(a),z+r*1.5*math.sin(b)) for a in np.linspace(0,2*math.pi,n,False) for b in np.linspace(0,2*math.pi,k,False)]
    P=[mk('Ring',V,[(i*k+j,((i+1)%n)*k+j,((i+1)%n)*k+(j+1)%k,i*k+(j+1)%k) for i in range(n) for j in range(k)],'Holster')]
    def bx_(x0,x1,y,z0,z1,m,w): o=mk('b',[(x,cy+s*y,q) for q in (z0,z1) for x,s in ((x0,-1),(x1,-1),(x1,1),(x0,1))],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,w,2); P.append(o)
    bx_(cx+R-.002,bx+.02,.0135,z-.0055,z+.0055,'Holster',.0015); bx_(bx-.0075,bx+.02,.0175,z-.034,z+.040,'Strap',.003)
    done.append(finish(P,'RingBaton'))
if KIND=='heavy':
    ring(-.236,.090,1.078,-.206)
    def pouch(name,c,n,hw,z0,z1,dep):
        n=np.array([*n,0.]); n/=np.linalg.norm(n); t=np.array([-n[1],n[0],0]); c=np.array([*c,0.]); P=[]
        def box(nm,u0,u1,d0,d1,a,b,m,w,s,bulge=0):   # u = 옆, d = 밖으로(0 = 앞면), z
            G=[(u,d,z) for z in (a,b) for u,d in ((u0,d0),(u1,d0),(u1,d1),(u0,d1))]; o=mk(nm,[c+t*u+n*d+np.array([0,0,z]) for u,d,z in G],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,w,s); P.append(o)
            if m=='PouchCloth': TAG[o.name]=('body' if nm=='Body' else 'flap',c,n,t,u0,u1,a,b)
            return o
        H=z1-z0
        box('Body',-hw,hw,-dep,0,z0,z1-.004,'PouchCloth',.011,4)
        box('Flap',-hw-.002,hw+.002,-dep-.001,.0052,z1-H*.40,z1+.001,'PouchCloth',.0065,3)                      # 덮개: 앞면 위 40%를 덮는다
        box('Hem',-hw+.004,hw-.004,.0035,.0058,z1-H*.40+.003,z1-H*.40+.009,'Nylon',.0009,2)               # 덮개 박음 단
        for s in (-1,1): box('Pipe',s*(hw-.0062)-.0016,s*(hw-.0062)+.0016,-.004,.0014,z0+.012,z1-H*.42,'Nylon',.0007,2)   # 옆 시접
        box('Web',-.0125,.0125,-.002,.0068,z0+H*.16,z1-.004,'Strap',.0012,2)                              # 세로 띠
        box('Buckle',-.0165,.0165,.004,.0115,z1-H*.60,z1-H*.40,'Holster',.0022,3)                          # 옆으로 누르는 버클
        for s in (-1,1): box('Prong',s*.0185-.0025,s*.0185+.0025,.005,.0105,z1-H*.555,z1-H*.455,'Holster',.0014,2)
        box('Slot',-.0095,.0095,.0108,.0122,z1-H*.505,z1-H*.49,'Holster',.0004,1)
        box('Low',-hw+.010,hw-.010,-.002,.0022,z0+H*.10,z0+H*.10+.018,'Strap',.0009,2)                     # 아래 몰리 띠
        done.append(finish(P,name))
    pouch('PouchFront',(.2165,-.0580),(.88,-.476),.0790,1.030,1.206,.072)
    pouch('PouchRear',(.2120,.1080),(.93,.36),.0660,1.078,1.222,.058)
    pouch('PouchRight',(-.2230,-.0420),(-.90,-.436),.0560,1.040,1.206,.060)   # 녹은 통 대신
    # 새 조끼 아랫몸통 · 벨트 · 무릎보호대(heavy_shell.py가 계산)
    W=np.load('heavy_kit.npz')
    def raw(nm):
        V=W[nm+'_V'].tolist(); F=[];M=[]
        for f,m in zip(W[nm+'_F'].tolist(),W[nm+'_M'].tolist()):
            g=[i for k,i in enumerate(f) if i>=0 and i not in f[:k]]
            if len(g)>2: F.append(g); M.append(m)
        me=bpy.data.meshes.new(nm); me.from_pydata(V,[],F); o=bpy.data.objects.new(nm,me); sc.collection.objects.link(o)
        for n_ in W['names']: me.materials.append(mat(str(n_)))
        me.polygons.foreach_set('material_index',M); bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free(); return o
    def slab(c,n,u0,u1,d0,d1,a,b,m,w,s=2):
        n=np.array([n[0],n[1],0.]); n/=np.linalg.norm(n); t=np.array([-n[1],n[0],0]); c=np.array([c[0],c[1],0.]); o=mk('b',[c+t*u+n*d+np.array([0,0,z]) for z in (a,b) for u,d in ((u0,d0),(u1,d0),(u1,d1),(u0,d1))],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,w,s)
        if m=='PouchCloth': TAG[o.name]=('body' if b-a>.08 else 'flap',c,n,t,u0,u1,a,b)
        return o
    P=[raw('VestHeavy')]
    for x,y,nx,ny in W['mags']:
        c,n,h=(x,y),(nx,ny),.0205
        P+=[slab(c,n,-h,h,-.034,0,1.196,1.322,'PouchCloth',.005,3),slab(c,n,-h-.0012,h+.0012,-.034,.0032,1.290,1.332,'PouchCloth',.0045,3),slab(c,n,-.0085,.0085,-.002,.0052,1.262,1.329,'Strap',.001),slab(c,n,-.0065,.0065,.003,.0078,1.268,1.281,'Holster',.0014),slab(c,n,-h+.004,h-.004,-.002,.0016,1.206,1.2125,'Strap',.0007,1)]
    done.append(finish(P,'VestHeavy'))
    def plate(q,w,h,d0,d1,du,m,b):   # 표면에 붙는 네모판: 자리 · 방향은 heavy_shell.py
        p,nr,up=np.array(q[:3]),np.array(q[3:6]),np.array(q[6:9]); up=up-nr*(up@nr); up/=np.linalg.norm(up); sd=np.cross(up,nr); o=mk('b',[p+sd*x+up*(z+du)+nr*d for z in (-h,h) for x,d in ((-w,d1),(w,d1),(w,d0),(-w,d0))],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,b,2); return o
    YB=W['yokeB']; Y=[raw('YokeHeavy')]
    for q in YB[:2]: Y+=[plate(q,.0150,.052,.008,.0165,.004,'Strap',.0012),plate(q,.0200,.0150,.010,.0215,0,'Holster',.0025),plate(q,.0105,.0050,.016,.0235,0,'Polymer',.0012)]
    Y+=[plate(YB[2],.062,.0125,.002,.0092,.018,'Strap',.0010),plate(YB[2],.062,.0125,.002,.0092,-.012,'Strap',.0010),plate(YB[3],.062,.0125,.002,.0092,-.002,'Strap',.0010)]
    for x in (-.041,-.0205,0,.0205,.041):
        for q,du in ((YB[2],.018),(YB[2],-.012),(YB[3],-.002)): q2=q.copy(); up=q[6:9]; q2[:3]=q[:3]+np.cross(up,q[3:6])*x; Y.append(plate(q2,.0009,.0118,.008,.0100,du,'Nylon',.0003))
    done.append(finish(Y,'YokeHeavy'))
    bx,by,bz=W['buckleH']; done.append(finish([raw('BeltHeavy')]+[slab((bx,by),(0,-1),-.027,.027,-.01,.0055,bz-.020,bz+.020,'Holster',.0035,3),slab((bx,by),(0,-1),-.015,.015,-.005,.0080,bz-.011,bz+.011,'Polymer',.002)],'BeltHeavy'))
    for nm in ('KneeL','KneeR'): done.append(finish([raw(nm)]+[slab((x,y),(nx,ny),-.013,.013,-.006,.0030,z-.0165,z+.0165,'Holster',.002) for x,y,nx,ny,z in W[nm+'_bk']],nm))
else:
    ring(-.226,.085,.998,-.172)
    def cuff(side):
        n=64; yz=lambda x:None
        def ring(x):
            c=Vector((side*x,.0625,1.401)); R=[]
            for a in np.linspace(0,2*math.pi,n,False):
                d=Vector((0,math.cos(a),math.sin(a))); r=0; s=0
                while s<.13:
                    h=BV.ray_cast(c+d*s,d,.13-s)
                    if h[0] is None: break
                    s+=h[3]+1e-4; r=s
                R.append(r)
            R=np.array(R); m=np.array([np.median(R.take(range(k-5,k+6),mode='wrap')) for k in range(n)]); R=np.maximum(np.minimum(R,m+.004),m)
            for _ in range(8): R=(np.roll(R,1)+2*R+np.roll(R,-1))/4
            return c,R
        rs={x:ring(x) for x in (.351,.365)}; a0,a1=rs[.351][1],rs[.365][1]; S=[]
        # 밖으로 접은 단: (x, 밖으로 m) 윤곽선을 돌린다. 바깥 → 끝 → 안쪽
        prof=[(.4135,.0004),(.4145,.0035),(.4165,.0050),(.4185,.0044),(.4200,.0052),(.4400,.0056),(.4545,.0054),(.4570,.0044),(.4580,.0026),(.4588,.0046),(.4650,.0050),(.4680,.0036),(.4690,.0010),(.4680,-.0020),(.4600,-.0035),(.4400,-.0045),(.4370,-.0150),(.4350,-.0300),(.4340,-.0480)]   # 마지막 셋: 소매 안쪽에서 팔까지 막는 안감(밑에서 보면 검은 구멍이 보였다)
        for x,o in [(x-.065,o) for x,o in prof]:   # 소매를 위팔 중간까지 줄인다(wear.py의 팔꿈치와 짝)
            k=min(1,max(0,(x-.351)/.014)); r=a0*(1-k)+a1*k+o; S.append([(side*x,.0625+math.cos(t)*q,1.401+math.sin(t)*q) for t,q in zip(np.linspace(0,2*math.pi,n,False),r)])
        m=len(S); o=mk('Cuff',[p for s in S for p in s],[(i*n+j,i*n+(j+1)%n,(i+1)*n+(j+1)%n,(i+1)*n+j) for i in range(m-1) for j in range(n)],'CuffNavy')
        bm=bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table(); f=bm.faces[5*n+3]; ce=f.calc_center_median(); flip=f.normal.dot(ce-Vector((ce.x,.0625,1.401)))<0
        if flip: bmesh.ops.reverse_faces(bm,faces=bm.faces)
        bm.to_mesh(o.data); bm.free(); done.append(finish([o],'Cuff'+('L' if side>0 else 'R')))
    cuff(1); cuff(-1)
    # 새 조끼 · 벨트(wear.py가 계산) + 무전기 · 주머니 · 버클(옛 것은 녹은 덩어리). 상자 치수는 wear.py의 BX와 같다
    W=np.load('super_wear.npz')
    for name in ('Vest','Belt'):
        v,nn,f,mi=(W[name+k] for k in ('_V','_N','_F','_M')); me=bpy.data.meshes.new(name); me.from_pydata(v.tolist(),[],f.tolist()); o=bpy.data.objects.new(name,me); sc.collection.objects.link(o)
        for m in W[name+'_names']: me.materials.append(mat(str(m)))
        me.polygons.foreach_set('material_index',mi.astype('int32')); me.polygons.foreach_set('use_smooth',[True]*len(f)); uv=me.uv_layers.new(name='UVMap'); L=np.empty(len(me.loops),int); me.loops.foreach_get('vertex_index',L); q=v[L].reshape(-1,3,3); an=np.arctan2(q[:,:,0],-(q[:,:,1]-.02)); an=np.where(an-an[:,:1]>np.pi,an-2*np.pi,np.where(an-an[:,:1]<-np.pi,an+2*np.pi,an)); uv.data.foreach_set('uv',np.stack([an*.165*50,q[:,:,2]*50],2).reshape(-1)); me.normals_split_custom_set_from_vertices(nn.tolist()); done.append(o); print('KIT',name,len(f))
    def gearbox(c,n,hw,z0,z1,dep,kind):
        n=np.array([*n,0.]); n/=np.linalg.norm(n); t=np.array([-n[1],n[0],0]); c=np.array([*c,0.]); P=[]
        def box(u0,u1,d0,d1,a,b,m,w,s): o=mk('b',[c+t*u+n*d+np.array([0,0,z]) for z in (a,b) for u,d in ((u0,d0),(u1,d0),(u1,d1),(u0,d1))],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,w,s); P.append(o)
        def cyl(u,d,a,b,r0,r1,m,k=14): V=[c+t*(u+r*math.cos(q))+n*(d+r*math.sin(q))+np.array([0,0,z]) for z,r in ((a,r0),(b,r1),(b+r1*.6,r1*.55)) for q in np.linspace(0,2*math.pi,k,False)]; P.append(mk('c',V,[(i*k+j,i*k+(j+1)%k,(i+1)*k+(j+1)%k,(i+1)*k+j) for i in range(2) for j in range(k)]+[tuple(range(k))[::-1],tuple(range(2*k,3*k))],m))
        H=z1-z0
        if kind=='radio':
            box(-hw,hw,-dep,0,z0,z1,'Holster',.006,3); box(-hw+.005,hw-.005,-.003,.0022,z0+H*.60,z1-.010,'Polymer',.0016,2); box(-hw+.010,hw-.010,-.003,.0032,z0+H*.72,z1-.018,'PolymerIn',.0008,1)   # 몸통 · 앞판 · 화면
            for i in range(6): box(-hw+.009,hw-.009,-.003,.0016,z0+H*.16+i*.0085,z0+H*.16+i*.0085+.0042,'Polymer',.0007,1)   # 소리 구멍 살
            for i in (-1,0,1): box(i*.0150-.0048,i*.0150+.0048,-.002,.0036,z0+H*.505,z0+H*.560,'Nylon',.0012,2)   # 앞 단추 셋
            box(-hw-.0028,-hw+.002,-dep*.72,-dep*.30,z0+H*.52,z0+H*.80,'Polymer',.0012,2)   # 누름 단추
            cyl(hw-.012,-dep*.45,z1-.003,z1+.020,.0078,.0070,'Polymer'); cyl(hw-.012,-dep*.45,z1+.018,z1+.098,.0056,.0040,'Holster'); cyl(-hw+.013,-dep*.45,z1-.003,z1+.013,.0070,.0064,'Polymer')   # 안테나 · 음량 손잡이
            box(-hw-.0016,hw+.0016,-dep-.002,.0012,z0+H*.03,z0+H*.13,'Strap',.0012,2)
        else:
            box(-hw,hw,-dep,0,z0,z1-.004,'Nylon',.010,4); box(-hw-.0018,hw+.0018,-dep-.001,.0042,z1-H*.34,z1+.001,'Nylon',.0062,3); box(-hw+.004,hw-.004,.0030,.0054,z1-H*.34+.003,z1-H*.34+.0085,'Nylon',.0008,2)
            for s in (-1,1): box(s*(hw-.0058)-.0015,s*(hw-.0058)+.0015,-.004,.0014,z0+.012,z1-H*.36,'Nylon',.0007,2)
            box(-.0110,.0110,-.002,.0062,z0+H*.30,z1-.004,'Strap',.0012,2); box(-.0090,.0090,.004,.0086,z1-H*.46,z1-H*.37,'Holster',.0018,2)
        done.append(finish(P,'PouchRadio' if kind=='radio' else 'PouchSuper'))
    for (cx,cy,nx,ny,hw,z0,z1,dep),kind in zip(W['boxes'],('radio','bag')): gearbox((cx,cy),(nx,ny),hw,z0,z1,dep,kind)
    bx,by,bz=W['buckle']; P=[]
    def bb(x0,x1,y0,y1,a,b,m,w): o=mk('b',[(x,y,z) for z in (a,b) for x,y in ((x0,y0),(x1,y0),(x1,y1),(x0,y1))],[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],m); bev(o,w,2); P.append(o)
    bb(-.030,.030,by-.0055,by+.02,bz-.0215,bz+.0215,'Holster',.0035); bb(-.0165,.0165,by-.0080,by+.01,bz-.0125,bz+.0125,'Polymer',.002); [bb(s*.0385-.004,s*.0385+.004,by-.0030,by+.03,bz-.0245,bz+.0245,'Strap',.0014) for s in (-1,1)]; done.append(finish(P,'RingBuckle'))
for q in bpy.data.objects: q.select_set(q in done)
bpy.ops.export_scene.fbx(filepath=OUT,use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',use_tspace=True)
# 확인 사진: 몸(회색)과 함께. 환경 변수 MOVE=옮김표면 옮긴 몸으로 그린다
if os.environ.get('MOVE'):
    from mathutils.kdtree import KDTree
    MV=np.loadtxt(os.environ['MOVE']); kt=KDTree(len(MV)); [kt.insert(Vector(r[:3]),i) for i,r in enumerate(MV)]; kt.balance()
    for i,v in enumerate(V):
        _,j,d=kt.find(v)
        if d<5e-4: V[i]=Vector(MV[j][3:6])
b=mk('B',V,F,'body'); b.data.materials[0].diffuse_color=(.35,.35,.35,1)
for n,c in (('Nylon',(.10,.10,.11,1)),('Strap',(.2,.2,.2,1)),('Holster',(.04,.04,.04,1)),('CuffNavy',(.05,.08,.2,1))): mat(n).diffuse_color=c
s=sc; s.render.engine='BLENDER_WORKBENCH'; s.display.shading.color_type='MATERIAL'; s.display.shading.show_cavity=True; s.render.resolution_x=s.render.resolution_y=700
cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); s.collection.objects.link(cam); s.camera=cam; cam.data.type='ORTHO'; cam.data.clip_start=.001
vs=[((.18,0,1.1),(.9,-.5,.15)),((.18,0,1.1),(.2,-1,.2)),((.18,0,1.1),(.8,.7,.6))] +[((0,0,1.22),(.35,-1,.1)),((0,0,1.22),(-.8,-.8,.1)),((0,0,1.22),(.3,1,.1)),((.05,0,.6),(.5,-1,.1)),((.05,0,.6),(.2,1,.1))] if KIND=='heavy' else [((.44,.06,1.4),(.3,-1,.2)),((.44,.06,1.4),(1,-.5,.1)),((-.44,.06,1.4),(-.6,.8,.4))]
for i,(c,d) in enumerate(vs): d=Vector(d).normalized(); cam.location=Vector(c)+d*1.5; cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); cam.data.ortho_scale=(.62 if i>2 else .42) if KIND=='heavy' else .3; s.render.filepath=PIC+'_%d.png'%i; bpy.ops.render.render(write_still=True)
