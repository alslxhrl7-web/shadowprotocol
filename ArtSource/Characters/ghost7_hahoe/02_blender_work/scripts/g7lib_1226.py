import bpy, os, sys, math, numpy as np
SCR=os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0,SCR)
import robe_clean as rc
import robe_crouch_fix as rf
OUT=os.environ.get("G7_OUT",SCR+"/out/")
def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=path)
    arm=bpy.data.objects["Armature"]; body=bpy.data.objects["ghost7_body"]; hilt=bpy.data.objects.get("ghost7_sheathHilt")
    return arm,body,hilt
POSES=["clip:CrouchKneelIdle:0.0","clip:CrouchWalk:0.0","clip:CrouchWalk:0.25","clip:CrouchWalk:0.5","clip:CrouchWalk:0.75","clip:Idle:0.0","clip:Walk:0.25","clip:Run:0.25"]
def clips(arm):
    for c in ["CrouchKneelIdle","CrouchWalk","Idle","Walk","Run"]: rf.load_clip(arm,c)
def posed(body):
    dg=bpy.context.evaluated_depsgraph_get(); ev=body.evaluated_get(dg); me=ev.to_mesh(); n=len(me.vertices)
    a=np.empty(n*3); me.vertices.foreach_get("co",a); W=np.array(body.matrix_world); X=a.reshape(-1,3)@W[:3,:3].T+W[:3,3]; ev.to_mesh_clear(); return X
def sheet(arm,meshes,tag,poses=POSES,azs=(180,135,90,0)):
    co=rc.setup_scene((420,520)); ps=[]
    for i,p in enumerate(poses):
        rf.apply_pose(arm,p); bpy.context.view_layer.update()
        hp=arm.matrix_world@arm.pose.bones["Hips"].head
        for j,az in enumerate(azs):
            rc.aim(co,(hp.x,hp.y,0.75),az,12,1.75); f=OUT+f"_t_{i}_{j}.png"; rc.render_one(f,meshes,True); ps.append(f)
    rc.sheet(ps,OUT+tag+".png",len(azs))
import g7pose as gp, csv
DUMP="C:/Users/나민재/Documents/user/ShadowProtocol/Captures/posedump/pose_20261226_212540.csv"
_S=[None]
def samples():
    if _S[0] is None: _S[0]={s["sample"]:s for s in gp.load_csv(DUMP)}
    return _S[0]
def pick_default():
    S=samples(); ks=sorted(S)
    st=[k for k in ks if S[k]["state"]=="stand" and S[k]["speed"]<0.05][:1]+[k for k in ks if S[k]["state"]=="stand"][60:61]
    wk=[k for k in ks if S[k]["state"]=="move" and 1.5<S[k]["speed"]<3][::9][:3]
    rn=[k for k in ks if S[k]["state"]=="move" and 4.5<S[k]["speed"]<6][::6][:3]
    return dict(crouch=[390,717,950,953,956,959,962,965], up=st+wk+rn)
def gsheet(arm,meshes,tag,ks,azs=(180,135,90,0),res=(420,520),scale=1.75):
    S=samples(); co=rc.setup_scene(res); ps=[]
    for i,k in enumerate(ks):
        gp.apply_sample(arm,S[k]); bpy.context.view_layer.update()
        hp=arm.matrix_world@arm.pose.bones["Hips"].head
        for j,az in enumerate(azs):
            rc.aim(co,(hp.x,hp.y,0.75),az,12,scale); f=OUT+f"_t_{i}_{j}.png"; rc.render_one(f,meshes,True); ps.append(f)
    rc.sheet(ps,OUT+tag+".png",len(azs))
