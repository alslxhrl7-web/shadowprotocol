# -*- coding: utf-8 -*-
"""Small procedural PBR painter (numpy / OpenCV / PIL) used by pp_textures.py.
Everything is deterministic (fixed seeds)."""
import os, math
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage
import pp_common as C

SS = 2
FONTS = 'C:/Windows/Fonts/'
F_KR = FONTS + 'malgunbd.ttf'
F_KR_R = FONTS + 'malgun.ttf'
F_EN = FONTS + 'bahnschrift.ttf'
F_ENB = FONTS + 'arialbd.ttf'
_fc = {}


def font(path, px):
    k = (path, int(px))
    if k not in _fc:
        _fc[k] = ImageFont.truetype(path, max(int(px), 4))
    return _fc[k]


def A(im):
    return np.asarray(im, np.float32) / 255.0


def blur(m, px):
    return cv2.GaussianBlur(m, (0, 0), max(px, 0.3))


def edge(m, px):
    d = cv2.distanceTransform((m > 0.5).astype(np.uint8), cv2.DIST_L2, 3)
    return np.clip(d / max(px, 1e-3), 0, 1)


def outer(m, px):
    return np.clip(blur(m, px) * 2, 0, 1) * (1 - np.clip(m, 0, 1))


def sstep(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def fbm(shape, seed, base=4, octaves=5, aniso=(1, 1)):
    rng = np.random.default_rng(seed)
    h, w = shape
    out = np.zeros(shape, np.float32); amp = 1.0; tot = 0.0
    for o in range(octaves):
        n = base * 2 ** o
        g = rng.random((max(2, int(n * aniso[1])), max(2, int(n * aniso[0])))).astype(np.float32)
        out += amp * cv2.resize(g, (w, h), interpolation=cv2.INTER_CUBIC); tot += amp; amp *= 0.5
    return out / tot


def chaikin(pts, it=2):
    for _ in range(it):
        q = [pts[0]]
        for a, b in zip(pts, pts[1:]):
            q.append((a[0] * .75 + b[0] * .25, a[1] * .75 + b[1] * .25))
            q.append((a[0] * .25 + b[0] * .75, a[1] * .25 + b[1] * .75))
        q.append(pts[-1]); pts = q
    return pts


def scribble(rng, x0, x1, y, size):
    """Illegible cursive handwriting between x0..x1 on baseline y (metres)."""
    polys = []; x = x0
    while x < x1 - size * 1.2:
        wl = min(rng.uniform(2.0, 6.5) * size, x1 - x)
        n = int(wl / (size * 0.24)) + 3
        ph = rng.uniform(0, 6.28); pts = []
        for k in range(n):
            t = k / (n - 1)
            px = x + t * wl + rng.normal(0, size * 0.06)
            py = y + size * 0.28 + size * 0.28 * rng.uniform(0.4, 1.0) * math.sin(ph + k * rng.uniform(1.7, 2.7))
            r = rng.random()
            if r < 0.14: py += size * rng.uniform(0.35, 0.7)
            elif r < 0.20: py -= size * rng.uniform(0.3, 0.55)
            pts.append((px, py))
        polys.append(chaikin(pts))
        x += wl + size * rng.uniform(0.55, 1.1)
    return polys


def wobble(rng, pts, amp, step):
    """Hand-drawn version of a polyline."""
    out = []
    for a, b in zip(pts, pts[1:]):
        d = math.hypot(b[0] - a[0], b[1] - a[1]); n = max(int(d / step), 1)
        for k in range(n):
            t = k / n
            out.append((a[0] + (b[0] - a[0]) * t + rng.normal(0, amp), a[1] + (b[1] - a[1]) * t + rng.normal(0, amp)))
    out.append(pts[-1])
    return chaikin(out, 2)


def arrow(rng, a, b, head, amp, step):
    ang = math.atan2(b[1] - a[1], b[0] - a[0])
    ls = [wobble(rng, [a, b], amp, step)]
    for s in (-1, 1):
        ls.append([b, (b[0] - head * math.cos(ang + s * 0.5), b[1] - head * math.sin(ang + s * 0.5))])
    return ls


class Tex:
    def __init__(self, model, base=(128, 128, 128)):
        self.model = model; self.size = C.SIZE[model]; S = self.size * SS
        self.col = np.zeros((S, S, 3), np.float32) + np.array(base, np.float32) / 255.0
        self.h = np.zeros((S, S), np.float32)
        self.metal = np.zeros((S, S), np.float32)
        self.smooth = np.full((S, S), 0.3, np.float32)
        self.ao = np.ones((S, S), np.float32)
        self.painted = np.zeros((S, S), bool)

    def region(self, name, bounds=None, flipx=False, ppm=None, pad=5):
        return Region(self, name, bounds, flipx, ppm, pad)

    def save(self):
        n = self.size
        ds = lambda a: cv2.resize(a, (n, n), interpolation=cv2.INTER_AREA)
        col, h, metal, smooth, ao = ds(self.col), ds(self.h), ds(self.metal), ds(self.smooth), ds(self.ao)
        painted = ds(self.painted.astype(np.float32)) > 0.99
        idx = ndimage.distance_transform_edt(~painted, return_distances=False, return_indices=True)
        col, h, metal, smooth, ao = [a[idx[0], idx[1]] for a in (col, h, metal, smooth, ao)]
        hs = blur(h, 0.5)
        dx = cv2.Sobel(hs, cv2.CV_32F, 1, 0, ksize=3) / 8.0
        dy = cv2.Sobel(hs, cv2.CV_32F, 0, 1, ksize=3) / 8.0
        nrm = np.dstack([-dx, dy, np.ones_like(dx)])
        nrm /= np.linalg.norm(nrm, axis=2, keepdims=True)
        d = os.path.join(C.TEX_DIR, self.model)
        os.makedirs(d, exist_ok=True)
        u8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
        Image.fromarray(u8(col), 'RGB').save(os.path.join(d, self.model + '_BaseColor.png'))
        Image.fromarray(u8(nrm * 0.5 + 0.5), 'RGB').save(os.path.join(d, self.model + '_Normal.png'))
        mask = np.dstack([metal, ao, np.zeros_like(ao), smooth])
        Image.fromarray(u8(mask), 'RGBA').save(os.path.join(d, self.model + '_Mask.png'))
        print('saved', self.model)


class Region:
    def __init__(self, tex, name, bounds, flipx, ppm, pad):
        self.tex = tex; self.name = name; self.flipx = flipx
        rx, ry, rw, rh = C.RECT[tex.model][name]
        if name == 'FRONT' and bounds is None:
            f = C.FRONT[tex.model]; bounds = (f['x0'], f['x1'], f['y0'], f['y1'])
        if bounds is None:
            ppm = ppm or 2000.0
            bounds = (0.0, rw / ppm, 0.0, rh / ppm)
        self.bx0, self.bx1, self.by0, self.by1 = bounds
        self.sx = rw * SS / (self.bx1 - self.bx0); self.sy = rh * SS / (self.by1 - self.by0)
        self.ppm = self.sx / SS
        self.pad = pad * SS
        x0 = max(rx * SS - self.pad, 0); y0 = max(ry * SS - self.pad, 0)
        self.ox = rx * SS - x0; self.oy = ry * SS - y0
        S = tex.size * SS
        x1 = min((rx + rw) * SS + self.pad, S); y1 = min((ry + rh) * SS + self.pad, S)
        sl = (slice(y0, y1), slice(x0, x1))
        self.col = tex.col[sl]; self.h = tex.h[sl]; self.metal = tex.metal[sl]
        self.smooth = tex.smooth[sl]; self.ao = tex.ao[sl]
        tex.painted[sl] = True
        self.H, self.W = self.h.shape
        self.w = self.bx1 - self.bx0; self.hgt = self.by1 - self.by0

    # --- coordinates
    def X(self, x): return ((self.bx1 - x) if self.flipx else (x - self.bx0)) * self.sx + self.ox
    def Y(self, y): return (self.by1 - y) * self.sy + self.oy
    def Lp(self, l): return l * self.sx
    def P(self, p): return (self.X(p[0]), self.Y(p[1]))
    def mm(self, v): return v / 1000.0 * self.ppm        # mm of height -> final-res pixels

    # --- masks
    def _new(self):
        im = Image.new('L', (self.W, self.H), 0)
        return im, ImageDraw.Draw(im)

    def full(self): return np.ones((self.H, self.W), np.float32)

    def m_rect(self, x0, y0, x1, y1, r=0.0):
        im, d = self._new()
        xa, xb = sorted((self.X(x0), self.X(x1))); ya, yb = sorted((self.Y(y0), self.Y(y1)))
        if r > 0: d.rounded_rectangle([xa, ya, xb, yb], radius=self.Lp(r), fill=255)
        else: d.rectangle([xa, ya, xb, yb], fill=255)
        return A(im)

    def m_circle(self, x, y, r):
        im, d = self._new(); rp = self.Lp(r); cx, cy = self.X(x), self.Y(y)
        d.ellipse([cx - rp, cy - rp, cx + rp, cy + rp], fill=255)
        return A(im)

    def m_circles(self, cs):
        im, d = self._new()
        for x, y, r in cs:
            rp = self.Lp(r); cx, cy = self.X(x), self.Y(y)
            d.ellipse([cx - rp, cy - rp, cx + rp, cy + rp], fill=255)
        return A(im)

    def m_poly(self, pts):
        im, d = self._new(); d.polygon([self.P(p) for p in pts], fill=255); return A(im)

    def m_lines(self, polys, w):
        im, d = self._new(); wp = max(int(round(self.Lp(w))), 1)
        for pl in polys:
            pp = [self.P(p) for p in pl]
            d.line(pp, fill=255, width=wp, joint='curve')
            if wp > 2:
                for q in (pp[0], pp[-1]):
                    d.ellipse([q[0] - wp / 2, q[1] - wp / 2, q[0] + wp / 2, q[1] + wp / 2], fill=255)
        return A(im)

    def m_text(self, x, y, text, fpath, size, anchor='mm', spacing=0):
        im, d = self._new()
        d.text((self.X(x), self.Y(y)), text, fill=255, font=font(fpath, self.Lp(size)), anchor=anchor)
        return A(im)

    def noise(self, seed, base=4, octaves=5, aniso=(1, 1)):
        return fbm((self.H, self.W), seed, base, octaves, aniso)

    # --- painting
    def paint(self, m, col=None, h=None, metal=None, smooth=None, ao=None, alpha=1.0):
        m = np.clip(m * alpha, 0, 1)
        if col is not None:
            c = np.array(col, np.float32) / 255.0
            self.col *= (1 - m[..., None]); self.col += m[..., None] * c
        if h is not None:
            self.h += m * self.mm(h)
        if metal is not None:
            self.metal *= (1 - m); self.metal += m * metal
        if smooth is not None:
            self.smooth *= (1 - m); self.smooth += m * smooth
        if ao is not None:
            self.ao *= 1 - m * (1 - ao)

    def darken(self, m, f, ao=True):
        self.col *= (1 - m * (1 - f))[..., None]
        if ao: self.ao *= 1 - m * (1 - f) * 0.9

    def shadow(self, m, w, strength=0.5):
        self.darken(outer(m, self.Lp(w)), 1 - strength)

    def vary(self, m, seed, amount=0.06, base=6, aniso=(1, 1), smooth_amt=0.0):
        n = self.noise(seed, base, 5, aniso) - 0.5
        self.col *= (1 + m * n * 2 * amount)[..., None]
        if smooth_amt: self.smooth += m * n * 2 * smooth_amt

    def grain(self, m, seed, h=0.05, base=96, aniso=(1, 1)):
        n = self.noise(seed, base, 3, aniso) - 0.5
        self.h += m * n * 2 * self.mm(h)

    def scratches(self, m, seed, count, length, col=(200, 200, 200), alpha=0.35, w=0.0003, h=-0.05, smooth=None):
        rng = np.random.default_rng(seed)
        ls = []
        for _ in range(count):
            x = rng.uniform(self.bx0, self.bx1); y = rng.uniform(self.by0, self.by1)
            a = rng.uniform(0, math.pi); l = length * rng.uniform(0.3, 1.0)
            c = rng.normal(0, 0.15)
            ls.append([(x, y), (x + l * .5 * math.cos(a + c), y + l * .5 * math.sin(a + c)), (x + l * math.cos(a), y + l * math.sin(a))])
        sm = self.m_lines(ls, w) * m
        self.paint(sm, col=col, h=h, alpha=alpha, smooth=smooth)

    def weather(self, m, seed, wear=0.5, dirt=0.5, edge_col=(170, 170, 170), edge_metal=None, cav_col=(40, 34, 28)):
        s = SS
        conv = self.h - blur(self.h, 2.5 * s)
        n = self.noise(seed, 20, 4)
        wm = np.clip(conv * 2.2 * (0.3 + 1.4 * n) - 0.25, 0, 1) * wear * m
        self.paint(wm, col=edge_col, alpha=0.85)
        if edge_metal is not None:
            self.metal *= (1 - wm); self.metal += wm * edge_metal
        self.smooth += 0.15 * wm
        cav = np.clip((blur(self.h, 5 * s) - self.h) * 0.5, 0, 1) * m
        self.ao *= 1 - 0.55 * cav
        dm = np.clip(cav * dirt * (0.4 + 1.2 * n), 0, 1)
        self.paint(dm, col=cav_col, alpha=0.6)
        self.smooth -= 0.2 * dm
        n2 = self.noise(seed + 7, 5, 5) - 0.5
        self.col *= (1 - m * dirt * 0.22 * np.clip(n2 * 2 + 0.2, 0, 1))[..., None]
        self.smooth += m * (self.noise(seed + 11, 12, 4) - 0.5) * 0.18
        np.clip(self.smooth, 0.02, 0.98, out=self.smooth)
