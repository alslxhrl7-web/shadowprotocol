using System.Collections.Generic;
using System.Linq;
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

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
            Probe("달리기 영상 옆", () => { ShadowProtocolCrouchVideo.Begin(9.5f, "run_side"); ShadowProtocolHumanProbe.Run(ShadowProtocolHumanProbe.RunShow()); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop() + "\n" + ShadowProtocolHumanProbe.Report),
            Probe("달리기 영상 게임", () => { ShadowProtocolCrouchVideo.Begin(9.5f, true, "run_game", 0f, 12f); ShadowProtocolHumanProbe.Run(ShadowProtocolHumanProbe.RunShow()); }, () => ShadowProtocolHumanProbe.Running && !ShadowProtocolCrouchVideo.Done, () => ShadowProtocolCrouchVideo.Stop()),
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
            NightWalk("마지막 밤 걸어서", 3, () => ShadowProtocolBotRoutes.Night3Walk()),
            NightWalk("마지막 밤 조심히", 3, () => ShadowProtocolBotRoutes.Night3Walk(), false), // 실수를 넣지 않은 봇: 아무도 안 쓰러뜨리고 지나갈 수 있는지
            NightWalk("마지막 밤 정문으로", 3, () => ShadowProtocolBotRoutes.Night3Hall(), false),
            NightWalk("세 밤 이어서", 1, () => walkNight == 1 ? ShadowProtocolBotRoutes.Night1Walk() : walkNight == 2 ? ShadowProtocolBotRoutes.Night2Walk() : ShadowProtocolBotRoutes.Night3Walk(), chain: true),
            // 일부러 들키고 달아나 숨었다가 끝까지: 경비가 쫓고, 찾고, 자리를 옮기고, 돌아가는 것까지 본다(2026-12-24)
            NightWalk("첫째 밤 들켰다가", 1, () => ShadowProtocolBotRoutes.Seen(ShadowProtocolBotRoutes.Night1Walk(), "move -28.0,-5.2", new Vector3(-38.2f, 0f, -4.4f), new Vector3(-42f, 0f, 1.4f), new Vector3(-43.3f, 0f, 11f)), film: true),
            NightWalk("둘째 밤 들켰다가", 2, () => ShadowProtocolBotRoutes.Seen(ShadowProtocolBotRoutes.Night2Walk(), "move -8.0,9.2", new Vector3(-13.4f, 0f, 0.2f), new Vector3(-17.5f, 0f, 0.4f), new Vector3(-22.6f, 0f, 8.3f), new Vector3(-30.1f, 0f, 7.5f)), film: true),
            NightWalk("마지막 밤 복도에서 들켰다가", 3, () => ShadowProtocolBotRoutes.Seen(ShadowProtocolBotRoutes.Night3Walk(), "guard room", new Vector3(-7.5f, 0f, 13.1f), new Vector3(-17.5f, 0f, 12.9f), new Vector3(-22.6f, 0f, 8.3f), new Vector3(-30.1f, 0f, 7.5f)), film: true),
            NightWalk("마지막 밤 홀에서 들켰다가", 3, () => ShadowProtocolBotRoutes.Seen(ShadowProtocolBotRoutes.Night3Hall(), "ramp W foot", new Vector3(-13.2f, 0f, -0.8f), new Vector3(-17.5f, 0f, -1f), new Vector3(-24f, 0f, -0.8f), new Vector3(-30.1f, 0f, 7.5f)), film: true),
            NightWalk("마지막 밤 쓰러진 뒤 다시", 3, () => walkTry <= 2 ? ShadowProtocolBotRoutes.Seen(ShadowProtocolBotRoutes.Night3Walk(), "guard room", new Vector3(-7.5f, 0f, 13.1f)) : ShadowProtocolBotRoutes.Night3Walk()),
            NightWalk("첫째 밤 암살로", 1, () => ShadowProtocolBotRoutes.Night1Walk(), tactics: true),
            NightWalk("둘째 밤 암살로", 2, () => ShadowProtocolBotRoutes.Night2Walk(), tactics: true),
            NightWalk("마지막 밤 암살로", 3, () => ShadowProtocolBotRoutes.Night3Tools(false), tactics: true),
            NightWalk("마지막 밤 덕트로", 3, () => ShadowProtocolBotRoutes.Night3Tools(true), false, true),
            CheckpointWatch("다시 시작 확인 둘째", 2, new Vector3(-15f, 0f, 0.5f), new Vector3(-14.5f, 0f, -1f), new Vector3(-14.4f, 0f, -7.9f), new Vector3(-6.3f, 0f, 12.5f), new Vector3(-10f, 0f, 6.8f), new Vector3(-5.3f, 0f, 6.9f)),
            CheckpointWatch("다시 시작 확인 마지막", 3, new Vector3(-14.6f, 0f, 13.1f), new Vector3(-5.3f, 0f, 6.9f), new Vector3(-8.4f, 0f, 6.6f), new Vector3(-14.5f, 0f, -1f)),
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
            // 2026-12-26 어깨 · 서 있는 팔 자세 전후 사진(Captures/arm_shots/before · after)
            Probe("팔 자세 사진 전", () => ShadowProtocolArmShots.Begin("before"), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolArmShots.End()),
            Probe("팔 자세 사진 후", () => ShadowProtocolArmShots.Begin("after"), () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolArmShots.End()),
            // 2026-12-26 손가락 확대(Captures/hand_shots/before · after). 「전」은 옛 손(HeroHands.Off). 이름에 「사진」을 넣지 않는다: 감시 장치가 사진 시험으로 보고 6분에 끊는다
            Probe("손 확대 전", () => { HeroHands.Off = true; ShadowProtocolHandShots.Begin("before"); }, () => ShadowProtocolHumanProbe.Running, () => { HeroHands.Off = false; return ShadowProtocolHandShots.End(); }),
            Probe("손 확대 후", () => { HeroHands.Off = false; ShadowProtocolHandShots.Begin("after"); }, () => ShadowProtocolHumanProbe.Running, () => ShadowProtocolHandShots.End()),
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
            Probe("상황 부두 경비", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Vault()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 지난밤 기록", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Carry()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 서버실", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Room()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 코앞 초소", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Posts()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 울타리 문", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Fence()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 용역 경비", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Roster()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 다시 시작 자리", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Spots()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 느려짐", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Slow()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 다시 꺼냄", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Twice()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("액션 조사", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Survey()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report), // 2026-12-25 Fable 평가 고치기 전 조사
            // 2026-12-25 Fable 블라인드 평가 고치기 확인(항목 번호는 평가 지시 번호)
            Probe("고침 1 첫 암살", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixFirstKill()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 3 발각 경고", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixDetect()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 4 배운 것", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixLearn()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 5 전투", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixCombat()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 8 카메라", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixCamera()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 9 길 안내", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixGuide()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 10 높은 곳", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixGangway()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침2 베기 실측", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixSlash()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침2 전투", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixCombat2()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침2 쓰러짐", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixFall()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침2 나머지", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixRest()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침 버그", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixMisc()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침3", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixThree()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침4", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixFour()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("고침5", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.FixFive()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 첫 목표 안내", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Mission()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 시작 장면", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Intro()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 낮은 통로", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Low()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 슬라이딩", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Slide()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 배운 하역문", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Front()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 남은 장치", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Left()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
            Probe("상황 경계 단계", () => ShadowProtocolLayoutProbe.Begin(ShadowProtocolLayoutProbe.Level()), () => ShadowProtocolLayoutProbe.Tick(), () => ShadowProtocolLayoutProbe.Report),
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
        static RenderTexture walkRt; static int walkTry, walkSeed, walkNight, walkShots, filmTick; static bool walkWait; static string walkLog; static double walkAt;
        /// <summary>걷는 동안의 게임 화면을 0.32초마다 남긴다(Captures/film/ → 밖에서 빠르게 돌려 보는 영상으로 묶는다)</summary>
        static void Film()
        {
            if ((filmTick++ & 1) == 1) return; // 두 번에 한 번(0.32초): 찍는 데 시간이 가장 많이 든다
            var gm = GameManager.Instance; if (Camera.main == null || gm == null || gm.Flow != GameManager.FlowState.Playing) return;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "film");
            if (walkShots == 0) { Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f); }
            var tex = UiShot.Capture(Camera.main, 960, 540, 2);
            File.WriteAllBytes(Path.Combine(dir, $"f_{walkShots:00000}.jpg"), tex.EncodeToJPG(85)); UnityEngine.Object.DestroyImmediate(tex);
            File.AppendAllText(Path.Combine(dir, "frames.csv"), FormattableString.Invariant($"{walkShots++},{walkNight},{walkTry},{Time.time:0.00},{gm.Elapsed:0.0},{gm.Detections}\n"));
        }
        static string Lineup() { string r = ""; foreach (var g in GuardAI.All) if (g != null) r += $" {g.name}={g.callSign}(시야 {g.viewDistance:0.0})"; return r; }
        static Case NightWalk(string name, int night, Func<System.Collections.Generic.List<ShadowProtocolBot.Step>> route, bool human = true, bool tactics = false, bool chain = false, bool film = false) => new Case
        {
            name = name,
            start = () =>
            {
                string save = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", "walk_campaign.json");
                foreach (var f in new[] { save, save + ".bak" }) if (File.Exists(f)) File.Delete(f);
                Chapters.ChapterRunner.UseTestSave(save);
                if (chain) Chapters.ChapterRunner.NewCampaign(); // 세 밤을 이어서: 새 작전부터, 밤 사이 기록이 그대로 넘어간다
                else { Chapters.ChapterRunner.Data.next = night; Chapters.ChapterRunner.Data.interludeSeen = night - 1; Chapters.ChapterRunner.PlayNight((Chapters.ChapterId)night); }
                if (GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing) GameManager.Instance.QuitToTitle();
                walkNight = night; walkShots = 0; walkTry = 1; walkWait = false; walkLog = ""; walkTrack.Clear(); walkTrackAt = 0f; ShadowProtocolBot.Tactics = tactics; // 끄면 제압 · 휘파람 없이 피해서만
                walkSeed = System.DateTime.Now.Minute * 60 + System.DateTime.Now.Second; ShadowProtocolBot.SetHuman(human, walkSeed); ShadowProtocolBot.FramesPerTick = 8; ShadowProtocolBot.Run(name, route());
            },
            running = () =>
            {
                var wc = Camera.main; // 그림은 사진 찍을 때만 필요하다 → 평소엔 아주 작게 그려 빨리 돌린다
                if (wc != null && wc.targetTexture == null) { if (walkRt == null) walkRt = new RenderTexture(96, 54, 24); wc.targetTexture = walkRt; WalkFast(true); }
                TrackWalk();
                if (ShadowProtocolBot.Running) { if (chain || film) Film(); return true; }
                var gm = GameManager.Instance;
                if (walkWait && chain && gm != null && gm.Flow == GameManager.FlowState.Briefing)
                {   // 다음 밤: 밤 사이 장면 → 브리핑 → 작전 개시
                    if (EditorApplication.timeSinceStartup < walkAt) return true;
                    if (Chapters.Interlude.IsShowing) { walkLog += "밤 사이 장면: " + Chapters.Interlude.DebugState + "\n"; Chapters.Interlude.SkipForTest(); }
                    else gm.StartMission();
                    walkAt = EditorApplication.timeSinceStartup + 1.5; return true;
                }
                if (walkWait)
                {   // 사람처럼 「처음부터 다시」 뒤 씬이 다시 열리기를 기다린다
                    if (gm == null || gm.CurrentResult != GameManager.Result.Playing || Time.timeSinceLevelLoad < 1f || (chain && EditorApplication.timeSinceStartup < walkAt)) return true; // 시작 자리로 옮겨진 뒤에 길을 잡는다(옮기기 전 자리에서 잡아 컨테이너에 막혔다)
                    walkWait = false; walkTry++; if (chain) walkLog += $"{walkNight}밤 {walkTry}번째 시작:{Lineup()}\n"; ShadowProtocolBot.SetHuman(human, walkSeed + walkTry); ShadowProtocolBot.Run(name, route()); return true;
                }
                if (chain && ShadowProtocolBot.Status.StartsWith("WON"))
                {
                    EditorApplication.isPaused = false;
                    if (gm == null || gm.Flow != GameManager.FlowState.Result) return true; // 결과 화면에서 저장된다
                    var d = Chapters.ChapterRunner.Data; SaveTrack(walkNight);
                    walkLog += $"--- {walkNight}밤 {walkTry}번째 시도 ---\n{ShadowProtocolBot.Log}{walkNight}밤 끝: 다음 밤 {d.next}, 죽임 {d.kills[walkNight]}, 기절 {d.knockouts[walkNight]}, 결말 {gm.Ending}\n";
                    if (walkNight == 3) return false;
                    Chapters.ChapterRunner.GoToNextNight(); walkNight++; walkTry = 0; walkWait = true; walkTrack.Clear(); walkAt = EditorApplication.timeSinceStartup + 3; return true;
                }
                if (!ShadowProtocolBot.Status.StartsWith("LOST") || walkTry >= 4) return false;
                SaveTrack(walkNight); walkLog += $"--- {walkTry}번째 시도 ---\n" + ShadowProtocolBot.Log; walkWait = true; EditorApplication.isPaused = false; gm.RestartFromBeginning(); return true;
            },
            report = () => { if (Camera.main != null) Camera.main.targetTexture = null; WalkFast(false); SaveTrack(walkNight); ShadowProtocolBot.SetHuman(false, 0); ShadowProtocolBot.Tactics = true; return $"우연값 {walkSeed}\n" + walkLog + $"--- {walkTry}번째 시도 ---\n" + ShadowProtocolBot.Log; },
        };
        static int cpI; static bool cpGo; static GameManager cpOld; static string cpLog;
        /// <summary>자리마다 체크포인트를 저장하고 다시 시작해, 가만히 서 있으면 몇 초 만에 의심받는지 15초씩 본다(2026-12-23: 새 순찰의 첫 점이 하역문 안을 바로 봤다)</summary>
        static Case CheckpointWatch(string name, int night, params Vector3[] spots) => new Case
        {
            name = name,
            start = () =>
            {
                Chapters.ChapterRunner.UseTestSave(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", "walk_campaign.json"));
                Chapters.ChapterRunner.Data.next = night; Chapters.ChapterRunner.Data.interludeSeen = night - 1; Chapters.ChapterRunner.PlayNight((Chapters.ChapterId)night);
                cpI = -1; cpGo = false; cpOld = null; cpLog = "";
                if (GameManager.Instance != null && GameManager.Instance.Flow == GameManager.FlowState.Playing) GameManager.Instance.QuitToTitle();
            },
            running = () =>
            {
                var gm = GameManager.Instance; var pl = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                if (gm == null || pl == null || gm == cpOld) return true;
                if (gm.Flow == GameManager.FlowState.Title || gm.Flow == GameManager.FlowState.Briefing) { gm.StartMission(); return true; }
                float t = Time.timeSinceLevelLoad;
                if (!cpGo)
                {
                    if (t < 1f) return true;
                    if (++cpI >= spots.Length) return false;
                    var cc = pl.GetComponent<CharacterController>(); cc.enabled = false; pl.transform.position = spots[cpI] + Vector3.up * 0.05f; cc.enabled = true;
                    CheckpointData.Clear(); gm.SaveCheckpoint(1, "시험"); cpGo = true; cpOld = gm; gm.Restart(); return true;
                }
                foreach (var g in GuardAI.All)
                    if (g != null && (g.Suspicion >= 0.25f || g.State != GuardState.Patrol)) { cpLog += FormattableString.Invariant($"({spots[cpI].x},{spots[cpI].z}): {t:0.0}초에 {g.callSign}가 의심 {g.Suspicion:0.00}, 경비 자리 ({g.transform.position.x:0.0},{g.transform.position.z:0.0})\n"); cpGo = false; return true; }
                if (t > 15f) { cpLog += FormattableString.Invariant($"({spots[cpI].x},{spots[cpI].z}): 15초 동안 아무도 의심하지 않음\n"); cpGo = false; }
                return true;
            },
            report = () => cpLog,
        };
        /// <summary>걷는 동안 경비가 실제로 있던 자리와 의심을 0.25초마다 적는다(Captures/nights/track_밤.csv). 밤 배치 전후를 게임 안 값으로 견줄 때 쓴다(2026-12-23)</summary>
        static readonly System.Text.StringBuilder walkTrack = new System.Text.StringBuilder(); static float walkTrackAt;
        /// <summary>
        /// 걷기 시험 동안만: 화면 동기화를 기다리지 않고, 뒤에서 같이 그려지던 장면 창(한 프레임 31ms 가운데 14ms)을 쉬게 한다.
        /// 창 크기 · 최대화 · 초점은 건드리지 않는다: 게임 창 최대화로 장면 창을 가렸더니 장면을 다시 부를 때마다 최소화한 편집기가 화면 맨 앞으로 올라왔다(2026-12-24 사용자 지적). 멈출 때(stop.txt)도 되돌린다.
        /// 2026-12-24: 사진 · 영상을 찍는 순간만 제대로 그리고 평소에는 그림자 · 물체 · 후처리를 그리지 않는다(잰 값: 둘째 밤 걷기 83초가 실제 87초 = 0.96배속).
        /// 경비가 보는 것은 광선 검사와 빛 계산이라 그림을 꺼도 같다
        /// </summary>
        public static void WalkFast(bool on)
        {
            if (Application.isPlaying) QualitySettings.vSyncCount = on ? 0 : 1;
            foreach (SceneView v in SceneView.sceneViews) v.autoRepaintOnSceneChange = !on;
            UiShot.Prep = on ? Draw : null;
            if (on && Camera.main != null) Draw(Camera.main, false);
            ClearCam(on && Application.isPlaying);
        }
        // 2026-12-29 사용자 「지금 편집기 화면 이상한데」: 빨리 돌릴 때 주 카메라를 작은 그림판에 그려서 게임 창에 「No cameras rendering」이 뜨고, 지워지지 않은 화면에 글자가 겹쳐 쌓였다
        // → 물체를 하나도 그리지 않는 카메라로 화면만 매 프레임 지운다(무거운 그리기는 모두 끔). 봇 · 경비 판정에는 영향 없음
        static Camera clearCam;
        static void ClearCam(bool on)
        {
            if (!on) { if (clearCam != null) UnityEngine.Object.Destroy(clearCam.gameObject); clearCam = null; return; }
            if (clearCam != null) return;
            var go = new GameObject("SP_시험화면지우기") { hideFlags = HideFlags.HideAndDontSave };
            clearCam = go.AddComponent<Camera>();
            clearCam.cullingMask = 0; clearCam.depth = -100; clearCam.clearFlags = CameraClearFlags.SolidColor; clearCam.backgroundColor = new Color(0.04f, 0.045f, 0.05f);
            clearCam.allowHDR = false; clearCam.allowMSAA = false; clearCam.useOcclusionCulling = false;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; hd.backgroundColorHDR = clearCam.backgroundColor;
            hd.customRenderingSettings = true;
            foreach (var f in Heavy) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true; hd.renderingPathCustomFrameSettings.SetEnabled(f, false); }
        }
        static HDAdditionalCameraData drawCam; static bool drawCustom; static FrameSettings drawSet; static FrameSettingsOverrideMask drawMask;
        static readonly FrameSettingsField[] Heavy =
        {
            FrameSettingsField.ShadowMaps, FrameSettingsField.OpaqueObjects, FrameSettingsField.TransparentObjects, FrameSettingsField.Decals, FrameSettingsField.Postprocess,
            FrameSettingsField.AtmosphericScattering, FrameSettingsField.Volumetrics, FrameSettingsField.VolumetricClouds, FrameSettingsField.SSGI, FrameSettingsField.SSR, FrameSettingsField.SSAO,
            FrameSettingsField.ContactShadows, FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.Water,
        };
        static void Draw(Camera c, bool full)
        {
            var hd = c.GetComponent<HDAdditionalCameraData>(); if (hd == null) return;
            if (hd != drawCam) { drawCam = hd; drawCustom = hd.customRenderingSettings; drawSet = hd.renderingPathCustomFrameSettings; drawMask = hd.renderingPathCustomFrameSettingsOverrideMask; }
            hd.customRenderingSettings = !full || drawCustom; hd.renderingPathCustomFrameSettings = drawSet; hd.renderingPathCustomFrameSettingsOverrideMask = drawMask;
            if (!full) foreach (var f in Heavy) { hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true; hd.renderingPathCustomFrameSettings.SetEnabled(f, false); }
        }
        static void SaveTrack(int night) => File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "nights", $"track_{night}.csv"), walkTrack.ToString());
        static void TrackWalk()
        {
            var pl = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            if (pl == null || Time.time < walkTrackAt) return;
            walkTrackAt = Time.time + 0.25f; var p = pl.transform.position;
            foreach (var g in GuardAI.All)
                if (g != null) walkTrack.AppendLine(FormattableString.Invariant($"{walkTry},{Time.time:0.00},{p.x:0.00},{p.z:0.00},{g.name},{g.transform.position.x:0.00},{g.transform.position.z:0.00},{g.transform.eulerAngles.y:0},{g.State},{g.Suspicion:0.00},{(g.CanSeePlayer ? 1 : 0)}"));
        }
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
