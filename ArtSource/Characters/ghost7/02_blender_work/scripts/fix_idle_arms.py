# 10차(2026-12-07): 서 있는 대기 클립(Idle1·Idle2)의 팔을 곧게 펴서 몸 옆에 늘어뜨린다(53뼈 클립을 그대로 열어 Arm·ForeArm 회전 키만 바꾼다).
# 원인: 위팔이 안으로 돌아 팔꿈치가 바깥을 보고(팔꿈치 방향의 바깥 성분 0.97), 팔꿈치 16~25° 굽힘, 손바닥이 뒤(안쪽에서 뒤로 65~78°), 벌림 20~23°.
# 방법(프레임·좌우마다, 아마추어 공간. 원래 흔들림은 "평균만 옮기기"로 남긴다):
#   1) 팔꿈치: 클립 평균 굽힘 축(위팔 국소)으로 굽힘 = elbow + keep x (원래 - 원래 평균). 아래팔은 최소 회전으로 옮겨 비틀림을 남긴다.
#   2) 위팔 바깥 돌림: 위팔 축 둘레로 팔 전체를 상수 각만큼 돌린다(팔꿈치가 뒤를 보고 손바닥이 허벅지를 보게). 각은 손바닥 방향 평균이 palm 이 되게 찾는다.
#   3) 휘두름: 원래 위팔 방향의 정면 각·앞뒤 각에 상수를 더해(벌림 평균 abd, 어깨-손목 앞뒤 각 평균 pitch) 어깨 관절 중심 최소 회전.
#      (어깨-손목 방향을 기준으로 하면 Idle2 의 팔꿈치 굽힘 변화가 벌림 흔들림 7°로 옮겨 간다)
#   4) 손-몸 간격이 clear 보다 작은 프레임만 정면 각을 더 벌리고 시간축으로 편다(원형, 반복 이음매 유지).
#   손 국소 회전·어깨·손가락·몸 키는 그대로다(손은 아래팔을 따라간다).
# 사용(blender -b --factory-startup --python fix_idle_arms.py -- ...):
#   fix <src_dir> <out_dir> [Clip,..]         src 의 53뼈 클립을 고쳐 out 에 쓴다(fix_arm_clips.export 설정, 오른손은 ghost7_handR_LOD0 로 뗌)
#   check <before_dir> <after_dir> <out.json>  팔꿈치·벌림·손바닥·손 파고듦·간격·이음매·곡선 차(다시 불러온 FBX)
#   render <before_dir> <after_dir> <out_prefix> 전/후 나란히 앞·옆·뒤 위 25° 3장(Workbench)
# 작업본(ghost7_work.blend, 23뼈)은 열기만 하고 손가락 뼈는 fingers.rig(save=False)로 메모리에서만 넣는다(저장 안 함).
# 경로는 이 파일 위치에서 구한다(다른 스크립트의 C:/Users/mbc 고정 경로를 덮어쓴다).
import bpy, sys, os, math, json, tempfile, numpy as np
from mathutils import Vector, Quaternion
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import common
common.ROOT = os.path.dirname(os.path.dirname(HERE)).replace("\\", "/")
for _k, _d in (("SRC", "01_varco_source"), ("WORK", "02_blender_work"), ("REND", "03_renders_final"), ("EXP", "05_final_export")):
    setattr(common, _k, common.ROOT + "/" + _d)
from common import *
import check_hands as CH, fingers as F, fix_arm_clips as FA

SIDES = ("Left", "Right")
CLIPS = ("Idle1", "Idle2")
# 목표(°, m): 팔꿈치 평균·원래 변화 남기는 비율, 벌림 평균, 어깨-손목 앞뒤 각 평균(+ 앞), 손바닥 방향(안쪽에서 앞으로 +), 손-몸 최소 간격, 목표 곡선 펴기(프레임)
CFG = dict(elbow=6.0, keep=0.4, abd=11.0, pitch=3.0, palm=-10.0, clear=0.013, smooth=1.5)
ARM_KEYS = {f"{s}{b}" for s in SIDES for b in ("Arm", "ForeArm")}


