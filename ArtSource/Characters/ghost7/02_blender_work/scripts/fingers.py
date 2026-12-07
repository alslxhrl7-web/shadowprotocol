# 손가락 뼈(2026-12-07): 양손에 엄지·검지·가운데·약지·새끼 x 3마디 = 뼈 30개를 넣고, 클립마다 손 자세 키를 넣는다.
#  뼈 이름: <Left|Right>Hand<Thumb|Index|Middle|Ring|Pinky><1~3> (Mixamo식. Unity Humanoid 자동 매핑이 잡는 이름)
#  뼈 축: 뼈 Y = 마디 방향, 뼈 X = 굽힘 축(양손 모두 +X 회전이 손바닥 쪽 굽힘). rest = 메시의 손 모양(refine_parts.FINGERS·THUMB).
#  이완 손("relax")은 rest와 다른 자세다(2차). 메시는 그대로 두고 키로만 만든다.
#  가중치: 마디 부품마다 한 뼈에 1.0(강체). 관절 캡은 관절 축이 중심인 원기둥이라 굽혀도 틈을 메운다(섞으면 캡이 쪼그라든다).
#  자세 값은 POSES 표 하나, 클립별 손은 CLIP_HANDS 표 하나에 있다. 자세의 뜻은 hand()의 FINGERS·THUMB와 같아서
#  뼈로 굽힌 손은 hand(fingers=, thumb=)로 만든 메시와 같은 모양이다(주먹 손 소품과 "grip" 자세가 같다).
# 사용: blender -b --factory-startup --python fingers.py -- rig                               작업본에 뼈·가중치를 넣고 저장
#       blender -b --factory-startup --python fingers.py -- clips <src_dir> <out_dir> [Clip,..]  src의 클립에 손가락 키를 넣어 out에 쓴다
#       blender -b --factory-startup --python fingers.py -- check                             자세별 틈(손가락끼리·손바닥·칼)
#  clips의 src는 손가락 키가 없는 23뼈 클립(05_final_export/_backup_clips_20261207c_prefingers)이다. 몸 키는 읽은 그대로 다시 쓴다.
#  refine_ai_parts.py로 작업본을 다시 만들면 뼈가 23개로 돌아간다. 그 뒤에 rig를 다시 돌린다.
import bpy, sys, os, json, math, numpy as np
from types import SimpleNamespace
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree
from mathutils.bvhtree import BVHTree
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
import refine_parts as RP

NAMES = ("Thumb", "Index", "Middle", "Ring", "Pinky")
KEYS = ("thumb", "index", "middle", "ring", "pinky")     # RP.finger_frames()의 키

# ------------------------------------------------------------------ 자세 표(도)
# 줄마다: 검지·가운데·약지·새끼 굽힘(첫·둘째·끝마디), 벌림 4개(검지→새끼), 비틀림 4개, 엄지(벌림, 숙임, 돌림, 마디 굽힘 2개)
REST = (*(r[7] for r in RP.FINGERS), tuple(r[8] for r in RP.FINGERS), tuple(r[9] for r in RP.FINGERS),
        (RP.THUMB["open"], RP.THUMB["drop"], RP.THUMB["roll"], *RP.THUMB["curl"]))
POSES = {
    "rest":  REST,                                                                                    # 메시에 굳은 모양(뼈의 rest). 키 없는 손
    "relax": ((20, 40, 15), (25, 45, 18), (30, 50, 20), (36, 55, 22), REST[4], REST[5], (-15, 15, 70, 15, 20)),   # 힘 뺀 손(대기·걷기): 둘째마디가 더 굽고 새끼 쪽이 더 감긴다
    "half":  ((46, 54, 38), (52, 58, 40), (58, 62, 42), (60, 62, 44), REST[4], REST[5], (-28, 2, 75, 18, 23)),   # 반쯤 쥔 손(달리기)
    "fist":  ((66, 100, 60), (82, 100, 60), (78, 100, 60), (76, 88, 60), (2, 1, 0, -1), (0, 0, 0, 0), (-11, 37, 65, 25, 35)),   # 주먹
    "open":  ((6, 8, 5), (5, 8, 5), (6, 8, 5), (8, 10, 6), (-7, -2, 3, 9), REST[5], (-35, 8, 45, 4, 6)),         # 편 손(짚기·균형)
    # 칼 쥔 손 = 주먹 손 소품과 같은 값(make_stab_props.py의 fist_fingers()·FIST_THUMB). 자루를 바꾸면 그쪽에서 다시 풀어 옮겨 적는다(check가 대조한다)
    "grip":  ((48, 95, 50), (53, 95, 52), (55, 95, 50), (62, 92, 48), (-2, -1, 2, 6), (0, 0, 0, 0), (-18, 35.8, 65, 33, 20.1)),
}
def mix(a, b, t):
    """두 자세의 사이(t = 0이면 a, 1이면 b)"""
    return tuple(tuple(round((1 - t) * x + t * y, 2) for x, y in zip(ra, rb)) for ra, rb in zip(POSES[a], POSES[b]))
