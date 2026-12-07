# 자세 표(fingers.POSES)의 값을 손 메시의 틈으로 맞추는 탐색. 결과를 출력만 하고, 사람이 표(와 make_stab_props.FIST_SET·FIST_THUMB)에 옮겨 적는다.
# 사용: blender -b --factory-startup --python fit_pose.py -- thumb <자세> <엄지-손가락 목표 틈 mm> <roll 최소> <roll 최대>
#         엄지 5개 값(벌림, 숙임, 돌림, 굽힘 2개)을 표의 값에서 시작해 좌표 하강. 돌림 범위를 좁혀 두면 벌림·숙임·굽힘으로 자리를 찾는다
#       blender -b --factory-startup --python fit_pose.py -- grip
#         칼 쥔 손의 약지·새끼: 둘째·끝마디는 표의 값, 첫마디와 벌림을 훑어 자루 틈이 GAP 이상이면서 가장 붙는 값
#       blender -b --factory-startup --python fit_pose.py -- curl <자세> <끝마디 각>
#         네 손가락: 끝마디를 고정하고 첫·둘째마디를 훑어 손끝이 손바닥에 GAP 이상 떨어지면서 가장 깊이 쥔 값
# 2026-12-07에 쓴 순서: grip -> thumb grip 1.5 55 85 -> curl fist 60 -> thumb fist 1.5 55 85 -> thumb half 3 75 85 -> thumb relax 4 70 70
import sys, itertools, numpy as np
sys.path.insert(0, "C:/Users/mbc/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7/02_blender_work/scripts")
import fingers as F, make_stab_props as SP
GAP = 0.9            # 자루·손바닥과 남길 틈(mm)
THUMB_PALM = -6.9    # 엄지가 손바닥 덩어리에 묻혀도 되는 깊이(mm) = rest 손의 값
LO, HI = (-60, 0, 0, 0, 0), (10, 70, 180, 60, 60)

def thumb(name, want, roll_lo, roll_hi):
    base = F.vec(name); knife = name == "grip"
    lo, hi = list(LO), list(HI); lo[2], hi[2] = roll_lo, roll_hi
    start = np.clip(base[20:], lo, hi)
    def cost(p):
        v = base.copy(); v[20:] = p; g = F.gaps(v, knife)
        c = 1000 * max(0, want - 0.5 - g["thumb-fingers"]) + 3 * abs(g["thumb-fingers"] - want) + 300 * max(0, THUMB_PALM - g["thumb-palm"])
        if knife: c += 1000 * max(0, GAP - g["knife-fingers"])
        return c + 0.05 * abs(g["thumb-twist-deg"]) + 0.02 * float(np.abs(p - start).sum()), g
    p = start.copy(); cur, g = cost(p); step = 8.0
    while step >= 1.0:
        better = False
        for i, s in itertools.product(range(5), (-step, step)):
            q = p.copy(); q[i] = min(max(q[i] + s, lo[i]), hi[i]); c, gq = cost(q)
            if c < cur - 1e-6: p, cur, g, better = q, c, gq, True
        if not better: step /= 2
    print("FIT thumb", name, [round(float(x), 1) for x in p], g, "cost", round(cur, 2), flush=True)

def finger_gap(v, i, what):
    """i번 손가락(1 검지 ~ 4 새끼)만의 틈: what = knife | palm | 이웃"""
    F.gaps(v, True)                                   # 첫 호출에서 마디 이름표(F._CK)를 만든다
    C = F._CK
    bm = F.hand_mesh(C["H"], 0, v)[0]
    pts = SP.dense(bm, C["fing"][i])
    def only(mask):
        import bmesh
        b = bm.copy(); bmesh.ops.delete(b, geom=[x for x in b.verts if not mask[x.index]], context='VERTS'); return SP.shells(b)
    if what == "knife": return SP.signed(C["knife"], pts)
    if what == "palm":                                # 첫마디 뿌리는 너클 캡이 손바닥에 묻혀 있으므로 둘째·끝마디만 잰다
        return SP.signed(only(C["palm"]), SP.dense(bm, C["fing"][i] & C["tips"]))
    others = np.any([C["fing"][j] for j in range(1, 5) if j != i], axis=0)
    return SP.signed(only(others), pts)

def grip():
    v = F.vec("grip")
    for i in (4, 3):                                   # 새끼 먼저(약지의 이웃 틈이 새끼 값에 달렸다)
        best = None
        for sp, a0 in itertools.product((5,), range(40, 91)):     # 벌림은 소품의 SPLAY와 같게
            w = v.copy(); w[3 * (i - 1)] = a0; w[12 + i - 1] = sp
            k = finger_gap(w, i, "knife")
            if k < GAP or finger_gap(w, i, "palm") < 0.5 or finger_gap(w, i, "이웃") < 0.3: continue
            if best is None or (k, -a0) < best[0]: best = ((k, -a0), a0, sp)
        print("FIT grip", F.NAMES[i], best, flush=True)
        if best: v[3 * (i - 1)] = best[1]; v[12 + i - 1] = best[2]
    print("FIT grip all", F.gaps(v, True))

def curl(name, tip):
    v = F.vec(name)
    for i in range(1, 5):
        best = None
        for c1, c2 in itertools.product(range(60, 91, 2), range(max(80, tip - 10), 101, 2)):
            w = v.copy(); w[3 * (i - 1):3 * i] = (c1, c2, tip)
            if finger_gap(w, i, "palm") >= GAP and (best is None or c1 + c2 > best[0]): best = (c1 + c2, c1, c2)
        print("FIT curl", name, F.NAMES[i], best, flush=True)
        if best: v[3 * (i - 1):3 * i] = (best[1], best[2], tip)
    print("FIT curl all", F.gaps(v))

if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:]
    if a[0] == "thumb": thumb(a[1], float(a[2]), float(a[3]), float(a[4]))
    elif a[0] == "grip": grip()
    elif a[0] == "curl": curl(a[1], float(a[2]))
