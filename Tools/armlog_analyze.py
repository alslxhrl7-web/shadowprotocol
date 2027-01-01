# -*- coding: utf-8 -*-
"""ArmJitterProbe 기록 풀이 (2026-12-28).

사용:
  python -X utf8 Tools/armlog_analyze.py <기록 폴더> [--char 0] [--bones LeftLowerArm,RightHand] [--export 폴더]

떨림 지표(뼈마다, 단계마다):
  w_t = log(q_t * q_{t-1}^-1) / dt  (부모 기준 각속도, 도/초 벡터)
  jit_t = |w_t - w_{t-1}| * RefDt(0.02초)  (도/기준 프레임, MotionAuditRecorder와 같은 환산)
  alt_t = (w_t - w_{t-1}) · (w_{t-1} - w_{t-2}) < 0 이고 두 쪽 모두 0.5° 넘음  → 방향이 번갈아 바뀌는 떨림
  떨림 프레임 = jit > 2° 이고 alt
구간(mark)과 상황(서기 · 걷기 · 달리기 · 웅크림 · 전투)마다 마지막 단계의 p95 jit · 떨림 프레임 비율을 내고,
마지막 단계에서 떨림이 큰 뼈는 「처음 커지는 단계」(앞 단계보다 p95가 1.5배 + 1° 넘게 큰 첫 단계)를 찾는다.
화면: 손 · 골반의 화면 위치(720p 기준 픽셀) 2차 차분.
--export: final_bones.csv(마지막 단계 · 애니메이터 직후 뼈 회전 · 루트 기준 위치)를 만든다(걷기 작업자용).
"""
import sys, os, struct, csv, argparse
import numpy as np

REFDT = 0.02


def load(d):
    meta = open(os.path.join(d, "meta.txt"), encoding="utf-8").read().splitlines()
    bones = [l.split("=", 1)[1].split(",") for l in meta if l.startswith("bones=")][0]
    stages = [l for l in meta if l.startswith("stage ")]
    chars = {int(l.split()[1]): l.split(None, 3)[2:] for l in meta if l.startswith("char ")}
    order = [l for l in meta if l.startswith("observed")]
    nb = len(bones)
    raw = open(os.path.join(d, "stages.bin"), "rb").read()
    recs = {}  # (char, stage) -> list of (frame, quats, pos)
    o = 0; n = len(raw)
    qsz = nb * 16; psz = nb * 12
    while o + 8 <= n:
        f, s, c = struct.unpack_from("<ihh", raw, o); o += 8
        if o + qsz > n: break
        q = np.frombuffer(raw, dtype="<f4", count=nb * 4, offset=o).reshape(nb, 4); o += qsz
        p = None
        if s in (1, 17):
            if o + psz > n: break
            p = np.frombuffer(raw, dtype="<f4", count=nb * 3, offset=o).reshape(nb, 3); o += psz
        recs.setdefault((c, s), []).append((f, q, p))
    rows = list(csv.DictReader(open(os.path.join(d, "frames.csv"), encoding="utf-8")))
    return bones, stages, chars, order, recs, rows


def qmul(a, b):
    x1, y1, z1, w1 = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    x2, y2, z2, w2 = b[..., 0], b[..., 1], b[..., 2], b[..., 3]
    return np.stack([w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2,
                     w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2], -1)


def qlog_deg(q):
    q = np.where(q[..., 3:4] < 0, -q, q)
    v = q[..., :3]; s = np.linalg.norm(v, axis=-1, keepdims=True)
    ang = 2 * np.arctan2(s, np.clip(q[..., 3:4], -1, 1))
    axis = np.where(s > 1e-9, v / np.maximum(s, 1e-12), 0)
    return np.degrees(ang) * axis


def series(recs, c, s, frames_idx):
    """frames_idx 순서(프레임 번호 배열)에 맞춘 quats(N, nb, 4). 없으면 NaN"""
    L = recs.get((c, s), [])
    m = {f: q for f, q, _ in L}
    nb = L[0][1].shape[0] if L else 0
    out = np.full((len(frames_idx), nb, 4), np.nan, np.float32)
    for i, f in enumerate(frames_idx):
        q = m.get(f)
        if q is not None: out[i] = q
    return out


def jitter(Q, dt):
    """Q (N, nb, 4), dt (N,) → jit (N, nb), alt (N, nb) bool"""
    N = Q.shape[0]
    inv = Q.copy(); inv[..., :3] *= -1
    rel = qmul(Q[1:], inv[:-1])  # q_t q_{t-1}^-1
    w = qlog_deg(rel) / np.maximum(dt[1:, None, None], 1e-4)  # (N-1, nb, 3)
    dw = w[1:] - w[:-1]  # (N-2)
    jit = np.full((N, Q.shape[1]), np.nan); alt = np.zeros((N, Q.shape[1]), bool)
    j = np.linalg.norm(dw, axis=-1) * REFDT
    jit[2:] = j
    dot = np.sum(dw[1:] * dw[:-1], -1)
    big = (j[1:] > 0.5) & (j[:-1] > 0.5)
    alt[3:] = (dot < 0) & big
    # 프레임 번호가 이어지지 않으면(빠진 프레임) 버린다
    return jit, alt


