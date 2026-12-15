import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
for name in NAMES:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{SRC}/{name}_rig.fbx")
    m = bpy.data.materials[0]; nt = m.node_tree
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE" and n.image.name.startswith("base"))
    em = nt.nodes.new("ShaderNodeEmission"); out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
    nt.links.new(tex.outputs[0], em.inputs[0]); nt.links.new(em.outputs[0], out.inputs[0])
    cam = setup_render((1000, 1000))
    bpy.data.objects["Floor"].hide_render = True
    shoot(cam, (0, 0, 0.9), 0.5, 0, 0, f"{CAP}/raw/{name}_face_unlit.png", lens=85)
    shoot(cam, (0, 0, 0.9), 0.5, 55, 0, f"{CAP}/raw/{name}_face_unlit_side.png", lens=85)
