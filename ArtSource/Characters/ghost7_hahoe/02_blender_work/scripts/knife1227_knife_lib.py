# Shared: emulate StabProps.MeasureKnife (bbox-based tip/butt/grip/flat) in mesh-local coords
import numpy as np
def code_measure(P):
    lo, hi = P.min(0), P.max(0); c = (lo + hi) / 2; e = (hi - lo) / 2
    ia = int(np.argmax(e)) if not (e[0] >= e[1] and e[0] >= e[2]) else 0
    if e[0] >= e[1] and e[0] >= e[2]: ia = 0
    elif e[1] >= e[2]: ia = 1
    else: ia = 2
    ib = -1
    for k in range(3):
        if k != ia and (ib < 0 or e[k] > e[ib]): ib = k
    va = np.zeros(3); vb = np.zeros(3); va[ia] = e[ia]
    if e[ib] > e[ia] * 0.25: vb[ib] = e[ib]
    best = 1e9; out = None
    for k in range(4):
        half = va * (1 if (k & 1) == 0 else -1) + vb * (1 if (k & 2) == 0 else -1)
        tip, butt = c + half, c - half
        L = np.linalg.norm(tip - butt)
        grip = butt + (tip - butt) / L * min(0.07, L * 0.25)
        d = float(grip @ grip)
        if d < best: best = d; out = (tip, butt, grip)
    tip, butt, grip = out
    ax = (tip - butt) / np.linalg.norm(tip - butt)
    thin = int(np.argmin(e)) if True else 0
    if e[0] <= e[1] and e[0] <= e[2]: thin = 0
    elif e[1] <= e[2]: thin = 1
    else: thin = 2
    n = np.zeros(3); n[thin] = 1; n = n - ax * (n @ ax)
    flat = n / np.linalg.norm(n) if n @ n >= 0.25 else None
    return dict(tip=tip, butt=butt, grip=grip, ax=ax, L=float(np.linalg.norm(tip - butt)), ext=e, flat=flat)
