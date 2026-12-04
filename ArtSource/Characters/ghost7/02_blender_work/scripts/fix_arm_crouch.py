# 웅크린 클립(CrouchWalk, CrouchKneelIdle)의 팔을 손목 목표 위치(2뼈 IK)로 다시 만든다. 기록: ../fix_arm_clips.md (3~7차)
#   계산:     blender -b --factory-startup --python fix_arm_crouch.py -- solve  <최신 base.blend> <원본 클립 폴더> <keys.json>
#   내보내기: blender -b --factory-startup --python fix_arm_crouch.py -- export <refine5 base.blend> <원본 클립 폴더> <keys.json> <out_dir>
# 계산은 최신 손 메시로, 내보내기는 다른 클립 FBX 와 같은 refine5 메시로 한다(뼈대는 같다).
# 원본 클립(_backup_clips_20261204)을 써야 한다: 팔 아닌 뼈는 원본 그대로, 원본 팔은 흔들기 위상 신호로만 쓴다.
import bpy, sys, os, json, math, numpy as np
from mathutils import Vector, Matrix, Quaternion
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import fcurves_of
from check_hands import Rig, TRIM, clearance, depth
import fix_arm_clips as F2
from fix_arm_clips import ClipFix, rot_about, SIDES

# ---- 자세 표: 여기만 고치면 된다 (거리 m, 각도 °) ----
# at    = 손목 목표 위치 (바깥, 앞, 위). 기준은 origin 뼈 머리(기본 골반). 걷기는 흔들기 뒤 끝과 앞 끝의 가운데(높이는 뒤 끝)
#         옆으로 더 빼면 팔이 벌어져 보인다. 몸통이 오른쪽으로 기울어 있어 좌우 높이가 다르다(팔꿈치 굽힘을 비슷하게 맞춘 값).
# swing = 손 앞뒤 흔들기 반폭(원본 VARCO 팔의 위상을 따른다 = 같은 쪽 다리와 반대)
# 그 밖의 키는 TUNE 의 같은 이름 값을 그 손에서만 바꾼다.
POSE = {
    # 7차: 손이 골반 뒤 14cm ~ 앞 34cm 를 오가고(6차는 10cm 라 팔이 굳어 보였다. VARCO 원본은 60cm 이지만 팔을 30~40° 벌린다),
    # 앞으로 갈 때 20cm 올라가 같은 쪽 허벅지 위를 지난다. 더 올리면 팔꿈치가 접혀 위팔이 앞으로 못 나가고 아래팔만 까딱인다
    # 8차: 뒤 끝을 4~5cm 올렸다. 낮으면 목표가 팔 길이를 넘어 팔꿈치가 하한에 13프레임씩 멈춘다.
    # 왼손만 앞에서 2cm 안으로 든다(직선 레일처럼 오가지 않게). 오른손은 허벅지가 가까워 안으로 들면 더 크게 비켜야 한다.
    # pole 의 바깥 성분은 벌림이 하한·상한 어디에도 붙지 않는 값이 좌우가 다르다(몸통이 오른쪽으로 기울어서)
    "CrouchWalk": {"Left": dict(at=(0.27, 0.12, -0.08), swing=0.27, lift=0.16, tuck=0.02, pole=(0.0, -1.0, -0.5)),
                   "Right": dict(at=(0.29, 0.12, -0.14), swing=0.27, lift=0.15)},
    "CrouchKneelIdle": {
        # 세운 왼 무릎에 손목·아래팔 끝을 걸치고 손은 무릎을 넘어 앞으로 숙인다(경계하며 기다리는 자세).
        # 손목은 무릎 관절의 바깥 7cm·뒤 10cm(무릎 윗면). 7차의 바깥 9cm 는 정면에서 손이 무릎 밖으로 튀어나와 보였고,
        # 5cm 는 걷기와 75% 섞인 자세에서 손이 세운 허벅지 윗면을 2~5mm 파고든다(얹은 손이 허벅지 옆의 걷는 손 쪽으로 내려가는 길이라서).
        # 손은 거의 수평으로 둔다: 더 숙이면 손가락 끝이 먼저 허벅지에 닿아 섞음 여유가 준다
        # 무릎 관절 조금 뒤에서 위로 올리며 걸리지 않는 첫 높이를 찾으므로 아래팔이 무릎에 닿기 직전에 멈춘다
        "Left": dict(origin="LeftLeg", at=(0.07, -0.10, 0.0), swing=0.0, dodge=(0.0, 0.0, 1.0), dodge_step=0.002, clear=0.006,
                     # 상체가 무릎 쪽으로 10cm 오가는 만큼 팔꿈치가 27~76°로 접혔다 펴진다. 묶지 않는다(6b 에서 묶었다가 손이 무릎에서 미끄러져 반려)
                     hand=((0.0, 1.0, -0.1), (0.0, -0.1, -1.0))),
        # 손이 골반에 고정이면 상체가 숨 쉬고 무게를 옮겨도 팔만 굳어 보인다 → 어깨 움직임의 대부분을 따라가게 한다
        # 어깨를 7프레임 늦게 60%만 따라가야 팔꿈치가 접혔다 펴진다(바로 80% 따라가면 팔이 통째로 옮겨져 팔꿈치 변화가 3°뿐이다)
        "Right": dict(at=(0.29, -0.04, -0.14), swing=0.05, follow=0.6, lag=7, pole=(-0.1, -1.0, -0.3)),
    },
}
TUNE = dict(
    origin="Hips",          # at 의 기준 뼈
    lift=0.0, tuck=0.0,     # 흔들기 앞 끝에서 손을 올리는 높이·안으로 들이는 거리
    follow=0.0, lag=0,      # 손이 상체 움직임을 따라가는 비율(0 = 기준 뼈에 고정)·늦게 따라가는 프레임 수
    drag=1.8, drag_lag=3, drag_max=12.0,    # 손목 지연: 아래팔이 움직이는 반대쪽으로 손이 처지는 정도·늦는 프레임 수·한계(°). 없으면 마네킹 손처럼 보인다
    hand=None,              # 손 방향 (장축, 손바닥이 보는 쪽). None = 아래팔을 따라 늘어뜨리고 손바닥은 몸 쪽
    clear=0.03,             # 손-몸 최소 거리. 6차까지는 42.5mm 였지만 그러면 손이 허벅지 옆을 지나가지 못해 흔들기를 못 한다
    fore_ok=0.001,          # 아래팔이 몸에 파고들어도 되는 깊이
    abd=(7.0, 13.0),        # 위팔 벌림 허용 범위: 아래는 몸통에 파고들지 않게, 위는 사용자 요구(붙인 팔, 15° 이하)
    theta=(18.0, 135.0),    # 팔꿈치 굽힘 범위: 다 펴면 굽힘 방향이 불안정하다(VARCO 원본 최소 15~20°)
    pole=(-0.15, -1.0, -0.5),   # 팔꿈치가 향할 쪽 (바깥, 앞, 위): 뒤·조금 안쪽·아래. 바깥으로 두면 벌림이 늘 상한에 붙는다. 뒤 성분을 빼면 손이 어깨 아래를 지날 때 방향이 뒤집혀 팔이 튄다
    swivel_step=5.0, swivel_max=90.0, swivel_refine=8,      # 팔꿈치를 돌려 보는 간격·한계·경계 이분 횟수
    dodge=(0.4, 0.0, 1.0), dodge_step=0.005, dodge_max=0.25,    # 다리에 걸리면 손을 비키는 방향 (바깥, 앞, 위)·간격·상한. 뒤로 비키면 흔들기가 깎이고 바깥으로 비키면 정면에서 아래팔이 벌어진다
    widen=2, sigma=2.0, margin=0.002, blend=8, swing_sigma=1.5,     # 시간축 펴기(프레임)·여유·루프 구간 밖과 섞는 폭
)
# 팔꿈치 굽힘 축(위팔 뼈 국소). 클립마다 달라 팔꿈치 방향이 흔들려서, 가장 많이 굽히는 Run 원본의 평균으로 통일
N_LOC = {"Left": Vector((-0.326, 0.945, 0.0)).normalized(), "Right": Vector((-0.326, -0.945, 0.0)).normalized()}
PALM_REST = Vector((0.0, 0.0, -1.0))    # 기본 자세(T)에서 손바닥이 보는 쪽
UP = Vector((0.0, 0.0, 1.0))


