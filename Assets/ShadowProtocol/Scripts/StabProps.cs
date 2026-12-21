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
            // 2026-12-21 칼 뽑기: 칼집 손잡이 자리를 골반 뼈 기준으로 기억한다(칼을 든 동안에는 손잡이를 숨겨 자리를 못 잰다)
            Transform hipsBone = a.GetBoneTransform(HumanBodyBones.Hips);
            var hiltR = sheathed.Length > 0 ? sheathed[0].GetComponent<Renderer>() : null;
            if (hipsBone != null && hiltR != null) { sheathBone = hipsBone; sheathLocal = hipsBone.InverseTransformPoint(hiltR.bounds.center); }
            if (props.Any(p => p.name.Contains("fist"))) hands = GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("ghost7_handR_")).Select(r => r.gameObject).ToArray();
            Show(false);
        }

        Transform sheathBone; Vector3 sheathLocal;
        /// <summary>허리 뒤 칼집 손잡이 자리(월드). 칼집이 없는 모델이면 false.</summary>
        public bool SheathPoint(out Vector3 p)
        {
            p = sheathBone != null ? sheathBone.TransformPoint(sheathLocal) : Vector3.zero;
            return sheathBone != null;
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
        // 2026-12-21 「칼이 안 보인다」: 날이 knifeBladeLength보다 짧으면 손아귀를 축으로 소품을 키운다. 키운 뒤 손에 붙은 원래 자리 = knifeBasePos(배율 1이면 0)
        Vector3 knifeBasePos;
        /// <summary>시험 기록용: 드러난 칼날 길이(m, 손잡이 뺀 날)와 칼 소품 배율</summary>
        public float BladeLength { get; private set; }
        public float KnifeScale { get; private set; } = 1f;

        /// <summary>칼 소품을 손에 붙은 원래 자리로(자세 코드가 손 기준 칼끝·칼날 방향을 재기 전에 부른다)</summary>
        public void ResetBladeAim()
        {
            if (!aimApplied || knifeRoot == null) return;
            knifeRoot.SetLocalPositionAndRotation(knifeBasePos, Quaternion.identity);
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
            if (!Shown) return;
            if (aimFrame == Time.frameCount && aimW >= 0.001f && aimMax > 0f && KnifePose(out _, out Vector3 blade, out Vector3 grip) && knifeRoot != null)
            {
                Quaternion q = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(blade, aimDir), aimMax);
                q = Quaternion.Slerp(Quaternion.identity, q, aimW);
                knifeRoot.SetPositionAndRotation(grip + q * (knifeRoot.position - grip), q * knifeRoot.rotation);
                aimApplied = true;
            }
            FitGrip();
        }

        // 2026-12-21 「칼 손잡이에 손가락 셋 이상이 닿을 것」: 손잡이 축이 손가락 마디에서 3~6cm 떨어져(손바닥을 비스듬히 지남) 손가락이 허공을 쥐고 있었다
        // → 모든 자세 보정 · 칼날 방향 맞춤이 끝난 뒤, 칼 소품을 날 방향에 수직으로만 옮겨 손잡이 축이 감아쥔 손가락(검지 · 중지 · 약지 가운데 마디) 안쪽 knifeGripFitGap에 오게 한다.
        // 날 방향은 그대로고 옮기는 거리는 knifeGripFitMax까지다. 다음 프레임 ResetBladeAim이 원래 자리로 돌린 뒤 다시 맞춘다.
        Transform[] gripBones;
        void FitGrip()
        {
            var S = CombatSettings.Current;
            if (knifeRoot == null || S.knifeGripFitMax <= 0f || !KnifeTip(out Vector3 tip, out Vector3 dir)) return;
            if (gripBones == null)
            {
                var a = GetComponentInChildren<Animator>();
                gripBones = a != null && a.isHuman ? new[] { a.GetBoneTransform(HumanBodyBones.RightIndexIntermediate), a.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate), a.GetBoneTransform(HumanBodyBones.RightRingIntermediate) } : new Transform[0];
            }
            Vector3 c = Vector3.zero; int n = 0;
            foreach (var b in gripBones) if (b != null) { c += b.position; n++; }
            if (n == 0) return;
            c /= n;
            Vector3 v = c - tip; v -= dir * Vector3.Dot(v, dir); // 축에서 손가락 쪽으로(날 방향 성분 뺌)
            float m = v.magnitude, move = Mathf.Min(S.knifeGripFitMax, m - Mathf.Max(0f, S.knifeGripFitGap));
            if (move <= 0.001f) return;
            knifeRoot.position += v / m * move;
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
                SizeBlade();
            }
            ApplyGlow(knife);
        }

        /// <summary>날 길이 맞춤: 드러난 날(전체 × knifeBladeShare)이 knifeBladeLength보다 짧으면 손아귀(손잡이 쥔 자리)를 축으로 소품 전체를 키운다 — 손아귀 자리는 그대로라 쥔 손과 어긋나지 않는다.</summary>
        void SizeBlade()
        {
            var S = CombatSettings.Current;
            float len = (knifeT.TransformPoint(knifeTipLocal) - knifeT.TransformPoint(knifeButtLocal)).magnitude;
            float share = Mathf.Clamp(S.knifeBladeShare, 0.2f, 0.9f);
            BladeLength = len * share;
            if (knifeRoot == null || S.knifeBladeLength <= 0f || BladeLength < 0.01f) return;
            float k = Mathf.Clamp(S.knifeBladeLength / BladeLength, 1f, 1.6f);
            if (k <= 1.001f) return;
            Transform parent = knifeRoot.parent;
            Vector3 gripBefore = knifeT.TransformPoint(knifeGripLocal);
            knifeRoot.localScale *= k;
            Vector3 gripAfter = knifeT.TransformPoint(knifeGripLocal);
            Vector3 shift = gripBefore - gripAfter; // 손아귀가 제자리에 남게 되돌릴 거리(월드)
            knifeBasePos = knifeRoot.localPosition + (parent != null ? parent.InverseTransformVector(shift) : shift);
            knifeRoot.localPosition = knifeBasePos;
            KnifeScale = k; BladeLength *= k;
        }

        /// <summary>시험 기록용: 오른손 손가락 가운데 칼 손잡이에 닿은 수(0~5). 손가락 마디 뼈(가운데 · 끝 마디)가 손잡이 축(손잡이 끝 ~ 날 시작)에서 닿는 거리 안에 있으면 닿은 것으로 본다.</summary>
        public readonly float[] GripDist = new float[5]; // 손가락별 손잡이 축까지 거리(m, 엄지~새끼)
        public int GripFingers(Animator a)
        {
            if (a == null || !a.isHuman || !Shown || !KnifeTip(out Vector3 tip, out Vector3 dir)) return 0;
            Vector3 butt = knifeT.TransformPoint(knifeButtLocal);
            float len = (tip - butt).magnitude, handle = len * (1f - Mathf.Clamp(CombatSettings.Current.knifeBladeShare, 0.2f, 0.9f));
            // 손잡이 반지름 약 1.6cm(× 배율) + 손가락 반지름 약 1cm + 여유 0.6cm
            float touch = 0.016f * KnifeScale + 0.016f;
            int n = 0;
            for (int f = 0; f < 5; f++)
            {
                GripDist[f] = 9f;
                bool hit = false;
                for (int seg = 1; seg < 3 && !hit; seg++)
                {
                    Transform b = a.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.RightThumbProximal + f * 3 + seg));
                    if (b == null) continue;
                    float along = Mathf.Clamp(Vector3.Dot(b.position - butt, dir), 0f, handle);
                    float d = (b.position - (butt + dir * along)).magnitude;
                    if (d < GripDist[f]) GripDist[f] = d;
                    if (d <= touch) hit = true;
                }
                if (hit) n++;
            }
            return n;
        }

        /// <summary>칼날 재질(이름에 blade)에 옅은 빛: 어두운 창고에서 금속 칼날이 검게 묻히지 않게(CombatSettings.knifeGlow, 0이면 끔). 이 소품의 재질 사본만 바꾼다.</summary>
        static void ApplyGlow(GameObject knife)
        {
            var S = CombatSettings.Current;
            foreach (var r in knife.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                {
                    if (m == null || !m.name.ToLowerInvariant().Contains("blade")) continue;
                    // 2026-12-21 밝은 강철: 금속 1.0은 어두운 창고에서 비칠 것이 없어 검게 보였다 → 바탕색을 밝히고 금속 정도를 낮춰 약한 빛에도 날이 희게 읽히게
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", S.knifeSteelColor);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Mathf.Clamp01(S.knifeSteelMetallic));
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp01(S.knifeSteelSmoothness));
                    if (S.knifeGlow > 0f && m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", S.knifeGlowColor.linear * S.knifeGlow);
                    // 옷 얼룩 데칼(BloodFx.Stain)이 상처 앞 8cm부터 비춰 드러난 날까지 검붉게 덮었다(2026-12-21 옆 사진: 날이 손 앞 3cm만 희게 보임) → 날은 데칼을 받지 않는다
                    if (m.HasProperty("_SupportDecals")) { m.SetFloat("_SupportDecals", 0f); m.EnableKeyword("_DISABLE_DECALS"); }
                }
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
            if (Shown && !knifeMeasured) MeasureKnife(); // 날 길이 · 재질은 처음 보일 때 바로 맞춘다
        }
    }
}
