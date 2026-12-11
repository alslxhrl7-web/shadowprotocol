# 실내 소품 묶음 (2026-12-11, 사용자 "실내 소품 다듬기")
# 실행: blender -b --factory-startup -P make_interior_props.py -- <출력 fbx> [<미리보기 png>]
# 규칙: 미터 단위, 앞면 = -Y, 벽에 붙는 뒷면 = y 0, 바닥 소품의 아래 = z 0.
#       모서리는 Bevel(harden normals)로 둥글려 빛을 받게 한다(유니티 기본 상자가 싸 보이던 원인).
#       재질은 이름만 정하고, 유니티 쪽(ShadowProtocolScenePolishInterior)이 이름으로 HDRP 재질을 붙인다.
import bpy, bmesh, math, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "interior_props.fbx"
PREVIEW = argv[1] if len(argv) > 1 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

MAT_COLORS = {
    "Red": (0.55, 0.03, 0.02, 1), "Rubber": (0.02, 0.02, 0.02, 1), "Chrome": (0.8, 0.8, 0.8, 1),
    "Steel": (0.35, 0.36, 0.38, 1), "WhitePlastic": (0.75, 0.75, 0.72, 1), "GreyPlastic": (0.22, 0.23, 0.24, 1),
    "DarkPlastic": (0.04, 0.04, 0.045, 1), "BlueWater": (0.3, 0.55, 0.8, 0.5), "PaintGrey": (0.32, 0.34, 0.35, 1),
    "PaintBeige": (0.55, 0.53, 0.47, 1), "DoorPaint": (0.17, 0.22, 0.27, 1), "FramePaint": (0.10, 0.11, 0.12, 1),
    "Glass": (0.6, 0.7, 0.75, 0.2), "Aluminium": (0.6, 0.61, 0.62, 1), "Wood": (0.35, 0.22, 0.12, 1),
    "Cardboard": (0.42, 0.30, 0.18, 1), "LabelWhite": (0.85, 0.85, 0.82, 1), "ClockFace": (1, 1, 1, 1),
    "WhiteboardFace": (1, 1, 1, 1), "CorkFace": (0.5, 0.35, 0.2, 1), "LedGreen": (0.1, 1, 0.2, 1),
    "CableBlue": (0.05, 0.2, 0.6, 1), "CableYellow": (0.7, 0.55, 0.05, 1), "CableGrey": (0.3, 0.3, 0.3, 1), "CableRed": (0.6, 0.05, 0.05, 1),
}
mats = {}


def mat(name):
    if name not in mats:
        m = bpy.data.materials.new(name)
        m.diffuse_color = MAT_COLORS.get(name, (0.5, 0.5, 0.5, 1))
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = m.diffuse_color
            bsdf.inputs["Metallic"].default_value = 1.0 if name in ("Chrome", "Steel", "Aluminium") else 0.0
            bsdf.inputs["Roughness"].default_value = 0.25 if name in ("Chrome", "Glass") else 0.55
        mats[name] = m
    return mats[name]


parts = []


def finish(obj, m, bevel=0.006, seg=2, smooth=True):
    obj.data.materials.clear()
    obj.data.materials.append(mat(m))
    if bevel > 0:
        b = obj.modifiers.new("Bevel", "BEVEL")
        b.width = bevel
        b.segments = seg
        b.limit_method = "ANGLE"
        b.angle_limit = math.radians(35)
        b.harden_normals = True
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    parts.append(obj)
    return obj


def box(m, size, loc, bevel=0.006, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    bpy.ops.object.transform_apply(scale=True, rotation=True, location=False)
    return finish(o, m, bevel)


def cyl(m, r, h, loc, verts=32, bevel=0.004, rot=(0, 0, 0), r2=None):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=h, location=loc, rotation=rot)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r2, depth=h, location=loc, rotation=rot)
    o = bpy.context.active_object
    bpy.ops.object.transform_apply(rotation=True)
    return finish(o, m, bevel)


def sphere(m, r, loc, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=r, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, m, 0)


