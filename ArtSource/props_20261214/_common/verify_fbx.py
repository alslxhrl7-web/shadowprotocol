# -*- coding: utf-8 -*-
"""내보낸 FBX를 빈 장면에 다시 불러 이름·원점·크기(Unity 좌표)·삼각형 수를 찍는다.
blender -b --factory-startup --python verify_fbx.py -- a.fbx b.fbx ..."""
import bpy, sys, json, math
from mathutils import Vector
def B2U(p): return (round(-p[0], 3), round(p[2], 3), round(-p[1], 3))
for path in sys.argv[sys.argv.index("--") + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    bpy.context.view_layer.update()
    print("[verify] ==", path.replace("\\", "/").split("/")[-1])
    tot = 0
    for o in sorted(bpy.data.objects, key=lambda o: (o.parent is not None, o.name)):
        d = dict(name=o.name, type=o.type, parent=o.parent.name if o.parent else None, origin_unity=B2U(o.matrix_world.translation),
                 scale=[round(s, 3) for s in o.matrix_world.to_scale()])
        if o.type == "MESH":
            pts = [o.matrix_world @ v.co for v in o.data.vertices]
            d["world_min"] = B2U(Vector((max(p.x for p in pts), max(p.y for p in pts), min(p.z for p in pts))))
            d["world_max"] = B2U(Vector((min(p.x for p in pts), min(p.y for p in pts), max(p.z for p in pts))))
            o.data.calc_loop_triangles()
            d["tris"] = len(o.data.loop_triangles)
            tot += d["tris"]
            d["uv"] = [u.name for u in o.data.uv_layers]
            d["mats"] = [s.material.name for s in o.material_slots if s.material]
            # 문짝 방향 확인용: 지역 +X(Unity)가 월드에서 어디를 보는지
            ax = o.matrix_world.to_3x3() @ Vector((-1, 0, 0))
            d["local_unityX_in_world"] = B2U(ax)
        print("[verify] " + json.dumps(d, ensure_ascii=False))
    print("[verify] tris_total", tot)
