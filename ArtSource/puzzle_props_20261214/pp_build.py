# -*- coding: utf-8 -*-
"""Builds the GHOST-7 puzzle props, saves one .blend per model and exports FBX.

    blender -b --factory-startup --python pp_build.py -- [model ...]

Run pp_textures.py first (materials reference the exported PNGs).
"""
import bpy, bmesh, sys, os, math, json
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pp_common as C

# ----------------------------------------------------------------------------
# primitives
# ----------------------------------------------------------------------------

def rrect(x0, y0, x1, y1, r=0.0, seg=2, inset=0.0):
    """Rounded rectangle outline, CCW seen from +z."""
    x0 += inset; y0 += inset; x1 -= inset; y1 -= inset
    r = max(r - inset, 2e-5) if r > 1e-7 else 0.0
    if r <= 1e-7 or seg == 0:
        return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    pts = []
    for cx, cy, a0 in ((x1 - r, y0 + r, -90), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180)):
        for k in range(seg + 1):
            a = math.radians(a0 + 90.0 * k / seg)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def circle(cx, cy, r, n, rot=0.0):
    return [(cx + r * math.cos(rot + 2 * math.pi * k / n), cy + r * math.sin(rot + 2 * math.pi * k / n)) for k in range(n)]


def L(outline, z):
    return [(x, y, z) for x, y in outline]


def ring_loop(c, d, r, n, a=None):
    """Circle of radius r around c in the plane perpendicular to d (CCW seen from +d)."""
    d = Vector(d).normalized()
    a = Vector(a) if a else (Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 1, 0)))
    a = (a - d * a.dot(d)).normalized()
    b = d.cross(a)
    c = Vector(c)
    return [tuple(c + r * (math.cos(2 * math.pi * k / n) * a + math.sin(2 * math.pi * k / n) * b)) for k in range(n)]


def thick(center, t):
    """Closed polygon around a 2D polyline with thickness t."""
    up, dn = [], []
    n = len(center)
    for i in range(n):
        p0 = Vector(center[max(i - 1, 0)]); p1 = Vector(center[min(i + 1, n - 1)])
        d = (p1 - p0).normalized()
        nrm = Vector((-d.y, d.x))
        p = Vector(center[i])
        up.append(tuple(p + nrm * t * 0.5)); dn.append(tuple(p - nrm * t * 0.5))
    return dn + up[::-1]


def area2(poly):
    return sum(poly[i][0] * poly[(i + 1) % len(poly)][1] - poly[(i + 1) % len(poly)][0] * poly[i][1] for i in range(len(poly)))


class Part:
    def __init__(self, uv, mat=0, pre=None, post=None):
        self.v = []; self.f = []; self.uv = uv; self.mat = mat; self.pre = pre; self.post = post

    def add(self, pts):
        i0 = len(self.v)
        self.v.extend(tuple(p) for p in pts)
        return list(range(i0, i0 + len(pts)))

    def loft(self, loops, cap0=False, cap1=True, flip=False):
        ids = [self.add(l) for l in loops]
        for a, b in zip(ids, ids[1:]):
            n = len(a)
            for i in range(n):
                j = (i + 1) % n
                q = (a[i], a[j], b[j], b[i])
                self.f.append(q[::-1] if flip else q)
        if cap0:
            self.f.append(tuple(ids[0]) if flip else tuple(reversed(ids[0])))
        if cap1:
            self.f.append(tuple(reversed(ids[-1])) if flip else tuple(ids[-1]))
        return ids

    def quad(self, pts):
        self.f.append(tuple(self.add(pts)))

    def grid(self, x0, y0, x1, y1, nx, ny, z=0.0, flip=False):
        ids = [[self.add([(x0 + (x1 - x0) * i / nx, y0 + (y1 - y0) * j / ny, z)])[0] for i in range(nx + 1)] for j in range(ny + 1)]
        for j in range(ny):
            for i in range(nx):
                q = (ids[j][i], ids[j][i + 1], ids[j + 1][i + 1], ids[j + 1][i])
                self.f.append(q[::-1] if flip else q)

    def extrude_x(self, poly_yz, x0, x1):
        if area2(poly_yz) < 0:
            poly_yz = poly_yz[::-1]
        self.loft([[(x0, y, z) for y, z in poly_yz], [(x1, y, z) for y, z in poly_yz]], cap0=True, cap1=True)


