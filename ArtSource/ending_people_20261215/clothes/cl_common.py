import numpy as np
def stretch_ok(d, k=25.0):
    """triangles whose UV area / 3D area is far above the median (they span several UV islands: merged face seams) -> False"""
    co, tri, uv = d["co"], d["tri"], d["uv"]
    a3 = 0.5 * np.linalg.norm(np.cross(co[tri[:, 1]] - co[tri[:, 0]], co[tri[:, 2]] - co[tri[:, 0]]), axis=1)
    e1 = uv[:, 1] - uv[:, 0]; e2 = uv[:, 2] - uv[:, 0]; a2 = 0.5 * np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0])
    r = a2 / np.maximum(a3, 1e-12); med = np.median(r[a3 > 1e-9])
    return (r < k * med) | (a2 < 2e-7)
