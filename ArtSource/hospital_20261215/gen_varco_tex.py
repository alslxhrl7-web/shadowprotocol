# VARCO GLB에 든 텍스처를 꺼내 HDRP용으로 바꾼다: BaseColor / Normal(그대로, OpenGL) / Mask(R 금속, G AO=1, B 0, A 매끈함 = 1 − 거칠기)
#   python -I gen_varco_tex.py <varco 폴더> <텍스처 출력 폴더> [확인용 폴더]
import sys, os, json, struct, io, numpy as np
from PIL import Image
SRC, OUT = sys.argv[1], sys.argv[2]; DBG = sys.argv[3] if len(sys.argv) > 3 else None
def glb_images(path):
    d = open(path, "rb").read()
    jl = struct.unpack_from("<I", d, 12)[0]; js = json.loads(d[20:20 + jl]); bo = 20 + jl + 8
    def img(ti):
        if ti is None: return None
        bv = js["bufferViews"][js["images"][js["textures"][ti["index"]]["source"]]["bufferView"]]
        o = bo + bv.get("byteOffset", 0); return Image.open(io.BytesIO(d[o:o + bv["byteLength"]]))
    m = js["materials"][0]; p = m.get("pbrMetallicRoughness", {})
    print("  ", os.path.basename(path), "계수", p.get("baseColorFactor"), p.get("metallicFactor"), p.get("roughnessFactor"))
    return img(p.get("baseColorTexture")), img(m.get("normalTexture")), img(p.get("metallicRoughnessTexture")), p
def convert(glb, name, fix=None):
    path = os.path.join(SRC, glb)
    if not os.path.exists(path): print("   없음", glb); return
    base, nrm, mr, p = glb_images(path)
    base = base.convert("RGB"); n = base.size[0]
    b = np.asarray(base).astype(np.float64) / 255.0
    if mr is not None:
        a = np.asarray(mr.convert("RGB").resize((n, n))).astype(np.float64) / 255.0
        rough = a[..., 1] * p.get("roughnessFactor", 1.0); metal = a[..., 2] * p.get("metallicFactor", 1.0)
    else: rough = np.full((n, n), 0.6); metal = np.zeros((n, n))
    if fix: b, rough, metal = fix(b, rough, metal)
    Image.fromarray((np.clip(b, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(f"{OUT}/Hosp_{name}_BaseColor.png")
    (nrm.convert("RGB") if nrm is not None else Image.new("RGB", (n, n), (128, 128, 255))).resize((n, n)).save(f"{OUT}/Hosp_{name}_Normal.png")
    m = np.stack([metal, np.ones((n, n)), np.zeros((n, n)), 1 - rough], -1)
    Image.fromarray((np.clip(m, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{OUT}/Hosp_{name}_Mask.png")
    print("  ", name, n, "거칠기 평균 %.2f 금속 평균 %.2f" % (rough.mean(), metal.mean()))
    if DBG:
        os.makedirs(DBG, exist_ok=True); Image.open(f"{OUT}/Hosp_{name}_BaseColor.png").resize((1024, 1024)).save(f"{DBG}/{name}_base.jpg")
        Image.fromarray((np.clip(np.stack([metal, rough, rough * 0], -1), 0, 1) * 255).astype(np.uint8)).resize((512, 512)).save(f"{DBG}/{name}_mr.jpg")
FIX = {}
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "varco_fix.py"), encoding="utf-8").read()) if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), "varco_fix.py")) else None
convert("door_ward.glb", "WardDoor", FIX.get("WardDoor")); convert("bench3.glb", "Bench", FIX.get("Bench")); 
if "IcuDoor" in FIX: convert("door_icu.glb", "IcuDoor", FIX.get("IcuDoor"))
