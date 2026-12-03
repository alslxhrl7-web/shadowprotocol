import bpy, math, mathutils, os
BL = "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe"
ROOT = "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7"
SRC = ROOT + "/01_varco_source"
WORK = ROOT + "/02_blender_work"
REND = ROOT + "/03_renders_final"
EXP = ROOT + "/05_final_export"
TARGET_H = 1.80
BONES = ["Root","Hips","Spine","Spine1","Spine2","Neck","Head","LeftShoulder","LeftArm","LeftForeArm","LeftHand",
         "RightShoulder","RightArm","RightForeArm","RightHand","LeftUpLeg","LeftLeg","LeftFoot","LeftToeBase",
         "RightUpLeg","RightLeg","RightFoot","RightToeBase"]
CLIPS = [("run","Run"),("crouch_forward_walk","CrouchWalk"),("forward_roll","Roll"),("jump_stab_land","JumpStab")]

def fcurves_of(action, slot=None):
    try:
        return list(action.fcurves)
    except AttributeError:
        out=[]
        for l in action.layers:
            for s in l.strips:
                for cb in s.channelbags:
                    if slot is None or cb.slot == slot:
                        out += list(cb.fcurves)
        return out

def setup_render(scene, res=(1200,1500), samples=96, world_gray=0.22):
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    dev = 'CPU'
    for t in ('OPTIX','CUDA'):
        try:
            prefs.compute_device_type = t
            prefs.get_devices()
            if any(d.type == t for d in prefs.devices):
                for d in prefs.devices: d.use = (d.type == t)
                dev = 'GPU'; break
        except Exception:
            pass
    scene.cycles.device = dev
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    try: scene.view_settings.view_transform = 'AgX'
    except TypeError: pass
    scene.view_settings.look = 'None'
    w = bpy.data.worlds.new("neutral"); scene.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs[0].default_value = (world_gray, world_gray, world_gray, 1)
    bg.inputs[1].default_value = 1.0
    def area(name, loc, energy, size, target=(0,0,1.0)):
        L = bpy.data.lights.new(name, 'AREA'); L.energy = energy; L.size = size
        o = bpy.data.objects.new(name, L); scene.collection.objects.link(o)
        o.location = loc
        d = mathutils.Vector(target) - mathutils.Vector(loc)
        o.rotation_euler = d.to_track_quat('-Z','Y').to_euler()
        return o
    area("key", (2.5,-3.0,3.2), 260, 2.5)
    area("fill", (-3.0,-2.0,1.8), 90, 3.0)
    area("rim", (0.5,3.5,2.8), 220, 2.0)
    # ground plane (neutral)
    me = bpy.data.meshes.new("ground")
    import bmesh
    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=20); bm.to_mesh(me); bm.free()
    g = bpy.data.objects.new("ground", me); scene.collection.objects.link(g)
    m = bpy.data.materials.new("ground_mat"); m.use_nodes = True
    p = next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    p.inputs['Base Color'].default_value = (0.35,0.35,0.35,1); p.inputs['Roughness'].default_value = 0.8
    me.materials.append(m)
    return g

def add_camera(scene, loc, target, lens=50, name="cam"):
    c = bpy.data.cameras.new(name); c.lens = lens
    o = bpy.data.objects.new(name, c); scene.collection.objects.link(o)
    o.location = loc
    d = mathutils.Vector(target) - mathutils.Vector(loc)
    o.rotation_euler = d.to_track_quat('-Z','Y').to_euler()
    scene.camera = o
    return o

# fixed front-3/4 camera used for before/after (character faces -Y, its left is +X)
CAM34 = dict(loc=(2.55,-4.35,1.45), target=(0.0,0.0,0.92), lens=50)

def wire_material(mat, base_img, nrm_img, orm_img, emission_mask_img=None):
    """Principled: base, normal(OpenGL), ORM (R=AO unused in Blender, G=rough, B=metal)."""
    nt = mat.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial'); out.location=(600,0)
    p = nt.nodes.new('ShaderNodeBsdfPrincipled'); p.location=(250,0)
    nt.links.new(p.outputs[0], out.inputs[0])
    tb = nt.nodes.new('ShaderNodeTexImage'); tb.image = base_img; tb.location=(-400,300)
    nt.links.new(tb.outputs['Color'], p.inputs['Base Color'])
    to = nt.nodes.new('ShaderNodeTexImage'); to.image = orm_img; to.location=(-400,0)
    orm_img.colorspace_settings.name = 'Non-Color'
    sep = nt.nodes.new('ShaderNodeSeparateColor'); sep.location=(-100,0)
    nt.links.new(to.outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], p.inputs['Roughness'])
    nt.links.new(sep.outputs[2], p.inputs['Metallic'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = nrm_img; tn.location=(-400,-300)
    nrm_img.colorspace_settings.name = 'Non-Color'
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.location=(-100,-300)
    nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs[0], p.inputs['Normal'])
    return p
