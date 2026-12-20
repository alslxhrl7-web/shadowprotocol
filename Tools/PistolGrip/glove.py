# 전술 장갑 모양: 사람 손 표면(원본 좌표)에서 바깥으로 얼마나 나오는지(m)와 재질 구역을 낸다. human_fit.py(게임 메시)와 glove_bake.py(굽기용 촘촘한 메시)가 같이 쓴다
import numpy as np
FN=['Index','Middle','Ring','Pinky','Thumb']
def ss(x): x=np.clip(x,0,1); return x*x*(3-2*x)
def nz(a): return a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-12)
def box(x,y,hx,hy,r): qx=abs(x)-hx+r; qy=abs(y)-hy+r; return np.hypot(np.maximum(qx,0),np.maximum(qy,0))+np.minimum(np.maximum(qx,qy),0)-r
def field(v,n,J,s,fine=True):
    """v 원본 좌표, n 바깥 노멀 → 나오는 길이(m), 구역 가중치(천, 가죽, 보호판, 띠)"""
    p=v*s; J={k:q*s for k,q in J.items()}; N=len(p); d=np.full(N,.0026); lea=np.zeros(N); pla=np.zeros(N); strap=np.zeros(N); gr=np.zeros(N); st=np.zeros(N)
    D=[];TT=[];SW=[];DR=[]
    for nme in FN:
        P=[J[nme,k] for k in range(4)]; best=np.full(N,9.); t=np.zeros(N); L=0; sw=np.zeros(N); dr=np.zeros(N); up=np.array([-.85,-.45,.2]) if nme=='Thumb' else np.array([0,-1.,0])
        for k in range(3):
            a,b=P[k],P[k+1]; l=np.linalg.norm(b-a); g=(b-a)/l; u=(p-a)@g; uc=np.clip(u,-.02 if k==0 else 0,l+(.02 if k==2 else 0)); q=p-a-uc[:,None]*g; r=np.linalg.norm(q,axis=1); i=r<best; e=nz(up-g*(up@g)); f=np.cross(g,e); best[i]=r[i]; t[i]=(L+uc)[i]; sw[i]=(q@f)[i]; dr[i]=(q@e)[i]/np.maximum(r[i],1e-6); L+=l
        D.append(best);TT.append(t);SW.append(sw);DR.append(dr)
    D=np.array(D); own=D.argmin(0)
    def seam(x,w=.0006): return np.exp(-(x/w)**2)
    def stitch(x,y,off=.0014): return np.exp(-((abs(x)-off)/.00028)**2)*ss((np.cos(y*2*np.pi/.0026)+.25)/.6)
    for j,nme in enumerate(FN):
        P=[J[nme,k] for k in range(4)]; l=[np.linalg.norm(P[k+1]-P[k]) for k in range(3)]; c=np.cumsum(l); t,w,dr=TT[j],SW[j],DR[j]; on=(own==j); rad=.0115 if nme!='Pinky' else .0095
        beg=.020 if nme!='Thumb' else c[0]*.45
        # 마디 보호대(손등 쪽): 첫 · 둘째 마디, 관절에서 끊긴다
        segs=[(beg,c[0]-.0055),(c[0]+.0055,c[1]-.004)] if nme!='Thumb' else [(beg+.006,c[0]-.005),(c[0]+.005,c[1]-.005)]
        for a,b in segs:
            if b-a<.006: continue
            q=box(w,t-(a+b)/2,rad*.66,(b-a)/2,.003); m=ss(.5-q/.0011)*on*ss((dr-.15)/.2); d+=m*.0015; lea+=m; gr+=seam(q-.0012,.0005)*on*ss((dr-.1)/.2)*.5
        # 손가락 옆 솔기
        x=dr*np.minimum(D[j],.014); m=on*ss((t-(.016 if nme!='Thumb' else c[0]*.6))/.006)*ss((c[2]-.004-t)/.004); gr+=seam(x)*m*.9; 
        if fine: st+=stitch(x,t)*m
        # 손끝 덧댐
        m=on*ss((t-(c[1]+.004))/.0012); lea+=m*.9; d+=m*.0006; gr+=seam(t-c[1]-.0034)*on*.8
        # 안쪽 굽힘 주름
        if fine or 1:
            for q in (c[0],c[1]):
                for o in (-.0035,0,.0035): gr+=on*seam(t-q-o,.0009)*ss((-dr-.1)/.4)*.55
                for o in (-.0022,.0022): gr+=on*seam(t-q-o,.0008)*ss((dr-.2)/.4)*.45
    back=ss((-n[:,1]-.15)/.35); palm=ss((n[:,1]-.1)/.35)
    # 손등 관절 보호판: 네 손가락 뿌리를 잇는 선을 따라
    K=np.array([J[f,0] for f in FN[:4]]); x=p[:,0]; zc=np.interp(x,K[:,0],K[:,2]); xm=(K[0,0]+K[3,0])/2; hw=(K[3,0]-K[0,0])/2+.0095
    q=box(x-xm,(p[:,2]-zc-.001)*.95,hw,.0125,.007); m=ss(.5-q/.0016)*back; hump=sum(np.exp(-((x-k[0])/.0065)**2-((p[:,2]-k[2])/.010)**2) for k in K)
    d+=m*(.0024+.0016*np.minimum(hump,1)); pla=np.maximum(pla,m); lea*=1-m; gr*=1-m; st*=1-m; gr+=seam(q-.0014,.0007)*back
    gr+=m*sum(seam(x-(K[k,0]+K[k+1,0])/2,.0009) for k in range(3))*.8
    # 손등 덧판(손목 쪽)
    cx,cz=J['Middle',0][0]+.004,J['Middle',0][2]-.042; q=box((x-cx)-(p[:,2]-cz)*-.05,p[:,2]-cz,.023-(cz-p[:,2])*.10,.019,.006); m=ss(.5-q/.0014)*back; d+=m*.0010; lea=np.maximum(lea,m); gr+=seam(q+.0030,.0005)*back*.8
    if fine: st+=stitch(q+.0030,x+p[:,2],.0012)*back
    # 손바닥 가죽과 엄지 두덩 덧댐
    hand=ss((p[:,2]-.058)/.004)
    q=box(x-xm*.9,p[:,2]-(J['Middle',0][2]-.030),.040,.036,.014); m=ss(.5-q/.0016)*palm*(own!=4); lea=np.maximum(lea,m); d+=m*.0005; gr+=seam(q)*palm*.9*(own!=4)
    if fine: st+=stitch(q,x*1.3+p[:,2]*1.3)*palm*(own!=4)
    r=np.hypot((x-(J['Thumb',0][0]*.45+J['Thumb',1][0]*.55)-.010)/.022,(p[:,2]-(J['Thumb',0][2]*.5+J['Thumb',1][2]*.5)+.004)/.026); m=ss((1-r)*9+.5)*palm; lea=np.maximum(lea,m); d+=m*.0008; gr+=seam((r-1)*.024)*palm*.9
    # 손목 조임 띠와 손목 끝 테두리
    z=p[:,2]; zb=.185*s-.002; m=ss(.5-(abs(z-zb)-.0095)/.0014); d+=m*.0016; strap=np.maximum(strap,m); lea*=1-m; pla*=1-m; gr*=1-m; st*=1-m
    tab=ss(.5-box(x-.004,z-zb,.020,.0085,.003)/.0012)*back; d+=tab*.0012; gr+=seam(box(x-.004,z-zb,.020,.0085,.003)-.001,.0005)*back; gr+=m*(1-tab)*seam(abs(z-zb)-.0075,.0004)*.6
    d-=np.minimum(gr,1.2)*.00075; d+=np.minimum(st,1)*.00022
    return d,dict(leather=np.clip(lea,0,1),plate=np.clip(pla,0,1),strap=np.clip(strap,0,1),seam=np.clip(gr,0,1),stitch=np.clip(st,0,1))
def shape(v,f,J,s):
    c=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]]); n=np.zeros_like(v)
    for k in range(3): np.add.at(n,f[:,k],c)
    n=nz(n); n*=np.sign(np.sum(n*(v-v.mean(0)))); d,_=field(v,n,J,s,False); return v+n*(d/s)[:,None]
