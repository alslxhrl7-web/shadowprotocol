# 화물선·크레인 공용 메시 도구 (Blender 5.2, bpy)
# 모든 좌표는 "유니티 좌표"(C# 장면 코드와 같은 X, Y(위), Z)로 적는다. 블렌더 좌표로는 (-X, -Z, Y)로 바꿔 넣는다
# → FBX(-Z 앞, Y 위, 변환 굽기)로 내보내면 유니티에서 원래 좌표 그대로 놓인다(객체 원점 = 그룹 원점).
import bpy, math, random, os
from mathutils import Vector

V = lambda x, y, z: Vector((x, y, z))
# 대비책: 유니티에서 글자가 거울상으로 보이면(가져오기의 X 부호가 예상과 다르면) 환경 변수 PIER_MIRROR_X=1 로 다시 빌드한다.
MIRROR = os.environ.get("PIER_MIRROR_X") == "1"
MX = 1.0 if MIRROR else -1.0


def U2B(p):
    return Vector((MX * p[0], -p[2], p[1]))


def B2U(p):
    return Vector((MX * p[0], p[2], -p[1]))


class Strip:
    def __init__(self, mat, d):
        self.mat = mat; self.v_lo = d["v_lo"]; self.v_hi = d["v_hi"]; self.ulen = d["ulen"]; self.vlen = d["vlen"]


def load_strips(mat, layout_strips):
    return {k: Strip(mat, d) for k, d in layout_strips.items()}


def newell(pts):
    n = Vector((0, 0, 0))
    for i in range(len(pts)):
        a = pts[i]; b = pts[(i + 1) % len(pts)]
        n.x += (a.y - b.y) * (a.z + b.z); n.y += (a.z - b.z) * (a.x + b.x); n.z += (a.x - b.x) * (a.y + b.y)
    return n


def perp(ax, up=None):
    """ax에 수직인 단위 벡터 둘(e1, e2)."""
    upv = Vector(up) if up is not None else Vector((0, 1, 0))
    e1 = ax.cross(upv)
    if e1.length < 1e-4: e1 = ax.cross(Vector((1, 0, 0)))
    e1.normalize()
    e2 = e1.cross(ax).normalized()
    return e1, e2