def ring(p, outer, inner, pin=None):
    """Plate with a hole: outer loops back->front, inner loops front->back."""
    o = p.loft(outer, cap0=False, cap1=False)
    a = o[-1]
    b = p.add(inner[0])
    n = len(a)
    for i in range(n):
        j = (i + 1) % n
        p.f.append((a[i], a[j], b[j], b[i]))
    (pin or p).loft(inner, cap0=False, cap1=False)


# ----------------------------------------------------------------------------
# UV + mesh assembly
# ----------------------------------------------------------------------------

def to_b(v):
    return Vector((v[0], -v[2], v[1]))


def face_normal(vs):
    n = Vector((0, 0, 0))
    for i in range(len(vs)):
        a = vs[i]; b = vs[(i + 1) % len(vs)]
        n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
    return n.normalized() if n.length > 1e-12 else Vector((0, 0, 1))


X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
FRAMES = {'+z': (X, Y), '-z': (-X, Y), '+x': (-Z, Y), '-x': (Z, Y), '+y': (X, -Z), '-y': (X, Z)}


def classify(n):
    if n.z > 0.35: return 'front', '+z'
    if n.z < -0.35: return 'back', '-z'
    if abs(n.x) >= abs(n.y): return 'side', ('+x' if n.x > 0 else '-x')
    return 'side', ('+y' if n.y > 0 else '-y')


def compute_uv(part, verts, model):
    size = C.SIZE[model]; rects = C.RECT[model]; fr = C.FRONT[model]
    groups = {}
    for fi, f in enumerate(part.f):
        cls, key = classify(face_normal([verts[i] for i in f]))
        groups.setdefault((cls, key), []).append(fi)
    out = [None] * len(part.f)
    for (cls, key), fis in groups.items():
        spec = part.uv.get(cls) or part.uv.get('all')
        if spec is None:
            raise RuntimeError('no uv spec for class %s' % cls)
        if spec[0] == 'G':
            rx, ry, rw, rh = rects['FRONT']
            for fi in fis:
                out[fi] = [((rx + (verts[i].x - fr['x0']) * fr['ppm']) / size,
                            1.0 - (ry + (fr['y1'] - verts[i].y) * fr['ppm']) / size) for i in part.f[fi]]
            continue
        rx, ry, rw, rh = rects[spec[1]]
        pad = 0.0 if spec[1] == 'FULL' else 2.0
        t, b = FRAMES[key]
        ids = sorted({i for fi in fis for i in part.f[fi]})
        if len(spec) > 3 and spec[3] == 'tx' and key[1] != 'x':   # keep u along +x on every side
            n_ax = {'z': Z, 'y': Y}[key[1]] * (1 if key[0] == '+' else -1)
            t = X; b = n_ax.cross(t)
            ts = [verts[i].dot(t) for i in ids]; bs = [verts[i].dot(b) for i in ids]
            tmin, tmax, bmin, bmax = min(ts), max(ts), min(bs), max(bs)
        elif len(spec) > 2 and spec[2]:      # explicit bounds in V x/y (front/back only)
            bx0, bx1, by0, by1 = spec[2]
            if key == '-z':
                tmin, tmax = -bx1, -bx0
            else:
                tmin, tmax = bx0, bx1
            bmin, bmax = by0, by1
            pad = 0.0
        else:
            ts = [verts[i].dot(t) for i in ids]; bs = [verts[i].dot(b) for i in ids]
            if ((max(ts) - min(ts)) >= (max(bs) - min(bs))) != (rw >= rh):
                t, b = b, -t
                ts = [verts[i].dot(t) for i in ids]; bs = [verts[i].dot(b) for i in ids]
            tmin, tmax, bmin, bmax = min(ts), max(ts), min(bs), max(bs)
        et = max(tmax - tmin, 1e-9); eb = max(bmax - bmin, 1e-9)
        for fi in fis:
            uv = []
            for i in part.f[fi]:
                px = rx + pad + (verts[i].dot(t) - tmin) / et * (rw - 2 * pad)
                py = ry + rh - pad - (verts[i].dot(b) - bmin) / eb * (rh - 2 * pad)
                uv.append((px / size, 1.0 - py / size))
            out[fi] = uv
    return out


