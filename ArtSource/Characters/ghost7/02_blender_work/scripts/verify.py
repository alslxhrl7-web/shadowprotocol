# re-import exported FBX files and compare against ghost7_work.blend
# 2026-12-07: 기준 뼈대 = 몸 23개 + 손가락 30개(common.BONES_ALL, fingers.py). 클립 9개의 뼈 수와 손가락 곡선도 센다
import bpy, sys, json, numpy as np
from mathutils import Vector
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
R = {}
bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
sc = bpy.context.scene; arm = bpy.data.objects["Armature"]
REST = {b.name: (b.matrix_local.copy(), b.parent.name if b.parent else None) for b in arm.data.bones}
REF = {}
for _, clip in CLIPS:
    act = bpy.data.actions[clip]; arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    f0, f1 = int(act.frame_start), int(act.frame_end)
    fr = sorted(set([f0, (f0 + f1) // 2, f1, f0 + 7]))
    d = {}
    for f in fr:
        sc.frame_set(f); d[f] = {pb.name: (arm.matrix_world @ pb.head).copy() for pb in arm.pose.bones}
    REF[clip] = (f0, f1, d)

def geo(m):
    """정점마다 [월드 좌표 3, 뼈 가중치 53], 루프마다 [정점 번호, 법선 3, UV 2]"""
    me = m.data; n = len(me.vertices); L = len(me.loops); M = np.array(m.matrix_world)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3) @ M[:3, :3].T + M[:3, 3]
    w = np.zeros((n, len(BONES_ALL))); gi = {g.index: BONES_ALL.index(g.name) for g in m.vertex_groups if g.name in BONES_ALL}
    for v in me.vertices:
        for g in v.groups:
            if g.group in gi: w[v.index, gi[g.group]] = g.weight
    vi = np.empty(L, np.int32); me.loops.foreach_get("vertex_index", vi)
    nr = np.empty(L * 3); me.corner_normals.foreach_get("vector", nr)
    uv = np.empty(L * 2); me.uv_layers[0].data.foreach_get("uv", uv)
    return np.hstack([co, w]), np.hstack([vi[:, None], nr.reshape(-1, 3) @ M[:3, :3].T, uv.reshape(-1, 2)])

# 오른손 떼기(common.split_hand_r) 기준값: 작업본 메시를 오른손 / 나머지로 갈라 둔다(정점·루프 순서는 그대로)
SPLIT = {}
for i in range(3):
    o = bpy.data.objects[f"ghost7_LOD{i}"]; V, Lp = geo(o); hand = hand_r_mask(o.data); lh = hand[Lp[:, 0].astype(int)]
    SPLIT[f"ghost7_LOD{i}"] = (V[~hand], Lp[~lh]); SPLIT[f"ghost7_handR_LOD{i}"] = (V[hand], Lp[lh])

def imp(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    a = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    ms = [o for o in bpy.data.objects if o.type == 'MESH']
    return a, ms

a, ms = imp(EXP + "/ghost7_final.fbx")
info = dict(armature=a.name, armature_scale=list(a.scale), bones=len(a.data.bones))
info["bone_names_ok"] = sorted(b.name for b in a.data.bones) == sorted(BONES_ALL)
info["finger_bones"] = sum(b.name in FINGER_BONES for b in a.data.bones)
info["hierarchy_ok"] = all((b.parent.name if b.parent else None) == REST[b.name][1] for b in a.data.bones)
info["rest_max_abs_diff"] = max(max(abs(x) for r in (b.matrix_local - REST[b.name][0]) for x in r) for b in a.data.bones)
meshes = {}
for m in ms:
    co = np.array([(m.matrix_world @ v.co)[:] for v in m.data.vertices])
    dg = {g.index: g.name for g in m.vertex_groups}
    infl = max(len([g for g in v.groups if g.weight > 0]) for v in m.data.vertices)
    meshes[m.name] = dict(tris=sum(len(p.vertices) - 2 for p in m.data.polygons), verts=len(m.data.vertices),
                          scale=[round(x, 4) for x in m.scale], parent=m.parent.name if m.parent else None,
                          height=round(float(co[:, 2].max()), 4), min_z=round(float(co[:, 2].min()), 5),
                          max_influences=infl, armature_mod=any(md.type == 'ARMATURE' for md in m.modifiers),
                          materials=[x.name for x in m.data.materials])
info["meshes"] = meshes
# 떼어 낸 오른손 + 몸 = 작업본 메시인지(같은 순서로 정점 좌표·가중치, 루프 법선·UV를 뺀 최대 차)
by = {m.name: m for m in ms}; split = {}
for nm, (V0, L0) in SPLIT.items():
    if nm not in by: continue
    V, Lp = geo(by[nm]); same = V.shape == V0.shape and Lp.shape == L0.shape
    split[nm] = dict(verts=len(V), loops=len(Lp), same_counts=same)
    if same:
        split[nm].update(pos_max_mm=float(np.abs(V - V0)[:, :3].max() * 1000), weight_max=float(np.abs(V - V0)[:, 3:].max()),
                         normal_max=float(np.abs(Lp - L0)[:, 1:4].max()), uv_max=float(np.abs(Lp - L0)[:, 4:].max()),
                         righthand_weight_min=float(V[:, [3 + i for i, b in enumerate(BONES_ALL) if b.startswith("RightHand")]].sum(1).min()))   # 손 + 손가락 뼈 합
info["hand_split"] = split
info["hand_split_tris_sum"] = {i: sum(meshes[n]["tris"] for n in (f"ghost7_LOD{i}", f"ghost7_handR_LOD{i}") if n in meshes) for i in range(3)}
info["images"] = {i.name: [list(i.size), i.filepath] for i in bpy.data.images}
info["actions"] = [x.name for x in bpy.data.actions]
R["ghost7_final.fbx"] = info
for _, clip in CLIPS:
    a, ms = imp(f"{EXP}/ghost7@{clip}.fbx")
    sc = bpy.context.scene
    act = a.animation_data.action
    f0, f1, d = REF[clip]
    err = 0.0
    for f, heads in d.items():
        sc.frame_set(f)
        for b in BONES:   # 몸 뼈만(작업본 동작에는 손가락 키가 없다)
            err = max(err, ((a.matrix_world @ a.pose.bones[b].head) - heads[b]).length)
    R[f"ghost7@{clip}.fbx"] = dict(action=act.name, frame_range=[round(x, 3) for x in act.frame_range], expected=[f0, f1],
                                   meshes=[(m.name, sum(len(p.vertices) - 2 for p in m.data.polygons)) for m in ms],
                                   bone_pos_max_err_vs_work_m=round(err, 6), armature_scale=list(a.scale),
                                   bones=len(a.data.bones))
# 클립 9개: 뼈 53개, 손가락 회전 곡선 30 x 4개
for clip in ["Run", "CrouchWalk", "Roll", "JumpStab", "StandStab", "Walk", "Idle1", "Idle2", "CrouchKneelIdle"]:
    a, ms = imp(f"{EXP}/ghost7@{clip}.fbx"); act = a.animation_data.action
    fq = sum(1 for fc in fcurves_of(act, act.slots[0]) if "rotation_quaternion" in fc.data_path and fc.data_path.split('"')[1] in FINGER_BONES)
    R.setdefault(f"ghost7@{clip}.fbx", {}).update(bones=len(a.data.bones), bone_names_ok=sorted(b.name for b in a.data.bones) == sorted(BONES_ALL),
                                                  finger_quat_curves=fq, frame_range=[round(x, 3) for x in act.frame_range])
assert R["ghost7_final.fbx"]["bones"] == 53 and R["ghost7_final.fbx"]["bone_names_ok"] and R["ghost7_final.fbx"]["hierarchy_ok"]
assert R["ghost7_final.fbx"]["hand_split_tris_sum"][0] <= 20000, "LOD0 삼각형 20k 초과"
assert all(v["bones"] == 53 and v["finger_quat_curves"] == 120 for k, v in R.items() if "@" in k)
print("VERIFY", json.dumps(R, indent=1, default=str))
json.dump(R, open(WORK + "/verify_log.json", "w"), indent=1, default=str)
