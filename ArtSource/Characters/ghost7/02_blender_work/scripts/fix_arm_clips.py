# 2026-12-04: 클립의 팔 사슬(Arm·ForeArm 회전)만 고쳐 손이 몸을 파고들지 않고 팔 벌림이 게임 상한 안에 들게 한다.
# 사용: blender -b --factory-startup --python fix_arm_clips.py -- <base.blend> <src_dir> <out_dir> [Clip,Clip,...] [--lift-only]
#   base.blend: 뼈대·LOD0 작업본 사본(읽기만, 저장 안 함). src_dir: 원래 ghost7@*.fbx. out_dir: 고친 FBX를 쓸 곳.
# 방법(프레임·좌우마다, 아마추어 공간):
#   1) 몸 좌표계: forward = 클립 평균 몸 방향, up = Head-Hips(정면 평면 투영), out = 그 팔의 바깥쪽.
#   2) 위팔 방향 u = (a 바깥, b 앞, c 아래). 정면 평면 각 φ = atan2(a, c) 를 부드러운 상한으로 줄이고(b 는 그대로)
#      어깨 관절을 중심으로 최소 회전 R1 을 Arm 에 준다(아래팔·손은 따라감).
#   3) 팔꿈치: 클립 평균 굽힘 축(위팔 국소 좌표)으로 목표 굽힘 θ' 까지 ForeArm 을 돌린다(R2). 손은 아래팔 국소 회전 그대로.
#   4) 손(+아래팔) 꼭짓점을 원래 자세의 변형 좌표에서 뼈와 함께 강체로 옮겨, 몸(팔 사슬 아닌 면) BVH 로 깊이를 잰다.
#      파고드는 프레임은 작은 보정(dφ 바깥, dβ 앞뒤, dθ 팔꿈치) 후보를 비용 순으로 시험해 처음 빠지는 것을 고르고,
#      보정 곡선을 시간축으로 넓혀(±2) 가우시안으로 편다(루프 클립은 원형). 남은 프레임이 없을 때까지 반복.
#   5) Arm·ForeArm 회전 키만 다시 쓰고(다리·골반·척추·머리·루트·어깨·손 키는 원본 그대로) add_clips.py 와 같은 설정으로 내보낸다.
# 2차(2026-12-04 오후): 게임 리타깃·자세 보정이 손·허벅지를 1~3cm 옮겨 다시 파고들어서,
#   반복·대기 클립(Run, Walk, CrouchWalk, CrouchKneelIdle, Idle1, Idle2)은 손-몸(팔 사슬·머리·목 제외) 최소 거리 ≥ 40mm(탐색 42.5mm)를 목표로.
#   - 긴 실패 구간은 8프레임 조각으로 나눠 앞 조각과 비슷한 보정을 고르고, 증분은 ±4 넓혀 σ3 으로 편다(smooth_off).
#   - Run·CrouchWalk 는 Unity 루프 구간(check_hands.TRIM) 안을 원형으로 펴고, 밖 8프레임은 서서히 섞는다(이음매 유지).
#   - 팔꿈치는 굽힘 축 기준 부호 있는 각의 "변화량"으로 돌린다(거의 펴졌을 때 아래팔이 반대로 넘어가 튀던 문제, 보정 0 이면 원래 그대로).
#   반드시 원본 클립(_backup_clips_20261204)을 src 로 쓴다.
# 칼 높이(2026-12-04 밤): STAB_LIFT 에 있는 클립(JumpStab)은 위 단계 뒤에 StabLift 가 칼끝을 표적 높이에서 멈추게 고친다.
#   --lift-only 는 위 단계를 건너뛴다(src 가 이미 팔을 고친 클립일 때). 원본에서 전부 돌린 결과와 같다(JumpStab 으로 확인).
import bpy, sys, os, json, math, numpy as np
from mathutils import Vector, Matrix, Quaternion
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
from check_hands import Rig, heads_now, body_fwd, depth, clearance, LIMIT, CLIPS_ALL, TRIM