def make_object(name, parts, origin, model, mats):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new('UVMap')
    ob = to_b(origin)
    for p in parts:
        verts = [Vector(v) for v in p.v]
        if p.pre is not None:
            verts = [p.pre @ v for v in verts]
        uvs = compute_uv(p, verts, model)
        if p.post is not None:
            verts = [Vector(p.post(v)) for v in verts] if callable(p.post) else [p.post @ v for v in verts]
        bv = [bm.verts.new(to_b(v) - ob) for v in verts]
        for fi, f in enumerate(p.f):
            face = bm.faces.new([bv[i] for i in f])
            face.material_index = p.mat
            face.smooth = True
            for loop, uv in zip(face.loops, uvs[fi]):
                loop[uvl].uv = uv
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for m in mats:
        me.materials.append(m)
    # face-area weighted custom normals with a 50 degree crease
    vp = {}
    for p in me.polygons:
        for vi in p.vertices:
            vp.setdefault(vi, []).append(p.index)
    lim = math.radians(50.0)
    normals = [None] * len(me.loops)
    for p in me.polygons:
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index
            n = Vector((0, 0, 0))
            for qi in vp[vi]:
                q = me.polygons[qi]
                if q.normal.angle(p.normal, 0.0) < lim:
                    n += q.normal * q.area
            normals[li] = tuple(n.normalized()) if n.length > 1e-12 else tuple(p.normal)
    me.normals_split_custom_set(normals)
    obj = bpy.data.objects.new(name, me)
    obj.location = ob
    bpy.context.scene.collection.objects.link(obj)
    return obj


def tex_material(name, model):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    d = os.path.join(C.TEX_DIR, model)

    def img(suffix, colorspace, x, y):
        n = nt.nodes.new('ShaderNodeTexImage')
        n.location = (x, y)
        path = os.path.join(d, '%s_%s.png' % (model, suffix))
        if os.path.exists(path):
            n.image = bpy.data.images.load(path, check_existing=True)
            n.image.colorspace_settings.name = colorspace
        n.label = suffix
        return n
    bc = img('BaseColor', 'sRGB', -700, 300)
    nm = img('Normal', 'Non-Color', -700, 0)
    mk = img('Mask', 'Non-Color', -700, -300)
    nt.links.new(bc.outputs['Color'], bsdf.inputs['Base Color'])
    nmap = nt.nodes.new('ShaderNodeNormalMap'); nmap.location = (-350, 0)
    nt.links.new(nm.outputs['Color'], nmap.inputs['Color'])
    nt.links.new(nmap.outputs['Normal'], bsdf.inputs['Normal'])
    sep = nt.nodes.new('ShaderNodeSeparateColor'); sep.location = (-350, -300)
    nt.links.new(mk.outputs['Color'], sep.inputs['Color'])
    nt.links.new(sep.outputs['Red'], bsdf.inputs['Metallic'])
    inv = nt.nodes.new('ShaderNodeInvert'); inv.location = (-350, -500)
    nt.links.new(mk.outputs['Alpha'], inv.inputs['Color'])
    nt.links.new(inv.outputs['Color'], bsdf.inputs['Roughness'])
    return m


def flat_material(name, color, rough=0.4, emit=None, strength=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*color, 1)
    bsdf.inputs['Roughness'].default_value = rough
    if emit:
        bsdf.inputs['Emission Color'].default_value = (*emit, 1)
        bsdf.inputs['Emission Strength'].default_value = strength
    return m


# ----------------------------------------------------------------------------
# models  (all coordinates in V space)
# ----------------------------------------------------------------------------
G = ('G',)


