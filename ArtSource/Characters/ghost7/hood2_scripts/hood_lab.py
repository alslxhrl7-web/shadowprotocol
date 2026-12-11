# 머리·후드 실험: (선택) 웨이트 고치기 → 실제 머리 동작 시험 → 겹침·늘어남 측정 → (선택) 렌더·내보내기
import bpy, sys, os, json, math
from collections import Counter
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
a = sys.argv[sys.argv.index('--')+1:]; FBX, OUT = a[0], a[1]; OPTS = a[2:]
HERE = os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])); sys.path.insert(0, HERE)
from poses import *
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=FBX)
sc = bpy.context.scene; arm = next(o for o in sc.objects if o.type == 'ARMATURE'); r = Rig(arm)
bodies = [o for o in sc.objects if o.type == 'MESH' and "hand" not in o.name.lower()]
body = next(o for o in bodies if o.name.endswith("LOD0"))
mw = body.matrix_world; me = body.data
def getW(o):
    vg = {g.index: g.name for g in o.vertex_groups}
    return [{vg[g.group]: g.weight for g in v.groups if g.group in vg} for v in o.data.vertices]
W0 = getW(body); rest = [mw @ v.co for v in me.vertices]
# 관절 옮기기(선택): move=ny:nz:hy:hz → Neck·Head 머리 위치만 옮기고 방향(꼬리 오프셋)은 그대로
MOVE = next((o.split("=",1)[1] for o in OPTS if o.startswith("move=")), None)
if MOVE:
    ny, nz, hy, hz = map(float, MOVE.split(":"))
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
    inv = arm.matrix_world.inverted(); eb = arm.data.edit_bones
    for nm, (yy, zz) in (("Neck", (ny, nz)), ("Head", (hy, hz))):
        e = eb[nm]; e.use_connect = False
        for c in e.children: c.use_connect = False
        off = e.tail - e.head; roll = e.roll
        hw = arm.matrix_world @ e.head; nh = inv @ Vector((hw.x, yy, zz))
        e.head = nh; e.tail = nh + off; e.roll = roll
    bpy.ops.object.mode_set(mode='OBJECT'); r.upd()
    print("MOVED", {n: tuple(round(x,3) for x in r.wpos(n)) for n in ("Neck","Head")})
# 웨이트 고치기 모듈(선택)
FIX = next((o.split("=",1)[1] for o in OPTS if o.startswith("fix=")), None)
if FIX:
    ns = dict(Vector=Vector, math=math, rest=rest, W0=W0, r=r, me=me, OPTS=OPTS)
    exec(open(os.path.join(HERE, FIX), encoding="utf-8").read(), ns)
    W1 = ns["W1"]
    for o in bodies:   # LOD0 복사본(LOD1/2)도 같은 정점 순서
        if len(o.data.vertices) != len(W1): print("SKIP", o.name); continue
        for i, w in enumerate(W1):
            for g in o.vertex_groups: g.remove([i])
            for k, x in w.items():
                if x > 1e-4:
                    g = o.vertex_groups.get(k) or o.vertex_groups.new(name=k); g.add([i], x, 'REPLACE')
    print("FIXED", sum(1 for i in range(len(W1)) if W1[i] != W0[i]), "verts")
def coords():
    dg = bpy.context.evaluated_depsgraph_get(); e = body.evaluated_get(dg); m = e.to_mesh(); m.calc_loop_triangles()
    co = [mw @ v.co for v in m.vertices]; tri = [tuple(t.vertices) for t in m.loop_triangles]; e.to_mesh_clear(); return co, tri
r.reset(); co0, TRI = coords()
HJ = r.wpos("Head")
zone = set(i for i, c in enumerate(rest) if (c - HJ).length < 0.32)
tri = [t for t in TRI if all(i in zone for i in t)]
edges = [e.vertices[:] for e in me.edges if e.vertices[0] in zone and e.vertices[1] in zone and (co0[e.vertices[0]] - co0[e.vertices[1]]).length > 0.0004]   # 길이 0에 가까운 모서리(베벨 끝)는 늘어남 비율이 무의미
def pairs(co):
    bvh = BVHTree.FromPolygons([tuple(c) for c in co], tri, all_triangles=True)
    return set((i, k) for i, k in bvh.overlap(bvh) if i < k and not (set(tri[i]) & set(tri[k])))
