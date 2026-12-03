# load the 4 VARCO clips onto the rescaled GHOST-7 rig and verify against the source
import bpy, math, numpy as np
from mathutils import Matrix, Vector
from common import *

def _mesh_min_z(obj, dg):
    ev = obj.evaluated_get(dg); m = ev.to_mesh()
    a = np.empty(len(m.vertices) * 3); m.vertices.foreach_get("co", a); ev.to_mesh_clear()
    a = a.reshape(-1, 3); mw = np.array(obj.matrix_world)
    return float(((mw[:3, :3] @ a.T).T + mw[:3, 3])[:, 2].min())

def _sample(arm, mesh, frames, scale):
    sc = bpy.context.scene; out = []
    for f in frames:
        sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get()
        heads = {pb.name: (arm.matrix_world @ pb.head) * scale for pb in arm.pose.bones}
        out.append((heads, _mesh_min_z(mesh, dg) * scale))
    return out

def _scale_curve(fc, mul, add=0.0):
    for k in fc.keyframe_points:
        k.co.y = k.co.y * mul + add
        k.handle_left.y = k.handle_left.y * mul + add
        k.handle_right.y = k.handle_right.y * mul + add
    fc.update()

def load_all(arm, lod0, REST0, S, LOG):
    sc = bpy.context.scene
    keep_imgs = set(bpy.data.images); keep_mats = set(bpy.data.materials)
    info = {}
    Rr_inv = REST0["Root"][1].to_3x3().inverted()
    for srcname, clip in CLIPS:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=f"{SRC}/ghost7@{srcname}.fbx")
        new = [o for o in bpy.data.objects if o not in before]
        a_arm = next(o for o in new if o.type == 'ARMATURE'); a_mesh = next(o for o in new if o.type == 'MESH')
        act = a_arm.animation_data.action; slot = a_arm.animation_data.action_slot
        fr = act.frame_range; f0, f1 = int(round(fr[0])), int(round(fr[1]))
        # rest comparison (parent-relative) with rigged source
        rel_err = 0.0
        for b in a_arm.data.bones:
            m_new = b.matrix_local if b.parent is None else b.parent.matrix_local.inverted() @ b.matrix_local
            rb = REST0[b.name][1]; pr = REST0[b.parent.name][1] if b.parent else None
            m_ref = rb if pr is None else pr.inverted() @ rb
            if b.parent is None:
                rel_err = max(rel_err, max(abs(x) for r in (m_new.to_3x3() - m_ref.to_3x3()) for x in r))
            else:
                rel_err = max(rel_err, max(abs(x) for r in (m_new - m_ref) for x in r))
        root_delta = a_arm.data.bones["Root"].head_local - REST0["Root"][0]
        frames = list(range(f0, f1 + 1))
        sc.frame_start, sc.frame_end = f0, f1
        ref = _sample(a_arm, a_mesh, frames, S)
        # remove the imported duplicate rig/mesh (data only, nothing executed)
        for o in new:
            d = o.data; bpy.data.objects.remove(o)
            if isinstance(d, bpy.types.Mesh): bpy.data.meshes.remove(d)
            elif isinstance(d, bpy.types.Armature): bpy.data.armatures.remove(d)
        for im in list(bpy.data.images):
            if im not in keep_imgs: bpy.data.images.remove(im)
        for m in list(bpy.data.materials):
            if m not in keep_mats: bpy.data.materials.remove(m)
        # rescale location curves (+ root rest-offset compensation)
        corr = Rr_inv @ (root_delta * S)
        fcs = fcurves_of(act, slot)
        have = set()
        for fc in fcs:
            if fc.data_path.endswith(".location"):
                bone = fc.data_path.split('"')[1]
                add = corr[fc.array_index] if bone == "Root" else 0.0
                if bone == "Root": have.add(fc.array_index)
                _scale_curve(fc, S, add)
        assert have == {0, 1, 2}, f"Root location curves missing in {srcname}"
        act.name = clip
        try: slot.name_display = "Armature"
        except Exception: pass
        act.use_frame_range = True; act.frame_start = f0; act.frame_end = f1
        arm.animation_data_create(); arm.animation_data.action = act; arm.animation_data.action_slot = slot
        got = _sample(arm, lod0, frames, 1.0)
        pos_err = max((got[i][0][b] - ref[i][0][b]).length for i in range(len(frames)) for b in BONES)
        hips = [g[0]["Hips"].z for g in got]
        minz_ours = [g[1] for g in got]; minz_src = [r[1] for r in ref]
        # foot contact: lowest foot-bone point & horizontal speed while planted
        foot_low = []; slide = []
        for i, g in enumerate(got):
            for side in ("Left", "Right"):
                p = g[0][side + "ToeBase"]; foot_low.append(p.z)
                if i and p.z < 0.06 * 1.0 + min(x[0][side + "ToeBase"].z for x in got) and g[0][side + "Foot"].z < 0.2:
                    q = got[i - 1][0][side + "ToeBase"]
                    slide.append(((p - q).to_2d().length) * sc.render.fps)
        root_disp = (got[-1][0]["Root"] - got[0][0]["Root"])
        def yaw(g):
            lr = g[0]["LeftUpLeg"] - g[0]["RightUpLeg"]; f = lr.cross(Vector((0, 0, 1)))
            return round(math.degrees(math.atan2(-f.x, -f.y)), 1)
        travel_yaw = round(math.degrees(math.atan2(-root_disp.x, -root_disp.y)), 1)
        info[clip] = dict(
            source_file=f"ghost7@{srcname}.fbx", frame_start=f0, frame_end=f1, frames=f1 - f0 + 1, fps=sc.render.fps,
            rest_parent_relative_max_diff=round(rel_err, 7), source_rest_root_offset_m=[round(x * S, 4) for x in root_delta],
            bone_pos_max_err_vs_source_x_scale_m=round(pos_err, 6),
            hips_z_min_max_m=[round(min(hips), 4), round(max(hips), 4)],
            mesh_lowest_z_min_ours_vs_source_m=[round(min(minz_ours), 4), round(min(minz_src), 4)],
            mesh_lowest_z_max_diff_m=round(max(abs(a - b) for a, b in zip(minz_ours, minz_src)), 4),
            root_motion_m=[round(root_disp.x, 3), round(root_disp.y, 3), round(root_disp.z, 3)],
            facing_yaw_deg_first_last=[yaw(got[0]), yaw(got[-1])], travel_yaw_deg=travel_yaw, yaw_note="0 = rest facing (-Y), +90 = toward -X",
            planted_toe_speed_median_mps=round(float(np.median(slide)), 3) if slide else None,
        )
        LOG["clip_" + clip] = info[clip]
        print("## CLIP", clip, info[clip])
    arm.animation_data.action = None
    return info