SIDES = ("Left", "Right")
# 클립별 설정: cap(부드러운 상한, °)·knee(그 아래는 그대로)·scale(φ 배율)·elbow(팔꿈치 목표 방식)·loop
CFG = {
    "Run":             dict(cap=20.0, knee=12.0, scale=0.75, elbow=("run", 92.0, 0.25), elbow_min=76.0, twist=0.35, loop=True),
    "Walk":            dict(cap=20.5, knee=13.0, scale=1.0, elbow=("add", 6.0), loop=True),
    "Idle1":           dict(cap=21.0, knee=15.0, scale=1.0, elbow=("add", 0.0), loop=True),
    "Idle2":           dict(cap=21.0, knee=15.0, scale=1.0, elbow=("add", 0.0), loop=True),
    "StandStab":       dict(cap=21.0, knee=15.0, scale=1.0, elbow=("add", 0.0), loop=False),
    "CrouchWalk":      dict(cap=29.0, knee=22.0, scale=1.0, elbow=("add", 6.0), loop=True),
    "CrouchKneelIdle": dict(cap=29.0, knee=22.0, scale=1.0, elbow=("add", 0.0), loop=True),
    "Roll":            dict(cap=None, loop=False, elbow=("add", 0.0)),
    "JumpStab":        dict(cap=None, loop=False, elbow=("add", 0.0)),
}
HAND_OK = 0.0012     # 탐색 단계 손 허용 깊이(m) - 최종 목표 5mm 보다 여유
# 2차(2026-12-04 오후): 게임의 휴머노이드 리타깃·자세 보정이 손·허벅지를 1~3cm 옮겨 다시 파고듦 →
#   반복·대기 동작은 "손-몸(팔 사슬·머리·목 제외) 최소 거리 ≥ 40mm" 를 목표로(2.5mm 여유를 두고 42.5mm).
#   StandStab·JumpStab·Roll 은 1차 기준(파고듦 ≤ 5mm) 그대로.
CLEAR = {"Run": 0.0425, "Walk": 0.0425, "CrouchWalk": 0.0425, "CrouchKneelIdle": 0.0425, "Idle1": 0.0425, "Idle2": 0.0425}
FORE_OK = 0.008      # 아래팔은 되도록(필수 아님)
# 칼 높이(2026-12-04): 손을 바닥까지 내려찍는 클립은 쥔 칼(ghost7_prop_knife.fbx)이 바닥에 묻힌다 → 칼끝을 표적(쓰러진 경비 가슴)에서 멈춘다. StabLift 참고
#   win: 가중이 0→1(내려찍기), 1(꽂은 채), 1→0(뽑기)로 바뀌는 프레임 4개. 둘째 값이 내려찍는 순간(이벤트 시점)이고 표적도 그 프레임에서 정한다.
#     뽑기는 상체가 돌아 일어서기 시작하는 프레임부터 길게 잡는다(늦게 짧게 뽑으면 팔이 갑자기 펴지고 그 전에 위팔이 어깨 높이로 뜬다)
#   ease_in·ease_out: 내려찍기·뽑기 가중 곡선(EASE의 이름). 내려찍기는 끝에서 가장 빨라야 찌르기로 읽힌다(smooth는 내려놓는 동작이 된다).
#     내려찍는 동안 칼은 시작 프레임의 치켜든 자세(어깨 기준)에서 표적으로 이 가중만큼 간다
#   arc: 내려찍는 손목 길(0 = 직선: 손이 어깨 앞을 스쳐 팔꿈치가 접혔다 펴진다, 1 = 어깨 둘레 호: 팔꿈치 굽힘이 고르다)
#   fwd·side·height: 표적 = 내려찍는 순간 골반에서 진행 방향 앞, 오른쪽(m), 바닥 위(m)
#   push·push_frames: 꽂은 뒤 칼끝을 더 밀어 넣는 깊이(m)와 그 프레임 수 - 밀고 멈춘다(박았다 되돌리면 칼이 빠지는 것처럼 보인다)
#   shoulder_drop·punch_lean·punch_frames: 내려찍는 순간 오른 어깨를 내리는 거리(m), 상체를 더 숙이는 각(도), 그것을 되돌리는 프레임 수
#     - 충격은 몸으로 준다. 숙임을 키우면 머리가 올라온 오른팔을 덮으므로 어깨(쇄골)를 내린다
#   pull·pull_lean: 뽑을 때 칼을 제 축 방향으로 빼는 거리(m), 상체를 뒤로 젖히는 각(도, 뽑기 중간에 가장 크다) - 뒤로 당겨 뽑는다
#   down: 꽂힌 칼이 수평에서 내려간 각(도). 기운 쪽(몸 안쪽)은 원본 그대로
#   swivel: 쥔 손을 칼 축 둘레로 돌리는 각(도). 칼끝과 칼 방향은 그대로이고 아래팔과 팔꿈치가 손을 따라 돈다. 0이면 팔꿈치가 어깨 위로 솟아
#     숙인 머리를 가린다. 팔꿈치만 어깨-손목 축으로 돌리면 손목이 60°까지 꺾이고 위팔이 옆으로 수평하게 벌어진다(닭날개).
#     손목 꺾임은 원본 그대로 둔다(날을 아래팔 쪽으로 더 꺾으면 팔꿈치가 올라간다)
#   lean_keep·turn_keep: 원본 상체 숙임, 오른 어깨를 앞으로 내민 비틀림을 남기는 비율 - 손이 올라온 만큼 어깨를 표적에서 뗀다(원본의 움직임은 비율대로 남는다)
#   lean_soft: 줄인 숙임이 이 각(도)부터 눌려 둘째 값에 가까워진다 - 가장 깊이 숙이는 프레임에 머리가 올라온 오른 아래팔을 덮지 않게
#   look·look_turn: 세운 각, 푼 비틀림 중 목이 되돌리는 비율. 머리는 가슴을 따라 돌므로 조금 되돌려 표적을 보게 한다
#     (look이 크면 후드가 가슴에 박힌다. look_turn이 0이면 얼굴이 표적보다 오른쪽을 봐 후드 자락이 오른 어깨 덮개에 닿는다)
STAB_LIFT = {"JumpStab": dict(win=(67, 76, 126, 150), ease_in="cubic", ease_out="smooth", arc=1.0, fwd=0.60, side=0.15, height=0.20,
                              push=0.015, push_frames=2, shoulder_drop=0.025, punch_lean=1.5, punch_frames=3, pull=0.20, pull_lean=3.0,
                              down=55.0, swivel=-90.0, lean_keep=0.6, lean_soft=(30.0, 38.0), turn_keep=0.15, look=0.1, look_turn=0.2)}
LIFT_BONES = ("Spine", "Spine1", "Spine2", "Neck", "LeftArm", "RightShoulder", "RightArm", "RightForeArm", "RightHand")
SPINE_SHARE = (("Spine", 0.4), ("Spine1", 0.3), ("Spine2", 0.3))   # 상체 회전을 척추 마디에 나누는 비율(한 마디에 몰면 허리가 꺾인다)
EASE = dict(linear=lambda t: t, quad=lambda t: t * t, cubic=lambda t: t ** 3, quart=lambda t: t ** 4, smooth=lambda t: t * t * (3 - 2 * t))
REACH_SOFT, REACH_MAX = 0.80, 0.93   # 어깨-손목 거리가 팔 길이의 이 비율부터 눌려 이 비율에 가까워진다(다 펴져 굳지 않게)
UP = Vector((0, 0, 1))


def soft_cap(phi, cap, knee):
    s = 1.0 if phi >= 0 else -1.0; x = abs(phi)
    if x <= knee: return phi
    return s * (knee + (cap - knee) * math.tanh((x - knee) / (cap - knee)))


def rot_about(pivot, q):
    return Matrix.Translation(pivot) @ q.to_matrix().to_4x4() @ Matrix.Translation(-pivot)


