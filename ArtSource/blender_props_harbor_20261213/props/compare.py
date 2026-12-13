# 전후 비교 렌더: 왼쪽 원본, 오른쪽 다듬은 것. clay(무재질, 비스듬한 빛) + 텍스처 두 장
import bpy, sys, os, math
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
SRC, NEW, TEXDIR, OUT = a[0], a[1], a[2], a[3]
AZ = float(a[4]) if len(a) > 4 else 35.0

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "BLENDER_EEVEE"
sc.render.resolution_x = 1200; sc.render.resolution_y = 600
sc.view_settings.view_transform = "Standard"
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.3, 0.32, 0.35, 1)
w.node_tree.nodes["Background"].inputs[1].default_value = 0.35

def imp(path, dx):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    o = [x for x in bpy.data.objects if x not in before and x.type == "MESH"][0]
    o.location.x += dx
    if os.environ.get("CMP_FLAT"):
        o.data.shade_flat()
        if hasattr(o.data, "free_normals_split"): pass
        try:
            bpy.context.view_layer.objects.active = o
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
        except Exception as ex: print("[cmp] clear fail", ex)
    return o
o1 = imp(SRC, 0); sz = max(o1.dimensions); o2 = imp(NEW, sz * 1.25)
bpy.context.view_layer.update()
print('[cmp] dims', tuple(o1.dimensions), tuple(o2.dimensions), tuple(o1.scale), tuple(o2.scale), tuple(o2.rotation_euler))

clay = bpy.data.materials.new("clay"); clay.use_nodes = True
b = clay.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (0.55, 0.55, 0.56, 1); b.inputs["Roughness"].default_value = 0.35

def texmat(tag):
    m = bpy.data.materials.new("tex" + tag); m.use_nodes = True
    nt = m.node_tree; bs = nt.nodes["Principled BSDF"]
    def img(fn, nc):
        p = os.path.join(TEXDIR, fn)
        if not os.path.exists(p): return None
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p)
        if nc: n.image.colorspace_settings.name = "Non-Color"
        return n
    bc = img("base_color.png", False)
    if bc: nt.links.new(bc.outputs[0], bs.inputs["Base Color"])
    fns = [f for f in os.listdir(TEXDIR) if f.endswith("normal.png")]
    if fns:
        nn = img(fns[0], True); nm = nt.nodes.new("ShaderNodeNormalMap")
        nt.links.new(nn.outputs[0], nm.inputs[1]); nt.links.new(nm.outputs[0], bs.inputs["Normal"])
    bs.inputs["Roughness"].default_value = 0.45
    return m

sun = bpy.data.lights.new("sun", "SUN"); sun.energy = 4.0
so = bpy.data.objects.new("sun", sun); sc.collection.objects.link(so)
so.rotation_euler = (math.radians(62), 0, math.radians(AZ - 55))
cam = bpy.data.cameras.new("cam"); cam.type = "ORTHO"
co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); sc.camera = co
pts = [o.matrix_world @ Vector(c) for o in (o1, o2) for c in o.bound_box]
mn = Vector([min(p[i] for p in pts) for i in range(3)]); mx = Vector([max(p[i] for p in pts) for i in range(3)])
c = (mn + mx) / 2; r = (mx - mn).length / 2
d = Vector((math.sin(math.radians(AZ)) * 0.9, -math.cos(math.radians(AZ)) * 0.9, 0.38)).normalized()
co.location = c + d * r * 4.0
cam.ortho_scale = (mx - mn).x * 1.15 + 0.2
co.rotation_euler = (c - co.location).to_track_quat("-Z", "Y").to_euler()
texdir_new = a[5] if len(a) > 5 else TEXDIR
for tag, mats in (("clay", (clay, clay)), ("tex", None)):
    if mats is None:
        m1 = texmat("a")
        TEXDIR_SAVE = TEXDIR
        TEXDIR = texdir_new; m2 = texmat("b"); TEXDIR = TEXDIR_SAVE
        mats = (m1, m2)
    for o, m in zip((o1, o2), mats):
        o.data.materials.clear(); o.data.materials.append(m)
    sc.render.filepath = OUT + "_" + tag + ".png"
    bpy.ops.render.render(write_still=True)
