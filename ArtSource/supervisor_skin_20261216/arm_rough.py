# 반장(supervisor_v2) 팔·손 겉면 울퉁불퉁함 측정 + 회색 재질 확대 사진(2026-12-16)
# 사용: blender -b --factory-startup --python arm_rough.py -- <fbx> <출력폴더>
import bpy, sys, os, math, json
import bmesh
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
fbx, out = argv[0], argv[1]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
res = {}
ARM = ("ForeArm", "Hand", "Index", "Middle", "Ring", "Pinky", "Thumb")
for o in meshes:
    me = o.data
    gname = {g.index: g.name for g in o.vertex_groups}
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
    # 같은 자리 정점 묶기(UV 이음새로 갈라진 정점)
    key = {}
    for v in bm.verts:
        k = (round(v.co.x / 0.0005), round(v.co.y / 0.0005), round(v.co.z / 0.0005))
        key.setdefault(k, []).append(v.index)
    rep = {}
    for k, l in key.items():
        for i in l: rep[i] = l[0]
    nb = {}
    for e in bm.edges:
        a, b = rep[e.verts[0].index], rep[e.verts[1].index]
        if a == b: continue
        nb.setdefault(a, set()).add(b); nb.setdefault(b, set()).add(a)
    arm, other = [], []
    sc = o.matrix_world.to_scale().x
    for v in me.vertices:
        if rep[v.index] != v.index or v.index not in nb: continue
        best, bw = None, 0
        for g in v.groups:
            if g.weight > bw: bw, best = g.weight, gname.get(g.group, "")
        c = Vector((0, 0, 0))
        for j in nb[v.index]: c += me.vertices[j].co
        c /= len(nb[v.index])
        d = abs((v.co - c).dot(v.normal)) * sc * 1000.0  # mm
        (arm if best and any(s in best for s in ARM) else other).append(d)
    def st(a):
        a = sorted(a)
        return {"n": len(a), "mean": round(sum(a) / max(1, len(a)), 3), "p90": round(a[int(len(a) * 0.9)] if a else 0, 3)}
    res[o.name] = {"verts": len(me.vertices), "arm": st(arm), "other": st(other)}
    bm.free()
print("ROUGH", json.dumps(res, ensure_ascii=False))
json.dump(res, open(os.path.join(out, "arm_rough.json"), "w"), ensure_ascii=False, indent=1)

# 회색 무광 재질 + 옆 빛으로 오른팔 확대
mat = bpy.data.materials.new("grey"); mat.use_nodes = True
mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.6, 0.6, 0.6, 1)
mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.6
for o in meshes:
    o.data.materials.clear(); o.data.materials.append(mat)
arm_obj = None
for o in bpy.context.scene.objects:
    if o.type == 'ARMATURE': arm_obj = o
def bone_head(name):
    for b in arm_obj.data.bones:
        if b.name.endswith(name): return arm_obj.matrix_world @ b.head_local
    return None
fa = bone_head("RightForeArm") or bone_head("RightForeArm".lower())
hd = bone_head("RightHand")
tgt = (fa + hd) * 0.5 if fa and hd else Vector((0.4, 0, 1.2))
sun = bpy.data.lights.new("s", 'SUN'); sun.energy = 4.0
so = bpy.data.objects.new("s", sun); bpy.context.scene.collection.objects.link(so)
so.rotation_euler = (math.radians(60), 0, math.radians(110))
cam = bpy.data.cameras.new("c"); cam.lens = 85
co = bpy.data.objects.new("c", cam); bpy.context.scene.collection.objects.link(co)
bpy.context.scene.camera = co
sc = bpy.context.scene
sc.render.engine = 'BLENDER_EEVEE_NEXT' if hasattr(bpy.types, 'EEVEE_NEXT') or 'BLENDER_EEVEE_NEXT' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE'
sc.render.resolution_x = sc.render.resolution_y = 700
sc.world = bpy.data.worlds.new("w"); sc.world.color = (0.05, 0.05, 0.05)
for i, (dx, dy, dz) in enumerate([(0, -0.9, 0.1), (0.9, 0, 0.1), (0, 0.9, 0.1)]):
    co.location = tgt + Vector((dx, dy, dz))
    d = tgt - co.location
    co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(out, f"arm_{i}.png")
    bpy.ops.render.render(write_still=True)
print("DONE", tgt)
