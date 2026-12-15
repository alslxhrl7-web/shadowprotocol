# Same camera + dim corridor light as match_render.py (the "face2" before-shots), for a merged blend per person.
# usage: blender -b --factory-startup --python compare_render.py -- <blend dir> <blend suffix> <out prefix> [names]
import bpy, sys, os, math
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from ep_lib import shoot, NAMES
a = sys.argv[sys.argv.index("--") + 1:]
bdir, suf, outp = a[0], a[1], a[2]; names = a[3:] or NAMES
os.makedirs(os.path.dirname(outp), exist_ok=True)
xs = {"FamilyA": -1.25, "FamilyB": 0.0, "Lawyer": 1.25, "Paramedic": 2.5}
H = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}
for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{bdir}/{n}{suf}.blend")
    sc = bpy.context.scene
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for o in bpy.data.objects:
        if o.parent is None and o.type in ("ARMATURE", "MESH"): o.location.x += xs[n]
    for m in bpy.data.materials:   # the export materials carry their maps; nothing to change
        pass
    sc.render.engine = "BLENDER_EEVEE"
    try: sc.eevee.taa_render_samples = 48
    except Exception: pass
    sc.view_settings.view_transform = "Filmic" if "Filmic" in [i.identifier for i in type(sc.view_settings).bl_rna.properties["view_transform"].enum_items] else "AgX"
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.10, 0.16, 0.17, 1); bg.inputs[1].default_value = 0.22
    for x in (-2.5, -1.25, 0, 1.25, 2.5):
        l = bpy.data.lights.new("A", "AREA"); l.energy = 55; l.size = 0.5; l.color = (0.85, 0.95, 1.0)
        o = bpy.data.objects.new("A", l); sc.collection.objects.link(o); o.location = (x, -0.7, 2.7)
    bpy.ops.mesh.primitive_plane_add(size=14, location=(0, 0, 0))
    fm = bpy.data.materials.new("F"); fm.use_nodes = True; fm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.16, 0.19, 0.2, 1)
    bpy.context.object.data.materials.append(fm)
    bpy.ops.mesh.primitive_plane_add(size=14, location=(0, 1.2, 2), rotation=(math.radians(90), 0, 0))
    wm = bpy.data.materials.new("Wl"); wm.use_nodes = True; wm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.32, 0.42, 0.40, 1)
    bpy.context.object.data.materials.append(wm)
    cam = bpy.data.cameras.new("C"); co = bpy.data.objects.new("C", cam); sc.collection.objects.link(co); sc.camera = co
    sc.render.resolution_x = 520; sc.render.resolution_y = 640
    hz = H[n] * 0.915
    shoot(co, (xs[n], 0, hz), 1.25, 12, 2, outp + f"_face_{n}.png", lens=85)
    shoot(co, (xs[n], 0, hz - 0.02), 1.0, 45, 2, outp + f"_q_{n}.png", lens=85)
    shoot(co, (xs[n], 0, hz - 0.02), 1.0, 90, 2, outp + f"_side_{n}.png", lens=85)
    shoot(co, (xs[n], 0, hz - 0.42), 1.9, 12, 2, outp + f"_torso_{n}.png", lens=85)
