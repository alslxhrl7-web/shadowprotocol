# 밤 목표 소품(2026-12-20): blender -b -P build.py. 앞 = -Y, 위 = +Z, 단위 m
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix
H=os.path.dirname(os.path.abspath(__file__)); T=H+'/tex/'; OUT=os.path.abspath(H+'/../../Assets/ShadowProtocol/Models/NightProps'); os.makedirs(OUT,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
M={}
def mat(n,col,metal=0,rough=.6,tex=None,emit=0):
    m=bpy.data.materials.new(n); m.use_nodes=True; b=m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value=(*col,1); b.inputs['Metallic'].default_value=metal; b.inputs['Roughness'].default_value=rough
    if tex: t=m.node_tree.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(T+tex); m.node_tree.links.new(t.outputs[0],b.inputs['Base Color'])
    if emit: b.inputs['Emission Color'].default_value=(*col,1); b.inputs['Emission Strength'].default_value=emit
    M[n]=m
mat('Steel',(.2,.22,.21),.0,.55,'NP_Steel_color.png'); mat('Inner',(.10,.105,.10),0,.7); mat('Sheet',(1,1,1),0,.8,'NP_Sheet.png'); mat('PlateLog',(1,1,1),0,.5,'NP_PlateLog.png'); mat('PlateKey',(1,1,1),0,.5,'NP_PlateKey.png')
mat('TagOffice',(1,1,1),0,.5,'NP_TagOffice.png'); mat('TagOfficeWide',(1,1,1),0,.5,'TagOfficeWide.png'); mat('TagOther',(1,1,1),0,.5,'NP_TagOther.png'); mat('Clip',(.6,.6,.58),1,.3); mat('Brass',(.62,.45,.18),1,.32); mat('Board',(.20,.12,.065),0,.7); mat('Red',(.55,.03,.02),0,.4); mat('Black',(.02,.02,.022),0,.45)
mat('Clay',(.17,.125,.085),0,.9); mat('Tin',(.5,.5,.48),1,.35); mat('Lamp',(1,.86,.62),0,.5,None,6); mat('Glass',(.02,.03,.05),0,.05)
nt=M['Clay'].node_tree; b_=nt.nodes['Principled BSDF']; bump=nt.nodes.new('ShaderNodeBump'); nz=nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value=260; nz.inputs['Detail'].default_value=6; bump.inputs['Strength'].default_value=.5; bump.inputs['Distance'].default_value=.0012
tc=nt.nodes.new('ShaderNodeTexCoord'); nt.links.new(tc.outputs['Object'],nz.inputs['Vector']); nt.links.new(nz.outputs[0],bump.inputs['Height']); nt.links.new(bump.outputs[0],b_.inputs['Normal'])
col=[]
def fin(o,m,bev=0,seg=2):
    o.data.materials.clear(); o.data.materials.append(M[m])
    if bev: b=o.modifiers.new('b','BEVEL'); b.width=bev; b.segments=seg; b.limit_method='ANGLE'; b.harden_normals=True
    for p in o.data.polygons: p.use_smooth=True
    if not bev: o.data.set_sharp_from_angle(angle=math.radians(40))
    col.append(o); return o
def box(c,s,m,bev=.0015,rot=None,seg=2):
    bpy.ops.mesh.primitive_cube_add(size=1,location=c); o=bpy.context.object; o.scale=s; bpy.ops.object.transform_apply(location=False,scale=True)
    if rot: o.rotation_euler=rot
    boxuv(o); return fin(o,m,bev,seg)
def boxuv(o,k=2.2):
    uv=(o.data.uv_layers.active or o.data.uv_layers.new()).data
    for p in o.data.polygons:
        a=max(range(3),key=lambda i:abs(p.normal[i])); u,v=[(1,2),(0,2),(0,1)][a]
        for l in p.loop_indices: co=o.data.vertices[o.data.loops[l].vertex_index].co; uv[l].uv=(co[u]*k+.13,co[v]*k+.31)
def cyl(a,b,r,m,n=20,bev=0):
    a,b=Vector(a),Vector(b); bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=r,depth=(b-a).length,location=(a+b)/2); o=bpy.context.object; o.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler(); return fin(o,m,bev)
def quad(c,w,h,m,rot=(0,0,0)):   # 앞(-Y)을 보는 그림판
    me=bpy.data.meshes.new('q'); me.from_pydata([(-w/2,0,-h/2),(w/2,0,-h/2),(w/2,0,h/2),(-w/2,0,h/2)],[],[(0,1,2,3)]); uv=me.uv_layers.new().data
    for i,t in enumerate([(0,0),(1,0),(1,1),(0,1)]): uv[i].uv=t
    o=bpy.data.objects.new('q',me); bpy.context.collection.objects.link(o); o.location=c; o.rotation_euler=rot; return fin(o,m)
