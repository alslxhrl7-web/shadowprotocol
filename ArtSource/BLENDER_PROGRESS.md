# Blender 다듬기 진행 상황 (2026-11-16 갱신 — A: 환경 전부 완료)

2026-11-13: 바닥까지 하고 멈춤. 2026-11-16: 아스팔트·펜스·캣워크·가로등·트러스·벽·안전선 데칼·바닥 보완까지 끝냄(Opus 5.5 작업자, Fable 크레딧 소진으로 사용자 승인).
남은 것은 B(컨테이너, 별도 .blend)와 C·D(인물·애니메이션)뿐.

## 최종 내보내기 (05_final_export, 이것만 Unity로 가져올 것)
| 자산 | manifest | tris |
|---|---|---|
| env_floor | env_floor_20261116_163500.claudehand.json | 12 |
| env_asphalt | env_asphalt_20261116_142853.claudehand.json | 12 |
| env_fence | env_fence_20261116_163500.claudehand.json | 3554 |
| env_fence_post_end | env_fence_post_end_20261116_163500.claudehand.json | 1376 |
| env_catwalk | env_catwalk_20261116_163500.claudehand.json | 5060 |
| env_lamp | env_lamp_20261116_144337.claudehand.json | 1528 |
| env_truss | env_truss_20261116_163500.claudehand.json | 3592 |
| env_wall | env_wall_20261116_162818.claudehand.json | 684 |
| env_decal_line_yellow | env_decal_line_yellow_20261116_163138.claudehand.json | 2 |
| env_decal_line_white | env_decal_line_white_20261116_163138.claudehand.json | 2 |
- 텍스처(Built-in RP Standard): 자산 고유 = env_floor_* / env_asphalt_* / env_decal_line_*_* , 공용 = env_mat_galv / paint_yellow / steel_dark / concrete / lens / wall_steel / wall_concrete 의 _BaseColor / _Normal(OpenGL +Y) / _MetallicSmoothness(R=금속, A=1-거칠기) / _Occlusion. FBX에도 포함(embed).
- 공용 재질은 월드 스케일 UV: 1 m = UV 1 (콘크리트 2 m = UV 1, 렌즈 0.25 m = UV 1). 벽 재질은 가로 2 m 반복 + 세로 위치 고정(녹물 위치 맞춤).
- 이전 내보내기(재질 수정 전 버전, 11-13 바닥 포함)는 지우지 않고 05_final_export\_superseded\ 로 옮김.
- 검증은 Blender 재가져오기만(치수·스케일 1·tris). unityMCP 연결 실패로 Unity 쪽은 확인 못 함.

## 끝난 것
- **A-1 env_floor (바닥 4x4x0.2 m)** — 내보내기·검증 렌더·재가져오기 검증까지 완료
  - 형상: 4.0 x 4.0 x 0.2 m 깨끗한 박스 12 tris, 원점 윗면 중앙, 스케일 1. (VARCO 원본은 윗면이 약 7 mm 물결, 둥근 테두리)
  - 텍스처 2048: VARCO 윗면 텍스처의 4개 패널 내부만 잘라 구운 조명(저주파 밝기 얼룩)을 평탄화한 뒤, 분산 보존 패치 블렌딩으로 상하좌우 무이음매 타일로 합성. 팔레트 평균 (0.517,0.496,0.475) = 원본 (0.530,0.503,0.480).
  - 신축 줄눈은 2 m 격자(타일 가장자리 + 중앙)로 다시 그려 3x3에서 연속. 노란 안전선은 뺌(데칼 미제작 — 남은 일).
  - PBR: Metallic 0, Roughness 평균 0.80, AO는 줄눈만, Normal은 높이에서 재생성(OpenGL +Y).
  - 파일: Environment\05_final_export\env_floor_20261113_180611.fbx / .claudehand.json, env_floor_BaseColor/Normal/MetallicSmoothness/Occlusion.png
  - 렌더: Environment\03_renders_final\env_floor_before_after.png, env_floor_matcap.png, env_floor_tiling_3x3.png, env_floor_closeup_2m.png
  - 알려진 한계: 2 m 근접에서 VARCO 원본의 잔금(실핏줄 같은 무늬)이 색에 약하게 남아 있음. before_after/tiling 렌더는 노멀 강도 낮추기 전 버전으로 찍힘(closeup만 최신). 검증 렌더 배경이 내장 interior.exr라 색이 따뜻하게 뜸 → 다음엔 중립 회색 배경 권장.
  - **2026-11-16 보완(완료)**: 잔금 대역(약 1~3 px)만 55% 약화(줄눈 보호), 노멀의 잔금 요철 25% 약화, 옅은 실금 4줄(무이음매, 색 -22%, 홈 노멀, 거칠기·AO 반영) 추가. 4개 렌더를 모두 중립 회색 배경 + 최신 텍스처로 다시 찍음. 원래 맵은 02_blender_work\textures\floor_v1_backup\ 에 백업. 최종 FBX: env_floor_20261116_163500.

- **A-2 env_asphalt (아스팔트 4x4x0.2 m)** — 2026-11-16 완료 (Opus 5.5 작업자)
  - 형상: 바닥과 같은 규격 깨끗한 박스 12 tris, 원점 윗면 중앙. 월드 스케일 UV(텍스처 1장 = 2 m, 4 m 판에 2회 반복).
  - 텍스처 2048: VARCO 윗면(base_color.001/orm.001)에서 차선·기름 얼룩·보수 패치·흙 자국·원래 균열을 마스크로 빼고, 국소 평균/대비 정규화(구운 조명·색 얼룩 제거) 뒤 마스크 기반 패치 합성 → 언샤프 → 직선형 실금 3줄(절차적, 무이음매) 추가. 평균색 (0.215,0.204,0.193) = 원본 (0.215,0.204,0.193).
  - PBR: Metallic 0, Roughness 평균 0.84(골재 윗면 약간 매끈, 실금 거칠게), AO는 골재 틈·실금, Normal은 높이에서 생성(OpenGL +Y).
  - 파일: Environment\05_final_export\env_asphalt_20261116_142853.fbx / .claudehand.json, env_asphalt_BaseColor/Normal/MetallicSmoothness/Occlusion.png
  - 렌더(중립 회색 배경 + 태양광): 03_renders_final\env_asphalt_before_after.png, _matcap.png, _tiling_3x3.png, _closeup.png
  - 검증: FBX 재가져오기 4.0x4.0x0.2, 스케일 1, 12 tris. 3x3 타일에서 이음매·반복 안 보임. MetallicSmoothness 알파 보존 확인.
- **공용 재질 5종 (2026-11-16)** — 철물 4종이 공유. 무이음매 1024 텍스처를 numpy로 굽고 월드 스케일 UV(1 m = UV 1, 콘크리트는 2 m = UV 1)로 입힘.
  - env_mat_galv(아연도금: 결정 무늬·흰 녹·긁힘, VARCO 펜스/가로등 팔레트 x1.2 — 팔레트에 구운 그림자가 섞여 있어 보정), env_mat_paint_yellow(캣워크 팔레트, 칩·긁힘·먼지), env_mat_steel_dark(트러스 팔레트, 소량 녹·칩), env_mat_concrete(VARCO 기반 바닥 텍스처를 줄눈만 빼고 재합성 + 기공), env_mat_lens(LED 격자).
  - 파일: 05_final_export\env_mat_<이름>_BaseColor/Normal/MetallicSmoothness/Occlusion.png. Blender 재질명 M_env_galv / M_env_paint_yellow / M_env_steel_dark / M_env_concrete / M_env_lens. FBX에도 텍스처가 포함됨.
  - 생성 코드: helpers의 gen_galv / gen_paint / gen_concrete, 모델 코드: 텍스트 블록 `build_env`.
- **A-3 env_fence + env_fence_post_end** — 2026-11-16 완료
  - 참조 이미지 기준으로 새로 모델링. 모듈 = 기둥 1개(x=0, 원점 = 기둥 바닥 중앙) + 패널(0.07~2.93 m) + 가시철선 3줄(x 0→3.0 m, 다음 모듈 기둥 암에 닿음). 다음 모듈을 +3.0 m에 놓으면 이어짐. 높이 2.40 m(기둥 2.0 m + 45° 암, 암은 +Y 쪽으로 기울어짐 = +Y가 바깥).
  - 80x80 기둥(베벨), 받침판+볼트 4, 사다리꼴 콘크리트 받침, 패널 프레임 30 mm + 세로 6 mm @100 / 가로 8 mm @~190, 클램프 2단, 가시는 125 mm 간격 십자.
  - 기둥 변형 env_fence_post_end: 줄 끝(x=3N)에 회전 없이 놓는 끝 기둥. 패널 쪽(-X)에 압축 버팀대 + 작은 받침, 철선 장력 조절 볼트.
  - tris: 모듈 3554, 끝 기둥 1376. 재질 M_env_galv + M_env_concrete.
  - 파일: 05_final_export\env_fence_20261116_163500.fbx/.claudehand.json, env_fence_post_end_20261116_163500.fbx/.claudehand.json (재질 최종본으로 재내보내기)
  - 렌더: 03_renders_final\env_fence_before_after.png, _matcap.png, _tiling_x3.png(3모듈 + 끝 기둥, 아스팔트 위)
  - 검증: 재가져오기 스케일 1, 높이 2.401 m, 기둥 간격 3.0 m 연결 확인.