def gauss_smooth(x, sigma, circular):
    n = len(x); r = int(math.ceil(sigma * 3)); k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2); k /= k.sum()
    if circular:
        xp = np.concatenate([x[-r:], x, x[:r]]) if n > r else np.tile(x, 3)[n - r:2 * n + r]
    else:
        xp = np.concatenate([np.full(r, x[0]), x, np.full(r, x[-1])])
    return np.convolve(xp, k, mode="valid")


def dilate_signed(x, w, circular):
    n = len(x); out = x.copy()
    for i in range(n):
        best = x[i]
        for j in range(i - w, i + w + 1):
            if circular: jj = j % n
            elif 0 <= j < n: jj = j
            else: continue
            if abs(x[jj]) > abs(best): best = x[jj]
        out[i] = best
    return out


class ClipFix:
    def __init__(self, rig, clip, act):
        self.rig = rig; self.clip = clip; self.act = act; self.cfg = CFG[clip]
        arm = rig.arm; rig.use(act)
        self.f0, self.f1 = int(act.frame_range[0]), int(act.frame_range[1])
        self.frames = list(range(self.f0, self.f1 + 1))
        self.M = []; self.H = []; self.C = []
        for f in self.frames:
            rig.sc.frame_set(f); rig.dg.update()
            self.M.append({n: arm.pose.bones[n].matrix.copy() for s in SIDES for n in (s + "Shoulder", s + "Arm", s + "ForeArm", s + "Hand")})
            self.H.append(heads_now(arm))
            self.C.append(rig.coords())
        acc = Vector()
        for h in self.H: acc += body_fwd(h)
        acc.z = 0; self.fwd = acc.normalized()
        n = len(self.frames)
        # 루프: 마지막 프레임이 첫 프레임과 같은 자세면 주기 n-1(끝 프레임은 첫 프레임 복사)
        self.dup_end = False
        if self.cfg["loop"]:
            ks = [k for k in self.H[0] if k != "Root"]
            d = max((self.H[0][k] - self.H[0]["Hips"] - (self.H[-1][k] - self.H[-1]["Hips"])).length for k in ks)
            d1 = max((self.H[0][k] - self.H[0]["Hips"] - (self.H[1][k] - self.H[1]["Hips"])).length for k in ks)
            self.dup_end = d < 0.25 * d1 + 1e-4
            print("LOOP", clip, "end-start", round(d, 4), "step", round(d1, 4), "dup_end", self.dup_end)
        self.period = n - 1 if self.dup_end else n
        # 손·아래팔 강체 좌표(원래 자세 변형 좌표를 각 뼈 국소로)
        self.loc = {}
        for s in SIDES:
            hi = rig.hand[s]; fi = rig.fore[s]
            self.loc[s] = dict(hand_full=hi, hand_sub=hi[::3], fore_sub=fi[::3])
        # 굽힘 축(위팔 국소) 평균
        self.n_loc = {}; self.theta0 = {}
        for s in SIDES:
            acc = Vector(); th = []
            for i in range(n):
                u, v = self._uv(i, s, self.M[i]); th.append(math.degrees(u.angle(v)))
                if th[-1] > 25:
                    acc += self.M[i][s + "Arm"].to_3x3().inverted() @ u.cross(v).normalized()
            if acc.length < 1e-6:
                acc = self.M[0][s + "Arm"].to_3x3().inverted() @ (self.fwd.cross(Vector((0, 0, 1))) * (1 if s == "Left" else -1))
            self.n_loc[s] = acc.normalized(); self.theta0[s] = th
        self.theta_mean = float(np.mean(self.theta0["Left"] + self.theta0["Right"]))
        self.off = {s: np.zeros((n, 3)) for s in SIDES}   # dφ, dβ, dθ (도)
        self.trees = [None] * n; self.trees2 = [None] * n
        self.clear = CLEAR.get(clip)
        self.thr = 0.0 if self.clear else HAND_OK
        self.tau = None
        if self.cfg.get("twist") is not None: self.make_twist(self.cfg["twist"])

    def make_twist(self, keep):
        """프레임마다 아래팔 방향의 바깥(+)/안쪽(-) 성분을 keep 배로 줄이는 위팔 비틀기 각을 찾고 시간축으로 편다"""
        n = len(self.frames); P = self.period; circ = self.cfg["loop"]
        self.tau = None; T = {}
        for s in SIDES:
            t = np.zeros(n)
            for i in range(n):
                f, upv, out = self.frame_axes(i, s)
                Ma, Mf, Mh, ab = self.solve(i, s, np.zeros(3))
                u2 = (Mf.translation - Ma.translation).normalized(); v2 = (Mh.translation - Mf.translation).normalized()
                goal = keep * v2.dot(out)
                best = min(range(-70, 71, 1), key=lambda d: abs((Quaternion(u2, math.radians(d)) @ v2).dot(out) - goal) + 0.0015 * abs(d))
                t[i] = best
            t[:P] = gauss_smooth(t[:P], 1.5, circ)
            if self.dup_end: t[n - 1] = t[0]
            T[s] = t
            print("TWIST", self.clip, s, "min/max", round(float(t.min()), 1), round(float(t.max()), 1))
        self.tau = T

    def _uv(self, i, s, M):
        sh = M[s + "Arm"].translation; el = M[s + "ForeArm"].translation; wr = M[s + "Hand"].translation
        return (el - sh).normalized(), (wr - el).normalized()

    def frame_axes(self, i, s):
        h = self.H[i]; f = self.fwd
        up = (h["Head"] - h["Hips"]).normalized(); upv = (up - f * up.dot(f)).normalized()
        left = upv.cross(f)
        out = left if s == "Left" else -left
        return f, upv, out

    def solve(self, i, s, off):
        """새 Arm·ForeArm·Hand 행렬과 측정값"""
        M = self.M[i]; f, upv, out = self.frame_axes(i, s); down = -upv
        u, v = self._uv(i, s, M)
        a, b, c = u.dot(out), u.dot(f), u.dot(down)
        phi = math.degrees(math.atan2(a, c)); r = math.hypot(a, c)
        cfg = self.cfg
        if cfg["cap"] is not None:
            phi2 = soft_cap(phi * cfg["scale"], cfg["cap"], cfg["knee"])
        else:
            phi2 = phi
        phi2 += off[0]
        u2 = out * (r * math.sin(math.radians(phi2))) + f * b + down * (r * math.cos(math.radians(phi2)))
        if off[1]:
            k = down.cross(f).normalized()          # 이 축으로 + 돌리면 아래 → 앞
            u2 = Quaternion(k, math.radians(off[1])) @ u2
        u2.normalize()
        lim = LIMIT.get(self.clip)
        if lim is not None:   # 보정까지 더한 최종 벌림에 한 번 더 부드러운 상한(상한-1°)
            a2, b2, c2 = u2.dot(out), u2.dot(f), u2.dot(down)
            p2 = math.degrees(math.atan2(a2, c2)); r2 = math.hypot(a2, c2)
            p3 = soft_cap(p2, lim - 1.0, lim - 5.0)
            if abs(p3 - p2) > 1e-6:
                u2 = (out * (r2 * math.sin(math.radians(p3))) + f * b2 + down * (r2 * math.cos(math.radians(p3)))).normalized()
        q1 = u.rotation_difference(u2)
        sh = M[s + "Arm"].translation
        R1 = rot_about(sh, q1)
        Ma = R1 @ M[s + "Arm"]; Mf = R1 @ M[s + "ForeArm"]; Mh = R1 @ M[s + "Hand"]
        # 팔꿈치
        th = math.degrees(u.angle(v))
        e = cfg["elbow"]
        if e[0] == "run": th2 = e[1] + e[2] * (th - self.theta_mean)
        else: th2 = th + e[1]
        th2 = min(max(th2 + off[2], cfg.get("elbow_min", 3.0)), 140.0)
        el = Mf.translation; v1 = (Mh.translation - el).normalized()
        n2 = Ma.to_3x3() @ self.n_loc[s]; n2 = (n2 - u2 * n2.dot(u2)).normalized()
        # 굽힘 축 n2 기준 부호 있는 각으로 맞춘다(부호 없는 각은 거의 펴졌을 때 아래팔이 반대쪽으로 넘어가 튐 - 2차에서 고침)
        def sang(vv): return math.degrees(math.atan2(u2.cross(vv).dot(n2), u2.dot(vv)))
        tgt = sang(v1) + (th2 - th)   # 변화량만 준다 → 보정 0 이면 원래 팔꿈치 그대로
        dl = 0.0
        for _ in range(5):
            vv = Quaternion(n2, math.radians(dl)) @ v1
            dl += tgt - sang(vv)
        R2 = rot_about(el, Quaternion(n2, math.radians(dl)))
        Mf = R2 @ Mf; Mh = R2 @ Mh
        # 위팔 비틀기(Run): 아래팔이 배 앞을 가로지르지 않고 앞뒤로 지나가게 위팔 축으로 돌린다(각은 미리 구해 편 값)
        tau = self.tau[s][i] if self.tau is not None else 0.0
        if tau:
            R3 = rot_about(sh, Quaternion(u2, math.radians(tau)))
            Ma = R3 @ Ma; Mf = R3 @ Mf; Mh = R3 @ Mh
        # 측정
        el2 = Mf.translation; d = el2 - sh; pd = d - f * d.dot(f)
        abd = math.degrees(pd.angle(down)) if pd.length > 1e-6 else 0.0
        return Ma, Mf, Mh, abd

    def tree(self, i):
        if self.trees[i] is None: self.trees[i] = self.rig.body_tree(self.C[i])
        return self.trees[i]

    def tree2(self, i):
        if self.trees2[i] is None: self.trees2[i] = self.rig.body2_tree(self.C[i])
        return self.trees2[i]

    def pen(self, i, s, Mf, Mh, full=False):
        """(손 부족분, 아래팔 깊이). 손 부족분: 여유 목표 클립은 목표 - 최소 거리, 아니면 파고든 깊이. self.thr 이하면 통과"""
        M = self.M[i]; L = self.loc[s]; cs = self.C[i]
        Th = Mh @ M[s + "Hand"].inverted(); Tf = Mf @ M[s + "ForeArm"].inverted()
        hidx = L["hand_full"] if full else L["hand_sub"]
        hp = np.array([Th @ Vector(cs[j]) for j in hidx])
        fp = np.array([Tf @ Vector(cs[j]) for j in L["fore_sub"]])
        t = self.tree(i)
        fd = float(depth(t, fp).max())
        if self.clear:
            cl, fi = clearance(self.tree2(i), hp, reach=self.clear + 0.01)
            return self.clear - cl, fd
        return float(depth(t, hp).max()), fd

    def candidates(self, base=None, nb=None):
        lim = LIMIT.get(self.clip)
        dphi = [0, 3, 6, 9, 12, 16, 20, 26, 34] if lim is None else [-6, -3, 0, 2, 4, 6, 8, 10, 12]
        dbeta = [0, 4, -4, 8, -8, 12, -12, 16, -16, 22, -22, 28, -28, 35, -35]
        dth = [0, 10, 20, 30, 40, 55, -10, -20]
        if self.clear:
            dbeta += [42, -42, 50, -50]; dth += [70, 85, -30]
        W = np.array([1.0, 0.8, 0.5])
        C = []
        for p in dphi:
            for bb in dbeta:
                for t in dth:
                    c = abs(p) * 1.0 + abs(bb) * 0.8 + (abs(t) * 0.5 if t > 0 else abs(t) * 0.9)
                    if nb is not None:   # 이웃 프레임 보정과 같은 쪽을 고르게(진동 방지)
                        c += 0.6 * float(np.sum(W * np.abs(base + np.array((p, bb, t)) - nb)))
                    C.append((c, (p, bb, t)))
        C.sort()
        return [c[1] for c in C]

    def search_frame(self, i, s, base, nb=None):
        lim = LIMIT.get(self.clip)
        best = None
        for cnt, dd in enumerate(self.candidates(base, nb)):
            off = base + np.array(dd, float)
            Ma, Mf, Mh, ab = self.solve(i, s, off)
            if lim is not None and ab > lim - 1.0: continue
            hd, fd = self.pen(i, s, Mf, Mh)
            score = hd * 10 + max(0, fd - FORE_OK)
            if best is None or score < best[0]: best = (score, off, hd, fd)
            if hd <= HAND_OK and fd <= FORE_OK: return off, hd, fd
            if cnt > 300 and best[2] <= HAND_OK: break
        # 아래팔까지 맞추는 후보가 없으면 손만 빠지는 첫 후보
        for dd in self.candidates():
            off = base + np.array(dd, float)
            Ma, Mf, Mh, ab = self.solve(i, s, off)
            if lim is not None and ab > lim - 1.0: continue
            hd, fd = self.pen(i, s, Mf, Mh)
            if hd <= HAND_OK: return off, hd, fd
        return best[1], best[2], best[3]

    def search_cluster(self, idx, s, prev=None):
        """연속된 실패 프레임 묶음에 같은 보정 하나(Δ)를 찾는다 - 이웃 프레임이 반대 방향을 골라 상쇄되는 것을 막는다"""
        lim = LIMIT.get(self.clip)
        cands = self.candidates(np.zeros(3), prev) if prev is not None else self.candidates()
        best = None
        for need_fore in (True, False):
            for cnt, dd in enumerate(cands):
                d = np.array(dd, float); worst_h = 0.0; worst_f = 0.0; ok = True
                for i in idx:
                    Ma, Mf, Mh, ab = self.solve(i, s, self.off[s][i] + d)
                    hd, fd = self.pen(i, s, Mf, Mh, full=True)
                    worst_h = max(worst_h, hd); worst_f = max(worst_f, fd)
                    if hd > self.thr or (need_fore and fd > FORE_OK): ok = False; break
                if best is None or worst_h < best[1]: best = (d, worst_h)
                if ok: return d, worst_h
                if need_fore and cnt > 250: break
        return best

    def smooth_off(self, x):
        """보정 증분을 시간축으로 편다. 2차: 조각마다 다른 보정이 계단이 되지 않게 넓게(±4 넓힘, σ3) 펴고,
        모자라는 만큼은 다음 반복이 메운다. Unity 가 일부 구간만 루프로 쓰는 클립(Run·CrouchWalk)은 그 구간 안을 원형으로 펴 이음매를 맞춘다"""
        W, SG = (4, 3.0) if self.clear else (2, 1.4)
        circ = self.cfg["loop"]
        tr = TRIM.get(self.clip)
        if tr is None:
            return gauss_smooth(dilate_signed(x, W, circ), SG, circ)
        ia, ib = self.frames.index(tr[0]), self.frames.index(tr[1])
        y = gauss_smooth(dilate_signed(x, W, False), SG, False)
        seg = x[ia:ib + 1]
        yin = gauss_smooth(dilate_signed(seg, W, True), SG, True); L = len(seg)
        K = 8   # 구간 밖 K 프레임은 원형 값의 주기 연장과 서서히 섞어 경계 꺾임을 없앤다
        for i in range(len(x)):
            if ia <= i <= ib: y[i] = yin[i - ia]
            elif ia - K <= i < ia: w = (i - (ia - K)) / K; y[i] = (1 - w) * y[i] + w * yin[(i - ia) % L]
            elif ib < i <= ib + K: w = ((ib + K) - i) / K; y[i] = (1 - w) * y[i] + w * yin[(i - ia) % L]
        return y

    def run(self, iters=12):
        n = len(self.frames); P = self.period; circ = self.cfg["loop"]
        log = []
        for it in range(iters):
            bad = []
            for i in range(P):
                for s in SIDES:
                    Ma, Mf, Mh, ab = self.solve(i, s, self.off[s][i])
                    hd, fd = self.pen(i, s, Mf, Mh, full=True)
                    if hd > self.thr: bad.append((i, s, hd))
            log.append(dict(it=it, bad=len(bad), worst_mm=round(max([b[2] for b in bad], default=0) * 1000, 1)))
            print("ITER", self.clip, log[-1], flush=True)
            if not bad: break
            raw = {s: np.zeros((P, 3)) for s in SIDES}
            for s in SIDES:
                bi = sorted(i for i, ss, hd in bad if ss == s)
                clusters = []
                for i in bi:
                    if clusters and i - clusters[-1][-1] <= 3: clusters[-1].append(i)
                    else: clusters.append([i])
                if circ and len(clusters) > 1 and clusters[0][0] + P - clusters[-1][-1] <= 3:
                    clusters[0] = clusters.pop() + clusters[0]
                for cl in clusters:
                    ext = sorted(set([(j % P) if circ else min(max(j, 0), P - 1) for j in range(cl[0] - 1, cl[-1] + 2)] + cl)) \
                        if cl == sorted(cl) else sorted(set(cl))
                    prev = None   # 긴 묶음은 8프레임 조각으로, 앞 조각과 비슷한 보정을 고르게
                    for k0 in range(0, len(ext), 8):
                        ch = ext[k0:k0 + 8]
                        d, wh = self.search_cluster(ch, s, prev); prev = d
                        for i in ch: raw[s][i] = d
                        if it >= 2 or len(ext) > 8: print("  BAD", self.clip, s, self.frames[ch[0]], "-", self.frames[ch[-1]], "->", round(wh * 1000, 1), "d", np.round(d, 1).tolist(), flush=True)
            for s in SIDES:
                for k in range(3):
                    self.off[s][:P, k] += self.smooth_off(raw[s][:, k])
        for s in SIDES:
            if self.dup_end: self.off[s][n - 1] = self.off[s][0]
        return log

    def write(self):
        """Arm·ForeArm 회전 키를 새 값으로(원래 액션을 고친다)"""
        arm = self.rig.arm
        stats = {}
        for s in SIDES:
            pa = arm.pose.bones[s + "Arm"].bone; pf = arm.pose.bones[s + "ForeArm"].bone; ps = arm.pose.bones[s + "Shoulder"].bone
            relA = ps.matrix_local.inverted() @ pa.matrix_local
            relF = pa.matrix_local.inverted() @ pf.matrix_local
            qa = []; qf = []; abds = []
            for i in range(len(self.frames)):
                Ma, Mf, Mh, ab = self.solve(i, s, self.off[s][i]); abds.append(ab)
                Ba = relA.inverted() @ self.M[i][s + "Shoulder"].inverted() @ Ma
                Bf = relF.inverted() @ Ma.inverted() @ Mf
                a_ = Ba.to_quaternion(); f_ = Bf.to_quaternion()
                if qa and a_.dot(qa[-1]) < 0: a_.negate()
                if qf and f_.dot(qf[-1]) < 0: f_.negate()
                qa.append(a_); qf.append(f_)
            set_quat_keys(self.act, s + "Arm", self.frames, qa); set_quat_keys(self.act, s + "ForeArm", self.frames, qf)
            stats[s] = dict(abd_max=round(max(abds), 1), off_max=[round(float(x), 1) for x in np.abs(self.off[s]).max(axis=0)])
        return stats