def build_keypad(model):
    mb = tex_material('PP_Keypad_Body', model)
    mc = tex_material('PP_Keypad_Color', model)
    ms = flat_material('PP_Keypad_Screen', (0.01, 0.03, 0.035), 0.12, (0.05, 0.6, 0.5), 0.6)
    body = []
    p = Part({'front': G, 'side': ('F', 'SIDE_HOUSING')})
    o = lambda i: rrect(-.16, -.23, .16, .23, .014, 3, i)
    p.loft([L(o(0), -.03), L(o(0), .016), L(o(.004), .020)])
    body.append(p)
    # face plate with sloped screen recess
    p = Part({'front': G, 'side': ('F', 'PLATE_SIDE')})
    fo = lambda i: rrect(-.146, -.216, .146, .216, .008, 2, i)
    sx0, sx1, sy0, sy1 = C.KP_SCREEN
    fi = lambda e: rrect(sx0 - e, sy0 - e, sx1 + e, sy1 + e, .002 + e, 2)
    ring(p, [L(fo(0), .020), L(fo(0), .025), L(fo(.002), .027)], [L(fi(.006), .027), L(fi(0), .0198)])
    body.append(p)
    p = Part({'all': G}); p.quad(L(rrect(sx0 - .001, sy0 - .001, sx1 + .001, sy1 + .001), .0198)); body.append(p)
    # numeric keys
    hx, hy = C.KP_KEY_HALF
    for cx, cy in C.KP_KEYS:
        p = Part({'front': G, 'side': ('F', 'KEY_SIDE')})
        o = lambda i: rrect(cx - hx, cy - hy, cx + hx, cy + hy, .004, 2, i)
        p.loft([L(o(0), .027), L(o(0), .0315), L(o(.002), .0335)])
        body.append(p)
    # swipe card reader (two rails with a groove)
    for x0, x1, y0, y1 in (C.KP_READER_L, C.KP_READER_R):
        p = Part({'front': G, 'side': ('F', 'KEY_SIDE')})
        o = lambda i: rrect(x0, y0, x1, y1, .0035, 1, i)
        p.loft([L(o(0), .027), L(o(0), .036), L(o(.003), .039)])
        body.append(p)
    for cx, cy in C.KP_LEDS:
        p = Part({'front': G, 'side': ('F', 'PLATE_SIDE')})
        p.loft([L(circle(cx, cy, .0045, 8), .027), L(circle(cx, cy, .0045, 8), .0288), L(circle(cx, cy, .0027, 8), .0302)])
        body.append(p)
    for cx, cy in C.KP_SCREWS:
        r = .0055
        p = Part({'front': ('F', 'SCREW', (cx - r, cx + r, cy - r, cy + r)), 'side': ('F', 'PLATE_SIDE')})
        p.loft([L(circle(cx, cy, r, 8), .027), L(circle(cx, cy, r, 8), .0282), L(circle(cx, cy, r * .72, 8), .0292)])
        body.append(p)
    objs = [make_object('Body', body, (0, 0, 0), model, [mb])]
    p = Part({'all': ('F', 'FULL')})
    p.quad(L(rrect(-.12, .07, .12, .17), C.KP_SCREEN_Z))
    objs.append(make_object('Screen', [p], (0, .12, C.KP_SCREEN_Z), model, [ms]))
    h = C.KP_BTN_HALF
    for i, (cx, cy) in enumerate(C.KP_BTN):
        p = Part({'front': ('F', 'BTN', (cx - h, cx + h, cy - h, cy + h)), 'side': ('F', 'BTN_SIDE')})
        o = lambda k: rrect(cx - h, cy - h, cx + h, cy + h, .005, 2, k)
        p.loft([L(o(0), .027), L(o(0), .0335), L(o(.0025), .036)])
        objs.append(make_object('Color%d' % i, [p], (cx, cy, .032), model, [mc]))
    return objs


