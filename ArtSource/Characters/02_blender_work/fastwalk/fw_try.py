import bpy, sys, json, copy, math
import numpy as np
# 9th crouch pass (physics/anatomy review 2026-11-25): balance + joint metrics, pelvic list; based on the 8th pass script
# 8th crouch pass: feet further behind hips, contralateral arm swing, knees not inward, livelier torso, head partly free
ns = {}
_h = bpy.data.texts['helpers'].as_string()
_k = "ank[:,1]=hy+(ank[:,1]-hy)*cfg['stride_scale']"
assert _k in _h
_h = _h.replace(_k, _k + "\n        if cfg.get('feet_back'): ank[:,1]+=cfg['feet_back']   # +Y = behind the hips", 1)
_k2 = "G=_Rx(lean_for(b))@_Rz(yaw_for(b))"
assert _k2 in _h
_h = _h.replace(_k2, "G=_Ry(cfg.get('spine_roll',0.0)*({'Spine':1/3,'Spine1':2/3}.get(b,0.0 if b in ('Root','Hips','LeftUpLeg','LeftLeg','RightUpLeg','RightLeg','LeftFoot','LeftToeBase','RightFoot','RightToeBase') else 1.0)))@" + _k2[2:], 1)
exec(_h, ns)
g = ns
argv = sys.argv[sys.argv.index("--") + 1:]
clip = argv[0]
over = json.loads(open(argv[1], encoding='utf8').read())
CH = over.get('char', 'female_agent')
T = bpy.data.objects[CH + '_final']; Mobj = bpy.data.objects[CH + '_body']
if over.get('src_action'):
    # source = the character's own clip (same rig): resample / re-stride it
    cfg = copy.deepcopy(over['cfg'])
    T.animation_data.action = bpy.data.actions[over['src_action']]
    S = T
else:
    src, cfg, _pf = g['MIXAMO_CFG6'][clip]
    cfg = copy.deepcopy(cfg)
    for k, v in over.get('cfg', {}).items():
        cfg[k] = v
    S = bpy.data.objects[src]
def build_gait(T, src_action, pc):
    """Procedural fast walk (2026-11-30): stance foot fixed to the ground (heel rocker -> flat -> ball rocker), swing on a Hermite path
    with matched end velocities, pelvis bob / sway / rotation / list per step; upper body and arms come from the character's own walk,
    resampled and phase-aligned to the left heel strike."""
    BO = g['BONE_ORDER']; P = int(pc['period']); F = P + 1; fps = bpy.context.scene.render.fps; Tc = P / fps
    v = float(pc['speed']); D = float(pc.get('duty', 0.6))
    restT, parT = g['_rest'](T)
    rot = lambda b: restT[b][:3, :3] / np.linalg.norm(restT[b][:3, :3], axis=0, keepdims=True)
    act = bpy.data.actions[src_action]; T.animation_data.action = act
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1]); Ps = f1 - f0
    W = g['sample_world_f'](T, np.arange(f0, f1 + 1).astype(float), BO)
    ly = W['LeftFoot'][:Ps, 1, 3] - W['Hips'][:Ps, 1, 3]; i0 = int(np.argmin(ly))      # left foot furthest forward ~ left heel strike
    sf = f0 + ((i0 + pc.get('arm_phase', 0.0) * Ps + np.arange(F) / P * Ps) % Ps)
    Ws = g['sample_world_f'](T, sf, BO)
    Rw = {}
    for b in BO:
        arr = np.zeros((F, 3, 3))
        for i in range(F):
            U, _, Vt = np.linalg.svd(Ws[b][i][:3, :3]); arr[i] = U @ Vt
        Rw[b] = arr
    phi = np.arange(F) / P
    Rx, Ry, Rz = g['_Rx'], g['_Ry'], g['_Rz']
    D2 = D / 2
    bob, sway, prot, plist, lean = pc.get('bob', 0.022), pc.get('sway', 0.02), pc.get('pelvis_rot', 6.0), pc.get('pelvis_list', 4.0), pc.get('lean', 3.0)
    hx = sway * np.cos(2 * np.pi * (phi - D2))
    hz_rel = bob * np.cos(4 * np.pi * (phi - D2))
    yaw = -prot * np.cos(2 * np.pi * phi)
    st = np.cos(2 * np.pi * (phi - D2))
    shr = pc.get('shoulder_rot', 5.0) * np.cos(2 * np.pi * phi)
    wts = {'Spine': 0.3, 'Spine1': 0.65}
    legs = ('Root', 'Hips', 'LeftUpLeg', 'LeftLeg', 'LeftFoot', 'LeftToeBase', 'RightUpLeg', 'RightLeg', 'RightFoot', 'RightToeBase')
    for b in BO:
        if b in legs: continue
        w_ = wts.get(b, 1.0)
        for i in range(F): Rw[b][i] = Rz(shr[i] * w_) @ Rx(lean * w_) @ Rw[b][i]
    for i in range(F):
        Rw['Hips'][i] = Rz(yaw[i]) @ Ry(-plist * st[i]) @ rot('Hips')
        Rw['Root'][i] = rot('Root')
        for b in ('LeftUpLeg', 'LeftLeg', 'RightUpLeg', 'RightLeg'): Rw[b][i] = Rw['Hips'][i] @ rot('Hips').T @ rot(b)
    tho, ths, hoff = pc.get('toe_off_deg', 32.0), pc.get('heel_strike_deg', 14.0), pc.get('heel_off', 0.55)
    lift, w_step, toe_out = pc.get('lift', 0.12), pc.get('step_width', 0.11), pc.get('toe_out', 6.0)
    def foot_path(sd, ph0):
        ra = restT[sd + 'Foot'][2, 3]; dball = restT[sd + 'ToeBase'][:3, 3] - restT[sd + 'Foot'][:3, 3]; dball[2] = 0.0; dball[0] = 0.0
        sg = 1 if sd == 'Left' else -1
        rb_ = restT[sd + 'ToeBase'][2, 3]; hvec = np.array([0.0, 0.065, -ra]); bvec = np.array([0.0, dball[1], rb_ - ra])   # heel rocks on the ground, the ball on the ball joint
        L = v * Tc * D
        y_hs = -L * pc.get('front_frac', 0.5)
        def stance(ps):
            if ps < 0.15: th = -ths * (1 - ps / 0.15) ** 2
            elif ps < hoff: th = 0.0
            else: th = tho * ((ps - hoff) / (1 - hoff)) ** 1.6
            A = np.array([sg * w_step / 2, y_hs + v * Tc * D * ps, ra])
            R = Rx(th)
            if th < 0: H = A + hvec; a = H + R @ (-hvec)
            elif th > 0: B = A + bvec; a = B + R @ (-bvec)
            else: a = A
            return a, th
        pos = np.zeros((F, 3)); th = np.zeros(F); stn = np.zeros(F, bool)
        e0, t0 = stance(1.0); e0b, _ = stance(1.0 - 1e-3); vel0 = (e0 - e0b) / (1e-3 * Tc * D)
        s1, t1 = stance(0.0); s1b, _ = stance(1e-3); vel1 = (s1b - s1) / (1e-3 * Tc * D)
        Tsw = Tc * (1 - D)
        for i in range(F):
            ph = (phi[i] - ph0) % 1.0
            if ph < D:
                pos[i], th[i] = stance(ph / D); stn[i] = True
            else:
                s_ = (ph - D) / (1 - D)
                h00 = 2 * s_**3 - 3 * s_**2 + 1; h10 = s_**3 - 2 * s_**2 + s_; h01 = -2 * s_**3 + 3 * s_**2; h11 = s_**3 - s_**2
                a = h00 * e0 + h10 * Tsw * vel0 + h01 * s1 + h11 * Tsw * vel1
                a[0] = sg * w_step / 2
                a[2] += lift * np.sin(np.pi * s_ ** 0.75) ** 1.5
                if s_ < 0.45: t_ = t0 * (1 - s_ / 0.45) ** 2
                elif s_ < 0.6: t_ = 0.0
                else: t_ = -ths * ((s_ - 0.6) / 0.4) ** 2
                pos[i], th[i] = a, t_
        pos[F - 1] = pos[0]; th[F - 1] = th[0]
        return pos, th, stn, sg
    feet = {'Left': foot_path('Left', 0.0), 'Right': foot_path('Right', 0.5)}
    def fk_with(hz0):
        hp = np.stack([hx, np.zeros(F), hz0 + hz_rel], 1); return g['_fk'](Rw, hp, restT, parT), hp
    Lleg = {sd: np.linalg.norm(restT[sd + 'Leg'][:3, 3] - restT[sd + 'UpLeg'][:3, 3]) + np.linalg.norm(restT[sd + 'Foot'][:3, 3] - restT[sd + 'Leg'][:3, 3]) for sd in ('Left', 'Right')}
    hz0 = restT['Hips'][2, 3]; r = 9.0
    for _ in range(80):
        M, hp = fk_with(hz0)
        r = max(float((np.linalg.norm(feet[sd][0] - M[sd + 'UpLeg'][:, :3, 3], axis=1) / Lleg[sd]).max()) for sd in ('Left', 'Right'))
        if r <= pc.get('reach', 0.985): break
        hz0 -= 0.005
    hz0 += pc.get('hips_offset', 0.0)
    M, hp = fk_with(hz0)
    for sd in ('Left', 'Right'):
        pos, th, stn, sg = feet[sd]
        for i in range(F):
            Ry_ = Rz(-sg * toe_out)
            Rw[sd + 'Foot'][i] = Ry_ @ Rx(th[i]) @ rot(sd + 'Foot')
            toe_flat = stn[i] and th[i] > 0
            Rw[sd + 'ToeBase'][i] = Ry_ @ (rot(sd + 'ToeBase') if toe_flat else Rx(th[i]) @ rot(sd + 'ToeBase'))
        ko = math.radians(pc.get('knee_out', 4.0)); PD = np.tile(np.array([sg * math.sin(ko), -math.cos(ko), 0.0]), (F, 1))
        M = g['_fk'](Rw, hp, restT, parT)
        g['_two_bone_ik'](Rw, M, sd, pos, np.ones(F), PD); M = g['_fk'](Rw, hp, restT, parT)
    info_ = dict(plant_v=v, gait=dict(period=P, cadence_spm=round(2 * 60 / Tc, 1), step_m=round(v * Tc / 2, 3), duty=D, src_left_strike_frame=int(i0) + f0,
                 hips_z=round(float(hz0), 3), reach=round(r, 3)))
    info_['reach_series'] = {sd: [round(float(x), 3) for x in np.linalg.norm(M[sd + 'Foot'][:, :3, 3] - M[sd + 'UpLeg'][:, :3, 3], axis=1) / Lleg[sd]] for sd in ('Left',)}
    info_['ik_err_mm'] = {sd: round(float(np.linalg.norm(M[sd + 'Foot'][:, :3, 3] - feet[sd][0], axis=1).max()) * 1000, 1) for sd in ('Left', 'Right')}
    info_['pelvis_z'] = (round(float(M['Hips'][:, 2, 3].min()), 3), round(float(M['Hips'][:, 2, 3].mean()), 3), round(float(M['Hips'][:, 2, 3].max()), 3))
    info_.update(head_top=None, speed=v, stance_slide_mm=0.0, seam_deg=0.0, floor_pen_cm=None)
    return dict(Rw=Rw, M=M, hips=hp, restT=restT, parT=parT, F=F, info=info_, plant={'v': v})
