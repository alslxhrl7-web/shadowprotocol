# Render pose tests using the same pose math as EndingCinematics.Actor.
# usage: blender -b --factory-startup --python pose_render.py -- <suffix: base|final> <outdir> [names...]
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
args = sys.argv[sys.argv.index("--") + 1:]
suffix, outdir = args[0], args[1]
names = args[2:] or NAMES
os.makedirs(outdir, exist_ok=True)

def curl(arm, side, deg):
    pb = arm.pose.bones; mw = arm.matrix_world
    hand = mw @ pb[side + "Hand"].head
    a = (mw @ pb[side + "HandIndex1"].head) - hand; b = (mw @ pb[side + "HandPinky1"].head) - hand
    n = a.cross(b).normalized() * (-1 if side == "Left" else 1)  # out of the palm
    P = Poser(arm)
    for f in ["Index", "Middle", "Ring", "Pinky", "Thumb"]:
        for i in (1, 2, 3):
            bone = pb[f"{side}Hand{f}{i}"]
            d = ((mw @ bone.tail) - (mw @ bone.head)).normalized()
            ax = d.cross(n)
            if ax.length < 1e-5: continue
            k = deg * (0.45 if f == "Thumb" else 1.0) * (0.8 if i == 1 else 1.0)
            P._rot_world(bone.name, Quaternion(ax.normalized(), math.radians(k)))
            n = Quaternion(ax.normalized(), math.radians(k)) @ n

for name in names:
    bpy.ops.wm.open_mainfile(filepath=(f"{suffix}/{name}_final.blend" if "/" in suffix else f"{WORK}/{name}_{suffix}.blend"))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    h = HEIGHT[name]
    cam = setup_render((750, 1000), samples=16)
    P = Poser(arm)
    rest_ankle = min((arm.matrix_world @ arm.pose.bones[s + "Foot"].head).z for s in ("Left", "Right"))
    bench = None
    def ground():
        arm.location.z = 0; bpy.context.view_layer.update()
        z = min((arm.matrix_world @ arm.pose.bones[s + "Foot"].head).z for s in ("Left", "Right"))
        arm.location.z = rest_ankle - z; bpy.context.view_layer.update()
    def shots(tag, views, tz=0.54, dist=3.3):
        for vn, yaw, pitch in views:
            shoot(cam, (0, -0.1, tz * h), dist * h / 1.75, yaw, pitch, f"{outdir}/{name}_{tag}_{vn}.png")
    P.stand(0); ground(); shots("stand", [("front", 0, 4), ("q", 35, 8), ("back", 180, 4)])
    P.sit(0, 8); ground()
    hz = (arm.matrix_world @ arm.pose.bones["Hips"].head).z
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0.12, (hz - 0.11 * h / 1.75) / 2)); bench = bpy.context.object
    bench.scale = (1.3, 0.46, hz - 0.11 * h / 1.75); bench.data.materials.append(bpy.data.materials["FloorM"])
    shots("sit", [("q", 35, 10), ("side", 90, 5), ("front", 0, 10), ("backq", 145, 15)], tz=0.42, dist=2.9)
    P.sit(1, 0); ground(); shots("sitreach", [("q", 35, 10)], tz=0.42, dist=2.9)
    bpy.data.objects.remove(bench)
    P.offer(1.0, 12); ground(); shots("offer", [("q", -35, 8), ("side", -90, 4), ("backq", -145, 12)])
    P.carry(16); curl(arm, "Left", 62); curl(arm, "Right", 62); ground()
    shots("carry", [("q", 35, 8), ("side", 90, 4), ("backq", 145, 12), ("front", 0, 4)])
    # hand close-up in the carry pose
    hp = arm.matrix_world @ arm.pose.bones["LeftHandMiddle1"].head
    bpy.context.scene.render.resolution_x = 800; bpy.context.scene.render.resolution_y = 800
    shoot(cam, hp, 0.45, 60, 15, f"{outdir}/{name}_carry_hand.png", lens=70)
    P.reset(); arm.location.z = 0