def build_breaker(model):
    mb = tex_material('PP_Breaker', model)
    ml = flat_material('PP_Breaker_Lamp', (1.0, 0.6, 0.1), 0.2, (1.0, 0.45, 0.05), 3.0)
    cab = []
    p = Part({'front': G, 'side': ('F', 'CAB_SIDE')})
    pin = Part({'front': G, 'side': ('F', 'INNER_WALL')})
    o = lambda i: rrect(-.275, -.375, .275, .375, .006, 1, i)
    inn = rrect(-.25, -.35, .25, .35, .003, 1)
    ring(p, [L(o(0), -.05), L(o(0), .047), L(o(.003), .05)], [L(inn, .05), L(inn, .030)], pin)
    cab += [p, pin]
    p = Part({'all': G}); p.quad(L(rrect(-.25, -.35, .25, .35), .030)); cab.append(p)
    lx, ly = C.BR_LAMP
    p = Part({'front': G, 'side': ('F', 'INNER_WALL')})
    p.loft([L(circle(lx, ly, .022, 12), .030), L(circle(lx, ly, .022, 12), .0345), L(circle(lx, ly, .019, 12), .036)])
    cab.append(p)
    # hinge knuckles (cylinders along y)
    for hy in (-.27, 0.0, .27):
        p = Part({'all': ('F', 'HINGE')})
        c0 = (-.2825, hy - .035, .056); c1 = (-.2825, hy + .035, .056)
        p.loft([ring_loop(c0, (0, 1, 0), .0075, 8), ring_loop(c1, (0, 1, 0), .0075, 8)], cap0=True, cap1=True)
        cab.append(p)
    # conduits entering the top, bending back into the wall
    for cx in C.BR_CONDUIT_X:
        p = Part({'all': ('F', 'CONDUIT')})
        up = (0, 1, 0)
        p.loft([ring_loop((cx, .375, 0), up, .027, 6), ring_loop((cx, .388, 0), up, .027, 6)], cap0=False, cap1=True)
        cab.append(p)
        p = Part({'all': ('F', 'CONDUIT')})
        loops = [ring_loop((cx, .388, 0), up, .0205, 10), ring_loop((cx, .404, 0), up, .0205, 10),
                 ring_loop((cx, .404, 0), up, .017, 10), ring_loop((cx, .44, 0), up, .017, 10)]
        for k in range(1, 5):
            a = math.radians(22.5 * k)
            loops.append(ring_loop((cx, .44 + .035 * math.sin(a), -.035 + .035 * math.cos(a)), (0, math.cos(a), -math.sin(a)), .017, 10))
        loops.append(ring_loop((cx, .475, -.05), (0, 0, -1), .017, 10))
        p.loft(loops, cap0=False, cap1=False)
        cab.append(p)
    objs = [make_object('Cabinet', cab, (0, 0, 0), model, [mb])]
    # lamp lens
    p = Part({'all': ('F', 'FULL')})
    p.loft([L(circle(lx, ly, .016, 12), .034), L(circle(lx, ly, .0155, 12), .040), L(circle(lx, ly, .011, 12), .0445), L(circle(lx, ly, .005, 12), .046)])
    objs.append(make_object('Lamp', [p], (lx, ly, .040), model, [ml]))
    # breakers
    hx, hy = C.BR_SW_HALF
    for i, (cx, cy) in enumerate(C.BR_SW):
        p = Part({'front': ('F', 'SWITCH', (cx - hx, cx + hx, cy - hy, cy + hy)), 'side': ('F', 'SWITCH_SIDE')})
        o = lambda k: rrect(cx - hx, cy - hy, cx + hx, cy + hy, .004, 1, k)
        p.loft([L(o(0), .030), L(o(0), .047), L(o(.003), .050)])
        pre = Matrix.Translation((cx, cy + .007, .046)) @ Matrix.Rotation(math.radians(-25), 4, 'X')
        lv = Part({'all': ('F', 'LEVER')}, pre=pre)
        o2 = lambda k: rrect(-.009, -.012, .009, .012, .002, 1, k)
        lv.loft([L(o2(0), 0), L(o2(0), .015), L(o2(.002), .017)])
        objs.append(make_object('Switch%d' % i, [p, lv], (cx, cy, .045), model, [mb]))
    # door (authored closed, swung open about the hinge)
    hv = Vector(C.BR_HINGE)
    post = Matrix.Translation(hv) @ Matrix.Rotation(math.radians(-C.BR_DOOR_DEG), 4, 'Y') @ Matrix.Translation(-hv)
    B = (-.275, .275, -.375, .375)
    door = []
    p = Part({'front': ('F', 'DOOR_OUT', B), 'back': ('F', 'DOOR_IN', B), 'side': ('F', 'DOOR_EDGE')}, post=post)
    o = lambda i: rrect(-.275, -.375, .275, .375, .006, 1, i)
    ids = p.loft([L(o(.002), .052), L(o(0), .054), L(o(0), .065), L(o(.003), .068)], cap0=False, cap1=True)
    a = ids[0]
    rin = rrect(-.251, -.351, .251, .351, .004, 1)
    b = p.add(L(rin, .052))
    for i in range(len(a)):
        j = (i + 1) % len(a)
        p.f.append((a[i], b[i], b[j], a[j]))
    p.loft([L(rin, .052), L(rin, .060)], cap0=False, cap1=True, flip=True)
    door.append(p)
    p = Part({'all': ('F', 'LATCH')}, post=post)
    p.loft([L(circle(.235, 0, .015, 10), .068), L(circle(.235, 0, .015, 10), .073), L(circle(.235, 0, .012, 10), .0745)])
    door.append(p)
    p = Part({'all': ('F', 'LATCH')}, post=post)
    o = lambda i: rrect(.229, -.03, .241, .03, .003, 1, i)
    p.loft([L(o(0), .0745), L(o(0), .082), L(o(.002), .084)])
    door.append(p)
    p = Part({'all': ('F', 'LATCH')}, post=post)
    o = lambda i: rrect(.205, -.008, .262, .008, .002, 1, i)
    p.loft([L(o(.0015), .042), L(o(0), .0435), L(o(0), .060)], cap0=True, cap1=False)
    door.append(p)
    objs.append(make_object('Door', door, C.BR_HINGE, model, [mb]))
    return objs


