# 2026-12-13 사용자 지시 "모두보정해서 동작에서의 어색함이없게 고쳐놔" — 실제 사람 보행 측정값(Kahn 2019 등)과 비교해 남은 팔 흔들기 차이를 줄인다.
# 입력은 팔을 이미 고친 클립(fix_arm_clips · fix_idle_arms · fix_arm_crouch 결과, _backup_clips_20261213_before_raw 와 같음).
# 팔 사슬 중 Arm(위팔)·ForeArm(아래팔) 회전 키만 다시 쓴다. 다리·골반·척추·머리·어깨·손·손가락 키는 그대로.
#   Walk: 위팔 앞뒤 흔들기(몸통 옆 평면 각 f)를 f' = FWD_SHIFT + SWING * f 로(뒤로 젖힘을 줄이고 조금 앞으로),
#         팔꿈치 굽힘 θ 를 θ' = θmin + ELB * (θ - θmin) 로(앞으로 흔들 때 과하게 접히던 것을 줄임).
#   Run : 팔꿈치가 105° 근처에 굳어 있던 것을 θ' = RUN_ELB + RUN_K * (f - f평균) 으로(앞으로 흔들 때 더 접히고 뒤로 갈 때 펴짐, 범위 약 30°).
# 회전은 프레임마다 그 값만으로 정해지므로(선형 대응) 원래 곡선의 부드러움·반복 이음매가 그대로 남는다.
# 끝에 손-몸(팔 사슬·머리·목 제외) 최소 거리와 손 파고듦을 모든 프레임에서 재서 출력한다(기준: 파고듦 0, 여유 30mm — 7차 기준).
# 사용: blender -b --factory-startup --python refine_swing.py -- <base.blend> <src_dir> <out_dir> [Clip,...] [--dry]
import bpy, sys, os, json, math, numpy as np
from mathutils import Vector, Matrix, Quaternion
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
from common import *
from check_hands import Rig, heads_now, body_fwd, clearance, depth, TRIM
from fix_arm_clips import set_quat_keys, export

SIDES = ("Left", "Right")
CFG = {
    "Walk": dict(mode="walk", shift=4.0, swing=0.75, elb=0.55),
    "Run":  dict(mode="run", run_elb=90.0, run_k=0.32, keep=0.25),
}


def axes(h):
    up = (h["Spine2"] - h["Hips"]).normalized()
    fw = body_fwd(h); fw = (fw - up * fw.dot(up)).normalized()
    lat = fw.cross(up).normalized()   # 몸의 좌우 축이며 '앞으로 흔드는 회전축'(오른손 법칙: -up 을 fw 쪽으로 돌림)
    return up, fw, lat


def flex(h, side, up, fw, lat):
    d = h[side + "ForeArm"] - h[side + "Arm"]
    s = d - lat * d.dot(lat)
    if s.length < 1e-6: return 0.0
    a = math.degrees(s.angle(-up))
    return a if s.dot(fw) >= 0 else -a


def elbow_ang(h, side):
    u = h[side + "ForeArm"] - h[side + "Arm"]; v = h[side + "Hand"] - h[side + "ForeArm"]
    return math.degrees(u.angle(v))


def rotate_bone_world(arm, pb, axis, ang_deg):
    """뼈 머리를 중심으로 아마추어 공간 축 axis 둘레로 ang_deg 돌린다"""
    if abs(ang_deg) < 1e-6: return
    M = pb.matrix.copy(); head = M.translation.copy()
    R = Matrix.Rotation(math.radians(ang_deg), 4, axis)
    pb.matrix = Matrix.Translation(head) @ R @ Matrix.Translation(-head) @ M


