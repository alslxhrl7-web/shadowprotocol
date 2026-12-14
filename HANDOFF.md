# ShadowProtocol 연계 문서

마지막 정리: 2026-11-26 17:10(6.5 남은 일 일부 반영 — 경비 기준 자세·웅크림 카메라·시작 표시판, **플레이 확인 전**). 다음 작업자(사람 또는 Claude)가 이 문서와 `Assets/ShadowProtocol/PROGRESS.md`만 읽고 이어갈 수 있게 정리했다. 가장 최근 작업은 **6.6장 (2026-11-26)** → 6장 웅크림 동작 인계 순으로 읽는다.

## 1. 게임 개요
- 장르: 3인칭 잠입 액션 데모. 밤 창고에 침투해 서버실 데이터 코어를 확보하고 시작 지점으로 탈출한다.
- 엔진: Unity 6000.6.8f1, **HDRP 17.6**(2026-11-24 Built-in에서 전환, Linear), uGUI.
- 맵: 하역 야드(시작·탈출) → 메인 홀(선반 통로, 2층 캣워크, 환기구) → 사무 구역(경비실·사무실·창고, 덕트) → 서버실(데이터 코어). 약 1,900m².
- 핵심 시스템
  - 3인칭 카메라(마우스 회전, 휠 거리, 벽 관통 방지, Tab 전술 시점)
  - 경비 AI: 순찰 → 의심 → 경보·추격 → 수색, 시야·소음·밝기 감지, 무전으로 위치 공유
  - **적응형 경비(GuardDirector)**: 플레이어가 자주 쓰는 길·엄폐물·퍼즐을 기록해 재시도 때 감시를 옮기고 무전 자막으로 알림(한 번에 최대 2명, 항상 3개 경로 이상 열림)
  - 도구: 병·캔 던져 유인, 뒤에서 기절, 기절한 경비 끌어 숨기기
  - 패턴 퍼즐 3종: 레이저 격자(박자 패턴), 보안 키패드(코드 조각 4개 수집, 판마다 무작위), 배전반(3×3 Lights Out)
  - 체크포인트, 튜토리얼, 결과 등급 S~C, 제작 공정(Making Of) 갤러리·턴테이블 뷰어, 크레딧
- 조작: WASD 이동, 마우스 시점, Shift 달리기, Ctrl/C 웅크리기, 우클릭 조준·좌클릭 던지기(G 빠른 던지기), E 제압·상호작용, F 끌기, Tab 전술 시점, P/Esc 일시정지, R 체크포인트 재시작.

## 2. 실행·빌드·검증
| 하는 일 | 방법 |
|---|---|
| 씬 다시 만들기 | 메뉴 `ShadowProtocol/Build Demo Scene` (씬은 손으로 고치지 말고 SceneBuilder 코드를 고친 뒤 다시 만든다) |
| Windows 빌드 | 메뉴 `ShadowProtocol/Build Windows` → `Builds/Windows/ShadowProtocol.exe` |
| 빌드 자동 검증 | `ShadowProtocol.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -autotest -logFile <경로>` → 30초간 경비 이동 거리·NavMesh 오류·GPU/CPU 프레임 시간을 `[AutoTest]` 로그로 남기고 종료. `-autotest-shots <폴더>`를 더하면 p7과 같은 6시점을 실제 화면으로 찍고 시점별 GPU 시간도 남긴다(hdrp_01~06) |
| 봇 플레이 | 플레이 모드에서 `ShadowProtocolBot.FramesPerTick=8; ShadowProtocolBot.Run(이름, ShadowProtocolBotRoutes.HallQuiet() / OfficeTools() / CatwalkProbe(2))` (봇은 에디터를 멈춘 채 Step()으로 진행 — 이때 HDRP에서 인물이 유령처럼 보이는 것은 단계 진행 때만의 현상이라 봇이 인물 모션 벡터를 Camera로 바꿔 둔다) |

주요 코드: `Assets/ShadowProtocol/Scripts/` (GuardAI, GuardDirector, PlayerController, PlayerTools, ThirdPersonCamera, GameManager, GameUI, NavBootstrap, AutoTest, 퍼즐 스크립트), 씬 생성기 `Scripts/Editor/ShadowProtocolScene*.cs`.

## 3. 지금 상태 (2026-11-13)
- 끝남: 위 시스템 전부, 빌드 경비 정지 버그 수정(NavMeshAgent를 끈 채 저장 → `NavBootstrap`이 NavMesh 확인 후 켬, exe 실행 로그로 경비 5명 30초 24~53m 이동 확인), 자막 조사 처리(`Josa.cs`), 크레딧을 사실대로 정리.
- 2026-11-16 오후: Blender 최종본 환경 10종·컨테이너를 씬에 반영(`HoldEnvModules = false`, `HoldContainerV2 = false`). 가져오기 메뉴 `ShadowProtocol/Import Env Final (Blender)`·`Import Container Final (Blender)` → `Build Demo Scene`. 검증 수치는 PROGRESS.md.
- 2026-11-16: 봇 2루트 탈출·캣워크 적응 확인, 카메라 문틀 '옆으로 비켜 서기'(0.8m 미만 25→8/12,464), 드로우콜 축소(그림자 2단·45m, 작업등 강제 픽셀 3, 인스턴싱, farClip 100m, 벽 가림 컬링 → 6개 시점 합계 6,078→4,170), 재빌드 후 `-autotest` PASS, 스크린샷 `Captures/p4_*.png`. 자세한 수치는 PROGRESS.md.
- 남음
  1. (끝남, 위 2026-11-16 참고)
  2. (끝남) Blender 최종본 전부 반영: 환경·컨테이너·인물 3명·애니메이션 18개(2026-11-16, PROGRESS.md)
  3. (끝남) 플레이어 = 여성 잠입 요원, 경비 = 중무장 경비병(Yard·West·Vault·Door) / 경비 반장(Center·Office). 가져오기 메뉴 `ShadowProtocol/Import Characters Final (Blender)` → `Setup Animations`(씬 빌드에 포함)
- 2026-11-24: 렌더 = HDRP 17.6 + Linear(`ShadowProtocolHDRP.ApplyToScene`, 빌더 마지막 단계). 볼륨 효과를 끌 때는 컴포넌트 active=false가 아니라 켠 채 세기 0(꺼 두면 HDRP 기본 볼륨 프로필 값이 적용됨 — 모션 블러 0.5가 그렇게 켜져 있었다). 플레이어 애니메이션 = Humanoid(`ShadowProtocolAnimBuilder.PlayerGeneric=false`), 클립 아바타 기준 자세를 모델 T자세로 맞춰(`MatchSkeleton`) Blender 자세와 ±1cm·±1.5° 일치. 웅크림 절차적 덧입힘(CharacterProceduralPose stealth*)은 2026-11-24 사용자 결정으로 **꺼짐(0)** — 6장 참고. 자세 측정: `ShadowProtocolAnimBuilder.MeasureClipPose(클립, 프레임수)`, 플레이 모드 `ShadowProtocolPoseProbe`.
- 알려진 문제: 소리는 귀로 확인 못 함(코드 합성음), 드로우콜 6개 시점 합계 4,679(2026-11-16 저녁, pixelLightCount 2·펜스 합치기·작은 장식 30m 컬링 반영), 좁은 복도 문틀에서 옆을 볼 때 카메라 거리 0.65~0.70m(드묾), 빌드 용량 약 416MB.

## 4. 아트 파이프라인 (반드시 지킬 규칙)
1. **VARCO 3D**에서 이미지 → 3D 메시(→ 리깅·애니메이션) 생성. 프롬프트·생성 이미지·원본 메시는 `ArtSource/<분류>/01_varco_source/`에 보관.
2. **Blender에서 상업용 게임 수준까지 다듬는다.** AI 특유의 느낌(물결진 평면, 휜 모서리, 뭉개진 디테일, 흐린 텍스처, 구운 조명)을 지운다. 다듬기 작업자는 Fable 5.2 모델로 띄운다(사용자 지시).
3. 다듬은 결과만 `ArtSource/<분류>/05_final_export/`의 manifest로 Unity에 가져온다. **VARCO 원본을 게임에 바로 넣지 않는다.**
4. 재료는 VARCO 생성물과 Blender 기능만 쓴다(외부 텍스처·에셋 금지). 전/후 렌더를 `03_renders_final/`에 남겨 제작 공정 갤러리에 쓴다.

ArtSource 폴더
| 폴더 | 내용 |
|---|---|
| `ArtSource/Container/` | 20ft 컨테이너. 01 원본, 02 .blend, 03 렌더(1차), 04 1차 정리본, 03/05 `_final` = 최종본 |
| `ArtSource/Environment/` | 외벽·콘크리트 바닥·아스팔트·펜스·캣워크·가로등·트러스 7종 |
| `ArtSource/Characters/` | 여성 요원(새 플레이어), 중무장 경비병 v2, 경비 반장 v2 (리깅 완료 원본, 다듬기 전) |
| `ArtSource/BLENDER_PROGRESS.md` | Blender 다듬기 진행 메모 |

Blender 최종 다듬기 진행(2026-11-13 중단 시점)
- 끝남: 콘크리트 바닥(4×4×0.2m, 무이음매 타일 텍스처, `Environment/05_final_export/env_floor_*`). 근접에서 잔금 무늬가 약하게 남음, 검증 렌더 일부는 노멀 강도 조정 전 버전.
- 남음: 아스팔트(바닥과 같은 방식), 펜스·캣워크·가로등·트러스(원본이 뭉개져 참조 이미지 기준으로 깨끗한 지오메트리 재구성 후 VARCO 팔레트·절차적 재질 베이크), 벽(원본 메시는 못 씀 → v2b 참조 이미지 기준으로 패널 제작), 컨테이너 최종본, 인물 3명, 애니메이션 9종.
- `.blend` 안 텍스트 블록 `helpers`에 무이음매 합성·노멀 생성·검증 렌더 함수가 있다: `exec(bpy.data.texts['helpers'].as_string())`.
- Blender 원본 묶음 zip: `Documents\user\_Archives\VARCO_Blender_Originals_2026-11-13.zip` (git에는 ArtSource를 올리지 않는다).

VARCO 플로우: VARCO 3D 편집기의 플로우 `394d7222-dceb-4c59-96cc-bec0855fcaa7`(이름 Untitled)에 이 프로젝트의 노드가 모두 있다. 지금까지 사용한 포인트는 약 14,000.

## 5. 도구 환경
- claude-hand **1.0.0** (`C:\Users\mbc\Documents\claude-hand`, 2026-11-25 0.12.1에서 올림, 2026-12-09부터 manifest가 아니라 `Tools/link_claudehand.ps1`로 연결): Unity·Blender 창마다 전담 하위 세션. Unity 6.6 호환을 위해 `unity/com.claudehand.tools/Editor/ChCompat.cs`에 `UNITY_6000_6_OR_NEWER` 조건을 로컬로 추가했다(1.0.0에도 없음, 업스트림 반영 필요 — `git pull` 때 stash 후 다시 적용).
- 주의(2026-11-25): Unity 에디터가 꺼졌다 켜지면 그 전에 연결돼 있던 Claude 세션의 `unityMCP`가 "실패"로 굳고, 그 세션에서 띄우는 `unity-*` 하위 작업자에게도 MCP for Unity 도구가 붙지 않는다(claude-hand `ch_*` 도구만 붙음). 세션의 MCP 목록(/mcp)에서 다시 연결하거나 새 세션을 연다.
- MCP for Unity 서버는 Unity 에디터가 켤 때 `localhost:8080`에 뜬다. 에디터를 모두 닫으면 서버도 꺼진다.
- 관련 프로젝트: SugarDrop3D(3D 매치-3), NyangPunch(고양이 머지+턴제 퍼즐). 각 저장소의 HANDOFF.md 참고.
- Blender는 화면 없이 돌려도 된다: `"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b <파일.blend> --python <스크립트> -- <인자>`. 이번 웅크림 작업은 전부 이 방식으로 했다(MCP 연결 불필요).
- unityMCP(기본 연결)는 자주 끊긴다(ECONNREFUSED). 그때는 `unity-shadowprotocol` 전담 작업자를 쓰거나, Unity에서 Window > MCP for Unity > Start Server 후 다시 연결한다.

## 6. 웅크림 동작 인계 (2026-11-24~25)

### 6.1 무엇을 했나
- 사용자 지적: "몸 숙이고 걷는 게 어색함" → Mixamo 원본(`ArtSource/Mixamo/`) 위에 Blender에서 7·8차로 다시 만들었다(1~6차 기록은 `ArtSource/BLENDER_PROGRESS.md`).
- 참고 자료: 사용자가 직접 녹화한 어쌔신 크리드 오리진 영상(`C:\Users\mbc\Videos\Captures\Assassin's Creed Origins 2026-11-24 12-29-28.mp4`, 11초). **게임 데이터는 추출하지 않았다.** 영상에서 자세·박자만 재서(상체 70~75°, 골반 무릎 높이, 팔이 아래로 늘어져 손이 땅 근처, 분당 약 150걸음) 수치로 우리 캐릭터에 다시 입혔다. 게임 화면이 들어간 비교 그림은 저장소에 넣지 않는다(저작권).
- 7차: 골반 0.60 → 0.52m, 상체 37.5 → 66°, 팔을 아래로 늘어뜨림, 머리 정면 보정.
- 8차(사용자 "아직 어색함" → 원인을 재서 고침):
  1. 앞무릎이 어깨보다 앞으로 나와 가슴에 붙음 → 발 디딤을 골반 뒤로 0.25m(`feet_back`), 무릎 바깥 27°(`knee_out`)
  2. 팔이 거의 안 움직임(손 11~14cm) → 반대쪽 발과 엇갈리는 팔 흔들기(±14°), 손 18~21cm
  3. 앞무릎이 안쪽으로 모여 안짱다리 → 무릎 안쪽 돌림 제거
  4. 상체가 몸 왼쪽으로 4~8cm 치우침(왼팔이 늘 허벅지에 닿던 원인) → 어깨 방향 보정 42.8 → 31°(치우침 1cm)
  5. 몸통·머리 굳음 → 골반 흔들림·어깨 비틀림 키움, 머리 흔들림 40% 남김
  6. 발이 떨어질 때 뒤로 14cm, 닿을 때 앞으로 25~38cm 튐(6·7차에도 있던 문제) → `fix_swing`: 공중 구간 궤적을 양 끝 속도가 디딤 속도와 같은 곡선으로 이음
- 게임 쪽: `CharacterProceduralPose`의 stealth 덧입힘 5개 값(22/0.10/14/22/14)이 새 클립 위에 겹쳐 상체 83°·골반 0.62m가 됐다 → 스크립트 기본값과 씬 7곳 모두 0. 이 값은 6차 클립에 맞춘 것이었으므로 다시 켜지 않는다.

### 6.2 지금 값 (게임 안 측정, 플레이 모드 + `ShadowProtocolPoseProbe`)
| 항목 | 웅크려 걷기 | 웅크린 대기 |
|---|---|---|
| 골반 높이 | 0.537m (0.523~0.549) | 0.540m |
| 상체 숙임(골반→목, 수직 기준) | 66.7° | 66.6° |
| 머리 시선 | +9.2° | +1.6° |
| 머리 꼭대기 | 0.91~0.94m | 0.89m |
| 팔–다리 파고듦 | 0/35프레임(최소 틈 0.28cm) | 0/63(최소 0.77cm) |
| 무릎 간격 | 52~61cm | 43cm |
| 속도 | 1.20m/s(`PlayerController.crouchSpeed` 1.20과 같음) | — |
| 발 | 세계 기준 뒤로 미끄러지는 순간 없음, 디딤 중 고정 | 고정 |

### 6.3 파일
| 무엇 | 위치 |
|---|---|
| 내보낸 동작(Unity로 가는 것) | `ArtSource/Characters/05_final_export/anims/female_agent@CrouchWalk.fbx`(25프레임) / `@CrouchIdle.fbx`(76) + `.claudehand.json`(revision, `natural_speed_mps` 1.2, `intended_pose`) |
| Unity 쪽 | `Assets/ShadowProtocol/Animations/Final/female_agent@Crouch*.fbx`(위 파일 복사본, .meta 설정 유지) |
| Blender 원본 | `ArtSource/Characters/02_blender_work/characters_final.blend`(동작 `female_agent@CrouchWalk/Idle`). 백업 `.pre_d7.bak`, `.pre_d8.bak` |
| 다시 만드는 스크립트·설정 | `ArtSource/Characters/02_blender_work/d7_crouch/` — `d8_try.py`(최종), `final9_CrouchWalk.json`(걷기 최종), `final8_CrouchIdle.json`(대기 최종), `*.pf.json`(팔 프레임별 값), `d7_render.py`(확인 렌더) |
| 확인 그림 | `ArtSource/Characters/03_renders_final/anims/female_agent_crouch_d8_walk.jpg`, `_d8_idle.jpg`. 게임 캡처 `Captures/d9_*.png`(웅크려 걷기), `d7_on_*/d7_off_*`(덧입힘 켬/끔 비교) |
| 상세 기록 | `ArtSource/BLENDER_PROGRESS.md`의 7차·8차 |

`ArtSource`는 git에 올라가지 않는다(.gitignore). 위 Blender 원본·스크립트는 이 PC에만 있으니 옮길 때는 폴더째 복사한다.

### 6.4 다시 만들기 / 고치기
```
cd ArtSource\Characters\02_blender_work
blender -b characters_final.blend --python d7_crouch\d8_try.py -- CrouchWalk d7_crouch\final9_CrouchWalk.json
blender -b characters_final.blend --python d7_crouch\d8_try.py -- CrouchIdle d7_crouch\final8_CrouchIdle.json
```
- json에 `"save": true, "export": true`가 있으면 동작을 .blend에 저장하고 FBX·json을 내보낸다(빼면 측정만). 결과는 `RESULT {...}` 한 줄(골반·상체·팔 겹침·무릎·발 속도 진단 포함).
- `d8_try.py`는 .blend 안 텍스트 블록 `helpers`를 실행 전에 고쳐 `feet_back`·`spine_roll` 설정을 추가한다(헬퍼 원본은 그대로).
- 주요 설정: `hips_z`(골반), `lean`(상체 — 원본 숙임 위에 더함, 약 0.56배로 반영), `knee_out`(무릎 바깥 각), `yaw.shoulders`(어깨 방향 = 상체 좌우 치우침 보정), `feet_back`(발 디딤 뒤로), `narrow`(발 간격), `life`(흔들림), `arm.swing_deg`(팔 엇갈림), `arm.abds`(팔 벌림 후보, 음수 = 안쪽), `head_keep`.
- 팔은 프레임마다 "다리 메시와 0.2cm 이상 떨어지고 손이 바닥 위 3cm 이상"인 가장 늘어진 각을 찾는다. `NOFIT` 줄이 나오면 그 프레임은 맞는 각이 없다는 뜻 → 무릎 위치(`knee_out`, `feet_back`)나 `abds` 후보를 바꾼다.
- 내보낸 뒤 Unity: FBX를 `Animations/Final`에 복사 → `AssetDatabase.ImportAsset(ForceUpdate)`. **`ShadowProtocol/Setup Animations` 메뉴는 가능하면 쓰지 않는다** — 컨트롤러를 지우고 다시 만들어 열린 씬의 Animator 참조가 끊긴다(쓴 뒤에는 씬을 디스크에서 다시 불러올 것. 씬 파일 자체는 멀쩡).

### 6.5 남은 일
1. 사용자가 게임에서 직접 움직여 보고 판단하는 단계(정지 캡처·수치로만 확인함). 야간 장면이라 캡처가 어둡다.
2. 작은 점: 발이 닿는 순간 발끝이 땅속 0.4~0.7cm, 팔–다리 최소 틈 0.28cm(파고듦 0), 게임 안 손 엇갈림 16~17cm(의도 18~21cm).
3. 웅크림 카메라: 머리 꼭대기가 0.9m로 낮아져 캐릭터가 화면 아래쪽에 작게 잡힌다. `ThirdPersonCamera`의 `crouchPivotHeight`(지금 1.05)를 낮출지 검토.
4. 경비 클립에도 플레이어처럼 기준 자세 문제(`MatchSkeleton`)가 있는지 확인 안 함.
5. 시작 표시판이 야드에서 밝은 파랑으로 튐(HDRP 전환 뒤).
6. 파쿠르(뛰어넘기·슬라이딩, `ParkourController`, `ShadowProtocolMixamoBake`)는 다른 세션이 만든 것으로 같은 커밋에 들어갔다. 이번 웅크림 작업에서는 검증하지 않았다.
7. (끝남 2026-11-26) `ad671f4`와 아래 6.6 작업을 `origin`(alslxhrl7-web/shadowprotocol)에 푸시.

## 6.6 2026-11-26 반영분 (플레이 확인 전)

감독 세션("Claude-hand 설치", fiveriver 폴더)이 `unity-shadowprotocol` 작업자로 6.5의 3·4·5를 진행했다. 도중에 Unity가 꺼지고 작업자들의 MCP 연결이 끊겨 **씬 다시 만들기 1회 뒤의 확인은 하지 못했다.**

| 항목 | 바꾼 것 | 측정 · 상태 |
|---|---|---|
| 6.5-4 경비 클립 기준 자세 | `Scripts/Editor/ShadowProtocolAnimBuilder.cs`: `MatchSkeleton`을 `Player`만이 아니라 `Heavy`·`Captain` Blender 클립에도 적용. `ConfigureImporters()`만 실행해 경비 FBX 12개 다시 가져옴(.meta 12개 바뀜) | 기준 자세 차 전 위팔 21~70°·손 13~81°·Run 발 134~139° → 후 12개 모두 0.00°. Blender 원본 대비 게임 자세 전 최대 18.9~26 cm → 후 평균 0.2 cm·최대 0.7~1.3 cm. **발 미끄러짐 수정 후 값은 못 잼**(수정 전: Yard 걷기 L0.08/R0.23, 달리기 L0.39/R0.95 · Center 걷기 L0.13/R0.24, 달리기 L0.41/R1.10 m/s, 발목 기준 접지 구간 최저 속도 평균) |
| 6.5-3 웅크림 카메라 | `Scripts/ThirdPersonCamera.cs` `crouchPivotHeight` 1.05 → **0.95** (씬 값도 0.95) | 웅크리면 카메라 거리가 0.62배라 화면 속 크기는 서 있을 때와 같음(0.28 대 0.285). 피벗이 머리(0.89 m)보다 높아 화면 2~3% 아래에 잡히던 것을 맞춤. 기본 줌 4 m 예상 가운데 0.354(서기 0.359). **실측·전환 튐·좁은 복도/문틀/환기구 벽 뚫림 검사 못 함**. 웅크림 9차가 오면 다시 볼 것 |
| 6.5-5 시작 표시판 파랑 | `Scripts/Editor/ShadowProtocolSceneBuilder.cs`: `Mat("StartPad", (0.12,0.28,0.52))` 발광 인자 제거 + `Mat()` 발광 없음 분기에서 `_EmissionColor`=검정·`EmissiveIsBlack`. `ShadowProtocolHDRP.cs`는 주석만 | 원인: 0.15 nits 발광이 밤 아스팔트(약 0.02 nits)보다 밝아 자동 노출에 판만 빛남. **현재 커밋된 `StartPad.mat`·씬은 마지막 수정 전에 만들어져 아직 흰색 0.15 nits** → `ShadowProtocol/Build Demo Scene`을 한 번 더 돌리고 `_EmissiveIntensity` 0 확인 필요. 비교 캡처 `Captures/cam65_p105_1_stand_idle.png`(시작 지점 (-35.5,0.04,-15), yaw 45°, pitch 15°, 줌 4.8 m) |
| 가림 컬링 로그 "0.0 KB" | 바꾸지 않음 | `Assets/Scenes/ShadowProtocol_Demo/OcclusionCullingData.asset`에 데이터 있음(렌더러 211). 빌더가 `Compute()` 직후 `StaticOcclusionCulling.umbraDataSize`를 찍어 0이 나오는 로그 문제로 추정. 드로우콜(6개 시점 합계 기준 4,679) 미측정 |
| 6.5-6 파쿠르 | — | 확인 못 함 |

- 씬 다시 만들기 때 애니메이터 컨트롤러 3개(`SP_GuardAnimator`·`SP_GuardCaptainAnimator`·`SP_PlayerAnimator`)도 빌더가 새로 만들었다. 씬도 그 뒤에 만들어져 참조는 이어져 있음(플레이 확인 전).
- 같은 날 다른 세션("ShadowProtocol 인계 작업 이어가기")이 웅크림 8차의 균형을 쟀다: 대기에서 무게중심이 발끝보다 16~22 cm 앞, 걷기 한 발 디딤 때 35~45 cm 앞, 엉덩관절 최대 153° → 사용자 결정 "목표대로 다시 만들기(9차)", 속도 1.20 유지. 9차는 아직 만들어지지 않았다(패치 스크립트 `make_d9.py`는 그 세션 임시 폴더에만 있고 미실행).
- 다음에 할 일: ① Build Demo Scene → StartPad 발광 0·캡처 비교 ② 경비 발 미끄러짐 수정 후 값 ③ 웅크림 카메라 실측·벽 뚫림 ④ 가림 컬링 로그·드로우콜 ⑤ 파쿠르 확인 ⑥ 웅크림 9차.

## 7. 2026-12-03 반영분: GHOST-7 주인공, 암살, 스토리

- **주인공 교체**: VARCO 3D 로봇 GHOST-7(리깅·애니메이션 포함). 메뉴 `ShadowProtocol/Import Ghost7 (VARCO)`(`Editor/ShadowProtocolGhost7.cs`)가 모델·클립(Run, CrouchWalk, Roll, JumpStab)을 Humanoid로 가져오고 HDRP 머티리얼(ORM→마스크)을 만든다. 클립이 있으면 빌더가 자동으로 로봇을 쓴다(`ShadowProtocolAnimBuilder.PlayerIsGhost7`). 키 1.80m.
  - 지금은 VARCO 원본(`ArtSource/Characters/ghost7/01_varco_source`)을 쓴다. §4 규칙대로 Blender 다듬기(`05_final_export`)가 끝나면 `SrcDir`과 파일 이름을 그쪽으로 바꾸고 다시 가져와야 한다. 작업자는 Fable 대신 Opus로 진행했다(사용자 승인).
  - 웅크려 서 있는 동작은 아직 기존 여성 클립을 리타깃해서 쓴다.
- **암살(어쌔신 크리드식)**: 로봇 클립 `jump_stab_land`를 쓴다. 타이밍은 `ParkourTiming.cs`의 `ShadowProtocolAssassinTiming`, 애니메이터 상태는 `AssassinGround`·`AssassinAir`.
  - 지상: 웅크려 등 뒤로 다가가 E. 58프레임부터 재생하며 0.55m까지 뛰어들고, 75프레임에 찌르면 경비가 쓰러진다.
  - 공중: 경비보다 1.2~7m 높고 수평 4.5m 안이면 E. 1.3m 솟구쳐 난간을 넘은 뒤 포물선으로 떨어진다. 궤적이 막히면 대상이 되지 않는다.
  - 둘 다 112프레임에 조작이 돌아온다. 카메라는 측면 우선이고, 연출 중에는 "Zz"를 숨긴다.
  - 시험: 플레이 모드에서 `ShadowProtocolAssassinProbe.Ground("Guard_West")`, `.Air("Guard_Center", new Vector3(4,3.25f,-9.9f), new Vector3(4,0.08f,-6.8f))`. 결과는 `Captures/p19_*`.
- **MCP 자동 재연결**: `Editor/McpBridgeWatchdog.cs`(메뉴 `ShadowProtocol/MCP 자동 재연결`).
- **스토리**: `STORY.md`. 숨겨진 보물(해월 금관) 회수, 로봇인 줄 알았던 주인공이 사람이었다는 반전, 15세이용가 표현 기준. 암살은 "전기 칼날로 기절"로 설정해 피 효과는 넣지 않는다. 게임 목표·브리핑 문구도 보물 기준으로 바꿨다.
- **오후 추가(2026-12-03)**:
  - Blender 다듬기 완료본으로 교체: `05_final_export`(키 1.80m, LOD0/1/2 = 19k/9.5k/3.8k 삼각형, 2K 텍스처). `ShadowProtocolGhost7.SrcDir`가 그 폴더를 본다. 원본 파일이 바뀌면 `.meta`에 남은 예전 뼈대 정보로 아바타가 깨져서, 가져오기 전에 비운다(`ResetHuman`). JumpStab·Roll은 첫 키가 2프레임이라 구간을 0~152, 0~62로 고정했다.
  - **등 뒤 암살 = 서서 찌르기(StandStab)**: VARCO 애니메이션 목록에 서서 찌르는 동작이 없어 Blender에서 키프레임으로 만들었다(`ArtSource/Characters/ghost7/02_blender_work/anim_stand_stab/make_stand_stab.py`, 최종 리그에 실행하면 `05_final_export/ghost7@StandStab.fbx`). FBX로 들여온 뼈의 끝점이 자식 관절을 가리키지 않아 Blender IK 대신 2관절 IK를 직접 푼다. 타이밍은 `ShadowProtocolStandStabTiming`(13프레임 찌름, 36프레임 복귀, 경비 중심 0.67m 뒤). 이 클립만 수평 이동·방향을 포즈에 굽는다.
  - **피 표현**: `BloodFx.cs`(재질 `Resources/SP_BloodDrop.mat`은 씬 빌더가 만든다), 설정 토글 「피 표현」(기본 켜짐). 기준은 STORY.md 「등급 기준」.
  - 설정 화면 토글의 체크 표시가 크기 음수로 안 보이던 버그를 고쳤다(Y축 반전 포함).
  - Blender 작업자 보고: 원본 Roll은 구르는 도중 몸이 바닥 아래로 들어가 그대로는 못 쓴다. 바이저 발광 맵은 없다.
- **서 있는 동작을 로봇 자기 동작으로(2026-12-03 저녁)**: 사용자 지적 "서서 움직일 때 팔이 벌어지고 다리가 안으로 굽음".
  - 원인: 대기·걷기는 예전 여성 요원 클립을 옮겨 썼고, 그 걷기의 고유 속도가 0.89 m/s라 게임 걷기 2.4 m/s에서 로봇 달리기(팔을 옆으로 크게 휘두름)가 30% 섞였다. 리타깃 자체(뼈 대응·근육 범위·T자세)는 정상이었다(`ShadowProtocolPoseMeasure`로 측정).
  - VARCO(공성계 플로우, 로봇 리그 노드 8dcc9070)에서 `walk_looping`, `standing_idle_1/2_looping`, `crouch_kneel_idle_looping`을 새로 뽑았고(애니메이션 0포인트), `02_blender_work/scripts/add_clips.py`로 Blender 작업자와 같은 방식(배율 1.803, 1프레임 당김)으로 최종 리그에 옮겨 `05_final_export/ghost7@Walk·Idle1·Idle2·CrouchKneelIdle.fbx`로 내보냈다.
  - 게임: 대기 = Idle1, 걷기 = Walk(고유 1.41 m/s), 웅크린 대기 = CrouchKneelIdle(한쪽 무릎 꿇기). 여성 요원 클립은 플레이어에서 더 쓰지 않는다(던지기 상체 레이어 제외).
  - 걷기 속도 2.4 → 2.0 m/s(`PlayerController.walkSpeed`), 걷는 중에는 걷기 클립만 1.42배속(`CharacterAnimDriver.walkNatural`). 달리기와 섞지 않는다.
  - 팔 벌림 상한(`CharacterProceduralPose.armSpreadMax` 26°, 웅크림 34°): 정면에서 본 위팔 각이 넘으면 넘는 만큼만 몸 쪽으로.
  - 자세 확인 도구: `ShadowProtocolPoseShot.Take(이름)`(플레이 중 앞·옆·뒤 캡처), `ShadowProtocolPoseMeasure.Measure/MeasureLive`(팔 벌림·무릎/발 간격). 캡처는 `Captures/p23~p25_*`.