POSES["flinch"] = mix("half", "open", 0.6)    # 맞는 순간 살짝 펴진 손
POSES["palm_on"] = mix("relax", "open", 0.3)  # 팔에 대는 손(막기의 왼손): relax보다 조금 편다

# 클립별 손: (왼손, 오른손, 숨쉬기). 손 = 자세 이름 또는 [(프레임, 자세), ...](사이는 부드럽게 섞는다).
# 숨쉬기 = (첫마디 굽힘 진폭(도), 반복 구간 안의 횟수). 반복 구간은 check_hands.TRIM, 없으면 클립 전체. 횟수가 정수라 이음매가 맞는다
#   대기는 3.4초에 한 번, 걷기·달리기는 한 걸음 주기(두 발)에 한 번이다
_ROLL = [(3, "open"), (18, "open"), (23, "half"), (36, "half"), (46, "relax")]   # 5~17프레임에 두 손으로 짚고, 구르는 동안 오므렸다가 일어서며 푼다
CLIP_HANDS = {
    "Idle1":           ("relax", "relax", (1.5, 3)),
    "Idle2":           ("relax", "relax", (1.5, 4)),
    "CrouchKneelIdle": ("relax", "relax", (1.5, 3)),
    "Walk":            ("relax", "relax", (2.5, 4)),
    "CrouchWalk":      ("relax", "relax", (2.0, 1)),
    "Run":             ("half", "half", (3.0, 1)),
    "Roll":            (_ROLL, _ROLL, None),
    "StandStab":       ([(1, "relax"), (8, "half"), (34, "half"), (42, "relax")], "grip", None),   # 칼은 클립 내내 켜져 있다
    # 칼은 Blender 39프레임(= Unity 클립 38, ParkourTiming.PropsFrame)에 켜진다. 한 프레임 앞(38)에 다 쥐어 두고 32부터 쥐기 시작한다. 왼손은 공중(51~67)에서 펴 균형을 잡고 착지하며 오므린다.
    # 도움닫기(3~33)는 이완 손이다: 반쯤 쥐면 27프레임에 손가락이 허벅지에 27mm 박힌다(이완 손은 4.8mm)
    "JumpStab":        ([(3, "relax"), (46, "relax"), (53, "open"), (65, "open"), (75, "half"), (141, "half"), (153, "relax")],
                        [(3, "relax"), (32, "relax"), (38, "grip"), (153, "grip")], None),
    # 전투 클립(VARCO, 30fps, 1프레임부터). 오른손은 내내 칼을 쥔다. 동작 클립이라 미세 움직임은 없다(Roll·찌르기와 같다)
    "Attack1":  ("half", "grip", None),
    "Attack2":  ("half", "grip", None),
    "Attack3":  ("half", "grip", None),
    "HitReact": ([(1, "half"), (2, "half"), (5, "flinch"), (11, "half")], "grip", None),   # 머리가 4~5프레임에 가장 빨리 밀린다
    "Block":    ("palm_on", "grip", None),   # 왼손은 오른 아래팔 바깥(전투 클립 작업자가 7.5~9cm 뺐다)
}
BREATH_SEG = np.array((1.0, 0.8, 0.5))   # 숨쉬기 진폭의 마디별 비

def vec(p):
    """자세(이름 또는 표의 줄) -> 수 25개: 굽힘 12, 벌림 4, 비틀림 4, 엄지 5"""
    return np.array([x for part in (POSES[p] if isinstance(p, str) else p) for x in part], float)
def tables(v):
    """수 25개 -> hand()·finger_frames()에 넣는 (손가락 표, 엄지 값)"""
    F = [r[:7] + (tuple(v[3 * i:3 * i + 3]), v[12 + i], v[16 + i]) for i, r in enumerate(RP.FINGERS)]
    return F, dict(open=v[20], drop=v[21], roll=v[22], curl=(v[23], v[24]))