- **A-4 env_catwalk (4.0 x 1.4 m)** — 2026-11-16 완료
  - 원점 = 바닥 중앙, 데크 윗면 z=0.25, 난간 윗대 z=1.35(데크+1.10), 중간대 데크+0.55. 길이 방향 X. 4 m 간격으로 이어 놓으면 연속(난간은 모듈마다 둥근 고리로 닫힘, 참조와 같음).
  - 어두운 강 C형강 측재 200x75 2개 + 가로보 3개, 아연도금 그레이팅 2판(지지바 30x3 @34 mm, 가로봉 @100 mm, 테두리 띠) — 실제 지오메트리라 알파 없이 비침. 노란 Ø42 파이프 난간(굽힘 반경 0.13 m 고리) + 기둥 8개 + 받침판·볼트.
  - 5060 tris, 재질 M_env_galv / M_env_paint_yellow / M_env_steel_dark.
  - 파일: 05_final_export\env_catwalk_20261116_163500.fbx/.claudehand.json
  - 렌더: 03_renders_final\env_catwalk_before_after.png, _matcap.png, _tiling_x3.png
- **A-5 env_lamp (6.0 m)** — 2026-11-16 완료
  - 원점 = 받침 바닥 중앙, 총 높이 정확히 6.000 m. 사다리꼴 콘크리트 받침 0.55 m, 받침판 + 앵커 볼트 4 + 직각삼각형 리브 4, 테이퍼 원형 기둥 Ø170→Ø136, 점검구, 슬리브 이음, 굽은 암(반경 0.45 m, +X 쪽으로 0.95 m), 5° 들린 LED 등기구(방열 핀 11개, 렌즈는 M_env_lens).
  - 1528 tris, 재질 M_env_galv / M_env_concrete / M_env_lens. 렌즈는 Unity에서 Emission을 켜면 됨(맵 규격에 Emission이 없어 따로 굽지 않음).
  - 렌더: 03_renders_final\env_lamp_before_after.png, _matcap.png, _closeup.png(등기구·받침 근접)
- **A-6 env_truss (6.0 m)** — 2026-11-16 완료
  - 원점 = 트러스 중심(상·하현 사이 중앙, 길이 중앙). 전체 6.004 x 0.32 x 1.072 m(투광등 포함, 트러스 본체 높이 0.60 m + 벽판 0.76 m).
  - 상·하현 각관 80x60, 양 끝 벽 고정판(볼트 8) + 삼각 거셋(앞뒤), W형 평강 60x8 사재(앞뒤 쌍) + 노드 볼트, 중앙 사다리꼴 거셋, 매단 투광등(봉·요크·방열 핀 13·렌즈).
  - 3592 tris, 재질 M_env_steel_dark / M_env_galv / M_env_lens.
  - 렌더: 03_renders_final\env_truss_before_after.png, _matcap.png, _closeup.png
- **A-7 env_wall (v2b 기준, 4.0 x 3.0 x 0.25 m)** — 2026-11-16 완료
  - 원점 = 바닥 중앙, 길이 X, 두께 Y(±0.125). 하단 콘크리트 0.85 m, 그 위 양면 사다리꼴 골강판(골 30개 = 피치 133.3 mm = 4 m/30, 골 깊이 22 mm, x=±2 m에서 위상 일치 → 옆으로 이어도 끊김 없음), 숨은 심재, 콘크리트 윗단 플래싱 띠, 상단 아연도금 캡(z 2.95~3.00) + 물끊기 립.
  - 벽 전용 재질 2종(위치 맞춤 녹물): env_mat_wall_steel(1024², 가로 2 m 반복 x 세로 = 강판 전체 높이, 캡 아래에서 흘러내리는 녹물 + 하단 녹), env_mat_wall_concrete(1024x512 = 2 m x 1 m, 윗단(V 0.85)에서 흐르는 녹물·물 자국 + 바닥 튐 얼룩). 팔레트는 VARCO v2b 텍스처에서 추출. 캡은 M_env_galv.
  - 684 tris. 재질 M_env_wall_concrete / M_env_wall_steel / M_env_galv.
  - 파일: 05_final_export\env_wall_20261116_162818.fbx/.claudehand.json
  - 렌더: 03_renders_final\env_wall_before_after.png, _matcap.png, _tiling_x3.png
  - 검증: 재가져오기 4.0x0.25x3.0, 스케일 1. 3장 이어 붙여 이음매 없음 확인. (처음엔 숨은 심재·플래싱 립이 겉면과 같은 평면이라 검게 깜빡임 → 5~6 mm 띄워 해결)
- **A-8 안전선 데칼 env_decal_line_yellow / env_decal_line_white** — 2026-11-16 완료
  - 4.0 x 0.125 m 띠(2 tris), 도료 폭 0.10 m, 원점 중앙, 면은 z=+2 mm(바닥 윗면 높이에 원점을 두면 됨). 4 m 바닥/아스팔트 판과 길이가 맞음.
  - 텍스처 1024x64(가로 2 m 반복): 들쭉날쭉한 가장자리, 덩어리진 마모(바퀴 자국 구간은 더 닳음), 때·긁힘. BaseColor 알파 = 도료 덮임 → Unity Standard에서 Rendering Mode Cutout(또는 Fade). 노랑은 캣워크 VARCO 팔레트 (0.886,0.696,0.14), 흰색은 VARCO 아스팔트 원본 차선 색 0.56 x1.4 (구운 그림자 보정).
  - 렌더: 03_renders_final\env_decal_lines_overview.png, env_decal_lines_closeup.png
- 참고: 2026-11-16 14:39경 Blender가 렌더 중 갑자기 종료됨(충돌 로그 없음). 같은 파일을 claude-hand 방식(--python으로 포트 9876 지정)으로 다시 열어 이어감. 이후 렌더는 CPU(setup_neutral device='CPU')로 바꿈 — 이 세션에서 Cycles GPU 장치가 NONE으로 잡혀 있었음.
- helpers에 추가: crack_map(무이음매 실금), unsharp, setup_neutral(중립 회색 배경 + VerifySun), frame_render/matcap_render, make_box_uv, make_pbr_material, export_asset(claude-hand 형식 FBX+manifest), verify_fbx(재가져오기 검사).

## B: 컨테이너 최종본 — 2026-11-16 완료
- .blend: Container\02_blender_work\container_final.blend (1차 정리본은 container_final_pass1_backup.blend로 복사해 둠). 새 오브젝트는 컬렉션 FINAL의 빈 객체 `container_final` 아래 `container_final_LOD0/1/2`. 생성 코드: 텍스트 블록 `build_container`(build_container(lod, name)), 공용 함수는 `helpers`(환경 파일과 같은 것 + 컨테이너 재질 생성기).
- VARCO 원본은 옆판이 물결치고 문·철물이 뭉개져 있고 1차본도 그 형상 그대로라, ISO 20ft 치수로 처음부터 새로 모델링함.
  - 외곽 6.058 x 2.438 x 2.591 m(재가져오기 6.059 — 모서리 주물 구멍 인셋으로 1 mm 튀어나옴), 원점 = 바닥 중앙, 길이 X, 앞 막힌 벽 -X, 문 +X.
  - 옆벽: 사다리꼴 골 20개, 피치 278 mm, 깊이 36 mm(바깥 평면 72 / 경사 69 / 안쪽 68 mm 비율). 앞벽: 세로 골 7개 같은 규격. 지붕: 가로 골 25개, 깊이 20 mm.
  - 모서리 주물 8개(178x162x118 mm, 바깥 3면에 구멍), 모서리 기둥(앞 150x150, 뒤 150x250), 하부 측면 레일 + 지게차 포켓 2개(중심 간격 2.05 m), 상부 측면 레일, 앞뒤 헤더·씰, 지붕 끝 레일, 바닥판.
  - 문: 2짝, 가로로 눌린 리브 4개, 문짝 테두리, 가운데 고무 개스킷, 잠금봉 4개(Ø27), 봉 가이드 16개, 캠 8개 + 캠 걸쇠 8개, 손잡이 4개(참조처럼 경첩 쪽을 향함) + 손잡이 고정쇠, 경첩 8개. 문은 프레임 안쪽으로 들어가 철물이 주물 면 밖으로 안 나옴.
  - LOD0 5550 / LOD1 2578(베벨 제거, 파이프 8각) / LOD2 928 tris(골을 삼각 단면으로 단순화, 문 철물은 잠금봉만, 6각). 이름이 _LOD0/1/2라 Unity가 LODGroup으로 묶을 수 있음.
- 재질(VARCO 컨테이너 텍스처 팔레트, 구운 조명의 주황 기운만 빼서 짙게): container_mat_wall(1024² = 가로 2 m 반복 x 세로 = 컨테이너 높이 전체, 위에서 흐르는 녹물·아래 녹·위 테두리 녹), container_mat_roof(녹 반점·얕은 찌그러짐), container_mat_frame(모서리 녹 많은 도장), container_mat_galv(잠금봉·철물), container_mat_rubber(개스킷). Built-in Standard 4맵, Container\05_final_export\container_mat_*_*.png, FBX에도 포함.
- 내보내기: Container\05_final_export\container_final_20261116_164923.fbx / .claudehand.json (roots: container_final). Unity에서 가져온 뒤 HoldContainerV2=false.
- 렌더(중립 회색 배경, CPU): Container\03_renders_final\container_before_after.png, container_matcap_lods.png(LOD 3종), container_closeup_doors.png, container_closeup_corner.png, container_beauty_doors.png, container_beauty_front.png
- 확인하며 고친 것: 문 철물이 외곽 밖으로 2.8 cm 나옴 → 문을 프레임 안으로, 캠 걸쇠가 헤더 앞면과 겹쳐 검게 보임 → 헤더를 뒤로, 지붕 끝 틈으로 내부가 보임 → 지붕 끝 레일 추가, 주물 구멍이 컵처럼 큼 → 작고 얕게, 색이 주황 → VARCO 적색 계열로 짙게, 매트캡 clay_studio의 푸른 림 → basic_grey로.
- 남은 것: Unity 쪽 가져오기 확인(unityMCP 연결 안 됨), 모서리 주물 구멍은 사각 인셋(실물은 타원), 문 안쪽·내부는 없음(닫힌 컨테이너 전용).

