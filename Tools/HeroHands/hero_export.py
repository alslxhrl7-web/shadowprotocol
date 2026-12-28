# 게임이 읽는 손가락 자료: Assets/ShadowProtocol/Resources/HeroHands/hero_hands.json (손끝 자리 + 자세 값). python -X utf8 hero_export.py
import json,os,numpy as np
D=os.path.dirname(os.path.abspath(__file__)).replace('\\','/')+'/'; O=D+'../../Assets/ShadowProtocol/Resources/HeroHands/'; os.makedirs(O,exist_ok=True)
P=json.load(open(D+'hero_poses.json',encoding='utf-8')); FN=['Index','Middle','Ring','Pinky','Thumb']
tips=lambda s:[round(float(x),6) for x in np.load(D+f'work/ghost7_{s}.npz')['joints'][:,3].ravel()]
out=dict(tipsL=tips('Left'),tipsR=tips('Right'),poses=[dict(name=k,a=[float(x) for n in FN for x in v[n]]) for k,v in P.items()])
json.dump(out,open(O+'hero_hands.json','w',encoding='utf-8')); print('자세',list(P),'→',O+'hero_hands.json')
