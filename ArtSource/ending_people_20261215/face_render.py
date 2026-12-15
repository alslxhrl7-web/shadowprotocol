# Close-ups of the finished models (lit): face front / side, collar
import bpy, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ep_lib import *
out = sys.argv[sys.argv.index("--") + 1]
os.makedirs(out, exist_ok=True)
for name in NAMES:
    bpy.ops.wm.open_mainfile(filepath=f"{WORK}/{name}_final.blend")
    cam = setup_render((900, 900), samples=32)
    h = HEIGHT[name]
    shoot(cam, (0, 0, h * 0.9), 0.95, 0, 0, f"{out}/{name}_face.png", lens=85)
    shoot(cam, (0, 0, h * 0.9), 0.95, 50, 5, f"{out}/{name}_face_side.png", lens=85)
    shoot(cam, (0, 0, h * 0.93), 0.9, 0, 60, f"{out}/{name}_headtop.png", lens=85)
