# texture refinement for GHOST-7 (numpy only, VARCO data + Blender bake)
import bpy, numpy as np, os

def arr(im):
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); return a.reshape(h, w, 4)

def save_png(a, path, name, colorspace):
    h, w = a.shape[:2]
    if a.shape[2] == 3: a = np.dstack([a, np.ones((h, w), np.float32)])
    im = bpy.data.images.new(name, w, h, alpha=False, float_buffer=False)
    im.colorspace_settings.name = colorspace
    im.pixels.foreach_set(np.ascontiguousarray(np.clip(a, 0, 1), np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'
    sc = bpy.context.scene
    im.save()
    bpy.data.images.remove(im)

def srgb2lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin2srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)

def box2(a):
    h, w = a.shape[:2]
    return a.reshape(h // 2, 2, w // 2, 2, *a.shape[2:]).mean(axis=(1, 3))

def gauss(a, sigma):
    r = max(1, int(3 * sigma)); x = np.arange(-r, r + 1); k = np.exp(-x * x / (2 * sigma * sigma)); k /= k.sum()
    out = a.astype(np.float32)
    for ax in (0, 1):
        p = [(0, 0)] * out.ndim; p[ax] = (r, r)
        pad = np.pad(out, p, mode='edge'); acc = np.zeros_like(out)
        for i, kv in enumerate(k):
            sl = [slice(None)] * out.ndim; sl[ax] = slice(i, i + out.shape[ax]); acc += kv * pad[tuple(sl)]
        out = acc
    return out

def median3(a):
    # per-channel 3x3 median (edge preserving; removes jaggy speckles of AI texture)
    out = np.empty_like(a)
    for c in range(a.shape[2]):
        ch = a[..., c]; p = np.pad(ch, 1, mode='edge'); h, w = ch.shape
        st = np.stack([p[i:i + h, j:j + w] for i in range(3) for j in range(3)])
        out[..., c] = np.partition(st, 4, axis=0)[4]
    return out

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def process(img_base, img_nrm, img_orm, outdir, LOG, ao_img=None, flatten_mask=None, flatten=0.7):
    os.makedirs(outdir, exist_ok=True)
    B = arr(img_base)[..., :3]; O = arr(img_orm)[..., :3]; N = arr(img_nrm)[..., :3]
    LOG["tex_src_sizes"] = dict(base_color=list(img_base.size), normal=list(img_nrm.size), orm=list(img_orm.size))
    # ---- masks (4K)
    L4 = B.mean(-1)
    cyan4 = (B[..., 2] > 0.45) & (B[..., 0] < 0.4) & (B[..., 2] - B[..., 0] > 0.2)
    # ---- base color: edge-preserving despeckle, linear-light 2x area downsample, unsharp
    Bm = median3(B)
    B2 = lin2srgb(box2(srgb2lin(Bm)))
    blur = gauss(B2, 1.0)
    B2 = np.clip(B2 + 0.55 * (B2 - blur), 0, 1)
    # ---- metal / roughness
    L2 = box2(L4); cyan2 = box2(cyan4.astype(np.float32))
    Bmet = gauss(box2(O[..., 2]), 1.2)
    armor = smoothstep(0.215, 0.285, gauss(L2, 0.7))        # light graphite plates (crisp edges from base color)
    metal = 0.75 * armor * smoothstep(0.30, 0.42, Bmet)     # require VARCO metal support
    metal *= (1 - np.clip(cyan2 * 2, 0, 1))                 # visor / light strips: not metal
    rough = box2(O[..., 1]); rough = gauss(rough, 0.8)
    # rubber slightly rougher, armor a bit smoother - pushes the mushy mid values apart (from VARCO G itself)
    rough = np.clip(rough + 0.10 * (1 - armor) + 0.06 * armor, 0.30, 0.85)
    rough = np.where(cyan2 > 0.5, np.minimum(rough, 0.3), rough)
    ao = box2(O[..., 0])
    if ao_img is not None:
        ao = arr(ao_img)[..., 0]
    LOG["tex_metal_mean_before/after"] = [round(float(O[..., 2].mean()), 3), round(float(metal.mean()), 3)]
    LOG["tex_metal_armor/rubber_after"] = [round(float(metal[armor > 0.5].mean()), 3), round(float(metal[armor < 0.5].mean()), 3)]
    LOG["tex_rough_mean_before/after"] = [round(float(O[..., 1].mean()), 3), round(float(rough.mean()), 3)]
    LOG["tex_ao_mean"] = round(float(ao.mean()), 3)
    LOG["tex_cyan_fraction"] = round(float(cyan4.mean()), 4)
    # ---- normal: renormalise (2K source kept at 2K), no blur
    n = N * 2 - 1; n[..., 2] = np.maximum(n[..., 2], 0.05); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    if flatten_mask is not None:
        f = (gauss(flatten_mask, 1.5) * flatten)[..., None]
        n = n * (1 - f) + np.array([0, 0, 1.0]) * f; n /= np.linalg.norm(n, axis=-1, keepdims=True)
    N2 = n * 0.5 + 0.5
    save_png(B2, outdir + "/ghost7_base_color.png", "base", 'sRGB')
    save_png(N2, outdir + "/ghost7_normal.png", "nrm", 'Non-Color')
    save_png(np.dstack([ao, rough, metal]), outdir + "/ghost7_orm.png", "orm", 'Non-Color')
    return dict(cyan_mask_2k=cyan2 > 0.5)

def bake_ao(obj, size=2048, samples=128, distance=0.25):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    try:
        prefs.compute_device_type = 'OPTIX'; prefs.get_devices()
        for d in prefs.devices: d.use = (d.type == 'OPTIX')
        sc.cycles.device = 'GPU'
    except Exception:
        sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    if sc.world is None: sc.world = bpy.data.worlds.new("bake_world")
    sc.world.light_settings.distance = distance
    img = bpy.data.images.new("ao_bake", size, size, alpha=False, float_buffer=True)
    img.colorspace_settings.name = 'Non-Color'
    mat = obj.data.materials[0]; nt = mat.node_tree
    node = nt.nodes.new('ShaderNodeTexImage'); node.image = img
    for n in nt.nodes: n.select = False
    node.select = True; nt.nodes.active = node
    for ob in bpy.context.view_layer.objects: ob.select_set(ob == obj)
    bpy.context.view_layer.objects.active = obj
    sc.render.bake.margin = 8
    bpy.ops.object.bake(type='AO', margin=8, use_clear=True)
    nt.nodes.remove(node)
    a = arr(img)
    # soften: keep contact shadows, never crush (game lighting adds its own SSAO)
    a[..., :3] = 0.35 + 0.65 * np.clip(a[..., :3], 0, 1) ** 0.8
    img.pixels.foreach_set(a.ravel())
    return img