class Rig53(CH.Rig):
    """작업본 + 손가락 뼈 30개(메모리에서만). 측정 메시 LOD0 은 오른손이 붙은 채다"""
    def __init__(self):
        F.rig(save=False)
        tmp = os.path.join(tempfile.mkdtemp(), "w53.blend")
        bpy.ops.wm.save_as_mainfile(filepath=tmp, copy=True)
        super().__init__(tmp)
        os.remove(tmp)
        b = self.arm.data.bones   # 손바닥 법선(손 뼈 국소) = 가운데 손가락 첫마디의 +Z(손가락 +X 회전이 손바닥 쪽 굽힘)
        self.palm = {s: (b[s + "Hand"].matrix_local.inverted().to_3x3() @ b[s + "HandMiddle1"].matrix_local.col[2].xyz).normalized() for s in SIDES}


def frame_of(h, fw, s):
    """몸 좌표계: 위(Head-Hips 를 정면 평면에 투영), 앞(클립 평균), 그 팔 바깥"""
    up = h["Head"] - h["Hips"]; up = (up - fw * up.dot(fw)).normalized()
    right = fw.cross(up)
    return up, (right if s == "Right" else -right)


def angles(c, fw, up, out):
    """방향 c -> (정면 각 φ: 아래에서 바깥으로 +, 앞뒤 각 β: 앞으로 +), 도"""
    c = c.normalized()
    return math.degrees(math.atan2(c.dot(out), -c.dot(up))), math.degrees(math.asin(max(-1.0, min(1.0, c.dot(fw)))))


def from_angles(phi, beta, fw, up, out):
    p, b = math.radians(phi), math.radians(beta)
    return (out * (math.cos(b) * math.sin(p)) - up * (math.cos(b) * math.cos(p)) + fw * math.sin(b)).normalized()


def palm_yaw(n, fw, up, out):
    """손바닥 법선의 수평 방향: 안쪽 = 0, 앞으로 +, 뒤로 -(도)"""
    n = n - up * n.dot(up)
    return math.degrees(math.atan2(n.dot(fw), -n.dot(out)))


