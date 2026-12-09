# 관절 띠 웨이트 평활: 부모·자식 두 뼈 합은 유지하고 자식 비율만 이웃 평균으로 편다(LOD0을 복사한 LOD1/2도 같이)
import bpy, sys, os, numpy as np
a = sys.argv[sys.argv.index('--')+1:]; SRC, DST = a[0], a[1]
ITERS = int(os.environ.get("WS_IT", "6")); STR = float(os.environ.get("WS_STR", "0.6"))
sys.path.insert(0, os.path.dirname(os.path.abspath(sys.argv[sys.argv.index("-P") + 1])))
from poses import *
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=SRC)
sc = bpy.context.scene; arm = next(o for o in sc.objects if o.type == 'ARMATURE'); rig = Rig(arm); rig.reset()
PAIRS = [("Hips", "{S}UpLeg", 0.16), ("{S}Shoulder", "{S}Arm", 0.14), ("{S}Arm", "{S}ForeArm", 0.10), ("{S}UpLeg", "{S}Leg", 0.11)]
for o in [o for o in sc.objects if o.type == 'MESH' and "hand" not in o.name]:
    me = o.data; nv = len(me.vertices); Mw = np.array(o.matrix_world)
    P = np.array([v.co[:] for v in me.vertices]) @ Mw[:3,:3].T + Mw[:3,3]
    gi = {g.name: g.index for g in o.vertex_groups}
    Wt = np.zeros((nv, len(o.vertex_groups)))
    for v in me.vertices:
        for g in v.groups: Wt[v.index, g.group] = g.weight
    nb = [[] for _ in range(nv)]
    for e in me.edges: i, j = e.vertices; nb[i].append(j); nb[j].append(i)
    for S in ("Left", "Right"):
        for par, ch, R in PAIRS:
            par, ch = par.format(S=S), ch.format(S=S); ip, ic = gi[par], gi[ch]
            J = np.array(rig.wpos(ch)[:]); d = np.linalg.norm(P - J, axis=1)
            band = np.clip(1 - d / R, 0, 1); band = band * band * (3 - 2 * band)
            tot = Wt[:, ip] + Wt[:, ic]; act = (band > 0) & (tot > 0.05)
            frac = np.where(tot > 1e-6, Wt[:, ic] / np.maximum(tot, 1e-6), 0)
            for _ in range(ITERS):
                avg = np.array([frac[n].mean() if n else frac[i] for i, n in enumerate(nb)])
                frac = np.where(act, frac + STR * band * (avg - frac), frac)
            Wt[:, ic] = np.where(act, frac * tot, Wt[:, ic]); Wt[:, ip] = np.where(act, (1 - frac) * tot, Wt[:, ip])
    for g in o.vertex_groups:
        col = Wt[:, g.index]; idx = np.nonzero(col > 1e-5)[0]; zero = np.nonzero(col <= 1e-5)[0]
        if len(zero): g.remove(zero.tolist())
        for i in idx: g.add([int(i)], float(col[i]), 'REPLACE')
COMMON = dict(use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
              axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=False,
              use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, use_custom_props=False,
              add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
              armature_nodetype='NULL', path_mode='RELATIVE', embed_textures=False, use_triangles=False)
for o in sc.objects: o.select_set(o.type in ('ARMATURE', 'MESH'))
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=DST, bake_anim=False, **COMMON); print("WS exported", DST)
