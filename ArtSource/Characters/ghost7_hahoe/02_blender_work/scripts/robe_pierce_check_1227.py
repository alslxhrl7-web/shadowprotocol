# 2026-12-27 「자락 박힘」 점검: 게임 자세 기록(서기 · 걷기 · 달리기 · 웅크려 걷기 · 앉기)으로 몸을 움직여, 도포 천(쪽빛 면)이 다리 · 팔 · 몸 안으로 들어간 곳을 센다.
# 방법(robe_clean.penetration과 같다): 몸(천이 아닌 정점)에서 살 안쪽으로 6cm 선을 쏴 천 면을 만나면 「천이 몸 속에 있다 = 몸이 천을 뚫고 나왔다」.
# 사용: blender -b --factory-startup -P robe_pierce_check_1227.py -- 모델.fbx 이름 [render]
import bpy, sys, os, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
A = sys.argv[sys.argv.index("--") + 1:]; src, tag = A[:2]
import g7lib_1226 as g, g7pose as gp; rc = g.rc
OUT = os.environ.get("G7_OUT", HERE + "/out/"); g.OUT = OUT
arm, body, hilt = g.load(src); mesh = rc.Mesh(body); me = body.data
tex = os.environ.get("G7_TEX", os.path.join(os.path.dirname(src), "Textures", "ghost7_base_color.png"))
img = bpy.data.images.load(tex); px = np.array(img.pixels[:], np.float32).reshape(img.size[1], img.size[0], 4)
fc = rc.face_colors(mesh, px); r_, g_, b_ = fc[:, 0], fc[:, 1], fc[:, 2]
blue = (b_ > r_ * 1.25) & (b_ > g_ * 1.05) & (b_ > 0.04) & (b_ < 0.6) & (np.array([p.material_index for p in me.polygons]) == 0)
W = np.array(body.matrix_world); X0 = mesh.PW @ W[:3, :3].T + W[:3, 3]
# 아래팔 보호대의 푸른 발광 줄무늬 · 정강이 발광은 천이 아니다: 천 = 허리 위는 팔꿈치 안쪽까지, 아래는 무릎 위 자락
cb = np.zeros(mesh.nW); cnt = np.zeros(mesh.nW)
for fi, p in enumerate(mesh.wpolys): np.add.at(cb, p, float(blue[fi])); np.add.at(cnt, p, 1)
cloth_v = (cb / np.maximum(cnt, 1) > 0.5) & (np.abs(X0[:, 0]) < 0.50) & (X0[:, 2] > 0.58)
cloth_f = np.array([blue[fi] and cloth_v[p].all() for fi, p in enumerate(mesh.wpolys)])
m0 = np.ones(mesh.nW, bool)
for fi, p in enumerate(mesh.wpolys):
    if me.polygons[fi].material_index != 0: m0[p] = False
touch = np.zeros(mesh.nW, bool)
for fi, p in enumerate(mesh.wpolys):
    if cloth_f[fi]: touch[p] = True
bodyv = m0 & ~touch
# 몸통 · 위팔은 옷과 같은 겉면(어깨 판 · 허리띠 · 동정이 옷 위에 그려져 있음)이라 재지 않는다(첫 시험에서 서 있을 때도 수백 점이 잡혔다 = 거짓 양성).
# 재는 곳: 다리(허리 아래) ↔ 자락, 아래팔 · 손(팔꿈치 바깥) ↔ 자락 · 소매 끝
region = np.where(X0[:, 2] < 0.93, 0, np.where(np.abs(X0[:, 0]) > 0.50, 1, 2)); RN = ["다리", "아래팔·손", "(안 잼)"]
bodyv &= region < 2; DEPTH = 0.03
S = g.samples(); ks = sorted(S)
def pick(f, n):
    c = [k for k in ks if f(S[k])]; return c[::max(1, len(c) // n)][:n]
sets = {"서기": pick(lambda s: s["state"] == "stand" and s["speed"] < 0.05 and s["crouch"] < 0.1, 3),
        "걷기": pick(lambda s: s["crouch"] < 0.1 and 1.5 < s["speed"] < 3.2, 6),
        "달리기": pick(lambda s: s["crouch"] < 0.1 and s["speed"] > 4.5, 6),
        "웅크려 걷기": pick(lambda s: s["crouch"] > 0.9 and s["speed"] > 0.5, 6),
        "앉기": pick(lambda s: s["crouch"] > 0.9 and s["speed"] < 0.05, 3)}
print("STATES", sorted(set(S[k]["state"] for k in ks)), {n: len(v) for n, v in sets.items()})
tris = [tuple(int(x) for x in t) for t, fi in zip(mesh.tris, mesh.tri_face) if cloth_f[fi]]
bidx = np.nonzero(bodyv)[0]
tot = {}
for name, kk in sets.items():
    n = np.zeros(3, int); worst = np.zeros(3); where = {}
    for k in kk:
        gp.apply_sample(arm, S[k]); bpy.context.view_layer.update()
        P = g.posed(body)[mesh.first]; Nd = mesh.normals(P)
        bvh = BVHTree.FromPolygons([Vector(p) for p in P], tris)
        for v in bidx:
            o = Vector(P[v]); d = Vector(-Nd[v]); hit = bvh.ray_cast(o + d * 0.002, d, DEPTH)
            if hit[0] is not None:
                n[region[v]] += 1; worst[region[v]] = max(worst[region[v]], hit[3] + 0.002)
                c = X0[list(tris[hit[2]])].mean(0)   # 맞은 천 면의 기본 자세 자리
                part = ("소매" if abs(c[0]) > 0.25 and c[2] > 1.15 else "윗옷" if c[2] > 0.97 else ("옆" if abs(c[0]) > 0.17 else "앞" if c[1] < 0 else "뒤") + "자락 " + ("위" if c[2] > 0.85 else "가운데" if c[2] > 0.72 else "아랫단"))
                bz = X0[v, 2]; bp = RN[region[v]] + ("(허벅지 위)" if region[v] == 0 and bz > 0.80 else "(허벅지 아래·무릎)" if region[v] == 0 and bz > 0.50 else "(정강이)" if region[v] == 0 else "")
                where[(bp, part)] = where.get((bp, part), 0) + 1
    tot[name] = (n / max(1, len(kk)), worst)
    if "where" in A: print("   " + ", ".join("%s↔%s %.0f" % (a, b, c / len(kk)) for (a, b), c in sorted(where.items(), key=lambda t: -t[1])[:7]))
    print("PIERCE %s %-6s 표본 %d | " % (tag, name, len(kk)) + " · ".join("%s %.0f점 최대 %.1fcm" % (RN[i], n[i] / max(1, len(kk)), worst[i] * 100) for i in range(2)))
if "render" in A:
    ks2 = [sets[n][len(sets[n]) // 2] for n in ("서기", "걷기", "달리기", "웅크려 걷기", "앉기") if sets[n]]
    g.gsheet(arm, [body] + ([hilt] if hilt else []), "pierce_" + tag, ks2, azs=(0, 90, 180, 270))
