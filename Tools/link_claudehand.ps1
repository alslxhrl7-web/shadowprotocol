# claude-hand Unity 도구 연결(2026-12-09)
# 예전에는 Packages/manifest.json에 "com.claudehand.tools": "file:../../../claude-hand/..."가 들어 있어서,
# claude-hand 폴더가 없는 PC에서는 Unity가 패키지 오류로 멈췄다(HANDOFF 9장 "시험 실행 오류 분석" ③).
# 이제 manifest에는 넣지 않고, claude-hand가 있는 PC에서만 이 스크립트로
# Packages/com.claudehand.tools 를 claude-hand 폴더에 연결(디렉터리 정션)한다. Unity는 Packages 아래 폴더를
# 내장 패키지로 자동으로 읽는다. 연결 폴더는 .gitignore에 있어 저장소에 올라가지 않는다.
# 사용: powershell -ExecutionPolicy Bypass -File Tools/link_claudehand.ps1 [-Source <claude-hand 폴더>] [-Remove]
param(
    [string]$Source = "",
    [switch]$Remove
)
$proj = Split-Path -Parent $PSScriptRoot
$link = Join-Path $proj "Packages\com.claudehand.tools"

if ($Remove) {
    if (Test-Path $link) { cmd /c rmdir "$link" | Out-Null; Write-Host "연결을 지웠습니다: $link" }
    else { Write-Host "연결이 없습니다." }
    exit 0
}

if ($Source -eq "") {
    # 예전 manifest 경로와 같은 곳(프로젝트에서 세 단계 위 = 보통 Documents\claude-hand)
    $Source = Join-Path (Split-Path -Parent (Split-Path -Parent $proj)) "claude-hand"
}
$pkg = Join-Path $Source "unity\com.claudehand.tools"
if (-not (Test-Path (Join-Path $pkg "package.json"))) {
    Write-Host "claude-hand 패키지가 없습니다: $pkg"
    Write-Host "이 PC에서는 연결하지 않아도 됩니다(프로젝트는 claude-hand 없이도 동작)."
    exit 1
}
if (Test-Path $link) { Write-Host "이미 있습니다: $link"; exit 0 }
cmd /c mklink /J "$link" "$pkg" | Out-Null
if (Test-Path (Join-Path $link "package.json")) { Write-Host "연결했습니다: $link -> $pkg" } else { Write-Host "연결 실패"; exit 1 }