- **저장소 규칙(2026-12-03)**: `ArtSource/`는 여전히 원본 파일(blend·fbx·png)을 git에 올리지 않지만, 다시 만들 수 있도록 그 안의 파이썬 스크립트(`*.py`)와 작업 기록(`*.md`)은 추적한다(`.gitignore`). GHOST-7 다듬기는 `ArtSource/Characters/ghost7/02_blender_work/scripts/`(build → export → verify → make_manifest, 추가 클립은 add_clips), 서서 찌르기는 `.../anim_stand_stab/make_stand_stab.py`.
- **사람처럼 조작 시험(2026-12-03 밤)**: `Editor/ShadowProtocolHumanProbe.cs`(19단계: 걷다 멈춤·걷다 웅크림·웅크려 옆걸음·일어나 걷기·달리다 급정지·뒤돌기·달리다 웅크림·원 그리며 걷기/달리기). 프레임마다 발 바닥 뚫음, 디딘 발 미끄러짐, 팔 벌어짐, 무릎 교차, 골반 높이 튐, 몸 방향 튐, 속도와 동작 불일치, 입력 있는데 멈춤을 기록한다. 사용: 플레이 모드에서 `ShadowProtocolHumanProbe.Run()` → `Report`.
  - 고친 것 1(`CharacterAnimDriver`, 플레이어만): 속도는 위치 변화를 부드럽게 한 값 대신 `PlanarVelocity`(지연 없음). 걸을 땐 걷기만, 달릴 땐 달리기만, 웅크리면 웅크려 걷기만 재생하고 보폭은 재생 배율(0.55~1.8)로 맞춤. 파라미터는 0.08초 감쇠. → 골반 튐 10프레임(최대 19cm)→0, 움직이는데 대기 동작 5→0.
  - 고친 것 2(`ShadowProtocolGhost7`): 달리기 클립 높이 기준을 "발 기준" → "원래 높이". 발 기준이면 디딜 때마다 발이 평균 11.5cm·최대 19.7cm 바닥을 파고들었다(`ShadowProtocolPoseMeasure.FootHeights`로 측정). → 발 바닥 뚫음 77프레임→0.
  - 남은 것: 출발 첫 0.2~0.3초와 방향 꺾기·원 그리기에서 디딘 발 미끄러짐(최대 4.5 m/s, 이전 18.6). 루트 모션을 쓰지 않는 구조의 일반적 수준이며, 더 줄이려면 발 고정 IK가 필요하다. 공중 암살 클립(JumpStab)은 누르는 동안 발이 8~12cm 낮다(연출 중).
  - 확인: OfficeTools 봇 미발각 완주(206초, 기절 1), 지상 암살 재확인, 콘솔 오류 없음. 캡처 `Captures/p26_*`.
- **발 고정 IK·경사로·속도 재측정(2026-12-03 밤 2차)**: 사용자 요청 "남은 문제도 해결".
  - 발 고정(`CharacterProceduralPose.FeetPass`): 클립에서 발이 바닥 근처(5cm)이고 느리면 그 자리·회전을 잠그고 2관절 IK로 붙든다. 클립이 발을 들거나(높이 7cm 또는 빠름), 0.45m 이상 벌어지거나, 몸이 40° 넘게 돌면 놓는다. 놓을 때 땅에 있으면 짧은 호로 옮겨 딛는다. 한 번 놓은 발은 다시 들렸다 내려와야 잠긴다(armed). 흔드는 발은 발목·발끝 모두 바닥에서 3cm 이상 띄운다.
  - 경사로: 발마다 아래로 광선을 쏴 그 땅에 맞추고(경비·자기 콜라이더 제외), 낮은 쪽 발만큼 골반을 내린다(최대 0.35m, SmoothDamp). 발바닥을 땅 기울기에 맞추고 발끝이 땅에 묻히지 않게 발목을 돌린다.
  - 고유 속도를 클립 평균 이동 대신 "디딘 발이 뒤로 가는 속도"로 잰다(`ShadowProtocolPoseMeasure.StanceSpeedValue`): 걷기 1.16, 달리기 4.83, 웅크려 걷기 1.43 m/s. 걷기 속도 2.0 → 1.7 m/s.
  - 모델을 CharacterController `skinWidth`(4cm)만큼 내려 둠(`ShadowProtocolSceneBuilder.AttachModel`): 그전엔 늘 4cm 떠 있었다.
  - 웅크림 값은 SmoothDamp(0.11초): 일어날 때 골반이 한 프레임 9cm 튀던 것 해결.
  - 측정(`ShadowProtocolHumanProbe`, 평지 19단계): 바닥 뚫음·팔 벌어짐·무릎 교차·골반 튐·발 뜸 0, 디딘 발 미끄러짐 46프레임(최대 3.4 m/s, 이전 236프레임·18.6 m/s — 주로 출발·급회전), 멈춘 뒤 2~3프레임 걷기 잔상 11회(파라미터 감쇠). 경사로(Ramp_W): 뚫음 147→0, 오르막 미끄러짐 12, 내리막 착지 시 발 끌림 56프레임(남은 문제).
  - 회귀: 지상·공중 암살, 뛰어넘기·슬라이드(`ShadowProtocolHumanProbe.Parkour()`), HallQuiet 봇 WON(235초, 발각 0), OfficeTools 봇 WON(206초, 발각 0, 기절 1).
  - 봇 예측 버그 수정(`ShadowProtocolBot.Predict`): 경비가 순찰 지점 대기를 끝내고 목적지를 바꾼 그 프레임엔 NavMeshAgent 경로가 아직 없어서, 예측이 "제자리에서 한 번 더 대기 후 반대로 이동"으로 봤다. 그 한 프레임만 "안전"이 나와 OfficeTools에서 사무동 감독관 앞으로 출발해 들켰다(2회 재현). 이제 경로가 없고 목적지가 0.4m보다 멀면 목적지까지 걷는 것으로 예측한다. `PathSafe`에는 플레이어 지연 여유 `LagSlack`을 넣었지만 1.5초면 HallQuiet에서 지나치게 조심해 후퇴만 반복하므로 기본 0이다.
- **남은 어색함 정리·AI 티 제거(2026-12-04)**: 사용자 요청 "남은 문제도 고쳐 어색함 없애고, AI 티 나는 부분은 Blender에서 만져라".
  - 발 고정(`CharacterProceduralPose.FeetPass`):
    - 몸 방향이 40° 넘게 돌았을 때나, 높이 없이 빠르기만으로 휘두를 때는 다른 발이 디뎌 있어야 놓는다(한 발씩 옮겨 딛기). 빠르기 규칙은 몸이 거의 멈췄을 때만 적용한다. 출발·멈춤에서 두 발이 함께 풀려 발끝이 쓸리거나 두 발이 뜨던 문제를 고쳤다.
    - 놓은 발이 따라잡는 동안 호를 그린다. 호 높이는 클립 기준이 아니라 바닥 기준이다(클립 발이 바닥보다 5cm 아래일 때 바닥 1cm로 쓸렸다).
    - 발이 바닥 높이까지 내려와 있으면 디딤 판정 속도 기준을 넉넉히 둔다(꺾을 때 고정되지 못하던 문제).
    - 땅 높이는 실제로 발을 놓을 자리에서 잰다(경사에서 돌아설 때 내리막 쪽 땅으로 맞춰 경사면에 묻힌 채 끌렸다).
  - `CharacterAnimDriver`: 멈춤 쪽으로 내려갈 때 감쇠를 0.03초로(웅크렸으면 0.07초) 줄였고, 웅크림 전환 시간은 0.11 → 0.15초.
  - 시험 도구: `ShadowProtocolHumanProbe.Ramp()`를 추가했다(시작은 `RampStart`, 방향 180°). 프레임 시간이 0.01초 미만인 프레임은 미끄러짐 측정에서 거른다(에디터 진행이 가끔 0.002초로 튐). 미끄러짐 기록에는 이동 거리와 dt를 남긴다.
  - 측정 결과:
    - 평지: 미끄러짐 8프레임(최대 1.8cm/프레임, 이전 46프레임·최대 6.8cm), 발 뜸 2, 멈추는 순간 걷기 동작 1~2프레임씩 7, 직각으로 꺾을 때 무릎 엇갈림 3(골반 폭 0.26배).
    - 경사로: 내리막 끌림 1프레임 2.9cm(이전 10프레임·최대 18cm), 골반 튐 0(이전 7).
    - 뛰어넘기·슬라이드: 미끄러짐 2프레임.
  - **GHOST-7 AI 티 제거(Blender, `ArtSource/Characters/ghost7/02_blender_work/refine_ai_parts.md`)**:
    - 녹은 갈퀴 손을 마디가 나뉜 하드서피스 로봇 손으로 교체했다(손 뼈에 rigid).
    - 팔뚝 세 곳의 가짜 글자를 발광 선·게이지로 바꿨다.
    - 녹은 등 장비는 배터리 팩(Spine2)으로, 허리 장치는 포드(Hips)로 교체했다.
    - 아틀라스의 청록 낙서 약 10만 텍셀을 지웠다.
    - 이전 결과물은 `05_final_export/_backup_20261204/`, 다듬기 전 작업본은 `ghost7_work_pre_refine.blend`에 있다(재실행 입력이니 지우지 말 것).
  - 발광: `ShadowProtocolGhost7.BuildEmissive`가 기본색의 청록만 뽑아 `ghost7_emissive.png`를 만들고 재질 발광으로 쓴다(`EmissiveNits` 6).
  - 남은 한계:
    - 새 부품은 rigid라 팔을 크게 들면 등 팩이, 깊이 웅크리면 허리 포드가 몸과 겹칠 수 있다.
    - 새 부품은 단색이라 몸통보다 매끈하다.
    - 가슴·팔 장갑판의 들쭉날쭉한 어두운 선과 목 칼라 뭉개짐은 아직 남아 있다.
  - **2차 다듬기(2026-12-04 새벽)**: 사용자 "이어서 다듬어".
    - 장갑판 들쭉날쭉한 균열·얼룩 약 4.8만 텍셀을 정리하고, 일정한 두께의 패널 선을 base color·normal·ORM에 함께 넣었다.
    - 목 칼라의 녹은 주름을 형상에서 폈다(639꼭짓점).
    - 등 팩 21×36cm → 10.5×20cm, 허리 포드 16×15cm → 8×9.8cm. 원래 장비 밑의 빈 구멍은 막으로 메웠다.
    - 새 부품은 몸통 장갑·슈트 텍스처를 재사용하고 모서리 마모를 넣었다.
    - LOD0 19,528 삼각형.
    - 렌더: `03_renders_final/ghost7_ai2_before/after(_poses).png`. 1차 결과 백업: `05_final_export/_backup_20261204b/`.
    - 남은 것: 가슴 판의 대각선 주름 몇 줄(메시 주름), 메운 막이 원래 근육보다 평평함(팩·포드에 가려 덜 띔).
  - **3차 다듬기(2026-12-04)**: 사용자 "남은 것도 해결".
    - 장갑판 대각선 주름: 대부분 노멀 맵 성분이었다. 판 안쪽 노멀의 고주파를 지웠고(63.6만 텍셀, 패널 선 홈은 유지), 메시는 820꼭짓점을 최대 3mm 폈다.
    - 등·엉덩이를 메운 막: 반대편(대칭) 몸 형상과 UV를 거울로 가져와 곡면과 무늬를 이었다. 허리 포드는 실제 허리 옆면에 붙였다.
    - LOD0 19,564. 렌더: `03_renders_final/ghost7_ai3_*`. 2차 백업: `05_final_export/_backup_20261204c/`.
    - 남은 것:
      - 후드 안감과 왼쪽 어깨가 만나는 곳의 작은 막 가장자리(그늘)
      - 등 가운데 아래의 세로 얼룩과 장갑판 가장자리의 찢긴 결(원본 화풍에 가까움)

## 8. 2026-12-08 플레이 시험 묶음·그래픽 다듬기

- **플레이 시험 묶음** `Editor/ShadowProtocolPlaytest.cs`: 봇 3경로(HallQuiet·OfficeTools·CatwalkProbe) · 사람처럼 조작 · 뛰어넘기 · 경사로 · 전투 3종 · 지상/공중 암살 11종을 시험마다 플레이 모드를 새로 열어 돌리고 결과·콘솔 오류/경고를 `Captures/playtest_report.txt`에 모은다. 메뉴 `ShadowProtocol/Test/Run Playtest Suite`, 명령줄 `Unity.exe -projectPath . -executeMethod ShadowProtocol.EditorTools.ShadowProtocolPlaytest.RunAll -playtest-exit [-playtest-only 암살]` (화면 있는 편집기, `-batchmode` 아님. 2026-12-09부터 `Tools/run_playtest.sh <이름> [거르기] [최대 초]`로 돌린다).
- 결과(1차): 봇 HallQuiet WON 235초·OfficeTools WON 206초(발각 0)·캣워크 적응 무전 확인, 전투 기본/선공 잠입 복귀 OK, 오류·예외 0.
- 고친 것: ① 공중 암살 착지 자리가 상자(Crate_E1) 안이라 조작 복귀 때 0.69m 튐 → `PlayerTools.AirLandingDir`가 착지 캡슐이 비는 방향(경비 중심으로 배치를 0/±30/±60/±90/±135/180° 돌림)을 고른다(튐 0). ② HDRP에서 효과 없는 `layerCullSpherical` 경고 제거.
- 남은 것: 경사로 내리막 출발·경사 정지 때 디딘 발 미끄러짐 3프레임 최대 6cm(12-04 기록 1프레임 2.9cm보다 늘어남), 전투 경비 2명은 막기 없이 공격만 하는 시험에서 짐(밸런스 확인 필요), 암살 끝 높이 4cm 한 프레임 내려앉음, 봇 실행 중 유니티 내부 JobTempAlloc 경고.
- 그래픽(Claude API 키 작업자 Opus 5.5가 작성, 검토 후 반영): 시작 표시판 색을 바랜 도료(0.13,0.17,0.24)로·남은 `_EmissionColor` 제거, 달빛 색을 `ShadowProtocolHDRP.MoonColor` 한 곳으로·0.9 lux·색 온도 끔, 하늘 지평선 0.040→0.068, SplitToning 아주 약하게. 반영은 `ShadowProtocol/HDRP/Apply To Open Scene`(씬 전체 다시 만들기 아님). 전후 그림 `Captures/gfx_20261208_*`. 자동 검증 PASS 164fps.

## 9. 2026-12-08 동작 검수·수정 (API 작업자 Opus 검수 + 직접 확인)
- 도구: `MotionAuditRecorder.cs`(에디터 전용, 매 프레임 휴머노이드 근육값·자세 튐·0.1초마다 앞/옆 사진) — Playtest `-playtest-audit`로 붙음 → `Captures/motion_audit/<시험>/`.
  `Editor/ShadowProtocolClipDump.cs`: 클립만 게임 모델에 입혀 뼈 위치 CSV(`Captures/clip_dump/`) — 클립 자체 문제인지 게임 보정 문제인지 가를 때.
- 고친 것(모두 `CharacterProceduralPose.cs` 중심):
  - 슬라이드: Mixamo Running Slide가 GHOST-7에서 상체가 오른쪽 옆으로 65° 쓰러지고 어깨선이 92°까지 비틀려 엎어진 것처럼 보임 → `UprightTorso`(옆 12°만, 뒤로 최대 42°)·`UntwistTorso`(비틀림 30°까지), `ParkourController.SlideClip`이 `slideUpright` 가중.
  - 웅크려 걷기 보폭: 클립이 한 걸음 약 0.95m 깊은 런지(뒷무릎 바닥 13cm) → 걷는 동안 발 앞뒤 거리 0.62배·골반 +6cm, `CharacterAnimDriver`가 `CrouchStrideNow`만큼 재생을 빠르게(한 걸음 약 0.6m·분당 120걸음).
  - 서서 걷기 팔: 팔꿈치 편 막대 팔 → `ApplyWalkArms`(흔들림 중심 앞 6°, 팔꿈치 14°+앞으로 올 때 더, 흔들림 0.8배).
  - 순간 이동(1m/프레임 넘음) 때 발 고정 즉시 초기화(배치 직후 다리를 옛 발자리로 뻗던 L자 자세), 머리 꺾임 상한 32°(피격 클립 목 채찍질 +1.6 → +0.8), 급제동 상체 버팀 9°, 다리 IK 무릎 방향을 다리가 펴질수록 몸 앞쪽으로 섞음.
  - `PlayerTools.AssassinRoutine`: 암살 진입을 Any State 0.05초 대신 크로스페이드(지상 0.2·공중 0.12초) — 자세 튐 지상 17→8, 공중 39→22프레임.
- 판정만(안 고침): 칼 런지 시작 허벅지 비틀림 한 프레임 1.9 변화는 무릎이 끝까지 펴질 때 근육값 분해가 비틀림을 허벅지↔정강이로 다시 나누는 계산 현상(사진상 무릎 돌아감 없음). 지상 암살 '순간 이동'은 기록 카메라가 캐릭터를 따라 돈 것(실제 1.27m를 슬로모션으로 접근).
- 위 시점 남은 것(뛰어넘기 다이빙, 막기 자세 없음, 피격 다리 곧음)은 3차에서 절차적 보정으로 고침(아래).
- **3차(2026-12-08, API 작업자 Opus 수정 + 직접 검토·Unity 재시험)**:
  - 뛰어넘기: 클립은 왼손 짚고 몸을 왼쪽으로 약 160° 돌며 넘는 회전 뛰어넘기라 골반→머리 선이 1.2초에 약 70°(머리부터 다이빙), 착지 57°(허리 접힘) 기울었다. `CharacterProceduralPose.ApplyVaultFix`(`ClampTorsoTilt`·`SpreadOverTorso`, `UpperChest` 뼈 추가)가 상체 기울기를 공중 `vaultMaxTilt` 40°, 착지 `vaultLandMaxTilt` 18° 안으로 세우고, 클립 0.6~1.2초 왼손을 상자 윗면 +3cm에 IK로 붙인다. `ParkourController.VaultClip`이 `vaultClipWeight/Time/Box`를 넣고 끝나면 0.15초에 걸쳐 뺀다. 재생 배율 0.9~1.25 → `ShadowProtocolParkourTiming.VaultRateMin/Max` 1.1~1.4(1.08~1.5초 → 0.96~1.23초, 애니메이터 `ParkourSpeed`·몸 이동 같은 배율).
  - 막기: Block 클립은 무릎 굽힌 자세지만 상체 레이어(다리 마스크)라 다리가 대기 자세였다. `ApplyCombatPose`가 `PlayerCombat.Blocking`일 때 0.1초에 걸쳐 골반 9cm 낮춤·3cm 뒤로(`LowerHipsKeepFeet`, 발은 IK로 제자리), 상체 8° 숙임·고개 듦, `BlockArms`로 왼손 턱 앞·칼 든 오른손 가슴 앞(`blockLeftHand/RightHand`, 목 기준).
  - 피격: `HitEnvelope`(0번 레이어 HitReact 시각, 0.1초 최대·0.5초 회복)로 골반 8cm 낮춤·6cm 뒤로, 뒤로 젖힌 상체 절반 되돌림(`UndoRecline`).
  - 재시험(뛰어넘기·전투 기본·전투 선공): 컴파일·예외 없음. 착지가 약 0.4초 빨라지고 수평 다이빙·착지 허리 접힘이 거의 선 자세로(전후 `Captures/motion_audit_before3` ↔ `motion_audit`). UpperChest 근육 최소 -2.16→-1.98, 머리 끄덕임 최대 1.20→0.79. 피격 정강이 펴짐 0.77→0.43(무릎 꺾임), 막기 0.83→0.39. 자세 튐 전투 선공 169→160, 뛰어넘기 구간은 다리 쪽이 늘었으나 같은 동작을 빨리 재생한 몫이고, 가장 큰 튐(착지 때 무릎이 펴지며 허벅지↔정강이 비틀림 분해)은 전에도 같은 자리에 있던 것.
  - 남은 것: 뛰어넘기 몸 회전(착지 때 거의 뒤를 봄)은 고치면 발이 상자를 뚫을 위험이 있어 그대로 — 클립 교체가 맞다. 막기 때 발 앞뒤 벌리기는 발 고정 IK와 겹쳐 안 넣음. 엄지·오른어깨 근육값이 늘 범위 밖(아바타 근육 범위 설정, 보기엔 정상).
- **4~10차(2026-12-08, "남은 문제 하나도 없을 때까지")**: 4~7차는 API 작업자(Opus) 수정, 7차 중 API 크레딧이 떨어져 8~10차는 직접 수정. 매 차수 Unity 시험 7개(`-playtest-audit`) 재시험.
  - 측정 추가(`MotionAuditRecorder.cs`): 뼈 튐(몸 기준 회전 8°/프레임·위치 4cm/프레임²)을 "보정이 만든 튐"(클립보다 4°·2cm 넘게 큼)과 "클립 자체 튐"으로 나눔, 뼈 튐 없는 "근육 분해" 튐 따로 셈. 보고 한 줄: `[동작 점검] 프레임 N, 가동 범위 넘음 …, 자세 튐 …, 뼈 튐 …`.
  - `CharacterProceduralPose.FinishPlayerPose` 순서: `ClampMuscles(body)` → `VaultHandPlant` → `PopFilter`(사건 기반 관성 블렌드) → `FeetPass`(발끝 고정·붙임/뗌 곡선·따라잡기 호·LegIK·경사 기울이기) → `SpillThighToPelvis` → `ClampMuscles(foot)` → `RepinFeet`(발 회전 필터 → 발 범위 → `LiftOutOfGround` → `PinToe`) → `FixMeasuredLimits`(GetHumanPose 실측 비틀림 보정) → `PopRecordFinal`.
  - 8차(직접): ① 놓는 발의 발끝 붙잡기를 놓기 첫 0.04초에만(`releasePinFade`) — 7차는 놓는 0.2초 내내 붙잡아 따라잡는 발이 바닥에 붙은 채 40~60cm 끌림(경사로 15cm/프레임). ② 실측 보정 각이 늘어날 땐 즉시, 줄어들 땐 SmoothDamp(`FollowFix`) — 7차 SmoothDamp 지연으로 범위 넘음 증가. ③ `PinToe`가 수평으로 옮긴 자리에서 발끝·뒤꿈치가 바닥 아래면 그만큼 올림 — 경사 웅크림 발 바닥 뚫음 원인(바닥 올림 뒤 0.5cm였던 발끝이 고정 자리(오르막 쪽)로 옮겨지며 5~7cm 묻힘). ④ `LiftOutOfGround`가 디딘 발이 뜨면 내림(`plantDownMax` 8cm) — 경사에서 일어설 때 고정된 두 발이 3~5cm 뜸. ⑤ 실측 보정 두 번째 풀기 되살림(`SolveChainStep`)과 두 번 합친 상한 `measuredFixMaxTotal` 80°(한 번 40°) — 7차부터 합친 상한 40°에 걸려 전투 Right Upper Leg Twist가 1.35에 남음.
  - 결과(6차 → 10차, 시험 7개): 가동 범위 넘음 조작 10→18, 뛰어넘기 14→18, 경사로 6→17, 전투 16→10·17→12, 공중 암살 13→13, 지상 0→0. 경사로 발 바닥 뚫음 37→0, 디딘 발 미끄러짐 조작 13→7(최악 1.37m/s)·경사로 5→8(최악 2.99, [내리막 걷기] 출발 F261 6cm 한 번)·뛰어넘기 1→0, 무릎 교차 4→0, 팔 벌어짐 2→0, 서 있는데 발이 뜸 조작 1프레임(0.03). 보정이 만든 뼈 튐 조작 149→189, 경사로 156→176, 뛰어넘기 78→85, 전투 140→121·155→135. 공격·막기·피격 동작 폭 유지.
  - 남은 것: 범위 넘음 대부분은 클립 자체(달리기 뒤로 뻗은 다리 Upper Leg Front-Back +1.1~1.2, 칼 런지 Left Lower Leg Stretch +1.09, 뛰어넘기 Right Forearm Twist −1.43, 공중 암살 Left Upper Leg Front-Back −1.19). 보정이 만든 뼈 튐은 발 고정 붙임·뗌과 범위 보정 순간에 남음(위치 2cm/프레임² 문턱 근처가 대부분). 걷기 시작 첫 걸음 발끝 미끄러짐 1회.
  - 자료: `Captures/playtest_report_r4~r10.txt`, `Captures/motion_audit_r4~r9/`(10차는 `motion_audit/`), 시험 로그 `Captures/playtest4~10.log`.
- **11~15차(2026-12-08, 직접 — API 키 잔액 부족 계속)**:
  - 실측 범위 보정(`SolveLimitChains`) 팔·다리 사슬에 세 번째 움직임 `k2`(손·발을 아래팔·정강이 축으로 돌림, 벌점 `limitEndRotCost` 1) — 끝 뼈 회전을 고정한 두 움직임으로는 발 비틀림·아래팔 비틀림을 못 풀었다. 3×3 정규방정식(`SolveChainStep`), 두 번째 풀기 최대 2번.
  - 손목 사슬이 Forearm Twist도 함께 봄(손목 보정이 손을 40°쯤 돌려 아래팔 비틀림을 다시 넘기던 것 — 뛰어넘기 F106~113 −1.39). 발목 사슬 추가(Foot Up-Down·Foot Twist, 손목과 같은 방식). 다리 사슬에 Upper Leg In-Out.
  - `FixKneeHyper`: 무릎이 뒤로 꺾임(칼 런지 Lower Leg Stretch +1.09)을 넘은 만큼 굽히고 허벅지를 돌려 발목 자리 유지. 끝까지 넘게 굽힘(−1.03)은 발 고정이 꺼졌을 때(뛰어넘기·암살)만 편다.
  - `SpillThighToPelvis`를 뛰어넘기·암살 중에도, 상한 `thighPelvisMax` 24°, 목표 `thighSpillLim` 0.93배(한 뼈 측정이 실측보다 덜 넘게 읽힘).
  - `LiftOutOfGround`: 휘두르는/따라잡는 발은 실제 발 아래 바닥 기준 최소 높이(`swingClearance` × 휘두름 세기) — 들기가 클립 발 아래 바닥 기준이라 따라잡는 자리에서 1cm까지 낮아져 출발 첫 걸음이 바닥 2cm 안으로 4~6cm/프레임 끌렸다. 멈춘 몸(0.3→0.05 m/s, 땅·발 고정 허용)에서 안 고정된 발도 뜨면 내림.
  - 결과(10차 → 15차, 시험 7개 합): 가동 범위 넘음 88 → 2(경사로 Left Upper Leg Front-Back +1.02 1프레임, 전투 선공 Right Arm Twist −1.07 1프레임), 디딘 발 미끄러짐 15 → 4(최악 1.09 m/s, 2.2cm/프레임), 서 있는데 발이 뜸 1 → 0, 바닥 뚫음·무릎 교차·팔 벌어짐 0 유지. 보정이 만든 뼈 튐 729 → 691(조작 177, 경사로 167, 뛰어넘기 88, 전투 114·125, 암살 8·12).
  - 남은 것: 보정이 만든 뼈 튐(발 고정 붙임·뗌 순간 다리 뼈, 전투 오른 위팔 비틀림 보정 — 줄이면 미끄러짐·범위 넘음이 되살아나는 맞교환), 작은 미끄러짐 4프레임, 뛰어넘기 몸 회전(클립 교체 필요).
  - 자료: `Captures/playtest_report_r11~r15.txt`, `Captures/motion_audit_r10~r14/`(15차는 `motion_audit/`), 로그 `Captures/playtest11~15.log`.
- **적 NPC(경비·대장) 손·동작 검수(2026-12-08, 직접 — API 키 잔액 부족)**:
  - 측정: `MotionAuditRecorder.AttachGuard` + Playtest `AuditGuards`(전투 → `Guard_Yard`, 지상 암살 → `Guard_West`, 공중 암살 → `Guard_Center`) — 보고서에 `[적 이름] [동작 점검] …` 줄, 경비는 오른손 가까이 사진(`f####_hand.png`)도.
  - 찾은 것: 경비·대장 모델(뼈 22개)에 손가락 뼈가 없어 손이 늘 쫙 편 채(싸움 자세·공격·쓰러짐 모두). 어깨 Front-Back −2.02·Down-Up −1.51(거의 모든 프레임), 발 비틀림 −1.31, 머리 Turn +1.45(둘러보기 더함)·Nod +1.20(피격).
  - 손가락 뼈: Blender로 `LeftHandThumb1`~`RightHandPinky3` 30개와 가중치를 넣음(형상 기반 — 손끝 윤곽선 봉우리, 해부학 비율 관절, 겹친 정점 묶기·가중치 다듬기). 대장은 손가락이 촘촘하고 새끼가 짧아 오른손 먼저 풀고 왼손 엄지·손끝을 오른손 거울 자리로 맞춤. 스크립트·계획은 `ArtSource/Characters/tools_guard_fingers/`(`dump.py` Blender로 메시·가중치 덤프 → `plan.py 덤프.json 계획.json 그림.png` → `blender -b --factory-startup -P apply_plan.py -- 원본.fbx 계획.json 새.fbx 렌더접두`, `spike.py` 손가락별 메시 늘어남, `cmp.py` 원본·새 FBX 구조 비교). 원본은 `ArtSource/Characters/05_final_export/_prefingers/`, 새 FBX는 `Assets/.../CharactersFinal/`과 `05_final_export/`에 같은 파일. 기존 뼈 머리 위치·방향, 정점 14980/14978개, 재질 그대로.
  - 아바타: `Editor/GuardFingerAvatar.cs`(메뉴 ShadowProtocol/Characters/Map Guard Fingers, 명령줄 `-executeMethod …GuardFingerAvatar.Run`) — 손가락 30개 연결·skeleton 다시 만듦, 유효성과 손가락 접기 검사 → `Captures/guard_finger_avatar.txt`(두 모델 유효, 접으면 손끝이 손바닥으로 2~8cm). 경비 클립(`heavyguard_v2@*.fbx`)엔 손가락 곡선이 없어 근육 0(곧게)으로 들어옴.
  - `CharacterProceduralPose.InitGuardRig`/`FinishGuardPose`(경비만, `AssistPose` 끝과 클립 재생 분기): `ClampMuscles(body)` → `ClampHeadTilt` → 머리·목 보정량 시간 거르기(`guardHeadCorrTime` 0.04초, 피격 머리 채찍질에서 상한이 걸리고 풀릴 때 12°/프레임 튐 방지) → `ClampMuscles(foot)` → 손가락 자세(평소 `guardRelaxed` 살짝 굽힘·소지로 갈수록 더, `GuardCombat.Engaged`면 0.2초에 `guardFist` 주먹, `IsKnockedOut`이면 0.4초에 `guardLimp`). 허벅지 골반 나눔·실측 보정은 발 고정 IK가 없는 경비라 안 넣음.
  - 결과(g1 → g3): 경비 가동 범위 넘음 전투 기본 478 → 127, 선공 328 → 57(남은 건 달리기 뒷다리 Right Upper Leg Front-Back +1.21 하나), 지상 암살 88 → 0, 공중 암살 128 → 0. 보정이 만든 뼈 튐 0 유지. 플레이어 결과·전투 진행 같음.
  - 남은 것: 경비 클립 자체 뼈 튐(공격·피격 전환), 허벅지 +1.21(클립), 암살 쓰러짐 HitFall이 날아가듯 쓰러짐(클립 교체 필요).
  - 자료: `Captures/playtest_report_g1~g3.txt`, `Captures/motion_audit_g1/`(수정 전), `motion_audit_g2/`(암살 포함 수정 뒤), 전투 최신은 `motion_audit/`.
