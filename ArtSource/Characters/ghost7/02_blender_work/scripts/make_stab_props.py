# 찌르기 소품: 칼 + 주먹 쥔 오른손 (2026-12-04, 2차: 대각선 쥐기)
#  찌르기 클립(StandStab, JumpStab) 동안만 이완 오른손 대신 보여 줄 별도 메시 두 개를 만든다.
#  - 주먹 손: refine_parts.hand()에 손가락 표·엄지 값만 바꿔 넣은 것(손바닥·손등 판·손목 베어링·W는 이완 손과 같다).
#  - 칼: Kit.box/cyl + 같은 재질 칸(텍스처 아틀라스). 정방향 쥐기, 자루는 손바닥에 대각선(검지 너클 아래 -> 새끼 두덩 아래).
#  - 두 메시의 정점은 RightHand 뼈 로컬 좌표다. Unity에서 RightHand Transform의 자식으로 로컬 위치·회전 0, 배율 1.
# 작업본(ghost7_work.blend)은 읽기만 한다(저장 안 함). ghost7_final.fbx, ghost7@*.fbx, manifest는 건드리지 않는다.
# 사용: blender -b --factory-startup --python make_stab_props.py -- [--no-export] [--overlap] [--render [samples]] [--fit-thumb] [--clips <폴더>]
#   --clips: 겹침 검사·자세 렌더에 쓸 ghost7@*.fbx 폴더(기본 05_final_export). 고친 클립을 덮어쓰기 전에 잴 때 쓴다.
#   --fit-thumb: 엄지 값을 다시 찾아 출력만 한다(자루 치수·위치를 바꾼 뒤 돌리고, 결과를 FIST_THUMB에 옮겨 적는다).
# 출력: 05_final_export/ghost7_prop_knife.fbx, ghost7_prop_fist_R.fbx, 02_blender_work/stab_props_log.json,
#       03_renders_final/ghost7_stabprops_grip.png, ghost7_stabprops_pose.png(--render)
import bpy, bmesh, sys, os, json, math, shutil, itertools, numpy as np
from types import SimpleNamespace
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
from common import *
import refine_parts as RP
from refine_parts import T, Rx, Ry, Rz, S, ARMOR, DARK, GRAPHITE, CYAN, WEAR

# ------------------------------------------------------------------ 쥐기 규약(왼손 좌표: 손목 기준점 W에서 +X 손가락, -Y 엄지, +Z 손등)
GRIP_O = (0.0775, 0.0, -0.0258)  # 자루 축이 지나는 점(W 기준)
GRIP_TH = 35.0                   # 자루 축이 너클 줄(Y축)에서 기운 각(도). 날-팔뚝 각 = 90 - GRIP_TH
GRIP_PITCH = 6.0                 # 폼멜 쪽이 손바닥에서 멀어지는 기울기(도): 새끼 두덩 아래로 지나가게
HA, HB = 0.0105, 0.0078          # 자루 단면 반축: 날 끝(edge) 방향, 얇은 방향
HS0, HS1, HTAPER = -0.050, 0.062, 0.88   # 자루 구간(축 좌표 s, +가 날 쪽)과 폼멜 쪽 굵기 비
BLADE_L, BLADE_T = 0.180, 0.0045
SPLAY, GAP = 5.0, 0.001          # 주먹 손가락 벌림(도, 네 손가락 같음), 자루와 손가락 안쪽 틈
LIMIT, GRID = (80.0, 100.0, 80.0), 5.0   # 마디 굽힘 한계(도), 첫·둘째 마디를 훑는 간격(도)
# 2026-12-07 검수 지정: 네 손가락 모두 풀이(wrap) 대신 정한 값을 쓴다. 새끼 쪽으로 갈수록 첫마디가 더 감기고 끝마디는 48~52도.
# (굽힘 3개, 벌림). 둘째·끝마디는 검수 권장값 근처, 첫마디·벌림은 칼 틈 0.8mm 이상에 맞춘 값이다
FIST_SET = {"index": ((48, 95, 50), -2.0), "middle": ((53, 95, 52), -1.0), "ring": ((55, 95, 50), 2.0), "pinky": ((62, 92, 48), 6.0)}
PALM_Z = -0.024                  # 손가락이 넘지 않을 손바닥 높이(W 기준, 두덩 바닥)
FIST_THUMB = dict(open=-18, drop=35.8, roll=65, curl=(33, 20.1))   # 2026-12-07 fit_pose.py -- thumb grip 1.5 55 65 (grip 손가락 3차 뒤). roll을 rest(55) 가까이 두어 Humanoid가 못 담는 비틀림을 줄였다
THUMB_GAP = 0.001                # 엄지 끝마디와 검지 둘째마디 사이 캡슐 틈 목표
THUMB_LO, THUMB_HI = (-60, 0, 0, 0, 0), (10, 70, 180, 60, 60)   # 엄지 탐색 범위(벌림, 숙임, 돌림, 마디 굽힘 2개). 굽힘 60도 초과는 관절이 혹처럼 튀어 뺀다
# 손바닥 덩어리의 타원체 근사(중심, 반축): 엄지 두덩, 새끼 두덩, 손바닥 판. hand()의 두덩 구·판 치수에서 옮긴 값이고 엄지 탐색에만 쓴다
PALM_BLOBS = [((0.050, -0.030, -0.012), (0.034, 0.022, 0.014)), ((0.066, 0.027, -0.012), (0.032, 0.013, 0.010)), ((0.0615, -0.002, -0.001), (0.0435, 0.040, 0.016))]
STAB = dict(StandStab=(15, 31), JumpStab=(67, 85))   # 클립별 찌르는 구간(프레임): 팔을 뻗고 있는 동안 / 내려찍기부터 착지까지
TRI_MAX = dict(fist_R=2200, knife=1500)
BONE = "RightHand"
# 렌더 화면: (이름, 클립, 프레임, 기준, 카메라 오프셋(몸 기준 x=왼쪽, y=뒤, z=위), 렌즈). T자세의 오른손은 -X, 손바닥이 아래
GRIP_AIM = (0.085, -0.03, -0.02)   # 확대 화면이 보는 점(W 기준)
VIEWS_GRIP = [("front", None, None, "grip", (0, -0.55, 0.05), 60), ("side_tip", None, None, "grip", (-0.55, 0, 0.05), 60),
              ("thumb_34", None, None, "grip", (-0.30, -0.40, 0.25), 60), ("palm", None, None, "grip", (0, -0.06, -0.50), 60),
              ("back", None, None, "grip", (0, -0.06, 0.50), 60), ("lods", None, None, "grip", (0.03, -0.85, 0.0), 60)]
