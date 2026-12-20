# 왼손 텍스처 손질: ① 손 UV 조각 안에서 색이 튀는 점(장갑의 흰 줄, 맨손에 묻은 옷 색)을 성한 색으로 메우고 ② 맨손에는 손톱 · 마디 주름 · 붉은 기를 그린다
# python -X utf8 handpaint.py  (프로젝트 폴더에서. hand_uv_*.json은 메뉴 Guard Pistol Assets가, hand_*.json은 final.py가 만든다). 손대기 전 텍스처를 hand_tex_*.png로 두고 늘 거기서 시작한다
import numpy as np,sys,os,subprocess,io,json
from PIL import Image
from scipy.ndimage import gaussian_filter,binary_dilation,distance_transform_edt
sys.path.insert(0,'Tools/PistolGrip'); from grip import Hand,FN,ss
T='Assets/ShadowProtocol/Models/CharactersFinal/Textures/'
for n,dump in (('heavyguard_v2','handdump_1.txt'),('supervisor_v2','handdump_2.txt')):
    f=T+n+'_BaseColor.png'; b='Tools/PistolGrip/hand_tex_%s.png'%n
    if not os.path.exists(b): open(b,'wb').write(subprocess.check_output(['git','lfs','smudge'],input=subprocess.check_output(['git','show','HEAD:'+f])))
    im=Image.open(b); A=np.array(im).astype(float); H,W=A.shape[:2]
    R=np.loadtxt('Tools/PistolGrip/hand_uv_%s.json'%n); vi=R[:,0].astype(int).reshape(-1,3); uv=R[:,1:].reshape(-1,3,2)*[W,H]; uv[...,1]=H-uv[...,1]
    J=json.load(open('Tools/PistolGrip/hand_%s.json'%n)); V=np.array(J['v']).reshape(-1,3)
    M=np.zeros((H,W),bool); Q=np.zeros((H,W,3))
    for t,k in zip(uv,vi):
        x0,y0=np.floor(t.min(0)-1).astype(int).clip(0); x1,y1=np.ceil(t.max(0)+1).astype(int); x1=min(x1,W); y1=min(y1,H); a,bb,c=t; d=(bb[0]-a[0])*(c[1]-a[1])-(bb[1]-a[1])*(c[0]-a[0])
        if abs(d)<1e-9 or x1<=x0 or y1<=y0: continue
        X,Y=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5); u=((X-a[0])*(c[1]-a[1])-(Y-a[1])*(c[0]-a[0]))/d; v=((bb[0]-a[0])*(Y-a[1])-(bb[1]-a[1])*(X-a[0]))/d
        i=(u>=-.02)&(v>=-.02)&(u+v<=1.02); p=V[k[0]]+u[...,None]*(V[k[1]]-V[k[0]])+v[...,None]*(V[k[2]]-V[k[0]]); M[y0:y1,x0:x1]|=i; Q[y0:y1,x0:x1][i]=p[i]
    M0=M; M=binary_dilation(M,iterations=2); ix=distance_transform_edt(~M0,return_distances=False,return_indices=True); Q=Q[ix[0],ix[1]]
    C=A[...,:3]; med=np.median(C[M0],axis=0)
    bad=M&((C.mean(-1)>58) if n[0]=='h' else ((C[...,0]-C[...,2]<84)|(C[...,0]<185)))
    bad=binary_dilation(bad,iterations=2)&M; good=(M&~bad).astype(float)
    num=np.stack([gaussian_filter(C[...,k]*good,9) for k in range(3)],-1)+med*1e-3; den=gaussian_filter(good,9)[...,None]+1e-3
    A[bad,:3]=(num/den)[bad]; print(n,'손 점',M0.sum(),'고친 점',bad.sum())
    if n[0]!='h':
        h=Hand(n,dump); p=Q[M]; mul=np.ones((len(p),3)); fw=np.array(J['w']).reshape(-1,16); from scipy.spatial import cKDTree; own=fw[cKDTree(V).query(p)[1]]; g=lambda x,s:np.exp(-(x/s)**2)
        for j,fn in enumerate(FN+['Thumb']):
            P=[h.P[f'LeftHand{fn}{k}'] for k in (1,2,3)]; w=ss(own[:,1+3*j:4+3*j].sum(1)*2)
            ax=h.dirs[fn][0]; back=-h.Z if fn!='Thumb' else -(h.X*.5+h.Z*.5); 
            if fn=='Thumb': back=np.cross(h.dirs[fn][1],ax); back=-back if back@(h.Z+h.X)>0 else back
            back=back-ax*(back@ax); back/=np.linalg.norm(back); sd=np.cross(ax,back); tv=V[(fw[:,1+3*j+2]>.6)]; tip=((tv-P[2])@ax).max(); c=P[2]; rr=np.percentile(np.abs((tv-tv.mean(0))@sd),90); mc=(tv-c).mean(0)@sd
            t=(p-c)@ax; s=(p-c)@sd-mc; up=(p-c)@back; ub=((tv-c)@back); dor=ss((up-np.median(ub))/.004+.5)
            for q,o,dk in ((P[1],(-.0026,0,.0026),.20),(P[2],(-.0012,.0012),.15)):   # 마디 주름(등 쪽), 안쪽 접히는 금
                tq=(p-q)@ax
                for k in o: mul-=(w*dor*dk*g(tq-k-.0006*np.cos(s/rr*2),.0007)*g(s,rr*.8))[:,None]*[.75,1,1.05]
                mul-=(w*(1-dor)*.16*g(tq,.0008))[:,None]*[.7,1,1]
                mul-=(w*dor*.10*g(tq,.006))[:,None]*[.15,1,.9]
            mul-=(w*.10*ss((t-tip+.016)/.012))[:,None]*[.1,1,.8]   # 손끝 붉은 기
            e=((t-(tip-.0075))/.0062); q=(np.abs(s)/(rr*.72))**3.2+np.abs(e)**3.2; nail=w*dor*ss((1.12-q)/.35); rim=w*dor*g(q-1.15,.45)*(up>np.median(ub))
            mul-=rim[:,None]*.20*np.array([.7,1,1]); mul+=nail[:,None]*(np.array([1.05,1.03,1.22])-1); mul+=(nail*ss((e-.62)/.15))[:,None]*[.02,.14,.34]
            print('  ',fn,'끝 %.1fmm 반폭 %.1fmm'%(tip*1000,rr*1000),'손톱 점',int((nail>.5).sum()))
        rng=np.random.default_rng(1); ns=gaussian_filter(rng.normal(size=(H,W)),1.2)*3+gaussian_filter(rng.normal(size=(H,W)),9)*14; mul*=1+(ns[M]*.018)[:,None]*[.5,1,1]
        A[M,:3]*=mul
    Image.fromarray(A.clip(0,255).round().astype('uint8'),im.mode).save(f)
