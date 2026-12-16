# 인물 모델 점검(2026-12-16): 숫자 점검 + 4방향 사진. 사용: blender -b --factory-startup --python audit_char.py -- <fbx> <텍스처폴더> <이름>
import bpy, bmesh, sys, os, json, math, glob
import numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
FBX, TEXDIR, NAME = a[0], a[1], a[2]
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "out")
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
R = {"name": NAME, "meshes": [], "bones": len(arm.data.bones) if arm else 0}
allz = []
for o in meshes:
    me = o.data; M = o.matrix_world
    bm = bmesh.new(); bm.from_mesh(me); bm.transform(M)
    tris = sum(len(f.verts) - 2 for f in bm.faces)
    nonman = sum(1 for e in bm.edges if not e.is_manifold)
    boundary = sum(1 for e in bm.edges if e.is_boundary)
    # 떨어진 조각
    bm.verts.ensure_lookup_table(); seen = set(); parts = []
    for v in bm.verts:
        if v.index in seen: continue
        st = [v]; seen.add(v.index); n = 0
        while st:
            x = st.pop(); n += 1
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen: seen.add(y.index); st.append(y)
        parts.append(n)
    parts.sort(reverse=True)
    tiny = sum(1 for p in parts if p < 12)
    zs = [v.co.z for v in bm.verts]; allz += zs
    # 웨이트
    infl = [len([g for g in v.groups if g.weight > 0.001]) for v in me.vertices]
    sums = [sum(g.weight for g in v.groups) for v in me.vertices]
    unw = sum(1 for s in sums if s < 0.01)
    badsum = sum(1 for s in sums if s > 0.01 and abs(s - 1) > 0.05)
    # UV
    uvo = 0; uvn = 0
    if me.uv_layers.active:
        for l in me.uv_layers.active.data:
            uvn += 1
            if not (-0.001 <= l.uv.x <= 1.001 and -0.001 <= l.uv.y <= 1.001): uvo += 1
    # 모서리 길이 대비 얇은 면(찌그러진 삼각형)
    sliver = 0
    for f in bm.faces:
        if f.calc_area() < 1e-8: sliver += 1
    mats = [m.name for m in me.materials if m]
    R["meshes"].append(dict(obj=o.name, verts=len(me.vertices), tris=tris, nonmanifold_edges=nonman, open_edges=boundary,
        parts=len(parts), tiny_parts=tiny, max_influence=max(infl) if infl else 0, infl_over4=sum(1 for i in infl if i > 4),
        unweighted=unw, weight_sum_off=badsum, uv_out=uvo, uv_loops=uvn, zero_area=sliver, materials=mats))
    bm.free()
R["height"] = round(max(allz) - min(allz), 3) if allz else 0
# 텍스처 붙이기(재질 이름 → 같은 이름이 든 BaseColor 파일)
texs = glob.glob(os.path.join(TEXDIR, "**", "*.png"), recursive=True)
def find(key, kind):
    k = key.lower().replace("_mat", "").replace(".001", "")
    c = [t for t in texs if kind in os.path.basename(t).lower() and k in os.path.basename(t).lower()]
    return min(c, key=len) if c else None
texinfo = {}
for m in bpy.data.materials:
    bc = find(m.name, "basecolor") or find(m.name, "base_color") or find(NAME, "basecolor") or find(NAME, "base_color")
    m.use_nodes = True; nt = m.node_tree
    bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bc and bsdf:
        im = bpy.data.images.load(bc, check_existing=True)
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = im
        nt.links.new(tn.outputs["Color"], bsdf.inputs["Base Color"])
        texinfo[m.name] = dict(file=os.path.basename(bc), size=list(im.size))
R["textures"] = texinfo
# 사진: Workbench 텍스처 색 + 외곽선, 4방향
sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading; sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_cavity = True; sh.cavity_type = 'BOTH'
sc.render.resolution_x = 700; sc.render.resolution_y = 1000; sc.render.film_transparent = False
sc.world = bpy.data.worlds.new("w"); sc.world.color = (0.18, 0.18, 0.2)
mn = Vector((min(v[0] for o in meshes for v in o.bound_box), 0, 0))
lo = min(allz); hi = max(allz); mid = (lo + hi) / 2; h = hi - lo
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = h * 1.08
for tag, ang in (("front", 0), ("side", 90), ("back", 180), ("q34", 40)):
    r = math.radians(ang); d = 4.0
    # 정면: Blender -Y에서 본다(가져온 모델이 -Y를 향함)
    cam.location = (math.sin(r) * d, -math.cos(r) * d, mid)
    cam.rotation_euler = (math.radians(90), 0, r)
    sc.render.filepath = os.path.join(OUT, f"{NAME}_{tag}.png")
    bpy.ops.render.render(write_still=True)
# 얼굴 가까이(머리 높이)
head = arm.data.bones.get("Head") if arm else None
if head:
    hz = (arm.matrix_world @ head.head_local).z
    cam.data.ortho_scale = 0.45
    for tag, ang in (("face", 0), ("faceside", 90)):
        r = math.radians(ang); cam.location = (math.sin(r) * 3, -math.cos(r) * 3, hz + 0.08); cam.rotation_euler = (math.radians(90), 0, r)
        sc.render.resolution_x = 700; sc.render.resolution_y = 700
        sc.render.filepath = os.path.join(OUT, f"{NAME}_{tag}.png"); bpy.ops.render.render(write_still=True)
json.dump(R, open(os.path.join(OUT, f"{NAME}.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("##DONE", NAME)
