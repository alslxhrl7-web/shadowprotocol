# GHOST-7 dagger v2 (2026-12-27): part builder shared by the hand prop and the sheathed hilt. Design frame (s, w, n), metres.
import numpy as np
TAU = 2 * np.pi
def build(D, blade=True, NT=72, NF=56, NH=56, NS=28, NP=20):
    V = []; UV = []; F = []; M = []; SM = []
    def grid(pts, uvs, mat, hint, smooth=True):
        pts = np.asarray(pts, float); uvs = np.asarray(uvs, float); R, C = pts.shape[:2]
        base = len(V)
        V.extend(pts.reshape(-1, 3).tolist()); UV.extend(uvs.reshape(-1, 2).tolist())
        quads = [(base + r * C + c, base + r * C + c + 1, base + (r + 1) * C + c + 1, base + (r + 1) * C + c) for r in range(R - 1) for c in range(C - 1)]
        acc = 0.0
        for q in quads[:: max(1, len(quads) // 40)]:
            p = pts.reshape(-1, 3)[[i - base for i in q]]
            nrm = np.cross(p[2] - p[0], p[3] - p[1]); cen = p.mean(0)
            h = hint(cen) if callable(hint) else np.asarray(hint, float)
            acc += float(nrm @ h)
        if acc < 0: quads = [q[::-1] for q in quads]
        F.extend(quads); M.extend([mat] * len(quads)); SM.extend([smooth] * len(quads))
    def fan(center, ring, uvc, uvr, mat, hint, smooth=False):
        ring = np.asarray(ring, float); n = len(ring); base = len(V)
        V.append(list(center)); UV.append(list(uvc)); V.extend(ring.tolist()); UV.extend(np.asarray(uvr).tolist())
        tris = [(base, base + 1 + i, base + 1 + (i + 1) % n) for i in range(n)]
        p = np.array([center, ring[0], ring[1]]); nrm = np.cross(p[1] - p[0], p[2] - p[0])
        if nrm @ np.asarray(hint, float) < 0: tris = [t_[::-1] for t_ in tris]
        F.extend(tris); M.extend([mat] * n); SM.extend([smooth] * n)
    radial = lambda cw=0.0: (lambda cen: np.array([0.0, cen[1] - cw, cen[2]]))
    n_blade_faces = n_slot0 = 0
    if blade:
        u = np.linspace(0, 1, 41)[1:]
        S = np.concatenate([np.linspace(D.S_BLADE0, D.LB - D.TIP_E, 22), D.LB - D.TIP_E + (D.TIP_E - 0.0002) * (1 - (1 - u) ** 1.5)])
        pr = D.blade_profile(S)
        w_sp, w_rg, w_ed, T, c, m, tm = (pr[x] for x in ("w_sp", "w_rg", "w_ed", "T", "c", "m", "tm"))
        ub = D.U0_BLADE + (S - D.S_BLADE0) * D.KU_BLADE
        def strip(cols_w, cols_n, vfun, hint, smooth=True):
            pts = np.stack([np.stack([S, cw, cn], -1) for cw, cn in zip(cols_w, cols_n)], 1)
            uvs = np.stack([np.stack([ub, vfun(cw, cn, j)], -1) for j, (cw, cn) in enumerate(zip(cols_w, cols_n))], 1)
            grid(pts, uvs, 0, hint, smooth)
        vsp = lambda q: D.VC_SPINE + q * D.KU_BLADE
        strip([w_sp, w_sp], [-(T / 2 - c), (T / 2 - c)], lambda cw, cn, j: vsp(cn), (0, -1, 0), False)
        for sg in (1, -1):
            vc = D.VC_SIDE_P if sg > 0 else D.VC_SIDE_N
            vside = lambda cw, cn, j, vc=vc: vc + (cw - D.WMID) * D.KU_BLADE
            strip([w_sp, w_sp + c], [sg * (T / 2 - c), sg * T / 2], lambda cw, cn, j, sg=sg: vsp(sg * ((T / 2 - c) + (0 if j == 0 else c * 1.4142))), (0, -0.7, sg * 0.7), False)
            strip([w_sp + c, w_rg], [sg * T / 2, sg * T / 2], vside, (0, 0, sg), False)
            fs = np.linspace(0, 1, 6); bw = []; bn = []
            for f in fs:
                bw.append(w_rg + (w_ed - m - w_rg) * f)
                bn.append(sg * (T / 2 + (tm / 2 - T / 2) * f + 0.00012 * np.sin(np.pi * f) * np.clip(T / 0.003, 0, 1)))
            strip(bw, bn, vside, (0, 0.15, sg), True)
            strip([w_ed - m, w_ed], [sg * tm / 2, 0 * T], vside, (0, 0.5, sg), False)
        n_blade_faces = len(F)
        # collar (hoin), material 0
        cs = np.array([D.COL_S0, 0.0005, D.COL_S1 - 0.0015, D.COL_S1 - 0.0004, D.COL_S1])
        cd = np.array([D.COL_D * 0.6, D.COL_D, D.COL_D, D.COL_D, 0.00008])
        def collar_ring(s, d):
            q = D.blade_profile(s); T_, c_, m_, tm_ = q["T"], q["c"], q["m"], q["tm"]
            return [(q["w_ed"] + d * 1.6, 0.0), (q["w_ed"] - m_, tm_ / 2 + d), (q["w_rg"], T_ / 2 + d), (q["w_sp"] + c_, T_ / 2 + d), (q["w_sp"] - d, T_ / 2 - c_ + d * 0.4),
                    (q["w_sp"] - d, -(T_ / 2 - c_ + d * 0.4)), (q["w_sp"] + c_, -(T_ / 2 + d)), (q["w_rg"], -(T_ / 2 + d)), (q["w_ed"] - m_, -(tm_ / 2 + d)), (q["w_ed"] + d * 1.6, 0.0)]
        rings = np.array([[(s_, w_, n_) for (w_, n_) in collar_ring(s_, d_)] for s_, d_ in zip(cs, cd)])
        arc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(rings[1][:, 1:], axis=0), axis=1))])
        for j in range(rings.shape[1] - 1):
            pts = rings[:, j:j + 2, :]
            uvs = np.stack([np.stack([D.COL_U0 + arc[j + i] * D.K_COL * np.ones(len(cs)), D.COL_V0 + (cs - D.COL_S0) * D.K_COL], -1) for i in range(2)], 1)
            grid(pts, uvs, 0, radial(D.WMID), False)
        n_slot0 = len(F)
    # guard (material 1)
    th = np.linspace(0, TAU, NT + 1)
    gw, gn = D.guard_r(th); gw0 = gw - D.G_CW
    garc = [0.0]
    for (k0, s0), (k1, s1) in zip(D.GUARD_PROFILE[:-1], D.GUARD_PROFILE[1:]): garc.append(garc[-1] + float(np.hypot(s1 - s0, (k1 - k0) * 0.019)))
    pts = np.stack([np.stack([np.full(NT + 1, s_), D.G_CW + gw0 * k_, gn * k_], -1) for k_, s_ in D.GUARD_PROFILE], 0)
    uvs = np.stack([np.stack([D.GR_U0 + (D.GR_U1 - D.GR_U0) * th / TAU, np.full(NT + 1, D.GR_V0 + a_ * D.GR_K)], -1) for a_ in garc], 0)
    grid(pts, uvs, 1, radial(D.G_CW), True)
    for s_, cen, hint in ((D.G_S1, D.GF_FRONT, (1, 0, 0)), (D.G_S0, D.GF_BACK, (-1, 0, 0))):
        ring = np.stack([np.full(NT, s_), D.G_CW + gw0[:-1] * 0.93, gn[:-1] * 0.93], -1)
        uvr = np.stack([cen[0] + (ring[:, 1] - D.G_CW) * D.K_GF, cen[1] + ring[:, 2] * D.K_GF], -1)
        fan((s_, D.G_CW, 0.0), ring, cen, uvr, 1, hint)
    # ferrule
    thf = np.linspace(0, TAU, NF + 1)
    farc = np.concatenate([[0], np.cumsum([float(np.hypot(b[0] - a_[0], (b[1] - a_[1]) * 0.011)) for a_, b in zip(D.FERRULE_PROFILE[:-1], D.FERRULE_PROFILE[1:])])])
    pts = np.stack([np.stack([np.full(NF + 1, s_), D.F_A * k_ * np.cos(thf), D.F_B * k_ * np.sin(thf)], -1) for s_, k_ in D.FERRULE_PROFILE], 0)
    uvs = np.stack([np.stack([D.FE_U0 + (D.FE_U1 - D.FE_U0) * thf / TAU, np.full(NF + 1, D.FE_V0 + a_ * D.FE_K)], -1) for a_ in farc], 0)
    grid(pts, uvs, 1, radial(), True)
    # handle: smooth lacquered ray skin (no cord wrap)
    thh = np.linspace(0, TAU, NH + 1)
    sh = np.linspace(D.H_S0 + 0.0008, D.H_S1 - 0.0008, NS)
    SS, TT = np.meshgrid(sh, thh, indexing="ij"); sc = D.handle_scale(SS)
    pts = np.stack([SS, D.H_A * sc * np.cos(TT), D.H_B * sc * np.sin(TT)], -1)
    uvs = np.stack([D.H_U0 + (D.H_S0 - SS) * D.K_H, D.H_V0 + D.H_VSPAN * TT / TAU], -1)
    grid(pts, uvs, 1, radial(), True)
    # pin + tassel-hole tube on both faces
    ph = np.linspace(0, TAU, NP + 1)
    for sg in (1, -1):
        n0 = sg * D.H_B * float(D.handle_scale(D.PIN_S))
        pts = np.stack([np.stack([D.PIN_S + D.PIN_R * k_ * np.cos(ph), D.PIN_R * k_ * np.sin(ph), np.full(NP + 1, n0 + sg * h_)], -1) for k_, h_ in D.PIN_PROFILE], 0)
        uvs = np.stack([np.stack([D.PIN_C[0] + D.PIN_R * k_ * D.K_PIN * np.cos(ph), D.PIN_C[1] + D.PIN_R * k_ * D.K_PIN * np.sin(ph)], -1) for k_, h_ in D.PIN_PROFILE], 0)
        grid(pts, uvs, 1, (0, 0, sg), True)
        fan((D.PIN_S, 0, n0 + sg * D.PIN_TOP), pts[-1][:-1], D.PIN_C, uvs[-1][:-1], 1, (0, 0, sg), True)
        n0 = sg * D.H_B * float(D.handle_scale(D.EYE_S))
        pts = np.stack([np.stack([D.EYE_S + r_ * np.cos(ph), r_ * np.sin(ph), np.full(NP + 1, n0 + sg * h_)], -1) for r_, h_ in D.EYE_PROFILE], 0)
        uvs = np.stack([np.stack([D.EYE_C[0] + r_ * D.K_PIN * np.cos(ph), D.EYE_C[1] + r_ * D.K_PIN * np.sin(ph)], -1) for r_, h_ in D.EYE_PROFILE], 0)
        uvs[-1] = D.EYE_C + (uvs[-1] - D.EYE_C) * 0.92
        grid(pts, uvs, 1, (0, 0, sg), True)
        fan((D.EYE_S, 0, n0 + sg * D.EYE_BOTTOM), pts[-1][:-1], D.EYE_C, uvs[-1][:-1], 1, (0, 0, sg), False)
    # pommel cap
    parc = D.pommel_arc(); prof = D.POMMEL_PROFILE[:-1]
    pts = np.stack([np.stack([np.full(NF + 1, s_), D.P_A * k_ * np.cos(thf), D.P_B * k_ * np.sin(thf)], -1) for s_, k_ in prof], 0)
    uvs = np.stack([np.stack([D.P_C[0] + a_ * D.K_P * np.cos(thf), D.P_C[1] + a_ * D.K_P * np.sin(thf)], -1) for a_ in parc[:-1]], 0)
    grid(pts, uvs, 1, radial(), True)
    s_, k_ = D.POMMEL_PROFILE[-2]
    ring = np.stack([np.full(NF, s_), D.P_A * k_ * np.cos(thf[:-1]), D.P_B * k_ * np.sin(thf[:-1])], -1)
    uvr = np.stack([D.P_C[0] + parc[-2] * D.K_P * np.cos(thf[:-1]), D.P_C[1] + parc[-2] * D.K_P * np.sin(thf[:-1])], -1)
    fan((D.POMMEL_PROFILE[-1][0], 0, 0), ring, D.P_C, uvr, 1, (-1, 0, 0))
    return dict(V=np.array(V), UV=np.array(UV), F=F, M=M, SM=SM, n_blade_faces=n_blade_faces, n_slot0=n_slot0)

def seam_normals(me, P3):
    """Custom split normals averaged over coincident positions among smooth faces (UV-seam columns and part joints stay continuous)."""
    co = np.round(np.asarray(P3) / 2e-6).astype(np.int64)
    cn = np.array([c_.vector[:] for c_ in me.corner_normals]); lv = np.array([l.vertex_index for l in me.loops])
    lsm = np.zeros(len(me.loops), bool)
    for p in me.polygons: lsm[p.loop_start:p.loop_start + p.loop_total] = p.use_smooth
    acc = {}
    for li in np.nonzero(lsm)[0]: acc.setdefault(tuple(co[lv[li]]), []).append(li)
    newn = cn.copy(); merged = 0
    for kk, lis in acc.items():
        if len(set(lv[lis].tolist())) > 1:
            nn = cn[lis].sum(0); L_ = np.linalg.norm(nn)
            if L_ > 1e-9: newn[lis] = nn / L_; merged += 1
    me.normals_split_custom_set(newn.tolist()); return merged
