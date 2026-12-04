# 2026-12-04 3차: CrouchWalk <-> CrouchKneelIdle 를 섞은 중간 자세에서 손-몸 거리와 팔 벌림을 잰다.
# 사용: blender -b --factory-startup --python check_blend.py -- <base.blend> <clip_dir> <out.json>
# 섞음은 뼈 국소 위치 lerp + 회전 slerp(Unity 휴머노이드의 근육 공간 섞음과 똑같지는 않은 근사).
# CrouchWalk 는 Unity 루프 구간(53~94)을 3프레임 간격, CrouchKneelIdle 은 40프레임 간격, 가중 25/50/75%.
import bpy, sys, json, math, numpy as np
from mathutils import Vector, Quaternion
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from check_hands import Rig, heads_now, body_fwd, abd, elbow, depth, clearance, TRIM


def grab(rig, act, frames):
    rig.use(act); out = {}
    for f in frames:
        rig.sc.frame_set(f)
        out[f] = {pb.name: (pb.location.copy(), pb.rotation_quaternion.copy()) for pb in rig.arm.pose.bones}
    return out


def apply_mix(rig, pa, pb_, w):
    """pa*(1-w) + pb_*w 자세를 뼈에 직접 넣는다(액션 없음)"""
    a = rig.arm
    if a.animation_data: a.animation_data.action = None
    for pb in a.pose.bones:
        la, qa = pa[pb.name]; lb, qb = pb_[pb.name]
        pb.rotation_mode = 'QUATERNION'
        pb.location = la.lerp(lb, w); pb.rotation_quaternion = qa.slerp(qb, w); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update(); rig.dg.update()


def measure_pose(rig):
    cs = rig.coords(); t = rig.body_tree(cs); t2 = rig.body2_tree(cs); h = heads_now(rig.arm); fw = body_fwd(h); r = {}
    for s in ("Left", "Right"):
        cl, fi = clearance(t2, cs[rig.hand[s]]); r[s + "_clear_mm"] = cl * 1000; r[s + "_bone"] = rig.body2_bone[fi] if fi >= 0 else ""
        r[s + "_fore_mm"] = float(depth(t, cs[rig.fore[s]]).max()) * 1000
        r[s + "_abd"] = abd(h, s, fw); r[s + "_elbow"] = elbow(h, s)
        fore = (h[s + "Hand"] - h[s + "ForeArm"]).normalized()
        r[s + "_fore_down"] = math.degrees(math.asin(-fore.z)); r[s + "_wrist_up_mm"] = (h[s + "Hand"].z - h["Hips"].z) * 1000
    return r


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    rig = Rig(a[0])
    A = rig.import_clip(a[1] + "/ghost7@CrouchWalk.fbx"); B = rig.import_clip(a[1] + "/ghost7@CrouchKneelIdle.fbx")
    fa = list(range(TRIM["CrouchWalk"][0], TRIM["CrouchWalk"][1] + 1, 3)); fb = list(range(int(B.frame_range[0]), int(B.frame_range[1]) + 1, 40))
    PA = grab(rig, A, fa); PB = grab(rig, B, fb)
    R = {}
    for w in (0.25, 0.5, 0.75):
        rows = []
        for x in fa:
            for y in fb:
                apply_mix(rig, PA[x], PB[y], w); m = measure_pose(rig); m["cw"] = x; m["ki"] = y; rows.append(m)
        cl = [min(r["Left_clear_mm"], r["Right_clear_mm"]) for r in rows]; j = int(np.argmin(cl)); jr = rows[j]
        js = "Left" if jr["Left_clear_mm"] <= jr["Right_clear_mm"] else "Right"
        ab = [v for r in rows for v in (r["Left_abd"], r["Right_abd"])]; el = [v for r in rows for v in (r["Left_elbow"], r["Right_elbow"])]
        R[str(w)] = dict(poses=len(rows), left_min_mm=round(min(r["Left_clear_mm"] for r in rows), 1), right_min_mm=round(min(r["Right_clear_mm"] for r in rows), 1), clear_min_mm=round(min(cl), 1), clear_min_at=f"CW{jr['cw']}+KI{jr['ki']} {js}>{jr[js + '_bone']}",
                         poses_under_40=int(sum(c < 40 for c in cl)), fore_max_mm=round(max(max(r["Left_fore_mm"], r["Right_fore_mm"]) for r in rows), 1),
                         abd_max=round(max(ab), 1), abd_mean=round(float(np.mean(ab)), 1), elbow_min=round(min(el), 1), elbow_max=round(max(el), 1),
                         fore_down_min=round(min(r[s + "_fore_down"] for r in rows for s in ("Left", "Right")), 1),
                         wrist_up_max_mm=round(max(r[s + "_wrist_up_mm"] for r in rows for s in ("Left", "Right"))))
        print("BLEND", w, json.dumps(R[str(w)]), flush=True)
    json.dump(R, open(a[2], "w"), indent=1)
    print("BLEND DONE")
