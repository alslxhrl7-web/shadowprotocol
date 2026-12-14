# -*- coding: utf-8 -*-
"""Contact sheet of the preview renders.   python -I pp_sheet.py <out.jpg>"""
import os, sys
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pp_common as C
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(C.RENDER_DIR, 'sheet.jpg')
cell = 640
names = {'puzzle_keypad': '보안 키패드', 'puzzle_breaker': '배전반', 'puzzle_note_paper': '메모지',
         'puzzle_note_clipboard': '클립보드', 'puzzle_whiteboard': '화이트보드'}
views = ['앞', '3/4', '가까이']
f = ImageFont.truetype('C:/Windows/Fonts/malgunbd.ttf', 26)
sheet = Image.new('RGB', (cell * 3, cell * len(C.MODELS)), (20, 20, 22))
d = ImageDraw.Draw(sheet)
for r, m in enumerate(C.MODELS):
    for c in range(3):
        p = os.path.join(C.RENDER_DIR, '%s_%d.png' % (m, c))
        if os.path.exists(p):
            sheet.paste(Image.open(p).convert('RGB').resize((cell, cell), Image.LANCZOS), (c * cell, r * cell))
        d.text((c * cell + 12, r * cell + 8), '%s · %s' % (names[m], views[c]), fill=(255, 255, 255), font=f, stroke_width=3, stroke_fill=(0, 0, 0))
sheet.save(out, quality=90)
print('sheet', out)