def hand_vec(spec, f, side="Left", breath=None):
    """프레임 f의 자세. breath = (진폭, 위상): 손가락마다 조금씩 늦게 오므렸다 편다"""
    v = vec(spec) if isinstance(spec, str) else blend_keys(spec, f)
    if breath:
        amp, ph = breath
        if side == "Right":
            ph -= 0.8
        for i in range(4):
            v[3 * i:3 * i + 3] += amp * math.sin(ph - 0.4 * i) * BREATH_SEG
        v[23:25] += 0.5 * amp * math.sin(ph + 0.4)
    return v

def blend_keys(keys, f):
    """[(프레임, 자세), ...]에서 프레임 f의 자세(두 키 사이는 smoothstep)"""
    k = 0
    while k < len(keys) - 2 and f > keys[k + 1][0]:
        k += 1
    (fa, pa), (fb, pb) = keys[k], keys[k + 1]
    t = min(max((f - fa) / (fb - fa), 0.0), 1.0)
    t = t * t * (3 - 2 * t)
    return vec(pa) * (1 - t) + vec(pb) * t

# ------------------------------------------------------------------ 뼈 행렬
AX = Matrix(((0, 1, 0, 0), (1, 0, 0, 0), (0, 0, -1, 0), (0, 0, 0, 1)))   # 마디 좌표계 -> 뼈 축(뼈 X = 굽힘 축, 뼈 Y = 마디 방향)
FLIP = Matrix.Diagonal((-1, 1, 1, 1))                                     # 오른손: 거울 뒤 X를 뒤집어 오른손 좌표계로

def load_hands(body):
    """작업본 LOD0에서 양손의 손목 기준점 W(왼손 좌표)와 거울을 구한다. W는 기록 값(4자리)에서 시작해 손 정점에 맞춘다"""
    RL = json.load(open(WORK + "/refine_log.json", encoding="utf-8"))["log"]
    arm = bpy.data.objects["Armature"]
    assert np.allclose(np.array(arm.matrix_world), np.eye(4)) and np.allclose(np.array(body.matrix_world), np.eye(4))
    out = []
    for side, X in (("Left", Matrix.Identity(4)), ("Right", mirror(arm))):
        cut = RL[f"hand{side[0]}_cut"]
        H = SimpleNamespace(side=side, X=X, right=side == "Right", half=cut["half"][1:])
        kd = kd_tree(hand_points(body, H))
        def miss(W):
            k = RP.Kit()
            RP.hand(k, W, *H.half, 0)
            return np.array([(Vector(kd.find(X @ v.co)[0]) - X @ v.co)[:] for v in k.bm.verts])
        W = X.inverted() @ Vector(cut["center"])
        d = miss(W).mean(0)                                   # 아마추어 공간의 차. 오른손은 x가 거울이다
        H.W = W + Vector((-d[0] if H.right else d[0], d[1], d[2]))
        H.M0 = RP.T(*H.W)
        H.fit_mm = float(np.linalg.norm(miss(H.W), axis=1).max() * 1000)
        out.append(H)
    return out

def mirror(arm):
    """왼손 좌표 -> 오른손 좌표(refine_ai_parts.py와 같은 거울): x를 뒤집고, 뒤집힌 왼손 손목을 오른손 손목으로 옮긴다"""
    L = Vector(arm.data.bones["LeftHand"].head_local)
    R = Vector(arm.data.bones["RightHand"].head_local)
    return Matrix.Translation(R - Vector((-L.x, L.y, L.z))) @ FLIP

def kd_tree(P):
    kd = KDTree(len(P))
    for i, p in enumerate(P):
        kd.insert(p, i)
    kd.balance()
    return kd

def hand_idx(ob, H):
    """손 정점 번호(ghost7_part = 3이고 그 쪽 x)"""
    me = ob.data
    n = len(me.vertices)
    part, co = np.zeros(n, np.int32), np.empty(n * 3)
    me.attributes["ghost7_part"].data.foreach_get("value", part)
    me.vertices.foreach_get("co", co)
    return np.nonzero((part == 3) & ((co[0::3] < 0) == H.right))[0]

def hand_points(ob, H):
    return [ob.data.vertices[i].co.copy() for i in hand_idx(ob, H)]

def bone_mats(v, H):
    """자세 v일 때 손가락 뼈 15개의 행렬(아마추어 공간, 손목이 rest에 있을 때)"""
    FR = RP.finger_frames(*tables(v), H.M0)
    out = {}
    for key, nm in zip(KEYS, NAMES):
        for k, F in enumerate(FR[key][1]):          # F = 마디 좌표계(왼손 좌표)
            out[f"{H.side}Hand{nm}{k + 1}"] = to_bone(F, H)
    return out

