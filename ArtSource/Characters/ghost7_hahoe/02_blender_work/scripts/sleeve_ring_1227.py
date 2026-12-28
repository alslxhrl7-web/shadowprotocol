# 2026-12-27 소매 끝 고리: 소매 끝 줄(팔 정점과 이어진 소매 정점)을 위상으로 집어 한 평면 · 고른 반지름의 고리로 맞춘다.
#   끝 줄 H: 소매(slv) 정점 가운데 팔(본체의 옷 아닌 정점) 이웃이 있는 것. 팔 쪽 줄 A: 그 이웃.
#   H → t = T, 반지름 = 둘레 방향 낮은 차수 곡선(팔 줄보다 LIP 이상 바깥). A → t = T(반지름은 제 것) ⇒ H–A 사이 면이 팔 축에 수직인 끝면(두께)이 된다.
#   끝 줄의 이동량을 소매 안쪽 DEPTH줄까지 고르게 퍼뜨려(조화 보간) 끝만 꺾이지 않게 한다. numpy만 쓴다(Blender 밖에서도 시험 가능).
import numpy as np, math
def fourier(th, val, K):
    f = lambda q: np.stack([np.ones_like(q)] + [g(k * q) for k in range(1, K + 1) for g in (np.cos, np.sin)], 1)
    c = np.linalg.lstsq(f(th), val, rcond=None)[0]; return lambda q: f(q) @ c
def ring(X, edges, slv, armv, el, d, L, ref, bi, T, LIP=0.006, DEPTH=7, K=2, log=print, name=""):
    X = X.copy(); n = len(X); E = np.asarray(edges)
    def cyl(Xa):
        r = Xa - el; t = (r @ d) / L; perp = r - np.outer(r @ d, d); rad = np.linalg.norm(perp, axis=1)
        return t, np.arctan2(perp @ bi, perp @ ref), rad, perp / np.maximum(rad, 1e-6)[:, None]
    t, th, rad, u = cyl(X)
    a, b = E[:, 0], E[:, 1]
    near = (t > T - 0.35) & (t < T + 0.5) & (rad < 0.17)
    H = np.zeros(n, bool); A = np.zeros(n, bool)
    for p, q in ((a, b), (b, a)):
        m = slv[p] & armv[q] & ~slv[q] & near[p] & near[q]
        H[p[m]] = True; A[q[m]] = True
    if H.sum() < 12: log(name, "끝 줄을 못 찾음", int(H.sum())); return X
    hi = np.nonzero(H)[0]
    tr0 = (t[hi].max() - t[hi].min()) * L * 100; rr0 = (rad[hi].max() - rad[hi].min()) * 100
    # 고리 반지름: 끝 줄 반지름의 낮은 차수 곡선, 팔 줄(각도별)보다 LIP 이상 바깥
    Ra = fourier(th[A], rad[A], 3); Rh = fourier(th[hi], rad[hi], K)
    Rt = lambda q: np.maximum(Rh(q), Ra(q) + LIP)
    dT = np.zeros(n); dR = np.zeros(n)
    dT[hi] = T - t[hi]; dR[hi] = Rt(th[hi]) - rad[hi]
    # 소매 안쪽으로 퍼뜨리기: 끝 줄에서 DEPTH줄 넘으면 0
    nbr = [[] for _ in range(n)]
    for p, q in E:
        if slv[p] and slv[q]: nbr[p].append(q); nbr[q].append(p)
    dist = np.full(n, 99); dist[hi] = 0; fr = list(hi)
    for k in range(1, DEPTH + 1):
        nx = []
        for p in fr:
            for q in nbr[p]:
                if dist[q] == 99: dist[q] = k; nx.append(q)
        fr = nx
    free = np.nonzero((dist > 0) & (dist < DEPTH))[0]
    for it in range(200):
        for arr in (dT, dR):
            arr[free] = [np.mean(arr[nbr[p]]) for p in free]
    mv = slv & (dist < DEPTH)
    X[mv] += np.outer(dT[mv] * L, d) + u[mv] * dR[mv][:, None]
    # 팔 쪽 줄: 같은 평면에(끝면). 반지름은 고리보다 LIP 안쪽을 넘지 않게
    ai = np.nonzero(A)[0]; t, th, rad, u = cyl(X)
    ra = np.minimum(rad[ai], Rt(th[ai]) - LIP)
    X[ai] += np.outer((T - t[ai]) * L, d) + u[ai] * (ra - rad[ai])[:, None]
    t, th, rad, u = cyl(X)
    log(name, "RING 끝 줄 %d점 · 팔 줄 %d점 | 끝선 들쭉날쭉 %.1f → %.2f cm | 끝 줄 반지름 폭 %.1f → %.1f cm (%.1f~%.1f) | 두께(끝 줄-팔 줄) 중앙 %.1f cm | 옮긴 소매 정점 %d" % (
        len(hi), len(ai), tr0, (t[hi].max() - t[hi].min()) * L * 100, rr0, (rad[hi].max() - rad[hi].min()) * 100, rad[hi].min() * 100, rad[hi].max() * 100,
        (np.median(rad[hi]) - np.median(rad[ai])) * 100, int(mv.sum())))
    return X
