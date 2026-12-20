# low.blend(human_low.py)에 UV를 펴고 원본의 색 · 주름(노멀) · 그늘을 굽는다: blender -b low.blend -P human_bake.py -- <작업 폴더> <크기>
import bpy,sys,bmesh,math,numpy as np
a=sys.argv[sys.argv.index('--')+1:]; O=a[0]+'/'; SZ=int(a[1])
h=bpy.data.objects['high']; l=bpy.data.objects['low']; bpy.ops.object.select_all(action='DESELECT'); h.hide_render=l.hide_render=False
bpy.context.view_layer.objects.active=l; l.select_set(True)
bm=bmesh.new(); bm.from_mesh(l.data)
bmesh.ops.delete(bm,geom=[f for f in bm.faces if all(v.co.z<.02 for v in f.verts) or (f.normal.z<-.8 and f.calc_center_median().z<.03)],context='FACES')   # 손목 절단면은 연다
bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
# 솔기: 손등 / 손바닥 경계. 이웃 면끼리 고르게 해 들쭉날쭉하지 않게
bm.faces.ensure_lookup_table(); bm.faces.index_update(); s=np.array([f.normal.y for f in bm.faces]); nb=[[g.index for e in f.edges for g in e.link_faces if g!=f] for f in bm.faces]
for _ in range(6): s=np.array([.5*s[i]+.5*np.mean(s[n]) for i,n in enumerate(nb)])
p=s>0
for _ in range(12):
    q=p.copy()
    for i,n in enumerate(nb):
        c=sum(p[j]!=p[i] for j in n)
        if c>=3 or (c==2 and len(n)==4 and abs(s[i])<.15 and p[n].sum()*2==len(n) and i%2==0): q[i]=not p[i]
    p=q
# 작은 섬은 둘레에 붙인다
seen=set(); comp=[]
for i in range(len(p)):
    if i in seen: continue
    st=[i]; seen.add(i); c=[]
    while st:
        k=st.pop(); c.append(k)
        for j in nb[k]:
            if j not in seen and p[j]==p[i]: seen.add(j); st.append(j)
    comp.append(c)
for c in sorted(comp,key=len)[:-2]: p[c]=~p[c]
print('HB 조각',sorted(map(len,comp)))
for e in bm.edges: e.seam=bool(len(e.link_faces)==2 and p[e.link_faces[0].index]!=p[e.link_faces[1].index])
for f in bm.faces: f.smooth=True
bm.to_mesh(l.data); bm.free()
if not l.data.uv_layers: l.data.uv_layers.new(name='UVMap')
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.unwrap(method='MINIMUM_STRETCH',margin=.01); bpy.ops.uv.average_islands_scale(); bpy.ops.uv.pack_islands(margin=.008,rotate=True); bpy.ops.object.mode_set(mode='OBJECT')
sc=bpy.context.scene; sc.render.engine='CYCLES'; sc.cycles.device='CPU'; sc.cycles.samples=8; sc.render.threads_mode='FIXED'; sc.render.threads=8
m=bpy.data.materials.new('low'); m.use_nodes=True; l.data.materials.clear(); l.data.materials.append(m); nt=m.node_tree; nd=nt.nodes.new('ShaderNodeTexImage'); nt.nodes.active=nd
h.select_set(True); bpy.context.view_layer.objects.active=l; b=sc.render.bake; b.use_selected_to_active=True; b.cage_extrusion=.012; b.max_ray_distance=.03; b.margin=12
hm=h.data.materials[0]; bs=[n for n in hm.node_tree.nodes if n.type=='BSDF_PRINCIPLED'][0]
for k in list(bs.inputs['Metallic'].links): hm.node_tree.links.remove(k)
bs.inputs['Metallic'].default_value=0
for n,t,kw in (('color','DIFFUSE',dict(pass_filter={'COLOR'})),('normal','NORMAL',{}),('ao','AO',{})):
    im=bpy.data.images.new(n,SZ,SZ,float_buffer=False); im.colorspace_settings.name='sRGB' if n=='color' else 'Non-Color'; nd.image=im
    sc.cycles.samples=48 if n=='ao' else 4; bpy.ops.object.bake(type=t,**kw); im.filepath_raw=O+f'skin_{n}.png'; im.file_format='PNG'; im.save(); print('HB 구움',n)
me=l.data; me.calc_loop_triangles(); uv=me.uv_layers.active.data
v=np.array([x.co[:] for x in me.vertices]); t=np.array([x.vertices[:] for x in me.loop_triangles]); lo=np.array([x.loops[:] for x in me.loop_triangles]); U=np.array([x.uv[:] for x in uv]); pal=p[[x.polygon_index for x in me.loop_triangles]]
np.savez(O+'low.npz',v=v,t=t,uv=U[lo],palm=pal); print('HB 정점',len(v),'삼각형',len(t)); bpy.ops.wm.save_as_mainfile(filepath=O+'low_uv.blend')
