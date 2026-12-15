# -*- coding: utf-8 -*-
"""씬 YAML을 읽어 물체 경로·월드 변환·활성·메시·충돌체·조명을 뽑는다(읽기 전용).
사용: python scene_dump.py <scene.unity> <out.json>"""
import sys, re, json, math
src, out = sys.argv[1], sys.argv[2]
txt = open(src, encoding="utf-8", errors="replace").read()
docs = re.split(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\n", txt, flags=re.M)
objs = {}
for i in range(1, len(docs), 3):
    objs[docs[i + 1]] = (int(docs[i]), docs[i + 2])
def f(body, key):
    m = re.search(r"^\s*" + key + r": (.*)$", body, re.M)
    return m.group(1).strip() if m else None
def vec(s):
    return [float(x) for x in re.findall(r"[-+0-9.eE]+", re.sub(r"[xyzw]:", "", s))]
GO, TR = {}, {}
comp = {}
for fid, (cls, body) in objs.items():
    if cls == 1:
        GO[fid] = dict(name=f(body, "m_Name"), active=f(body, "m_IsActive") == "1", comps=re.findall(r"component: \{fileID: (-?\d+)\}", body), static=f(body, "m_StaticEditorFlags"), layer=f(body, "m_Layer"))
    elif cls in (4, 224):
        mg = re.search(r"m_GameObject: \{fileID: (-?\d+)\}", body)
        mp = re.search(r"m_Father: \{fileID: (-?\d+)\}", body)
        if not mg or not mp or not f(body, "m_LocalPosition"): continue
        go, par = mg.group(1), mp.group(1)
        TR[fid] = dict(go=go, parent=par, p=vec(f(body, "m_LocalPosition")), r=vec(f(body, "m_LocalRotation")), s=vec(f(body, "m_LocalScale")),
                       children=re.findall(r"- \{fileID: (-?\d+)\}", body.split("m_Children:")[1].split("m_Father")[0]) if "m_Children:" in body else [])
go2tr = {t["go"]: k for k, t in TR.items()}
def qmul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return [aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz]
def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx, ty, tz = 2*(y*vz-z*vy), 2*(z*vx-x*vz), 2*(x*vy-y*vx)
    return [vx+w*tx+(y*tz-z*ty), vy+w*ty+(z*tx-x*tz), vz+w*tz+(x*ty-y*tx)]
cache = {}
def world(tid):
    if tid in cache: return cache[tid]
    t = TR[tid]
    go = GO.get(t["go"], dict(name="?", active=True))
    if t["parent"] in TR:
        pp, pr, ps, ppath, pact = world(t["parent"])
        lp = [t["p"][i]*ps[i] for i in range(3)]
        wp = [a+b for a, b in zip(pp, qrot(pr, lp))]
        wr = qmul(pr, t["r"]); ws = [ps[i]*t["s"][i] for i in range(3)]
        res = (wp, wr, ws, ppath + "/" + go["name"], pact and go["active"])
    else:
        res = (t["p"], t["r"], t["s"], go["name"], go["active"])
    cache[tid] = res
    return res
PRIM = {"10202": "Cube", "10206": "Cylinder", "10207": "Sphere", "10208": "Capsule", "10209": "Plane", "10210": "Quad"}
rows = []
for tid, t in TR.items():
    if t["go"] not in GO: continue
    wp, wr, ws, path, act = world(tid)
    g = GO[t["go"]]
    row = dict(path=path, active=act, pos=[round(x, 3) for x in wp], rot=[round(x, 4) for x in wr], scale=[round(x, 3) for x in ws], static=g["static"], layer=g["layer"])
    for c in g["comps"]:
        if c not in objs: continue
        cls, body = objs[c]
        if cls == 33:
            m = re.search(r"m_Mesh: \{fileID: (-?\d+)(?:, guid: (\w+))?", body)
            if m: row["mesh"] = PRIM.get(m.group(1), m.group(1)) if (m.group(2) or "").startswith("0000000000000000e") else (m.group(1) + ":" + (m.group(2) or "scene"))
        elif cls == 23:
            row["rend"] = f(body, "m_Enabled") == "1"
            row["mats"] = re.findall(r"guid: (\w+)", body.split("m_Materials:")[1].split("m_StaticBatchInfo")[0])
            row["shadow"] = f(body, "m_CastShadows")
        elif cls == 65:
            row.setdefault("col", []).append(dict(t="box", en=f(body, "m_Enabled") == "1", trig=f(body, "m_IsTrigger") == "1", size=vec(f(body, "m_Size")), center=vec(f(body, "m_Center"))))
        elif cls == 64:
            row.setdefault("col", []).append(dict(t="mesh", en=f(body, "m_Enabled") == "1"))
        elif cls in (135, 136):
            row.setdefault("col", []).append(dict(t="sph/cap", en=f(body, "m_Enabled") == "1"))
        elif cls == 108:
            row["light"] = dict(type=f(body, "m_Type"), en=f(body, "m_Enabled") == "1", inten=f(body, "m_Intensity"), range=f(body, "m_Range"), col=vec(f(body, "m_Color")), spot=f(body, "m_SpotAngle"))
        elif cls == 114:
            row.setdefault("scripts", []).append(re.search(r"m_Script: \{fileID: \d+, guid: (\w+)", body).group(1) if "m_Script" in body else "?")
    rows.append(row)
rows.sort(key=lambda r: r["path"])
json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
print(len(rows), "objects")
