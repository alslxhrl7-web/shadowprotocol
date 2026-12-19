import bpy,sys,json
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=a[0])
arm=[o for o in bpy.data.objects if o.type=='ARMATURE'][0]
out={'bones':{}, 'meshes':[]}
def sub(b):
    r=[b]
    for c in b.children: r+=sub(c)
    return r
hand=[b for b in arm.data.bones if b.name.split(':')[-1]=='LeftHand'][0]
names={b.name for b in sub(hand)}
for b in sub(hand): out['bones'][b.name]=list(arm.matrix_world@b.head_local)
for o in bpy.data.objects:
    if o.type!='MESH': continue
    g={v.index:v.name for v in o.vertex_groups}; mp={}; V=[]; W=[]
    for v in o.data.vertices:
        w={g[x.group]:x.weight for x in v.groups if x.weight>1e-4}
        if sum(x for n,x in w.items() if n in names)<0.2: continue
        mp[v.index]=len(V); V.append(list(o.matrix_world@v.co)); W.append(w)
    F=[]
    for p in o.data.polygons:
        vs=list(p.vertices)
        if all(i in mp for i in vs):
            for k in range(1,len(vs)-1): F.append([mp[vs[0]],mp[vs[k]],mp[vs[k+1]]])
    print('MESH',o.name,len(V),len(F))
    if V: out['meshes'].append({'name':o.name,'v':V,'w':W,'f':F})
json.dump(out,open(a[1],'w'))
