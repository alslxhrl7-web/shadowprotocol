import bpy
for n in ["FamilyA","FamilyB","Lawyer","Paramedic"]:
    bpy.ops.wm.open_mainfile(filepath=f"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/{n}_final.blend")
    obs=[(o.name,o.type,o.parent.name if o.parent else None,len(o.data.polygons) if o.type=="MESH" else 0, [m.name for m in o.data.materials] if o.type=="MESH" else None) for o in bpy.data.objects]
    ims=[(i.name, i.filepath[-60:]) for i in bpy.data.images]
    print("INSP",n,obs,ims)
