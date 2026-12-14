# -*- coding: utf-8 -*-
"""야드–부두 철문(Gate). 실행:
blender -b --factory-startup --python build_gate.py -- [quick]
좌표는 Unity 그룹 Pier/Gate(월드 원점, 회전 없음) 기준. ShadowProtocolScenePier.cs PierGate(240~263행)와 같은 자리.
  Gate      : 기둥 2 + 위 가로대 + 경첩 받침 + 표지 걸이 (원점 = 그룹 원점)
  GateLeaf  : 문짝. 원점 = 경첩 축 (-40.4, 0, GateZ1-0.06), 회전 Y 190° (코드와 같음, 지역 +X가 문짝 길이 방향)
  GateSign  : 표지판. 원점 = 판 중심 (-40.47, 2.35, 문 가운데). 앞·뒷면 UV 0~1.
"""
import bpy, os, sys, math, json
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "_common"))
from sp_lib import *

ART = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(ART, "..", "..", ".."))
NAME = "Gate"
FBX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2", NAME + ".fbx")
TEX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2/Textures", NAME)
QUICK = "quick" in args()
PROC = "proc" in args()
bpy.ops.wm.read_factory_settings(use_empty=True)

GZ0, GZ1 = -5.83, -2.91
X0 = -40.4
ZC = (GZ0 + GZ1) * 0.5
LEAF_POS = (X0, 0.0, GZ1 - 0.06)
LEAF_YAW = 190.0
Lw = GZ1 - GZ0 - 0.14  # 문짝 길이 2.78
SIGN_C = (-40.47, 2.35, ZC)

m = Model()
P, S, H = "gate_paint", "gate_steel", "gate_plate"
# ---------------- 문틀(월드 좌표)
zn, zs = GZ1 + 0.04, GZ0 - 0.04
for z, sgn in ((zn, -1), (zs, 1)):
    m.add(box((X0, 1.285, z), (0.12, 2.57, 0.12)), P, bevel=0.006)
    m.add(box((X0, 0.007, z), (0.27, 0.014, 0.27)), S, bevel=0.003)
    for dx in (-0.1, 0.1):
        for dz in (-0.1, 0.1):
            m.add(lathe((X0 + dx, 0.014, z + dz), (0, 1, 0), [(0, 0.016), (0.012, 0.016), (0.012, 0.008), (0.03, 0.008)], 6), S)
    # 기둥–가로대 보강 삼각판
    zf = z + sgn * 0.06
    tri = [(2.57, zf), (2.57, zf + sgn * 0.26), (2.31, zf)]
    m.add(loft([[(X0 - 0.005, y, zz) for y, zz in tri], [(X0 + 0.005, y, zz) for y, zz in tri]]), P, flat=True)
m.add(box((X0, 2.62, ZC), (0.10, 0.10, GZ1 - GZ0 + 0.2)), P, bevel=0.005)
for z in (zn, zs):  # 가로대 끝 마구리판
    pass
# 경첩 받침(북쪽 기둥): 문짝 고리 위아래를 무는 귀
for y in (0.35, 1.15, 1.95):
    for dy in (-0.041, 0.041):
        m.add(box((X0, y + dy, GZ1 - 0.045), (0.085, 0.014, 0.13)), S, bevel=0.002)
    m.add(lathe((X0, y - 0.062, GZ1 - 0.06), (0, 1, 0), [(0, 0.014), (0.012, 0.014)], 6), S)
    m.add(lathe((X0, y + 0.05, GZ1 - 0.06), (0, 1, 0), [(0, 0.014), (0.012, 0.014), (0.02, 0.006)], 6), S)
# 빗장 받이(남쪽 기둥)
m.add(box((X0 - 0.02, 1.05, zs + 0.075), (0.012, 0.09, 0.05)), S, bevel=0.002)
m.add(box((X0 - 0.045, 1.05, zs + 0.095), (0.05, 0.09, 0.012)), S, bevel=0.002)
# 표지 걸이 띠 2개 + 볼트
for dz in (-0.756, 0.756):
    m.add(box((-40.457, 2.535, ZC + dz), (0.014, 0.17, 0.045)), S, bevel=0.002)
    m.add(lathe((-40.464, 2.59, ZC + dz), (-1, 0, 0), [(0, 0.012), (0.008, 0.012)], 6), S)
    m.add(lathe((-40.476, 2.469, ZC + dz), (-1, 0, 0), [(0, 0.013), (0.007, 0.013), (0.007, 0.006), (0.012, 0.006)], 6), S)

