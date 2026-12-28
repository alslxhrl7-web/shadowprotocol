# Blender -b: build the new dagger mesh in the old knife's hand-bone-local frame (game scale) and export FBX.
# args: -- <old_fbx> <out_dir>
import bpy, sys, json, os, numpy as np
HERE = r"D:/Temp/claude/s/295217321348/scratchpad/kr10/v2"
sys.path.insert(0, HERE)
import importlib, knife_design as D, knife_lib
importlib.reload(D)
from knife_lib import code_measure
argv = sys.argv[sys.argv.index("--") + 1:]
OLD, OUT = argv[0], argv[1]
TAU = 2 * np.pi

# ---------- frame from the old knife
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=OLD)
o = bpy.data.objects["ghost7_knife_LOD0"]; me = o.data
P = np.array([v.co[:] for v in me.vertices])
c0 = P.mean(0); _, _, vt = np.linalg.svd(P - c0, full_matrices=False)
cm = code_measure(P)
ax = vt[0] if vt[0] @ cm['ax'] > 0 else -vt[0]
t = (P - c0) @ ax; t0 = t.min()
hm = (t - t0 > 0.02) & (t - t0 < 0.115)                       # handle verts
hc = P[hm].mean(0); hc = hc - ax * ((hc - c0) @ ax)             # axis passes the handle centre line
butt = hc + ax * t0
grip_mat_max = max(max((P[i] - butt) @ ax for i in p.vertices) for p in me.polygons if p.material_index == 1)
k = float(np.clip(0.21 / (cm['L'] * 0.57), 1.0, 1.6))           # StabProps.SizeBlade (old settings)
g = cm['grip']
G = lambda x: g + k * (np.asarray(x) - g)
O = G(butt + ax * grip_mat_max)                                  # guard front face (blade start) in game scale
# edge side = away from the wrist (hand bone origin), inside the blade plane
pw = vt[1]; pn = vt[2]
near = butt - ax * (butt @ ax)
wdir = pw if near @ pw > 0 else -pw
wdir = wdir - ax * (wdir @ ax); wdir /= np.linalg.norm(wdir)
ndir = np.cross(ax, wdir)
FR = dict(O=O.tolist(), a=ax.tolist(), w=wdir.tolist(), n=ndir.tolist(), k=k, grip_old=g.tolist(), blade_start_old_m=float(grip_mat_max),
          old_len=float(t.max() - t0), wrist_to_axis=dict(w=float(near @ wdir), n=float(near @ ndir)),
          old_code=dict(tip=G(cm['tip']).tolist(), butt=G(cm['butt']).tolist(), ax=cm['ax'].tolist(), L=cm['L'] * k))
def to3(swn):
    swn = np.asarray(swn, float)
    return O + swn[..., 0:1] * ax + swn[..., 1:2] * wdir + swn[..., 2:3] * ndir

# ---------- parts (design frame swn)
import knife_parts as KP
importlib.reload(KP)
B_ = KP.build(D, blade=True)
V, UV, F, M, SM = B_["V"].tolist(), B_["UV"].tolist(), B_["F"], B_["M"], B_["SM"]; n_blade_faces, n_slot0 = B_["n_blade_faces"], B_["n_slot0"]

# ---------- to mesh
bpy.ops.wm.read_factory_settings(use_empty=True)
Vd = np.array(V); P3 = to3(Vd)
def make(name, verts, faces, mats, smooth, uvs):
    me = bpy.data.meshes.new(name); me.from_pydata(verts.tolist(), [], [list(f) for f in faces]); me.update()
    for nm in ("knife_blade", "knife_grip"):
        me.materials.append(bpy.data.materials.get(nm) or bpy.data.materials.new(nm))
    me.polygons.foreach_set("material_index", mats); me.polygons.foreach_set("use_smooth", smooth)
    uvl = me.uv_layers.new(name="map1")
    lu = np.array([uvs[l.vertex_index] for l in me.loops]).ravel(); uvl.data.foreach_set("uv", lu)
    me.update(); me.validate()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
