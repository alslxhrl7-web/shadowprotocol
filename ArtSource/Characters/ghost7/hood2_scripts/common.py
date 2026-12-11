# 머리·후드 재제작 공통 정의(Blender·numpy 양쪽에서 씀)
import math
X0, AXY = 0.004, 0.02              # 몸 중심선 x, 목 축 y
def zneck(th):                      # 목선 높이(θ=0 앞, 왼쪽(+x)으로 증가)
    c = max(0.0, math.cos(th)); return 1.5265 - 0.0215 * c * c
def theta(x, y): return math.atan2(x - X0, -(y - AXY))
def in_old_head(p):                 # 지울 기존 면(목선 위, 팔 제외)
    x, y, z = p
    if abs(x - X0) > 0.20: return False
    rho = math.hypot(x - X0, y - AXY)
    return z > zneck(theta(x, y)) and rho < 0.21
