import bpy, sys, json
argv = sys.argv[sys.argv.index("--") + 1:]
out = {}
for path in argv[:-1]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    dg = bpy.context.evaluated_depsgraph_get()
    V = []
    for m in [o for o in bpy.data.objects if o.type == 'MESH']:
        e = m.evaluated_get(dg); V += [m.matrix_world @ v.co for v in e.data.vertices]
    hz = arm.data.bones["Hips"].head_local.z
    sz = arm.data.bones["Spine2"].head_local.z
    r = {}
    # 가슴 앞면: x=+0.10 근처, 높이별 최소 y
    for dz in (-0.15, -0.10, -0.05, 0.0, 0.05):
        sl = [v for v in V if abs(v.x - 0.10) < 0.025 and abs(v.z - (sz + dz)) < 0.02]
        if sl: r[f"chest_front_dz{dz:+.2f}"] = round(min(v.y for v in sl), 3)
    # 허리 오른쪽(-x) 옆면: 높이별, y 구간별 최소 x
    for dz in (0.03, -0.03, -0.08, -0.13, -0.18, -0.23, -0.28):
        for yc in (-0.06, 0.0, 0.05):
            sl = [v for v in V if abs(v.y - yc) < 0.025 and abs(v.z - (hz + dz)) < 0.015 and v.x < 0]
            if sl: r[f"hip_side_dz{dz:+.2f}_y{yc:+.2f}"] = round(min(v.x for v in sl), 3)
    out[path.split('/')[-1]] = {"hips_z": hz, "spine2_z": sz, **r}
json.dump(out, open(argv[-1], "w"), indent=1)
