import bpy, numpy as np
bpy.ops.wm.open_mainfile(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/FamilyB_merged_test.blend")
for m in bpy.data.materials:
    if not m.use_nodes: continue
    b=m.node_tree.nodes.get("Principled BSDF")
    ims=[(n.image.name, n.image.colorspace_settings.name, n.image.filepath[-40:]) for n in m.node_tree.nodes if n.type=="TEX_IMAGE"]
    print("MAT", m.name, ims, [ (l.from_node.type, l.to_socket.name) for l in m.node_tree.links])
im=bpy.data.images.get("FamilyB_Skin_BaseColor.png")
a=np.array(im.pixels[:]).reshape(im.size[1],im.size[0],4)
print("PIX", np.median(a[1100:1500,200:600,:3].reshape(-1,3),0))