## .blend 구성
- .blend: Environment\02_blender_work\environment_final_v2.blend
  - 컬렉션 RAW: VARCO 원본 8종(raw_floor, raw_asphalt, raw_fence, raw_catwalk, raw_lamp, raw_truss, raw_wall_v2a, raw_wall_v2b)을 y=-10 줄에 x 2 m 간격으로 배치(스케일 1 = 약 1 m 크기).
  - 컬렉션 FINAL: env_floor, env_asphalt, env_fence, env_fence_post_end, env_catwalk, env_lamp, env_truss, env_wall, env_decal_line_yellow, env_decal_line_white (작업 위치에 흩어 놓았고, 내보낼 때만 원점으로 옮김).
  - 텍스트 블록 `helpers`: 이미지 입출력, 무이음매 합성, 재질 생성기, Builder(모델링), 검증 렌더, 내보내기. `exec(bpy.data.texts['helpers'].as_string())`.
  - 텍스트 블록 `build_env`: 펜스·캣워크·가로등·트러스·벽 생성 함수(build_fence / build_catwalk / build_lamp / build_truss / build_wall). helpers 다음에 exec 하면 다시 만들 수 있음.

## 원본 점검에서 확인한 사실 (다음 작업 판단용)
- fence / catwalk / lamp / truss 원본은 격자·난간·볼트가 녹아 뭉개지고 텍스처 아틀라스도 조각나 있어 투영 재베이크는 무의미. 참조 이미지(env_*_image.png) 형태로 깨끗한 지오메트리를 다시 만들고, VARCO 텍스처에서 뽑은 팔레트 + 절차적 재질을 베이크하는 방향으로 결정.
- 벽 v2a / v2b 원본 메시는 둘 다 평평한 패널이 아니라 약 1x1x0.7 m 상자 덩어리(구멍·찢김)라 형상은 못 씀. 참조 이미지 기준으로는 골이 더 규칙적인 **v2b**를 디자인 기준으로 선택 예정(4.0x3.0x0.25 m, 콘크리트 하단 + 골강판 + 상단 캡, 골 간격은 4 m에 정수 배).

## 남은 것
- A: 모두 완료. 남은 작은 것(선택): ① Unity에서 실제 가져오기·재질 연결 확인(unityMCP 연결 안 돼 못 함), ② 바닥 근접 잔금은 줄였지만 완전히 없애지는 못함, ③ 공용 재질 텍스처가 1 m 반복이라 아주 넓은 면에서 반복이 보일 수 있음(현재 자산 크기에선 안 보임), ④ 렌즈 Emission은 Unity에서 켜야 함.
- B: 완료(위 'B: 컨테이너 최종본' 참고). Unity 가져오기 확인만 남음.
- C: 완료(아래 'C: 인물 3명' 참고). 남은 것은 그 절의 '남은 것'.
- D: 완료(아래 'D: 애니메이션 9종' 참고).

## D: 애니메이션 9종 — 2026-11-16 완료
- 원본: Characters\01_varco_source에는 없고 Unity 프로젝트 `Assets\ShadowProtocol\Animations\Source\anim_*.fbx` 9종(읽기만 함). 같은 23뼈 VARCO 리그, 약 1 m 스케일, 전부 제자리(루트 이동 없음), 30 fps. characters_final.blend의 컬렉션 ANIM_SRC에 `SRC_<clip>`으로 가져옴.
- 클립 ↔ 인물(ShadowProtocolAnimBuilder.cs 기준): 플레이어(여성 요원) = Idle·Walk·Run·CrouchIdle·CrouchWalk·Throw / 경비(중무장 경비병·경비 반장 공통 GuardAnimator) = Idle·Walk·Run·LookAround·HitFall·Talk.
- 처리(helpers의 retarget_clip / write_action / export_anim, 설정표 CLIP_CFG):
  1. 리타깃: 뼈별 '기본 자세 대비 월드 회전 변화량'을 대상 리그 기본 자세에 적용(두 리그 모두 T-포즈), 골반 이동은 골반 높이 비로 스케일, Root는 고정.
  2. 구간·방향을 클립에 직접 굽기: Walk 31–65, Run 7–46, CrouchWalk 100–139(빌더 구간과 같음), 방향 보정 Run +83.3°, CrouchIdle +15.5°, LookAround +22°, HitFall +57.8°, Throw +23.6°, Walk +1.7°, CrouchWalk +0.5°, Talk −1.2° → 모두 정면(−Y) ±3°.
  3. 떨림: 시간축 가우시안(σ 0.7~1.5 프레임, 한 번에 끝나는 동작은 작게).
  4. 루프 이음매: 앞쪽 여유 프레임이 있으면 마지막 K프레임을 한 주기 앞 포즈로 블렌드, 없으면 꼬리를 머리에 교차 페이드 → 마지막 프레임 = 첫 프레임(이음매 0.04~0.09°).
  5. 바닥 뚫림·뜸: 한 발이 늘 땅에 있는 클립은 매 프레임 낮은 발을 바닥에 맞춤(웅크려 걷기는 리그 비율 차로 14 cm 떠 있던 것을 내림), 달리기·피격은 들어 올리기만. 피격-넘어짐은 누운 몸통·머리·손도 바닥 위로. 뚫림 최대 10.4 cm → 0~0.6 cm.
  6. 발 미끄러짐: 접지 구간 검출 후 2본 IK. 제자리 동작은 접지 중 발목을 한 점에 고정(원본 미끄러짐 1.1~4.5 cm → 0), 걷기·달리기·웅크려 걷기는 접지 중 등속 직선으로(원본 불규칙 8.8 cm → 직선).
  7. 던지기: 원본이 던지며 몸 전체가 86.9° 돌아 뒤돌아선 채 끝남 → 후반 45%에서 방향만 서서히 정면으로 되돌림(발은 IK 고정).
- 내보내기: Characters\05_final_export\anims\ `<인물>@<클립>.fbx` + `.claudehand.json` 18개(female_agent 6 / heavyguard_v2 6 / supervisor_v2 6). 아마추어만, 23뼈, 리프 본 없음, 애니메이션 1개, 스케일 1. manifest에 clip·loop·frames·fps·avatar 기록. 재가져오기 검증: 프레임 수·뼈 수 일치, 원 액션과 관절 위치 오차 0 mm.
- 확인 렌더: Characters\03_renders_final\anims\ `<인물>@<클립>.png` 18장(프레임 6장씩).
- 측정된 접지 속도(제자리 클립 → Unity 블렌드 트리 자연 속도 참고): 여성 Walk 0.89 / Run 3.80 m/s, 중무장 Walk 0.87 / Run 4.07, 반장 Walk 0.76 / Run 3.56. 웅크려 걷기 값(1.75)은 발을 낮게 끄는 동작이라 접지 판정이 넓어 신뢰 낮음.
- Unity 쪽 주의: 새 클립은 구간 자르기·방향 보정이 이미 들어 있으므로 ShadowProtocolAnimBuilder.cs의 ClipDef(first/last/rotOffset)를 (-1,-1,0)으로 바꿔야 이중 적용이 안 됨. 파일명도 `<인물>@<클립>`으로 바뀜.
- 남은 것: Unity Humanoid 리타깃 실제 확인(unityMCP 연결 안 됨), 팔이 몸통을 스치는 정도의 관통은 프레임 시트로만 확인(심한 관통은 없었음), 루트 모션은 원본에 없어 넣지 않음.

## D-2: Mixamo 크라우치 2종 교체 — 2026-11-17 (2차 조정 반영)
- 원본: ArtSource\Mixamo\mixamo_crouch_walk_forward.fbx(35프레임, 제자리), mixamo_crouching_idle.fbx(76프레임). characters_final.blend 컬렉션 MIXAMO의 `SRC_mx_walk` / `SRC_mx_idle`(뼈 이름의 `mixamorig:` 접두사 제거 + Root 추가로 23뼈 이름 맞춤). mixamo_crouched_walking.fbx는 지시에 없어 안 씀.
- 비틀림: Mixamo 기본 자세의 골반·어깨는 0°이고, 비틀림은 동작 데이터에 구워져 있었음(걷기 골반 −37.6°, 어깨 −53°, 발 −32/−55°, 발 진행 방향은 정면). 부위별로 반대로 돌려 제거(골반·다리 +37.6, 어깨·팔·머리 +48, 발 +45.5, 척추 단계적), 발은 원래 밟던 정면 경로에 IK로 다시 붙임. 대기는 −4.4/−5.7°.
- 1차(1.04 m/s, 보폭 0.88배)는 사용자 피드백 "너무 느리거나 딱딱하다"로 2차 조정. 게임 웅크려 걷기 속도 1.5 m/s는 유지.
- **2차 걷기(retarget_mixamo + MIXAMO_CFG2)**:
  - 박자: 원본 34프레임 주기를 25프레임으로 다시 샘플(0.833 s, **144걸음/분**). 보폭: 0.93배(다리 길이 한계 — 1.0배는 뒷발이 골반에서 0.854 m 이상 떨어져 IK가 3.6 cm 못 닿음). 한 주기 1.225 m, **한 걸음 0.61 m**. **자연 속도 1.47 m/s** → 게임 1.5 m/s에서 미끄러짐 약 2%.
  - 생동감: 골반 위아래 2.0 cm(다리가 지나칠 때 높고 양발 접지 때 낮음), 좌우 흔들림 3.0 cm(디딤발 쪽으로), 골반 ±5.5° 비틀림 + 어깨 반대 방향 ±7°, 팔은 다리와 반대로 크게 흔듦(이전 0.35 → 0.6), 상체 24° 앞으로 숙여 진행 방향으로 이끎, 발 구름(디딜 때 발끝 들림 −8° → 뗄 때 뒤꿈치 들림 +23°, 발가락 관절은 바닥에 평평).
  - 측정: 골반 높이 0.684~0.767(평균 0.733) m, 머리 꼭대기 1.168~1.215 m(정점에서 1.2 m를 1.5 cm 넘음 — 자연스러움 우선, 허용선 1.25 이내), 방향 골반 −1.0° / 어깨 1.4°, 발끝 벌어짐 +14/−13°, IK 오차 0 mm, 접지 중 발 미끄러짐 2.6 mm(뒤꿈치 들 때 발목이 발볼 쪽으로 옮겨가는 분량), 바닥 뚫림 0.21 cm, 루프 이음매 0.05°.
