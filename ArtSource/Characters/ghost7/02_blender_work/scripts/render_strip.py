# 2026-12-04 7차: 같은 클립의 여러 판(VARCO 원본, 고치기 전, 고친 뒤)을 같은 카메라로 찍은 띠 렌더(Workbench). 줄 = 판, 칸 = 프레임.
# 사용: blender -b --factory-startup --python render_strip.py -- <base.blend> <clip> <side|front|back34> <f0,f1,step> <out.png> <dir1> <dir2> ... [--knife] [--big]
#   --big: 칸을 두 배 크기로 찍는다.
#   --knife: 칼·주먹 손 소품을 RightHand 뼈에 붙이고 바닥(z = 0)을 깐다(칼이 바닥에 묻히는지 본다). 앞 방향은 클립의 진행 방향.
# 카메라는 프레임마다 골반을 따라가고 방향은 첫 폴더 클립의 평균 몸 방향으로 고정한다(판끼리 같은 각도).
import bpy, sys, os, tempfile, numpy as np
from mathutils import Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from check_hands import Rig, heads_now, clip_fwd
a = sys.argv[sys.argv.index('--') + 1:]
KNIFE = "--knife" in a; BIG = "--big" in a; a = [x for x in a if not x.startswith("--")]
base, clip, view, (f0, f1, step), out, dirs = a[0], a[1], a[2], (int(x) for x in a[3].split(",")), a[4], a[5:]
rig = Rig(base); sc = rig.sc
for o in bpy.data.objects:
    if o.type in ('LIGHT', 'CAMERA') or (o.type == 'MESH' and o != rig.o): o.hide_render = True
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'; sh.show_shadows = True; sh.show_object_outline = True
W, H = (600, 760) if BIG else (300, 380)
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
sc.world = bpy.data.worlds.new("bg"); sc.world.color = (0.18, 0.19, 0.21)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 62
tmp = os.path.join(tempfile.mkdtemp(), "t.png"); sc.render.filepath = tmp
props = []
if KNIFE:
    import bmesh
    from common import EXP, hand_r_mask
    if "ghost7_part" in rig.o.data.attributes:   # 작업본이면 이완 오른손을 지우고 주먹 손 소품도 붙인다(게임에서 찌를 때와 같은 모습)
        bm = bmesh.new(); bm.from_mesh(rig.o.data); bm.verts.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.verts[i] for i in np.nonzero(hand_r_mask(rig.o.data))[0]], context='VERTS'); bm.to_mesh(rig.o.data); bm.free()
        props = ["fist_R"]
    old = set(bpy.data.objects)
    for k in props + ["knife"]: bpy.ops.import_scene.fbx(filepath=f"{EXP}/ghost7_prop_{k}.fbx")
    new = [o for o in bpy.data.objects if o not in old]; props = [o for o in new if o.type == 'EMPTY']
    for o in new: o.hide_render = o.type == 'MESH' and "_LOD0" not in o.name
    bpy.ops.mesh.primitive_plane_add(size=40); bpy.context.object.color = (0.3, 0.3, 0.32, 1)
acts = [rig.import_clip(f"{d}/ghost7@{clip}.fbx") for d in dirs]
rig.use(acts[0]); fw = clip_fwd(rig, f0, f1)
if KNIFE:   # 찌르기는 몸이 돌아 평균 몸 방향이 옆을 본다 → 클립 전체의 진행 방향을 앞으로 삼는다
    r = [int(x) for x in acts[0].frame_range]; sc.frame_set(r[1]); fw = heads_now(rig.arm)["Hips"]; sc.frame_set(r[0]); fw = fw - heads_now(rig.arm)["Hips"]; fw.z = 0; fw.normalize()
left = Vector((0, 0, 1)).cross(fw).normalized(); up = Vector((0, 0, 1))
eye = {"side": left * 3.0 + up * 0.15, "front": fw * 3.0 + up * 0.15, "back34": (-fw + left * 0.45).normalized() * 3.0 + up * 1.3}[view]
rows = []
for act in acts:
    rig.use(act); tiles = []
    for f in range(f0, f1 + 1, step):
        sc.frame_set(f); h = heads_now(rig.arm)
        for o in props: o.matrix_world = rig.arm.matrix_world @ rig.arm.pose.bones["RightHand"].matrix
        if props: bpy.context.view_layer.update(); bpy.data.objects["Plane"].location = (h["Hips"].x, h["Hips"].y, 0)
        c = (h["Hips"] + h["Head"]) * 0.5; c.z -= 0.08
        cam.location = c + eye; cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(tmp); tiles.append(np.array(im.pixels[:]).reshape(H, W, 4)); bpy.data.images.remove(im)
    rows.append(np.concatenate(tiles, axis=1))
img = np.concatenate(rows[::-1], axis=0)
im = bpy.data.images.new("grid", img.shape[1], img.shape[0], alpha=True)
im.pixels = img.ravel().tolist(); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
print("RENDERED", out)
