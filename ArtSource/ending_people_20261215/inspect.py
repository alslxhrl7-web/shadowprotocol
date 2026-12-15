import bpy, sys
from mathutils import Vector
P="C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Models/CharactersFinal/"
for f in ["supervisor_v2_final.fbx","female_agent_final.fbx"]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=P+f)
    print("=====",f)
    for o in bpy.data.objects:
        print("OBJ",o.name,o.type,o.parent.name if o.parent else None,[round(x,4) for x in o.location],[round(x,4) for x in o.rotation_euler],[round(x,4) for x in o.scale])
        if o.type=='MESH':
            m=o.data
            m.calc_loop_triangles()
            print("  verts",len(m.vertices),"tris",len(m.loop_triangles),"mats",[s.material.name if s.material else None for s in o.material_slots],"uv",[u.name for u in m.uv_layers],"vg",len(o.vertex_groups),"shapekeys",bool(m.shape_keys))
            ws=[o.matrix_world@v.co for v in m.vertices]
            mn=Vector((min(v.x for v in ws),min(v.y for v in ws),min(v.z for v in ws)));mx=Vector((max(v.x for v in ws),max(v.y for v in ws),max(v.z for v in ws)))
            print("  bounds",[round(x,3) for x in mn],[round(x,3) for x in mx])
            # loose parts count
            import bmesh
            bm=bmesh.new();bm.from_mesh(m);bm.verts.ensure_lookup_table()
            seen=set();parts=[]
            for v in bm.verts:
                if v.index in seen: continue
                st=[v];seen.add(v.index);idx=[]
                while st:
                    a=st.pop();idx.append(a.index)
                    for e in a.link_edges:
                        b=e.other_vert(a)
                        if b.index not in seen: seen.add(b.index);st.append(b)
                parts.append(idx)
            parts.sort(key=len,reverse=True)
            print("  parts",len(parts))
            for p in parts[:40]:
                zs=[ws[i].z for i in p];xs=[ws[i].x for i in p];ys=[ws[i].y for i in p]
                print("   part n=%d x[%.3f %.3f] y[%.3f %.3f] z[%.3f %.3f]"%(len(p),min(xs),max(xs),min(ys),max(ys),min(zs),max(zs)))
        if o.type=='ARMATURE':
            print("  bones",len(o.data.bones))
            for b in o.data.bones:
                h=o.matrix_world@b.head_local;t=o.matrix_world@b.tail_local
                print("   %-22s parent=%-18s head=(%.3f %.3f %.3f) tail=(%.3f %.3f %.3f)"%(b.name,b.parent.name if b.parent else None,h.x,h.y,h.z,t.x,t.y,t.z))
    print("actions",[a.name for a in bpy.data.actions])