if over.get('gait'):
    res = build_gait(T, over['src_action'], over['gait'])
else:
    res = g['retarget_mixamo'](S, T, cfg)
def arm_swing_gain(res, gain, fore_gain):
    # scale each arm's swing about its cycle mean, relative to the chest (fast walking swings the arms more)
    Rw, F = res['Rw'], res['F']; P = F - 1
    for sd in ('Left', 'Right'):
        for b, par, gn in ((sd + 'Arm', 'Spine2', gain), (sd + 'ForeArm', sd + 'Arm', fore_gain)):
            if abs(gn - 1.0) < 1e-6: continue
            rel = [Rw[par][i].T @ Rw[b][i] for i in range(F)]
            qs = np.array([g['_q_from_m'](r) for r in rel])
            for i in range(1, F):
                if np.dot(qs[i], qs[i - 1]) < 0: qs[i] = -qs[i]
            qm = qs[:P].mean(0); qm /= np.linalg.norm(qm); Rm = g['_m_from_q'](qm)
            for i in range(F):
                D = Rm.T @ rel[i]; q = g['_q_from_m'](D)
                if q[0] < 0: q = -q
                ang = 2 * math.acos(max(-1.0, min(1.0, q[0]))); s_ = math.sin(ang / 2)
                if s_ < 1e-8: continue
                ax = q[1:] / s_
                D2 = g['_m_from_q'](np.array(g['_Q'](ax.tolist(), ang * gn)))
                Rw[b][i] = Rw[par][i] @ Rm @ D2
            # children keep their relative rotation: recompute world rotations below this bone
        for b, par in ((sd + 'ForeArm', sd + 'Arm'), (sd + 'Hand', sd + 'ForeArm')):
            pass
    res['M'] = g['_fk'](Rw, res['hips'], res['restT'], res['parT'])
if over.get('arm_swing'):
    # keep forearm/hand orientation relative to their parents while the upper arm swings more
    Rw = res['Rw']; F = res['F']
    relF = {sd: [Rw[sd + 'Arm'][i].T @ Rw[sd + 'ForeArm'][i] for i in range(F)] for sd in ('Left', 'Right')}
    relH = {sd: [Rw[sd + 'ForeArm'][i].T @ Rw[sd + 'Hand'][i] for i in range(F)] for sd in ('Left', 'Right')}
    arm_swing_gain(res, over['arm_swing'], 1.0)
    for sd in ('Left', 'Right'):
        for i in range(F):
            Rw[sd + 'ForeArm'][i] = Rw[sd + 'Arm'][i] @ relF[sd][i]
            Rw[sd + 'Hand'][i] = Rw[sd + 'ForeArm'][i] @ relH[sd][i]
    if over.get('fore_swing'):
        arm_swing_gain(res, 1.0, over['fore_swing'])
        for sd in ('Left', 'Right'):
            for i in range(F): Rw[sd + 'Hand'][i] = Rw[sd + 'ForeArm'][i] @ relH[sd][i]
    res['M'] = g['_fk'](Rw, res['hips'], res['restT'], res['parT'])
info = res['info']
def symmetrize(res, w=0.5):
    # left/right symmetric gait: blend every bone with the mirror image of its opposite bone half a cycle later
    # (world-space delta from the rest pose, mirrored across X). Feet are re-planted on the averaged (mirrored) paths.
    Rw, restT, parT, Fn = res['Rw'], res['restT'], res['parT'], res['F']; P = Fn - 1; h = P // 2
    S = np.diag([-1.0, 1.0, 1.0])
    mir = lambda b: b.replace('Left', '#').replace('Right', 'Left').replace('#', 'Right')
    M0 = g['_fk'](Rw, res['hips'], restT, parT)
    ank = {sd: M0[sd + 'Foot'][:, :3, 3].copy() for sd in ('Left', 'Right')}
    rot = lambda b: restT[b][:3, :3] / np.linalg.norm(restT[b][:3, :3], axis=0, keepdims=True)
    new = {}
    for b in g['BONE_ORDER']:
        mb = mir(b); rb = rot(b); rmb = rot(mb); out = np.array(Rw[b]).copy()
        for i in range(P):
            j = (i + h) % P
            D = Rw[mb][j] @ rmb.T
            Rm = (S @ D @ S) @ rb
            out[i] = g['_m_from_q'](g['_slerp'](g['_q_from_m'](Rw[b][i]), g['_q_from_m'](Rm), w))
        out[P] = out[0]; new[b] = out
    for b in new: Rw[b] = new[b]
    hp = np.array(res['hips']).copy(); h0 = hp.copy()
    for i in range(P):
        j = (i + h) % P; hp[i] = h0[i] * (1 - w) + (h0[j] * np.array([-1.0, 1, 1])) * w
    hp[P] = hp[0]; res['hips'] = hp
    M = g['_fk'](Rw, hp, restT, parT)
    for sd in ('Left', 'Right'):
        od = mir(sd); tg = ank[sd].copy()
        for i in range(P):
            j = (i + h) % P; tg[i] = ank[sd][i] * (1 - w) + (ank[od][j] * np.array([-1.0, 1, 1])) * w
        tg[P] = tg[0]
        ko = cfg.get('knee_out'); PD = None
        if ko is not None:
            sg = 1 if sd == 'Left' else -1; kr = math.radians(ko); PD = np.tile(np.array([sg * math.sin(kr), -math.cos(kr), 0.0]), (Fn, 1))
        g['_two_bone_ik'](Rw, M, sd, tg, np.ones(Fn), PD); M = g['_fk'](Rw, hp, restT, parT)
    res['M'] = M
    return True
