# 경비가 권총 쥔 자세 맞추기. 총 모양(pistol_build.py)을 바꾸면 다시 돌린다(약 5분).
# Unity에서는 메뉴 ShadowProtocol/Guard Pistol Assets로 재질 · 프리팹을 만든다.
# 결과 grips.txt를 GuardPistol.cs의 Grips 배열에 붙여 넣는다. handdump_*.txt = Unity 손 뼈 바인드 자세(왼손 뼈 기준, m)
cd "$(dirname "$0")"; PY=${PY:-python}
B=$(ls -d "/c/Program Files/Blender Foundation/"*/blender.exe | tail -1)
"$B" -b -P pistol_build.py -- ../../Assets/ShadowProtocol/Models/Weapons/GuardPistol/SP_GuardPistol.fbx $(pwd -W)/gun_sdf.npz $(pwd -W)/gun | grep -a 'GUN\|격자\|Error'
for n in heavyguard_v2 supervisor_v2; do "$B" -b -P dump.py -- ../../Assets/ShadowProtocol/Models/CharactersFinal/${n}_final.fbx $n.json | grep -a MESH; done
"$B" -b -P holster.py -- $(cd ../../Assets/ShadowProtocol/Models/Weapons/GuardPistol; pwd -W)/SP_PistolHolster.fbx $(cd ../../Assets/ShadowProtocol/Models/Weapons/GuardPistol; pwd -W)/SP_GuardPistol.fbx $(pwd -W)/holster | grep -a "HOL\|Error"
$PY textures.py ../../Assets/ShadowProtocol/Models/Weapons/GuardPistol/
$PY grip.py && $PY export.py && $PY final.py   # final.py = 손 메시 자료(hand_*.json), Unity 메뉴가 SP_Hand_*.asset으로 굽는다
for n in heavyguard_v2 supervisor_v2; do "$B" -b -P rend.py -- $(pwd -W)/${n}_fit.obj $(pwd -W)/r_$n > /dev/null 2>&1; done
