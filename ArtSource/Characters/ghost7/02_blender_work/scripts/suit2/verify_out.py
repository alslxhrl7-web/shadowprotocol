# 내보낸 FBX 검증: 뼈대(쉼 자세) 원본과 비교, 새 텍스처만으로 LOD0/1/2 렌더
import bpy, sys, os, math
import numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--')+1:]; ORIG, NEW, TEX, OUTPNG = a
def load(p):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=p)
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    bones = {b.name: np.array(arm.matrix_world @ b.matrix_local) for b in arm.data.bones}
    meshes = {o.name: (len(o.data.vertices), len(o.data.polygons), [g.name for g in o.vertex_groups], [m.name for m in o.data.materials]) for o in bpy.context.scene.objects if o.type == 'MESH'}
    return bones, meshes
b0, m0 = load(ORIG); b1, m1 = load(NEW)
dmax = max(np.abs(b0[k] - b1[k]).max() for k in b0)
print("VERIFY bones", len(b0), len(b1), "same names", set(b0) == set(b1), "max matrix diff", round(float(dmax), 6))
for k in m0: print("VERIFY mesh", k, m0[k][:2], m1.get(k, (None,))[:2], "groups same", m0[k][2] == m1.get(k, (0,0,None))[2], "mats", m1.get(k, (0,0,0,None))[3])
sc = bpy.context.scene
img = lambda n, lin=False: (lambda im: (setattr(im.colorspace_settings, "name", "Non-Color") if lin else None, im)[1])(bpy.data.images.load(os.path.join(TEX, n)))
IB, IN, IO = img("ghost7_base_color.png"), img("ghost7_normal.png", True), img("ghost7_orm.png", True)
mat = bpy.data.materials.new("v"); mat.use_nodes = True; nt = mat.node_tree; p = nt.nodes["Principled BSDF"]
tb = nt.nodes.new('ShaderNodeTexImage'); tb.image = IB; nt.links.new(tb.outputs[0], p.inputs['Base Color'])
to = nt.nodes.new('ShaderNodeTexImage'); to.image = IO; sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(to.outputs[0], sp.inputs[0]); nt.links.new(sp.outputs[1], p.inputs['Roughness']); nt.links.new(sp.outputs[2], p.inputs['Metallic'])
tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = IN; nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])
arm = next(o for o in sc.objects if o.type == 'ARMATURE')
objs = {}
for o in sc.objects:
    if o.type == 'MESH':
        o.data.materials.clear(); o.data.materials.append(mat); objs[o.name] = o
# LOD별로 옆으로 복제: 아마추어 통째로 복제
for i, off in ((0, -0.9), (1, 0.0), (2, 0.9)):
    pass
for o in sc.objects:
    if o.type == 'MESH':
        lod = int(o.name[-1]); o.hide_render = False
        # 메시 평가 결과를 새 오브젝트로 굳혀 x로 옮김
dg = bpy.context.evaluated_depsgraph_get()
for o in list(objs.values()):
    lod = int(o.name[-1]); e = o.evaluated_get(dg); me = bpy.data.meshes.new_from_object(e)
    n = bpy.data.objects.new(o.name + "_baked", me); sc.collection.objects.link(n); n.matrix_world = o.matrix_world.copy()
    me.transform(o.matrix_world); n.matrix_world = __import__("mathutils").Matrix.Identity(4)
    me.transform(__import__("mathutils").Matrix.Translation(((lod - 1) * 0.95, 0, 0)))
    o.hide_render = True
arm.hide_render = True
c = bpy.data.cameras.new("cam"); c.lens = 50; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
cam.location = Vector((0.6, -5.2, 1.3)); cam.rotation_euler = (Vector((0, 0, 0.95)) - cam.location).to_track_quat('-Z','Y').to_euler()
for nm_, loc, en in (("key",(2.6,-3.0,3.0),260),("fill",(-3.0,-2.2,1.6),60),("rim",(-1.2,3.2,2.6),380)):
    L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 2.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
    lo.rotation_euler = (Vector((0,0,1.1)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.18,0.19,0.21,1)
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 1500, 1000
try: sc.view_settings.view_transform = 'AgX'
except TypeError: pass
sc.render.filepath = OUTPNG; bpy.ops.render.render(write_still=True)
