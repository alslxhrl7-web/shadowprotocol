using System.Collections.Generic;
using System.Linq;
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 플레이 시험 묶음(2026-12-08): 봇 3경로 · 사람처럼 조작 · 뛰어넘기 · 경사로 · 전투 3종 · 지상/공중 암살을
    /// 시험마다 플레이 모드를 새로 열어 차례로 돌리고, 결과와 콘솔 오류·경고를 Captures/playtest_report.txt에 모은다.
    /// 메뉴 ShadowProtocol/Test/Run Playtest Suite, 또는 명령줄
    /// Unity.exe -projectPath . -executeMethod ShadowProtocol.EditorTools.ShadowProtocolPlaytest.RunAll -playtest-exit
    /// (-playtest-exit면 끝나고 에디터를 닫는다. -playtest-only <글자,글자>면 이름에 그 글자가 든 시험만, -playtest-audit면 MotionAuditRecorder로 관절·튐·사진을 Captures/motion_audit에 남긴다. 플레이 모드 진입 때 도메인이 다시 올라오므로 진행 상태는 SessionState에 둔다)
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolPlaytest
    {
        /// <summary>
        /// 플레이를 「포커스 없이(Play Unfocused)」 시작한다: 게임 화면에 포커스를 주며 편집기 창이 화면 앞으로 올라오지 않게
        /// (사용자 지시 2026-12-18 "유니티 창 홀드 안하고 플레이 돌려", "아예 창을 돌리지 말고 작업해"). 내부 속성이라 리플렉션, 못 찾으면 그냥 진행.
        /// </summary>
        static bool unfocusedLogged;
        const string KOrigPlay = "sp.playtest.origPlayBehavior";
        /// <summary>시험이 끝나면 게임 화면 플레이 방식을 원래대로</summary>
        static void RestorePlayBehavior()
        {
            int orig = SessionState.GetInt(KOrigPlay, -1); if (orig < 0) return;
            try
            {
                var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
                var prop = t?.GetProperty("enterPlayModeBehavior", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (prop != null) foreach (var v in Resources.FindObjectsOfTypeAll(t)) prop.SetValue(v, Enum.ToObject(prop.PropertyType, orig));
            }
            catch (Exception e) { Debug.Log("[시험] 플레이 방식 되돌리기 실패: " + e.Message); }
            SessionState.EraseInt(KOrigPlay);
        }
        static void PlayUnfocused()
        {
            try
            {
                var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView");
                var prop = t?.GetProperty("enterPlayModeBehavior", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (prop == null) { if (!unfocusedLogged) { unfocusedLogged = true; Debug.Log("[시험] 포커스 없이 플레이: 속성을 못 찾음"); } return; }
                object val = Enum.Parse(prop.PropertyType, "PlayUnfocused");
                int n = 0;
                foreach (var v in Resources.FindObjectsOfTypeAll(t))
                {
                    // 원래 값은 세션 상태에 저장(플레이 진입 때 도메인이 다시 불려 정적 변수는 지워진다) → Finish에서 되돌린다(검토 7차)
                    if (SessionState.GetInt(KOrigPlay, -1) < 0) SessionState.SetInt(KOrigPlay, Convert.ToInt32(prop.GetValue(v)));
                    prop.SetValue(v, val); n++;
                }
                if (!unfocusedLogged) { unfocusedLogged = true; Debug.Log($"[시험] 포커스 없이 플레이: 게임 화면 {n}개"); }
            }
            catch (Exception e) { if (!unfocusedLogged) { unfocusedLogged = true; Debug.Log("[시험] 포커스 없이 플레이 실패: " + e.Message); } }
        }

        static float poolUntil = -1f; static double poolRealCap = -1;
        const string KIdx = "SP_PT_Idx", KPhase = "SP_PT_Phase", KOut = "SP_PT_Out", KErr = "SP_PT_Err", KExit = "SP_PT_Exit", KOnly = "SP_PT_Only", KAudit = "SP_PT_Audit", KReady = "SP_PT_Ready";
        /// <summary>처음 플레이 모드에 들어가기 전 기다리는 시간(초) — 아래 RunAll 주석</summary>
        const float StartQuiet = 15f;
        const string ReportPath = "Captures/playtest_report.txt";
        const double CaseTimeout = 1980; // 실제 시간(초). 감시 장치는 35분(2100초)에 편집기를 다시 시작하므로 그 아래로(2026-12-21 마지막 밤 봇이 1800초에 끊겼다)

        struct Case { public string name; public Action start; public Func<bool> running; public Func<string> report; }

        static readonly Case[] Cases =
        {
            Bot("봇 HallQuiet(도구 없이 정면)", () => ShadowProtocolBotRoutes.HallQuiet()),
            Bot("봇 OfficeTools(사무동·도구)", () => ShadowProtocolBotRoutes.OfficeTools()),
            Bot("봇 CatwalkProbe(캣워크 적응 2회)", () => ShadowProtocolBotRoutes.CatwalkProbe(2)),
            Probe("물건 쥔 손", () => ShadowProtocolHumanProbe.RunHands(), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report), // 2026-12-22 사진기 · 점토 통 손 확대(Captures/hands/)
            Probe("사람처럼 조작 19단계", () => ShadowProtocolHumanProbe.Run(), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("뛰어넘기·슬라이드", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.Parkour(), new Vector3(-32.5f, 0.1f, 6f), 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("제자리 뛰어넘기", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.StandVault(), ShadowProtocolHumanProbe.StandVaultStart, 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("난간 넘어 내려가기", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.RailDrop(), ShadowProtocolHumanProbe.RailDropStart, 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            Probe("웅크려 영상", () => { ShadowProtocolCrouchVideo.Begin(24f); ShadowProtocolHumanProbe.RunCrouch(); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop()),
            // 2026-12-13 사용자 "모두보정해서 동작에서의 어색함이없게": 서서 걷기·뛰기·꺾기 팔 모양을 눈으로 보려고 19단계를 영상으로
            Probe("사람처럼 영상", () => { ShadowProtocolCrouchVideo.Begin(22f); ShadowProtocolHumanProbe.Run(); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop()),
            Probe("웅크려 다리 보정 끔(비교)", () => { CharacterProceduralPose.LegShapeOff = true; ShadowProtocolHumanProbe.LegShotPrefix = "legoff"; ShadowProtocolHumanProbe.RunCrouch(); }, () => ShadowProtocolHumanProbe.Running, () => { CharacterProceduralPose.LegShapeOff = false; ShadowProtocolHumanProbe.LegShotPrefix = "leg"; return ShadowProtocolHumanProbe.Report; }),
            Probe("웅크려 걷기(자동 잠행 포함)", () => ShadowProtocolHumanProbe.RunCrouch(), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            // 2026-12-13 하회탈 다듬기 확인: 서 있는 주인공 얼굴을 가까이(앞·옆·뒤)와 상반신으로 찍는다
            Probe("하회탈 얼굴 사진", () =>
            {
                float t0 = -1f; int shot = 0;
                ShadowProtocolHumanProbe.BeforeStep = () =>
                {
                    if (t0 < 0f) t0 = Time.time;
                    float e = Time.time - t0;
                    if (shot == 0 && e > 0.6f) { shot = 1; ShadowProtocolPoseShot.Take("hahoe_face", 0.75f, 900, 1.63f); ShadowProtocolPoseShot.Take("hahoe_bust", 1.8f, 900, 1.35f); ShadowProtocolPoseShot.Take("player_waist", 1.3f, 900, 1.15f); }
                };
                ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.LockerSit(), ShadowProtocolHumanProbe.LockerStart, 270f);
            }, () => ShadowProtocolHumanProbe.Running, () => { ShadowProtocolHumanProbe.BeforeStep = null; return "얼굴 사진 찍음"; }),
            // 2026-12-16 사용자 "처음에 시작할 때 얼굴 비춰서 포커싱": 시작 얼굴 비추기를 실제 게임 카메라로 5초 영상(Captures/intro_video)
            Probe("시작 얼굴 비추기 영상", () =>
            {
                ShadowProtocolCrouchVideo.Begin(6f, true, "intro_video", float.NaN, 0f);
                var cap = ShadowProtocolHumanProbe.BeforeStep; bool started = false;
                ShadowProtocolHumanProbe.BeforeStep = () => { if (!started && StoryDirector.Instance != null) { started = true; StoryDirector.Instance.PlayFaceIntro(); } cap?.Invoke(); };
                ShadowProtocolHumanProbe.Run();
            }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => { ShadowProtocolHumanProbe.BeforeStep = null; return ShadowProtocolCrouchVideo.Stop(); }),
            Probe("사물함 앞 웅크림·앉기", () =>
            {
                float t0 = -1f; int shot = 0;
                ShadowProtocolHumanProbe.BeforeStep = () =>
                {
                    if (t0 < 0f) t0 = Time.time;
                    float e = Time.time - t0;
                    if (shot == 0 && e > 2.6f) { shot = 1; ShadowProtocolPoseShot.Take("locker_crouch", 2.4f, 800, 0.7f); }
                    if (shot == 1 && e > 5.4f) { shot = 2; ShadowProtocolPoseShot.Take("locker_sit", 2.4f, 800, 0.7f); }
                    // 진단(2026-12-13): 셋째 문 초승달 그림자가 반사인지 질감인지 — 광택 끔 / 노멀 맵 뺌 사진
                    if (shot == 2 && e > 5.6f)
                    {
                        shot = 3;
                        var lk = GameObject.Find("Lockers_GuardRoom");
                        if (lk != null)
                        {
                            var rs = lk.GetComponentsInChildren<Renderer>();
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetFloat("_SmoothnessRemapMax", 0f); m.SetFloat("_Smoothness", 0f); }
                            ShadowProtocolPoseShot.Take("locker_diag_nogloss", 2.4f, 800, 0.7f);
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetTexture("_NormalMap", null); m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_NORMALMAP_TANGENT_SPACE"); }
                            ShadowProtocolPoseShot.Take("locker_diag_nonormal", 2.4f, 800, 0.7f);
                            foreach (var r in rs) foreach (var m in r.materials) { m.SetTexture("_BaseColorMap", null); m.SetTexture("_MaskMap", null); }
                            ShadowProtocolPoseShot.Take("locker_diag_plain", 2.4f, 800, 0.7f);
                        }
                    }
                };
                ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.LockerSit(), ShadowProtocolHumanProbe.LockerStart, 270f);
            }, () => ShadowProtocolHumanProbe.Running, () => { ShadowProtocolHumanProbe.BeforeStep = null; return ShadowProtocolHumanProbe.Report; }),
            // 2026-12-14 제자리 돌기 확인(왼쪽·오른쪽 180°, 90°, 평지·경사로): ShadowProtocolTurnProbe 설명
            Probe("돌기 모음(평지)", () => ShadowProtocolTurnProbe.Begin("flat", ShadowProtocolTurnProbe.Flat(), ShadowProtocolTurnProbe.FlatStart, 0f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolTurnProbe.Summary()),
            Probe("경사로 직접 플레이 영상", () => { ShadowProtocolCrouchVideo.Begin(12f, true, "ramp_play_video", 125f, 12f); ShadowProtocolTurnProbe.Begin("rampplay", ShadowProtocolTurnProbe.RampHuman(), ShadowProtocolTurnProbe.RampStart, 180f); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => { string s = ShadowProtocolTurnProbe.Summary(); return ShadowProtocolCrouchVideo.Stop() + "\n" + s; }),
            Probe("돌기 모음(경사로)", () => ShadowProtocolTurnProbe.Begin("ramp", ShadowProtocolTurnProbe.Ramp(), ShadowProtocolTurnProbe.RampStart, 180f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolTurnProbe.Summary()),
            // 2026-12-14: 덕트 환풍기를 멈추면 정비 카세트가 창고 쪽으로 열리고, 웅크려 덕트를 지나갈 수 있는지(옛날엔 모터·날개를 뚫고 지나갔다)
            Probe("환풍기 정지·덕트 통과", () =>
            {
                float t0 = -1f; int shot = 0; ductResult = "";
                var fanC = UnityEngine.Object.FindObjectsByType<DuctFan>().FirstOrDefault();
                ShadowProtocolHumanProbe.BeforeStep = () =>
                {
                    if (t0 < 0f) { t0 = Time.time; if (fanC != null) fanC.Stop(); }
                    float e = Time.time - t0;
                    if (shot == 0 && e > 4.3f) { shot = 1; ShadowProtocolNoteShot.Grab("duct_open.png"); if (fanC != null && fanC.door != null) ductResult += $"카세트 각 {fanC.door.localEulerAngles.y:0}°\n"; }
                    if (shot == 1 && e > 7.2f) { shot = 2; ShadowProtocolNoteShot.Grab("duct_inside.png"); }
                    var pc = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
                    if (pc != null) ductMaxX = Mathf.Max(ductMaxX, pc.transform.position.x);
                };
                ductMaxX = -99f;
                ShadowProtocolHumanProbe.RunAt(new List<ShadowProtocolHumanProbe.Act>
                {
                    new ShadowProtocolHumanProbe.Act { name = "환풍기 멈추고 기다림", seconds = 4.6f },
                    new ShadowProtocolHumanProbe.Act { name = "웅크림", seconds = 0.8f, crouch = true },
                    new ShadowProtocolHumanProbe.Act { name = "덕트 통과", seconds = 5.0f, crouch = true, move = new Vector2(1f, 0f) },
                    new ShadowProtocolHumanProbe.Act { name = "멈춤", seconds = 0.6f, crouch = true },
                }, new Vector3(3.4f, 0.05f, 18.35f), 90f);
            }, () => ShadowProtocolHumanProbe.Running, () =>
            {
                ShadowProtocolHumanProbe.BeforeStep = null;
                return ductResult + $"주인공 최대 x {ductMaxX:0.00}(환풍기 x 5.5, 6.5 넘으면 통과) → {(ductMaxX > 6.5f ? "통과" : "막힘")}\n사진 Captures/duct_open.png, duct_inside.png\n" + ShadowProtocolHumanProbe.Report;
            }),
            // 2026-12-14: 소품·힌트 물건을 한 장씩 찍는다(Captures/props/)
            Probe("쪽지 카드 사진", () => ShadowProtocolNoteShot.Begin(), () => ShadowProtocolNoteShot.Step(), () => ShadowProtocolNoteShot.Report),
            // 2026-12-15 결말 장면 4종(유령 · 피의 밤 × 마더 · 공개)을 차례로 재생하며 Captures/endings/ 에 사진을 남긴다
            // 2026-12-22 화면 안내 확인: 마지막 밤 결과 · 결말 선택 · 쪽지 카드 HUD 사진, 첫째 밤 시작 얼굴 연속 사진(Captures/final_result/). 저장값은 End에서 되돌린다
            Probe("마지막 밤 결과 사진", () => ShadowProtocolFinalResultShots.BeginFinal(), () => ShadowProtocolFinalResultShots.StepFinal(), () => ShadowProtocolFinalResultShots.End()), Probe("마지막 밤 결과 사진(짧은 글)", () => ShadowProtocolFinalResultShots.BeginFinalShort(), () => ShadowProtocolFinalResultShots.StepFinal(), () => ShadowProtocolFinalResultShots.End()), Probe("첫째 밤 얼굴 사진", () => ShadowProtocolFinalResultShots.BeginFace(), () => ShadowProtocolFinalResultShots.StepFace(), () => ShadowProtocolFinalResultShots.End()),
            Probe("결말 장면 사진", () => ShadowProtocolEndingShots.Begin(), () => ShadowProtocolEndingShots.Step(), () => ShadowProtocolEndingShots.Report),
            Probe("소품 사진", () => { propShotsReport = ShadowProtocolPropShots.Run(); }, () => false, () => propShotsReport),
            // 2026-12-15 배경 교체 확인: Captures/cmd/bgshots.txt(없으면 기본 자리)에서 게임 조명 그대로 찍는다(Captures/bgshots/)
            Probe("반장 달리기 사진", () => { ShadowProtocolGuardRunShots.Pick = "captain"; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => { ShadowProtocolGuardRunShots.Pick = ""; return ShadowProtocolGuardRunShots.Report; }),
            Probe("반장 달리기 사진(간접광 전체해상도)", () => { ShadowProtocolGuardRunShots.Pick = "captain"; ShadowProtocolGuardRunShots.GIVariant = "full"; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => { ShadowProtocolGuardRunShots.Pick = ""; ShadowProtocolGuardRunShots.GIVariant = ""; return ShadowProtocolGuardRunShots.Report; }),
            Probe("반장 달리기 사진(간접광 얇은깊이)", () => { ShadowProtocolGuardRunShots.Pick = "captain"; ShadowProtocolGuardRunShots.GIVariant = "thin"; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => { ShadowProtocolGuardRunShots.Pick = ""; ShadowProtocolGuardRunShots.GIVariant = ""; return ShadowProtocolGuardRunShots.Report; }),
            Probe("반장 달리기 사진(간접광 단계64)", () => { ShadowProtocolGuardRunShots.Pick = "captain"; ShadowProtocolGuardRunShots.GIVariant = "steps"; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => { ShadowProtocolGuardRunShots.Pick = ""; ShadowProtocolGuardRunShots.GIVariant = ""; return ShadowProtocolGuardRunShots.Report; }),
            Probe("반장 달리기 사진(간접광 끔)", () => { ShadowProtocolGuardRunShots.Pick = "captain"; ShadowProtocolGuardRunShots.NoGI = true; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => { ShadowProtocolGuardRunShots.Pick = ""; ShadowProtocolGuardRunShots.NoGI = false; return ShadowProtocolGuardRunShots.Report; }),
            Probe("경비 발 끌림", () => ShadowProtocolGuardFootProbe.Begin(), () => ShadowProtocolGuardFootProbe.Step(), () => ShadowProtocolGuardFootProbe.Report),
            // 2026-12-16 반장 발 떼는 순간 사진: 붙잡기 이력 끔(전)·켬(후)을 같은 프레임으로(Captures/guard_walk)
            Probe("반장 걸음 사진 전", () => { CharacterProceduralPose.PinHysteresisOff = true; ShadowProtocolGuardFootProbe.ShotGuard = "Guard_Center"; ShadowProtocolGuardFootProbe.ShotTag = "before"; ShadowProtocolGuardFootProbe.ShotFrom = 1008; ShadowProtocolGuardFootProbe.ShotTo = 1024; ShadowProtocolGuardFootProbe.Begin(); }, () => ShadowProtocolGuardFootProbe.Step(), () => { CharacterProceduralPose.PinHysteresisOff = false; ShadowProtocolGuardFootProbe.EndShots(); return "찍음"; }),
            Probe("반장 걸음 사진 후", () => { CharacterProceduralPose.PinHysteresisOff = false; ShadowProtocolGuardFootProbe.ShotGuard = "Guard_Center"; ShadowProtocolGuardFootProbe.ShotTag = "after"; ShadowProtocolGuardFootProbe.ShotFrom = 1008; ShadowProtocolGuardFootProbe.ShotTo = 1024; ShadowProtocolGuardFootProbe.Begin(); }, () => ShadowProtocolGuardFootProbe.Step(), () => { ShadowProtocolGuardFootProbe.EndShots(); return "찍음"; }),
            Probe("경비 달리기 사진",() => { ShadowProtocolGuardRunShots.Pick = ""; ShadowProtocolGuardRunShots.Begin(); }, () => ShadowProtocolGuardRunShots.Step(), () => ShadowProtocolGuardRunShots.Report),
            Probe("시작 화면 사진", () => ShadowProtocolTitleShots.Begin(), () => ShadowProtocolTitleShots.Step(), () => ShadowProtocolTitleShots.Report),
            Probe("배경 사진", () => { propShotsReport = ShadowProtocolBgShots.Run(); }, () => false, () => propShotsReport),
            NightWalk("첫째 밤 걸어서", 1, () => ShadowProtocolBotRoutes.Night1Walk()),
            NightWalk("둘째 밤 걸어서", 2, () => ShadowProtocolBotRoutes.Night2Walk()),
            Probe("사흘 밤 흐름", () => ShadowProtocolNightProbe.Begin(), () => ShadowProtocolNightProbe.Step(), () => ShadowProtocolNightProbe.Report),
            Probe("경비 장비 사진", () => ShadowProtocolGearShots.Begin(), () => ShadowProtocolGearShots.Step(), () => ShadowProtocolGearShots.Report),
            Probe("경비 권총", () => ShadowProtocolPistolProbe.Begin(), () => ShadowProtocolPistolProbe.Step(), () => ShadowProtocolPistolProbe.Report),
            Probe("경비 봉 휘두르기", () => ShadowProtocolSwingProbe.Begin(), () => ShadowProtocolSwingProbe.Step(), () => ShadowProtocolSwingProbe.Report),
            Probe("배경 사진(간접광 끔)", () => { propShotsReport = ShadowProtocolBgShots.Run(1280, 720, true); }, () => false, () => propShotsReport),
            Probe("경사로", () => ShadowProtocolHumanProbe.RunAt(ShadowProtocolHumanProbe.Ramp(), ShadowProtocolHumanProbe.RampStart, 180f), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHumanProbe.Report),
            // 2026-12-14 전투 손맛 확인: 게임 화면·옆 가까이 사진(Captures/combat_shots/)
            Probe("전투 사진 주먹", () => { ShadowProtocolCombatProbe.UseFinisher = false; ShadowProtocolCombatShots.Begin("punch"); ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Basic); }, () => ShadowProtocolCombatProbe.Running, () => { ShadowProtocolCombatShots.End(); return ShadowProtocolCombatProbe.Report; }),
            Probe("전투 사진 찌르기", () => { ShadowProtocolCombatProbe.UseFinisher = true; ShadowProtocolCombatShots.Begin("finisher"); ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Basic); }, () => ShadowProtocolCombatProbe.Running, () => { ShadowProtocolCombatShots.End(); ShadowProtocolCombatProbe.UseFinisher = false; return ShadowProtocolCombatProbe.Report; }),
            Probe("암살 사진", () => { ShadowProtocolCombatShots.Begin("assassin"); ShadowProtocolAssassinProbe.Ground("Guard_West"); }, () => ShadowProtocolAssassinProbe.Running, () => { ShadowProtocolCombatShots.End(); return ShadowProtocolAssassinProbe.Report; }),
            // 피 웅덩이: 암살 뒤 게임 시간 6초(실제 시간 최대 300초) 더 찍어 몸 아래 웅덩이가 번지는지 본다(2026-12-14)
            Probe("피 웅덩이 사진", () => { poolUntil = -1f; poolRealCap = -1; ShadowProtocolCombatShots.Begin("pool"); ShadowProtocolAssassinProbe.Ground("Guard_West"); },
                () => {
                    if (ShadowProtocolAssassinProbe.Running) return true;
                    if (poolUntil < 0f) { poolUntil = Time.time + 6f; poolRealCap = EditorApplication.timeSinceStartup + 300; }
                    // 2026-12-15: 화면이 꺼져 있으면 일시정지를 풀어도 게임 시간이 안 흐른다 → 암살 시험처럼 프레임을 직접 넘긴다
                    if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
                    for (int s = 0; s < 4 && Time.time < poolUntil; s++) EditorApplication.Step();
                    return Time.time < poolUntil && EditorApplication.timeSinceStartup < poolRealCap; },
                () => { ShadowProtocolCombatShots.End(); return ShadowProtocolAssassinProbe.Report; }),
            Probe("전투 기본", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Basic), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("전투 선공", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.Aggressive), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("전투 경비 2명", () => ShadowProtocolCombatProbe.Begin(ShadowProtocolCombatProbe.Mode.TwoGuards), () => ShadowProtocolCombatProbe.Running, () => ShadowProtocolCombatProbe.Report),
            Probe("지상 암살", () => ShadowProtocolAssassinProbe.Ground("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("지상 암살(반장)", () => ShadowProtocolAssassinProbe.Ground("반장"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("지상 암살(2.2m 뒤)", () => ShadowProtocolAssassinProbe.GroundFar("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("기절체 끌기", () => ShadowProtocolAssassinProbe.GroundDrag("Guard_West"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("기절체 끌기(반장)", () => ShadowProtocolAssassinProbe.GroundDrag("반장"), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
            Probe("공중 암살", () => ShadowProtocolAssassinProbe.Air("Guard_Center", new Vector3(4f, 3.25f, -9.9f), new Vector3(4f, 0.08f, -6.8f)), () => ShadowProtocolAssassinProbe.Running, () => ShadowProtocolAssassinProbe.Report),
        };

        static Case Bot(string name, Func<System.Collections.Generic.List<ShadowProtocolBot.Step>> route) => new Case
        {
            name = name,
            start = () => { ShadowProtocolBot.FramesPerTick = 8; ShadowProtocolBot.Run(name, route()); },
            running = () => ShadowProtocolBot.Running,
            report = () => ShadowProtocolBot.Log.ToString(),
        };
        static RenderTexture walkRt; static int walkTry, walkSeed; static bool walkWait; static string walkLog;
        static Case NightWalk(string name, int night, Func<System.Collections.Generic.List<ShadowProtocolBot.Step>> route) => new Case
        {
            name = name,
            start = () =>
            {
                string save = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", "walk_campaign.json");
                foreach (var f in new[] { save, save + ".bak" }) if (File.Exists(f)) File.Delete(f);
                Chapters.ChapterRunner.UseTestSave(save); Chapters.ChapterRunner.Data.next = night;
                Chapters.ChapterRunner.PlayNight((Chapters.ChapterId)night);
                if (GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing) GameManager.Instance.QuitToTitle();
                walkTry = 1; walkWait = false; walkLog = ""; ShadowProtocolBot.Tactics = false; // 제압 · 휘파람 없이 피해서만
                walkSeed = System.DateTime.Now.Minute * 60 + System.DateTime.Now.Second; ShadowProtocolBot.SetHuman(true, walkSeed); ShadowProtocolBot.FramesPerTick = 8; ShadowProtocolBot.Run(name, route());
            },
            running = () =>
            {
                var wc = Camera.main; // 그림은 사진 찍을 때만 필요하다 → 평소엔 아주 작게 그려 빨리 돌린다
                if (wc != null && wc.targetTexture == null) { if (walkRt == null) walkRt = new RenderTexture(96, 54, 24); wc.targetTexture = walkRt; }
                if (ShadowProtocolBot.Running) return true;
                var gm = GameManager.Instance;
                if (walkWait)
                {   // 사람처럼 「처음부터 다시」 뒤 씬이 다시 열리기를 기다린다
                    if (gm == null || gm.CurrentResult != GameManager.Result.Playing) return true;
                    walkWait = false; walkTry++; ShadowProtocolBot.SetHuman(true, walkSeed + walkTry); ShadowProtocolBot.Run(name, route()); return true;
                }
                if (!ShadowProtocolBot.Status.StartsWith("LOST") || walkTry >= 4) return false;
                walkLog += $"--- {walkTry}번째 시도 ---\n" + ShadowProtocolBot.Log; walkWait = true; EditorApplication.isPaused = false; gm.RestartFromBeginning(); return true;
            },
            report = () => { if (Camera.main != null) Camera.main.targetTexture = null; ShadowProtocolBot.SetHuman(false, 0); ShadowProtocolBot.Tactics = true; return $"우연값 {walkSeed}\n" + walkLog + $"--- {walkTry}번째 시도 ---\n" + ShadowProtocolBot.Log; },
        };
        static Case Probe(string name, Action start, Func<bool> running, Func<string> report) => new Case { name = name, start = start, running = running, report = report };

        static string ductResult = ""; static float ductMaxX;
        static string propShotsReport = "";
        static double phaseStart;
        static MotionAuditRecorder recorder;
        // 적 NPC 동작 검수(2026-12-08): 전투·암살 시험의 상대 경비도 같은 기록기로 잰다
        static readonly System.Collections.Generic.List<MotionAuditRecorder> guardRecorders = new System.Collections.Generic.List<MotionAuditRecorder>();
        static string[] AuditGuards(string caseName) =>
            caseName.StartsWith("전투") ? new[] { "Guard_Yard" } :
            caseName.StartsWith("지상 암살") ? new[] { "Guard_West" } :
            caseName.StartsWith("공중 암살") ? new[] { "Guard_Center" } :
            caseName.StartsWith("기절체 끌기") ? new[] { "Guard_West" } : new string[0];
        static int settleFrames;

        static ShadowProtocolPlaytest()
        {
            if (SessionState.GetInt(KIdx, -1) < 0) return;
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Tick;
        }

        [MenuItem("ShadowProtocol/Test/Run Playtest Suite")]
        static void RunInEditorMenu() => RunInEditor(null); // 메뉴는 인자 없는 함수여야 한다(인자 있는 함수에 붙이면 「invalid parameters」 경고)

        /// <summary>띄워 둔 편집기에서 돌리기(ShadowProtocolCommandFile "playtest 이름,이름"). 끝나도 편집기를 닫지 않는다</summary>
        public static void RunInEditor(string only)
        {
            SessionState.SetBool("sp.playtest.running", true); // 시험 판은 플레이 기록(도전 과제·최고 기록)에 남기지 않는다(Challenges.Testing)
            RunAll();
            SessionState.SetBool(KExit, false);
            // 2026-12-14: "audit 이름,이름"이면 편집기 안에서도 동작 감사(관절·사진) 기록을 켠다
            bool audit = only != null && only.StartsWith("audit ");
            if (audit) only = only.Substring(6);
            SessionState.SetBool(KAudit, audit);
            SessionState.SetString(KOnly, only ?? "");
            SessionState.SetFloat(KReady, (float)EditorApplication.timeSinceStartup + 1f); // 이미 떠 있는 창이라 색인 대기 불필요
        }

        public static void RunAll()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ShadowProtocolSceneBuilder.ScenePath)
                EditorSceneManager.OpenScene(ShadowProtocolSceneBuilder.ScenePath);
            SessionState.SetInt(KIdx, 0);
            SessionState.SetString(KPhase, "enter");
            SessionState.SetString(KOut, $"ShadowProtocol 플레이 시험 {DateTime.Now:yyyy-MM-dd HH:mm}\n");
            SessionState.SetString(KErr, "");
            var args = Environment.GetCommandLineArgs();
            SessionState.SetBool(KExit, Array.IndexOf(args, "-playtest-exit") >= 0);
            int o = Array.IndexOf(args, "-playtest-only");
            SessionState.SetString(KOnly, o >= 0 && o + 1 < args.Length ? args[o + 1] : "");
            SessionState.SetBool(KAudit, Array.IndexOf(args, "-playtest-audit") >= 0);
            // 2026-12-09: Unity를 띄운 직후엔 별도 가져오기 프로세스(AssetImportWorker)가 검색 색인(Unity Search)을 만드는데,
            // 그 사이 플레이 모드에 들어가 스크립트를 다시 불러오면 "Begin MonoManager ReloadAssembly"에서 둘이 막혀 1시간 멈췄다.
            // 이 가져오기는 isCompiling·isUpdating에 잡히지 않으므로 처음 한 번은 StartQuiet초 기다린다.
            SessionState.SetFloat(KReady, (float)EditorApplication.timeSinceStartup + StartQuiet);
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log || msg.StartsWith("[ShadowProtocol]")) return;
            string line = $"  [{type}] {msg.Split('\n')[0]}" + (type == LogType.Exception || type == LogType.Error ? $"\n      {stack.Split('\n')[0]}" : "");
            string cur = SessionState.GetString(KErr, "");
            if (cur.Length < 20000 && !cur.Contains(line)) SessionState.SetString(KErr, cur + line + "\n");
        }

        static void Tick()
        {
            int idx = SessionState.GetInt(KIdx, -1);
            if (idx < 0) { EditorApplication.update -= Tick; return; }
            string phase = SessionState.GetString(KPhase, "enter");
            if (idx >= Cases.Length) { Finish(); return; }
            var c = Cases[idx];
            switch (phase)
            {
                case "enter":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
                    string only = SessionState.GetString(KOnly, "");
                    if (only.Length > 0 && Array.FindIndex(only.Split(','), w => c.name.Contains(w.Trim())) < 0) { SessionState.SetInt(KIdx, idx + 1); return; }
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                    if (EditorApplication.timeSinceStartup < SessionState.GetFloat(KReady, 0f)) return; // 처음 한 번 검색 색인 가져오기가 끝나길 기다림
                    SessionState.SetString(KErr, "");
                    SessionState.SetString(KPhase, "settle");
                    settleFrames = 0;
                    EditorApplication.isPaused = false;
                    PlayUnfocused();
                    EditorApplication.isPlaying = true;
                    break;
                case "settle": // 플레이 모드 진입 뒤 몇 프레임 기다려 씬 초기화가 끝나게 한다
                    if (!EditorApplication.isPlaying) return;
                    // 2026-12-16: 프로젝트 설정 runInBackground가 꺼져 있어 편집기 창이 뒤에 있으면 게임이 거의 멈춘 속도로 돌았다(결말 시험 15분+)
                    // → 시험 중에만 켠다(플레이 모드를 나가면 프로젝트 설정 값으로 돌아감). 게임 속도는 1배속 그대로
                    Application.runInBackground = true;
                    if (++settleFrames < 30) return;
                    phaseStart = EditorApplication.timeSinceStartup;
                    SessionState.SetString(KPhase, "run");
                    if (SessionState.GetBool(KAudit, false))
                    {
                        string cn = c.name.Split('(')[0].Trim().Replace(' ', '_');
                        recorder = MotionAuditRecorder.Attach(cn, "Captures/motion_audit");
                        guardRecorders.Clear();
                        foreach (var gn in AuditGuards(c.name)) { var gr = MotionAuditRecorder.AttachGuard(cn, "Captures/motion_audit", gn); if (gr != null) guardRecorders.Add(gr); }
                    }
                    ShadowProtocolClipAudit.Start(); // 통과 점검(몸·벽, 카메라, 칼) — 끝날 때 보고에 붙는다
                    try { c.start(); }
                    catch (Exception e) { Append(c.name, "시작 실패: " + e); Next(idx); }
                    break;
                case "run":
                    if (phaseStart == 0) phaseStart = EditorApplication.timeSinceStartup;
                    bool timedOut = EditorApplication.timeSinceStartup - phaseStart > CaseTimeout;
                    if (EditorApplication.isPlaying && c.running() && !timedOut) return;
                    string rep = "";
                    try { rep = c.report(); } catch (Exception e) { rep = "보고 읽기 실패: " + e.Message; }
                    rep += "\n" + ShadowProtocolClipAudit.Flush();
                    if (recorder != null) { rep += "\n" + recorder.Flush(); recorder = null; }
                    foreach (var gr in guardRecorders) if (gr != null) rep += "\n[적 " + gr.gameObject.name + "] " + gr.Flush();
                    guardRecorders.Clear();
                    Append(c.name, (timedOut ? $"[실제 시간 {CaseTimeout:0}초 초과로 중단]\n" : "") + (!EditorApplication.isPlaying ? "[플레이 모드가 먼저 끝남]\n" : "") + rep);
                    Next(idx);
                    break;
            }
        }

        static void Append(string name, string body)
        {
            string err = SessionState.GetString(KErr, "");
            string block = $"\n===== {name} =====\n{body.TrimEnd()}\n--- 콘솔 오류·경고 ---\n{(err.Length > 0 ? err : "  없음\n")}";
            SessionState.SetString(KOut, SessionState.GetString(KOut, "") + block);
            Debug.Log("[ShadowProtocol] 플레이 시험 끝: " + name);
            // 2026-12-16: 여기서 "시험 중" 표시를 끄면 한 명령에 든 두 번째 시험부터 시작 얼굴 비추기가 돌아 3.4초 조작이 막혔다 → 묶음이 끝날 때(Finish) 끈다
        }

        static void Next(int idx)
        {
            SessionState.SetInt(KIdx, idx + 1);
            SessionState.SetString(KPhase, "enter");
            phaseStart = 0;
            EditorApplication.isPlaying = false;
        }

        static void Finish()
        {
            if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
            SessionState.SetBool("sp.playtest.running", false);
            RestorePlayBehavior();
            Directory.CreateDirectory("Captures");
            File.WriteAllText(ReportPath, SessionState.GetString(KOut, ""));
            Debug.Log("[ShadowProtocol] 플레이 시험 보고서: " + Path.GetFullPath(ReportPath));
            bool exit = SessionState.GetBool(KExit, false);
            SessionState.EraseInt(KIdx);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (exit) EditorApplication.Exit(0);
            else ShadowProtocolCommandFile.Done();
        }
    }
}
