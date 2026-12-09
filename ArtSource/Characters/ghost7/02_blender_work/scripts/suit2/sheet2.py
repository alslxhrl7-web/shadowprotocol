import sys
from PIL import Image
d=sys.argv[1]; names=['front','q34','back','torso','leg','arm']
W,H=420,560; im=Image.new('RGB',(W*3,H*2))
for i,n in enumerate(names):
    try: im.paste(Image.open(f'{d}/{n}.png').convert('RGB').resize((W,H)),((i%3)*W,(i//3)*H))
    except FileNotFoundError: pass
im.save(f'{d}_sheet.jpg',quality=88)
