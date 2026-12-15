# VARCO 3D로 뽑은 GLB를 Blender에서 다듬는 도구(build_hospital.py가 불러 쓴다)
#   불러오기 → 한 덩어리로 합침 → 떠 있는 군더더기 조각 제거 → 실제 치수로 맞춤 → 평평한 면을 평면에 붙임(모서리가 곧아진다)
#   → 바닥 맞춤 → 삼각형 줄이기 → 법선 정리. 좌표는 Blender(가로 X, 앞 −Y, 위 Z), 피벗은 바닥 가운데.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector

def load_glb(path, name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH"]
    bm = bmesh.new()
    for o in meshes:
        me = o.data.copy(); me.transform(o.matrix_world); bm.from_mesh(me); bpy.data.meshes.remove(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    for a in ("custom_normal",):
        if a in me.attributes: me.attributes.remove(me.attributes[a])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob

def _bm(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table(); return bm
def _done(ob, bm):
    bm.normal_update(); bm.to_mesh(ob.data); bm.free(); ob.data.update()
def bounds(ob):
    co = np.array([v.co[:] for v in ob.data.vertices]); return co.min(0), co.max(0)
def tris(ob):
    ob.data.calc_loop_triangles(); return len(ob.data.loop_triangles)

def drop_outliers(ob, axis=0, min_verts=0):
    """가장 큰 덩어리의 상자 밖(axis 방향)에 가운데가 있는 떠 있는 조각을 지운다(예: 문 옆에 뜬 번호판). 지운 조각 수를 돌려준다"""
    bm = _bm(ob); seen = set(); isl = []
    for v in bm.verts:
        if v.index in seen: continue
        st = [v]; seen.add(v.index); grp = []
        while st:
            x = st.pop(); grp.append(x)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen: seen.add(y.index); st.append(y)
        isl.append(grp)
    isl.sort(key=len, reverse=True)
    lo = min(v.co[axis] for v in isl[0]); hi = max(v.co[axis] for v in isl[0])
    kill = []
    for g in isl[1:]:
        c = sum(v.co[axis] for v in g) / len(g)
        if c < lo or c > hi or len(g) < min_verts: kill += g
    n = len([1 for g in isl[1:] if g[0] in kill]) if kill else 0
    if kill: bmesh.ops.delete(bm, geom=kill, context="VERTS")
    _done(ob, bm); return len(isl), n

def fit(ob, src_lo, src_hi, dst_lo, dst_hi):
    """축마다 따로 늘려 src 상자를 dst 상자에 맞춘다(None이면 그 축은 그대로)"""
    for v in ob.data.vertices:
        for i in range(3):
            if dst_lo[i] is None: continue
            t = (v.co[i] - src_lo[i]) / (src_hi[i] - src_lo[i]); v.co[i] = dst_lo[i] + t * (dst_hi[i] - dst_lo[i])
    ob.data.update()

def snap_planes(ob, tol=0.008, binw=0.002, min_frac=0.01, cos=0.92, axes=(0, 1, 2)):
    """축에 거의 나란한 면들이 몰려 있는 높이(평면)를 찾아, 그 면의 꼭짓점을 평면에 붙인다 → 울퉁불퉁한 평면이 펴지고 모서리가 곧아진다"""
    bm = _bm(ob); out = {}
    for ax in axes:
        fs = [f for f in bm.faces if abs(f.normal[ax]) > cos]
        if not fs: continue
        c = np.array([f.calc_center_median()[ax] for f in fs]); a = np.array([f.calc_area() for f in fs]); total = a.sum()
        if total <= 0: continue
        edges = np.arange(c.min() - binw, c.max() + 2 * binw, binw)
        h, _ = np.histogram(c, bins=edges, weights=a)
        k = max(1, int(round(tol / binw))); win = np.convolve(h, np.ones(2 * k + 1), mode="same")
        peaks = []; w = win.copy()
        while True:
            i = int(w.argmax())
            if w[i] <= 0 or w[i] < min_frac * total or len(peaks) > 60: break
            center = (edges[i] + edges[i + 1]) / 2; m = np.abs(c - center) <= tol
            if a[m].sum() > 0: peaks.append(float((c[m] * a[m]).sum() / a[m].sum()))
            w[max(0, i - 2 * k):i + 2 * k + 1] = 0
        peaks = np.array(sorted(peaks)); out[ax] = [round(p, 4) for p in peaks]
        if len(peaks) == 0: continue
        target = {}
        for f, cc in zip(fs, c):
            j = int(np.abs(peaks - cc).argmin())
            if abs(peaks[j] - cc) > tol: continue
            for v in f.verts:
                if abs(v.co[ax] - peaks[j]) > tol * 1.6: continue
                if v.index not in target or abs(v.co[ax] - peaks[j]) < abs(v.co[ax] - target[v.index]): target[v.index] = peaks[j]
        for i, p in target.items(): bm.verts[i].co[ax] = p
    _done(ob, bm); return out

def floor(ob, tol=0.012):
    for v in ob.data.vertices:
        if v.co.z < tol: v.co.z = 0.0
    ob.data.update()

def top_plane(ob, z0, z1, cos=0.85):
    """위를 보는 면이 가장 많이 몰린 높이(z0~z1 사이) — 의자 앉는 면 높이를 잰다"""
    bm = _bm(ob); fs = [f for f in bm.faces if f.normal.z > cos and z0 <= f.calc_center_median().z <= z1]
    c = np.array([f.calc_center_median().z for f in fs]); a = np.array([f.calc_area() for f in fs]); bm.free()
    h, e = np.histogram(c, bins=40, weights=a); i = int(h.argmax()); m = (c >= e[max(0, i - 1)]) & (c <= e[min(len(e) - 1, i + 2)])
    return float((c[m] * a[m]).sum() / a[m].sum())

def decimate(ob, target):
    n = tris(ob)
    if n <= target: return n
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.selected_objects: o.select_set(False)
    ob.select_set(True)
    m = ob.modifiers.new("dec", "DECIMATE"); m.decimate_type = "COLLAPSE"; m.ratio = target / n; m.delimit = {"UV"} if hasattr(m, "delimit") else set()
    bpy.ops.object.modifier_apply(modifier=m.name)
    return tris(ob)

def finish(ob, sharp_deg=38):
    bm = _bm(ob)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)
    for f in bm.faces: f.smooth = True
    _done(ob, bm)
    ob.data.set_sharp_from_angle(angle=math.radians(sharp_deg))

def dissolve_planar(ob, deg=2.0):
    """평면에 붙인 뒤: 같은 평면 위의 잔 삼각형을 큰 면으로 합친다(UV 경계는 지킨다) → 삼각형이 줄고 모서리가 한 줄로 곧아진다"""
    bm = _bm(ob)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(deg), use_dissolve_boundaries=False, verts=bm.verts, edges=bm.edges, delimit={"UV"})
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    _done(ob, bm); return tris(ob)

def box_object(name, lo, hi, mat):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=[hi[i] - lo[i] for i in range(3)], verts=bm.verts); bmesh.ops.translate(bm, vec=[(hi[i] + lo[i]) / 2 for i in range(3)], verts=bm.verts)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); me.materials.append(mat)
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob

def mirrored_copy(ob, name, axis=0):
    """거울 복사(한 짝 → 맞은편 짝). 면 방향을 다시 뒤집어 겉이 밖을 보게 한다"""
    bm = _bm(ob)
    for v in bm.verts: v.co[axis] = -v.co[axis]
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.normal_update(); bm.to_mesh(me); bm.free()
    for m in ob.data.materials: me.materials.append(m)
    o2 = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o2); return o2
