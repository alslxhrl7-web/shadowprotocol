# Blender -b: replace ghost7_sheathHilt in ghost7.fbx with the v2 dagger hilt (guard, ferrule, ray-skin handle, pin, tassel-hole tube, pommel cap).
# Body mesh is untouched (plain import -> export, same settings as robe_fix10). args: -- <in.fbx> <out.fbx> <report.json>
import bpy, sys, json, numpy as np
HERE = r"D:/Temp/claude/s/295217321348/scratchpad/kr10/v2"; sys.path.insert(0, HERE)
import knife_design as D, knife_parts as KP
A = sys.argv[sys.argv.index("--") + 1:]; SRC, DST, REP = A[:3]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=SRC)
arm = bpy.data.objects["Armature"]; body = bpy.data.objects["ghost7_body"]; hilt = bpy.data.objects["ghost7_sheathHilt"]
def world(o):
    M = np.array(o.matrix_world); return np.array([v.co[:] for v in o.data.vertices]) @ M[:3, :3].T + M[:3, 3]
P = world(hilt); B = world(body)
c = P.mean(0); _, _, vt = np.linalg.svd(P - c, full_matrices=False); ax = vt[0]; t = (P - c) @ ax
near = lambda e: int((np.linalg.norm(B - e, axis=1) < 0.04).sum())
if near(c + ax * t.max()) > near(c + ax * t.min()): ax = -ax; t = -t          # ax points from the sheath to the free (pommel) end
gi = {g.index: g.name for g in body.vertex_groups}; hi = [i for i, nm in gi.items() if nm == "Hips"][0]
hw = np.array([max([g.weight for g in v.groups if g.group == hi] or [0]) for v in body.data.vertices])
tb = (B - c) @ ax; rb = np.linalg.norm((B - c) - np.outer(tb, ax), axis=1)
m = (rb < 0.035) & (hw > 0.99) & (tb > t.min() - 0.30) & (tb < t.min() + 0.05)
S = B[m]; sc0 = S.mean(0); _, sv, svt = np.linalg.svd(S - sc0, full_matrices=False)
sax = svt[0] if svt[0] @ ax > 0 else -svt[0]
ts = (S - sc0) @ sax; mouth_t = float(np.percentile(ts, 98))
mm = ts > mouth_t - 0.05; mc = S[mm].mean(0); mc = mc + sax * (mouth_t - (mc - sc0) @ sax)   # centre of the sheath mouth
X = S[mm] - mc; X = X - np.outer(X @ sax, sax); _, cs_, cvt = np.linalg.svd(X, full_matrices=False)
wd = cvt[0] - sax * (cvt[0] @ sax); wd /= np.linalg.norm(wd)
if wd[2] > 0: wd = -wd                                                          # cutting edge down
nd = np.cross(-sax, wd)
halfw = float(np.percentile(np.abs(X @ wd), 95)); halfn = float(np.percentile(np.abs(X @ np.cross(sax, wd)), 95))
Om = mc + sax * 0.0008
Bp = KP.build(D, blade=False, NT=40, NF=32, NH=32, NS=10, NP=12)
V = Bp["V"]; P3 = Om + V[:, 0:1] * (-sax) + V[:, 1:2] * wd + V[:, 2:3] * nd
old = dict(verts=len(P), center=c.tolist(), len=float(np.ptp(t)), bbox=[P.min(0).tolist(), P.max(0).tolist()])
me = bpy.data.meshes.new("ghost7_sheathHilt_new"); me.from_pydata(P3.tolist(), [], [list(f) for f in Bp["F"]]); me.update()
mat = bpy.data.materials.get("ghost7_knife_grip") or bpy.data.materials.new("ghost7_knife_grip"); me.materials.append(mat)
me.polygons.foreach_set("material_index", [0] * len(me.polygons)); me.polygons.foreach_set("use_smooth", Bp["SM"])
uvl = me.uv_layers.new(name="map1"); uvl.data.foreach_set("uv", np.array([Bp["UV"][l.vertex_index] for l in me.loops]).ravel())
me.update(); me.validate()
oldme = hilt.data; hilt.data = me; bpy.data.meshes.remove(oldme); me.name = "ghost7_sheathHilt"
for g in list(hilt.vertex_groups):
    if g.name != "Hips": hilt.vertex_groups.remove(g)
vg = hilt.vertex_groups.get("Hips") or hilt.vertex_groups.new(name="Hips"); vg.add(list(range(len(me.vertices))), 1.0, 'REPLACE')
merged = KP.seam_normals(me, P3)
R = dict(old=old, new=dict(verts=len(P3), tris=int(sum(len(f) - 2 for f in Bp["F"])), center=((P3.min(0) + P3.max(0)) / 2).tolist(), bbox=[P3.min(0).tolist(), P3.max(0).tolist()], len=float(-D.POMMEL_PROFILE[-1][0])),
         sheath=dict(verts=int(m.sum()), axis=sax.tolist(), angle_old_hilt_axis_deg=float(np.degrees(np.arccos(np.clip(sax @ ax, -1, 1)))), mouth=mc.tolist(), half_w_mm=halfw * 1000, half_n_mm=halfn * 1000,
                     length_m=float(np.ptp(ts)), sing=sv.tolist()),
         frame=dict(O=Om.tolist(), a=(-sax).tolist(), w=wd.tolist(), n=nd.tolist()), guard_half_mm=[D.G_A * 1000, D.G_B * 1000], seam_merged=merged,
         center_shift_mm=float(np.linalg.norm((P3.min(0) + P3.max(0)) / 2 - (P.min(0) + P.max(0)) / 2) * 1000),
         hilt_mods=[md.type for md in hilt.modifiers], groups=[g.name for g in hilt.vertex_groups])
json.dump(R, open(REP, "w"), indent=1, default=float); print("##HILTNEW", json.dumps(R, default=float))
if arm.animation_data: arm.animation_data.action = None
bpy.ops.object.select_all(action='SELECT'); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=DST, bake_anim=False, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
    axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
    add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
print("EXPORTED", DST)