def turn(a0, b0, a1, b1):
    """서로 수직인 단위 벡터 쌍 (a0, b0)을 (a1, b1)로 보내는 회전 행렬"""
    A = Matrix((a0, b0, a0.cross(b0))).transposed()
    B = Matrix((a1, b1, a1.cross(b1))).transposed()
    return B @ A.transposed()


class CrouchArms(ClipFix):
    def __init__(self, rig, clip, act):
        super().__init__(rig, clip, act)
        self.P = POSE[clip]
        tr = TRIM.get(clip)
        self.loop = (self.frames.index(tr[0]), self.frames.index(tr[1])) if tr else (0, len(self.frames) - 1)
        self.dodge = {s: np.zeros(len(self.frames)) for s in SIDES}     # 프레임별로 손을 비킨 거리
        self.sig = {s: self.swing_signal(s) for s in SIDES}
        # 어깨가 기준 뼈에 대해 평균 자리에서 벗어난 만큼. follow 배 해서 손에 더하면 손이 상체 움직임(숨쉬기·무게 옮기기)을 따라간다
        rel = {s: [h[s + "Arm"] - h[self.opt(s, "origin")] for h in self.H] for s in SIDES}
        self.sway = {s: [v - sum(rel[s], Vector()) / len(rel[s]) for v in rel[s]] for s in SIDES}
        self.drag = {s: [Vector()] * len(self.frames) for s in SIDES}   # 프레임별로 손 장축에 더할 처짐 벡터

    def opt(self, s, key):
        """그 손에만 준 값이 있으면 그것, 없으면 TUNE 값"""
        return self.P[s].get(key, TUNE[key])

    def local(self, s, v):
        """골반 기준 (바깥, 앞, 위) → 벡터. 클립 평균 방향을 써서 프레임마다 흔들리지 않는다"""
        left = UP.cross(self.fwd).normalized()
        return (left if s == "Left" else -left) * v[0] + self.fwd * v[1] + UP * v[2]

    def loop_smooth(self, x, widen, sigma):
        """루프 구간 안은 원형으로 펴서 이음매를 맞추고, 구간 밖은 따로 편 값과 blend 프레임에 걸쳐 섞는다"""
        def sm(v, circ): return F2.gauss_smooth(F2.dilate_signed(v, widen, circ), sigma, circ)
        a, b = self.loop
        if b - a + 1 == len(x): return sm(x, True)
        y = sm(x, False)
        seg = sm(x[a:b + 1], True)
        for i in range(max(a - TUNE["blend"], 0), min(b + TUNE["blend"], len(x) - 1) + 1):
            w = 1.0 - max(a - i, i - b, 0) / TUNE["blend"]
            y[i] = (1.0 - w) * y[i] + w * seg[(i - a) % len(seg)]
        return y

    def swing_signal(self, s):
        """원본 위팔의 앞뒤 각을 -1~1 로. 같은 쪽 다리와 반대 위상이어야 한다(상관 < 0)"""
        be = np.array([math.degrees(math.asin(self._uv(i, s, self.M[i])[0].dot(self.fwd))) for i in range(len(self.frames))])
        a, b = self.loop
        be = self.loop_smooth(be - be[a:b + 1].mean(), 0, TUNE["swing_sigma"])
        foot = [(self.H[i][s + "Foot"] - self.H[i]["Hips"]).dot(self.fwd) for i in range(a, b + 1)]
        print("PHASE", self.clip, s, "팔 앞뒤 vs 같은 쪽 발 상관", round(float(np.corrcoef(be[a:b + 1], foot)[0, 1]), 2), flush=True)
        return np.clip(be / np.abs(be[a:b + 1]).max(), -1.0, 1.0)

    def target(self, i, s, dodge):
        """손목 목표 위치. 걷기는 골반 기준이라 척추가 튀는 루프 이음매에서도 손이 이어진다"""
        g = self.sig[s][i]
        w = ((g + 1.0) / 2.0) ** 2      # 앞으로 갈수록 손이 올라가고 안으로 든다(팔꿈치가 굽는다). 뒤 끝에서는 0
        x, y, z = self.P[s]["at"]
        at = (x - self.opt(s, "tuck") * w, y + self.P[s]["swing"] * g, z + self.opt(s, "lift") * w)
        return (self.H[i][self.opt(s, "origin")] + self.sway[s][(i - self.opt(s, "lag")) % len(self.frames)] * self.opt(s, "follow")
                + self.local(s, at) + self.local(s, self.opt(s, "dodge")) * dodge)

    def elbow(self, i, s, S, n, c, r):
        """어깨-손목 축 둘레로 팔꿈치를 돌려, 벌림이 허용 범위에 드는 것 중 pole 쪽에 가장 가까운 위치"""
        f, upv, out = self.frame_axes(i, s)
        pole = self.local(s, self.opt(s, "pole"))
        e0 = (pole - n * pole.dot(n)).normalized()
        lo, hi = TUNE["abd"]
        def at(deg):
            E = S + n * c + (Quaternion(n, math.radians(deg)) @ e0) * r
            u = (E - S).normalized()
            abd = math.degrees(math.atan2(u.dot(out), -u.dot(upv)))
            return max(lo - abd, abd - hi, 0.0), E, abd
        step = TUNE["swivel_step"]
        steps = int(TUNE["swivel_max"] / step)
        best = at(0.0)
        for k in sorted(range(-steps, steps + 1), key=abs):
            got = at(k * step)
            if got[0] < best[0]: best = got
            if got[0] > 0.0: continue
            if k != 0:      # 5° 계단이 떨림이 되지 않게, 범위에 드는 경계를 이분으로 찾는다
                bad, good = (k - math.copysign(1, k)) * step, k * step
                for _ in range(TUNE["swivel_refine"]):
                    mid = (bad + good) / 2
                    if at(mid)[0] == 0.0: good = mid
                    else: bad = mid
                best = at(good)
            break
        return best[1], best[2]

    def solve(self, i, s, dodge):
        """새 Arm·ForeArm·Hand 행렬(아마추어 공간)과 팔 벌림"""
        M = self.M[i]
        S, E0, W0 = (M[s + k].translation for k in ("Arm", "ForeArm", "Hand"))
        la, lb = (E0 - S).length, (W0 - E0).length
        W = self.target(i, s, dodge)
        far, near = (math.sqrt(la * la + lb * lb + 2 * la * lb * math.cos(math.radians(t))) for t in self.opt(s, "theta"))
        d = min(max((W - S).length, near), far)     # 팔꿈치 범위를 벗어나면 손목이 목표에 못 미치거나 목표를 지나친다
        n = (W - S).normalized()
        c = (la * la - lb * lb + d * d) / (2 * d)
        E, abd = self.elbow(i, s, S, n, c, math.sqrt(max(la * la - c * c, 0.0)))
        u, v = self._uv(i, s, M)
        u2 = (E - S).normalized()
        v2 = (S + n * d - E).normalized()
        # 위팔: (방향, 굽힘 축)을 함께 맞춘다 → 비틀기가 아래팔 방향으로 정해져 팔꿈치가 경첩처럼 굽는다
        n0 = M[s + "Arm"].to_3x3() @ N_LOC[s]
        n0 = (n0 - u * n0.dot(u)).normalized()
        R1 = rot_about(S, turn(u, n0, u2, u2.cross(v2).normalized()).to_quaternion())
        Ma, Mf, Mh = (R1 @ M[s + k] for k in ("Arm", "ForeArm", "Hand"))
        # 아래팔: 목표 방향으로 바로 돌린다. 굽힘 방향은 팔꿈치 위치로 이미 정했으므로 반대로 넘어가지 않는다
        v1 = (Mh.translation - Mf.translation).normalized()
        Mf = rot_about(Mf.translation.copy(), v1.rotation_difference(v2)) @ Mf
        # 손: 원본 손 회전은 새 아래팔과 맞지 않아 손목이 바깥으로 꺾인다 → 방향을 정해 준다(기본은 아래팔을 따라, 손바닥은 몸 쪽)
        bones = self.rig.arm.data.bones
        along0 = (bones[s + "Hand"].head_local - bones[s + "ForeArm"].head_local).normalized()
        hand = self.opt(s, "hand")
        along, palm = (self.local(s, hand[0]).normalized(), self.local(s, hand[1])) if hand else ((v2 + self.drag[s][i]).normalized(), self.local(s, (-1.0, 0.0, 0.0)))
        palm = (palm - along * palm.dot(along)).normalized()
        Mh = Matrix.Translation(S + n * d) @ (turn(along0, PALM_REST, along, palm) @ bones[s + "Hand"].matrix_local.to_3x3()).to_4x4()
        return Ma, Mf, Mh, abd

    def ok(self, i, s, dodge):
        """손이 몸에서 clear 이상 떨어지고 아래팔이 파고들지 않는가"""
        Ma, Mf, Mh, abd = self.solve(i, s, dodge)
        M, cs, L = self.M[i], self.C[i], self.loc[s]
        Th = Mh @ M[s + "Hand"].inverted()
        Tf = Mf @ M[s + "ForeArm"].inverted()
        hand = np.array([Th @ Vector(cs[j]) for j in L["hand_full"]])
        fore = np.array([Tf @ Vector(cs[j]) for j in L["fore_sub"]])
        clear = self.opt(s, "clear")
        return clearance(self.tree2(i), hand, reach=clear + 0.01)[0] >= clear and depth(self.tree(i), fore).max() <= TUNE["fore_ok"]

    def wrist_drag(self, s):
        """아래팔 방향이 프레임마다 바뀌는 양을 펴고 늦춰서, 그 반대쪽으로 손을 처지게 할 벡터"""
        n = len(self.frames)
        V = np.array([(lambda m: (m[2].translation - m[1].translation).normalized())(self.solve(i, s, 0.0)) for i in range(n)])
        dv = np.gradient(V, axis=0)
        dv = np.stack([self.loop_smooth(dv[:, k], 0, TUNE["swing_sigma"]) for k in range(3)], axis=1) * -self.opt(s, "drag")
        cap = math.tan(math.radians(self.opt(s, "drag_max")))
        dv *= np.minimum(1.0, cap / np.maximum(np.linalg.norm(dv, axis=1, keepdims=True), 1e-9))
        a, b = self.loop
        lag = self.opt(s, "drag_lag")
        return [Vector(dv[a + (i - lag - a) % (b - a + 1)] if a <= i <= b else dv[max(i - lag, 0)]) for i in range(n)]

    def fit(self, s):
        """프레임마다 다리에 걸리지 않는 가장 작은 비킴 거리를 찾아 넓히고 편다"""
        self.drag[s] = self.wrist_drag(s)
        need = np.zeros(len(self.frames))
        step, q = self.opt(s, "dodge_step"), 0.0     # 앞 프레임 값에서 이어 찾는다(빠르고, 값이 덜 튄다)
        for i in range(len(need)):
            while q < TUNE["dodge_max"] and not self.ok(i, s, q): q += step
            while q >= step and self.ok(i, s, q - step): q -= step
            need[i] = q
        self.dodge[s] = self.loop_smooth(need, self.opt(s, "widen"), self.opt(s, "sigma")) + np.where(need > 0, self.opt(s, "margin"), 0.0)
        print("FIT", self.clip, s, "비킨 거리 최대 mm", round(float(self.dodge[s].max()) * 1000), flush=True)

    def keys(self):
        """Arm·ForeArm·Hand 국소 회전 쿼터니언. 다른 base 에서 내보내려고 값으로 넘긴다"""
        bones = self.rig.arm.data.bones
        K = {}
        for s in SIDES:
            chain = [s + k for k in ("Shoulder", "Arm", "ForeArm", "Hand")]
            rel = [bones[p].matrix_local.inverted() @ bones[c].matrix_local for p, c in zip(chain, chain[1:])]
            quats = [[], [], []]
            for i in range(len(self.frames)):
                mats = (self.M[i][chain[0]],) + self.solve(i, s, self.dodge[s][i])[:3]
                for k in range(3):
                    quat = (rel[k].inverted() @ mats[k].inverted() @ mats[k + 1]).to_quaternion()
                    if quats[k] and quat.dot(quats[k][-1]) < 0: quat.negate()
                    quats[k].append(quat)
            K.update({chain[k + 1]: [list(x) for x in quats[k]] for k in range(3)})
        return K


