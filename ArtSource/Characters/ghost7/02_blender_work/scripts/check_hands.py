# 2026-12-04: 손이 몸을 파고드는 깊이와 팔 벌림 각도를 모든 클립·모든 프레임에서 잰다(팔 동작 고치기 전/후 비교용).
# 사용: blender -b --factory-startup --python check_hands.py -- <base.blend> <clip_dir> <out.json>
#   base.blend: 뼈대·LOD0가 든 작업본 사본(읽기만). clip_dir: ghost7@*.fbx 가 있는 폴더.
# 손 꼭짓점 = 주 뼈가 LeftHand/RightHand, 몸 = 주 뼈가 팔 사슬(Shoulder/Arm/ForeArm/Hand)이 아닌 모든 면(등 팩·허리 포드 포함).
# 깊이: 가장 가까운 몸 면(10cm 안)의 법선 반대쪽이고, 광선 3방향 중 2개 이상이 홀수 교차면 몸 안 → 그 거리.
# 팔 벌림: ShadowProtocolPoseMeasure.Abd 와 같은 정의 — (ForeArm 머리 - Arm 머리)를 정면 평면(forward에 수직)에 투영해
#   몸 아래(-(Head-Hips))와 이루는 각. forward 는 클립 평균 몸 방향(골반·어깨 좌우 축 × 위) — Run 은 -X 로 달리는 클립이라
#   -Y 고정이면 앞뒤 흔들기를 벌림으로 잘못 잰다(Unity 휴머노이드는 몸 방향 기준으로 루트를 맞춘다).
import bpy, sys, os, json, math, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *

ARMSET = {"LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand"}
CLIPS_ALL = ["Run", "CrouchWalk", "Roll", "JumpStab", "StandStab", "Walk", "Idle1", "Idle2", "CrouchKneelIdle"]
STAND = {"Run", "Walk", "Idle1", "Idle2", "StandStab"}
CROUCH = {"CrouchWalk", "CrouchKneelIdle"}
LOOPS = {"Run", "Walk", "CrouchWalk", "Idle1", "Idle2", "CrouchKneelIdle"}
# Unity 가 루프로 쓰는 구간(액션 프레임 = Unity firstFrame/lastFrame + 1, ShadowProtocolGhost7.Trim). 없으면 전체
TRIM = {"Run": (17, 36), "CrouchWalk": (53, 94)}
LIMIT = {**{c: 24.0 for c in STAND}, **{c: 32.0 for c in CROUCH}}
FWD = Vector((0, -1, 0))


class Rig:
    def __init__(self, blend):
        bpy.ops.wm.open_mainfile(filepath=blend)
        self.sc = bpy.context.scene
        self.arm = bpy.data.objects["Armature"]; self.o = bpy.data.objects["ghost7_LOD0"]
        me = self.o.data
        gi = {g.index: g.name for g in self.o.vertex_groups}
        dom = []
        for v in me.vertices:
            d = gi[max(v.groups, key=lambda g: g.weight).group] if v.groups else ""
            dom.append(d[:d.index("Hand") + 4] if "Hand" in d else d)   # 손가락 뼈(LeftHandIndex1 ...)는 손으로 센다
        self.dom = dom
        self.hand = {s: np.array([i for i, d in enumerate(dom) if d == s + "Hand"]) for s in ("Left", "Right")}
        self.fore = {s: np.array([i for i, d in enumerate(dom) if d == s + "ForeArm"]) for s in ("Left", "Right")}
        self.body_polys = [list(p.vertices) for p in me.polygons if not any(dom[i] in ARMSET for i in p.vertices)]
        # 2차(여유 거리): 몸 = 팔 사슬·머리·목이 아닌 면. 가장 가까운 면의 주 뼈 이름도 기록
        NOHEAD = ARMSET | {"Head", "Neck"}
        p2 = [p for p in me.polygons if not any(dom[i] in NOHEAD for i in p.vertices)]
        self.body2_polys = [list(p.vertices) for p in p2]
        self.body2_bone = [dom[p.vertices[0]] for p in p2]
        self.dg = bpy.context.evaluated_depsgraph_get()

    def reset(self):
        a = self.arm
        if a.animation_data: a.animation_data.action = None
        for pb in a.pose.bones:
            pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.scale = (1, 1, 1)

    def import_clip(self, path):
        before = set(bpy.data.objects); acts0 = set(bpy.data.actions)
        bpy.ops.import_scene.fbx(filepath=path)
        for ob in [x for x in bpy.data.objects if x not in before]:
            bpy.data.objects.remove(ob)
        act = [x for x in bpy.data.actions if x not in acts0][0]
        return act

    def use(self, act):
        self.reset(); self.arm.animation_data_create()
        self.arm.animation_data.action = act; self.arm.animation_data.action_slot = act.slots[0]

    def coords(self):
        ev = self.o.evaluated_get(self.dg); m = ev.to_mesh()
        c = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", c); ev.to_mesh_clear()
        return c.reshape(-1, 3)

    def body_tree(self, cs):
        return BVHTree.FromPolygons([tuple(x) for x in cs], self.body_polys)

    def body2_tree(self, cs):
        return BVHTree.FromPolygons([tuple(x) for x in cs], self.body2_polys)