def sheet(c,w,h,m,nx=14,nz=18):   # 종이: 집게에 물린 위쪽은 붙고 아래 모서리가 들린다
    me=bpy.data.meshes.new('s'); V=[];F=[];U=[]
    for j in range(nz+1):
        for i in range(nx+1):
            u,v=i/nx,j/nz; lift=.0012+.010*(1-v)**3*(.25+.75*u**2)+.0016*math.sin(u*5.1+1)*(1-v); V.append(((u-.5)*w,-lift,(v-.5)*h)); U.append((u,v))
    for j in range(nz):
        for i in range(nx): a=j*(nx+1)+i; F.append((a,a+1,a+nx+2,a+nx+1))
    me.from_pydata(V,[],F); uv=me.uv_layers.new().data
    for l in me.loops: uv[l.index].uv=U[l.vertex_index]
    o=bpy.data.objects.new('s',me); bpy.context.collection.objects.link(o); o.location=c; return fin(o,m)
def tor(c,R,r,m,rot=(0,0,0)): bpy.ops.mesh.primitive_torus_add(location=c,rotation=rot,major_radius=R,minor_radius=r,major_segments=28,minor_segments=8); return fin(bpy.context.object,m)
def cabinet(W,Ht,D,th,ang):
    box((0,-th/2,0),(W,th,Ht),'Steel'); y=-D/2
    for s in(-1,1): box((s*(W/2-th/2),y,0),(th,D,Ht),'Steel')
    box((0,y,Ht/2-th/2),(W,D,th),'Steel'); box((0,y,-Ht/2+th/2),(W,D,th),'Steel')
    box((0,-th-.001,0),(W-2*th,.002,Ht-2*th),'Inner',0)
    # 열린 문: 왼쪽(보는 사람 기준 -X) 경첩
    g=len(col); dw=W-.004; box((dw/2,-th/2,0),(dw,th,Ht-.004),'Steel',.002)
    for a,b,c_,d_ in((.5,0,dw*.0+.014,Ht),(1,0,.014,Ht)): box((.010 if a==.5 else dw-.010,.006,0),(.012,.012,Ht-.03),'Steel',.001)
    for z in(Ht/2-.012,-Ht/2+.012): box((dw/2,.006,z),(dw-.03,.012,.012),'Steel',.001)
    cyl((dw-.035,-.010,0),(dw-.035,-.024,0),.011,'Clip',20,.001); box((dw-.035,-.027,0),(.034,.008,.010),'Clip',.002)
    R=Matrix.Translation((-W/2,-D,0))@Matrix.Rotation(-ang,4,'Z')
    bpy.context.view_layer.update()
    for o in col[g:]: o.matrix_world=R@o.matrix_world
    for z in(-Ht*.32,Ht*.32): # 경첩: 마디 셋 + 함 안쪽에 덧댄 날개
        for q in(-.022,0,.022): cyl((-W/2+.003,-D-.004,z+q-.0098),(-W/2+.003,-D-.004,z+q+.0098),.0075,'Clip',16,.001)
        box((-W/2+th+.0012,-D+.018,z),(.0022,.030,.062),'Clip',.0005)
    box((0,-D/2-.01,Ht/2+.006),(W+.03,D+.05,.008),'Steel',.002,(math.radians(-5),0,0))  # 빗물막이
def export(name,groups):
    bpy.ops.object.select_all(action='DESELECT'); outs=[]
    for gname,objs in groups:
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs:
            bpy.context.view_layer.objects.active=o; o.select_set(True)
        bpy.ops.object.convert(target='MESH'); bpy.ops.object.transform_apply(location=True,rotation=True,scale=True); bpy.ops.object.join(); o=bpy.context.object; o.name=gname
        if gname!='Body':
            c=sum((Vector(v) for v in o.bound_box),Vector())/8; bpy.context.scene.cursor.location=c; bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        outs.append(o)
    bpy.ops.object.select_all(action='DESELECT')
    for o in outs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx',use_selection=True,object_types={'MESH'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,axis_forward='-Z',axis_up='Y',mesh_smooth_type='OFF',use_mesh_modifiers=True,add_leaf_bones=False)
    print('OUT',name,[(o.name,len(o.data.polygons),[round(x,3) for x in o.dimensions]) for o in outs]); return outs