VIEWS_POSE = [("standstab_game", "StandStab", 19, "Hips", (-1.6, -2.4, 0.5), 50), ("standstab_side", "StandStab", 19, "Hips", (-2.6, 0.2, 0.3), 50),
              ("standstab_hand", "StandStab", 19, BONE, (-0.45, -0.50, 0.15), 60),
              ("jumpstab_game", "JumpStab", 71, "Hips", (-1.6, -2.4, 0.5), 50), ("jumpstab_land", "JumpStab", 85, "Hips", (-2.4, 1.2, 0.6), 50),
              ("jumpstab_hand", "JumpStab", 85, BONE, (-0.45, -0.50, 0.15), 60)]
LOD_SHIFT = 0.20                   # lods 화면에서 LOD1·LOD2를 위·아래로 띄우는 거리

def hk(s): return 1 - (1 - HTAPER) * (HS1 - s) / (HS1 - HS0)     # 축 좌표 s에서 자루 굵기 비
def grip_frame(W):
    """자루 좌표: x = 자루 축(+날 쪽), y = 날 끝(edge)·너클 쪽, z = 얇은 축"""
    return T(*W) @ T(*GRIP_O) @ Rz(GRIP_TH) @ Rz(-90) @ Ry(-GRIP_PITCH)

def wrap(row, F2H):
    """손가락 하나의 굽힘 3개를 자루(타원 기둥)에 맞춰 푼다. F2H: 손가락 좌표 -> 자루 좌표.
    첫·둘째 마디 각을 격자로 훑고 끝마디는 닿을 때까지 굽힌 뒤, 세 마디가 자루에 가장 붙는 조합을 고른다(틈은 GAP 이상, 손바닥 안 뚫음)."""
    (_, _y, _x, z0, w, t, lr, *_) = row
    R = np.array(F2H.to_3x3()); o = np.array(F2H.translation)
    th = np.linspace(0, 2 * math.pi, 181); E = np.stack([HA * np.cos(th), HB * np.sin(th)], 1)
    def clear(P):   # 점들에서 자루 표면까지 부호 거리 최솟값
        Q = P @ R.T + o; k = hk(Q[:, 0])
        d = np.sqrt(((Q[:, None, 1:] - k[:, None, None] * E[None]) ** 2).sum(-1)).min(1)
        d = np.where((Q[:, 1] / (HA * k)) ** 2 + (Q[:, 2] / (HB * k)) ** 2 < 1, -d, d)
        return d[(Q[:, 0] > HS0) & (Q[:, 0] < HS1)].min(initial=0.02)
    Ls = [RP.MID_LEN * lr * s / sum(RP.SEG_RATIO) for s in RP.SEG_RATIO]; g = RP.SEG_GAP
    def last_gap(angles):
        """angles대로 굽혔을 때 마지막 마디의 틈. 손바닥을 넘으면 -1"""
        J, A, ww = np.zeros(3), 0.0, w
        for k, c in enumerate(angles):
            A += c; w1 = ww * RP.SEG_TAPER[k == 2]; r0, r1 = ww * t / w / 2, w1 * t / w / 2
            d = np.array([math.cos(math.radians(A)), 0, -math.sin(math.radians(A))])
            if k < len(angles) - 1: J = J + Ls[k] * d; ww = w1 * RP.SEG_STEP
        n = np.array([d[2], 0, -d[0]])                                    # 안쪽(손바닥 쪽) 방향
        s = np.linspace(g, Ls[k] - g if k < 2 else Ls[k] + g + r1, 24)
        rr = r0 + (r1 - r0) * np.clip((s - g) / (Ls[k] - 2 * g), 0, 1)
        if k == 2: rr = np.where(s > Ls[k] + g, np.sqrt(np.maximum(r1 ** 2 - (s - Ls[k] - g) ** 2, 0)), rr)   # 끝 캡
        core = J + s[:, None] * d
        both = np.concatenate([core + rr[:, None] * n, core - rr[:, None] * n])
        if k > 0 and (both[:, 2][both[:, 0] < -0.004] + z0).max(initial=-9) > PALM_Z: return -1.0
        return clear(np.concatenate([core + (rr * math.sqrt(1 - v * v))[:, None] * n + [0, v * ww / 2, 0] for v in (-0.7, 0.0, 0.7)]))   # 안쪽 면, 폭 세 줄
    best = (9.0, (0.0, 0.0, 0.0))
    for a0 in np.arange(0, LIMIT[0] + 0.01, GRID):
        g0 = last_gap((a0,))
        if g0 < GAP: break                                                # 첫마디가 자루에 닿았다
        for a1 in np.arange(0, LIMIT[1] + 0.01, GRID):
            g1 = last_gap((a0, a1))
            if g1 < GAP: break
            a2, g2 = None, 0.0
            for step in (GRID, 0.5):                                       # 굵게 한 번, 그 자리에서 0.5도로 한 번 더
                for c in np.arange(0 if a2 is None else a2 + 0.5, LIMIT[2] + 0.01, step):
                    gc = last_gap((a0, a1, c))
                    if gc < GAP: break
                    a2, g2 = c, gc
                if a2 is None: break
            if a2 is None: continue
            score = min(g0, 0.01) + min(g1, 0.01) + min(g2, 0.01) - 3e-5 * (a0 + a1 + a2)   # 세 마디 틈의 합(작을수록 감쌈) - 굽힘 덤
            best = min(best, (score, (float(a0), float(a1), float(a2))))
    return best[1]

