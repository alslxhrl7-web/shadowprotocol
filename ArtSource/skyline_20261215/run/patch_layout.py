p = r'C:/Users/나민재/Documents/user/ShadowProtocol/Assets/ShadowProtocol/Scripts/Editor/ShadowProtocolBgSkyline.cs'
s = open(p, encoding='utf-8').read()
anchor = '            // 서쪽 건너편 공업지대(땅 높이 0.66)\n'
add = '''            // 뒤쪽 층(250~300m): 도시가 끝없이 이어져 보이게. 같은 종류는 방향을 달리 돌린다
            ("SK_Officetel", 30f, 0f, 262f, 10f), ("SK_MidOffice", -50f, 0f, 255f, 170f), ("SK_AptSlabB", 150f, 0f, 232f, 205f),
            ("SK_SteppedOffice", -100f, 0f, 258f, 150f), ("SK_Hotel", 62f, 0f, 282f, 0f),
            ("SK_AptSlab", 240f, 0f, 20f, -90f), ("SK_Officetel", 228f, 0f, 150f, -120f), ("SK_MidOffice", 228f, 0f, -140f, -70f),
            ("SK_Officetel", 140f, 0f, -215f, -30f), ("SK_AptSlab", -10f, 0f, -262f, 0f), ("SK_GlassTower", -150f, 0f, -245f, 20f),
            // 가운데 거리(120~140m) 저층 가게·모텔 줄
            ("SK_OldShops", 120f, 0f, 40f, -90f), ("SK_Motel", 118f, 0f, 62f, -95f),
'''
if 'SK_Officetel", 30f' not in s:
    assert anchor in s
    s = s.replace(anchor, add + anchor, 1)
    open(p, 'w', encoding='utf-8').write(s)
print('patched')