- **기절체 끌기 모양(2026-12-08, 사용자 지적 "끌고 갈 때 조금 떨어져 있는 모양")**:
  - 전: 경비 루트를 플레이어 뒤 1.15m에 붙여 미끄러뜨리기만 해서 손과 몸이 떨어져 보이고, 앞으로 걸으며 끌었음.
  - 지금: 두 캐릭터가 같은 잡는 점(`dragHold`, `PlayerTools.UpdateDrag`가 정함: 플레이어 앞 `dragReach` 0.42m, 바닥 위 `dragHoldHeight` 0.6m)을 써서 실행 순서와 무관.
    - 플레이어(`PlayerTools.UpdateDrag` + `CharacterProceduralPose.ApplyDragPose`): 몸(골반) 쪽을 보며(`FaceDirection`, 끄는 동안 `dragTurnSpeed` 260°/s) 뒷걸음(`CharacterAnimDriver`가 끌며 뒤로 가면 `MoveScale` 음수 → 걷기 클립 거꾸로, 멈출 때도 `dragBack`으로 음수 유지·대기 전환은 평소 감쇠), 골반 낮추고 50° 숙여 두 손으로 옷깃 양쪽을 쥠. 경비 상체가 덜 들린 만큼 손이 목 높이까지 내려감(`dragGripDrop`).
    - 경비(`GuardDragLift`, `FinishGuardPose`의 범위 보정 뒤): 골반은 바닥, 상체를 잡는 점 쪽으로 듦 — 골반 60%(다리는 그대로 두어 고관절 굽힘) → 척추 45% → 가슴 45% → 윗가슴 35%(마디마다 남은 각도). 팔은 힘없이 몸 옆을 따라 끌림. 몸은 끈에 매달린 듯 플레이어 뒤를 따라 돌고(25/s), 목이 잡는 점에서 벗어난 만큼 끄는 방향으로만 몸 자리를 당김(`dragAdj`, 옆 성분을 쌓으면 몸이 옆으로 밀려 방향이 꼬였음 — 5차).
    - 발 고정(`FeetPass`, `dragging`일 때만): 거꾸로 재생한 걷기는 클립 발이 들리기 전 바닥을 낮게 쓸어, 디딘 다리가 다 펴진 뒤 놓으면 한꺼번에 접혔다.
      - 놓기 판정은 지난 프레임 최종 자세의 실제 무릎 각(`FootLock.lastKnee`, `RepinFeet`에서 잼)을 지난 변화만큼 앞으로 예측해 `dragReleaseKnee` 145°를 넘기 전에 놓는다. 펴짐 비율(클립 엉덩관절↔목표 거리, 옛 `dragReleaseExtend`)은 실제 무릎과 어긋나 160°에서야 걸렸고, 그 뒤 무릎이 펴짐 상한 166°에 부딪혀 멈췄다가 접혔다(정강이 9°/프레임, 16차).
      - 놓기 0.3초, 발끝 붙잡기 빼는 구간 `releasePinFadeDrag` 0.4.
      - 놓은 발 들기(`swingKs`): 끄는 중엔 0.1초에 올리고 0.12초에 내린다(평소 0.03/0.06초). 0.03초면 발이 8°/프레임 돌았다.
  - 순간 이동 처리(`FeetPass` 앞, 모든 캐릭터): 한 프레임 0.5m 넘게 옮겨지거나, 수평 15cm 넘게 지난 프레임 속도의 3배+2.5m/s보다 빠르게 옮겨지면 고정점·지난 발 자리를 몸이 옮겨진 만큼(위치·회전) 같이 옮긴다. 고정을 비우면 붙잡혀 있던 다리가 한 프레임에 클립 자세로 튀었다(시험 재배치 F31 허벅지 88°/프레임 → 13°). 속도로 재야 프레임이 멈칫한 긴 dt를 순간 이동으로 오인하지 않고, 수평만 봐야 계단을 오르는 높이 변화를 오인하지 않는다.
  - 해 보고 되돌린 것: 끄는 중 가속·제동 배율 0.35(튐 3 → 5), 멈출 때 재생 배율 0.55 유지·속도 파라미터에 맞춰 잇기(멈춤 튐 그대로, 다른 튐 1~3개 생김).
  - 지상 암살 끝 한 프레임 다리 튐: 클립 암살(`AssassinRoutine`)이 컨트롤러를 끈 채 목적지(경비 루트 = 길찾기 높이, 바닥보다 4cm 위)로 옮겨 떠 있다가 끝나며 떨어졌음 → 목적지 높이를 출발점과 바닥 높이 차만큼만(`FloorY`). 시험(`ShadowProtocolAssassinProbe`)도 경비 뒤로 순간이동한 뒤 바닥에 붙임.
  - 시험: Playtest `-playtest-only "끌기"`(`ShadowProtocolAssassinProbe.GroundDrag("Guard_West")`: 지상 암살 → 잡기 → 뒷걸음 → 70° 돌며 끌기 → 내려놓기). 6프레임마다 손 가운데↔경비 목 거리·높이·뒷걸음·정면 각도 기록.
  - 결과(d4 → d14): 걷는 동안 손↔목 15~20cm → 6~12cm, 내내 뒷걸음·몸 쪽을 봄(0~1°), 경비 가동 범위 넘음 187~208프레임 → 0, 플레이어 뼈 튐 22 → 13프레임(보정이 만든 튐 17 → 8, 그중 5는 시험 순간이동), 끌기 구간 보정 튐은 작은 것 3개(정강이 9°/프레임, 발 8°/프레임, 멈춤 정강이 8.6cm/프레임²). 지상 암살 시험 보정 튐 8 → 5.
  - 남은 튐 고치기(d15 → d21): 끌기 구간 보정 튐 3 → 1. 플레이어 뼈 튐 15 → 11프레임(보정 10 → 4). 남은 4개 중 3개는 시험이 제압 직전 같은 프레임에 플레이어를 옮기는 곳(F31·32)과 프레임 시간 0.255초 멈칫(F34). 1개는 끌다 멈추는 순간 정강이 8.6cm/프레임²인데, 클립 자체(걷기→대기 전환)가 5.6cm로 이미 기준을 넘는다.
    - 같은 실행(`playtest_report_d21.txt`): 경사로 10/10 단계, 뼈 튐 168(fd 183). 사람처럼 19/19 단계, 뼈 튐 194(fd 223). 지상 암살 보정 튐 3(fd 5). 공중 암살은 같음.
    - 경사로 범위 넘음은 4프레임(r15 1, fd 4, d20 2): 오르막 달리기 끝·내리막으로 돌 때(t=10.1~10.4) 허벅지 앞뒤 +1.09~1.10. dt가 0.005~0.01초로 짧은 프레임이고 이번 수정과 무관하며, 실행마다 흔들린다.
    - 전체 시험(`playtest_report_fe.txt`, fd 대비): 봇 HallQuiet·OfficeTools WON(발각 0), 캣워크 18/18, 사람처럼 19/19, 뛰어넘기 6/6, 경사로 10/10. 경사로 범위 넘음 4 → 1, 뼈 튐은 HallQuiet 774 → 754, 사람처럼 223 → 209, 경사로 183 → 171, 전투 3종은 같음(±1).
  - 제압 시작 튐 고치기(d25 → d32, 전체 `playtest_report_ff.txt`): 지상 암살 뼈 튐 10 → 5프레임(보정 3 → 0), 끌기 11 → 6(보정 4 → 1), 공중 암살 21 → 20(보정 12 그대로).
    - F31 오른발 16°: 제압 전 발 처리가 오른발을 72° 고쳐 두었는데, 사건 순간 관성 블렌드가 다리를 직전 최종 자세로 돌린 뒤 발 처리가 다시 IK를 걸어 어긋났다 → 발 고정이 꺼지는 사건은 다리 블렌드를 발 처리 뒤에(`PopFilterLate`).
    - F32~F34 몸통·손 10~20cm/프레임²: 추적해 보니 원인은 클립 쪽 골반이 크로스페이드 비율보다 3배 빨리 솟는 것. 암살이 시작되면 입력이 꺼져 웅크림이 풀리는데, 나가는 이동 상태(웅크려 걷기 블렌드)도 같이 일어서고 끌려가는 몸 이동으로 Speed가 0→0.3 올랐다.
      → `CharacterAnimDriver.HoldCrouchUntil`: 크로스페이드가 끝날 때까지 Crouch·Speed·MoveScale을 붙잡는다.
      → 웅크린 채 시작하면 지상 크로스페이드 0.2 → 0.4초(`PlayerTools.groundAssassinCrouchFade`).
      → 지상은 처음 0.12초 동안 애니메이터 속도 0.15→1(`assassinEaseIn`, 직선 크로스페이드가 첫 프레임부터 골반을 초속 1.5m로 올리지 않게). 찌르는 프레임이 약 0.05초 늦다.
      → 지상 암살 클립(`pose.clipTakedown`)은 발 고정을 0.5초에 놓는다(`lockReleaseClip`, 웅크린 다리를 0.12초에 놓으면 초당 600°로 펴졌다).
    - 해 보고 되돌린 것: 골반 위치 가속 상한 추종(골반 튐은 없어졌지만 왼손 22~32cm, 공중 암살 보정 12 → 16), 시작 지점을 앞당겨 늦어진 시간 메우기·공중 암살에도 시작 가속(공중 뼈 튐 20 → 46), 다리 블렌드만 0.35초(효과 없음).
    - 남은 것: 끌다 멈출 때 정강이 8.4cm/프레임²(F276, 클립 자체 5.6cm). 공중 암살 보정 12(21차부터 같음).
    - F34 프레임 시간 0.255초: 기록 도구(`MotionAuditRecorder`)가 dt 0.005초 미만 프레임을 건너뛰어, 슬로 모션 0.35배 동안 프레임이 빠지며 생기는 빈칸이다. 동작 문제가 아니며, 고치려면 기록 도구를 바꿔야 한다(측정 기준이라 손대지 않음).
    - 전체 시험(ff, fe 대비): 봇 HallQuiet·OfficeTools WON(발각 0), 캣워크 18/18, 사람처럼 19/19, 뛰어넘기 6/6, 경사로 10/10. 뼈 튐 HallQuiet 754 → 765, OfficeTools 548 → 539, 사람처럼 209 → 220, 경사로 171 → 190(이번 수정은 암살·발 고정이 꺼지는 사건에서만 작동해 닿지 않는 경로 — 실행마다 흔들림, 이전 168~183), 전투 3종 같음(±1).
  - 전체 시험(`playtest_report_fd.txt`): 봇 2개 WON(발각 0), 사람처럼 조작 단계 모두 완료, 전투·공중 암살 같음. 경사로 범위 넘음 1 → 4(허벅지 Front-Back +1.02 → +1.06)·사람처럼 뼈 튐 210 → 223은 이번 수정이 닿지 않는 경로(끄는 중·암살 중에만 작동)라 실행마다의 프레임 흔들림으로 봄.
  - 자료: `Captures/playtest_report_d1~d32.txt`, `playtest_report_fd.txt`·`fe`·`ff`(전체), 사진 `Captures/motion_audit/기절체_끌기/`(경비 `기절체_끌기_경비_Guard_West/`).
- **아무 난간·장애물에서 Space로 파쿠르(2026-12-08, 사용자 지시 "아무 난관에서 스페이스 누르면 파쿠르")**:
  - `ParkourController`:
    - 멈춰 서 있어도 바라보는 쪽 장애물을 찾고, Space(`TryAction`)로 넘는다. 전에는 속도 0.7m/s 넘게 움직일 때만 찾았다. 안내 문구도 서 있을 때 뜬다.
    - 윗면 찾기: 맞은 자리 뒤 `TopProbe`(2~28cm) 여러 곳을 내려 쏴, 넘을 수 있는 높이 안에서 가장 높은 면을 고른다. 6cm 얇은 난간은 12cm 한 곳만 쏘면 너머 바닥에 맞아 못 넘었다.
    - 난간 너머가 낭떠러지(`dropMinHeight` 0.6m 넘게 낮고 `maxDropHeight` 4.5m 이하)면 "[Space] 넘어 내려가기"다. 착지점 바닥을 다시 찾고, 떨어지는 기둥이 비었는지 본다. 달리기 자동 넘기는 낭떠러지에서 하지 않고 Space로만 한다.
    - 낙하(`VaultClip` drop): 최고점 뒤 클립 재생을 실제 낙하 시간(`sqrt(2h/g)`)에 맞춰 늦춘다. 그래서 클립 골반이 내려오는 프레임 = 바닥에 닿는 순간이 된다. 높이는 중력으로 떨어지고, 착지 소음은 ×1.6이다.
  - `CharacterProceduralPose`:
    - 낭떠러지 넘기에서 손 짚기를 최고점 뒤 0.18초에 시간으로 뗀다(`vaultDropFrom`). 거리로 떼면 떨어지는 동안 왼팔이 84° 꺾였다.
    - `UnspinVault` 골반 76°/프레임(모든 뛰어넘기에 있던 결함): 몸 방향 추정이 ±180°를 넘으며 뒤집혔다. 각도를 이어 붙여(`vaultYaw`) 재고, 돌릴 양을 `DeltaAngle`로 접어 12.9~16°가 됐다.
    - 뛰어넘기 착지 직전 왼발 141~158cm/프레임²(모든 뛰어넘기에 있던 결함): 고정이 꺼진 동안 발 아래 광선이 옆 상자 윗면을 바닥으로 잡아, 발을 50cm 넘게 끌어올렸다. 그래서 고정이 꺼진 동안 25cm 넘게 높은 바닥은 옆 턱으로 보고 올리지 않는다. 결과는 26cm이고, 정강이 회전 96°→32°, 발 회전 133°→33°다.
  - 시험: Playtest `-playtest-only "뛰어넘기,난간"`.
    - `제자리 뛰어넘기`(`StandVault`): z 7.1에 멈춰 서서 Space → z 10.5에 착지.
    - `난간 넘어 내려가기`(`RailDrop`): 캣워크 북쪽 난간 앞 (-6, 3.25, -9.85)에서 Space → 3.2m 아래 (-6, -8.2)에 착지 → 걸어 나가기.
  - 결과(전체 `playtest_report_full7.txt`, ff 대비):
    - 봇 HallQuiet·OfficeTools WON(발각 0), 캣워크 18/18, 사람처럼 19/19, 뛰어넘기 6/6, 제자리 3/3, 난간 4/4, 경사로 10/10.
    - 뼈 튐: 뛰어넘기 105 → 101, 제자리 51, 난간 60(가동 범위 넘음 0), 사람처럼 220 → 210, HallQuiet 765 → 758, OfficeTools 539 → 559(범위 넘음 1프레임: 허벅지 앞뒤 +1.03, 경사로처럼 실행마다 흔들리는 종류), 경사로 190 → 192. 전투·암살·끌기는 같다.
  - 자료: `Captures/playtest_report_p1~p6.txt`, 사진 `Captures/motion_audit/제자리_뛰어넘기/`, `난간_넘어_내려가기/`.
- **손대지 않았던 것 마저 고치기(2026-12-09, 사용자 지시 "이전 작업에 손 안 댄 것도 고쳐")**:
  - **기록 도구 빈칸(F34)**: `MotionAuditRecorder`가 `Time.deltaTime < 0.005`인 프레임을 모두 건너뛰었다. 원래 뜻은 "시간이 멈춘 프레임(0) 건너뛰기"였다.
    - 그래서 암살 슬로 모션(시간 배율 0.25 밑) 동안 약 50프레임(게임 시간 0.255초)이 빠졌고, 그 움직임이 한 프레임에 몰려 튐으로 잡혔다.
    - 지금은 `deltaTime <= 1e-5`만 건너뛴다. 시각은 `Time.timeAsDouble`로 뺀다(짧은 프레임에서 float 정밀도 오차를 막으려고).
    - 근육 2차 차분도 뼈 튐과 같이 프레임 길이로 환산한다(`((m−p1)/dA − (p1−p2)/dB) × RefDt`). 프레임이 0.02초로 고르면 예전 값과 똑같다.
    - 문턱값(`LimitOver`·`PopD2`·`BoneRotPop`·`BonePosPop`)은 그대로다. 사용자 허락을 받고 바꿨다.
    - 영향: 슬로 모션·짧은 프레임이 이제 기록된다. 지상 암살은 105 → 204프레임, 공중 암살은 133 → 232프레임, 경사로는 554 → 632프레임이다.
  - **기록을 고치자 드러난 공중 암살 이륙 다리 튐**(전에는 빠진 프레임 안에 숨어 있었음):
    - ① 무릎 26°/프레임: 캣워크에서 뛰어오르며 발이 난간 옆 구조물 위를 지나는 순간, 발 아래 바닥이 3.20 → 3.65m로 바뀌었다. 그러자 풀리는 발의 바닥 쪽 섞기(pk)와 바닥 아래 발 올리기가 한 프레임에 24cm 뛰었다.
      → 고정이 꺼진 동안 바닥이 높아질 때는 발마다 `groundFollowSpeed`(1.5m/s) 이하로만 따라간다(`FootLock.groundS`). 낮아질 때는 바로 따라간다(난간 너머로 떨어질 때 뒤처진 바닥이 발을 끌어올리지 않게).
    - 옆 턱 판정(파쿠르 작업의 뛰어넘기 착지 왼발 141cm)도 같은 자리로 옮겼다: 발 아래 바닥이 몸 아래 바닥(`gBody`)보다 25cm 넘게 높고 발이 그 면보다 25cm 넘게 아래면, 몸 아래 바닥을 쓴다. 처음엔 "25cm 넘게 아래"만 봐서, 평평한 바닥에서도 꺼질 수 있었다.
    - ② 정강이 216°/프레임: 몸은 초속 12m로 솟구치는데(궤적 0.6초에 1.3m) 발 고정은 시간(0.12초) 기준으로 놓는다. 그래서 끌리는 발 목표가 다리 길이 밖으로 나가 다리가 다 펴졌다가, 다시 닿는 거리에 들어오는 순간 무릎이 급히 접혔다(다 펴진 다리 근처 IK는 거리 조금에 무릎이 크게 바뀐다).
      → 고정이 꺼진 채 풀리는 발의 목표를 다리 길이의 `releaseReach`(95%) 안으로 당기되, 상한 `releaseSoft`(8cm) 앞부터 지수로 눌러 속도가 이어지게 했다(클립 다리가 더 펴져 있으면 그만큼까지).
    - 해 보고 되돌린 것:
      - 디뎠던 바닥 높이로 섞기: 새 튐이 생김.
      - IK 상한만 부드럽게: 효과 없음.
      - 몸 이동 거리로 놓기(0.15·0.4m, SmoothStep, 사건 프레임 빼기): 이륙 첫 프레임에 몸이 30cm 옮겨져, 한 번에 풀면 시작이 튀고 늦게 풀면 다시 펴졌다 접힘.
    - 결과: 이륙 뒤 다리 튐 최대가 216°/프레임 → 12.8°/프레임이 됐다. 보정 튐 프레임 수는 25로, 남은 것은 기준을 조금 넘는 작은 것들이다. 뛰어넘기 보정 튐 83 → 75, 제자리 45 → 35, 난간 53 → 47.
  - **끌다 멈출 때 정강이(F276, 지금 F375)**: 클립 자체의 걷기→대기 전환에서 발이 방향을 뒤집으며 초속 3m로 움직였다(클립 5.6cm, 최종 8.4cm).
    - 끄는 중 멈춤 감쇠를 0.08 → `dragStopDamp` 0.16초로 늘렸다. 결과는 4.5cm(클립 3.0)로, 클립 자체 튐으로 내려왔다.
    - 대신 발을 디딜 때 기준을 겨우 넘는 보정 튐 2개(4.2cm, 8.1°/프레임)가 생겨, 보정 튐 1 → 2가 됐다. 0.12초와 0.2초도 시험했는데 둘 다 더 나빴다.
    - 멈출 때 재생 배율을 유지하는 방법도 시험했지만 결과가 같아 되돌렸다.
  - 전체 시험(`playtest_report_full8.txt`, full7 대비):
    - 봇 HallQuiet·OfficeTools WON(발각 0), 캣워크 18/18, 사람처럼 19/19, 뛰어넘기 6/6, 제자리 3/3, 난간 4/4, 경사로 10/10.
    - OfficeTools 범위 넘음 1 → 0.
    - 경사로 범위 넘음 1 → 9: 늘어난 것은 프레임 길이 0.002초 프레임(t=10.37~10.38)이다. 전에는 건너뛰던 프레임으로, 같은 기존 현상(허벅지 앞뒤 +1.06~1.10)이 더 많은 프레임에서 보이는 것이다.
    - 전투·지상 암살은 같다.
- **시험 실행 오류 분석(2026-12-09, 사용자 지시 "에러 메시지 분석하고 해결하고 왜 생겼는지 적어놔")**:
  - ① **Unity가 1시간 멈춤**(로그 마지막 줄 `Reloading assemblies after forced synchronous recompile.` / `Begin MonoManager ReloadAssembly`):
    - 왜: Unity를 띄운 직후 별도 가져오기 프로세스(AssetImportWorker)가 검색 색인(`UnityEditor.QuickSearchModule` 가져오기, 로그의 `[Worker0] Imported GUID … ASIAI`)을 만드는 중이었다. 시험이 그 사이 플레이 모드에 들어가 스크립트를 다시 불러오다가 둘이 서로 막혔다.
    - 시험 코드는 `isCompiling`·`isUpdating`만 기다리는데, 이 가져오기는 별도 프로세스라 거기에 잡히지 않는다. 정상 실행(r2)도 같은 가져오기가 있었지만 다시 불러오기 전에 끝났다(경합이라 가끔 난다).
    - 그런데도 1시간을 버린 까닭: 시험을 시간 제한 없이 띄우고 "오래 걸리는 것"으로만 여겨 로그를 보지 않았다.
    - 해결: `ShadowProtocolPlaytest.RunAll`이 처음 플레이 모드에 들어가기 전에 `StartQuiet`(15초)를 기다린다. 실행은 `Tools/run_playtest.sh`로 해서, 로그가 240초 늘지 않으면 끈다.
  - ② **컴파일 오류 `error CS0136: A local or parameter named 'dT' cannot be declared in this scope`**:
    - 왜: `FeetPass` 안에 이미 `Vector3 dT`(발 수평 이동)가 있는데, 같은 범위에 `float dT`를 새로 선언했다. → `dTg`로 바꿨다.
    - 그 뒤 10분 넘게 기다린 까닭: 시험은 `-batchmode` 없이 Unity 창을 띄우므로(플레이 모드 필요), 컴파일 오류가 나면 Unity가 끝나지 않고 오류 상태로 기다린다.
    - 해결: `Tools/run_playtest.sh`가 로그에서 `error CS`를 보면 바로 끄고 오류 줄을 보여 준다. 일부러 오류 파일을 넣어 확인했다(몇 초 만에 끔).
  - ③ **`An error occurred while resolving packages: com.claudehand.tools: The file [...claude-hand\unity\com.claudehand.tools\package.json] cannot be found`**:
    - 왜: `Packages/manifest.json`이 다른 PC 경로의 패키지(`file:../../../claude-hand/...`)를 가리키는데, 이 PC엔 그 폴더가 없다.
    - 그래서 시험마다 이 줄을 빼고 끝나면 `git checkout -- Packages`로 되돌린다. 그런데 한 번은 앞의 파이썬 코드 수정이 `AssertionError`(바꿀 문자열이 원본과 달랐음: `: -1f, !lockAllowed)`를 `, -1f, !lockAllowed)`로 찾음)로 멈춰, 패키지 빼기까지 건너뛴 채 Unity가 떴다. 그러자 패키지 오류 상태로 기다렸다.
    - 해결: `Tools/run_playtest.sh`는 패키지를 빼지 못하면 Unity를 띄우지 않는다. 로그에 패키지 오류가 보여도 바로 끈다. 근본 해결(2026-12-09 사용자 "다 해결해봐"): manifest·lock에서 이 줄을 뺐다. claude-hand가 있는 PC는 `powershell -ExecutionPolicy Bypass -File Tools/link_claudehand.ps1`로 `Packages/com.claudehand.tools`를 claude-hand 폴더에 정션으로 연결한다(Unity가 Packages 아래 폴더를 내장 패키지로 읽음, `.gitignore`에 있어 저장소엔 안 올라감). 이제 run_playtest.sh는 manifest를 고치지 않고 `file:` 경로가 다 있는지만 본다.
  - ④ **`Assets/_Recovery/0.unity`(장면 백업)가 생김**:
    - 왜: 멈춘 Unity를 강제로 끄면 Unity가 장면 복구 파일을 남긴다(시험용 장면).
    - 해결: 백업은 작업 임시 폴더로 옮겼다. `Tools/run_playtest.sh`는 끌 때 지운다.
  - ⑤ 시험 끝 경고 `JobTempAlloc has allocations that are more than the maximum lifespan` / `There are remaining Allocations on the JobTempAlloc`:
    - 왜: Unity 내부(렌더·작업 시스템)가 종료할 때 내는 경고다. 우리 코드에서 나는 것이 아니고, 이전 실행에도 늘 있었다. 시험 결과와 무관하다.
  - 실행법: `Tools/run_playtest.sh <이름> [거르기] [최대 초]`(Git Bash). 예: `Tools/run_playtest.sh full9 "" 1800`.
  - 자료: `Captures/playtest_report_r1~r28.txt`, `playtest_report_full8.txt`, 로그 `Captures/playtest_r1.log`(①), `playtest_r22.log`(②), `playtest_r15.log`(③).
- **남은 세 가지 해결(2026-12-09, 사용자 "다 해결해봐")**: 모두 `CharacterProceduralPose.cs`.
  - ① **경사로 허벅지 범위 넘음 9 → 0** (`SpillThighToPelvis`):
    - 왜: 두 허벅지는 거의 같은 축이라 골반을 돌리면 한쪽은 줄고 다른 쪽은 는다. 예전엔 더 넘은 쪽만 맞춰, 오르막 달리기처럼 다리가 앞뒤로 크게 벌어지면 반대쪽을 넘겼다.
    - 고침: 두 허벅지가 모두 범위 안에 드는 골반 각 구간을 구해 0에 가장 가까운 값을 쓴다. 구간이 없으면 가운데 값을 쓴다. 남은 몫은 발이 붙잡혀 있지 않은 다리만 허벅지를 직접 돌린다(고정 가중치만큼 남김). 발 고정이 꺼진 동안에는 `RepinFeet` 뒤에 한 번 더 부른다(바닥에서 발을 올리면 허벅지가 다시 넘었다).
  - ② **공중 암살 보정 튐 25 → 15~16** (뼈 튐 31 → 23~24):
    - F32 몸 전체 튐 9.8cm: 클립이 도약 중간(48프레임)부터 재생돼 골반이 몸 기준 초속 4~5m로 솟는데, 직전엔 서 있었다. → 관성 블렌드가 위치뿐 아니라 **속도도 잇는다**(`popMatchVel`): 사건 다음 프레임에 "직전 속도 − 클립 속도"를 재고 g(t) = t·(1 − t/T)²로 더했다 뺀다. 상한 `popMatchMaxLin` 6m/s, `popMatchMaxAng` 1500°/s. 이때 팔꿈치가 넘어서 속도 블렌드 중에는 `ClampMuscles(bodyLimits)`를 다시 건다.
    - F38~52 정강이 흔들림: 클립이 몸을 빠르게 옮길 때(`releaseCarrySpeed` 3m/s 초과) 고정점을 몸과 같이 옮기고 바닥 맞춤(plantK)을 바로 뺀다.
    - 착지 F144~145 골반 12°·허벅지 27.8°: 바닥 아래 발을 한 프레임에 들어 올려 허벅지가 12.7° 꺾였다. → 발 고정이 꺼진 동안 올리는 양을 SmoothDamp(`releaseLiftSmooth` 0.04초, 내릴 때는 바로)로. 골반 튐 사라짐, 허벅지 16.6°.
    - **늦게 잡는 다리에는 속도를 잇지 않는다**(`popMatchLateLegs` = false): 전체 시험(full9)에서 뛰어넘기 슬라이드 시작에 Right Upper Leg Front-Back +1.32(3프레임), 제자리 뛰어넘기 Left Lower Leg Stretch +1.03이 새로 생겼다. 발 고정이 꺼진 사건의 다리는 `PopFilterLate`(모든 한계 보정 뒤)에서 더해져서, 달리던 허벅지 각속도가 그대로 이어졌다. 속도 맞춤을 끄면 둘 다 0이 되는 것으로 확인했다. 다리 속도만 빼자 둘 다 0, 공중 암살 개선은 유지됐다(`playtest_report_legfix1.txt`).
    - 남은 공중 암살 보정 튐: F141 RightFoot 21°, F146~149 팔(클립도 11~13° 튐), F157~158 다리 위치(원인 미조사), F211~212 끝 사건 LeftLowerLeg 23.8°(클립 13.7°).
  - ③ manifest claudehand: 위 ③ 참고(커밋 4f53f14).
  - 전체 시험 full9(위 수정 전 다리 속도 포함) 대비 full8: 경사로 범위 넘음 9 → 0, 공중 암살 31/25 → 23/15, 나머지는 실행마다 흔들리는 폭(봇 HallQuiet 뼈 튐 767 → 781 등) 안. 전투 선공 Right Arm Twist −1.07 한 프레임(F84)은 속도 맞춤을 끈 실행에서도 나와 이번 수정과 무관하다(남은 것).

## 10. 2026-12-09 공모전급 다듬기 (사용자 "시스템이나 그래픽 요소로 우선 공모전 1등 급으로, 재미 검증은 그다음")

- **현황 점검**(빌드 `-autotest-shots`, `Captures/gfx_base_1209/`): 가장 큰 문제는 성능. 1080p 게임 시점 GPU 43~57ms(RTX 3060 노트북, 초당 18~23프레임). 그 밖에 눈에 띈 것: 서버실에 떠 있는 초록 큐브(목표 표시), 시작 지점 짙은 사각 매트, 캣워크에서 카메라가 가까워 주인공이 반투명해질 때 몸 안쪽 면이 비침, 키패드 창의 입력 숫자가 버튼과 겹치고 힌트 버튼 글자가 넘침, 홀 바닥이 하얗게 날아가 명암 대비가 약함.
  - 자동 검증의 "30초 프레임 시간"(전에 89fps로 적힌 값)은 플레이어를 바닥 50m 아래로 숨긴 화면이라 실제보다 훨씬 가볍다. 실제 성능은 시점별 값을 본다(로그 문구에 적어 둠).
- **성능 원인 = CPU 스키닝** → 1080p 43~57ms → **18~20ms**(`Captures/gfx_1209_perf_final/`):
  - 측정 도구: 빌드 실행 인자 `-autotest-perf`(`AutoTest.Perf`). 5시점마다 카메라 프레임 설정으로 SSGI·SSR·볼륨 안개·SSAO·접촉 그림자·그림자 맵·반사 프로브를 하나씩 끄고, 달빛·스포트·인물(스킨 메시) 그림자를 따로 끄며 GPU/프레임/렌더 스레드 시간을 남긴다.
  - 찾은 과정: 그림자 맵이 20~32ms였는데 해상도(1024→256)·아틀라스(8192→4096, 32→16비트)·필터 품질(Medium→Low)·삼각형 수(동적 60만→25만)·화면 해상도(1080p→720p)와 거의 무관했다. 인물 스킨 메시 12개의 그림자만 끄자 약 20ms가 줄었다(조명이 적은 서버실도 36→19ms).
  - 원인: `ProjectSettings`의 `gpuSkinning 0`·`meshDeformation 0`(CPU 스키닝, 첫 커밋 빌트인 시절부터). → `ShadowProtocolHDRP.EnsurePipeline`이 `PlayerSettings.meshDeformation = GPUBatched`로 맞춘다.
  - 함께: SSGI 절반 해상도(`fullResolutionSS` 끔, 11~14 → 약 5ms).
  - 시험했지만 쓰지 않은 것: 스포트 그림자 캐시(정적 물체는 켤 때 한 번). GPU 스키닝 뒤 이득이 0.3~0.8ms뿐이라 캐시 아틀라스 VRAM 256MB와 움직이는 물체 그림자가 남을 위험을 감수할 값이 아니었다. 진단 함수 `ShadowProtocolHDRP.ReportDynamicCastersBatch`(그림자를 매 프레임 그리는 렌더러를 삼각형 순으로, `-report-all`이면 전체)는 남겼다.
  - ~~남은 비용(1080p): SSGI 약 5.3ms … 60fps를 확실히 하려면 SSGI를 끄는 품질 단계가 필요하다~~ → 아래 "프레임 원인 재조사"로 정정. 18~20ms는 그 시각(16:51~17:03) PC 쪽 GPU 부하가 겹친 값이었다.
  - 씬 조명·볼륨만 다시 적용: `ShadowProtocolHDRP.ApplyToSceneBatch`(배치, 씬 전체 다시 만들기 없음).
  - 확인: `-autotest` PASS(경비 6명 NavMesh 위, 순찰 5명 이동, 오류 0), 6시점 화면이 바꾸기 전과 같음.
- **키패드 창 겹침**(`GameUI.BuildPuzzles`): 버튼 기준점이 가운데라 첫 줄 위쪽이 입력 칸과 14px 겹쳤다 → 버튼을 40px 내리고 창 높이 700 → 750. 힌트 버튼 글자가 두 줄로 넘쳐 "힌트 +20초"로 줄이고, 소음 안내는 창 아래 안내문으로 옮겼다. 확인 `Captures/gfx_1209_ui/hdrp_06_puzzle_keypad.png`.
- **다음 다듬기 후보**(우선순위): ① 60fps 확보용 그래픽 품질 단계(설정 화면, 보통 = SSGI 끔 등) ② 조명 아트 디렉션(홀 바닥 과노출, 구역별 명암·색 대비로 숨을 곳이 보이게) ③ 임시 티 나는 요소(시작 매트, 서버실 초록 큐브 — 주제가 정해지면 목표물과 함께) ④ 캣워크 근접 카메라에서 반투명 주인공의 안쪽 면 비침 ⑤ UI 디자인 통일(패널·글꼴·아이콘) ⑥ 타이틀·결과 화면 연출, 적응형 경비가 바뀐 내용을 결과 화면에서 보여 주기.
- **프레임 원인 재조사**(사용자 "프레임 안 나오는 이유 찾아봐", 2026-12-09 18시):
  - 같은 빌드·같은 5시점이 16:51~17:03 측정에서는 GPU 18~20ms, 17:58 이후에는 9.3~10.9ms. 게임 쪽 변경은 키패드 UI뿐(렌더링 무관). 그 사이 계속 전원 연결(`powercfg /batteryreport` 확인)이라 배터리 탓은 아니고, 당시 사용자 PC에 다른 게임이 켜져 있어 GPU를 나눠 쓴 것으로 본다(사용자 확인). 측정 중 GPU는 118W·사용률 100%로 정상 동작(`nvidia-smi`).
  - → 그 앞의 비교(인물 그림자 끔 −20ms, CPU → GPU 스키닝 2.5배)는 같은 실행 안의 상대 비교라 결론은 그대로지만, 절댓값(43~57ms)은 같은 외부 부하로 부풀었을 수 있다.
  - **현재 실제 플레이 조건**(`-autotest-play`: HUD·경비 켬, Ultra의 vSync 켬, 144Hz 화면): 메인 홀 1080p 창 모드 **89~91fps**(느린 5% 13.9ms), vSync 끔 100fps. GPU 10ms, CPU 주 스레드 5ms → GPU 쪽이 한계지만 60fps에 여유가 있다.
  - 렌더 단계별(개발 빌드 `BuildWindowsDev` + `-autotest-passes`, HDRP 내부 측정기 1초 평균, 메인 홀): 전체 10.0ms 중 그림자 맵 1.9, 지연 조명 1.1, SSGI(추적 0.7 + 잡음 제거 1.0 + 업스케일 0.1) 1.8, 후처리 0.8, G버퍼 0.4, 색 피라미드 0.3, TAA 0.3. 크게 튀는 단계는 없다.
  - 낮은 프레임은 사용자가 본 것이 아니라 측정 보고에서 나온 이야기였다. 성능 측정은 다른 게임·GPU 프로그램을 끈 상태에서 해야 한다. 참고로 낮은 프레임이 나올 수 있는 경우: ① itch.io·오늘 이전 빌드(모두 CPU 스키닝 — 위 원인 그대로) ② Unity 에디터 플레이 모드(씬 뷰까지 두 번 그리고 에디터 비용, 측정 안 함) ③ 다른 GPU 사용 프로그램과 동시 실행(오후 측정처럼 GPU 시간이 두 배).
  - 측정 인자 정리: `-autotest-perf`(효과별 끄기 비교), `-autotest-passes`(단계별, 개발 빌드에서만 값이 나옴), `-autotest-play`(실제 플레이 조건 fps). 여러 개를 함께 줘도 된다.

