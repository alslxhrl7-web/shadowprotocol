import json, sys
root = sys.argv[1]
b = json.load(open(root + "/02_blender_work/build_log.json")); L = b["log"]
v = json.load(open(root + "/02_blender_work/verify_log.json"))
fin = v["ghost7_final.fbx"]
clips = {}
for c, info in b["clips"].items():
    vv = v[f"ghost7@{c}.fbx"]
    clips[c] = dict(file=f"ghost7@{c}.fbx", take=vv["action"], source=info["source_file"],
                    frame_start=info["frame_start"], frame_end=info["frame_end"], frames=info["frames"], fps=info["fps"],
                    note_frames="Blender import numbering (anim_offset 1); FBX times identical to the VARCO source",
                    root_motion="in place = false (Root bone carries motion)", root_motion_m=info["root_motion_m"],
                    facing_yaw_deg_first_last=info["facing_yaw_deg_first_last"], travel_yaw_deg=info["travel_yaw_deg"],
                    hips_z_min_max_m=info["hips_z_min_max_m"], mesh_lowest_z_min_m=info["mesh_lowest_z_min_ours_vs_source_m"][0],
                    bone_pos_max_err_vs_source_x_scale_m=info["bone_pos_max_err_vs_source_x_scale_m"],
                    reimport_bone_err_m=vv["bone_pos_max_err_vs_work_m"])
m = dict(
    asset="ghost7", display_name="GHOST-7", role="player character", date="2026-12-03",
    source="ArtSource/Characters/ghost7/01_varco_source (VARCO 3D)", rig="humanoid", bones=23,
    model="ghost7_final.fbx",
    height_m=fin["meshes"]["ghost7_LOD0"]["height"], hips_height_rest_m=L["hips_height_rest_m"],
    feet_min_z_m=fin["meshes"]["ghost7_LOD0"]["min_z"], facing="-Y in Blender, same as the VARCO source (Unity-side forward not verified here)",
    scale_applied=round(b["scale"], 6), object_scale=[1, 1, 1],
    export=dict(axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X"),
    lods={k: dict(tris=x["tris"], verts=x["verts"], max_influences=x["max_influences"]) for k, x in fin["meshes"].items()},
    source_tris=L["src_tris"], source_verts=L["src_verts"],
    material=dict(name="ghost7_mat", count=1, textures=dict(
        base_color="textures/ghost7_base_color.png (2048, sRGB)",
        normal="textures/ghost7_normal.png (2048, linear, OpenGL +Y)",
        orm="textures/ghost7_orm.png (2048, linear, R=AO G=roughness B=metallic)"),
        note="FBX material links base color + normal only; set up ORM / HDRP mask map in Unity. Visor & light strips are cyan in base color (no emission map) - add emission in Unity."),
    clips=clips,
    changes=[
        "scaled x%.4f to 1.80 m (mesh + bone rest positions + all location curves), rest orientations unchanged" % b["scale"],
        "welded 4,935 UV-split duplicate vertices, removed imported custom normals, made 48 inconsistent faces consistent",
        "feature-preserving Taubin denoise (normal-direction only, max 6 mm, edges >50 deg, hands and visor fixed) to remove AI waviness",
        "LOD0 decimated 33,874 -> %d tris protecting head/neck/hands and UV seams; LOD1 %d, LOD2 %d; weights cleaned, <=4 influences, normalized" % (L["lod0_tris"], L["lod1_tris"], L["lod2_tris"]),
        "smooth shading with sharp edges at 40 deg",
        "base color 4K->2K: 3x3 median despeckle, linear-light area downsample, unsharp mask",
        "metallic: mushy VARCO values (0.38 avg everywhere) separated into armor 0.69 / rubber 0.0, visor not metal; roughness rubber +0.10 armor +0.06",
        "AO (VARCO R channel was ~1.0 everywhere) re-baked from the refined mesh with Cycles",
        "hood / face mask normal map flattened 70% (AI dents), visor excluded",
        "clips: same actions and frame ranges, root motion kept, Root rest offset of each source file compensated",
    ],
    known_issues=[
        "source clips Run/Roll/JumpStab face and travel toward -X (about +90 deg yaw from the rest facing); CrouchWalk travels along -Y",
        "Roll: source goes below the ground mid-roll (hips -1.05 m, mesh -1.27 m); JumpStab mesh -0.175 m; Run feet -0.057 m (all identical to source x scale)",
        "remaining AI texture artifacts: jagged dark lines painted on chest/arm plates, mushy neck collar and back device",
        "LOD2 shows texture smearing across UV seams (distance LOD)",
    ],
)
json.dump(m, open(root + "/05_final_export/ghost7.manifest.json", "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("ok")
