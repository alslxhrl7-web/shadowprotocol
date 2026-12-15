# VARCO에서 뽑은 문짝 GLB(varco/door_steel.glb · door_office.glb)를 게임용으로 다듬는다. build_doors.py가 부른다.
# 원본 상태: 높이 1로 맞춘 한 덩어리(1만 삼각형), 두께가 실제의 3배쯤, 면이 울퉁불퉁, 손잡이·경첩이 한 덩어리로 붙음, 창이 막힌 그림.
# 하는 일(문짝마다)
#   1) 앞·뒤 면을 광선으로 다시 뜬다(텍셀마다 깊이 + 원본 UV) → 색·법선·금속/매끈함을 문짝 한 면 전체에 맞춘 새 텍스처로 다시 굽는다(앞 = 왼쪽 반, 뒤 = 오른쪽 반)
#   2) 깊이를 단계로 고른다: 큰 면은 완전히 평평하게, 테두리·킥 플레이트는 얇은 단(1.5 mm 단위), 창은 10 mm 오목. 모서리는 곧은 상자
#   3) 손잡이·경첩(8 mm 넘게 튀어나온 것)은 떼어 내고 그 자리의 색·법선을 둘레에서 메운다 → 손잡이·경첩·클로저는 build_doors.py의 부품으로 단다
#   4) 창: 흰 판으로 구워진 유리를 어두운 유리색·매끈함으로 손질(밤 조명에서 하얗게 뜨지 않게)
#   5) 평평한 곳을 합쳐 삼각형을 줄인다(limited dissolve). 결과는 단위 상자(x 0..1 너비: 0 경첩 쪽, y 0..1 높이, z 0..1 두께: 1 = 앞면) 메시
# 결과를 varco/cache_<kind>.npz 로 남겨 GLB가 바뀌지 않으면 다시 굽지 않는다.
import bpy, bmesh, os, math, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TW, TH = 640, 1536            # 한 면 텍셀
GW, GH = 80, 192              # 메시 격자(칸 = 8 x 8 텍셀)
T_REAL = 0.045
VERSION = 6

def _img_np(im):
    w, h = im.size; a = np.empty(w * h * 4, dtype=np.float32); im.pixels.foreach_get(a); return a.reshape(h, w, 4)
def _save(arr, path, srgb):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3: arr = np.concatenate([arr, np.ones((h, w, 1), dtype=arr.dtype)], -1)
    im = bpy.data.images.new("tmp_bake", w, h, alpha=True)
    im.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    im.alpha_mode = "CHANNEL_PACKED"
    im.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel()); im.filepath_raw = path; im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)
def _fill(arr, mask):
    """mask 자리를 둘레 값으로 메운다(가장자리부터 안쪽으로 번짐)"""
    a = arr.copy(); m = mask.copy(); it = 0
    while m.any() and it < 400:
        known = (~m).astype(np.float32); acc = np.zeros_like(a); cnt = np.zeros(m.shape, dtype=np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1)):
            k = np.roll(known, (dy, dx), (0, 1)); cnt += k
            acc += np.roll(a * (known[..., None] if a.ndim == 3 else known), (dy, dx), (0, 1))
        new = m & (cnt > 0)
        if a.ndim == 3: a[new] = acc[new] / cnt[new][:, None]
        else: a[new] = acc[new] / cnt[new]
        m = m & ~new; it += 1
    return a
def _dilate(m, n):
    for _ in range(n):
        m = m | np.roll(m, 1, 0) | np.roll(m, -1, 0) | np.roll(m, 1, 1) | np.roll(m, -1, 1)
    return m
def _blur(a, n):
    for _ in range(n):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5.0
    return a

