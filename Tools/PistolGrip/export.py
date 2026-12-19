import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from grip import *
out=[]
for name,dump,ko in (('heavyguard_v2','handdump_1.txt','중무장 경비'),('supervisor_v2','handdump_2.txt','감독관형 경비')):
    H=Hand(name,dump); z=np.load(S+name+'_fit.npz'); x=z['x'];R=z['R']; G=H.pose(x)
    f=lambda a:', '.join('%.4ff'%v for v in a)
    q=Rn.from_matrix(R).as_quat(); L=[]
    for j in range(1,16):
        r=G[j][:3,:3]@Rn.from_quat(H.q[H.bn[j]]).as_matrix(); L.append('new Quaternion(%s)'%f(Rn.from_matrix(r).as_quat()))
    rows=',\n'.join('                    '+', '.join(L[i:i+3]) for i in range(0,15,3))
    out.append('''            new Grip { name = "%s", indexL = new Vector3(%s),
                gunPos = new Vector3(%s), gunRot = new Quaternion(%s),
                fingers = new[] { // 검지 · 중지 · 약지 · 새끼 · 엄지, 첫 · 둘째 · 끝 마디
%s } }'''%(ko,f(H.P['LeftHandIndex1']),f(x[3:6]),f(q),rows))
open(S+'grips.txt','w',encoding='utf-8').write(',\n'.join(out))