def fist_fingers():
    """이완 손 FINGERS에서 굽힘·벌림·비틀림만 바꾼 표. 굽힘은 손가락마다 자루에 맞춰 푼다(FIST_SET에 있는 손가락은 정한 값을 쓴다)."""
    H = grip_frame((0, 0, 0)).inverted()
    def row(r):
        if r[0] in FIST_SET: return r[:7] + (*FIST_SET[r[0]], 0.0)
        return r[:7] + (wrap(r, H @ T(r[2], r[1], r[3]) @ Rz(SPLAY)), SPLAY, 0.0)
    return [row(r) for r in RP.FINGERS]

def fit_thumb(FF):
    """엄지 값 탐색(마디를 캡슐로 근사, 반지름 = 마디 시작 두께의 절반): 굵은 격자 -> 좋은 후보 8개를 좌표 하강.
    끝마디가 검지 둘째마디에 THUMB_GAP 틈으로 얹히고, 아무것도 뚫지 않고, 손바닥 덩어리에 묻히지 않고, 끝이 가드 면을 넘지 않게."""
    def segdist(p1, q1, p2, q2):
        d1, d2, r = q1 - p1, q2 - p2, p1 - p2; a, e, f, c, b = d1.dot(d1), d2.dot(d2), d2.dot(r), d1.dot(r), d1.dot(d2); den = a * e - b * b
        s = min(max((b * f - c * e) / den, 0), 1) if den > 1e-12 else 0.0
        t = (b * s + f) / e
        if t < 0: t, s = 0, min(max(-c / a, 0), 1)
        elif t > 1: t, s = 1, min(max((b - c) / a, 0), 1)
        return ((p1 + d1 * s) - (p2 + d2 * t)).length
    obs = []                                                          # 장애물 캡슐(끝점, 끝점, 반지름): 손가락 마디 12개, 자루, 가드
    for (_, y, x0, z0, w, t, lr, curl, sp, _) in FF:
        M = T(x0, y, z0) @ Rz(sp); ww = w
        for k in range(3):
            L = RP.MID_LEN * lr * RP.SEG_RATIO[k] / sum(RP.SEG_RATIO); M = M @ Ry(curl[k])
            obs.append((M @ Vector((0, 0, 0)), M @ Vector((L, 0, 0)), ww * t / w / 2)); M = M @ T(L, 0, 0); ww *= RP.SEG_TAPER[0] * RP.SEG_STEP
    target = obs.pop(1); G = grip_frame((0, 0, 0)); Gi = G.inverted()   # 다가갈 대상 = 검지 둘째마디(관통 검사는 touch 항이 맡는다)
    handle = (G @ Vector((HS0 - 0.012, 0, 0)), G @ Vector((HS1, 0, 0)), HA)
    obs += [handle, (G @ Vector((HS1 + 0.0035, -0.021, 0)), G @ Vector((HS1 + 0.0035, 0.025, 0)), 0.009)]
    tt = RP.THUMB_W[1]; L0, L1, L2 = RP.THUMB_LEN
    def segs(p):   # 엄지 캡슐 3개: 손허리(두덩 밖으로 나온 부분), 첫마디, 끝마디
        M = T(*RP.THUMB_ROOT) @ Rz(p[0]) @ Ry(p[1]) @ Rx(p[2]); a = M @ Vector((0.012, 0, 0)); M = M @ T(L0, 0, 0); b = M.translation.copy()
        M = M @ Ry(p[3]) @ T(L1, 0, 0); c = M.translation.copy(); d = M @ Ry(p[4]) @ Vector((L2, 0, 0))
        return [(a, b, tt * 1.15 / 2), (b, c, tt / 2), (c, d, tt * 0.88 / 2)]
    def buried(q, r):   # 점이 손바닥 덩어리 속에 묻힌 깊이(타원체 근사)
        return max(max(0.0, (1 - Vector([(q[i] - c[i]) / h[i] for i in range(3)]).length) * min(h) + r) for c, h in PALM_BLOBS)
    def cost(p):
        S3 = segs(p); c, d, r = S3[2]
        pen = sum(max(0, 0.0008 - (segdist(a, b, p2, q2) - r1 - r2)) for a, b, r1 in S3 for p2, q2, r2 in obs)
        bury = sum(buried(a.lerp(b, u), 0.0) for a, b, _ in S3[1:] for u in (0.0, 0.5, 1.0))
        touch = abs(segdist(c, d, target[0], target[1]) - r - target[2] - THUMB_GAP)
        past = max(0, (Gi @ d).x + r - HS1)
        hug = segdist(c, d, handle[0], handle[1])
        # 가중치: 관통·가드 넘기는 금지에 가깝게(3000), 손바닥에 묻히는 것도 크게(2000), 그 안에서 검지에 얹히는 거리(1000)를 줄이고,
        # 같은 값이면 끝마디가 자루 쪽으로 붙은 해를 고른다(30: 1cm에 0.3이라 앞의 조건을 깨지 못한다)
        return 3000 * pen + 3000 * past + 2000 * bury + 1000 * touch + 30 * hug
    # 격자: 벌림·숙임 10도, 돌림 20도, 굽힘 20도 간격(범위는 THUMB_LO·THUMB_HI)
    grid = itertools.product(*(range(lo, hi + 1, st) for lo, hi, st in zip(THUMB_LO, THUMB_HI, (10, 10, 20, 20, 20))))
    fin = []
    for cur, p in sorted((cost(p), p) for p in grid)[:8]:
        p = list(p); step = 4.0
        while step > 0.05:
            better = False
            for i, sgn in itertools.product(range(5), (-step, step)):
                q = list(p); q[i] = min(max(q[i] + sgn, THUMB_LO[i]), THUMB_HI[i]); c = cost(q)
                if c < cur - 1e-9: p, cur, better = q, c, True
            if not better: step /= 2
        fin.append((cur, p))
    cur, p = min(fin)
    return dict(open=round(p[0], 1), drop=round(p[1], 1), roll=round(p[2], 1), curl=(round(p[3], 1), round(p[4], 1))), cur