if over.get('symmetrize') and cfg.get('loop'):
    info['symmetrized'] = symmetrize(res, over['symmetrize'])
def fix_swing(res):
    # join each swing path smoothly to the stance line on both ends (removes the lift-off / touch-down pops)
    Rw, restT, parT, hips, F = res['Rw'], res['restT'], res['parT'], res['hips'], res['F']; P = F - 1
    fps = bpy.context.scene.render.fps; vs = abs(res['info']['plant_v']) / fps
    M = g['_fk'](Rw, hips, restT, parT); rep = {}
    for sd in ('Left', 'Right'):
        ank = M[sd + 'Foot'][:P, :3, 3].copy(); toe = M[sd + 'ToeBase'][:P, :3, 3]
        rb = restT[sd + 'ToeBase'][2, 3]; ra = restT[sd + 'Foot'][2, 3]
        dA = np.roll(ank[:, 1], -1) - ank[:, 1]; dT = np.roll(toe[:, 1], -1) - toe[:, 1]
        pair = ((np.abs(dA - vs) < 0.003) & (ank[:, 2] < ra + 0.012)) | ((np.abs(dT - vs) < 0.003) & (toe[:, 2] < rb + 0.006))
        contact = pair | np.roll(pair, 1)
        if contact.all() or not contact.any(): continue
        tgt = ank.copy(); start = int(np.flatnonzero(contact)[0]); i = 0; runs = []
        while i < P:
            k = (start + i) % P
            if not contact[k]:
                run = []
                while i < P and not contact[(start + i) % P]: run.append((start + i) % P); i += 1
                runs.append(run)
            else: i += 1
        jumps = []
        ext = int(over.get('stance_ext', 0))
        for run in runs:
            if ext > 0 and len(run) > ext + 3:
                # keep the trailing foot planted `ext` frames longer (weight moves onto the front foot before the rear foot lifts)
                kp0 = (run[0] - 1) % P
                for j, fr in enumerate(run[:ext]): tgt[fr] = ank[kp0] + np.array([0, vs * (j + 1), 0])
                run = run[ext:]
            a, b = run[0], run[-1]; kp, kn = (a - 1) % P, (b + 1) % P
            want_a = tgt[kp] + np.array([0, vs, 0]); want_b = ank[kn] - np.array([0, vs, 0])
            o0 = want_a - ank[a]; o1 = want_b - ank[b]; n = len(run)
            jumps.append((round(float(np.linalg.norm(o0)) * 100, 1), round(float(np.linalg.norm(o1)) * 100, 1)))
            p0 = tgt[kp]; p1 = ank[kn]; N = n + 1; m = np.array([0, vs * N, 0])   # stance velocity at both ends (per unit s)
            for j, fr in enumerate(run):
                w = j / max(n - 1, 1); w = w * w * (3 - 2 * w)
                zb = ank[fr, 2] + (o0[2] * (1 - w) + o1[2] * w)
                s_ = (j + 1) / N
                h00 = 2 * s_**3 - 3 * s_**2 + 1; h10 = s_**3 - 2 * s_**2 + s_; h01 = -2 * s_**3 + 3 * s_**2; h11 = s_**3 - s_**2
                hp = h00 * p0 + h10 * m + h01 * p1 + h11 * m
                if over.get('hermite', True):
                    tgt[fr, 0] = hp[0]; tgt[fr, 1] = hp[1]
                else:
                    tgt[fr] = ank[fr] + o0 * (1 - w) + o1 * w
                tgt[fr, 2] = ra + max(zb - ra, 0.0) * over.get('swing_z', 1.0)
        full = np.vstack([tgt, tgt[:1]])
        PD = None
        if res.get('cfg_knee_out') is not None:
            sg = 1 if sd == 'Left' else -1; ko = math.radians(res['cfg_knee_out'])
            PD = np.tile(np.array([sg * math.sin(ko), -math.cos(ko), 0.0]), (F, 1))
        g['_two_bone_ik'](Rw, M, sd, full, np.ones(F), PD)
        M = g['_fk'](Rw, hips, restT, parT)
        rep[sd] = jumps
    res['M'] = M
    return rep
def pelvic_list(res, deg):
    # stance-side hip rises, swing side drops; torso keeps its world orientation (lumbar counter-bend)
    Rw, restT, parT, F = res['Rw'], res['restT'], res['parT'], res['F']
    M = g['_fk'](Rw, res['hips'], restT, parT)
    tg = {sd: M[sd + 'Foot'][:, :3, 3].copy() for sd in ('Left', 'Right')}
    st = np.tanh((M['RightFoot'][:, 2, 3] - M['LeftFoot'][:, 2, 3]) / 0.02)   # + = right foot up = left stance
    st = g['_smooth_vec'](st[:, None], 1.5)[:, 0]
    st[-1] = st[0]
    sgn = over.get('pelvic_sign', 1.0)
    for i in range(F):
        Rw['Hips'][i] = g['_Ry'](-sgn * deg * st[i]) @ Rw['Hips'][i]
    M = g['_fk'](Rw, res['hips'], restT, parT)
    for sd in ('Left', 'Right'):
        PD = None
        if cfg.get('knee_out') is not None:
            sg = 1 if sd == 'Left' else -1; ko = math.radians(cfg['knee_out'])
            PD = np.tile(np.array([sg * math.sin(ko), -math.cos(ko), 0.0]), (F, 1))
        g['_two_bone_ik'](Rw, M, sd, tg[sd], np.ones(F), PD)
        M = g['_fk'](Rw, res['hips'], restT, parT)
    res['M'] = M
    lh = (M['LeftUpLeg'][:, 2, 3] - M['RightUpLeg'][:, 2, 3]) * 100
    # report: left-minus-right hip height while left foot is the stance foot (+ expected)
    return dict(lh_left_stance=round(float(lh[st > 0.5].mean()), 1) if (st > 0.5).any() else None,
                lh_right_stance=round(float(lh[st < -0.5].mean()), 1) if (st < -0.5).any() else None)
if over.get('pelvic_list'):
    info['pelvic_list_cm'] = pelvic_list(res, over['pelvic_list'])
if over.get('fix_swing', True):
    res['cfg_knee_out'] = cfg.get('knee_out')
    info['swing_fix_cm'] = fix_swing(res)
