# refine_ai_parts.py + verify.py 다음에 실행: ghost7.manifest.json의 LOD 수치·변경 내역·알려진 한계만 고친다(나머지 항목은 그대로).
# 사용: (Blender 파이썬 또는 아무 파이썬) python refine_manifest.py <ghost7 폴더>
import json, sys
root = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else sys.argv[1]
mp = root + "/05_final_export/ghost7.manifest.json"
m = json.load(open(mp, encoding="utf-8"))
v = json.load(open(root + "/02_blender_work/verify_log.json"))["ghost7_final.fbx"]
r = json.load(open(root + "/02_blender_work/refine_log.json", encoding="utf-8"))["log"]
assert v["bone_names_ok"] and v["hierarchy_ok"] and v["bones"] == 23
m["date"] = "2026-12-04"
m["lods"] = {k: dict(tris=x["tris"], verts=x["verts"], max_influences=x["max_influences"]) for k, x in v["meshes"].items()}
m["height_m"] = v["meshes"]["ghost7_LOD0"]["height"]; m["feet_min_z_m"] = v["meshes"]["ghost7_LOD0"]["min_z"]
m["material"]["texture_swatches"] = "new hard-surface parts use 4 flat 32px swatches in unused atlas texels (armor / dark rubber / graphite / cyan glow)"
tag = "2026-12-04 AI-artifact pass (refine_ai_parts.py):"
tag2 = "2026-12-04 AI-artifact pass 2:"
tag3 = "2026-12-04 AI-artifact pass 3:"
P_ = json.load(open(root + "/02_blender_work/refine_log.json", encoding="utf-8"))["params"]
m["changes"] = [c for c in m["changes"] if not (c.startswith(tag) or c.startswith(tag2) or c.startswith(tag3))] + [
    f"{tag} melted claw hands removed (wrist cut by plane, capped) -> segmented hard-surface robot hands: palm block + back plate + 4 fingers x 3 segments + thumb 2 segments + metacarpal, joint cylinders, wrist bearing; 100% rigid to LeftHand/RightHand; relaxed half-curl",
    f"{tag} fake glyph text on left forearm (top + underside) and right forearm underside erased; replaced by 3 thin glow lines (left top), 5-segment gauge (left underside), 2 glow lines (right underside); painted from texel 3D positions so lines run straight across UV islands",
    f"{tag} melted cyan device on the RIGHT hip (character's right; appears on the left of a front view) removed",
    f"{tag} {r['unused_cyan_texels_cleared']} stray cyan glyph/smear texels in unused atlas space and {r['back_smear_texels_cleared'] + r['waist_smear_texels_cleared']} smear texels around the removed devices cleared",
    f"{tag2} back-device and hip-device holes filled with smooth membranes (8 rings, boundary fixed, relaxed; bone weights interpolated from the rim) -> back pack shrunk 21x36 cm -> {r['pack_place']['w']*100:.1f}x{r['pack_place']['h']*100:.0f} cm (Spine2 rigid, follows back slope), hip pod 16x15x8.5 cm -> 8x9.8x3 cm (Hips rigid); upper device remains beside the hood (non-hood faces) removed",
    f"{tag2} armor plate texture: thin dark cracks closed ({r['panel_cracks_specks_fixed']['crack']} texels) and light specks on the suit opened ({r['panel_cracks_specks_fixed']['speck']}); plate/suit boundary re-cut from a 3D-neighbour Gaussian (no jaggies, no bleeding across UV islands) and redrawn with a constant ~2 px dark panel line + normal-map groove + rougher ORM",
    f"{tag2} neck collar: melted folds smoothed (Taubin, {r['collar_smoothed_verts']} verts, weights unchanged), collar texture replaced by clean suit colour with 3 segment grooves",
    f"{tag2} new parts and membranes use 64 px texture blocks copied from clean body armor / suit areas (+ graphite and edge-wear variants: chamfer faces are lighter, more metallic, less rough) instead of flat swatches",
    f"{tag2} LODs: LOD0 {v['meshes']['ghost7_LOD0']['tris']}, LOD1 {v['meshes']['ghost7_LOD1']['tris']}, LOD2 {v['meshes']['ghost7_LOD2']['tris']} tris; weights <=4, normalized; bones/rest/export settings unchanged; animation FBX untouched",
    f"{tag3} armor plate creases: diagnosed as normal-map (clay render had almost none) -> inside light plates the normal map is reduced to a 3D-neighbour low-pass ({r['plate_normal_creases_removed_texels']} texels, {P_['plate_nrm_keep']} of the low-frequency volume kept); plate-interior mesh vertices Taubin-smoothed ({r['plate_mesh_smoothed']['verts']} verts, normal-direction <=3 mm, plate borders / >45 deg edges fixed) - abs/chest volume kept",
    f"{tag3} back and hip membranes: shape taken from the mirrored (x -> -x) body side by ray cast, rim mismatch blended in harmonically (back) / faded in over 0.5-3 cm (hip); UVs taken from the mirrored side so armor/suit/belt patterns continue; hip removal radius 7 -> 8.5 cm so the rim sits on the real hip; hip pod re-seated on the waist side",
]
drop = ("remaining AI texture artifacts", "new parts are rigid", "glow lines / visor")
ki = [k for k in m["known_issues"] if not k.startswith(drop)]
m["known_issues"] = ki + [
    "remaining: small irregular membrane edges where the hood lining meets the left shoulder (dark suit colour, mostly in shadow); membrane normal map detail is mirrored (bump direction flipped in x, subtle)",
    "new parts are rigid: back pack (Spine2) / hip pod (Hips) checked on Run, CrouchWalk, CrouchKneelIdle, JumpStab, StandStab sample frames - no visible clipping, not every frame checked",
    "glow lines / visor are bright cyan base color only - no emission map; the Unity material has no emission",
]
json.dump(m, open(mp, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("manifest updated", m["lods"])
