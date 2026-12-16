# 렉·파란 상자·나무 상자를 반듯한 모양으로 새로 짓는다(2026-12-16 사용자 "파레트나 렉의 울퉁불퉁한 것 같은 부분도 고치고").
# 실제 크기(m)로 짓고 장면에서 주로 쓰는 배율 S로 나눠 원본 메시 범위에 맞춘다. 메시·물체·재질·UV 이름은 원본 그대로.
import bpy, bmesh, sys, json, math, random
from mathutils import Vector, Matrix
a=sys.argv[sys.argv.index('--')+1:]
kind, out, regf = a[0], a[1], a[2]
REG=json.load(open(regf)); NT=2048.0; PAD=6
FIXED={'blue','card','crwood','upright','wrap'}
bpy.ops.wm.read_factory_settings(use_empty=True)
bm=bmesh.new(); uvl=bm.loops.layers.uv.new('map1')

def region_uv(reg, s, t, longv=False):
    x0,y0,x1,y1=REG[reg]; x0+=PAD; y0+=PAD; x1-=PAD; y1-=PAD
    if longv: s,t=t,s
    u=(x0+s*(x1-x0))/NT; v=1.0-(y0+t*(y1-y0))/NT
    return (u,v)

def box(c, size, reg, M=None, bevel=0.004, regmap=None):
    """c: 가운데(m), size: 크기(m). regmap: 면 방향('x','y','z' 법선 축) → 영역 이름(없으면 reg)."""
    t=bmesh.new()
    bmesh.ops.create_cube(t, size=1.0)
    for v in t.verts: v.co=Vector((v.co.x*size[0], v.co.y*size[1], v.co.z*size[2]))
    if bevel>0:
        bw=min(bevel, min(size)*0.3)
        bmesh.ops.bevel(t, geom=list(t.edges), offset=bw, segments=1, affect='EDGES', profile=0.5)
    tuv=t.loops.layers.uv.new('map1')
    for f in t.faces:
        n=f.normal; ax=max(range(3), key=lambda i: abs(n[i]))
        if abs(n[ax])<0.9: ax_name='bevel'
        else: ax_name='xyz'[ax]
        r=(regmap or {}).get(ax_name, reg) if ax_name!='bevel' else (regmap or {}).get('bevel', reg)
        if ax_name=='bevel': ax=max(range(3), key=lambda i: abs(n[i]))
        o=[i for i in range(3) if i!=ax]
        ea,eb=size[o[0]],size[o[1]]
        fixed = r in FIXED and ax!=2
        for l in f.loops:
            p=l.vert.co
            s=(p[o[0]]/ea+0.5); q=(p[o[1]]/eb+0.5)
            if fixed: q=1.0-q            # 옆면: u = 가로, v = 위→아래(손잡이·테이프·판 이음이 바로 서게)
            elif eb>ea: s,q=q,s          # 나머지: 긴 쪽을 영역의 u(나무결 방향)로
            l[tuv].uv=region_uv(r, min(max(s,0),1), min(max(q,0),1))
    T=Matrix.Translation(Vector(c)) @ (M if M is not None else Matrix.Identity(4))
    bmesh.ops.transform(t, matrix=T, verts=list(t.verts))
    # bm으로 옮김
    me=bpy.data.meshes.new('tmp'); t.to_mesh(me); t.free()
    bm.from_mesh(me); bpy.data.meshes.remove(me)

def pallet(x0,y0,z0,W,D,along='x'):
    """파레트: 윗판 5장, 받침 3줄(9덩이), 밑판 3장. 높이 0.144"""
    h=0.144; top=0.022; blk=0.078; bot=0.022
    n=5
    for i in range(n):
        if along=='x':
            pw=W*0.16; cy=y0-D/2+pw/2+i*(D-pw)/(n-1)
            box((x0,cy,z0+h-top/2),(W,pw*0.9,top),'wood',regmap={'z':'wood','x':'woodend'})
        else:
            pw=W*0.16; cx=x0-W/2+pw/2+i*(W-pw)/(n-1)
            box((cx,y0,z0+h-top/2),(pw*0.9,D,top),'wood',regmap={'z':'wood','y':'woodend'})
    for i in (-1,0,1):
        for j in (-1,0,1):
            box((x0+i*(W/2-0.06),y0+j*(D/2-0.06),z0+bot+blk/2),(0.12,0.12,blk),'woodend',regmap={'z':'woodend'})
    for j in (-1,0,1):
        box((x0,y0+j*(D/2-0.06),z0+bot/2),(W,0.12,bot),'wood',regmap={'z':'wood','x':'woodend'})
    return z0+h