p0 = pairs(co0)
RIGHT = Vector((-1,0,0))
# 실제 동작: 몸 기준 축(Unity Humanoid 근육과 같은 뜻). 목:머리 = 40:60 정도로 나눔
def yaw(S, t=1): s = 1 if S=="L" else -1; r.rot("Neck", UP, 26*s*t); r.rot("Head", UP, 39*s*t)
def nod(t=1): r.rot("Neck", OUT_L, -16*t); r.rot("Head", OUT_L, -26*t)       # 숙이기(앞으로)
def up(t=1): r.rot("Neck", OUT_L, 12*t); r.rot("Head", OUT_L, 20*t)          # 젖히기
def tilt(S, t=1): s = 1 if S=="L" else -1; r.rot("Neck", FWD, -12*s*t); r.rot("Head", FWD, -18*s*t)
def combo(S): yaw(S, 0.8); nod(0.6)
TESTS = [("yawL", lambda: yaw("L")), ("yawR", lambda: yaw("R")), ("nod", nod), ("up", up), ("tiltL", lambda: tilt("L")), ("tiltR", lambda: tilt("R")), ("lookdownL", lambda: combo("L")), ("lookdownR", lambda: combo("R"))]
res = {}
for name, fn in TESTS:
    r.reset(); fn(); co, _ = coords()
    p1 = pairs(co) - p0
    st = sorted(((co[a_] - co[b_]).length / max((co0[a_] - co0[b_]).length, 1e-5) for a_, b_ in edges))
    res[name] = dict(x=len(p1), smin=round(st[len(st)//200], 3), smax=round(st[-len(st)//200], 3))
    if "detail" in OPTS and p1:
        zs = Counter(round(sum(rest[v].z for v in tri[i]) / 3, 2) for i, k in p1)
        print("  ", name, "z", sorted(zs.items())[:12])
print("HOOD", json.dumps(res), "SUM", sum(v["x"] for v in res.values()))
json.dump(res, open(os.path.join(OUT, "hood.json"), "w"), indent=1)
if "render" in OPTS:
    import poses as _p
    TEX = next(o.split("=",1)[1] for o in OPTS if o.startswith("tex="))
    for o in sc.objects:
        if o.type == 'MESH': o.hide_render = "LOD0" not in o.name
    img = lambda n, lin=False: (lambda im: (setattr(im.colorspace_settings, "name", "Non-Color") if lin else None, im)[1])(bpy.data.images.load(os.path.join(TEX, n)))
    mat = bpy.data.materials.new("m"); mat.use_nodes = True; nt = mat.node_tree; p = nt.nodes["Principled BSDF"]
    tb = nt.nodes.new('ShaderNodeTexImage'); tb.image = img("ghost7_base_color.png"); nt.links.new(tb.outputs[0], p.inputs['Base Color'])
    to = nt.nodes.new('ShaderNodeTexImage'); to.image = img("ghost7_orm.png", True); sp = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(to.outputs[0], sp.inputs[0]); nt.links.new(sp.outputs[1], p.inputs['Roughness'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img("ghost7_normal.png", True); nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs[0], nm.inputs['Color']); nt.links.new(nm.outputs[0], p.inputs['Normal'])
    for o in sc.objects:
        if o.type == 'MESH': o.data.materials.clear(); o.data.materials.append(mat)
    c = bpy.data.cameras.new("cam"); c.lens = 70; cam = bpy.data.objects.new("cam", c); sc.collection.objects.link(cam); sc.camera = cam
    for nm_, loc, en in (("key",(1.6,-2.2,2.4),260),("fill",(-2.0,-1.6,1.7),90),("rim",(-0.6,2.2,2.2),260)):
        L = bpy.data.lights.new(nm_, 'AREA'); L.energy = en; L.size = 1.5; lo = bpy.data.objects.new(nm_, L); sc.collection.objects.link(lo); lo.location = loc
        lo.rotation_euler = (Vector((0,0,1.6)) - Vector(loc)).to_track_quat('-Z','Y').to_euler()
    wd = bpy.data.worlds.new("w"); sc.world = wd; wd.use_nodes = True; wd.node_tree.nodes["Background"].inputs[0].default_value = (0.2,0.2,0.22,1)
    sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = sc.render.resolution_y = 520
    try: sc.view_settings.view_transform = 'AgX'
    except TypeError: pass
    shots = [("rest", lambda: None, (0.35,-1.0,1.66)), ("yawL", lambda: yaw("L"), (0.35,-1.0,1.66)), ("yawL_side", lambda: yaw("L"), (1.05,-0.15,1.66)), ("yawR", lambda: yaw("R"), (-0.35,-1.0,1.66)), ("nod", nod, (0.55,-0.9,1.72)), ("lookdownL", lambda: combo("L"), (0.6,-0.9,1.62)), ("tiltL", lambda: tilt("L"), (0.0,-1.05,1.66)), ("back_yawL", lambda: yaw("L"), (-0.45,0.95,1.7))]
    for nm_, fn, loc in shots:
        r.reset(); fn(); cam.location = Vector(loc); cam.rotation_euler = (Vector((0.0,0.0,1.62)) - cam.location).to_track_quat('-Z','Y').to_euler()
        sc.render.filepath = os.path.join(OUT, nm_ + ".png"); bpy.ops.render.render(write_still=True)
r.reset()
EXP = next((o.split("=",1)[1] for o in OPTS if o.startswith("export=")), None)
if EXP:
    for o in sc.objects: o.select_set(o.type in ('ARMATURE','MESH'))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=EXP, use_selection=True, object_types={'ARMATURE','MESH'}, primary_bone_axis='Y', secondary_bone_axis='X', axis_forward='-Z', axis_up='Y', add_leaf_bones=False, apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', bake_anim=False)
    print("EXPORTED", EXP)
