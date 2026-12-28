# 2026-12-26 앉을 때(웅크려 걷기·앉아 멈춤) 두루마기 뒤판이 공처럼 부풂(Fable 6~8차 블라인드 평가) → 뒤판 웨이트만 다시 나눈다.
# 원인: 뒤판(허리 아래 뒤쪽 천 한 장, 옆트임)이 골반 약 50% · 두 허벅지 약 50%로 묶여 있었다. 앉으면 허벅지가 거의 수평까지 올라가
#       허벅지 몫이 아랫단을 엉덩이 밑·앞으로 말아 넣고, 골반 몫은 윗부분을 뒤로 밀어 둥근 공 모양이 됐다.
# 방법: 뒤판 정점의 다리(허벅지·정강이) 몫 가운데 (1-KEEP)을 골반으로 돌린다. 천은 골반에서 늘어진 채 따라오고 다리는 그 안에서 움직인다.
#       모양·정점 수·순서·UV·셰이프 키·재질은 그대로(기본 자세에서는 한 점도 움직이지 않는다).
# 사용: blender -b --factory-startup -P robe_sit_fix_1226.py -- 입력.fbx 출력.fbx|- [KEEP=0 ...] [render=이름] [up]
import bpy, sys, os, numpy as np
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,HERE)
A=sys.argv[sys.argv.index("--")+1:]; src,dst=A[:2]
P=dict(KEEP=0.0,       # 뒤판 아랫단에 남기는 다리 몫 비율
       KEEP_SIDE=0.0,  # 옆트임 가장자리에 남기는 다리 몫 비율
       SIDE0=0.17, SIDE1=0.26,   # |x|가 이 사이에서 가운데 값 → 가장자리 값
       FKEEP=1.0,      # 앞판 가운데 줄(두 허벅지 사이)에 남기는 다리 몫 비율(1 = 그대로). 낮추면 앉을 때 가운데가 허벅지 사이로 처진다
       FC0=0.03, FC1=0.12,       # 앞판: |x|가 이 사이에서 가운데 값 → 그대로
       FT0=0.20, FT1=0.50)       # 앞판: 높이 비율(0 허리 ~ 1 아랫단)이 이 사이에서 그대로 → 가운데 값
R={}
for a in A[2:]:
    if "=" in a:
        k,v=a.split("=")
        if k in P: P[k]=float(v)
        else: R[k]=v
    else: R[a]=True
import g7lib_1226 as g; rc=g.rc
arm,body,hilt=g.load(src); mesh=rc.Mesh(body); PW=mesh.PW; G,W=rc.read_weights(body); gi={n:i for i,n in enumerate(G)}
# 뒤판 = 붙인 정점으로 이은 섬 가운데 허리 아래(0.55<z<1.15)에 있고 뒤쪽(y 평균 > 0)에 있는 큰 천 한 장
parent=np.arange(mesh.nW)
def find(x):
    while parent[x]!=x: parent[x]=parent[parent[x]]; x=parent[x]
    return x
for a_,b_ in mesh.edges:
    ra,rb=find(a_),find(b_)
    if ra!=rb: parent[ra]=rb
root=np.array([find(i) for i in range(mesh.nW)]); back=None; front=None
for r in np.unique(root):
    m=root==r
    if m.sum()>1500 and PW[m,2].min()>0.55 and PW[m,2].max()<1.15:
        if PW[m,1].mean()>0.03: back=m
        elif PW[m,1].mean()<-0.03: front=m
assert back is not None and front is not None, "뒤판·앞판을 못 찾음"
def ss(a,b,x):
    t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
keepW=P["KEEP"]+(P["KEEP_SIDE"]-P["KEEP"])*ss(P["SIDE0"],P["SIDE1"],np.abs(PW[:,0]))
zt,zb=PW[front,2].max(),PW[front,2].min(); tf=(zt-PW[:,2])/(zt-zb)
keepF=1-(1-P["FKEEP"])*(1-ss(P["FC0"],P["FC1"],np.abs(PW[:,0])))*ss(P["FT0"],P["FT1"],tf)
keep=np.where(back,keepW,np.where(front,keepF,1.0))[mesh.inv]          # 원본 정점마다
W2=W.copy(); HI=gi["Hips"]
for b in ("LeftUpLeg","RightUpLeg","LeftLeg","RightLeg"):
    mv=W2[:,gi[b]]*(1-keep); W2[:,gi[b]]-=mv; W2[:,HI]+=mv
W2=rc.limit4(W2); ch=np.nonzero(np.abs(W2-W).max(1)>1e-4)[0]
rc.write_weights(body,W2,ch)
print("SITFIX back verts",int(back.sum()),"changed",len(ch),"hips share before/after",round(float(W[back[mesh.inv]][:,HI].mean()),3),round(float(W2[back[mesh.inv]][:,HI].mean()),3),"PARAMS",P)
ms=[body]+([hilt] if hilt else [])
if "render" in R:
    d=g.pick_default()
    g.gsheet(arm,ms,R["render"]+"_crouch",[390,717,953,959])
    if "up" in R:
        S=g.samples(); ks=sorted(S); lk=[k for k in ks if S[k]["state"]=="locked"][::12][:2]; tk=[k for k in ks if S[k]["state"]=="takedown"][::9][:2]
        g.gsheet(arm,ms,R["render"]+"_up",[d["up"][0]]+d["up"][2:]+lk[:1]+tk[:1])
if dst!="-":
    g.gp  # 자세 되돌리기
    for pb in arm.pose.bones: pb.location=(0,0,0); pb.rotation_quaternion=(1,0,0,0); pb.rotation_euler=(0,0,0); pb.scale=(1,1,1)
    if arm.animation_data: arm.animation_data.action=None
    for o in list(bpy.data.objects):
        if o not in (arm,body,hilt): bpy.data.objects.remove(o,do_unlink=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in (arm,body,hilt):
        if o: o.select_set(True)
    bpy.context.view_layer.objects.active=arm
    bpy.ops.export_scene.fbx(filepath=dst, bake_anim=False, use_selection=True, object_types={'ARMATURE','MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
        add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
    print("EXPORTED",dst)
