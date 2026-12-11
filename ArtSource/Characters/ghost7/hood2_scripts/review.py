import bpy, sys, os, math
from mathutils import Vector
a = sys.argv[sys.argv.index('--')+1:]; FBX, BTEX, HTEX, OUT = a[:4]; OPTS = a[4:]
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])), ".."))
from poses import *
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX); sc = bpy.context.scene
arm = next(o for o in sc.objects if o.type == 'ARMATURE'); r = Rig(arm)
for o in sc.objects:
    if o.type == 'MESH': o.hide_render = "LOD0" not in o.name
def mk(name, tex, pre):
    img = lambda n, lin=False: (lambda im: (setattr(im.colorspace_settings, "name", "Non-Color") if lin else None, im)[1])(bpy.data.images.load(os.path.join(tex, pre + n)))
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; p = nt.nodes["Principled BSDF"]
    tb = nt.nodes.new('ShaderNodeTexImage'); tb.image = img("base_color.png"); nt.links.new(tb.outputs[0], p.inputs['Base Color'])
    to = nt.nodes.new('ShaderNodeTexImage'); to.image = img("orm.png", True); sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(to.outputs[0], sp.inputs[0]); nt.links.new(sp.outputs[1], p.inputs['Roughness']); nt.links.new(sp.outputs[2], p.inputs['Metallic'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img("normal.png", True); nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])
    # 청록 발광(Unity와 같게 기본색 청록에서)
    sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(tb.outputs[0], sep.inputs[0])
    mth = nt.nodes.new('ShaderNodeMath'); mth.operation = 'SUBTRACT'; nt.links.new(sep.outputs[2], mth.inputs[0]); nt.links.new(sep.outputs[0], mth.inputs[1])
    mm = nt.nodes.new('ShaderNodeMath'); mm.operation = 'MULTIPLY'; mm.use_clamp = True; nt.links.new(mth.outputs[0], mm.inputs[0]); mm.inputs[1].default_value = 3.0
    nt.links.new(tb.outputs[0], p.inputs['Emission Color']); nt.links.new(mm.outputs[0], p.inputs['Emission Strength'])
    return m
mb = mk("b", BTEX, "ghost7_"); mh = mk("h", HTEX, "ghost7_head_")
for o in sc.objects:
    if o.type == 'MESH':
        for i, s in enumerate(o.material_slots):
            o.material_slots[i].material = mh if (s.material and "head" in s.material.name) else mb
c = bpy.data.cameras.new("cam"); c.lens = 70; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
for nm_, loc, en in (("key",(1.6,-2.2,2.4),300),("fill",(-2.0,-1.6,1.7),90),("rim",(-0.6,2.2,2.2),320)):
    L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 1.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
    lo.rotation_euler = (Vector((0,0,1.6)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.16,0.17,0.19,1)
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = sc.render.resolution_y = 600
try: sc.view_settings.view_transform = 'AgX'
except TypeError: pass
def yaw(S, t=1): s = 1 if S=="L" else -1; r.rot("Neck", UP, 26*s*t); r.rot("Head", UP, 39*s*t)
def nod(t=1): r.rot("Neck", OUT_L, -16*t); r.rot("Head", OUT_L, -26*t)
def up(t=1): r.rot("Neck", OUT_L, 12*t); r.rot("Head", OUT_L, 20*t)
def tilt(S, t=1): s = 1 if S=="L" else -1; r.rot("Neck", FWD, -12*s*t); r.rot("Head", FWD, -18*s*t)
shots = [("front", None, (0,-1.0,1.66),(0,0,1.64)), ("q_left", None, (0.7,-0.75,1.68),(0,-0.02,1.64)), ("side", None, (1.0,0.0,1.66),(0,0,1.62)), ("back", None, (0.35,1.0,1.7),(0,0,1.58)),
         ("yawL", lambda: yaw("L"), (0.35,-1.0,1.66),(0,0,1.62)), ("yawR", lambda: yaw("R"), (-0.35,-1.0,1.66),(0,0,1.62)), ("nod", nod, (0.55,-0.9,1.72),(0,0,1.62)), ("up", up, (0.3,-1.0,1.55),(0,0,1.64)),
         ("up_side", up, (1.0,-0.25,1.6),(0,0,1.6)), ("lookdownL", lambda: (yaw("L",0.8), nod(0.6)), (0.6,-0.9,1.62),(0,0,1.6)), ("back_yawL", lambda: yaw("L"), (-0.45,0.95,1.7),(0,0,1.6)), ("full", None, (0.7,-2.4,1.25),(0,0,1.2))]
os.makedirs(OUT, exist_ok=True)
for nm_, fn, loc, tgt in shots:
    r.reset()
    if fn: fn()
    cam.location = Vector(loc); cam.rotation_euler = (Vector(tgt) - cam.location).to_track_quat('-Z','Y').to_euler()
    sc.render.filepath = os.path.join(OUT, nm_ + ".png"); bpy.ops.render.render(write_still=True)