- 대기: 골반 0.718 m(걷기 평균 0.733과 1.5 cm 차 → 전환 시 튀어오름 없음), 머리 꼭대기 1.13 m, 방향 0°, 발 고정 0 mm, 이음매 0.05°.
- 내보내기: anims\female_agent@CrouchWalk.fbx(26프레임 = 25프레임 루프 + 끝 프레임) / female_agent@CrouchIdle.fbx(76) + .claudehand.json(source_clip, natural_speed_mps 1.47) 덮어씀. 처음 교체 전 VARCO 버전은 anims\_superseded\female_agent@Crouch*_varco.*. 재가져오기: 23뼈, 스케일 1.
- 확인 시트: 03_renders_final\anims\female_agent_crouch_mixamo_fix.png(위: 옆, 아래: 정면 / 대기 1프레임 → 걷기 6프레임, 회색 선 = 1.2 m).
- Unity: CrouchWalk 자연 속도를 1.47(또는 1.5)로 두면 재생 배속 약 1.0. 빌더의 CrouchWalk/CrouchIdle ClipDef는 (-1,-1,0).
- **3차 조정(2026-11-23, 게임 플레이 피드백 "팔을 앞으로 들고 있음, 보폭이 너무 큼, 덜 숙임") — 현재 내보낸 버전.** 게임 웅크려 걷기 속도는 1.25 m/s로 낮추기로 함. 설정 MIXAMO_CFG3(helpers), 측정은 pose_metrics.
  - 걷기: 주기 20프레임(0.667 s, **180걸음/분**), 보폭 0.62배 → **한 걸음 0.417 m**, **자연 속도 1.25 m/s**. 발을 중심선 쪽으로 0.6배 모음(발 간격 27 → 16.4 cm). 원본 골반 상하 움직임은 15%만 남기고 위아래 흔들림 1.0 cm로, 좌우 2.0 cm, 골반 비틀림 ±2.7° / 어깨 ±4°, 발 구름 −5° → +18°.
  - 의도한 자세 값(Unity 비교용, 주기 평균): 골반 높이 0.624 m(0.613~0.631) / 상체 숙임(골반→목 선, 수직 기준) 42°(39~46) / 머리 시선 −0.1°(수평, 앞을 봄) / 머리 꼭대기 1.17~1.20 m / 어깨(위팔과 몸통 선 사이) 왼 14.6° 오른 8.3° / 팔꿈치 굽힘 40° / 손은 골반보다 15 cm 앞, 높이 0.39~0.45 m(무릎 0.41 m 근처) / 팔 흔들림 이전의 절반(0.3).
  - 정리: IK 오차 0 mm, 접지 중 미끄러짐 1.8 mm, 바닥 뚫림 0.25 cm, 이음매 0.05°, 방향 골반 −0.6° / 어깨 −2.0°, 발끝 벌어짐 +11/−14°.
  - 대기: 골반 0.620 m(걷기와 0.4 cm 차), 상체 45°, 머리 시선 −0.4°, 머리 꼭대기 1.14 m, 팔은 걷기와 같은 자세(어깨 12~14°, 팔꿈치 40°, 손 골반 앞 14~15 cm), 발 간격 24 cm, 발 고정 0 mm. 원본 대기는 상체 56°·머리 −26°·팔꿈치 94°로 팔이 앞으로 나와 있어 걷기와 맞춤.
  - 내보내기: anims\female_agent@CrouchWalk.fbx(21프레임 = 20프레임 루프 + 끝) / @CrouchIdle.fbx(76) + json(natural_speed_mps 1.25, step_m, cadence_spm, intended_pose 값 기록) 덮어씀. 재가져오기 23뼈. 확인 시트 갱신(대기 1 → 걷기 6프레임, 회색 선 1.2 m).
  - Unity에서 골반이 4~8 cm 높고 상체가 꼿꼿해 보였던 건 Humanoid 리타깃(골반 높이 정규화, 척추 분배 차이)일 가능성이 큼 → 위 값과 비교해, 차이가 크면 클립 가져오기 설정의 Root Transform Position(Y) 기준·오프셋과 아바타 근육 한계(Spine/Chest Front-Back)를 먼저 확인할 것.
- **4차 조정(2026-11-23, Unity가 Generic으로 바뀌어 Blender 값이 ±0.2 cm/1°로 그대로 재현됨) — 현재 내보낸 버전.** 설정 MIXAMO_CFG4.
  - 오른발 미끄러짐(Unity 측정 0.41 m/s) 원인 두 가지를 고침: ① 접지 구간을 발마다 따로 직선 맞춤했고 오른발 접지가 루프 경계에서 두 조각으로 잘려 속도가 달랐음 → 루프를 넘는 구간을 하나로 잇고 두 발 공통 속도(1.201 m/s)로 맞춤. ② IK 다음의 루프 끝 블렌드가 다리까지 끌어당김 → 다리·골반은 블렌드에서 제외. 또 뒤꿈치가 들리는 후반 접지는 발목 대신 발볼을 직선에 고정(앞부분은 발목). 결과 접지 중 미끄러짐 왼발·오른발 모두 0.000 m/s(내보낸 FBX를 다시 가져와 측정해도 0).
  - 무릎 방향: 골반 비틀림을 되돌린 뒤 왼 무릎이 0.4 m 바깥, 오른 무릎이 안쪽으로 들어가 있었음 → IK 극 벡터를 정면에서 바깥 10°(대기 15°)로 고정. 이게 손–허벅지 겹침의 주원인이었음.
  - 손–허벅지 간격: 실제 메시 표면끼리 최소 거리로 검사(mesh_clearance, 모든 프레임). 몸통 좌우 비대칭으로 오른팔이 안쪽이라 팔 벌림을 좌우 따로(걷기 왼 66° / 오른 52°, 대기 64° / 56° — `down` 값, 작을수록 바깥). 결과 걷기 최소 2.2 cm, 대기 최소 4.6 cm(이전 대기 아래팔은 허벅지 축에서 6.5~6.9 cm = 허벅지 안).
  - 걷기: 주기 24프레임(0.8 s) = **150걸음/분**, **한 걸음 0.48 m**, **자연 속도 1.20 m/s**. 골반 0.599(0.587~0.609) m, 위아래 흔들림 1.2 cm, 좌우 2.0 cm, 골반 비틀림 ±2.7° / 어깨 반대 ±4°, 발 구름 −5° → +18°, 발 간격 16.7 cm.
  - 의도 자세(정의: 무릎 굽힘 = 허벅지와 정강이 사이 각, 0 = 쭉 폄 / 골반 굽힘 = 허벅지와 몸통 아래 방향 사이 각 / 상체 = 골반→목 선과 수직 사이 각):
    - 걷기: 상체 37.5°(33.8~41.4), 머리 시선 +0.9°(수평), 머리 꼭대기 1.17~1.19 m, 무릎 굽힘 평균 117°(78~141), 골반 굽힘 평균 105°(63~136), 어깨 왼 33.8° / 오른 32.2°, 팔꿈치 47.5° / 42.7°, 손 골반 앞 29 cm.
    - 대기: 골반 0.580 m, 상체 37.5°, 머리 +1.1°, 머리 꼭대기 1.13 m, 무릎 굽힘 124°(120~127), 골반 굽힘 88°, 어깨 27° / 40°, 팔꿈치 47° / 44°, 발 간격 24 cm.
  - 목표와 다른 점: 무릎 굽힘이 요청(대기 95~100°, 걷기 85~90°)보다 큼 — 이 캐릭터 다리(허벅지 0.425 + 정강이 0.429 m, 발목 높이 0.13 m)로 골반 0.58~0.60 m를 만들면 기하학적으로 무릎 굽힘이 약 115~125°가 됨. 요청 각도를 맞추려면 골반을 약 0.68~0.72 m로 올려야 함. 손–허벅지 2 cm를 지키느라 팔이 몸통에서 30~40° 벌어짐(앞에서 보면 손이 무릎 바깥).
  - 기타: IK 오차 0 mm, 바닥 뚫림 0.0 cm, 이음매 걷기 0.37° / 대기 0.05°, 방향 걷기 골반 −0.4° / 어깨 0.0°, 대기 0.0° / 1.1°.
  - 내보내기: anims\female_agent@CrouchWalk.fbx(25프레임 = 24 루프 + 끝) / @CrouchIdle.fbx(76) + json(natural_speed_mps 1.2, step_m 0.48, cadence_spm 150, stance_slide_mps, intended_pose와 정의) 덮어씀. 확인 시트 갱신.
