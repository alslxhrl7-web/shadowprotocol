# 2026-12-14 GHOST-7 도포 2차: 웅크림·앉기에서 자락이 다리를 덮도록 자락 웨이트만 다시 나눈다.
# 메시 모양·정점 수·UV·뼈·재질은 건드리지 않는다. 탈·복건(머리)도 그대로.
# 입력은 항상 05_final_export/_robe1_backup_20261214/ghost7_final.fbx (1차 도포 정리 결과) → 다시 돌려도 같은 결과.
# 사용: blender -b --factory-startup --python robe_crouch_fix.py -- [diag] [noexport] [norender]
#   diag     : 웨이트를 고치지 않고 1차본 그대로 잰다(렌더 이름은 robe2_before_*)
#   noexport : 05_final_export에 쓰지 않는다(시험)
#   norender : 렌더를 건너뛴다
# 조절 값은 아래 PARAMS. 환경 변수 ROBE2_PARAMS(JSON 파일 경로)로 덮어쓸 수 있다(수치 시험용).
import bpy, os, sys, json, math, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/")
sys.path.insert(0, HERE)
import robe_clean as rc          # 1차 스크립트의 도우미(자세·렌더·메시·검사)를 그대로 쓴다

ROOT, EXP, WORK, REN, PROJ = rc.ROOT, rc.EXP, rc.WORK, rc.REN, rc.PROJ
SRC = EXP + "/_robe1_backup_20261214/ghost7_final.fbx"
CLIPS = PROJ + "/Assets/ShadowProtocol/Animations/Ghost7"      # 읽기만 한다
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
LOG = {}

# ---------------------------------------------------------------- 조절 값
# 자락 종류마다: hip = 아랫단에서 허벅지 몫 가운데 골반으로 돌리는 비율, hip_t0 = 그 섞임이 시작되는 높이(0 위 ~ 1 아랫단)
#               shin = 아랫단에서 허벅지 몫 가운데 정강이로 돌리는 비율, shin_t0 = 시작 높이
#               hip_u0·hip_u1 = 자락 너비 방향으로 hip에 곱하는 값(u0 = 앞쪽/몸 가운데 쪽 가장자리, u1 = 반대쪽 가장자리)
# 2026-12-14 수치 시험(조합 30여 개)으로 고른 값:
#   옆자락: 앞쪽 가장자리는 허벅지를 따르고 뒤쪽 가장자리는 골반에 남아, 허벅지를 들면 부채꼴로 펴져 허벅지 옆을 덮는다
#   뒷자락: 골반을 섞어 접힌 허벅지·종아리 사이에 끼지 않고 엉덩이 아래로 드리운다(더 올리면 달리기 뒤로 찬 다리가 뚫는다)
#   앞자락: 허벅지를 그대로 따르고 아랫단만 정강이에 나눠 무릎 쪽으로 늘어진다(골반을 6%만 섞어도 뚫림이 크게 늘어 넣지 않았다)
PARAMS = {
    "front": dict(hip=0.0, hip_t0=0.0, hip_u0=1.0, hip_u1=1.0, shin=0.4, shin_t0=0.5),
    "side": dict(hip=0.7, hip_t0=0.0, hip_u0=0.2, hip_u1=1.0, shin=0.0, shin_t0=0.5),
    "back": dict(hip=0.45, hip_t0=0.0, hip_u0=0.5, hip_u1=1.0, shin=0.0, shin_t0=0.5),
}
if os.environ.get("ROBE2_PARAMS"):
    for k, v in json.load(open(os.environ["ROBE2_PARAMS"], encoding="utf-8")).items(): PARAMS[k].update(v)
Z_TOP, Z_HEM = 0.97, 0.64
ZCUT = 0.78      # 이 높이 아래에서 다리와 떨어진 천 덩어리 = 자락(1차 정리 뒤 옆자락이 0.78~0.81에서 허벅지 면과 붙어 있다)

