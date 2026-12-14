# -*- coding: utf-8 -*-
"""Shared layout for the GHOST-7 puzzle props (used by both the Blender build
script and the CPython texture painter).

Authoring space "V" (viewer space): x = right as seen from the front,
y = up, z = toward the viewer.  Metres.
    Blender = ( Vx, -Vz, Vy)
    Unity   = (-Vx,  Vy, Vz)      (front = Unity +Z)
Atlas rects are (x, y, w, h) in pixels, top-left origin, at final resolution.
"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, '..', '..'))
EXPORT_DIR = os.path.join(PROJECT, 'Assets', 'ShadowProtocol', 'Models', 'Puzzle')
TEX_DIR = os.path.join(EXPORT_DIR, 'Textures')
RENDER_DIR = os.path.join(HERE, 'renders')

MODELS = ['puzzle_keypad', 'puzzle_breaker', 'puzzle_note_paper',
          'puzzle_note_clipboard', 'puzzle_whiteboard']

SIZE = {'puzzle_keypad': 1024, 'puzzle_breaker': 1024, 'puzzle_note_paper': 1024,
        'puzzle_note_clipboard': 1024, 'puzzle_whiteboard': 2048}

# global front projection: V-space bounds mapped onto RECT['FRONT']
FRONT = {
    'puzzle_keypad':         dict(x0=-0.16,  x1=0.16,  y0=-0.23, y1=0.23,  ppm=2000),
    'puzzle_breaker':        dict(x0=-0.275, x1=0.275, y0=-0.375, y1=0.375, ppm=1000),
    'puzzle_note_paper':     dict(x0=-0.075, x1=0.075, y0=-0.10, y1=0.112, ppm=4500),
    'puzzle_note_clipboard': dict(x0=-0.115, x1=0.115, y0=-0.16, y1=0.17,  ppm=3000),
    'puzzle_whiteboard':     dict(x0=-0.60,  x1=0.60,  y0=-0.40, y1=0.40,  ppm=1600),
}

RECT = {
    'puzzle_keypad': {
        'FRONT': (8, 8, 640, 920),
        'SIDE_HOUSING': (664, 8, 48, 920),
        'BTN': (728, 8, 128, 128),
        'BTN_SIDE': (872, 8, 128, 32),
        'KEY_SIDE': (728, 152, 128, 32),
        'PLATE_SIDE': (728, 200, 272, 32),
        'SCREW': (728, 248, 64, 64),
    },
    'puzzle_breaker': {
        'FRONT': (8, 8, 550, 750),
        'DOOR_IN': (566, 8, 380, 518),
        'DOOR_OUT': (566, 534, 330, 450),
        'DOOR_EDGE': (904, 534, 40, 450),
        'SWITCH': (8, 774, 182, 234),
        'LEVER': (198, 774, 64, 64),
        'SWITCH_SIDE': (198, 846, 64, 64),
        'CAB_SIDE': (270, 774, 280, 40),
        'INNER_WALL': (270, 822, 280, 32),
        'CONDUIT': (270, 862, 280, 48),
        'HINGE': (270, 918, 64, 64),
        'LATCH': (342, 918, 96, 96),
    },
    'puzzle_note_paper': {
        'FRONT': (8, 8, 675, 954),
        'BACK': (700, 8, 128, 128),
        'TAG': (700, 152, 300, 48),
    },
    'puzzle_note_clipboard': {
        'FRONT': (8, 8, 690, 990),
        'BACK': (706, 8, 150, 210),
        'BOARD_EDGE': (864, 8, 24, 400),
        'PAPER_UNDER': (706, 226, 150, 200),
        'CLIP': (706, 434, 300, 150),
        'TAG': (706, 600, 300, 48),
    },
    'puzzle_whiteboard': {
        'FRONT': (16, 16, 1920, 1280),
        'FRAME_SIDE': (16, 1312, 1200, 40),
        'TRAY': (16, 1368, 800, 160),
        'MARKER_A': (832, 1368, 416, 64),
        'MARKER_B': (832, 1440, 416, 64),
        'ERASER_TOP': (1264, 1368, 352, 160),
        'ERASER_SIDE': (1264, 1536, 352, 64),
        'CAP_SIDE': (832, 1512, 256, 48),
        'TAG': (16, 1544, 256, 256),
    },
}
for _m in MODELS:
    RECT[_m]['FULL'] = (0, 0, SIZE[_m], SIZE[_m])

# ---- keypad layout (V space) ----
KP_SCREEN = (-0.122, 0.122, 0.068, 0.172)          # recess floor x0,x1,y0,y1
KP_SCREEN_Z = 0.0205
KP_BTN = [(0.09 - 0.06 * i, -0.02) for i in range(4)]   # Color0..3 (Unity x = -0.09 + 0.06 i)
KP_BTN_HALF = 0.0225
KP_KEYS = [(-0.099 + 0.054 * c, -0.076 - 0.036 * r) for r in range(4) for c in range(3)]
KP_KEY_HALF = (0.022, 0.0135)
KP_KEY_LEGEND = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '*', '0', '#']
KP_READER_L = (0.073, 0.094, -0.1925, -0.0675)
KP_READER_R = (0.100, 0.123, -0.1925, -0.0675)
KP_LEDS = [(0.100, 0.045), (0.118, 0.045)]
KP_SCREWS = [(sx * 0.133, sy * 0.203) for sx in (-1, 1) for sy in (-1, 1)]

# ---- breaker layout (V space) ----
BR_SW = [(0.15 - (i % 3) * 0.15, 0.15 - (i // 3) * 0.15) for i in range(9)]  # Unity x = -0.15 + (i%3)*0.15
BR_SW_HALF = (0.035, 0.045)
BR_LAMP = (-0.20, 0.32)       # Unity (+0.20, 0.32)
BR_HINGE = (-0.275, 0.0, 0.056)
BR_DOOR_DEG = 100.0
BR_CONDUIT_X = (-0.13, 0.08)

# ---- notes: blank areas kept free for the Unity number text (V space centre, size) ----
BLANK = {
    'puzzle_note_paper': ((0.0, -0.03), (0.10, 0.055)),
    'puzzle_note_clipboard': ((0.0, -0.03), (0.12, 0.07)),
    'puzzle_whiteboard': ((0.0, -0.02), (0.30, 0.20)),
}
