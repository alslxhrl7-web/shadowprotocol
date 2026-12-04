# 2026-12-04: 팔 고친 클립이 팔(Arm·ForeArm·Hand) 말고는 원본과 같은지 확인한다.
# 사용: blender -b --factory-startup --python verify_arm_clips.py -- <base.blend> <before_dir> <after_dir> <out.json>
# 모든 프레임에서 팔 뼈를 뺀 모든 뼈 머리 위치 최대 차(m), 어깨(Shoulder) 회전 차, 프레임 범위·FBX 시간 일치를 잰다.
import bpy, sys, json
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from check_hands import Rig, heads_now, CLIPS_ALL
a = sys.argv[sys.argv.index('--') + 1:]
rig = Rig(a[0]); bdir, adir, out = a[1], a[2], a[3]
ARM = {s + k for s in ("Left", "Right") for k in ("Arm", "ForeArm", "Hand")}
R = {}
for clip in CLIPS_ALL:
    A = rig.import_clip(f"{bdir}/ghost7@{clip}.fbx"); Bc = rig.import_clip(f"{adir}/ghost7@{clip}.fbx")
    rng = (tuple(A.frame_range), tuple(Bc.frame_range))
    err = 0.0; sh = 0.0; armd = 0.0
    for f in range(int(A.frame_range[0]), int(A.frame_range[1]) + 1):
        rig.use(A); rig.sc.frame_set(f); ha = heads_now(rig.arm)
        qa = {s: rig.arm.pose.bones[s + "Shoulder"].matrix.to_quaternion() for s in ("Left", "Right")}
        ta = {s: rig.arm.pose.bones[s + "Hand"].tail.copy() for s in ("Left", "Right")}
        rig.use(Bc); rig.sc.frame_set(f); hb = heads_now(rig.arm)
        qb = {s: rig.arm.pose.bones[s + "Shoulder"].matrix.to_quaternion() for s in ("Left", "Right")}
        for k in ha:
            if k not in ARM: err = max(err, (ha[k] - hb[k]).length)
        for s in qa: sh = max(sh, qa[s].rotation_difference(qb[s]).angle)
        for s in ("Left", "Right"): armd = max(armd, (ha[s + "Hand"] - hb[s + "Hand"]).length)
    R[clip] = dict(frame_range_before=rng[0], frame_range_after=rng[1], nonarm_head_max_err_m=round(err, 6),
                   shoulder_rot_max_deg=round(sh * 57.2958, 4), wrist_moved_max_m=round(armd, 3))
    print("VERIFY", clip, R[clip], flush=True)
    rig.reset(); bpy.data.actions.remove(A); bpy.data.actions.remove(Bc)
json.dump(R, open(out, "w"), indent=1)
