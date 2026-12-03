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
m["changes"] = [c for c in m["changes"] if not c.startswith(tag)] + [
    f"{tag} melted claw hands removed (wrist cut by plane, capped) -> segmented hard-surface robot hands: palm block + back plate + 4 fingers x 3 segments + thumb 2 segments + metacarpal, joint cylinders, wrist bearing; 100% rigid to LeftHand/RightHand; relaxed half-curl",
    f"{tag} fake glyph text on left forearm (top + underside) and right forearm underside erased; replaced by 3 thin glow lines (left top), 5-segment gauge (left underside), 2 glow lines (right underside); painted from texel 3D positions so lines run straight across UV islands",
    f"{tag} melted device behind left shoulder -> tapered battery pack (rounded bevel, centre armor plate, 3 cell bands, 1 glow line, 2 terminals), rigid to Spine2, sized to cover the removed area",
    f"{tag} melted cyan device on the RIGHT hip (character's right; appears on the left of a front view) -> bevelled hip pod (base plate, armor cover, 1 glow line, belt loop), rigid to Hips",
    f"{tag} {r['unused_cyan_texels_cleared']} stray cyan glyph/smear texels in unused atlas space and {r['back_smear_texels_cleared'] + r['waist_smear_texels_cleared']} smear texels around the removed devices cleared",
    f"{tag} LODs rebuilt (body decimated + per-LOD part detail): LOD0 {v['meshes']['ghost7_LOD0']['tris']}, LOD1 {v['meshes']['ghost7_LOD1']['tris']}, LOD2 {v['meshes']['ghost7_LOD2']['tris']} tris; weights <=4, normalized; bones/rest/export settings unchanged; animation FBX untouched",
]
ki = [k for k in m["known_issues"] if not k.startswith("remaining AI texture artifacts")]
m["known_issues"] = ki + [
    "remaining AI texture artifacts: jagged dark lines painted on chest/arm plates, mushy neck collar (hands, forearm text, back device, hip device fixed 2026-12-04)",
    "new parts are rigid: back pack (Spine2) may clip the left shoulder blade on big arm raises; hip pod (Hips) may touch the right thigh in deep crouch",
    "glow lines / visor are bright cyan base color only - no emission map; the Unity material has no emission",
]
json.dump(m, open(mp, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
print("manifest updated", m["lods"])