def paper_curl(w, h, cy, base, bow, k, sx=1.0):
    """Returns a post function: paper hanging/lying with a curled lower corner."""
    def f(v):
        x, y, z = v.x, v.y - cy, v.z
        t = (h - y) / (2 * h)
        zz = base + bow * t * t
        d = max(0.0, (sx * x / w) * 0.55 + (-y / h) * 0.55 - 0.62)
        c = k * d * d
        d2 = max(0.0, (-sx * x / w) * 0.5 + (-y / h) * 0.5 - 0.8)
        c2 = k * 0.5 * d2 * d2
        return (v.x - sx * 0.35 * c + sx * 0.3 * c2, v.y + 0.35 * c + 0.3 * c2, z + zz + c + c2)
    return f


def wavy_tag(x0, x1, y, hh, n, seed):
    top, bot = [], []
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        top.append((x + 0.0015 * math.sin(i * 1.7 + seed), y + hh + 0.0012 * math.sin(i * 2.3 + seed * 1.3)))
        bot.append((x - 0.0015 * math.sin(i * 1.1 + seed), y - hh + 0.0012 * math.sin(i * 1.9 + seed * 0.7 + 1.0)))
    return top, bot


def tag_part(x0, x1, y, hh, n, seed, post):
    p = Part({'all': ('F', 'TAG')}, mat=0, post=post)
    top, bot = wavy_tag(x0, x1, y, hh, n, seed)
    it = p.add([(x, yy, 0) for x, yy in top]); ib = p.add([(x, yy, 0) for x, yy in bot])
    for i in range(n):
        p.f.append((ib[i], ib[i + 1], it[i + 1], it[i]))
    return p


def build_paper(model):
    mp = tex_material('PP_NotePaper', model)
    mt = tex_material('PP_NotePaper_Tag', model)
    curl = paper_curl(.075, .10, 0.0, .0006, .0030, .06)
    parts = []
    p = Part({'all': G}, post=curl); p.grid(-.075, -.10, .075, .10, 10, 14); parts.append(p)
    back = lambda v: (lambda q: (q[0], q[1], q[2] - .0003))(curl(v))
    p = Part({'all': ('F', 'BACK')}, post=back); p.grid(-.075, -.10, .075, .10, 10, 14, flip=True); parts.append(p)
    # tape strip across the top edge
    pre = Matrix.Translation((.004, .1035, 0)) @ Matrix.Rotation(math.radians(-3), 4, 'Z')
    zrow = {0: .0016, 1: .0016, 2: .0007, 3: .0004}
    p = Part({'all': G}, pre=pre)
    rows = [-.0095, -.004, -.0005, .0068]
    ids = [p.add([(x, yv, zrow[j]) for x in (-.03, 0, .03)]) for j, yv in enumerate(rows)]
    for j in range(3):
        for i in range(2):
            p.f.append((ids[j][i], ids[j][i + 1], ids[j + 1][i + 1], ids[j + 1][i]))
    parts.append(p)
    objs = [make_object('Paper', parts, (0, 0, 0), model, [mp])]
    tagpost = lambda v: (lambda q: (v.x, v.y, q[2] + .0012))(curl(v))
    objs.append(make_object('ColorTag', [tag_part(-.052, .053, .066, .0085, 8, 0.4, tagpost)], (0, .066, .0019), model, [mt]))
    return objs