- **5차 조정(2026-11-23, 팔만: "앞모습에서 위팔이 30~40° 벌어져 고릴라 같음") — 현재 내보낸 버전.** 설정 MIXAMO_CFG5. 발·박자·골반·상체·머리는 4차와 같음.
  - 팔을 몸통 기준으로 지정하는 방식 추가(arms mode='torso': 벌림 abd = 몸통 옆 방향 각, 앞으로 올림 flex = 몸통 아래 방향에서 앞쪽으로 잰 각, 팔꿈치는 앞으로 굽힘, hand_in = 아래팔을 안쪽으로). 측정 arm_metrics, 간격은 실제 메시 정점 간 최단 거리(팔: ForeArm+Hand, 다리: UpLeg+Leg, 모든 프레임, mesh_clearance_frames).
  - 조사 결과: 골반 0.60 m·상체 37°에서 앞쪽 디딤발 무릎이 어깨 바로 앞 아래, 위팔 길이(0.26 m) 안에 들어옴. 벌림 ≤15°이면서 앞으로 40~68°인 팔은 모두 아래팔·팔꿈치가 무릎 윗면에 0.1 cm로 닿고, 렌더로 보면 실제로 무릎 보호대 속으로 들어감. 안쪽으로 모으기(−24°까지), 발 들어 올림 높이 축소, 무릎 바깥 30°, 골반 0.72 m까지 올리기 모두 해결 안 됨. 2 cm를 만드는 방법은 ① 옆으로 30~40° 벌리기(4차) ② 앞으로 크게 내밀기(몸통 기준 약 95°)뿐.
  - 채택: 기본 앞으로 55°·벌림 6°·팔꿈치 35~40°·아래팔 안쪽 10°에서, 무릎이 올라오는 프레임에만 그쪽 팔을 더 앞으로(최대 +42°) 내미는 프레임별 보정을 자동 반복으로 찾음(fit_arms2). 좌우는 반 주기 어긋난 같은 패턴으로 맞춤. 흔들림 ±6°.
  - 걷기 측정: 벌림 5.8~6.9°, 앞으로 올림 왼 57~95°(평균 78) / 오른 58~97°(평균 76), 팔꿈치 35~43°, 손은 같은 쪽 무릎보다 앞 19~40 cm, 무릎보다 위 −6~+35 cm, 무릎보다 안쪽 1~22 cm, 손 간격 17.7 cm(무릎 간격 34.1 cm), 팔–다리 메시 최소 간격 왼 2.5 cm / 오른 7.6 cm. 발 미끄러짐 0/0 m/s, 바닥 뚫림 0.
  - 대기 측정: 벌림 6°, 앞으로 올림 52°, 팔꿈치 40°, 손은 무릎 앞 17~22 cm·위 11~20 cm·안쪽 5~12 cm, 손 간격 25.3 cm(무릎 42.5 cm), 최소 간격 왼 12.2 / 오른 4.5 cm.
  - 남은 절충: 앞모습은 팔이 몸통에 붙어 고릴라 느낌은 없어짐. 대신 옆모습에서 무릎이 올라오는 순간 손이 가슴 높이까지 앞으로 나감(3차에서 지적된 '팔을 앞으로 듦'과 비슷해 보일 수 있음). 더 자연스럽게 하려면 '아래팔이 허벅지 위에 살짝 얹히는 접촉'을 허용하는 것이 현실적인 대안(실제 사람의 깊은 웅크림 자세와 같음).
- **6차 조정(2026-11-23, 결정: "살짝 얹힘 허용, 파고듦 금지", 손은 무릎 높이 +15 cm 이하) — 현재 내보낸 버전.** 설정 MIXAMO_CFG6(몸 cfg + 팔 프레임별 값 → apply_arm_pf). 발·박자·골반·상체·머리는 4·5차와 같음.
  - 방법: ① 피부 변형을 직접 계산(SkinModel, Blender 결과와 0.0 mm 일치)해 프레임마다 팔·다리 메시를 빠르게 만듦. ② 다리 면 BVH의 가장 가까운 면 법선으로 부호 있는 거리(음수 = 파고듦, 4 cm 이내만) 측정. ③ 최종 몸 자세 위에서 팔만 후처리(apply_arm_pf)로 다시 얹음: 벌림·팔꿈치·아래팔은 팔마다 고정(왼 8°/50°/0°, 오른 8°/55°/0°), 앞으로 올림 각만 프레임마다 "파고들지 않는 가장 낮은 값"(min_flex_search)으로 → 허벅지가 올라오면 팔이 그 위에 얹혀 같이 올라감. ④ 내려갈 때 프레임당 4°, 올라갈 때 10° 이하로 제한해 급한 꺾임 방지, 다시 검사해 파고드는 프레임은 가장 가까운 안전 각도로 수정.
  - 각도 기준 주의: '앞으로 올림'을 몸통 기준(몸통 아래 방향에서 앞쪽)과 세계 기준(수직에서 앞쪽, 상체가 37° 숙여 있어 몸통 기준 − 약 37°) 둘 다 기록. 요청의 30~50°는 세계 기준으로 해석.
  - 걷기 측정: 벌림 8°/8°, 앞으로 올림 세계 기준 왼 1~50°(평균 29) / 오른 −3~28°(평균 9) — 몸통 기준 왼 35~86° / 오른 35~63°, 팔꿈치 50°/55°, 손은 같은 쪽 무릎보다 앞 12~37 cm(왼)·8~27 cm(오른), **앞쪽(높은) 무릎 대비 손 높이 최대 +14.3 cm**, 팔–다리 메시 간격 최소 왼 0.22 / 오른 0.31 cm, 근접(4 cm 이내)일 때 최대 2.4 / 3.9 cm, 얹힘(≤1 cm) 프레임 왼 14 / 오른 2, **파고듦 프레임 0**(Blender 실제 계산 메시로도 0). 앞으로 올림 변화 최대 프레임당 10°(왼팔이 무릎에 실려 올라갈 때).
  - 대기 측정: 벌림 8°/7°, 앞으로 올림 세계 기준 −2°/4°(몸통 36°/41°), 팔꿈치 46°/55°, 손은 무릎 앞 12~14 cm, 앞쪽 무릎 대비 최대 +14.3 cm, 오른 아래팔이 허벅지에 0.8~1.0 cm로 얹힘, 왼팔은 떨어져 늘어짐, 파고듦 0.
  - 남은 점: 왼 무릎이 앞에 있는 반 주기 동안 왼팔이 무릎 위에 실려 세계 기준 약 50°까지 앞으로 나감(손 높이는 무릎+14 cm 이내). 오른팔은 허벅지가 덜 올라와 대부분 늘어져 있어 좌우가 다소 비대칭(원본 동작의 다리 비대칭 때문).