class IdleFix:
    def __init__(self, rig, act):
        self.rig, self.act = rig, act
        rig.use(act)
        self.f0, self.f1 = map(int, act.frame_range); self.frames = list(range(self.f0, self.f1 + 1))
        self.fw = CH.clip_fwd(rig, self.f0, self.f1)
        pb = rig.arm.pose.bones; names = [s + b for s in SIDES for b in ("Shoulder", "Arm", "ForeArm", "Hand")] + ["Head", "Hips"]
        self.P = []
        for f in self.frames:
            rig.sc.frame_set(f)
            self.P.append({n: pb[n].matrix.copy() for n in names})
        self.th0 = {s: np.array([self.bend(P, s) for P in self.P]) for s in SIDES}
        u0 = {s: np.array([angles(P[s + "ForeArm"].translation - P[s + "Arm"].translation, self.fw, *frame_of(self.heads(P), self.fw, s)) for P in self.P]) for s in SIDES}
        # 목표 곡선은 시간축으로 살짝 편다(σ CFG smooth, 원형): 원래는 팔꿈치가 메우던 위팔의 잔떨림(Idle2 248~252)이 손에 드러나지 않게
        sm = lambda x: FA.gauss_smooth(x, CFG["smooth"], True)
        self.u0 = {s: np.stack([sm(u0[s][:, 0]), sm(u0[s][:, 1])], 1) for s in SIDES}
        self.th1 = {s: CFG["elbow"] + CFG["keep"] * (sm(self.th0[s]) - self.th0[s].mean()) for s in SIDES}
        # 굽힘 축 = 클립 평균(위팔 국소). 프레임마다 원래 축을 쓰면 굽힘 면의 흔들림이 손에 옮는다(Idle2 249 왼손 손 2차 차분 6mm)
        self.ax = {s: sum(((P[s + "Arm"].to_3x3().inverted() @ self.axis(P, s)) for P in self.P), Vector()).normalized() for s in SIDES}
        self.prm = {s: dict(twist=0.0, dphi=0.0, dbeta=0.0) for s in SIDES}
        self.extra = {s: np.zeros(len(self.frames)) for s in SIDES}   # 간격용 추가 벌림(°)

    @staticmethod
    def heads(P):
        return {n: M.translation for n, M in P.items()}

    @staticmethod
    def axis(P, s):
        S, E, W = (P[s + b].translation for b in ("Arm", "ForeArm", "Hand"))
        return (E - S).cross(W - E).normalized()

    @staticmethod
    def bend(P, s):
        S, E, W = (P[s + b].translation for b in ("Arm", "ForeArm", "Hand"))
        return math.degrees((E - S).angle(W - E))

    def pose(self, i, s):
        """프레임 i, 한쪽 팔의 새 Arm·ForeArm·Hand 행렬(아마추어 공간)"""
        P, p = self.P[i], self.prm[s]
        A0, F0, H0 = P[s + "Arm"], P[s + "ForeArm"], P[s + "Hand"]
        S, E, W = A0.translation, F0.translation, H0.translation
        u, v = E - S, W - E
        a = A0.to_3x3() @ self.ax[s]; a = (a - u.normalized() * a.dot(u.normalized())).normalized()
        Rb = FA.rot_about(E, v.rotation_difference(Quaternion(a, math.radians(self.th1[s][i])) @ u))   # 아래팔을 위팔에서 th1 만큼 굽힌 방향으로
        Rt = FA.rot_about(S, Quaternion(u.normalized(), math.radians(p["twist"])))
        A1, F1 = Rt @ A0, Rt @ Rb @ F0
        H1 = F1 @ F0.inverted() @ H0
        up, out = frame_of(self.heads(P), self.fw, s)
        phi, beta = self.u0[s][i]
        c = from_angles(phi + p["dphi"] + self.extra[s][i], beta + p["dbeta"], self.fw, up, out)
        Rs = FA.rot_about(S, u.rotation_difference(c))   # 바깥 돌림은 위팔 축 둘레라 u 는 그대로다
        return Rs @ A1, Rs @ F1, Rs @ H1

    def stats(self, s, idx=None):
        """평균 (벌림, 어깨-손목 앞뒤 각, 손바닥 방향)"""
        r = []
        for i in (idx if idx is not None else range(len(self.frames))):
            A, Fm, H = self.pose(i, s); h = self.heads(self.P[i]); up, out = frame_of(h, self.fw, s)
            hh = {"Head": h["Head"], "Hips": h["Hips"], s + "Arm": A.translation, s + "ForeArm": Fm.translation}
            r.append((CH.abd(hh, s, self.fw), angles(H.translation - A.translation, self.fw, up, out)[1],
                      palm_yaw(H.to_3x3() @ self.rig.palm[s], self.fw, up, out)))
        return np.array(r).mean(0)

    def solve(self):
        """평균 목표 3개에 상수 3개(돌림, 정면 각, 앞뒤 각)를 뉴턴법으로 맞춘다(수치 미분)"""
        idx = range(0, len(self.frames), 6); goal = np.array([CFG["abd"], CFG["pitch"], CFG["palm"]]); keys = ("dphi", "dbeta", "twist")
        for s in SIDES:
            p = self.prm[s]
            for _ in range(8):
                y0 = self.stats(s, idx); J = np.zeros((3, 3))
                for j, k in enumerate(keys):
                    p[k] += 1.0; J[:, j] = self.stats(s, idx) - y0; p[k] -= 1.0
                d = np.linalg.solve(J, goal - y0)
                for j, k in enumerate(keys): p[k] += float(np.clip(d[j], -40, 40))
                if np.abs(goal - y0).max() < 0.05: break

    def write(self):
        arm = self.rig.arm; Q = {n: [] for n in ARM_KEYS}
        for i in range(len(self.frames)):
            for s in SIDES:
                A, Fm, _ = self.pose(i, s)
                for n, M, Mp in ((s + "Arm", A, self.P[i][s + "Shoulder"]), (s + "ForeArm", Fm, A)):
                    b = arm.data.bones[n]
                    q = ((Mp @ b.parent.matrix_local.inverted() @ b.matrix_local).inverted() @ M).to_quaternion()
                    if Q[n] and q.dot(Q[n][-1]) < 0: q.negate()
                    Q[n].append(q)
        for n, qs in Q.items(): FA.set_quat_keys(self.act, n, self.frames, qs)

    def clearance(self):
        """프레임마다 손(손가락 포함)-몸(팔·머리·목 제외) 최소 간격(m), 좌우"""
        rig = self.rig; rig.use(self.act); out = {s: [] for s in SIDES}
        for f in self.frames:
            rig.sc.frame_set(f); rig.dg.update(); cs = rig.coords(); tree = rig.body2_tree(cs)
            for s in SIDES: out[s].append(CH.clearance(tree, cs[rig.hand[s]])[0])
        return {s: np.array(v) for s, v in out.items()}

    def run(self):
        self.solve(); self.write(); log = []
        for it in range(5):
            cl = self.clearance()
            log.append({s: round(float(cl[s].min()) * 1000, 1) for s in SIDES})
            print("CLEAR", it, log[-1], flush=True)
            if all(cl[s].min() >= CFG["clear"] - 0.0005 for s in SIDES): break
            for s in SIDES:   # 모자란 간격 1mm 당 0.15° 더 벌리고(손이 어깨에서 약 0.55m) 넓혀 편다
                need = np.maximum(0.0, CFG["clear"] + 0.002 - cl[s]) * 1000 * 0.15
                self.extra[s] += FA.gauss_smooth(FA.dilate_signed(need, 6, True), 4.0, True)
            self.write()
        return dict(prm={s: {k: round(v, 2) for k, v in p.items()} for s, p in self.prm.items()},
                    extra_max={s: round(float(self.extra[s].max()), 2) for s in SIDES}, clear_iters=log)