## 11. 2026-12-09 저녁: 밤 분위기·실내외 구분, 주인공 슈트 재설계

사용자 요청: "비교 영상(TRINITY ASCENT, Traced Path)보다 높은 그래픽 품질", "비는 필요 없고 밤이라는 것만 보이게, 실내와 실외 구별 잘되게", 이어서 "주인공 몸 품질 먼저".

### 11.1 밤·실내외 구분(`Editor/ShadowProtocolScenePolish.cs`, 배치 `ShadowProtocolScenePolish.ApplyBatch`)
- 씬에 `ScenePolish` 묶음을 새로 만든다(다시 실행하면 지우고 새로 만듦). 만든 뒤 `ShadowProtocolHDRP.ApplyToOpenSceneMenu()`로 조명 변환·볼륨·저장까지 한다.
  - 홀 천장(y 6, 천창 3줄을 뺀 직사각형, 아래 면만 그림·그림자 TwoSided·충돌체 없음 — 카메라가 위에서 볼 수 있어야 해서), 철골 보·창살.
  - 천창 달빛: 상자형 조명(`LightType.Box`, 평행광, lux 9, 볼류메트릭 14) 3개. 단면이 천창 모양이라 실내 안개 속에 천창 그대로의 빛줄기가 생긴다. 스포트로 하면 바깥 하늘까지 빛이 새서 바꿨다.
  - 실내 먼지 안개(`LocalVolumetricFog`, meanFreePath 48), 사무동 타일 천장(y 3.5)과 형광등 패널 6개(서버실 제외).
  - 먼 도시: 기존 먼 건물 + 탑 16개에 창불 텍스처(발광 14 nits, 22% 켜짐), 40m 넘는 탑엔 붉은 장애등.
  - 밤하늘 HDRI(`Textures/Polish/NightSky.exr`, 4096×2048, 은하수·달·별 9000개)를 스크립트가 만든다. 볼륨은 이 파일이 있으면 HDRISky, 없으면 예전 GradientSky.
- 바깥 안개: meanFreePath 90 → 320m, maxFogDistance 160 → 70m(하늘에 안개가 덮여 달·별이 회색으로 묻혔다). 홀 작업등 1550 → 1000 cd(바닥 과노출).
- `AutoTest` 촬영 시점 추가: 07 하늘(달 확인), 08 주인공 정면 근접, 09 주인공 뒤 3/4 근접(3인칭 카메라를 끄고 몸 기준 자리에 카메라를 둔다).
- 남은 것: 별이 화면에서 거의 안 보임(노출이 실내 기준), 먼 건물은 아직 상자, 시작 매트·서버실 초록 큐브, 벽·바닥 때 자국·표지 없음.

### 11.2 주인공 GHOST-7 슈트 재설계(`ArtSource/Characters/ghost7/02_blender_work/scripts/suit2/`)
- 문제: 몸 전체가 VARCO 원본의 위장무늬 같은 회색 얼룩(장갑판과 천의 경계가 무작위). UV가 수백 조각이라 텍스처에서 다듬으면 조각마다 이음매가 생긴다.
- 방법(`design.py`): 장갑판을 **뼈 좌표 기준으로 해부학 자리에 다시 설계**했다. 가슴판 2, 복부판 2×3, 견갑판 2, 척추판 3, 어깨 덮개, 아래팔 보호대(청록 발광 선), 허벅지 앞판, 바깥 엉덩이판, 무릎 보호대, 정강이판, 좌우 대칭. 판 모양(둥근 사각형 부호거리)과 봉제선을 **셰이더에서 픽셀마다 계산**해 기존 UV에 Cycles로 굽는다(기본색·노멀·ORM). 정점에서 계산하면 가슴·배처럼 삼각형이 큰 곳에서 판이 다각형으로 깨졌다. 바이저·후드·손·신발은 원본 텍스처 유지(`spk` 가중치: Head·Neck·손·발 뼈).
- 메시: 판 안쪽은 Taubin 평활(부피 유지, 열린 가장자리 고정)로 단단하게 펴고, 천은 약하게 폈다(99% 정점 1.1cm 이내).
- 웨이트(`wsmooth.py`, 14회·세기 0.8): 엉덩이·어깨·팔꿈치·무릎 관절 띠에서 두 뼈 합은 유지하고 비율만 이웃 평균으로 폈다. 극한 자세 진단(`audit2.py`: 관절별 반지름 비율 하위 5%·자기 교차 삼각형 쌍)에서 웅크림 엉덩이 교차 116/141 → 31/60, 팔 앞으로 98/81 → 80/70, 팔 내림 33/48 → 26/32, 무릎 33/36 → 32/28. 부피 지표는 그대로.
- LOD1/LOD2는 줄인 메시 UV가 섬 경계를 가로질러 새 텍스처가 찢어져 **LOD0 복사본**으로 바꿨다(플레이어 한 명, 1.8만 삼각형).
- 재질값: 천 반사율 0.05~0.07·거칠기 0.88, 판 0.07~0.09·금속 0.3·거칠기 0.54(처음 값은 HDRP에서 검은 라텍스처럼 번들거렸다).
- 다시 만들기: `blender -b --factory-startup -P design.py -- <원본 fbx> <원본 textures> <출력 fbx> bake` → `python post.py <출력>/../tex <원본 textures>`(ORM 합치기, 오른손 UV·몸 밖은 원본으로) → `blender ... -P wsmooth.py -- <출력 fbx> <최종 fbx>`(환경변수 `WS_IT=14 WS_STR=0.8`). 원본은 `05_final_export/_backup_20261209_suit1/`. 그다음 Unity 배치 `ShadowProtocol.EditorTools.ShadowProtocolGhost7.ImportMenu`.
- 확인: 뼈대 53개 쉼 자세 행렬 차이 0.00002, 정점 그룹·재질 이름 같음, 아바타 valid, 빌드 `-autotest` PASS. 비교 그림 `03_renders_final/ghost7_suit2_before_after.jpg`, 게임 근접 `Captures/body_suit2c/`.
- 해 보고 버린 것: Corrective Smooth로 만든 관절 교정 블렌드셰이프(반지름·교차 지표가 나아지지 않았다).
- 남은 것: 고개를 60° 넘게 돌리면 얼굴이 후드 옆을 뚫는다(교차 160여 쌍, 후드는 Head에 묶여 있음 — 후드에 2차 동작 뼈를 넣거나 목·어깨에 나눠 묶어야 함), 팔꿈치·무릎 135° 굽힘의 안쪽 부피 손실(선형 스키닝 한계), 별도 오른손은 손등 쪽 무늬가 예전 그대로.

### 11.3 GHOST-7 머리·후드 재제작(`ArtSource/Characters/ghost7/hood2_scripts/`, 사용자 "후드로 넘어가")
- 원인(조사): ① 시험 축이 뼈 꼬리 방향이라 회전이 엉뚱했다. ② Neck·Head 관절이 비해부학적 자리(목 관절이 어깨 높이 앞쪽, 둘 다 뒤 위로 34° 기울어짐). ③ 목·어깨 웨이트가 섞이고 좌우 비대칭. ④ **원래 후드 메시 자체가 쉼 자세에서도 얼굴·몸과 겹쳐 있음**(교차 1763쌍).
- 관절 위치 교정(방향·roll 유지, 위치만): Neck (y 0.035, z 1.505) = 7번 목뼈, Head (y 0.0, z 1.625) = 두개골 바닥. Unity 클립은 각자 아바타를 만들고 MatchSkeleton으로 모델 쉼 자세를 복사하므로 Humanoid 재타깃은 그대로 맞는다.
- 새 메시(numpy 부호거리장 → 직접 짠 마칭 사면체 1.6mm → Blender 정리): 매끈한 머리(발라클라바)와 목, 두께 2.4mm에 모서리를 굴린 타원형 얼굴판(청록 바이저 띠), 두 겹(5.5mm) 후드(가장자리는 말려서 두껍게, 앞은 V자 트임, 아랫단은 몸 표면을 따라감), 목둘레 칼라. 몸은 목선 등고선에서 모서리를 쪼개 매끈한 고리(정점 158개)로 자르고, 머리목과 에르미트 곡선 10줄로 잇는다.
- 줄인 뒤 정리(`assemble.py` `clean_tris`): 가는 삼각형(최소각 12° 미만) 1995 → 210. 짧은 모서리 합치기·모서리 뒤집기·접평면 고르기를 **평평한 곳에서만** 한다(말린 단까지 하면 가장자리가 찢어진 것처럼 깎인다).
- 텍스처(`finalize.py`, Cycles 2048 굽기): 후드 천 직조·큰 주름·가운데 솔기·트임과 아랫단 박음질, 발라클라바 니트 골, 얼굴판 광택 검정(금속 0.35, 거칠기 0.22)과 바이저 홈, 칼라 고무 골. 새 재질 슬롯 `ghost7_head`, 텍스처 `textures/ghost7_head_{base_color,normal,orm}.png`. Unity `ShadowProtocolGhost7`가 `ghost7_head_mat.mat`를 따로 만들어 연결한다.
- 웨이트: **같은 높이·방향이면 같은 웨이트**(몸 고리 높이 + 6mm에서 0, 앞은 턱 아래 1.556, 옆·뒤는 1.62에서 1). 겹친 층(목, 칼라, 후드 안팎 면)이 똑같이 돌아 서로 엇갈리지 않는다. 얼굴판은 Head 1. 머리 거리 타원체(처음 방식)는 같은 높이라도 바깥 층이 덜 돌아 목이 후드 앞자락을 뚫었다. 남긴 몸통의 목선 근처 옛 Neck·Head 웨이트 1416정점은 좌우 대칭 몸통 웨이트로 바꿨다.
- 측정(`diag.py`, Head 0.32m 안 새 자기 교차 쌍, 0.6mm 미만 삼각형 제외, 부품 쌍별): 좌우 돌림 32°: 148(후드끼리 79), 45°: 445(후드-머리 12), 65°: 1153. 숙임·젖힘 42°는 후드 앞자락이 접히며 후드끼리 겹침이 주(보이는 뚫림 없음). 턱을 깊이 당기면 얼굴판이 칼라에 닿는다(사람도 닿는 접촉). 클립별 머리 회전 범위(`clip_range.py`, Spine2 기준): 걷기·달리기·대기 ±27° 이내, 공격·구르기·점프 찌르기 순간 최대 ±64°.
- 비교 그림 `03_renders_final/ghost7_hood2_before_after.jpg`. 원본 `05_final_export/_backup_20261209_hood1/`.
- 다시 만들기: `python stage_b.py`(Blender, 몸통 표본·고리) → `python sdf.py 0.0016` → `blender -b --factory-startup -P assemble.py -- <05_final_export/ghost7_final.fbx 백업본> parts.npz <출력 폴더> final` → `_h_{ao,rough,metal}.png`를 ORM으로 합치기 → `05_final_export`에 복사 → Unity `ImportMenu`.
- 해 보고 버린 것: 한 겹 후드 + 경계를 따라 쓴 관(경계에 작은 구멍 수백 개), 높이 웨이트를 후드에만 쓰고 목은 잇기 비율로(목과 후드가 엇갈려 더 나빠짐), 후드만 공간 평균.
- **게임에서 머리가 통째로 안 보이던 문제**: 씬을 만들 때 플레이어 모델에 붙인 `CameraFadeable`이 옛 재질 배열(몸 재질 1개)을 저장해 두었다가 실행 중 그 배열로 되돌려 두 번째 부분 메시(머리)가 그려지지 않았다(편집기에서는 정상이라 빌드에서만 보임). 고침: `CameraFadeable.Start`가 저장 배열과 실제 재질 수가 다르면 현재 재질을 쓰고, 플레이어 반투명 재질은 배치 `ShadowProtocolSceneBuilder.RefreshPlayerFadeable`로 다시 만들었다(LOD0~2 2/2). **모델 재질 수가 바뀌면 이 배치를 다시 돌린다.**
- 확인: 아바타 valid, 빌드 오류 0, `-autotest` PASS(오류·예외 0), 근접 촬영 `Captures/hood2/`(08 정면, 09 뒤 3/4). 08·09 GPU 15.7/16.7ms(이전 14.6/15.0ms, 같은 시점).
- 남은 것: 65° 넘는 돌림에서 후드 자락 안쪽끼리 겹침(밖에서는 안 보임), 후드 2차 동작(흔들림) 없음, 어두운 곳에서 후드(반사율 0.03)가 슈트보다 어두워 거의 검게 보임.

## 12. 2026-12-11 공모전 대비: 이야기 2판, 후드 마무리

사용자 요청: "https://ncai.ndko.co.kr/contest 이페이지를 읽고 우리게임으로 이공모전 본선가서 상탈수있을만하게 제작하고 스토리는 너가 한번 짜봐". 그 앞 요청 "남은거 해결하고 다른쪽으로도 내가 요구한 퀄리티 올려"(후드 남은 문제 + 배경 품질)도 이어 받음.

- **공모전**(제1회 NCAI K-뉴딜 아카데미 VARCO 프로젝트 공모전): VARCO 활용 필수, 예선 마감 2027-01-11(게임·소개서·시연 영상 3~5분·AI 활용 자료·참가신청서), 본선 2027-01-29(발표·시연 8분 + 질의 5분). 정리와 초안은 `Docs/contest/01~05`(작품 소개서, AI 활용·교육성과, 시연 영상 구성, 본선 발표 구성, 제출 체크리스트). `[ ]` 칸(참가자 경험, AI 코딩 도구 사용 범위 등)은 사용자가 채운다.
- **이야기 2판**(`STORY.md`): 적응형 경비 AI를 이야기 장치로 — 경비 AI 「아르고스」가 플레이어를 분석할수록 "인간 행동 일치율"이 올라가 금고에서 98%, 분류를 기계 → 인간으로 바꾼다. 데모 한 판 안에서 시작·반전·결말 2개가 끝난다.
  - `StoryDirector.cs`(씬 수정 없음, `RuntimeInitializeOnLoadMethod`로 스스로 생김): 무전 대사(마더·아르고스·경비 잡담 5줄·기록 조각 4개), 일치율(첫 기절 +9, 첫 발각 +6, 쪽지 2개 +7, 어두운 곳 웅크림 7초 +8, 금고 98), 금고 반전(탈출 단계로 바뀐 순간), 결말 문구. 같은 대사는 체크포인트 재시작 때 되풀이하지 않는다(처음부터 하면 비움).
  - `GameManager`: 탈출 지점에서 `ChoiceOpen` → `ChooseEnding(1|2)` → `Ending`, 선택 중엔 `GameplayActive` false(경비 정지). 배치 모드·`-autotest`는 자동으로 2번.
  - `GameUI`: 타이틀 부제("그런데 당신은, 당신을 기억하는가."), 브리핑 첫 문단, 무전 자막 칸 1100×64 → 1240×88(두 줄), 반전 카드(위 가운데, 신분증 실루엣), 결말 선택 창(단추·1/2 키), 결과 화면에 결말 제목·문구와 아르고스 분석 줄(창 780 → 920).
  - `AutoTest`: `-autotest-story`면 촬영 뒤 10 반전 카드, 11 선택 창을 찍는다.
- **후드 마무리**:
  - 밝기: 후드 반사율 0.030 → 0.050(바느질 0.105), 발라클라바 0.019 → 0.030, 칼라 0.026 → 0.038(`finalize.py`). 어두운 곳에서 헬멧처럼 검게 읽히던 문제.
  - 흔들림: `finalize.py` 5b가 블렌드셰이프 HoodSwayL/R/F/B(1.4cm, 머리와 틈이 1~3.5cm인 챙·뒷자락, 몸통에 붙은 아랫단 제외) 4개를 만들고, `HoodSway.cs`(플레이어 Model, `RefreshPlayerFadeable`이 붙임)가 머리 각속도·몸 가속도를 2차 스프링(3.2Hz, 감쇠비 0.35)으로 무게에 옮긴다. 가져오기는 모델만 `importBlendShapes = true`, 셰이프 법선은 계산 안 함.
  - 고개 돌림: `CharacterProceduralPose.ClampHeadYaw`(플레이어만) — 가슴 기준 좌우 돌림이 45°를 넘으면 tanh로 눌러 최대 58°(목 40%·머리 60%). 65° 넘는 돌림의 후드 안쪽 겹침 대책.
  - 다시 만들기: 11.3절 순서 그대로(f12 = `assemble.py … final`), Unity `ImportMenu` → `RefreshPlayerFadeable` → 빌드.
- 확인: 빌드 오류 0, `-autotest` PASS(경비 6명, 오류·예외 0), 1080p 시점별 GPU 8.4~10.8ms(08 정면 9.96, 09 뒤 3/4 10.82 — 같은 날 다른 부하 없음), 촬영 `Captures/story1/`(01~11).
- **남은 것**: 배경 품질(하늘 — 07 시점에 달이 안 보임, 원인 조사 중 진단 스크립트가 Unity 충돌로 결과 없음 / 먼 건물 상자 / 바닥 때·표지 / 시작 매트·서버실 초록 상자), 반전 카드 사진(VARCO 이미지 생성 후보, 포인트 사용은 사용자 확인 필요), 결말 컷신, 숨소리 복선, 시연 영상 녹화, 실제 플레이로 대사 타이밍 확인(봇·사람).

## 13. 2026-12-11 배경 품질 2판 (사용자 "배경 품질 올리기", "제출자료는 나중에, 게임 퀄리티에 집중")

- 실행: `ShadowProtocol.EditorTools.ShadowProtocolScenePolish.ApplyBatch` → `ShadowProtocolBuild.BuildWindows`. SceneBuilder로 씬을 다시 만들면 ScenePolish를 반드시 다시 돌린다(데칼·표지·금관·달·별이 모두 그 안에 있다).
- 텍스처: `Tools/gen_polish_decals.py`(Noto Sans KR, OFL) → `Assets/ShadowProtocol/Textures/Polish/Decals/` (데칼 15종, 표지 4종, moon.png, stars_atlas.png). 하늘용 두 장은 무압축(달무리 계단 방지).
- 하늘: HDRI 2판(지평선 쪽 엷은 구름, 도시 빛), 달은 `SkyMoon` 판(가산·안개 끔, 40 nits), 별은 `StarDome` 메시 2,200개 판(`SkyDome`이 카메라를 따라감). 큐브맵만으로는 별이 1/16로 뭉개져 보이지 않았다.
- 카메라 그리기 거리 100 → 340m(먼 탑이 잘려 하늘에 삼각형처럼 보이던 문제).
- 먼 도시: 층 후퇴 고층 18개, 옥상 설비·물탱크·안테나 장애등, 항구 크레인 3기.
- 바닥: HDRP Decal Projector 60개(시작 지점 「하역장 2」 표시가 짙은 사각 매트를 대신함, 하역문 빗금, 차선, 타이어 자국, 기름·때·금, 홀 구역 A/B/C, 노란 통로선). 칠한 표시 둘레에는 얼룩을 뿌리지 않는다.
- 벽: 외벽 창고 번호 「07」(데칼), 벨로스 시큐리티 간판, 비상구 2개, 서버실 표지(레이캐스트로 벽을 찾아 붙임).
- 서버실 목표: 데이터 코어 단말기·초록 큐브 → 유리 진열장 속 「해월 금관」(직접 만든 메시, 「出」자 세움 장식 5개 + 곡옥). `GoalZone.visual` = Crown_Haewol, 진열장 안 조명은 Goal_DataCore/Glow를 옮겨 씀.
- 주의: Unity `Mathf.SmoothStep(a,b,t)`는 셰이더 smoothstep과 다르다(보간). 계단 함수는 `Step()` 도우미를 쓴다.
- 검증(at5b, `Captures/bg2/`): PASS, 오류·예외 0. 시점별 GPU 8.9~11.0ms(이전과 거의 같음). 야드 평균 밝기 33.1 → 34.9(잠입 어둠 유지). 전후 비교: `Captures/bg2/compare_before_after.jpg`.
- 남은 것: 금관 안쪽 면이 레이저의 붉은 빛을 비춰 약간 붉다. 실제 플레이로 데칼이 인물 발에 묻는지는 확인하지 않았다(깊이 0.2m).

## 14. 2026-12-11 실내 소품 다듬기 (사용자 "실내 소품 다듬기")

- 실행: `ShadowProtocolScenePolish.ApplyBatch`가 `ShadowProtocolScenePolishInterior.Build`까지 부른다(배경 2판 다음). SceneBuilder로 씬을 다시 만들면 반드시 다시 돌린다.
- 소품 모델: `ArtSource/Interior/make_interior_props.py`(Blender 5.2, `-b --factory-startup -P 스크립트 -- <fbx> [미리보기 png]`) → `Assets/ShadowProtocol/Models/Interior/interior_props.fbx`. 18종(소화기·정수기·쓰레기통·서류함·케이블 트레이·분전반·벽시계·문짝·문틀 막대·벽걸이 에어컨·소화 가스통·화이트보드·게시판·복합기·스위치·콘센트·서류 상자·축 확인 상자). 모서리는 Bevel(harden normals). 재질은 이름만 두고 유니티가 이름으로 HDRP 재질(`Materials/Polish/Int_*`)을 붙인다.
- 앞 방향: 블렌더 -Y = 유니티 +Z(축 확인 상자 `AxisProbe`로 실행 중에 계산).
- 텍스처: `Tools/gen_interior_textures.py` → `Textures/Interior/`(도장 벽·노멀, 도장 강판 아랫단, 비닐 타일, 게시판, 화이트보드, 포스터 3장, 비상 대피도, 시계, 표지 3종). 이야기 연결: 게시판 「해령 인양팀 3명 실종」 기사(이름 없음), 화이트보드 「#0417 금관(인양품) → 서버실 금고, 동봉물 개봉 금지 — 마더 지시」.
- 벽 마감: 사무동(x -15.55~5.55, z 11.95~20.05) 안을 향하는 벽 면 22개에 걸레받이·도장 강판 아랫단(1.05 m)·띠·도장 벽. 칸막이 위~천장 틈, 문 위 머리벽, 벽 끝 단면도 덮는다. 생성 메시는 `Materials/Polish/InteriorMeshes.asset` 하나에 모은다.
- 문: 경비실·사무실·창고 문에 문틀과 활짝 열린 양개문(방 쪽 벽에 붙임, 충돌체 있음). 홀·야드 쪽 문은 문틀만.
- 바닥: 복도·경비실·사무실에 비닐 타일 데칼(1.2 m 반복).
- 길찾기: NavMesh는 다시 굽지 않는다. 바닥 소품은 벽에서 0.45 m 안에 둬 경비 동선(에이전트 반경 0.5 m)을 막지 않는다. 사무실 서쪽 구석은 낮은 엄폐 상자 `Crate_O1` 자리라 비워 둔다.
- 검증(`Captures/interior1/`): PASS, 오류·예외 0. 시점별 GPU 9.2~11.2ms(이전과 거의 같음). 시점 14~19(사무실·경비실·서버 랙·복도 서쪽·사무실 서쪽 벽·경비실 동쪽 벽)를 자동 촬영에 더했다. 전후 비교: `Captures/interior1/compare_before_after.jpg`.
- 주의: 첫 판은 벽 노멀이 너무 세서 뿜칠 벽처럼 보였다 → 노멀 생성 세기 0.12, 재질 0.6.
- 남은 것: 메인 홀과 서버실 벽은 그대로(산업용 골판). 실제 플레이로 문짝·소품에 걸리는지는 확인하지 않았다.

## 15. 2026-12-11 홀·서버실 2판 (사용자 "더 다듬고")

- 실행: 14절과 같다(`ApplyBatch` → `ShadowProtocolScenePolishInterior.Build`가 `BuildServerRoom2`·`BuildHall2`까지 부른다). 코드: `Scripts/Editor/ShadowProtocolScenePolishVault.cs`(Interior와 같은 partial 클래스).
- 서버실
  - 서쪽 벽(x 5.5, z 14.1~15.7) 아르고스 분석 화면: 배경 텍스처 + 발광 판(숫자 두 자리·%·막대·분류 문구). `ArgosScreen.cs`가 0.25초마다 `StoryDirector.Humanity`를 읽어 바꾼다. 85% 이상이면 숫자·막대가 주황. 분류 문구: 74% 미만 「학습 중 — 분류: 기계」, 74~ 「분류 검토 중」, 85~ 「경고: 인간 행동 패턴」, 98~ 「분류 변경: 기계 → 인간」.
  - 랙 4대(Server_V1~4)와 홀 랙 2대(Server_H1·H2) 앞면 상태 불빛: `LedPanel.cs`가 불빛 띠 텍스처의 보이는 창을 무작위로 옮겨 깜빡인다(가산 발광).
  - 랙 앞 통풍 바닥판 데칼(0.6 m 칸).
  - 금관 진열장 유리: 매끈함 0.97 → 0.88, 투명 SSR 끔.
- 홀: 선반 통로 위 매다는 구역 표지 A 「도자기·회화」(-6.5, 4, 3.2), B 「불교 미술」(1.6, 4, -2.6), C 「반출 대기」(12.4, 4, 3.6). 1.8×0.9 m, 약하게 발광(5 nits, 1판은 어두워 안 읽혔다). 남·북 벽 5.25·5.52 m 높이 배관(남쪽 통로 머리 위).
- 텍스처: `Tools/gen_interior_textures.py` 끝부분(argos_screen_bg, argos_digits, argos_status, rack_leds, sign_zone_A~C, vent_tile).
- 자동 촬영 시점 20(아르고스 화면)·21(홀 A 구역 통로)을 더했다.
- 검증(`Captures/interior2/`): 일반·이야기 시험 모두 PASS, 오류·예외 0. GPU 9.1~11.6ms(이전과 거의 같음). 소품 120 → 150개. 전후 비교: `Captures/interior2/compare_before_after.jpg`.
- 남은 것: 금관 진열장 유리에 흰 줄무늬(레이저·조명 반사로 보임)가 아직 있다. 서버실 벽은 산업용 골판 그대로. 직접 플레이 미확인.

## 16. 2026-12-11 사람 플레이 대역으로 직접 플레이 확인 (사용자 "직접 사람이 플레이하는 시점으로 직접 플레이해서 문제점 확인하고 고쳐놔")

- 원격 접속 중이라 게임 창을 직접 조작할 허가를 받을 수 없어, 게임 안에 사람 플레이 대역을 넣었다: `Scripts/PlayTour.cs`, 실행 `ShadowProtocol.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -autotest -autotest-play -autotest-shots <폴더> -logFile <폴더>\player.log`.
  - 실제 3인칭 카메라를 마우스처럼(초당 최대 200°) 돌리고 카메라 기준 WASD 가상 입력으로 걷는다. 경로는 NavMesh로 잇는다. 야드(달리기) → 하역문 → 홀 경사로·캣워크 → A 구역 통로 → 사무 복도(웅크림) → 경비실 → 사무실 → 창고 → 옆문 키패드(정답 입력) → 서버실(레이저 바깥) → 복도 서쪽 문 → 야드 → 시작 지점, 39곳.
  - 경비는 이 모드에서만 주인공을 보지도 듣지도 않는다(`GuardAI.IgnorePlayer`). 잠입 판정이 아니라 사람이 보는 화면·조작 문제를 찾는 용도.
  - 기록: 끼임(입력 있는데 0.25 m/s 미만 1초, 4초면 순간이동), 카메라가 물체 속, 카메라가 주인공에 0.9 m 안으로 붙음, 벽에 주인공이 가려짐, 바닥 아래로 빠짐, 100 ms 넘는 프레임(화면 저장 직후 3프레임 제외). 결과 `tour_report.txt`, `look_*`(멈춰 둘러본 곳), `issue_*`(문제 순간), `tour_*`(3초마다).
- 찾아서 고친 것
  - 서버실 옆문 막힘(14절 실내 작업의 실수): 소화 가스통 3개를 서쪽 벽 z 12.75~13.55에 세웠는데 그 자리가 옆문(x 5.5, z 12~13.8) 입구였다. 문을 열어도 지나갈 수 없었고 카메라가 가스통 속에 들어갔다 → z 17.05~17.85(아르고스 화면·에어컨 아래 피함).
  - 방 문짝 충돌체 제거: 열린 문짝은 벽에 붙어 있어 막을 게 없는데 충돌체 때문에 3인칭 카메라가 걸려 0.45 m까지 당겨지고 주인공이 화면에서 사라졌다.
- 결과(`Captures/playtest1/`, before·after): 한 바퀴 198초 → 114초(거리 216 → 214 m), 끼임 73프레임·순간이동 2회 → 0, 카메라가 물체 속 2 → 0, 100 ms 넘는 프레임 6 → 0(첫 판의 868 ms 멈춤은 재현 안 됨), 프레임 평균 12.5 ms(느린 5% 20.8 ms). 자동 시험 PASS.
- 남은 것: 좁은 문(경비실 문·서버실 옆문)에서 몸을 크게 돌릴 때 카메라가 0.55~0.8 m까지 잠깐 당겨진다(합계 11프레임, 약 0.15초). 3인칭에서 흔한 수준이라 두었다. 경비가 실제로 보는 상태의 잠입 플레이와 레이저·금관·결말 구간은 이 대역이 돌지 않는다(봇 `ShadowProtocolBot`은 에디터 플레이 모드용).

## 17. 2026-12-11 잠입 플레이 확인 + 이야기 3판 「한밤의 레시피」 + 자동 잠행·고스트 비전·휘파람·수색조

사용자 지시: "잠입 구간도 플레이", 이어서 "스토리에 역사 요소 빼고 가볍게 즐길 수 있는 주제로 바꾸고, 액션의 재미 요소를 같은 장르의 재미와 잘 섞고, 걸을 때 왜 항상 웅크리고 움직이는지 — 합리적인 장치를 만들든지 다른 식으로 해결해".

### 잠입 플레이(경비가 실제로 보는 상태)
- 에디터용 잠입 봇(`ShadowProtocolBot`·`ShadowProtocolBotRoutes`)을 `Scripts/Editor` → `Scripts/Bot`으로 옮겨(git mv, 스테이징됨) 빌드에서도 돌게 했다. 편집기 전용 부분은 `#if UNITY_EDITOR`, 빌드에서는 `RuntimeDriven` + 매 프레임 `RuntimeFrame()`.
- 실행: `ShadowProtocol.exe ... -autotest -autotest-stealth hall|office -autotest-shots <폴더>` → `stealth_report.txt`(결과·발각·끼임·카메라·끊김 + 봇 기록), 4초마다 화면, 35초마다 고스트 비전 화면, 탈출하면 실제 결말 선택 창을 찍고 결말 2를 고른다(`GameManager`는 `-autotest-stealth`일 때 선택 창을 건너뛰지 않는다).
- 찾아서 고친 것
  - 레이저 마지막 칸에 설 수 없어 경보: 진열장 받침(0.8 m, 축 정렬)과 몸 반경 0.35 m 때문에 코어에서 0.75 m 칸에 못 서고 빔이 다시 켜졌다 → 진열장을 레이저 입구 쪽으로 돌리고 받침 충돌체를 0.6 m로 줄였다. 봇의 금관/레시피 회수 지점도 코어 정중앙 → 마지막 칸.
  - 수색조 1차(금고 정문 앞으로 출동)는 정문 경비가 문 앞에서 레이저 칸 안 주인공을 봐 피할 길 없이 잡혔다 → 금고 문 8 m 밖 순찰 경비만, 8초 뒤, 홀 가운데(4.5, 3.5)를 뒤진다.
- 결과(최종): 홀 경로 246초 발각 0 기절 0 승리, 사무동 경로 217초 발각 0 기절 1 승리, 둘 다 결말 선택 창까지. 남은 것: 선반 모서리·문틀에서 카메라가 0.3~0.9 m까지 잠깐 붙는다(경로당 약 25프레임).