def label(r):
    if r["kind"] != "player":
        return "경비_" + r["state"] + ("_걷기" if float(r["speed"] or 0) > 0.3 else "_서기")
    sp = float(r["speed"] or 0)
    if r["combat"] == "1":
        return "전투" + ("_공격" if r["attack"] == "1" else "_구르기" if r["dodge"] == "1" else "_막기" if r["block"] == "1" else "")
    if r["crouch"] == "1": return "웅크림_" + ("걷기" if sp > 0.3 else "서기")
    if sp > 3.0 or r["run"] == "1": return "달리기"
    if sp > 0.3: return "걷기"
    return "서기"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("dir"); ap.add_argument("--char", type=int, default=None)
    ap.add_argument("--bones", default="LeftShoulder,RightShoulder,LeftUpperArm,RightUpperArm,LeftLowerArm,RightLowerArm,LeftHand,RightHand,Chest,UpperChest")
    ap.add_argument("--by", default="mark", choices=["mark", "label"])
    ap.add_argument("--export", default=None)
    ap.add_argument("--top", type=int, default=12)
    a = ap.parse_args()
    bones, stages, chars, order, recs, rows = load(a.dir)
    print(f"기록 {a.dir}: 프레임 줄 {len(rows)}, 인물 {chars}")
    for l in order: print(l)
    want = [bones.index(b) for b in a.bones.split(",") if b in bones]
    nst = len(stages)
    cids = sorted({c for c, _ in recs}) if a.char is None else [a.char]
    for c in cids:
        R = [r for r in rows if int(r["char"]) == c]
        if len(R) < 30: continue
        fr = np.array([int(r["frame"]) for r in R]); dt = np.array([float(r["dt"]) for r in R])
        cont = np.ones(len(fr), bool); cont[1:] = np.diff(fr) == 1
        ok = cont.copy(); ok[1:] &= cont[:-1]; ok[2:] &= cont[:-2]; ok[3:] &= cont[:-3]
        ok &= dt > 0
        groups = np.array([(r["mark"] or "-") if a.by == "mark" else label(r) for r in R])
        J = {}; A = {}
        for s in range(nst):
            Q = series(recs, c, s, fr)
            if np.isnan(Q).all(): continue
            jit, alt = jitter(Q.astype(np.float64), dt)
            jit[~ok] = np.nan
            J[s], A[s] = jit, alt & ok[:, None]
        F = nst - 1
        print(f"\n===== 인물 {c} {chars.get(c)} 프레임 {len(R)} =====")
        # 화면 지표
        sx = {k: np.array([float(r[k]) if r[k] else np.nan for r in R]) for k in ("scrHipsX", "scrHipsY", "scrLHandX", "scrLHandY", "scrRHandX", "scrRHandY")}
        def scr2(kx, ky):
            x, y = sx[kx], sx[ky]; v = np.full(len(x), np.nan)
            d2x = x[2:] - 2 * x[1:-1] + x[:-2]; d2y = y[2:] - 2 * y[1:-1] + y[:-2]
            v[2:] = np.hypot(d2x, d2y); v[~ok] = np.nan; return v
        sH, sL, sRh = scr2("scrHipsX", "scrHipsY"), scr2("scrLHandX", "scrLHandY"), scr2("scrRHandX", "scrRHandY")
        for g in dict.fromkeys(groups):
            m = groups == g
            if m.sum() < 20: continue
            print(f"\n-- {g}: {m.sum()}프레임, dt 평균 {np.nanmean(dt[m])*1000:.1f}ms, 화면 2차차분 p95 골반 {np.nanpercentile(sH[m],95):.1f}px 왼손 {np.nanpercentile(sL[m],95):.1f}px 오른손 {np.nanpercentile(sRh[m],95):.1f}px")
            for bi in want:
                if F not in J: continue
                jf = J[F][m, bi]
                if np.all(np.isnan(jf)): continue
                p95f = np.nanpercentile(jf, 95); altf = np.nanmean(A[F][m, bi] & (J[F][m, bi] > 2))
                line = f"   {bones[bi]:14s} 마지막 p95 {p95f:5.2f}° 떨림비율 {altf*100:5.1f}% | 단계별 p95:"
                prev = None; first = None
                vals = []
                for s in range(nst):
                    if s not in J: vals.append("  -  "); continue
                    v = np.nanpercentile(J[s][m, bi], 95); vals.append(f"{v:5.2f}")
                    if s >= 2 and prev is not None and first is None and v > prev * 1.5 + 1.0: first = s
                    if s >= 1: prev = v
                print(line + " ".join(vals) + (f"  ← 처음 커짐: 단계 {first}" if first is not None else ""))
        # 마지막 단계에서 떨림 프레임이 많은 곳 상위
        if F in J:
            score = np.where(A[F] & (J[F] > 2), J[F], 0)
            idx = np.dstack(np.unravel_index(np.argsort(-score.ravel())[:a.top], score.shape))[0]
            print("\n 떨림 프레임 상위(프레임, 뼈, 마지막 jit°, 단계별 jit°):")
            for i, bi in idx:
                if score[i, bi] <= 0: break
                st = " ".join(f"{J[s][i, bi]:.1f}" if s in J and not np.isnan(J[s][i, bi]) else "-" for s in range(nst))
                print(f"   f{fr[i]} {groups[i]} {label(R[i])} {bones[bi]} {score[i, bi]:.1f}° | {st} | clip {R[i]['clip1']}/{R[i]['clip2']}")
    if a.export:
        os.makedirs(a.export, exist_ok=True)
        with open(os.path.join(a.export, "final_bones.csv"), "w", newline="", encoding="utf-8") as fo:
            w = csv.writer(fo); w.writerow(["frame", "char", "stage", "bone", "qx", "qy", "qz", "qw", "px", "py", "pz"])
            for (c, s), L in sorted(recs.items()):
                if s not in (1, 17): continue
                for f, q, p in L:
                    for bi, b in enumerate(bones):
                        w.writerow([f, c, s, b] + [f"{v:.5f}" for v in q[bi]] + [f"{v:.4f}" for v in p[bi]])
        print("내보냄:", os.path.join(a.export, "final_bones.csv"))


if __name__ == "__main__":
    main()
