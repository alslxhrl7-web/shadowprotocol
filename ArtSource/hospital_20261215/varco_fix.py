# gen_varco_tex.py가 읽는 손질 규칙: (바탕색, 거칠기, 금속) → 같은 셋
import numpy as np
def _bench(b, rough, metal):
    return b, np.clip(rough, 0.42, 1.0), np.clip(metal, 0.0, 0.55)       # 틀이 거울처럼 번쩍이지 않게
def _door(b, rough, metal):
    return b, np.clip(rough, 0.35, 1.0), metal
FIX["Bench"] = _bench; FIX["WardDoor"] = _door
def _icu(b, rough, metal):
    return b, np.clip(rough, 0.32, 1.0), np.clip(metal, 0.0, 0.85)
FIX["IcuDoor"] = _icu
