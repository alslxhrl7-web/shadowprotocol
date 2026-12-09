M = np.array(body.matrix_world); P = np.array([v.co[:] for v in body.data.vertices]) @ M[:3,:3].T + M[:3,3]
nv = len(P)
vg = {g.index: g.name for g in body.vertex_groups}
W = {}
for v in body.data.vertices:
    for g in v.groups:
        if g.group in vg: W.setdefault(vg[g.group], np.zeros(nv))[v.index] = g.weight
w = lambda n: W.get(n, np.zeros(nv))

# ---- 조각: 가장 큰 조각 = 몸, 손 무게가 아닌 나머지 = 단단한 부품
bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
comp = -np.ones(nv, int); cid = 0; sizes = []
for v in bm.verts:
    if comp[v.index] >= 0: continue
    st = [v]; comp[v.index] = cid; n = 0
    while st:
        x = st.pop(); n += 1
        for e in x.link_edges:
            y = e.other_vert(x)
            if comp[y.index] < 0: comp[y.index] = cid; st.append(y)
    sizes.append(n); cid += 1
main = int(np.argmax(sizes))
handw = sum(w(n) for n in W if "Hand" in n and n.startswith("Left"))
hard = (comp != main) & (handw < 0.5)

# ---- 장갑판 정의
def limb_frame(bname, side_ref):
    H = np.array(rig.wpos(bname)[:]); E = np.array(rig.end(bname)[:]); L = np.linalg.norm(E - H); ax = (E - H) / L
    f0 = np.array([0, -1, 0.]); f0 = f0 - ax * f0.dot(ax); f0 /= np.linalg.norm(f0)
    w0 = np.array(side_ref, float); w0 = w0 - ax * w0.dot(ax) - f0 * w0.dot(f0); w0 /= np.linalg.norm(w0)
    d = P - H; t = d @ ax; rv = d - np.outer(t, ax); rho = np.linalg.norm(rv, axis=1) + 1e-6
    phi = np.arctan2(rv @ w0, rv @ f0)
    return t, L, phi, rho
def sdf_box(u, v, hu, hv, n=4.0):
    q = ((np.abs(u) / hu) ** n + (np.abs(v) / hv) ** n) ** (1 / n)
    return (1 - q) * min(hu, hv)
def wrap(x): return (x + np.pi) % (2 * np.pi) - np.pi
FIELD = np.full(nv, -1.0); STRIP = np.full(nv, 1.0)
def soft(x, a0, a1): t = np.clip((x - a0) / (a1 - a0), 0, 1); return t * t * (3 - 2 * t)
def add(s, gate):
    global FIELD
    g = gate.astype(float) if gate.dtype == bool else gate
    s = s - (1 - g) * 0.04; FIELD = np.maximum(FIELD, s)
LIMB = []   # 셰이더용: (H, ax, f0, w0, L, tc, hl, phic, harc, n, strip)
TORSO = []  # 셰이더용: (cx, cz, hu, hv, n, side)  side: -1 앞, +1 뒤
def limb_panel(bname, side_ref, tc, hl, phic_deg, harc, n=4.0, gate_bones=None, strip=False):
    global STRIP
    H = np.array(rig.wpos(bname)[:]); E = np.array(rig.end(bname)[:]); L_ = np.linalg.norm(E - H); ax_ = (E - H) / L_
    f0_ = np.array([0, -1, 0.]); f0_ = f0_ - ax_ * f0_.dot(ax_); f0_ /= np.linalg.norm(f0_)
    w0_ = np.array(side_ref, float); w0_ = w0_ - ax_ * w0_.dot(ax_) - f0_ * w0_.dot(f0_); w0_ /= np.linalg.norm(w0_)
    LIMB.append((H, ax_, f0_, w0_, L_, tc, hl, math.radians(phic_deg), harc, n, strip))
    t, L, phi, rho = limb_frame(bname, side_ref)
    u = t - tc * L; v = wrap(phi - math.radians(phic_deg)) * rho
    s = sdf_box(u, v, hl, harc, n)
    g = soft(sum(w(b) for b in (gate_bones or [bname])), 0.12, 0.45)
    add(s, g)
    if strip:  # 부호 있는 가로 좌표(보간해도 0선이 남는다), 길이 밖·판 밖은 멀리
        sv = v + np.sign(v + 1e-9) * (np.maximum(np.abs(u) - hl * 0.62, 0) * 4 + (1 - g) * 0.05)
        STRIP = np.where((g > 0.5) & (np.abs(sv) < np.abs(STRIP)), sv, STRIP)