rnd=random.Random(3)
if kind=='shelf':
    S=(0.46,0.55,0.45); W,D,H=4.0*S[0],1.775*S[1],4.864*S[2]   # 실제 약 1.84 × 0.98 × 2.19 m
    uw,ud=0.085,0.07
    xs=(-W/2+uw/2, W/2-uw/2); ys=(-D/2+ud/2, D/2-ud/2)
    for x in xs:
        for y in ys:
            box((x,y,H/2),(uw,ud,H),'paint',regmap={'y':'upright','x':'paint','z':'paint'},bevel=0.006)
            box((x-math.copysign(0.012,x),y-math.copysign(0.01,y),0.004),(uw+0.02,ud+0.02,0.008),'galv')
        # 옆 틀 가새(아연 회색): 가로 3개 + 사선
        zs=[0.25,0.95,1.65,2.1]
        for z in zs: box((x,0,z),(0.035,D-2*ud,0.03),'galv',bevel=0.003)
        for k in range(len(zs)-1):
            za,zb=zs[k],zs[k+1]; L=math.hypot(D-2*ud, zb-za); ang=math.atan2(zb-za, D-2*ud)*(1 if k%2==0 else -1)
            box((x,0,(za+zb)/2),(0.03,L,0.025),'galv',M=Matrix.Rotation(ang,4,'X'),bevel=0.003)
    levels=[0.10,0.80,1.50,2.13]
    for z in levels:
        for y in ys:
            L=W-2*uw+0.01; nseg=4
            for k in range(nseg):
                box((-L/2+L*(k+0.5)/nseg,y,z),(L/nseg+0.0005,0.05,0.11),'paint',bevel=0.0 if 0<k<nseg-1 else 0.006)
            if z<2.0:
                for xc2 in (-W/4, W/4):
                    box((xc2, y+math.copysign(0.0265,y), z), (0.16, 0.003, 0.075), 'sign', bevel=0.0)
        box((0,0,z+0.045),(W-2*uw,D-2*ud-0.04,0.012),'galv',regmap={'z':'galv'},bevel=0.002)
    # 짐: 칸마다 파레트 2개 + 짐(골판지 상자 더미 · 비닐 감은 짐)
    for li,z in enumerate(levels[:3]):
        zt=z+0.051; clear=levels[li+1]-zt-0.13
        for b,xc in enumerate((-W/4+0.01, W/4-0.01)):
            pw=W/2-uw-0.08; pd=D-0.12
            zz=pallet(xc,0,zt,pw,pd)
            typ=['wrap','grid4','small','big','grid4','small'][(li*2+b+li)%6]
            hmax=min(clear-0.02, 0.58)
            def cbox(cx,cy,cz,sx,sy,sz):
                side=rnd.choice(['card','card','card2','cardlabel'])
                yaw=math.radians(rnd.uniform(-3,3))
                box((cx+rnd.uniform(-0.012,0.012),cy+rnd.uniform(-0.012,0.012),cz),(sx,sy,sz),side,M=Matrix.Rotation(yaw,4,'Z'),regmap={'z':'cardtop'},bevel=0.006)
            if typ=='wrap':
                hh=hmax*rnd.uniform(0.85,0.97)
                box((xc,0,zz+hh/2),(pw-0.02,pd-0.02,hh),'wrap',regmap={'z':'wrap'},bevel=0.03)
            else:
                nx,ny,bh={'grid4':(2,2,0.27),'small':(3,2,0.19),'big':(1,2,0.42)}[typ]
                nz=max(1,round(hmax*0.95/bh)); bh=hmax*0.95/nz
                bw=(pw-0.03)/nx; bd=(pd-0.03)/ny
                for k in range(nz):
                    for i in range(nx):
                        for j in range(ny):
                            if k==nz-1 and nz>1 and rnd.random()<0.3: continue
                            f=rnd.uniform(0.88,0.97)
                            cbox(xc-pw/2+0.015+bw*(i+0.5), -pd/2+0.015+bd*(j+0.5), zz+bh*(k+0.5), bw*f, bd*f, bh-0.006)
    name='prop_shelf'
