#!/usr/bin/env bash
# 무전 말소리 미리듣기 도구를 컴파일하고 WAV를 만든다(유니티 불필요, .NET SDK만 있으면 됨)
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$HERE/../.."
SDK="$(ls -d "/c/Program Files/dotnet/sdk/"*/ | grep -v rc | tail -1)"
REF="$(ls -d "/c/Program Files/dotnet/packs/Microsoft.NETCore.App.Ref/"*/ | grep -v rc | tail -1)"
REFDIR="$(ls -d "$REF"ref/net*/ | tail -1)"
VER="$(basename "$REF")"
TMP="${TEMP:-/tmp}/radiovoice_preview"
mkdir -p "$TMP"
# 경로에 공백(Program Files)이 있어 참조 목록은 응답 파일(.rsp)로 넘긴다
RSP="$TMP/refs.rsp"
: > "$RSP"
for f in "$REFDIR"*.dll; do echo "-r:\"$(cygpath -w "$f")\"" >> "$RSP"; done
dotnet "$(cygpath -w "$SDK")Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -langversion:latest -out:"$(cygpath -w "$TMP/preview.dll")" "@$(cygpath -w "$RSP")" \
  "$(cygpath -w "$HERE/Program.cs")" "$(cygpath -w "$ROOT/Assets/ShadowProtocol/Scripts/Audio/RadioVoiceSynth.cs")"
cat > "$TMP/preview.runtimeconfig.json" <<EOF
{ "runtimeOptions": { "tfm": "net${VER%.*}", "framework": { "name": "Microsoft.NETCore.App", "version": "$VER" } } }
EOF
dotnet "$(cygpath -w "$TMP/preview.dll")" "$(cygpath -w "$HERE/out")"
