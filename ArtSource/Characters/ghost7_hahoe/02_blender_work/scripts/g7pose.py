# 게임 자세 기록(CSV) → Blender 뼈대 자세. 2026-12-22 도포 2단계
# 변환: Unity 모델 공간 → Armature 노드 공간(-90° X) → 손 방향 뒤집기(x → -x, 사원수 (x,-y,-z,w)) = Blender 뼈대 공간
import csv, math, numpy as np
from mathutils import Matrix, Quaternion, Vector

def qmul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz)
def qinv(a): return (-a[0], -a[1], -a[2], a[3])
def qrot(q, v):
    p = qmul(qmul(q, (v[0], v[1], v[2], 0.0)), qinv(q)); return np.array(p[:3])

def load_csv(path):
    """표본 목록: dict(sample, t, state, crouch, speed, vy, bones={name: (mp, mq)})"""
    S = {}
    with open(path, encoding="utf-8-sig") as f:
        for r in csv.DictReader(f):
            k = int(r["sample"])
            if k not in S:
                S[k] = dict(sample=k, t=float(r["t"]), state=r["state"], crouch=float(r["crouch"]), speed=float(r["speed"]), vy=float(r["vy"]),
                            drag=r["dragging"] == "1", tk=r["clipTakedown"] == "1", bones={})
            S[k]["bones"][r["bone"]] = (np.array([float(r["mpx"]), float(r["mpy"]), float(r["mpz"])]),
                                        (float(r["mqx"]), float(r["mqy"]), float(r["mqz"]), float(r["mqw"])))
    return [S[k] for k in sorted(S)]

def to_blender(smp, name):
    """뼈 하나의 Blender 뼈대 공간 4x4 행렬"""
    pA, qA = smp["bones"]["Armature"]; p, q = smp["bones"][name]
    iA = qinv(qA)
    lp = qrot(iA, p - pA); lq = qmul(iA, q)                       # Armature 노드 공간(Unity 손 방향)
    bp = Vector((-lp[0], lp[1], lp[2])); bq = Quaternion((lq[3], lq[0], -lq[1], -lq[2]))
    M = bq.to_matrix().to_4x4(); M.translation = bp
    return M

def apply_sample(arm, smp):
    import bpy
    if arm.animation_data: arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    order = []
    def walk(b):
        order.append(b)
        for c in b.children: walk(c)
    for b in arm.data.bones:
        if b.parent is None: walk(b)
    miss = []
    for b in order:
        if b.name not in smp["bones"]: miss.append(b.name); continue
        pb = arm.pose.bones[b.name]; pb.matrix = to_blender(smp, b.name); bpy.context.view_layer.update()
    return miss

def thigh_angles(get):
    """get(name) -> (head, tail) Blender 뼈대 공간. 허벅지가 아래(-Z)에서 벌어진 각도(도)와 앞쪽 성분"""
    out = {}
    for side in ("Left", "Right"):
        h = np.array(get(side + "UpLeg")[0]); k = np.array(get(side + "Leg")[0]); d = k - h; d /= np.linalg.norm(d)
        out[side] = math.degrees(math.acos(max(-1.0, min(1.0, -d[2])))); out[side + "_fwd"] = float(-d[1])
    return out