# ---- 9th pass (2026-11-30): dynamic balance = centre of pressure (ZMP) inside the feet, ankle dorsiflexion cap
FPS = bpy.context.scene.render.fps
def _hull2(pts):
    pts = sorted(set(map(tuple, np.round(pts, 5))))
    if len(pts) < 3: return np.array(pts)
    def cr(o, a, b): return (a[0]-o[0])*(b[1]-o[1]) - (a[1]-o[1])*(b[0]-o[0])
    lo, hi = [], []
    for p in pts:
        while len(lo) >= 2 and cr(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(hi) >= 2 and cr(hi[-2], hi[-1], p) <= 0: hi.pop()
        hi.append(p)
    return np.array(lo[:-1] + hi[:-1])
def _sd2(h, p):
    # signed distance of p to convex hull h (+ inside)
    n = len(h); best = 9.0; inside = True
    for k in range(n):
        a = h[k]; b = h[(k + 1) % n]; e = b - a; L = np.linalg.norm(e)
        if L < 1e-9: continue
        cz = (e[0] * (p[1] - a[1]) - e[1] * (p[0] - a[0])) / L
        best = min(best, cz)
        if cz < 0: inside = False
    if inside: return best
    dmin = 9.0
    for k in range(n):
        a = h[k]; b = h[(k + 1) % n]; e = b - a; t = np.clip(np.dot(p - a, e) / max(np.dot(e, e), 1e-12), 0, 1)
        dmin = min(dmin, np.linalg.norm(a + e * t - p))
    return -dmin
def com_of(Mm):
    P_ = lambda b: Mm[b][:, :3, 3]
    com = 42.57 * (P_('Hips') + P_('Neck')) / 2 + 6.68 * (P_('Head') + Mm['Head'][:, :3, 1] * 0.09)
    for sd in ('Left', 'Right'):
        ua, la, hd = P_(sd + 'Arm'), P_(sd + 'ForeArm'), P_(sd + 'Hand')
        ul, ll, ft, to = P_(sd + 'UpLeg'), P_(sd + 'Leg'), P_(sd + 'Foot'), P_(sd + 'ToeBase')
        hv = hd - la; hv = hv / np.linalg.norm(hv, axis=1, keepdims=True)
        com += 2.55 * (ua + 0.575 * (la - ua)) + 1.38 * (la + 0.456 * (hd - la)) + 0.56 * (hd + 0.05 * hv)
        com += 14.78 * (ul + 0.362 * (ll - ul)) + 4.81 * (ll + 0.441 * (ft - ll)) + 1.29 * (ft + to) / 2
    return com / 99.99
VS = abs(info.get('plant_v') or 0.0)
def _world_speed(Mm, bn, i):
    # horizontal speed over the ground (the clip is in place: a planted point drifts +Y at the plant speed)
    n = res['F'] - 1 if cfg.get('loop') else res['F']
    if n < 3 or VS == 0: return 0.0
    # one-sided differences, the smaller one: on the first/last planted frame one neighbour is already in the air
    pm = Mm[bn][(i - 1) % n, :3, 3]; p0 = Mm[bn][i, :3, 3]; pp = Mm[bn][(i + 1) % n, :3, 3]
    a = (p0 - pm) * FPS; b = (pp - p0) * FPS; a[1] -= VS; b[1] -= VS
    return float(min(np.hypot(a[0], a[1]), np.hypot(b[0], b[1])))
HEEL_PT = bool(over.get('gait'))
def _heel_point(Mm, sd, i):
    # sole point under the heel: 6.5 cm behind the ankle on the rest-pose floor, carried by the foot rotation
    R = Mm[sd + 'Foot'][i, :3, :3] @ res['restT'][sd + 'Foot'][:3, :3].T
    return Mm[sd + 'Foot'][i, :3, 3] + R @ np.array([0.0, 0.065, -res['restT'][sd + 'Foot'][2, 3]])
def support_hull(Mm, restT, i, vmax=0.3):
    pts = []
    for sd in ('Left', 'Right'):
        a = Mm[sd + 'Foot'][i, :3, 3]; t = Mm[sd + 'ToeBase'][i, :3, 3]
        heel_on = a[2] < restT[sd + 'Foot'][2, 3] + 0.015 and _world_speed(Mm, sd + 'Foot', i) < vmax
        ball_on = t[2] < restT[sd + 'ToeBase'][2, 3] + 0.008 and _world_speed(Mm, sd + 'ToeBase', i) < vmax
        if not (heel_on or ball_on) and HEEL_PT:
            # heel rocker (toes up): the heel point itself is on the floor and still
            hp_ = _heel_point(Mm, sd, i)
            n_ = res['F'] - 1
            ha_ = (hp_ - _heel_point(Mm, sd, (i - 1) % n_)) * FPS; hb_ = (_heel_point(Mm, sd, (i + 1) % n_) - hp_) * FPS; ha_[1] -= VS; hb_[1] -= VS
            if hp_[2] < 0.015 and min(np.hypot(ha_[0], ha_[1]), np.hypot(hb_[0], hb_[1])) < vmax: heel_on = True
        if not (heel_on or ball_on): continue
        d = (t - a)[:2]; d = d / max(np.linalg.norm(d), 1e-6); s_ = np.array([-d[1], d[0]])
        back = a[:2] - 0.065 * d if heel_on else t[:2] - 0.04 * d
        tip = t[:2] + 0.06 * d
        pts += [back + 0.035 * s_, back - 0.035 * s_, tip + 0.045 * s_, tip - 0.045 * s_, t[:2] + 0.05 * s_, t[:2] - 0.05 * s_]
    return _hull2(np.array(pts)) if pts else None
def zmp_of(Mm, Fn, loop=True):
    # cart-table ZMP: p = c_xy - c_z * a_xy / (g + a_z); the clip is in place, the ground moves at constant speed, so accelerations are the clip's own
    # accelerations from the 6 Hz low-passed COM (standard for kinematic data; a raw 30 fps second difference turns 1 mm frame jitter into ~5 cm of ZMP)
    c = com_of(Mm); n = Fn - 1 if loop else Fn; c = c[:n]
    if loop:
        f = np.fft.rfftfreq(n, d=1.0 / FPS); w = 2 * np.pi * f; mask = (f <= LP_HZ)[:, None]
        Cf = np.fft.rfft(c, axis=0) * mask
        acc = np.fft.irfft(-(w[:, None] ** 2) * Cf, n=n, axis=0)
    else: acc = np.zeros_like(c)
    return c[:, :2] - (c[:, 2] / (9.81 + acc[:, 2]))[:, None] * acc[:, :2], c, acc
LP_HZ = over.get('lp_hz', 6.0)
def _inside_target(h, p, m):
    if h is None or len(h) < 3: return p
    if _sd2(h, p) >= m: return p
    cen = h.mean(0)
    if _sd2(h, cen) < m: return cen
    lo, hi = 0.0, 1.0
    for _ in range(30):
        mid = (lo + hi) / 2
        if _sd2(h, p + (cen - p) * mid) >= m: hi = mid
        else: lo = mid
    return p + (cen - p) * hi
def _pole(sd):
    if cfg.get('knee_out') is None: return None
    sg = 1 if sd == 'Left' else -1; ko = math.radians(cfg['knee_out'])
    return np.tile(np.array([sg * math.sin(ko), -math.cos(ko), 0.0]), (res['F'], 1))
def zmp_fix(res, margin=0.02, iters=10, gain=0.9, maxd=0.05, alpha=0.8):
    # move the hips (and the whole upper body with them) by a small periodic offset so that the ZMP stays inside the feet;
    # feet stay where they are (leg IK). Solved per Fourier harmonic: dZMP = alpha * (d - c_z/g * d'')
    Rw, restT, parT, Fn = res['Rw'], res['restT'], res['parT'], res['F']; P = Fn - 1
    M = res['M']; tgt = {sd: M[sd + 'Foot'][:, :3, 3].copy() for sd in ('Left', 'Right')}
    hips0 = np.array(res['hips']).copy(); delta = np.zeros((P, 2)); hist = []
    for it in range(iters):
        zmp, c, acc = zmp_of(res['M'], Fn)
        r = np.zeros((P, 2))
        for i in range(P):
            r[i] = _inside_target(support_hull(res['M'], restT, i), zmp[i], margin) - zmp[i]
        hist.append(round(float(np.abs(r).max()) * 100, 1))
        if np.abs(r).max() < 0.002: break
        cz = float(c[:, 2].mean()) / 9.81
        fq = np.fft.rfftfreq(P, d=1.0 / FPS); w = 2 * np.pi * fq
        d = np.fft.irfft(np.fft.rfft(r, axis=0) * (fq <= LP_HZ)[:, None] / (alpha * (1 + cz * w[:, None] ** 2)), n=P, axis=0)
        delta = np.clip(delta + gain * d, -maxd, maxd)
        hips = hips0.copy(); hips[:P, :2] += delta; hips[P] = hips[0]
        res['hips'] = hips
        M = g['_fk'](Rw, hips, restT, parT)
        for sd in ('Left', 'Right'):
            g['_two_bone_ik'](Rw, M, sd, tgt[sd], np.ones(Fn), _pole(sd))
            M = g['_fk'](Rw, hips, restT, parT)
        res['M'] = M
    return dict(resid_cm=hist, hips_shift_cm=[round(float(np.abs(delta[:, 0]).max()) * 100, 2), round(float(np.abs(delta[:, 1]).max()) * 100, 2)],
                shift_x_cm=[round(float(x) * 100, 1) for x in delta[:, 0]], shift_y_cm=[round(float(x) * 100, 1) for x in delta[:, 1]])
def dorsi_cap(res, cap, iters=4):
    # stance: pivot the foot about the ball (heel rises) so shank-foot dorsiflexion <= cap
    Rw, restT, parT, Fn = res['Rw'], res['restT'], res['parT'], res['F']; P = Fn - 1
    def angv(u, v):
        return math.degrees(math.acos(max(-1.0, min(1.0, float(np.dot(u, v) / (np.linalg.norm(u) * np.linalg.norm(v)))))))
    out = {}
    for sd in ('Left', 'Right'):
        r_sh = restT[sd + 'Leg'][:3, 3] - restT[sd + 'Foot'][:3, 3]; r_ft = restT[sd + 'ToeBase'][:3, 3] - restT[sd + 'Foot'][:3, 3]
        a0 = angv(r_sh, r_ft); rb = restT[sd + 'ToeBase'][2, 3]; lifted = np.zeros(Fn)
        for it in range(iters):
            M = g['_fk'](Rw, res['hips'], restT, parT)
            th = np.zeros(Fn)
            for i in range(P):
                a = M[sd + 'Foot'][i, :3, 3]; t = M[sd + 'ToeBase'][i, :3, 3]; k = M[sd + 'Leg'][i, :3, 3]
                if t[2] > rb + 0.01: continue
                dd = a0 - angv(k - a, t - a)
                if dd > cap: th[i] = dd - cap
            th = g['_smooth_vec'](th[:, None], 0.8)[:, 0]; th[P] = th[0]
            if th.max() < 0.2: break
            tgt = M[sd + 'Foot'][:, :3, 3].copy()
            for i in range(Fn):
                if th[i] < 0.05: continue
                a = M[sd + 'Foot'][i, :3, 3]; t = M[sd + 'ToeBase'][i, :3, 3]; v = a - t
                ax = np.cross(v, np.array([0, 0, 1.0])); n = np.linalg.norm(ax)
                if n < 1e-6: continue
                R = g['_m_from_q'](np.array(g['_Q']((ax / n).tolist(), math.radians(th[i]))))
                Rw[sd + 'Foot'][i] = R @ Rw[sd + 'Foot'][i]
                tgt[i] = t + R @ v
                lifted[i] += th[i]
            M = g['_fk'](Rw, res['hips'], restT, parT)
            g['_two_bone_ik'](Rw, M, sd, tgt, np.ones(Fn), _pole(sd))
        out[sd] = round(float(lifted.max()), 1)
    res['M'] = g['_fk'](Rw, res['hips'], restT, parT)
    return out
def foot_flat(res, land=3, eps=0.003):
    # quiet stalking step: no heel-only contact with the toes up. While the heel is on the floor the sole is flat;
    # over the last `land` swing frames the foot levels out so it comes down flat / ball first. Pitch only, about the ankle.
    Rw, restT, parT, Fn = res['Rw'], res['restT'], res['parT'], res['F']; P = Fn - 1
    M = g['_fk'](Rw, res['hips'], restT, parT); out = {}
    for sd in ('Left', 'Right'):
        ra = restT[sd + 'Foot'][2, 3]; rb = restT[sd + 'ToeBase'][2, 3]; rel0 = rb - ra
        ank = M[sd + 'Foot'][:P, :3, 3]; toe = M[sd + 'ToeBase'][:P, :3, 3]
        heel = ank[:, 2] < ra + 0.015
        w = heel.astype(float)
        for i in np.flatnonzero(heel & ~np.roll(heel, 1)):      # first heel-contact frame of each stance
            for j in range(1, land + 1):
                k = (i - j) % P
                if not heel[k]: w[k] = max(w[k], 1.0 - j / (land + 1))
        mx = 0.0
        for i in range(P):
            v = toe[i] - ank[i]; L = np.linalg.norm(v); cur = v[2]
            if w[i] <= 0 or cur <= rel0 + eps: continue            # toe already down (or heel rising): leave it
            des = cur + w[i] * (rel0 - cur)
            th = math.asin(max(-1, min(1, des / L))) - math.asin(max(-1, min(1, cur / L)))
            ax = np.cross(v, np.array([0, 0, 1.0])); n = np.linalg.norm(ax)
            if n < 1e-6: continue
            R = g['_m_from_q'](np.array(g['_Q']((ax / n).tolist(), th)))
            for b in (sd + 'Foot', sd + 'ToeBase'): Rw[b][i] = R @ Rw[b][i]
            mx = max(mx, abs(math.degrees(th)))
        for b in (sd + 'Foot', sd + 'ToeBase'): Rw[b][P] = Rw[b][0]
        out[sd] = round(mx, 1)
    res['M'] = g['_fk'](Rw, res['hips'], restT, parT)
    return out
def apply_hips_delta(res, delta):
    Rw, restT, parT, Fn = res['Rw'], res['restT'], res['parT'], res['F']; P = Fn - 1
    tgt = {sd: res['M'][sd + 'Foot'][:, :3, 3].copy() for sd in ('Left', 'Right')}
    hips = np.array(res['hips']).copy(); hips[:P, :2] += np.asarray(delta)[:P]; hips[P] = hips[0]; res['hips'] = hips
    M = g['_fk'](Rw, hips, restT, parT)
    for sd in ('Left', 'Right'):
        g['_two_bone_ik'](Rw, M, sd, tgt[sd], np.ones(Fn), _pole(sd)); M = g['_fk'](Rw, hips, restT, parT)
    res['M'] = M
if over.get('foot_flat') and cfg.get('loop'):
    info['foot_flat_deg'] = foot_flat(res, **over['foot_flat'])
if over.get('dorsi_cap'):
    info['dorsi_cap_lift_deg'] = dorsi_cap(res, over['dorsi_cap'])
if over.get('hips_delta'):
    apply_hips_delta(res, np.array(over['hips_delta']) / 100.0)   # cm, from a previous run's zmp_fix_post (2-pass)
if over.get('zmp_fix') and cfg.get('loop') and over.get('zmp_pre'):
    info['zmp_fix_pre'] = zmp_fix(res, **over['zmp_fix'])
skm = g['SkinModel'](T, Mobj)
F = res['F']; M = res['M']
arm = over.get('arm')
pf = None
if arm:
    Sv = g['ArmContactSolver'](res, skm, sub=2)
    handidx = {sd: np.array([i for i in skm.arm[sd] if skm.W[i, skm.bones.index(sd + 'Hand')] > 0.5]) for sd in ('Left', 'Right')}
    swing = {}
    for sd, op in (('Left', 'Right'), ('Right', 'Left')):
        fy = M[op + 'Foot'][:, 1, 3] - M['Hips'][:, 1, 3]
        s = -(fy - fy.mean()); s = s / max(np.abs(s).max(), 1e-6)   # +1 = opposite foot furthest forward
        swing[sd] = np.roll(s, arm.get('swing_shift', 0))
        if clip == 'CrouchIdle': swing[sd] = np.zeros(F)
    pf = {}
    for sd in ('Left', 'Right'):
        P = {'flex': [], 'abd': [], 'elbow': [], 'hand_in': []}
        for i in range(F):
            u, r, f = g['_torso_frame'](M, i)
            th = math.degrees(math.acos(max(-1, min(1, u[2]))))
            s = swing[sd][i]
            base = th + arm['fwd'] + arm.get('swing_deg', 0) * s
            el = arm['elbow'] - arm.get('elbow_swing', 0) * s
            chosen = None
            for extra in range(0, arm.get('max_extra', 40), 2):
                for ab in arm['abds']:
                    prm = (base + extra, ab, el, arm.get('hand_in', 0))
                    gap, _ = Sv.eval(i, sd, prm)
                    if gap < 0.002: continue
                    am, _ = g['arm_mats'](res, i, sd, *prm)
                    mats = {b: M[b][i] for b in g['BONE_ORDER']}; mats.update(am)
                    if skm.deform(mats, handidx[sd])[:, 2].min() >= arm.get('floor', 0.03):
                        chosen = prm; break
                if chosen: break
            if chosen is None:
                chosen = (base + arm.get('max_extra', 40), arm['abds'][-1], el, arm.get('hand_in', 0)); print("NOFIT", sd, i)
            for k, v in zip(('flex', 'abd', 'elbow', 'hand_in'), chosen): P[k].append(float(v))
        # cyclic mean smoothing (frame F-1 == frame 0)
        for k in ('flex', 'abd'):
            a = np.array(P[k][:F - 1])
            for _ in range(arm.get('smooth_iter', 2)):
                a = (np.roll(a, 1) + 2 * a + np.roll(a, -1)) / 4
            P[k] = a.tolist() + [float(a[0])]
        pf[sd] = P
    g['apply_arm_pf'](res, pf)
    out, hz = g['verify_fast'](res, skm)
    Sv2 = g['ArmContactSolver'](res, skm, sub=1)
    fixed = 0
    for sd in ('Left', 'Right'):
        for i in np.flatnonzero(out[sd] < 0):
            p0 = [pf[sd][k][i] for k in ('flex', 'abd', 'elbow', 'hand_in')]
            done = False
            for extra in range(2, 40, 2):
                for dab in (0, 4, -4, 8):
                    prm = (p0[0] + extra, p0[1] + dab, p0[2], p0[3])
                    gap, _ = Sv2.eval(i, sd, prm, near=0.04)
                    if gap >= 0.003:
                        pf[sd]['flex'][i] = prm[0]; pf[sd]['abd'][i] = prm[1]; fixed += 1; done = True; break
                if done: break
        for k in ('flex', 'abd'):
            if out[sd][0] < 0 or out[sd][-1] < 0: pf[sd][k][-1] = pf[sd][k][0]
    info['postfix_frames'] = fixed
    g['apply_arm_pf'](res, pf)
    out, hz = g['verify_fast'](res, skm)
    floor = {}
    for sd in ('Left', 'Right'):
        mn = 9
        for i in range(F):
            mats = {b: res['M'][b][i] for b in g['BONE_ORDER']}
            mn = min(mn, skm.deform(mats, handidx[sd])[:, 2].min())
        floor[sd] = round(float(mn), 3)
    info['arm_gap_min_cm'] = {sd: round(float(out[sd].min()) * 100, 2) for sd in out}
    info['arm_pen_frames'] = {sd: int((out[sd] < 0).sum()) for sd in out}
    info['hand_mesh_min_z'] = floor
    info['flex_range'] = {sd: (round(min(pf[sd]['flex']), 1), round(max(pf[sd]['flex']), 1)) for sd in pf}
    info['abd_range'] = {sd: (round(min(pf[sd]['abd']), 1), round(max(pf[sd]['abd']), 1)) for sd in pf}
    json.dump(pf, open(argv[1] + '.pf.json', 'w'))
# head: remove the yaw offset, keep part of the natural sway
restT = res['restT']
def head_yaw():
    Rh = np.einsum('fij,jk->fik', res['M']['Head'][:, :3, :3], np.linalg.inv(restT['Head'][:3, :3])); fw = Rh @ np.array([0, -1.0, 0])
    return np.degrees(np.arctan2(fw[:, 0], -fw[:, 1]))
yv = head_yaw(); info['head_yaw_before'] = (round(float(yv.mean()), 1), round(float(np.ptp(yv)), 1))
amt = over.get('head_keep', 0.0)
for i in range(F):
    Rz = g['_Rz'](-(yv.mean() + (yv[i] - yv.mean()) * (1 - amt)))
    res['M']['Head'][i][:3, :3] = Rz @ res['M']['Head'][i][:3, :3]; res['Rw']['Head'][i] = res['M']['Head'][i][:3, :3]
yv = head_yaw(); info['head_yaw_after'] = (round(float(yv.mean()), 1), round(float(np.ptp(yv)), 1))
if over.get('zmp_fix') and cfg.get('loop') and over.get('zmp_post', True):
    # touch-up with the final arms, then re-check arm/leg clearance
    _Mb = {b: res['M'][b].copy() for b in g['BONE_ORDER']}
    info['zmp_fix_post'] = zmp_fix(res, **over['zmp_fix'])
    info['post_move_cm'] = {b: round(float(np.abs(res['M'][b][:, :3, 3] - _Mb[b][:, :3, 3]).max()) * 100, 2) for b in g['BONE_ORDER']}
    info['post_rot_deg'] = {b: round(float(max(np.degrees(np.arccos(np.clip((np.trace(res['M'][b][i][:3, :3].T @ _Mb[b][i][:3, :3]) - 1) / 2, -1, 1))) for i in range(res['F']))), 1) for b in g['BONE_ORDER']}
    if arm:
        out2, _ = g['verify_fast'](res, skm)
        info['arm_pen_frames_post0'] = {sd: [int(i) for i in np.flatnonzero(out2[sd] < 0)] for sd in out2}
        info['arm_pen_depth_post0'] = {sd: [round(float(out2[sd][i]) * 100, 2) for i in np.flatnonzero(out2[sd] < 0)] for sd in out2}
        if any((out2[sd] < 0).any() for sd in out2):
            # the hips moved a little: re-lift the arm only on the frames that now touch the legs, then smooth around them
            Sv3 = g['ArmContactSolver'](res, skm, sub=1); fixed2 = 0
            for sd in ('Left', 'Right'):
                for i in np.flatnonzero(out2[sd] < 0):
                    p0 = [pf[sd][k][i] for k in ('flex', 'abd', 'elbow', 'hand_in')]
                    for extra in range(2, 40, 2):
                        done = False
                        for dab in (0, 4, -4, 8):
                            prm = (p0[0] + extra, p0[1] + dab, p0[2], p0[3])
                            if Sv3.eval(i, sd, prm, near=0.04)[0] >= 0.003:
                                pf[sd]['flex'][i] = prm[0]; pf[sd]['abd'][i] = prm[1]; fixed2 += 1; done = True; break
                        if done: break
                    if i == 0 or i == res['F'] - 1:
                        for k in ('flex', 'abd'): pf[sd][k][-1] = pf[sd][k][0]
                # spread each correction over the neighbours (no single-frame pops): keep the max of the raw and a smoothed curve
                for k in ('flex',):
                    a = np.array(pf[sd][k][:res['F'] - 1]); sm = a.copy()
                    for _ in range(3): sm = (np.roll(sm, 1) + 2 * sm + np.roll(sm, -1)) / 4
                    a = np.maximum(a, sm + (a - sm).clip(min=0) * 0.0); pf[sd][k] = a.tolist() + [float(a[0])]
            g['apply_arm_pf'](res, pf); info['arm_refix_frames'] = fixed2
            json.dump(pf, open(argv[1] + '.pf.json', 'w'))
            out2, _ = g['verify_fast'](res, skm)
        info['arm_gap_min_cm_post'] = {sd: round(float(out2[sd].min()) * 100, 2) for sd in out2}
        info['arm_pen_frames_post'] = {sd: int((out2[sd] < 0).sum()) for sd in out2}
_Mfk = g['_fk'](res['Rw'], res['hips'], res['restT'], res['parT'])
info['fk_vs_M_cm'] = {b: round(float(np.abs(_Mfk[b][:, :3, 3] - res['M'][b][:, :3, 3]).max()) * 100, 2) for b in g['BONE_ORDER'] if np.abs(_Mfk[b][:, :3, 3] - res['M'][b][:, :3, 3]).max() > 1e-4}
pm = g['pose_metrics'](res, T)
Mm = res['M']; dg = {}
for sd in ('Left', 'Right'):
    ka = (Mm[sd + 'Arm'][:, 1, 3] - Mm[sd + 'Leg'][:, 1, 3]) * 100
    dg[sd[0] + '_knee_ahead_sh_cm'] = (round(float(ka.mean()), 1), round(float(ka.max()), 1))
    hy = Mm[sd + 'Hand'][:, 1, 3]; dg[sd[0] + '_hand_swing_cm'] = round(float(np.ptp(hy)) * 100, 1)
    hk = (Mm[sd + 'Leg'][:, 1, 3] - Mm[sd + 'Hand'][:, 1, 3]) * 100; dg[sd[0] + '_hand_ahead_knee_cm'] = (round(float(hk.min()), 1), round(float(hk.mean()), 1))
kg = np.abs(Mm['LeftLeg'][:, 0, 3] - Mm['RightLeg'][:, 0, 3]) * 100; dg['knee_gap_cm'] = (round(float(kg.min()), 1), round(float(kg.max()), 1))
nk = np.minimum(np.linalg.norm(Mm['Neck'][:, :3, 3] - Mm['LeftLeg'][:, :3, 3], axis=1), np.linalg.norm(Mm['Neck'][:, :3, 3] - Mm['RightLeg'][:, :3, 3], axis=1)) * 100
dg['neck_knee_min_cm'] = round(float(nk.min()), 1)
shc = (Mm['LeftArm'][:, 0, 3] + Mm['RightArm'][:, 0, 3]) / 2 - Mm['Hips'][:, 0, 3]
dg['sh_center_off_cm'] = (round(float(shc.mean()) * 100, 1), round(float(shc.min()) * 100, 1), round(float(shc.max()) * 100, 1))
dg['knee_out_of_sh_cm'] = [round(float((np.abs(Mm[s_ + 'Leg'][:, 0, 3] - Mm['Hips'][:, 0, 3]) - np.abs(Mm[s_ + 'Arm'][:, 0, 3] - Mm['Hips'][:, 0, 3])).mean()) * 100, 1) for s_ in ('Left', 'Right')]
fps_ = bpy.context.scene.render.fps; v_ = abs(info['plant_v'])
for sd in ('Left', 'Right'):
    for bn, tag in ((sd + 'Foot', 'ank'), (sd + 'ToeBase', 'toe')):
        y = Mm[bn][:, 1, 3]; spd = -(np.diff(y)) * fps_ + v_
        dg[sd[0] + '_' + tag + '_world_fwd_mps'] = (round(float(spd.min()), 2), round(float(spd.max()), 2))
        acc = np.abs(np.diff(np.r_[spd, spd[:1]])) ; dg[sd[0] + '_' + tag + '_max_dv'] = round(float(acc.max()), 2)
info['diag'] = dg
allv = np.arange(len(skm.rest)); mz = 9
for i in range(0, F, 2):
    mats = {b: res['M'][b][i] for b in g['BONE_ORDER']}
    mz = min(mz, skm.deform(mats, allv)[:, 2].min())
info['body_min_z'] = round(float(mz), 3)
# ---- balance (female segment masses, de Leva 1996) + joint ranges
def _hull(pts):
    pts = sorted(set(map(tuple, np.round(pts, 5))))
    if len(pts) < 3: return np.array(pts)
    def cr(o, a, b): return (a[0]-o[0])*(b[1]-o[1]) - (a[1]-o[1])*(b[0]-o[0])
    lo, hi = [], []
    for p in pts:
        while len(lo) >= 2 and cr(lo[-2], lo[-1], p) <= 0: lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(hi) >= 2 and cr(hi[-2], hi[-1], p) <= 0: hi.pop()
        hi.append(p)
    return np.array(lo[:-1] + hi[:-1])
def _sdist(h, p):
    n = len(h); best = 9.0; inside = True
    for k in range(n):
        a = h[k]; b = h[(k + 1) % n]; e = b - a; L = np.linalg.norm(e)
        if L < 1e-9: continue
        cz = (e[0] * (p[1] - a[1]) - e[1] * (p[0] - a[0])) / L
        best = min(best, cz)
        if cz < 0: inside = False
    if inside: return best
    dmin = 9.0
    for k in range(n):
        a = h[k]; b = h[(k + 1) % n]; e = b - a; t = np.clip(np.dot(p - a, e) / max(np.dot(e, e), 1e-12), 0, 1)
        dmin = min(dmin, np.linalg.norm(a + e * t - p))
    return -dmin
def balance_report(res):
    Mm = res['M']; restT = res['restT']; Fn = res['F']
    P_ = lambda b: Mm[b][:, :3, 3]
    ra = {sd: restT[sd + 'Foot'][2, 3] for sd in ('Left', 'Right')}; rb = {sd: restT[sd + 'ToeBase'][2, 3] for sd in ('Left', 'Right')}
    com = 42.57 * (P_('Hips') + P_('Neck')) / 2 + 6.68 * (P_('Head') + Mm['Head'][:, :3, 1] * 0.09)
    for sd in ('Left', 'Right'):
        ua, la, hd = P_(sd + 'Arm'), P_(sd + 'ForeArm'), P_(sd + 'Hand')
        ul, ll, ft, to = P_(sd + 'UpLeg'), P_(sd + 'Leg'), P_(sd + 'Foot'), P_(sd + 'ToeBase')
        hv = hd - la; hv = hv / np.linalg.norm(hv, axis=1, keepdims=True)
        com += 2.55 * (ua + 0.575 * (la - ua)) + 1.38 * (la + 0.456 * (hd - la)) + 0.56 * (hd + 0.05 * hv)
        com += 14.78 * (ul + 0.362 * (ll - ul)) + 4.81 * (ll + 0.441 * (ft - ll)) + 1.29 * (ft + to) / 2
    com /= 99.99
    Pn_ = Fn - 1 if cfg.get('loop') else Fn
    marg = np.zeros(Pn_); offF = np.zeros(Pn_); nsup = np.zeros(Pn_, int); contact = {sd: np.zeros(Pn_, bool) for sd in ('Left', 'Right')}
    for i in range(Pn_):
        pts = []; cen = []
        for sd in ('Left', 'Right'):
            a = P_(sd + 'Foot')[i]; t = P_(sd + 'ToeBase')[i]
            heel_on = a[2] < ra[sd] + 0.015 and _world_speed(Mm, sd + 'Foot', i) < 0.3; ball_on = t[2] < rb[sd] + 0.008 and _world_speed(Mm, sd + 'ToeBase', i) < 0.3
            if not (heel_on or ball_on): continue
            contact[sd][i] = True
            d = (t - a)[:2]; d = d / max(np.linalg.norm(d), 1e-6); s_ = np.array([-d[1], d[0]])
            back = a[:2] - 0.065 * d if heel_on else t[:2] - 0.04 * d
            tip = t[:2] + 0.06 * d
            pts += [back + 0.035 * s_, back - 0.035 * s_, tip + 0.045 * s_, tip - 0.045 * s_, t[:2] + 0.05 * s_, t[:2] - 0.05 * s_]
            cen.append((back + tip) / 2)
        nsup[i] = len(cen)
        if not pts: marg[i] = -9; continue
        h = _hull(np.array(pts)); marg[i] = _sdist(h, com[i, :2]) if len(h) >= 3 else -9
        offF[i] = -(com[i, 1] - np.mean(cen, axis=0)[1])
    def ang(u, v):
        u = u / np.linalg.norm(u, axis=-1, keepdims=True); v = v / np.linalg.norm(v, axis=-1, keepdims=True); return np.degrees(np.arccos(np.clip((u * v).sum(-1), -1, 1)))
    fw = lambda p: -(p[:, 1] - P_('Hips')[:, 1])
    jt = {}
    for sd in ('Left', 'Right'):
        c = sd[0]
        hipflex = 180 - ang(P_('Neck') - P_('Hips'), P_(sd + 'Leg') - P_(sd + 'UpLeg'))
        knee = 180 - ang(P_(sd + 'UpLeg') - P_(sd + 'Leg'), P_(sd + 'Foot') - P_(sd + 'Leg'))
        shank = P_(sd + 'Leg') - P_(sd + 'Foot'); stilt = np.degrees(np.arctan2(-shank[:, 1], shank[:, 2]))
        elb = 180 - ang(P_(sd + 'Arm') - P_(sd + 'ForeArm'), P_(sd + 'Hand') - P_(sd + 'ForeArm'))
        cs = contact[sd]
        r_sh = restT[sd + 'Leg'][:3, 3] - restT[sd + 'Foot'][:3, 3]; r_ft = restT[sd + 'ToeBase'][:3, 3] - restT[sd + 'Foot'][:3, 3]
        a0 = float(ang(r_sh[None], r_ft[None])[0])
        dorsi = a0 - ang(P_(sd + 'Leg') - P_(sd + 'Foot'), P_(sd + 'ToeBase') - P_(sd + 'Foot'))
        jt[c + '_series'] = {'hipflex': [round(float(x)) for x in hipflex[:Pn_]], 'dorsi': [round(float(x)) for x in dorsi[:Pn_]], 'ankz_cm': [round(float(x) * 100, 1) for x in (P_(sd + 'Foot')[:Pn_, 2] - ra[sd])], 'ankF': [round(float(x), 2) for x in fw(P_(sd + 'Foot'))[:Pn_]], 'contact': [int(x) for x in cs]}
        jt[c + '_dorsi'] = (round(float(dorsi.max()), 1), round(float(dorsi[:Pn_][cs].max()), 1) if cs.any() else None)
        heel_up = (P_(sd + 'Foot')[:, 2] - ra[sd])[:Pn_][cs] * 100 if cs.any() else np.zeros(1)
        jt[c + '_heel_up_stance_cm'] = (round(float(heel_up.min()), 1), round(float(heel_up.max()), 1))
        jt[c + '_hipflex'] = (round(float(hipflex.min()), 1), round(float(hipflex.max()), 1))
        jt[c + '_knee'] = (round(float(knee.min()), 1), round(float(knee.max()), 1))
        jt[c + '_shank_tilt_stance_max'] = round(float(stilt[:Pn_][cs].max()), 1) if cs.any() else None
        jt[c + '_elbow'] = (round(float(elb.min()), 1), round(float(elb.max()), 1))
        jt[c + '_hand_z'] = (round(float(P_(sd + 'Hand')[:, 2].min()), 2), round(float(P_(sd + 'Hand')[:, 2].max()), 2))
        jt[c + '_hand_F'] = round(float(fw(P_(sd + 'Hand')).mean()), 2)
        jt[c + '_ank_F_stance'] = (round(float(fw(P_(sd + 'Foot'))[:Pn_][cs].min()), 2), round(float(fw(P_(sd + 'Foot'))[:Pn_][cs].max()), 2)) if cs.any() else None
        jt[c + '_duty'] = round(float(cs.mean()), 2)
    kgap = np.abs(P_('LeftLeg')[:, 0] - P_('RightLeg')[:, 0]) * 100
    jt['knee_gap_cm'] = (round(float(kgap.min()), 1), round(float(kgap.max()), 1))
    jt['foot_gap_cm'] = round(float(np.abs(P_('LeftFoot')[:, 0] - P_('RightFoot')[:, 0]).mean()) * 100, 1)
    jt['com_F'] = (round(float(fw(com).min()), 3), round(float(fw(com).mean()), 3), round(float(fw(com).max()), 3))
    jt['com_z'] = round(float(com[:, 2].mean()), 3)
    jt['bal_margin_cm'] = (round(float(marg.min()) * 100, 1), round(float(np.median(marg)) * 100, 1))
    jt['bal_frames_out'] = int((marg < 0).sum()); jt['bal_frames'] = int(Pn_)
    jt['bal_1foot_margin_cm'] = round(float(marg[nsup == 1].min()) * 100, 1) if (nsup == 1).any() else None
    jt['com_ahead_of_support_mean_cm'] = round(float(offF.mean()) * 100, 1)
    jt['head_F'] = round(float(fw(P_('Head')).mean()), 2)
    jt['marg_series_cm'] = [round(float(m) * 100, 1) for m in marg]
    jt['nsup_series'] = nsup.tolist()
    # dynamic: ZMP (centre of pressure) vs the feet, every frame
    zmp, c_, acc_ = zmp_of(Mm, Fn, bool(cfg.get('loop')))
    zm = np.array([_sd2(support_hull(Mm, restT, i), zmp[i]) if support_hull(Mm, restT, i) is not None else -9 for i in range(Pn_)])
    jt['zmp_margin_cm'] = (round(float(zm.min()) * 100, 1), round(float(np.median(zm)) * 100, 1))
    jt['zmp_frames_out'] = int((zm < 0).sum())
    jt['zmp_series_cm'] = [round(float(m) * 100, 1) for m in zm]
    jt['zmp_xy_rel_cm'] = []
    for i in range(Pn_):
        h_ = support_hull(Mm, restT, i)
        c_ = h_.mean(0) if h_ is not None else np.zeros(2)
        jt['zmp_xy_rel_cm'].append([round(float(zmp[i][0] - c_[0]) * 100, 1), round(float(zmp[i][1] - c_[1]) * 100, 1)])
    jt['com_acc_max'] = round(float(np.abs(acc_[:, :2]).max()), 2)
    for sd in ('Left', 'Right'):
        knee = 180 - ang(P_(sd + 'UpLeg') - P_(sd + 'Leg'), P_(sd + 'Foot') - P_(sd + 'Leg'))
        jt[sd[0] + '_series']['knee'] = [round(float(x)) for x in knee[:Pn_]]
        jt[sd[0] + '_series']['toez_cm'] = [round(float(x) * 100, 1) for x in (P_(sd + 'ToeBase')[:Pn_, 2] - restT[sd + 'ToeBase'][2, 3])]
    return jt
info['balance'] = balance_report(res)
print("RESULT", json.dumps({'info': info, 'pose': pm}, ensure_ascii=False, default=str))
if over.get('save'):
    name = CH + '@' + clip
    g['write_action'](T, res, name)
    if over.get('export'):
        g['export_anim'](CH, clip, True)
    bpy.ops.wm.save_mainfile()
    print("SAVED", name)
if over.get('render'):
    # preview without touching the .blend on disk: key a temporary action, render with d7_render.py, never save
    g['write_action'](T, res, 'd9b_preview')
    rr = over['render']
    sys.argv = [sys.argv[0], '--', 'd9b_preview', rr['out'], ','.join(str(f) for f in rr['frames'])]
    exec(open(rr.get('script', r'C:\Users\mbc\Documents\user\ShadowProtocol\ArtSource\Characters\02_blender_work\d7_crouch\d7_render.py'), encoding='utf8').read(), {'__name__': '__main__'})