def fist(kit, W, hy, hz, detail, fingers=None, thumb=None):
    RP.hand(kit, W, hy, hz, detail, fingers=fist_fingers() if fingers is None else fingers, thumb=thumb or FIST_THUMB)

def knife(kit, W, detail):
    M = grip_frame(W); bm = kit.bm
    sides = (16, 10, 6)[detail]; bev = (1.0, 1.0, 0.0)[detail]
    def tube(sa, sb, f, tag):   # 자루 축을 따라가는 타원 통
        kit.cyl(M @ T((sa + sb) / 2, 0, 0) @ Ry(90) @ S(HB, HA, 1), hk(sa) * f, hk(sb) * f, sb - sa, sides, tag)
    # 자루: 어두운 심 + 그립 마디 5개(사이가 그립 홈)
    if detail < 2:
        tube(HS0, HS1, 0.89, DARK)
        pitch = (HS1 - HS0) / 5
        for i in range(5): tube(HS0 + i * pitch + 0.00175, HS0 + (i + 1) * pitch - 0.00175, 1.0, GRAPHITE)
    else:
        tube(HS0, HS1, 1.0, GRAPHITE)
    # 폼멜(각진 마개 + 밝은 끝판)
    kit.box(M, HS0 - 0.012, HS0, 2.35 * HA * HTAPER, 2.7 * HB * HTAPER, DARK, bevel=0.003 * bev)
    if detail < 2: kit.box(M, HS0 - 0.0145, HS0 - 0.011, 0.015, 0.010, ARMOR, bevel=0.001 * bev)
    # 가드: 날 끝 쪽으로 길고 등 쪽은 짧은 쐐기(앞으로 좁아짐) + 날 쪽 면의 얇은 밝은 판(2단)
    kit.box(M @ T(0, 0.004, 0), HS1, HS1 + 0.006, 0.042, 0.017, DARK, bevel=0.002 * bev, taper=0.86, taper_t=0.80)
    if detail < 2: kit.box(M @ T(0, 0.003, 0), HS1 + 0.0055, HS1 + 0.0075, 0.032, 0.0105, ARMOR, bevel=0.0006 * bev)
    # 날(탄토): 등은 곧고 끝에서 살짝 내려오며, 앞날이 각지게 꺾인다. 평면부는 무광 어두운 칸, 간 면은 마모 칸(밝은 금속)
    B = M @ T(HS1 + 0.007, 0, 0); t = BLADE_T; L = BLADE_L
    kit.box(B @ T(0, 0.0005, 0), 0.0, 0.012, 0.027, t + 0.001, GRAPHITE, bevel=0.0008 * bev)   # 리카소
    flat = [(0.010, -0.013), (L - 0.050, -0.013), (L - 0.010, -0.0082), (L - 0.038, 0.004), (0.010, 0.004)]
    edge = [(0.010, 0.015), (L - 0.030, 0.015), (L, -0.007)]
    def v(p, z): return bm.verts.new(B @ Vector((p[0], p[1], z)))
    def f(vs, tag): bm.faces.new(vs).material_index = tag
    top, bot, e = [v(p, t / 2) for p in flat], [v(p, -t / 2) for p in flat], [v(p, 0) for p in edge]
    f(top, DARK); f(bot[::-1], DARK)
    for a, b in ((0, 1), (1, 2)): f([top[a], top[b], bot[b], bot[a]], DARK)                      # 등
    for sd in (top, bot):
        f([sd[4], sd[3], e[1], e[0]], DARK + WEAR); f([sd[3], sd[2], e[2], e[1]], DARK + WEAR)   # 주 날, 앞날
    f([top[2], bot[2], e[2]], DARK + WEAR)
    f([top[0], bot[0], bot[4], top[4]], DARK); f([top[4], bot[4], e[0]], DARK)
    kit.box(B @ T(0, -0.0055, 0), 0.030, L - 0.062, 0.0020, t + 0.0008, CYAN)                    # 발광 선 1줄(날 홈, 양면)

# ------------------------------------------------------------------ 측정 도구
def shells(bm):
    """닫힌 조각(연결 성분)마다 BVH 하나"""
    seen, out = set(), []
    for f0 in bm.faces:
        if f0 in seen: continue
        comp, st = [f0], [f0]; seen.add(f0)
        while st:
            for e in st.pop().edges:
                for g in e.link_faces:
                    if g not in seen: seen.add(g); comp.append(g); st.append(g)
        vs = list({v for f in comp for v in f.verts}); ix = {v: i for i, v in enumerate(vs)}
        out.append(BVHTree.FromPolygons([v.co.copy() for v in vs], [[ix[v] for v in f.verts] for f in comp]))
    return out
RAYS = (Vector((0.371, 0.557, 0.743)).normalized(), Vector((-0.6, 0.3, 0.742)).normalized())
def inside(tree, p):
    """두 방향으로 쏜 선이 모두 조각을 홀수 번 지나면 안"""
    for d in RAYS:
        o, hits = p, 0
        while hits < 60:
            h = tree.ray_cast(o, d)
            if h[0] is None: break
            hits += 1; o = h[0] + d * 1e-6
        if hits % 2 == 0: return False
    return True
NEAR = 0.03   # 이보다 먼 면은 안쪽 판정을 하지 않는다(자루 굵기보다 깊은 관통은 없다)
def signed(trees, P):
    """점들에서 닫힌 조각들까지 부호 거리 최솟값(mm, -는 파고든 깊이)"""
    best = 1e9
    for p in P:
        p = Vector(p)
        for t in trees:
            dist = t.find_nearest(p)[3]
            if dist < NEAR or dist < best: best = min(best, -dist if (dist < NEAR and inside(t, p)) else dist)
    return round(best * 1000, 2)
