# 문 확인 사진(밤 조명 흉내). build_doors.py가 FBX를 낸 뒤 부른다.
# 씬의 벽 상자(scene_all.json의 Level/Walls)를 회색 덩어리로 세우고, 실내·바깥 작업의 FBX를 배경으로 불러 자리·겹침을 본다(불러오기만, 고치지 않음).
import bpy, os, json, math
from mathutils import Vector

def run(SHOTS, WORK, U):
    sc = bpy.context.scene
    os.makedirs(SHOTS, exist_ok=True)
    def flat(name, c, rough=0.7, metal=0.0):
        m = bpy.data.materials.new(name); m.use_nodes = True; bs = m.node_tree.nodes["Principled BSDF"]
        bs.inputs["Base Color"].default_value = (*c, 1); bs.inputs["Roughness"].default_value = rough; bs.inputs["Metallic"].default_value = metal
        return m
    CM = {"wall": flat("c_wall", (0.10, 0.115, 0.14), 0.6, 0.3), "floor": flat("c_floor", (0.20, 0.20, 0.19), 0.75), "plaster": flat("c_plaster", (0.50, 0.51, 0.49), 0.85),
          "ceil": flat("c_ceil", (0.30, 0.30, 0.30), 0.9), "yard": flat("c_yard", (0.07, 0.07, 0.075), 0.85)}
    def cbox(lo, hi, mat):
        bpy.ops.mesh.primitive_cube_add(size=1.0); ob = bpy.context.active_object
        c = [(lo[i] + hi[i]) / 2 for i in range(3)]; s = [abs(hi[i] - lo[i]) for i in range(3)]
        ob.location = U(c); ob.scale = (s[0], s[2], s[1]); ob.data.materials.append(CM[mat]); ob.name = "_ctx"; return ob
    cbox((-16, -0.3, -12), (16, 0, 20.5), "floor"); cbox((-40, -0.3, -20), (-16, -0.002, 20.5), "yard")
    cbox((-16, 3.5, 12), (16, 3.6, 20.5), "ceil"); cbox((-16, 6.0, -12), (16, 6.1, 12), "wall")
    zone = os.path.join(WORK, "scene_all.json")
    for d in json.load(open(zone, encoding="utf-8")):
        if not d.get("active") or d.get("mesh") != "Cube" or abs(d["yaw"]) > 0.5: continue
        p, s_ = d["pos"], d["scale"]; nm = d["path"]
        if nm.startswith("Level/Walls/") and "Bound" not in nm and nm.count("/") == 2:
            annex = p[2] > 12.2 and p[0] < 5.2
            cbox([p[i] - s_[i] / 2 for i in range(3)], [p[i] + s_[i] / 2 for i in range(3)], "plaster" if annex else "wall")
    for a0 in (-12.2, -4.2, 1.8): cbox((a0, 2.3, 14.0), (a0 + 1.8, 3.5, 14.5), "plaster")                  # 칸막이 문 위 머리벽(DoorHeader)
    # 배경: 다른 작업자의 FBX(보안문 문짝·문틀, 외벽 부품). 실패해도 사진은 찍는다
    root = os.path.normpath(os.path.join(WORK, "..", "..", "Assets", "ShadowProtocol", "Art", "Buildings"))
    for rel, keep in (("Interior/BgInterior.fbx", ("SecDoor",)), ("Exterior/BX_Warehouse7.fbx", ("WH7_WallKit",))):
        try:
            before = set(bpy.data.objects)
            bpy.ops.import_scene.fbx(filepath=os.path.join(root, rel))
            for ob in set(bpy.data.objects) - before:
                if not any(ob.name.startswith(k) for k in keep): bpy.data.objects.remove(ob, do_unlink=True)
                else: ob.name = "_ctx_" + ob.name
        except Exception as e: print("[doors] 배경 FBX 불러오기 실패", rel, e)
    sc.render.engine = "CYCLES"; sc.cycles.samples = 64; sc.cycles.use_denoising = True; sc.render.resolution_x = 1280; sc.render.resolution_y = 720
    try:
        pr = bpy.context.preferences.addons["cycles"].preferences
        for t in ("OPTIX", "CUDA"):
            try:
                pr.compute_device_type = t; pr.get_devices()
                if any(d.type == t for d in pr.devices):
                    for d in pr.devices: d.use = True
                    sc.cycles.device = "GPU"; print("[doors] GPU", t); break
            except Exception: pass
    except Exception as e: print("[doors] CPU 렌더", e)
    try: sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception: pass
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.012, 0.018, 0.035, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    def lamp(kind, pos, energy, colr, tgt=None, size=0.3, spot=None):
        l = bpy.data.lights.new("l", kind); l.energy = energy; l.color = colr
        if kind == "AREA": l.size = size
        if kind == "SPOT": l.spot_size = math.radians(spot or 110); l.spot_blend = 0.5; l.shadow_soft_size = 0.15
        if kind == "POINT": l.shadow_soft_size = 0.1
        if kind == "SUN": l.angle = math.radians(1.5)
        ob = bpy.data.objects.new("l", l); sc.collection.objects.link(ob); ob.location = U(pos)
        if tgt is not None: ob.rotation_euler = (U(tgt) - U(pos)).to_track_quat("-Z", "Y").to_euler()
        return ob
    lamp("SUN", (-30, 30, 0), 0.5, (0.55, 0.68, 1.0), tgt=(-16, 0, 6))                                   # 달빛
    for (x, z) in ((-10, -4), (-2, -4), (6, -4), (13, -4), (-10, 6), (-4, 7), (6, 6), (11, 7)):
        lamp("SPOT", (x, 5.4, z), 700, (1.0, 0.84, 0.62), tgt=(x, 0, z), spot=125)                       # 홀 작업등
    for (cx, cz) in ((-11, 17.1), (-3.3, 17.1), (3, 17.1), (-12, 12.9), (-5.5, 12.9), (0.5, 12.9)):
        lamp("AREA", (cx, 3.44, cz), 45, (0.92, 0.96, 1.0), tgt=(cx, 0, cz), size=0.6)                   # 사무동 천장등
    lamp("AREA", (-16.36, 2.55, 12.9), 30, (0.85, 0.92, 1.0), tgt=(-16.36, 0, 12.9), size=0.5)            # 서문 차양 등
    lamp("POINT", (-16.4, 4.3, 1.95), 120, (0.85, 0.92, 1.0)); lamp("POINT", (-19.5, 3.2, 12.0), 25, (1.0, 0.85, 0.65))
    lamp("POINT", (10.5, 2.8, 16.0), 40, (0.7, 0.85, 1.0)); lamp("POINT", (8.0, 2.9, 13.2), 18, (0.6, 0.75, 1.0))
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.clip_start = 0.03
    def shot(tag, pos, tgt, lens=24, exp=0.9):
        sc.view_settings.exposure = exp
        cam.data.lens = lens; cam.location = U(pos); cam.rotation_euler = (U(tgt) - U(pos)).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = os.path.join(SHOTS, tag + ".png"); bpy.ops.render.render(write_still=True); print("[doors] 사진", tag)
    only = os.environ.get("DOOR_SHOTS", "")
    S = [
        ("01_guard_front_room", (-11.3, 1.55, 17.6), (-11.3, 1.15, 14.4), 22, 0.9),
        ("01_guard_side_corridor", (-9.6, 1.6, 12.35), (-11.6, 1.25, 14.3), 20, 0.9),
        ("02_office_front_room", (-3.3, 1.55, 17.6), (-3.3, 1.15, 14.4), 22, 0.9),
        ("02_office_side_leaf", (-1.0, 1.45, 15.6), (-2.0, 1.1, 14.5), 30, 0.9),
        ("03_storage_front_room", (2.7, 1.55, 17.6), (2.7, 1.15, 14.4), 22, 0.9),
        ("03_storage_side_corridor", (0.6, 1.6, 12.3), (2.9, 1.3, 14.3), 20, 0.9),
        ("04_hallcorridor_front_hall", (-5.3, 1.6, 7.2), (-5.3, 1.3, 11.0), 24, 0.6),
        ("04_hallcorridor_side_hall", (-2.6, 1.5, 9.6), (-4.4, 1.1, 11.0), 26, 0.6),
        ("04_hallcorridor_from_corridor", (-3.4, 1.6, 13.7), (-5.6, 1.4, 11.6), 20, 0.9),
        ("05_west_front_yard", (-20.2, 1.6, 12.9), (-16.0, 1.25, 12.9), 24, 1.6),
        ("05_west_side_yard", (-17.6, 1.5, 9.9), (-16.1, 1.15, 12.2), 26, 1.6),
        ("05_west_from_corridor", (-12.4, 1.6, 13.0), (-15.6, 1.35, 12.9), 20, 0.9),
        ("06_secfront_hall", (9.3, 1.6, 7.4), (10.0, 1.4, 11.4), 24, 0.6),
        ("06_secfront_side_hall", (8.4, 1.5, 10.0), (9.5, 1.3, 11.45), 30, 0.6),
        ("06_secfront_inside", (9.2, 1.6, 15.2), (9.2, 1.3, 12.0), 22, 1.4),
        ("07_secside_corridor", (2.2, 1.6, 13.0), (5.4, 1.3, 12.9), 24, 0.9),
        ("07_secside_inside", (8.6, 1.6, 13.3), (6.0, 1.3, 12.7), 22, 1.4),
        ("08_loading_front_hall", (-9.0, 2.0, -0.6), (-15.0, 1.9, -0.8), 20, 0.6),
        ("08_loading_side_hall", (-12.6, 1.6, 3.6), (-15.0, 1.5, 1.3), 26, 0.6),
    ]
    for (tag, pos, tgt, lens, exp) in S:
        if only and not any(k in tag for k in only.split(",")): continue
        shot(tag, pos, tgt, lens, exp)