def build_clipboard(model):
    mp = tex_material('PP_Clipboard', model)
    mt = tex_material('PP_Clipboard_Tag', model)
    parts = []
    B = (-.115, .115, -.16, .16)
    p = Part({'front': G, 'back': ('F', 'BACK', B), 'side': ('F', 'BOARD_EDGE')})
    o = lambda i: rrect(-.115, -.16, .115, .16, .012, 3, i)
    p.loft([L(o(.0007), -.002), L(o(0), -.0013), L(o(0), .0013), L(o(.0007), .002)], cap0=True, cap1=True)
    parts.append(p)
    # under sheets
    for ang, z, dx in ((1.6, .0026, .001), (-1.1, .0031, -.0015)):
        pre = Matrix.Translation((dx, -.0175, 0)) @ Matrix.Rotation(math.radians(ang), 4, 'Z')
        p = Part({'all': ('F', 'PAPER_UNDER')}, pre=pre)
        p.quad(L(rrect(-.10, -.1325, .10, .1325), z)); parts.append(p)
    pre = Matrix.Translation((0, -.0175, 0))
    curl = paper_curl(.10, .1325, -.0175, .0037, .0004, .055)
    p = Part({'all': G}, pre=pre, post=curl); p.grid(-.10, -.1325, .10, .1325, 6, 8); parts.append(p)
    back = lambda v: (lambda q: (q[0], q[1], q[2] - .0003))(curl(v))
    p = Part({'all': ('F', 'PAPER_UNDER')}, pre=pre, post=back); p.grid(-.10, -.1325, .10, .1325, 6, 8, flip=True); parts.append(p)
    # clip: base plate, spring barrel, clamp
    cl = {'front': G, 'side': ('F', 'CLIP'), 'back': ('F', 'CLIP')}
    p = Part(cl)
    o = lambda i: rrect(-.05, .120, .05, .152, .003, 1, i)
    p.loft([L(o(0), .002), L(o(0), .0027), L(o(.0008), .0035)]); parts.append(p)
    p = Part(cl)
    p.loft([ring_loop((-.04, .146, .0082), (1, 0, 0), .0046, 8, (0, 1, 0)), ring_loop((.04, .146, .0082), (1, 0, 0), .0046, 8, (0, 1, 0))], cap0=True, cap1=True)
    parts.append(p)
    p = Part(cl)
    prof = thick([(.1035, .0068), (.108, .0046), (.114, .0054), (.130, .0102), (.148, .0152), (.160, .0168), (.170, .0200)], .0013)
    p.extrude_x(prof, -.052, .052); parts.append(p)
    objs = [make_object('Clipboard', parts, (0, 0, 0), model, [mp])]
    objs.append(make_object('ColorTag', [tag_part(-.075, .076, .072, .010, 8, 1.3, lambda v: (v.x, v.y, .0052))], (0, .072, .0052), model, [mt]))
    return objs


