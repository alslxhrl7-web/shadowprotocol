# Shared helpers for ending people (GHOST-7): import, render setup, pose emulation of EndingCinematics.Actor
import bpy, os, math, bmesh
from mathutils import Vector, Quaternion, Matrix

PROJ = "C:/Users/나민재/Documents/user/ShadowProtocol"
SRC = PROJ + "/ArtSource/varco_20261215/people"
WORK = PROJ + "/ArtSource/ending_people_20261215"
CAP = PROJ + "/Captures/ending_people_20261215"
NAMES = ["FamilyA", "FamilyB", "Lawyer", "Paramedic"]
HEIGHT = {"FamilyA": 1.58, "FamilyB": 1.76, "Lawyer": 1.74, "Paramedic": 1.75}


def islands(bm):
    seen = set(); out = []
    for v in bm.verts:
        if v.index in seen: continue
        st = [v]; seen.add(v.index); grp = []
        while st:
            c = st.pop(); grp.append(c)
            for e in c.link_edges:
                w = e.other_vert(c)
                if w.index not in seen: seen.add(w.index); st.append(w)
        out.append(grp)
    return out


def setup_render(res=(900, 1200), samples=32):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    try: sc.eevee.taa_render_samples = samples
    except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.55, 0.57, 0.6, 1); bg.inputs[1].default_value = 0.9
    def sun(name, rot, e):
        l = bpy.data.lights.new(name, "SUN"); l.energy = e; l.angle = math.radians(20)
        o = bpy.data.objects.new(name, l); sc.collection.objects.link(o); o.rotation_euler = rot
    sun("Key", (math.radians(55), 0, math.radians(-35)), 2.6)
    sun("Fill", (math.radians(60), 0, math.radians(120)), 0.9)
    cam = bpy.data.cameras.new("Cam"); co = bpy.data.objects.new("Cam", cam); sc.collection.objects.link(co); sc.camera = co
    # floor
    bpy.ops.mesh.primitive_plane_add(size=12, location=(0, 0, 0))
    fl = bpy.context.object; fl.name = "Floor"
    m = bpy.data.materials.new("FloorM"); m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.42, 0.43, 0.45, 1)
    fl.data.materials.append(m)
    return co


def shoot(cam, target, dist, yaw_deg, pitch_deg, path, lens=50, ortho=None):
    """yaw 0 = camera in front of the character (character faces -Y)"""
    yaw = math.radians(yaw_deg); pit = math.radians(pitch_deg)
    d = Vector((math.sin(yaw) * math.cos(pit), -math.cos(yaw) * math.cos(pit), math.sin(pit)))
    cam.location = Vector(target) + d * dist
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = lens
    if ortho: cam.data.type = "ORTHO"; cam.data.ortho_scale = ortho
    else: cam.data.type = "PERSP"
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


# ---- pose emulation (same math as EndingCinematics.Actor; human dir x right, y up, z forward) ----
def H(v):  # human -> blender world (character faces -Y, right = -X)
    return Vector((-v[0], -v[2], v[1]))


class Poser:
    def __init__(self, arm):
        self.arm = arm
    def reset(self):
        for pb in self.arm.pose.bones:
            pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
        bpy.context.view_layer.update()
    def _rot_world(self, name, q):
        pb = self.arm.pose.bones[name]
        M = self.arm.matrix_world @ pb.matrix
        loc = M.to_translation()
        R = q.to_matrix().to_4x4() @ M.to_3x3().to_4x4()
        R.translation = loc
        pb.matrix = self.arm.matrix_world.inverted() @ R
        bpy.context.view_layer.update()
    def aim(self, bone, child, d):
        pb = self.arm.pose.bones.get(bone); pc = self.arm.pose.bones.get(child)
        if not pb or not pc: return
        mw = self.arm.matrix_world
        cur = (mw @ pc.head) - (mw @ pb.head)
        self._rot_world(bone, cur.rotation_difference(H(d)))
    def lean(self, bone, deg):
        # Unity AngleAxis(deg, root.right) is left-handed: +deg tips forward. Blender right = -X, right-handed -> same axis, opposite sign twice = Quaternion((-1,0,0), -deg)... forward tip = rotation about +X(world) by +deg here
        self._rot_world(bone, Quaternion(Vector((1, 0, 0)), math.radians(deg)))
    def arm_(self, left, upper, fore):
        s = "Left" if left else "Right"; m = -1 if left else 1
        self.aim(s + "Arm", s + "ForeArm", (upper[0] * m, upper[1], upper[2]))
        self.aim(s + "ForeArm", s + "Hand", (fore[0] * m, fore[1], fore[2]))
    def nod(self, deg):
        self.lean("Neck", deg * 0.4); self.lean("Head", deg * 0.6)
    UD = (0.16, -1, 0.02); FD = (0.10, -1, 0.16)
    def stand(self, nod=0):
        self.reset(); self.arm_(True, self.UD, self.FD); self.arm_(False, self.UD, self.FD); self.nod(nod)
    def offer(self, g, nod=0):
        self.reset(); self.arm_(True, self.UD, self.FD)
        L = lambda a, b: tuple(a[i] + (b[i] - a[i]) * g for i in range(3))
        self.arm_(False, L(self.UD, (0.10, -0.72, 0.68)), L(self.FD, (-0.05, -0.12, 1))); self.nod(nod)
    def carry(self, nod=0):
        self.reset(); self.lean("Spine", 10)
        up = (0.12, -1, 0.2); fo = (0, -0.9, 0.45)
        self.arm_(True, up, fo); self.arm_(False, up, fo); self.nod(nod)
    def sit(self, reach=0, nod=0):
        self.reset()
        self.aim("LeftUpLeg", "LeftLeg", (-0.10, -0.10, 1)); self.aim("RightUpLeg", "RightLeg", (0.10, -0.10, 1))
        self.aim("LeftLeg", "LeftFoot", (0, -1, 0.06)); self.aim("RightLeg", "RightFoot", (0, -1, 0.06))
        self.lean("Spine", 6)
        up = (0.18, -1, 0.22)
        a = (-0.12, -0.42, 1); b = (-0.05, 0.05, 1)
        fo = tuple(a[i] + (b[i] - a[i]) * reach for i in range(3))
        self.arm_(True, up, fo); self.arm_(False, up, fo); self.nod(nod)


def curl_fingers(arm, side, deg, thumb=0.4):
    """Curl fingers toward the palm (world-space, independent of bone rolls). Same method as EndingPeople.CurlFingers in C#."""
    pb = arm.pose.bones; mw = arm.matrix_world
    hand = mw @ pb[side + "Hand"].head
    a = (mw @ pb[side + "HandIndex1"].head) - hand; b = (mw @ pb[side + "HandPinky1"].head) - hand
    palm = a.cross(b).normalized() * (-1 if side == "Left" else 1)  # out of the palm
    P = Poser(arm)
    for f in ["Index", "Middle", "Ring", "Pinky", "Thumb"]:
        n = palm.copy()
        for i in (1, 2, 3):
            bone = pb[f"{side}Hand{f}{i}"]
            d = ((mw @ bone.tail) - (mw @ bone.head)).normalized()
            ax = d.cross(n)
            if ax.length < 1e-5: continue
            k = deg * (thumb if f == "Thumb" else 1.0) * (0.85 if i == 1 else 1.0)
            q = Quaternion(ax.normalized(), math.radians(k))
            P._rot_world(bone.name, q)
            n = q @ n
