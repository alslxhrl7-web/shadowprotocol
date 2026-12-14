using System.Linq;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 찌르기 동안만 GHOST-7 오른손을 주먹 쥔 손 + 칼로 바꿔 낀다. 켜고 끄는 시점은 PlayerTools.AssassinRoutine이 정한다.
    /// 소품 정점이 RightHand 뼈 로컬 좌표라 뼈 아래 로컬 0/0/1로 둔다(ArtSource/.../refine_ai_parts.md "소켓 규약").
    /// </summary>
    [DefaultExecutionOrder(950)] // 칼날 방향 마무리(LateUpdate)가 자세 보정(0)·해부학 지킴이(900) 뒤에 돌게
    public class StabProps : MonoBehaviour
    {
        public GameObject[] prefabs;

        GameObject[] props = new GameObject[0];
        GameObject[] hands = new GameObject[0];
        // 2026-12-13 하회탈 주인공: 허리 뒤 칼집에 꽂힌 단검 손잡이(ghost7_sheathHilt). 찌르는 동안(손에 칼이 있는 동안) 숨겨 칼이 두 자루로 보이지 않게 한다
        GameObject[] sheathed = new GameObject[0];

        void Awake()
        {
            // 2026-12-07: 손 메시 경계 상자가 실제 손에서 0.9m 벗어나 있어, 카메라가 손을 가까이 보면 손이 통째로 안 그려졌다 → 매 프레임 경계를 다시 잰다(손 3개뿐)
            foreach (var s in GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.name.StartsWith("ghost7_handR_")) s.updateWhenOffscreen = true;
            var a = GetComponentInChildren<Animator>();
            Transform bone = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (bone == null || prefabs == null) return;
            props = prefabs.Where(p => p != null).Select(p =>
            {
                var go = Instantiate(p, bone);
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.transform.localScale = Vector3.one;
                return go;
            }).ToArray();
            // 2026-12-04: 오른손이 몸 메시에서 떨어져 나온 모델(ghost7_handR_LOD0~2)만 끌 수 있다. 예전 모델은 손이 몸과 한 메시라 그대로 둔다
            // 소품이 없으면 손만 사라지므로 끄지 않는다
            // 렌더러 enabled 가 아니라 오브젝트를 끈다: ThirdPersonCamera 가 플레이어 렌더러 enabled 를 매번 다시 쓴다(2026-12-04)
            // 2026-12-07: 손가락 뼈가 생겨 칼만 쥐면 된다. 주먹 소품이 있을 때만 이완 손을 끈다
            sheathed = GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("ghost7_sheathHilt")).Select(r => r.gameObject).ToArray();
            if (props.Any(p => p.name.Contains("fist"))) hands = GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("ghost7_handR_")).Select(r => r.gameObject).ToArray();
            Show(false);
        }

        /// <summary>지금 칼이 손에 보이는가(손가락을 칼 쥔 모양으로 감는 데 쓴다)</summary>
        public bool Shown { get; private set; }

        // 2026-12-14 찌르는 느낌: 칼끝이 실제로 경비 몸에 닿는지 재려고 칼 소품의 칼끝·손잡이 끝(소품 렌더러 로컬)을 한 번 구해 둔다.
        // 2026-12-14 사진 검수: 칼은 손 뼈 로컬에서 대각선(x −0.15~0.06, z 0.01~0.25, 길이 31cm)으로 놓여 있다. 경계 상자의 가장 긴 축 하나만 보면
        // 칼끝이 실제보다 11cm 옆, 방향은 43° 어긋났다 → 가장 긴 두 축의 대각선 두 개(방향까지 네 가지) 가운데
        // 손잡이 가운데(손잡이 끝에서 약 7cm)가 손목 뼈에 가장 가까운 것을 칼로 본다(손이 쥔 쪽이 손잡이).
        Transform knifeT;
        Vector3 knifeTipLocal, knifeButtLocal;
        bool knifeMeasured;

        // 2026-12-14 사진 검수 2차: 찌르는 순간 칼날이 찌르는 방향에서 44~48° 벗어나 있었다(손목만 돌려서는 모자람).
        // 자세 코드(CharacterProceduralPose.ApplyStabPose)가 매 프레임 AimBlade로 목표 방향을 넘기면, 모든 자세 보정(해부학 지킴이 900)이 끝난 뒤
        // 칼 소품을 손아귀(손잡이 끝에서 약 7cm)를 축으로 돌려 남은 각을 채운다. 목표가 안 온 프레임에는 손에 붙은 원래 자리로 돌아간다.
        Transform knifeRoot; // 칼 소품 루트(손 뼈의 자식). 이것만 돌린다
        Vector3 knifeGripLocal;
        Vector3 aimDir;
        float aimW, aimMax;
        int aimFrame = -1;
        bool aimApplied;

        /// <summary>칼 소품을 손에 붙은 원래 자리로(자세 코드가 손 기준 칼끝·칼날 방향을 재기 전에 부른다)</summary>
        public void ResetBladeAim()
        {
            if (!aimApplied || knifeRoot == null) return;
            knifeRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            aimApplied = false;
        }

        /// <summary>이번 프레임 끝에 칼날을 worldDir 쪽으로 최대 maxDeg도 × weight 만큼 손아귀에서 돌린다(매 프레임 불러야 유지)</summary>
        public void AimBlade(Vector3 worldDir, float weight, float maxDeg)
        {
            if (worldDir.sqrMagnitude < 1e-6f) return;
            aimDir = worldDir.normalized; aimW = Mathf.Clamp01(weight); aimMax = maxDeg; aimFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            ResetBladeAim();
            if (aimFrame != Time.frameCount || !Shown || aimW < 0.001f || aimMax <= 0f) return;
            if (!KnifePose(out _, out Vector3 blade, out Vector3 grip) || knifeRoot == null) return;
            Quaternion q = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(blade, aimDir), aimMax);
            q = Quaternion.Slerp(Quaternion.identity, q, aimW);
            knifeRoot.SetPositionAndRotation(grip + q * (knifeRoot.position - grip), q * knifeRoot.rotation);
            aimApplied = true;
        }

        void MeasureKnife()
        {
            knifeMeasured = true;
            var knife = props.FirstOrDefault(p => p != null && p.name.Contains("knife"));
            var r = knife != null ? knife.GetComponentInChildren<Renderer>(true) : null;
            if (r == null) return;
            Bounds lb = r.localBounds;
            // 스킨 메시의 경계 상자는 rootBone 기준이다
            Transform space = r is SkinnedMeshRenderer smr && smr.rootBone != null ? smr.rootBone : r.transform;
            Vector3 e = lb.extents;
            // 가장 긴 축(a)과 둘째 축(b)
            int ia = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            int ib = -1;
            for (int k = 0; k < 3; k++) if (k != ia && (ib < 0 || e[k] > e[ib])) ib = k;
            Vector3 va = Vector3.zero, vb = Vector3.zero;
            va[ia] = e[ia];
            if (e[ib] > e[ia] * 0.25f) vb[ib] = e[ib]; // 둘째 축이 짧으면 축에 나란한 칼(대각선 아님)
            Transform hand = knife.transform.parent;
            Vector3 hp = hand != null ? hand.position : knife.transform.position;
            float best = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                Vector3 half = va * ((k & 1) == 0 ? 1f : -1f) + vb * ((k & 2) == 0 ? 1f : -1f);
                Vector3 tipL = lb.center + half, buttL = lb.center - half;
                Vector3 tipW = space.TransformPoint(tipL), buttW = space.TransformPoint(buttL);
                float len = (tipW - buttW).magnitude;
                if (len < 1e-4f) continue;
                Vector3 grip = buttW + (tipW - buttW) / len * Mathf.Min(0.07f, len * 0.25f);
                float d = (grip - hp).sqrMagnitude;
                if (d < best) { best = d; knifeTipLocal = tipL; knifeButtLocal = buttL; }
            }
            if (best < float.MaxValue)
            {
                knifeT = space;
                // 손아귀: 손잡이 끝에서 칼끝 쪽으로 약 7cm(위에서 손목에 가장 가깝다고 본 자리)
                float lenL = (knifeTipLocal - knifeButtLocal).magnitude;
                Vector3 s = space.lossyScale;
                float scale = Mathf.Max(1e-4f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
                knifeGripLocal = lenL > 1e-6f ? knifeButtLocal + (knifeTipLocal - knifeButtLocal) / lenL * Mathf.Min(0.07f / scale, lenL * 0.25f) : knifeButtLocal;
                // 재는 기준(space)이 소품 루트 아래에 있을 때만 소품을 돌릴 수 있다(스킨 메시의 rootBone이 딴 곳이면 돌려도 칼이 안 따라온다)
                knifeRoot = space.IsChildOf(knife.transform) ? knife.transform : null;
            }
            ApplyGlow(knife);
        }

        /// <summary>칼날 재질(이름에 blade)에 옅은 빛: 어두운 창고에서 금속 칼날이 검게 묻히지 않게(CombatSettings.knifeGlow, 0이면 끔). 이 소품의 재질 사본만 바꾼다.</summary>
        static void ApplyGlow(GameObject knife)
        {
            var S = CombatSettings.Current;
            if (S.knifeGlow <= 0f) return;
            foreach (var r in knife.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                    if (m != null && m.name.ToLowerInvariant().Contains("blade") && m.HasProperty("_EmissiveColor"))
                        m.SetColor("_EmissiveColor", S.knifeGlowColor.linear * S.knifeGlow);
        }

        /// <summary>시험 기록용: 칼 소품 렌더러가 지금 실제로 그려지는 상태인가(켜져 있고 화면 밖 판정이 아님)</summary>
        public bool KnifeVisible
        {
            get
            {
                foreach (var p in props)
                {
                    if (p == null || !p.name.Contains("knife") || !p.activeInHierarchy) continue;
                    foreach (var r in p.GetComponentsInChildren<Renderer>(false)) if (r.enabled && r.isVisible) return true;
                }
                return false;
            }
        }

        /// <summary>칼끝 위치와 칼날 방향(월드). 칼 소품이 없으면 false.</summary>
        public bool KnifeTip(out Vector3 tip, out Vector3 dir)
        {
            if (!knifeMeasured) MeasureKnife();
            tip = dir = Vector3.zero;
            if (knifeT == null) return false;
            tip = knifeT.TransformPoint(knifeTipLocal);
            dir = tip - knifeT.TransformPoint(knifeButtLocal);
            if (dir.sqrMagnitude < 1e-8f) return false;
            dir.Normalize();
            return true;
        }

        /// <summary>칼끝·칼날 방향·손아귀 위치(월드). 칼 소품이 없으면 false.</summary>
        public bool KnifePose(out Vector3 tip, out Vector3 dir, out Vector3 grip)
        {
            grip = Vector3.zero;
            if (!KnifeTip(out tip, out dir)) return false;
            grip = knifeT.TransformPoint(knifeGripLocal);
            return true;
        }

        public void Show(bool on)
        {
            if (!on) ResetBladeAim();
            Shown = on && props.Length > 0;
            foreach (var p in props) p.SetActive(on);
            foreach (var h in hands) h.SetActive(!on);
            foreach (var s in sheathed) s.SetActive(!(on && props.Length > 0));
        }
    }
}