DIRS = (Vector((0.0, 0.0, 1.0)), Vector((0.577, 0.577, 0.577)), Vector((-0.6, 0.0, -0.8)))


def inside(tree, p):
    odd = 0
    for d in DIRS:
        n = 0; q = p.copy()
        for _ in range(40):
            hit = tree.ray_cast(q, d)
            if hit[0] is None: break
            n += 1; q = hit[0] + d * 1e-5
        odd += n % 2
    return odd >= 2


def depth(tree, pts, reach=0.10):
    """점들의 파고든 깊이(m, 0 = 밖). pts: (N,3)"""
    out = np.zeros(len(pts))
    for j, x in enumerate(pts):
        p = Vector(x); loc, nrm, fi, dist = tree.find_nearest(p, reach)
        if loc is None: continue
        if (p - loc).dot(nrm) < -0.0003 and inside(tree, p):
            out[j] = dist
    return out


def clearance(tree, pts, reach=0.12):
    """점들과 몸 표면 사이 최소 거리(m, 몸 안이면 음수, reach 넘으면 reach)와 그 면 번호"""
    best = reach; bf = -1
    for x in pts:
        p = Vector(x); loc, nrm, fi, dist = tree.find_nearest(p, best)
        if loc is None: continue
        d = dist
        if (p - loc).dot(nrm) < -0.0003 and inside(tree, p): d = -dist
        if d < best: best = d; bf = fi
        if best < 0:   # 안에 있으면 남은 점은 더 깊은지만 본다
            pass
    return best, bf


def body_fwd(heads):
    up = (heads["Head"] - heads["Hips"]).normalized()
    left = (heads["LeftUpLeg"] - heads["RightUpLeg"]).normalized() + (heads["LeftArm"] - heads["RightArm"]).normalized()
    f = left.cross(up); f.z = 0
    return f.normalized()


def clip_fwd(rig, f0, f1):
    acc = Vector()
    for f in range(f0, f1 + 1):
        rig.sc.frame_set(f); acc += body_fwd(heads_now(rig.arm))
    acc.z = 0
    return acc.normalized()


def abd(heads, side, FWD=FWD):
    up = (heads["Head"] - heads["Hips"]).normalized()
    d = heads[side + "ForeArm"] - heads[side + "Arm"]
    pd = d - FWD * d.dot(FWD); pu = -up + FWD * up.dot(FWD)
    if pd.length < 1e-6: return 0.0
    return math.degrees(pd.angle(pu))


def elbow(heads, side):
    u = heads[side + "ForeArm"] - heads[side + "Arm"]; v = heads[side + "Hand"] - heads[side + "ForeArm"]
    return math.degrees(u.angle(v))


def heads_now(arm):
    return {pb.name: (arm.matrix_world @ pb.head).copy() for pb in arm.pose.bones}


def measure_clip(rig, act, per_frame=False):
    rig.use(act)
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    fw = clip_fwd(rig, f0, f1)
    rows = []
    for f in range(f0, f1 + 1):
        rig.sc.frame_set(f); rig.dg.update()
        cs = rig.coords(); tree = rig.body_tree(cs); tree2 = rig.body2_tree(cs); h = heads_now(rig.arm)
        r = dict(f=f)
        for s in ("Left", "Right"):
            r[s + "_hand_mm"] = float(depth(tree, cs[rig.hand[s]]).max()) * 1000
            r[s + "_fore_mm"] = float(depth(tree, cs[rig.fore[s]]).max()) * 1000
            cl, fi = clearance(tree2, cs[rig.hand[s]]); r[s + "_clear_mm"] = cl * 1000; r[s + "_clear_bone"] = rig.body2_bone[fi] if fi >= 0 else ""
            r[s + "_abd"] = abd(h, s, fw); r[s + "_elbow"] = elbow(h, s)
            hp = h["Hips"]; r[s + "_u"] = list(h[s + "ForeArm"] - h[s + "Arm"]); r[s + "_w"] = list(h[s + "Hand"] - hp)
        rows.append(r)
    rows[0]["fwd"] = list(fw)
    return rows