def plane(m, w, h, loc, rot=(math.radians(90), 0, 0)):
    # 기본 평면 UV 0..1 → X축 회전 90°: u = +X(오른쪽), v = +Z(위), 법선 -Y(앞)
    bpy.ops.mesh.primitive_plane_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = (w, h, 1)
    bpy.ops.object.transform_apply(scale=True, rotation=True)
    return finish(o, m, 0, smooth=False)


def tube(m, pts, r, res=10):
    cu = bpy.data.curves.new("tube", "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = r
    cu.bevel_resolution = 3
    sp = cu.splines.new("BEZIER")
    sp.bezier_points.add(len(pts) - 1)
    for bp, p in zip(sp.bezier_points, pts):
        bp.co = p
        bp.handle_left_type = bp.handle_right_type = "AUTO"
    cu.resolution_u = res
    o = bpy.data.objects.new("tube", cu)
    scene.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.convert(target="MESH")
    o = bpy.context.active_object
    return finish(o, m, 0)


def assemble(name):
    """parts를 하나로 합쳐(재질 슬롯 유지) 이름을 붙인다. 원점은 (0,0,0)."""
    global parts
    for o in parts:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        for md in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=md.name)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)  # 원점을 세계 원점으로
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    parts = []
    return o


def disc_uv(o, mname, r, cx, cz):
    """원판(시계 판) 면의 UV를 정면 투영으로"""
    me = o.data
    bm = bmesh.new()
    bm.from_mesh(me)
    uv = bm.loops.layers.uv.verify()
    idx = [i for i, m_ in enumerate(o.data.materials) if m_ and m_.name == mname]
    for f in bm.faces:
        if f.material_index in idx:
            for l in f.loops:
                l[uv].uv = ((l.vert.co.x - cx) / (2 * r) + 0.5, (l.vert.co.z - cz) / (2 * r) + 0.5)
    bm.to_mesh(me)
    bm.free()


objs = []
# ---------------------------------------------------------------- 1. 소화기(받침 포함, 원점 = 바닥 받침 뒤 가운데)
R_ = 0.082
cyl("Red", R_, 0.44, (0, -0.1, 0.22 + 0.02))
sphere("Red", R_, (0, -0.1, 0.46), (1, 1, 0.55))
cyl("Chrome", 0.022, 0.05, (0, -0.1, 0.52))
box("DarkPlastic", (0.05, 0.06, 0.05), (0, -0.1, 0.565), 0.004)
box("Chrome", (0.13, 0.02, 0.012), (0.03, -0.1, 0.6), 0.003, rot=(0, math.radians(-12), 0))   # 손잡이
box("Chrome", (0.11, 0.02, 0.01), (0.025, -0.1, 0.575), 0.003)
box("LabelWhite", (0.1, 0.004, 0.14), (0, -0.1 - R_ + 0.001, 0.28), 0.001)   # 사용법 라벨
tube("Rubber", [(0.02, -0.1, 0.56), (0.09, -0.13, 0.48), (0.1, -0.15, 0.3), (0.085, -0.16, 0.15)], 0.009)
cyl("DarkPlastic", 0.013, 0.07, (0.085, -0.16, 0.12))
cyl("Rubber", R_ + 0.004, 0.025, (0, -0.1, 0.03))
box("Steel", (0.22, 0.02, 0.06), (0, -0.01, 0.35), 0.003)        # 벽 받침 띠
box("Steel", (0.03, 0.1, 0.03), (0, -0.05, 0.33), 0.003)
objs.append(assemble("Extinguisher"))

# ---------------------------------------------------------------- 2. 정수기
box("WhitePlastic", (0.32, 0.32, 0.95), (0, -0.17, 0.475), 0.02)
box("GreyPlastic", (0.24, 0.02, 0.2), (0, -0.33, 0.78), 0.008)        # 물받이 오목판
box("DarkPlastic", (0.2, 0.1, 0.015), (0, -0.33, 0.69), 0.004)        # 물받이 거름판
for x in (-0.05, 0.05):
    box("Red" if x > 0 else "CableBlue", (0.03, 0.04, 0.03), (x, -0.335, 0.85), 0.006)
