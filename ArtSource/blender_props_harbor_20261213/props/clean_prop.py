# VARCO 소품 메시 다듬기 (Blender 5.2, -b --factory-startup --python clean_prop.py -- <in.fbx> <out.fbx> <out.npz> <preset>)
# UV·객체/메시/재질 이름은 그대로 두고 형상만 고친다.
#  1) 갈라진 정점 합치기  2) 평평해야 할 면(물결진 평면)을 평면으로 펴기 — 찌그러짐(매끈한 오목·볼록 섬)은 메워 편다,
#     곡면 조각은 2차 곡면 맞춤 검사로 제외  3) 곡면의 잔물결은 Taubin 평활(부피 유지)  4) 각진 모서리 날카롭게 + 면적 가중 법선
import bpy, bmesh, sys, json, math
import numpy as np
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
SRC, DST, NPZ, PRESET = a[0], a[1], a[2], a[3]

P = dict(merge=0.0004, ang=9.0, dist=0.004, minArea=0.003, minFaces=4, maxMove=0.012,
         dent=0.0, dentTilt=55.0, mergeAng=4.0, mergeDist=0.006, taubin=2, sharp=32.0, planar=True, curvedTest=True)
PRESETS = {
    "camera":   dict(minArea=0.0008, dist=0.002, maxMove=0.006),
    "laser":    dict(minArea=0.0008, dist=0.002, maxMove=0.006),
    "desk":     dict(dent=0.01, curvedTest=False),
    "drums":    dict(ang=5.0, dist=0.003, taubin=4, sharp=40.0),
    "forklift": dict(taubin=2, dent=0.008),
    "lockers":  dict(curvedTest=False, ang=11.0, dist=0.008, dent=0.03, maxMove=0.03, taubin=1),
    "pallets":  dict(curvedTest=False, ang=10.0, dist=0.006, dent=0.012, maxMove=0.015),
    "server":   dict(curvedTest=False, dent=0.012, maxMove=0.015),
    "tarp":     dict(planar=False, taubin=3, sharp=55.0),
    "crate":    dict(curvedTest=False, dent=0.015, maxMove=0.015),
    "bins":     dict(curvedTest=False, dent=0.01),
    "shelf":    dict(curvedTest=False, dent=0.01),
    "wall":     dict(curvedTest=False, dent=0.02, maxMove=0.02),
    "datacore": dict(minArea=0.0015),
}
P.update(PRESETS.get(PRESET, {}))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
me = obj.data
names = dict(obj=obj.name, mesh=me.name, mats=[m.name for m in me.materials if m])
size = max(obj.dimensions)

bm = bmesh.new(); bm.from_mesh(me)
v0 = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=P["merge"])
bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
orig = np.array([v.co[:] for v in bm.verts])

def dihedral(e):
    if len(e.link_faces) != 2: return 180.0
    return math.degrees(e.link_faces[0].normal.angle(e.link_faces[1].normal, 0.0))

sharpE = {e.index: dihedral(e) for e in bm.edges}
region = [-1] * len(bm.faces)
planes = []  # (n, d, area)
log = dict(preset=PRESET, verts_before=v0, verts_after=len(bm.verts), regions=0, rejected_curved=0, dent_faces=0)

def fit_plane(fs):
    pts, w = [], []
    for f in fs:
        for v in f.verts: pts.append(v.co[:]); w.append(f.calc_area())
    pts = np.array(pts); w = np.array(w) + 1e-12
    c = (pts * w[:, None]).sum(0) / w.sum()
    q = pts - c
    cov = (q * w[:, None]).T @ q
    ev, evec = np.linalg.eigh(cov)
    n = evec[:, 0]
    avg = np.array(sum((f.normal * f.calc_area() for f in fs), Vector()))
    if n @ avg < 0: n = -n
    return n, float(n @ c), pts

