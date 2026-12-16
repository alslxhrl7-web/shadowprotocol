# VARCO 권총집+권총(holster_varco.glb) 손질 → SP_GuardHolster.fbx + 전용 텍스처(1024). 2026-12-16
# 규약(build_gear.py와 같음): 앞 -Y, 위 +Z, 몸 바깥 -X(몸 쪽 +X), 원점 = 벨트 판 안쪽 면(몸에 닿는 면) 가운데.
# VARCO 원본은 이미 위 +Z, 손잡이 +Y(뒤), 벨트 고리 +X(몸 쪽)라 회전 없이 크기·원점만 맞춘다.
# - 옆으로 튀어나온 벨트 고리(몸 속으로 박힘)는 잘라 내고, 몸에 붙는 평평한 벨트 판을 새로 붙인다.
# - 떠 있는 작은 조각 제거, 금속값 0~0.12(권총 금속 부분만), 무광, 기본색의 구워진 하이라이트 눌러 줄이기.
import bpy, bmesh, sys, json
import numpy as np
from mathutils import Vector

a = sys.argv[sys.argv.index('--') + 1:]
GLB, OUT, INFO = a[0], a[1], a[2]
TOTAL_H = 0.27      # 권총 손잡이 포함 전체 높이(m)
TOP_ABOVE = 0.07    # 원점(벨트 높이) 위로 올라오는 높이(m)
N = 1024

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=GLB)
ob = next(o for o in bpy.context.scene.objects if o.type == 'MESH')
for o in list(bpy.context.scene.objects):
    if o != ob and o.type != 'MESH': bpy.data.objects.remove(o)
# 변환 굳히기
bpy.context.view_layer.objects.active = ob; ob.select_set(True)
if ob.parent: ob.parent = None
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = ob.data
info = {'verts_in': len(me.vertices)}

bm = bmesh.new(); bm.from_mesh(me)
# 1) UV 이음매로 갈라진 정점 합치기(위치만 같은 것)
bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-5)
# 2) 옆 벨트 고리 잘라 내기: 몸 쪽(+X)으로 x > 0.035 이고 손잡이 아래(z < 0.33, y < 0.13)인 면
cut = [f for f in bm.faces if all(v.co.x > 0.035 and v.co.z < 0.33 and v.co.y < 0.13 for v in f.verts)]
info['loop_faces_cut'] = len(cut)
bmesh.ops.delete(bm, geom=cut, context='FACES')
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context='VERTS')
# 3) 떠 있는 작은 조각 제거(가장 큰 덩어리 정점 수의 2% 미만)
bm.verts.ensure_lookup_table()
seen = set(); parts = []
for v in bm.verts:
    if v in seen: continue
    st = [v]; seen.add(v); comp = []
    while st:
        x = st.pop(); comp.append(x)
        for e in x.link_edges:
            y = e.other_vert(x)
            if y not in seen: seen.add(y); st.append(y)
    parts.append(comp)
parts.sort(key=len, reverse=True)
big = len(parts[0])
small = [p for p in parts if len(p) < big * 0.02]
info['parts'] = [len(p) for p in parts[:8]]; info['parts_count'] = len(parts); info['small_removed'] = len(small)
for p in small: bmesh.ops.delete(bm, geom=p, context='VERTS')
bm.to_mesh(me); bm.free()

# 4) 크기·원점
V = [v.co.copy() for v in me.vertices]
mn = Vector([min(v[i] for v in V) for i in range(3)]); mx = Vector([max(v[i] for v in V) for i in range(3)])
s = TOTAL_H / (mx.z - mn.z)
# 몸통(아래 절반) y 가운데, 몸 쪽 면 x
low = [v for v in V if v.z < mn.z + (mx.z - mn.z) * 0.5]
bx = max(v.x for v in low); by = (min(v.y for v in low) + max(v.y for v in low)) / 2
oz = mx.z - TOP_ABOVE / s
for v in me.vertices: v.co = Vector(((v.co.x - bx) * s, (v.co.y - by) * s, (v.co.z - oz) * s))
info['scale'] = s

# 5) 몸에 닿는 벨트 판(x 0 → -0.006, 폭 7cm, 높이 7.5cm) + 몸통과 잇는 받침: 판의 UV는 몸통 가까운 정점의 UV(검은 가죽 한 점)
bm = bmesh.new(); bm.from_mesh(me)
uv = bm.loops.layers.uv.active
bm.verts.ensure_lookup_table()
# 몸통 옆면(몸 쪽, 가운데 높이) 정점 하나의 UV를 고른다
ref = None; best = 1e9
for f in bm.faces:
    for l in f.loops:
        p = l.vert.co; d = abs(p.x - 0.0) + abs(p.z + 0.05) + abs(p.y)
        if d < best: best = d; ref = l[uv].uv.copy()
