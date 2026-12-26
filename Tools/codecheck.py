# -*- coding: utf-8 -*-
"""편집기 밖 컴파일 검사 (2026-12-21).

여러 작업자가 동시에 스크립트를 고치다 한쪽이 다른 파일이 부르는 함수를 지워
모든 시험이 멈춘 일이 있었다(ApplyHitKick). 고친 뒤 refresh 전에 이것을 돌려
오류가 없을 때만 편집기에 넘긴다.

- Assets 아래 .cs 를 지금 그대로 모아 게임 코드(Editor 폴더 밖)와 편집기 코드(Editor 폴더 안)
  두 묶음으로 dotnet build 한다. 참조 dll 은 Unity 가 만든 Assembly-CSharp*.csproj 의 HintPath 를 쓴다
  (파일 목록은 오래되어 쓰지 않는다).
- 결과: 오류 0 이면 "컴파일 검사 통과", 아니면 "파일(행,열): 오류" 목록을 찍고 종료 코드 1.
- 부모의 함수를 모르고 가린 것(CS0108 · CS0114)도 오류로 본다. 2026-12-24: 배전반의 OnEnable이 부모 것을 가려 E로 열 수 없게 될 뻔했는데 경고로만 지나갔다.
- 사용: python -X utf8 Tools/codecheck.py   (약 20~60초, 편집기·잠금과 무관)
"""
import os, re, sys, subprocess, shutil, xml.sax.saxutils as sx

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WORK = os.path.join(ROOT, "Temp", "codecheck", str(os.getpid()))  # 동시에 여러 작업자가 돌려도 안 꼬이게
NOWIN = 0x08000000  # 창 띄우지 않기


def hints(csproj):
    txt = open(os.path.join(ROOT, csproj), encoding="utf-8-sig").read()
    out = []
    for m in re.finditer(r'<Reference Include="([^"]+)">\s*<HintPath>([^<]+)</HintPath>', txt):
        name, path = m.group(1), m.group(2)
        if name in ("Assembly-CSharp",):
            continue
        if not os.path.isabs(path):
            path = os.path.join(ROOT, path)
        if os.path.exists(path):
            out.append((name, path))
    defs = re.search(r"<DefineConstants>([^<]*)</DefineConstants>", txt).group(1)
    return out, defs


def sources(editor):
    res = []
    for d, _, fs in os.walk(os.path.join(ROOT, "Assets")):
        is_ed = os.sep + "Editor" in d.replace("/", os.sep)
        if is_ed != editor:
            continue
        for f in fs:
            if f.endswith(".cs"):
                res.append(os.path.join(d, f))
    # 검사 도구 자체 시험용: 환경 변수로 밖의 파일 하나를 게임 코드에 끼워 넣는다
    extra = os.environ.get("CODECHECK_EXTRA")
    if extra and not editor:
        res.append(extra)
    return sorted(res)


def proj(name, srcs, refs, defs, extra_refs=()):
    items = "\n".join(f'    <Compile Include="{sx.escape(s)}" />' for s in srcs)
    rr = "\n".join(f'    <Reference Include="{sx.escape(n)}"><HintPath>{sx.escape(p)}</HintPath><Private>false</Private></Reference>'
                   for n, p in list(refs) + list(extra_refs))
    return f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>{name}</AssemblyName>
    <LangVersion>9.0</LangVersion>
    <EnableDefaultItems>false</EnableDefaultItems>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
    <NoStdLib>true</NoStdLib>
    <DisableImplicitFrameworkReferences>true</DisableImplicitFrameworkReferences>
    <Nullable>disable</Nullable>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
    <WarningsAsErrors>0108;0114</WarningsAsErrors>
    <NoWarn>0169;0414;0649;0219;0168;0162;0618;0612;0067;1998;8321</NoWarn>
    <DefineConstants>{defs}</DefineConstants>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <OutputPath>{sx.escape(os.path.join(WORK, 'bin'))}</OutputPath>
    <BaseIntermediateOutputPath>{sx.escape(os.path.join(WORK, 'obj', name))}\\</BaseIntermediateOutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup>
{items}
  </ItemGroup>
  <ItemGroup>
{rr}
  </ItemGroup>