### 이야기 3판 「한밤의 레시피」(`STORY.md`, 바탕화면 `섀도우프로토콜_스토리.md`도 갱신)
- 식품 대기업 벨로스가 동네 분식집 「마더 떡볶이」의 40년 비법 레시피를 가져가 내일 09:00 특허를 내려 한다. 분식집 사장 마더(왕년의 금고털이)가 옛 제자 GHOST-7에게 원본 카드를 되찾아 달라고 한다. 침몰선 금관·기억 상실·실종 사건(2판)은 모두 뺐다.
- 아르고스: "인간 행동 일치율" → **정체 확신도**(`StoryDirector.Certainty`, `ClassName`). 분류 길고양이(<74) → 대형 너구리(74) → 움직이는 택배 상자(85) → 전설의 도둑 GHOST-7(98, 금고). 근거가 웃음 포인트("서류를 읽음(너구리는 글을 못 읽음)").
- 결말: 1 원조의 귀환(마더에게 돌려준다) / 2 모두의 떡볶이(온 세상에 공개한다 — 공개된 레시피는 특허 불가).
- 바꾼 곳: `StoryDirector.cs`(전부), `GameUI.cs`(타이틀 부제, 브리핑, 레시피 카드 그림, 선택 창, 결과 화면 아르고스 판정, 지도 표시), `GameManager.cs`(목표·알림), `ArgosScreen.cs`, `Tools/gen_interior_textures.py`(신문 「황금소스 출시 임박」, 화이트보드 #0417 레시피 원본, 아르고스 화면 문구, 구역 표지 A 건조 식품·양념 / B 소스 원료 / C 출고 대기, 새 `recipe_card.png`(궁서체 손글씨)·`recipe_tin_label.png`), `ShadowProtocolScenePolishProps.cs`(금관 → 빨간 양철 소스통 + 레시피 카드 + 말린 고추, `Recipe_Mother`가 GoalZone.visual).

### 웅크림 문제 → 자동 잠행 자세(`PlayerController.autoStealth`)
- 원인: 웅크림이 언제나 유리했다(서서 걸으면 0.3초마다 3 m 소리, 보이는 거리 1.0배·들킴 상승 1.0배 / 웅크리면 소리 0, 0.6배·0.45배).
- 이제 깨어 있는 경비(경보 상태 제외, 높이 차 2.5 m 안)가 9 m 안에 오면 저절로 낮추고 12 m 밖이면 1초 뒤 선다. Ctrl/C = 낮춤 고정, Shift = 자동 낮춤 무시. HUD 자세 「잠행(경비 근접)」, 처음 한 번 안내. 봇(가상 입력)은 영향 없음.

### 액션 요소(`Scripts/StealthSkills.cs`, 씬 수정 없이 스스로 생김)
- 고스트 비전(Q 누르고 있기): 색 빼기(-45)·어둡게·비네트 + HDRP CustomPass(`GhostVisionPass`)가 경비(붉은 주황)·레시피·안 읽은 쪽지·던질 물건(금빛) 렌더러를 깊이 검사 없이 가산으로 한 번 더 그린다. 재질은 `Resources/SP_GhostGuard`·`SP_GhostTarget`(ScenePolish `BuildGhostVisionMaterials`가 만든다). 1판(-75, 5 nits)은 흰 덩어리였다.
- 휘파람(Z, 4초 쿨다운): 8 m 소리 → 경비가 의심 상태로 소리 난 자리에 온다. 소리는 코드로 만든 두 번 올라가는 휘파람.
- 수색조: 레시피를 꺼내면 아르고스가 정답을 맞히고 8초 뒤 경비 2명이 홀 가운데를 뒤진다(`StoryDirector.DispatchSearchTeam`).
- 기술 시험: `-autotest -autotest-skills` → `skills_report.txt`. 결과: 경비 8.8 m에서 자동 잠행 켜짐, 멀리서 섬, 휘파람에 경비가 Patrol→Suspicious로 5.5 m → 0.2 m까지 옴, 문제 0건.
- 일반·이야기 자동 시험 PASS(오류·예외 0). 보관: `Captures/story3/`.

## 18. 2026-12-11 웅크려 걷기 점검(사용자 지시 "웅크리면서 걸을 때 문제없는지도 확인해")

- 새 시험: Playtest `-playtest-only "웅크려"` → `ShadowProtocolHumanProbe.RunCrouch()`(26단계, 약 42초, 야드 시작 지점).
  - 앞부분은 웅크림 키로 낮춘 채 걷습니다: 직진, 뒤돌기, 옆, 대각, 원(초당 90°), 짧게 출발·멈춤, 웅크린 채 달리기 입력.
  - 뒷부분은 자동 잠행입니다: Guard_Yard를 매 프레임 주인공에게서 정한 거리(초속 5 m로 바뀜)에 옮겨 세웁니다. 이때 경비는 주인공을 못 봅니다. 확인하는 것은 다음과 같습니다.
    - 걷는 중에 9 m 안에 들어오면 낮추는가
    - 경계 거리 10.5 m에서 깜빡이지 않는가
    - 멀어지면 1초 뒤 서는가
    - 달리면 서는가
    - 웅크림 고정이 자동보다 우선하는가
  - 판정 항목: 웅크림 깜빡임, 경비 가까운데 안 낮춤, 멀어도 안 섬, 달리는데 웅크림, 웅크림 키인데 섬, 자세와 애니메이션 웅크림 값 불일치. 웅크려 걷는 속도와 골반 높이 통계도 냅니다.
  - `TraceFrom`/`TraceTo` 추적을 보고서 끝("--- 추적 ---")에 싣게 했습니다.
  - `PlayerController.VirtualAutoStealth`: 가상 입력에서도 자동 잠행 규칙을 쓰는 시험용 스위치입니다.
- 1차 결과(`Captures/crouch_check/playtest_report_crouch1.txt`)
  - 자동 잠행은 기대대로 동작했습니다. 자세는 8번 바뀌었고 깜빡임은 0회였습니다.
  - 웅크려 걷는 속도 1.20 m/s, 골반 0.71 m(서서 걸을 때 1.01 m), 가동 범위 넘음 0.
  - 동작 보정이 만든 뼈 튐은 9.1%로, 평소 사람 조작 시험의 17.7%보다 낮았습니다.
  - **문제**: 경비 옆에 멈춰 웅크린 자세(무릎 꿇은 대기, 골반 0.42 m)에서 바로 달리면, 골반이 0.24초 만에 0.57 m 솟았습니다(최대 프레임당 11 cm).
- 고침(`CharacterAnimDriver`): 꿇은 대기에서 일어날 때만 웅크림을 푸는 감쇠를 0.15초 → 0.26초로 늘렸습니다(`kneelRise`). 걷다가 일어나는 경우는 그대로입니다.
  - 꿇기에서 빠지는 속도(Speed 감쇠)까지 0.14초로 늦추면 "움직이는데 대기 동작"이 생겨 되돌렸습니다.
  - 결과(`crouch4`): 최대 프레임당 8.1 cm(기준 8 cm에 1프레임 걸림), 일어나는 시간 약 0.3초. 사람처럼 조작 시험(미끄러짐 4프레임, 최악 0.87)과 경사로 시험(이상 없음)은 예전 수준입니다.
- 남은 것
  - 웅크린 채 원을 돌 때 디딘 발이 1~2.8 cm씩 미끄러집니다(42초 동안 약 30프레임). 직진할 때는 걸음마다 약 1 cm, 한 프레임입니다.
  - 웅크려 멈췄다가 옆으로 출발하는 순간 한 프레임에 2.6~6 cm 미끄러집니다. 예전 보고서에도 같은 값이 있어 이번 변경과는 관계없습니다.
- 빌드 확인: 기술 시험 문제 0, 홀 잠입 플레이 발각 0으로 승리, 자동 시험 통과. 사진 모음은 `Captures/crouch_check/summary_crouch.jpg`입니다.

### 18-2. 남은 발 미끄러짐 고침(사용자 지시 "남은것도 고치고")
- 진단: 시험에 단계 이름 추적(`ShadowProtocolHumanProbe.TraceActs`, 단계마다 처음 `TraceActFrames`프레임)과 웅크려 멈췄다 옆·뒤로 출발하는 단계를 더했습니다. 추적 줄에 발끝 붙잡기 세기 `p`(pinW)도 찍습니다.
- 원 돌기(`CharacterProceduralPose.FeetPass`): 몸이 돈 각도(yawErr > 40°) 때문에 발이 바닥에 디딘 채 놓이면, 놓기 첫 0.08초는 바닥에 눌러 둔 채(plantK) 발끝 붙잡기만 먼저 빠져서 발끝이 1~2.9cm씩 2~3프레임 쓸렸습니다.
  - 고침: 그렇게 놓인 발(`liftFirst`)만 다음처럼 처리합니다. 다른 이유로 놓인 발에도 적용했더니 경사로 내리막에서 무릎 교차 4프레임이 생겨 범위를 좁혔습니다.
    - 바닥에 누르지 않습니다.
    - 호 높이를 놓기 진행에 바로 비례시킵니다.
    - 진행 `stepLiftFirst`(0.15)까지는 수평으로 옮기지 않고 발끝을 붙잡습니다. 그 뒤 0.2에 걸쳐 붙잡기를 뺍니다.
- 발끝 떼기(직진 걸음마다): 들려서 놓는 첫 프레임에 붙잡기가 절반으로 줄며, 바닥 2cm 안인 발끝이 1.1~1.6cm 밀렸습니다.
  - 고침: 놓기 진행 30% 안에서, 발끝이 바닥 1.5~3cm 안이면 붙잡기를 유지합니다. 시간과 높이 둘 다로 제한한 이유는, 8차처럼 놓는 내내 붙잡으면 따라잡는 발이 끌리기 때문입니다.
- 결과(`Captures/crouch_check/playtest_report_crouch9.txt`)
  - 웅크려 걷기: 디딘 발 미끄러짐 34프레임(최악 2.9cm) → 1프레임(1.0cm)
  - 사람처럼 조작: 이상 없음(예전 3~4프레임)
  - 경사로: 이상 없음(예전 1~2프레임)
  - 동작 보정 뼈 튐은 같은 수준(사람처럼 조작 182, 경사로 168, 웅크려 걷기 201)

## 19. 2026-12-11 직접 플레이 점검·보안 점검 (사용자 "직접 돌려서 문제점없는지 확인하고 보안 이슈 있을만한거 찾아봐")

- 플레이(원격 접속이라 화면 조작 권한을 받을 수 없어, 실제 입력으로 끝까지 가는 자동 플레이로 대신함. 빌드 19)
  - 둘러보기 115초 214m, 기술 시험 문제 0, 홀 잠입·사무동 잠입 모두 발각 0으로 결말까지, 자동 시험 PASS, 모든 실행 예외 0.
  - 카메라 붙음: 원인은 등이 벽에 닿은 채 방향을 틀 때 뒤 공간이 0~0.09m라 카메라가 순간 머리 쪽으로 오는 것이다. 그 뒤 머리 위로 들어 올리는 대체 동작이 이어진다.
    - "30회"는 매 프레임 센 숫자로, 4분 동안 합계 약 0.4초(한 번 0.07초 안팎, 6곳)다. 카메라 구조를 바꾸면 위험이 더 커서 고치지 않았다.
    - `ThirdPersonCamera.DebugState`(진단 문자열, 요청할 때만 만듦)를 PlayTour 보고서의 붙음 줄에 함께 싣는다. 그 안의 `피벗겹침`은 플레이어 자기 콜라이더도 세므로 늘 1이다(참고하지 말 것).
- 보안
  - 비밀값(API 키·토큰·개인 키): 저장소·작업 파일·Git 기록 모두 0. `.env`·키 파일은 무시 목록에 있다.
  - 게임 코드: 네트워크·외부 프로세스·역직렬화 없음. 저장은 설정값(PlayerPrefs)뿐이다.
    - 고침: 불러올 때 NaN·범위 밖 값을 메뉴 범위로 제한한다(`GameSettings.Safe`).
  - **개인 정보 노출(Windows 사용자 이름)**: 저장소 `alslxhrl7-web/shadowprotocol`은 공개다(로그인 없이 200).
    - 이미 올라간 LFS 102개(FBX 텍스처 경로, 제작 과정 PNG 메타데이터)와 `Tools/run_playtest.sh`에 `C:\Users\(이름)\...`가 들어 있다.
    - 12월 7일 배포 zip의 DLL 2개에도 PDB 경로로 들어 있다.
    - 고침 1: `ShadowProtocolBuild.StripPdbPaths` — 정식 빌드 뒤 Managed DLL의 PDB 경로를 파일 이름만 남기도록 같은 길이로 덮는다. 빌드 18·19에서 경로가 든 DLL 0개를 확인했다.
    - 고침 2: `run_playtest.sh`는 스크립트 위치로 프로젝트 경로를 찾는다.
    - 다시 조사한 결과, LFS 파일 대부분의 경로는 다른 PC 계정 `mbc`였다. 실명은 기록 전체에서 다음뿐이었다.
      - 원격: LFS `ghost7@Idle.fbx`, `ghost7@Idle2.fbx`, `Tools/run_playtest.sh`
      - 로컬 커밋 8개: `ghost7.fbx`가 하나 더 있음
    - **기록 다시 쓰기(사용자 지시 "기록 다시 쓰기", "강제 푸시 진행")**
      - 방법: 별도 복제본에서 `git fast-export` → 필터 → `git fast-import`. LFS 객체 3개는 실명 9바이트를 `user_____`로 같은 길이 치환(새 oid). `run_playtest.sh` 옛 판은 `user`로 바꿨다.
      - 검증: 커밋 35개의 작성자·날짜·메시지·순서가 같고, 바뀐 파일은 4개뿐이며, 새 기록 전체(LFS 포함) 실명 0.
      - 원격 main `afcbcdb` → `672d320`으로 강제 푸시했다(`--force-with-lease`). 아직 올리지 않은 로컬 커밋 8개는 올리지 않았다.
      - 로컬 main `9fffc1e` → `7b32cd5`(`git update-ref`, 작업 파일과 스테이징 유지).
      - 작업 파일 `ghost7.fbx`, `ghost7@Idle.fbx`, `ghost7@Idle2.fbx`도 같은 치환을 했다. 원본은 스크래치 `rw/wt_backup`에 있다.
      - 한계: GitHub는 옛 커밋을 커밋 번호로 한동안 보여 줄 수 있고, 옛 LFS 객체 2개도 저장 공간에 남는다. 완전히 지우려면 GitHub 지원팀에 요청하거나 저장소를 지우고 다시 만들어야 한다. 로컬 `.git`(reflog·LFS 보관본)에도 옛 객체가 남아 있다(로컬 전용).
      - 블렌더에서 FBX를 다시 내보낼 때는 경로가 들어가지 않게 path_mode를 STRIP으로 하거나, 내보낸 뒤 같은 치환을 할 것.
    - 새 zip을 만들면 12월 7일 zip은 쓰지 않는다.
  - 커밋 작성자 주소(gmail)도 공개 기록에 있다. GitHub noreply 주소로 바꿀지는 사용자가 정한다.

## 20. 2026-12-11 도전 과제·최고 기록 (사용자 "1등 상 탈 확률을 올려서 작업해")

- 이유: 공모전 평가(완성도·문제 해결·VARCO는 강함, 다시 하고 싶게 만드는 장치가 약함). 본선 심사위원이 모두 게임을 출시한 대표라 "한 판 더"를 부르는 장치가 점수에 직결된다고 봤다.
- `Challenges.cs`(새 파일): 과제 7개. 서로 부딪히게 짰다(한 판에 다 못 깸).
  - 유령(들키지 않기), 그림자(아무도 안 쓰러뜨리기), 번개 손(`parTime` 210초 안), 기록 수집가(쪽지 전부), 휘파람 연주자(휘파람 유인 2번), 사냥꾼(몰래 제압 4명), 두 개의 결말(여러 판에 걸쳐)
  - 승리 순간 `GameManager.Win`이 `Challenges.Record`를 한 번 부른다.
  - 저장(PlayerPrefs `sp.ach`, `sp.best.time`, `sp.best.grade`, `sp.endings`)은 사람이 할 때만 한다. 배치 모드·`-autotest`는 판정·표시만 하고 저장하지 않는다.
  - 휘파람 유인: `StealthSkills.Whistle`에서 8m 안에 깨어 있는 경비가 있으면 센다. `PuzzleState.NewRun`(처음부터 다시)에서 0으로 돌린다.
- 화면: 결과 화면 등급 아래 오른쪽 칸에 과제 목록을 둔다(이번 판 달성 ● 밝게, 예전 달성 ● 흐리게, 미달성 ○, 처음 달성 NEW). 최고 등급·기록 갱신 문구도 함께 띄운다(로그 폭 1050 → 770). 타이틀 부제 아래에 "도전 과제 n/7 · 최고 등급 · 최고 기록" 한 줄을 띄운다(기록이 있을 때만).
- 확인(빌드 20): 홀·사무동 잠입 결말까지, 기술 시험 문제 0, 자동 시험 PASS, 예외 0. 결과 화면 사진에서 배치 확인(`[Challenges]` 로그: 홀 2/7).
  - 타이틀 한 줄은 자동 시험이 저장하지 않아 사진으로는 확인하지 못했다. 사람이 한 판 깬 뒤 확인할 것.

## 21. 2026-12-11 플레이 점검 6건 수정, VARCO 동작 5개, 이야기 4판 (사용자 "다 고쳐", "그다음에 바르코에서 에니메이션 받아 만들고 분위기에 맞는 스토리를 적어")

- **고친 것 6개**(마우스·키보드 대역 플레이로 찾은 것, 제작 일지 `gaps` 절에 전후 사진):
  1. 경비 머리 위 초록 공: `GuardStatusIndicator` — 평온한 순찰이면 숨김, 크기 0.11.
  2. 고스트 비전 야드 어둠: `StealthSkills` 비전 postExposure +0.25, contrast −5, LiftGammaGain gamma (1,1,1,0.3). 비전을 끈 화면 어둠은 그대로.
  3. 금고 장면 안내 겹침: `GameUI` 이야기 카드가 떠 있으면(`storyTimer > 0.3`) 행동 안내 숨김. 조작 도움말도 카드가 걷힐 때까지 미룬다(시간도 멈춤 — 프롤로그 카드 왼쪽 아래와 30px 겹쳤다).
  4. 회색 경사판: `Tools/gen_ramp_texture.py`(다이아몬드 미끄럼 방지 철판 512px + 노멀) → `ShadowProtocolScenePolishRamps`(ScenePolish의 Interior 다음): Ramp_W·E에 철판 재질(0.6m 반복), 노란 안전 도장 옆판, 0.45m 간격 턱. 충돌·NavMesh 그대로.
  5. 가림 물체 유령 겹침: `ThirdPersonCamera` occluderAlpha 0.1, 미니맵 범례 바탕.
  6. 좁은 곳 카메라: `ThirdPersonCamera` AutoSteer(마우스를 놓으면 이동 방향을 따라감, 양옆 뒤 공간을 재서 넓은 쪽으로), 옆 후보에 가운데(0, ±0.3) 추가. **남은 것**: 금고 문을 막 나서는 1초 남짓 벽을 봄(봇이 매 프레임 시점을 120°/s로 돌리는 순간).
  - 시험(빌드 23, 다른 게임 AzurPromilia가 GPU를 함께 써서 프레임 수치는 무효): 홀·사무동 발각 0 승리, 카메라 바짝 붙음 홀 0 / 사무동 5(전 23~30) / 둘러보기 2(전 12), 기술 시험 문제 0, 자동 시험 PASS, 모든 판 예외 0.
- **VARCO 동작 5개**(50포인트): 로봇 리그 흐름(공성계 7ad40a1c)의 리그·Generate3D 결과가 cancelled라 새 동작을 못 받는다 → Untitled 흐름 394d7222의 성공한 요원 리그(d066a59b)에 Animate 노드 5개: forward_vault04 / obstacle_vault06 / forward_vault05 / forward_throw / kneeling_left_turn. 원본은 `ArtSource/Characters/ghost7/01_varco_source/agent_rig/`.
  - 옮기기: `02_blender_work/scripts/add_clips_agent.py` — 로봇 원본 리그(ghost7_rigged.fbx)와 요원 리그의 부모 기준 쉼 자세 차이 `CORR_b = QR_b⁻¹ · QA_b`를 회전 키마다 앞에 곱한다(배율 1.803, 보정 뼈 13개: 아래팔 15°, 목 7°, 허벅지 5.9° …). 내보내기 Vault / VaultHand / Vault2 / Throw / KneeSlide(05_final_export, 예전 클립은 `_backup_clips_20261211_agent/`).
  - 한때 던지기를 로봇 클립(Trim 16~80)으로 바꿨다가, 사용자 지시 "던지기 빼버리고 … 게임에서도 빼"로 **던지기 기능을 통째로 뺐다**(아래). 그래서 지금 게임에 들어간 새 VARCO 동작은 없다. 옮긴 클립(05_final_export의 Vault·VaultHand·Vault2·Throw·KneeSlide)은 나중에 쓸 수 있게 남겨 둠.
  - 뛰어넘기를 바꾸려면: `ParkourMotionData` 다시 굽기, `ShadowProtocolParkourTiming` 구간·최고점, `CharacterProceduralPose.ApplyVaultFix` 손 짚기 보정 끄기. KneeSlide는 다리를 치켜드는 과장 자세라 슬라이딩에 쓰지 않는다.
- **던지기 기능 제거**(사용자 "던지기 기능 통째로"): `PlayerTools.ThrowingEnabled = false`(줍기·조준·클릭·G 입력이 쉰다, `ThrowAt` API와 `ThrownObject`·`ThrowablePickup` 클래스는 남김), `startThrowables`·체크포인트 기본 0, 씬 생성기는 병/캔을 만들지 않음, 지금 씬은 `-executeMethod ShadowProtocol.EditorTools.ShadowProtocolRemoveThrowing.ApplyBatch`로 Throwables를 지우고 저장(애니메이션 Setup도 다시 — 로봇 던지기 클립을 지웠으므로). 화면 왼쪽 아래 "던질 물건" 줄 → "Z 휘파람 · E 제압 · F 끌기", 조작 설명·도움말·만든 사람 화면·고스트 비전 설명에서 던지기 문구를 뺌. 유인은 휘파람(Z)만. `PlayTour.Skills`의 던지기 촬영 단계도 뺌.
- **이야기 4판 「한밤의 레시피」 누아르판**(`STORY.md` 맨 위에 바뀐 이유와 「분위기 (4판)」 절): 뼈대(떡볶이 비법 회수, 기절만, 결말 2개)는 그대로, 말투·장면을 비 그친 항구의 밤에 맞춤. 마더의 과거 「소리 없는 손」(마지막 금고 앞에서 배고픈 야근 경비 얼굴을 보고 손을 거둠 → 비법 마지막 줄), GHOST-7 = 마더가 거둔 일곱째. `StoryDirector` 프롤로그 카드(0.6초, 사진 없는 넓은 카드, `GameUI.ShowStoryCard(..., photo:false)`), 구역·첫 기절·첫 발각·금고·탈출·결말 대사, 경비 잡담 1줄 추가. 타이틀 부제·브리핑 첫 문단도 바꿈.
- **공모전 양식**: 바탕화면 `ShadowProtocol_AI활용_교육성과자료_제작일지.docx/.pdf`(13쪽, 생성 스크립트는 세션 스크래치 — 다시 만들 때는 이 절과 제작 일지 내용으로). 공모전 안내에 가산점 항목은 없고, "교육 전 경험·학습 과정·문제와 해결"을 평가한다고 명시 → 필수 제출물 "AI 활용·교육성과 자료" 본문으로 쓴다. `[참가자 작성]` 칸은 사용자가 채운다.

## 22. 2026-12-11 이야기 5판 「7번 창고」, 모든 동작 해부학 검사·지킴이 (사용자 "스토리를 게임분위기랑 맞추면 좋겠는데 스토리에 비해 좀 무거운거같고 그다음에 모든 동작에 사람이라면 절떄 나올수없는 구조인것을 고칠수있도록해")
- **이야기 5판**(질문 창 답 "이야기를 무겁게"): 화면은 그대로, 이야기를 잠입 스릴러로. `STORY.md` 전체 새로 씀(4판은 `Docs/story/STORY_4판_한밤의레시피.md`). 해령항 7번 창고 크레인 사고(11월 20일, 한도윤 의식 없음) — 벨로스는 "작업자 부주의"로 닫음 — 아르고스 원본 로그 #0417(02:14 안전 정지 해제, 삭제 요청 3회 거부)이 금고에 있고 아침 9시 폐기. 마더는 부두 분식집 사장·옛 「소리 없는 손」, 경비는 그날 같은 야드의 동료라 기절만. 결말 ① 마더에게 맡김(가족·변호사, 재조사) ② 모두에게 공개(크레인 멈춤, 뉴스). 12~15세 기준 유지.
  - 바뀐 곳: `StoryDirector`(대사·조각·잡담·금고·결말 29곳), `GameUI`(공개 카드 그림 "ARGOS #0417", 선택 창, 타이틀 부제, 브리핑, 지도 "◆ 기록 금고", 결과 화면 "판정: 보류"), `GameManager` 목표·배너, `StealthSkills` 근거 문구, `Tools/gen_interior_textures.py`(신문·보안 수칙·포스트잇·화이트보드·아르고스 화면, `recipe_card.png`=로그 출력지, `recipe_tin_label.png`=봉인 라벨 — 파일 이름은 재질 참조 때문에 그대로). 내부 로그·시험 이름표의 "레시피"는 그대로 둠.
- **해부학 검사** `AnatomyCheck`(런타임 공용) + `Editor/ShadowProtocolAnatomyAudit`(`-executeMethod ShadowProtocol.EditorTools.ShadowProtocolAnatomyAudit.RunBatch`, 메뉴 ShadowProtocol/Anatomy Audit): 씬의 주인공·경비·반장 컨트롤러의 모든 클립을 1/30초마다 놓고 잰다. 결과 `Captures/anatomy_audit/report.txt`와 걸린 항목마다 최악 프레임의 뼈대 그림(앞·옆, `_전`/`_후`, 파일 이름에 클립 번호 — 이름 같은 mixamo.com 두 개 구분).
  - 기준 방향은 스킨 메시 bindposes의 바인드 자세(경비 FBX는 bindposes가 비어 프리팹 기본 자세로 대신). 앞=오른쪽×위, 발끝으로 앞 방향 확인.
  - **무릎·팔꿈치(2판)**: 굽는 면 = 세 관절 위치로 정한 면. 기준 = 골반(다리)·가슴(팔)의 지금 회전으로 옮긴 바인드 굽는 면을 윗마디 방향까지 최소 회전(스윙). 둘 사이 윗마디 축 둘레 각 = 허벅지·위팔을 제 길이 축으로 돌린 각(굽힘 25° 이상일 때). 반대로 꺾임은 굽힘 45° 미만에서 기준 면으로 잰다. 팔을 어깨 높이보다 45° 넘게 들면 위팔 돌림 기준이 흔들려(Codman 역설) 재지 않는다.
    - 1판은 윗뼈 로컬 축으로 재서 아바타의 비틂 분배(`armTwist/upperLegTwist 0.5`)를 "옆꺾임"으로 잘못 셌다 — Fable 5.2 독립 검증이 짚음. 1판 89프레임 중 팔꿈치 옆꺾임 대부분, 경비 HitFall, Throw가 거짓 경보였다. 2판에서 머리 위 내려치기(Attack2·3) 122°도 Codman 역설 거짓 경보로 확인(그림에서 정상 자세).
  - 문턱(`AnatomyCheck.Limits.Human`, 줄이려고 바꾸지 말 것): 무릎·팔꿈치 반대 꺾임 12°, 허벅지 돌림 70°(사람 최대 약 45°), 위팔 돌림 120°(약 90°), 고관절 굽힘 140°/젖힘 35°/벌림 60°/모음 35°, 허리 비틂 60°/옆 45°/뒤 50°, 목 돌림 85°/숙임 75°/젖힘 70°/기울임 50°, 손목 100°, 손·팔꿈치 몸통 뚫음(반지름 55%), 두 다리 서로 뚫음 4cm. 비틂·고개 돌림은 오른쪽 축으로 잰다.
  - 결과(2판): 3,337프레임 중 55 걸림 — 주인공 46(Attack1 왼 무릎이 몸 기준 123° 돌아감+반대 27° 꺾임 = 무릎이 옆으로 접힘, JumpStab 왼 무릎 87° 돌아감·다리 벌림 64°, mixamo.com 왼 손목 120°, Roll 손목 105°, HitReact 고개 젖힘 77°·무릎 반대 13°), 반장 HitReact 고관절 젖힘 38° 9, 경비 0. 지킴이를 건 뒤 1(주인공 HitReact 고개 젖힘 — 고개를 되돌리면 가슴 기준이 같이 움직이는 경계 값).
  - 한계(Fable 검증): 편집기 검사는 원본 클립만 잰다. 게임에서 나가는 자세(발 고정·웅크림 보정 뒤)는 지킴이 기록(`AnatomyLimiter.Report()`)으로 본다. 반장 고관절 38°/35°, Roll 손목 105°/100°, 고개 77°/70°는 뼈 기준틀 오차(수 도) 안쪽이라 경계 값이다. 손목 120°는 축과 무관한 각이라 진짜일 가능성이 높다.
- **해부학 지킴이** `AnatomyLimiter`(`[DefaultExecutionOrder(900)]` LateUpdate, 씬이 열릴 때마다 주인공·경비 Animator에 스스로 붙음, 씬 파일은 그대로, **화면에 보이는 인물만** 고침): `AnatomyCheck.Correct(limits, 2f, dt)` — 넘은 만큼만(+2° 여유) 되돌리고, 고칠 양은 시간에 거른다(올라갈 때 약 0.05초, 내려갈 때 0.1초 — 문턱을 넘는 첫 프레임 튐 방지). 무릎·팔꿈치 돌아감은 뿌리→끝 축 둘레로 가운데 관절을 돌려(무릎 방향 IK) 발목·손목 위치와 발·손 세계 회전 유지. 반대 꺾임·고관절 보정은 발·손이 조금 움직인다(발 고정 뒤에 돌므로 다시 붙이지 않음 — 걸리는 클립은 전투·피격뿐). 끄기: `AnatomyLimiter.Enabled = false`.
- **화면 밖 경비 회전 누적(기존 버그, Fable 검증에서 발견)**: 경비 애니메이터가 `CullUpdateTransforms`라 화면 밖이면 뼈를 덮어쓰지 않는데, `CharacterProceduralPose.AssistPose`가 매 프레임 가슴·목·머리에 둘러보기 회전을 더해 고개가 178°까지 돌아가 있었다(빌드 26 자동 시험 4,297회 "고침"의 원인). `CulledAnimator()`로 보이지 않으면 `AssistPose`를 건너뛴다.
- **전투 시험** `-autotest-combat`(`PlayTour.Combat`): 홀 경비 앞에서 전투에 들어가 가상 입력으로 공격 연타·4초마다 구르기, 30초. `combat_report.txt`에 재생된 주인공 동작(0.1초 표본)과 지킴이 기록. `run_cam.sh`의 `이름:combat`.
- **게임 이름 변경(2026-12-11, 사용자 결정)**: SHADOW PROTOCOL → **「GHOST-7 : 7번 창고」**(제목 GHOST-7, 부제 7번 창고). 타이틀(`GameUI` 749~752행), 만든 사람 화면(1204행), `PlayerSettings.productName = "GHOST-7"`, 실행 파일 `Builds/Windows/GHOST-7.exe`(Dev도), 공모전 문서 01~05·STORY.md 제목. 프로젝트 폴더·git·네임스페이스·메뉴·로그 태그 `[ShadowProtocol]`·팀명은 그대로.
  - productName이 바뀌어 PlayerPrefs(레지스트리)·persistentDataPath가 새 자리 → 이 PC의 도전 과제·최고 기록·감도 설정이 처음부터(심사 PC는 영향 없음). 옛 이름 빌드는 삭제함(사용자 지시 "빌드 생성할때마다 그이전에 빌드는 지워" — 아래 23절). 한때 `Builds/_old_ShadowProtocol/`로 옮겼던 것도 지움(제출 압축에 섞이지 않게, 지워도 됨).
- **지킴이 끄기 실행 옵션** `-no-anatomy`(성능 비교용, `AnatomyLimiter.Boot`). 빌드 30 홀 켬·끔 번갈아: 25.9 / 18.7 / 18.1 / 18.3ms → 지킴이는 프레임에 영향 없음(첫 판만 느림 = 빌드 직후 첫 실행 준비로 추정).
  - 빌드 29 홀 100~117ms는 여러 번 다시 돌려도 나왔고 원인 미확인. 끊김이 6.94ms(144Hz) 배수라 수직 동기 켠 채 GPU가 다른 프로그램(사용자가 켜 둔 AzurPromilia — 넥슨 보안 때문에 nvidia-smi 목록에 안 보임)에 밀린 모양.
  - 우리 게임이 꺼져 있을 때도 GPU 전체 사용률 35~54% → 그만큼이 다른 프로그램 몫. 정확한 손해는 그 게임을 끄고 같은 시험을 돌려야 확정된다(지금은 추정만).
  - **대조 실행(빌드 31, 그 게임이 꺼진 상태)**: 같은 홀 시험 13.4~13.6ms(켜져 있을 때 18.1~18.3ms) → 그 게임이 프레임당 약 4.8ms(약 26%)를 가져갔던 것. 우리 게임이 꺼진 동안 GPU 사용률 12~17%. 지킴이 켬·끔 차이는 0.1ms.
- **Fable 5.2 2차 검증 뒤 고침**
  - 무릎·팔꿈치 되돌림 목표를 문턱(68°) 바로 아래가 아니라 사람 범위로: 돌림이 `hipRotSoft 35°`를 넘으면 `hipRotCap 45°`를 향해 tanh로 부드럽게 누른다(어깨 90→110°). 재는 문턱(70·120°)은 그대로. 다리도 허벅지가 110° 넘게 접히면 돌림을 재지 않는다(팔의 Codman 역설과 같은 이유).
  - 고관절 굽힘·젖힘·벌림·모음 보정에도 시간 거르기(한 프레임에 33° 돌려 발이 튀던 것). 일시정지(dt=0)에는 지난 양 유지(튀지 않게), 검사기는 dt<0(바로). 거르기 칸을 문자열 키 → 번호 배열.
  - 두 다리가 서로 뚫으면 허벅지를 바깥으로 벌려 뼈 축 사이 5cm로(안전망). 원인은 `ApplyStealthCrouch`: 보폭을 앞뒤로만 줄여 한 줄로 딛는 클립에서 발이 엇갈림 → 두 발 좌우 간격 하한 `crouchMinFootGap 0.17m`.
  - 공격·구르기 때 발 고정 놓기: 고정점이 클립 발에서 20cm 넘게 남은 발일수록 빨리 놓음(최소 `lockReleaseMotion`의 35%) — 칼 런지 뒷발이 옛 자리로 끌려 고관절 65.8° 젖혀지던 것.
  - 끌기(`GuardDragLift`): 골반을 두 고관절을 잇는 축으로만 굽힘(`LiftJointAxis`) — 아무 축으로 돌리면 옆구름·수평 돌림이 고관절 돌림이 되어 끌리는 경비 무릎이 77~79° 돌아갔다.
  - 끌기 시작은 기절체가 다 쓰러진 뒤(`GuardAI.Settled`, 기절 + FallDelay + 1.5초)에만 — 그 전에 잡으면 팔을 든 채 서 있는 몸을 끌어 두 인물이 겹쳤다(사무동 사진). 봇의 `Drag(true)`는 잡힐 때까지 최대 4초 기다린다.
  - 전수 검사에 "실전 조건"(1/30초씩 이어 재생하며 `Correct(…, 1/30)`) 추가, 문턱 아래 부드러운 눌림 횟수도 적음. 6차: 48/3337 → 지킴이 뒤 1, 실전 조건 5(Attack1 첫 0.1초 3프레임 등 — 거르기가 따라가는 동안). 걷기·웅크림 클립에는 부드러운 눌림 0.
  - 전투 봇: 3m 안 경비가 내려칠 준비(`GuardCombat.WindingUp`)면 막는다, 맞은 시각 기록(7초 만에 쓰러지던 것은 봇이 공격만 연타한 탓).

## 23. 2026-12-11 밤 — 구르기 다리, 탈출 경고등, 주인공 윤곽 빛·시선, 서쪽 부두 (사용자 "지금걸로 본선갈수있겠나", "부족한부분은 알아서올리고 저번에 보여준 영상이상은 되야", "공간이 창고 한 곳… 인물 동작과 표정 … 그부분을 해결해")
- **빌드 규칙(사용자 지시)**: 새 빌드를 만들 때마다 이전 빌드는 지운다. `ShadowProtocolBuild`가 BuildPlayer 직전에 출력 폴더를 통째로 지운다(보관 폴더 만들지 않음). 옛 압축본(`Builds/…20261207b.zip`, Downloads의 `…20261207.zip`)은 2026-12-12 사용자 지시로 지웠다(다른 곳에도 게임 압축본 없음).
- **비·젖은 바닥은 넣지 않는다**(12월 9일 지시 "비는 필요 없고 밤이라는 것만 보이게", 12월 11일 "왜젖어있어야 하지?"). 문서·프롤로그의 "비는 그쳤고"·"비 그친"·"젖은" 표현을 지움(`STORY.md`, 01 소개서. `StoryDirector` 97행 프롤로그 문장은 "바람은 잦아들었고"로).
- **고관절 각 뒤집힘**: `AnatomyCheck`의 sag(앞뒤 굽힘)가 atan2 경계(±180°)에서 뒤집혀 깊은 굽힘이 "뒤로 젖힘 169.5°"로 읽혔다 → `if (sag < -120f) sag += 360f`(Measure·Correct 두 곳).
- **지킴이 최악 값의 맥락**: `AnatomyLimiter.WorstAt` — 최악 값이 갱신될 때 가장 비중 큰 클립 이름·진행률·전환 중 여부를 같이 적는다(`@ Roll 0.56`). 이것으로 전투 시험의 큰 위반이 전부 구르기(Roll 0.44~0.93)에서 나오는 것을 확인.
- **구르기는 클립 다리 그대로**(`CharacterProceduralPose.RestoreClipLegsWhenTumbling`): 몸이 거꾸로 도는 동안 발 고정·바닥 맞춤·가동 범위 보정이 "서 있는 사람" 기준으로 다리를 비틀었다. AssistPose 맨 위에서 클립 다리 6뼈 회전을 저장(`CaptureClipLegs`)하고, 몸통이 60° 넘게 기울었거나 `PlayerCombat.Dodging`인 동안 마지막에 그 값으로 되돌린다(끝나면 0.15초에 걸쳐 보정으로 복귀). 빌드 33(몸통 기울기 조건만): 무릎 144.1° → 134.9°로 덜 줄어 Dodging 조건을 더했다.
- **탈출 경고등** `EscapeAlarmFX`(씬 수정 없음, 실행 옵션 `-no-alarmfx`): `MissionPhase.Extract`가 되면 홀 천장 4곳(x ±8, z −6·5.5)과 홀 서쪽 바깥벽 2곳의 붉은 경광등이 돈다(스포트 2개씩, 620cd, 그림자 없음, 안개 기여 3.6). 잠입 구간(푸른 달빛·따뜻한 작업등)과 탈출 구간(붉은 빛줄기)의 화면이 달라진다. 이야기의 "기록 회수 → 곧 수색조가 홀을 뒤진다"와 맞음. 노출 판정은 `LightZone`으로 계산하므로 판정에는 영향 없음.
- **주인공 윤곽 빛** `CharacterRimLight`(씬 수정 없음, `-no-rim`): 카메라 반대편 위에서 인물 레이어(1번 비트)만 비추는 차가운 스포트 26cd + 슈트 발광선 2.2배. 정면 보조광은 올리지 않는다(2026-11-24 "왜 캐릭터가 뿌옇게 나와?").
- **주인공 시선**(`CharacterProceduralPose.PlayerLook`, `playerLook`): 가면이라 표정이 없으니 무엇을 의식하는지를 고개로 보여 준다. 11m 안·앞쪽 반구의 깨어 있는 경비를 고개로 따라보고, 없으면 카메라가 보는 쪽으로 55%만 돈다(최대 50°, 몸통 20%·목 35%·머리 45%). 암살·제압·뛰어넘기·슬라이딩·구르기 중에는 쉰다. 경비는 예전부터 상태별 고개 돌림이 있음.
- **서쪽 부두** `Editor/ShadowProtocolScenePier.cs`(`ShadowProtocolSceneBuilder`의 partial, `ScenePolish.Apply`가 `PierPrepare`·`BuildPier`를 부름 — 다시 돌려도 같은 결과)
  - 약점 "공간이 창고 한 곳"의 답. 흐름: 부두(검은 바다·화물선 불빛) → 서쪽 울타리 출입문 → 야드 → 창고 → 탈출(붉은 경고등) → 부두의 오토바이.
  - 좌표: 안벽선 `QuayX = −60`, 놀이 구역 x −60~−40.4 · z ±20.4, 출입문 z −5.83~−2.91(울타리 모듈 기둥 간격 2.914m의 한 칸), 바다 수면 y −1.7, 시작·탈출 `PierStart = (−56.5, 0, −13)`(`LevelLayout.StartPos`·`GameUI.extractPosition`·`BotRoutes.Start`도 같은 값, 지도 `mapMin.x = −61.5`).
  - 만드는 것: 바닥(VARCO `env_floor` 모듈 50장)·안벽·갓돌·계선주·방충재, 바다(HDRP `WaterSurface`, Pool 종류 = 잔물결만, 모의 해상도 Low64, `supportWater` 켬 + 볼륨 `WaterRendering`), 건너편 안벽과 보안등 줄(실제 조명 4개가 물 위 빛길), 정박한 화물선(선체·뱃머리 쐐기 메시·거주구 창 불빛·선교·굴뚝·갑판 컨테이너·뱃전 조명 4개·계류줄·현문 사다리), 컨테이너 크레인 1기(놀이 구역 북쪽 밖, 매달린 컨테이너·투광등 2개·항공 장애등), 야적 컨테이너 16개(색 변형 4종: 컨테이너 텍스처의 붉은 칠만 색상 바꿔 `*_navy/green/grey/ochre.png` 생성), 출입문(울타리 한 칸 걷어 냄 + 열린 철문), 마더의 오토바이(도형 조립), 가로등 3개(VARCO `env_lamp`)와 밝기 구역.
  - 합쳐 둔 메시(`Environment/GroundModules`·`FenceModules`)에서 일부 삼각형만 걷어 내는 도우미 `PierCutMesh`(잘린 메시는 `Materials/Polish/PierMeshes.asset`). 보이지 않는 경계벽 `Bound_W`를 문 남쪽 조각으로 줄이고 북쪽 조각·부두 경계·바닥 충돌체는 `Level/Pier` 아래(길찾기 굽기에 들어감). 끝에 `NavMeshSurface.BuildNavMesh()` 다시 구움.
  - 실행 중: `PierRuntime`(`-no-water`로 바다 끔, 탈출 단계에 오토바이 전조등 켜짐 — 이야기 "오토바이 시동 걸어 놨어").
  - 씬 조사 도구 `Editor/ShadowProtocolSceneDump.RunBatch` → `Captures/scene_dump.txt`(씬은 바꾸지 않음).
  - 봇 경로·둘러보기·고정 시점(22~26번 부두)을 새 시작 지점에 맞춤. 목표 문구 "서쪽 부두의 오토바이(녹색 표시)로".
  - **한계(솔직히)**: 화물선·크레인·오토바이는 도형 조립이라 가까이서 보면 단순하다(밤·거리·조명으로 가림). VARCO로 화물선·크레인·오토바이 소품을 뽑아 바꾸면 품질과 VARCO 비중이 같이 오른다 — 포인트를 쓰므로 사용자 확인 필요.
- **VARCO 사용 범위 정정**: "주인공만 VARCO"가 아니다. 인물 3종, 동작 다수(달리기·걷기·웅크림·구르기·공격·막기·피격·제압, 경비 동작 전부), 환경 모듈 8종, 컨테이너가 VARCO. **예외**: 주인공의 뛰어넘기·슬라이딩 2개는 Mixamo 클립을 옮겨 다듬은 것(`ArtSource/Mixamo/`, `Editor/ShadowProtocolMixamoBake.cs`) → 02 문서의 "외부 에셋 안 씀" 문장을 사실대로 고침.
- **성능 측정 주의**: 2026-12-11 밤 빌드 34·35 측정 때 사용자 PC에서 다른 게임(`sp26-cod.exe`)이 GPU를 76~89% 쓰고 있었다 → 그때의 프레임 시간(시점별 17~27ms)은 무효. 빌드 34 첫 실행에서 D3D12 장치 멈춤(887a0006)으로 한 번 죽었고 바로 다시 돌리니 정상 — 그 게임과 그래픽 메모리(6GB)를 다툰 것으로 추정(미확정). GPU가 빈 상태에서 `-no-water` 켬·끔 대조와 첫 실행 안정성을 다시 확인해야 한다. → **빌드 36(그 게임이 꺼진 뒤)**: 빌드 직후 첫 실행 고정 시점 촬영 정상(사진 24장, 부두 시점 GPU 9.1~12.2ms, 기존 구역 9.8~12.8ms — 빌드 31과 같은 수준이라 바다 비용은 측정 오차 안). 단 빌드 35는 물 설정을 바꾼 직후(드라이버 셰이더 캐시 비어 있음)였고 36은 캐시가 차 있었으므로, "캐시가 빈 첫 실행"만의 문제일 가능성은 아직 배제 못 함 — 다른 PC나 드라이버 캐시를 비운 상태의 첫 실행 확인이 남음.
- **사운드(사용자 지시 "사운드 필요한 목록 적어놓고 바르코 사운드에서 뽑아봐")**
  - 목록: `Docs/SOUND_LIST.md`(우선순위 1 = 20개, 2 = 15개, 프롬프트 포함). 지금 소리 29개는 전부 코드 합성(`Editor/ShadowProtocolAudioBuilder`)이고 환경음이 하나도 없다.
  - VARCO Sound(`sound.varco.ai`)는 VARCO 3D 연결 도구에 없는 별도 서비스. 포인트도 따로(무료 매달 1,000 = 약 20회, 글→효과음 3개 · 음악 2개). 로그인(구글·카카오·디스코드) 필요 — 로그인 없이도 첫 화면에서 체험 생성은 되지만 내려받기가 없다(미리듣기 음원을 우회해 뽑지 않음). MCP(`https://sound.varco.ai/api/mcp`)는 유료 플랜만.
  - 받는 구조: `Scripts/VarcoSound.cs` — `Assets/ShadowProtocol/Resources/VarcoAudio/이름.wav`(변형은 `_0 _1 …`)를 이름으로 꺼냄(`VarcoSound.Any/First/Set/PlayAt`). `AmbienceDirector`(스스로 붙음, `-no-ambience`)가 구역(부두 x<−40.4 · 야드 · 창고 · 서버실)에 따라 환경음 4개를 섞고, 탈출 단계에 경보 버저·오토바이 공회전을 켠다. 발소리·기절·무전·UI 칸은 파일이 있으면 바꿔 끼움. 파일이 없으면 아무 일도 하지 않는다(지금 상태).
  - (2026-12-12 완료, 24절 참고) 위의 "무료 1,000포인트"는 틀린 가정이었다 — 계정은 MAX 요금제.

## 24. 2026-12-12 VARCO Sound 음원 생성 · 저장 · 게임 연결 (사용자 "바르코 사운드에서 뽑아봐", "내가 클릭안해도 저장해놓고 다 넣어놓고 나중에 내가 한번에 들을수있게 해놔 각장면별로 해서")

- **한 일**: 효과음 34종(후보 102개) + 음악 5곡(후보 10개)을 VARCO Sound에서 만들고, 전부 내려받아 가공해 게임에 넣었다. 포인트 2,750 사용(남은 포인트 약 80,600, MAX 요금제).
- **파일**
  - 원본 `VarcoSoundRaw/`(커밋 안 함) → `Tools/VarcoSound/process.py` → `Assets/ShadowProtocol/Resources/VarcoAudio/`(wav 126 + ogg 5).
  - `Tools/VarcoSound/manifest.py`: 목록 · 종류 · 프롬프트 · 장면 구성. `build_listen.py`: 장면별 듣기 페이지.
  - `Scripts/Editor/ShadowProtocolVarcoAudioImport.cs`: 가져오기 설정(음악은 스트리밍, 반복 소리는 압축, 3D 소리는 모노).
- **코드**: `VarcoSound`(PlayUI · PlayAt · 지연 재생), `AmbienceDirector`(끌기 · 레이저 · 먼 소리 추가), `VarcoMusicDirector`(상황별 음악 한 곡씩, 합성 음악은 `AudioManager.MusicMuted`로 끔). 키패드 · 배전반 · 파쿠르 · 전투 · 제압 · 쪽지 · 버튼 · 금고 · 결말 · 고스트 비전에 재생 자리를 넣었다. 파일이 없으면 모두 옛 합성음으로 돌아간다.
- **가공 규칙**: 반복 = 크기가 가장 고른 후보 + 끝과 앞머리 교차. 경보는 뚜렷한 주기가 없어 같은 방식으로 이었다. 한 번 나는 소리 = 소리 난 구간만, 후보마다 두 개까지 변형. 발소리 = 낱개 8개.
- **한계(숨기지 않는다)**: 소리를 직접 들을 수 없어 **파형 수치로만 골랐다.** 듣기 페이지에서 사용자가 듣고 바꿀 것을 정해야 한다. 원본 후보는 페이지에 모두 있다.
- **걸린 문제**
  - 앱 내장 브라우저는 내려받기마다 저장 창 → 크롬 확장으로 받음(라이브러리 한 쪽 10개, 쪽 버튼으로 넘김, URL의 `?page=`는 무시됨).
  - VARCO가 붙이는 이름이 겹침(boot_step, keypad_beep) → 받은 순서와 ` (1)` 접미사로 구분(`organize.py`는 스크래치에 있음, 대응표는 `manifest.py` 순서의 역순).
  - 긴 OGG를 한 번에 쓰면 libsndfile이 스택 넘침으로 죽음 → 0.5초씩 나눠 쓴다(`write_long`).
  - "발소리 한 번"을 시켜도 7초짜리 여러 걸음이 나옴 → 낱개로 자른다.
- **빌드 37**(569.6MB, 오류 0): 잠입(hall) 탈출 t=246.6s · 발각 0, 전투, 플레이, 기술 시험 모두 exit 0 · 예외 0. 프레임 평균 13.9~14.0ms. 남은 문제 표시는 "카메라가 주인공에 바짝 붙음"(좁은 문틀, 예전부터 있던 것).
- **빌드 38**(실행 기록 줄 추가): `[VarcoSound] 이름 변형 N개`(이름마다 한 번), `[VarcoMusic] 곡 t=` → 빌드된 게임에서 환경음 4구역 · 음악 5곡 · 발소리 8개씩 · 키패드 · 금고 문이 실제로 불려 나오고, 음악이 제목(3.3s) → 잠입(7.7s) → 탈출(금고에서 기록을 꺼낸 127.6s) → 결말(257.7s)로, 전투 시험에서는 잠입 → 전투(9.2s, 탈출과 같은 곡) → 잠입(24.0s)으로 넘어가는 것을 기록으로 확인. 의심 단계 곡(`music_tension`, Threat 1)은 두 시험 모두 그 단계를 거치지 않아 전환을 보지 못했다(불러오기까지만 확인). 두 시험에서 불려 나온 이름은 39개 중 32개(나머지 7개는 그 경로에서 쓸 일이 없었다). **소리 자체는 들어 보지 못했다.**
- **그래픽 장치 멈춤(887a0006) 원인 좁힘**: 빌드 34 · 35 · 37에서 난 충돌 세 번은 모두 **고정 시점 시험(views)** 에서만 났다(4번 중 3번). 잠입 · 전투 · 플레이 · 기술 시험은 10번 넘게 0번. views만 "주인공을 바닥 아래 50m로 숨기고 30초 측정"을 하는데, 카메라가 따라 내려가 부두에서는 바다 밑에서 위를 보는 화면이 되고 vSync도 꺼져 있다. 윈도우 기록에도 같은 시각에 nvlddmkm 153(드라이버 시간 초과)이 세 번, 그 전에는 11월 17일 이후 없음. "첫 실행이라서" · "다른 게임 탓"이라는 예전 추정은 틀렸다. → `AutoTest`가 그 구간에 카메라를 제자리에 두게 고침(`hideCam`). 실제 플레이에서는 카메라가 바닥 아래로 갈 수 없어 같은 조건이 생기지 않는다(다만 물 렌더링이 왜 멈추는지 자체는 밝히지 못함).
- **빌드 39**(시험 코드 수정 뒤, 지금 `Builds/Windows`에 있는 판): 고정 시점 시험을 **세 번 연속** 돌려 세 번 모두 exit 0 · 충돌 0 · 사진 24장(GPU 평균 11.6~11.9ms), 윈도우 기록에 새 nvlddmkm 153 없음. 잠입(hall)도 exit 0 · 탈출 t=246.2s · 발각 0. 고치기 전 4번 중 3번 죽던 시험이라 우연히 세 번 통과할 가능성은 낮지만(약 2%), 표본이 3번뿐이라는 점은 남는다.

### 다음에 이어서 할 일 (2026-12-12 새벽에 멈춤, 사용자 "다음에 마저작업하고 일단 여기서 멈춰서 저장")

멈춘 시점: 커밋 `e377630`까지 로컬 main에 저장(푸시 안 함, origin보다 12개 앞섬). `Builds/Windows`는 빌드 39. 편집기는 닫힘.

1. **소리 듣고 바꾸기** — 사용자가 `Downloads/사람손_3D작업/사운드_듣기/index.html`(또는 아티팩트 "GHOST-7 사운드 장면별 듣기")을 듣고 바꿀 소리를 알려 주면: 후보 번호만 바꿀 것은 `Tools/VarcoSound/process.py`의 고르기 결과를 덮어쓰고, 새로 뽑을 것은 VARCO Sound에서 다시 생성(효과음 1회 50포인트, 크롬 확장으로 내려받기) → `VarcoSoundRaw/<이름>/`에 넣고 `process.py` → `build_listen.py` → 빌드.
2. **의심 단계 음악(`music_tension`) 전환 확인** — 자동 시험이 Threat 1을 거치지 않아 못 봤다. 경비 시야에 잠깐 걸리는 경로를 하나 넣어 `[VarcoMusic] music_tension` 줄을 확인.
3. **카메라가 주인공에 바짝 붙음**(경비실 나옴 · 서버실 문, 잠입 시험마다 25회쯤) — 소리와 무관한 기존 문제. `ThirdPersonCamera.Step`의 좁은 문틀 처리.
4. **주인공 시선(고개 돌림)** — 앞에서 찍은 사진으로 확인하지 못했다. `hdrp_08_player_front.png` 시점에서 볼 대상을 두고 찍어 볼 것.
5. **그래픽 장치 멈춤** — 시험 쪽 원인(바다 밑 카메라)은 고쳤지만 HDRP 물이 왜 멈추는지는 모른다. 다른 PC에서 한 번 실행해 보고, 여유가 있으면 `-no-water`와 비교.
6. **제출 준비** — 시연 영상 촬영, VARCO Sound 요금제의 출품 · 공개 배포 조건 확인(`Docs/contest/05_제출_체크리스트.md`), 바탕화면 docx를 화면으로 열어 확인. (옛 압축본은 2026-12-12에 지움)

## 25. 2026-12-12 낮 — 사람처럼 시험, 암호 얻기 구간, 레벨 손질, 경비 경보↔수색 버그 (사용자 "빌드하고 시험돌릴때 무조건적으로 1배속에 플레이어눈높이 그리고 사람이 플레이할때의 실패하는것도 넣어서 100퍼 성공으로 보지말고 키페드 암호도 얻는구간도 만들고", "휘파람이랑 제압 쓰게 해서 다시 돌려봐", "레벨도 같이 손봐서 다시 돌려봐")

### 시험 규칙(이제부터 늘)
- 1배속 고정(`AutoTest` 시작 시 `Time.timeScale = 1`), 보고서에 배속 평균·최대와 "주인공 3인칭 카메라 화면 %"가 찍힌다.
- 사람 대역 `-autotest-human <seed>`(run40.sh 모드 `hallh<seed>`, `codeh<seed>`): 순찰 예측 4초(정답 봇 9초), 출발 반응 0.25~0.7초, 5% 서서 걷기, 쪽지 10% 못 보고 지나침, 키패드 첫 입력 20% 오타, 제압 버튼 12% 늦게 누름. 잡히면 체크포인트에서 최대 4번 다시(실패 횟수 · 원인 보고).
- 봇은 정답 API를 쓰지 않는다: 쪽지를 읽은 숫자로 입력하고, 모르는 칸은 키패드 힌트(+20초·소음).
- 전술: 등 보인 경비 7.5m 안 → 뒤로 붙어 제압(1.5초 안에 돌아설 경비, 다른 경비가 경계 중이거나 4초 안에 볼 수 있으면 안 함), 같은 경비에 8초(사람 12초) 막히면 휘파람, 위험하면 가까운 숨을 곳(`SetHidePoints`)으로.

### 게임에서 고친 것
- **경비 경보↔수색 무한 왕복(`GuardAI.EnterState` Search)**: 경보 중 의심도 1 고정 + 수색 중 감소 없음 → 수색 다음 프레임에 다시 경보(1초 39번, 그때마다 무전 · 동료 호출, 수색이 끝나지 않음). 수색 진입 때 의심도를 0.95 이하로. 고친 뒤 한 판 전체 3~4번.
- **음악 깜빡임(`VarcoMusicDirector`)**: 긴장 ↔ 탈출 곡이 0.3초에 20번 바뀌며 탈출 곡을 매번 처음부터 틀었다. 급해질 때 0.25초, 누그러질 때 2초 유지돼야 바꾸고, 8초 안에 듣던 곡은 이어서.
- **키패드 힌트 버튼**: 소음이 난다는 표시가 없었다 → "힌트 +20초·소음".
- **카메라(`ThirdPersonCamera`)**: 막혔을 때 옆으로 비키기 · 들어 올리기 속도 2.5배, 진단에 "막은것" 이름. 바짝 붙음 22~32회 → 대부분 3~8회.
- **시선(`CharacterProceduralPose.LookTargetOverride`)**: 경비 왼쪽 45° → 고개 −44.7°, 대상 없음 0°(`hdrp_27_look_none`, `hdrp_28_look_guard`).
- **레벨(쪽지 구간, `ShadowProtocolLevelPatch1212.ApplyBatch`로 저장된 씬만 고침 + LevelLayout · ScenePuzzles 코드도 같은 값)**:
  1) 노랑 쪽지: 창고 안쪽(감독관 막다른 방) → 홀 서쪽 상자 Crate_W3 남쪽 면 "홀 서쪽 상자에 붙은 메모"(-11.5, 1.05, 7.73)
  2) 홀 서쪽 경비 순찰 북쪽 끝 z 7.5 → 4.5(사무동 문 앞이 회전점이었다)
  3) 사무동 문 앞 서쪽 낮은 상자 Crate_W4(-7.6, 7.6) + 길찾기 다시 굽기

