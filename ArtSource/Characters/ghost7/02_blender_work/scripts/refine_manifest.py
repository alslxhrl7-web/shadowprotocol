# refine_ai_parts.py + verify.py 다음에 실행: ghost7.manifest.json의 LOD 수치·변경 내역·알려진 한계만 고친다(나머지 항목은 그대로).
# 사용: (Blender 파이썬 또는 아무 파이썬) python refine_manifest.py <ghost7 폴더>
import json, sys
root = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else sys.argv[1]
mp = root + "/05_final_export/ghost7.manifest.json"
m = json.load(open(mp, encoding="utf-8"))
v = json.load(open(root + "/02_blender_work/verify_log.json"))["ghost7_final.fbx"]
r = json.load(open(root + "/02_blender_work/refine_log.json", encoding="utf-8"))["log"]
assert v["bone_names_ok"] and v["hierarchy_ok"] and v["bones"] == 53   # 몸 23 + 손가락 30(fingers.py)
m["date"] = "2026-12-07"; m["bones"] = v["bones"]
m["lods"] = {k: dict(tris=x["tris"], verts=x["verts"], max_influences=x["max_influences"]) for k, x in v["meshes"].items()}
m["height_m"] = v["meshes"]["ghost7_LOD0"]["height"]; m["feet_min_z_m"] = v["meshes"]["ghost7_LOD0"]["min_z"]
m["material"]["texture_swatches"] = "new hard-surface parts use 4 flat 32px swatches in unused atlas texels (armor / dark rubber / graphite / cyan glow)"
tag = "2026-12-04 AI-artifact pass (refine_ai_parts.py):"
tag2 = "2026-12-04 AI-artifact pass 2:"
tag3 = "2026-12-04 AI-artifact pass 3:"
tag4 = "2026-12-04 AI-artifact pass 4:"
tag5 = "2026-12-05 AI-artifact pass 5:"
tag6 = "2026-12-05 AI-artifact pass 6:"
tag7 = "2026-12-05 AI-artifact pass 7:"
tag9 = "2026-12-04 hand pass 9:"
tagS = "2026-12-04 right-hand split:"
tagF = "2026-12-07 finger bones:"
TS = v["hand_split_tris_sum"]   # LOD별 몸 + 떼어 낸 오른손 삼각형 합(verify.py)
P_ = json.load(open(root + "/02_blender_work/refine_log.json", encoding="utf-8"))["params"]
m["changes"] = [c for c in m["changes"] if not (c.startswith(tag) or c.startswith(tag2) or c.startswith(tag3) or c.startswith(tag4) or c.startswith(tag5) or c.startswith(tag6) or c.startswith(tag7) or c.startswith(tag9) or c.startswith(tagS) or c.startswith(tagF))] + [
    f"{tag} melted claw hands removed (wrist cut by plane, capped) -> segmented hard-surface robot hands: palm block + back plate + 4 fingers x 3 segments + thumb 2 segments + metacarpal, joint cylinders, wrist bearing; 100% rigid to LeftHand/RightHand; relaxed half-curl",
    f"{tag} fake glyph text on left forearm (top + underside) and right forearm underside erased; replaced by 3 thin glow lines (left top), 5-segment gauge (left underside), 2 glow lines (right underside); painted from texel 3D positions so lines run straight across UV islands",
    f"{tag} melted cyan device on the RIGHT hip (character's right; appears on the left of a front view) removed",
    f"{tag} {r['unused_cyan_texels_cleared']} stray cyan glyph/smear texels in unused atlas space and {r['back_smear_texels_cleared'] + r['waist_smear_texels_cleared']} smear texels around the removed devices cleared",
    f"{tag2} back-device and hip-device holes filled with smooth membranes (8 rings, boundary fixed, relaxed; bone weights interpolated from the rim) -> back pack shrunk 21x36 cm -> {r['pack_place']['w']*100:.1f}x{r['pack_place']['h']*100:.0f} cm (Spine2 rigid, follows back slope), hip pod 16x15x8.5 cm -> 8x9.8x3 cm (Hips rigid); upper device remains beside the hood (non-hood faces) removed",
    f"{tag2} armor plate texture: thin dark cracks closed ({r['panel_cracks_specks_fixed']['crack']} texels) and light specks on the suit opened ({r['panel_cracks_specks_fixed']['speck']}); plate/suit boundary re-cut from a 3D-neighbour Gaussian (no jaggies, no bleeding across UV islands) and redrawn with a constant ~2 px dark panel line + normal-map groove + rougher ORM",
    f"{tag2} neck collar: melted folds smoothed (Taubin, {r['collar_smoothed_verts']} verts, weights unchanged), collar texture replaced by clean suit colour with 3 segment grooves",
    f"{tag2} new parts and membranes use 64 px texture blocks copied from clean body armor / suit areas (+ graphite and edge-wear variants: chamfer faces are lighter, more metallic, less rough) instead of flat swatches",
    f"{tag2} LODs: LOD0 {TS['0']}, LOD1 {TS['1']}, LOD2 {TS['2']} tris (body + separate right hand); weights <=4, normalized; bones/rest/export settings unchanged; animation FBX untouched",
    f"{tag3} armor plate creases: diagnosed as normal-map (clay render had almost none) -> inside light plates the normal map is reduced to a 3D-neighbour low-pass ({r['plate_normal_creases_removed_texels']} texels, {P_['plate_nrm_keep']} of the low-frequency volume kept); plate-interior mesh vertices Taubin-smoothed ({r['plate_mesh_smoothed']['verts']} verts, normal-direction <=3 mm, plate borders / >45 deg edges fixed) - abs/chest volume kept",
    f"{tag3} back and hip membranes: shape taken from the mirrored (x -> -x) body side by ray cast, rim mismatch blended in harmonically (back) / faded in over 0.5-3 cm (hip); UVs taken from the mirrored side so armor/suit/belt patterns continue; hip removal radius 7 -> 8.5 cm so the rim sits on the real hip; hip pod re-seated on the waist side",
    f"{tag4} torn plate edges / scattered light chips / dark dots / back-centre drip marks: plate-vs-suit is now decided in 3D (texels voted into 6 mm voxels, 3D Gaussian ~9 mm, trilinear read-back; ~18 mm in the back-centre drip box) so plate shapes agree across UV-island seams; {r['plate_mask_cleanup']['light_chips_removed']} chip texels turned to suit and {r['plate_mask_cleanup']['dark_holes_filled']} hole/dot texels to plate (filled from same-material neighbours), then the smooth boundary + constant panel line are redrawn",
    f"{tag4} back membrane above z {P_['memb_dark_z']} (hood lining / left shoulder junction) uses the suit texture block instead of the mirrored shoulder plate (bright chip in game)",
    f"{tag4} mirrored-membrane normal map: no change needed - membranes are mirrored geometry sharing the source UVs, so MikkTSpace tangents (Blender and Unity) flip handedness automatically; flipping the texture would make it wrong",
    f"{tag5} armor/suit repaint: plate / graphite / suit decided in 3D (6 mm voxels, Gaussian, 3D opening+closing, small islands flipped) and every body texel repainted with its material's smooth 3D field pulled 60% toward the material median + 1% 3D noise (base, roughness, metal); suit normal map high frequencies removed too - stains, drip marks, torn edges, chips and dots gone",
    f"{tag5} membranes and {r['uv_overlap_faces']} faces that shared texels with other body parts in the original atlas (UV overlap - the source of polygon-shaped stains) now get their own UV islands in free atlas space and go through the same 3D material decision / repaint",
    f"{tag5} geometry: folded flap faces found and relaxed body-wide, right upper-thigh notch, hood-lining / left-shoulder crumples and collar smoothed; collar segment lines redrawn",
    f"{tag5} back pack 8 x 18 cm (base follows the skin, outer part rigid Spine2) and pod moved to the lower back (skin-following weights): every frame of all 9 clips checked with check_overlap.py - 0.0 mm penetration for pack and pod",
    f"{tag6} plate boundaries redefined instead of inherited: 3D plate mask averaged left/right (mirror voxels), closing 30 mm then opening 24 mm, small islands absorbed, Gaussian contour (~12 mm) -> symmetric constant-curvature plate outlines, repainted with redrawn panel lines",
    f"{tag6} both waist bands replaced by clean geometric 3D bands (2.5 cm wide, rounded ends, front z {P_['waist_bands']['front']['zc']} / back z {P_['waist_bands']['back']['zc']})",
    f"{tag6} baked AO blurred in 3D inside the repainted area (dark dots), 3D micro-grain noise on base / roughness / normal (restores fabric grain), forearm keeps only the drawn glow lines (old cyan specks repainted), small fold geometry relaxed (laplacian fix spots), loose sub-50-vertex mesh islands removed",
    f"{tag7} robot hands redesigned: anatomical lengths (middle longest, index/ring 93%, little 75%), knuckle line sloping toward the little finger, 3 phalanges 1 : 0.65 : 0.5 with round tapered sections, round tips and joint caps, relaxed fan splay (~6 deg) and curl increasing from index (11-15 deg) to little finger (25-32 deg), opposed thumb (metacarpal + 2 phalanges, rotated ~60 deg toward the palm) with thenar pad; still rigid to LeftHand/RightHand, mirrored",
    f"{tag7} texture: faces with degenerate / misplaced / edge-of-island UVs (sampled stray texels: dark diamond on the left thigh, cyan fleck on the left forearm) remapped to an interior texel at the same 3D spot; 4 px edge padding around every body UV island (base / normal / ORM) so filtering and mipmaps never pull old atlas leftovers",
    f"{tag7} geometry: faces with reversed winding after decimation (flat but normal opposite to the surroundings - the dark vertical crease under the front band) re-flipped after normals_make_consistent; right-thigh diagonal fold relaxed",
    f"{tag9} hand rest shape changed from a spread claw to a relaxed half-closed hand (no finger bones, so this shape shows in every clip): finger curl index 25/25/10, middle 30/30/12, ring 35/35/14, little 35/35/15 deg, splay 5 deg total, fingers 7% slimmer with >= 0.5 mm gaps, thumb lies beside the index (open 20, drop 10 deg) growing out of an enlarged thenar pad, slimmer joint caps (pass 10); palm block rounded (pillow edge), back-of-hand plate is a thin 3 mm rounded plate following the knuckle curvature; size, wrist bearing, rigid weights, mirror unchanged",
    f"{tagS} right-hand faces exported as separate skinned meshes ghost7_handR_LOD0/1/2 (same armature, RightHand 100% rigid, ghost7_mat, UV map1) so Unity can hide the relaxed hand while the fist + knife props are attached to RightHand; ghost7_LOD0/1/2 no longer contain it; vertices / normals / UVs / weights identical, per-LOD triangle sums unchanged ({TS['0']} / {TS['1']} / {TS['2']}); the work blend keeps the hand merged (common.split_hand_r, export.py --model-only)",
    f"{tagF} 30 finger bones added (<Left|Right>Hand<Thumb|Index|Middle|Ring|Pinky><1-3>, Mixamo naming; thumb = metacarpal + 2 phalanges), children of LeftHand/RightHand; the 23 body bones keep name / hierarchy / rest; bone Y = phalanx direction, +X rotation = curl on both hands; rest pose = the relaxed hand; every finger segment is 100% rigid to its bone (joint caps are cylinders on the joint axis, so they fill the gap at any curl); all 9 clips carry finger rotation keys (relax + breathing, half-closed run, open planting hands in Roll, knife grip on the right hand in StandStab / JumpStab) - body keys unchanged (fingers.py, POSES / CLIP_HANDS tables)",
]
drop = ("remaining", "new parts are rigid", "glow lines / visor", "robot hands touch")   # 아래에서 다시 넣는 줄(안 지우면 돌릴 때마다 쌓인다)
ki = [k for k in m["known_issues"] if not k.startswith(drop)]
ov = json.load(open(root + "/02_blender_work/overlap_log.json"))
hands_max = max(c["hands"]["max_mm"] for c in ov.values())
m["known_issues"] = ki + [
    f"robot hands touch the body / thighs inside some clips (max {hands_max} mm, CrouchWalk / JumpStab) - contact baked into the animations, not a model defect; pack and pod: 0 mm in every frame",
    "glow lines / visor are bright cyan base color; Unity builds the emissive map from it (ShadowProtocolGhost7.BuildEmissive)",
]
m["overlap_check"] = ov
json.dump(m, open(mp, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("manifest updated", m["lods"])