</Project>
"""


def build(path):
    r = subprocess.run(["dotnet", "build", path, "-nologo", "-v", "q", "-clp:NoSummary;ErrorsOnly"],
                       capture_output=True, text=True, encoding="utf-8", errors="replace", creationflags=NOWIN)
    errs = sorted(set(l.strip() for l in (r.stdout + r.stderr).splitlines() if " error " in l))
    # 경로를 Assets 부터 짧게
    errs = [re.sub(r"\s*\[[^\]]*\.csproj\]$", "", e).replace(ROOT + os.sep, "") for e in errs]
    return r.returncode, errs


def player_refs(refs, defs):
    """실행판 기준 참조와 정의(2026-12-23). 편집기 전용 속성(Light.lightmapBakeType)을 #if 없이 써서
    편집기에서는 멀쩡한데 실행판 빌드만 실패한 일이 있었다."""
    out = []
    for n, p in refs:
        if n.startswith("UnityEditor") or os.sep + "Editor" + os.sep + "Data" + os.sep + "Managed" + os.sep not in os.path.normpath(p):
            if not n.startswith("UnityEditor"):
                out.append((n, p))
            continue
        base = os.path.normpath(p).split(os.sep + "Managed" + os.sep)[0]
        q = os.path.join(base, "PlaybackEngines", "WindowsStandaloneSupport", "Variations", "mono", "Managed", os.path.basename(p))
        if os.path.exists(q):
            out.append((n, q))
    d = ";".join(x for x in defs.split(";") if not x.startswith("UNITY_EDITOR"))
    return out, d


def main():
    os.makedirs(WORK, exist_ok=True)
    rt_refs, rt_defs = hints("Assembly-CSharp.csproj")
    ed_refs, ed_defs = hints("Assembly-CSharp-Editor.csproj")
    rt = os.path.join(WORK, "CheckRuntime.csproj")
    open(rt, "w", encoding="utf-8").write(proj("Assembly-CSharp", sources(False), rt_refs, rt_defs))
    code, errs = build(rt)
    if code != 0 or errs:
        print("컴파일 검사 실패 — 게임 코드 오류 %d개" % len(errs))
        for e in errs[:40]:
            print("  " + e)
        if not errs:
            print("  (오류 줄을 못 읽음: dotnet build 출력을 직접 볼 것)")
        sys.exit(1)
    rt_dll = os.path.join(WORK, "bin", "Assembly-CSharp.dll")
    ed = os.path.join(WORK, "CheckEditor.csproj")
    open(ed, "w", encoding="utf-8").write(proj("Assembly-CSharp-Editor", sources(True), ed_refs, ed_defs,
                                               [("Assembly-CSharp", rt_dll)]))
    code, errs = build(ed)
    if code != 0 or errs:
        print("컴파일 검사 실패 — 편집기 코드 오류 %d개" % len(errs))
        for e in errs[:40]:
            print("  " + e)
        sys.exit(1)
    pl_refs, pl_defs = player_refs(rt_refs, rt_defs)
    pl = os.path.join(WORK, "CheckPlayer.csproj")
    open(pl, "w", encoding="utf-8").write(proj("PlayerCheck", sources(False), pl_refs, pl_defs))
    code, errs = build(pl)
    if code != 0 or errs:
        print("컴파일 검사 실패 — 실행판 빌드 오류 %d개(편집기 전용 기능은 #if UNITY_EDITOR로 감쌀 것)" % len(errs))
        for e in errs[:40]:
            print("  " + e)
        sys.exit(1)
    print("컴파일 검사 통과 (실행판 기준 포함, 게임 코드 %d개, 편집기 코드 %d개 파일)" % (len(sources(False)), len(sources(True))))


if __name__ == "__main__":
    try:
        main()
    finally:
        shutil.rmtree(WORK, ignore_errors=True)