def set_quat_keys(act, bone, frames, qs):
    """뼈의 rotation_quaternion 키를 프레임마다 새 값으로 바꾼다(선형)"""
    fcs = {fc.array_index: fc for fc in fcurves_of(act, act.slots[0]) if fc.data_path == f'pose.bones["{bone}"].rotation_quaternion'}
    if len(fcs) != 4: raise RuntimeError("no fcurve " + bone)
    for k, fc in fcs.items():
        fc.keyframe_points.clear(); fc.keyframe_points.add(len(frames))
        fc.keyframe_points.foreach_set("co", [x for f, q in zip(frames, qs) for x in (f, q[k])])
        for kp in fc.keyframe_points: kp.interpolation = 'LINEAR'
        fc.update()


def knife_local():
    """칼 소품 정점(RightHand 뼈 로컬)과 칼끝·폼멜. 칼끝 = 손목에서 가장 먼 정점"""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=EXP + "/ghost7_prop_knife.fbx")
    new = [o for o in bpy.data.objects if o not in before]
    bpy.context.view_layer.update()
    ob = next(o for o in new if o.name.startswith("ghost7_knife_LOD0"))
    P = [ob.matrix_world @ v.co for v in ob.data.vertices]
    for o in new:
        bpy.data.objects.remove(o)
    tip = max(P, key=lambda p: p.length)
    return P, tip, max(P, key=lambda p: (p - tip).length)