def write_keys(act, frames, K):
    fcs = {(fc.data_path, fc.array_index): fc for fc in fcurves_of(act, act.slots[0])}
    for bone, quats in K.items():
        for k in range(4):
            fc = fcs[(f'pose.bones["{bone}"].rotation_quaternion', k)]
            fc.keyframe_points.clear()
            fc.keyframe_points.add(len(frames))
            fc.keyframe_points.foreach_set("co", [x for f, quat in zip(frames, quats) for x in (f, quat[k])])
            for kp in fc.keyframe_points: kp.interpolation = 'LINEAR'
            fc.update()


def solve_all(base, src, keys_path):
    rig = Rig(base)
    R = {}
    for clip in POSE:
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        arms = CrouchArms(rig, clip, act)
        for s in SIDES: arms.fit(s)
        R[clip] = dict(frames=arms.frames, keys=arms.keys())
        rig.reset()
        bpy.data.actions.remove(act)
    json.dump(R, open(keys_path, "w"))


def export_all(base, src, keys_path, out_dir):
    rig = Rig(base)
    os.makedirs(out_dir, exist_ok=True)
    for clip, d in json.load(open(keys_path)).items():
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        assert [int(x) for x in act.frame_range] == [d["frames"][0], d["frames"][-1]], "프레임 범위가 원본과 다름"
        write_keys(act, d["frames"], d["keys"])
        rig.reset()
        F2.export(rig, act, clip, out_dir)
        print("EXPORTED", clip, flush=True)
        rig.reset()
        bpy.data.actions.remove(act)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    {"solve": solve_all, "export": export_all}[a[0]](*a[1:])