def is_curved(n, d, pts):
    # 평면 좌표로 바꿔 높이 h = 2차식(u,v) 맞춤. 2차식이 잔차를 크게 줄이고 곡률 반지름이 작으면 곡면 조각
    h = pts @ n - d
    if np.sqrt((h ** 2).mean()) < 4e-4: return False
    t1 = np.cross(n, [1, 0, 0] if abs(n[0]) < 0.9 else [0, 1, 0]); t1 /= np.linalg.norm(t1); t2 = np.cross(n, t1)
    u, v = pts @ t1, pts @ t2
    u -= u.mean(); v -= v.mean()
    A = np.stack([u * u, u * v, v * v, u, v, np.ones_like(u)], 1)
    coef, *_ = np.linalg.lstsq(A, h, rcond=None)
    r2 = ((A @ coef - h) ** 2).mean(); r1 = (h ** 2).mean()
    H = np.array([[2 * coef[0], coef[1]], [coef[1], 2 * coef[2]]])
    k = np.abs(np.linalg.eigvalsh(H)).max()
    return r2 < 0.35 * r1 and k > 1.0 / 3.0  # 반지름 3m보다 휘어 있고 2차식으로 잘 설명됨

if P["planar"]:
    order = sorted(bm.faces, key=lambda f: -f.calc_area())
    cosT = math.cos(math.radians(P["ang"]))
    for seed in order:
        if region[seed.index] != -1: continue
        n0 = seed.normal.copy(); p0 = seed.calc_center_median()
        fs = [seed]; region[seed.index] = -2; st = [seed]
        while st:
            f = st.pop()
            for e in f.edges:
                if sharpE[e.index] > 40.0: continue
                for g in e.link_faces:
                    if region[g.index] != -1: continue
                    if g.normal.dot(n0) < cosT: continue
                    if abs((g.calc_center_median() - p0).dot(n0)) > P["dist"]: continue
                    region[g.index] = -2; fs.append(g); st.append(g)
        area = sum(f.calc_area() for f in fs)
        ok = area >= P["minArea"] and len(fs) >= P["minFaces"]
        if ok:
            n, d, pts = fit_plane(fs)
            if P["curvedTest"] and is_curved(n, d, pts):
                ok = False; log["rejected_curved"] += 1
            elif np.abs(pts @ n - d).max() > max(P["dist"] * 2.5, 0.006):
                ok = False
        rid = len(planes) if ok else -3
        for f in fs: region[f.index] = rid
        if ok: planes.append([n, d, area])
    # 단일 면/작은 조각은 다시 미할당으로
    region = [r if r >= 0 else -1 for r in region]
    # 같은 평면 위의 무리를 하나로 합친다(조각마다 기운 평면에 맞추면 물결이 조각조각 남는다)
    par = list(range(len(planes)))
    def fnd(i):
        while par[i] != i: par[i] = par[par[i]]; i = par[i]
        return i
    cosM = math.cos(math.radians(P["mergeAng"]))
    for i in range(len(planes)):
        for j in range(i + 1, len(planes)):
            ni, di, _ = planes[i]; nj, dj, _ = planes[j]
            if ni @ nj > cosM and abs(di - dj) < P["mergeDist"]: par[fnd(j)] = fnd(i)
    groups = {}
    for f in bm.faces:
        if region[f.index] >= 0: groups.setdefault(fnd(region[f.index]), []).append(f)
    planes = []
    for k, fs in groups.items():
        n, d, pts = fit_plane(fs)
        rid = len(planes); planes.append([n, d, sum(f.calc_area() for f in fs)])
        for f in fs: region[f.index] = rid
    log["merged_planes"] = len(planes)
    # 찌그러짐 메우기: 한 평면에 둘러싸이고, 평면 기준 기울기가 작고(환기구 날개·손잡이는 90° 가까움) 얕은 미할당 섬
    if P["dent"] > 0:
        seen = set()
        cosD = math.cos(math.radians(P["dentTilt"]))
        for f in bm.faces:
            if region[f.index] != -1 or f.index in seen: continue
            comp, st, border = [f], [f], set()
            seen.add(f.index)
            while st:
                x = st.pop()
                for e in x.edges:
                    for g in e.link_faces:
                        if g is x: continue
                        r = region[g.index]
                        if r >= 0: border.add(r)
                        elif g.index not in seen:
                            seen.add(g.index); comp.append(g); st.append(g)
            if len(border) != 1: continue
            r = border.pop(); n, d, ar = planes[r]
            if sum(c.calc_area() for c in comp) > 0.3 * ar: continue
            if min(abs(np.array(c.normal[:]) @ n) for c in comp) < cosD: continue
            if max(abs(np.array(v.co[:]) @ n - d) for c in comp for v in c.verts) > P["dent"]: continue
            for c in comp: region[c.index] = r
            log["dent_faces"] += len(comp)
    log["regions"] = len(planes)

    # 정점 투영(여러 평면이면 번갈아 투영 → 교선·교점으로 수렴)
    moved, skipped = 0, 0
    for v in bm.verts:
        rs = sorted({region[f.index] for f in v.link_faces if region[f.index] >= 0})
        if not rs: continue
        free = any(region[f.index] < 0 for f in v.link_faces)
        p = np.array(v.co[:]); q = p.copy()
        if len(rs) == 1:
            n, d, _ = planes[rs[0]]; q = q - (q @ n - d) * n
        else:
            # 거의 평행한 평면은 큰 쪽 하나만
            keep = []
            for r in sorted(rs, key=lambda r: -planes[r][2]):
                if all(abs(planes[r][0] @ planes[k][0]) < 0.995 for k in keep): keep.append(r)
            for _ in range(30):
                for r in keep:
                    n, d, _ = planes[r]; q = q - (q @ n - d) * n
        mv = np.linalg.norm(q - p)
        if mv > P["maxMove"] * (0.6 if free else 1.0): skipped += 1; continue
        v.co = Vector(q); moved += 1
    log["verts_projected"] = moved; log["verts_skipped"] = skipped

