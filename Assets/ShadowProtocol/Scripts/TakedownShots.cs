using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-27 등 뒤 암살 10차: 실행판에서 암살 연출의 「같은 순간」을 사진으로 남긴다(전후 비교용 — 지난 비교 사진은 서로 다른 순간이었다).
    /// 실행 옵션 <c>-takedown-shots &lt;폴더&gt;</c>를 주면 켜진다(없으면 아무것도 하지 않음, 게임에 영향 없음).
    /// 주인공 애니메이터의 AssassinGround 상태(서서 찌르기 클립 StandStab)의 재생 위치(정규화 시각 × 클립 프레임 수)가
    /// 아래 프레임을 지나는 그 프레임에 화면(연출 카메라 그대로, UI 포함)을 찍는다. 느린 화면 · 멈춤과 상관없이 클립의 같은 자리다.
    /// 파일: &lt;폴더&gt;/takedown{번호:00}_{단계}_f{프레임:00}.jpg, 기록: &lt;폴더&gt;/takedown_shots.txt(시각 · 시간 배율 · 실제 프레임)
    /// 전투 마무리 찌르기도 같은 클립이라 함께 찍힌다(번호가 하나씩 늘어남).
    /// </summary>
    public sealed class TakedownShots : MonoBehaviour
    {
        static readonly float[] Frames = { 0f, 11f, 15f, 18f, 26f, 35f, 46f, 54f };
        static readonly string[] Names = { "s1_ready", "s2_grab", "s3_windup", "s4_impact", "s5_hold", "s6_twist", "s7_lower", "s8_exit" };
        static readonly int HGround = Animator.StringToHash("AssassinGround");

        string dir;
        PlayerTools tools;
        Animator anim;
        int take, next = -1;
        bool wasIn, capturing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            string d = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-takedown-shots" && !args[i + 1].StartsWith("-")) d = args[i + 1];
            if (d == null) return;
            var go = new GameObject("TakedownShots");
            DontDestroyOnLoad(go);
            var s = go.AddComponent<TakedownShots>();
            s.dir = Path.GetFullPath(d);
            Directory.CreateDirectory(s.dir);
            File.AppendAllText(Path.Combine(s.dir, "takedown_shots.txt"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 시작 — 클립 {ShadowProtocolStandStabTiming.ClipFrames}프레임, 찌름 {ShadowProtocolStandStabTiming.ImpactFrame}, 비틀어 뺌 {ShadowProtocolStandStabTiming.WithdrawFrame}, 나감 {ShadowProtocolStandStabTiming.ExitFrame}\n", new UTF8Encoding(false));
        }

        void Update()
        {
            if (tools == null) { tools = FindAnyObjectByType<PlayerTools>(); anim = null; if (tools == null) return; }
            if (anim == null) { var drv = tools.GetComponentInChildren<CharacterAnimDriver>(); anim = drv != null ? drv.Animator : tools.GetComponentInChildren<Animator>(); if (anim == null) return; }
            // 들어가는 크로스페이드 중이면 다음 상태, 아니면 지금 상태
            AnimatorStateInfo st = anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).shortNameHash == HGround ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
            bool inStab = st.shortNameHash == HGround && tools.InTakedown;
            if (inStab && !wasIn) { take++; next = 0; }
            wasIn = inStab;
            if (!inStab || next < 0 || next >= Frames.Length || capturing) return;
            float f = st.normalizedTime * ShadowProtocolStandStabTiming.ClipFrames;
            if (f + 1e-3f < Frames[next]) return;
            int i = next;
            while (next < Frames.Length && f + 1e-3f >= Frames[next]) next++; // 한 프레임에 여러 자리를 지났으면(멈춤 뒤 등) 처음 자리만 찍는다 — 기록에 실제 클립 프레임을 남긴다
            StartCoroutine(Capture(i, f));
        }

        System.Collections.IEnumerator Capture(int i, float f)
        {
            capturing = true;
            yield return new WaitForEndOfFrame();
            string name = $"takedown{take:00}_{Names[i]}_f{Frames[i]:00}";
            string note;
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
                note = "저장";
            }
            catch (Exception e) { note = "실패: " + e.Message; }
            if (tex != null) Destroy(tex);
            File.AppendAllText(Path.Combine(dir, "takedown_shots.txt"),
                $"{name}: 실제 클립 프레임 {f:0.0}, 게임 시각 {Time.time:0.000}, 실제 시각 {Time.realtimeSinceStartup:0.000}, 시간 배율 {Time.timeScale:0.00}, {note}\n", new UTF8Encoding(false));
            capturing = false;
        }
    }
}
