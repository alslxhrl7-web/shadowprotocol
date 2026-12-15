# 씬 YAML에서 지정한 뿌리 아래 물체를 뽑는다(읽기 전용).
# python scene_dump.py <scene.unity> <Assets 폴더> <out.json> <뿌리 경로>...
import sys, re, os, json, math, glob

scene, assets, outp = sys.argv[1], sys.argv[2], sys.argv[3]
roots = sys.argv[4:]
txt = open(scene, encoding="utf-8", errors="replace").read()
docs = re.split(r"^--- !u!(\d+) &(\d+)( stripped)?\s*$", txt, flags=re.M)
objs = {}
for i in range(1, len(docs), 4):
    objs[int(docs[i + 1])] = (int(docs[i]), docs[i + 3], bool(docs[i + 2]))

def f(body, key, default=None):
    m = re.search(r"^\s*" + re.escape(key) + r": (.*)$", body, flags=re.M)
    return m.group(1).strip() if m else default
def vec(s):
    return {k: float(v) for k, v in re.findall(r"(\w): ([-\d.e]+)", s or "")}
def fid(s):
    m = re.search(r"fileID: (-?\d+)", s or ""); return int(m.group(1)) if m else 0
def guid(s):
    m = re.search(r"guid: ([0-9a-f]+)", s or ""); return m.group(1) if m else ""

guid2path = {}
for mp in glob.glob(os.path.join(assets, "**", "*.meta"), recursive=True):
    try:
        h = open(mp, encoding="utf-8", errors="replace").read(400)
    except Exception:
        continue
    m = re.search(r"guid: ([0-9a-f]+)", h)
    if m: guid2path[m.group(1)] = os.path.relpath(mp[:-5], assets).replace("\\", "/")

GO = {}; TR = {}; go2tr = {}; comps = {}
for i, (t, b, st) in objs.items():
    if t == 1:
        GO[i] = dict(name=f(b, "m_Name", ""), active=f(b, "m_IsActive", "1") == "1",
                     comps=[int(x) for x in re.findall(r"- component: \{fileID: (\d+)\}", b)])
    elif t == 4:
        g = fid(f(b, "m_GameObject")); TR[i] = dict(go=g, p=vec(f(b, "m_LocalPosition")), r=vec(f(b, "m_LocalRotation")),
                                                  s=vec(f(b, "m_LocalScale")), father=fid(f(b, "m_Father")),
                                                  kids=[int(x) for x in re.findall(r"^\s+- \{fileID: (\d+)\}", b.split("m_Children:")[1].split("m_Father")[0], flags=re.M)] if "m_Children:" in b else [])
        go2tr[g] = i

def qmul(a, b):
    return dict(w=a["w"]*b["w"]-a["x"]*b["x"]-a["y"]*b["y"]-a["z"]*b["z"],
                x=a["w"]*b["x"]+a["x"]*b["w"]+a["y"]*b["z"]-a["z"]*b["y"],
                y=a["w"]*b["y"]-a["x"]*b["z"]+a["y"]*b["w"]+a["z"]*b["x"],
                z=a["w"]*b["z"]+a["x"]*b["y"]-a["y"]*b["x"]+a["z"]*b["w"])
def qrot(q, v):
    u = dict(w=0, x=v[0], y=v[1], z=v[2]); c = dict(w=q["w"], x=-q["x"], y=-q["y"], z=-q["z"])
    r = qmul(qmul(q, u), c); return [r["x"], r["y"], r["z"]]
def world(tid):
    chain = []
    while tid and tid in TR: chain.append(TR[tid]); tid = TR[tid]["father"]
    p = [0, 0, 0]; q = dict(w=1, x=0, y=0, z=0); s = [1, 1, 1]; act = True
    for t in reversed(chain):
        lp = [t["p"]["x"]*s[0], t["p"]["y"]*s[1], t["p"]["z"]*s[2]]
        rp = qrot(q, lp); p = [p[k]+rp[k] for k in range(3)]
        q = qmul(q, t["r"]); s = [s[0]*t["s"]["x"], s[1]*t["s"]["y"], s[2]*t["s"]["z"]]
        if t["go"] in GO and not GO[t["go"]]["active"]: act = False
    return p, q, s, act
def euler_y(q):
    return math.degrees(math.atan2(2*(q["w"]*q["y"]+q["x"]*q["z"]), 1-2*(q["y"]**2+q["x"]**2)))
def path(tid):
    n = []
    while tid and tid in TR:
        n.append(GO.get(TR[tid]["go"], {}).get("name", "?")); tid = TR[tid]["father"]
    return "/".join(reversed(n))
MESH = {10202: "Cube", 10206: "Cylinder", 10210: "Quad", 10207: "Sphere", 10208: "Capsule", 10209: "Plane"}
def info(tid):
    t = TR[tid]; g = GO.get(t["go"]);
    if not g: return None
    p, q, s, act = world(tid)
    d = dict(path=path(tid), pos=[round(x, 4) for x in p], rot=[round(q[k], 5) for k in "xyzw"], yaw=round(euler_y(q), 2),
             scale=[round(x, 4) for x in s], active=act, comps=[])
    for c in g["comps"]:
        if c not in objs: continue
        ty, b, _ = objs[c]
        if ty == 33:
            m = f(b, "m_Mesh"); d["mesh"] = MESH.get(fid(m), guid2path.get(guid(m), "?") + "#" + str(fid(m)))
        elif ty == 23:
            d["rend"] = f(b, "m_Enabled", "1") == "1"
            mm = re.findall(r"^\s+- \{fileID: \d+, guid: ([0-9a-f]+)", b.split("m_Materials:")[1].split("m_StaticBatchInfo")[0], flags=re.M)
            d["mats"] = [os.path.basename(guid2path.get(x, x)) for x in mm]
            d["shadow"] = f(b, "m_CastShadows")
        elif ty == 65:
            d["box"] = dict(size=vec(f(b, "m_Size")), center=vec(f(b, "m_Center")), trig=f(b, "m_IsTrigger") == "1", en=f(b, "m_Enabled", "1") == "1")
        elif ty in (64, 136, 135):
            d["col"] = {64: "Mesh", 136: "Capsule", 135: "Sphere"}[ty]
        elif ty == 114:
            d.setdefault("scripts", []).append(os.path.basename(guid2path.get(guid(f(b, "m_Script")), "?")))
        elif ty == 108: d["light"] = True
        elif ty == 208: d["navobs"] = True
        else: d["comps"].append(ty)
    d["layer"] = f(objs[t["go"]][1], "m_Layer"); d["static"] = f(objs[t["go"]][1], "m_StaticEditorFlags"); d["tag"] = f(objs[t["go"]][1], "m_TagString")
    return d
out = []
def walk(tid, depth, maxd):
    d = info(tid)
    if d: d["depth"] = depth; out.append(d)
    if depth < maxd:
        for k in TR[tid]["kids"]:
            if k in TR: walk(k, depth + 1, maxd)
allp = {path(t): t for t in TR}
for r in roots:
    if r == "@top":
        for t in TR:
            if TR[t]["father"] == 0: walk(t, 0, 1)
        continue
    if r in allp: walk(allp[r], 0, 9)
    else: print("없음:", r)
json.dump(out, open(outp, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
print(len(out), "개")