for S, sx in (("Left", 1), ("Right", -1)):
    lat = (sx, 0, 0); up = (0, 0, 1)
    # 어깨 덮개(삼각근): 위팔 머리, 위·바깥쪽을 감싼다
    limb_panel(S+"Arm", up, 0.10, 0.075, 75, 0.085, 3.0, [S+"Arm", S+"Shoulder"])
    # 아래팔 보호대(신근 쪽 = 손등 쪽, T자에서 위) + 발광 선
    limb_panel(S+"ForeArm", up, 0.52, 0.085, 90, 0.040, 4.0, strip=True)
    # 허벅지 앞판, 바깥 엉덩이판, 무릎 보호대, 정강이판
    limb_panel(S+"UpLeg", lat, 0.50, 0.115, 8, 0.060, 4.0)
    limb_panel(S+"UpLeg", lat, 0.10, 0.065, 85, 0.060, 3.0, [S+"UpLeg", "Hips"])
    limb_panel(S+"Leg", lat, 0.015, 0.050, 0, 0.050, 2.6, [S+"Leg", S+"UpLeg"])
    limb_panel(S+"Leg", lat, 0.47, 0.135, 0, 0.042, 4.0)
# 몸통: 정면 x-z 평면(앞쪽만), 뒤 x-z(뒤쪽만)
x, y, z = P[:, 0], P[:, 1], P[:, 2]
torso = soft(w("Spine") + w("Spine1") + w("Spine2") + w("Hips"), 0.15, 0.5)
front = torso * soft(-y, -0.01, 0.04); back = torso * soft(y, 0.03, 0.08)
for sx in (1, -1):
    for spec in ((sx * 0.082, 1.392, 0.066, 0.058, 4.0, -1), (sx * 0.090, 1.425, 0.064, 0.076, 4.0, 1),
                 (sx * 0.042, 1.276, 0.028, 0.022, 3.2, -1), (sx * 0.042, 1.212, 0.028, 0.022, 3.2, -1), (sx * 0.042, 1.148, 0.028, 0.022, 3.2, -1)):
        TORSO.append(spec)
        add(sdf_box(x - spec[0], z - spec[1], spec[2], spec[3], spec[4]), front if spec[5] < 0 else back)
SEAM = np.full(nv, 1.0)
SEAMS = []
def seam_line(bname, side_ref, phic_deg, gate_bones=None):
    global SEAM
    H = np.array(rig.wpos(bname)[:]); E = np.array(rig.end(bname)[:]); L_ = np.linalg.norm(E - H); ax_ = (E - H) / L_
    f0_ = np.array([0, -1, 0.]); f0_ = f0_ - ax_ * f0_.dot(ax_); f0_ /= np.linalg.norm(f0_)
    w0_ = np.array(side_ref, float); w0_ = w0_ - ax_ * w0_.dot(ax_) - f0_ * w0_.dot(f0_); w0_ /= np.linalg.norm(w0_)
    SEAMS.append((H, ax_, f0_, w0_, L_, math.radians(phic_deg)))
    t, L, phi, rho = limb_frame(bname, side_ref)
    v = wrap(phi - math.radians(phic_deg)) * rho
    g = soft(sum(w(b) for b in (gate_bones or [bname])), 0.3, 0.6) * soft(t / L, -0.02, 0.06) * soft(1 - t / L, -0.02, 0.06)
    sv = v + np.sign(v + 1e-9) * (1 - g) * 0.05
    SEAM = np.where(np.abs(sv) < np.abs(SEAM), sv, SEAM)
