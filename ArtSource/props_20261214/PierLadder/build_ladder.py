# -*- coding: utf-8 -*-
"""부두 사다리(PierLadder). 실행:
blender -b --factory-startup --python build_ladder.py -- [quick]
원점: Unity 그룹 Pier/Bike 원점(= 월드 원점). 사다리 메시는 (QuayX-0.76, 0, PierStart.z+6) = (-60.76, 0, -7)에 놓인다.
"""
import bpy, os, sys, math, json
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "_common"))
from sp_lib import *
import sp_lib as L

ART = os.path.dirname(os.path.abspath(__file__))
PROJ = os.path.abspath(os.path.join(ART, "..", "..", ".."))
NAME = "PierLadder"
FBX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2", NAME + ".fbx")
TEX = os.path.join(PROJ, "Assets/ShadowProtocol/Models/Props2/Textures", NAME)
ORIGIN = (-60.76, 0.0, -7.0)
QUICK = "quick" in args()
bpy.ops.wm.read_factory_settings(use_empty=True)

m = Model()
R = 0.021
for z in (-0.22, 0.22):
    path = [(0, -1.75, z), (0, -1.2, z), (0, -0.6, z), (0, 0.0, z), (0, 0.5, z)] + \
        arc((0.21, 0.93, z), (-1, 0, 0), (0, 1, 0), 0.21, 0, 180, 12) + [(0.42, 0.5, z), (0.42, -0.02, z)]
    m.add(tube(path, R, 10, up=(0, 0, 1)), "ladder")
    # 바닥 고정판과 볼트
    m.add(lathe((0.42, -0.02, z), (0, 1, 0), [(0, 0.068), (0.010, 0.068), (0.011, 0.032), (0.035, 0.026)], 12), "ladder")
    for k in range(4):
        a = math.radians(45 + 90 * k)
        m.add(lathe((0.42 + 0.05 * math.cos(a), -0.01, z + 0.05 * math.sin(a)), (0, 1, 0), [(0, 0.010), (0.009, 0.010), (0.009, 0.005), (0.016, 0.005)], 6), "ladder")
    # 벽 고정 브래킷(받침 철판 + 볼트 2개 + 사다리 쪽 띠)
    for y in (-0.42, -1.32):
        m.add(box((0.056, y, z), (0.008, 0.15, 0.10)), "ladder", bevel=0.002)
        m.add(box((0.03, y, z), (0.06, 0.045, 0.008)), "ladder")
        m.add(lathe((0, y, z), (0, 1, 0), [(-0.026, R + 0.006), (0.026, R + 0.006)], 10), "ladder")
        for dy in (-0.052, 0.052):
            m.add(lathe((0.052, y + dy, z), (-1, 0, 0), [(0, 0.012), (0.008, 0.012), (0.008, 0.006), (0.014, 0.006)], 6), "ladder")
    # 손잡이 사이 보강 띠(갑판 높이 바로 위)
    m.add(beam((0.0, 0.32, z), (0.42, 0.32, z), 0.008, 0.035, up=(0, 1, 0)), "ladder")
# 발판(마름모 각봉, 미끄럼 방지)
y = -1.5
while y < 0.05:
    m.add(sweep([(0, y, -0.225), (0, y, 0.225)], circle(0.016, 4)), "ladder", flat=True)
    y += 0.3

ob = m.build("Ladder")
print("[tris]", tri_count(ob))


def hook(c):
    x, yb, z = sepxyz(c["tc"])
    paint = sstep(M("ADD", z, M("MULTIPLY", c["n1"], 0.08)), 0.0, 0.05)
    c["base"] = mixc(paint, scalec(col((0.36, 0.38, 0.39)), M("ADD", 0.7, M("MULTIPLY", c["n2"], 0.5))),
                     scalec(col((0.80, 0.50, 0.03)), M("ADD", 0.75, M("MULTIPLY", c["n2"], 0.4))))
    c["metal"] = mixf(paint, 0.9, 0.0)
    c["rough"] = mixf(paint, M("ADD", 0.42, M("MULTIPLY", c["n4"], 0.25)), M("ADD", 0.38, M("MULTIPLY", c["n4"], 0.2)))
    c["nochip"] = M("SUBTRACT", 1.0, paint)
    # 물 가까운 쪽일수록 녹이 많다
    c["rustadd"] = M("MULTIPLY", sstep(M("MULTIPLY", z, -1.0), -0.1, 1.3), 0.3)
    # 맨 아래: 물때·따개비
    g = sstep(M("ADD", M("MULTIPLY", z, -1.0), M("MULTIPLY", c["n1"], 0.35)), 1.3, 1.55)
    c["base"] = mixc(g, c["base"], mixc(c["n3"], col((0.03, 0.045, 0.025)), col((0.16, 0.17, 0.12))))
    c["metal"] = mixf(g, c["metal"], 0.0)
    c["rough"] = mixf(g, c["rough"], 0.6)
    c["height"] = M("MULTIPLY", g, M("MULTIPLY", sstep(c["n3"], 0.5, 0.62), 1.5))
    c["rustadd"] = M("SUBTRACT", c["rustadd"], M("MULTIPLY", g, 0.25))


mat = worn("ladder", (0.4, 0.4, 0.4), 0.9, 0.45, rust=0.62, chip=0.62, dirt=0.5, bump=0.6, bevel=0.004, hook=hook)
assign_materials(ob, m, {"ladder": mat})

if QUICK:
    clay(ob)
else:
    unwrap(ob, margin=0.003)
    tmp = os.path.join(ART, "_bake")
    bake_all(ob, 2048, tmp)
    compose(tmp, TEX, NAME)
    single_material(ob, final_material(NAME, TEX))

# 원점 맞추기: 빈 뿌리(그룹 원점) 아래에 사다리(자기 자리)
ob.matrix_world = Matrix.Translation(U2B(ORIGIN))  # 메시는 지역 좌표로 지었으므로 객체만 옮긴다
root = bpy.data.objects.new(NAME, None)
bpy.context.scene.collection.objects.link(root)
ob.parent = root
bpy.context.view_layer.update()

# 확인 렌더(안벽 콘크리트는 사진용)
qv, qf = box((ORIGIN[0] + 0.06 + 1.0, -1.02, ORIGIN[2]), (2.0, 2.0, 3.0))
qm = bpy.data.meshes.new("quay"); qm.from_pydata([U2B(p) for p in qv], [], qf)
qo = bpy.data.objects.new("quay", qm); bpy.context.scene.collection.objects.link(qo)
cm = bpy.data.materials.new("conc"); cm.use_nodes = True
cm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.2, 0.2, 0.19, 1)
qm.materials.append(cm)
out = os.path.join(ART, "renders"); os.makedirs(out, exist_ok=True)
views = [("front", (-1, 0.15, 0)), ("three", (-1, 0.45, 0.9)), ("side", (-0.15, 0.2, 1))]
render_views([ob], out, NAME + ("_clay" if QUICK else ""), views if not QUICK else views[1:2], res=(720, 960), ground_y=-1.9, lens=60)
bpy.data.objects.remove(qo)

if not QUICK:
    export_fbx(FBX, [root, ob])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ART, NAME + ".blend"))
    lo, hi = bounds_unity(ob)
    print("[report] " + json.dumps(dict(name=NAME, tris=tri_count(ob), objects=[root.name, ob.name], origin_unity=list(B2U(ob.matrix_world.translation)), bounds_unity=[lo, hi]), ensure_ascii=False))