- **7차 (2026-11-24, 사용자 녹화 "어쌔신 크리드 오리진" 웅크려 걷기를 참고해 측정값으로 다시 만듦) — 현재 내보낸 버전.** 게임 데이터는 추출하지 않았다. 녹화 영상에서 자세·박자만 재고, 같은 Mixamo 원본(SRC_mx_walk / SRC_mx_idle) 위에 그 수치로 다시 만들었다.
  - 참고 측정(옆모습 4.9~6.2초): 상체 70~75°(등이 거의 수평), 골반은 무릎 높이(키의 약 25%), 뒷무릎이 걸음마다 땅 가까이, 팔은 곧게 아래로 늘어져 손이 앞발 앞 땅 근처, 머리는 들어 앞을 봄, 반 주기 약 0.4 s(분당 약 150걸음). 뒤·비스듬한 모습에서는 팔이 허벅지 바깥으로 늘어지고 어깨가 약간 벌어짐.
  - 스크립트: `02_blender_work\d7_crouch\d7_try.py`(헬퍼 retarget_mixamo + 팔 프레임별 탐색 + 다듬은 뒤 겹침 재수정 + 머리 정면 보정), 설정 `final_CrouchWalk.json` / `final_CrouchIdle.json`, 팔 프레임별 값 `*.pf.json`. 실행: `blender -b characters_final.blend --python d7_try.py -- CrouchWalk final_CrouchWalk.json`.
  - 걷기 설정(6차 대비): hips_z 0.60 → 0.52, lean 2 → 52, neck_lean −22 → 10, 어깨 비틀림 보정 51.8 → 42.8, swing_h 0.35(발 들어 올림 35%), knee_out 10 → −6(무릎을 정면에서 약간 안쪽), narrow 0.6 → 0.85(발 간격 16.7 → 23.7 cm). 박자·보폭·속도는 6차와 같음(24프레임, 150걸음/분, 0.48 m, 1.20 m/s → PlayerController.crouchSpeed 1.20 그대로).
  - 팔: 몸통 기준 '앞으로 올림'을 상체 각도 + 3°(= 세계 기준 거의 수직으로 늘어뜨림)에서 시작해, 다리 메시와 0.2 cm 이상 떨어지고 손 메시가 바닥 위 4 cm 이상일 때까지 2°씩 앞으로, 벌림은 6~25° 중 가장 작은 값. 팔꿈치 30°, 아래팔 안쪽 8°. 인접 프레임과 부드럽게 맞춘 뒤 다시 검사해 겹치는 프레임만 앞으로 밀어 고침.
  - 머리: 상체를 크게 숙이자 머리가 옆(걷기 46°, 대기 2.5°)으로 돌아가 있어 매 프레임 정면으로 되돌림.
  - 시행착오: 골반 0.47 m에서는 앞으로 나온 무릎이 어깨보다 1~7 cm 높이 올라와 겨드랑이가 허벅지 속에 묻힘(어느 팔 방향으로도 해결 불가). 무릎을 25~35° 벌리면 팔이 무릎 안쪽으로 모이며 앞으로 뻗는 모양이 됨. 무릎 정면 + 팔 벌림 40° 안은 앞모습이 고릴라처럼 보여 버림.
  - 걷기 측정: 골반 0.507~0.529 m, 상체 62.9~70.3°(평균 66.5), 머리 시선 +4.7°, 머리 꼭대기 0.89~0.92 m(6차 1.17~1.19), 팔 벌림 6~22°, 팔꿈치 36/34°, 손 메시 최저 0.1 / 3.9 cm(왼손은 땅에 닿을 듯 스침), 팔–다리 겹침 프레임 0(최소 간격 0.12 / 0.71 cm), IK 오차 0, 이음매 0.34°.
  - 대기 설정: hips_z 0.52, lean 19, neck_lean 10, head_lean −28, 어깨 비틀림 3.8. 측정: 골반 0.52 m, 상체 66.3°, 머리 +1.7°, 머리 꼭대기 0.87 m, 팔꿈치 33°, 손 메시 최저 7.2 / 4.4 cm, 겹침 0(3프레임 재수정), 발 간격 24 cm. 왼 무릎이 0.23 m로 낮음(원본 대기의 한쪽 무릎 내림).
  - 내보내기: anims\female_agent@CrouchWalk.fbx(25) / @CrouchIdle.fbx(76) + json(revision 7차, natural_speed_mps 1.2, intended_pose) 덮어씀. 다시 불러오기: 23뼈, 스케일 1, 골반 0.526 / 0.521 m. 덮어쓰기 전 blend 백업: `characters_final.blend.pre_d7.bak`.
  - 확인 그림: 03_renders_final\anims\female_agent_crouch_d7_walk.jpg(앞·비스듬히·옆 × 6프레임), female_agent_crouch_d7_idle.jpg. 오리진 화면과 나란히 놓은 비교 그림은 게임 화면이 들어가 프로젝트에 넣지 않음.
  - Unity 주의: 머리 꼭대기가 약 0.9 m로 낮아짐(웅크림 캡슐·카메라 높이와 비교 필요). `CharacterProceduralPose`의 stealth 덧입힘이 이 자세 위에 더해지면 팔·상체가 다시 바뀌므로 끌지 줄일지 결정 필요.
  - 2026-11-24 Unity 확인: 클립 리타깃은 Blender와 같음(골반 0.518, 상체 66.3°). stealth 덧입힘(22/0.10/14/22/14)이 겹치면 골반 0.62·상체 83° → 사용자 결정으로 스크립트 기본값과 씬 7곳 모두 0으로 끔.
- **8차 (2026-11-24, 사용자 "아직 어색함" → 원인 4가지를 재서 고침) — 2026-11-30 9차로 교체됨.** 스크립트 `d7_crouch\d8_try.py`(헬퍼를 실행 전에 고쳐 `feet_back`·`spine_roll` 설정 추가), 설정 `final8_*.json`, 팔 값 `final8_*.json.pf.json`.
  - 찾은 원인(7차 측정): ① 앞무릎이 어깨보다 5~12 cm 앞, 목–무릎 13 cm까지 붙어 무릎이 가슴에 박힘 ② 손 앞뒤 움직임 11~14 cm뿐(발은 48 cm), 오른손은 무릎에 실려 다님 ③ 무릎 −6° 안쪽이라 무릎 간격 8 cm까지 모여 안짱다리 ④ 골반 흔들림 1.2 cm·어깨 비틀림 ±4°, 머리는 완전 고정. 추가로 ⑤ 상체가 몸 왼쪽으로 4~8 cm 치우침(왼 어깨가 왼 무릎 바로 위 → 왼팔이 늘 허벅지에 닿던 원인, 앞모습이 비뚤어 보임).
  - 걷기 설정(7차 대비): hips_z 0.52 → 0.54, knee_out −6 → 20, 어깨 방향 보정 42.8 → 31(어깨 중심 치우침 4.2 → 1.1 cm, 어깨 방향 −3°), feet_back 0.14 m(발 디딤을 골반 뒤로), life bob 0.016→0.025·sway 0.01→0.015·twist 3→6·twist_sh 4→8. 팔: 반대쪽 발이 앞으로 나올 때 앞으로(±14°, 팔꿈치 28±8°), 벌림 후보에 안쪽(−25~0°)을 넣어 넓어진 무릎 안쪽으로 늘어지게, 부드럽게는 평균 필터. 머리는 방향 치우침만 없애고 자연 흔들림의 40%는 남김. 참고: 척추 옆기울임(spine_roll)은 상체가 거의 수평이라 효과 없음(쓰지 않음). 발 들어 올림(swing_h)도 효과 없음.
  - 걷기 측정: 골반 0.523~0.551 m, 상체 66.9°(63~71), 머리 +9°, 머리 꼭대기 0.91~0.94 m, 손 앞뒤 20.5 / 18.2 cm, 손이 무릎보다 앞 평균 18 / 24 cm, 무릎 앞 최대 10 cm(평균 −3 / −7 cm = 어깨 뒤), 목–무릎 최소 27.5 cm, 무릎 간격 46~63 cm, 팔–다리 겹침 0(최소 0.03 / 0.39 cm), 손 메시 최저 1.9 / 10.8 cm, IK 0, 이음매 0.53°. 박자·보폭·속도 그대로(1.20 m/s).
  - 대기: hips_z 0.54, lean 19, 어깨 보정 −2(어깨 방향 −0.5°, 중심 치우침 1.1 cm). 골반 0.54 m(걷기와 같아 전환 시 튐 없음), 상체 66.5°, 머리 +1.7°, 겹침 0.
  - 내보내기: anims\female_agent@CrouchWalk.fbx / @CrouchIdle.fbx + json(revision 8차, intended_pose) 덮어씀, Unity Animations\Final에 복사. 백업 `characters_final.blend.pre_d8.bak`. 확인 그림 03_renders_final\anims\female_agent_crouch_d8_walk.jpg / _d8_idle.jpg.
  - **8차 보강(같은 날, Unity 측정에서 발 튐 발견):** 발이 떨어질 때 한 프레임에 뒤로 약 14 cm(−3.7~−4.4 m/s), 닿을 때 앞으로 25~38 cm(+7.6~+11.5 m/s) 튐. 원인은 디딘 구간을 직선에 고정하면서 공중 구간은 원본 궤적을 그대로 써서 두 구간 이음매가 끊긴 것(6·7차에도 있었음). → `fix_swing`: 접지 프레임을 발목·발볼 속도로 찾고, 공중 구간 앞뒤·좌우는 직전 디딤점→다음 디딤점을 양 끝 속도가 디딤 속도와 같은 3차 곡선(Hermite)으로, 높이는 원본 모양에 양 끝 차이를 섞어 맞춘 뒤 다리 IK 다시 풀기. 결과 세계 기준 뒤로 미끄러짐 0, 프레임 사이 속도 변화 최대 7.6~12 → 1.1~1.5 m/s.
  - 공중 발이 일찍 앞으로 나와 무릎이 앞에 머무는 시간이 늘어 왼팔이 다시 닿음 → feet_back 0.14 → 0.25, knee_out 20 → 27, 팔 벌림 후보 −35~15°. 최종(`final9_CrouchWalk.json`) 측정: 골반 0.538 m, 상체 66.9°, 머리 +9°, 손 앞뒤 18.2 / 20.7 cm, 무릎 간격 52~61 cm, 무릎이 어깨보다 평균 4~6 cm 뒤(최대 7~8 cm 앞), 목–무릎 최소 29 cm, 팔–다리 겹침 0(최소 1.6 / 0.27 cm), 손 메시 최저 2.3 / 8 cm, IK 0. 대기는 변경 없음.
