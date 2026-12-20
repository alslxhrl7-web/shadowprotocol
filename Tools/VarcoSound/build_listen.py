# -*- coding: utf-8 -*-
"""장면별 듣기 페이지를 만든다(2026-12-11).

쓰는 법:  python build_listen.py <듣기 폴더>
process.py 가 만든 <듣기 폴더>/game/*.mp3, raw/*.mp3, report.json 을 읽어
  scene_NN.mp3  장면마다 환경음(또는 음악)을 깔고 그 장면의 효과음을 차례로 얹은 미리듣기
  index.html    장면별 목록. '전부 이어 듣기'를 누르면 장면 미리듣기가 차례로 재생된다.
"""
import html, io, json, os, sys
import numpy as np
import soundfile as sf

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from manifest import SCENES  # noqa: E402

SR = 48000


def mono(path):
    x, sr = sf.read(path, dtype="float64", always_2d=True)
    return x.mean(axis=1)


def outs_of(rep, name):
    return [os.path.splitext(o["file"])[0] + ".mp3" for o in rep.get(name, {}).get("out", [])]


def scene_mix(listen, rep, bed_name, items):
    """바탕(환경음 · 음악)을 낮게 깔고 효과음을 차례로 얹는다. 변형이 여럿이면 세 개까지 이어서 들려 준다."""
    clips = []
    for n in items:
        fs = outs_of(rep, n)
        if not fs:
            continue
        kind = rep[n]["kind"]
        x = mono(os.path.join(listen, "game", fs[0]))
        if kind == "music":
            x = x[int(20 * SR) : int(34 * SR)] * 0.8  # 음악은 20초 지점부터 14초만
        elif kind in ("loop", "alarm"):
            x = np.tile(x, 2)[: int(6 * SR)]
        elif kind == "steps":
            parts = [mono(os.path.join(listen, "game", f)) for f in fs]
            gap = np.zeros(int(0.42 * SR))
            x = np.concatenate([np.concatenate([parts[i % len(parts)], gap])[: int(0.48 * SR) + len(gap)] for i in range(8)])
        elif len(fs) > 1 and len(x) < 3 * SR:
            parts = [mono(os.path.join(listen, "game", f)) for f in fs[:3]]
            gap = np.zeros(int(0.5 * SR))
            x = np.concatenate([np.concatenate([p, gap]) for p in parts])[: -len(gap)]
        clips.append(x)
    bed = outs_of(rep, bed_name)
    bed_music = bool(bed) and rep[bed_name]["kind"] == "music"
    lead = int((6.0 if bed_music else 1.5) * SR)  # 음악이 바탕이면 음악만 먼저 6초
    total = lead + sum(len(c) + int(1.2 * SR) for c in clips) + int(1.5 * SR)
    total = max(total, int((32 if bed_music else 10) * SR))
    out = np.zeros(total)
    if bed:
        b = mono(os.path.join(listen, "game", bed[0]))
        if bed_music:
            b = b[int(8 * SR) :]
        reps = int(np.ceil(len(out) / max(1, len(b))))
        out += np.tile(b, reps)[: len(out)] * (0.85 if bed_music else 0.55)
    pos = lead
    for c in clips:
        out[pos : pos + len(c)] += c[: len(out) - pos] * 0.7
        pos += len(c) + int(1.2 * SR)
    f = int(0.6 * SR)
    out[:f] *= np.linspace(0, 1, f)
    out[-f:] *= np.linspace(1, 0, f)
    m = np.abs(out).max()
    return out * (0.9 / m) if m > 0.9 else out