def dense(bm, mask=None):
    """정점 + 모서리를 8등분한 점(마디 통은 양 끝에만 정점이 있다). mask: 정점 번호별 참·거짓"""
    return [e.verts[0].co.lerp(e.verts[1].co, u / 8) for e in bm.edges
            if mask is None or (mask[e.verts[0].index] and mask[e.verts[1].index]) for u in range(9)]
def co_of(bm): return np.array([v.co[:] for v in bm.verts])

# ------------------------------------------------------------------ 단계
def load(log):
    """작업본을 열고(읽기만) 오른손 뼈·거울·손목 기준점 W를 구한다."""
    C = SimpleNamespace(log=log)
    RL = json.load(open(WORK + "/refine_log.json", encoding="utf-8"))["log"]
    C.BLK = {int(k): v for k, v in RL["part_blocks"].items()}; C.DENS = RL["texel_density_px_per_m"]
    bpy.ops.wm.open_mainfile(filepath=WORK + "/ghost7_work.blend")
    C.sc = bpy.context.scene; C.arm = bpy.data.objects["Armature"]; C.body = bpy.data.objects["ghost7_LOD0"]; C.mat = C.body.data.materials[0]
    BH = {b.name: Vector(b.head_local) for b in C.arm.data.bones}
    R_OFF = BH[BONE] - Vector((-BH["LeftHand"].x, BH["LeftHand"].y, BH["LeftHand"].z))
    MIRROR = Matrix.Translation(R_OFF) @ Matrix.Diagonal((-1, 1, 1, 1))          # refine_ai_parts.py와 같은 거울
    REST = C.arm.matrix_world @ C.arm.data.bones[BONE].matrix_local               # T자세의 RightHand 뼈 행렬
    C.TO_BONE = REST.inverted() @ MIRROR                                          # 왼손 좌표 -> 오른손 -> 뼈 로컬
    log("bone", dict(name=BONE, rest_head=[round(x, 4) for x in REST.translation], mirror_offset=[round(x, 4) for x in R_OFF]))
    # W: 기록 값(4자리)에서 시작해 작업본의 오른손 정점에 맞춘다
    me = C.body.data; n = len(me.vertices)
    part = np.zeros(n, np.int32); me.attributes["ghost7_part"].data.foreach_get("value", part)
    co = np.empty(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    C.part = part; C.HAND_R = (part == 3) & (co[:, 0] < 0)
    kd = KDTree(int(C.HAND_R.sum()))
    for i, p in enumerate(co[C.HAND_R]): kd.insert(p, i)
    kd.balance()
    C.hy, C.hz = RL["handR_cut"]["half"][1:]
    def miss(Wl):   # 이완 손을 Wl에 만들어 거울로 옮겼을 때 작업본 오른손 정점까지의 차
        k = RP.Kit(); RP.hand(k, Wl, C.hy, C.hz, 0)
        return np.array([(Vector(kd.find(MIRROR @ v.co)[0]) - MIRROR @ v.co)[:] for v in k.bm.verts])
    W = MIRROR.inverted() @ Vector(RL["handR_cut"]["center"])
    d = miss(W).mean(0); C.W = W + Vector((-d[0], d[1], d[2]))
    err = np.linalg.norm(miss(C.W), axis=1)
    log("relaxed_hand_vs_work", dict(W_left_coords=[round(x, 5) for x in C.W], verts=len(err), work_verts=int(C.HAND_R.sum()),
                                     mean_mm=round(float(err.mean()) * 1000, 4), max_mm=round(float(err.max()) * 1000, 4)))
    return C

def build(C):
    """소품 오브젝트(정점 = 뼈 로컬 좌표). 면의 재질 칸 -> 아틀라스 블록 UV(refine_ai_parts.py의 face_uv와 같은 방식)"""
    TS, BW = 2048, 64
    def face_uv(points, tag, seed):
        pts = np.array(points); nrm = np.cross(pts[1] - pts[0], pts[-1] - pts[0])
        ax = int(np.argmax(np.abs(nrm))); q = pts[:, [i for i in range(3) if i != ax]]; c = q.mean(0); ext = (q.max(0) - q.min(0)).max()
        s = min(C.DENS, (BW - 12) / max(ext, 1e-5)); room = max(0.0, (BW - 12 - ext * s) / 2)
        jx, jy = np.random.default_rng(seed).uniform(-room, room, 2) if room > 0 else (0, 0)
        x, y = C.BLK[tag]
        return [((x + BW / 2 + jx + (p[0] - c[0]) * s) / TS, (y + BW / 2 + jy + (p[1] - c[1]) * s) / TS) for p in q]
    def make(name, fn, parent, seed):
        kit = RP.Kit(); fn(kit); bm = kit.finish()
        bmesh.ops.transform(bm, matrix=C.TO_BONE, verts=bm.verts); bmesh.ops.reverse_faces(bm, faces=bm.faces)
        uvl = bm.loops.layers.uv.new("map1"); bm.faces.index_update()
        for fc in bm.faces:
            uvs = face_uv([l.vert.co[:] for l in fc.loops], fc.material_index, seed * 100000 + fc.index)
            for l, uv in zip(fc.loops, uvs): l[uvl].uv = uv
            fc.material_index = 0; fc.smooth = True
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
        me.materials.append(C.mat); me.set_sharp_from_angle(angle=math.radians(40.0))
        ob = bpy.data.objects.new(name, me); C.sc.collection.objects.link(ob); ob.parent = parent
        return ob
    C.FF = fist_fingers()
    C.log("fist_curl_deg", {r[0]: dict(curl=r[7], total=sum(r[7]), splay=r[8]) for r in C.FF}); C.log("fist_thumb", FIST_THUMB)
    C.log("grip", dict(GRIP_O=GRIP_O, GRIP_TH=GRIP_TH, GRIP_PITCH=GRIP_PITCH, blade_to_forearm_deg=round(math.degrees(math.acos(
        (grip_frame((0, 0, 0)).to_3x3() @ Vector((1, 0, 0))).x)), 1)))
    builders = dict(fist_R=lambda k, d: fist(k, C.W, C.hy, C.hz, d, C.FF), knife=lambda k, d: knife(k, C.W, d))
    C.sets = {}
    for i, (key, fn) in enumerate(builders.items()):
        sk = bpy.data.objects.new(f"socket_hand_R_{key}", None); C.sc.collection.objects.link(sk); sk.empty_display_size = 0.05
        obs = [make(f"ghost7_{key}_LOD{d}", lambda k, d=d: fn(k, d), sk, 10 * i + d) for d in range(3)]
        C.sets[key] = SimpleNamespace(file=f"ghost7_prop_{key}.fbx", socket=sk, lods=obs)
        tris = [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in obs]
        C.log(f"{key}_tris", tris); assert tris[0] <= TRI_MAX[key]
    kb = np.array([v.co[:] for v in C.sets["knife"].lods[0].data.vertices])
    C.log("knife_bounds_bone_local", [kb.min(0).round(4).tolist(), kb.max(0).round(4).tolist()])

def verify(C):
    """주먹이 이완 손과 같은 손바닥·손목을 쓰는지, 자루 둘레 틈, 관통 여부(모두 LOD0, 왼손 좌표)"""
    def hand(fingers, thumb):
        k = RP.Kit(); RP.hand(k, C.W, C.hy, C.hz, 0, fingers=fingers, thumb=thumb); k.finish(); k.bm.verts.index_update(); return k.bm
    def straight(i, k0):   # i번 손가락의 k0번째 마디부터 편 표
        return [r[:7] + (r[7][:k0] + (0,) * (3 - k0),) + r[8:] if j == i else r for j, r in enumerate(C.FF)]
    # 부위는 정점 번호가 아니라 "그 값만 바꿨을 때 움직이는 정점"으로 가른다(bmesh가 지운 자리를 다시 써서 생성 순서와 번호가 다르다)
    fb = hand(C.FF, FIST_THUMB); A = co_of(fb)
    def moved(fingers, thumb): return (co_of(hand(fingers, thumb)) != A).any(1)
    FM = [moved(straight(i, 0), FIST_THUMB) for i in range(4)]                   # 손가락별 마디 전체
    TIP = np.any([moved(straight(i, 1), FIST_THUMB) for i in range(4)], axis=0)  # 둘째·끝마디
    TM = moved(C.FF, dict(FIST_THUMB, curl=(0, 0)))                              # 엄지 두 마디(손허리 제외)
    C.PALM = (A == co_of(hand(None, None))).all(1)                               # 이완 손과 좌표가 똑같은 정점 = 손바닥·손등 판·손목 베어링
    C.fist_co = A
    C.log("fist_palm_wrist_vs_relaxed", dict(identical_verts=int(C.PALM.sum()), of=len(A), thumb_verts=int(TM.sum())))
    kn = RP.Kit(); knife(kn, C.W, 0); kn.finish(); tk = shells(kn.bm)
    def only(mask):   # 주먹에서 mask 정점만 남긴 조각들
        b = fb.copy(); bmesh.ops.delete(b, geom=[v for v in b.verts if not mask[v.index]], context='VERTS'); return shells(b)
    palm = only(C.PALM)
    gaps = {r[0]: signed(tk, dense(fb, FM[i])) for i, r in enumerate(C.FF)}
    gaps["thumb"] = signed(tk, dense(fb, TM))
    gaps["thumb_vs_fingers"] = signed(only(np.any(FM, axis=0)), dense(fb, TM))
    gaps["knife_vs_palm"] = min(signed(palm, dense(kn.bm)), signed(tk, dense(fb, C.PALM)))   # 손바닥 덩어리·두덩·손등 판·베어링과 칼
    gaps["fingertips_vs_palm"] = signed(palm, dense(fb, TIP))
    gaps["thumb_vs_palm"] = signed(palm, dense(fb, TM))                          # 엄지 두 마디가 손바닥 덩어리에 묻힌 깊이
    rb = hand(None, None); RT = (co_of(hand(None, dict(RP.THUMB, curl=(0, 0)))) != co_of(rb)).any(1)
    gaps["relaxed_thumb_vs_palm"] = signed(palm, dense(rb, RT))                  # 비교 기준: 이완 손의 같은 값(첫 관절이 두덩에 걸쳐 있다)
    C.log("gap_mm(min, -=penetration)", gaps)
    bad = {k: v for k, v in gaps.items() if v < 0 and "thumb_vs_palm" not in k}
    if gaps["thumb_vs_palm"] < gaps["relaxed_thumb_vs_palm"]: bad["thumb_vs_palm"] = gaps["thumb_vs_palm"]
    if bad: print("!! 관통:", bad, "- 자루를 바꿨으면 --fit-thumb으로 엄지를 다시 찾는다")

def export(C):
    """export.py의 COMMON과 같은 설정(빈 오브젝트 포함)으로 내보내고, 다시 불러와 본 모델의 RightHand 뼈에 붙여 잰다."""
    COMMON = dict(use_selection=True, object_types={'EMPTY', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                  axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
                  use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
                  path_mode='RELATIVE', embed_textures=False, use_triangles=False, bake_anim=False)
    for st in C.sets.values():
        st.socket.matrix_world = Matrix.Identity(4)                    # 겹침 검사가 소켓을 뼈에 붙여 뒀을 수 있다
        bpy.context.view_layer.update(); bpy.ops.object.select_all(action='DESELECT')
        for o in [st.socket] + st.lods: o.select_set(True)
        bpy.context.view_layer.objects.active = st.socket
        bpy.ops.export_scene.fbx(filepath=f"{EXP}/{st.file}", **COMMON)
    def load_fbx(fn):
        before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=f"{EXP}/{fn}")
        return [o for o in bpy.data.objects if o not in before]
    def drop(objs):
        for o in objs:
            dt = o.data; bpy.data.objects.remove(o)
            if isinstance(dt, bpy.types.Mesh): bpy.data.meshes.remove(dt)
    fin = load_fbx("ghost7_final.fbx")
    farm = next(o for o in fin if o.type == 'ARMATURE')
    fl0 = next(o for o in fin if o.name.startswith("ghost7_handR_LOD0"))   # 오른손은 몸에서 떼어 낸 메시다(common.split_hand_r)
    FB = farm.matrix_world @ farm.data.bones[BONE].matrix_local
    gi = fl0.vertex_groups[BONE].index
    rigid = [fl0.matrix_world @ v.co for v in fl0.data.vertices if len(v.groups) == 1 and v.groups[0].group == gi]
    kd = KDTree(len(rigid))
    for i, p in enumerate(rigid): kd.insert(p, i)
    kd.balance()
    for key, st in C.sets.items():
        new = load_fbx(st.file); root = next(o for o in new if o.type == 'EMPTY'); m0 = next(o for o in new if o.name.startswith(f"ghost7_{key}_LOD0"))
        P = np.array([v.co[:] for v in m0.data.vertices]); src = np.array([v.co[:] for v in st.lods[0].data.vertices])
        rep = dict(objects=sorted(o.name for o in new), root_matrix_identity=bool(np.allclose(np.array(root.matrix_world), np.eye(4), atol=1e-5)),
                   child_local_identity=bool(np.allclose(np.array(m0.matrix_local), np.eye(4), atol=1e-5)),
                   tris=sum(len(p.vertices) - 2 for p in m0.data.polygons), materials=[m.name for m in m0.data.materials],
                   uv=[u.name for u in m0.data.uv_layers], bounds_m=[P.min(0).round(4).tolist(), P.max(0).round(4).tolist()],
                   vs_source_max_mm=round(float(np.abs(P - src).max() * 1000), 4) if len(P) == len(src) else "vertex count differs")
        if key == "fist_R":   # 손바닥·판·베어링 정점을 본 모델 뼈에 붙였을 때 기존 오른손 정점까지 거리
            assert np.abs(src - np.array([(C.TO_BONE @ Vector(a))[:] for a in C.fist_co])).max() < 1e-6
            dd = [kd.find(FB @ Vector(p))[2] for p in src[C.PALM]]
            rep["palm_wrist_vs_final_fbx_right_hand_mm"] = dict(verts=len(dd), mean=round(float(np.mean(dd)) * 1000, 4), max=round(float(np.max(dd)) * 1000, 4))
        C.log(f"reimport_{st.file}", rep); drop(new)
    drop(fin)

def clip_action(C, clip):
    if not hasattr(C, "acts"): C.acts = {}
    if clip not in C.acts:
        before = set(bpy.data.objects); a0 = set(bpy.data.actions); bpy.ops.import_scene.fbx(filepath=f"{C.clip_dir}/ghost7@{clip}.fbx")
        C.acts[clip] = [x for x in bpy.data.actions if x not in a0][0]
        for o in [o for o in bpy.data.objects if o not in before]: bpy.data.objects.remove(o)
    return C.acts[clip]
def set_pose(C, clip=None, frame=None):
    arm = C.arm
    if arm.animation_data: arm.animation_data.action = None
    for b in arm.pose.bones: b.location = (0, 0, 0); b.rotation_quaternion = (1, 0, 0, 0); b.rotation_euler = (0, 0, 0); b.scale = (1, 1, 1)
    if clip:
        act = clip_action(C, clip); arm.animation_data_create(); arm.animation_data.action = act; arm.animation_data.action_slot = act.slots[0]
    C.sc.frame_set(frame or 1)
    for st in C.sets.values(): st.socket.matrix_world = arm.matrix_world @ arm.pose.bones[BONE].matrix
    bpy.context.view_layer.update()

def overlap(C):
    """찌르기 클립의 프레임마다 소품(손바닥·베어링 제외)이 몸 안으로 파고드는 깊이(check_overlap.py와 같은 방식)와 칼이 바닥 아래로 내려간 깊이.
    찌르는 구간(STAB)을 포함하면서 몸 관통이 0인 가장 긴 연속 구간을 소품 켜기·끄기 구간으로 낸다."""
    me = C.body.data; polys = [list(p.vertices) for p in me.polygons if not C.part[p.vertices[0]]]
    fist_v = [v.co.copy() for v, keep in zip(C.sets["fist_R"].lods[0].data.vertices, ~C.PALM) if keep]
    local = fist_v + [v.co.copy() for v in C.sets["knife"].lods[0].data.vertices]; nf = len(fist_v)
    dg = bpy.context.evaluated_depsgraph_get()
    def depth():   # (정점별 부호 거리, 칼의 가장 낮은 z)
        dg.update(); ev = C.body.evaluated_get(dg); m = ev.to_mesh()
        tree = BVHTree.FromPolygons([v.co.copy() for v in m.vertices], polys); ev.to_mesh_clear()
        Mw = C.arm.matrix_world @ C.arm.pose.bones[BONE].matrix; out = np.full(len(local), 0.05); zmin = 9.0
        for i, p in enumerate(local):
            p = Mw @ p; loc, nrm, _, dist = tree.find_nearest(p, 0.05)
            if loc is not None: out[i] = -dist if ((p - loc).dot(nrm) < -0.0005 and inside(tree, p)) else dist
            if i >= nf: zmin = min(zmin, p.z)
        return out, zmin
    set_pose(C); outside = depth()[0] > 0.001
    res = {}
    for clip, (s0, s1) in STAB.items():
        f0, f1 = map(int, clip_action(C, clip).frame_range); rows = []; low = []
        for f in range(f0, f1 + 1):
            set_pose(C, clip, f); d, zmin = depth(); pen = np.maximum(np.where(outside, -d, 0.0), 0.0)
            rows.append((round(float(pen[:nf].max()) * 1000, 1), round(float(pen[nf:].max()) * 1000, 1), round(max(0.0, -zmin) * 1000, 1)))
            low.append(round(zmin * 1000, 1))
        body = [max(a, b) for a, b, _ in rows]; on = off = None
        if max(body[s0 - f0:s1 - f0 + 1]) == 0:
            on, off = s0, s1
            while on > f0 and body[on - 1 - f0] == 0: on -= 1
            while off < f1 and body[off + 1 - f0] == 0: off += 1
        win = rows[on - f0:off - f0 + 1] if on is not None else []
        res[clip] = dict(frames=[f0, f1], stab=[s0, s1], fist_max_mm=max(r[0] for r in rows), knife_max_mm=max(r[1] for r in rows),
                         knife_worst_frame=f0 + int(np.argmax([r[1] for r in rows])), on_off=[on, off],
                         floor_max_mm_in_window=max((r[2] for r in win), default=None), floor_mm_at_stab_end=rows[s1 - f0][2],
                         knife_lowest_mm_in_window=min(low[on - f0:off - f0 + 1], default=None) if on is not None else None,
                         per_frame_fist_knife_floor_mm=rows, per_frame_knife_lowest_mm=low)
        print("##", clip, {k: v for k, v in res[clip].items() if not k.startswith("per_frame")})
    set_pose(C); C.log_quiet("props_into_body", res)

def render(C, samples):
    """캐릭터의 이완 오른손을 지우고(이 실행 안에서만) 소켓을 RightHand 뼈에 맞춰 찍는다."""
    sc, arm, pb = C.sc, C.arm, C.arm.pose.bones
    for j in (1, 2): bpy.data.objects[f"ghost7_LOD{j}"].hide_render = True
    bm = bmesh.new(); bm.from_mesh(C.body.data); bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.verts[j] for j in np.nonzero(C.HAND_R)[0]], context='VERTS'); bm.to_mesh(C.body.data); bm.free()
    setup_render(sc, samples=samples)
    fixed = [(o, o.location.copy()) for o in sc.objects if o.type == 'LIGHT' or o.name == "ground"]
    def show_lods(all_lods):   # 평소에는 LOD0만. lods 화면에서는 LOD1을 위, LOD2를 아래에 띄워 함께
        for st in C.sets.values():
            for d, o in enumerate(st.lods):
                o.hide_render = d > 0 and not all_lods
                o.matrix_world = Matrix.Translation((0, 0, (0, LOD_SHIFT, -LOD_SHIFT)[d] if all_lods else 0)) @ st.socket.matrix_world
    def sheet(out, views):
        tmp = os.path.splitext(out)[0] + "_tiles"; os.makedirs(tmp, exist_ok=True); tiles = []
        for name, clip, frame, base, off, lens in views:
            set_pose(C, clip, frame); show_lods(name == "lods"); mw = arm.matrix_world
            hip = mw @ pb["Hips"].head
            for o, l0 in fixed: o.location = l0 + Vector((hip.x, hip.y, 0))      # 조명·바닥이 캐릭터를 따라감(루트 모션)
            left = (mw @ pb["LeftUpLeg"].head) - (mw @ pb["RightUpLeg"].head); left.z = 0; left.normalize(); back = Vector((0, 0, 1)).cross(left)
            if base == "grip": tgt = C.sets["knife"].socket.matrix_world @ (C.TO_BONE @ (Vector(C.W) + Vector(GRIP_AIM)))
            else: tgt = mw @ pb[base].head + Vector((0, 0, 0.2 if base == "Hips" else 0))
            add_camera(sc, tgt + left * off[0] + back * off[1] + Vector((0, 0, off[2])), tgt, lens=lens, name="cam_" + name)
            sc.render.resolution_x = sc.render.resolution_y = 800; sc.render.filepath = f"{tmp}/{name}.png"
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(sc.render.filepath); p = np.empty(800 * 800 * 4, np.float32); im.pixels.foreach_get(p)
            tiles.append(p.reshape(800, 800, 4)); bpy.data.images.remove(im)
        rows = [np.concatenate(tiles[r:r + 3], axis=1) for r in range(0, len(tiles), 3)]
        img_px = np.concatenate(rows[::-1], axis=0)                                # Blender 픽셀은 아래 -> 위
        img = bpy.data.images.new("sheet", img_px.shape[1], img_px.shape[0], alpha=False); img.pixels.foreach_set(np.ascontiguousarray(img_px).ravel())
        img.filepath_raw = out; img.file_format = 'PNG'; img.save(); shutil.rmtree(tmp, ignore_errors=True); print("SHEET", out)
    sheet(REND + "/ghost7_stabprops_grip.png", VIEWS_GRIP)
    sheet(REND + "/ghost7_stabprops_pose.png", VIEWS_POSE)

