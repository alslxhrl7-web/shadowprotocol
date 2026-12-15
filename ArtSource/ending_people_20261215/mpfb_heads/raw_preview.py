# quick look at the raw MPFB heads (skin diffuse on the basemesh, MAKESKIN materials on the proxies)
import bpy, sys, os, math, json
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
USR = "C:/Users/나민재/AppData/Roaming/Blender Foundation/Blender/5.2/extensions/.user/blender_org/mpfb/data"
out = sys.argv[sys.argv.index("--") + 1]
names = sys.argv[sys.argv.index("--") + 2:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
os.makedirs(out, exist_ok=True)

def mhmat_tex(path):
    for l in open(path, encoding="utf-8", errors="ignore"):
        if l.startswith("diffuseTexture"): return os.path.join(os.path.dirname(path), l.split(None, 1)[1].strip())

for n in names:
    bpy.ops.wm.open_mainfile(filepath=f"{HERE}/{n}_mpfb_full.blend")
    h = bpy.data.objects[n + "_MPFB"]; info = json.loads(h["ep_info"])
    m = bpy.data.materials.new("skin"); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(mhmat_tex(f"{USR}/skins/{info['skin']}/{info['skin']}.mhmat"))
    nt.links.new(t.outputs[0], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = 0.55
    h.data.materials.clear(); h.data.materials.append(m)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 600; sc.render.resolution_y = 700
    sc.view_settings.view_transform = "AgX"
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.52, 0.55, 1)
    l = bpy.data.lights.new("K", "SUN"); l.energy = 3; lo = bpy.data.objects.new("K", l); sc.collection.objects.link(lo); lo.rotation_euler = (math.radians(55), 0, math.radians(-30))
    gi = h.vertex_groups["joint-head"].index
    ps = [h.matrix_world @ v.co for v in h.data.vertices if any(g.group == gi for g in v.groups)]
    hc = sum(ps, Vector()) / len(ps) + Vector((0, 0, 0.06))
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 85
    for tag, yaw in (("front", 0), ("q", 35), ("side", 90)):
        y = math.radians(yaw); d = Vector((math.sin(y), -math.cos(y), 0.05))
        cam.location = hc + d * 1.0; cam.rotation_euler = (hc - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = f"{out}/{n}_{tag}.png"; bpy.ops.render.render(write_still=True)
