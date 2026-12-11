#!/usr/bin/env bash
# 플레이 시험 안전 실행(2026-12-09). Git Bash에서:
#   Tools/run_playtest.sh <보고서 이름> [시험 이름 거르기(쉼표)] [최대 초]
#   예) Tools/run_playtest.sh r30 "암살,끌기"      → Captures/playtest_report_r30.txt
#       Tools/run_playtest.sh full9 "" 1800       → 전체 시험
# 하는 일과 이유(HANDOFF 9장 "시험 실행 오류 분석"):
#  1. Packages/manifest.json의 로컬 패키지(file:) 경로가 이 PC에 모두 있는지 본다. 없으면 Unity가 패키지 오류 창을 띄우고
#     멈추므로 Unity를 띄우지 않는다. (2026-12-09부터 claude-hand는 manifest에 없고, 있는 PC에서만 Tools/link_claudehand.ps1로 연결)
#  2. Unity는 -batchmode 없이 뜨므로(플레이 모드 시험) 컴파일 오류·패키지 오류가 나면 창을 띄우고 끝나지 않는다.
#     로그에 "error CS"·"An error occurred while resolving packages"가 보이면 바로 끄고 오류 줄을 보여 준다.
#  3. 로그가 정해진 시간 넘게 늘지 않으면(플레이 모드 진입 중 스크립트 다시 불러오기에서 멈춤 등) 끈다.
#  4. 끝나면 git checkout -- Packages로 Unity가 바꾼 manifest·lock(git 패키지 해시 등)을 되돌리고 보고서를 이름 붙여 복사한다.
set -u
NAME="${1:?보고서 이름을 주세요}"
ONLY="${2:-}"
MAXSEC="${3:-900}"
STALL=240
PROJ="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)" # 2026-12-11: 사용자 이름이 든 절대 경로 대신 스크립트 위치 기준
UNITY="/c/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe"
LOG="$PROJ/Captures/playtest_$NAME.log"
cd "$PROJ" || exit 1

# Packages에 커밋 안 된 수정이 있으면 되돌리지 않는다(사용자가 고치는 중일 수 있음)
if git diff --quiet -- Packages; then restore() { git checkout -- Packages 2>/dev/null; }; else restore() { :; }; echo "[알림] Packages에 커밋 안 된 수정이 있어 끝난 뒤 되돌리지 않음"; fi
trap restore EXIT

python - <<'EOF' || { echo "[중단] manifest의 로컬 패키지 경로가 이 PC에 없음(위 줄 참고)"; exit 2; }
import json, os, sys
d = json.load(open('Packages/manifest.json', encoding='utf-8'))
bad = [f"{k}: {v}" for k, v in d['dependencies'].items()
       if v.startswith('file:') and not os.path.isfile(os.path.join('Packages', v[5:], 'package.json'))]
for b in bad: print("  없음 ->", b)
sys.exit(1 if bad else 0)
EOF
if tasklist | grep -qi "^Unity.exe" && powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | Where-Object { \$_.CommandLine -like '*ShadowProtocol*' } | Select-Object -First 1" | grep -q Unity; then
  echo "[중단] 이 프로젝트의 Unity가 이미 떠 있음(같은 프로젝트를 두 번 열 수 없음)"; exit 2
fi

rm -f Captures/playtest_report.txt "$LOG"
ARGS=(-projectPath "$PROJ" -executeMethod ShadowProtocol.EditorTools.ShadowProtocolPlaytest.RunAll -playtest-exit -playtest-audit -logFile "$LOG")
[ -n "$ONLY" ] && ARGS+=(-playtest-only "$ONLY")
"$UNITY" "${ARGS[@]}" &
BPID=$!
WPID=$(cat /proc/$BPID/winpid 2>/dev/null)
kill_unity() {
  [ -n "$WPID" ] && taskkill //PID "$WPID" //T //F >/dev/null 2>&1
  kill "$BPID" 2>/dev/null
  # 강제로 끄면 Unity가 Assets/_Recovery(장면 백업)를 남긴다 — 시험용 장면이라 지운다
  rm -rf Assets/_Recovery Assets/_Recovery.meta
}

start=$(date +%s); last=-1; quiet=0; why=""
while kill -0 "$BPID" 2>/dev/null; do
  sleep 5
  if [ -f "$LOG" ]; then
    if grep -q "error CS" "$LOG"; then why="컴파일 오류"; break; fi
    if grep -q "An error occurred while resolving packages" "$LOG"; then why="패키지 오류"; break; fi
    s=$(stat -c %s "$LOG")
    if [ "$s" = "$last" ]; then quiet=$((quiet+5)); else quiet=0; last=$s; fi
    if [ $quiet -ge $STALL ]; then why="로그 ${STALL}초 멈춤"; break; fi
  fi
  if [ $(( $(date +%s) - start )) -ge "$MAXSEC" ]; then why="${MAXSEC}초 초과"; break; fi
done

if [ -n "$why" ]; then
  kill_unity
  echo "[실패] $why — Unity를 껐음. 로그: $LOG"
  grep -m5 "error CS\|resolving packages\|cannot be found" "$LOG"
  tail -3 "$LOG" | cut -c1-200
  exit 1
fi
wait "$BPID" 2>/dev/null
if [ ! -f Captures/playtest_report.txt ]; then echo "[실패] 보고서가 없음. 로그: $LOG"; tail -5 "$LOG" | cut -c1-200; exit 1; fi
cp Captures/playtest_report.txt "Captures/playtest_report_$NAME.txt"
echo "[완료] Captures/playtest_report_$NAME.txt ($(( $(date +%s) - start ))초)"
grep "^=====\|^\[사람처럼 시험\]\|^\[봇\] 종료\|^\[동작 점검\]" "Captures/playtest_report_$NAME.txt" | sed 's/(그중 뼈 튐 없는[^)]*), 뼈 튐/… 뼈 튐/'
