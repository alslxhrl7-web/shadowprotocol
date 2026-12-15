# 2026-12-15 face pass, step B: remove high-frequency lumps / torn edges from clothes (Taubin low-pass, volume kept),
# round the shoulders, light smoothing of face + hair, hands / shoes untouched. Weights are not changed (rest-pose co only).
# in : <n>_final_mesh.npz   out: <n>_smooth_co.npy (+ report)
import sys, numpy as np
sys.path.insert(0, ".")
from face_common import HEIGHT

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def taubin(co, ed, mask, iters, lam=0.5, mu=-0.53):
    nv = len(co); deg = np.zeros(nv); np.add.at(deg, ed[:, 0], 1); np.add.at(deg, ed[:, 1], 1)
    c = co.astype(np.float64).copy()
    def step(c, f):
        acc = np.zeros_like(c); np.add.at(acc, ed[:, 0], c[ed[:, 1]]); np.add.at(acc, ed[:, 1], c[ed[:, 0]])
        return c + ((acc / np.maximum(deg, 1)[:, None]) - c) * (f * mask)[:, None]
    for i in range(iters):
        c = step(c, lam); c = step(c, mu)
    return c

names = sys.argv[1:] or ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
for n in names:
    d = np.load(f"{n}_final_mesh.npz")
    co = d["co"].astype(np.float64); ed = d["edges"]; W = d["W"]; gn = [str(x) for x in d["gnames"]]
    B = dict(zip([str(x) for x in d["bone_names"]], d["bone_heads"]))
    s = HEIGHT[n] / 1.75
    def w(pref): return sum(W[:, i] for i, g in enumerate(gn) if any(g.startswith(p) for p in pref)) if any(g.startswith(p) for g in gn for p in pref) else np.zeros(len(co))
    hand = w(["LeftHand", "RightHand"]); foot = w(["LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"])
    head = w(["Head"])
    # shoes: below ankle height + a bit
    ank = min(B["LeftFoot"][2], B["RightFoot"][2])
    shoe = 1 - smoothstep(ank + 0.02 * s, ank + 0.07 * s, co[:, 2])
    # hands: from the wrist outward (forearm cuff stays smoothable)
    keep = np.clip(np.maximum(np.maximum(smoothstep(0.35, 0.8, hand), shoe), 0), 0, 1)
    neckz = B["Neck"][2]; headz = B["Head"][2]
    inhead = smoothstep(neckz + 0.03 * s, headz + 0.0 * s, co[:, 2])
    # clothes mask (body below the head)
    cloth = (1 - keep) * (1 - inhead)
    # rounder shoulders: extra smoothing near the shoulder joints
    dsh = np.minimum(np.linalg.norm(co - B["LeftArm"], axis=1), np.linalg.norm(co - B["RightArm"], axis=1))
    sh = 1 - smoothstep(0.07 * s, 0.16 * s, dsh)
    # head: face front (normal not available here -> by y < head centre) light, hair medium
    hc = B["Head"]
    front = smoothstep(hc[1] - 0.02 * s, hc[1] - 0.07 * s, co[:, 1])  # character faces -Y
    face_lo = smoothstep(neckz + 0.03 * s, neckz + 0.06 * s, co[:, 2])
    c1 = taubin(co, ed, np.clip(cloth, 0, 1) * 0.9, 32)                       # clothes high-frequency
    c1 = taubin(c1, ed, np.clip(sh * (1 - inhead), 0, 1) * 0.9, 14)           # shoulders extra
    c1 = taubin(c1, ed, inhead * (1 - front) * 0.8, 10)                        # hair / back of head
    c1 = taubin(c1, ed, inhead * front * face_lo * 0.6, 4)                     # face: only lumps
    disp = np.linalg.norm(c1 - co, axis=1)
    print(f"[smooth] {n} moved mean {disp.mean()*1000:.2f} mm, p99 {np.percentile(disp, 99)*1000:.1f} mm, max {disp.max()*1000:.1f} mm; "
          f"hands/shoes kept {int((keep > 0.5).sum())}, height {co[:,2].min():.3f}..{co[:,2].max():.3f} -> {c1[:,2].min():.3f}..{c1[:,2].max():.3f}")
    np.save(f"{n}_smooth_co.npy", c1.astype(np.float32))
