import bpy, numpy as np
H="C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads"
for n in ["FamilyA","FamilyB","Lawyer","Paramedic"]:
    for kind in ("body","head"):
        if kind=="body":
            bpy.ops.wm.open_mainfile(filepath=f"{H}/{n}_body_copy.blend"); ob=next(o for o in bpy.data.objects if o.type=="MESH")
            arm=next(o for o in bpy.data.objects if o.type=="ARMATURE"); BH=arm.matrix_world @ arm.data.bones["Head"].head_local
        else:
            bpy.ops.wm.open_mainfile(filepath=f"{H}/{n}_head.blend"); ob=bpy.data.objects[n+"_HeadSkin"]
        co=np.array([(ob.matrix_world@v.co)[:] for v in ob.data.vertices])
        m=np.abs(co[:,0]-BH.x)<0.006
        zs=np.arange(BH.z-0.08,BH.z+0.20,0.01); prof=[]
        for z in zs:
            s=m&(np.abs(co[:,2]-z)<0.005)
            prof.append(round(float(co[s,1].min()),3) if s.any() else None)
        bz=co[:,2].max(); 
        print("PROF",n,kind,"top",round(float(bz),3),"back",round(float(co[co[:,2]>BH.z,1].max()),3),list(zip([round(z,2) for z in zs],prof)))
