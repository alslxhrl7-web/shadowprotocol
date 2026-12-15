# UV overlap check: texels covered by triangles of the head (Head weight > 0.5) AND by other triangles
import sys, os, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
S = 2048
def cover(P, tris):
    cnt = np.zeros((S, S), np.int32)
    for t in tris:
        a, b, c = P[t]
        x0 = max(int(np.floor(min(a[0], b[0], c[0]))), 0); x1 = min(int(np.ceil(max(a[0], b[0], c[0]))), S - 1)
        y0 = max(int(np.floor(min(a[1], b[1], c[1]))), 0); y1 = min(int(np.ceil(max(a[1], b[1], c[1]))), S - 1)
        if x1 < x0 or y1 < y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(d) < 1e-12: continue
        w0 = ((b[1] - c[1]) * (xs - c[0]) + (c[0] - b[0]) * (ys - c[1])) / d
        w1 = ((c[1] - a[1]) * (xs - c[0]) + (a[0] - c[0]) * (ys - c[1])) / d
        m = (w0 >= 0) & (w1 >= 0) & (1 - w0 - w1 >= 0)
        cnt[y0:y1 + 1, x0:x1 + 1] += m
    return cnt
for n in sys.argv[1:] or ["Lawyer"]:
    d = np.load(f"{HERE}/{n}_final_cl_mesh.npz"); gn = [str(g) for g in d["gnames"]]
    hw = d["W"][:, gn.index("Head")]; tri = d["tri"]
    P = d["uv"] * S; P[..., 1] = S - P[..., 1]
    th = hw[tri].mean(1) > 0.5
    ch = cover(P, np.nonzero(th)[0]); cb = cover(P, np.nonzero(~th)[0])
    print(n, "head texels", int((ch > 0).sum()), "body texels", int((cb > 0).sum()), "overlap head&body", int(((ch > 0) & (cb > 0)).sum()),
          "body self-overlap", int((cb > 1).sum()), "head self-overlap", int((ch > 1).sum()))
    np.save(f"{HERE}/{n}_ovl.npy", ((ch > 0) & (cb > 0)) | (cb > 1) | (ch > 1))

def stretch_ok(d, k=25.0):
    """triangles whose UV area / 3D area is far above the median (spanning UV islands) -> False"""
    co, tri, uv = d["co"], d["tri"], d["uv"]
    a3 = 0.5 * np.linalg.norm(np.cross(co[tri[:, 1]] - co[tri[:, 0]], co[tri[:, 2]] - co[tri[:, 0]]), axis=1)
    e1 = uv[:, 1] - uv[:, 0]; e2 = uv[:, 2] - uv[:, 0]; a2 = 0.5 * np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0])
    r = a2 / np.maximum(a3, 1e-12); med = np.median(r[a3 > 1e-9])
    return (r < k * med) | (a2 < 2e-7)