### 결과(빌드 40 → 48)
| 빌드 | 바뀐 것 | 탈출 |
|---|---|---|
| 40~42 | 쪽지 구간 추가, 숨기 | 0 / 30여 번(쪽지 구간 · A 구역 통로에서 잡힘) |
| 43~45 | 휘파람 · 제압 | 0 / 18번(제압 2번, 막다른 방에서 돌아서는 감독관) |
| 46 | 레벨 손질 | 0 / 22번(쪽지 네 장은 다 읽음, 금고까지 감) |
| 47 | 캣워크로 홀 건너기 | 0 / 19번(정문 앞까지, 경보↔수색 버그 발견) |
| 48 | 버그 · 제압 판단 수정 | **정답 봇 홀 경로 탈출(315초, 발각 0, 쪽지 4/4)**. 사람 대역 0 / 12번, 암호(옆문) 경로 0 / 5번 |

- 사람 대역은 주로 **금고를 털고 나오는 길(서버실 정문 경비, 75단계 중 51)**과 **홀 동남쪽(홀 동쪽 경비, 34)**에서 잡힌다. 몸 숨기기(끌기)는 아직 한 번도 성공하지 못함.
- 전투 시험 · 잠입 기술 시험 정상(문제 0건), 음악 의심 단계 전환 확인(`music_tension`).
- 배속 평균 0.99(짧은 슬로 연출), 화면 100% 3인칭.

### 빌드 49~50 (사용자 "작업이어서해")
- **경비 위아래 시야(`GuardAI.EvaluateSight`, `lookUpLimit` 35°, 경보 중 60°)**: 위아래 제한이 없어 캣워크 바로 아래 경비가 3.2m 머리 위를 정면처럼 봤다. 눈보다 1.2m 넘게 위면 올려다보는 각이 한계를 넘을 때 못 본다. 가까이서 느끼기도 높이 차 1.5m 안만. 봇 `Visible`도 같은 규칙.
- **레이저 첫 접촉은 경고만(`LaserGrid.warnings` = 1)**: 1.1초 틈에 한 번 스치면 30m 안 경비 전원이 막다른 금고로 와 그 판이 끝났다. 판마다 첫 접촉은 경고음 + "한 번 더 닿으면 경보" 안내.
- 봇: 사람 대역 레이저 반응 0.1~0.35초(박자음), 늦었으면 80% 다음 차례 기다림 · 20% 그냥 들어가는 실수. 다시 하기에서 홀을 건너다 잡혔으면 캣워크 ↔ 남쪽 바닥으로 길을 바꾼다(`ShadowProtocolBotRoutes.HallFloor`, 적응형 지휘가 잡힌 자리로 순찰을 옮기므로).
- 사진: `hdrp_29_yellow_note`(쪽지 · 안내문 정상), `hdrp_30_crate_w4`(카메라가 선반에 가림 — 다시 잡을 것).

| 빌드 50 홀 경로 | 시도 | 결과 |
|---|---|---|
| 정답 봇 | 1 | 탈출 315초, 발각 0 |
| 사람 대역 시드 1 | 2 | 1회 정문 경비 → 2회차 탈출 |
| 사람 대역 시드 2 | 1 | 탈출(실수 4번) |
| 사람 대역 시드 3 | 4 | 전부 잡힘(홀 동쪽 · 정문 · 감독관, 바닥으로 바꾼 뒤 감독관) |
| 사람 대역 시드 4 | 1 | 탈출 |
| 사람 대역 시드 5 | 2 | 1회 홀 동쪽 경비 → 2회차 탈출 |

**사람 대역 10번 시도 중 4번 탈출(시도당 40%), 5명 중 4명이 결국 성공.** 레이저 경고 1번 · 경보 0번. 배속 0.99, 화면 100% 3인칭. 전투 · 잠입 기술 시험 정상(빌드 49).

### 빌드 51~53 (사용자 "남은문제 사라질때까지 해" → "53까지하고")
- **카메라 가림 해결(`ThirdPersonCamera` 4단계)**: 피벗 → 카메라 곧은 선을 반지름 0.06 구로 다시 잰다. 막히면 그 앞으로 당기고(0.3m 안은 당기지 않음) 어깨 오프셋을 가운데로 모은다(`losCenter`). "벽에 주인공이 가려짐" 빌드 49 한 판 100~600회 → 빌드 51~53 시험 27개 **모두 0회**. 시험 측정은 경비 몸이 카메라 앞을 지나간 것을 따로 세고(`경비가 카메라 앞을 지나감`), 벽은 물체별 횟수(`가린 벽:`)를 남긴다.
- **사무동 감독관 창고 대기 3초 → 10.2초**(난이도 변경): `GuardAI.designWaitScale`(지점별 설계 대기 배율, 적응형 지휘 히트 가중치의 출발값) 새 필드, `ShadowProtocolLevelPatch1212.ApplyOfficeDwellBatch`로 씬에 적용(LevelLayout도 같은 값). 사무실 → 키패드 → 입력이 약 10초인데 틈이 3~8초였다.
- 봇: 걷는 중 0.4초(사람 0.6초)마다 앞 2.5초 구간을 다시 보고, 위험하고 지금 자리가 3초 안전하면 멈춘다. 물러날 자리도 4초 안전해야 간다. 숨길 곳에 서버실 안 옆문 북쪽(7.2, 15.0) · 홀 동북 모퉁이 추가 → 쓰러진 경비 몸 숨김이 처음 나왔다. 위험 판단 기록에 경비 예측 위치 · 방향 · 나의 위치를 넣었다. 옆문 경로는 감독관이 창고에 도착해 기다리기 시작하면 사무실에서 키패드로 곧장 간다.
- 사진 `hdrp_30_crate_w4` 다시 잡음(파란 상자 팔레트 뒤에 숨은 주인공, 왼쪽에 노랑 쪽지 상자).

| 빌드 53 | 정답 봇 | 사람 대역 |
|---|---|---|
| 암호(옆문) 경로 | 실패(31단계 사무동 감독관) | **4명 중 3명 탈출**(시도 10번 중 3번). 빌드 49 0/1, 빌드 52 2/4 |
| 홀 경로 | 탈출 315.6초, 발각 0 | **3명 중 1명 탈출**(시도 9번 중 1번). 빌드 50 4/5에서 **나빠짐** |

- 배속 평균 1.000, 화면 100% 3인칭. 시험 9개 모두 exit 0, 예외 0.
- **홀 경로 나빠진 원인(추정)**: 감독관 박자가 바뀌어(창고 10초) 홀 경로 20단계(쪽지 돌기, 사무동 복도)에서 감독관과 마주친다 — 시드 1 · 3의 실패 8번 중 6번이 20단계 사무동 감독관. 다음에 NotesTour가 감독관 위치를 보고 기다리게 하거나(봇), 사무동 복도 쪽 순찰점 대기를 줄여 보정할 것.
- 암호 경로 1회차는 15단계(사무동 감독관, t=91초)에서 자주 잡힌다(4명 중 3명) — 다시 하기에서는 통과. 정답 봇은 31단계(복도 입구) 그대로.

