using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-22 자세 받아 적기(도포 웅크림 보정 셰이프용): 플레이 중 주인공의 모든 뼈 회전·자리와 웅크림 정도·상태를
    /// Captures/posedump/pose_날짜_시각.csv 에 적는다. 읽기만 하므로 게임 동작에는 영향이 없다.
    /// 편집기 갱신(EditorApplication.update)에서 읽는다 = 그 프레임의 LateUpdate(절차식 자세)가 끝난 뒤의 값.
    /// 줄 하나 = 표본 하나의 뼈 하나. 회전·자리는 뼈 로컬 값과 모델 루트 기준 값 둘 다 적는다.
    /// 간격: 웅크림·전환·끌기·암살·공중처럼 볼 자세는 0.1초(걸음 주기 전체가 담기게), 그냥 서기·걷기는 0.5초.
    /// </summary>
    [InitializeOnLoad]
    public static class ShadowProtocolPoseDump
    {
        const float FastInterval = 0.1f, SlowInterval = 0.5f;
        const int MaxSamples = 2500;      // 한 번의 플레이에서 적는 표본 수 상한
        const int FlushEvery = 20;

        static PlayerController player;
        static CharacterProceduralPose pose;
        static Transform modelRoot;
        static Transform[] bones;
        static FieldInfo crouchField;
        static StringBuilder sb;
        static string path;
        static float nextT;
        static int samples, pending;
        static Vector3 lastPos;
        static float lastPosT, lastSampleT;
        static bool havePos;

        static ShadowProtocolPoseDump()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnState;
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingPlayMode) Flush();
            if (s == PlayModeStateChange.EnteredPlayMode || s == PlayModeStateChange.EnteredEditMode) Reset();
        }

        static void Reset()
        {
            player = null; pose = null; modelRoot = null; bones = null; sb = null; path = null;
            nextT = 0f; samples = 0; pending = 0; havePos = false; lastSampleT = -10f;
        }

        static void Flush()
        {
            if (sb == null || sb.Length == 0 || string.IsNullOrEmpty(path)) return;
            try { File.AppendAllText(path, sb.ToString(), Encoding.UTF8); }
            catch (System.Exception) { }
            sb.Length = 0; pending = 0;
        }

        static bool Find()
        {
            if (player != null && pose != null && bones != null) return true;
            player = Object.FindFirstObjectByType<PlayerController>();
            if (player == null) return false;
            pose = null;
            CharacterProceduralPose[] poses = player.GetComponentsInChildren<CharacterProceduralPose>(true);
            for (int i = 0; i < poses.Length; i++) if (poses[i].player == player) { pose = poses[i]; break; }
            if (pose == null && poses.Length > 0) pose = poses[0];
            if (pose == null) return false;
            modelRoot = pose.transform;
            SkinnedMeshRenderer best = null;
            SkinnedMeshRenderer[] smrs = modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i].bones == null) continue;
                if (best == null || smrs[i].bones.Length > best.bones.Length) best = smrs[i];
            }
            if (best == null || best.bones.Length == 0) { bones = null; return false; }
            // 뼈대 전체(메시가 쓰지 않는 뼈도): 메시 뼈들의 가장 위 조상 아래의 모든 변환
            Transform top = best.rootBone != null ? best.rootBone : best.bones[0];
            while (top != null && top.parent != null && top.parent != modelRoot && top.parent.IsChildOf(modelRoot)) top = top.parent;
            bones = top != null ? top.GetComponentsInChildren<Transform>(true) : best.bones;
            crouchField = typeof(CharacterProceduralPose).GetField("crouch", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "posedump");
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "pose_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv");
            sb = new StringBuilder(1 << 16);
            sb.Append("sample,t,state,crouch,isCrouching,dragging,clipTakedown,motionLocked,dodging,speed,vy,rootY,bone,parent,lpx,lpy,lpz,lqx,lqy,lqz,lqw,mpx,mpy,mpz,mqx,mqy,mqz,mqw\n");
            return true;
        }

        static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (samples >= MaxSamples) return;
            float t = Time.time;
            if (t < nextT) return;
            try
            {
                if (!Find()) { nextT = t + 0.5f; return; }
                if (player == null || pose == null || modelRoot == null) { Reset(); return; }
                nextT = t + FastInterval;
                float crouch = -1f;
                if (crouchField != null && crouchField.FieldType == typeof(float)) crouch = (float)crouchField.GetValue(pose);
                Vector3 p = player.transform.position;
                float speed = 0f, vy = 0f;
                if (havePos && t > lastPosT + 1e-4f)
                {
                    Vector3 d = p - lastPos; vy = d.y / (t - lastPosT); d.y = 0f; speed = d.magnitude / (t - lastPosT);
                }
                lastPos = p; lastPosT = t; havePos = true;
                bool cr = player.IsCrouching, drag = pose.dragging, clip = pose.clipTakedown, locked = player.MotionLocked, dodge = PlayerCombat.Instance != null && PlayerCombat.Instance.Dodging;
                bool air = Mathf.Abs(vy) > 1.2f;
                bool turning = crouch > 0.03f && crouch < 0.97f;      // 서기↔웅크림 전환 중
                string state = drag ? (speed > 0.15f ? "dragmove" : "dragidle") : clip ? "takedown" : air ? "air" : dodge ? "dodge" : locked ? "locked"
                    : turning ? "crouchturn" : cr ? (speed > 0.15f ? "crouchwalk" : "crouchidle") : (speed > 0.15f ? "move" : "stand");
                bool plain = state == "stand" || state == "move";
                if (plain && t < lastSampleT + SlowInterval) return;   // 그냥 서기·걷기는 드물게
                lastSampleT = t;
                string head = samples.ToString(CultureInfo.InvariantCulture) + "," + F(t) + "," + state + "," + F(crouch) + "," + (cr ? "1" : "0") + "," + (drag ? "1" : "0") + ","
                    + (clip ? "1" : "0") + "," + (locked ? "1" : "0") + "," + (dodge ? "1" : "0") + "," + F(speed) + "," + F(vy) + "," + F(modelRoot.position.y) + ",";
                Quaternion invRoot = Quaternion.Inverse(modelRoot.rotation);
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform b = bones[i];
                    if (b == null) continue;
                    Vector3 lp = b.localPosition; Quaternion lq = b.localRotation;
                    Vector3 mp = modelRoot.InverseTransformPoint(b.position); Quaternion mq = invRoot * b.rotation;
                    sb.Append(head).Append(b.name).Append(',').Append(b.parent != null ? b.parent.name : "").Append(',')
                      .Append(F(lp.x)).Append(',').Append(F(lp.y)).Append(',').Append(F(lp.z)).Append(',')
                      .Append(F(lq.x)).Append(',').Append(F(lq.y)).Append(',').Append(F(lq.z)).Append(',').Append(F(lq.w)).Append(',')
                      .Append(F(mp.x)).Append(',').Append(F(mp.y)).Append(',').Append(F(mp.z)).Append(',')
                      .Append(F(mq.x)).Append(',').Append(F(mq.y)).Append(',').Append(F(mq.z)).Append(',').Append(F(mq.w)).Append('\n');
                }
                samples++; pending++;
                if (pending >= FlushEvery) Flush();
            }
            catch (System.Exception)
            {
                // 받아 적기 실패는 게임·시험을 막지 않는다. 다음 표본에서 다시 찾는다
                player = null; pose = null; bones = null; nextT = t + 1f;
            }
        }
    }
}
