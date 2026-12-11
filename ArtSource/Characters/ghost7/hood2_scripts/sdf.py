# 머리·후드 SDF 설계 → 마칭 사면체 → 부품별 메시(npz)
import numpy as np, sys, time, math
from scipy.spatial import cKDTree
from common import X0, AXY
H = float(sys.argv[1]) if len(sys.argv) > 1 else 0.0016
BOX = np.array([[-0.135, 0.145], [-0.215, 0.205], [1.43, 1.835]])
xs = np.arange(BOX[0,0], BOX[0,1], H); ys = np.arange(BOX[1,0], BOX[1,1], H); zs = np.arange(BOX[2,0], BOX[2,1], H)
X, Y, Z = np.meshgrid(xs, ys, zs, indexing='ij'); X = X.astype(np.float32); Y = Y.astype(np.float32); Z = Z.astype(np.float32)
print("grid", X.shape, X.size)
def ell(c, r):   # 타원체 근사 SDF(경사 보정)
    px, py, pz = (X - c[0]) / r[0], (Y - c[1]) / r[1], (Z - c[2]) / r[2]
    k0 = np.sqrt(px*px + py*py + pz*pz); k1 = np.sqrt((px/r[0])**2 + (py/r[1])**2 + (pz/r[2])**2)
    return (k0 * (k0 - 1.0) / np.maximum(k1, 1e-6)).astype(np.float32)
def cap(a, b, r, sx=1.0, sy=1.0):
    a = np.array(a, np.float32); b = np.array(b, np.float32); ab = b - a
    px, py, pz = X - a[0], Y - a[1], Z - a[2]
    t = np.clip((px*ab[0] + py*ab[1] + pz*ab[2]) / (ab @ ab), 0, 1)
    dx, dy, dz = (px - ab[0]*t) / sx, (py - ab[1]*t) / sy, pz - ab[2]*t
    return np.sqrt(dx*dx + dy*dy + dz*dz) - r
def smin(a, b, k):
    h = np.clip(0.5 + 0.5*(b - a)/k, 0, 1); return b*(1-h) + a*h - k*h*(1-h)
def smax(a, b, k): return -smin(-a, -b, k)
t0 = time.time()
# ---- 몸통 SDF(표본 점 + 법선, 가까운 점 기준 부호)
T = np.load('torso2.npz'); TP, TN, RING = T['P'], T['N'], T['ring']
rr_ = RING[:, :2] - np.array([X0, AXY]); RTH = np.arctan2(rr_[:, 0], -rr_[:, 1]); RRHO = np.hypot(rr_[:, 0], rr_[:, 1]); RZ = RING[:, 2]
o_ = np.argsort(RTH); RTH, RRHO, RZ = RTH[o_], RRHO[o_], RZ[o_]
def ringat(th):
    return (np.interp(th, RTH, RRHO, period=2*np.pi).astype(np.float32), np.interp(th, RTH, RZ, period=2*np.pi).astype(np.float32))
for d_ in range(0, 360, 30):
    r_, z_ = ringat(np.radians(d_)); print('ring', d_, round(float(r_), 3), round(float(z_), 3))
