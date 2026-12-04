# 2026-12-04 7차: 클립 FBX(자체 리그 그대로)의 팔 흔들기·팔다리 위상·몸통 움직임을 잰다(VARCO 원본과 비교용). 길이는 mm.
#   blender -b --factory-startup --python measure_motion.py -- <out.json> <이름=fbx경로[@f0-f1]> ...
import bpy, sys, json, math, numpy as np
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]
UP = Vector((0, 0, 1))
def heads(arm): return {pb.name: (arm.matrix_world @ pb.head).copy() for pb in arm.pose.bones}
def rng(x): return round(float(np.max(x) - np.min(x)), 1)
def corr(x, y): return round(float(np.corrcoef(x, y)[0, 1]), 2)
R = {}
for spec in a[1:]:
    name, path = spec.split("=", 1); tr = None
    if "@" in path.split("/")[-1].replace("ghost7@", ""):
        path, t = path.rsplit("@", 1); tr = tuple(int(x) for x in t.split("-"))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); sc = bpy.context.scene
    act = bpy.data.actions[0]; f0, f1 = tr or (int(act.frame_range[0]), int(act.frame_range[1]))
    rest = arm.data.bones
    armlen = sum((rest[b].head_local - rest[c].head_local).length for b, c in (("LeftArm", "LeftForeArm"), ("LeftForeArm", "LeftHand")))
    k = 510.0 / armlen      # VARCO 원본 리그는 크기가 달라서, 최종 리그 팔 길이 510mm 기준으로 맞춘다
    H = []
    for f in range(f0, f1 + 1):
        sc.frame_set(f); H.append(heads(arm))
    fw = Vector()
    for h in H:
        up = (h["Head"] - h["Hips"]).normalized()
        left = (h["LeftUpLeg"] - h["RightUpLeg"]).normalized() + (h["LeftArm"] - h["RightArm"]).normalized()
        v = left.cross(up); v.z = 0; fw += v.normalized()
    fw.z = 0; fw.normalize(); lf = UP.cross(fw).normalized()
    def comp(v): return np.array([v.dot(lf), v.dot(fw), v.z]) * k
    o = dict(frames=[f0, f1], fwd=[round(x, 2) for x in fw])
    for s in ("Left", "Right"):
        sg = 1 if s == "Left" else -1
        W = np.array([comp(h[s + "Hand"] - h["Hips"]) for h in H]); Wc = np.array([comp(h[s + "Hand"] - h[s + "Arm"]) for h in H])
        U = [(h[s + "ForeArm"] - h[s + "Arm"]).normalized() for h in H]
        beta = np.array([math.degrees(math.asin(max(-1, min(1, u.dot(fw))))) for u in U])
        abd = []
        for h, u in zip(H, U):
            up = (h["Head"] - h["Hips"]).normalized(); pd = u - fw * u.dot(fw); pu = -up + fw * up.dot(fw); abd.append(math.degrees(pd.angle(pu)))
        el = np.array([math.degrees((h[s + "ForeArm"] - h[s + "Arm"]).angle(h[s + "Hand"] - h[s + "ForeArm"])) for h in H])
        foot = np.array([(h[s + "Foot"] - h["Hips"]).dot(fw) for h in H]); o2 = "Right" if s == "Left" else "Left"
        foot2 = np.array([(h[o2 + "Foot"] - h["Hips"]).dot(fw) for h in H])
        cl = np.array([comp(h[s + "Arm"] - h["Spine2"]) for h in H])
        o[s] = dict(hand_fwd_mm=rng(W[:, 1]), hand_up_mm=rng(W[:, 2]), hand_side_mm=rng(W[:, 0]),
                    hand_mean=[round(float(x)) for x in (W[:, 0].mean() * sg, W[:, 1].mean(), W[:, 2].mean())],
                    hand_vs_shoulder_fwd_mm=rng(Wc[:, 1]), hand_vs_shoulder_up_mm=rng(Wc[:, 2]),
                    beta=[round(float(beta.min()), 1), round(float(beta.max()), 1)], abd=[round(min(abd), 1), round(max(abd), 1)],
                    elbow=[round(float(el.min()), 1), round(float(el.max()), 1)],
                    corr_hand_samefoot=corr(W[:, 1], foot), corr_hand_oppfoot=corr(W[:, 1], foot2), corr_elbow_handfwd=corr(el, W[:, 1]),
                    shoulder_joint_fwd_mm=rng(cl[:, 1]), shoulder_joint_up_mm=rng(cl[:, 2]))
    yaw = lambda v: math.degrees(math.atan2(v.dot(fw), v.dot(lf)))
    sh = np.array([yaw(h["LeftArm"] - h["RightArm"]) for h in H]); hp = np.array([yaw(h["LeftUpLeg"] - h["RightUpLeg"]) for h in H])
    lean = np.array([math.degrees(math.atan2((h["Neck"] - h["Hips"]).dot(fw), (h["Neck"] - h["Hips"]).z)) for h in H])
    roll = np.array([math.degrees(math.asin(((h["LeftArm"] - h["RightArm"]).normalized()).z)) for h in H])
    hip = np.array([comp(h["Hips"]) for h in H]); head = np.array([comp(h["Head"]) for h in H]); chest = np.array([comp(h["Spine2"] - h["Hips"]) for h in H])
    lfoot = np.array([(h["LeftFoot"] - h["Hips"]).dot(fw) for h in H])
    o["torso"] = dict(shoulder_yaw_deg=rng(sh), hip_yaw_deg=rng(hp), twist_deg=rng(sh - hp), corr_shoulderyaw_leftfoot=corr(sh, lfoot),
                      shoulder_roll_deg=rng(roll), lean_deg=[round(float(lean.min()), 1), round(float(lean.max()), 1)],
                      hips_up_mm=rng(hip[:, 2]), hips_side_mm=rng(hip[:, 0]), head_up_mm=rng(head[:, 2]), head_side_mm=rng(head[:, 0]), head_fwd_mm=rng(head[:, 1]),
                      chest_up_mm=rng(chest[:, 2]), chest_fwd_mm=rng(chest[:, 1]), chest_side_mm=rng(chest[:, 0]))
    R[name] = o; print("M", name, json.dumps(o), flush=True)
json.dump(R, open(a[0], "w"), indent=1)
