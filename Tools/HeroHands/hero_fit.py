# 주인공(ghost7) 양손을 사람 손(장갑) 모델로: 경비 손 맞추기(Tools/PistolGrip/human_fit.py)를 그대로 쓴다
# python -X utf8 hero_fit.py  →  work/ghost7_<Left|Right>.npz, work/*.obj(확인용), hand_ghost7.json(Unity 메뉴 Hero Hand Build가 읽음)
import sys,os,json,numpy as np
D=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'; PG=D+'../PistolGrip/'; sys.path.insert(0,PG)
import human_fit as hf
S=float(os.environ.get('HERO_S','.242'))
# 주인공의 옛 손가락 뼈 방향은 엉터리(마디가 몰려 있음)라 따라가지 않는다: 사람 손의 쉬는 모양 그대로 두어 두 손이 거울처럼 같게 한다
_R=hf.Rn
class _NoAlign:
    from_rotvec=staticmethod(_R.from_rotvec)
    @staticmethod
    def align_vectors(b,a): return _R.identity(),0.
hf.Rn=_NoAlign
hf.CFG['ghost7']=dict(s=S,glove=.0026,t1=float(os.environ.get('HERO_T1','.012')),t0=float(os.environ.get('HERO_T0','-.030')))
def part(z):   # UV가 갈라지는 곳은 정점을 나눈다(final.py와 같음)
    f=z['f']; uv=z['uv'].reshape(-1,2); vi=f.ravel(); key=np.c_[vi,np.round(uv*8192)].astype(np.int64); _,first,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); inv=inv.ravel(); o=vi[first]
    fl=lambda a:np.round(np.asarray(a,float).ravel(),6).tolist()
    return dict(v=fl(z['v'][o]),n=fl(z['n'][o]),uv=fl(uv[first]),f=inv.tolist(),bi=z['bi'][o].ravel().tolist(),bw=fl(z['bw'][o]),joints=fl(z['joints']),ax=fl(z['ax']),t0=float(z['t0']),cut=z['cut'].ravel().tolist(),mid1=fl(z['mid1']))
if __name__=='__main__':
    src=hf.source(); hf.D=D; hf.H=D+'work/'; out={}
    B=json.load(open(D+'body_ghost7.json',encoding='utf-8')); out['srcVerts']=B['verts']
    for side in ('Left','Right'):
        bv,tri,tb,t0,near=hf.build('ghost7',side,src); z=np.load(D+f'work/ghost7_{side}.npz'); out[side]=part(z)
        q=~((tb[tri]>t0+.004)&near[tri]).any(1)
        with open(D+f'work/ghost7_{side}.obj','w') as o:
            n=0
            for nm,V,F in (('hand',z['v'],z['f']),('body',bv,tri[q])):
                o.write('o '+nm+'\n'); [o.write('v %f %f %f\n'%tuple(p)) for p in V]; [o.write('f %d %d %d\n'%tuple(x+1+n)) for x in F]; n+=len(V)
        J=z['joints']; print(side,'손 길이(손목→중지 끝) cm %.1f'%(np.linalg.norm(J[1,3])*100),'손바닥 폭 cm %.1f'%(np.linalg.norm(J[3,0]-J[0,0])*100))
    json.dump(out,open(D+'hand_ghost7.json','w'))