sock = bpy.data.objects.new("socket_hand_R_knife", None); bpy.context.scene.collection.objects.link(sock)
lod0 = make("ghost7_knife_LOD0", P3, F, M, SM, UV); lod0.parent = sock
# weld the closed tube seams only inside smooth grids is not needed (duplicate seam column shares position and normal is recomputed per grid);
# make seam normals continuous by merging custom normals: average normals of coincident verts within smooth faces
import bmesh
def lod(name, ratio):
    ob = lod0.copy(); ob.data = lod0.data.copy(); ob.name = name; ob.data.name = name
    bpy.context.scene.collection.objects.link(ob); ob.parent = sock
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(ob.data); bm.free()
    md = ob.modifiers.new("d", "DECIMATE"); md.ratio = ratio
    bpy.context.view_layer.objects.active = ob
    for x in bpy.context.scene.objects: x.select_set(x == ob)
    bpy.ops.object.modifier_apply(modifier="d"); return ob
lod1 = lod("ghost7_knife_LOD1", 0.35); lod2 = lod("ghost7_knife_LOD2", 0.08)

merged = KP.seam_normals(lod0.data, P3)

# ---------- emulate StabProps on the new mesh (bbox code measurement)
cmn = code_measure(P3)
Ln = cmn['L']; share_new = 0.66
blade_idx = sorted({i for f_, m_ in zip(F, M) if m_ == 0 for i in f_})
frac = float(min((P3[i] - cmn['butt']) @ cmn['ax'] for i in blade_idx) / Ln)
a0 = frac * Ln + 0.008; now = Ln - a0; fstretch = float(np.clip((0.25 - 0.008) / now, 1, 1.5))
FR.update(new_code=dict(tip=cmn['tip'].tolist(), butt=cmn['butt'].tolist(), ax=cmn['ax'].tolist(), L=Ln, grip=cmn['grip'].tolist(), flat=None if cmn['flat'] is None else cmn['flat'].tolist(), ext=cmn['ext'].tolist()),
          size_k_old_share=float(np.clip(0.21 / (Ln * 0.57), 1, 1.6)), size_k_new_share=float(np.clip(0.21 / (Ln * share_new), 1, 1.6)),
          blade_start_frac=frac, stretch_f=fstretch, stretch_applies=bool(fstretch >= 1.02 and 0.25 <= frac <= 0.7),
          ang_code_axis_old_vs_new=float(np.degrees(np.arccos(np.clip(np.dot(cmn['ax'], cm['ax']), -1, 1)))),
          ang_code_axis_new_vs_true=float(np.degrees(np.arccos(np.clip(np.dot(cmn['ax'], ax), -1, 1)))),
          grip_shift_mm=(1000 * (cmn['grip'] - g)).tolist(), tip_shift_mm=(1000 * (cmn['tip'] - G(cm['tip']))).tolist(),
          verts=len(V), faces=len(F), tris=int(sum(len(f_) - 2 for f_ in F)), blade_faces=n_blade_faces, slot0_faces=n_slot0, seam_merged=merged,
          lod1_tris=sum(len(p.vertices) - 2 for p in lod1.data.polygons), lod2_tris=sum(len(p.vertices) - 2 for p in lod2.data.polygons),
          true_len=float(D.LB - D.POMMEL_PROFILE[-1][0]), blade_len=D.LB, handle_len=float(-D.POMMEL_PROFILE[-1][0]))
json.dump(FR, open(OUT + "/frame.json", "w"), indent=1)
bpy.ops.object.select_all(action='SELECT')
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='OFF', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='STRIP', embed_textures=False, use_triangles=False)
bpy.ops.export_scene.fbx(filepath=OUT + "/ghost7_prop_knife.fbx", bake_anim=False, **COMMON)
bpy.ops.wm.save_as_mainfile(filepath=OUT + "/knife_new.blend")
print("##FRAME", json.dumps(FR))
