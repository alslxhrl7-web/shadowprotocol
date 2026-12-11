# 공간 함수로 목·후드 웨이트 다시 정하기(가까운 층은 같은 웨이트 → 서로 뚫지 않음)
# 입력: rest, W0, OPTS(p=ax,ayf,ayb,az,b,dz) / 출력: W1
from mathutils.kdtree import KDTree
P = dict(ax=0.15, ayf=0.15, ayb=0.17, az=0.13, b=0.55, dz=0.0, sym=1)
for o in OPTS:
    if o.startswith("p="):
        for kv in o[2:].split(","):
            k, v = kv.split(":"); P[k] = float(v)
CHAIN = ("Spine1", "Spine2", "Neck", "Head", "LeftShoulder", "RightShoulder")
TORSO = ("Spine1", "Spine2", "LeftShoulder", "RightShoulder")
hv = [i for i, w in enumerate(W0) if w.get("Head", 0) > 0.95 and rest[i].z > 1.62]
cx = sum(rest[i].x for i in hv) / len(hv); cy = sum(rest[i].y for i in hv) / len(hv); cz = sum(rest[i].z for i in hv) / len(hv) + P["dz"]
print("HEADC", round(cx,3), round(cy,3), round(cz,3))
def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a))); return t * t * (3 - 2 * t)
def hval(p):
    dx = (p.x - cx) / P["ax"]; dy = (p.y - cy) / (P["ayf"] if p.y < cy else P["ayb"]); dz = min(0.0, p.z - cz) / P["az"]
    d = (dx*dx + dy*dy + dz*dz) ** 0.5
    return 1.0 - smooth(1.0, 1.0 + P["b"], d)
kd = KDTree(len(rest))
for i, c in enumerate(rest): kd.insert(c, i)
kd.balance()
def mirror_torso(i):
    p = rest[i]; m = Vector((-p.x, p.y, p.z)); _, j, dist = kd.find(m)
    a_ = {k: W0[i].get(k, 0) for k in TORSO}
    if dist > 0.012 or not P["sym"]: return a_
    b_ = {k: W0[j].get(k, 0) for k in TORSO}
    sw = {"LeftShoulder": "RightShoulder", "RightShoulder": "LeftShoulder"}
    return {k: 0.5 * (a_[k] + b_[sw.get(k, k)]) for k in TORSO}
W1 = []; changed = 0; hmin_top = 1.0
for i, w in enumerate(W0):
    p = rest[i]; T = sum(w.get(k, 0) for k in CHAIN)
    if T < 1e-4 or p.z < 1.36: W1.append(w); continue
    h = hval(p)
    if w.get("Head", 0) > 0.98 and p.z > cz: hmin_top = min(hmin_top, h)
    head = h * smooth(0.2, 1.0, h); neck = h - head; tor = 1.0 - h
    tw = mirror_torso(i); ts = sum(tw.values())
    if ts < 1e-4: tw = {"Spine2": 1.0}; ts = 1.0
    nw = {k: x for k, x in w.items() if k not in CHAIN}
    for k, x in tw.items():
        if x > 0: nw[k] = T * tor * x / ts
    nw["Neck"] = T * neck; nw["Head"] = T * head
    nw = {k: x for k, x in nw.items() if x > 1e-4}; s = sum(nw.values()); nw = {k: x / s for k, x in nw.items()}
    W1.append(nw); changed += 1
print("HFIX", P, "changed", changed, "hmin_top", round(hmin_top, 3))
