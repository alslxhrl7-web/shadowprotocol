# 공용: 자세 걸기(월드 축 회전), 시험 자세 목록
import bpy, math
from mathutils import Vector, Matrix, Quaternion
FWD, UP, BACK, DOWN, OUT_L = Vector((0,-1,0)), Vector((0,0,1)), Vector((0,1,0)), Vector((0,0,-1)), Vector((1,0,0))
class Rig:
    def __init__(s, arm): s.arm = arm; s.PB = arm.pose.bones
    def upd(s): bpy.context.view_layer.update()
    def wpos(s, n, tail=False):
        pb = s.PB[n]; return s.arm.matrix_world @ (pb.tail if tail else pb.head)
    def child(s, n):
        b = s.arm.data.bones[n]; kids = list(b.children)
        if not kids: return None
        pref = [k for k in kids if "Middle1" in k.name or k.name.endswith(("ForeArm","Hand","Leg","Foot","Head","Arm"))]
        return (pref or kids)[0].name
    def end(s, n):
        c = s.child(n); return s.wpos(c) if c else s.wpos(n, True)
    def wdir(s, n): return (s.end(n) - s.wpos(n)).normalized()
    def rot(s, n, axis, deg):
        s.upd(); pb = s.PB[n]; h = s.wpos(n)
        R = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, Vector(axis).normalized()) @ Matrix.Translation(-h)
        Mw = s.arm.matrix_world @ pb.matrix
        pb.matrix = s.arm.matrix_world.inverted() @ R @ Mw
        s.upd()
    def bend(s, n, target, deg):
        ax = s.wdir(n).cross(Vector(target))
        if ax.length > 1e-6: s.rot(n, ax, deg)
    def twist(s, n, deg): s.rot(n, s.wdir(n), deg)
    def reset(s):
        for pb in s.PB:
            pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = Quaternion(); pb.location = Vector(); pb.scale = Vector((1,1,1))
        s.upd()
def mir(v, side): return Vector((v.x * (1 if side == "Left" else -1), v.y, v.z))
# (이름, 관절(부모,자식), 함수(rig, 옆, t=0..1 비율))  — 쉼 자세는 T자
def P_arm_down(r, S, t=1): r.bend(S+"Arm", DOWN, 72*t)
def P_arm_up(r, S, t=1): r.bend(S+"Arm", UP, 70*t)
def P_arm_fwd(r, S, t=1): r.bend(S+"Arm", DOWN, 72); r.bend(S+"Arm", FWD, 95*t)
def P_elbow(r, S, t=1): r.bend(S+"Arm", DOWN, 72); r.bend(S+"ForeArm", FWD, 135*t)
def P_knee(r, S, t=1): r.bend(S+"Leg", BACK, 135*t)
def P_hip(r, S, t=1): r.bend(S+"UpLeg", FWD, 105*t)
def P_neck(r, S, t=1): r.twist("Neck", (25 if S=="Left" else -25)*t); r.twist("Head", (40 if S=="Left" else -40)*t)
TESTS = [
 ("arm_down", ("Shoulder","Arm"), P_arm_down, "Arm",     Vector((0.75,-0.85,0.1))),
 ("arm_up",   ("Shoulder","Arm"), P_arm_up,   "Arm",     Vector((0.7,-0.9,0.1))),
 ("arm_fwd",  ("Shoulder","Arm"), P_arm_fwd,  "Arm",     Vector((0.9,-0.6,0.2))),
 ("elbow",    ("Arm","ForeArm"),  P_elbow,    "ForeArm", Vector((0.8,-0.5,0.1))),
 ("knee",     ("UpLeg","Leg"),    P_knee,     "Leg",     Vector((1.0,-0.4,0.1))),
 ("hip",      ("Hips@","UpLeg"),  P_hip,      "UpLeg",   Vector((1.0,-0.7,0.0))),
 ("neck",     ("Neck@","Head@"),  P_neck,     "Head@",   Vector((0.45,-0.75,0.0))),
]
def bn(name, S): return name[:-1] if name.endswith("@") else S + name
