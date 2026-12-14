# 사물함: Unity FBX를 그대로 불러 위치·면 법선·AO를 굽는다(옛 텍스처는 쓰지 않음)
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index("--") + 1:]; FBX, OUT = a[0], a[1]; RES = 2048
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
bpy.ops.import_scene.fbx(filepath=FBX)
o = [x for x in bpy.data.objects if x.type == "MESH"][0]
bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
co = np.array([v.co[:] for v in o.data.vertices]); print("##BOUNDS", co.min(0).round(4), co.max(0).round(4), len(o.data.polygons), [u.name for u in o.data.uv_layers])
mat = bpy.data.materials.new("bk"); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
o.data.materials.clear(); o.data.materials.append(mat)
out = nt.nodes.new("ShaderNodeOutputMaterial"); em = nt.nodes.new("ShaderNodeEmission"); nt.links.new(em.outputs[0], out.inputs[0])
geo = nt.nodes.new("ShaderNodeNewGeometry"); vm = nt.nodes.new("ShaderNodeVectorMath"); vm.operation = "MULTIPLY_ADD"
tn = nt.nodes.new("ShaderNodeTexImage"); nt.nodes.active = tn
sc.render.engine = "CYCLES"; sc.cycles.samples = 1; sc.render.bake.margin = 0
def bake(name, sock, mul, add):
    img = bpy.data.images.new(name, RES, RES, alpha=True, float_buffer=True); img.colorspace_settings.name = "Non-Color"
    px = np.zeros((RES, RES, 4), np.float32); img.pixels.foreach_set(px.ravel())
    tn.image = img
    for l in list(vm.inputs[0].links): nt.links.remove(l)
    nt.links.new(geo.outputs[sock], vm.inputs[0]); vm.inputs[1].default_value = (mul,) * 3; vm.inputs[2].default_value = (add,) * 3
    nt.links.new(vm.outputs[0], em.inputs[0])
    bpy.ops.object.bake(type="EMIT", margin=0, use_clear=True)
    img.pixels.foreach_get(px.ravel()); np.save(f"{OUT}/{name}.npy", px); print("##", name, px[..., 3].mean())
bake("pos", "Position", 0.25, 0.5); bake("nrm", "True Normal", 0.5, 0.5)
# AO: 흰 확산 재질, 바닥 판을 놓아 바닥 쪽 그늘도 받는다
nt.nodes.remove(em); bs = nt.nodes.new("ShaderNodeBsdfDiffuse"); nt.links.new(bs.outputs[0], out.inputs[0])
sc.cycles.samples = 96
img = bpy.data.images.new("ao", RES, RES, alpha=True, float_buffer=True); img.colorspace_settings.name = "Non-Color"; tn.image = img
bpy.ops.object.bake(type="AO", margin=0, use_clear=True)
px = np.zeros((RES, RES, 4), np.float32); img.pixels.foreach_get(px.ravel()); np.save(f"{OUT}/ao.npy", px); print("##ao", px[..., 0].mean())