class StabLift:
    """칼끝이 바닥 아래로 가는 내려찍기를 표적 높이에서 멈추게 고친다. 프레임마다 상체(torso) → 손목 목표(wrist_goal) → 오른팔(arm) 순서.
    LIFT_BONES의 회전 키만 다시 쓴다(다리·골반·루트와 나머지 뼈의 키는 그대로)."""

    def __init__(self, rig, act, cfg):
        self.rig, self.act, self.cfg = rig, act, cfg
        self.pb = rig.arm.pose.bones
        assert np.allclose(np.array(rig.arm.matrix_world), np.eye(4), atol=1e-6)   # 아래 계산은 아마추어 공간 = 월드, 바닥 z = 0
        self.verts, self.tip, self.pom = knife_local()
        rig.use(act)
        self.frames = list(range(int(act.frame_range[0]), int(act.frame_range[1]) + 1))
        a0, a1 = cfg["win"][:2]
        hips = [self.at(f)["Hips"].head.copy() for f in (self.frames[0], self.frames[-1])]
        self.fwd = hips[1] - hips[0]
        self.fwd.z = 0
        self.fwd.normalize()
        self.right = self.fwd.cross(UP)
        # 치켜든 자세: 내려찍기를 시작할 때 어깨에서 본 손목 자리와 칼 방향. 낙하하는 동안 이 자세로 버티다 끝에서 내리꽂는다
        pb = self.at(a0)
        self.hold_dir = self.knife(pb["RightHand"].matrix)[1]
        self.hold_wrist = pb["RightHand"].head - pb["RightArm"].head
        # 표적과 꽂힌 칼 방향: 내려찍는 순간의 원본 자세에서 정한 월드 고정값(꽂힌 칼이 미끄러지지 않게)
        pb = self.at(a1)
        d0 = self.knife(pb["RightHand"].matrix)[1]
        dn = math.radians(cfg["down"])
        self.target = pb["Hips"].head + self.fwd * cfg["fwd"] + self.right * cfg["side"]
        self.target.z = cfg["height"]
        self.stuck_dir = Vector((d0.x, d0.y, 0)).normalized() * math.cos(dn) - UP * math.sin(dn)
        self.lean_cap = math.pi   # 뽑는 동안 넘지 않을 숙임(꽂은 채 마지막 프레임의 값)

    def at(self, f):
        self.rig.sc.frame_set(f)
        return self.pb

    def knife(self, M):
        """손 행렬에서 (칼끝, 칼 방향, 칼의 가장 낮은 높이)"""
        tip = M @ self.tip
        return tip, (tip - M @ self.pom).normalized(), min((M @ p).z for p in self.verts)

    def turn(self, name, q):
        """뼈를 자기 머리 중심으로 돌린다(자식은 따라간다)"""
        b = self.pb[name]
        b.matrix = rot_about(b.head.copy(), q) @ b.matrix
        bpy.context.view_layer.update()

    def weight(self, f):
        """(가중, 충격 세기). 충격은 내려찍는 동안 가중과 함께 커졌다가 punch_frames 동안 0으로 돌아간다"""
        a0, a1, b0, b1 = self.cfg["win"]
        if f <= a0 or f >= b1:
            return 0.0, 0.0
        if f <= a1:
            w = EASE[self.cfg["ease_in"]]((f - a0) / (a1 - a0))
            return w, w
        punch = 1.0 - EASE["smooth"](min((f - a1) / self.cfg["punch_frames"], 1.0))
        if f <= b0:
            return 1.0, punch
        return 1.0 - EASE[self.cfg["ease_out"]]((f - b0) / (b1 - b0)), punch

    def torso(self, f, w, punch):
        """상체: 원본 숙임·비틀림을 keep 비율로 줄여 척추 세 마디에 나눠 준다(마디마다 중심이 달라 되풀이해 맞춘다).
        뽑는 동안은 꽂고 있던 때보다 더 숙이지 않고 조금 젖힌다(앞으로 숙이며 뽑으면 밀어 넣는 것처럼 보인다).
        목은 세운 각과 푼 비틀림의 일부를 되돌리고, 왼팔은 원래 방향을 지킨다(뒤로 뻗어 균형 잡는 모양). 충격만큼 오른 쇄골을 내린다."""
        pb, cfg = self.pb, self.cfg
        left = pb["LeftArm"].matrix.to_quaternion()

        def lean():
            return (pb["Neck"].head - pb["Spine"].head).angle(UP)

        def yaw():   # 0 = 어깨선이 진행 방향과 직각, + = 오른 어깨가 앞
            sv = pb["RightArm"].head - pb["LeftArm"].head
            return math.atan2(sv.dot(self.fwd), sv.dot(self.right))

        kept = math.degrees(lean()) * cfg["lean_keep"]
        kept = math.radians(soft_cap(kept, cfg["lean_soft"][1], cfg["lean_soft"][0]))
        goal_lean = lean() + w * (kept - lean()) + math.radians(cfg["punch_lean"]) * punch
        goal_yaw = yaw() * (1 - w * (1 - cfg["turn_keep"]))
        if f == cfg["win"][2]:
            self.lean_cap = goal_lean
        elif f > cfg["win"][2]:
            goal_lean = min(goal_lean, self.lean_cap) - math.radians(cfg["pull_lean"]) * 4 * w * (1 - w)
        raised = turned = 0.0
        for _ in range(3):
            cut, dyaw = lean() - goal_lean, yaw() - goal_yaw
            ax = (pb["Neck"].head - pb["Spine"].head).cross(UP).normalized()
            for name, share in SPINE_SHARE:
                self.turn(name, Quaternion(-UP, dyaw * share) @ Quaternion(ax, cut * share))
            raised += cut
            turned += dyaw
        self.turn("Neck", Quaternion(UP, turned * cfg["look_turn"]) @ Quaternion(ax, -raised * cfg["look"]))
        collar = pb["RightArm"].head - pb["RightShoulder"].head
        self.turn("RightShoulder", Quaternion(collar.cross(-UP), cfg["shoulder_drop"] * punch / collar.length))
        b = pb["LeftArm"]
        b.matrix = Matrix.LocRotScale(b.head.copy(), left, b.matrix.to_scale())
        bpy.context.view_layer.update()

    def wrist_goal(self, f, w, reach0, hand_rot, stuck_rot):
        """손목 목표. reach0 = 원본 자세에서 어깨→칼끝. 원본 팔 자세는 늘 어깨 기준으로 가져온다(상체를 세워도 팔이 다 펴지지 않는다).
        내려찍기: 치켜든 자세에서 꽂은 자세로 가중만큼 간다(직선과 어깨 둘레 호 사이, arc) - 가속 곡선이면 끝에서 가장 빠르다.
        꽂은 채: 칼끝이 표적(처음 몇 프레임은 더 밀어 넣는다). 뽑기: 칼 축 방향으로 빼면서 원본 자세로 돌아간다."""
        _, a1, b0, _ = self.cfg["win"]
        S = self.pb["RightArm"].head
        pushed = EASE["smooth"](min(max((f - a1) / self.cfg["push_frames"], 0.0), 1.0))
        stuck = self.target - UP * (self.cfg["push"] * pushed)
        if f <= a1:
            start, end = self.hold_wrist, stuck - stuck_rot @ self.tip - S   # 끝점은 다 꽂은 손 회전으로 잡는다(프레임마다 달라지면 손목 길이 출렁인다)
            arc = start.normalized().slerp(end.normalized(), w) * (start.length + (end.length - start.length) * w)
            return S + start.lerp(end, w).lerp(arc, self.cfg["arc"])
        if f <= b0:
            return stuck - hand_rot @ self.tip
        return (S + reach0).lerp(stuck - self.stuck_dir * (self.cfg["pull"] * (1 - w)), w) - hand_rot @ self.tip

    def arm(self, wrist, hand_rot, fore, w):
        """오른팔 2관절 풀이. 팔꿈치는 아래팔이 fore(손목 꺾임이 목표와 같아지는 방향)에 가장 가까운 쪽.
        위팔은 제 축으로 돌려 팔꿈치 굽힘 축을 원본대로 둔다(안 맞추면 팔꿈치가 옆으로 굽고 어깨 덮개가 돌아간다).
        손이 더 돌아야 하는 회전 중 아래팔 축 성분은 아래팔이 돈다."""
        pb = self.pb
        H = pb["RightHand"]
        S, E = pb["RightArm"].head.copy(), pb["RightForeArm"].head.copy()
        la, lb = (E - S).length, (H.head - E).length
        ax = wrist - S
        d, L = ax.length, la + lb
        if d > REACH_SOFT * L:   # 가중이 작을 때는 덜 누른다(가중 0에서 원본과 이어지게)
            soft = L * (REACH_SOFT + (REACH_MAX - REACH_SOFT) * math.tanh((d / L - REACH_SOFT) / (REACH_MAX - REACH_SOFT)))
            d = min(d + min(1.0, 4 * w) * (soft - d), L * 0.985)
        ax.normalize()
        pole = wrist - fore - S
        pole = (pole - ax * pole.dot(ax)).normalized()
        ca = (la * la + d * d - lb * lb) / (2 * la * d)
        E2 = S + ax * (la * ca) + pole * (la * math.sqrt(max(0.0, 1 - ca * ca)))
        swing = (E - S).rotation_difference(E2 - S)
        bend0 = swing @ (E - S).cross(H.head - E)   # 팔꿈치 굽힘 평면의 법선: 옮긴 위팔이 가진 것
        bend1 = (E2 - S).cross(S + ax * d - E2)     # 새 자세의 것
        v = (E2 - S).normalized()
        self.turn("RightArm", Quaternion(v, math.atan2(bend0.cross(bend1).dot(v), bend0.dot(bend1))) @ swing)
        self.turn("RightForeArm", (H.head - E2).rotation_difference(S + ax * d - E2))
        v = (H.head - E2).normalized()
        q = hand_rot @ H.matrix.to_quaternion().inverted()
        twist = (2 * math.atan2(Vector(q[1:]).dot(v), q.w) + math.pi) % (2 * math.pi) - math.pi
        self.turn("RightForeArm", Quaternion(v, twist))
        H.matrix = Matrix.LocRotScale(H.head.copy(), hand_rot, H.matrix.to_scale())
        bpy.context.view_layer.update()

    def frame(self, f):
        """한 프레임을 고치고 측정값을 돌려준다"""
        pb, cfg = self.at(f), self.cfg
        H = pb["RightHand"]
        w, punch = self.weight(f)
        if w > 0:
            tip0, d0, _ = self.knife(H.matrix)
            rot0 = H.matrix.to_quaternion()
            D = (self.hold_dir if f <= cfg["win"][1] else d0).slerp(self.stuck_dir, w)
            hand_rot = Quaternion(D, math.radians(cfg["swivel"]) * w) @ d0.rotation_difference(D) @ rot0
            fore = hand_rot @ (rot0.inverted() @ (H.head - pb["RightForeArm"].head))   # 손목 꺾임이 원본과 같아지는 아래팔(팔꿈치→손목)
            reach0 = tip0 - pb["RightArm"].head
            self.torso(f, w, punch)
            stuck_rot = Quaternion(self.stuck_dir, math.radians(cfg["swivel"])) @ d0.rotation_difference(self.stuck_dir) @ rot0
            self.arm(self.wrist_goal(f, w, reach0, hand_rot, stuck_rot), hand_rot, fore, w)
        h = {n: pb[n].head.copy() for n in ("RightArm", "RightForeArm", "RightHand", "Hips", "Spine", "Neck", "RightLeg")}
        tip, dk, zmin = self.knife(H.matrix)
        u, v = h["RightForeArm"] - h["RightArm"], h["RightHand"] - h["RightForeArm"]
        knee = tip - h["RightLeg"]
        deg = lambda x: round(math.degrees(x), 1)
        cm = lambda x: round(x * 100, 1)
        return dict(f=f, w=round(w, 3), knife_min_cm=cm(zmin), tip_cm=cm(tip.z), tip_fwd_cm=cm((tip - h["Hips"]).dot(self.fwd)),
                    tip_right_cm=cm((tip - h["Hips"]).dot(self.right)), shoulder_cm=cm(h["RightArm"].z),
                    tip_knee_cm=cm(math.hypot(knee.x, knee.y)), down=deg(math.asin(-dk.z)), elbow=deg(u.angle(v)), blade_fore=deg(dk.angle(v)),
                    wrist=deg(H.rotation_quaternion.angle), reach_cm=cm((h["RightHand"] - h["RightArm"]).length),
                    elbow_up_cm=cm(h["RightForeArm"].z - h["RightArm"].z), lean=deg((h["Neck"] - h["Spine"]).angle(UP)))

    def run(self):
        Q = {n: [] for n in LIFT_BONES}
        rows = []
        for f in self.frames:
            rows.append(self.frame(f))
            for n in LIFT_BONES:
                q = self.pb[n].rotation_quaternion.copy()
                if Q[n] and q.dot(Q[n][-1]) < 0:
                    q.negate()
                Q[n].append(q)
        for n in LIFT_BONES:
            set_quat_keys(self.act, n, self.frames, Q[n])
        return rows


COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)


def export(rig, act, clip, out_dir, extra=()):
    arm = rig.arm; sc = rig.sc
    e = act.copy(); e.name = clip + "_export"
    for fc in fcurves_of(e, e.slots[0]):
        for k in fc.keyframe_points:
            k.co.x -= 1; k.handle_left.x -= 1; k.handle_right.x -= 1
        fc.update()
    rig.reset()
    arm.animation_data.action = e; arm.animation_data.action_slot = e.slots[0]
    sc.frame_start, sc.frame_end = int(act.frame_range[0]) - 1, int(act.frame_range[1]) - 1
    sc.name = clip
    sc.frame_set(sc.frame_start)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in (arm, rig.o, *extra): ob.select_set(True)   # extra: 따로 뗀 오른손(fingers.py)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{out_dir}/ghost7@{clip}.fbx", bake_anim=True, bake_anim_use_all_bones=True,
                             bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, **COMMON)
    arm.animation_data.action = None; bpy.data.actions.remove(e)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    lift_only = "--lift-only" in a; a = [x for x in a if not x.startswith("--")]   # --lift-only: 이미 팔을 고친 클립에 칼 높이만(STAB_LIFT) 다시 준다
    base, src, out = a[0], a[1], a[2]
    only = a[3].split(",") if len(a) > 3 else CLIPS_ALL
    os.makedirs(out, exist_ok=True)
    rig = Rig(base)
    R = {}
    for clip in only:
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx"); R[clip] = {}
        if not lift_only:
            cf = ClipFix(rig, clip, act)
            log = cf.run()
            st = cf.write()
            R[clip] = dict(iters=log, fwd=[round(x, 3) for x in cf.fwd], dup_end=cf.dup_end, theta_mean=round(cf.theta_mean, 1), sides=st)
        if clip in STAB_LIFT:
            R[clip]["stab_lift"] = StabLift(rig, act, STAB_LIFT[clip]).run()
            for r in R[clip]["stab_lift"]: print("LIFT", json.dumps(r))
        rig.reset()
        export(rig, act, clip, out)
        print("FIXED", clip, json.dumps({k: v for k, v in R[clip].items() if k != "stab_lift"}), flush=True)
        rig.reset(); bpy.data.actions.remove(act)
    json.dump(R, open(f"{out}/fix_log.json", "w"), indent=1)
    print("FIX DONE")
