# 원본 FBX와 새 FBX의 물체·뼈·정점 비교
import bpy, sys
argv = sys.argv[sys.argv.index('--') + 1:]
def load(p):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=p)
    objs = {o.name: (o.type, tuple(round(x, 4) for x in o.matrix_world.translation), tuple(round(x, 4) for x in o.scale)) for o in bpy.data.objects}
    arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
    bones = {b.name: (tuple(round(x, 4) for x in b.head_local), tuple(round(x, 4) for x in b.tail_local), b.parent.name if b.parent else None) for b in arm.data.bones}
    mesh = [o for o in bpy.data.objects if o.type == 'MESH']
    mi = [(m.name, len(m.data.vertices), len(m.data.polygons), len(m.data.materials), [mt.name for mt in m.data.materials], len(m.data.uv_layers)) for m in mesh]
    return objs, bones, mi
a = load(argv[0]); b = load(argv[1])
print('물체 원본', a[0]); print('물체 새것', b[0])
print('메시 원본', a[2]); print('메시 새것', b[2])
diff = [n for n in a[1] if n not in b[1] or a[1][n] != b[1][n]]
print('뼈 수', len(a[1]), len(b[1]), '바뀐 기존 뼈', diff[:10])
for n in diff: print('  ', n, a[1][n], b[1].get(n))
print('새 뼈', sorted(set(b[1]) - set(a[1]))[:5], len(set(b[1]) - set(a[1])))
