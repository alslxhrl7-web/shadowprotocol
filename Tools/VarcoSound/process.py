# -*- coding: utf-8 -*-
"""VARCO Sound 원본을 게임용으로 다듬는다(2026-12-11, 2차 2026-12-19: 크기는 귀에 들리는 크기(소리 난 구간 RMS)로 맞추고, 총소리는 한 발만 남긴다).

쓰는 법:  python process.py <원본 폴더> <게임 폴더(Resources/GameAudio)> <듣기 폴더>
원본 폴더:  <원본 폴더>/<게임 파일 이름>/1.wav 2.wav 3.wav (음악은 1.mp3 2.mp3). 게임 폴더의 옛 wav · ogg · mp3는 지우고 새로 쓴다
하는 일:
  loop   끝을 앞머리와 겹쳐(같은 세기 교차) 이음매 없이 반복되게. 후보 중 소리 크기가 가장 고른 것을 고른다.
  alarm  울림 주기를 찾아 주기의 정수배 길이로 자른다.
  shot   소리가 시작되는 곳부터 잦아드는 곳까지만 남긴다(앞뒤 무음 제거). 후보를 변형(_0 _1 _2)으로 모두 넣는다.
  steps  한 파일에 여러 번 난 소리를 낱개로 잘라 변형으로 넣는다.
  music  앞뒤를 부드럽게 줄이고 크기를 맞춘다.
사람 귀로 고른 것이 아니라 파형 수치로 고른 것이다. 듣기 페이지에 후보를 모두 실어 두니 바꿀 것은 report.json 의 pick 을 보고 고친다.
"""
import io, json, os, sys
import numpy as np
import soundfile as sf

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from manifest import SFX, MUSIC  # noqa: E402

SR = 48000


def load(path, mono=True):
    x, sr = sf.read(path, dtype="float64", always_2d=True)
    if sr != SR:
        n = int(round(len(x) * SR / sr))
        t = np.linspace(0, len(x) - 1, n)
        x = np.stack([np.interp(t, np.arange(len(x)), x[:, c]) for c in range(x.shape[1])], axis=1)
    if mono:
        x = x.mean(axis=1)
    return x


def env_db(x, win=0.01):
    n = max(1, int(SR * win))
    k = len(x) // n
    if k == 0:
        return np.array([-120.0])
    r = np.sqrt((x[: k * n].reshape(k, n) ** 2).mean(axis=1) + 1e-12)
    return 20 * np.log10(r + 1e-9)


def events(x, win=0.01, on_db=-32.0, off_db=-46.0, gap=0.18, min_len=0.04):
    """소리가 난 구간들을 (시작, 끝, 가장 큰 값) 목록으로. 문턱은 그 파일의 가장 큰 값 기준."""
    e = env_db(x, win)
    pk = e.max()
    n = int(SR * win)
    act = e > pk + off_db
    segs, i = [], 0
    while i < len(e):
        if e[i] > pk + on_db:
            a = i
            while a > 0 and act[a - 1]:
                a -= 1
            b, quiet = i, 0
            while b < len(e) - 1:
                b += 1
                quiet = 0 if act[b] else quiet + 1
                if quiet * win >= gap:
                    b -= quiet
                    break
            if (b - a + 1) * win >= min_len:
                segs.append((max(0, a * n - int(0.004 * SR)), min(len(x), (b + 1) * n), float(e[a : b + 1].max())))
            i = b + 1 + int(gap / win)
        else:
            i += 1
    return segs


