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
T = bpy.data.objects['female_agent_final']; Mobj = bpy.data.objects['female_agent_body']
src, cfg, _pf = g['MIXAMO_CFG6'][clip]
cfg = copy.deepcopy(cfg)
for k, v in over.get('cfg', {}).items():
    cfg[k] = v
S = bpy.data.objects[src]
res = g['retarget_mixamo'](S, T, cfg)
info = res['info']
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
        for run in runs:
            a, b = run[0], run[-1]; kp, kn = (a - 1) % P, (b + 1) % P
            want_a = ank[kp] + np.array([0, vs, 0]); want_b = ank[kn] - np.array([0, vs, 0])
            o0 = want_a - ank[a]; o1 = want_b - ank[b]; n = len(run)
            jumps.append((round(float(np.linalg.norm(o0)) * 100, 1), round(float(np.linalg.norm(o1)) * 100, 1)))
            p0 = ank[kp]; p1 = ank[kn]; N = n + 1; m = np.array([0, vs * N, 0])   # stance velocity at both ends (per unit s)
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
                tgt[fr, 2] = max(zb, ra)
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
            heel_on = a[2] < ra[sd] + 0.015; ball_on = t[2] < rb[sd] + 0.008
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
    return jt
info['balance'] = balance_report(res)
print("RESULT", json.dumps({'info': info, 'pose': pm}, ensure_ascii=False, default=str))
if over.get('save'):
    name = 'female_agent@' + clip
    g['write_action'](T, res, name)
    if over.get('export'):
        g['export_anim']('female_agent', clip, True)
    bpy.ops.wm.save_mainfile()
    print("SAVED", name)
