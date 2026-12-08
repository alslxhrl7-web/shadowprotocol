# 손가락 하나씩 굽혀 가장 많이 늘어난 모서리와 그 정점의 가중치를 보고한다
import bpy, sys, json, math
argv = sys.argv[sys.argv.index('--') + 1:]
IN, PLAN, SIDE = argv
exec(open(__file__.replace('spike.py', 'apply_core.py'), encoding='utf-8').read())
dg = bpy.context.evaluated_depsgraph_get()
def coords():
    dg.update(); ev = me.evaluated_get(dg); m = ev.to_mesh(); c = [v.co.copy() for v in m.vertices]; ev.to_mesh_clear(); return c
rest = coords()
edges = [tuple(e.vertices) for e in me.data.edges]
for nm in NAMES:
    for pb in arm.pose.bones: pb.rotation_mode='XYZ'; pb.rotation_euler=(0,0,0)
    for s in range(3):
        pb = arm.pose.bones[f"{SIDE}Hand{nm}{s+1}"]; pb.rotation_euler = (math.radians(-60 if nm != 'Thumb' else -40), 0, 0)
    c = coords()
    worst = sorted(((c[a]-c[b]).length / max((rest[a]-rest[b]).length, 1e-5), a, b) for a, b in edges)[-3:]
    out = []
    for r, a, b in worst:
        ws = {me.vertex_groups[g.group].name.replace(SIDE+'Hand', ''): round(g.weight, 2) for g in me.data.vertices[a].groups if g.weight > 0.05}
        out.append((round(r, 2), a, ws))
    print('늘어남', nm, out)