def render(path,loc,at,lens,res,lights,hide):
    sc=bpy.context.scene
    for o in bpy.data.objects:
        if o.type=='MESH': o.hide_render=o in hide
    cam=bpy.data.objects.new('cam',bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); cam.location=loc; cam.rotation_euler=(Vector(at)-Vector(loc)).to_track_quat('-Z','Y').to_euler(); cam.data.lens=lens; cam.data.clip_start=.01; cam.data.dof.use_dof=True; cam.data.dof.focus_distance=(Vector(at)-Vector(loc)).length; cam.data.dof.aperture_fstop=5; sc.camera=cam; ls=[]
    for (p,e,s,c) in lights:
        l=bpy.data.lights.new('l','AREA'); l.energy=e; l.size=s; l.color=c; o=bpy.data.objects.new('l',l); sc.collection.objects.link(o); o.location=p; o.rotation_euler=(Vector(at)-Vector(p)).to_track_quat('-Z','Y').to_euler(); ls.append(o)
    sc.render.engine='CYCLES'; sc.cycles.samples=96; sc.cycles.use_denoising=True; sc.render.resolution_x,sc.render.resolution_y=res; sc.view_settings.view_transform='AgX'; sc.render.filepath=path; sc.render.image_settings.file_format='PNG'
    w=bpy.data.worlds.get('w') or bpy.data.worlds.new('w'); w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(.01,.012,.018,1); sc.world=w
    bpy.ops.render.render(write_still=True)
    for o in ls+[cam]: bpy.data.objects.remove(o)
done=[]
# ---- 크레인 7 기록함
cabinet(.50,.64,.11,.004,math.radians(118))
box((0,-.1125,.352+.02),(.46,.004,.088),'Clip',.001); quad((0,-.1150,.372),.45,.080,'PlateLog')
for s in(-1,1): cyl((s*.215,-.114,.372),(s*.215,-.1185,.372),.005,'Clip',12,.0008)
box((0,-.022,-.015),(.370,.006,.500),'Board',.004); sheet((0,-.0262,-.040),.335,.440,'Sheet')
box((0,-.030,.212),(.150,.010,.030),'Clip',.003); cyl((-.055,-.036,.222),(.055,-.036,.222),.007,'Clip'); box((0,-.034,.236),(.060,.004,.034),'Clip',.002)
cyl((.205,-.030,.13),(.205,-.034,-.01),.0042,'Black',12,.001); cyl((.205,-.034,-.01),(.205,-.0345,-.028),.002,'Clip',10)
pts=[Vector((.205-.018*math.sin(math.pi*t/10),-.030,.13+.15*t/10)) for t in range(11)]
for a,b in zip(pts,pts[1:]): cyl(a,b,.0012,'Black',8)
cyl((-.17,-.055,.288),(.17,-.055,.288),.011,'Lamp',16); box((0,-.055,.303),(.38,.034,.010),'Clip',.002)
done+=export('NP_LogBoard',[('Body',col[:])]); col=[]
render(T+'photo_log.png',(.10,-.60,-.02),(.005,-.026,-.075),50,(884,600),[((.10,-.62,.06),5,.05,(1,1,1)),((-.5,-.6,.4),.6,.3,(1,.8,.55))],[])
# ---- 열쇠
def keyat(x,z,tag,y=-.030):
    g=len(col); tor((x,y,z),.012,.0012,'Clip',(math.pi/2,0,0)); tor((x,y,z-.020),.009,.0022,'Brass',(math.pi/2,0,0)); box((x,y,z-.050),(.0060,.0022,.046),'Brass',.0006)
    for i,h in enumerate((.005,.0035,.006,.0045)): box((x+.003+h/2,y,z-.052-i*.0062),(h,.0020,.0046),'Brass',.0003)
    box((x-.016,y-.001,z-.040),(.024,.0022,.040),'TagOther',.001); quad((x-.016,y-.0024,z-.040),.021,.036,tag,(0,0,0))
    return col[g:]
cabinet(.34,.40,.075,.003,math.radians(112))
box((0,-.0775,.238),(.22,.003,.052),'Clip',.001); quad((0,-.0793,.238),.21,.0525*.95,'PlateKey')
off=None
for r in range(3):
    z=.135-r*.118; box((0,-.008,z+.018),(.30,.008,.014),'Clip',.001)
    for c in range(4):
        x=-.108+c*.072; cyl((x,-.010,z+.014),(x,-.034,z+.014),.0022,'Clip',10); cyl((x,-.034,z+.014),(x,-.034,z+.021),.0022,'Clip',10)
        if (r,c) in((0,2),(1,0),(2,1),(2,3)): continue
        if (r,c)==(1,1): off=(x,z); continue
        keyat(x,z,'TagOther')