def to_bone(F, H):
    """마디 좌표계 -> 뼈 행렬. 오른손은 거울로 옮긴 뒤 X를 다시 뒤집어 오른손 좌표계로 만든다"""
    if H.right:
        return H.X @ F @ AX @ FLIP
    return F @ AX

def pose_quats(v, H):
    """자세 v를 만드는 뼈별 회전(rest 대비, 포즈 뼈의 rotation_quaternion)"""
    if not hasattr(H, "B0"):
        H.B0 = bone_mats(vec("rest"), H)
    B1 = bone_mats(v, H)
    out = {}
    for n in B1:
        M = local_mat(H.B0, n).inverted() @ local_mat(B1, n)
        assert M.translation.length < 1e-6          # 관절 위치는 자세와 무관하다(회전만)
        out[n] = M.to_quaternion()
    return out

def local_mat(B, n):
    """뼈 n의 행렬을 부모 마디 기준으로(첫마디는 손 뼈가 부모이고 손은 두 자세에서 같으므로 그대로)"""
    if n[-1] == "1":
        return B[n]
    return B[n[:-1] + str(int(n[-1]) - 1)].inverted() @ B[n]

def thumb_twist(v, H):
    """엄지 첫 뼈가 rest에서 제 길이축 둘레로 돈 각(도). Unity Humanoid는 이 축을 담지 못한다(굽힘·벌림만)"""
    q = pose_quats(v, H)[H.side + "HandThumb1"]
    return math.degrees(2 * math.atan2(q.y, q.w))

def hand_mesh(H, detail, v=None):
    """자세 v의 손 메시를 다시 만든다 -> (bmesh(왼손 좌표), 아마추어 공간 정점 좌표)"""
    k = RP.Kit()
    RP.hand(k, H.W, *H.half, detail, *tables(vec("rest") if v is None else v))
    k.finish()
    k.bm.verts.index_update()
    return k.bm, np.array([(H.X @ p.co)[:] for p in k.bm.verts])

def labels(H, detail):
    """다시 만든 rest 손의 정점 좌표와 정점별 뼈 이름. 값을 바꿨을 때 움직이는 정점으로 마디를 가른다(bmesh 정점 번호는 생성 순서와 다르다).
    관절 캡은 먼 쪽 마디와 함께 움직이지 않으므로 가까운 쪽 뼈에, 너클 캡은 첫마디 뼈에 붙는다."""
    A = hand_mesh(H, detail)[1]
    lab = np.full(len(A), H.side + "Hand", object)
    def mark(js, name):
        v = vec("rest")
        v[list(js)] += 7.0
        lab[(hand_mesh(H, detail, v)[1] != A).any(1)] = H.side + "Hand" + name
    for i, nm in enumerate(NAMES[1:]):
        for k, js in enumerate(((12 + i, 3 * i), (3 * i + 1,), (3 * i + 2,))):   # 첫마디 = 벌림·굽힘, 둘째, 끝마디
            mark(js, f"{nm}{k + 1}")
    for k, js in enumerate(((20, 21), (23,), (24,))):                            # 엄지 손허리 = 벌림·숙임
        mark(js, f"Thumb{k + 1}")
    return A, lab

