# 부두 배경(안벽·갓돌·계류주·방현재·건너편 안벽·보안등·바깥 땅) 텍스처 배치. 텍스처 생성(파이썬 3.11)과 블렌더 스크립트가 함께 읽는다.
# 트림 시트: 가로 띠, 모든 띠가 가로 ULEN m 마다 되풀이. 띠 하나 = (이름, 높이 px, 세로 실제 길이 m)
ATLAS = 1024
ULEN = 4.0
PAD = 2
TRIM = [
    ("curb", 160, 0.70),         # 갓돌 도장(노랑/검정 빗금, 벗겨져 콘크리트가 드러남)
    ("concrete", 192, 0.75),     # 맨 콘크리트(갓돌 마구리, 안벽 윗면, 받침)
    ("iron", 160, 0.62),         # 검은 도장 주철(계류주 몸통, 모서리 보호 앵글)
    ("iron_yellow", 128, 0.50),  # 노란 도장 주철(계류주 머리)
    ("tread", 96, 0.28),         # 타이어 접지면
    ("sidewall", 96, 0.24),      # 타이어 옆면
    ("chain", 64, 0.25),         # 녹슨 사슬
    ("galv", 96, 0.375),         # 아연 도금 기둥(보안등)
    ("rope", 32, 0.12),          # 계류 밧줄
]
assert sum(s[1] for s in TRIM) == ATLAS


def strips():
    out = {}
    r = 0
    for name, h, vlen in TRIM:
        out[name] = dict(r0=r, r1=r + h, v_hi=1.0 - (r + PAD) / ATLAS, v_lo=1.0 - (r + h - PAD) / ATLAS, ulen=ULEN, vlen=vlen)
        r += h
    return out


# 안벽 면: 가로 8m 되풀이(4m마다 이음, 그 사이 물빼기 구멍), 세로 y = +0.8 ~ -3.2 (물 높이 -1.7에 물때 띠)
WALL_W, WALL_H = 2048, 1024
WALL_ULEN, WALL_Y1, WALL_Y0 = 8.0, 0.8, -3.2
WATER_Y = -1.7
# 바깥 땅: 16m 정사각형 되풀이(8m마다 줄눈)
GROUND_PX, GROUND_M = 2048, 16.0
