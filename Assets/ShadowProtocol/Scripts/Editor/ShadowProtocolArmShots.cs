using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-26 주인공 어깨 · 서 있는 팔 자세 확인용 사진 시험(사용자 "사람이 서있을때 손이 저런식으로 벌어져있게 그리는지", "팔을 고치면 어깨도 같이").
    /// 서기 · 걷기 · 숨기(어두운 곳과 같은 팔) · 웅크림 · 앉기를 차례로 하며 게임 조명 그대로 앞 · 옆 · 뒤 · 게임 카메라 사진을
    /// Captures/arm_shots/&lt;이름&gt;/에 남기고, 팔 벌림(정면 각) · 팔꿈치 굽힘 · 손바닥 방향 · 손목 위치 · 손가락 굽힘 · 손 파고듦을 잰다.
    /// </summary>
    public static class ShadowProtocolArmShots
    {
        static string dir, tag, lastAct;
        static StringBuilder log;
        static float actT0;
        static int stage;
        static PlayerController pc; static Animator an; static CharacterProceduralPose cp;
        static System.Reflection.FieldInfo hiddenF;
        static readonly double[] sum = new double[16]; static readonly float[] mn = new float[16], mx = new float[16];
        static int n; static float penMax, pushMax;
        static readonly string[] Names = { "벌림L", "벌림R", "앞각L", "앞각R", "팔꿈치L", "팔꿈치R", "손바닥L", "손바닥R", "팔꿈치바깥L", "팔꿈치바깥R", "손목바깥L", "손목바깥R", "손목앞L", "손목앞R", "손가락L", "손가락R" };

        public static string Report => log != null ? log.ToString() : "";

        public static void Begin(string name)
        {
            tag = name;
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "arm_shots", name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            log = new StringBuilder(); lastAct = null; pc = null; an = null; cp = null; n = 0;
            log.AppendLine("단위: 각 = 도, 거리 = cm. 벌림 = 정면에서 본 위팔과 몸 아래 방향의 각, 앞각 = 옆에서 본 위팔 앞(+)뒤(−) 각, 팔꿈치 = 굽힘(0 = 곧음),");
            log.AppendLine("손바닥 = 0이면 허벅지를 향함 · +면 뒤를 향함 · −면 앞을 향함, 팔꿈치바깥 · 손목바깥 = 어깨 관절보다 바깥(+), 손목앞 = 골반보다 앞(+), 손가락 = 검지 첫 · 둘째 마디 굽힘 합");
            var N = new Vector2(0f, 1f);
            ShadowProtocolHumanProbe.Run(new List<ShadowProtocolHumanProbe.Act>
            {
                new ShadowProtocolHumanProbe.Act { name = "가만히", seconds = 1.0f },
                new ShadowProtocolHumanProbe.Act { name = "팔 서기", seconds = 3.2f },
                new ShadowProtocolHumanProbe.Act { name = "팔 걷기", seconds = 3.0f, move = N },
                new ShadowProtocolHumanProbe.Act { name = "팔 멈춤", seconds = 1.5f },
                new ShadowProtocolHumanProbe.Act { name = "팔 숨기", seconds = 3.0f },
                new ShadowProtocolHumanProbe.Act { name = "팔 웅크림", seconds = 2.6f, crouch = true },
                new ShadowProtocolHumanProbe.Act { name = "팔 앉기", seconds = 3.2f, crouch = true, sit = true },
                new ShadowProtocolHumanProbe.Act { name = "팔 일어섬", seconds = 1.6f },
            });
            ShadowProtocolHumanProbe.BeforeStep = Step;
        }

        public static string End()
        {
            ShadowProtocolHumanProbe.BeforeStep = null;
            Flush();
            string r = Report;
            try { File.WriteAllText(Path.Combine(dir, "report.txt"), r); } catch (IOException) { }
            return r;
        }

        static void Flush()
        {
            if (lastAct == null || n == 0) return;
            var sb = new StringBuilder($"[{lastAct}] 표본 {n} 밝기 {(pc != null ? pc.Brightness : -1f):0.00} | ");
            for (int i = 0; i < Names.Length; i++) sb.Append($"{Names[i]} {sum[i] / n:0.0}({mn[i]:0.0}~{mx[i]:0.0}) ");
            sb.Append($"| 손 파고듦 최대 {penMax * 100f:0.0}cm 손 민 양 최대 {pushMax * 100f:0.0}cm");
            log.AppendLine(sb.ToString());
            if (cp != null) log.AppendLine("   " + cp.DebugArm);
            n = 0;
        }

        static void Step()
        {
            if (pc == null)
            {
                pc = Object.FindAnyObjectByType<PlayerController>();
                if (pc == null) return;
                an = pc.GetComponentInChildren<Animator>(); cp = pc.GetComponentInChildren<CharacterProceduralPose>();
                hiddenF = typeof(CharacterProceduralPose).GetField("hiddenW", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            }
            if (an == null || !an.isHuman) return;
            string act = ShadowProtocolHumanProbe.CurrentActName;
            if (act != lastAct)
            {
                Flush();
                lastAct = act; actT0 = Time.time; stage = 0; penMax = pushMax = 0f;
                for (int i = 0; i < 16; i++) { sum[i] = 0; mn[i] = 999f; mx[i] = -999f; }
            }
            // 숨기: 어두운 곳에 선 것과 같은 팔(숨은 가중치를 1로 붙든다 — 시험 자리가 밝아도 같은 자세가 나오게)
            if (act == "팔 숨기" && cp != null && hiddenF != null) hiddenF.SetValue(cp, 1f);
            float e = Time.time - actT0;
            if (!act.StartsWith("팔 ")) return;
            if (e > 1.0f) Sample();
            string key = act == "팔 서기" ? "stand" : act == "팔 걷기" ? "walk" : act == "팔 숨기" ? "hidden" : act == "팔 웅크림" ? "crouch" : act == "팔 앉기" ? "sit" : null;
            if (key == null) return;
            bool low = key == "crouch" || key == "sit";
            if (stage == 0 && e > (key == "walk" ? 1.3f : 2.2f))
            {
                stage = 1;
                Shots(key, low);
            }
            else if (stage == 1 && key == "walk" && e > 1.62f) { stage = 2; Shots("walk2", false); }
            else if (stage == 1 && key == "stand" && e > 2.6f)
            {
                stage = 2; // 어깨 · 팔 확대(뒤 · 앞 · 옆)
                ShadowProtocolPoseShot.Take($"arm_shots/{tag}/stand_up", 1.45f, 900, 1.22f);
            }
        }

        static void Shots(string key, bool low)
        {
            ShadowProtocolPoseShot.Take($"arm_shots/{tag}/{key}", 2.6f, 900, low ? 0.6f : 0.95f);
            Shoot(Camera.main, Path.Combine(dir, key + "_game.jpg"), 1280, 720);
        }

        static void Sample()
        {
            Transform T(HumanBodyBones b) => an.GetBoneTransform(b);
            Transform hips = T(HumanBodyBones.Hips), chest = T(HumanBodyBones.Chest) ?? T(HumanBodyBones.Spine);
            if (hips == null || chest == null) return;
            Vector3 fwd = pc.transform.forward, right = pc.transform.right, down = (hips.position - chest.position).normalized;
            float[] v = new float[16];
            for (int k = 0; k < 2; k++)
            {
                bool L = k == 0;
                Transform up = T(L ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), lo = T(L ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), hand = T(L ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                Transform i1 = T(L ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal), i2 = T(L ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate), i3 = T(L ? HumanBodyBones.LeftIndexDistal : HumanBodyBones.RightIndexDistal);
                Transform p1 = T(L ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
                if (up == null || lo == null || hand == null) return;
                Vector3 outward = L ? -right : right, ua = lo.position - up.position, fa = hand.position - lo.position;
                v[0 + k] = Vector3.Angle(Vector3.ProjectOnPlane(ua, fwd), down);
                Vector3 sa = Vector3.ProjectOnPlane(ua, right);
                v[2 + k] = sa.sqrMagnitude > 1e-6f ? -Vector3.SignedAngle(down, sa, right) : 0f;
                v[4 + k] = Vector3.Angle(ua, fa);
                if (i1 != null && p1 != null)
                {
                    Vector3 c = Vector3.Cross(i1.position - hand.position, p1.position - hand.position).normalized;
                    Vector3 palm = L ? c : -c;
                    v[6 + k] = Mathf.Atan2(Vector3.Dot(palm, -fwd), Vector3.Dot(palm, -outward)) * Mathf.Rad2Deg;
                }
                v[8 + k] = Vector3.Dot(ua, outward) * 100f;
                v[10 + k] = Vector3.Dot(hand.position - up.position, outward) * 100f;
                v[12 + k] = Vector3.Dot(hand.position - hips.position, fwd) * 100f;
                if (i1 != null && i2 != null && i3 != null)
                    v[14 + k] = Vector3.Angle(i1.position - hand.position, i2.position - i1.position) + Vector3.Angle(i2.position - i1.position, i3.position - i2.position);
            }
            for (int i = 0; i < 16; i++) { sum[i] += v[i]; mn[i] = Mathf.Min(mn[i], v[i]); mx[i] = Mathf.Max(mx[i], v[i]); }
            n++;
            penMax = Mathf.Max(penMax, ShadowProtocolHumanProbe.HandPenetration(pc));
            if (cp != null) pushMax = Mathf.Max(pushMax, cp.LastHandClearPush);
        }

        static void Shoot(Camera cam, string path, int w, int h)
        {
            if (cam == null) return;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevT = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = prevT;
            File.WriteAllBytes(path, tex.EncodeToJPG(90));
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
        }
    }
}
