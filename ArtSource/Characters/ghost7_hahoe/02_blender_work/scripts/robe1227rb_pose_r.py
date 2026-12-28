import bpy, sys, os, numpy as np
S_ = "C:/Users/나민재/Documents/user/ShadowProtocol/ArtSource/Characters/ghost7_hahoe/02_blender_work/scripts"; sys.path.insert(0, S_); sys.path.insert(0, r"D:/Temp/claude/s/295217321348/scratchpad/kr10/rb")
import rlib, g7lib_1226 as g, g7pose as gp
A = sys.argv[sys.argv.index("--") + 1:]; FBX, OUT, TAG = A[:3]
arm, body, hilt = g.load(FBX); S = g.samples(); ks = sorted(S)
def pick(f, i=0.5):
    c = [k for k in ks if f(S[k])]; return c[int(len(c) * i)] if c else None
P = {"stand": pick(lambda s: s["state"] == "stand" and s["speed"] < 0.05 and s["crouch"] < 0.1), "walk": pick(lambda s: s["crouch"] < 0.1 and 1.5 < s["speed"] < 3.2, 0.4), "run": pick(lambda s: s["crouch"] < 0.1 and s["speed"] > 4.5, 0.4),
     "crouchwalk": pick(lambda s: s["crouch"] > 0.9 and s["speed"] > 0.5, 0.4), "sit": pick(lambda s: s["crouch"] > 0.9 and s["speed"] < 0.05), "stabA": pick(lambda s: s["tk"], 0.3), "stabB": pick(lambda s: s["tk"], 0.6), "stabC": pick(lambda s: s["tk"], 0.9)}
print("##POSES", P, "tk samples", sum(1 for k in ks if S[k]["tk"]))
sc, cam = rlib.scene((640, 640)); rlib.tex_mats()
for nm, k in P.items():
    if k is None: continue
    gp.apply_sample(arm, S[k]); bpy.context.view_layer.update()
    bh = lambda n: np.array(arm.matrix_world @ arm.pose.bones[n].head)
    ch = bh("Spine2") if "Spine2" in arm.pose.bones else bh("Spine"); el = bh("LeftForeArm"); er = bh("RightForeArm")
    rlib.shot(cam, ch, 25, 8, 2.0, f"{OUT}/{TAG}_{nm}_front.png", 60); rlib.shot(cam, ch, 205, 12, 2.0, f"{OUT}/{TAG}_{nm}_back.png", 60)
    rlib.shot(cam, el, 60, 5, 0.9, f"{OUT}/{TAG}_{nm}_armL.png", 70); rlib.shot(cam, er, -60, 5, 0.9, f"{OUT}/{TAG}_{nm}_armR.png", 70)