elif kind=='bins':
    S=(1.03,1.44,1.2); W,D,H=1.463*S[0],0.961*S[1],0.996*S[2]
    zz=pallet(0,0,0,W,D)
    nx,ny,nz=3,2,2; cw=(W-0.01)/nx; cd=(D-0.01)/ny; ch=(H-zz)/nz
    for i in range(nx):
        for j in range(ny):
            for k in range(nz):
                cx=-W/2+0.005+cw*(i+0.5); cy=-D/2+0.005+cd*(j+0.5); cz=zz+ch*(k+0.5)
                # 몸통(살짝 좁게) + 윗테 + 갈비 2줄
                box((cx,cy,cz-0.01),(cw-0.03,cd-0.03,ch-0.03),'blue',regmap={'z':'blueplain'},bevel=0.012)
                box((cx,cy,cz+ch/2-0.025),(cw-0.008,cd-0.008,0.03),'blueplain',bevel=0.008)
                box((cx,cy,cz-ch/2+0.012),(cw-0.02,cd-0.02,0.024),'blueplain',bevel=0.006)
    name='prop_bins'
elif kind=='crate':
    S=(1.25,1.25,1.25); W=1.2*S[0]; H=1.194*S[2]; z0=0.005*S[2]
    fw,ft=0.11,0.03
    box((0,0,z0+H/2),(W-2*ft,W-2*ft,H-2*ft),'crwood',regmap={'z':'crwood'},bevel=0.004)
    c=W/2-ft/2
    # 면마다 테두리 판 4개 + 사선 1개
    for ax in ('x','y'):
        for sgn in (-1,1):
            for zc in (z0+fw/2, z0+H-fw/2):
                if ax=='x': box((sgn*c,0,zc),(ft,W-2*fw,fw),'crframe')
                else: box((0,sgn*c,zc),(W,ft,fw),'crframe')
            for t in (-1,1):
                if ax=='x': box((sgn*c,t*(W/2-fw/2),z0+H/2),(ft,fw,H),'crframe')
                else: box((t*(W/2-fw/2),sgn*c,z0+H/2),(fw,ft,H),'crframe')
            L=math.hypot(W-2*fw,H-2*fw); ang=math.atan2(H-2*fw,W-2*fw)*(sgn)
            if ax=='x': box((sgn*c,0,z0+H/2),(ft*0.9,L,fw*0.9),'crframe',M=Matrix.Rotation(ang,4,'X'))
            else: box((0,sgn*c,z0+H/2),(L,ft*0.9,fw*0.9),'crframe',M=Matrix.Rotation(ang,4,'Y'))
    # 위·아래 테두리
    for zc in (z0+H-ft/2, z0+ft/2):
        for t in (-1,1):
            box((0,t*(W/2-fw/2),zc),(W,fw,ft),'crframe'); box((t*(W/2-fw/2),0,zc),(fw,W-2*fw,ft),'crframe')
    # 철 모서리 덮개(8곳)
    pl=0.17; th=0.006
    for sx in (-1,1):
        for sy in (-1,1):
            for zc in (z0+pl/2-0.005, z0+H-pl/2+0.005):
                box((sx*(W/2+th/2), sy*(W/2-pl/2+th), zc), (th, pl, pl), 'metal', bevel=0.002)   # x 면 철판
                box((sx*(W/2-pl/2+th), sy*(W/2+th/2), zc), (pl, th, pl), 'metal', bevel=0.002)   # y 면 철판
    # 손잡이 홈(양 옆면 두 개씩): 어두운 판을 판자 면에 붙임
    for sx in (-1,1):
        for t in (-1,1):
            box((sx*(W/2-ft+0.002), t*0.22, z0+H*0.62), (0.006, 0.20, 0.055), 'dark', bevel=0.0)
    name='prop_crate'

# 실제 크기 → 메시 단위(장면 배율로 나눔)
for v in bm.verts: v.co=Vector((v.co.x/S[0], v.co.y/S[1], v.co.z/S[2]))
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
me=bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
for p in me.polygons: p.use_smooth=False
ob=bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
mat=bpy.data.materials.new(name+'_mat'); me.materials.append(mat)
vs=[v.co for v in me.vertices]
print('BUILT',name,len(me.vertices),len(me.polygons),'min',[round(min(v[i] for v in vs),3) for i in range(3)],'max',[round(max(v[i] for v in vs),3) for i in range(3)])
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active=ob
bpy.ops.export_scene.fbx(filepath=out, use_selection=True, axis_forward='Y', axis_up='Z', apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False, mesh_smooth_type='FACE', add_leaf_bones=False, path_mode='STRIP', object_types={'MESH'})
bpy.ops.wm.save_as_mainfile(filepath=out.replace('.fbx','.blend'))