tree = cKDTree(TP)
band = (np.abs(X - X0) < 0.14) & (Z < 1.62)
q = np.stack([X[band], Y[band], Z[band]], 1)
dist, idx = tree.query(q, k=10, workers=-1)
v = q[:, None, :] - TP[idx]; pl = np.einsum('ijk,ijk->ij', v, TN[idx])
wq = 1.0 / (dist + 0.0015); pd = (pl * wq).sum(1) / wq.sum(1)
DT = np.full(X.shape, 1.0, np.float32); DT[band] = np.where(dist[:, 0] < 0.012, pd, np.sign(pd) * dist[:, 0])
print("torso sdf", round(time.time() - t0, 1), "s")
# ---- 머리(발라클라바) + 목
x0 = X0
head = ell((x0, 0.004, 1.688), (0.073, 0.093, 0.090))
head = smin(head, ell((x0, -0.038, 1.628), (0.057, 0.066, 0.064)), 0.022)
head = smin(head, ell((x0, -0.075, 1.583), (0.030, 0.030, 0.024)), 0.014)
PLATES = head - 0.0042        # 얼굴판 바깥면(매끈한 얼굴에서 4.2mm)
neck = cap((x0, 0.014, 1.44), (x0, -0.008, 1.63), 0.052, 1.06, 0.95)
RHO = np.sqrt((X - X0)**2 + (Y - AXY)**2); TH = np.arctan2(X - X0, -(Y - AXY))
neck = cap((x0, 0.014, 1.50), (x0, -0.008, 1.63), 0.052, 1.06, 0.95)
HEADN = smin(head, neck, 0.028)
HEADN = smax(HEADN, 1.585 - Z, 0.002)               # 목 아래는 Blender에서 고리까지 이어 붙임
# ---- 얼굴판(머리 표면 위 4.5mm, 두께 2.8mm), 바이저 홈
def sellipse2(u, v, n): return (np.abs(u)**n + np.abs(v)**n) ** (1.0/n) - 1.0
reg = sellipse2((X - x0) / 0.061, (Z - 1.637) / 0.069, 3.2) * 0.06
reg = smax(reg, Y + 0.030, 0.006)
PLATE = smax(np.abs(head - 0.0045) - 0.0014, reg, 0.0025)
PLATE = np.ones_like(PLATE)    # 얼굴판은 Blender에서 머리 메시로 만든다
zv = 1.664 - 0.010 * np.clip(np.abs(X - x0) / 0.05, 0, 1.2) ** 1.6
groove = np.sqrt(((Z - zv) / 0.0028) ** 2) - 1.0
groove = smax(groove * 0.0028, np.abs(X - x0) - 0.050, 0.003)
PLATE = smax(PLATE, -(groove + 0.0), 0.0012) if False else PLATE   # 홈은 텍스처(노멀)로: 기하 홈은 판을 가르는 위험
# ---- 후드
hood = ell((x0, 0.014, 1.688), (0.090, 0.106, 0.100))
hood = smin(hood, ell((x0, 0.050, 1.728), (0.058, 0.090, 0.066)), 0.035)
hood = smin(hood, ell((x0, -0.050, 1.692), (0.082, 0.080, 0.084)), 0.028)
RR, RZZ = ringat(TH)
sk = np.clip((Z - RZZ) / (1.635 - RZZ), 0, 1); sk = sk * sk * (3 - 2 * sk)
Rsk = (RR + 0.024) * (1 - sk) + 0.094 * sk
skirt = smax(RHO - Rsk, Z - 1.66, 0.02)
skirt = smax(skirt, (RZZ - 0.05) - Z, 0.01)
hood = smin(hood, skirt, 0.030)
# 앞 트임: (x,z) 물방울 모양을 y 방향으로 밀어낸 것(앞쪽만)
up = sellipse2((X - x0) / 0.074, (Z - 1.640) / 0.085, 2.2) * 0.074
vx = np.abs(X - x0); vz = Z - 1.515
tri = np.maximum(vx * 0.83 - vz * 0.56 * 0.83, -vz) * 1.0   # 아래 꼭짓점(목 앞) 쐐기
tri = np.maximum(vx - 0.62 * vz, -vz) * 0.85
OPEN = smin(up, np.maximum(tri, Z - 1.66), 0.022)
OPEN = smax(OPEN, Y - 0.00, 0.03)                 # 뒤쪽은 자르지 않음
tk = 0.0055 + 0.0040 * np.exp(-(np.maximum(OPEN, 0) / 0.007) ** 2)   # 트임 둘레는 말린 단(두꺼움)
HOOD = smax(hood, -(hood + tk), 0.0015)
HOOD = smax(HOOD, -OPEN, 0.0030)
HOOD = smax(HOOD, -(DT - 0.0030), 0.006)            # 몸통 밖에만
HOOD = smax(HOOD, (RZZ - 0.060) - Z, 0.006)          # 아랫단: 고리 높이 기준 매끈한 단
# ---- 칼라(목선 둘레 관): 목선 곡선 표본
from common import zneck
cur = []
for th in np.linspace(0, 2*np.pi, 720, endpoint=False):
    zc = zneck(th); d = np.array([math.sin(th), -math.cos(th), 0.0])
    # 이 높이에서 몸통 표본 중 방향이 맞는 가장 바깥 점
    m = (np.abs(TP[:, 2] - zc) < 0.004)
    PP = TP[m]; rel = PP[:, :2] - np.array([X0, AXY]); ang = np.arctan2(rel[:, 0], -rel[:, 1])
    dd = np.abs((ang - th + np.pi) % (2*np.pi) - np.pi); sel = dd < 0.03
    if sel.sum() == 0: continue
    rr = np.hypot(rel[sel, 0], rel[sel, 1]); rho = rr.min()
    cur.append((X0 + d[0]*rho, AXY + d[1]*rho, zc))
