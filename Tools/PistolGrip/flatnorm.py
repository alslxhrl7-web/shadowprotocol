# 넓은 평면의 모서리 법선을 면 법선으로 못 박는다(삼각형으로 나눈 뒤): 둥글린 모서리 법선이 넓은 면에 섞이면 부챗살 같은 빛 얼룩이 생긴다
import numpy as np,math
def fix(o,area=60e-6,ang=38):
    me=o.data; n=len(me.polygons); N=np.empty(n*3); me.polygons.foreach_get('normal',N); N=N.reshape(-1,3); A=np.empty(n); me.polygons.foreach_get('area',A)
    L=np.empty(len(me.loops),int); me.loops.foreach_get('vertex_index',L); L=L.reshape(-1,3); co=np.empty(len(me.vertices)*3); me.vertices.foreach_get('co',co); co=co.reshape(-1,3)
    d=(N*co[L[:,0]]).sum(1); key={}; pid=np.empty(n,int)
    for i in range(n): pid[i]=key.setdefault((*np.round(N[i],2).tolist(),round(d[i]*5000)),len(key))
    PA=np.bincount(pid,A); big=PA[pid]>area; adj={}
    for i in np.where(big)[0]:
        for v in L[i]: adj.setdefault(v,[]).append(i)
    C=np.array([c.vector[:] for c in me.corner_normals]).reshape(-1,3,3); ct=math.cos(math.radians(ang))
    for i in range(n):
        for k in range(3):
            if big[i]: C[i,k]=N[i]; continue
            q=[j for j in adj.get(L[i,k],()) if N[j]@N[i]>ct]
            if q: C[i,k]=N[max(q,key=lambda j:PA[pid[j]])]
    me.normals_split_custom_set(C.reshape(-1,3).tolist()); print('평면 법선',o.name,int(big.sum()),'/',n)