def fade(x, fin=0.004, fout=0.04):
    x = x.copy()
    a, b = min(len(x) // 2, int(SR * fin)), min(len(x) // 2, int(SR * fout))
    if a > 0:
        x[:a] *= np.linspace(0, 1, a)
    if b > 0:
        x[-b:] *= np.linspace(1, 0, b) ** 2
    return x


def norm_peak(x, peak=0.89):
    m = np.abs(x).max()
    return x * (peak / m) if m > 1e-6 else x


def norm_rms(x, db=-20.0, max_peak=0.9):
    r = np.sqrt((x ** 2).mean() + 1e-12)
    y = x * (10 ** (db / 20) / r)
    m = np.abs(y).max()
    return y * (max_peak / m) if m > max_peak else y


LOUD = {  # 짧은 소리의 목표 크기(소리 난 구간 RMS, dB). 없으면 -20
    "pistol_shot": -13, "hit_impact": -16, "guard_alert": -16, "body_fall": -18, "block_clang": -18, "bottle_break": -18, "breaker_off": -18, "sting_fail": -19,
    "step_boot_concrete": -22, "step_asphalt": -22, "step_metal_grate": -21, "blade_swing": -22, "roll_cloth": -22, "paper_take": -25, "pickup": -24, "throw_whoosh": -24,
    "keypad_press": -24, "radio_click": -24, "ui_confirm": -23, "ui_select": -26, "shell_drop": -24, "pistol_draw": -22, "gate_creak": -24, "crane_creak": -23, "ship_horn_far": -21,
    "achievement": -22, "checkpoint": -22, "data_secured": -21, "sting_win": -20, "ghost_vision": -22}


# 신호음은 늘 같은 소리여야 알아듣는다 → 후보 하나만 쓴다(번호는 파형 수치로 고름: 바로 시작하고, 뒤에서 다시 커지지 않는 것)
PICK = {"ui_confirm": 1, "ui_select": 2, "keypad_ok": 1, "keypad_error": 2, "checkpoint": 2, "achievement": 1, "data_secured": 1, "sting_win": 1, "sting_fail": 2,
        "guard_suspicious": 1, "guard_alert": 2, "ghost_vision": 2, "breaker_off": 1, "vault_door": 2, "bike_leave": 3, "whistle": 3}
MIN_LEN = {"takedown": 0.3, "blade_swing": 0.2, "hit_impact": 0.25, "block_clang": 0.25, "vault_land": 0.4, "pistol_draw": 0.2, "keypad_press": 0.1, "throw_whoosh": 0.18}


def cut_sub(x):
    """힘이 거의 다 150Hz 아래면 작은 스피커에서 안 들린다 → 저음을 덜어 윗소리가 드러나게 한다."""
    from scipy.signal import butter, sosfilt
    s = np.abs(np.fft.rfft(x)) ** 2
    f = np.fft.rfftfreq(len(x), 1 / SR)
    return sosfilt(butter(1, 160, "high", fs=SR, output="sos"), x) if s[f < 150].sum() > 0.75 * s.sum() else x


def norm_loud(x, name, peak=0.89):
    """소리 난 구간의 크기를 맞추고, 튀는 정점은 부드럽게 눌러 깨지지 않게 한다."""
    x = cut_sub(x)
    e = env_db(x, 0.03)
    e = e[e > e.max() - 20]
    now = 10 * np.log10(np.mean(10 ** (e / 10)) + 1e-12)
    y = x * 10 ** ((LOUD.get(name, -20) - now) / 20)
    k = peak * 0.7
    m = np.abs(y) > k
    y[m] = np.sign(y[m]) * (k + (peak - k) * np.tanh((np.abs(y[m]) - k) / (peak - k)))
    return y


def make_loop(x, max_len):
    x = x[int(0.12 * SR) : len(x) - int(0.12 * SR)]  # 생성기가 붙인 앞뒤 줄임 제거
    if len(x) > max_len * SR:
        x = x[: int(max_len * SR)]
    cf = int(min(1.0 * SR, len(x) * 0.18))
    t = np.linspace(0, np.pi / 2, cf)
    body = x[cf:].copy()
    body[-cf:] = body[-cf:] * np.cos(t) + x[:cf] * np.sin(t)  # 끝이 앞머리로 이어진다
    return body


def steadiness(x):
    e = env_db(x[int(0.12 * SR) : len(x) - int(0.12 * SR)], 0.05)
    return float(np.std(e))  # 작을수록 크기가 고르다


def make_alarm(x, max_len):
    e = env_db(x, 0.01)
    e = e - e.mean()
    ac = np.correlate(e, e, "full")[len(e) - 1 :]
    lo, hi = 1, min(len(ac) - 1, int(3.5 / 0.01))
    while lo < hi and ac[lo + 1] < ac[lo]:  # 0에서 내려가는 구간은 주기가 아니다
        lo += 1
    lo = max(lo, int(0.2 / 0.01))
    if hi <= lo:
        return make_loop(x, max_len), 0.0, 0.0
    lag = lo + int(np.argmax(ac[lo:hi]))
    strength = float(ac[lag] / (ac[0] + 1e-9))
    period = lag * 0.01
    if strength < 0.5:  # 주기가 뚜렷하지 않으면 그냥 이어 붙인다
        return make_loop(x, max_len), period, strength
    env = env_db(x, 0.01)
    start = int(np.argmin(env[: lag]))  # 가장 조용한 곳에서 자른다
    n_per = int(min(max_len, (len(x) / SR - start * 0.01)) / period)
    if n_per < 1:
        return make_loop(x, max_len), period, strength
    a = int(start * 0.01 * SR)
    seg = x[a : a + int(round(n_per * period * SR))]
    return fade(seg, 0.01, 0.01), period, strength


def write_wav(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sf.write(path, np.clip(x, -1, 1), SR, subtype="PCM_16")


def write_mp3(path, x):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sf.write(path, np.clip(x, -1, 1), SR, format="MP3", subtype="MPEG_LAYER_III")


def write_long(path, x, fmt, subtype):
    """긴 소리는 조금씩 나눠 쓴다(libsndfile 이 긴 OGG 를 한 번에 쓰면 스택이 넘친다)."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    x = np.clip(x, -1, 1)
    ch = 1 if x.ndim == 1 else x.shape[1]
    with sf.SoundFile(path, "w", samplerate=SR, channels=ch, format=fmt, subtype=subtype) as f:
        for i in range(0, len(x), SR // 2):
            f.write(x[i : i + SR // 2])


def raws(raw_dir, name, exts=(".wav", ".mp3")):
    d = os.path.join(raw_dir, name)
    if not os.path.isdir(d):
        return []
    return sorted(os.path.join(d, f) for f in os.listdir(d) if f.lower().endswith(exts))


def main(raw_dir, game_dir, listen_dir):
    report = {}
    os.makedirs(game_dir, exist_ok=True)
    # 이전 결과 지우기(.meta 는 두어 가져오기 설정과 GUID를 지킨다)
    for f in os.listdir(game_dir):
        if f.lower().endswith((".wav", ".ogg", ".mp3")):
            os.remove(os.path.join(game_dir, f))

    for name, kind, max_len, where, _ in SFX:
        if name == "pistol_shot_b":
            continue  # 0.2초쯤 뒤에 다시 커져 두 발처럼 들릴 수 있어 쓰지 않는다(후보로만 들려준다)
        files = raws(raw_dir, name) + (raws(raw_dir, "pistol_shot_b") if name == "pistol_shot" else [])
        if not files:
            report[name] = {"kind": kind, "where": where, "missing": True}
            continue
        info = {"kind": kind, "where": where, "raw": [], "out": []}
        cands = []
        for f in files:
            x = load(f)
            info["raw"].append({"file": os.path.basename(f), "sec": round(len(x) / SR, 2), "peak": round(float(np.abs(x).max()), 3)})
            write_mp3(os.path.join(listen_dir, "raw", name + "_" + os.path.splitext(os.path.basename(f))[0] + ("b" if "pistol_shot_b" in f else "") + ".mp3"), norm_peak(x, 0.7))
            cands.append(x)

        outs = []
        if kind == "loop":
            order = sorted(range(len(cands)), key=lambda i: (steadiness(cands[i]), -len(cands[i])))
            order = [i for i in order if len(cands[i]) > 2.5 * SR] or order
            info["pick"] = info["raw"][order[0]]["file"]
            info["steadiness_db"] = [round(steadiness(c), 2) for c in cands]
            outs = [norm_rms(make_loop(cands[order[0]], max_len), -22.0)]
        elif kind == "alarm":
            best = None
            for i, c in enumerate(cands):
                y, period, strength = make_alarm(c, max_len)
                if best is None or strength > best[2]:
                    best = (i, y, strength, period)
            if best[2] < 0.5:  # 뚜렷한 주기가 없다: 크기가 가장 고른 후보를 이어지는 반복으로
                i = min(range(len(cands)), key=lambda k: steadiness(cands[k]))
                best = (i, make_loop(cands[i], max_len), best[2], 0.0)
                info["steadiness_db"] = [round(steadiness(c), 2) for c in cands]
            info["pick"] = info["raw"][best[0]]["file"]
            info["period_sec"] = round(best[3], 2)
            info["periodicity"] = round(best[2], 2)
            outs = [norm_rms(best[1], -20.0)]
        elif kind == "steps":
            pool = []
            for i, c in enumerate(cands):
                for a, b, pk in events(c, gap=0.09, min_len=0.03):
                    seg = c[a : min(b, a + int(max_len * SR))]
                    if 0.05 <= len(seg) / SR:
                        pool.append((i, seg, np.abs(seg).max()))
            if pool:
                med = np.median([p[2] for p in pool])
                pool = [p for p in pool if p[2] > med * 0.35]  # 너무 작은 조각(잡음)은 뺀다
            pool = pool[:8]
            info["pieces_from"] = [info["raw"][p[0]]["file"] for p in pool]
            outs = [norm_loud(fade(p[1], 0.003, 0.05), name) for p in pool]
        else:  # shot
            scored = []
            for i, c in enumerate(cands):
                ev = events(c, gap=0.4 if max_len >= 1.2 else 0.18)
                if not ev:
                    continue
                # 긴 소리(문 · 뱃고동 · 오토바이)는 처음 시작부터 끝까지
                if max_len >= 3.0:
                    a, b = ev[0][0], ev[-1][1]
                    scored.append((i, c[a : min(b, a + int(max_len * SR))]))
                    continue
                # 짧은 소리는 큰 덩어리부터 두 개까지(둘째는 첫째와 크기 · 길이가 비슷할 때만)
                ev = sorted(ev, key=lambda s: -s[2])
                a, b, pk0 = ev[0]
                scored.append((i, c[a : min(b, a + int(max_len * SR))]))
                for a2, b2, pk in ev[1:2]:
                    if pk > pk0 - 6.0 and (b2 - a2) > 0.6 * (b - a):
                        scored.append((i, c[a2 : min(b2, a2 + int(max_len * SR))]))
            if name in PICK:
                scored = [s for s in scored if s[0] == PICK[name] - 1][:1] or scored[:1]
                info["pick"] = info["raw"][scored[0][0]]["file"]
            scored = [s for s in scored if len(s[1]) >= MIN_LEN.get(name, 0) * SR] or scored
            if name == "pistol_shot":
                scored = [s for s in scored if s[0] < 3]
            info["pieces_from"] = [info["raw"][i]["file"] for i, _ in scored]
            outs = [norm_loud(fade(seg, 0.003, min(0.25, 0.25 * len(seg) / SR)), name) for _, seg in scored][:8]

        for j, y in enumerate(outs):
            fn = name + (".wav" if len(outs) == 1 else "_%d.wav" % j)
            write_wav(os.path.join(game_dir, fn), y)
            write_mp3(os.path.join(listen_dir, "game", os.path.splitext(fn)[0] + ".mp3"), y)
            info["out"].append({"file": fn, "sec": round(len(y) / SR, 2)})
        report[name] = info

    for name, where, _ in MUSIC:
        files = raws(raw_dir, name)
        if not files:
            report[name] = {"kind": "music", "where": where, "missing": True}
            continue
        info = {"kind": "music", "where": where, "raw": [], "out": []}
        best = None
        for i, f in enumerate(files):
            x = load(f, mono=False)
            m = x.mean(axis=1)
            e = env_db(m, 0.5)
            busy = float(np.std(e[2:-2])) if len(e) > 6 else 0.0
            info["raw"].append({"file": os.path.basename(f), "sec": round(len(x) / SR, 1), "level_spread_db": round(busy, 2)})
            # 잠입 · 타이틀 · 결말은 크기 변화가 작은 쪽, 탈출 · 긴장은 큰 쪽
            score = busy if name in ("music_escape", "music_tension") else -busy
            if best is None or score > best[0]:
                best = (score, i, x)
            write_long(os.path.join(listen_dir, "raw", "%s_%s.mp3" % (name, os.path.splitext(os.path.basename(f))[0])), x, "MP3", "MPEG_LAYER_III")
        _, i, x = best
        info["pick"] = info["raw"][i]["file"]
        a, b = int(0.4 * SR), int(3.0 * SR)
        x = x.copy()
        x[:a] *= np.linspace(0, 1, a)[:, None]
        x[-b:] *= np.linspace(1, 0, b)[:, None]
        r = np.sqrt((x ** 2).mean() + 1e-12)
        x *= 10 ** (-19.0 / 20) / r
        m = np.abs(x).max()
        if m > 0.95:
            x *= 0.95 / m
        os.makedirs(game_dir, exist_ok=True)
        write_long(os.path.join(game_dir, name + ".ogg"), x, "OGG", "VORBIS")
        write_long(os.path.join(listen_dir, "game", name + ".mp3"), x, "MP3", "MPEG_LAYER_III")
        info["out"].append({"file": name + ".ogg", "sec": round(len(x) / SR, 1)})
        report[name] = info

    with io.open(os.path.join(listen_dir, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    missing = [k for k, v in report.items() if v.get("missing")]
    print("처리 %d개, 빠진 것 %d개: %s" % (len(report) - len(missing), len(missing), ", ".join(missing)))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], sys.argv[3])