# ---------------------------------------------------------------- 자세
rc.POSES.update({
    # 게임 절차 자세 값(CharacterProceduralPose: 허벅지 75·무릎 120·허리 35)
    "crouchgame": [("Spine", 'X', 35), ("LeftUpLeg", 'X', -75), ("LeftLeg", 'X', 120), ("RightUpLeg", 'X', -75), ("RightLeg", 'X', 120)],
    # 깊이 앉기
    "sit": [("Spine", 'X', 30), ("LeftUpLeg", 'X', -110), ("LeftLeg", 'X', 140), ("RightUpLeg", 'X', -110), ("RightLeg", 'X', 140)],
    # 웅크려 걷기 한 장면: 왼다리 앞(허벅지 들림), 오른다리 뒤(무릎 굽힘)
    "crouchwalk": [("Spine", 'X', 30), ("LeftUpLeg", 'X', -85), ("LeftLeg", 'X', 95), ("RightUpLeg", 'X', -5), ("RightLeg", 'X', 95)],
})
STATIC = ["rest", "walk", "run", "crouch", "crouchgame", "sit", "crouchwalk"]
CLIP_ACTIONS = {}

def load_clip(arm, clip):
    """게임 동작 파일에서 동작만 가져온다(딸려 온 물체는 지운다)."""
    path = f"{CLIPS}/ghost7@{clip}.fbx"
    if not os.path.isfile(path): return None
    before = set(bpy.data.objects); acts = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=path)
    new_acts = [a for a in bpy.data.actions if a not in acts]
    for o in [o for o in bpy.data.objects if o not in before]: bpy.data.objects.remove(o, do_unlink=True)
    if not new_acts: return None
    a = max(new_acts, key=lambda x: x.frame_range[1] - x.frame_range[0]); a.use_fake_user = True
    CLIP_ACTIONS[clip] = a
    return a

def apply_pose(arm, name):
    """'walk' 같은 고정 자세, 또는 'clip:CrouchWalk:0.25'(동작 길이의 25% 지점)."""
    if arm.animation_data: arm.animation_data.action = None
    if not name.startswith("clip:"):
        rc.set_pose(arm, name); return
    _, clip, frac = name.split(":"); a = CLIP_ACTIONS[clip]
    rc.reset_pose(arm)
    if not arm.animation_data: arm.animation_data_create()
    arm.animation_data.action = a
    try:
        if getattr(a, "slots", None) and len(a.slots): arm.animation_data.action_slot = a.slots[0]
    except Exception as e: print("slot", e)
    f0, f1 = a.frame_range
    bpy.context.scene.frame_set(int(round(f0 + (f1 - f0) * float(frac))))
    # 제자리에서 보게: 골반의 수평 이동은 뺀다
    bpy.context.view_layer.update()

def clear_pose(arm):
    if arm.animation_data: arm.animation_data.action = None
    rc.reset_pose(arm)

# ---------------------------------------------------------------- 불러오기
def load_src():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC)
    arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
    for img in bpy.data.images:
        base = os.path.splitext(os.path.basename(img.filepath or img.name))[0].replace("ghost7_", "")
        key = {"base_color": "ghost7_base_color", "normal": "ghost7_normal", "orm": "ghost7_orm"}.get(base) or \
              {"base_color": "ghost7_base_color", "normal": "ghost7_normal", "orm": "ghost7_orm"}.get(img.name)
        if key: img.filepath = f"{EXP}/textures/{key}.png"; img.reload()
    return arm, body, hilt