### 빌드 54 (사용자 "둘 다 맡겨" — 숨을 자리 · 출발 신호 · 봇 2개, 감독관 창고 10초 유지)
- **숨을 자리(레벨)**: 화이트보드 사무실 문 안 서쪽에 낮은 가림막 `Crate_OfficeCover`(중심 −5.75, 0.6, 15.8 / 0.9×1.2×0.9, Crate_W1 복제 + 렌더러 경계 BoxCollider). 숨을 자리는 그 남쪽 틈 (−5.85, 14.92) — 경비 길찾기(반지름 약 0.5)로는 못 들어가고 주인공(약 0.3)은 서는 자리. `ShadowProtocolLevelPatch1212.ApplyOfficeCoverBatch`로 저장된 씬만 패치(LevelLayout 같은 값), 길찾기 다시 구움. 시야선: 감독관 순찰로 (−1, 13.1) → (2.7, 14.3) 표본 · 높이 0.95/0.6 · 숨을 자리 변형 3개 **54개 중 0개 보임**. 사진 `hdrp_31_office_hide_from_supervisor`(감독관 순찰점 눈높이)에서 주인공 안 보임, `hdrp_32_office_cover_eye`는 복도 문 앞 눈높이.
- **출발 신호**: `GuardAI.departSignalPoint/departLines/departSound` — 사무동 감독관이 창고 대기를 끝내고 나설 때 3D 문 소리(기존 VARCO `gate_creak`, 18m) + 18m 안이면 혼잣말 자막 3개 돌려 씀("창고 점검 끝." 등). 새 소리 생성 · 포인트 사용 없음. 시험 13개 모두에서 기록됨.
- **봇**: 걷는 중 위험하면 ① 숨을 곳 ② 직전 자리(6초 안전) ③ 지금 자리(6초 안전) 순서로 고른다(빌드 53은 트인 자리에서 "걷다 멈춤"만). 쪽지 구간(NotesTour)은 경비실 쪽지 뒤 `supervisor in storage (guard room)` — 감독관이 창고에 들어가 기다리기 시작해야 복도로 나간다(사람 대역은 0.3~1.2초 늦게).

| 빌드 54 | 정답 봇 | 사람 대역(시드 1~5) |
|---|---|---|
| 홀 경로 | 탈출 315.4초, 발각 0 | **5명 중 3명 탈출**(h3 · h5 1회차 성공, 시도 14번 중 3번). 빌드 53 1/3, 감독 시험(시드 11~15) 0/5에서 **좋아짐**. 20단계 사무동 감독관 실패 **0번**(실패는 38단계 홀 감독관, 금고 앞 · 캣워크 동쪽 끝 막힘) |
| 암호(옆문) 경로 | 실패(35단계 사무동 감독관, 휘파람 뒤 키패드에서) | **5명 중 0명**(시도 20번). 빌드 53 3/4에서 **나빠짐** |

- 배속 평균 0.995~1.000, 화면 100% 3인칭, 시험 13개 모두 exit 0 · 예외 0.
- **암호 경로 나빠진 원인(기록 확인)**: 5명 모두 1회차 32단계 t=162초 같은 자리. t=147.5에 복도 (−5.3, 12.5)에서 새 숨을 자리(사무실 문 안 서쪽 구석)를 골랐는데, 봇이 사무실 문(x −4.2~−2.4)으로 돌지 않고 복도 벽 (−5.7, 13.6)에 붙어 멈춤 → 감독관 순찰점 (−1, 13.1)에서 보여 발각. 레벨(숨을 자리 시야)이 아니라 **봇이 숨을 자리로 가는 길** 문제 — `FindHide`가 NavPath 마지막 점을 길찾기 밖 숨을 자리로 바꿀 때 문을 지나는 중간 점이 없거나, 복도 쪽에서 이 숨을 곳을 고르면 안 된다(사무실 안에 있을 때만 고르게).

- **감독 세션 독립 시험(같은 빌드 54, 시드 11~15)**: 10개 모두 exit 0 · 예외 0 · 3인칭 100%. 홀 경로 **5명 중 4명 탈출**(시도 9번 중 4번, h13~h15 1회차 탈출, h12만 레이저 2 · 서버실 정문 · 캣워크 동쪽 끝 · 홀 감독관으로 4번 실패), 20단계 사무동 감독관 실패 0번. 옆문 경로 **0/5**(시도 20번) — ① 숨을 자리로 가다 복도 벽 (−5.8, 13.6)에 붙어 멈춤(위 진단과 같음), ② 3 · 4회차가 모두 56단계(동→서 복도, move −3.3,13.1)에서 순찰점 감독관과 마주침 — 체크포인트 다시 하기가 똑같이 움직여 시간까지 같음, ③ 1회차 금고 레이저(빔 2 · 4) · 옆문 키패드. 빌드 53 첫 시도 15단계(약 91초) 감독관 실패는 0번.
- 사용자 "일단 멈추고 커밋해"로 빌드 55는 하지 않음.

### 다음에 이어서 할 일
0. **(빌드 54) 암호 경로 숨을 자리 고르기** — 복도에서 `사무실 문 안 서쪽 구석`을 고르면 벽에 붙어 멈춤. 사무실 안에서만 고르거나 문 안 점을 거쳐 가게 고친 뒤 시드 1~5 다시. 56단계(동→서 복도)도 감독관이 창고에 있을 때만 지나고, 다시 하기마다 기다림을 흔들 것.
0. ~~홀 경로 20단계 사무동 감독관 마주침~~ — 빌드 54에서 0번. 홀 경로 남은 실패는 38단계 홀 감독관 · 캣워크 동쪽 끝 막힘.
0. **암호(옆문) 경로 사람 대역** — 빌드 49에서 0/4(사무동 감독관 · 홀 서쪽 경비). 빌드 50에서는 안 돌림.
1. **사람 대역 성공** — 금고에서 나오는 길(정문 경비 고정 감시 45° 훑기)과 홀 동남쪽. 사람이 못 지나갈 정도인지(레벨) 봇 한계인지 나눠 볼 것. 몸 끌어 숨기기가 안 되는 이유(`ToggleDrag`이 `DragCandidate`를 못 찾는 듯).
2. **암호(옆문) 경로** — 사무실에서 감독관이 창고에 들어가길 기다렸다 옆문으로 가는 틈이 실제로 되는지.
3. **"벽에 주인공이 가려짐" 수백 프레임** — 캣워크(RailCollider_S) · 사무동(Wall_N_*, Partition_Corr_3) 구간. 카메라가 벽 뒤에서 주인공을 못 봄.
4. **새 상자 · 쪽지 화면 확인** — Crate_W4, 노랑 쪽지 자리 사진을 아직 눈으로 안 봄.
5. 위 24절의 1(소리 듣고 바꾸기), 5(그래픽 장치 멈춤), 6(제출 준비)은 그대로 남음.

## 25. 2026-12-12~13 빌드 56 — 화면 겹침 · 그래픽 설정 · 웅크린 다리(사용자 "화면 겹침이랑 그래픽 설정 맡기고", "다리는 왜 안 고쳤니 … 골반·다리 움직임이 사람 같지 않다", "복장에 맞춰서 움직이게", "빌드 껐다 켜지 말고 한 번에 돌려")
### 화면 겹침(`GameUI.cs`)
- 실패 화면 등급 칸: 실패면 등급 글자("-"를 200 크기로 그려 흰 네모가 됐다)와 제목을 숨김.
- 목표 칸: 글을 위에 붙이고 높이를 글에 맞춤(최소 78) → "코드 조각" 줄이 붙어도 지도 범례에 안 가림.
- 무전 자막 아래끝 132 → 158(전투 체력 칸과 겹침), 안내 문구 248 → 262.
- 경비 방향 표시: HUD 칸(게이지 · 지도 · 범례 · 목표 · 상태 · 체력 · 보일 때 무전 · 도움말 · 배너)과 겹치면 화면 가장자리 띠를 따라 8px씩 양쪽으로 미끄러져 가장 가까운 빈자리로(`AvoidHud`, `RingParam/RingPoint`). 예전 "칸 하나씩 밀기"는 지도↔목표, 상태↔체력 사이를 오가다 72방향 중 8~11곳이 남았다.
- 설정 창: 1540×760 두 칸(왼쪽 조작 · 소리, 오른쪽 그래픽), 바탕 거의 불투명(뒤 이야기 카드 글자가 비쳤다).
- 먼 도시 창문: 건물 몸체가 완전한 검정이라 창만 허공에 떠 보였다 → `FarWindows_Emissive.png` 창틀 (43,46,54) · 꺼진 창 (20,23,28)(`ScenePolish.WindowTexture`도 같은 규칙). 원본 백업은 작업 폴더 밖(scratchpad).
- 시험 `-autotest-ui fail|win`(`UiShots`): HUD 칸끼리 겹침 + 경비 표시 72방향 겹침을 로그로. **빌드 56: 1920×1080 · 1280×720 · 1680×1050 · 1440×1080 모두 HUD 겹침 0, 경비 표시 겹침 0**(빌드 55는 8~11).
### 그래픽 설정(`GraphicsOptions.cs` 새 파일, 설정 창 오른쪽 칸)
- 해상도 · 화면 모드(전체 화면/테두리 없는 창/창 모드, "화면 적용" 버튼) · 품질 4단계 · 수직 동기화 · 프레임 제한(30/60/120/144, 고르면 수직 동기화 끔). PlayerPrefs `sp.gfx.*`에 저장, 해상도는 유니티가 기억. `-autotest`는 저장값을 안 읽고 높음(`-gfx-tier N`으로만 바꿈).
- 품질: 최저 = QualitySettings Very Low(텍스처 절반) + 카메라 프레임 설정 12개 끔(SSGI · SSR · 볼류메트릭 · 볼류메트릭 구름 · SSAO · 접촉/화면 공간 그림자 · 모션 블러 · 피사계 심도 · SSS · **HDRP 물**) + 그림자 해상도 단계 0 + 바다를 평면(`WaterFallback(저사양)`)으로. 낮음 = Low + 8개, 보통 = Medium + 3개, 높음 = Ultra 그대로.
- **높음은 고정 번호(마지막 단계 Ultra)**: 유니티 실행 파일은 바꾼 품질 단계를 레지스트리에 기억해, "시작 단계"를 기준으로 삼았더니 최저로 두고 끈 다음 실행의 높음이 Low가 됐다(빌드 55 시험에서 실제로 일어남).
- 측정(`-autotest-gfx`, 1920×1080, RTX 3060 노트북, 7시점, 수직 동기화 끔, 두 번): 높음 GPU 10.4~10.7ms(약 80~86fps) → 보통 8.3~8.6 → 낮음 7.2~7.3 → **최저 6.6ms(약 127~130fps), 높음보다 GPU 약 37% 가벼움**. 최저에서 HDRP 물 0/1 · 대체 평면 있음 확인.
- 빌드 55 첫 시험에서 낮음으로 바꾼 직후 d3d12 장치 제거(887a0006)가 한 번 났다. 같은 빌드로 두 번, 빌드 56에서 두 번 다시 돌렸을 때는 나지 않았다(이 PC는 예전에도 887a0006이 있었다 — 24절 5). 다시 나면 단계 바꿀 때 몇 프레임 쉬기부터.
### 웅크린 다리(`CharacterProceduralPose.cs`)
- 측정 도구: Playtest `-playtest-only 웅크려`에 **다리 모양 통계**(골반 기준 허벅지 굽힘 · 벌림, 무릎이 발목보다 바깥, 두 발 간격/고관절 간격, 골반 돌림 · 기울기, 무릎 최저 높이와 그 순간 자세)와 앞 · 옆 · 뒤 사진(`Captures/leg_*`), **보정 끔 비교 시험**(`CharacterProceduralPose.LegShapeOff`, 사진 `legoff_*`)을 넣었다.
- 원인(측정): 웅크려 걸을 때 뒤에서 미는 다리의 무릎 관절이 바닥 위 0.17m까지 내려가(무릎 보호대가 바닥을 끌 높이) 무릎으로 기는 모양, 골반이 진행 방향에서 16°까지 돌아감. 골반 관절 높이 · 발 뒤 거리로 계산한 무릎 높이가 측정과 맞아 원인은 낮은 골반(서 있을 때의 70%).
- 고침: 걷는 동안 골반 +0.08m(`crouchWalkExtraRaise`, 씬의 `crouchStrideHipRaise` 0.06은 그대로 두고 새 항목), 골반 돌림 10° · 기울기 8° 넘는 만큼만 되돌림(척추 세계 회전 유지 → 상체 그대로, `CrouchPelvis`), 두 발 간격 상한 고관절 간격 1.5배(`CrouchNarrowFeet`). 꿇은 대기는 손대지 않음(걷는 동안만).
- 결과(보정 끔 → 켬): 무릎 최저 0.17 → **0.25m**, 골반 돌림 최대 16 → **10°**, 골반 높이 0.71 → 0.79m, 허벅지 굽힘 55 → 48°, 디딘 발 미끄러짐 3 → 1프레임.
- 해 보고 뺀 것: 무릎을 발끝 방향으로 돌리기(측정값 그대로), 내딛는 다리 무릎 높이 하한(낮은 무릎은 내딛는 다리가 아니라 디딘 뒷다리였다 — 오히려 무릎 교차 9프레임).
- 남은 것: 웅크려 옆(동쪽)으로 갈 때 뒷발이 다른 다리 뒤로 엇갈리는 프레임, 꿇은 대기 무릎이 바닥에 몇 cm 묻힘, 발끝 뼈는 서 있을 때도 −0.04m(뼈 위치라 문제 아님).
- 영상: Playtest `-playtest-only "웅크려 영상"`(`ShadowProtocolCrouchVideo`, 1/30초씩 진행 = 1배속, 앞옆 3/4 따라가는 카메라) → `Captures/crouch_video/f_*.jpg` → ffmpeg로 mp4.
### 빌드 56 회귀(1배속 · 3인칭)
- 14개 모두 exit 0 · 예외 0. 정답 봇 홀 경로 탈출(315.7초, 발각 0), 암호 경로 정답 봇은 빌드 55와 같은 자리(173초 사무동 감독관).
- **사람 대역 시드 3 · 5는 이번엔 둘 다 실패**(빌드 54에서는 둘 다 1회차 탈출). 시드 5는 1회차 143초 사무동 발각 뒤 2~4회차 모두 (−5.6, 13.6) 복도 벽 끼임 → 감독관(위 0번 항목과 같은 자리). 게임 판정이 뼈 · 다리 자세를 쓰지 않고(경비 시야는 `CurrentHeight`, 카메라도 뼈 안 씀) 프레임 시간도 같아 오늘 바꾼 것 탓으로 보지 않지만, **같은 시드를 다시 돌려 확인하지는 않았다**.

- **감독 세션 독립 시험(같은 빌드 56, 2026-12-13, 사용자 "결과 나오면 적고 보고해")**: 홀 경로 사람 대역 시드 11~15 + 시드 5, 6개 모두 exit 0 · 예외 0. **6명 중 5명 탈출.**
  - 시드 11~15: **5명 중 4명 탈출 — 빌드 54와 같은 수**. h11 1회차 탈출(350.5초, 빌드 54는 2회차), h13 · h14 · h15는 2회차 탈출(약 326~331초, 빌드 54는 1회차). 세 판의 1회차 실패는 모두 **홀 감독관**(211~235초, 38~40단계 — 홀 동쪽 `move 13.4,5.2` (14.0, −1.8) 2번, 앞 키패드 (12.1, 9.4) 1번). h12는 빌드 54처럼 4번 모두 실패(홀 동쪽 경비 2번 · 캣워크 동쪽 끝 막힘 · 홀 서쪽 경비).
  - **시드 5: 1회차 탈출(354.6초)** — 세션 회귀에서 실패한 같은 시드가 이번엔 성공. 세션이 본 (−5.6, 13.6) 벽 끼임 실패는 판마다 달라지는 차이(1배속 실시간이라 프레임 시간이 매번 조금씩 다름)로 보이며, 빌드 56에서 홀 경로가 나빠졌다는 근거는 없다.
  - 결과: 감독 세션 임시 폴더 `difftest/out/b56_*`, 기록 `difftest/b56_log.txt`(저장소 밖).

## 26. 2026-12-13 빌드 57 — 브리핑 축약 · 웅크리기/앉기 구별 · 사물함 · 등 뒤 암살 (사용자 "작전브리핑 좀더 축약해서 필요한것만 알려주고 나머지는 직접알아갈수있게해놔", "웅크리기랑 앉기랑 구별해놔", "사진에 보이는거 다듬고"(경비실 사물함 앞에 앉은 사진), "적뒤에 가면 바로 암살 키 떠서 암살할수있게해")

**작전 브리핑(`GameUI.BuildBriefing`)**: 이야기 3줄 · 목표 2줄 · 기본 조작 2줄(WASD · Shift · Ctrl/C 웅크리기 · X 앉기 / E 등 뒤 암살 · Q 고스트 비전 · Esc) · "나머지는 현장에서 직접 알아낼 것"만 남겼다. 지도에서 들어가는 길(환기구 · 하역문 · 사무동 문 · 덕트 · 캣워크) 표시를 뺐다(구역 이름 · 금고 · 시작 지점만). 빠진 설명은 현장 도움말(`TutorialDirector`)로 옮김: 앉기(웅크려 1.5초 멈춰 있고 경비 15m 안), 고스트 비전(25초 뒤), 휘파람(40초 뒤 경비 12m 안), 암살 문구는 "등 뒤로 다가가면 머리 위에 [E]". UI 자동 시험(`-autotest-ui`)이 브리핑 화면도 찍는다(`ui_<해상도>_00_briefing`, `GameManager.BriefingForCapture`).

**웅크리기 ↔ 앉기**: 예전엔 웅크린 채 멈추면 대기 동작이 한쪽 무릎 꿇기(VARCO `crouch_kneel_idle`)라 "앉은" 것처럼 보였다.
- 웅크리기(Ctrl/C) 멈춤 = 두 발로 낮춘 대기: Mixamo "Crouching Idle"(`female_agent@CrouchIdle.fbx`, Humanoid 리타깃). 고개가 바닥을 향해 처져서 멈춰 있을 때만 가슴 10° · 고개 30°를 든다(`CharacterProceduralPose.crouchIdleChestUp/HeadUp`, 걷기 · 앉기에선 뺌).
- 앉기(X) = 한쪽 무릎 꿇기(로봇 클립, 애니메이터 이름 `SitIdle`): `PlayerController.IsSitting`(IsCrouching도 참), 충돌체 키 0.95m(웅크림 1.1), 시야 거리 배율 0.45(웅크림 0.6), 의심 상승 0.3(웅크림 0.45). 움직이거나 달리면 저절로 웅크림으로 일어난다. 앉은 채 Ctrl/C = 바로 일어서기. 위가 막히면 일어나지 않는다(`CanRise`). HUD 자세 "앉기".
- 애니메이터: 루트 블렌드 `Crouch` 0 서기 · 1 웅크림 · **2 앉기**(파라미터 `HasSit`이 있으면 `CharacterAnimDriver`가 2까지 올림). `ShadowProtocolAnimBuilder.BuildControllers`로 다시 만들었다(GUID 유지).
- 편집기 측정: 웅크려 멈춤 골반 0.62m · 앉기 0.38m. 웅크림 시험(`웅크려 걷기`)에 "앉기", "앉았다 웅크려 출발" 단계와 사진 `leg_crouch_idle_*`, `leg_sit_*`를 더했다. 남은 것: 앉았다 바로 출발할 때 3프레임(0.06초) 대기 동작 가중치가 남는다(무릎 꿇기에서 천천히 일어나는 0.26초 감쇠 때문).

**사물함(경비실 사진)**: 셋째 문 가운데에 VARCO 생성 메시의 주름(최대 2.6cm 튀어나옴, 법선 15~50°)과 같은 자리 노멀 맵 · 색의 찌그러짐 무늬가 있어 어두운 방에서 초승달 같은 그림자 · 반사가 생겼다.
- 질감: `lockers_normal.png` · `base_color.png`의 셋째 문 자리를 평평하게(자물쇠 빼고). 광택 `_SmoothnessRemapMax` 1 → 0.55(`SP2_lockers.mat`, `SP2_lockers_Fade.mat`).
- 메시: `ShadowProtocolLockerFix.FixDent`(메뉴 ShadowProtocol/Fix Locker Dent)가 원본 메시를 복사해 그 부분만 문 평면으로 펴고 법선을 정면으로 맞춘 `Models/SP2/SP2_lockers_fixed.asset`을 만들고 씬 사물함 4개 MeshFilter에 끼운다(원본 FBX 그대로). **주의: Unity가 이 FBX를 좌우 뒤집어 가져온다** — 처음엔 "튀어나온 정점"으로 쪽을 골라 옆 문 자물쇠를 폈다. 지금은 평면 위 정점 법선 기울기로 쪽을 고른다. 결과 로그에 앞면 법선 기울기 격자가 남는다(문 안쪽 모두 0°).
- 확인: 편집기 시험 "사물함 앞 웅크림·앉기"(경비실 (−13.6, 16.6)에서 웅크려 멈춤 → 앉기, 사진 `Captures/locker_crouch_*`, `locker_sit_*`, 진단 사진 `locker_diag_*`(광택 끔 · 노멀 뺌 · 흰 재질)).

**등 뒤 암살**: 판정 1.6m · 뒤쪽 140° → **2.4m · 뒤쪽 160°**(`GuardAI.TakedownRange`, 각도 > 100°), 사이에 벽 · 상자가 있으면 안 된다(`PlayerTools.SegmentClear`, 몸통 높이). 대상이 되면 **경비 머리 위에 노란 [E]**(`GuardStatusIndicator`, 공중 암살 대상도)와 화면 아래 "[E] 암살". 1.5m보다 멀면 찌르기 전에 소리 없이 달려 붙는다(`PlayerTools.ApproachThenStab`, 최대 0.7초, 1.45m 안에 들면 찌르기 시작, `PlayerController.SilentMove`로 소음 0, 경비 쓰러짐은 그만큼 늦춤). 편집기 시험 "지상 암살(2.2m 뒤)": 0.36초 달려 2.18 → 1.41m, 이어 찌르기 · 쓰러짐 정상.

**빌드 57 회귀(1배속, 13개, 모두 exit 0 · 예외 0)**: UI 5개 해상도 HUD 겹침 0건(브리핑 사진 `ui_*_00_briefing` 새로 찍힘), 그래픽 · 시점 정상, 기술 시험 문제 0건, 정답 봇 홀 경로 탈출(345.9초, 등급 결말 2). 암호 경로 정답 봇은 212초 홀 동쪽 경비에게 붙잡힘(빌드 56도 173초 사무동 감독관에게 붙잡힘 — 전부터 있던 판마다 갈리는 실패). 사람 대역 시드 3은 **1회차 탈출**(빌드 56은 실패), 시드 5는 4회 모두 실패(홀 감독관 2 · 홀 동쪽 경비 1 · 캣워크 동쪽 끝 막힘 1, 빌드 56도 실패, 감독 세션 독립 시험에선 성공 — 판마다 갈림). 봇은 E 암살을 쓰지 않으므로(제압 0번) 이번 암살 변경은 이 결과와 무관. 편집기 시험 "지상 암살(2.2m 뒤)"에 [E] 사진(`Captures/takedown_mark_*`)을 더했다 — 경비 머리 위 노란 [E] 확인.

## 27. 2026-12-13 빌드 58 — 웅크림 없앰, 이동 동작은 VARCO 원본 그대로 (사용자 "움크림지우고 걷기뛰기 앉기 앉아서 걷기 로 하고 지금에니메이션 게임에서 빼고 바르코3d 애니메이션 그대로적용해")

**자세 4가지**: 걷기 · 뛰기(Shift) · 앉기(Ctrl/C, 멈춤) · 앉아 걷기(Ctrl/C 켠 채 이동). 26절의 웅크림 ↔ 앉기(X) 구별은 없앴다.
- `PlayerController`: X 키 · `sitHeight` · `sitToggle` 삭제. `IsSitting`은 `IsCrouching`의 별칭(앉기 하나). 시야 배율 0.6 · 노출 0.45 · 소리 0 · 충돌체 키 1.1m(예전 웅크림 값). 자동 잠행(경비 9m 안)은 그대로 — 이제 저절로 앉아 걷는다. `VirtualSit`은 `VirtualCrouch`와 같은 뜻으로 남겨 둠(시험 도구 호환).
- 애니메이터: `Crouch` 0 = 서기(Idle · Walk · Run), 1 = 앉기(CrouchIdle → `ghost7@CrouchKneelIdle`, CrouchWalk). `HasSit` · Crouch 2 · Mixamo `female_agent@CrouchIdle` 사용을 없앴다.
- 화면 문구: 브리핑 "Ctrl/C 앉기(앉은 채 이동 = 앉아 걷기)", 상태줄 앉기 / 앉아 걷기 / 앉아 걷기(경비 근접), 도움말 · 자동 잠행 안내 문구, 제작 표기(Mixamo 웅크림 줄 삭제 → "주인공 이동 동작: VARCO Animate 원본 그대로").

**VARCO 원본 그대로**
- 클립: `02_blender_work/scripts/raw_varco_clips.py`가 `01_varco_source`의 `walk_looping` · `run` · `standing_idle_1/2_looping` · `crouch_kneel_idle_looping` · `crouch_forward_walk`를 add_clips.py와 같은 방식(배율 1.803, 1프레임 당김)으로만 옮겨 `05_final_export/ghost7@Walk/Run/Idle1/Idle2/CrouchKneelIdle/CrouchWalk.fbx`로 내보냈다(원본 대비 뼈 위치 차 ≤ 0.007mm). 그동안 덧입힌 팔 보정(fix_arm_clips · fix_idle_arms · fix_arm_crouch)과 손가락 키(fingers.py)는 빠졌다. 예전 파일: `05_final_export/_backup_clips_20261213_before_raw/`. Unity `Animations/Ghost7/`에 복사(Idle1 → ghost7@Idle), 가져오기 설정(.meta: 구간 Run 16~35 · CrouchWalk 52~93, 루트 모션 설정)은 그대로.
- 게임 보정: `CharacterProceduralPose.varcoRaw`(기본 켬). 대기 · 걷기 · 뛰기 · 앉기 · 앉아 걷기 중에는 AssistPose 맨 앞에서 애니메이터 출력(휴머노이드 뼈 전부 + 골반 위치)을 저장해 두었다가 맨 끝에서 그대로 되돌린다 → 숙임 · 잠행 낮춤 · 다리 모양 · 팔 벌림 상한 · 시선 · 발 고정 · 근육 범위 · 관성 블렌드가 보이지 않는다. 뛰어넘기 · 슬라이딩 · 암살 · 제압 · 끌기 · 막기 · 피격 · 구르기는 예전 보정을 쓰고, 오갈 때 0.2초(`varcoRawBlend`) 섞는다. 앉아 걷기 보폭 줄임(`CrouchStrideNow`)도 꺼짐. 오늘 넣었던 웅크려 멈춤 가슴 · 고개 들기는 삭제.
- **대가(측정)**: 발 고정이 빠져 디딘 발이 미끄러진다 — 편집기 "사람처럼 조작"에서 334프레임(최악 7.26, 출발 가속 중 프레임당 3~5cm, 꺾을 때 13cm), "웅크려 걷기"에서 616프레임(최악 6.50, 정속 걷기에서도 프레임당 약 1cm). 빌드 57까지는 발 고정 IK가 이를 가렸다(1프레임). 대기 팔 벌어짐 · 손 파고듦(예전 팔 보정의 이유)도 원본대로 다시 생길 수 있다. 되돌리려면 `varcoRaw = false`(보정 전부 복귀) 또는 다리만 발 고정을 남기는 방식 검토.
- 편집기 확인: 앉기 골반 0.38m(무릎 꿇고 한 손 짚기), 앉아 걷기 골반 평균 0.65m · 1.20 m/s, 영상 `Captures/crouch_video/`(묶은 것: 작업 폴더 `varco_raw_sit_walk.mp4`).
- **빌드 58 회귀(1배속, 13개, 모두 exit 0 · 예외 0)**: UI 5개 해상도 · 그래픽 · 시점 정상, 기술 시험 문제 0건, 정답 봇 홀 경로 탈출(315.4초), 암호 경로 정답 봇 212초 홀 동쪽 경비에게 붙잡힘(빌드 57과 같음). 사람 대역 시드 3은 4회 모두 실패(빌드 57은 1회차 탈출, 빌드 56은 실패), 시드 5도 4회 실패(사무동 감독관 126.8초 — 빌드 56과 같은 자리). 판정 규칙은 26절의 웅크림 값 그대로라 봇 결과 차이는 판마다 갈리는 범위로 본다(사람 대역은 X 앉기를 쓰지 않았다).
- **자동 잠행 삭제(빌드 58 뒤, 아직 빌드 안 함 — 사용자 "저절로 몸을 낮추는건 없애고")**: `PlayerController`의 `autoStealth` · `AutoCrouching` · `UpdateAutoStealth` · `GuardWithin` · `VirtualAutoStealth`를 지웠다. 앉기는 Ctrl/C로만. 상태줄 "(경비 근접)" 표시와 첫 안내(`StealthSkills`)도 삭제. 시험도 바꿈: 기술 시험(`PlayTour.Skills`)은 경비 6.5m 뒤에서 "저절로 앉지 않음"을 기대(사진 `skills_*_경비근접_서있음`), 사람처럼 조작 웅크려 걷기의 `[자동]` 단계는 `[경비 근접]`으로 이름을 바꾸고 판정을 "키 없이 앉음"으로 바꿨다. 편집기 확인: 자세는 키를 누를 때만 4번 바뀌었고 경비 6~7m에서도 서 있었다. 씬에 남은 `autoStealth` 직렬화 값 3줄은 쓰지 않는다(Unity가 무시).
- 같은 시험의 원본 그대로 측정: 디딘 발 미끄러짐 766프레임(최악 6.66), **팔 벌어짐 778프레임(정면 위팔 각, 기준 서기 32° · 앉기 40°, 최악 84°)** — 예전 팔 보정(`armSpreadMax`)과 클립 팔 수정이 빠져 VARCO 원본 팔이 그대로 나온다.

### 2026-12-13 실제 사람과 보행 비교(측정만, 코드 동작 변화 없음)
- `ShadowProtocolHumanProbe`가 프레임별 원자료를 `Captures/gait_<probe|sitwalk>_<raw|fix>.csv`로 남긴다. 명령줄 `-varco-raw-off`를 주면 `CharacterProceduralPose.ForceRawOff`가 켜져 예전 보정 상태로 잰다.
- 결과 보고서: `C:\Users\나민재\Downloads\사람손_3D작업\GHOST-7_보행_사람비교_2026-12-13.md`
  - 원본 그대로: 걷기 디딤마다 발끝이 12.5cm(초속 41cm) 밀림, 출발·멈춤 때 최대 1.7m. 걷기 팔 벌림 평균 29°(사람 6.4 ± 3.1°, Kahn 2019).
  - 원인은 바르코 클립 자체다. 몸이 다리보다 22~29% 빨리 나아가고, 팔 벌림도 클립에서 이미 21~30°다.
  - 보정을 켜면 발은 거의 0이 되지만 팔 벌림 평균은 24°로 남는다(상한 방식이라 평균은 못 내림).

### 2026-12-13 오후: 사용자 "모두보정해서 동작에서의 어색함이없게 고쳐놔" (진행 중, 빌드 59 전)
- 게임 보정 다시 켬: `CharacterProceduralPose.varcoRaw` 기본 false(발 고정·팔 상한·걷기 팔 보정 복귀).
- 클립: 이동 6개를 팔 고친 클립(`_backup_clips_20261213_before_raw`, 다리는 VARCO 원본과 같음)으로 되돌렸다. 원본 그대로 판은 `_backup_clips_20261213_raw_varco/`.
- 걷기·뛰기 팔 흔들기 추가 다듬기: `02_blender_work/scripts/refine_swing.py`(Arm·ForeArm 키만). 걷기 = 앞뒤 흔들기 0.75배 + 앞으로 4°, 팔꿈치 굽힘 0.55배. 뛰기 = 팔꿈치 90° 중심에서 흔들기에 따라 ±15° 접혔다 펴짐(손-몸 32mm 미만 프레임은 변경을 줄임). 손 파고듦 0, 손-몸 최소 33mm.
  - 실행: `blender -b --factory-startup --python refine_swing.py -- 05_final_export/_backup_20261204f/ghost7_work_refine5.blend 05_final_export/_backup_clips_20261213_before_raw <out> Walk,Run`
