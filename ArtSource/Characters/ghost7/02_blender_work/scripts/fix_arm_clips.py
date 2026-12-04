# 2026-12-04: 클립의 팔 사슬(Arm·ForeArm 회전)만 고쳐 손이 몸을 파고들지 않고 팔 벌림이 게임 상한 안에 들게 한다.
# 사용: blender -b --factory-startup --python fix_arm_clips.py -- <base.blend> <src_dir> <out_dir> [Clip,Clip,...]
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
        fcs = {(fc.data_path, fc.array_index): fc for fc in fcurves_of(self.act, self.act.slots[0])}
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
            for bn, qs in ((s + "Arm", qa), (s + "ForeArm", qf)):
                dp = f'pose.bones["{bn}"].rotation_quaternion'
                for k in range(4):
                    fc = fcs.get((dp, k))
                    if fc is None:
                        raise RuntimeError("no fcurve " + dp)
                    fc.keyframe_points.clear()
                    fc.keyframe_points.add(len(self.frames))
                    co = []
                    for f, q in zip(self.frames, qs): co += [f, q[k]]
                    fc.keyframe_points.foreach_set("co", co)
                    for kp in fc.keyframe_points: kp.interpolation = 'LINEAR'
                    fc.update()
            stats[s] = dict(abd_max=round(max(abds), 1), off_max=[round(float(x), 1) for x in np.abs(self.off[s]).max(axis=0)])
        return stats


COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)


def export(rig, act, clip, out_dir):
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
    arm.select_set(True); rig.o.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=f"{out_dir}/ghost7@{clip}.fbx", bake_anim=True, bake_anim_use_all_bones=True,
                             bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, **COMMON)
    arm.animation_data.action = None; bpy.data.actions.remove(e)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index('--') + 1:]
    base, src, out = a[0], a[1], a[2]
    only = a[3].split(",") if len(a) > 3 else CLIPS_ALL
    os.makedirs(out, exist_ok=True)
    rig = Rig(base)
    for o in bpy.data.objects:   # 내보낼 것만 보이게(다른 LOD는 선택 안 함)
        pass
    R = {}
    for clip in only:
        act = rig.import_clip(f"{src}/ghost7@{clip}.fbx")
        cf = ClipFix(rig, clip, act)
        log = cf.run()
        st = cf.write()
        rig.reset()
        export(rig, act, clip, out)
        R[clip] = dict(iters=log, fwd=[round(x, 3) for x in cf.fwd], dup_end=cf.dup_end, theta_mean=round(cf.theta_mean, 1), sides=st)
        print("FIXED", clip, json.dumps(R[clip]), flush=True)
        rig.reset(); bpy.data.actions.remove(act)
    json.dump(R, open(f"{out}/fix_log.json", "w"), indent=1)
    print("FIX DONE")