cur = np.array(cur, np.float32)
cur = RING.copy()
# 곡선 매끈하게(반지름 이동평균)
rel = cur[:, :2] - np.array([X0, AXY]); rho = np.hypot(rel[:, 0], rel[:, 1])
ker = np.ones(31) / 31; rho_s = np.convolve(np.concatenate([rho[-15:], rho, rho[:15]]), ker, 'valid')
cur[:, :2] = np.array([X0, AXY]) + rel / rho[:, None] * rho_s[:, None]
dense = np.concatenate([cur + (np.roll(cur, -1, 0) - cur) * f for f in np.linspace(0, 1, 6, endpoint=False)])
ct = cKDTree(dense)
cb = (np.abs(Z - 1.52) < 0.035) & (np.abs(X - X0) < 0.14)
dq, _ = ct.query(np.stack([X[cb], Y[cb], Z[cb]], 1), workers=-1)
COL = np.full(X.shape, 1.0, np.float32); COL[cb] = dq - 0.0085
COL = smax(COL, -(DT + 0.002), 0.003)               # 몸통 안쪽 절반은 버림(표면 위에 얹힘)
print("sdf done", round(time.time() - t0, 1), "s", "collar pts", len(cur), "rho", rho_s.min().round(3), rho_s.max().round(3))
np.save('collar_curve.npy', cur)
# ---- 머리·목 메시에서 몸통 표면과 겹치는 부분 잘라낼 표시(정점 단계에서)
# ---- 마칭 사면체
TETS = np.array([[0,1,3,7],[0,1,5,7],[0,2,3,7],[0,2,6,7],[0,4,5,7],[0,4,6,7]])
OFF = np.array([[0,0,0],[1,0,0],[0,1,0],[1,1,0],[0,0,1],[1,0,1],[0,1,1],[1,1,1]])
def mtet(F, name):
    nx, ny, nz = F.shape
    c = [F[o[0]:nx-1+o[0], o[1]:ny-1+o[1], o[2]:nz-1+o[2]] for o in OFF]
    mn = np.minimum.reduce(c); mx = np.maximum.reduce(c); act = np.argwhere((mn < 0) & (mx > 0))
    del c, mn, mx
    gid = lambda ijk: (ijk[..., 0] * ny + ijk[..., 1]) * nz + ijk[..., 2]
    cor = act[:, None, :] + OFF[None]             # (n,8,3)
    vals = F[cor[..., 0], cor[..., 1], cor[..., 2]]; ids = gid(cor)
    tris = []
    for tt in TETS:
        tv = vals[:, tt]; ti = ids[:, tt]; tc = cor[:, tt]
        inside = tv < 0; cnt = inside.sum(1)
        for case in (1, 3):
            m = cnt == case
            if not m.any(): continue
            lone = np.argmax(inside[m] if case == 1 else ~inside[m], 1)
            others = np.array([[j for j in range(4) if j != l] for l in range(4)])[lone]
            e = np.stack([np.stack([lone, others[:, k]], 1) for k in range(3)], 1)   # (m,3,2)
            tris.append((ti[m][np.arange(m.sum())[:, None, None], e], tv[m][np.arange(m.sum())[:, None, None], e], tc[m][np.arange(m.sum())[:, None, None], e]))
        m = cnt == 2
        if m.any():
            ins = inside[m]; order = np.argsort(~ins, 1, kind='stable'); a_, b_, c_, d_ = (order[:, k] for k in range(4))
            for quad in ((a_, c_, a_, d_, b_, d_), (a_, c_, b_, d_, b_, c_)):
                e = np.stack([np.stack([quad[0], quad[1]], 1), np.stack([quad[2], quad[3]], 1), np.stack([quad[4], quad[5]], 1)], 1)
                r_ = np.arange(m.sum())[:, None, None]
                tris.append((ti[m][r_, e], tv[m][r_, e], tc[m][r_, e]))
    I = np.concatenate([t[0] for t in tris]); V = np.concatenate([t[1] for t in tris]); C = np.concatenate([t[2] for t in tris])
    key = np.sort(I, 2); key = key[..., 0].astype(np.int64) * (nx*ny*nz) + key[..., 1]
    uk, inv = np.unique(key.ravel(), return_inverse=True)
    w = V[..., 0] / (V[..., 0] - V[..., 1])
    P = C[..., 0, :] + (C[..., 1, :] - C[..., 0, :]) * w[..., None]
    P = P * H + BOX[:, 0]
    verts = np.zeros((len(uk), 3)); verts[inv] = P.reshape(-1, 3)
    faces = inv.reshape(-1, 3); faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 0] != faces[:, 2])]
    print("MT", name, "verts", len(verts), "tris", len(faces))
    return verts.astype(np.float32), faces.astype(np.int32)
out = {}
PLATES = head - 0.0055
for name, F in (("hood", HOOD), ("headneck", HEADN), ("collar", COL), ("platesurf", smax(PLATES, -Y - 0.25, 0.001))):
    v_, f_ = mtet(F, name); out[name + "_v"] = v_; out[name + "_f"] = f_
# 머리·목: 몸통 표면 그 자체인 부분(목이 아닌 곳) 표시
vv = out["headneck_v"]; d, i = tree.query(vv, workers=-1)
from_neck = np.array([0.0])
out["headneck_onTorso"] = (d < 0.0018).astype(np.uint8)
np.savez('parts.npz', **out)
print("total", round(time.time() - t0, 1), "s")