def main(listen):
    rep = json.load(io.open(os.path.join(listen, "report.json"), encoding="utf-8"))
    raw_files = sorted(os.listdir(os.path.join(listen, "raw"))) if os.path.isdir(os.path.join(listen, "raw")) else []
    rows = []
    for si, (title, bed, items) in enumerate(SCENES):
        mix = scene_mix(listen, rep, bed, items)
        mix_name = "scene_%02d.mp3" % (si + 1)
        sf.write(os.path.join(listen, mix_name), mix, SR, format="MP3", subtype="MPEG_LAYER_III")
        cards = []
        for n in [bed] + items:
            info = rep.get(n)
            if not info:
                continue
            if info.get("missing"):
                cards.append('<div class="item miss"><b>%s</b><span>%s</span><em>아직 받지 못했습니다</em></div>' % (n, html.escape(info["where"])))
                continue
            players = "".join('<audio controls preload="none" src="game/%s"></audio>' % f for f in outs_of(rep, n))
            alts = [f for f in raw_files if f.startswith(n + "_")]
            alt = ""
            if alts:
                alt = '<details><summary>원본 후보 %d개</summary>%s</details>' % (
                    len(alts), "".join('<div class="alt"><span>%s</span><audio controls preload="none" src="raw/%s"></audio></div>' % (html.escape(f), f) for f in alts))
            note = ""
            if info.get("pick"):
                note = '<small>고른 원본: %s</small>' % html.escape(info["pick"])
            cards.append('<div class="item"><b>%s</b><span>%s</span>%s%s%s</div>' % (n, html.escape(info["where"]), note, players, alt))
        rows.append('<section><h2>%s</h2><div class="mix"><span>이 장면 미리듣기(바탕 소리 위에 효과음을 차례로)</span><audio class="scene" controls preload="none" src="%s"></audio></div>%s</section>'
                    % (html.escape(title), mix_name, "".join(cards)))
    page = """<!DOCTYPE html>
<html lang="ko"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>GHOST-7 사운드 장면별 듣기</title>
<meta name="claude:search" content="게임 GHOST-7 : 7번 창고에 넣을 새 효과음과 음악을 장면 순서로 모아 듣는 페이지입니다. 전부 이어 듣기 버튼으로 아홉 장면의 미리듣기를 차례로 재생하고, 항목마다 재생기로 낱개 소리와 원본 후보를 들어 볼 수 있습니다. 어두운 바탕의 세로 목록 형태입니다.">
<style>
:root{color-scheme:dark}
body{margin:0;background:#0e1216;color:#d9e2ea;font:15px/1.55 "Malgun Gothic","Apple SD Gothic Neo",sans-serif}
main{max-width:860px;margin:0 auto;padding:20px 16px 80px}
h1{font-size:22px;margin:8px 0 4px}
p.lead{color:#8fa1b3;margin:0 0 16px}
button{background:#1f6f8f;color:#fff;border:0;border-radius:8px;padding:12px 18px;font-size:16px;font-weight:700;cursor:pointer}
button.stop{background:#3a444f;margin-left:8px}
#now{margin:10px 0 0;color:#7fd1ae;min-height:1.5em}
section{margin-top:26px;border-top:1px solid #26313b;padding-top:14px}
h2{font-size:18px;margin:0 0 10px;color:#fff}
.mix{background:#16202a;border:1px solid #2b3a48;border-radius:10px;padding:10px 12px;margin-bottom:10px}
.mix span{display:block;color:#9fb3c6;font-size:13px;margin-bottom:6px}
.item{background:#131a21;border-radius:10px;padding:10px 12px;margin:8px 0}
.item b{font-family:Consolas,monospace;color:#8fd0ff;margin-right:8px}
.item span{color:#c5d0da}
.item small{display:block;color:#75869a;margin-top:2px}
.item.miss em{display:block;color:#d98a6a;font-style:normal}
audio{display:block;width:100%;margin-top:6px;height:36px}
details{margin-top:6px;color:#8fa1b3}
.alt span{font-size:12px;color:#75869a}
</style></head><body><main>
<h1>GHOST-7 : 7번 창고 — 사운드 장면별 듣기</h1>
<p class="lead">새로 만든 소리를 장면 순서로 모았습니다. <b>아직 게임에는 넣지 않았습니다.</b> 아래 버튼 하나로 처음부터 끝까지 이어서 들을 수 있습니다.</p>
<p class="lead">어느 후보를 쓸지는 귀로 고른 것이 아니라 파형 수치(크기가 고른 정도, 소리가 난 구간)로 골랐습니다. 마음에 들지 않는 소리는 "원본 후보"를 들어 보고 파일 이름을 알려 주면 바꿉니다. 재생기가 여러 개인 항목은 게임에서 그중 하나가 무작위로 납니다.</p>
<button id="all">▶ 전부 이어 듣기</button><button class="stop" id="stop">멈춤</button>
<div id="now"></div>
__ROWS__
</main><script>
const scenes=[...document.querySelectorAll('audio.scene')];let idx=-1;
const now=document.getElementById('now');
function play(i){if(i>=scenes.length){now.textContent='끝까지 들었습니다.';idx=-1;return}
 idx=i;const a=scenes[i];a.currentTime=0;const pr=a.play();if(pr&&pr.catch)pr.catch(()=>{now.textContent='자동 재생이 막혔습니다. 이 장면의 재생 단추를 직접 눌러 주세요.'});a.scrollIntoView({behavior:'smooth',block:'center'});
 now.textContent='재생 중: '+a.closest('section').querySelector('h2').textContent}
scenes.forEach((a,i)=>a.addEventListener('ended',()=>{if(idx===i)play(i+1)}));
document.getElementById('all').onclick=()=>{document.querySelectorAll('audio').forEach(a=>a.pause());play(0)};
document.getElementById('stop').onclick=()=>{idx=-1;document.querySelectorAll('audio').forEach(a=>a.pause());now.textContent=''};
document.addEventListener('play',e=>{document.querySelectorAll('audio').forEach(a=>{if(a!==e.target)a.pause()})},true);
</script></body></html>""".replace("__ROWS__", "\n".join(rows))
    with io.open(os.path.join(listen, "index.html"), "w", encoding="utf-8") as f:
        f.write(page)
    print("page ok", len(rows))


if __name__ == "__main__":
    main(sys.argv[1])