# ---------------------------------------------------------------- 자락 찾기
def panels_of(mesh, robe):
    """자락 6장: 1차와 같은 방법(허리 아래에서 다리와 떨어진 천 덩어리)으로 잡고, 위쪽 이음 구간(천)으로 넓힌다."""
    PW = mesh.PW; seeds, _ = rc.find_panels(mesh, robe, zcut=ZCUT)
    seeds = [s for s in seeds if len(s) >= 60]
    nbr = [[] for _ in range(mesh.nW)]
    for a, b in mesh.edges: nbr[a].append(int(b)); nbr[b].append(int(a))
    vp = np.full(mesh.nW, -1); kinds = []; legs = []; names = []
    for i, s in enumerate(seeds):
        c = PW[s].mean(0); kind = "side" if abs(c[0]) > 0.2 else ("front" if c[1] < 0 else "back")
        kinds.append(kind); legs.append(1 if c[0] > 0 else -1); names.append(kind + ("_L" if c[0] > 0 else "_R")); vp[s] = i
    frontier = [int(v) for s in seeds for v in s]
    low = PW[:, 2] < ZCUT
    while frontier:
        nxt = []
        for v in frontier:
            for u in nbr[v]:
                if vp[u] < 0 and not low[u] and robe[u] > 0.5 and PW[u, 2] < 0.985:
                    vp[u] = vp[v]; nxt.append(u)
        frontier = nxt
    return vp, kinds, legs, names

# ---------------------------------------------------------------- 뚫림 재기(1차와 같은 방법 + 자락별로 나눠 세기)
def measure(arm, body, mesh, panel_face, face_panel, leg_vert, names, pose):
    apply_pose(arm, pose)
    dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); m = ev.to_mesh()
    P = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    PWd = P[mesh.first]; Nd = mesh.normals(PWd)
    sel = [(tuple(int(x) for x in t), fi) for t, fi in zip(mesh.tris, mesh.tri_face) if panel_face[fi]]
    bvh = BVHTree.FromPolygons([Vector(p) for p in PWd], [t for t, _ in sel])
    cnt = 0; worst = 0.0; by = {}
    for v in np.nonzero(leg_vert)[0]:
        o = Vector(PWd[v]); d = Vector(-Nd[v])
        hit = bvh.ray_cast(o + d * 0.002, d, 0.06)
        if hit[0] is not None:
            cnt += 1; worst = max(worst, hit[3]); n = names[face_panel[sel[hit[2]][1]]]; by[n] = by.get(n, 0) + 1
    ev.to_mesh_clear()
    return dict(n=cnt, worst=round(worst + 0.002, 3), by=by)

# ---------------------------------------------------------------- 렌더
def two_tone(body, mesh, robe_face):
    """보기 쉽게: 도포 면은 남색, 나머지는 밝은 회색(내보낸 뒤에만 부른다)."""
    me = body.data
    for nm, col in (("dbg_body", (0.75, 0.75, 0.75, 1)), ("dbg_robe", (0.10, 0.22, 0.60, 1))):
        m = bpy.data.materials.new(nm); m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = col; b.inputs["Roughness"].default_value = 0.6
        me.materials.append(m)
    n0 = len(me.materials) - 2
    for p in me.polygons: p.material_index = n0 + (1 if robe_face[p.index] else 0)

def render_poses(arm, meshes, tag, poses):
    os.makedirs(REN, exist_ok=True)
    co = rc.setup_scene((700, 900))
    for label, pose in poses:
        apply_pose(arm, pose)
        h = arm.matrix_world @ arm.pose.bones["Hips"].head
        t = (h.x, h.y - 0.12, h.z - 0.28)
        rc.views(co, meshes, f"{REN}/robe2_{tag}{label}.png", [(t, az, 6, 1.5) for az in (90, 270, 0, 40)], False)
    clear_pose(arm)

