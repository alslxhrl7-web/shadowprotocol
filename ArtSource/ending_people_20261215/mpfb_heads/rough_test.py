import bpy, sys, os, math
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from ep_lib import shoot
out = sys.argv[sys.argv.index("--") + 1]
for tag, rough, nrm, spec in (("cur", None, True, None), ("r80", 0.8, True, None), ("r80n0", 0.8, False, None), ("r70s3", 0.7, True, 0.3)):
    bpy.ops.wm.open_mainfile(filepath=r"C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/ending_people_20261215/mpfb_heads/FamilyB_merged_test.blend")
    m = bpy.data.materials["FamilyB_Skin"]; b = m.node_tree.nodes["Principled BSDF"]
    if rough is not None: b.inputs["Roughness"].default_value = rough
    if not nrm:
        for l in list(m.node_tree.links):
            if l.to_socket.name == "Normal": m.node_tree.links.remove(l)
    if spec is not None: b.inputs["Specular IOR Level"].default_value = spec
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.view_settings.view_transform = "AgX"
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.10, 0.16, 0.17, 1); bg.inputs[1].default_value = 0.22
    for x in (-1.25, 0, 1.25):
        l = bpy.data.lights.new("A", "AREA"); l.energy = 55; l.size = 0.5; l.color = (0.85, 0.95, 1.0)
        o = bpy.data.objects.new("A", l); sc.collection.objects.link(o); o.location = (x, -0.7, 2.7)
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
    sc.render.resolution_x = 400; sc.render.resolution_y = 480
    shoot(cam, (0, 0, 1.76 * 0.915), 1.25, 12, 2, f"{out}_{tag}.png", lens=85)
    b2 = bpy.data.materials["FamilyB_Mat"].node_tree.nodes["Principled BSDF"]
    print("BODYROUGH", [l.from_node.image.name for l in bpy.data.materials["FamilyB_Mat"].node_tree.links if l.to_socket.name == "Roughness"])