cyl("GreyPlastic", 0.11, 0.04, (0, -0.17, 0.97))
cyl("BlueWater", 0.135, 0.36, (0, -0.17, 1.17), bevel=0.02)
sphere("BlueWater", 0.135, (0, -0.17, 1.35), (1, 1, 0.35))
box("DarkPlastic", (0.26, 0.004, 0.08), (0, -0.333, 0.12), 0.002)      # 아래 통풍구
objs.append(assemble("WaterCooler"))

# ---------------------------------------------------------------- 3. 쓰레기통(원점 = 바닥 가운데, 뒤 = y 0이 아님: 가운데 기준)
bpy.ops.mesh.primitive_cone_add(vertices=32, radius1=0.15, radius2=0.18, depth=0.42, location=(0, 0, 0.21))
o = bpy.context.active_object
bm = bmesh.new(); bm.from_mesh(o.data)
top = [f for f in bm.faces if f.normal.z > 0.9]
r = bmesh.ops.inset_region(bm, faces=top, thickness=0.012)
bmesh.ops.translate(bm, vec=(0, 0, -0.38), verts=list({v for f in top for v in f.verts}))
bm.to_mesh(o.data); bm.free()
finish(o, "GreyPlastic", 0.003)
objs.append(assemble("TrashBin"))

# ---------------------------------------------------------------- 4. 서류함(4단, 폭 0.47 깊이 0.45 높이 1.32)
W, D, H = 0.47, 0.45, 1.32
box("PaintGrey", (W, D - 0.02, H), (0, -D / 2 + 0.01, H / 2), 0.008)
for i in range(4):
    z0 = 0.06 + i * 0.315
    box("PaintGrey", (W - 0.03, 0.025, 0.3), (0, -D + 0.005, z0 + 0.15), 0.006)      # 서랍 앞판
    box("Chrome", (0.16, 0.025, 0.018), (0, -D - 0.02, z0 + 0.2), 0.006)            # 손잡이
    box("Chrome", (0.02, 0.03, 0.02), (-0.07, -D - 0.01, z0 + 0.2), 0.004)
    box("Chrome", (0.02, 0.03, 0.02), (0.07, -D - 0.01, z0 + 0.2), 0.004)
    box("LabelWhite", (0.09, 0.006, 0.04), (0, -D - 0.008, z0 + 0.26), 0.002)        # 이름표
box("DarkPlastic", (W - 0.02, D - 0.04, 0.05), (0, -D / 2, 0.025), 0.004)            # 걸레받이
objs.append(assemble("FilingCabinet"))

# ---------------------------------------------------------------- 5. 케이블 트레이 1 m(원점 = 트레이 바닥 가운데, X 방향으로 늘어남)
for y in (-0.15, 0.15):
    box("Steel", (1.0, 0.006, 0.08), (0, y, 0.04), 0.002)
    box("Steel", (1.0, 0.03, 0.006), (0, y - math.copysign(0.012, y), 0.08), 0.002)
for i in range(4):
    box("Steel", (0.03, 0.3, 0.006), (-0.375 + i * 0.25, 0, 0.004), 0.002)
cols = ["CableBlue", "CableYellow", "CableGrey", "CableRed", "CableGrey", "CableBlue", "CableGrey"]
for k, c in enumerate(cols):
    y = -0.11 + k * 0.035
    zc = 0.022 + (k % 2) * 0.02
    cyl(c, 0.011, 1.0, (0, y, zc), verts=12, bevel=0, rot=(0, math.radians(90), 0))
for x in (-0.5, 0.5):   # 매다는 나사봉(유니티에서 길이 조정 안 함: 0.6 m)
    for y in (-0.17, 0.17):
        cyl("Steel", 0.006, 0.6, (x * 0.8, y, 0.38), verts=8, bevel=0)
objs.append(assemble("CableTray"))

