import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
args = sys.argv[sys.argv.index("--") + 1:]
suffix, outdir = args[0], args[1]
os.makedirs(outdir, exist_ok=True)
for name in NAMES:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_{suffix}.blend")
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    cam = setup_render((700, 700), samples=16)
    bpy.data.objects["Floor"].hide_render = True
    P = Poser(arm); P.reset()
    for deg in (25, 60):
        P.reset(); curl_fingers(arm, "Left", deg)
        hp = arm.matrix_world @ arm.pose.bones["LeftHandMiddle1"].head
        shoot(cam, hp, 0.42, 20, 35, f"{outdir}/{name}_hand{deg}_top.png", lens=70)
        shoot(cam, hp, 0.42, 20, -40, f"{outdir}/{name}_hand{deg}_bot.png", lens=70)