def fix(src, out, only):
    os.makedirs(out, exist_ok=True)
    rig = Rig53(); R = {}; done = []
    for clip in only:
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        R[clip] = IdleFix(rig, act).run(); rig.reset(); done.append(act)
        print("FIXED", clip, json.dumps(R[clip]), flush=True)
    hand_r = split_hand_r(rig.o)   # 내보낼 때만 오른손을 뗀다(fingers.clips 와 같은 메시 구성)
    for clip, act in zip(only, done):
        FA.export(rig, act, clip, out, extra=[hand_r])
    json.dump(R, open(WORK + "/fix_idle_arms_log.json", "w"), indent=1)


# ------------------------------------------------------------------ check
def curves(path):
    """FBX 를 다시 불러와 {(data_path, index): 값 배열}"""
    acts0 = set(bpy.data.actions); before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    for ob in [o for o in bpy.data.objects if o not in before]: bpy.data.objects.remove(ob)
    act = [a for a in bpy.data.actions if a not in acts0][0]
    d = {(fc.data_path, fc.array_index): np.array([k.co[1] for k in fc.keyframe_points]) for fc in fcurves_of(act, act.slots[0])}
    rng = tuple(act.frame_range); bpy.data.actions.remove(act)
    return d, rng


def measure(rig, act):
    rows = CH.measure_clip(rig, act)
    pb = rig.arm.pose.bones; fw = Vector(rows[0]["fwd"]); yaw = {s: [] for s in SIDES}; sh = []
    for r in rows:
        rig.sc.frame_set(r["f"]); h = CH.heads_now(rig.arm); sh.append([*h["LeftArm"], *h["RightArm"]])
        for s in SIDES:
            up, out = frame_of(h, fw, s)
            yaw[s].append(palm_yaw(pb[s + "Hand"].matrix.to_3x3() @ rig.palm[s], fw, up, out))
    return rows, yaw, np.array(sh)


def check(bdir, adir, out):
    rig = Rig53(); R = {}
    for clip in CLIPS:
        S = {}
        for tag, d in (("before", bdir), ("after", adir)):
            act = rig.import_clip(f"{d}/ghost7@{clip}.fbx")
            rows, yaw, sh = measure(rig, act); sm = CH.summarize(clip, rows)
            el = {s: np.array([r[s + "_elbow"] for r in rows]) for s in SIDES}; ab = {s: np.array([r[s + "_abd"] for r in rows]) for s in SIDES}
            S[tag] = dict(sm, sh=sh, **{f"{s}_{k}": [round(float(x.min()), 1), round(float(x.mean()), 1), round(float(x.max()), 1)]
                                        for s in SIDES for k, x in (("elbow", el[s]), ("abd", ab[s]), ("palm", np.array(yaw[s])))})
            S[tag]["fore_max_mm"] = sm["fore_max_mm"]
            rig.reset(); bpy.data.actions.remove(act)
        cb, rb = curves(f"{bdir}/ghost7@{clip}.fbx"); ca, ra = curves(f"{adir}/ghost7@{clip}.fbx")
        diff = {"arm": 0.0, "finger": 0.0, "other": 0.0}
        assert cb.keys() == ca.keys() and rb == ra, "곡선 목록이나 프레임 범위가 다르다"
        for k in cb:
            bone = k[0].split('"')[1] if '"' in k[0] else k[0]; d = float(np.abs(cb[k] - ca[k]).max())
            cat = "arm" if bone in ARM_KEYS and k[0].endswith("rotation_quaternion") else ("finger" if bone in FINGER_BONES else "other")
            diff[cat] = max(diff[cat], d)
        R[clip] = dict(before={k: v for k, v in S["before"].items() if k != "sh"}, after={k: v for k, v in S["after"].items() if k != "sh"},
                       curve_max_diff={k: float(f"{v:.3g}") for k, v in diff.items()}, curves=len(cb), frames=rb,
                       shoulder_head_max_mm=round(float(np.abs(S["before"]["sh"] - S["after"]["sh"]).max()) * 1000, 3))
        print("CHECK", clip, json.dumps(R[clip]), flush=True)
    json.dump(R, open(out, "w"), indent=1)