def main():
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    if '--fit-thumb' in args:
        print("## fit_thumb", fit_thumb(fist_fingers())); return
    LOG = {}
    def log(k, v): LOG[k] = v; print("##", k, v)
    C = load(log); C.log_quiet = LOG.__setitem__; C.clip_dir = args[args.index('--clips') + 1] if '--clips' in args else EXP; build(C); verify(C)
    if '--overlap' in args:
        overlap(C)
        if '--no-export' in args and C.clip_dir == EXP:   # 클립만 고쳤을 때: 소품 FBX는 그대로 두고 기록의 이 항목만 새로 쓴다
            full = json.load(open(WORK + "/stab_props_log.json", encoding="utf-8")); full["props_into_body"] = LOG["props_into_body"]
            json.dump(full, open(WORK + "/stab_props_log.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
        elif '--no-export' in args: json.dump(LOG["props_into_body"], open(C.clip_dir + "/props_into_body.json", "w"), indent=1)   # 덮어쓰기 전 검사 기록
    if '--no-export' not in args:
        export(C)
        json.dump(LOG, open(WORK + "/stab_props_log.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    if '--render' in args:
        i = args.index('--render'); render(C, int(args[i + 1]) if len(args) > i + 1 and args[i + 1].isdigit() else 64)

if __name__ == "__main__":
    main()