body=col[:]; col=[]; ok=keyat(off[0],off[1],'TagOffice',-.032); cyl((-.12,-.045,.186),(.12,-.045,.186),.007,'Lamp',14); lamp=col[-1]; col=[]
done+=export('NP_KeyBox',[('Body',body+[lamp]),('OfficeKey',ok)])
# ---- 손에 드는 것: 사진기(앞 = -Y → 유니티 +Z)
box((0,0,0),(.086,.024,.056),'Black',.005,None,3); box((0,-.0125,-.004),(.060,.003,.040),'Inner',.001); cyl((.004,-.012,-.004),(.004,-.030,-.004),.019,'Black',32,.0015); cyl((.004,-.030,-.004),(.004,-.0305,-.004),.013,'Glass',28); tor((.004,-.030,-.004),.0165,.0015,'Clip',(math.pi/2,0,0)); cyl((-.028,0,.028),(-.028,0,.032),.006,'Clip',18,.001); box((.030,-.0125,.018),(.014,.002,.008),'Lamp',.0005)
mat('Screen',(1,1,1),0,.2,'photo_log.png',1); box((0,0,.0235),(.0862,.0242,.010),'Clip',.003,None,3); quad((.008,.0127,-.005),.058,.0394,'Screen',(0,0,math.pi)) # 뒤 화면(찍는 것이 비친다)
for z in (.010,-.004,-.018): cyl((-.032,.011,z),(-.032,.0136,z),.0035,'Clip',16,.0005)
done+=export('NP_HeldCam',[('Body',col[:])]); col=[]
# ---- 점토 통(뚜껑 열림). 점토 면이 위쪽(+Z)
box((0,0,-.008),(.092,.062,.016),'Tin',.004,None,3); box((0,0,.0008),(.084,.054,.004),'Clay',.002,None,3); g=len(col); box((0,0,.031),(.092,.005,.062),'Tin',.002); bpy.context.view_layer.update()
R=Matrix.Translation((0,.033,.002))@Matrix.Rotation(math.radians(-18),4,'X')
for o in col[g:]: o.matrix_world=R@o.matrix_world
done+=export('NP_HeldTin',[('Body',col[:])]); col=[]
# ---- 카드 사진: 열쇠 본(점토에 눌린 자국 + 옆에 열쇠)
hide=list(done)
g=len(col); box((0,0,.034),(.100,.005,.068),'Tin',.002); bpy.context.view_layer.update() # 뚜껑: 손에 든 통과 같게
for o in col[g:]: o.matrix_world=Matrix.Translation((0,.0335,-.004))@Matrix.Rotation(math.radians(-18),4,'X')@o.matrix_world
box((0,0,-.012),(.100,.070,.024),'Tin',.004,None,3); slab=box((0,0,.0),(.092,.062,.010),'Clay',.003,None,3)
bpy.ops.object.modifier_apply(modifier='b')
k=[]
def flatkey(cx,cy,z,h,m):
    r=[]; bpy.ops.mesh.primitive_cylinder_add(vertices=40,radius=.0115,depth=h,location=(cx-.020,cy,z)); r.append(fin(bpy.context.object,m)); r.append(box((cx+.012,cy,z),(.046,.0066,h),m,0))
    for i,q in enumerate((.005,.0035,.006,.0045)): r.append(box((cx+.012+i*.0062,cy-.003-q/2,z),(.0046,q,h),m,0))
    return r
cut=flatkey(-.004,.008,.005,.0060,'Clay')
for c in cut:
    b=slab.modifiers.new('c','BOOLEAN'); b.object=c; b.operation='DIFFERENCE'; b.solver='EXACT'
bv=slab.modifiers.new('bv','BEVEL'); bv.width=.0007; bv.segments=2; bv.limit_method='ANGLE'
bpy.context.view_layer.objects.active=slab; slab.select_set(True)
for x in list(slab.modifiers): bpy.ops.object.modifier_apply(modifier=x.name)
slab.data.set_sharp_from_angle(angle=math.radians(40))
for c in cut: bpy.data.objects.remove(c)
kk=flatkey(.010,-.052,-.018,.0022,'Brass')
for o in kk: o.rotation_euler.z+=0
t=quad((-.048,-.054,-.0195),.044,.022,'TagOfficeWide',(-math.pi/2,0,.12)); tor((-.0215,-.052,-.018),.009,.0011,'Clip')
box((0,0,-.030),(.6,.6,.012),'Board',.0)
render(T+'photo_key.png',(.018,-.150,.165),(-.004,-.016,-.004),50,(884,600),[((.16,.06,.10),.5,.02,(1,.97,.9)),((-.24,-.06,.12),.35,.10,(1,.78,.5))],hide)