class MB:
    def __init__(self, name, seed=1):
        self.name = name; self.v = []; self.f = []; self.uv = []; self.mi = []; self.sm = []; self.mats = []
        self.rnd = random.Random(seed)

    # ------------------------------------------------------------ 기본
    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def _m(self, mat):
        if mat not in self.mats: self.mats.append(mat)
        return self.mats.index(mat)

    def add(self, pts):
        b = len(self.v)
        self.v.extend(U2B(p) for p in pts)
        return b

    def add_b(self, pts):
        b = len(self.v)
        self.v.extend(Vector(p) for p in pts)
        return b

    def face(self, idx, uvs, mat, smooth=False, hint=None):
        idx = list(idx); uvs = list(uvs)
        n = newell([self.v[i] for i in idx])
        if n.length < 1e-9: return False
        if hint is not None and n.dot(U2B(hint)) < 0:
            idx.reverse(); uvs.reverse()
        self.f.append(idx); self.uv.append(uvs); self.mi.append(self._m(mat)); self.sm.append(smooth)
        return True

    def vrange(self, strip, B, fit=False, anchor="top"):
        if fit or B >= strip.vlen * 0.97: return strip.v_lo, strip.v_hi
        span = (strip.v_hi - strip.v_lo) * B / strip.vlen
        if anchor == "top": return strip.v_hi - span, strip.v_hi
        if anchor == "bottom": return strip.v_lo, strip.v_lo + span
        if anchor == "mid":
            m = (strip.v_lo + strip.v_hi) * 0.5
            return m - span / 2, m + span / 2
        o = self.rnd.uniform(0, (strip.v_hi - strip.v_lo) - span)
        return strip.v_lo + o, strip.v_lo + o + span

    def quad(self, pts, strip, hint, fit=False, anchor="top", uo=None, smooth=False):
        """pts = [왼아래, 오른아래, 오른위, 왼위] (왼→오른 = 텍스처 가로, 아래→위 = 세로)."""
        p = [Vector(q) for q in pts]
        A = ((p[1] - p[0]).length + (p[2] - p[3]).length) * 0.5
        B = ((p[3] - p[0]).length + (p[2] - p[1]).length) * 0.5
        if uo is None: uo = self.rnd.random()
        u1 = uo + A / strip.ulen
        vlo, vhi = self.vrange(strip, B, fit, anchor)
        b = self.add(p)
        self.face([b, b + 1, b + 2, b + 3], [(uo, vlo), (u1, vlo), (u1, vhi), (uo, vhi)], strip.mat, smooth, hint)

    def tri(self, pts, strip, hint, anchor="rand"):
        p = [Vector(q) for q in pts]
        uo = self.rnd.random()
        A = (p[1] - p[0]).length; B = (p[2] - p[0]).length
        vlo, vhi = self.vrange(strip, B, False, anchor)
        b = self.add(p)
        self.face([b, b + 1, b + 2], [(uo, vlo), (uo + A / strip.ulen, vlo), (uo, vhi)], strip.mat, False, hint)

    def poly(self, pts, strip, hint, uaxis=None, fit=False, anchor="mid", uo=None):
        """평면 다각형(평면 투영 UV)."""
        p = [Vector(q) for q in pts]
        n = newell(p)
        if n.length < 1e-9: return
        n.normalize()
        eu = Vector(uaxis).normalized() if uaxis is not None else (p[1] - p[0]).normalized()
        ev = n.cross(eu).normalized()
        if ev.y < -1e-4: ev = -ev
        a = [(q - p[0]).dot(eu) for q in p]; bb = [(q - p[0]).dot(ev) for q in p]
        a0, b0 = min(a), min(bb); B = max(bb) - b0
        if uo is None: uo = self.rnd.random()
        vlo, vhi = self.vrange(strip, B, fit, anchor)
        uvs = [(uo + (x - a0) / strip.ulen, vlo + (vhi - vlo) * ((y - b0) / B if B > 1e-6 else 0)) for x, y in zip(a, bb)]
        b = self.add(p)
        self.face(list(range(b, b + len(p))), uvs, strip.mat, False, hint)

    # ------------------------------------------------------------ 상자·각재
    def box(self, lo, hi, strip, skip=(), ualong="auto", fit=False, anchor="top", uo=None, face_strips=None):
        lo = list(lo); hi = list(hi)
        for i in range(3):
            if lo[i] > hi[i]: lo[i], hi[i] = hi[i], lo[i]
        if uo is None: uo = self.rnd.random()
        names = "xyz"
        for d in range(3):
            for sgn in (1, -1):
                nm = ("+" if sgn > 0 else "-") + names[d]
                if nm in skip: continue
                inpl = [i for i in range(3) if i != d]
                if ualong != "auto" and names.index(ualong) in inpl:
                    ua = names.index(ualong); va = [i for i in inpl if i != ua][0]
                elif 1 in inpl:
                    va = 1; ua = [i for i in inpl if i != 1][0]
                else:
                    ua, va = (0, 2) if (hi[0] - lo[0]) >= (hi[2] - lo[2]) else (2, 0)

                def P(u, v):
                    q = [0, 0, 0]; q[d] = hi[d] if sgn > 0 else lo[d]; q[ua] = u; q[va] = v
                    return q
                hint = [0, 0, 0]; hint[d] = sgn
                st = (face_strips or {}).get(nm, strip)
                self.quad([P(lo[ua], lo[va]), P(hi[ua], lo[va]), P(hi[ua], hi[va]), P(lo[ua], hi[va])], st, hint, fit, anchor, uo + lo[ua] / st.ulen if ualong != "auto" else uo)

    def beam(self, p0, p1, w, h, strip, up=(0, 1, 0), caps=True, fit=False, anchor="rand", uo=None):
        """두 점을 잇는 각재(폭 w × 높이 h). 텍스처 가로 = 길이 방향."""
        p0 = Vector(p0); p1 = Vector(p1)
        a = p1 - p0; L = a.length
        if L < 1e-5: return
        ax = a / L
        side, u2 = perp(ax, up)
        s = side * (w / 2); t = u2 * (h / 2)
        if uo is None: uo = self.rnd.random()
        self.quad([p0 - s + t, p1 - s + t, p1 + s + t, p0 + s + t], strip, u2, fit, anchor, uo)
        self.quad([p0 - s - t, p1 - s - t, p1 + s - t, p0 + s - t], strip, -u2, fit, anchor, uo)
        self.quad([p0 + s - t, p1 + s - t, p1 + s + t, p0 + s + t], strip, side, fit, "top" if anchor == "rand" else anchor, uo)
        self.quad([p0 - s - t, p1 - s - t, p1 - s + t, p0 - s + t], strip, -side, fit, "top" if anchor == "rand" else anchor, uo)
        if caps:
            self.quad([p0 - s - t, p0 + s - t, p0 + s + t, p0 - s + t], strip, -ax, False, "rand")
            self.quad([p1 - s - t, p1 + s - t, p1 + s + t, p1 - s + t], strip, ax, False, "rand")

    # ------------------------------------------------------------ 둥근 것
    def tube(self, p0, p1, r, strip, n=6, r1=None, caps=False, uo=None, up=None, cap_strip=None):
        p0 = Vector(p0); p1 = Vector(p1)
        a = p1 - p0; L = a.length
        if L < 1e-5: return
        ax = a / L
        e1, e2 = perp(ax, up)
        if r1 is None: r1 = r
        dirs = [e1 * math.cos(2 * math.pi * k / n) + e2 * math.sin(2 * math.pi * k / n) for k in range(n)]
        b = self.add([p0 + d * r for d in dirs] + [p1 + d * r1 for d in dirs])
        if uo is None: uo = self.rnd.random()
        u1 = uo + L / strip.ulen
        frac = min(1.0, 2 * math.pi * max(r, r1) / strip.vlen)
        vlo = strip.v_lo + (strip.v_hi - strip.v_lo) * (1 - frac) * self.rnd.random()
        dv = (strip.v_hi - strip.v_lo) * frac / n
        for k in range(n):
            k1 = (k + 1) % n
            self.face([b + k, b + k1, b + n + k1, b + n + k], [(uo, vlo + dv * k), (uo, vlo + dv * (k + 1)), (u1, vlo + dv * (k + 1)), (u1, vlo + dv * k)],
                      strip.mat, True, dirs[k] + dirs[k1])
        if caps:
            cs = cap_strip or strip
            for (c, rr, hn) in ((p0, r, -ax), (p1, r1, ax)):
                if rr < 1e-4: continue
                self.disc(c, hn, rr, cs, n, e1, e2)

    def disc(self, c, normal, r, strip, n=12, e1=None, e2=None):
        c = Vector(c); nrm = Vector(normal).normalized()
        if e1 is None: e1, e2 = perp(nrm)
        pts = [c + (e1 * math.cos(2 * math.pi * k / n) + e2 * math.sin(2 * math.pi * k / n)) * r for k in range(n)]
        sc = min(1.0, strip.vlen * 0.48 / r)
        um = self.rnd.random(); vm = (strip.v_lo + strip.v_hi) * 0.5; vs = (strip.v_hi - strip.v_lo) / strip.vlen
        uvs = [(um + r * sc * math.cos(2 * math.pi * k / n) / strip.ulen, vm + r * sc * math.sin(2 * math.pi * k / n) * vs) for k in range(n)]
        b = self.add(pts)
        self.face(list(range(b, b + n)), uvs, strip.mat, False, nrm)

    def polytube(self, pts, r, strip, n=5, caps=False):
        pts = [Vector(p) for p in pts]
        m = len(pts)
        rings = []; us = [0.0]
        for i in range(m):
            d = (pts[min(i + 1, m - 1)] - pts[max(i - 1, 0)]).normalized()
            e1, e2 = perp(d)
            rings.append([pts[i] + (e1 * math.cos(2 * math.pi * k / n) + e2 * math.sin(2 * math.pi * k / n)) * r for k in range(n)])
            if i > 0: us.append(us[-1] + (pts[i] - pts[i - 1]).length / strip.ulen)
        b = self.add([p for ring in rings for p in ring])
        uo = self.rnd.random()
        frac = min(1.0, 2 * math.pi * r / strip.vlen)
        dv = (strip.v_hi - strip.v_lo) * frac / n
        for i in range(m - 1):
            for k in range(n):
                k1 = (k + 1) % n
                c = (pts[i] + pts[i + 1]) * 0.5
                hint = (rings[i][k] + rings[i][k1]) * 0.5 - pts[i]
                self.face([b + i * n + k, b + i * n + k1, b + (i + 1) * n + k1, b + (i + 1) * n + k],
                          [(uo + us[i], strip.v_lo + dv * k), (uo + us[i], strip.v_lo + dv * (k + 1)), (uo + us[i + 1], strip.v_lo + dv * (k + 1)), (uo + us[i + 1], strip.v_lo + dv * k)],
                          strip.mat, True, hint)

    def torus(self, c, axis, R, r, strip, n1=16, n2=8, arc=1.0, a0=0.0, sx=1.0):
        """sx: e1 방향 지름 배율(타원 고리)."""
        c = Vector(c); ax = Vector(axis).normalized()
        e1, e2 = perp(ax)
        closed = arc >= 0.999
        m1 = n1 if closed else n1 + 1
        P = []; C = []
        for i in range(m1):
            a = a0 + 2 * math.pi * arc * i / n1
            rad = e1 * math.cos(a) * sx + e2 * math.sin(a)
            ci = c + rad * R
            rn = (e1 * math.cos(a) + e2 * math.sin(a))
            C.append(ci)
            P.append([ci + (rn * math.cos(2 * math.pi * j / n2) + ax * math.sin(2 * math.pi * j / n2)) * r for j in range(n2)])
        b = self.add([p for ring in P for p in ring])
        uo = self.rnd.random(); du = 2 * math.pi * R * arc / n1 / strip.ulen
        frac = min(1.0, 2 * math.pi * r / strip.vlen); dv = (strip.v_hi - strip.v_lo) * frac / n2
        vb = strip.v_lo + (strip.v_hi - strip.v_lo) * (1 - frac) * 0.5
        for i in range(n1):
            i1 = (i + 1) % m1
            for j in range(n2):
                j1 = (j + 1) % n2
                hint = (P[i][j] + P[i][j1] + P[i1][j] + P[i1][j1]) * 0.25 - (C[i] + C[i1]) * 0.5
                self.face([b + i * n2 + j, b + i1 * n2 + j, b + i1 * n2 + j1, b + i * n2 + j1],
                          [(uo + du * i, vb + dv * j), (uo + du * (i + 1), vb + dv * j), (uo + du * (i + 1), vb + dv * (j + 1)), (uo + du * i, vb + dv * (j + 1))],
                          strip.mat, True, hint)

    def sphere(self, c, r, strip, n1=10, n2=6, lat0=-90.0, lat1=90.0, scale=(1, 1, 1)):
        c = Vector(c)
        P = []
        for j in range(n2 + 1):
            la = math.radians(lat0 + (lat1 - lat0) * j / n2)
            P.append([c + Vector((math.cos(la) * math.cos(2 * math.pi * i / n1) * r * scale[0], math.sin(la) * r * scale[1], math.cos(la) * math.sin(2 * math.pi * i / n1) * r * scale[2])) for i in range(n1)])
        b = self.add([p for ring in P for p in ring])
        um = self.rnd.random(); vm = (strip.v_lo + strip.v_hi) * 0.5
        for j in range(n2):
            for i in range(n1):
                i1 = (i + 1) % n1
                idx = [b + j * n1 + i, b + j * n1 + i1, b + (j + 1) * n1 + i1, b + (j + 1) * n1 + i]
                pts = [P[j][i], P[j][i1], P[j + 1][i1], P[j + 1][i]]
                uv = [(um + (q.x - c.x) / strip.ulen, vm + (q.y - c.y) / strip.vlen * (strip.v_hi - strip.v_lo) * 0.45 / max(1.0, r / strip.vlen * 1.0)) for q in pts]
                hint = (pts[0] + pts[1] + pts[2] + pts[3]) * 0.25 - c
                # 극에서는 삼각형
                if (pts[0] - pts[1]).length < 1e-6: idx = [idx[0], idx[2], idx[3]]; uv = [uv[0], uv[2], uv[3]]
                elif (pts[2] - pts[3]).length < 1e-6: idx = idx[:3]; uv = uv[:3]
                self.face(idx, uv, strip.mat, True, hint)

    def loft(self, rings, strip, vt=None, smooth=True, closed=True, uo=None, fit_v=True, hint_out=True, strips=None, center=None):
        """닫힌 고리들을 차례로 잇는다. 가로 = 둘레, 세로 = 고리 순서(vt: 고리마다 0~1, 띠 안 위치)."""
        rings = [[Vector(p) for p in ring] for ring in rings]
        n = len(rings[0]); m = len(rings)
        if vt is None: vt = [i / (m - 1) for i in range(m)]
        per = [0.0]
        for k in range(n if closed else n - 1):
            per.append(per[-1] + (rings[0][(k + 1) % n] - rings[0][k]).length)
        if uo is None: uo = self.rnd.random()
        b = self.add([p for ring in rings for p in ring])
        cents = [sum(ring, Vector((0, 0, 0))) / n for ring in rings]
        for i in range(m - 1):
            st = strips[i] if strips else strip
            v0 = st.v_lo + (st.v_hi - st.v_lo) * vt[i]; v1 = st.v_lo + (st.v_hi - st.v_lo) * vt[i + 1]
            for k in range(n if closed else n - 1):
                k1 = (k + 1) % n
                cen = Vector(center) if center is not None else (cents[i] + cents[i + 1]) * 0.5
                hint = (rings[i][k] + rings[i][k1] + rings[i + 1][k] + rings[i + 1][k1]) * 0.25 - cen
                if not hint_out: hint = -hint
                self.face([b + i * n + k, b + i * n + k1, b + (i + 1) * n + k1, b + (i + 1) * n + k],
                          [(uo + per[k] / st.ulen, v0), (uo + per[k + 1] / st.ulen, v0), (uo + per[k + 1] / st.ulen, v1), (uo + per[k] / st.ulen, v1)],
                          st.mat, smooth, hint)

    # ------------------------------------------------------------ 조립 부품
    def rail(self, pts, strip, h=1.05, rails=(1.05, 0.55), spacing=1.5, post=0.04, bar=0.035, closed=False, ends=True):
        """난간: 바닥 꼭짓점 줄(pts)을 따라 기둥과 가로대."""
        pts = [Vector(p) for p in pts]
        segs = list(zip(pts[:-1], pts[1:])) + ([(pts[-1], pts[0])] if closed else [])
        upv = Vector((0, 1, 0))
        for si, (a, b) in enumerate(segs):
            L = (b - a).length
            if L < 1e-4: continue
            n = max(1, int(math.ceil(L / spacing)))
            for k in range(n + (1 if (si == len(segs) - 1 and not closed and ends) else 0)):
                if k == 0 and si == 0 and not ends and not closed: continue
                p = a + (b - a) * (k / n)
                self.beam(p, p + upv * h, post, post, strip, up=(b - a), caps=False)
            for rh in rails:
                self.beam(a + upv * rh, b + upv * rh, bar, bar, strip, caps=False)

    def ladder(self, p0, p1, strip, width=0.42, step=0.3, side=None, bar=0.04, rung=0.022):
        """수직(또는 비스듬한) 사다리. side = 가로 방향."""
        p0 = Vector(p0); p1 = Vector(p1)
        ax = (p1 - p0); L = ax.length; ax /= L
        sd = Vector(side).normalized() if side is not None else perp(ax)[0]
        for s in (-1, 1):
            self.beam(p0 + sd * (s * width / 2), p1 + sd * (s * width / 2), bar, bar, strip, up=sd, caps=False)
        n = int(L / step)
        for k in range(1, n + 1):
            c = p0 + ax * (k * L / (n + 1))
            self.beam(c - sd * (width / 2), c + sd * (width / 2), rung, rung, strip, up=ax, caps=False)

    def stair(self, p0, p1, strip, tread_strip, width=0.8, rise=0.21, rails=True, rail_strip=None, both=True, tread_t=0.03, stringer=(0.05, 0.22)):
        """비스듬한 계단: p0(아래 가운데) → p1(위 가운데)."""
        p0 = Vector(p0); p1 = Vector(p1)
        d = p1 - p0
        hor = Vector((d.x, 0, d.z)); run = hor.length; hdir = hor / run
        sd = Vector((hdir.z, 0, -hdir.x))
        n = max(2, int(round(d.y / rise)))
        for s in (-1, 1):
            self.beam(p0 + sd * (s * width / 2), p1 + sd * (s * width / 2), stringer[0], stringer[1], strip, up=(0, 1, 0), caps=True)
        tw = run / n * 1.05
        for k in range(1, n):
            c = p0 + d * (k / n)
            a = c - hdir * (tw / 2); b = c + hdir * (tw / 2)
            # 디딤판: 얇은 판(위·아래·앞)
            self.beam(a, b, width - 0.04, tread_t, tread_strip, up=(0, 1, 0), caps=True)
        if rails:
            rs = rail_strip or strip
            upv = Vector((0, 1, 0))
            for s in ((-1, 1) if both else (1,)):
                o = sd * (s * width / 2)
                m = max(2, int(math.ceil(d.length / 1.4)))
                for k in range(m + 1):
                    q = p0 + d * (k / m) + o
                    self.beam(q, q + upv * 1.0, 0.035, 0.035, rs, up=hdir, caps=False)
                self.beam(p0 + o + upv * 1.0, p1 + o + upv * 1.0, 0.04, 0.04, rs, caps=False)
                self.beam(p0 + o + upv * 0.52, p1 + o + upv * 0.52, 0.03, 0.03, rs, caps=False)

    def deck(self, x0, x1, z0, z1, y, strip, lane=None, down=False):
        """평평한 갑판: 짧은 쪽을 띠 폭으로 나눠 붙인다(이웃 줄은 뒤집어 이음매 없이)."""
        lane = lane or strip.vlen
        if (x1 - x0) >= (z1 - z0):
            n = max(1, int(math.ceil((z1 - z0) / lane)))
            for k in range(n):
                a = z0 + (z1 - z0) * k / n; b = z0 + (z1 - z0) * (k + 1) / n
                if k % 2: a, b = b, a
                self.quad([(x0, y, a), (x1, y, a), (x1, y, b), (x0, y, b)], strip, (0, -1 if down else 1, 0), True, uo=x0 / strip.ulen)
        else:
            n = max(1, int(math.ceil((x1 - x0) / lane)))
            for k in range(n):
                a = x0 + (x1 - x0) * k / n; b = x0 + (x1 - x0) * (k + 1) / n
                if k % 2: a, b = b, a
                self.quad([(a, y, z0), (a, y, z1), (b, y, z1), (b, y, z0)], strip, (0, -1 if down else 1, 0), True, uo=z0 / strip.ulen)

    # ------------------------------------------------------------ 글자
    def text(self, s, origin, normal, up, height, strip, align="l", offset=0.006, squeeze=1.0):
        """평면 글자(메시). normal = 보는 쪽을 향한 면 방향, up = 글자 위 방향(둘 다 유니티 좌표). 폭을 돌려준다."""
        vs, polys, w = text2d(s, height)
        w *= squeeze
        nb = U2B(normal).normalized(); ub = U2B(up).normalized()
        rb = ub.cross(nb).normalized() * (-1.0 if MIRROR else 1.0)
        ob = U2B(origin) + nb * offset
        if align == "c": ob = ob - rb * (w / 2)
        elif align == "r": ob = ob - rb * w
        b = self.add_b([ob + rb * (x * squeeze) + ub * y for (x, y) in vs])
        um = self.rnd.random(); vm = (strip.v_lo + strip.v_hi) * 0.5; vs_ = (strip.v_hi - strip.v_lo) / strip.vlen
        for p in polys:
            self.face([b + i for i in p], [(um + vs[i][0] / strip.ulen, vm + (vs[i][1] - height / 2) * vs_ * min(1.0, strip.vlen * 0.9 / height)) for i in p], strip.mat, False, normal)
        return w

    def text_fn(self, s, height, strip, fn, hint_fn):
        """곡면 글자: fn(gx, gy) → 유니티 좌표 점, hint_fn(gx) → 바깥 방향."""
        vs, polys, w = text2d(s, height)
        b = self.add([fn(x, y) for (x, y) in vs])
        um = self.rnd.random(); vm = (strip.v_lo + strip.v_hi) * 0.5; vs_ = (strip.v_hi - strip.v_lo) / strip.vlen
        for p in polys:
            cx = sum(vs[i][0] for i in p) / len(p)
            self.face([b + i for i in p], [(um + vs[i][0] / strip.ulen, vm + (vs[i][1] - height / 2) * vs_ * min(1.0, strip.vlen * 0.9 / height)) for i in p], strip.mat, False, hint_fn(cx))
        return w

    # ------------------------------------------------------------ 마무리
    def build(self, materials):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(v) for v in self.v], [], self.f)
        me.polygons.foreach_set("material_index", self.mi)
        me.polygons.foreach_set("use_smooth", self.sm)
        uvl = me.uv_layers.new(name="UVMap")
        flat = []
        for uvs in self.uv:
            for (u, v) in uvs: flat.extend((u, v))
        uvl.data.foreach_set("uv", flat)
        for m in self.mats: me.materials.append(materials[m])
        me.update()
        bad = me.validate(verbose=False)
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        ob["tris"] = self.tris()
        if bad: print("[meshlib] 경고: validate 가 메시를 고쳤다", self.name)
        return ob