- **9차 (2026-11-30, 사용자 결정 2026-11-25 "목표대로 다시 만들기", 속도 1.20 유지) — 현재 내보낸 버전.** 8차는 무게중심이 대기에서 발끝보다 16~22 cm 앞, 걷기 한 발 지지 때 35~45 cm 앞(서 있을 수 없는 자세), 몸통–넓적다리 최대 153°. 검토 목표(상체 35~45°, 골반 0.58~0.62 m, 팔꿈치 60~90°·손 무릎 높이, 무릎 간격 30~38 cm, 발 간격 10~14 cm, 디딤 비율 약 0.65)로 다시 만듦.
  - 스크립트 `d7_crouch\d9b_try.py`(d9_try.py에 아래 추가), 설정 `final10_CrouchWalk.json` / `final10_CrouchIdle.json`(+ `.pf.json` 팔 값), 근접 확인 렌더 `d9b_render_close.py`. 백업 `characters_final.blend.pre_d9.bak`. 실행·옵션은 d8과 같고(`blender -b characters_final.blend --python d7_crouch\d9b_try.py -- CrouchWalk d7_crouchinal10_CrouchWalk.json`), json에 `"render": {"out": 폴더, "frames": [..]}`를 넣으면 .blend를 저장하지 않고 임시 동작으로 렌더만 한다.
  - 균형 판정을 **ZMP(압력중심)**로: 걷기는 무게중심이 발 위에 있어야 하는 게 아니라, 무게중심 가속도까지 넣은 압력중심이 디딘 발 안에 있어야 물리적으로 가능하다(p = c − c_z·a/(g+a_z)). 가속도는 무게중심을 6 Hz 저역 통과해 구함(30 fps 2차 차분은 1 mm 떨림을 수십 cm로 키움). 지지면은 "발목/발볼이 바닥 1.5/0.8 cm 안 **그리고** 땅에 대해 0.3 m/s 미만으로 멈춘" 발만(높이만 보면 바닥 위를 미끄러져 나가는 흔듦발까지 지지면으로 잡힘). 무게중심 = 여성 분절 질량(de Leva 1996).
  - 새 처리(순서): ① `symmetrize` 0.5 — 원본 Mixamo 걸음의 좌우 비대칭(어깨 평균 18.8° 비틀림, 오른발만 12° 안쪽, 좌우 디딤 위치 4~8 cm 차)을 없애려고 모든 뼈를 반대쪽 뼈의 반 주기 뒤 거울 자세와 평균(세계 기준 회전 차, X 거울), 발은 평균 궤적에 다시 IK. ② `stance_ext` 2 — 뒷발을 2프레임 더 디딘 채 두어 앞발에 체중을 옮긴 뒤 떼게(디딤 비율 0.54 → 0.62). ③ `swing_z` 0.6 — 흔듦발 높이 60%(발끝 최고 2.4 cm, 발목 4.8 cm). ④ `foot_flat` — 뒤꿈치만 닿고 발끝이 8 cm 들린 착지(이 때문에 발목 굽힘 57~61°였음)를 없애고 마지막 3프레임에 발을 수평으로 내려 발 전체로 조용히 딛게. ⑤ `zmp_fix` — 골반(상체 전체)을 6 Hz 이하의 작은 주기 이동으로 옮겨 ZMP를 발 안 1.5 cm 여유로(푸리에 성분별로 d − c_z/g·d'' 풀이, 팔 맞추기 전 1회 + 팔 맞춘 뒤 마무리). 결과 이동 좌우 ±1.1 cm·앞뒤 2.4~5.5 cm(걸음마다 ±1.5 cm 출렁 = 역진자 속도 변화). `dorsi_cap`(뒤꿈치 강제 들기)은 지지면이 갑자기 줄어 ZMP를 흔들어 쓰지 않음.
  - 걷기 측정(`final10_walk`): 골반 0.593~0.621 m, 상체 38~43°(평균 41), 머리 꼭대기 1.13~1.15 m, **ZMP 24프레임 모두 발 안(최소 여유 1.4 cm, 중앙 2.6)**, 무게중심 정적 기준으로는 18/24 밖(걷기에서는 정상 — 위 설명), 몸통–넓적다리 84~135°(골반 앞기울임·허리 굽힘 포함 값), 무릎 굽힘 83~126°, 디딤 중 발목 굽힘 최대 37°(체중 실은 사람 한계 약 40~45°), 팔꿈치 62~76°, 손 높이 0.54~0.65 m·무릎보다 5~18 cm 앞, 무릎 간격 31 cm, 발 간격 14 cm, 디딤 비율 0.62(좌우 같음), 디딤 중 뒤로 미끄러짐 0, 바닥 뚫림 0, 이음매 0.48°. 박자·보폭·속도 그대로(24프레임, 150걸음/분, 0.48 m, 1.20 m/s).
  - 팔–다리: 팔 맞춘 직후 최소 틈 0.37/0.46 cm(파고듦 0). 마지막 0.4 cm 골반 이동 뒤 검사기가 오른손 4프레임·왼손 1프레임에 −1.8~−3.7 cm를 내지만, 모든 뼈 이동이 0.43 cm·0.7° 이하이고 근접 렌더(오른 무릎 옆·앞·위, 14·17·20·21·24프레임)에서 손은 무릎 보호대 앞·안쪽에 떠 있어 **검사기 오판정**으로 판단(다리 메시가 사타구니 쪽이 뚫린 열린 메시라 가까운 면 법선 부호가 뒤집힘). 다음에 고칠 점: 부호 판정을 광선 홀짝 검사로.
  - 대기(`final10_idle`): 골반 0.62 m, 상체 40°, 머리 꼭대기 1.115 m, 정적 균형 여유 +5.5 cm(ZMP 같음), 몸통–넓적다리 112/120°, 무릎 115/116°, 발목 굽힘 12/1°, 뒤꿈치 3.1/3.7 cm 들고 앞꿈치로 버팀, 팔꿈치 70°, 손 0.54~0.58 m, 무릎 간격 32 cm, 발 24 cm 벌리고 발끝 바깥 35°(원본 대기 그대로). 걷기와 골반 1.2 cm·머리 2 cm 차(전환 때 튐 작음).
  - 내보내기: animsemale_agent@CrouchWalk.fbx(25) / @CrouchIdle.fbx(76) + json(revision 9차, intended_pose에 위 값) 덮어씀, Unity Animations\Final에 복사. 확인 그림 03_renders_finalnimsemale_agent_crouch_d9_walk.jpg / _d9_idle.jpg(옆·앞·비스듬히).
  - 8차와 달라진 모습: 등이 거의 수평(67°)이고 팔을 땅 가까이 늘어뜨린 오리진식 자세 → 상체 약 41°로 세우고 팔꿈치를 굽혀 손을 무릎 높이 앞에 둔 자세(검토 목표). 머리 꼭대기 0.9 → 1.13 m라 웅크림 카메라 피벗을 다시 맞춰야 함(HANDOFF 6.7).

## C: 인물 3명 — 2026-11-16 완료
- .blend: Characters\02_blender_work\characters_final.blend. 컬렉션 RAW = VARCO 원본 3종(Armature/.001/.002 + texture_mapping/.001/.002, 약 1 m), FINAL = `<name>_final`(아마추어) + `<name>_body`(메시). 중무장 경비병 리그 수리 전 백업: RAW의 heavyguard_v2_arm_preRigFix / heavyguard_v2_body_preRigFix.
- 처리(세 인물 공통, 함수는 helpers):
  1. 키 맞춤(스케일 적용, 오브젝트 스케일 1): 여성 요원 1.705 / 중무장 경비병 1.903 / 경비 반장 1.804 m.
  2. 정점 용접(remove_doubles 0.02 mm, 22k → 15k): VARCO FBX가 UV 조각마다 정점을 분리해 스무스 셰이딩이 조각 경계에서 끊김 → 각진 얼굴·옷 셰이딩의 주원인. UV는 루프 데이터라 그대로.
  3. 형상: 사용자 노멀 제거 + Taubin 스무딩 55회(머리·손 제외) → 울퉁불퉁한 옷 표면 정리. 머리카락·헬멧·모자는 어두운 색 마스크로 따로 40회. 좌우 대칭: 거울 짝이 12 mm 안에 있는 정점(약 90%)을 짝과 평균(한쪽에만 있는 장비 형상은 유지).
  4. 텍스처: (a) 이음매 평준화 — UV 조각 경계 양쪽 색이 맞도록 조각별 매끄러운 보정장을 로그 공간 최소제곱으로 풀어 굽기(이음매 색차 0.05~0.07 → 0.003~0.005). (b) 색 영역 8개별 저주파 밝기를 메시 위에서 구해 구운 조명 40% 평탄화. (c) 약한 언샤프. (d) 여성 요원·중무장 경비병은 몸통 아래의 어둡고 따뜻한 색조(피부색이 장비에 번진 투영 오류, 예: 왼쪽 무릎 보호대 갈색)를 중성/남색으로 정리.
  5. 맵: Normal = 피부 제외 미세 디테일만(약하게, OpenGL +Y). MetallicSmoothness = 진짜 금속(VARCO orm B>0.55)만 금속, 천·피부 0, 거칠기는 orm G. Occlusion = 다듬은 메시에서 Cycles AO 굽기(0.35~1로 부드럽게).
  6. 피부 테스트: 팔 70° 내림 + 팔꿈치 25° + 허벅지 30° + 무릎 60°에서 모서리 늘어남 측정 → 어깨 보호대·조끼 경계만 가중치 라플라시안 완화(최대 4영향, 정규화). 99.9% 늘어남 1.69(여성) / 1.90(중무장) / 1.79(반장), 찢김 없음(렌더 확인).
