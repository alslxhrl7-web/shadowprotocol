import re,json,numpy as np,sys; sys.path.insert(0,'.')
from scipy.spatial.transform import Rotation as R
from grip import Hand,FN
t=open('grips.txt',encoding='utf-8').read().split('new Grip')[1:]
for name,s in zip(('heavyguard_v2','supervisor_v2'),t):
    q=np.array([[float(x.rstrip('f')) for x in m.split(', ')] for m in re.findall(r'new Quaternion\(([^)]*)\)',s)]); v=np.array([[float(x.rstrip('f')) for x in m.split(', ')] for m in re.findall(r'new Vector3\(([^)]*)\)',s)])
    gun,fq,fp=v[1],q[1:16],v[2:17]; gr=q[0]; H=Hand(name); z=np.load(name+'_fit.npz'); G=H.pose(z['x']); D=json.load(open('hand_%s.json'%name))['Left']; B=json.load(open('body_%s.json'%name,encoding='utf-8')); bn=B['boneNames']
    J=np.array(D['joints']).reshape(-1,3); M={bn.index('LeftHand'):np.eye(4)}
    for j in range(15):
        n=H.bn[j+1]; b=B['Left']['bones'][n]; rest=np.eye(4); rest[:3,:3]=R.from_quat(b[3:]).as_matrix(); rest[:3,3]=J[j]; cur=np.eye(4); cur[:3,:3]=R.from_quat(fq[j]).as_matrix(); cur[:3,3]=fp[j]; M[bn.index(n)]=cur@np.linalg.inv(rest); e=abs(M[bn.index(n)]-G[j+1]).max()
        if e>.003: print(name,n,'다름',e)
    V=np.c_[np.array(D['v']).reshape(-1,3)+np.array(D['dv']).reshape(-1,3),np.ones(len(D['v'])//3)]; bi=np.array(D['bi']).reshape(-1,4); bw=np.array(D['bw']).reshape(-1,4); p=np.zeros((len(V),3))
    for k in range(4):
        A=np.array([M.get(i,np.eye(4)) for i in bi[:,k]]); p+=bw[:,k:k+1]*np.einsum('ijk,ik->ij',A,V)[:,:3]
    pg=(p-gun)@R.from_quat(gr).as_matrix(); o=np.loadtxt([l[2:] for l in open(name+'_fit.obj') if l.startswith('v ')][:len(H.v)]); o[:,0]*=-1
    fi=np.array(D['f']).reshape(-1,3); from grip import obj; obj(sys.argv[1]+'/ver_'+name+'.obj',pg,fi); lf=[(l.split()) for l in open(name+'_fit.obj') if l.startswith('v ')][:len(H.v)]; print(name,'엄지 끝',pg[np.isin(np.array(bi[:,0]),[bn.index('LeftHandThumb3')])].mean(0).round(4), o[H.w.argmax(1)==15].mean(0).round(4))
