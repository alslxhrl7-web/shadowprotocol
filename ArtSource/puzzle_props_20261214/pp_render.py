# -*- coding: utf-8 -*-
"""Preview renders (front / three-quarter / close-up) of each puzzle prop.

    blender -b --factory-startup --python pp_render.py -- [model ...] [--res 800] [--samples 48]
"""
import bpy, sys, os, math
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pp_common as C

TINT = [(0.10, 0.35, 1.0), (1.0, 0.12, 0.10), (0.12, 0.85, 0.25), (1.0, 0.82, 0.10)]   # blue red green yellow
# (target V xyz, distance) for front, 3/4, close ; 3/4 direction given as V-space offset direction
VIEWS = {
    'puzzle_keypad': [((0, 0, 0), (0, 0, 1), 0.95), ((0, 0, 0), (0.75, 0.35, 1), 0.95), ((-.01, -.07, .02), (0.5, 0.45, 1), 0.42)],
    'puzzle_breaker': [((-.05, .04, .1), (0.05, 0, 1), 2.1), ((-.03, .04, .15), (0.95, 0.3, 1), 2.1), ((.02, .12, .04), (0.45, 0.3, 1), 0.95)],
    'puzzle_note_paper': [((0, 0, 0), (0, 0, 1), 0.46), ((0, 0, 0), (0.8, -0.35, 1), 0.46), ((.02, -.04, 0), (0.6, -0.6, 1), 0.24)],
    'puzzle_note_clipboard': [((0, 0, 0), (0, 0, 1), 0.70), ((0, 0, 0), (0.8, 0.4, 1), 0.70), ((0, .09, 0), (0.5, 0.7, 1), 0.30)],
    'puzzle_whiteboard': [((0, -.02, 0), (0, 0, 1), 2.6), ((0, -.02, 0), (0.8, 0.3, 1), 2.6), ((-.08, -.30, .03), (0.4, 0.55, 1), 0.85)],
}
TAGCOL = {'puzzle_note_paper': 0, 'puzzle_note_clipboard': 3, 'puzzle_whiteboard': 2}


def to_b(v):
    return Vector((v[0], -v[2], v[1]))


def add_ao_and_tint(mat, tint=None):
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    link = next((l for l in nt.links if l.to_socket == bsdf.inputs['Base Color']), None)
    if link is None:
        return
    src = link.from_socket
    sep = next(n for n in nt.nodes if n.type == 'SEPARATE_COLOR')
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = 0.85
    nt.links.new(src, mix.inputs['A']); nt.links.new(sep.outputs['Green'], mix.inputs['B'])
    out = mix.outputs['Result']
    if tint:
        m2 = nt.nodes.new('ShaderNodeMix'); m2.data_type = 'RGBA'; m2.blend_type = 'MULTIPLY'
        m2.inputs['Factor'].default_value = 1.0
        nt.links.new(out, m2.inputs['A']); m2.inputs['B'].default_value = (*tint, 1)
        out = m2.outputs['Result']
        bsdf.inputs['Emission Color'].default_value = (*tint, 1)
        bsdf.inputs['Emission Strength'].default_value = 0.25
    nt.links.new(out, bsdf.inputs['Base Color'])


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    res, samples = 800, 48
    models = []
    i = 0
    while i < len(argv):
        if argv[i] == '--res': res = int(argv[i + 1]); i += 2
        elif argv[i] == '--samples': samples = int(argv[i + 1]); i += 2
        else: models.append(argv[i]); i += 1
    os.makedirs(C.RENDER_DIR, exist_ok=True)
    for model in (models or C.MODELS):
        bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, model + '.blend'))
        sc = bpy.context.scene
        objs = [o for o in sc.objects if o.type == 'MESH']
        zmin = min((o.matrix_world @ v.co).y for o in objs for v in o.data.vertices)   # Blender +y = wall side
        zback = max((o.matrix_world @ v.co).y for o in objs for v in o.data.vertices)
        # materials for preview
        done = set()
        for o in objs:
            for si, m in enumerate(o.data.materials):
                tint = None
                if o.name.startswith('Color') and o.name[5:].isdigit():
                    tint = TINT[int(o.name[5:])]
                elif o.name == 'ColorTag':
                    tint = TINT[TAGCOL[model]]
                if tint:
                    m = m.copy(); o.data.materials[si] = m
                    add_ao_and_tint(m, tint)
                elif m.name not in done:
                    done.add(m.name); add_ao_and_tint(m)
        # wall
        bpy.ops.mesh.primitive_plane_add(size=8, location=(0, zback + 0.0005, 0), rotation=(math.radians(90), 0, 0))
        wall = bpy.context.object
        wm = bpy.data.materials.new('Wall'); wm.use_nodes = True
        nt = wm.node_tree; b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 6; nz.inputs['Detail'].default_value = 8
        ramp = nt.nodes.new('ShaderNodeValToRGB')
        ramp.color_ramp.elements[0].color = (0.16, 0.165, 0.17, 1); ramp.color_ramp.elements[1].color = (0.30, 0.30, 0.29, 1)
        nt.links.new(nz.outputs['Fac'], ramp.inputs['Fac']); nt.links.new(ramp.outputs['Color'], b.inputs['Base Color'])
        b.inputs['Roughness'].default_value = 0.85
        bump = nt.nodes.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = 0.15
        nt.links.new(nz.outputs['Fac'], bump.inputs['Height']); nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
        wall.data.materials.append(wm)
        # lights
        def area(loc_v, energy, size, col=(1, 1, 1)):
            ld = bpy.data.lights.new('L', 'AREA'); ld.energy = energy; ld.size = size; ld.color = col
            lo = bpy.data.objects.new('L', ld); sc.collection.objects.link(lo)
            lo.location = to_b(loc_v)
            lo.rotation_euler = (Vector((0, 0, 0)) - Vector(to_b(loc_v))).to_track_quat('-Z', 'Y').to_euler()
        s = VIEWS[model][0][2]
        area((-0.9 * s, 0.9 * s, 1.1 * s), 42 * s * s, 0.8 * s, (1.0, 0.96, 0.9))
        area((1.1 * s, 0.1 * s, 0.8 * s), 14 * s * s, 1.2 * s, (0.85, 0.92, 1.0))
        area((0.0, -0.8 * s, 0.9 * s), 6 * s * s, 1.0 * s)
        world = bpy.data.worlds.new('W'); world.use_nodes = True
        world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.05, 0.055, 0.06, 1)
        sc.world = world
        sc.render.engine = 'CYCLES'
        sc.cycles.samples = samples
        sc.cycles.use_denoising = True
        sc.render.resolution_x = res; sc.render.resolution_y = res
        sc.view_settings.view_transform = 'Standard'
        cd = bpy.data.cameras.new('Cam'); cd.lens = 60
        cam = bpy.data.objects.new('Cam', cd); sc.collection.objects.link(cam); sc.camera = cam
        for vi, (tgt, d, dist) in enumerate(VIEWS[model]):
            t = to_b(tgt); dv = to_b(d).normalized()
            cam.location = t + dv * dist
            cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = os.path.join(C.RENDER_DIR, '%s_%d.png' % (model, vi))
            bpy.ops.render.render(write_still=True)


main()
