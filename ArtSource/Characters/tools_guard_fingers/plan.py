# 경비 손 형상 분석 → 손가락 관절 위치·정점 가중치 계획(JSON). Blender는 apply_plan.py로 이 계획을 적용한다.
# 연결(위상) 정보는 쓰지 않는다: VARCO 메시는 이음매가 많아 표면 거리가 끊긴다. 형상(위치)만 쓴다.
import json, sys, math
import numpy as np
from PIL import Image, ImageDraw

M = json.load(open(sys.argv[1])); OUT = sys.argv[2]; IMG = sys.argv[3]
P = np.array(M['P']); W = M['W']
NAMES = ['Thumb', 'Index', 'Middle', 'Ring', 'Pinky']


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def unit(v): return v / np.linalg.norm(v)


def pca_axis(X, hint):
    c = X.mean(0); U, S, Vt = np.linalg.svd(X - c, full_matrices=False)
    a = Vt[0]
    return c, a if a @ hint > 0 else -a


plan = {'bones': {}, 'weights': {}}
dbg = {}
th_mirror = None; tip_mirror = None  # 오른손 엄지 방향(좌우 거울) — 왼손 엄지 후보를 같은 쪽으로 제한(대장 왼손: 새끼 쪽 손바닥 가장자리가 더 튀어나와 엄지로 잡히던 문제)
for side in ['Right', 'Left']:
    h0 = np.array(M['bones'][side + 'Hand'][0]); ht = np.array(M['bones'][side + 'Hand'][1]); hd = unit(ht - h0)
    hand = np.array([w.get(side + 'Hand', 0) for w in W])
    # 손 뼈 끝점이 손 형상과 어긋난 모델(대장: 손 뼈가 아래를 향함)은 아래팔 방향을 손 방향으로
    cdir = unit(P[hand > 0.5].mean(0) - h0)
    if hd @ cdir < math.cos(math.radians(30)): hd = cdir
    idx = np.where(hand > 0)[0]
    Q = P[idx] - h0
    sh = Q @ hd
    lat = Q - np.outer(sh, hd)
    keep = sh > -0.01
    # 엄지 끝: 손목에서 6cm 넘게 나간 정점 중 손 축에서 옆으로 가장 먼 것
    ld = np.linalg.norm(lat, axis=1)
    cand = np.where(keep & (sh > 0.06))[0]
    if th_mirror is not None:
        same = cand[(lat[cand] @ th_mirror) > 0.5 * ld[cand]]
        if len(same): cand = same
    th_tip = cand[np.argmax(ld[cand])]
    th_dir = unit(lat[th_tip])
    if side == 'Right': th_mirror = th_dir * np.array([-1.0, 1.0, 1.0])
    # 네 손가락 끝: 손 뼈 기준 가로 각도 6° 안에서 손 길이 방향으로 가장 멀리 나간 정점(엄지 제외)
    zb = np.array(M['bones'][side + 'Hand'][2]); zb = unit(zb - hd * (zb @ hd)); x2 = np.cross(zb, hd)
    ang = np.degrees(np.arctan2(Q @ x2, np.maximum(sh, 1e-4)))
    th_ang = ang[th_tip]
    # 네 손가락 끝: 옆 방향 2.5mm 칸마다 가장 멀리 나간 높이(손끝 윤곽선)의 두드러진 봉우리 4개(엄지 쪽 봉우리 제외)
    u = Q @ x2
    fz = keep & (np.linalg.norm(Q - Q[th_tip], axis=1) > 0.03)
    lo_u, hi_u = u[fz].min(), u[fz].max(); nb_ = int((hi_u - lo_u) / 0.0025) + 1
    env = np.full(nb_, -1.0); arg = np.full(nb_, -1)
    for i in np.where(fz)[0]:
        bi = int((u[i] - lo_u) / 0.0025)
        if sh[i] > env[bi]: env[bi] = sh[i]; arg[bi] = i
    for bi in range(nb_):  # 빈 칸은 양옆 중 낮은 값(골을 메우지 않게)
        if env[bi] < 0:
            l = env[bi - 1] if bi > 0 else 0; r = env[bi + 1] if bi + 1 < nb_ else 0
            env[bi] = min(l, r) if min(l, r) > 0 else 0
    peaks = []
    for bi in range(nb_):
        if arg[bi] < 0: continue
        if env[bi] < max(env[max(0, bi - 2):bi + 3]): continue
        lmin = env[bi]; j = bi - 1
        while j >= 0 and env[j] <= env[bi]: lmin = min(lmin, env[j]); j -= 1
        rmin = env[bi]; j = bi + 1
        while j < nb_ and env[j] <= env[bi]: rmin = min(rmin, env[j]); j += 1
        prom = env[bi] - max(lmin if bi > 0 else 0, rmin if bi + 1 < nb_ else 0)
        peaks.append((prom, bi))
    th_u = u[th_tip]
    print('전체봉우리', side, round(float(th_u),3), sorted([(round(float(lo_u + bi * 0.0025), 3), round(float(p), 3), round(float(env[bi]), 3)) for p, bi in peaks]))
    peaks_all = [p for p in peaks if abs(lo_u + p[1] * 0.0025 - th_u) > 0.02]
    peaks = [p for p in peaks_all if env[p[1]] > 0.70 * env.max()]
    peaks.sort(reverse=True)
    sel = []
    for p_, bi in peaks:
        if all(abs(bi - bj) * 0.0025 > 0.02 for bj in sel): sel.append(bi)
        if len(sel) == 4: break
    if len(sel) < 4 and tip_mirror is not None:  # 왼손: 오른손 손끝 거울 위치에 가장 가까운 봉우리
        cand = sorted(bi for _, bi in peaks_all); sel = []
        for tm in tip_mirror:
            bi = min((b for b in cand if b not in sel), key=lambda b: np.linalg.norm(Q[arg[b]] + h0 - tm))
            sel.append(bi)
        print('거울 맞춤', side, [round(float(lo_u + b * 0.0025), 3) for b in sel])
    if len(sel) < 4:  # 손가락이 촘촘한 모델(대장): 후보 양 끝 사이를 고르게 나눈 자리에서 가장 가까운 봉우리
        cand = sorted(bi for _, bi in peaks)
        lo_b, hi_b = cand[0], cand[-1]
        sel = []
        for k in range(4):
            tgt = lo_b + (hi_b - lo_b) * k / 3.0
            bi = min((b for b in cand if b not in sel), key=lambda b: abs(b - tgt))
            sel.append(bi)
        print('고르게 나눔', side, [round(float(lo_u + b * 0.0025), 3) for b in sel])
    tips = [int(arg[bi]) for bi in sel]
    dbg[side + '_peaks'] = [(round(float(p), 3), round(float(lo_u + bi * 0.0025), 3), round(float(env[bi]), 3)) for p, bi in peaks[:6]]
    tips.sort(key=lambda t: abs(ang[t] - th_ang))  # 엄지에서 가까운 순: 검지·중지·약지·소지
    if side == 'Right': tip_mirror = [(Q[t] + h0) * np.array([-1.0, 1.0, 1.0]) for t in tips]
    fingers = []
    idx_c = Q[tips[0]]
    th_sel = np.where(keep & (np.linalg.norm(Q - Q[th_tip], axis=1) < 0.05) & (np.linalg.norm(Q - Q[th_tip], axis=1) < np.linalg.norm(Q - idx_c, axis=1)))[0]
    c, a = pca_axis(Q[th_sel], Q[th_tip] - Q[th_sel].mean(0))
    fingers.append({'c': c, 'a': a, 'tip': th_tip})
    for t in tips:
        g = np.where(keep & (np.linalg.norm(Q - Q[t], axis=1) < 0.045) & (np.abs(ang - ang[t]) < 4.5))[0]
        c, a = pca_axis(Q[g], hd)
        fingers.append({'c': c, 'a': a, 'tip': t})
    # 관절: 엄지는 축·반지름 증가로 뿌리를 찾고, 네 손가락은 손가락 관절(MCP)을 해부학 비율 높이에 둔다
    # (2026-12-08 측정: 이 모델 손목→중지 끝 0.212m, 위에서 본 렌더의 물갈퀴 약 0.145m → 관절 약 0.128m = 0.60배)
    shM = sh[fingers[2]['tip']]
    ratio = [None, 0.61, 0.60, 0.59, 0.56]
    chains = []; info = []
    # 엄지: 기저 관절(CMC)을 손목 엄지 쪽(손목에서 3.5cm, 엄지 쪽 1.8cm, 두께 가운데)에, 손끝까지 44/30/26%
    tp = Q[fingers[0]['tip']]
    side_dir = unit(tp - hd * (tp @ hd) - zb * (tp @ zb))
    cmc0 = hd * 0.035 + side_dir * 0.018
    slc = keep & (np.linalg.norm(Q - cmc0 - np.outer(Q @ zb - cmc0 @ zb, zb), axis=1) < 0.012)
    cz = ((Q[slc] @ zb).max() + (Q[slc] @ zb).min()) * 0.5 if slc.any() else 0.0
    cmc = cmc0 - zb * (cmc0 @ zb) + zb * cz
    tipc = tp - unit(tp - cmc) * 0.004
    chains.append([cmc, cmc + (tipc - cmc) * 0.44, cmc + (tipc - cmc) * 0.74, tipc])
    info.append(None)
    for k in range(1, 5):
        tp = Q[fingers[k]['tip']]
        shm = ratio[k] * shM
        latm = (tp - hd * (tp @ hd)) * 0.92
        # 관절 높이에서 그 옆 위치의 손 두께 가운데
        sl = keep & (np.abs(sh - shm) < 0.008) & (np.linalg.norm((Q - np.outer(sh, hd)) - latm - np.outer(Q @ zb - latm @ zb, zb), axis=1) < 0.009)
        bz = (Q[sl] @ zb).max() * 0.5 + (Q[sl] @ zb).min() * 0.5 if sl.any() else tp @ zb
        mcp = hd * shm + latm - zb * (latm @ zb) + zb * bz
        tipc = tp - unit(tp - mcp) * 0.004
        T = np.linalg.norm(tipc - mcp); a_ = unit(tipc - mcp)
        chains.append([mcp, mcp + a_ * (0.46 * T), mcp + a_ * (0.75 * T), tipc])
    # 네 손가락 정점: 가장 가까운 손가락 선분, 관절에서 0.25T 넘게 나간 것
    segs = []
    for k in range(5):
        J = chains[k]; segs.append((J[0] if k else J[1], J[3]))
    def segdist(X, p0, p1):
        d = p1 - p0; t = np.clip((X - p0) @ d / (d @ d), 0, 1); return np.linalg.norm(X - p0 - np.outer(t, d), axis=1), (X - p0) @ unit(d)
    SD = np.stack([segdist(Q, *segs[k])[0] for k in range(5)], 1)
    nearest = np.argmin(SD, 1)
    for k in range(0, 5):
        J = chains[k]; p0 = J[1] if k == 0 else J[0]; T = np.linalg.norm(J[3] - p0)
        dist, sp = segdist(Q, p0, J[3])
        mid = keep & (nearest == k) & (sp > 0.55 * T) & (sp < 0.8 * T)
        R0 = float(np.median(dist[mid])) if mid.any() else 0.011
        verts = np.where(keep & (nearest == k) & (sp > (0.12 if k == 0 else 0.25) * T) & (dist < 2.0 * R0))[0]
        d = {'k': k, 'R0': R0, 'verts': verts, 'L': T}
        if k == 0: info[0] = d
        else: info.append(d)
    for k in range(5):
        J = chains[k]
        for s_ in range(3):
            plan['bones'][f'{side}Hand{NAMES[k]}{s_ + 1}'] = {'head': list(J[s_] + h0), 'tail': list(J[s_ + 1] + h0),
                                                          'parent': side + 'Hand' if s_ == 0 else f'{side}Hand{NAMES[k]}{s_}'}
    webs = {}
    # 가중치: 손 가중치 h를 손 ↔ 손가락 마디로 나눔
    lab = {}
    for n, vi in enumerate(idx):
        if not keep[n]: continue
        h = hand[vi]; best = None
        for k, fi in enumerate(info):
            J = chains[k]; a = unit(J[3] - J[0])
            q = Q[n] - J[0]; s = q @ a; r = np.linalg.norm(q - a * s)
            seg = [(J[m + 1] - J[0]) @ a for m in range(3)]
            inside = n in set(fi['verts'].tolist()) if False else False
            inside = bool(np.any(fi['verts'] == n))
            if inside: w = 1.0
            elif k == 0: w = 0.6 * smooth(0.25 * seg[0], 0.8 * seg[0], s) * (1 - smooth(1.2 * fi['R0'], 2.0 * fi['R0'], r)) if s < seg[0] * 1.1 else 0.0
            else: w = smooth(-0.15 * seg[2], 0.25 * seg[2], s) * (1 - smooth(1.1 * fi['R0'], 1.8 * fi['R0'], r))
            if w <= 0: continue
            key = (inside, w)
            if best is None or key > best[0]: best = (key, k, s, seg, inside, w)
        if best is None: continue
        _, k, s, seg, inside, w = best
        bw1 = 0.18 * (seg[1] - seg[0]); bw2 = 0.18 * (seg[2] - seg[1])
        t1 = smooth(seg[0] - bw1, seg[0] + bw1, s); t2 = smooth(seg[1] - bw2, seg[1] + bw2, s)
        part = [1 - t1, t1 * (1 - t2), t1 * t2]
        if k == 0 and not inside: part = [1, 0, 0]
        moved = h * w
        d = {side + 'Hand': h - moved}
        for m in range(3):
            if part[m] > 1e-4: d[f'{side}Hand{NAMES[k]}{m + 1}'] = moved * part[m]
        plan['weights'][str(int(vi))] = d
        lab[int(vi)] = k if inside else (k + 10 if w > 0.3 else None)
    # 가중치 다듬기: 같은 자리에 겹친 정점(이음매)을 한 덩어리로 보고, 이웃 평균과 반씩 섞기 3번 → 찢김·뾰족함 방지
    region = [int(vi) for n, vi in enumerate(idx) if keep[n]]
    rset = set(region)
    key = {}
    for v in region: key.setdefault(tuple(np.round(P[v], 4)), []).append(v)
    nb = {v: set() for v in region}
    for e0, e1 in M['E']:
        if e0 in rset and e1 in rset: nb[e0].add(e1); nb[e1].add(e0)
    for grp in key.values():
        for v in grp: nb[v].update(x for x in grp if x != v)
    def wd(v):
        d = plan['weights'].get(str(v))
        return dict(d) if d else {side + 'Hand': float(hand[v])}
    cur = {v: wd(v) for v in region}
    for it in range(3):
        nxt = {}
        for v in region:
            tot = sum(cur[v].values())
            acc = {g: 0.5 * w for g, w in cur[v].items()}
            ns = [u for u in nb[v]]
            for u in ns:
                tu = sum(cur[u].values()) or 1.0
                for g, w in cur[u].items(): acc[g] = acc.get(g, 0) + 0.5 * (w / tu) * tot / len(ns)
            if not ns: acc = dict(cur[v])
            nxt[v] = acc
        cur = nxt
    for grp in key.values():
        avg = {}
        for v in grp:
            for g, w in cur[v].items(): avg[g] = avg.get(g, 0) + w / len(grp)
        for v in grp: cur[v] = dict(avg)
    for v in region:
        if any(g != side + 'Hand' and w > 1e-4 for g, w in cur[v].items()): plan['weights'][str(v)] = {g: float(w) for g, w in cur[v].items()}
        elif str(v) in plan['weights']: plan['weights'][str(v)] = {side + 'Hand': float(hand[v])}
    dbg[side + '_webs'] = {f'{a}-{b}': round(float(v), 3) for (a, b), v in webs.items()}
    dbg[side] = {'info': [(NAMES[i['k']], round(float(i['L']), 4), round(float(i['R0']), 4), len(i['verts'])) for i in info]}
    # 그림(위·앞에서)
    if True:
        cols = [(255, 0, 0), (255, 160, 0), (0, 200, 0), (0, 90, 255), (180, 0, 255)]
        X = P[idx]; lo = X[keep].min(0); hi = X[keep].max(0); sc = 600 / max(hi - lo)
        im = Image.new('RGB', (1300, 650), 'black'); dr = ImageDraw.Draw(im)
        for pi, (a0, b0) in enumerate([(0, 1), (0, 2)]):
            for n in np.argsort(X[:, 3 - a0 - b0]):
                if not keep[n]: continue
                l = lab.get(int(idx[n]))
                c = (110, 110, 110) if l is None else (cols[l] if l < 10 else tuple(v // 2 for v in cols[l - 10]))
                x = int((X[n, a0] - lo[a0]) * sc) + pi * 650 + 20; y = 630 - int((X[n, b0] - lo[b0]) * sc)
                dr.ellipse((x - 2, y - 2, x + 2, y + 2), fill=c)
            for J in chains:
                for j in J:
                    jj = j + h0; x = int((jj[a0] - lo[a0]) * sc) + pi * 650 + 20; y = 630 - int((jj[b0] - lo[b0]) * sc)
                    dr.ellipse((x - 5, y - 5, x + 5, y + 5), outline=(255, 255, 255), width=2)
        im.save(IMG.replace('.png', '_' + side + '.png'))
json.dump(plan, open(OUT, 'w'))
print(json.dumps(dbg, ensure_ascii=False))