def box(c, size):
    t = bmesh.ops.create_cube(bm, size=1.0)
    vs = t['verts']
    for v in vs: v.co = Vector((c[0] + v.co.x * size[0], c[1] + v.co.y * size[1], c[2] + v.co.z * size[2]))
    fs = {f for v in vs for f in v.link_faces}
    for f in fs:
        f.smooth = False
        for l in f.loops: l[uv].uv = ref
body_x_in = max(v.co.x for v in bm.verts if v.co.z < -0.02)   # 몸통 몸쪽 면(원점 근처 0)
box((0.003, 0.0, 0.0), (0.006, 0.070, 0.075))          # 몸에 닿는 판
box((-0.004, 0.0, -0.035), (0.010, 0.050, 0.040))      # 판 아래 → 몸통 받침
# 고리를 잘라 낸 몸 쪽 면 구멍 덮개: 몸통(아래쪽) y 범위 안쪽으로 얇은 판
lowv = [v.co for v in bm.verts if -0.17 < v.co.z < -0.02 and v.co.x > -0.03]
y0 = min(v.y for v in lowv) + 0.006; y1 = max(v.y for v in lowv) - 0.006
box((-0.004, (y0 + y1) / 2, -0.085), (0.005, y1 - y0, 0.21))
bm.to_mesh(me); bm.free()
# 판을 몸 쪽 면으로: 모든 정점을 판 두께만큼 바깥(-X)으로 밀어 원점(x=0)이 몸에 닿는 면이 되게
for v in me.vertices: v.co.x -= 0.006
V = [v.co for v in me.vertices]
info['bounds'] = [[min(v[i] for v in V) for i in range(3)], [max(v[i] for v in V) for i in range(3)]]
info['verts_out'] = len(me.vertices); info['tris_out'] = sum(len(p.vertices) - 2 for p in me.polygons)

# 6) 텍스처: glTF 재질에서 기본색·금속거칠기·노멀 이미지를 찾아 1024로, 하이라이트·금속 손질
mat = me.materials[0]
nt = mat.node_tree
bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
def src_image(socket):
    if not socket.is_linked: return None
    n = socket.links[0].from_node
    for _ in range(6):
        if n.type == 'TEX_IMAGE': return n.image
        ins = [i for i in n.inputs if i.is_linked]
        if not ins: return None
        n = ins[0].links[0].from_node
    return None
img_base = src_image(bsdf.inputs['Base Color'])
img_mr = src_image(bsdf.inputs['Roughness']) or src_image(bsdf.inputs['Metallic'])
img_n = src_image(bsdf.inputs['Normal'])
info['images'] = [i.name if i else None for i in (img_base, img_mr, img_n)]

def arr(img):
    w, h = img.size
    p = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(p)
    return p.reshape(h, w, 4)
def down(x):
    h, w = x.shape[:2]; f = h // N
    return x.reshape(N, f, N, f, 4).mean(axis=(1, 3)) if f > 1 else x
def save(x, path, srgb):
    im = bpy.data.images.new('t', N, N, alpha=True)
    im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    im.pixels.foreach_set(x.astype(np.float32).ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)

img_base.colorspace_settings.name = 'sRGB'
B = down(arr(img_base))      # Blender 픽셀값(sRGB 이미지는 선형으로 읽힘)
lum = 0.2126 * B[..., 0] + 0.7152 * B[..., 1] + 0.0722 * B[..., 2]
# 구워진 하이라이트: 넓은 평균보다 밝은 몫을 30%만 남긴다
k = 32
pad = np.pad(lum, k, mode='edge'); cs = pad.cumsum(0).cumsum(1)
loc = (cs[2*k:, 2*k:] - cs[:-2*k, 2*k:] - cs[2*k:, :-2*k] + cs[:-2*k, :-2*k]) / (2*k) ** 2
loc = loc[:N, :N]
over = np.clip(lum - loc * 1.15, 0, None)
scale = np.where(lum > 1e-5, (lum - over * 0.7) / np.maximum(lum, 1e-5), 1.0)
C = B[..., :3] * scale[..., None]
g = (0.2126 * C[..., 0] + 0.7152 * C[..., 1] + 0.0722 * C[..., 2])[..., None]
C = g + (C - g) * 0.7                                  # 채도 조금 낮춤
C = np.minimum(C, 0.11)                                # 검은 가죽·폴리머: 선형 0.11(sRGB 약 0.37) 위로 못 감
info['base_lum_mean_before'] = float(lum.mean()); info['base_lum_mean_after'] = float((0.2126*C[...,0]+0.7152*C[...,1]+0.0722*C[...,2]).mean())
base = np.concatenate([C, np.ones_like(C[..., :1])], -1)
save(base, OUT + '/SP_GuardHolster_base_color.png', True)