# ---------------- 문짝(문짝 지역 좌표: +X 길이, +Y 위, Z 두께)
LF = "leaf"
m.add(box((0, 1.15, 0), (0.06, 2.1, 0.06)), P, LF, bevel=0.005)
m.add(box((Lw, 1.15, 0), (0.06, 2.1, 0.06)), P, LF, bevel=0.005)
m.add(box((Lw / 2, 0.14, 0), (Lw - 0.06, 0.05, 0.05)), P, LF, bevel=0.004)
m.add(box((Lw / 2, 2.16, 0), (Lw - 0.06, 0.05, 0.05)), P, LF, bevel=0.004)
m.add(box((Lw / 2, 0.64, 0), (Lw - 0.06, 0.04, 0.04)), P, LF, bevel=0.003)
# 아래 막음 철판(위험 띠 무늬)
m.add(box((Lw / 2, 0.39, 0), (Lw - 0.06, 0.46, 0.005)), H, LF)
# 세로 살
x = 0.16
while x < Lw - 0.1:
    m.add(tube([(x, 0.655, 0), (x, 2.14, 0)], 0.009, 8, up=(0, 0, 1)), P, LF)
    x += 0.16
# 대각 보강 띠(살 한쪽 면에 덧댐)
m.add(sweep([(0.03, 0.66, 0.016), (Lw - 0.03, 2.135, 0.016)], rect(0.04, 0.006), up=(0, 0, 1)), P, LF, flat=True)
# 경첩 고리
for y in (0.35, 1.15, 1.95):
    m.add(lathe((0, y, 0), (0, 1, 0), [(-0.034, 0.047), (0.034, 0.047)], 12), S, LF)
# 자물쇠판·빗장
bx, by, bz = Lw - 0.115, 1.05, 0.0
m.add(box((bx, by, 0), (0.17, 0.2, 0.008)), P, LF, bevel=0.002)
for dx in (-0.05, 0.045):
    m.add(box((bx + dx, by, 0.016), (0.028, 0.05, 0.03)), S, LF, bevel=0.003)
m.add(tube([(bx - 0.10, by, 0.018), (Lw + 0.075, by, 0.018)], 0.008, 8, up=(0, 1, 0)), S, LF)
m.add(tube([(bx - 0.005, by, 0.018), (bx - 0.005, by, 0.05), (bx - 0.005, by - 0.045, 0.058)], 0.007, 6), S, LF)
# 맹꽁이 자물쇠
m.add(box((bx + 0.02, by - 0.105, 0.02), (0.044, 0.05, 0.02)), "gate_brass", LF, bevel=0.004)
m.add(tube(smooth([(bx + 0.007, by - 0.08, 0.02), (bx + 0.007, by - 0.045, 0.02), (bx + 0.02, by - 0.03, 0.02), (bx + 0.033, by - 0.045, 0.02), (bx + 0.033, by - 0.08, 0.02)], 3), 0.0045, 6, up=(0, 0, 1)), S, LF)
# 바닥 꽂이쇠(문 고정 봉)
m.add(tube([(Lw - 0.0, 0.03, 0.042), (Lw - 0.0, 0.86, 0.042), (Lw - 0.0, 0.88, 0.05), (Lw - 0.0, 0.88, 0.10)], 0.008, 8), S, LF)
for y in (0.3, 0.72):
    m.add(box((Lw, y, 0.04), (0.035, 0.035, 0.03)), S, LF, bevel=0.003)

# 문짝 끝 받침 바퀴(처짐 방지)
wx = Lw - 0.10
m.add(lathe((wx, 0.05, -0.016), (0, 0, 1), [(0, 0.03), (0.004, 0.05), (0.028, 0.05), (0.032, 0.03)], 14), "gate_rubber", LF)
m.add(lathe((wx, 0.05, -0.024), (0, 0, 1), [(0, 0.012), (0.048, 0.012)], 6), S, LF)
for dz in (-0.022, 0.022):
    m.add(box((wx, 0.085, dz), (0.05, 0.09, 0.005)), S, LF)
ob = m.build("GateBake")
print("[tris] 전체", tri_count(ob), {n: sum(1 for p in ob.data.polygons if p.material_index == i) for i, n in enumerate(m.mat_names)})


def paint_hook(c):
    x, y, z = sepxyz(c["tc"])
    # 바닥 가까이 녹이 더 많다
    c["rustadd"] = M("MULTIPLY", M("SUBTRACT", 1.0, sstep(z, 0.0, 1.1)), 0.16)
    # 빗물 자국(세로 줄)
    sx = M("MULTIPLY", M("ADD", x, y), 60.0)
    c["base"] = scalec(c["base"], M("ADD", 0.85, M("MULTIPLY", c["n1"], 0.3)))


def plate_hook(c):
    x, y, z = sepxyz(c["tc"])
    # 문짝 지역: Blender x = -Unity x, z = Unity y. 45° 노랑·검정 띠(폭 약 9 cm)
    s = M("FRACT", M("MULTIPLY", M("ADD", M("MULTIPLY", x, -1.0), z), 5.5))
    k = M("GREATER_THAN", s, 0.5)
    c["base"] = mixc(k, scalec(col((0.70, 0.48, 0.03)), M("ADD", 0.7, M("MULTIPLY", c["n2"], 0.5))), scalec(col((0.02, 0.02, 0.022)), M("ADD", 0.7, M("MULTIPLY", c["n2"], 0.6))))
    c["rustadd"] = M("MULTIPLY", M("SUBTRACT", 1.0, sstep(z, 0.15, 0.6)), 0.22)


