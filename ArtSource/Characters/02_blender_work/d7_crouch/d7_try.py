import bpy, sys, json, copy, math
import numpy as np
ns = {}
exec(bpy.data.texts['helpers'].as_string(), ns)
g = ns
argv = sys.argv[sys.argv.index("--") + 1:]
clip = argv[0]                       # CrouchWalk / CrouchIdle
over = json.loads(open(argv[1], encoding='utf8').read())
T = bpy.data.objects['female_agent_final']; Mobj = bpy.data.objects['female_agent_body']
src, cfg, _pf = g['MIXAMO_CFG6'][clip]
cfg = copy.deepcopy(cfg)
for k, v in over.get('cfg', {}).items():
    cfg[k] = v
S = bpy.data.objects[src]
res = g['retarget_mixamo'](S, T, cfg)
info = res['info']
pm = g['pose_metrics'](res, T)
skm = g['SkinModel'](T, Mobj)
F = res['F']; M = res['M']
# per-frame arm search: lowest flex (most hanging) that does not penetrate legs, and hand above floor
arm = over.get('arm')
if arm:
    Sv = g['ArmContactSolver'](res, skm, sub=2)
    handidx = {sd: [i for i in skm.arm[sd] if skm.W[i, skm.bones.index(sd + 'Hand')] > 0.5] for sd in ('Left', 'Right')}
    pf = {}
    for sd in ('Left', 'Right'):
        P = {'flex': [], 'abd': [], 'elbow': [], 'hand_in': []}
        for i in range(F):
            u, r, f = g['_torso_frame'](M, i)
            th = math.degrees(math.acos(max(-1, min(1, u[2]))))   # torso lean from vertical
            base = th + arm['fwd']          # flex that hangs arm straight down, plus forward offset
            chosen = None
            for extra in range(0, arm.get('max_extra', 40), 2):
                for ab in arm.get('abds', [arm['abd']]):
                    prm = (base + extra, ab, arm['elbow'], arm.get('hand_in', 0))
                    gap, _ = Sv.eval(i, sd, prm)
                    if gap < 0.002: continue
                    am, _ = g['arm_mats'](res, i, sd, *prm)
                    mats = {b: M[b][i] for b in g['BONE_ORDER']}; mats.update(am)
                    hz = skm.deform(mats, np.array(handidx[sd]))[:, 2].min()
                    if hz >= arm.get('floor', 0.03):
                        chosen = prm; break
                if chosen: break
            if chosen is None:
                chosen = (base + arm.get('max_extra', 40), arm['abds'][-1] if 'abds' in arm else arm['abd'], arm['elbow'], arm.get('hand_in', 0)); print("NOFIT", sd, i)
            for k, v in zip(('flex', 'abd', 'elbow', 'hand_in'), chosen): P[k].append(float(v))
        # rate limit + smooth (cyclic)
        fl = np.array(P['flex'])
        for _ in range(3):
            fl = np.maximum(fl, (np.roll(fl, 1) + fl + np.roll(fl, -1)) / 3)
        if cfg.get('loop'): fl[-1] = fl[0]
        ab = np.array(P['abd'])
        for _ in range(3):
            ab = np.maximum(ab, (np.roll(ab, 1) + ab + np.roll(ab, -1)) / 3)
        if cfg.get('loop'): ab[-1] = ab[0]
        P['flex'] = fl.tolist(); P['abd'] = ab.tolist(); pf[sd] = P
    g['apply_arm_pf'](res, pf)
    out, hz = g['verify_fast'](res, skm)
    # post-fix: frames that penetrate after smoothing -> push flex forward until clear
    Sv2 = g['ArmContactSolver'](res, skm, sub=1)
    fixed = 0
    for sd in ('Left', 'Right'):
        for i in np.flatnonzero(out[sd] < 0):
            p0 = [pf[sd][k][i] for k in ('flex', 'abd', 'elbow', 'hand_in')]
            for extra in range(2, 40, 2):
                for dab in (0, 4, -4, 8):
                    prm = (p0[0] + extra, p0[1] + dab, p0[2], p0[3])
                    gap, _ = Sv2.eval(i, sd, prm, near=0.04)
                    if gap >= 0.003:
                        pf[sd]['flex'][i] = prm[0]; pf[sd]['abd'][i] = prm[1]; fixed += 1; break
                else: continue
                break
        if cfg.get('loop'):
            for k in ('flex', 'abd'): pf[sd][k][-1] = pf[sd][k][0]
    info['postfix_frames'] = fixed
    g['apply_arm_pf'](res, pf)
    out, hz = g['verify_fast'](res, skm)
    floor = {}
    for sd in ('Left', 'Right'):
        mn = 9
        for i in range(F):
            mats = {b: res['M'][b][i] for b in g['BONE_ORDER']}
            mn = min(mn, skm.deform(mats, np.array(handidx[sd]))[:, 2].min())
        floor[sd] = round(float(mn), 3)
    info['arm_gap_min_cm'] = {sd: round(float(out[sd].min()) * 100, 2) for sd in out}
    info['arm_pen_frames'] = {sd: int((out[sd] < 0).sum()) for sd in out}
    info['hand_mesh_min_z'] = floor
    info['flex_range'] = {sd: (round(min(pf[sd]['flex']), 1), round(max(pf[sd]['flex']), 1)) for sd in pf}
    pm = g['pose_metrics'](res, T)
    json.dump(pf, open(argv[1] + '.pf.json', 'w'))
# head yaw: turn the head so it looks straight ahead (world -Y)
restT = res['restT']
def head_yaw():
    Rh = np.einsum('fij,jk->fik', res['M']['Head'][:, :3, :3], np.linalg.inv(restT['Head'][:3, :3])); fw = Rh @ np.array([0, -1.0, 0])
    return np.degrees(np.arctan2(fw[:, 0], -fw[:, 1]))
info['head_yaw_before'] = round(float(head_yaw().mean()), 1)
if over.get('head_fix', True):
    yv = head_yaw()
    for i in range(F):
        Rz = g['_Rz'](-yv[i] * over.get('head_fix_amt', 1.0))
        res['M']['Head'][i][:3, :3] = Rz @ res['M']['Head'][i][:3, :3]; res['Rw']['Head'][i] = res['M']['Head'][i][:3, :3]
info['head_yaw_after'] = round(float(head_yaw().mean()), 1)
pm = g['pose_metrics'](res, T)
# body mesh min z (knees / shins into floor?)
allv = np.arange(len(skm.rest)); mz = 9
for i in range(0, F, 2):
    mats = {b: res['M'][b][i] for b in g['BONE_ORDER']}
    mz = min(mz, skm.deform(mats, allv)[:, 2].min())
info['body_min_z'] = round(float(mz), 3)
print("RESULT", json.dumps({'info': info, 'pose': pm}, ensure_ascii=False, default=str))
if over.get('save'):
    name = 'female_agent@' + clip
    g['write_action'](T, res, name)
    if over.get('export'):
        g['export_anim']('female_agent', clip, True)
    bpy.ops.wm.save_mainfile()
    print("SAVED", name)