# Taubin 평활: 평면에 속하지 않고 날카로운 모서리에 있지 않은 정점만
if P["taubin"] > 0:
    lockv = set()
    for v in bm.verts:
        if any(region[f.index] >= 0 for f in v.link_faces): lockv.add(v.index)
        elif any(sharpE[e.index] > P["sharp"] or len(e.link_faces) != 2 for e in v.link_edges): lockv.add(v.index)
    free = [v for v in bm.verts if v.index not in lockv]
    for it in range(P["taubin"]):
        for lam in (0.5, -0.53):
            new = {}
            for v in free:
                nb = [e.other_vert(v).co for e in v.link_edges]
                if not nb: continue
                c = sum(nb, Vector()) / len(nb)
                new[v.index] = v.co + (c - v.co) * lam
            for v in free:
                if v.index in new: v.co = new[v.index]
    log["taubin_verts"] = len(free)

cur = np.array([v.co[:] for v in bm.verts])
mv = np.linalg.norm(cur - orig, axis=1)
log.update(move_mean_mm=round(float(mv.mean()) * 1000, 3), move_p99_mm=round(float(np.percentile(mv, 99)) * 1000, 2),
           move_max_mm=round(float(mv.max()) * 1000, 2))
bm.normal_update()

# 텍스처 처리용: 삼각형 UV · 평면 여부
uvl = bm.loops.layers.uv.active
tri_uv, tri_reg = [], []
for f in bm.faces:
    ls = f.loops
    for i in range(1, len(ls) - 1):
        tri_uv.append([ls[0][uvl].uv[:], ls[i][uvl].uv[:], ls[i + 1][uvl].uv[:]])
        tri_reg.append(region[f.index])
np.savez_compressed(NPZ, tri_uv=np.array(tri_uv, np.float32), tri_reg=np.array(tri_reg, np.int32))

bm.to_mesh(me); bm.free()
# 법선: 각진 모서리 날카롭게 + 면적 가중
me.set_sharp_from_angle(angle=math.radians(P["sharp"]))
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
wn = obj.modifiers.new("WN", "WEIGHTED_NORMAL"); wn.mode = "FACE_AREA"; wn.keep_sharp = True; wn.weight = 50
bpy.ops.object.modifier_apply(modifier="WN")
assert obj.name == names["obj"] and me.name == names["mesh"]
bpy.ops.export_scene.fbx(filepath=DST, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=True,
                         mesh_smooth_type="OFF", add_leaf_bones=False, axis_forward="-Z", axis_up="Y",
                         path_mode="STRIP", embed_textures=False)
log["names"] = names
print("[clean] " + json.dumps(log, ensure_ascii=False))