# ---------------------------------------------------------------- 본 작업
if __name__ == "__main__":
    DIAG = "diag" in ARGS
    arm, body, hilt = load_src()
    me = body.data; mesh = rc.Mesh(body); PW = mesh.PW
    img = next(i for i in bpy.data.images if "base_color" in (i.filepath + i.name) and "head" not in (i.filepath + i.name))
    TW, TH = img.size; px = np.empty(TW * TH * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(TH, TW, 4)
    cols = rc.face_colors(mesh, px); r_, g_, b_ = cols.T
    blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6)
    cnt = np.zeros(mesh.nW); cb = np.zeros(mesh.nW)
    for fi, p in enumerate(mesh.wpolys): cnt[p] += 1; cb[p] += blue[fi]
    robe = cb / np.maximum(cnt, 1)
    G, W0 = rc.read_weights(body); gi = {n: i for i, n in enumerate(G)}
    WW = W0[mesh.first].copy()
    vp, kinds, legs, names = panels_of(mesh, robe); in_panel = vp >= 0
    LOG["panels"] = {names[i]: int((vp == i).sum()) for i in range(len(names))}
    LOG["params"] = PARAMS

    # ---- 진단: 지금 웨이트(자락·높이별 평균)
    zb = [(0.64, 0.72), (0.72, 0.80), (0.80, 0.88), (0.88, 0.985)]
    def weight_table(Wx):
        T = {}
        for i, nm in enumerate(names):
            rows = []
            for z0, z1 in zb:
                s = (vp == i) & (PW[:, 2] >= z0 - 0.005) & (PW[:, 2] < z1)
                if not s.any(): rows.append(None); continue
                w = Wx[s].mean(0); top = np.argsort(-w)[:3]
                rows.append({G[j]: round(float(w[j]), 2) for j in top if w[j] > 0.01})
            T[nm] = rows
        return T
    LOG["weights_before"] = weight_table(WW)

    # ---- 뚫림 재는 집합(1차와 같은 정의)
    panel_face = np.array([in_panel[p].all() and PW[p][:, 2].mean() < 0.9 for p in mesh.wpolys])
    face_panel = np.array([vp[p[0]] for p in mesh.wpolys])
    legw = sum(WW[:, gi[n]] for n in ("LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg"))
    leg_vert = (legw > 0.6) & ~in_panel & (robe < 0.3)
    LOG["sets"] = dict(panel_faces=int(panel_face.sum()), leg_verts=int(leg_vert.sum()))

    clip_poses = []
    for clip, fr in (("CrouchWalk", (0.0, 0.17, 0.33, 0.5, 0.67, 0.83)), ("CrouchKneelIdle", (0.0, 0.5)), ("Run", (0.0, 0.25, 0.5, 0.75))):
        if load_clip(arm, clip): clip_poses += [f"clip:{clip}:{f}" for f in fr]
    LOG["clips"] = sorted(CLIP_ACTIONS)
    ALLP = STATIC + clip_poses

    def measure_all():
        R = {p: measure(arm, body, mesh, panel_face, face_panel, leg_vert, names, p) for p in ALLP}
        clear_pose(arm)
        return R
    LOG["pen_before"] = measure_all()

    # ---- 웨이트 다시 나누기: 1차 웨이트에서 '그쪽 허벅지 몫'을 골반·정강이로 일부 돌린다(높이에 따라 부드럽게)
    Wn = WW.copy()
    if not DIAG:
        t = np.clip((Z_TOP - PW[:, 2]) / (Z_TOP - Z_HEM), 0, 1)
        for i, nm in enumerate(names):
            s = vp == i; pr = PARAMS[kinds[i]]
            U, L = ("LeftUpLeg", "LeftLeg") if legs[i] > 0 else ("RightUpLeg", "RightLeg")
            # 자락 너비 방향 위치 u(0 = 앞쪽·몸 가운데 쪽 가장자리, 1 = 반대쪽 가장자리): 옆자락은 앞뒤(y), 앞·뒷자락은 좌우(|x|)
            w = PW[s, 1] if kinds[i] == "side" else np.abs(PW[s, 0])
            lo, hi = np.percentile(w[PW[s, 2] < 0.9], [2, 98]); u_ = rc.smoothstep(0, 1, (w - lo) / max(hi - lo, 1e-4))
            across = pr.get("hip_u0", 1.0) + (pr.get("hip_u1", 1.0) - pr.get("hip_u0", 1.0)) * u_
            e = np.clip(pr["hip"] * across, 0, 1) * rc.smoothstep(pr["hip_t0"], 1.0, t[s]); sh = pr["shin"] * rc.smoothstep(pr["shin_t0"], 1.0, t[s])
            u = WW[s, gi[U]]
            Wn[s, gi[U]] = u * (1 - e) * (1 - sh); Wn[s, gi[L]] += u * (1 - e) * sh; Wn[s, gi["Hips"]] += u * e
        Wn[in_panel] = rc.limit4(Wn[in_panel])
        wchg = np.abs(Wn - WW).max(1) > 1e-4
        rc.write_weights(body, Wn[mesh.inv], np.nonzero(wchg[mesh.inv])[0]); me.update()
        LOG["weights_changed_verts"] = int(wchg.sum())
        LOG["weights_after"] = weight_table(Wn)
        LOG["pen_after"] = measure_all()

    def brief(R):
        out = {p: R[p]["n"] for p in STATIC}
        for c in CLIP_ACTIONS:
            v = [R[p]["n"] for p in R if p.startswith(f"clip:{c}:")]; out["clip_" + c] = v
        return out
    LOG["brief_before"] = brief(LOG["pen_before"])
    if not DIAG: LOG["brief_after"] = brief(LOG["pen_after"])

    # ---- 내보내기(1차와 같은 설정)
    if not DIAG and "noexport" not in ARGS:
        bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_robe2_work.blend")
        for im in bpy.data.images:
            for key in ("ghost7_base_color", "ghost7_normal", "ghost7_orm"):
                if os.path.basename(im.filepath).startswith(key): im.filepath = f"{EXP}/textures/{key}.png"
        COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                      axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                      use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                      add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
                      armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
        clear_pose(arm)
        bpy.ops.object.select_all(action='DESELECT')
        for o in (arm, body, hilt): o.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.fbx(filepath=EXP + "/ghost7_final.fbx", bake_anim=False, **COMMON)
        LOG["exported"] = EXP + "/ghost7_final.fbx"

    # ---- 렌더(내보낸 뒤: 보기용 재질을 입힌다)
    if "norender" not in ARGS:
        robe_face = np.array([robe[p].mean() > 0.5 or in_panel[p].all() for p in mesh.wpolys])
        two_tone(body, mesh, robe_face)
        tag = "before_" if DIAG else os.environ.get("ROBE2_TAG", "")
        poses = [("crouch", "crouch"), ("crouchgame", "crouchgame"), ("sit", "sit"), ("crouchwalk", "crouchwalk"), ("walk", "walk"), ("run", "run")]
        if "CrouchWalk" in CLIP_ACTIONS: poses += [("clip_crouchwalk_a", "clip:CrouchWalk:0.0"), ("clip_crouchwalk_b", "clip:CrouchWalk:0.33")]
        if "CrouchKneelIdle" in CLIP_ACTIONS: poses += [("clip_kneel", "clip:CrouchKneelIdle:0.0")]
        only = os.environ.get("ROBE2_RENDER")
        if only: poses = [p for p in poses if p[0] in only.split(",")]
        render_poses(arm, [body, hilt], tag, poses)

    # ---- 검사: 1차본과 비교(정점 위치·머리 웨이트·뼈·재질·크기가 그대로인지)
    if not DIAG and "noexport" not in ARGS:
        LOG["verify_vs_robe1"] = rc.verify(EXP + "/ghost7_final.fbx", SRC)
    name = "robe_crouch_fix_diag_log.json" if DIAG else ("robe_crouch_fix_trial_log.json" if "noexport" in ARGS else "robe_crouch_fix_log.json")
    json.dump(LOG, open(WORK + "/" + name, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    print("##BRIEF", json.dumps({k: v for k, v in LOG.items() if k.startswith("brief") or k in ("panels", "sets", "clips")}, ensure_ascii=False))
