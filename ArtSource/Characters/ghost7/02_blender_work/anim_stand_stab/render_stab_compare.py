# 서서 찌르기 클립 렌더(전후 비교용, 같은 단계끼리) — Blender 5.2 헤드리스
# 사용: blender -b --factory-startup --python render_stab_compare.py -- <클립 fbx> <출력 폴더> <접두사> <프레임,프레임,...> <단계이름,...>
# 경비 자리: 주인공 발밑 기준 앞 0.68m(CombatSettings.backStabStandDistance) — 큰 경비 몸통(폭 0.52, 두께 0.40, 키 1.90) 상자와 머리 공.
# FBX를 들여오면 첫 키가 1프레임이 된다 → 클립 프레임 f는 Blender f+1.
import bpy, sys, os, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUTDIR, PRE = argv[0], argv[1], argv[2]
FRAMES = [int(x) for x in argv[3].split(",")]
NAMES = argv[4].split(",")
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
scn = bpy.context.scene
os.makedirs(OUTDIR, exist_ok=True)

def mat(name, rgb):
    m = bpy.data.materials.new(name); m.diffuse_color = (*rgb, 1); return m
GY = -0.68
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, GY - 0.02, 0.68))
legs = bpy.context.active_object; legs.scale = (0.40, 0.30, 1.36); legs.data.materials.append(mat("g", (0.35, 0.38, 0.45)))
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, GY, 1.36))
torso = bpy.context.active_object; torso.scale = (0.52, 0.40, 0.62); torso.data.materials.append(mat("g2", (0.30, 0.33, 0.40)))
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.13, location=(0, GY + 0.02, 1.80))
head = bpy.context.active_object; head.data.materials.append(mat("g3", (0.30, 0.33, 0.40)))
bpy.ops.mesh.primitive_plane_add(size=5, location=(0, 0, 0))
floor = bpy.context.active_object
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); cam.data.lens = 40
scn.collection.objects.link(cam); scn.camera = cam
scn.render.engine = 'BLENDER_WORKBENCH'
sh = scn.display.shading
sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_shadows = True; sh.show_cavity = True
scn.render.resolution_x, scn.render.resolution_y = 560, 640
for o in bpy.data.objects:
    if o.type == 'MESH' and o.parent == arm or (o.type == 'MESH' and o.name.startswith("ghost7")):
        o.data.materials.clear(); o.data.materials.append(mat("hero", (0.75, 0.62, 0.45)))
look = Vector((0, -0.30, 0.95))
VIEWS = {"side": Vector((-3.2, -0.35, 1.05)), "backR": Vector((-2.2, 2.4, 1.6))}
for vn, pos in VIEWS.items():
    cam.location = pos
    cam.rotation_euler = (look - pos).to_track_quat('-Z', 'Y').to_euler()
    for f, nm in zip(FRAMES, NAMES):
        scn.frame_set(f + 1)
        scn.render.filepath = os.path.join(OUTDIR, f"{PRE}_{vn}_{nm}_f{f:02d}.png")
        bpy.ops.render.render(write_still=True)
for f in FRAMES:
    scn.frame_set(f + 1)
    g = lambda n: tuple(round(v, 3) for v in (arm.matrix_world @ arm.pose.bones[n].head))
    print(f"POS f{f} 골반={g('Hips')} 오른손목={g('RightHand')} 왼손목={g('LeftHand')} 머리={g('Head')}")
print("RENDERED", OUTDIR)