for S, sx in (("Left", 1), ("Right", -1)):
    seam_line(S+"Arm", (0,0,1), -95); seam_line(S+"ForeArm", (0,0,1), -95)
    seam_line(S+"UpLeg", (sx,0,0), 95); seam_line(S+"Leg", (sx,0,0), 95)
    seam_line(S+"UpLeg", (sx,0,0), -100); seam_line(S+"Leg", (sx,0,0), -100)
    sd_side = (np.abs(x) - (0.0 + 0.0)); 
cyl = np.arctan2(x, -(y - 0.02)); rr = np.hypot(x, y - 0.02)
for side in (1, -1):
    v = wrap(cyl - side * math.radians(92)) * rr; g = torso * soft(z, 1.05, 1.12) * soft(1.52 - z, 0, 0.04)
    sv = v + np.sign(v + 1e-9) * (1 - g) * 0.05
    SEAM = np.where(np.abs(sv) < np.abs(SEAM), sv, SEAM)
for spec in ((0.0, 1.318, 0.030, 0.020, 3.0, 1), (0.0, 1.262, 0.028, 0.019, 3.0, 1), (0.0, 1.208, 0.026, 0.018, 3.0, 1)):
    TORSO.append(spec); add(sdf_box(x - spec[0], z - spec[1], spec[2], spec[3], spec[4]), back)
FIELD = np.where(hard, 0.03, FIELD)
keep = np.clip(w("Head") + w("Neck") + handw + w("LeftFoot") + w("LeftToeBase") + w("RightFoot") + w("RightToeBase"), 0, 1)
keep = np.where(hard, 0.0, keep)
keep = np.clip((keep - 0.35) / 0.3, 0, 1)

me = body.data
if os.environ.get("SMOOTH", "1") == "1":
    nb = [[] for _ in range(nv)]
    for e_ in me.edges: i_, j_ = e_.vertices; nb[i_].append(j_); nb[j_].append(i_)
    bnd = np.zeros(nv, bool)
    ecount = {}
    for f_ in me.polygons:
        vs = list(f_.vertices)
        for q in range(len(vs)):
            kk = tuple(sorted((vs[q], vs[(q + 1) % len(vs)]))); ecount[kk] = ecount.get(kk, 0) + 1
    for kk, c_ in ecount.items():
        if c_ == 1: bnd[kk[0]] = bnd[kk[1]] = True
    wgt = np.clip(soft(FIELD, -0.006, 0.006) * 0.6 + float(os.environ.get('FABSM', '0.4')), 0, 1) * (1 - keep) * (~hard) * (~bnd)
    Q = np.array([v.co[:] for v in me.vertices])
    for it in range(int(os.environ.get('SMIT', '16'))):
        for lam in (0.5, -0.53):
            avg = np.array([Q[n_].mean(0) if n_ else Q[i_] for i_, n_ in enumerate(nb)])
            Q = Q + (lam * wgt)[:, None] * (avg - Q)
    me.vertices.foreach_set("co", Q.reshape(-1)); me.update()
    Q0 = (P - M[:3,3]) @ np.linalg.inv(M[:3,:3]).T
    dd = np.linalg.norm((Q - Q0) @ M[:3,:3].T, axis=1); im_ = int(dd.argmax())
    print("DESIGN moved p99 mm", round(float(np.percentile(dd, 99) * 1000), 2), "max at", P[im_].round(3).tolist(), "bones", sorted(((n_, round(float(W[n_][im_]), 2)) for n_ in W if W[n_][im_] > 0.05), key=lambda q: -q[1])[:3])
    print("DESIGN smoothed max mm", round(float(np.linalg.norm((Q - Q0) @ M[:3,:3].T, axis=1).max() * 1000), 2))
for nm_, arr in (("spf", FIELD), ("spk", keep), ("spe", STRIP), ("sps", SEAM), ("sph", hard.astype(float)), ("spt", torso)):
    at = me.attributes.get(nm_) or me.attributes.new(nm_, 'FLOAT', 'POINT'); at.data.foreach_set("value", arr.astype(np.float32))
print("DESIGN panels verts inside:", int((FIELD > 0).sum()), "keep:", int((keep > 0.5).sum()), "hard:", int(hard.sum()), "strip:", int((STRIP < 0.004).sum()))

