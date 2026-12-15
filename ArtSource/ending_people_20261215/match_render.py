# Side-by-side check against the in-game supervisor model under a dim hospital-corridor-like light.
# usage: blender -b --factory-startup --python match_render.py -- <people texture dir> <out prefix> [normal strength] [suffix of rough png]
import bpy, sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
args = sys.argv[sys.argv.index("--") + 1:]
texdir, outp = args[0], args[1]
nstr = float(args[2]) if len(args) > 2 else 0.7
os.makedirs(os.path.dirname(outp), exist_ok=True)
CH = PROJ + "/Assets/ShadowProtocol/Models/CharactersFinal"
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene

def mat_for(name, base, normal, rough, ns):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    def tex(p, cs):
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p); n.image.colorspace_settings.name = cs; return n
    nt.links.new(tex(base, "sRGB").outputs[0], b.inputs["Base Color"])
    if rough: nt.links.new(tex(rough, "Non-Color").outputs[0], b.inputs["Roughness"])
    if normal and ns > 0:
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = ns
        nt.links.new(tex(normal, "Non-Color").outputs[0], nm.inputs["Color"]); nt.links.new(nm.outputs[0], b.inputs["Normal"])
    b.inputs["Metallic"].default_value = 0
    return m

def bring(path, x, mat):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in new if o.parent is None]
    meshes = [o for o in new if o.type == "MESH"]
    bpy.context.view_layer.update()
    zmin = min((o.matrix_world @ v.co).z for o in meshes for v in o.data.vertices)
    zmax = max((o.matrix_world @ v.co).z for o in meshes for v in o.data.vertices)
    for r in roots: r.location.x += x; r.location.z -= zmin
    for o in meshes:
        o.data.materials.clear(); o.data.materials.append(mat)
    return zmax - zmin

# supervisor: roughness from the HDRP mask alpha
rp = WORK + "/tex_out/_supervisor_rough.png"
if not os.path.exists(rp):
    im = bpy.data.images.load(CH + "/Textures/supervisor_v2_HDRPMask.png")
    import numpy as np
    px = np.array(im.pixels[:], dtype=np.float32).reshape(-1, 4)
    out = bpy.data.images.new("r", im.size[0], im.size[1]); o = np.ones_like(px); o[:, :3] = (1 - px[:, 3:4]); out.pixels = o.ravel()
    out.filepath_raw = rp; out.file_format = "PNG"; out.save()
hs = bring(CH + "/supervisor_v2_final.fbx", -2.5, mat_for("sup", CH + "/Textures/supervisor_v2_BaseColor.png", CH + "/Textures/supervisor_v2_Normal.png", rp, 1.0))
print("[match] supervisor height", hs)
xs = {"FamilyA": -1.25, "FamilyB": 0.0, "Lawyer": 1.25, "Paramedic": 2.5}
for n in NAMES:
    rough = f"{texdir}/_{n}_rough.png"
    bring((os.environ.get("EP_FBX") or PROJ + "/Assets/ShadowProtocol/Resources/Ending/People") + f"/{n}.fbx", xs[n],
          mat_for(n, f"{texdir}/{n}_BaseColor.png", f"{texdir}/{n}_Normal.png", rough if os.path.exists(rough) else None, nstr))

sc.render.engine = "BLENDER_EEVEE"
try: sc.eevee.taa_render_samples = 48
except Exception: pass
sc.view_settings.view_transform = "Filmic" if "Filmic" in [i.identifier for i in type(sc.view_settings).bl_rna.properties["view_transform"].enum_items] else "AgX"
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.10, 0.16, 0.17, 1); bg.inputs[1].default_value = 0.22
def area(loc, e, size, col=(0.85, 0.95, 1.0)):
    l = bpy.data.lights.new("A", "AREA"); l.energy = e; l.size = size; l.color = col
    o = bpy.data.objects.new("A", l); sc.collection.objects.link(o); o.location = loc
    if os.environ.get("EP_NOSHADOW"): l.use_shadow = False   # diagnosis only
for x in (-2.5, -1.25, 0, 1.25, 2.5): area((x, -0.7, 2.7), 55, 0.5)
bpy.ops.mesh.primitive_plane_add(size=14, location=(0, 0, 0))
fm = bpy.data.materials.new("F"); fm.use_nodes = True; fm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.16, 0.19, 0.2, 1)
bpy.context.object.data.materials.append(fm)
bpy.ops.mesh.primitive_plane_add(size=14, location=(0, 1.2, 2), rotation=(math.radians(90), 0, 0))
wm = bpy.data.materials.new("Wl"); wm.use_nodes = True; wm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.32, 0.42, 0.40, 1)
bpy.context.object.data.materials.append(wm)
cam = bpy.data.cameras.new("C"); co = bpy.data.objects.new("C", cam); sc.collection.objects.link(co); sc.camera = co
FACES_ONLY = len(args) > 3 and args[3] == "faces"
sc.render.resolution_x = 2200; sc.render.resolution_y = 1000
if not FACES_ONLY: shoot(co, (0, 0, 0.95), 7.4, 0, 3, outp + "_full.png", lens=50)
sc.render.resolution_x = 520; sc.render.resolution_y = 640
allx = dict(xs); allx["Supervisor"] = -2.5
hz = {"Supervisor": hs * 0.92, "FamilyA": 1.58 * 0.915, "FamilyB": 1.76 * 0.915, "Lawyer": 1.74 * 0.915, "Paramedic": 1.75 * 0.915}
for n, xx in allx.items():
    shoot(co, (xx, 0, hz[n]), 1.25, 12, 2, outp + f"_face_{n}.png", lens=85)
    if not FACES_ONLY: shoot(co, (xx, 0, hz[n] - 0.42), 1.9, 12, 2, outp + f"_torso_{n}.png", lens=85)
