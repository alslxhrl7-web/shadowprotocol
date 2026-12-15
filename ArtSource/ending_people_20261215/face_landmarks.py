# 2026-12-15 face pass: concept image landmarks (px in the 1152x1536 concept image, read off a grid):
# right eye (image left), left eye, nose base, mouth centre. Mapped to mesh (x, z) with <n>_faceT2.npy.
import numpy as np
LM = {"FamilyA": ((542, 149), (596, 150), (571, 184), (571, 213)), "FamilyB": ((544, 130), (598, 130), (570, 165), (570, 186)),
      "Lawyer": ((546, 143), (594, 143), (570, 178), (570, 200)), "Paramedic": ((545, 130), (596, 130), (570, 166), (570, 190))}
def landmarks(n, wdir="."):
    T = np.load(f"{wdir}/{n}_faceT2.npy")
    to3 = lambda p: np.array([(p[0] - T[1]) / T[0], -(p[1] - T[2]) / T[0]])
    E1, E2, N, M = [to3(p) for p in LM[n]]
    return E1, E2, N, M, float(np.linalg.norm(E2 - E1))
def region_w(n, x, z, wdir="."):
    """face region weight 0..1 in mesh (x, z) (superellipse, asymmetric top/bottom)"""
    E1, E2, N, M, D = landmarks(n, wdir)
    cx = (E1[0] + E2[0]) / 2; ze = (E1[1] + E2[1]) / 2; zm = M[1]
    a = (1.30 if n == "Lawyer" else 1.08) * D
    top = ze + 0.70 * D; bot = zm - 0.52 * D
    zc = (top + bot) / 2; b = (top - bot) / 2
    r = (np.abs(x - cx) / a) ** 2.5 + (np.abs(z - zc) / b) ** 2.5
    return r