def _bake(glb, kind, tex_dir, cache):
    before = set(bpy.data.objects); bimg = set(bpy.data.images); bmat = set(bpy.data.materials); bme = set(bpy.data.meshes)
    bpy.ops.import_scene.gltf(filepath=glb)
    new = [o for o in set(bpy.data.objects) - before]
    ob = [o for o in new if o.type == "MESH"][0]; me = ob.data; me.calc_loop_triangles()
    V = np.array([tuple(ob.matrix_world @ v.co) for v in me.vertices], dtype=np.float64)
    tris = np.array([tuple(t.vertices) for t in me.loop_triangles], dtype=np.int64)
    uvl = me.uv_layers[0].data
    tuv = np.array([[tuple(uvl[l].uv) for l in t.loops] for t in me.loop_triangles], dtype=np.float64)
    src_tris = len(tris)
    img = {}
    for n in me.materials[0].node_tree.nodes:
        if n.type != "TEX_IMAGE" or n.image is None: continue
        to = [l.to_node.type + ":" + l.to_socket.name for o in n.outputs for l in o.links]
        if any("Base Color" in t for t in to): img["base"] = _img_np(n.image)
        elif any("NORMAL_MAP" in t for t in to): img["normal"] = _img_np(n.image)
        else: img.setdefault("orm", _img_np(n.image))
    P = V[tris]; e1 = P[:, 1] - P[:, 0]; e2 = P[:, 2] - P[:, 0]
    d1 = tuv[:, 1] - tuv[:, 0]; d2 = tuv[:, 2] - tuv[:, 0]
    det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]; det[np.abs(det) < 1e-12] = 1e-12
    Tn = (e1 * d2[:, 1:2] - e2 * d1[:, 1:2]) / det[:, None]; Bn = (e2 * d1[:, 0:1] - e1 * d2[:, 0:1]) / det[:, None]
    Nn = np.cross(e1, e2)
    for A in (Tn, Bn, Nn): A /= (np.linalg.norm(A, axis=1, keepdims=True) + 1e-12)
    bvh = BVHTree.FromPolygons([Vector(v) for v in V], [tuple(t) for t in tris])
    lo, hi = V.min(0), V.max(0)
    # 몸통 범위: 듬성한 광선으로 맞은 비율이 절반 넘는 열·행(옆으로 튀어나온 경첩 마디 제외)
    cw, ch = 130, 260; hit = np.zeros((ch, cw), bool)
    for j in range(ch):
        z = lo[2] + (hi[2] - lo[2]) * (j + 0.5) / ch
        for i in range(cw):
            x = lo[0] + (hi[0] - lo[0]) * (i + 0.5) / cw
            hit[j, i] = bvh.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))[0] is not None
    cols = np.where(hit.mean(0) > 0.6)[0]; rows = np.where(hit.mean(1) > 0.6)[0]
    x0 = lo[0] + (hi[0] - lo[0]) * (cols[0] + 0.6) / cw; x1 = lo[0] + (hi[0] - lo[0]) * (cols[-1] + 0.4) / cw
    z0 = lo[2] + (hi[2] - lo[2]) * (rows[0] + 0.6) / ch; z1 = lo[2] + (hi[2] - lo[2]) * (rows[-1] + 0.4) / ch
    out = {}
    for side, sy in (("front", -1.0), ("back", 1.0)):
        depth = np.full((TH, TW), np.nan); tri_i = np.zeros((TH, TW), np.int64); loc = np.zeros((TH, TW, 3))
        dirv = Vector((0, -sy, 0))
        for j in range(TH):
            z = z0 + (z1 - z0) * (j + 0.5) / TH
            for i in range(TW):
                h = bvh.ray_cast(Vector((x0 + (x1 - x0) * (i + 0.5) / TW, sy, z)), dirv)
                if h[0] is not None:
                    depth[j, i] = h[0].y * sy                                          # 가운데 평면에서 바깥으로 잰 거리
                    tri_i[j, i] = h[2]; loc[j, i] = h[0]
        miss = np.isnan(depth)
        plane = float(np.nanmedian(depth)); rel = np.where(miss, 0.0, depth - plane)
        # 원본 UV(무게중심 좌표) → 색·법선·ORM
        A = P[tri_i]; v0 = A[..., 1, :] - A[..., 0, :]; v1 = A[..., 2, :] - A[..., 0, :]; v2 = loc - A[..., 0, :]
        d00 = (v0 * v0).sum(-1); d01 = (v0 * v1).sum(-1); d11 = (v1 * v1).sum(-1); d20 = (v2 * v0).sum(-1); d21 = (v2 * v1).sum(-1)
        den = d00 * d11 - d01 * d01; den[np.abs(den) < 1e-18] = 1e-18
        b1 = (d11 * d20 - d01 * d21) / den; b2 = (d00 * d21 - d01 * d20) / den; b0 = 1 - b1 - b2
        U = tuv[tri_i]; uv = U[..., 0, :] * b0[..., None] + U[..., 1, :] * b1[..., None] + U[..., 2, :] * b2[..., None]
        def samp(im):
            h, w = im.shape[:2]
            px = np.clip((uv[..., 0] % 1.0) * w, 0, w - 1).astype(np.int64); py = np.clip((uv[..., 1] % 1.0) * h, 0, h - 1).astype(np.int64)
            return im[py, px, :3].astype(np.float64)
        base = samp(img["base"])
        orm = samp(img["orm"]) if "orm" in img else np.dstack([np.ones((TH, TW)), np.full((TH, TW), 0.6), np.zeros((TH, TW))])
        if "normal" in img:
            nt = samp(img["normal"]) * 2 - 1
            nw = Tn[tri_i] * nt[..., 0:1] + Bn[tri_i] * nt[..., 1:2] + Nn[tri_i] * nt[..., 2:3]
        else: nw = Nn[tri_i].copy()
        nts = np.stack([nw[..., 0], nw[..., 2], nw[..., 1] * sy], -1)                      # 새 접선 공간: U = +x, V = +z(위), N = 면 바깥
        nts[..., 2] = np.maximum(nts[..., 2], 0.25); nts /= np.linalg.norm(nts, axis=-1, keepdims=True)
        px = (np.arange(TW) + 0.5) / TW; py = (np.arange(TH) + 0.5) / TH
        prot0 = (rel > 0.008) | miss
        win = (rel < -0.004) & ~_dilate(prot0, 5)                                           # 창
        # (가) 손잡이: 튀어나온 곳의 둘레 상자를 넉넉히 잡아, 바로 아래의 깨끗한 면을 옮겨 붙인다(가장자리는 부드럽게 섞음)
        hm = prot0 & (px[None, :] > 0.12) & (px[None, :] < 0.95) & (py[:, None] > 0.30) & (py[:, None] < 0.70)
        handle = None; hrect = np.zeros((TH, TW), bool)
        if hm.sum() > 50:
            ys, xs = np.where(hm)
            handle = [float(xs.min() / TW), float((xs.max() + 1) / TW), float(ys.min() / TH), float((ys.max() + 1) / TH)]
            ax0 = max(int(xs.min() - 0.07 * TW), int(0.09 * TW)); ax1 = min(int(xs.max() + 0.07 * TW), int(0.955 * TW))
            ay0 = int(ys.min() - 0.030 * TH); ay1 = int(ys.max() + 0.030 * TH); hh = ay1 - ay0
            sh = hh + 24                                                                     # 아래로 이만큼 내려간 자리에서 가져온다
            wgt = np.zeros((TH, TW)); wgt[ay0:ay1, ax0:ax1] = 1.0; wgt = _blur(wgt, 10)
            wgt = np.maximum(wgt, (_dilate(hm, 10)).astype(np.float64))[..., None]
            def patch(a): return a * (1 - wgt) + np.roll(a, sh, 0) * wgt
            base = patch(base); orm = patch(orm); nts = patch(nts)
            hrect[ay0:ay1, ax0:ax1] = True
        # (나) 경첩: 양쪽 가장자리 띠에서 튀어나온 곳(얇은 날개 포함)을 세로 방향으로 이어 메운다(테두리는 위아래로 같은 모양)
        band = (px[None, :] < 0.075) | (px[None, :] > 0.925)
        with np.errstate(all="ignore"): colmed = np.nanmedian(np.where(miss, np.nan, rel), axis=0)
        lum = base.mean(-1); lmed = np.median(lum, axis=0)
        em = band & ((rel > colmed[None, :] + 0.0015) | prot0 | (np.abs(lum - lmed[None, :]) > 0.10))   # 색이 테두리와 다른 곳(은색 경첩 날개)도
        for _ in range(10): em = em | np.roll(em, 1, 0) | np.roll(em, -1, 0)
        em = em & band
        rows = np.arange(TH)
        for i in np.where(em.any(0))[0]:
            m = em[:, i]
            if m.all(): continue
            for a in (base, orm, nts):
                for c in range(3): a[m, i, c] = np.interp(rows[m], rows[~m], a[~m, i, c])
        # (다) 그 밖의 돌출부는 둘레 색으로 메움
        rest = _dilate(prot0 & ~hrect & ~em, 5) & ~hrect & ~em
        if rest.any(): base = _fill(base, rest); orm = _fill(orm, rest); nts = np.where(rest[..., None], np.array([0.0, 0.0, 1.0]), nts)
        prot = hrect | em | rest | _dilate(prot0, 5)
        nts /= (np.linalg.norm(nts, axis=-1, keepdims=True) + 1e-9)
        smooth = 1.0 - orm[..., 1]; metal = orm[..., 2]; ao = orm[..., 0]
        if win.any():
            if kind == "office":                                                           # 흰 판 → 어두운 불투명 유리
                lum = base.mean(-1, keepdims=True)
                glass = np.array([0.060, 0.085, 0.090]) * (0.75 + 0.5 * lum)
                base = np.where(win[..., None], glass, base)
            else: base = np.where(win[..., None], base * np.array([0.42, 0.50, 0.50]), base)
            smooth = np.where(win, 0.86, smooth); metal = np.where(win, 0.0, metal)
            nts = np.where(win[..., None], np.array([0.0, 0.0, 1.0]), nts)
        # 깊이 단계(격자 칸마다 가운데값) → 평평한 단
        relc = np.where(prot, np.nan, rel)
        blk = relc.reshape(GH, TH // GH, GW, TW // GW).transpose(0, 2, 1, 3).reshape(GH, GW, -1)
        with np.errstate(all="ignore"): cell = np.nanmedian(blk, axis=2)
        cell = _fill(np.nan_to_num(cell, nan=0.0), np.isnan(cell))
        q = np.round(np.clip(cell, 0.0, 0.0045) / 0.0015) * 0.0015
        q = np.where(cell < -0.004, -0.010, q)
        # 한 칸짜리 얼룩 없애기: 이웃 4칸이 모두 같은 값이면 따라간다
        for _ in range(2):
            nb = [np.roll(q, 1, 0), np.roll(q, -1, 0), np.roll(q, 1, 1), np.roll(q, -1, 1)]
            same = (nb[0] == nb[1]) & (nb[1] == nb[2]) & (nb[2] == nb[3])
            q = np.where(same, nb[0], q)
        out[side] = dict(base=base, nts=nts, metal=metal, smooth=smooth, ao=ao, q=q, handle=handle, plane=plane)
    name = "BgDoor_Varco" + kind.capitalize()
    f, b = out["front"], out["back"]
    _save(np.concatenate([f["base"], b["base"]], 1), os.path.join(tex_dir, name + "_BaseColor.png"), True)
    _save(np.concatenate([f["nts"], b["nts"]], 1) * 0.5 + 0.5, os.path.join(tex_dir, name + "_Normal.png"), False)
    mk = lambda d: np.stack([d["metal"], d["ao"], np.zeros_like(d["ao"]), d["smooth"]], -1)
    _save(np.concatenate([mk(f), mk(b)], 1), os.path.join(tex_dir, name + "_Mask.png"), False)
    np.savez(cache, version=VERSION, mtime=os.path.getmtime(glb), qf=f["q"], qb=b["q"], handle=np.array(f["handle"] if f["handle"] else [0, 0, 0, 0]),
             src_tris=src_tris, src_size=np.array([x1 - x0, z1 - z0, f["plane"] + b["plane"]]))
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    for coll, bef in ((bpy.data.meshes, bme), (bpy.data.materials, bmat), (bpy.data.images, bimg)):
        for x in set(coll) - bef: coll.remove(x)

def _mesh(kind, qf):
    """단위 상자 메시. 앞면 = 높이 격자(평평한 곳은 합침), 뒷면·옆면 = 판. 법선은 감는 방향으로 바깥을 향하게 직접 만든다"""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new("UVMap")
    h = np.zeros((GH + 1, GW + 1))
    pad = np.pad(qf, 1, mode="edge")
    h = np.maximum(np.maximum(pad[:-1, :-1], pad[1:, :-1]), np.maximum(pad[:-1, 1:], pad[1:, 1:]))      # 꼭짓점 높이 = 둘레 4칸 가운데 높은 것
    h[0, :] = 0; h[-1, :] = 0; h[:, 0] = 0; h[:, -1] = 0                                                 # 가장자리는 평면(옆면과 맞닿음)
    vs = [[bm.verts.new((i / GW, j / GH, 1.0 + h[j, i] / T_REAL)) for i in range(GW + 1)] for j in range(GH + 1)]
    for j in range(GH):
        for i in range(GW):
            fc = bm.faces.new((vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]))
            for l in fc.loops: l[uvl].uv = (l.vert.co.x * 0.5, l.vert.co.y)
    bm.normal_update(); bm.verts.ensure_lookup_table(); bm.edges.ensure_lookup_table()
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.8), use_dissolve_boundaries=False, verts=bm.verts[:], edges=bm.edges[:])
    def quad(pts, uvs):
        fc = bm.faces.new([bm.verts.new(p) for p in pts])
        for l, uv in zip(fc.loops, uvs): l[uvl].uv = uv
    quad([(1, 0, 0), (0, 0, 0), (0, 1, 0), (1, 1, 0)], [(1.0, 0), (0.5, 0), (0.5, 1), (1.0, 1)])           # 뒷면(법선 -z)
    e = 0.004
    quad([(0, 0, 0), (0, 0, 1), (0, 1, 1), (0, 1, 0)], [(e, 0), (e * 2, 0), (e * 2, 1), (e, 1)])           # 경첩 쪽 옆면
    quad([(1, 0, 1), (1, 0, 0), (1, 1, 0), (1, 1, 1)], [(0.5 - e * 2, 0), (0.5 - e, 0), (0.5 - e, 1), (0.5 - e * 2, 1)])
    quad([(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)], [(0, e), (0.5, e), (0.5, e * 2), (0, e * 2)])       # 아랫면
    quad([(0, 1, 1), (1, 1, 1), (1, 1, 0), (0, 1, 0)], [(0, 1 - e * 2), (0.5, 1 - e * 2), (0.5, 1 - e), (0, 1 - e)])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for fc in bm.faces: fc.smooth = False
    me = bpy.data.meshes.new("varco_" + kind); bm.to_mesh(me); n = len(bm.faces); bm.free()
    return me, n

def load_all(vdir, tex_dir, work):
    res = {}
    for kind in ("steel", "office"):
        glb = os.path.join(vdir, f"door_{kind}.glb")
        if not os.path.exists(glb): continue
        cache = os.path.join(vdir, f"cache_{kind}.npz"); name = "BgDoor_Varco" + kind.capitalize()
        ok = False
        if os.path.exists(cache) and os.path.exists(os.path.join(tex_dir, name + "_BaseColor.png")):
            c = np.load(cache); ok = int(c["version"]) == VERSION and abs(float(c["mtime"]) - os.path.getmtime(glb)) < 1
        if not ok:
            print("[doors] VARCO 문짝 다시 굽는 중:", kind); _bake(glb, kind, tex_dir, cache)
        c = np.load(cache)
        me, n = _mesh(kind, c["qf"])
        hd = [float(x) for x in c["handle"]]
        res[kind] = dict(mesh=me, mat=name, tris=n, handle=hd if hd[1] > hd[0] else None, src_tris=int(c["src_tris"]), src_size=[float(x) for x in c["src_size"]])
    return res