- 게임 걷기 팔꿈치 추가 굽힘 `walkElbowBase` 14 → 2, `walkElbowSwing` 0.3 → 0.15(주인공만 쓰는 값).
- 측정(편집기, 걷기 정속): 디딘 발 미끄러짐 거의 0. 팔 앞뒤 −10.5~21.7°(사람 −7.7~16.7), 범위 32°(사람 24.5 ± 8.5), 벌림 평균 20.8°(사람 6.4 — 슈트 허리 장갑 때문에 손-몸 4cm를 지키는 하한), 대기 9.7°, 앉아 걷기 6.8°.
- **띄워 둔 편집기로 시험**(사용자 지시 "껏다켰다하면서 체크하지말고 띄워놓은창으로 계속 체크해"): `Editor/ShadowProtocolCommandFile.cs`. `Captures/cmd/command.txt`에 `refresh` / `playtest 이름,이름` / `anim` / `build` / `set 형식 필드 값`을 쓰면 열린 편집기가 실행하고 `Captures/cmd/log.txt`·`done.txt`에 남긴다. 씬 파일을 바깥에서 고치면 확인 창이 떠 편집기가 멈추므로 값은 `set`으로 바꾼다.
- 언리얼식 보폭 늘이기(`CharacterProceduralPose.ApplyStandStride`, `standStrideWarp`·`strideWarpShare` 0.5·`strideMaxDrop` 0.06·`standMinFootGap` 0.09, `CharacterAnimDriver.StandStride`): 속도 비율의 제곱근만큼 보폭을 늘리고 나머지만 재생 속도로. 걷기 보폭 1.17배 · 재생 1.15배(예전 1.37배). 출발·멈춤 디딘 발 밀림 최대 17 → 5cm.
- 팔 벌림 상한 `ClampArm`: 정면 투영 비율 0.25에서 끊던 것을 0.15~0.35에서 서서히(뛰기 한 프레임 13° 튐 → 없어짐).
- 빌드 59는 보폭 늘이기 전에 만든 것(사용자 지시로 실행 파일 회귀 시험은 중단, UI 4개만 통과). 시험은 편집기 `playtest`로만 한다.
- 영상: `C:\Users\나민재\Downloads\사람손_3D작업\ghost7_보정후_걷기뛰기.mp4`
- 2026-12-13 저녁 출발·멈춤(바르코 새로 뽑음, 80포인트): 흐름 394d7222의 리깅 노드 d066a59b에 Animate 8개(몸 이동 포함). 원본은 `01_varco_source/agent_rig/ghost7@<키>.fbx`, 최종 리그 옮기기는 `add_clips_agent.py -- WalkStopL,...`(새 2.5단계 바닥 맞추기 FLOORFIX: 몸이 떠오르던 것을 골반에서 뺌).
  - 유니티 클립: StopL(WalkStopL 62~121), StopR(WalkStopR 82~135), StartWalk(WalkStopR 5~53). 애니메이터에 LocoT(정규화 시간) 상태 3개.
  - `CharacterAnimDriver.UpdateLoco`: 멈춤은 남은 감속 거리 v²/2a로, 출발은 간 거리로 재생 위치를 정한다(언리얼 Distance Matching). 왼발·오른발 멈춤은 지금 들린 발로 고른다.
  - 거리 표 `Ghost7LocoTables.cs`는 손으로 고치지 않는다. 편집기 명령 `locotables`(ShadowProtocolLocoTables.Generate)가 유니티 클립의 RootT 곡선으로 다시 만든다. 멈춤은 "발 다 디딘 프레임"까지만 거리로 맞춘다.
  - 편집기 명령 추가: `ghost7`(GHOST-7 모델·클립 다시 가져오기), `locotables`.
  - 안 쓴 것: RunStop(실제로는 뛰다 멈추지 않음), TurnL/R(55°/79°), WalkTurnL/R, WalkStart(walk33). 05_final_export에 있다.
  - 회귀(편집기, 15:32): 파쿠르 3 · 사물함 · 경사로 · 전투 3 · 암살 2 · 끌기는 오류 0. 봇 HallQuiet LOST(문 경비 기절체가 먼저 발견됨) · OfficeTools 탈출 지점 시간 초과(54/56) · 캣워크 21/21.
    출발·멈춤을 끈 비교(locoClips=false)에서도 HallQuiet LOST(53/76) · OfficeTools 같은 곳 시간 초과 → 이번 변경과 무관한 기존 문제(봇 경로가 46/50단계 시절 WON 이후 레벨·조작 변경으로 깨진 것으로 보임). 보고서 `Captures/playtest_report_loco_on.txt` · `_loco_off.txt`.
- 2026-12-13 밤 뛰다 멈춤 · 제자리 돌기 · 걸으며 꺾기(바르코 80포인트 더, 리깅 노드 d066a59b): 원본 `01_varco_source/agent_rig/ghost7@{running_stop,forward_run_stop,sprint_forward_run,standing_turn03,standing_turn06,turn12,turn13,right_turn07}.fbx`, 최종 `05_final_export/ghost7@{RunStopA,RunStopB,RunStopC,Turn90A,Turn90R,Turn180L,Turn180R,Turn180R2}.fbx`.
  - 유니티 클립: RunStop(RunStopA 26~102), Turn90R(35~98, 애니메이터 Turn90L = 거울), Turn180L(53~167), Turn180R(59~172), WalkTurnL(62~112), WalkTurnR(78~130). 회전 클립은 몸 회전을 포즈에 굽지 않는다(`ShadowProtocolGhost7.TurnClip`).
  - `Ghost7LocoTables`에 RunStopRem · *Yaw(몸 회전 곡선) · Turn*PX/PZ(몸 이동) 추가. 표를 쓰는 코드를 넣기 전에 `locotables`를 먼저 돌려야 컴파일된다.
  - `CharacterAnimDriver.TryTurn`·모드 4(제자리)/5(걸으며): 회전은 클립 곡선 1배(`turnScaleDev` 0), 85%에서 걷기로. `PlayerController.ExternalTurn`(1 = 서서 돎, 2 = 몸 방향으로 이동), `MoveDir` 추가. `CharacterProceduralPose.clipDrivesFeet`(제자리 돌기 중 발 고정 쉼).
  - 시험 장치: "입력 있는데 멈춤"에서 제자리 돌기 제외, CSV에 moverYaw · hipsYaw 열.

## 28. 2026-12-13 저녁 — 소품 Blender 정리 · 배경 상자 → 항구 건물 (사용자 "모든소품들 블랜더로 가져가서 깔끔하게 보이게 다듬어서 가져와 그리고 배경에 보이는 도형도 건물형태로 뽑아서 항구느낌이 살게 만들어")
- 소품 14종 FBX 덮어씀(같은 경로·.meta → 씬 연결 유지): SP2_{camera,desk,drums,forklift,laser,lockers,pallets,server,tarp}, Prop_{Bins,Crate,DataCore,Shelf,Wall}. drums·lockers·pallets 텍스처도 다시 구움.
  - **FBX 축 주의**: 원본 소품은 Blender 기본(`bake_space_transform=False`, 노드 X −90°)으로 내보낸 것이고 씬 인스턴스가 거기에 맞춰져 있다. 다시 내보낼 때도 같은 설정이어야 한다(bake True로 내보내면 눕거나 돈다). 검사 결과 14종 모두 중심·크기 차 1cm 이하.
  - 스크립트·.blend: `ArtSource/blender_props_harbor_20261213/props/`(reexport.py가 최종 내보내기). 원본 백업: `C:\Users\나민재\Documents\user\ShadowProtocol_backup_20261213_props\`.
  - 사물함 씬 MeshFilter 4개는 `harbor.txt`의 `lockers` 명령으로 FBX 메시로 교체함(예전엔 lockers_fixed.asset).
- 배경: `ScenePolish.Apply`의 `BuildSkyline`(흰 상자 고층) → `ShadowProtocolScenePolishHarbor.Build`. Blender로 만든 항구 건물 19종(`Models/Harbor/harbor_buildings.fbx`, 생성 스크립트 `ArtSource/blender_props_harbor_20261213/harbor/harbor_buildings.py`, 이쪽은 bake True: 회전 0이면 문 +Z, 크레인 붐 −X) 53채 + 땅 판·물길 끝 벽 10개. 건너편에 컨테이너 크레인 3기·RTG·컨테이너 블록·등대, 야드 둘레에 창고·작업동·탱크·사일로, 먼 도시 고층 16채(창 텍스처 `Textures/Harbor/HB_Window*.png`). FarBuildings는 끔. 레벨 70m 안 건물만 그림자, 조명탑 중 가까운 것은 실제 스포트 조명(그림자 없음).
- 편집기 명령 통로 2: `Captures/cmd/harbor.txt` → `harbor_log.txt`(command.txt가 비어 있을 때만 실행). `harbor`(배경 다시 짓고 씬 저장) · `shots 꼬리표 [보기들]`(→ `Captures/harbor/`) · `propcheck 꼬리표` · `lockers` · `navcheck x0 z0 x1 z1` · `info`.
  - **편집 모드 렌더 주의**: 한 편집기 프레임에서 cam.Render를 수십 번 하면 D3D12 메모리 부족(8007000e)으로 편집기가 꺼진다(17:26 실제로 꺼짐). shots는 0.4초에 한 번씩 그린다.
- 시험(편집기, 18:21~18:36): 파쿠르 · 사물함 · 경사로 · 전투 오류 0. 봇 HallQuiet 두 번 모두 들키지 않고 탈출 지점 도착(t≈318) → 결말 선택 창이 조작을 잠가 "timeout at extraction 74/76"으로 기록됨(봇이 선택 창을 고르지 않는 시험 장치 한계, 이번 변경과 무관). 보고서 `Captures/playtest_report_harbor1.txt`.

## 29. 2026-12-13 밤 — 모션·그래픽 손질, Fable 5.2 검수, 하회탈 주인공 (사용자 "그래픽적으로나 모션 에니메이션쪽으로 어색하거나 … 다 하고나서 페어블5.2 로 검수해", "영상은 나중에 촬영해", "시험 끝나면 바로 뽑고 지금은 암살검이 아예없으니까 그부분 살려주고")
- **제자리 돌기 발**(`CharacterProceduralPose.cs`): 몸 속도가 0이라 휘두르는 발을 안 들어 발끝이 바닥에 끌렸다 → `clipDrivesFeet`일 땐 클립 발 속도만으로 휘두름 판정, 들기 높이 `pivotSwingClearance` 0.05. 이어 돌기 중에도 발 고정을 켜 둔다(끄면 시작 순간 두 발이 함께 풀려 6cm 떴다, 조작 F496~501). 몸 방향 40° 규칙은 돌기 중 쓰지 않는다.
- **돌기·꺾기 진입**(`CharacterAnimDriver.cs`, Fable 지적 반영): 돌기 상태는 자기 시간 매개변수 `TurnT`(애니메이터 빌더도 추가)로 멈춤의 `LocoT`와 분리, 막힘(암살·뛰어넘기·끌기) 땐 크로스페이드 없이 `LocoRelease`, 돌기 기준 방향은 앞 프레임 방향(11° 먼저 꺾임 없앰), 걸으며 꺾기 중 입력이 45° 넘게 바뀌면 끊음, 0.88에서 걷기로, 짧은 입력은 끝나면 멈춤, RunStop 섞기 0.2초.
- **배**(`ShadowProtocolScenePier.cs`, 명령 `shipdetail`): 거주구 남·서쪽 창 4줄과 층 구분선, 선체 철판 텍스처(`Textures/Pier/PierHullPlating.png`), 선미 끝면 판, 띠는 무늬 없는 재질. 선미가 밝은 건 4000nit 가로등 탓이라 조명은 안 건드림.
- **명령** `scan`: 무늬 없는 밝은 큰 면 나열.
- **Fable 5.2 검수**: 높음 2 · 중간 6 지적 중 선미 조명 빼고 반영. 안 한 것: 실행 순서 지정, 걸으며 꺾기 중 지지 발 1~3cm 뜸, 웅크린 채 빠른 회전, 현문·계류줄 단순, 노멀맵 없음, Turn90R/L·Turn180L·WalkTurnL 측정 안 함.
- **회귀**: 사람처럼 조작 19/19(발 뜸 0, 미끄러짐 2프레임 최악 1.43 — 원 그리며 걷기·멈춤, 이전에도 있던 종류), 나머지 13개는 `Captures/playtest_report_review3.txt`. CSV `gait_probe_raw_v19.csv`.
- **하회탈·도포 GHOST-7**(바르코 350포인트, 게임엔 아직 안 넣음): `ArtSource/Characters/ghost7_hahoe/`. 뼈 23개 이름 같음 + 손가락 30개, 같은 키에서 골반 0.905배(바꿔 끼우면 보폭 표·발 IK 다시 맞춤), 허리 뒤 칼집 단검이 메시에 붙어 있음(찌를 때 손 칼과 겹침 처리 필요). 확인 사진 `03_renders_check/`. 지금 모델은 그대로 보관.
- **2026-12-13 밤 주인공 교체**(사용자 "바꿔 끼우고 보폭이랑 칼 겹침도 맞춰"):
  - Blender `ArtSource/Characters/ghost7_hahoe/02_blender_work/scripts/build_final.py`: 키 1.80m(배율 1.857), 손가락 뼈 `HandLoRA_Bip01_*_Finger{i}{,1,2}` → 옛 리그 이름(`RightHandThumb1`…), 허리 뒤 단검 손잡이(코등이부터 +x쪽 147면)를 `ghost7_sheathHilt`로 떼어 `05_final_export/ghost7_final.fbx`(+ textures 2K). 몸 16.5k 사각면, LOD 없음.
  - `knife_prop.py`: 손 칼 소품을 새 RightHand 뼈로 9.1° 돌려 옮기고 재질 칸 2개(날·손잡이) → Unity `ghost7_knife_blade/grip.mat`(옛 소품은 몸 아틀라스 UV라 새 텍스처에서 색이 깨짐).
  - `ShadowProtocolGhost7`: `ModelSrcDir`(모델·텍스처·소품), 클립은 옛 폴더 그대로. `MatchClipSkeleton = false` — 클립 아바타는 클립 파일 자기 뼈대(옛 쉼 자세)로, Humanoid가 새 모델로 옮긴다(쉼 자세가 목 49°·팔 17°·발 15° 달라 덮으면 근육값이 틀어짐). 되돌리기: `ModelSrcDir = SrcDir` + `MatchClipSkeleton = true` 뒤 `ghost7`, 또는 `ArtSource/Characters/ghost7/_backup_unity_model_20261213_before_hahoe/`.
  - `StabProps`: 손에 칼이 나온 동안 `ghost7_sheathHilt` 숨김(칼 두 자루 겹침 없앰).
  - 보폭: `ShadowProtocolLocoTables`가 모델 humanScale(1.034)/클립(1.135)=0.911로 거리 표를 다시 잰다(회전 위치 표 SamplePos도 모델 크기 곱함). 명령 `playermodel`이 열린 장면에서 반투명 목록·자연 속도(걷기 1.067, 달리기 4.626, 앉아 걷기 1.335)를 다시 넣고 저장.
  - 제자리 돌기 발 고정: 다른 발이 디뎌 있고 몸이 `pivotYawRelease`(60°) 넘게 돌면 놓는다(경사로 180° 돌기 무릎 교차 0.71 없앰).

## 30. 2026-12-13 밤 — 앉은 자세 뒤돌아 출발 발 끌림 · 하회탈 5차(Blender만) · 소개서 이야기 (사용자 "발 미끄러짐부터", "탈은 조금더 다듬고 …", "더 다듬어", "스토리는그대로 넣으면 될거같아")

- **발 끌림 원인**: 시험 「웅크려 걷기」 [짧게 출발2] F976~980(앉은 자세에서 180° 뒤돌아 출발) 오른발이 바닥 아래 3~9cm로 4~12cm/프레임 끌림(디딘 발 미끄러짐 5프레임, 최악 6.11).
  마무리 단계별 발끝 높이를 재 보니 `FinishPlayerPose` 끝까지는 발끝이 4~7cm 떠 있었고, 그 뒤 `AnatomyLimiter`(실행 순서 900)가 "오른 다리가 몸 안쪽으로 넘어감"(40~52°)을 고치며 허벅지를 바깥으로 세우자 발이 내려갔다(지킴이는 바닥을 모름).
- **고침**: `CharacterProceduralPose.KeepSwingFeetAfterAnatomy` — 지킴이가 주인공을 고친 직후, 고정되지 않은(휘두르는) 발만 지킴이 전 높이로 무릎을 굽혀 되올린다(수평 위치·발 회전·디딘 발은 그대로). `AnatomyLimiter.LateUpdate`가 고치기 전 발 위치를 넘겨 부른다.
  처음 시도(먼저 들기 단계에서 발끝 높이로 붙잡기 연장)는 효과가 없어 되돌렸고, 진단용 단계 기록도 지웠다.
- **하회탈 모델(Blender만, 게임엔 아직 안 넣음 — 사용자 확인 뒤 넣기)**: `ArtSource/Characters/ghost7_hahoe/02_blender_work/scripts/mask_hahoe_half.py` 5차 — 탈은 나뭇결 판재·누런 옻칠·손때, 입·턱은 주조 청동판(리벳 4개, 닳은 밝은 테두리), 복건은 `fit_bokgeon.py`. blend·FBX·텍스처는 .gitignore(`/ArtSource/**`, `05_final_export/`)라 로컬에만 있다. 넣을 때: `ShadowProtocolGhost7.cs`에 `ghost7_bokgeon` 재질(검은 비단 HDRP/Lit, 노멀 OpenGL) 연결 → `playermodel` 명령 → 「하회탈 얼굴 사진」 시험.
- **문서**: `Docs/contest/01_작품소개서.md` 1·2절을 "캐릭터 → 장르 → 이야기(AI에게 맡김)" 순서로 다시 쓰고 2-5 등장인물(로봇 GHOST-7) 추가, 낡은 자동 잠행·웅크림·슈트 문구 정리. `02`·`03`도 맞춤. `STORY.md` 주인공 절을 로봇 설정으로. 사용자가 채울 빈칸 [ ] 남음.

## 31. 2026-12-14 — 제작 공정 숨김 · 앉은 손 · 쪽지 카드 · 소품 모델 교체(Fable 5.2) (사용자 "제작과정 게임에서 안보이게 하고 앉을때 왜 손한쪽이 올라가있니? … 소품이나 힌트얻는거 … 신경좀써", "모델수정은 fable5.2한테 시킨다음에 … 실제로 행동해서 고쳐놓은다음에 이야기해", "모든 모델 장점사용해서 에이전트로 굴려서 빠르게")

- **제작 공정 숨김**(`GameUI.cs`): 타이틀 버튼 삭제(설정·크레딧·종료 위로), 일시정지 "크레딧", 크레딧 창의 "제작 공정 보기" 삭제. `OpenGallery`는 남김. 크레딧 글: 주인공 = 하회탈·도포 로봇 GHOST-7, 소리 = VARCO Sound.
- **앉은 손**(`CharacterProceduralPose.ApplyCrouchRestHand`): VARCO `CrouchKneelIdle` 클립 내내 왼손이 골반보다 0.23m 높고 0.41m 앞에 떠 있었다(Blender로 잼) → 앉아서 느릴 때 왼팔 TwoBoneIK로 왼무릎 위에 얹음(내릴 때 0.4초, 들 때 0.25초).
- **쪽지 카드**(Sonnet 작성, `CodeNote.cs`·`GameUI.ShowNoteCard`·`PuzzleState.NoteLines`): 떠 있던 공(marker) 끔, 읽으면 오른쪽 가운데로 종이 카드(장소·문장 3줄·색 기호와 숫자·코드 조각 n/4 네 칸)가 0.25초에 들어와 4.5초 머묾. 다시 읽어도 조각 수 그대로. 종이 위 글자는 읽기 전 기호만.
- **소품 모델**(모두 Blender 5.2, Fable 5.2 에이전트 제작, 게임 사진 `Captures/props/`로 확인):
  - 퍼즐: `Models/Puzzle/` 키패드·배전반·메모지·클립보드·화이트보드 → `ShadowProtocolPuzzleProps.Apply`(명령 `harbor.txt puzzleprops`, 씬 빌더 `BuildPuzzles` 끝에서도 부름). 화면·색 버튼·램프·색 띠는 기존 재질 그대로(퍼즐 코드가 색을 바꿈), `KeypadPanel.screen`·`BreakerPanel.lamp` 새 부품으로 연결. 쪽지: 빨강·파랑 메모지, 초록 화이트보드, 노랑 클립보드.
  - **화이트보드 자리**: 옛 (-4.8, 1.6, 14.52)는 180° 열린 사무실 문짝(x -5.12~-4.21)과 겹쳐 4분의 3이 가려졌다 → `ShadowProtocolPuzzleProps.WhiteboardPos` (-6.05, 1.6, 14.52). 봇 `NoteStand`는 정면 1.1m가 상자 안이면 NavMesh 가장 가까운 곳.
  - 부두: `Models/Props2/` MotherBike·PierLadder·Gate·Ship·Crane → `ShadowProtocolPierProps.Apply`(명령 `pierprops`, `ScenePier` 끝). 옛 도형은 렌더러만 끄고 충돌체 남김. 오토바이 기울기 (0,8,-9)→(0,8,9)(옆 받침이 왼쪽). 전조등은 `PierRuntime`이 모델 `HeadLamp`를 먼저 찾음. 배·크레인 창·등은 재질 칸 이름으로 발광 재질.
  - 실내: VaultCase(레시피 통은 `Goal_DataCore/Recipe_Mother/RecipeModel`, 유리는 기존 투명 재질)·DuctFan(날개는 코드가 돌리는 `Blades/BladesModel`)·ArgosScreen(테두리만, 숫자 화면은 코드 쿼드) → `ShadowProtocolPierProps.ApplyInterior`(명령 `vaultprops`). 진열장 조명 `GoalZone.glow` 0.6→0.3(0.6은 종이가 하얗게, 0.15는 너무 어두움).
  - 사물함: 텍스처를 옛 VARCO에서 옮겨 굽지 않고 3D 위치 기준으로 새로 구움(`ArtSource/blender_props_harbor_20261213/props/lockers_tex_*.py`), 재질 `_MetallicRemapMax` 0→1. 계단 얼룩·초승달 자국 없어진 것 게임 사진(`Captures/locker_sit_back.png`)으로 확인.
- **편집기 도구**: 시험 「쪽지 카드 사진」(`ShadowProtocolNoteShot`: 편집기를 일시정지하고 프레임을 직접 넘김 — 편집기 창이 뒤에 있으면 게임 루프가 거의 안 돌아 Time.time이 멈췄다. 화면 덮개 캔버스를 잠깐 카메라용으로 바꿔 UI까지 렌더), 「소품 사진」(`ShadowProtocolPropShots`, 판 모양은 앞면에서), `harbor.txt near x y z r`(반경 안 렌더러 목록).
- **남은 것**: 진열장 명판 "#0417 VELOS ARCHIVE"와 `recipe_card.png`는 옛 이야기 글(모델 카드는 "마더의 떡볶이"로 새로 씀). 하회탈 주인공은 게임에 안 넣음(사용자 확인 전).
- **회귀(2026-12-14 13시경)**: 처음 돌렸을 때 앉은 손 IK의 팔꿈치 기준점을 몸 바깥 0.35m로 밀어 「웅크려 걷기」 팔 벌어짐 239프레임(최악 53°) → 기준점을 아래·뒤로 바꿔 0. 최종: 웅크려 걷기 32/32(발 미끄러짐 0, 손 파고듦 7프레임 최악 0.03) · 사물함 앞 웅크림 3/3 이상 없음 · 조작 19단계 19/19(달리기 팔 벌어짐 12프레임 최악 40.68, 미끄러짐 1프레임 0.61 — 12-13 하회탈 교체 직후 `playtest_report_hahoe1.txt`와 같은 값) · 경사로 10/10(무릎 교차 4프레임 0.32 — `hahoe2`와 같은 값). 콘솔 오류 0.
- **남은 것 정리(같은 날 오후, 사용자 "남은거 마저해결하고 이야기해")**:
  - 진열장 명판 "#0417 VELOS ARCHIVE"는 게임 공개 카드 「벨로스 기밀 보관 #0417」과 맞아 그대로. 어긋난 건 진열장 속 떡볶이 레시피 통(옛 4판 이야기) → Fable이 **사고 원본 기록물**로 다시 만듦(`Recipe_Mother` 이름 유지: ARGOS LOG #0417 카트리지·출력 로그 묶음 "02:14 크레인7 안전 정지 해제…"·봉인띠·기밀 도장·증거 태그, 상태등 `RecordLed`는 텍스처 발광 `Props2_RecordLed`).
  - **덕트 환풍기 카세트**: 멈춰도 충돌체만 꺼져 모터·날개를 뚫고 지나갔다 → 모델을 `Housing`(빈 통)·`Cassette`(경첩 원점 (-0.5,0,0.6))·`Blades`로 나누고 `DuctFan.door`가 날개가 선 뒤 창고 쪽(로컬 Y +90°)으로 75°/초 연다. 날개 축(옛 `Blades`)은 카세트 자식. 시험 「환풍기 정지·덕트 통과」(웅크려 x 9.36까지 통과, `Captures/duct_open.png`), 편집기 `harbor.txt fanopen on|off`(사진용, 저장 안 함), 시점 `shots <태그> vault_rec_e,vault_rec_s,duct_wh`.
  - 아르고스 화면 테두리 다시(명판·카메라 돔·나사·브래킷, 상태등 `StatusLeds` 텍스처 발광). 실내 모델 다시 넣기 `harbor.txt vaultredo`(옛 모델 지우고 FBX 다시 배치).
  - **화이트보드 쪽지 다시 옮김**: 서쪽(-6.05)은 복도 감독관(-1,13.1, 서쪽을 봄) 시선이 양문 틈(x -4.2~-2.4)으로 들어와 봇이 숨기만 되풀이(HallQuiet 단계 23 시간 초과) → 동쪽 문짝 오른쪽 빈 벽 (-0.66, 1.6, 14.52)(시선이 벽에 막힘), 그 자리 안전 포스터는 서쪽(-6.05)으로(`PosterMovedX`, `ScenePolishInterior`도 같이).
  - 봇 `NoteStand`: NavMesh에 늘 맞추니 빨강 쪽지 서는 자리가 1.5m 밖으로 밀려 「손이 안 닿음」 → 정면 1.1m가 걸을 수 없을 때만, 읽는 거리 안일 때만 옮김.
  - **일시정지 메뉴** 게임 사진(`Captures/pause_menu.png`, 시험 「쪽지 카드 사진」 마지막): 제작 공정 없음 확인. 무전 자막이 메뉴 아래로 비쳐 「P / Esc : 계속」과 겹쳤다 → 일시정지 중엔 자막 숨기고 남은 시간 멈춤(`GameUI.UpdateRadio`). 시험 도구가 매 프레임 「작전 시작」을 불러 일시정지가 바로 풀리던 것도 고침.
  - **달리기 팔 벌어짐** 12프레임(최악 40.7°) → 2프레임(32.3°, 기준 32°): 앞 보정(26°)이 비율 0.15~0.35에서 서서히 빠져 팔을 뒤로 흔든 프레임엔 절반만 들었고, 튐 거르기·발 처리 뒤 6~8° 더 벌어졌다 → `FinishPlayerPose` 끝에서 31°(5° 넉넉) 상한을 비율 0.10~0.25에서 다 넣어 한 번 더(서 있을 때만 — 웅크림까지 넣으면 손이 허벅지 바깥에 붙어 웅크려 걷기 손 파고듦 7→51). 손 파고듦 조작 19단계 4→8프레임(최악 0.02 그대로). 측정 문턱은 안 바꿈, 측정 기록에 팔별 각·비율 진단만 덧붙임.
  - **경사로 무릎 교차 4프레임(0.32)은 못 고침**: 180° 돌아 달려 나갈 때 오른발이 이미 놓여 빠지는 중(w 0.8→0.5)이라 왼발이 63~83° 돌 동안 붙잡힘(진단 `CharacterProceduralPose.FeetDebug`). 「다른 발이 놓였으면 이 발도 놓기」를 넣어 봤으나 놓인 뒤 무게가 천천히 빠져 0.32 그대로였고 「서 있는데 발이 뜸」이 새로 생겨 되돌림.
  - 최종 시험: 조작 19단계 19/19 · 웅크려 걷기 32/32 · 경사로 10/10 · 사물함 3/3 · 환풍기 통과 · 봇 HallQuiet 쪽지 4장 모두 읽고 단계 40/76 「홀 감독관에게 발각 t=201.9」(12-13 `hahoe2`와 시각·단계까지 같음 — 오늘 바뀐 것과 무관, 그 뒤 배전반·덕트 구간은 봇으로 못 봄). 콘솔 경고는 Unity 내부 JobTempAlloc 3줄(어제도 있음).
- **경사로 무릎 교차 해결(같은 날 저녁, 사용자 "못고친거 fable5.2추론 단계높여서 해결해봐", Fable 5.2 추론 max 에이전트, 구독 한도로 — 이 세션엔 ANTHROPIC_API_KEY 없음. 앞으로 무거운 작업자는 `bash ~/.claude/tools/api_worker.sh <작업 폴더> <프롬프트 파일> --model claude-fable-5-2 --output-format json`)**:
  - 원인: 180° 돌기 클립(Turn180R/L)은 축발을 몸 바로 아래 둔 채 다른 발만 휘돌리는데, 실제 축발은 멈출 때 디딘 자리(경사로에서 클립 자리보다 25~30cm 뒤)에 고정돼 있어 몸이 돌면 X자로 넘어갔다. 12-13의 60° 놓기 규칙은 다른 발이 디뎌 있을 때만이라 다른 발이 휘도는 중엔 못 놓았다.
  - 고침(`CharacterProceduralPose.cs` 998~1054·1204~1213·1261~1273·1312·1330행, `pivotRestepCross` 0.10·`pivotRestepWindow` 0.14초): 제자리 돌기 시작 0.14초 안에 축발(애니메이터 상태로 판별)이 몸 회전에 실려 반대쪽 다리로 10cm 넘게 넘어갈 자리면 먼저 들어 클립 자리로 한 걸음 옮겨 딛고, 그다음 도는 발도 넘어갈 자리면 놓아 휘돌기로 잇는다. 돌기마다 발당 한 번, 한 발은 늘 디딤.
  - 결과(직접 다시 돌림, `Captures/playtest_report_pivot1.txt`): 경사로 무릎 교차 4(0.32)→0(경사로 돌기 최대 −0.26, 판정 +0.15). 조작 19단계·웅크려 걷기·사물함·제자리 뛰어넘기·전투 기본·기절체 끌기 어제·아침과 같음, 뛰어넘기 손 파고듦 21→22(최악 0.03 같음, 팔 벌어짐 1→0). 콘솔 오류 0. 수정 전·후 같은 프레임 사진 `scratchpad/pvshots/bright_front.png`(전: X자, 후: 나란).
  - 남은 위험: 90° 돌기는 손대지 않음, 왼쪽 180° 돌기 실측 사례 없음(식은 거울), 평지 돌기에도 13~25cm 준비 걸음이 생김, 애니메이터 상태 이름 "Turn180R/L"에 의존. 되돌리기 백업 `scratchpad/backup/CharacterProceduralPose.cs.orig`.
  - 범위 밖 발견(안 고침): 경사로 돌기 중 `CharacterAnimDriver.cs` 278행 `turnCC.Move(d)`가 수평만 움직여 `isGrounded`가 절반쯤 false → 두 발 2~8cm 뜸(측정도 isGrounded 조건이라 못 잡음, 수정 뒤 최대 2.4cm로 원본 3.5cm 이하).
- **무릎 수정 뒤 남은 확인(같은 날 밤, 감독 세션 경유 사용자 "확인마저하라고해")** — 새 시험 「돌기 모음(평지)」「돌기 모음(경사로)」(`Editor/ShadowProtocolTurnProbe.cs`, 입력을 살짝 비틀어 왼쪽 180°를 일부러 냄: 정확히 뒤는 늘 오른쪽 클립이었다. `ShadowProtocolHumanProbe.CurrentActName` 속성 추가). 기록 `Captures/playtest_report_turns1.txt`, 사진 `Captures/turn_*`.
  - 왼쪽 180°(Turn180L): 평지 무릎 교차 최대 −0.56·−0.23(달려 나가기), 경사로 −0.28·−0.43 → 문턱 +0.15 넘은 프레임 0. 오른쪽 180° 평지 −0.28, 경사로 −0.34.
  - 90° 돌기(손 안 댐): 평지 −0.83·−0.64, 경사로 −0.44·−0.50 → 이상 없음.
  - 평지 준비 걸음: 앞 사진 0.06~0.62초에서 발이 바닥을 딛고 옮겨짐, 시험 측정 발 미끄러짐·뜸 0(손 파고듦 2프레임 0.02뿐). 어색함 못 찾음.
  - 경사로 돌기 중 두 발 뜸: 서 있을 때 발목 높이 대비 최대 4.2~7.8cm(평지 0.2~1.7cm). 원인 = `CharacterAnimDriver.cs` 278행 `turnCC.Move(d)`가 수평(y 0)만 옮겨 그 프레임 `isGrounded`가 꺼짐(평지·경사 모두 돌기 프레임의 약 절반) → `CharacterProceduralPose.cs` 1187·1191·1200행이 땅 판정 꺼짐을 공중으로 보고 골반 내리기·발 바닥 맞추기를 멈춤 → 경사에선 발이 클립(평평한 바닥) 높이에 남아 뜸. 고칠 경우 후보: 돌기 이동에 작은 아래 성분(예 −0.05m)을 더해 땅에 붙인 채 옮기기. **사용자 결정 대기, 안 고침.**
  - 첫 경사로 실행은 돌기 입력을 1.1초 눌러 돌고 나서 경사로(폭 2m) 옆으로 걸어 떨어져 골반 튐·발 뚫음이 나왔다 → 시험 입력을 돌기 길이(0.6~0.7초)로 줄여 다시 돌림(게임 문제 아님).
  - 게임 코드 변경 없음(편집기 시험 도구만) → 회귀 8종 다시 안 돌림. API 작업자 안 씀(비용 $0).