_FONT = None
_CAP = {}


def _font():
    global _FONT
    if _FONT is None:
        for p in ("C:/Windows/Fonts/arialbd.ttf",):
            if os.path.exists(p):
                _FONT = bpy.data.fonts.load(p); break
        else:
            _FONT = False
    return _FONT


def _text_mesh(s):
    cu = bpy.data.curves.new("txt", "FONT")
    cu.body = s; cu.resolution_u = 2; cu.fill_mode = "FRONT"
    f = _font()
    if f: cu.font = f
    ob = bpy.data.objects.new("txt", cu)
    bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    vs = [(v.co.x, v.co.y) for v in me.vertices]
    polys = [list(p.vertices) for p in me.polygons]
    bpy.data.objects.remove(ob); bpy.data.curves.remove(cu); bpy.data.meshes.remove(me)
    return vs, polys


def text2d(s, height):
    if "cap" not in _CAP:
        vs, _ = _text_mesh("H")
        _CAP["cap"] = max(v[1] for v in vs) - min(v[1] for v in vs)
    vs, polys = _text_mesh(s)
    k = height / _CAP["cap"]
    x0 = min(v[0] for v in vs)
    vs = [((x - x0) * k, y * k) for (x, y) in vs]
    return vs, polys, max(v[0] for v in vs)


