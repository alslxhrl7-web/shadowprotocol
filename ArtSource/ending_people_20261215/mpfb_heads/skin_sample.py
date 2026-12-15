import bpy, json, numpy as np
out={}
for n in ["FamilyA","FamilyB","Lawyer","Paramedic"]:
    bpy.ops.wm.open_mainfile(filepath=f"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/{n}_body_copy.blend")
    ob=next(o for o in bpy.data.objects if o.type=="MESH")
    im=next(i for i in bpy.data.images if "BaseColor" in i.name)
    W,H=im.size; px=np.array(im.pixels[:],dtype=np.float32).reshape(H,W,4)
    uv=ob.data.uv_layers.active.data
    res={}
    for grp in ["LeftHand","RightHand","Neck","Head"]:
        gi=ob.vertex_groups[grp].index
        vs=set(v.index for v in ob.data.vertices if any(g.group==gi and g.weight>0.6 for g in v.groups))
        cols=[]
        for p in ob.data.polygons:
            if all(i in vs for i in p.vertices):
                for li in p.loop_indices:
                    u,v=uv[li].uv; cols.append(px[min(H-1,int(v*H)),min(W-1,int(u*W)),:3])
        c=np.array(cols); res[grp]=(len(c), [round(float(x),3) for x in np.median(c,0)]) if len(c) else None
    out[n]=res
print("SKIN", json.dumps(out))