mats = {
    P: worn(P, (0.05, 0.09, 0.12), 0.0, 0.45, rust=0.56, chip=0.6, dirt=0.5, bump=0.6, bevel=0.006, hook=paint_hook),
    S: worn(S, (0.30, 0.30, 0.31), 1.0, 0.42, rust=0.72, chip=0.0, dirt=0.6, bump=0.7, bevel=0.003),
    H: worn(H, (0.5, 0.4, 0.1), 0.0, 0.5, rust=0.62, chip=0.66, dirt=0.5, bump=0.6, bevel=0.003, hook=plate_hook),
    "gate_rubber": worn("gate_rubber", (0.03, 0.03, 0.03), 0.0, 0.8, rust=0.0, dirt=0.7, bump=0.5, bevel=0.004, dirt_col=(0.12, 0.1, 0.08)),
    "gate_brass": worn("gate_brass", (0.62, 0.44, 0.16), 1.0, 0.38, rust=0.2, dirt=0.6, bump=0.4, bevel=0.003),
}
assign_materials(ob, m, mats)

if PROC:
    pass
elif QUICK:
    clay(ob)
else:
    unwrap(ob, margin=0.002)
    tmp = os.path.join(ART, "_bake")
    bake_all(ob, 2048, tmp)
    compose(tmp, TEX, NAME)
    subprocess.check_call([PY, "-I", os.path.join(ART, "make_sign.py"), TEX])
    single_material(ob, final_material(NAME, TEX))

# ---------------- 나누기·원점
leaf = split_part(ob, m, "leaf", "GateLeaf")
ob.name = "Gate"
ob.data.name = "Gate"
leaf.matrix_world = unity_matrix_to_blender(LEAF_POS, LEAF_YAW)  # 문짝 메시는 지역 좌표로 지었으므로 객체만 옮긴다

# 표지판(자기 텍스처, 앞·뒤 UV 0~1)
sw, sh, st = 1.6, 0.32, 0.012
sm = bpy.data.meshes.new("GateSign")
bm = bmesh.new()
uvl = bm.loops.layers.uv.new("UVMap")
def quad(pts, uvs):
    f = bm.faces.new([bm.verts.new(U2B(p)) for p in pts])
    for l, uv in zip(f.loops, uvs):
        l[uvl].uv = uv
    return f
hz, hy, hx = sw / 2, sh / 2, st / 2
# 앞면(-X, 부두 쪽에서 본다): u는 -Z 쪽으로 늘어난다
quad([(-hx, -hy, hz), (-hx, -hy, -hz), (-hx, hy, -hz), (-hx, hy, hz)], [(0, 0), (1, 0), (1, 1), (0, 1)])
# 뒷면(+X, 야드 쪽): u는 +Z 쪽
quad([(hx, -hy, -hz), (hx, -hy, hz), (hx, hy, hz), (hx, hy, -hz)], [(0, 0), (1, 0), (1, 1), (0, 1)])
e = (0.5, 0.004)
for a, b in (((-hy, hz), (-hy, -hz)), ((-hy, -hz), (hy, -hz)), ((hy, -hz), (hy, hz)), ((hy, hz), (-hy, hz))):
    quad([(-hx, a[0], a[1]), (hx, a[0], a[1]), (hx, b[0], b[1]), (-hx, b[0], b[1])], [e, e, e, e])
bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6) if False else None
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bmesh.ops.triangulate(bm, faces=bm.faces[:])
bm.to_mesh(sm)
bm.free()
sign = bpy.data.objects.new("GateSign", sm)
bpy.context.scene.collection.objects.link(sign)
sign.matrix_world = Matrix.Translation(U2B(SIGN_C))
if QUICK:
    None if PROC else (clay(sign), clay(leaf))
else:
    sm.materials.append(final_material("GateSign", TEX))
leaf.parent = ob
sign.parent = ob
bpy.context.view_layer.update()

out = os.path.join(ART, "renders"); os.makedirs(out, exist_ok=True)
views = [("front", (-1, 0.12, -0.08)), ("three", (-0.8, 0.35, -1)), ("side", (0.25, 0.15, -1))]
render_views([ob, leaf, sign], out, NAME + ("_clay" if QUICK else ""), views if not QUICK else views[1:2], res=(960, 720), lens=50)

if not QUICK:
    export_fbx(FBX, [ob, leaf, sign])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, NAME + ".blend"))
rep = dict(name=NAME)
for o in (ob, leaf, sign):
    lo, hi = bounds_unity(o)
    llo, lhi = bounds_unity(o, local=True)
    rep[o.name] = dict(tris=tri_count(o), origin_unity=[round(v, 3) for v in B2U(o.matrix_world.translation)], world_bounds=[lo, hi], local_bounds=[llo, lhi])
rep["tris_total"] = sum(tri_count(o) for o in (ob, leaf, sign))
print("[report] " + json.dumps(rep, ensure_ascii=False))