# ------------------------------------------------------------------ rig: 작업본에 뼈·가중치
def rig(save=True):
    bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
    arm = bpy.data.objects["Armature"]
    lods = [bpy.data.objects[f"ghost7_LOD{i}"] for i in range(3)]
    HS = load_hands(lods[0])
    R = dict(W={H.side: [round(x, 5) for x in H.W] for H in HS}, fit_max_mm={H.side: round(H.fit_mm, 4) for H in HS})
    rest0 = {b.name: b.matrix_local.copy() for b in arm.data.bones}
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    EB = arm.data.edit_bones
    FR = RP.finger_frames()
    for H in HS:
        B = bone_mats(vec("rest"), H)
        for key, nm in zip(KEYS, NAMES):
            for k in range(3):
                n = f"{H.side}Hand{nm}{k + 1}"
                eb = EB.get(n) or EB.new(n)
                eb.head, eb.tail = (0, 0, 0), (0, FR[key][2][k], 0)   # 길이를 먼저 주고 행렬로 옮긴다
                eb.matrix = B[n]
                eb.parent = EB[n[:-1] + str(k) if k else H.side + "Hand"]
                eb.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    R["bones"] = len(arm.data.bones)
    R["old_rest_max_diff"] = max(abs(x) for n, m in rest0.items() for row in (arm.data.bones[n].matrix_local - m) for x in row)
    R["finger_rest_max_diff"] = max(abs(x) for H in HS for n, m in bone_mats(vec("rest"), H).items() for row in (arm.data.bones[n].matrix_local - m) for x in row)
    for d, ob in enumerate(lods):
        for H in HS:
            A, lab = labels(H, d)
            kd = kd_tree(A)
            idx = hand_idx(ob, H)
            by, far = {}, 0.0                                 # 뼈 이름 -> 정점 번호들, 가장 먼 짝의 거리
            for vi in idx:
                _, j, dist = kd.find(ob.data.vertices[vi].co)
                far = max(far, dist)
                by.setdefault(lab[j], []).append(int(vi))
            assert far < 1e-4 and len(idx) == len(A), (ob.name, H.side, far, len(idx), len(A))
            for g in ob.vertex_groups:
                if g.name.startswith(H.side + "Hand"):
                    g.remove([int(i) for i in idx])
            for n, vs in by.items():
                g = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
                g.add(vs, 1.0, 'REPLACE')
            R[f"{ob.name}_{H.side}"] = dict(verts=len(idx), match_max_mm=round(far * 1000, 5), per_bone={n: len(vs) for n, vs in sorted(by.items())})
    # 검사: 뼈로 굽힌 손(LOD0)이 같은 자세로 다시 만든 메시와 같은 모양인지(정점 -> 다시 만든 표면까지 거리. 너클 캡은 8각형이 돈 만큼만 다르다)
    dg = bpy.context.evaluated_depsgraph_get()
    def deformed(H):
        dg.update()
        ev = lods[0].evaluated_get(dg)
        m = ev.to_mesh()
        P = [m.vertices[i].co.copy() for i in hand_idx(lods[0], H)]
        ev.to_mesh_clear()
        return P
    for name in POSES:
        for H in HS:
            for n, q in pose_quats(vec(name), H).items():
                arm.pose.bones[n].rotation_quaternion = q
            bm = hand_mesh(H, 0, vec(name))[0]
            bm.transform(H.X)
            tree = BVHTree.FromBMesh(bm)
            dd = np.array([tree.find_nearest(p)[3] for p in deformed(H)]) * 1000
            R[f"pose_{name}_{H.side}_vs_rebuilt_mm"] = dict(median=round(float(np.median(dd)), 5), p99=round(float(np.percentile(dd, 99)), 4), max=round(float(dd.max()), 4))
    for pb in arm.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
    print("RIG", json.dumps(R, indent=1))
    if save:
        bpy.ops.wm.save_as_mainfile(filepath=WORK + "/ghost7_work.blend", compress=True)
        json.dump(R, open(WORK + "/fingers_rig_log.json", "w"), indent=1)
    return R

# ------------------------------------------------------------------ clips: 손가락 키
def set_keys(act, bone, frames, qs):
    """뼈의 회전 키를 프레임마다 쓴다(없으면 곡선을 만든다)"""
    cb = act.layers[0].strips[0].channelbag(act.slots[0])
    path = f'pose.bones["{bone}"].rotation_quaternion'
    for i in range(4):
        fc = cb.fcurves.find(path, index=i) or cb.fcurves.new(path, index=i, group_name=bone)
        fc.keyframe_points.clear()
        fc.keyframe_points.add(len(frames))
        fc.keyframe_points.foreach_set("co", [x for f, q in zip(frames, qs) for x in (f, q[i])])
        for kp in fc.keyframe_points:
            kp.interpolation = 'LINEAR'
        fc.update()

def clips(src, out, only=None):
    from check_hands import Rig, TRIM
    import fix_arm_clips as FA
    os.makedirs(out, exist_ok=True)
    rig = Rig(WORK + "/ghost7_work.blend")
    HS = load_hands(rig.o)
    hand_r = split_hand_r(rig.o)
    R = {}
    for clip, (left, right, breath) in CLIP_HANDS.items():
        if only and clip not in only:
            continue
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        rig.use(act)
        f0, f1 = map(int, act.frame_range)
        frames = list(range(f0, f1 + 1))
        a, b = TRIM.get(clip, (f0, f1))
        for H, spec in zip(HS, (left, right)):
            Q = {}
            for f in frames:
                ph = breath and (breath[0], 2 * math.pi * breath[1] * (f - a) / (b - a))
                for bn, q in pose_quats(hand_vec(spec, f, H.side, ph), H).items():
                    if bn in Q and q.dot(Q[bn][-1]) < 0:
                        q.negate()                          # 이웃 키와 같은 반구로(보간이 먼 길로 돌지 않게)
                    Q.setdefault(bn, []).append(q)
            for bn, qs in Q.items():
                set_keys(act, bn, frames, qs)
        rig.reset()
        FA.export(rig, act, clip, out, extra=[hand_r])
        R[clip] = dict(frames=[f0, f1], loop=[a, b], breath=breath, left=left, right=right)
        print("CLIP", clip, R[clip], flush=True)
        rig.reset()
        bpy.data.actions.remove(act)
    json.dump(R, open(out + "/fingers_clips_log.json", "w"), indent=1)