def build_whiteboard(model):
    mp = tex_material('PP_Whiteboard', model)
    mt = tex_material('PP_Whiteboard_Tag', model)
    parts = []
    p = Part({'all': G}); p.quad(L(rrect(-.585, -.385, .585, .385), .010)); parts.append(p)
    p = Part({'front': G, 'side': ('F', 'FRAME_SIDE')})
    o = lambda i: rrect(-.6, -.4, .6, .4, 0, 0, i)
    ring(p, [L(o(0), -.015), L(o(0), .013), L(o(.003), .016)], [L(o(.015), .016), L(o(.018), .010)])
    parts.append(p)
    for sx in (-1, 1):
        for sy in (-1, 1):
            x0, x1 = sorted((sx * .601, sx * .560)); y0, y1 = sorted((sy * .401, sy * .360))
            p = Part({'front': G, 'side': ('F', 'CAP_SIDE')})
            o = lambda i: rrect(x0, y0, x1, y1, .008, 2, i)
            p.loft([L(o(0), -.015), L(o(0), .0155), L(o(.003), .0185)]); parts.append(p)
    # pen tray (profile extruded along x)
    p = Part({'all': ('F', 'TRAY')})
    prof = [(-.400, .014), (-.400, .078), (-.380, .078), (-.380, .0745), (-.3925, .0745), (-.3925, .014)]
    p.extrude_x(prof, -.30, .30); parts.append(p)
    # markers lying on the tray
    yt = -.3925
    for name, xa, yaw, zc in (('MARKER_A', -.21, 0.0, .050), ('MARKER_B', -.045, 5.0, .040)):
        r = .008
        pre = Matrix.Translation((xa, yt + r + .0003, zc)) @ Matrix.Rotation(math.radians(yaw), 4, 'Y')
        p = Part({'all': ('F', name, None, 'tx')}, pre=pre)
        d = (1, 0, 0); a = (0, 1, 0)
        segs = [(0.0, r * .8), (.003, r), (.092, r), (.092, r * 1.1), (.128, r * 1.1), (.132, r * .85)]
        p.loft([ring_loop((x, 0, 0), d, rr, 8, a) for x, rr in segs], cap0=True, cap1=True)
        parts.append(p)
    # eraser
    p = Part({'front': ('F', 'ERASER_SIDE'), 'back': ('F', 'ERASER_SIDE'), 'side': ('F', 'ERASER_TOP')})
    pre = Matrix.Translation((.20, yt, .046)) @ Matrix.Rotation(math.radians(-90), 4, 'X')   # local z -> V y
    p.pre = pre
    o = lambda i: rrect(-.055, -.024, .055, .024, .005, 2, i)
    p.loft([L(o(0), 0), L(o(0), .022), L(o(.003), .026)], cap0=False, cap1=True)
    parts.append(p)
    objs = [make_object('Whiteboard', parts, (0, 0, 0), model, [mp])]
    tag = []
    p = Part({'all': ('F', 'TAG')})
    o = lambda i: rrect(-.15, .285, .15, .315, .005, 2, i)
    p.loft([L(o(0), .010), L(o(0), .0155), L(o(.002), .0175)]); tag.append(p)
    for cx in (-.21, .21):
        p = Part({'all': ('F', 'TAG')})
        p.loft([L(circle(cx, .30, .02, 14), .010), L(circle(cx, .30, .02, 14), .017), L(circle(cx, .30, .0165, 14), .0195)])
        tag.append(p)
    objs.append(make_object('ColorTag', tag, (0, .30, .010), model, [mt]))
    return objs


BUILDERS = {'puzzle_keypad': build_keypad, 'puzzle_breaker': build_breaker, 'puzzle_note_paper': build_paper,
            'puzzle_note_clipboard': build_clipboard, 'puzzle_whiteboard': build_whiteboard}


def measure(objs):
    info = []
    for o in objs:
        me = o.data
        ws = [o.matrix_world @ v.co for v in me.vertices]
        u = [(-w.x, w.z, -w.y) for w in ws]          # Unity coords
        mn = [min(c[i] for c in u) for i in range(3)]; mx = [max(c[i] for c in u) for i in range(3)]
        loc = o.location
        info.append(dict(name=o.name, tris=len(me.polygons),
                         origin_unity=[round(v, 4) for v in (-loc.x, loc.z, -loc.y)],
                         min_unity=[round(v, 4) for v in mn], max_unity=[round(v, 4) for v in mx],
                         size=[round(b - a, 4) for a, b in zip(mn, mx)],
                         materials=[m.name for m in me.materials]))
    return info


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    models = argv or C.MODELS
    os.makedirs(C.EXPORT_DIR, exist_ok=True)
    report = {}
    for model in models:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        scene.unit_settings.system = 'METRIC'
        objs = BUILDERS[model](model)
        bpy.context.view_layer.update()
        info = measure(objs)
        report[model] = dict(objects=info, tris_total=sum(i['tris'] for i in info))
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, model + '.blend'), check_existing=False)
        for o in bpy.data.objects:
            o.select_set(o in objs)
        bpy.context.view_layer.objects.active = objs[0]
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(C.EXPORT_DIR, model + '.fbx'), use_selection=True, object_types={'MESH'},
            axis_forward='-Z', axis_up='Y', bake_space_transform=True, global_scale=1.0,
            apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='OFF',
            use_mesh_modifiers=False, use_tspace=False, add_leaf_bones=False, bake_anim=False,
            path_mode='RELATIVE', embed_textures=False)
    with open(os.path.join(HERE, 'build_report.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    for m, r in report.items():
        print('MODEL', m, 'tris', r['tris_total'])
        for i in r['objects']:
            print('   ', i['name'], i['tris'], 'origin', i['origin_unity'], 'min', i['min_unity'], 'max', i['max_unity'])


main()
