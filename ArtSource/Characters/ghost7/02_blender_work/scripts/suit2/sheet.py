import sys
from PIL import Image
d=sys.argv[1]; names=['arm_down','arm_up','arm_fwd','elbow','knee','hip','neck','full_front','full_back']
S=440; im=Image.new('RGB',(S*3,S*3))
for i,n in enumerate(names):
    try: im.paste(Image.open(f'{d}/{n}.png').convert('RGB').resize((S,S)),((i%3)*S,(i//3)*S))
    except FileNotFoundError: pass
im.save(f'{d}_sheet.jpg',quality=88)