# ------------------------------------------------------------------ check: 자세별 틈(mm, -는 파고든 깊이)
_CK = {}
def gaps(v, knife=False):
    """자세 v(수 25개)의 틈: 이웃 손가락끼리, 엄지 두 마디-네 손가락, 둘째·끝마디-손바닥, 엄지-손바닥, (knife면) 칼-손가락·칼-손바닥"""
    import bmesh, make_stab_props as SP
    if not _CK:   # 한 번만: 정점의 마디 이름과 칼
        H = SimpleNamespace(side="Left", X=Matrix.Identity(4), right=False, half=(0.041, 0.0304), W=Vector((0, 0, 0)), M0=Matrix.Identity(4))
        lab = labels(H, 0)[1]
        kn = RP.Kit()
        SP.knife(kn, (0, 0, 0), 0)
        kn.finish()
        _CK.update(H=H, knife=SP.shells(kn.bm), palm=lab == "LeftHand",
                   fing=[np.array([l.startswith("LeftHand" + nm) for l in lab]) for nm in NAMES],
                   tips=np.array([l[-1] in "23" and "Thumb" not in l for l in lab]),
                   thumb=np.array([l in ("LeftHandThumb2", "LeftHandThumb3") for l in lab]))
    C = SimpleNamespace(**_CK)
    bm = hand_mesh(C.H, 0, v)[0]
    def only(mask):
        b = bm.copy()
        bmesh.ops.delete(b, geom=[x for x in b.verts if not mask[x.index]], context='VERTS')
        return SP.shells(b)
    r = {f"{NAMES[i]}-{NAMES[i + 1]}": SP.signed(only(C.fing[i]), SP.dense(bm, C.fing[i + 1])) for i in range(1, 4)}
    r["thumb-fingers"] = SP.signed(only(np.any(C.fing[1:], axis=0)), SP.dense(bm, C.thumb))
    r["tips-palm"] = SP.signed(only(C.palm), SP.dense(bm, C.tips))
    r["thumb-palm"] = SP.signed(only(C.palm), SP.dense(bm, C.thumb))
    if knife:
        r["knife-fingers"] = SP.signed(C.knife, SP.dense(bm, ~C.palm))
        r["knife-palm"] = SP.signed(C.knife, SP.dense(bm, C.palm))
    r["thumb-twist-deg"] = round(thumb_twist(v, C.H), 1)
    return r

def check():
    """자세 표 검사: 끝마디 굽힘 <= 둘째마디 + 10도(끝마디만 꺾인 손가락은 없다), grip = 주먹 손 소품, 자세별 틈"""
    import make_stab_props as SP
    for name, p in POSES.items():
        for nm, (c1, c2, c3) in zip(NAMES[1:], p[:4]):
            assert c3 <= c2 + 10, f"{name} {nm}: 끝마디 {c3} > 둘째마디 {c2} + 10"
    g = POSES["grip"]
    for i, r in enumerate(SP.fist_fingers()):
        assert np.allclose(r[7], g[i]) and r[8] == g[4][i] and r[9] == g[5][i], "grip 손가락이 주먹 손 소품과 다르다"
    th = SP.FIST_THUMB
    assert tuple(g[6]) == (th["open"], th["drop"], th["roll"], *th["curl"]), "grip 엄지가 주먹 손 소품과 다르다"
    R = {name: gaps(vec(name), knife=name == "grip") for name in POSES}
    for name, r in R.items():
        print("CHECK", name, r, flush=True)
    return R

if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    if a[0] == "rig":
        rig("--dry" not in a)
    elif a[0] == "clips":
        clips(a[1], a[2], a[3].split(",") if len(a) > 3 else None)
    elif a[0] == "check":
        check()
