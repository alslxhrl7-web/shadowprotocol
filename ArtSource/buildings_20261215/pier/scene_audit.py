# -*- coding: utf-8 -*-
"""씬 YAML을 읽어 지정 그룹 아래 '실제로 보이는' 렌더러를 월드 좌표와 함께 적는다(읽기만)."""
import re, sys, json, math, io
SCENE = sys.argv[1]; OUT = sys.argv[2]; ROOTS = sys.argv[3:]
txt = io.open(SCENE, encoding='utf-8').read()
docs = re.split(r'^--- !u!(\d+) &(\d+)(?: stripped)?\n', txt, flags=re.M)
objs = {}
for i in range(1, len(docs), 3):
    objs[docs[i+1]] = (int(docs[i]), docs[i+2])
def f(body, key, default=None):
    m = re.search(r'^  ' + key + r': (.*)$', body, re.M); return m.group(1) if m else default
def vec(s):
    return [float(x) for x in re.findall(r'[xyzw]: ([-\d.e]+)', s)]
GO = {}; TR = {}; go_tr = {}; go_comp = {}
for fid, (cls, body) in objs.items():
    if cls == 1:
        comps = re.findall(r'- component: \{fileID: (\d+)\}', body)
        GO[fid] = dict(name=f(body, 'm_Name', ''), active=f(body, 'm_IsActive', '1') == '1', comps=comps)
    elif cls == 4:
        go = re.search(r'm_GameObject: \{fileID: (\d+)\}', body)
        par = re.search(r'm_Father: \{fileID: (\d+)\}', body)
        TR[fid] = dict(go=go.group(1) if go else '0', par=par.group(1) if par else '0',
                       p=vec(f(body, 'm_LocalPosition', '')), q=vec(f(body, 'm_LocalRotation', '')), s=vec(f(body, 'm_LocalScale', '')))
        if go: go_tr[go.group(1)] = fid
def qmul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return [aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz]
def qrot(q, v):
    x, y, z, w = q; vx, vy, vz = v
    tx = 2*(y*vz - z*vy); ty = 2*(z*vx - x*vz); tz = 2*(x*vy - y*vx)
    return [vx + w*tx + (y*tz - z*ty), vy + w*ty + (z*tx - x*tz), vz + w*tz + (x*ty - y*tx)]
cache = {}
def world(tid):
    if tid in cache: return cache[tid]
    t = TR.get(tid)
    if t is None or not t['p']: r = ([0,0,0],[0,0,0,1],[1,1,1],'',True)
    else:
        nm = GO.get(t['go'], {}).get('name', '?'); act = GO.get(t['go'], {}).get('active', True)
        if t['par'] == '0' or t['par'] not in TR: r = (t['p'], t['q'], t['s'], nm, act)
        else:
            pp, pq, ps, ppath, pact = world(t['par'])
            lp = [t['p'][k]*ps[k] for k in range(3)]
            wp = [a+b for a, b in zip(pp, qrot(pq, lp))]
            r = (wp, qmul(pq, t['q']), [ps[k]*t['s'][k] for k in range(3)], ppath + '/' + nm, pact and act)
    cache[tid] = r; return r
PRIM = {'10202':'Cube','10206':'Cylinder','10207':'Sphere','10208':'Capsule','10209':'Plane','10210':'Quad'}
rows = []
for fid, (cls, body) in objs.items():
    if cls != 23: continue
    gm = re.search(r'm_GameObject: \{fileID: (\d+)\}', body)
    if not gm: continue
    go = gm.group(1)
    if go not in GO or go not in go_tr: continue
    wp, wq, ws, path, act = world(go_tr[go])
    if not any(path.startswith(r) for r in ROOTS): continue
    mesh = 'none'; mguid = ''
    cols = []
    for c in GO[go]['comps']:
        cc = objs.get(c)
        if cc and cc[0] == 33:
            m = re.search(r'm_Mesh: \{fileID: (-?\d+)(?:, guid: (\w+))?', cc[1])
            if m:
                mguid = m.group(2) or ''
                mesh = PRIM.get(m.group(1), 'mesh:' + m.group(1)) if mguid.startswith('0000000000000000e') else 'asset:' + mguid[:8] + ':' + m.group(1)
        if cc and cc[0] in (65, 64, 136, 135): cols.append(cc[0])
    mat = re.search(r'm_Materials:\n\s+- \{fileID: (-?\d+)(?:, guid: (\w+))?', body)
    rows.append(dict(path=path, mesh=mesh, enabled=f(body, 'm_Enabled', '1') == '1', active=act,
                     pos=[round(v, 3) for v in wp], rot=[round(v, 4) for v in wq], scale=[round(v, 3) for v in ws],
                     mat=(mat.group(2) or '') if mat else '', cols=cols, shadow=f(body, 'm_CastShadows', '?')))
json.dump(rows, io.open(OUT, 'w', encoding='utf-8'), ensure_ascii=False, indent=0)
from collections import Counter
c = Counter()
for r in rows:
    vis = r['active'] and r['enabled']
    grp = '/'.join(r['path'].split('/')[:3])
    c[(grp, r['mesh'] if not r['mesh'].startswith('asset') else 'asset', vis)] += 1
for k, v in sorted(c.items()): print(v, k)
