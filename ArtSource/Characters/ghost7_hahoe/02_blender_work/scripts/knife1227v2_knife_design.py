# GHOST-7 dagger design (2026-12-27): shared by Blender build and texture bake.
# Design frame (meters, game scale): s = along the axis (0 = guard front face, + toward tip),
# w = blade plane transverse (+ = cutting edge side), n = blade face normal.
import numpy as np
TAU = 2 * np.pi
# ---- blade
LB = 0.248
S_BLADE0 = -0.004
W_SP, W_ED, W_TIP = -0.0120, 0.0160, -0.0085
WMID = 0.002
T0, T1 = 0.0056, 0.0032
TIP_E, TIP_S = 0.085, 0.050
RIDGE = 0.50
MICRO = 0.0013
def blade_profile(s):
    s = np.asarray(s, float)
    ue = np.clip((s - (LB - TIP_E)) / TIP_E, 0, 1)
    us = np.clip((s - (LB - TIP_S)) / TIP_S, 0, 1)
    w_ed = W_ED - (W_ED - W_TIP) * ue ** 2.3
    w_sp = W_SP + (W_TIP - W_SP) * us ** 2.0
    T = T0 + (T1 - T0) * np.clip(s / (LB - TIP_E), 0, 1)
    T = T * (1 - 0.95 * ue ** 1.6)
    w_rg = w_sp + RIDGE * (w_ed - w_sp)
    c = np.minimum(0.0009, 0.3 * T)                    # spine chamfer
    m = np.minimum(MICRO, 0.25 * (w_ed - w_rg))        # micro bevel width
    tm = np.minimum(0.0007, 0.5 * T)                   # thickness where micro bevel starts
    return dict(w_sp=w_sp, w_rg=w_rg, w_ed=w_ed, T=T, c=c, m=m, tm=tm)
# ---- collar (habaki)
COL_S0, COL_S1, COL_D = -0.001, 0.0105, 0.0009   # v2: shorter blade collar (hoin)
# ---- guard
G_S0, G_S1 = -0.0055, 0.0
G_A, G_B, G_CW = 0.0220, 0.0165, 0.0010
def guard_r(th):
    k = 1 + 0.03 * np.cos(4 * th)
    return G_A * np.cos(th) * k + G_CW, G_B * np.sin(th) * k
GUARD_PROFILE = [(0.93, -0.0055), (0.975, -0.0050), (1.0, -0.0038), (1.0, -0.0017), (0.975, -0.0005), (0.93, 0.0)]
# ---- ferrule
F_A, F_B = 0.0122, 0.0096
FERRULE_PROFILE = [(-0.0055, 1.0), (-0.0075, 1.0), (-0.0080, 1.04), (-0.0090, 1.04), (-0.0095, 1.0), (-0.0145, 1.0)]
# ---- handle wrap
H_S0, H_S1 = -0.0145, -0.1150
H_A, H_B = 0.0113, 0.0086   # v2: no cord wrap -> lacquered ray skin over wood (Joseon hwando), slightly fuller
CORD_P, CORD_HW, CORD_H = 0.020, 0.0026, 0.0011
def handle_scale(s):
    x = np.clip((H_S0 - np.asarray(s, float)) / (H_S0 - H_S1), 0, 1)
    return 1 - 0.035 * np.sin(np.pi * x) + 0.03 * x
def cord(s, th):
    """Crossing cord wrap. Returns dict with total height (m) and band info."""
    s = np.asarray(s, float); th = np.asarray(th, float)
    A = s / CORD_P + th / TAU; B = s / CORD_P - th / TAU
    fa = (A + 0.25) % 1.0; fb = (B - 0.25) % 1.0
    da = np.abs(fa - 0.5) * CORD_P; db = np.abs(fb - 0.5) * CORD_P
    xa = np.clip(da / CORD_HW, 0, 1); xb = np.clip(db / CORD_HW, 0, 1)
    ha = np.sqrt(np.clip(1 - xa ** 4, 0, 1)); hb = np.sqrt(np.clip(1 - xb ** 4, 0, 1))
    front = np.sin(th) > 0
    k = np.where(front, np.round(s / CORD_P), np.round(s / CORD_P - 0.5))
    topA = (k % 2) == 0
    ha2 = np.where(topA, ha * (1 + 0.30 * hb), ha * (1 - 0.35 * hb))
    hb2 = np.where(topA, hb * (1 - 0.35 * ha), hb * (1 + 0.30 * ha))
    h = np.maximum(ha2, hb2)
    isA = ha2 >= hb2
    return dict(h=h * CORD_H, ha=ha, hb=hb, isA=isA, A=A, B=B, xa=xa, xb=xb, sa=(fa - 0.5), sb=(fb - 0.5))
# ---- pommel
P_A, P_B = 0.0123, 0.0097
POMMEL_PROFILE = [(-0.1150, 0.96), (-0.1158, 1.0), (-0.1185, 1.0), (-0.1190, 0.97), (-0.1196, 0.97), (-0.1201, 1.01),
                  (-0.1240, 1.0), (-0.1268, 0.93), (-0.1283, 0.75), (-0.1290, 0.45), (-0.1292, 0.0)]
def pommel_arc():
    r = [0.0]
    for (s0, k0), (s1, k1) in zip(POMMEL_PROFILE[:-1], POMMEL_PROFILE[1:]):
        r.append(r[-1] + float(np.hypot(s1 - s0, (k1 - k0) * (P_A + P_B) / 2)))
    r = np.array(r); return r[-1] - r        # 0 at dome tip, max at the handle side
# ---- UV layout (0..1), isotropic scales (uv per meter)
KU_BLADE = 0.96 / (LB - S_BLADE0)
U0_BLADE = 0.02
VC_SIDE_P, VC_SIDE_N, VC_SPINE = 0.915, 0.795, 0.720
K_COL = 4.0; COL_U0, COL_V0 = 0.64, 0.36
K_GF = 3.5; GF_FRONT, GF_BACK = (0.72, 0.58), (0.90, 0.58)
GR_U0, GR_U1, GR_V0, GR_K = 0.64, 0.98, 0.44, 4.0
FE_U0, FE_U1, FE_V0, FE_K = 0.64, 0.94, 0.31, 4.0
K_H = 6.0; H_U0, H_V0, H_VSPAN = 0.02, 0.30, 0.384
K_P = 3.2; P_C = (0.12, 0.14)
# ---- v2: metal pin near the guard (mokjeong) and tassel-hole tube (yusohyeol) near the pommel, on both faces
PIN_S, PIN_R = -0.0300, 0.0023
PIN_PROFILE = [(1.0, -0.0006), (1.0, 0.00025), (0.82, 0.00070), (0.48, 0.00098)]; PIN_TOP = 0.00108
EYE_S, EYE_RO, EYE_RI = -0.0985, 0.0036, 0.0018
EYE_PROFILE = [(EYE_RO, -0.0007), (EYE_RO, 0.00055), (EYE_RO - 0.0006, 0.00090), (EYE_RI + 0.0005, 0.00090), (EYE_RI, 0.00055), (EYE_RI, 0.00022)]; EYE_BOTTOM = 0.00022
K_PIN = 8.0; PIN_C = (0.36, 0.14); EYE_C = (0.48, 0.14)