# ---------------------------------------------------------------- 6. 분전반(원점 = 뒷면 아래 가운데)
box("PaintBeige", (0.6, 0.16, 0.85), (0, -0.08, 0.425), 0.01)
box("PaintBeige", (0.56, 0.02, 0.81), (0, -0.165, 0.425), 0.006)       # 문
box("DarkPlastic", (0.025, 0.03, 0.12), (0.22, -0.185, 0.45), 0.006)   # 손잡이
for z in (0.1, 0.75):
    box("Steel", (0.02, 0.02, 0.08), (-0.29, -0.165, z), 0.004)        # 경첩
for i in range(6):
    box("DarkPlastic", (0.3, 0.006, 0.012), (0, -0.176, 0.09 + i * 0.025), 0.002)   # 통풍 슬롯
box("Steel", (0.06, 0.06, 0.25), (-0.15, -0.03, 0.97), 0.006)          # 위로 나가는 배관 상자
cyl("Steel", 0.025, 0.5, (0.12, -0.04, 1.1), verts=16, bevel=0)
objs.append(assemble("ElecPanel"))

# ---------------------------------------------------------------- 7. 벽시계(원점 = 뒷면 가운데, 반지름 0.17)
bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=0.17, depth=0.045, location=(0, -0.0225, 0), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object; bpy.ops.object.transform_apply(rotation=True)
finish(o, "DarkPlastic", 0.008)
bpy.ops.mesh.primitive_circle_add(vertices=64, radius=0.152, fill_type="NGON", location=(0, -0.046, 0), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object; bpy.ops.object.transform_apply(rotation=True)
finish(o, "ClockFace", 0, smooth=False)
bpy.ops.mesh.primitive_circle_add(vertices=64, radius=0.152, fill_type="NGON", location=(0, -0.05, 0), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object; bpy.ops.object.transform_apply(rotation=True)
finish(o, "Glass", 0, smooth=False)
clock = assemble("WallClock")
disc_uv(clock, "ClockFace", 0.152, 0, 0)
# 정면에서 볼 때 u가 오른쪽(+X)이 되도록: 법선이 -Y인 원판을 앞(-Y)에서 보면 +X가 오른쪽 → 그대로
objs.append(clock)

# ---------------------------------------------------------------- 8. 문짝(원점 = 경첩 쪽 아래, +X로 0.9 m, 두께 가운데 y 0)
DW, DH, DT = 0.9, 2.1, 0.045
box("DoorPaint", (DW, DT, DH), (DW / 2, 0, DH / 2), 0.006)
box("Glass", (0.2, DT + 0.004, 0.55), (DW - 0.25, 0, 1.45), 0.002)
box("FramePaint", (0.24, DT + 0.01, 0.59), (DW - 0.25, 0, 1.45), 0.004)
box("Steel", (DW - 0.04, DT + 0.006, 0.22), (DW / 2, 0, 0.13), 0.003)          # 발판
for s in (-1, 1):
    box("Chrome", (0.03, 0.05, 0.03), (DW - 0.08, s * 0.035, 1.02), 0.006)
    box("Chrome", (0.14, 0.022, 0.022), (DW - 0.13, s * 0.06, 1.02), 0.008)
    box("Chrome", (0.035, 0.006, 0.12), (DW - 0.08, s * 0.025, 0.97), 0.003)   # 장식판
for z in (0.25, 1.05, 1.85):
    cyl("Chrome", 0.009, 0.1, (0, 0, z), verts=12, bevel=0)
objs.append(assemble("DoorLeaf"))

# ---------------------------------------------------------------- 9. 문틀 막대 1 m(원점 = 아래 가운데 뒤, +Z로 1 m)
box("FramePaint", (0.075, 0.025, 1.0), (0, -0.0125, 0.5), 0.004)
box("FramePaint", (0.03, 0.012, 1.0), (-0.0225, -0.031, 0.5), 0.003)
objs.append(assemble("FrameBar"))

# ---------------------------------------------------------------- 10. 벽걸이 에어컨(원점 = 뒷면 가운데)
box("WhitePlastic", (0.9, 0.22, 0.3), (0, -0.11, 0), 0.035)
for i in range(5):
    box("GreyPlastic", (0.78, 0.04, 0.006), (0, -0.2, -0.11 + i * 0.012), 0.002, rot=(math.radians(-25), 0, 0))
box("LedGreen", (0.012, 0.004, 0.006), (0.36, -0.222, 0.08), 0.001)
tube("WhitePlastic", [(0.38, -0.05, -0.12), (0.4, -0.04, -0.4), (0.4, -0.04, -1.2)], 0.025)   # 배수·냉매관 덮개
objs.append(assemble("ACUnit"))

# ---------------------------------------------------------------- 11. 소화 가스통(원점 = 바닥 가운데, 뒤로 0.15)
cyl("Red", 0.13, 1.25, (0, -0.15, 0.665), verts=40, bevel=0.01)
sphere("Red", 0.13, (0, -0.15, 1.29), (1, 1, 0.6))
cyl("Chrome", 0.03, 0.08, (0, -0.15, 1.39))
box("Steel", (0.09, 0.06, 0.07), (0, -0.15, 1.45), 0.008)
tube("Rubber", [(0.03, -0.15, 1.46), (0.1, -0.12, 1.55), (0.1, -0.03, 1.7)], 0.012)
box("LabelWhite", (0.14, 0.004, 0.22), (0, -0.282, 0.9), 0.001)
for z in (0.45, 1.05):
    box("Steel", (0.32, 0.02, 0.04), (0, -0.01, z), 0.003)
    tube("Steel", [(-0.13, -0.02, z), (-0.1, -0.24, z), (0, -0.29, z), (0.1, -0.24, z), (0.13, -0.02, z)], 0.006)
objs.append(assemble("GasCylinder"))

# ---------------------------------------------------------------- 12. 화이트보드(1.8 x 0.9, 원점 = 뒷면 가운데)
BW, BH = 1.8, 0.9
for (sx, sz, x, z) in [(BW + 0.04, 0.03, 0, BH / 2 + 0.005), (BW + 0.04, 0.03, 0, -BH / 2 - 0.005), (0.03, BH, -BW / 2 - 0.005, 0), (0.03, BH, BW / 2 + 0.005, 0)]:
    box("Aluminium", (sx, 0.025, sz), (x, -0.0125, z), 0.004)
box("WhitePlastic", (BW, 0.012, BH), (0, -0.006, 0), 0.0)
plane("WhiteboardFace", BW, BH, (0, -0.0135, 0))
box("Aluminium", (BW * 0.7, 0.07, 0.02), (0, -0.04, -BH / 2 - 0.03), 0.004)     # 마커 받침
for k, c in enumerate(["CableBlue", "CableRed", "DarkPlastic"]):
    cyl(c, 0.008, 0.12, (-0.3 + k * 0.05, -0.05, -BH / 2 - 0.012), verts=10, bevel=0, rot=(0, math.radians(90), 0))
objs.append(assemble("Whiteboard"))

# ---------------------------------------------------------------- 13. 게시판(1.6 x 1.0, 나무 틀)
CBW, CBH = 1.6, 1.0
for (sx, sz, x, z) in [(CBW + 0.08, 0.04, 0, CBH / 2 + 0.02), (CBW + 0.08, 0.04, 0, -CBH / 2 - 0.02), (0.04, CBH, -CBW / 2 - 0.02, 0), (0.04, CBH, CBW / 2 + 0.02, 0)]:
    box("Wood", (sx, 0.03, sz), (x, -0.015, z), 0.006)
box("Wood", (CBW, 0.01, CBH), (0, -0.005, 0), 0.0)
plane("CorkFace", CBW, CBH, (0, -0.0115, 0))
objs.append(assemble("Corkboard"))

# ---------------------------------------------------------------- 14. 복합기(원점 = 바닥 뒤 가운데)
box("WhitePlastic", (0.48, 0.42, 0.32), (0, -0.21, 0.16), 0.02)
box("GreyPlastic", (0.44, 0.38, 0.05), (0, -0.21, 0.345), 0.01)
box("DarkPlastic", (0.16, 0.06, 0.02), (0.13, -0.42, 0.3), 0.006, rot=(math.radians(20), 0, 0))
box("GreyPlastic", (0.34, 0.12, 0.012), (0, -0.46, 0.16), 0.003)          # 용지 받침
box("LabelWhite", (0.3, 0.1, 0.012), (0, -0.45, 0.172), 0.002)
box("LedGreen", (0.008, 0.004, 0.008), (0.06, -0.452, 0.31), 0.001)
objs.append(assemble("Printer"))

# ---------------------------------------------------------------- 15. 스위치·콘센트 판(원점 = 뒷면 가운데)
box("WhitePlastic", (0.075, 0.012, 0.12), (0, -0.006, 0), 0.004)
box("WhitePlastic", (0.03, 0.01, 0.05), (0, -0.016, 0.0), 0.004)
objs.append(assemble("LightSwitch"))
box("WhitePlastic", (0.075, 0.012, 0.075), (0, -0.006, 0), 0.004)
cyl("GreyPlastic", 0.022, 0.006, (0, -0.013, 0), verts=24, bevel=0.001, rot=(math.radians(90), 0, 0))
objs.append(assemble("Outlet"))

# ---------------------------------------------------------------- 16. 서류 상자(0.33 x 0.26 x 0.25, 원점 = 바닥 가운데)
box("Cardboard", (0.33, 0.26, 0.24), (0, 0, 0.12), 0.006)
box("Cardboard", (0.34, 0.27, 0.035), (0, 0, 0.235), 0.006)
box("LabelWhite", (0.12, 0.004, 0.07), (0, -0.131, 0.13), 0.001)
box("DarkPlastic", (0.07, 0.006, 0.025), (0, -0.131, 0.19), 0.002)       # 손잡이 구멍
objs.append(assemble("ArchiveBox"))

# ---------------------------------------------------------------- 축 확인용: -Y 쪽에만 있는 작은 상자(유니티에서 앞 방향 확인)
box("LedGreen", (0.1, 0.1, 0.1), (0, -1.0, 0.05), 0)
objs.append(assemble("AxisProbe"))

# 소품을 일렬로 늘어놓지 않고 원점에 둔다(유니티는 이름으로 꺼내 쓴다)
for o in bpy.data.objects:
    if o.type == "MESH":
        o.location = (0, 0, 0)
        o.data.validate()

for o in bpy.data.objects:
    if o.type == "MESH":
        o.data.calc_loop_triangles()
        print(f"[interior] {o.name}: tris {len(o.data.loop_triangles)}, mats {[m.name for m in o.data.materials]}, dims {tuple(round(v, 3) for v in o.dimensions)}")

bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y")
print("[interior] exported", OUT)

if PREVIEW:
    # 미리보기: 소품을 줄지어 놓고 정면 위에서 렌더
    xs = 0.0
    for o in objs:
        if o.name == "AxisProbe":
            o.hide_render = True
            continue
        o.location = (xs + o.dimensions.x / 2, 0, 0 if o.name not in ("WallClock", "ACUnit", "Whiteboard", "Corkboard", "LightSwitch", "Outlet") else 1.0)
        xs += o.dimensions.x + 0.25
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    cam.location = (xs / 2, -7.5, 2.6)
    cam.rotation_euler = (math.radians(78), 0, 0)
    cam.data.lens = 24
    scene.camera = cam
    for (loc, e) in [((xs * 0.3, -4, 4), 900), ((xs * 0.8, -3, 2), 500)]:
        L = bpy.data.objects.new("l", bpy.data.lights.new("l", "POINT"))
        L.data.energy = e
        L.location = loc
        scene.collection.objects.link(L)
    w = bpy.data.worlds.new("w"); scene.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.4
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1920, 700
    scene.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)
    print("[interior] preview", PREVIEW)