# ------------------------------------------------------------------ render
SHOTS = {"Idle1": (3, 153, 303), "Idle2": (3, 203, 403)}   # 액션 프레임(= FBX/Unity 프레임 + 3 쯤, 클립 첫 키가 3)
VIEWS = {"front": (0.0, 8.0), "side": (90.0, 8.0), "back25": (180.0, 25.0)}   # (몸 앞에서 돈 각, 올려 본 각): 옆 = 캐릭터 왼쪽, 뒤 위 25° = 게임 카메라


def render(bdir, adir, prefix):
    rig = Rig53(); sc = rig.sc
    for o in bpy.data.objects:
        if (o.type == 'MESH' and o != rig.o) or o.type in ('LIGHT', 'CAMERA'): o.hide_render = True
    sc.render.engine = 'BLENDER_WORKBENCH'; sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'; sh.show_shadows = True; sh.show_object_outline = True
    W, H = 380, 640; sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
    w = bpy.data.worlds.new("bg"); sc.world = w; w.color = (0.18, 0.19, 0.21)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 60
    tmp = os.path.join(tempfile.mkdtemp(), "t.png"); sc.render.filepath = tmp
    acts = {(c, t): rig.import_clip(f"{d}/ghost7@{c}.fbx") for c in SHOTS for t, d in (("before", bdir), ("after", adir))}
    for view, (yaw, pitch) in VIEWS.items():
        rows = []
        for tag in ("before", "after"):
            tiles = []
            for clip, frs in SHOTS.items():
                rig.use(acts[(clip, tag)]); fw = CH.clip_fwd(rig, frs[0], frs[-1])
                for f in frs:
                    sc.frame_set(f); h = CH.heads_now(rig.arm); t = h["Hips"].copy(); t.z = 0.95
                    d = Quaternion((0, 0, 1), math.radians(yaw)) @ fw; d.z = 0; d.normalize()
                    p = math.radians(pitch); cam.location = t + (d * math.cos(p) + Vector((0, 0, math.sin(p)))) * 3.6
                    cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
                    bpy.ops.render.render(write_still=True)
                    im = bpy.data.images.load(tmp); tiles.append(np.array(im.pixels[:], np.float32).reshape(H, W, 4)); bpy.data.images.remove(im)
            rows.append(np.concatenate(tiles, axis=1))
        img = np.concatenate(rows[::-1], axis=0)   # 위 줄 = 전, 아래 줄 = 후(이미지 좌표는 아래에서 위로)
        im = bpy.data.images.new("grid", img.shape[1], img.shape[0], alpha=True)
        im.pixels.foreach_set(img.ravel()); im.filepath_raw = f"{prefix}_{view}.png"; im.file_format = 'PNG'; im.save()
        print("RENDERED", im.filepath_raw, flush=True)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    n = 3 if a[0] == "fix" else 4   # 폴더·파일 인자는 절대 경로로(상대 경로면 FBX 가져오기의 텍스처 경로 풀기가 실패한다)
    a[1:n] = [os.path.abspath(x) for x in a[1:n]]
    if a[0] == "fix": fix(a[1], a[2], a[3].split(",") if len(a) > 3 else CLIPS)
    elif a[0] == "check": check(a[1], a[2], a[3])
    elif a[0] == "render": render(a[1], a[2], a[3])