- **중무장 경비병 리그 수리(중요)**: VARCO 원본 상체 라벨이 뒤섞여 있었음 — 실제 오른팔이 'Left*' 이름, 실제 왼팔 전체가 'Head' 뼈 하나(팔꿈치 없음), 실제 머리 = 'RightHand', 목 = 'RightShoulder', RightArm/ForeArm/Hand 뼈는 목 위 한 점으로 뭉개짐. Unity Humanoid에서 팔이 바뀌거나 실패할 상태. → 정상 오른팔 체인을 Right*로, 머리·목 그룹 이름 수정, 왼쪽(+X) 가중치를 대칭 짝에서 좌우 이름 바꿔 미러링, 왼팔 뼈는 오른팔 미러로 재배치(옛 Neck/Head 뼈 위치와 정확히 일치해 해석 확인), Neck/Head 중심선 재배치, 머리·몸통의 팔·다리 가중치 제거. 뼈 이름 23개·계층은 다른 두 인물과 같음.
- 내보내기(Characters\05_final_export): female_agent_final.fbx / heavyguard_v2_final.fbx / supervisor_v2_final.fbx + 같은 이름 .claudehand.json(transfer_id = `<name>_final`, rig: humanoid, 뼈 목록 포함). 리프 본 없음, 애니메이션 없음, 텍스처 포함, FBX_SCALE_ALL, -Z/Y. 텍스처 `<name>_BaseColor/Normal/MetallicSmoothness/Occlusion.png`(2048). 재가져오기: 키 1.705/1.903/1.804, 스케일 1, 23뼈, 30000 tris, 정점 그룹 22(작업용 그룹 제거).
- 렌더(Characters\03_renders_final, 중립 회색): `<name>_before_after.png` x3, `<name>_closeup.png` x3(얼굴 + 벨트·장비), characters_tpose_front.png, characters_tpose_side.png, characters_skin_test_front.png, characters_skin_test_side.png.
- **2026-11-16 수정(코디네이터 지적: 여성 요원 AFTER가 BEFORE보다 탁함)** — 위 3·4번 일부를 바꿈:
  - 진짜 원인: Taubin 스무딩이 정점을 표면 따라(접선 방향) 평균 4~5 mm 밀어, 작은 삼각형 위 텍스처가 어긋남 → 청록 줄무늬가 조각나고 무늬가 번짐(원본 텍스처를 그대로 입혀도 재현됨으로 확인). → 세 인물 모두 원본 위치 대비 변위의 **노멀 방향 성분만 남김**(remove_tangential_drift). 울퉁불퉁함 제거는 유지, 텍스처 정렬은 원본과 같음. 용접·가중치·리그 수리는 그대로.
  - 이음매 평준화·영역별 조명 평탄화(4a·4b)는 버림(탁함과 눈 밑 청록 얼룩의 원인이었음 — 원본+고친 메시엔 얼룩이 없음을 디버그 렌더로 확인. 그래서 손칠 불필요).
  - 여성 요원 BaseColor = 원본에서 색 분리 재도색(repaint_female): 머리(Head 뼈 위)는 원본 그대로 / 청록 줄 = 색 마스크를 닫힘 연산으로 정리해 깨끗한 단색 (0.06,0.77,0.83) + 0.6 px 안티에일리어싱 / 남색 바탕 = 두 톤(바탕 0.149,0.204,0.318 · 어두운 패널 0.098,0.130,0.205) + AO 기반 약한 음영(±10%) / 검은 장비·부츠(z<0.30) = 중성 무채색 + AO. 무릎 보호대 갈색 번짐도 이걸로 해결.
  - 경비병 둘 BaseColor = 원본 + (중무장만) 장비의 난색 번짐 정리. 세 인물 AO 재굽기, Normal 재생성(피부 제외, 0.4), 가중치 완화 1회 더, 재내보내기(같은 파일명). 렌더 10장 모두 다시 찍음. 재가져오기 1.705/1.903/1.804 m, 23뼈, 30000 tris. 테스트 포즈 99.9% 늘어남 1.70/2.03/1.76.
- 남은 것: ① Unity Humanoid 아바타·리타깃 확인(unityMCP 연결 안 됨) — 특히 리그를 고친 중무장 경비병. ② (해결됨) 눈 밑 얼룩. ③ 얼굴 텍스처 해상도는 VARCO 한계(2048 아틀라스 중 얼굴 비중 작음) — 근접 컷신용이면 얼굴 재투영·재도색 필요. ④ 조끼 반사띠·장비 가장자리에 원본 투영 잡티 약간. ⑤ 뼈 방향(tail)은 VARCO 원본 그대로(Humanoid는 위치·계층 기준이라 문제없음).

## 참고
- Cycles 장치 설정을 장치 조회 중 건드려 OPTIX(RTX 3060 Ti)로 맞춰 둠. 원래 값은 확인하지 못함.
- MCP for Blender 애드온이 프로토콜 15(서버 기대 16)로 한 단계 낮음. 동작에는 문제 없었음. 갱신: `uvx mcp-for-blender install-addon`.
- unityMCP 서버는 이 세션에서 연결 실패(ECONNREFUSED) — Unity 쪽 가져오기 검증은 못 함. Blender 재가져오기로만 검증(4.0x4.0x0.2, 스케일 1, 12 tris).

## GHOST-7 (플레이어 로봇) — 2026-12-03
- 작업자: 다듬기 하위 작업자(Fable 크레딧 부족으로 사용자 승인 하에 Opus). 원본 `Characters\ghost7\01_varco_source`(손대지 않음) → .blend `Characters\ghost7\02_blender_work\ghost7_work.blend`, 스크립트 `02_blender_work\scripts\`(build.py → export.py → verify.py → make_manifest.py, 렌더 render_before/after.py, contact.py). 실행 기록 `build_log.json`, `verify_log.json`.
- 리그: 23뼈 이름·계층·휴식 자세 방향 그대로. 배율 ×1.8030(0.998 → 1.80 m)을 메시와 뼈 head/tail에 직접 적용(roll 유지, 회전 차 최대 1.8e-5), 오브젝트 스케일 1. 골반 높이(휴식) 1.107 m, 발 최저 −0.8 mm(스무딩 영향).
- 메시: 사용자 노멀 제거, UV 조각마다 갈라진 정점 4,935개 용접(21,869 → 16,934 정점, 열린 경계 9,300 → 35), 뒤집힌 면 48개 정리. 물결 제거 = Taubin 25회, 노멀 방향 성분만(최대 6 mm, 평균 0.66 mm), 50° 넘는 모서리·손·바이저(머리의 청록 텍셀 정점+2고리) 고정. 스무스 셰이딩 + 40° 날카로운 모서리.
- LOD(삼각형): 원본 33,891 → LOD0 19,273 / LOD1 9,545 / LOD2 3,823(정점 9,649 / 4,784 / 1,923). 데시메이트 정점 그룹은 "가중치 1 = 많이 줄임, 0 = 보호"(invert 끔)임을 실험으로 확인. **주의: 처음엔 장갑판에 금 간 검은 선이 새로 생김 → 원인은 붕괴 데시메이트가 잘게 쪼개진 UV 조각 경계(정점의 25.6%)를 가로질러 합친 것(데시메이트 끔/날카로운 모서리 끔/원본 텍스처 변형으로 분리 확인). UV 이음매 정점을 보호 가중치에 넣어 해결.** LOD2는 이음매를 일부 줄일 수밖에 없어 텍스처 번짐이 남음(먼 거리용). 가중치 ≤4 영향, 정규화, 무가중 0.
- 텍스처(2048): base color = 4K에서 3×3 중간값 잡티 제거 → 선형 공간 2×2 면적 축소 → 언샤프. 금속(B) = 원본이 모든 곳 평균 0.38의 뭉개진 값(고무 0.28 / 장갑 0.57) → base color 밝기(장갑판 경계)와 원본 B를 함께 써서 장갑 0.69 / 고무 0.00, 바이저·발광 줄 비금속. 거칠기 G는 원본 + 고무 +0.10 / 장갑 +0.06(크롬처럼 보이며 표면 물결이 강조되던 것 완화). AO(R)는 원본이 거의 전부 1.0 → 다듬은 LOD0에서 Cycles로 다시 구움(0.35~1). 노멀은 원본 2K 재정규화, 후드·얼굴 가리개 UV 영역(7.4%)만 평면 쪽 70%(바이저 제외). 바이저 청록은 base color에 뚜렷(발광 맵 없음 → Unity에서 발광 추가).
- 애니메이션 4종: 같은 동작·프레임 범위(3–50 / 3–191 / 3–63 / 3–153, 30 fps), 루트 모션 유지(Root 뼈). 모든 위치 곡선 ×1.8030, 각 원본 FBX의 휴식 자세가 리깅 FBX보다 XY로 수 cm 밀려 있어 Root 위치 곡선에 보정. 원본×배율 대비 뼈 위치 오차 ≤8 µm. **Blender FBX 임포터가 1프레임을 더하므로(anim_offset 1) 내보낼 때 1프레임 당겨 FBX 시간이 원본과 같게 함** — 재가져오기 프레임 범위 원본과 일치, 오차 ≤14 µm. 테이크 이름 `Armature|Run` 등.
- 원본 동작 자체의 문제(배율과 무관, 고치지 않음): Run/Roll/JumpStab는 몸과 이동이 −X(휴식 정면 −Y에서 약 +90°), CrouchWalk만 −Y. Roll 중간에 몸이 바닥 아래로(골반 −1.05 m, 메시 −1.27 m), JumpStab 메시 −0.175 m, Run 발 −0.057 m.
- 내보내기 `Characters\ghost7\05_final_export\`: ghost7_final.fbx(아마추어 + LOD0~2, 애니메이션 없음), ghost7@Run/CrouchWalk/Roll/JumpStab.fbx(아마추어 + LOD0 + 동작 1개), textures\ghost7_base_color/normal/orm.png, ghost7.manifest.json. -Z/Y, FBX_SCALE_ALL, 리프 본 없음, 텍스처는 상대 경로(내장 안 함). FBX 재질에는 base color·normal만 연결됨(ORM은 Unity에서 설정).
- 렌더 `Characters\ghost7\03_renders_final\`: ghost7_before.png / ghost7_after.png(같은 카메라 정면 3/4), ghost7_head_before/after.png, ghost7_after_LOD1/LOD2.png, ghost7_anims_after.png(4클립 × 5프레임).
- 남은 AI 흔적: 가슴·팔 장갑판에 그려진 들쭉날쭉한 검은 선(텍스처), 목 둘레 칼라와 등 장비의 뭉개짐, 후드 미세 굴곡 일부. 아틀라스가 아주 잘게 쪼개져 있어 UV 공간에서 영역별 재도색은 하지 않음.