if img_mr is not None:
    img_mr.colorspace_settings.name = 'Non-Color'
    M = down(arr(img_mr)); rough = M[..., 1]; metal = M[..., 2]
else:
    rough = np.full((N, N), 0.7); metal = np.zeros((N, N))
info['metal_mean_in'] = float(metal.mean()); info['rough_mean_in'] = float(rough.mean())
metal_o = np.where(metal > 0.5, 0.12, 0.0)              # 권총 금속 부분만 약간
rough_o = np.clip(np.maximum(rough, 0.62), 0, 1)        # 무광
orm = np.stack([np.ones((N, N)), rough_o, metal_o, np.ones((N, N))], -1)
save(orm, OUT + '/SP_GuardHolster_orm.png', False)
mask = np.stack([metal_o, np.ones((N, N)), np.zeros((N, N)), 1 - rough_o], -1)
save(mask, OUT + '/SP_GuardHolster_HDRPMask.png', False)
if img_n is not None:
    img_n.colorspace_settings.name = 'Non-Color'
    Nm = down(arr(img_n)); Nm[..., 3] = 1
    save(Nm, OUT + '/SP_GuardHolster_normal.png', False)
info['normal'] = img_n is not None

# 7) 내보내기(재질은 Unity에서 전용 재질로 바꾼다)
me.materials.clear()
m2 = bpy.data.materials.new('SP_GuardHolster'); me.materials.append(m2)
ob.name = 'SP_GuardHolster'; me.name = 'SP_GuardHolster'
for p in me.polygons: p.use_smooth = True
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
bpy.ops.export_scene.fbx(filepath=OUT + '/SP_GuardHolster.fbx', use_selection=True, axis_forward='Y', axis_up='Z', apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False, mesh_smooth_type='FACE',
                         add_leaf_bones=False, path_mode='STRIP', object_types={'MESH'})

# 8) 확인 렌더(손질 텍스처로, 앞·옆·뒤 3/4)
mp = bpy.data.materials.new('prev'); mp.use_nodes = True; t = mp.node_tree; bs = t.nodes['Principled BSDF']
def tex(path, cs):
    n = t.nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(path); n.image.colorspace_settings.name = cs; return n
t.links.new(tex(OUT + '/SP_GuardHolster_base_color.png', 'sRGB').outputs[0], bs.inputs['Base Color'])
sp = t.nodes.new('ShaderNodeSeparateColor'); t.links.new(tex(OUT + '/SP_GuardHolster_orm.png', 'Non-Color').outputs[0], sp.inputs[0])
t.links.new(sp.outputs[1], bs.inputs['Roughness']); t.links.new(sp.outputs[2], bs.inputs['Metallic'])
if img_n is not None:
    nm = t.nodes.new('ShaderNodeNormalMap'); t.links.new(tex(OUT + '/SP_GuardHolster_normal.png', 'Non-Color').outputs[0], nm.inputs['Color']); t.links.new(nm.outputs[0], bs.inputs['Normal'])
me.materials.clear(); me.materials.append(mp)
sc = bpy.context.scene; sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x = 900; sc.render.resolution_y = 900
w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.57, 0.6, 1)
ld = bpy.data.lights.new('L', 'AREA'); ld.energy = 60; ld.size = 0.6; lo = bpy.data.objects.new('L', ld); sc.collection.objects.link(lo); lo.location = (-0.6, -0.6, 0.6)
lo.rotation_euler = (Vector((0, 0, 0)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
cd = bpy.data.cameras.new('C'); cd.lens = 50; co = bpy.data.objects.new('C', cd); sc.collection.objects.link(co); sc.camera = co
for tag, loc in (('out', (-0.75, -0.25, 0.05)), ('front', (-0.25, -0.75, 0.05)), ('body', (0.70, 0.30, 0.10))):
    co.location = loc; co.rotation_euler = (Vector((0, 0.02, -0.06)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = INFO.replace('.json', f'_{tag}.png'); bpy.ops.render.render(write_still=True)
json.dump(info, open(INFO, 'w'), indent=1)
print('HOLSTER_DONE', json.dumps(info))