# ---------------------------------------------------------------- 재질·내보내기
def tex_material(name, texdir, base):
    """base = 'Ship_Hull' → <texdir>/Ship_Hull_BaseColor.png 등. 미리보기용 노드도 엮는다."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")

    def img(suffix, cs):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(os.path.join(texdir, base + suffix), check_existing=True)
        n.image.colorspace_settings.name = cs
        n.image.alpha_mode = "CHANNEL_PACKED"
        return n
    c = img("_BaseColor.png", "sRGB")
    nt.links.new(c.outputs["Color"], bsdf.inputs["Base Color"])
    nm = img("_Normal.png", "Non-Color")
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(nm.outputs["Color"], nmap.inputs["Color"]); nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    mk = img("_Mask.png", "Non-Color")
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(mk.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
    nt.links.new(mk.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return m


def flat_material(name, color, emission=0.0, rough=0.4, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if emission > 0:
        bsdf.inputs["Emission Color"].default_value = (*color, 1)
        bsdf.inputs["Emission Strength"].default_value = emission
    m.diffuse_color = (*color, 1)
    return m


def report(obs):
    """객체마다 삼각형 수와 유니티 좌표 경계."""
    out = []
    tot = 0
    for ob in obs:
        me = ob.data
        t = sum(len(p.vertices) - 2 for p in me.polygons)
        tot += t
        us = [B2U(ob.matrix_world @ v.co) for v in me.vertices]
        lo = [min(u[i] for u in us) for i in range(3)]; hi = [max(u[i] for u in us) for i in range(3)]
        out.append((ob.name, t, [round(x, 2) for x in lo], [round(x, 2) for x in hi], [m.name for m in me.materials]))
    return out, tot


def export_fbx(path, obs):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in obs: ob.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                             mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             embed_textures=False)
