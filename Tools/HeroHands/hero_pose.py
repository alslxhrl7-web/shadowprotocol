# 주인공 손가락 자세(해부학 각도) 미리 보기: 게임의 HeroHandRig와 같은 식으로 손 메시를 굽혀 OBJ로 낸다
# python -X utf8 hero_pose.py <자세 이름> [Left|Right]  → work/pose_<자세>_<손>.obj
# 각(도): 네 손가락 = MCP 굽힘 · PIP · DIP · 벌림(+ = 새끼 쪽으로... 가운데 기준 부채 위에 더하는 값), 엄지 = CMC 손바닥쪽 벌림 · CMC 모음(손바닥 면 안, + = 검지 쪽) · CMC 비틂(맞섬) · MCP 굽힘 · IP 굽힘
import sys,os,json,numpy as np
from scipy.spatial.transform import Rotation as Rn
D=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'
FN=['Index','Middle','Ring','Pinky','Thumb']
def nz(a): return a/max(np.linalg.norm(a),1e-12)
def R(axis,deg): return Rn.from_rotvec(nz(axis)*np.radians(deg)).as_matrix()
def sang(a,b,ax): return np.degrees(np.arctan2(np.cross(a,b)@ax,a@b))
POSES=json.load(open(D+'hero_poses.json',encoding='utf-8'))
FAN=4.0   # 이웃 손가락 사이 부채 각(도): 편 손가락은 거의 나란히
def frame(J):
    x=J[3,0]-J[0,0]; y=nz(J[1,0]); x=nz(x-y*(x@y)); t=J[4,3]; N=nz(t-x*(t@x)-y*(t@y)); x=nz(np.cross(y,N))*np.sign(np.cross(y,N)@x)   # x: 검지→새끼, y: 손가락 쪽, N: 손바닥 쪽
    return x,y,N
def rig(J):
    """자세 0(모든 각 0 = 곧게 편 손가락)에서의 방향 · 축과, 쉬는(바인드) 모양의 각"""
    x,y,N=frame(J); out=[]
    for f in range(4):
        c=R(N,0)@y; s=np.sign(np.cross(y,x)@N)   # N을 축으로 +회전하면 y가 x(새끼) 쪽으로 가는지
        c=R(N,s*FAN*(f-1))@y; a=nz(np.cross(c,N)); d=[nz(J[f,k+1]-J[f,k]) for k in range(3)]
        r1=np.degrees(np.arcsin(np.clip(d[0]@N,-1,1))); p=nz(d[0]-N*(d[0]@N)); al=sang(c,p,N); ar=R(N,al)@a
        r2=sang(d[0],d[1],ar); out.append(dict(c=c,a=a,N=N,r=[r1,r2,.6*r2],al=al,ar=ar,s=s))   # 끝 마디의 쉬는 굽힘은 둘째 마디의 0.6배로 본다: 손끝 점은 손톱 쪽으로 치우쳐 있어 그대로 재면 −14°(젖혀짐)로 잘못 나온다
    d=[nz(J[4,k+1]-J[4,k]) for k in range(3)]; v=0.85*x+0.45*N-0.2*y; v=nz(v-d[1]*(v@d[1])); h=nz(np.cross(d[1],v))
    out.append(dict(d=d,v=v,h=h,N=N,pal=nz(np.cross(d[0],N)),r=[sang(d[0],d[1],h),.3*sang(d[0],d[1],h)]))
    return out
def deltas(J,P):
    """마디마다 바인드 기준 회전(손 뼈 좌표, 부모가 이미 돈 뒤에 곱하는 순서) 5×3"""
    g=rig(J); Dm=[]
    for f in range(4):
        q=g[f]; t1,t2,t3,sp=P[FN[f]]; rest=R(q['N'],q['al'])@R(q['a'],q['r'][0]); tgt=R(q['N'],q['s']*sp)@R(q['a'],t1)
        Dm.append([tgt@rest.T,R(q['ar'],t2-q['r'][1]),R(q['ar'],t3-q['r'][2])])
    q=g[4]; pal,add,tw,m,ip=P['Thumb']; x,y,N=frame(J); s=np.sign(np.cross(q['d'][0],-x)@N)
    Dm.append([R(N,-s*add)@R(q['pal'],pal)@R(q['d'][0],tw*s),R(q['h'],m-q['r'][0]),R(q['h'],ip-q['r'][1])])
    return Dm
def skin(z,P):
    J=z['joints']; Dm=deltas(J,P); G=np.tile(np.eye(4),(16,1,1))
    for f in range(5):
        A=np.eye(4)
        for k in range(3):
            T=np.eye(4); T[:3,:3]=Dm[f][k]; T[:3,3]=J[f,k]-Dm[f][k]@J[f,k]; A=A@T; G[1+3*f+k]=A
    V=np.einsum('ij,jkl,il->ik',z['w16'],G,np.c_[z['v'],np.ones(len(z['v']))])[:,:3]
    tips=[(G[3+3*f]@np.r_[J[f,3],1])[:3] for f in range(5)]; return V,G,tips
def measure(z,P):
    """굽힌 뒤 마디 자리로 다시 잰 각(검산)"""
    J=z['joints']; _,G,_=skin(z,P); out={}
    for f in range(4):
        p=[J[f,0]]+[(G[1+3*f+k-1]@np.r_[J[f,k],1])[:3] for k in (1,2,3)]; d=[nz(p[k+1]-p[k]) for k in range(3)]
        out[FN[f]]=[round(float(np.degrees(np.arccos(np.clip(d[0]@d[1],-1,1)))),1)]
    return out
if __name__=='__main__':
    name=sys.argv[1]; side=sys.argv[2] if len(sys.argv)>2 else 'Right'; z=np.load(D+f'work/ghost7_{side}.npz'); P=POSES[name]; V,G,tips=skin(z,P); F=z['f']
    flip=side=='Right'   # 유니티 좌표(왼손 좌표계)라 x를 뒤집어 본다
    with open(D+f'work/pose_{name}_{side}.obj','w') as o:
        [o.write('v %f %f %f\n'%((-p[0],p[1],p[2]))) for p in V]; [o.write('f %d %d %d\n'%((t[0]+1,t[2]+1,t[1]+1))) for t in F]
    print(name,side,'PIP·DIP 실측',measure(z,P),'엄지 끝↔검지 둘째 마디 cm %.1f'%(np.linalg.norm(tips[4]-(G[1]@np.r_[z['joints'][0,1],1])[:3])*100))