class Swing:
    def __init__(self, rig, clip, act):
        self.rig, self.clip, self.act, self.cfg = rig, clip, act, CFG[clip]
        self.f0, self.f1 = int(act.frame_range[0]), int(act.frame_range[1])

    def frames(self):
        return list(range(self.f0, self.f1 + 1))

    def measure(self, act=None):
        rig = self.rig; rig.use(act or self.act); aw = rig.arm.matrix_world.inverted()
        rows = []
        for f in self.frames():
            rig.sc.frame_set(f); h = {k: aw @ v for k, v in heads_now(rig.arm).items()}
            up, fw, lat = axes(h)
            rows.append({s: (flex(h, s, up, fw, lat), elbow_ang(h, s)) for s in SIDES})
        return rows

    def run(self, dry=False, w=None):
        """w: 프레임별 팔꿈치 변경 비율(0~1, 손-몸 여유가 모자란 프레임만 줄인다). 늘 원본(self.src)에서 다시 계산한다"""
        rig = self.rig; arm = rig.arm; c = self.cfg
        if not hasattr(self, "src"): self.src = self.act.copy()
        before = self.measure(self.src)
        if w is None: w = np.ones(len(before))
        stat = {}
        for s in SIDES:
            F = np.array([r[s][0] for r in before]); E = np.array([r[s][1] for r in before])
            lo, hi = (TRIM[self.clip][0] - self.f0, TRIM[self.clip][1] - self.f0 + 1) if self.clip in TRIM else (0, len(F))
            stat[s] = dict(fmean=float(F[lo:hi].mean()), emin=float(np.percentile(E[lo:hi], 2)), emean=float(E[lo:hi].mean()))
        qa = {s: [] for s in SIDES}; qf = {s: [] for s in SIDES}
        rig.use(self.src); aw = arm.matrix_world.inverted()
        for i, f in enumerate(self.frames()):
            rig.sc.frame_set(f)
            h = {k: aw @ v for k, v in heads_now(arm).items()}
            up, fw, lat = axes(h)
            for s in SIDES:
                f_now, e_now = before[i][s]; st = stat[s]
                if c["mode"] == "walk":
                    f_new = c["shift"] + c["swing"] * f_now
                    e_new = st["emin"] + c["elb"] * max(0.0, e_now - st["emin"])
                else:
                    f_new = f_now
                    e_new = c["run_elb"] + c["run_k"] * (f_now - st["fmean"]) + c["keep"] * (e_now - st["emean"])
                e_new = e_now + float(w[i]) * (e_new - e_now)
                pa = arm.pose.bones[s + "Arm"]; pf = arm.pose.bones[s + "ForeArm"]
                rotate_bone_world(arm, pa, lat, f_new - f_now)
                bpy.context.view_layer.update()
                h2 = {k: aw @ v for k, v in heads_now(arm).items()}
                u = (h2[s + "ForeArm"] - h2[s + "Arm"]).normalized(); v = (h2[s + "Hand"] - h2[s + "ForeArm"]).normalized()
                n = u.cross(v)
                if n.length < 0.05:   # 거의 다 폈으면 굽힘 축 = 몸 회전축(앞으로 접힘)
                    n = lat.copy()
                n.normalize()
                rotate_bone_world(arm, pf, n, e_new - elbow_ang(h2, s))
                bpy.context.view_layer.update()
                qa[s].append(pa.rotation_quaternion.copy()); qf[s].append(pf.rotation_quaternion.copy())
        if not dry:
            fr = self.frames()
            for s in SIDES:
                set_quat_keys(self.act, s + "Arm", fr, qa[s]); set_quat_keys(self.act, s + "ForeArm", fr, qf[s])
        after = self.measure()
        return before, after, stat

    def check(self):
        """손-몸 최소 거리(mm)·손 파고듦 최대(mm) — 모든 프레임"""
        rig = self.rig; rig.use(self.act)
        out = []
        for f in self.frames():
            rig.sc.frame_set(f); cs = rig.coords(); tr = rig.body2_tree(cs); tr1 = rig.body_tree(cs)
            row = {}
            for s in SIDES:
                pts = cs[rig.hand[s]]
                cl, _ = clearance(tr, pts[::3]); dp = depth(tr1, pts[::3]).max()
                row[s] = (cl * 1000, dp * 1000)
            out.append(row)
        return out


def summ(rows, s, lo, hi):
    F = np.array([r[s][0] for r in rows])[lo:hi]; E = np.array([r[s][1] for r in rows])[lo:hi]
    return f"앞뒤 {F.min():6.1f}~{F.max():5.1f}(범위 {F.max()-F.min():4.1f}) 팔꿈치 평균 {E.mean():5.1f} {E.min():5.1f}~{E.max():5.1f}(범위 {E.max()-E.min():4.1f})"


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    dry = "--dry" in a; a = [x for x in a if not x.startswith("--")]
    base, src, out = a[0], a[1], a[2]
    only = a[3].split(",") if len(a) > 3 else list(CFG)
    os.makedirs(out, exist_ok=True)
    rig = Rig(base); R = {}
    for clip in only:
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        sw = Swing(rig, clip, act)
        cb = sw.check()
        w = np.ones(sw.f1 - sw.f0 + 1); loop = clip in ("Walk", "Run")
        for it in range(8):
            before, after, stat = sw.run(dry, w)
            ca = sw.check()
            low = np.array([min(r[s][0] for s in SIDES) for r in ca]) < 32.0
            print(f"SWING {clip} 반복 {it}: 32mm 미만 {int(low.sum())}프레임", flush=True)
            if not low.any() or dry: break
            cut = np.zeros(len(w)); cut[low] = 0.25
            k = np.exp(-0.5 * (np.arange(-6, 7) / 2.5) ** 2); k /= k.max()
            pad = np.r_[cut[-6:], cut, cut[:6]] if loop else np.r_[np.zeros(6), cut, np.zeros(6)]
            spread = np.array([np.max(pad[i:i + 13] * k) for i in range(len(cut))])
            w = np.clip(w - spread, 0.0, 1.0)
        lo, hi = (TRIM[clip][0] - sw.f0, TRIM[clip][1] - sw.f0 + 1) if clip in TRIM else (0, len(before))
        for s in SIDES:
            print(f"SWING {clip} {s} 전: {summ(before, s, lo, hi)}")
            print(f"SWING {clip} {s} 후: {summ(after, s, lo, hi)}")
            b = np.array([r[s] for r in cb]); c2 = np.array([r[s] for r in ca])
            print(f"SWING {clip} {s} 손-몸 최소 {b[:,0].min():6.1f} → {c2[:,0].min():6.1f}mm, 30mm 미만 프레임 {int((b[:,0]<30).sum())} → {int((c2[:,0]<30).sum())}, 파고듦 최대 {b[:,1].max():4.1f} → {c2[:,1].max():4.1f}mm")
        R[clip] = dict(stat=stat, clear_after=[[round(r[s][0], 1) for s in SIDES] for r in ca])
        if not dry:
            rig.reset(); export(rig, act, clip, out)
            print("EXPORTED", clip, flush=True)
        rig.reset(); bpy.data.actions.remove(act)
    json.dump(R, open(f"{out}/refine_swing_log.json", "w"), indent=1)
    print("SWING DONE")