def smooth(rows, clip):
    """매끈함: 위팔 방향 2차 차분(°/프레임²) 최대, 손(골반 기준) 위치 2차 차분(mm) 최대. 루프 클립은 끝→처음 이음매도 따로"""
    o = {}
    for key, sc, name in (("_u", None, "jerk_upperarm_deg"), ("_w", 1000.0, "jerk_hand_mm")):
        mx = 0.0; seam = 0.0
        for s in ("Left", "Right"):
            X = np.array([r[s + key] for r in rows])
            if sc is None: X = X / np.linalg.norm(X, axis=1, keepdims=True)
            d2 = np.linalg.norm(X[2:] - 2 * X[1:-1] + X[:-2], axis=1)
            mx = max(mx, float(d2.max()))
            if clip in LOOPS:
                fr = [r["f"] for r in rows]; a_, b_ = TRIM.get(clip, (fr[0], fr[-1])); ia, ib = fr.index(a_), fr.index(b_)
                Y = np.concatenate([X[ib - 1:ib + 1], X[ia:ia + 2]])
                seam = max(seam, float(np.linalg.norm(Y[2:] - 2 * Y[1:-1] + Y[:-2], axis=1).max()))
        f = (lambda x: round(math.degrees(x), 2)) if sc is None else (lambda x: round(x * sc, 1))
        o[name] = f(mx)
        if clip in LOOPS: o[name + "_seam"] = f(seam)
    return o


def summarize(clip, rows):
    hand = [max(r["Left_hand_mm"], r["Right_hand_mm"]) for r in rows]
    fore = [max(r["Left_fore_mm"], r["Right_fore_mm"]) for r in rows]
    ab = [a for r in rows for a in (r["Left_abd"], r["Right_abd"])]
    el = [a for r in rows for a in (r["Left_elbow"], r["Right_elbow"])]
    i = int(np.argmax(hand))
    cl = [min(r["Left_clear_mm"], r["Right_clear_mm"]) for r in rows]; j = int(np.argmin(cl))
    jr = rows[j]; js = "Left" if jr["Left_clear_mm"] <= jr["Right_clear_mm"] else "Right"
    bones = {}
    for r in rows:
        for s in ("Left", "Right"):
            if r[s + "_clear_mm"] < 40: bones[s + ">" + r[s + "_clear_bone"]] = bones.get(s + ">" + r[s + "_clear_bone"], 0) + 1
    lim = LIMIT.get(clip)
    return dict(frames=len(rows), fwd=[round(x, 2) for x in rows[0]["fwd"]], hand_max_mm=round(max(hand), 1), hand_max_frame=rows[i]["f"],
                hand_frames_over_5mm=int(sum(h > 5 for h in hand)), fore_max_mm=round(max(fore), 1),
                clear_min_mm=round(min(cl), 1), clear_min_at=f"{jr['f']} {js}>{jr[js + '_clear_bone']}", clear_frames_under_40=int(sum(c < 40 for c in cl)), clear_under_40_by=bones,
                abd_max=round(max(ab), 1), abd_mean=round(float(np.mean(ab)), 1),
                abd_frames_over=(int(sum(max(r["Left_abd"], r["Right_abd"]) > lim for r in rows)) if lim else None),
                elbow_min=round(min(el), 1), elbow_mean=round(float(np.mean(el)), 1), elbow_max=round(max(el), 1), limit=lim,
                **smooth(rows, clip))


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    rig = Rig(a[0]); cdir = a[1]; out = a[2]
    only = a[3].split(",") if len(a) > 3 else CLIPS_ALL
    R = {}; RAW = {}
    for clip in only:
        p = f"{cdir}/ghost7@{clip}.fbx"
        if not os.path.exists(p): continue
        act = rig.import_clip(p)
        rows = measure_clip(rig, act)
        R[clip] = summarize(clip, rows); RAW[clip] = rows
        print("HANDS", clip, json.dumps(R[clip]), flush=True)
        rig.reset(); bpy.data.actions.remove(act)
    json.dump(dict(summary=R, frames=RAW), open(out, "w"), indent=0)
    print("HANDS DONE", out)
